using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;

namespace Draggy
{
    /// <summary>
    /// Thin, ONNX-free front for <see cref="BgRemover"/>. Calls go through NoInlining methods so the
    /// ONNX Runtime assemblies load only when background removal is actually used.
    /// </summary>
    static class Ai
    {
        public const string RemoveBgExt = "nobg";

        public static bool Available
        {
            get
            {
                string d = AppDomain.CurrentDomain.BaseDirectory;
                return File.Exists(Path.Combine(d, "models", "isnet-general-use.onnx"))
                    && File.Exists(Path.Combine(d, "onnxruntime.dll"))
                    && File.Exists(Path.Combine(d, "Microsoft.ML.OnnxRuntime.dll"));
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static BitmapSource RemoveBackground(BitmapSource img) { return BgRemover.Remove(img); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Release() { BgRemover.Release(); }
    }
}
