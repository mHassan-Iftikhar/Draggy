// Uninstall.exe: removes Draggy from this PC.
//   - asks Draggy to quit (falls back to ending the process), so the tray icon goes away cleanly
//   - turns off "Start with Windows" (HKCU\...\Run\Draggy) when it points to this copy
//   - deletes only the files Draggy shipped (listed in uninstall.txt) plus its settings.ini and draggy.log
//   - removes the folder last, and only if it is empty, so anything else you saved there is kept
// Converted files live next to your originals and are never touched.
// Usage: Uninstall.exe            (asks first)
//        Uninstall.exe /quiet     (no questions, no messages)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Uninstall Draggy")]
[assembly: System.Reflection.AssemblyProduct("Draggy")]
[assembly: System.Reflection.AssemblyCompany("Hassan Iftikhar")]
[assembly: System.Reflection.AssemblyCopyright("© 2026 Hassan Iftikhar")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace DraggyUninstall
{
    static class Program
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string QuitEventName = "Draggy.Quit.v1";
        const string Manifest = "uninstall.txt";
        static readonly string[] Fallback =
        {
            "Draggy.exe", "Draggy.exe.config", "README.md",
            "Microsoft.ML.OnnxRuntime.dll", "onnxruntime.dll", "onnxruntime_providers_shared.dll",
            "System.Buffers.dll", "System.Memory.dll", "System.Numerics.Vectors.dll", "System.Runtime.CompilerServices.Unsafe.dll",
            @"models\isnet-general-use.onnx"
        };
        static readonly string[] Generated = { "settings.ini", "draggy.log" };

        [STAThread]
        static int Main(string[] args)
        {
            bool quiet = args.Any(a => a.Equals("/quiet", StringComparison.OrdinalIgnoreCase) || a.Equals("-quiet", StringComparison.OrdinalIgnoreCase) || a.Equals("/s", StringComparison.OrdinalIgnoreCase));
            Application.EnableVisualStyles();
            string dir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string self = Process.GetCurrentProcess().MainModule.FileName;

            if (!File.Exists(Path.Combine(dir, "Draggy.exe")) && !File.Exists(Path.Combine(dir, Manifest)))
            {
                if (!quiet) Message("Draggy isn't in this folder, so there is nothing to remove.\n\nRun Uninstall.exe from the Draggy folder.", MessageBoxIcon.Information);
                return 1;
            }

            if (!quiet)
            {
                var answer = MessageBox.Show(
                    "Remove Draggy from this PC?\n\n" +
                    "This closes Draggy, turns off \"Start with Windows\" and deletes the Draggy files in:\n" + dir + "\n\n" +
                    "Files you converted are not touched.",
                    "Uninstall Draggy", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes) return 2;
            }

            CloseDraggy(dir);
            RemoveStartup(dir);
            var failed = DeleteFiles(dir, self);

            if (!quiet)
            {
                if (failed.Count == 0) Message("Draggy has been removed.", MessageBoxIcon.Information);
                else Message("Draggy has been removed, but these files couldn't be deleted (they may be open in another program):\n\n" +
                             string.Join("\n", failed.Take(12)) + "\n\nYou can delete them yourself.", MessageBoxIcon.Warning);
            }
            DeleteSelfLater(self, dir);
            return failed.Count == 0 ? 0 : 3;
        }

        static void Message(string text, MessageBoxIcon icon)
        {
            MessageBox.Show(text, "Uninstall Draggy", MessageBoxButtons.OK, icon);
        }

        static bool Same(string a, string b)
        {
            try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        static List<Process> RunningCopies(string dir)
        {
            var list = new List<Process>();
            foreach (var p in Process.GetProcessesByName("Draggy"))
            {
                try { if (Same(Path.GetDirectoryName(p.MainModule.FileName), dir)) { list.Add(p); continue; } }
                catch { }
                p.Dispose();
            }
            return list;
        }

        static void CloseDraggy(string dir)
        {
            // Polite first: Draggy listens for this event and quits like "Quit" in its tray menu.
            try
            {
                EventWaitHandle quit;
                if (EventWaitHandle.TryOpenExisting(QuitEventName, out quit)) using (quit) quit.Set();
            }
            catch { }
            var deadline = DateTime.Now.AddSeconds(6);
            List<Process> left;
            while ((left = RunningCopies(dir)).Count > 0 && DateTime.Now < deadline)
            {
                foreach (var p in left) p.Dispose();
                Thread.Sleep(200);
            }
            foreach (var p in RunningCopies(dir))
            {
                try { p.Kill(); p.WaitForExit(3000); } catch { }
                p.Dispose();
            }
        }

        static void RemoveStartup(string dir)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    var v = k.GetValue("Draggy") as string;
                    if (v == null) return;
                    string exe = v.Trim().Trim('"');
                    // Only turn it off for this copy (or a copy that no longer exists).
                    if (Same(Path.GetDirectoryName(exe), dir) || !File.Exists(exe)) k.DeleteValue("Draggy", false);
                }
            }
            catch { }
        }

        static List<string> DeleteFiles(string dir, string self)
        {
            var names = new List<string>();
            string manifest = Path.Combine(dir, Manifest);
            try { if (File.Exists(manifest)) names.AddRange(File.ReadAllLines(manifest).Select(l => l.Trim()).Where(l => l.Length > 0)); }
            catch { }
            if (names.Count == 0) names.AddRange(Fallback);
            names.AddRange(Generated);

            var failed = new List<string>();
            var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rel in names.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (Path.IsPathRooted(rel) || rel.Contains("..")) continue;          // never leave the Draggy folder
                string path = Path.Combine(dir, rel);
                if (Same(path, self) || Same(path, manifest)) continue;              // removed last, after this program exits
                string sub = Path.GetDirectoryName(path);
                if (!Same(sub, dir)) folders.Add(sub);
                if (!File.Exists(path)) continue;
                bool ok = false;
                for (int i = 0; i < 15 && !ok; i++)
                {
                    try { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); ok = true; }
                    catch { Thread.Sleep(200); }
                }
                if (!ok) failed.Add(rel);
            }
            // Sub-folders such as models\ go only when nothing else is left in them.
            foreach (var f in folders.OrderByDescending(f => f.Length))
                try { if (Directory.Exists(f) && !Directory.EnumerateFileSystemEntries(f).Any()) Directory.Delete(f); } catch { }
            return failed;
        }

        /// <summary>A running program can't delete itself, so a hidden cmd waits for this one to exit and then cleans up.</summary>
        static void DeleteSelfLater(string self, string dir)
        {
            try
            {
                string cmd = "/d /c ping 127.0.0.1 -n 3 >nul" +
                             " & del /f /q \"" + self + "\"" +
                             " & del /f /q \"" + Path.Combine(dir, Manifest) + "\"" +
                             " & rmdir \"" + dir + "\"";                             // only succeeds when the folder is empty
                Process.Start(new ProcessStartInfo("cmd.exe", cmd)
                {
                    CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = Path.GetTempPath()                                // not inside the folder being removed
                });
            }
            catch { }
        }
    }
}
