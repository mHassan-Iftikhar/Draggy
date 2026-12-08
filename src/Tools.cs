using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Draggy
{
    /// <summary>Media facts read from ffmpeg's banner.</summary>
    public class MediaInfo
    {
        public double Duration;
        public bool HasVideo, HasAudio;
        public int Width, Height;
    }

    /// <summary>One-drop tools from the "Tools ›" sub-wheel. Outputs are new files; sources are never touched.</summary>
    public static class Tools
    {
        // =====================================================================
        // Images
        // =====================================================================

        /// <summary>Splits "resize?mode=fit&size=1920" into the tool name and its options.</summary>
        public static string ParseTool(string tool, out Dictionary<string, string> opt)
        {
            opt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int q = tool.IndexOf('?');
            if (q < 0) return tool;
            foreach (var part in tool.Substring(q + 1).Split('&'))
            {
                int e = part.IndexOf('=');
                if (e > 0) opt[part.Substring(0, e)] = Uri.UnescapeDataString(part.Substring(e + 1));
            }
            return tool.Substring(0, q);
        }

        static string Get(Dictionary<string, string> o, string k, string def) { string v; return o.TryGetValue(k, out v) && v.Length > 0 ? v : def; }
        static int GetInt(Dictionary<string, string> o, string k, int def) { int v; return int.TryParse(Get(o, k, ""), out v) ? v : def; }
        static double GetNum(Dictionary<string, string> o, string k, double def) { double v; return double.TryParse(Get(o, k, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : def; }

        public static string Image(string src, string toolSpec)
        {
            Dictionary<string, string> o;
            string tool = ParseTool(toolSpec, out o);
            BitmapSource img = Converter.ReadImage(src);
            string srcExt = Formats.NormExt(src);
            bool alpha = Converter.HasAlpha(img);
            string ext = Converter.WritableImage.Contains(srcExt) ? srcExt : (alpha ? "png" : "jpg");
            string suffix;
            int quality = 92;

            switch (tool)
            {
                case "compress":
                {
                    int max = GetInt(o, "max", 2560);
                    if (max > 0) img = FitWithin(img, max);
                    quality = GetInt(o, "q", 78);
                    string fmt = Get(o, "fmt", "auto");
                    if (fmt == "auto") ext = alpha ? "webp" : (srcExt == "webp" || srcExt == "avif" ? srcExt : "jpg");
                    else if (fmt == "same") ext = srcExt == "png" || srcExt == "jpg" || srcExt == "webp" || srcExt == "avif" ? srcExt : "jpg";
                    else ext = fmt;
                    suffix = " (compressed)";
                    break;
                }
                case "resize":
                {
                    string mode = Get(o, "mode", "pct");
                    if (mode == "pct")
                    {
                        double pct = GetNum(o, "pct", 50);
                        img = Scale(img, pct / 100);
                        suffix = " (" + Tools.N(pct) + "%)";
                    }
                    else if (mode == "long")
                    {
                        int l = GetInt(o, "px", 1920);
                        double k = (double)l / Math.Max(img.PixelWidth, img.PixelHeight);
                        img = Scale(img, k);
                        suffix = " (" + img.PixelWidth + "x" + img.PixelHeight + ")";
                    }
                    else
                    {
                        int w = Math.Max(1, GetInt(o, "w", 1080)), h = Math.Max(1, GetInt(o, "h", 1080));
                        img = ExactSize(img, w, h, Get(o, "fit", "fill"));
                        suffix = " (" + w + "x" + h + ")";
                        if (Get(o, "fit", "fill") == "pad" && !Converter.WritableImage.Contains(ext)) ext = "png";
                    }
                    break;
                }
                case "rotate":
                    img = new TransformedBitmap(img, new RotateTransform(GetInt(o, "deg", 90)));
                    suffix = " (rotated)";
                    break;
                case "flip":
                    img = new TransformedBitmap(img, new ScaleTransform(-1, 1));
                    suffix = " (flipped)";
                    break;
                case "square":
                    img = ExactSize(img, Math.Min(img.PixelWidth, img.PixelHeight), Math.Min(img.PixelWidth, img.PixelHeight), "fill");
                    suffix = " (square)";
                    break;
                case "bw":
                    img = Pixels.Apply(img, new Adjust { Saturation = -100 });
                    suffix = " (b&w)";
                    break;
                case "enhance":
                    img = Pixels.AutoEnhance(img);
                    suffix = " (enhanced)";
                    break;
                default: throw new NotSupportedException("Unknown tool " + tool);
            }

            string outPath = Converter.UniquePath(src, ext, suffix);
            Converter.WriteImage(img, ext, outPath, quality);

            // Compressing must never make the file bigger
            if (tool == "compress")
            {
                long before = new FileInfo(src).Length, after = new FileInfo(outPath).Length;
                if (after >= before)
                {
                    File.Delete(outPath);
                    throw new InvalidOperationException("already as small as it gets");
                }
            }
            return outPath;
        }

        /// <summary>
        /// Exactly w×h pixels. fill = scale and crop the centre (no bars), pad = fit inside with transparent bars,
        /// stretch = ignore the proportions.
        /// </summary>
        public static BitmapSource ExactSize(BitmapSource img, int w, int h, string fit)
        {
            double W = img.PixelWidth, H = img.PixelHeight;
            Rect dest;
            if (fit == "stretch") dest = new Rect(0, 0, w, h);
            else
            {
                double k = fit == "pad" ? Math.Min(w / W, h / H) : Math.Max(w / W, h / H);
                double dw = W * k, dh = H * k;
                dest = new Rect((w - dw) / 2, (h - dh) / 2, dw, dh);
            }
            var dv = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
            using (var dc = dv.RenderOpen())
            {
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
                dc.DrawImage(img, dest);
                dc.Pop();
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }
        public static BitmapSource FitWithin(BitmapSource img, int maxEdge)
        {
            int l = Math.Max(img.PixelWidth, img.PixelHeight);
            return l <= maxEdge ? img : Scale(img, (double)maxEdge / l);
        }

        public static BitmapSource Scale(BitmapSource img, double k)
        {
            int w = Math.Max(1, (int)Math.Round(img.PixelWidth * k)), h = Math.Max(1, (int)Math.Round(img.PixelHeight * k));
            var dv = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
            using (var dc = dv.RenderOpen()) dc.DrawImage(img, new Rect(0, 0, w, h));
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        // =====================================================================
        // Audio & video (ffmpeg)
        // =====================================================================

        static readonly string[] AudioOut = { "mp3", "wav", "flac", "m4a", "ogg", "opus", "wma" };
        static readonly string[] VideoOut = { "mp4", "webm", "mov", "mkv", "avi", "wmv", "m4v", "mpg", "ogv", "flv" };

        public static string Atempo(double s)
        {
            var f = new List<string>();
            while (s > 2.0) { f.Add("atempo=2.0"); s /= 2; }
            while (s < 0.5) { f.Add("atempo=0.5"); s /= 0.5; }
            f.Add("atempo=" + N(s));
            return string.Join(",", f);
        }

        static string ShortSide(int h) { return "scale='if(gte(iw,ih),-2," + h + ")':'if(gte(iw,ih)," + h + ",-2)':flags=lanczos"; }

        public static string Media(string src, string toolSpec, Kind kind)
        {
            Dictionary<string, string> o;
            string tool = ParseTool(toolSpec, out o);
            string srcExt = Formats.NormExt(src);
            var info = Probe(src);
            string ext, suffix, args, pre = "";

            if (kind == Kind.Audio)
            {
                ext = AudioOut.Contains(srcExt) ? srcExt : "m4a";
                string codec = Converter.CodecArgs(ext);
                switch (tool)
                {
                    case "compress":
                    {
                        int br = GetInt(o, "br", 128);
                        ext = Get(o, "fmt", "mp3"); suffix = " (compressed)";
                        string enc = ext == "m4a" ? "aac" : ext == "opus" ? "libopus" : "libmp3lame";
                        args = "-vn -c:a " + enc + " -b:a " + br + "k" + (ext == "m4a" ? " -movflags +faststart" : "");
                        break;
                    }
                    case "normalize": suffix = " (normalized)"; args = "-af loudnorm=I=-16:TP=-1.5:LRA=11 -ar 48000 " + codec; break;
                    case "mono": suffix = " (mono)"; args = "-ac 1 " + codec; break;
                    case "fade":
                    {
                        double d = Math.Min(2.0, info.Duration / 4);
                        suffix = " (faded)";
                        args = "-af \"afade=t=in:d=" + N(d) + ",afade=t=out:st=" + N(Math.Max(0, info.Duration - d)) + ":d=" + N(d) + "\" " + codec;
                        break;
                    }
                    case "silence":
                        suffix = " (trimmed)";
                        args = "-af \"silenceremove=start_periods=1:start_threshold=-50dB:start_silence=0.1,areverse,silenceremove=start_periods=1:start_threshold=-50dB:start_silence=0.1,areverse\" " + codec;
                        break;
                    case "speed":
                    {
                        double x = GetNum(o, "x", 1.25);
                        suffix = " (" + N(x) + "x)"; args = "-af " + Atempo(x) + " " + codec; break;
                    }
                    case "ringtone":
                    {
                        double len = Math.Min(30, info.Duration > 0 ? info.Duration : 30);
                        ext = "m4r"; suffix = "";
                        args = "-t " + N(len) + " -af \"afade=t=out:st=" + N(Math.Max(0, len - 2)) + ":d=2\" " + Converter.CodecArgs("m4r");
                        break;
                    }
                    default: throw new NotSupportedException("Unknown tool " + tool);
                }
            }
            else
            {
                ext = VideoOut.Contains(srcExt) ? srcExt : "mp4";
                string codec = Converter.CodecArgs(ext);
                switch (tool)
                {
                    case "compress":
                    {
                        int crf = GetInt(o, "crf", 28), h = GetInt(o, "h", 1080);
                        bool hevc = Get(o, "codec", "h264") == "hevc";
                        ext = "mp4"; suffix = " (compressed)";
                        int shortSide = Math.Min(info.Width, info.Height);
                        string vf = h > 0 && shortSide > h ? "-vf \"" + ShortSide(h) + "\" " : "";
                        args = vf + (hevc ? "-c:v libx265 -tag:v hvc1 -crf " + (crf + 2) : "-c:v libx264 -crf " + crf) +
                               " -preset slow -pix_fmt yuv420p" + (info.HasAudio ? " -c:a aac -b:a 128k" : " -an") + " -movflags +faststart";
                        break;
                    }
                    case "resize":
                    {
                        int h = GetInt(o, "h", 720);
                        suffix = " (" + h + "p)";
                        args = "-vf \"" + ShortSide(h) + "\" " + codec;
                        break;
                    }
                    case "mute": suffix = " (muted)"; args = "-map 0:v -c:v copy -an"; break;
                    case "rotate": suffix = " (rotated)"; args = "-vf transpose=1 -metadata:s:v rotate=0 " + codec; break;
                    case "720p":
                        suffix = " (720p)";
                        args = "-vf \"scale='if(gte(iw,ih),-2,720)':'if(gte(iw,ih),720,-2)'\" " + codec;
                        break;
                    case "speed":
                    {
                        double x = GetNum(o, "x", 2);
                        suffix = " (" + N(x) + "x)";
                        args = info.HasAudio ? "-filter_complex \"[0:v]setpts=PTS/" + N(x) + "[v];[0:a]" + Atempo(x) + "[a]\" -map \"[v]\" -map \"[a]\" " + codec
                                             : "-vf setpts=PTS/" + N(x) + " -an " + codec;
                        break;
                    }
                    case "frame":
                        ext = "png"; suffix = " (frame)";
                        pre = "-ss " + N(info.Duration > 0 ? info.Duration / 2 : 0);
                        args = "-frames:v 1 -update 1";
                        break;
                    case "audio":
                        if (!info.HasAudio) throw new InvalidOperationException("this video has no sound");
                        ext = "m4a"; suffix = ""; args = "-vn -c:a aac -b:a 192k";
                        break;
                    default: throw new NotSupportedException("Unknown tool " + tool);
                }
            }

            string outPath = Converter.UniquePath(src, ext, suffix);
            Converter.RunFfmpeg(pre, src, outPath, args, null, 0);

            if (tool == "compress" && new FileInfo(outPath).Length >= new FileInfo(src).Length)
            {
                File.Delete(outPath);
                throw new InvalidOperationException("already as small as it gets");
            }
            return outPath;
        }

        public static string N(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        /// <summary>Reads duration, streams and size from `ffmpeg -i` output.</summary>
        public static MediaInfo Probe(string src)
        {
            var info = new MediaInfo();
            string exe = Converter.FindFfmpeg();
            if (exe == null) throw new InvalidOperationException("ffmpeg not found. Install it with:  winget install Gyan.FFmpeg");
            var psi = new System.Diagnostics.ProcessStartInfo(exe, "-hide_banner -nostdin -i \"" + src + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true
            };
            string text;
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                p.OutputDataReceived += delegate { };
                p.BeginOutputReadLine();
                text = p.StandardError.ReadToEnd();
                p.WaitForExit();
            }
            var m = Regex.Match(text, @"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
            if (m.Success)
                info.Duration = int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
            foreach (Match s in Regex.Matches(text, @"Stream #[^\n]*?: (Video|Audio): ([^\n]*)"))
            {
                if (s.Groups[1].Value == "Audio") { info.HasAudio = true; continue; }
                if (s.Groups[2].Value.Contains("attached pic")) continue;   // cover art
                info.HasVideo = true;
                var wh = Regex.Match(s.Groups[2].Value, @"\b(\d{2,5})x(\d{2,5})\b");
                if (wh.Success && info.Width == 0) { info.Width = int.Parse(wh.Groups[1].Value); info.Height = int.Parse(wh.Groups[2].Value); }
            }
            var rot = Regex.Match(text, @"(?:rotate\s*:\s*|rotation of\s*)(-?\d+(?:\.\d+)?)");
            if (rot.Success)
            {
                int deg = (int)Math.Round(Math.Abs(double.Parse(rot.Groups[1].Value, CultureInfo.InvariantCulture))) % 180;
                if (deg == 90) { int w = info.Width; info.Width = info.Height; info.Height = w; }   // ffmpeg auto-rotates when decoding
            }
            return info;
        }
    }

    /// <summary>Colour adjustments, all in -100..100 (0 = unchanged). Hue in degrees.</summary>
    public class Adjust
    {
        public double Brightness, Contrast, Saturation, Warmth, Tint, Hue, Exposure, Vignette;
        public string Filter = "none";   // none, bw, sepia, vivid, fade, invert, cool, warm
        public bool IsIdentity
        {
            get { return Brightness == 0 && Contrast == 0 && Saturation == 0 && Warmth == 0 && Tint == 0 && Hue == 0 && Exposure == 0 && Vignette == 0 && Filter == "none"; }
        }
    }

    /// <summary>Per-pixel colour operations on BGRA buffers.</summary>
    public static class Pixels
    {
        public static byte[] Read(BitmapSource s, out int w, out int h)
        {
            var b = s.Format == PixelFormats.Bgra32 ? s : new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
            w = b.PixelWidth; h = b.PixelHeight;
            var px = new byte[w * h * 4];
            b.CopyPixels(px, w * 4, 0);
            return px;
        }

        public static BitmapSource Make(byte[] px, int w, int h)
        {
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            bmp.Freeze();
            return bmp;
        }

        public static BitmapSource Apply(BitmapSource s, Adjust a)
        {
            if (a.IsIdentity) return s;
            int w, h;
            var px = Read(s, out w, out h);
            Apply(px, w, h, a);
            return Make(px, w, h);
        }

        /// <summary>Applies the adjustments in place. Uses a 3-channel LUT for the tone part, then per-pixel colour.</summary>
        public static void Apply(byte[] px, int w, int h, Adjust a)
        {
            // Tone curve: exposure, brightness, contrast
            var lut = new byte[256];
            double exp = Math.Pow(2, a.Exposure / 50.0);
            double con = a.Contrast >= 0 ? 1 + a.Contrast / 50.0 : 1 + a.Contrast / 100.0;
            double bri = a.Brightness / 100.0 * 0.5;
            for (int i = 0; i < 256; i++)
            {
                double v = i / 255.0 * exp;
                v = v + bri;
                v = (v - 0.5) * con + 0.5;
                lut[i] = Clamp(v * 255);
            }
            double sat = 1 + a.Saturation / 100.0;
            double warm = a.Warmth / 100.0 * 40, tint = a.Tint / 100.0 * 30;
            bool hue = a.Hue != 0;
            double hc = Math.Cos(a.Hue * Math.PI / 180), hs = Math.Sin(a.Hue * Math.PI / 180);
            // hue rotation matrix (luminance preserving)
            double m00 = .213 + hc * .787 - hs * .213, m01 = .715 - hc * .715 - hs * .715, m02 = .072 - hc * .072 + hs * .928;
            double m10 = .213 - hc * .213 + hs * .143, m11 = .715 + hc * .285 + hs * .140, m12 = .072 - hc * .072 - hs * .283;
            double m20 = .213 - hc * .213 - hs * .787, m21 = .715 - hc * .715 + hs * .715, m22 = .072 + hc * .928 + hs * .072;
            string f = a.Filter ?? "none";
            double cx = w / 2.0, cy = h / 2.0, maxd = Math.Sqrt(cx * cx + cy * cy), vig = a.Vignette / 100.0;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    double b = lut[px[i]], g = lut[px[i + 1]], r = lut[px[i + 2]];

                    if (hue)
                    {
                        double nr = r * m00 + g * m01 + b * m02, ng = r * m10 + g * m11 + b * m12, nb = r * m20 + g * m21 + b * m22;
                        r = nr; g = ng; b = nb;
                    }
                    if (sat != 1)
                    {
                        double l = 0.299 * r + 0.587 * g + 0.114 * b;
                        r = l + (r - l) * sat; g = l + (g - l) * sat; b = l + (b - l) * sat;
                    }
                    if (warm != 0) { r += warm; b -= warm; }
                    if (tint != 0) { g -= tint; r += tint * 0.5; b += tint * 0.5; }

                    switch (f)
                    {
                        case "bw": { double l = 0.299 * r + 0.587 * g + 0.114 * b; r = g = b = l; break; }
                        case "sepia":
                        {
                            double nr = r * .393 + g * .769 + b * .189, ng = r * .349 + g * .686 + b * .168, nb = r * .272 + g * .534 + b * .131;
                            r = nr; g = ng; b = nb; break;
                        }
                        case "vivid":
                        {
                            double l = 0.299 * r + 0.587 * g + 0.114 * b;
                            r = l + (r - l) * 1.45; g = l + (g - l) * 1.45; b = l + (b - l) * 1.45;
                            r = (r - 128) * 1.1 + 128; g = (g - 128) * 1.1 + 128; b = (b - 128) * 1.1 + 128; break;
                        }
                        case "fade":
                        {
                            double l = 0.299 * r + 0.587 * g + 0.114 * b;
                            r = 30 + (l + (r - l) * 0.7) * 0.82; g = 28 + (l + (g - l) * 0.7) * 0.82; b = 34 + (l + (b - l) * 0.7) * 0.82; break;
                        }
                        case "invert": r = 255 - r; g = 255 - g; b = 255 - b; break;
                        case "cool": r -= 14; b += 18; g += 2; break;
                        case "warm": r += 18; g += 6; b -= 16; break;
                        case "noir":
                        {
                            double l = 0.299 * r + 0.587 * g + 0.114 * b;
                            l = (l - 128) * 1.45 + 128; r = g = b = l; break;
                        }
                    }
                    if (vig != 0)
                    {
                        double dx = x - cx, dy = y - cy;
                        double d = Math.Sqrt(dx * dx + dy * dy) / maxd;
                        double k = 1 - vig * Math.Max(0, d - 0.35) * 1.4;
                        r *= k; g *= k; b *= k;
                    }
                    px[i] = Clamp(b); px[i + 1] = Clamp(g); px[i + 2] = Clamp(r);
                }
            }
        }

        /// <summary>Auto levels (0.5% clip per channel) plus a small saturation lift.</summary>
        public static BitmapSource AutoEnhance(BitmapSource s)
        {
            int w, h;
            var px = Read(s, out w, out h);
            var hist = new int[3, 256];
            int n = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                if (px[i + 3] < 16) continue;
                hist[0, px[i]]++; hist[1, px[i + 1]]++; hist[2, px[i + 2]]++; n++;
            }
            if (n == 0) return s;
            var lo = new int[3]; var hi = new int[3];
            int clip = Math.Max(1, n / 200);
            for (int c = 0; c < 3; c++)
            {
                int acc = 0; lo[c] = 0;
                for (int v = 0; v < 256; v++) { acc += hist[c, v]; if (acc > clip) { lo[c] = v; break; } }
                acc = 0; hi[c] = 255;
                for (int v = 255; v >= 0; v--) { acc += hist[c, v]; if (acc > clip) { hi[c] = v; break; } }
                if (hi[c] - lo[c] < 32) { lo[c] = 0; hi[c] = 255; }   // flat image: leave it
            }
            var luts = new byte[3][];
            for (int c = 0; c < 3; c++)
            {
                luts[c] = new byte[256];
                for (int v = 0; v < 256; v++) luts[c][v] = Clamp((v - lo[c]) * 255.0 / (hi[c] - lo[c]));
            }
            for (int i = 0; i < px.Length; i += 4)
            {
                double b = luts[0][px[i]], g = luts[1][px[i + 1]], r = luts[2][px[i + 2]];
                double l = 0.299 * r + 0.587 * g + 0.114 * b;
                const double k = 1.12;
                px[i] = Clamp(l + (b - l) * k); px[i + 1] = Clamp(l + (g - l) * k); px[i + 2] = Clamp(l + (r - l) * k);
            }
            return Make(px, w, h);
        }

        public static byte Clamp(double v) { return v <= 0 ? (byte)0 : v >= 255 ? (byte)255 : (byte)(v + 0.5); }
    }
}
