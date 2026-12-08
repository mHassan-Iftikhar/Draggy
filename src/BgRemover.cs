using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Draggy
{
    /// <summary>
    /// AI background removal with the IS-Net (DIS, general use) model, run locally via ONNX Runtime.
    /// Pre/post-processing matches rembg's "isnet-general-use" session.
    /// Everything that touches ONNX Runtime lives in this class, so Draggy still runs if the DLLs are missing.
    /// </summary>
    static class BgRemover
    {
        const int N = 1024; // model input size
        static readonly float[] Mean = { 0.485f, 0.456f, 0.406f };
        static readonly object gate = new object();
        static InferenceSession session;

        static string Dir { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static string ModelPath { get { return Path.Combine(Dir, "models", "isnet-general-use.onnx"); } }

        /// <summary>Returns a 32-bit BGRA image whose alpha channel is the predicted foreground mask.</summary>
        public static BitmapSource Remove(BitmapSource img)
        {
            if (!Ai.Available) throw new InvalidOperationException("Background removal model is missing (models\\isnet-general-use.onnx)");

            int w = img.PixelWidth, h = img.PixelHeight;

            // Full-size original pixels (non-premultiplied BGRA).
            var full = new FormatConvertedBitmap(img, PixelFormats.Bgra32, null, 0);
            var px = new byte[w * h * 4];
            full.CopyPixels(px, w * 4, 0);

            // 1. Resize to 1024x1024 (aspect ignored, as the model expects) over white, read RGB.
            var small = Resize(img, N, N, true);
            var sp = new byte[N * N * 4];
            small.CopyPixels(sp, N * 4, 0);

            // 2. Normalise: divide by the image max, subtract mean (std = 1), CHW float tensor.
            int max = 1;
            for (int i = 0; i < sp.Length; i += 4) { max = Math.Max(max, Math.Max(sp[i], Math.Max(sp[i + 1], sp[i + 2]))); }
            var input = new float[3 * N * N];
            int plane = N * N;
            for (int i = 0, p = 0; p < plane; i += 4, p++)
            {
                input[p] = sp[i + 2] / (float)max - Mean[0];             // R
                input[plane + p] = sp[i + 1] / (float)max - Mean[1];     // G
                input[2 * plane + p] = sp[i] / (float)max - Mean[2];     // B
            }

            // 3. Inference.
            float[] pred;
            lock (gate)
            {
                if (session == null)
                {
                    var opts = new SessionOptions { GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL };
                    session = new InferenceSession(ModelPath, opts);
                }
                string inName = session.InputMetadata.Keys.First();
                var tensor = new DenseTensor<float>(input, new[] { 1, 3, N, N });
                using (var results = session.Run(new[] { NamedOnnxValue.CreateFromTensor(inName, tensor) }))
                {
                    var t = results.First().AsTensor<float>();
                    pred = new float[plane];
                    int k = 0;
                    foreach (var v in t) { if (k >= plane) break; pred[k++] = v; }
                }
            }

            // 4. Min-max normalise to a 0..255 mask.
            float mn = pred.Min(), mx = pred.Max();
            float range = Math.Max(mx - mn, 1e-6f);
            var mask = new byte[plane * 4];
            for (int p = 0; p < plane; p++)
            {
                byte a = (byte)Math.Round(Math.Max(0, Math.Min(1, (pred[p] - mn) / range)) * 255);
                mask[p * 4] = mask[p * 4 + 1] = mask[p * 4 + 2] = a;
                mask[p * 4 + 3] = 255;
            }
            var maskSmall = BitmapSource.Create(N, N, 96, 96, PixelFormats.Bgra32, null, mask, N * 4);

            // 5. Scale mask back to the original size and apply it as alpha.
            var maskBig = Resize(maskSmall, w, h, false);
            var mp = new byte[w * h * 4];
            new FormatConvertedBitmap(maskBig, PixelFormats.Bgra32, null, 0).CopyPixels(mp, w * 4, 0);
            for (int i = 0; i < px.Length; i += 4)
                px[i + 3] = (byte)(px[i + 3] * mp[i] / 255);

            var result = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            result.Freeze();
            return result;
        }

        /// <summary>Frees the model (≈200 MB RAM) after a job.</summary>
        public static void Release()
        {
            lock (gate)
            {
                if (session != null) { session.Dispose(); session = null; }
            }
        }

        static BitmapSource Resize(BitmapSource s, int w, int h, bool whiteBackground)
        {
            var dv = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
            using (var dc = dv.RenderOpen())
            {
                if (whiteBackground) dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                dc.DrawImage(s, new Rect(0, 0, w, h));
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            return rtb;
        }
    }
}
