using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;

namespace Draggy
{
    public enum Kind { Image, Audio, Video, Document, Pdf, Text, Sheet, Slides, Unknown }

    /// <summary>
    /// One sector of the wheel. Ext is either a target extension ("png"), a variant ("mp4:hevc"),
    /// a quick tool ("tool:compress"), the editor ("edit") or, for a sub-menu, "menu:tools" with Children.
    /// </summary>
    public class FormatDef
    {
        public string Ext;
        public string Label;
        public string Hint;
        public Color Accent;
        public List<FormatDef> Children;   // non-null => this sector opens a sub-wheel
        public string DoneText;            // notification title, e.g. "Compressed"

        public bool IsMenu { get { return Children != null; } }
        public bool IsEditor { get { return Ext == "edit" || Ext.StartsWith("edit:"); } }
        /// <summary>Tools whose label ends in "…" ask for settings in a small window before running.</summary>
        public bool NeedsOptions { get { return IsTool && Label.EndsWith("…") && Ext.IndexOf('?') < 0; } }
        public string ToolName { get { if (!IsTool) return null; string t = Ext.Substring(5); int q = t.IndexOf('?'); return q < 0 ? t : t.Substring(0, q); } }
        public bool IsTool { get { return Ext.StartsWith("tool:"); } }
        public bool IsPlainFormat { get { return !IsMenu && !IsEditor && !IsTool && Ext != Ai.RemoveBgExt; } }

        public string Verb
        {
            get
            {
                if (Ext == Ai.RemoveBgExt) return "Remove background";
                if (IsTool || IsEditor) return Label.TrimEnd('…');
                return "Convert to " + Label;
            }
        }
        public string Done
        {
            get
            {
                if (DoneText != null) return DoneText;
                if (Ext == Ai.RemoveBgExt) return "Background removed";
                if (IsTool || IsEditor) return Label.TrimEnd('…');
                return "Converted to " + Label;
            }
        }

        public FormatDef(string ext, string label, string hint, Color accent)
        {
            Ext = ext; Label = label; Hint = hint; Accent = accent;
        }

        public FormatDef Doing(string done) { DoneText = done; return this; }
    }

    public static class Formats
    {
        static readonly Color ImageC = Color.FromRgb(0x4F, 0x8C, 0xFF);
        static readonly Color AudioC = Color.FromRgb(0x22, 0xC5, 0x5E);
        static readonly Color VideoC = Color.FromRgb(0xF9, 0x73, 0x16);
        static readonly Color DocC = Color.FromRgb(0xA8, 0x55, 0xF7);
        static readonly Color SheetC = Color.FromRgb(0x10, 0xB9, 0x81);
        static readonly Color SlideC = Color.FromRgb(0xEF, 0x44, 0x44);

        static readonly Dictionary<string, Kind> SourceKinds = new Dictionary<string, Kind>(StringComparer.OrdinalIgnoreCase);

        static Formats()
        {
            Add(Kind.Image, "png jpg jpeg jfif bmp gif tif tiff ico webp svg heic heif avif jxl tga psd dds qoi pcx dng cr2 nef arw");
            Add(Kind.Audio, "mp3 wav flac aac m4a ogg oga opus wma aiff aif m4r amr");
            Add(Kind.Video, "mp4 mkv avi mov webm wmv flv m4v mpeg mpg 3gp ts mts m2ts ogv vob");
            Add(Kind.Document, "doc docx rtf odt");
            Add(Kind.Pdf, "pdf");
            Add(Kind.Text, "txt md html htm");
            Add(Kind.Sheet, "xls xlsx csv ods");
            Add(Kind.Slides, "ppt pptx odp");
        }

        static void Add(Kind k, string exts)
        {
            foreach (var e in exts.Split(' ')) SourceKinds[e] = k;
        }

        /// <summary>Extension without dot, lower case, with aliases folded (jpeg -> jpg).</summary>
        public static string NormExt(string path)
        {
            string e = Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
            switch (e)
            {
                case "jpeg": case "jfif": return "jpg";
                case "tif": return "tiff";
                case "htm": return "html";
                case "aif": return "aiff";
                case "oga": return "ogg";
                case "mpeg": return "mpg";
                default: return e;
            }
        }

        public static Kind KindOf(string path)
        {
            Kind k;
            return SourceKinds.TryGetValue(Path.GetExtension(path).TrimStart('.'), out k) ? k : Kind.Unknown;
        }

