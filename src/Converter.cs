using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Draggy
{
    public class JobResult
    {
        public FormatDef Format;
        public List<string> Outputs = new List<string>();
        public List<string> Errors = new List<string>();
        public long BytesIn, BytesOut;      // for "Compress": shows the saving
    }

    /// <summary>Converts files. Every output is written next to the source with a unique name; sources are never modified.</summary>
    public static class Converter
    {
        /// <summary>Runs a conversion job on its own STA thread (needed for WPF imaging and Office COM).</summary>
        /// <summary>Folder outputs go to on the current job thread; null = next to each source file.</summary>
        [ThreadStatic] public static string OutDir;

        public static void RunJob(string[] files, FormatDef fmt, string outDir, Action<JobResult> done)
        {
            var t = new Thread(delegate ()
            {
                OutDir = outDir;
                var res = new JobResult { Format = fmt };
                using (var office = new OfficeSession())
                {
                    foreach (var f in files)
                    {
                        try
                        {
                            string o = ConvertOne(f, fmt.Ext, office);
                            res.Outputs.Add(o);
                            try { res.BytesIn += new FileInfo(f).Length; if (File.Exists(o)) res.BytesOut += new FileInfo(o).Length; } catch { }
                        }
                        catch (Exception ex)
                        {
                            var inner = ex is System.Reflection.TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                            res.Errors.Add(Path.GetFileName(f) + ": " + inner.Message);
                        }
                    }
                }
                if (fmt.Ext == Ai.RemoveBgExt) try { Ai.Release(); } catch { }
                done(res);
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        public static string ConvertOne(string src, string target, OfficeSession office)
        {
            if (!File.Exists(src)) throw new FileNotFoundException("File not found");
            Kind k = Formats.KindOf(src);
            if (target == "edit") throw new NotSupportedException("The editor opens in its own window");
            switch (k)
            {
                case Kind.Image: return target.StartsWith("tool:") ? Tools.Image(src, target.Substring(5)) : ConvertImage(src, target);
                case Kind.Audio:
                case Kind.Video: return target.StartsWith("tool:") ? Tools.Media(src, target.Substring(5), k) : Ffmpeg(src, target, k);
                case Kind.Document:
                case Kind.Pdf:
                case Kind.Text: return office.Word(src, target);
                case Kind.Sheet: return office.Excel(src, target);
                case Kind.Slides: return office.PowerPoint(src, target);
                default: throw new NotSupportedException("Unsupported file type");
            }
        }

        public static string UniquePath(string src, string ext) { return UniquePath(src, ext, ""); }

        public static string UniquePath(string src, string ext, string suffix)
        {
            string dir = string.IsNullOrEmpty(OutDir) ? Path.GetDirectoryName(src) : OutDir;
            string name = Path.GetFileNameWithoutExtension(src) + suffix;
            string p = Path.Combine(dir, name + "." + ext);
            for (int i = 1; File.Exists(p) || Directory.Exists(p); i++)
                p = Path.Combine(dir, name + " (" + i + ")." + ext);
            return p;
        }

        // =====================================================================
        // Images (Windows Imaging Component via WPF; ffmpeg for WEBP / exotic sources)
        // =====================================================================

        static string ConvertImage(string src, string target)
        {
            string srcExt = Formats.NormExt(src);
            bool removeBg = target == Ai.RemoveBgExt;
            string outPath = removeBg ? UniquePath(src, "png", " (no bg)") : UniquePath(src, target);

            if (target == "webp" && srcExt != "svg")
            {
                // ffmpeg keeps GIF animation when making WEBP
                RunFfmpeg(src, outPath, srcExt == "gif" ? "-c:v libwebp -quality 90 -loop 0" : "-c:v libwebp -quality 90 -frames:v 1");
                return outPath;
            }

            BitmapSource img = ReadImage(src);
            if (removeBg) { Save(new PngBitmapEncoder(), Ai.RemoveBackground(img), outPath); return outPath; }
            WriteImage(img, target, outPath, 92);
            return outPath;
        }

        /// <summary>Decodes any supported image (WIC first, ffmpeg for formats Windows has no codec for), EXIF-rotated.</summary>
        public static BitmapSource ReadImage(string src)
        {
            if (Formats.NormExt(src) == "svg") return Svg.Render(src);
            try { return LoadImage(src); }
            catch
            {
                // No WIC codec (e.g. AVIF/HEIC/JXL/TGA without the Store extensions): let ffmpeg decode it.
                string tmp = TempNear(src, "png");
                try
                {
                    RunFfmpeg(src, tmp, "-frames:v 1");
                    return LoadImage(tmp);
                }
                finally { try { File.Delete(tmp); } catch { } }
            }
        }

        public static string TempNear(string src, string ext)
        {
            string dir = Path.GetDirectoryName(src);
            return Path.Combine(dir, "~draggy-" + Guid.NewGuid().ToString("N") + "." + ext);
        }

        /// <summary>Formats an edited image can be saved back to without losing its type.</summary>
        public static readonly string[] WritableImage = { "png", "jpg", "webp", "avif", "bmp", "tiff", "gif", "jxl", "tga" };

        /// <summary>Encodes an image to any supported target. quality 1-100 for lossy formats.</summary>
        public static void WriteImage(BitmapSource img, string target, string outPath, int quality)
        {
            switch (target)
            {
                case "png": Save(new PngBitmapEncoder(), ToBgra(img), outPath); return;
                case "tiff": Save(new TiffBitmapEncoder { Compression = TiffCompressOption.Lzw }, ToBgra(img), outPath); return;
                case "gif": Save(new GifBitmapEncoder(), ToBgra(img), outPath); return;
                case "bmp": Save(new BmpBitmapEncoder(), Flatten(img), outPath); return;
                case "jpg": Save(new JpegBitmapEncoder { QualityLevel = quality }, Flatten(img), outPath); return;
                case "ico": WriteIco(img, outPath); return;
                case "pdf": WriteImagePdf(img, outPath); return;
                case "webp": case "avif": case "jxl": case "tga": break;
                default: throw new NotSupportedException("Can't make " + target.ToUpper() + " from an image");
            }
            // ffmpeg encoders: hand them a lossless PNG
            string tmp = TempNear(outPath, "png");
            try
            {
                Save(new PngBitmapEncoder(), target == "avif" ? Flatten(img) : ToBgra(img), tmp);
                string args;
                if (target == "webp") args = "-c:v libwebp -quality " + quality + " -frames:v 1";
                else if (target == "avif")
                {
                    int crf = (int)Math.Round(10 + (100 - quality) * 0.45);
                    args = "-c:v libaom-av1 -still-picture 1 -crf " + crf + " -b:v 0 -cpu-used 6 -pix_fmt yuv420p -frames:v 1";
                }
                else if (target == "jxl")
                {
                    double dist = quality >= 100 ? 0 : Math.Max(0.5, (100 - quality) / 8.0);
                    args = "-c:v libjxl -distance " + dist.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) + " -frames:v 1";
                }
                else args = "-c:v targa -frames:v 1";
                RunFfmpeg(tmp, outPath, args);
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        public static bool HasAlpha(BitmapSource s)
        {
            if (s.Format != PixelFormats.Bgra32 && s.Format != PixelFormats.Pbgra32 && s.Format != PixelFormats.Rgba64
                && s.Format != PixelFormats.Prgba64 && s.Format != PixelFormats.Rgba128Float && s.Format != PixelFormats.Prgba128Float
                && s.Format != PixelFormats.Indexed8 && s.Format != PixelFormats.Indexed4 && s.Format != PixelFormats.Indexed2 && s.Format != PixelFormats.Indexed1)
                return false;
            var b = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
            int stride = b.PixelWidth * 4;
            var px = new byte[stride * b.PixelHeight];
            b.CopyPixels(px, stride, 0);
            for (int i = 3; i < px.Length; i += 4) if (px[i] < 250) return true;
            return false;
        }

        public static BitmapSource LoadImage(string path)
        {
            using (var fs = File.OpenRead(path))
            {
                var dec = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                BitmapFrame frame = dec.Frames[0];
                BitmapSource img = ApplyOrientation(frame);
                img.Freeze();
                return img;
            }
        }

        /// <summary>Rotates/flips according to the EXIF orientation tag (phone photos).</summary>
        static BitmapSource ApplyOrientation(BitmapFrame frame)
        {
            int o = 1;
            try
            {
                var md = frame.Metadata as BitmapMetadata;
                if (md != null && md.ContainsQuery("System.Photo.Orientation"))
                    o = Convert.ToInt32(md.GetQuery("System.Photo.Orientation"));
            }
            catch { }
            if (o <= 1 || o > 8) return frame;
            var tg = new TransformGroup();
            if (o == 2 || o == 4 || o == 5 || o == 7) tg.Children.Add(new ScaleTransform(o == 4 ? 1 : -1, o == 4 ? -1 : 1));
            if (o == 3) tg.Children.Add(new RotateTransform(180));
            if (o == 6 || o == 5) tg.Children.Add(new RotateTransform(90));
            if (o == 8 || o == 7) tg.Children.Add(new RotateTransform(270));
            return new TransformedBitmap(frame, tg);
        }

        public static BitmapSource ToBgra(BitmapSource s)
        {
            if (s.Format == PixelFormats.Bgra32 || s.Format == PixelFormats.Bgr32 || s.Format == PixelFormats.Bgr24 || s.Format == PixelFormats.Pbgra32) return s;
            return new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
        }

        /// <summary>Composites onto white (for formats without transparency) and returns 24-bit RGB.</summary>
        public static BitmapSource Flatten(BitmapSource s)
        {
            int w = s.PixelWidth, h = s.PixelHeight;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                dc.DrawImage(s, new Rect(0, 0, w, h));
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            return new FormatConvertedBitmap(rtb, PixelFormats.Bgr24, null, 0);
        }

        static BitmapSource FitSquare(BitmapSource s, int box)
        {
            double k = Math.Min((double)box / s.PixelWidth, (double)box / s.PixelHeight);
            double w = s.PixelWidth * k, h = s.PixelHeight * k;
            var dv = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
            using (var dc = dv.RenderOpen())
                dc.DrawImage(s, new Rect((box - w) / 2, (box - h) / 2, w, h));
            var rtb = new RenderTargetBitmap(box, box, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            return rtb;
        }

        public static void Save(BitmapEncoder enc, BitmapSource img, string path)
        {
            enc.Frames.Add(BitmapFrame.Create(img));
            using (var fs = File.Create(path)) enc.Save(fs);
        }

        static byte[] Encode(BitmapEncoder enc, BitmapSource img)
        {
            enc.Frames.Add(BitmapFrame.Create(img));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }

        /// <summary>Multi-size .ico with PNG-compressed entries (16 … 256 px).</summary>
        static void WriteIco(BitmapSource img, string path)
        {
            int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
            var pngs = sizes.Select(sz => Encode(new PngBitmapEncoder(), FitSquare(img, sz))).ToList();
            using (var bw = new BinaryWriter(File.Create(path)))
            {
                bw.Write((ushort)0); bw.Write((ushort)1); bw.Write((ushort)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte d = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
                    bw.Write(d); bw.Write(d); bw.Write((byte)0); bw.Write((byte)0);
                    bw.Write((ushort)1); bw.Write((ushort)32);
                    bw.Write((uint)pngs[i].Length); bw.Write((uint)offset);
                    offset += pngs[i].Length;
                }
                foreach (var p in pngs) bw.Write(p);
            }
        }

        /// <summary>Single-page PDF with the image embedded as JPEG, page sized to the image at 96 dpi.</summary>
        static void WriteImagePdf(BitmapSource img, string path)
        {
            byte[] jpg = Encode(new JpegBitmapEncoder { QualityLevel = 92 }, Flatten(img));
            int pw = img.PixelWidth, ph = img.PixelHeight;
            string W = (pw * 72.0 / 96).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            string H = (ph * 72.0 / 96).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            string content = "q " + W + " 0 0 " + H + " 0 0 cm /Im0 Do Q";

            var ms = new MemoryStream();
            var offsets = new List<long>();
            Action<string> w = s => { var b = Encoding.ASCII.GetBytes(s); ms.Write(b, 0, b.Length); };

            w("%PDF-1.4\n");
            offsets.Add(ms.Position); w("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            offsets.Add(ms.Position); w("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
            offsets.Add(ms.Position); w("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + W + " " + H + "] /Resources << /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>\nendobj\n");
            offsets.Add(ms.Position); w("4 0 obj\n<< /Type /XObject /Subtype /Image /Width " + pw + " /Height " + ph + " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " + jpg.Length + " >>\nstream\n");
            ms.Write(jpg, 0, jpg.Length); w("\nendstream\nendobj\n");
            offsets.Add(ms.Position); w("5 0 obj\n<< /Length " + content.Length + " >>\nstream\n" + content + "\nendstream\nendobj\n");
            long xref = ms.Position;
            w("xref\n0 6\n0000000000 65535 f \n");
            foreach (var o in offsets) w(o.ToString("0000000000") + " 00000 n \n");
            w("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
            File.WriteAllBytes(path, ms.ToArray());
        }

        // =====================================================================
        // Audio / video via ffmpeg
        // =====================================================================

        static string Ffmpeg(string src, string target, Kind kind)
        {
            string ext = target, suffix = "";
            int colon = target.IndexOf(':');
            if (colon > 0) { ext = target.Substring(0, colon); suffix = " (" + target.Substring(colon + 1) + ")"; }
            string outPath = UniquePath(src, ext, suffix);
            RunFfmpeg(src, outPath, CodecArgs(target));
            return outPath;
        }

        /// <summary>ffmpeg encoder arguments for a target ("mp4", "mp4:hevc", "mp3"...).</summary>
        public static string CodecArgs(string target)
        {
            string a;
            switch (target)
            {
                case "mp3": a = "-vn -c:a libmp3lame -q:a 2"; break;
                case "wav": a = "-vn -c:a pcm_s16le"; break;
                case "flac": a = "-vn -c:a flac"; break;
                case "m4a": a = "-vn -c:a aac -b:a 192k"; break;
                case "ogg": a = "-vn -c:a libvorbis -q:a 5"; break;
                case "opus": a = "-vn -c:a libopus -b:a 128k"; break;
                case "wma": a = "-vn -c:a wmav2 -b:a 192k"; break;
                case "mp4": a = "-c:v libx264 -crf 20 -preset medium -pix_fmt yuv420p -c:a aac -b:a 192k -movflags +faststart"; break;
                case "mov": a = "-c:v libx264 -crf 20 -preset medium -pix_fmt yuv420p -c:a aac -b:a 192k"; break;
                case "mkv": a = "-c:v libx264 -crf 20 -preset medium -c:a aac -b:a 192k"; break;
                case "webm": a = "-c:v libvpx-vp9 -crf 32 -b:v 0 -row-mt 1 -c:a libopus -b:a 128k"; break;
                case "avi": a = "-c:v mpeg4 -q:v 3 -c:a libmp3lame -q:a 2"; break;
                case "gif": a = "-an -vf \"fps=12,scale='min(640,iw)':-2:flags=lanczos,split[x][y];[x]palettegen[p];[y][p]paletteuse\" -loop 0"; break;
                case "mp4:hevc": a = "-c:v libx265 -crf 26 -preset medium -tag:v hvc1 -pix_fmt yuv420p -c:a aac -b:a 192k -movflags +faststart"; break;
                case "mp4:av1": a = "-c:v libsvtav1 -crf 35 -preset 8 -pix_fmt yuv420p -c:a aac -b:a 192k -movflags +faststart"; break;
                case "m4v": a = "-c:v libx264 -crf 20 -preset medium -pix_fmt yuv420p -c:a aac -b:a 192k -movflags +faststart -f ipod"; break;
                case "wmv": a = "-c:v wmv2 -b:v 6M -c:a wmav2 -b:a 192k"; break;
                case "mpg": a = "-c:v mpeg2video -q:v 3 -pix_fmt yuv420p -c:a mp2 -b:a 192k -f mpeg"; break;
                case "ogv": a = "-c:v libtheora -q:v 7 -c:a libvorbis -q:a 5"; break;
                case "flv": a = "-c:v libx264 -crf 20 -preset medium -pix_fmt yuv420p -c:a aac -b:a 160k -ar 44100"; break;
                case "m4r": a = "-vn -c:a aac -b:a 192k -f ipod"; break;
                default: throw new NotSupportedException("Can't make " + target.ToUpper());
            }
            return a;
        }

        static string ffmpegPath;
        public static string FindFfmpeg()
        {
            if (ffmpegPath != null) return ffmpegPath;
            var dirs = new List<string> { AppDomain.CurrentDomain.BaseDirectory };
            dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'));
            dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Links"));
            foreach (var d in dirs)
            {
                try
                {
                    if (d.Trim().Length == 0) continue;
                    string p = Path.Combine(d.Trim().Trim('"'), "ffmpeg.exe");
                    if (File.Exists(p)) return ffmpegPath = p;
                }
                catch { }
            }
            return null;
        }

        public static void RunFfmpeg(string input, string output, string args) { RunFfmpeg("", input, output, args, null, 0); }

        /// <summary>Runs ffmpeg. pre = options before -i (e.g. -ss). progress (0..1) needs the duration in seconds.</summary>
        public static void RunFfmpeg(string pre, string input, string output, string args, Action<double> progress, double duration)
        {
            string exe = FindFfmpeg();
            if (exe == null) throw new InvalidOperationException("ffmpeg not found. Install it with:  winget install Gyan.FFmpeg");
            string prog = progress != null ? "-progress pipe:1 -nostats " : "";
            var psi = new ProcessStartInfo(exe, "-hide_banner -nostdin -y " + prog + pre + " -i \"" + input + "\" " + args + " \"" + output + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true
            };
            var err = new StringBuilder();
            using (var p = new Process { StartInfo = psi })
            {
                p.ErrorDataReceived += (s, e) => { if (e.Data != null) lock (err) err.AppendLine(e.Data); };
                p.OutputDataReceived += (s, e) =>
                {
                    if (progress == null || e.Data == null || duration <= 0) return;
                    if (e.Data.StartsWith("out_time_us=") || e.Data.StartsWith("out_time_ms="))
                    {
                        long us;
                        if (long.TryParse(e.Data.Substring(e.Data.IndexOf('=') + 1), out us))
                            progress(Math.Max(0, Math.Min(1, us / 1e6 / duration)));
                    }
                };
                p.Start();
                p.BeginErrorReadLine(); p.BeginOutputReadLine();
                p.WaitForExit();
                if (p.ExitCode != 0)
                {
                    try { File.Delete(output); } catch { }
                    var lines = err.ToString().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    throw new InvalidOperationException("ffmpeg failed: " + (lines.Length > 0 ? lines[lines.Length - 1] : "exit code " + p.ExitCode));
                }
            }
        }
    }

    // =====================================================================
    // Office documents: Microsoft Office via COM, LibreOffice as fallback
    // =====================================================================

    public class OfficeSession : IDisposable
    {
        dynamic word, excel, ppt;

        static dynamic Create(string progId)
        {
            Type t = Type.GetTypeFromProgID(progId);
            return t == null ? null : Activator.CreateInstance(t);
        }

        public string Word(string src, string target)
        {
            int fmt;
            switch (target)
            {
                case "pdf": fmt = 17; break;
                case "docx": fmt = 16; break;
                case "doc": fmt = 0; break;
                case "rtf": fmt = 6; break;
                case "odt": fmt = 23; break;
                case "txt": fmt = 2; break;
                case "html": fmt = 10; break;
                default: throw new NotSupportedException("Can't make " + target.ToUpper());
            }
            string outPath = Converter.UniquePath(src, target);
            if (word == null)
            {
                try { word = Create("Word.Application"); } catch { word = null; }
                if (word == null) return LibreOffice(src, target);
                word.Visible = false;
                word.DisplayAlerts = 0;
            }
            dynamic doc;
            if (Formats.NormExt(src) == "md")
                doc = word.Documents.Open(FileName: src, ConfirmConversions: false, ReadOnly: true, AddToRecentFiles: false, Visible: false, Format: 4);
            else
                doc = word.Documents.Open(FileName: src, ConfirmConversions: false, ReadOnly: true, AddToRecentFiles: false, Visible: false);
            try
            {
                if (fmt == 2) doc.SaveAs2(FileName: outPath, FileFormat: fmt, AddToRecentFiles: false, Encoding: 65001);
                else doc.SaveAs2(FileName: outPath, FileFormat: fmt, AddToRecentFiles: false);
            }
            finally { Release(delegate { doc.Close(SaveChanges: 0); }, (object)doc); }
            return outPath;
        }

        public string Excel(string src, string target)
        {
            int fmt;
            switch (target)
            {
                case "xlsx": fmt = 51; break;
                case "xls": fmt = 56; break;
                case "csv": fmt = 62; break;
                case "ods": fmt = 60; break;
                case "pdf": fmt = -1; break;
                default: throw new NotSupportedException("Can't make " + target.ToUpper());
            }
            string outPath = Converter.UniquePath(src, target);
            if (excel == null)
            {
                try { excel = Create("Excel.Application"); } catch { excel = null; }
                if (excel == null) return LibreOffice(src, target);
                excel.Visible = false;
                excel.DisplayAlerts = false;
            }
            dynamic wb = excel.Workbooks.Open(Filename: src, UpdateLinks: 0, ReadOnly: true, AddToMru: false);
            try
            {
                if (fmt == -1) wb.ExportAsFixedFormat(0, outPath);
                else wb.SaveAs(Filename: outPath, FileFormat: fmt, AddToMru: false);
            }
            finally { Release(delegate { wb.Close(SaveChanges: false); }, (object)wb); }
            return outPath;
        }

        public string PowerPoint(string src, string target)
        {
            int fmt;
            switch (target)
            {
                case "pdf": fmt = 32; break;
                case "pptx": fmt = 24; break;
                case "ppt": fmt = 1; break;
                case "odp": fmt = 35; break;
                case "png": fmt = -1; break;
                default: throw new NotSupportedException("Can't make " + target.ToUpper());
            }
            if (ppt == null)
            {
                try { ppt = Create("PowerPoint.Application"); } catch { ppt = null; }
                if (ppt == null) return LibreOffice(src, target);
            }
            // Open(FileName, ReadOnly, Untitled, WithWindow)
            dynamic pres = ppt.Presentations.Open(src, -1, 0, 0);
            try
            {
                if (fmt == -1)
                {
                    // One PNG per slide, in a new folder next to the deck
                    string dir = Converter.UniquePath(src, "slides").Replace(".slides", " slides");
                    Directory.CreateDirectory(dir);
                    int n = pres.Slides.Count;
                    for (int i = 1; i <= n; i++)
                        pres.Slides[i].Export(Path.Combine(dir, "Slide " + i + ".png"), "PNG");
                    return dir;
                }
                string outPath = Converter.UniquePath(src, target);
                pres.SaveAs(outPath, fmt);
                return outPath;
            }
            finally { Release(delegate { pres.Close(); }, (object)pres); }
        }

        /// <summary>Closing an Office object can throw RPC_E_INVALID_OBJECT once the file is saved; the output is fine, so ignore it.</summary>
        static void Release(Action close, object com)
        {
            try { close(); } catch { }
            try { Marshal.FinalReleaseComObject(com); } catch { }
        }

        // ---- LibreOffice fallback (used when MS Office isn't installed) ----

        static string FindSoffice()
        {
            foreach (var root in new[] { Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramFiles(x86)") })
            {
                if (root == null) continue;
                string p = Path.Combine(root, @"LibreOffice\program\soffice.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        static string LibreOffice(string src, string target)
        {
            string exe = FindSoffice();
            if (exe == null) throw new InvalidOperationException("Needs Microsoft Office or LibreOffice to convert documents");
            string tmp = Path.Combine(Path.GetDirectoryName(src), "~draggy-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                string filter = target == "txt" ? "txt:Text (encoded):UTF8" : target == "csv" ? "csv:Text - txt - csv (StarCalc):44,34,76" : target;
                var psi = new ProcessStartInfo(exe, "--headless --convert-to \"" + filter + "\" --outdir \"" + tmp + "\" \"" + src + "\"")
                { UseShellExecute = false, CreateNoWindow = true };
                using (var p = Process.Start(psi)) p.WaitForExit();
                string made = Directory.GetFiles(tmp).FirstOrDefault();
                if (made == null) throw new InvalidOperationException("LibreOffice could not convert this file");
                string outPath = Converter.UniquePath(src, target);
                File.Move(made, outPath);
                return outPath;
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }

        /// <summary>Quit the Office apps we started — but never one the user still has documents open in.</summary>
        public void Dispose()
        {
            try { if (word != null) { if (word.Documents.Count == 0) word.Quit(SaveChanges: 0); Marshal.FinalReleaseComObject(word); } } catch { }
            try { if (excel != null) { if (excel.Workbooks.Count == 0) excel.Quit(); Marshal.FinalReleaseComObject(excel); } } catch { }
            try { if (ppt != null) { if (ppt.Presentations.Count == 0) ppt.Quit(); Marshal.FinalReleaseComObject(ppt); } } catch { }
            word = excel = ppt = null;
        }
    }
}
