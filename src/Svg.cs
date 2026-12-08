using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using System.Windows.Media.Imaging;

namespace Draggy
{
    /// <summary>
    /// Renders SVG files to bitmaps. Windows has no SVG image codec, so this uses Microsoft Edge
    /// (part of Windows 10/11) in headless mode to draw the SVG onto a transparent page.
    /// </summary>
    public static class Svg
    {
        const int MinLongEdge = 1024, MaxLongEdge = 4096;

        public static string FindEdge()
        {
            string[] roots = {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            };
            foreach (var r in roots)
            {
                if (string.IsNullOrEmpty(r)) continue;
                string p = Path.Combine(r, @"Microsoft\Edge\Application\msedge.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        public static BitmapSource Render(string svgPath)
        {
            string edge = FindEdge();
            if (edge == null) throw new InvalidOperationException("SVG needs Microsoft Edge, which wasn't found");

            double w, h; bool hasViewBox;
            ReadSize(svgPath, out w, out h, out hasViewBox);
            double k = 1;
            double longEdge = Math.Max(w, h);
            if (hasViewBox && longEdge < MinLongEdge) k = MinLongEdge / longEdge;   // vector: render crisp
            if (longEdge * k > MaxLongEdge) k = MaxLongEdge / longEdge;
            int pw = Math.Max(1, (int)Math.Round(w * k)), ph = Math.Max(1, (int)Math.Round(h * k));

            string dir = Path.GetDirectoryName(svgPath);
            string work = Path.Combine(dir, "~draggy-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                var di = new DirectoryInfo(work);
                di.Attributes |= FileAttributes.Hidden;
                string html = Path.Combine(work, "page.html");
                string png = Path.Combine(work, "shot.png");
                string uri = new Uri(svgPath).AbsoluteUri;
                File.WriteAllText(html,
                    "<!doctype html><html><head><meta charset=\"utf-8\"><style>html,body{margin:0;padding:0;background:transparent;overflow:hidden}" +
                    "img{display:block;width:" + pw + "px;height:" + ph + "px}</style></head><body><img src=\"" + uri + "\"></body></html>",
                    new UTF8Encoding(false));

                string args = "--headless=new --disable-gpu --no-first-run --no-default-browser-check --disable-extensions" +
                              " --hide-scrollbars --allow-file-access-from-files --default-background-color=00000000" +
                              " --force-device-scale-factor=1 --user-data-dir=\"" + Path.Combine(work, "profile") + "\"" +
                              " --window-size=" + pw + "," + ph +
                              " --screenshot=\"" + png + "\" \"" + new Uri(html).AbsoluteUri + "\"";
                var psi = new ProcessStartInfo(edge, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
                using (var p = Process.Start(psi))
                {
                    p.OutputDataReceived += delegate { }; p.ErrorDataReceived += delegate { };
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    if (!p.WaitForExit(30000)) { try { p.Kill(); } catch { } throw new TimeoutException("SVG rendering timed out"); }
                }
                if (!File.Exists(png)) throw new InvalidOperationException("Couldn't render the SVG");
                return Converter.LoadImage(png);
            }
            finally
            {
                for (int i = 0; i < 5; i++)
                {
                    try { Directory.Delete(work, true); break; }
                    catch { System.Threading.Thread.Sleep(300); }   // Edge may hold files for a moment
                }
            }
        }

        static void ReadSize(string path, out double w, out double h, out bool hasViewBox)
        {
            w = 0; h = 0; hasViewBox = false;
            double vw = 0, vh = 0;
            try
            {
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
                using (var r = XmlReader.Create(path, settings))
                {
                    while (r.Read())
                    {
                        if (r.NodeType != XmlNodeType.Element) continue;
                        w = Length(r.GetAttribute("width"));
                        h = Length(r.GetAttribute("height"));
                        string vb = r.GetAttribute("viewBox");
                        if (vb != null)
                        {
                            var parts = vb.Split(new[] { ' ', ',', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                            if (parts.Length == 4 &&
                                double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out vw) &&
                                double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out vh) && vw > 0 && vh > 0)
                                hasViewBox = true;
                        }
                        break;   // root element only
                    }
                }
            }
            catch { }
            if (w <= 0 && h <= 0) { w = hasViewBox ? vw : 512; h = hasViewBox ? vh : 512; }
            else if (w <= 0) w = hasViewBox ? h * vw / vh : h;
            else if (h <= 0) h = hasViewBox ? w * vh / vw : w;
        }

        /// <summary>SVG length to px ("120", "120px", "2in", "50mm"); percentages count as unknown.</summary>
        static double Length(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return 0;
            s = s.Trim().ToLowerInvariant();
            if (s.EndsWith("%")) return 0;
            double mul = 1;
            string[] units = { "px", "pt", "pc", "mm", "cm", "in", "em" };
            double[] factors = { 1, 96.0 / 72, 16, 96 / 25.4, 96 / 2.54, 96, 16 };
            for (int i = 0; i < units.Length; i++)
                if (s.EndsWith(units[i])) { mul = factors[i]; s = s.Substring(0, s.Length - 2); break; }
            double v;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v * mul : 0;
        }
    }
}