        static FormatDef F(string ext, string label, string hint, Color c) { return new FormatDef(ext, label, hint, c); }
        static FormatDef Menu(string id, string label, string hint, Color c, params FormatDef[] kids)
        {
            return new FormatDef("menu:" + id, label + " ›", hint, c) { Children = kids.ToList() };
        }

        /// <summary>The wheel for one kind of file: top level plus "Tools ›" and "More ›" sub-wheels.</summary>
        public static List<FormatDef> TargetsFor(Kind k)
        {
            var l = new List<FormatDef>();
            switch (k)
            {
                case Kind.Image:
                {
                    var c = ImageC;
                    l.Add(Menu("tools", "Tools", "edit, crop, resize", c,
                        F("edit", "Edit…", "colours, text, filters", c),
                        F("edit:crop", "Crop…", "same crop for all", c),
                        F("tool:resize", "Resize…", "size or exact px", c).Doing("Resized"),
                        F("tool:compress", "Compress…", "smaller file", c).Doing("Compressed"),
                        F("tool:rotate", "Rotate", "90° clockwise", c).Doing("Rotated"),
                        F("tool:flip", "Flip", "mirror", c).Doing("Flipped"),
                        F("tool:enhance", "Enhance", "auto colour", c).Doing("Enhanced"),
                        F("tool:bw", "B&W", "black & white", c).Doing("Made black & white")));
                    if (Ai.Available) l.Add(F(Ai.RemoveBgExt, "Remove BG", "transparent PNG", c));
                    l.Add(F("png", "PNG", "lossless", c));
                    l.Add(F("jpg", "JPG", "small photo", c));
                    l.Add(F("webp", "WEBP", "web", c));
                    l.Add(F("pdf", "PDF", "document", c));
                    l.Add(F("avif", "AVIF", "next-gen web", c));
                    l.Add(Menu("more", "More", "other formats", c,
                        F("gif", "GIF", "256 colours", c),
                        F("tiff", "TIFF", "print", c),
                        F("bmp", "BMP", "bitmap", c),
                        F("ico", "ICO", "icon", c),
                        F("jxl", "JXL", "JPEG XL", c),
                        F("tga", "TGA", "Targa", c)));
                    break;
                }
                case Kind.Audio:
                {
                    var c = AudioC;
                    l.Add(Menu("tools", "Tools", "edit & compress", c,
                        F("edit", "Edit…", "volume, fades", c),
                        F("edit:trim", "Trim…", "cut start & end", c),
                        F("tool:compress", "Compress…", "smaller file", c).Doing("Compressed"),
                        F("tool:normalize", "Normalize", "even loudness", c).Doing("Normalized"),
                        F("tool:mono", "Mono", "one channel", c).Doing("Made mono"),
                        F("tool:fade", "Fade", "in & out", c).Doing("Faded"),
                        F("tool:silence", "Trim silence", "start & end", c).Doing("Silence trimmed"),
                        F("tool:speed", "Speed…", "faster or slower", c).Doing("Speed changed"),
                        F("tool:ringtone", "Ringtone", "30 s iPhone", c).Doing("Ringtone made")));
                    l.Add(F("mp3", "MP3", "universal", c));
                    l.Add(F("wav", "WAV", "uncompressed", c));
                    l.Add(F("flac", "FLAC", "lossless", c));
                    l.Add(F("m4a", "M4A", "AAC", c));
                    l.Add(F("ogg", "OGG", "vorbis", c));
                    l.Add(F("opus", "OPUS", "tiny", c));
                    l.Add(F("wma", "WMA", "windows", c));
                    break;
                }
                case Kind.Video:
                {
                    var c = VideoC;
                    l.Add(Menu("tools", "Tools", "edit & compress", c,
                        F("edit", "Edit…", "crop, colour, text", c),
                        F("edit:trim", "Trim…", "cut start & end", c),
                        F("tool:compress", "Compress…", "smaller file", c).Doing("Compressed"),
                        F("tool:resize", "Resize…", "1080p, 720p…", c).Doing("Resized"),
                        F("tool:speed", "Speed…", "faster or slower", c).Doing("Speed changed"),
                        F("tool:mute", "Mute", "remove sound", c).Doing("Muted"),
                        F("tool:rotate", "Rotate", "90° clockwise", c).Doing("Rotated"),
                        F("tool:frame", "Snapshot", "still frame", c).Doing("Frame saved")));
                    l.Add(F("mp4", "MP4", "H.264", c));
                    l.Add(F("webm", "WEBM", "web", c));
                    l.Add(F("mov", "MOV", "quicktime", c));
                    l.Add(F("mkv", "MKV", "matroska", c));
                    l.Add(F("gif", "GIF", "animation", c));
                    l.Add(F("mp3", "MP3", "audio only", c));
                    l.Add(Menu("more", "More", "other formats", c,
                        F("mp4:hevc", "HEVC", "H.265 MP4", c),
                        F("mp4:av1", "AV1", "AV1 MP4", c),
                        F("avi", "AVI", "legacy", c),
                        F("wmv", "WMV", "windows", c),
                        F("m4v", "M4V", "Apple", c),
                        F("mpg", "MPG", "MPEG-2", c),
                        F("ogv", "OGV", "Theora", c),
                        F("flv", "FLV", "Flash", c)));
                    break;
                }
                case Kind.Document:
                case Kind.Pdf:
                case Kind.Text:
                    l.Add(F("pdf", "PDF", "fixed layout", DocC));
                    l.Add(F("docx", "DOCX", "Word", DocC));
                    l.Add(F("doc", "DOC", "Word 97", DocC));
                    l.Add(F("rtf", "RTF", "rich text", DocC));
                    l.Add(F("odt", "ODT", "OpenDoc", DocC));
                    l.Add(F("txt", "TXT", "plain text", DocC));
                    l.Add(F("html", "HTML", "web page", DocC));
                    break;
                case Kind.Sheet:
                    l.Add(F("xlsx", "XLSX", "Excel", SheetC));
                    l.Add(F("csv", "CSV", "UTF-8", SheetC));
                    l.Add(F("pdf", "PDF", "print", SheetC));
                    l.Add(F("xls", "XLS", "Excel 97", SheetC));
                    l.Add(F("ods", "ODS", "OpenDoc", SheetC));
                    break;
                case Kind.Slides:
                    l.Add(F("pdf", "PDF", "handout", SlideC));
                    l.Add(F("pptx", "PPTX", "PowerPoint", SlideC));
                    l.Add(F("ppt", "PPT", "PPT 97", SlideC));
                    l.Add(F("odp", "ODP", "OpenDoc", SlideC));
                    l.Add(F("png", "PNG", "slide images", SlideC));
                    break;
            }
            return l;
        }

