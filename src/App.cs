using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Draggy")]
[assembly: System.Reflection.AssemblyProduct("Draggy")]
[assembly: System.Reflection.AssemblyCompany("Hassan Iftikhar")]
[assembly: System.Reflection.AssemblyCopyright("© 2026 Hassan Iftikhar")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace Draggy
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool first;
            using (var mutex = new Mutex(true, "Draggy.SingleInstance.v1", out first))
            {
                if (!first) return;
                Native.SetProcessDPIAware();
                var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
                var controller = new Controller();
                app.DispatcherUnhandledException += delegate (object s, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
                {
                    // Never let one bad file or window take the whole app down.
                    Log.Write(e.Exception);
                    controller.Notify("Something went wrong", e.Exception.Message);
                    e.Handled = true;
                };
                AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { Log.Write(e.ExceptionObject as Exception); };
                app.Startup += delegate { controller.Start(); };
                app.Exit += delegate { controller.Stop(); };
                app.Run();
            }
        }
    }

    static class Log
    {
        public static void Write(Exception ex)
        {
            if (ex == null) return;
            try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "draggy.log"), DateTime.Now.ToString("s") + "  " + ex + "\r\n\r\n"); } catch { }
        }
    }

    class Settings
    {
        public bool Enabled = true;
        public bool ExplorerOnly = true;
        public string BatchMode = "new";   // last choice in the "where to save" dialog
        public string LastPicked;          // last folder chosen with "Choose a folder"
        static string FilePath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini"); } }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (File.Exists(FilePath))
                    foreach (var line in File.ReadAllLines(FilePath))
                    {
                        var kv = line.Split(new[] { '=' }, 2);
                        if (kv.Length != 2) continue;
                        bool v = kv[1].Trim() == "1";
                        if (kv[0].Trim() == "enabled") s.Enabled = v;
                        if (kv[0].Trim() == "explorerOnly") s.ExplorerOnly = v;
                        if (kv[0].Trim() == "batchMode") s.BatchMode = kv[1].Trim();
                        if (kv[0].Trim() == "lastPicked") s.LastPicked = kv[1].Trim();
                    }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try { File.WriteAllText(FilePath, "enabled=" + (Enabled ? 1 : 0) + "\r\nexplorerOnly=" + (ExplorerOnly ? 1 : 0) +
                "\r\nbatchMode=" + BatchMode + "\r\nlastPicked=" + (LastPicked ?? "") + "\r\n"); }
            catch { }
        }
    }

    class Controller
    {
        const int DragThreshold = 10; // physical px the mouse must travel before the wheel opens
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        Settings settings;
        WinForms.NotifyIcon tray;
        MouseHook hook;
        WheelWindow wheel;
        Dispatcher ui;
        double dpi;

        bool buttonDown, sourceOk, wheelShown;
        POINT downPt;
        string lastOutput, lastFolder;
        int running;

        public void Start()
        {
            ui = Dispatcher.CurrentDispatcher;
            settings = Settings.Load();
            dpi = Native.DpiScale();

            wheel = new WheelWindow();
            wheel.FormatChosen += OnFormatChosen;

            // The low-level mouse hook gets its own thread, so heavy work on the UI thread (editors, previews)
            // can never stall the mouse or make Windows drop the hook.
            var ready = new ManualResetEvent(false);
            var hookThread = new Thread(delegate ()
            {
                hook = new MouseHook();
                hook.Down += OnDown;
                hook.Move += OnMove;
                hook.Up += OnUp;
                ready.Set();
                WinForms.Application.Run();
            });
            hookThread.IsBackground = true;
            hookThread.SetApartmentState(ApartmentState.STA);
            hookThread.Start();
            ready.WaitOne(3000);

            BuildTray();
            ListenForQuit();
            tray.ShowBalloonTip(3000, "Draggy is running",
                "Hold Shift and drag a file — drop it on a format to convert.", WinForms.ToolTipIcon.Info);
        }

        /// <summary>Name of the event Uninstall.exe signals to ask a running Draggy to quit (removes the tray icon cleanly).</summary>
        public const string QuitEventName = "Draggy.Quit.v1";

        void ListenForQuit()
        {
            EventWaitHandle quit;
            try { quit = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName); }
            catch { return; }
            var t = new Thread(delegate ()
            {
                quit.WaitOne();
                ui.BeginInvoke(new Action(delegate { System.Windows.Application.Current.Shutdown(); }));
            });
            t.IsBackground = true;
            t.Start();
        }

        public void Stop()
        {
            if (hook != null) hook.Dispose();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
        }

        // ---------------- gesture detection ----------------

        void OnDown(POINT p)
        {
            buttonDown = true;
            downPt = p;
            sourceOk = false;
            if (!settings.Enabled) return;
            // Work out where the press happened after the hook returns (keeps the hook fast).
            ui.BeginInvoke(new Action(delegate { sourceOk = !settings.ExplorerOnly || IsExplorerAt(p); }));
        }

        void OnMove(POINT p)
        {
            if (!buttonDown || wheelShown || !sourceOk || !settings.Enabled) return;
            int dx = p.X - downPt.X, dy = p.Y - downPt.Y;
            if (dx * dx + dy * dy < DragThreshold * DragThreshold) return;
            if (!Native.ShiftDown()) return;
            wheelShown = true;
            ui.BeginInvoke(new Action(delegate { wheel.ShowAt(p, dpi); }));
        }

        void OnUp(POINT p)
        {
            buttonDown = false;
            if (!wheelShown) return;
            wheelShown = false;
            // Give the OLE drop (delivered right after the button-up) time to reach the wheel.
            ui.BeginInvoke(new Action(delegate
            {
                var t = new DispatcherTimer(DispatcherPriority.Normal, ui) { Interval = TimeSpan.FromMilliseconds(350) };
                t.Tick += delegate { t.Stop(); if (wheel.IsVisible) wheel.Hide(); };
                t.Start();
            }));
        }

        static bool IsExplorerAt(POINT p)
        {
            try
            {
                IntPtr h = Native.GetAncestor(Native.WindowFromPoint(p), Native.GA_ROOT);
                uint pid;
                Native.GetWindowThreadProcessId(h, out pid);
                using (var proc = Process.GetProcessById((int)pid))
                    return string.Equals(proc.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        // ---------------- conversion ----------------

        void OnFormatChosen(string[] files, FormatDef fmt)
        {
            if (fmt.IsEditor) { string mode = fmt.Ext; ui.BeginInvoke(new Action(delegate { OpenEditor(files, mode); })); return; }
            if (fmt.NeedsOptions) { ui.BeginInvoke(new Action(delegate { AskOptions(files, fmt); })); return; }
            if (files.Length == 1) { StartJob(files, fmt, null); return; }
            // Several files: ask where to save. Deferred so the OLE drop call returns to Explorer first.
            ui.BeginInvoke(new Action(delegate { AskAndRun(files, fmt); }));
        }

        public void Notify(string title, string text)
        {
            try { tray.ShowBalloonTip(5000, title, text, WinForms.ToolTipIcon.Warning); } catch { }
        }

        void AskOptions(string[] files, FormatDef fmt)
        {
            var center = new System.Windows.Point(wheel.Left + wheel.Width / 2, wheel.Top + wheel.Height / 2);
            var dlg = new ToolDialog(files, fmt, settings.BatchMode, settings.LastPicked, center);
            if (dlg.ShowDialog() != true) return;
            if (dlg.Mode != null) { settings.BatchMode = dlg.Mode; if (dlg.PickedDir != null) settings.LastPicked = dlg.PickedDir; settings.Save(); }
            if (dlg.Folder != null)
            {
                try { Directory.CreateDirectory(dlg.Folder); }
                catch (Exception ex) { Notify("Couldn't create folder", ex.Message); return; }
            }
            var configured = new FormatDef(dlg.Spec, fmt.Label, fmt.Hint, fmt.Accent) { DoneText = fmt.DoneText };
            StartJob(files, configured, dlg.Folder);
        }

        /// <summary>Shows a window in front even though Explorer has the focus (Windows blocks plain activation).</summary>
        static void BringToFront(System.Windows.Window w)
        {
            w.Topmost = true;
            w.Show();
            w.Activate();
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            t.Tick += delegate { t.Stop(); w.Topmost = false; w.Activate(); };
            t.Start();
        }

        void OpenEditor(string[] files, string mode)
        {
            try
            {
                Kind kind = Formats.KindOf(files[0]);
                System.Windows.Window w;
                Action<List<string>, List<string>> done = delegate (List<string> outs, List<string> errs)
                {
                    var res = new JobResult { Format = new FormatDef("edit", "Edit", "", System.Windows.Media.Colors.Transparent).Doing("Saved") };
                    res.Outputs.AddRange(outs); res.Errors.AddRange(errs);
                    Interlocked.Increment(ref running);
                    OnJobDone(res, null);
                };
                if (kind == Kind.Image) { var ie = new ImageEditor(files, mode == "edit:crop"); ie.Finished += done; w = ie; }
                else if (kind == Kind.Audio || kind == Kind.Video) { var me = new MediaEditor(files, kind); me.Finished += done; w = me; }
                else return;
                BringToFront(w);
            }
            catch (Exception ex)
            {
                Log.Write(ex);
                Notify("Couldn't open the editor", ex.Message);
            }
        }

        void AskAndRun(string[] files, FormatDef fmt)
        {
            string baseDir = Path.GetDirectoryName(files[0]);
            var center = new System.Windows.Point(wheel.Left + wheel.Width / 2, wheel.Top + wheel.Height / 2);
            var dlg = new BatchPrompt(files.Length, fmt, baseDir, settings.BatchMode, settings.LastPicked, center);
            if (dlg.ShowDialog() != true) return;

            settings.BatchMode = dlg.Mode;
            if (dlg.PickedDir != null) settings.LastPicked = dlg.PickedDir;
            settings.Save();

            if (dlg.Folder != null)
            {
                try { Directory.CreateDirectory(dlg.Folder); }
                catch (Exception ex)
                {
                    tray.ShowBalloonTip(5000, "Couldn't create folder", ex.Message, WinForms.ToolTipIcon.Warning);
                    return;
                }
            }
            StartJob(files, fmt, dlg.Folder);
        }

        void StartJob(string[] files, FormatDef fmt, string outDir)
        {
            Interlocked.Increment(ref running);
            UpdateTooltip();
            bool slow = files.Length > 3 || files.Any(f => { var k = Formats.KindOf(f); return fmt.Ext == Ai.RemoveBgExt || Formats.NormExt(f) == "svg" || k == Kind.Video || k == Kind.Document || k == Kind.Pdf || k == Kind.Sheet || k == Kind.Slides; });
            if (slow)
                tray.ShowBalloonTip(2000, (fmt.Ext == Ai.RemoveBgExt ? "Removing background" : fmt.Verb) + "…",
                    files.Length == 1 ? Path.GetFileName(files[0]) : files.Length + " files", WinForms.ToolTipIcon.None);

            Converter.RunJob(files, fmt, outDir, res => ui.BeginInvoke(new Action(delegate { OnJobDone(res, outDir); })));
        }

        void OnJobDone(JobResult res, string outDir)
        {
            Interlocked.Decrement(ref running);
            UpdateTooltip();
            lastFolder = outDir;
            if (res.Outputs.Count > 0) lastOutput = res.Outputs[res.Outputs.Count - 1];

            if (res.Errors.Count == 0)
            {
                string msg = res.Outputs.Count == 1 ? Path.GetFileName(res.Outputs[0]) : res.Outputs.Count + " files saved" + (outDir != null ? " to " + Path.GetFileName(outDir.TrimEnd('\\')) : "");
                if (res.Format.ToolName == "compress" && res.BytesIn > 0)
                    msg += "\n" + Size(res.BytesIn) + " → " + Size(res.BytesOut) + "  (−" + Math.Max(0, (int)Math.Round(100 - res.BytesOut * 100.0 / res.BytesIn)) + "%)";
                tray.ShowBalloonTip(3000, res.Format.Done, msg + "\nClick to open", WinForms.ToolTipIcon.Info);
            }
            else
            {
                string msg = (res.Outputs.Count > 0 ? res.Outputs.Count + " done, " : "") + res.Errors.Count + " failed:\n" + string.Join("\n", res.Errors.Take(3));
                tray.ShowBalloonTip(6000, res.Format.Verb + " had problems", msg, WinForms.ToolTipIcon.Warning);
            }
        }

        static string Size(long b)
        {
            if (b >= 1 << 30) return (b / 1073741824.0).ToString("0.0") + " GB";
            if (b >= 1 << 20) return (b / 1048576.0).ToString("0.0") + " MB";
            return Math.Max(1, b / 1024) + " KB";
        }

        void UpdateTooltip()
        {
            tray.Text = running > 0 ? "Draggy — converting (" + running + ")…" : "Draggy — Shift+drag a file to convert";
        }

        // ---------------- tray ----------------

        void BuildTray()
        {
            tray = new WinForms.NotifyIcon { Icon = MakeIcon(), Visible = true };
            UpdateTooltip();
            tray.BalloonTipClicked += delegate
            {
                if (lastFolder != null && Directory.Exists(lastFolder))
                    Process.Start("explorer.exe", "\"" + lastFolder + "\"");
                else if (lastOutput != null && (File.Exists(lastOutput) || Directory.Exists(lastOutput)))
                    Process.Start("explorer.exe", "/select,\"" + lastOutput + "\"");
            };

            var menu = new WinForms.ContextMenuStrip
            {
                Font = new Font("Segoe UI", 9.5f),
                ShowImageMargin = false,
                ShowCheckMargin = true,
                Padding = new WinForms.Padding(4, 6, 4, 6),
                DropShadowEnabled = true
            };
            var title = new WinForms.ToolStripMenuItem("Draggy") { Enabled = false, Font = new Font("Segoe UI Semibold", 9.5f) };
            var enabled = new WinForms.ToolStripMenuItem("Enabled") { Checked = settings.Enabled, CheckOnClick = true };
            enabled.CheckedChanged += delegate { settings.Enabled = enabled.Checked; settings.Save(); };
            var explorerOnly = new WinForms.ToolStripMenuItem("Explorer only") { Checked = settings.ExplorerOnly, CheckOnClick = true, ToolTipText = "Only open the wheel when dragging from File Explorer or the Desktop" };
            explorerOnly.CheckedChanged += delegate { settings.ExplorerOnly = explorerOnly.Checked; settings.Save(); };
            var startup = new WinForms.ToolStripMenuItem("Start with Windows") { Checked = IsStartup(), CheckOnClick = true };
            startup.CheckedChanged += delegate { SetStartup(startup.Checked); };
            var exit = new WinForms.ToolStripMenuItem("Quit");
            exit.Click += delegate { System.Windows.Application.Current.Shutdown(); };

            menu.Items.Add(title);
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add(enabled);
            menu.Items.Add(explorerOnly);
            menu.Items.Add(startup);
            if (Converter.FindFfmpeg() == null)
                menu.Items.Add(new WinForms.ToolStripMenuItem("ffmpeg missing — audio/video off") { Enabled = false });
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add(exit);
            foreach (WinForms.ToolStripItem it in menu.Items)
                if (!(it is WinForms.ToolStripSeparator)) { it.Padding = new WinForms.Padding(2, 5, 12, 5); it.AutoSize = true; }

            // Re-theme every time it opens, so it follows Windows light/dark changes.
            menu.Opening += delegate { menu.Renderer = new FlatMenuRenderer(Theme.Current()); };
            menu.Renderer = new FlatMenuRenderer(Theme.Current());
            tray.ContextMenuStrip = menu;
        }

        static bool IsStartup()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && k.GetValue("Draggy") != null;
        }

        static void SetStartup(bool on)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (k == null) return;
                if (on) k.SetValue("Draggy", "\"" + Process.GetCurrentProcess().MainModule.FileName + "\"");
                else k.DeleteValue("Draggy", false);
            }
        }

        /// <summary>Draws the tray icon: a minimal monochrome ring of four segments, matching the taskbar theme.</summary>
        static Icon MakeIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    Color ink = Theme.TaskbarDark() ? Color.White : Color.FromArgb(28, 28, 28);
                    using (var pen = new Pen(ink, 4.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        for (int i = 0; i < 4; i++)
                            g.DrawArc(pen, 4, 4, 24, 24, -90 + 14 + i * 90, 62);
                    using (var dot = new SolidBrush(ink))
                        g.FillEllipse(dot, 13, 13, 6, 6);
                }
                IntPtr h = bmp.GetHicon();
                var icon = (Icon)Icon.FromHandle(h).Clone();
                Native.DestroyIcon(h);
                return icon;
            }
        }
    }
}