        static IEnumerable<FormatDef> Flatten(IEnumerable<FormatDef> items)
        {
            foreach (var i in items)
            {
                if (i.IsMenu) { foreach (var c in Flatten(i.Children)) yield return c; }
                else yield return i;
            }
        }

        static List<FormatDef> WithoutExt(List<FormatDef> items, string ext)
        {
            var r = new List<FormatDef>();
            foreach (var i in items)
            {
                if (i.IsMenu)
                {
                    var kids = WithoutExt(i.Children, ext);
                    if (kids.Count > 0) { var m = new FormatDef(i.Ext, i.Label, i.Hint, i.Accent) { Children = kids }; r.Add(m); }
                }
                else if (i.Ext != ext) r.Add(i);
            }
            return r;
        }

        /// <summary>
        /// The wheel for a set of files. Same kind: the full wheel (with sub-wheels), minus formats they already are.
        /// Mixed kinds: only plain formats every file supports.
        /// </summary>
        public static List<FormatDef> TargetsFor(IList<string> files)
        {
            if (files.Count == 0) return new List<FormatDef>();
            var kinds = files.Select(KindOf).Select(k => k == Kind.Pdf || k == Kind.Text ? Kind.Document : k).Distinct().ToList();
            var exts = files.Select(NormExt).Distinct().ToList();

            if (kinds.Count == 1)
            {
                var wheel = TargetsFor(KindOf(files[0]));
                if (exts.Count == 1) wheel = WithoutExt(wheel, exts[0]);
                return wheel.Take(8).ToList();
            }

            List<FormatDef> result = null;
            foreach (var k in kinds)
            {
                var plain = Flatten(TargetsFor(k)).Where(f => f.IsPlainFormat).ToList();
                result = result == null ? plain : result.Where(a => plain.Any(b => b.Ext == a.Ext)).ToList();
            }
            return (result ?? new List<FormatDef>()).Take(8).ToList();
        }
    }
}
