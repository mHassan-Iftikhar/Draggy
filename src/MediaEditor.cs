using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Draggy
{
    /// <summary>Settings for a video/audio edit, turned into ffmpeg filters.</summary>
    public class MediaEdit
    {
        public double Start, End;           // seconds; End 0 = to the end
        public double Speed = 1;
        public int Rot; public bool FlipH, FlipV;
        public double Aspect;               // 0 = original
        public double Brightness, Contrast, Saturation, Hue, Warmth, Vignette;   // -100..100 (hue degrees)
        public string Filter = "none";
        public TextSpec Text = new TextSpec { Size = 6, Pos = new Point(0.5, 0.88) };
        public double Volume = 100;         // percent
        public bool Mute, FadeIn, FadeOut, Normalize;
        public string Format = "same";
        public int Quality = 1;             // 0 high, 1 balanced, 2 small
        public int Height;                  // 0 = original, else the short side (1080, 720, 480)

        static string N(double v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }

        /// <summary>Output size after rotation, crop and resize (even numbers, as encoders need).</summary>
        public void OutSize(int srcW, int srcH, out int w, out int h, out int cropW, out int cropH)
        {
            int rw = Rot % 2 == 1 ? srcH : srcW, rh = Rot % 2 == 1 ? srcW : srcH;
            cropW = rw; cropH = rh;
            if (Aspect > 0)
            {
                if ((double)rw / rh > Aspect) cropW = (int)(rh * Aspect); else cropH = (int)(rw / Aspect);
            }
            cropW &= ~1; cropH &= ~1;
            w = cropW; h = cropH;
            if (Height > 0 && Math.Min(w, h) > Height)
            {
                double k = (double)Height / Math.Min(w, h);
                w = (int)Math.Round(w * k / 2) * 2; h = (int)Math.Round(h * k / 2) * 2;
            }
        }

        static string Esc(string path) { return path.Replace("\\", "/").Replace(":", "\\:").Replace("'", "\\'"); }

        static string FontFile(string font, bool bold)
        {
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            string f;
            switch (font)
            {
                case "Georgia": f = bold ? "georgiab.ttf" : "georgia.ttf"; break;
                case "Impact": f = "impact.ttf"; break;
                case "Consolas": f = bold ? "consolab.ttf" : "consola.ttf"; break;
                case "Segoe Script": f = bold ? "segoescb.ttf" : "segoesc.ttf"; break;
                default: f = bold ? "segoeuib.ttf" : "segoeui.ttf"; break;
            }
            string p = System.IO.Path.Combine(dir, f);
            return File.Exists(p) ? p : System.IO.Path.Combine(dir, "arial.ttf");
        }

        static string Col(Color c, double alpha) { return "0x" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2") + "@" + N(alpha); }

        /// <summary>Video filter chain. textFile is a UTF-8 file holding the caption (drawtext reads it, so no escaping issues).</summary>
        public string VideoChain(int srcW, int srcH, string textFile, bool withSpeed, int previewMax)
        {
            var f = new List<string>();
            if (Rot == 1) f.Add("transpose=1"); else if (Rot == 2) { f.Add("hflip"); f.Add("vflip"); } else if (Rot == 3) f.Add("transpose=2");
            if (FlipH) f.Add("hflip");
            if (FlipV) f.Add("vflip");
            int w, h, cw, ch;
            OutSize(srcW, srcH, out w, out h, out cw, out ch);
            if (Aspect > 0) f.Add("crop=" + cw + ":" + ch);
            if (w != cw || h != ch) f.Add("scale=" + w + ":" + h + ":flags=lanczos");

            if (Brightness != 0 || Contrast != 0 || Saturation != 0)
                f.Add("eq=brightness=" + N(Brightness / 100 * 0.25) + ":contrast=" + N(1 + Contrast / (Contrast > 0 ? 70.0 : 100.0)) + ":saturation=" + N(1 + Saturation / 100));
            if (Hue != 0) f.Add("hue=h=" + N(Hue));
            if (Warmth != 0) { double k = Warmth / 100 * 0.25; f.Add("colorbalance=rm=" + N(k) + ":bm=" + N(-k) + ":rh=" + N(k * 0.5) + ":bh=" + N(-k * 0.5)); }
            switch (Filter)
            {
                case "bw": f.Add("hue=s=0"); break;
                case "noir": f.Add("hue=s=0"); f.Add("eq=contrast=1.45"); break;
                case "sepia": f.Add("colorchannelmixer=.393:.769:.189:0:.349:.686:.168:0:.272:.534:.131"); break;
                case "vivid": f.Add("eq=saturation=1.45:contrast=1.1"); break;
                case "fade": f.Add("eq=saturation=0.7:contrast=0.82:brightness=0.04"); break;
                case "invert": f.Add("negate"); break;
                case "cool": f.Add("colorbalance=rm=-0.06:bm=0.08"); break;
                case "warm": f.Add("colorbalance=rm=0.08:gm=0.02:bm=-0.07"); break;
            }
            if (Vignette > 0) f.Add("vignette=angle=" + N(Vignette / 100 * Math.PI / 2.6));

            if (!Text.Empty && textFile != null)
            {
                int size = Math.Max(8, (int)Math.Round(Text.Size / 100 * w));
                string d = "drawtext=fontfile='" + Esc(FontFile(Text.Font, Text.Bold)) + "':textfile='" + Esc(textFile) + "':expansion=none" +
                           ":fontsize=" + size + ":fontcolor=" + Col(Text.Color, 1) +
                           ":x=" + N(Text.Pos.X) + "*w-text_w/2:y=" + N(Text.Pos.Y) + "*h-text_h/2";
                double lum = 0.299 * Text.Color.R + 0.587 * Text.Color.G + 0.114 * Text.Color.B;
                if (Text.Box) d += ":box=1:boxcolor=" + (lum > 140 ? "black@0.6" : "white@0.8") + ":boxborderw=" + Math.Max(4, size / 3);
                else if (Text.Shadow) d += ":shadowcolor=" + (lum > 100 ? "black@0.6" : "white@0.6") + ":shadowx=" + Math.Max(1, size / 22) + ":shadowy=" + Math.Max(1, size / 18);
                f.Add(d);
            }
            if (withSpeed && Speed != 1) f.Add("setpts=PTS/" + N(Speed));
            if (previewMax > 0 && Math.Max(w, h) > previewMax)
                f.Add(w >= h ? "scale=" + previewMax + ":-2" : "scale=-2:" + previewMax);
            return string.Join(",", f);
        }

        public string AudioChain(double duration)
        {
            var f = new List<string>();
            if (Volume != 100) f.Add("volume=" + N(Volume / 100));
            if (Normalize) f.Add("loudnorm=I=-16:TP=-1.5:LRA=11");
            if (Speed != 1)
            {
                double s = Speed;
                while (s > 2.0) { f.Add("atempo=2.0"); s /= 2; }
                while (s < 0.5) { f.Add("atempo=0.5"); s /= 0.5; }
                f.Add("atempo=" + N(s));
            }
            double len = duration / Speed;
            double fd = Math.Min(1.5, len / 4);
            if (FadeIn) f.Add("afade=t=in:d=" + N(fd));
            if (FadeOut) f.Add("afade=t=out:st=" + N(Math.Max(0, len - fd)) + ":d=" + N(fd));
            return string.Join(",", f);
        }
    }

    /// <summary>Video and audio editor: trim, speed, crop, rotate, colour, text, volume and export. Opens from "Tools › Edit…".</summary>
    class MediaEditor : Window
    {
        public event Action<List<string>, List<string>> Finished;

        readonly EditorKit k = new EditorKit();
        readonly string[] files;
        readonly bool video;
        readonly MediaInfo info;
        readonly MediaEdit ed = new MediaEdit();

        readonly Grid stage;
        readonly Image frameView = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(28) };
        readonly MediaElement player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, ScrubbingEnabled = true, Stretch = Stretch.Uniform, Margin = new Thickness(28), Visibility = Visibility.Collapsed };
        readonly Canvas waveCanvas;
        readonly Image wave = new Image { Stretch = Stretch.Fill };
        readonly Rectangle waveHead = new Rectangle { Width = 2 }, waveCutL = new Rectangle(), waveCutR = new Rectangle();
        readonly Slider scrub;
        readonly Rectangle range;
        readonly Grid scrubHost;
        readonly TextBlock timeText, busyText, sizeInfo, playGlyph, statusNote;
        readonly Border busy, saveBtn, playBtn;
        readonly List<Border> tabItems;
        readonly List<FrameworkElement> pages = new List<FrameworkElement>();
        readonly DispatcherTimer frameTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        readonly DispatcherTimer playTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        Slider startSlider, endSlider;
        TextBox textBox;
        bool playing, canPlay, saving, scrubbing;
        int frameGen;

        public MediaEditor(string[] files, Kind kind)
        {
            this.files = files;
            video = kind == Kind.Video;
            info = Tools.Probe(files[0]);
            if (video && !info.HasVideo) video = false;
            ed.End = info.Duration;

            k.Dress(this);
            Title = (files.Length == 1 ? "Edit — " + System.IO.Path.GetFileName(files[0]) : "Edit " + files.Length + " files");
            Width = video ? 1180 : 1040; Height = video ? 760 : 600;

            var root = new Grid { Background = k.PanelB };
            root.ColumnDefinitions.Add(new ColumnDefinition());
            var sideCol = new ColumnDefinition { Width = new GridLength(320) };
            root.ColumnDefinitions.Add(sideCol);
            EditorKit.FitEditor(this, video ? 1180 : 1040, video ? 760 : 600, 860, 520, sideCol);

            // ---------------- stage ----------------
            var left = new DockPanel { Background = k.StageB };
            stage = new Grid { Background = k.StageB };
            if (video)
            {
                stage.Children.Add(frameView);
                stage.Children.Add(player);
            }
            else
            {
                waveCanvas = new Canvas { Margin = new Thickness(36, 60, 36, 60), ClipToBounds = false };
                waveCanvas.Children.Add(wave);
                var shade = new SolidColorBrush(k.T.Dark ? Color.FromArgb(170, 20, 20, 20) : Color.FromArgb(170, 233, 233, 235));
                waveCutL.Fill = shade; waveCutR.Fill = shade;
                waveCanvas.Children.Add(waveCutL); waveCanvas.Children.Add(waveCutR);
                waveHead.Fill = k.TextB;
                waveCanvas.Children.Add(waveHead);
                waveCanvas.SizeChanged += delegate { LayoutWave(); };
                waveCanvas.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
                {
                    if (info.Duration <= 0) return;
                    scrub.Value = Math.Max(0, Math.Min(1, e.GetPosition(waveCanvas).X / waveCanvas.ActualWidth)) * info.Duration;
                };
                stage.Children.Add(waveCanvas);
                stage.Children.Add(player);   // audio playback (invisible)
            }
            busyText = new TextBlock { FontFamily = EditorKit.UiFont, FontSize = 14, Foreground = Brushes.White, Margin = new Thickness(18, 10, 18, 12) };
            busy = new Border
            {
                Child = busyText, Background = new SolidColorBrush(Color.FromArgb(210, 20, 20, 20)), CornerRadius = new CornerRadius(8),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed
            };
            stage.Children.Add(busy);
            statusNote = new TextBlock
            {
                FontFamily = EditorKit.UiFont, FontSize = 12, Foreground = k.SubB, Margin = new Thickness(16, 12, 16, 0),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
            };
            stage.Children.Add(statusNote);

            // transport
            var transport = new Grid { Margin = new Thickness(20, 4, 20, 16) };
            transport.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            transport.ColumnDefinitions.Add(new ColumnDefinition());
            transport.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            playGlyph = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, Foreground = k.TextB, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            playBtn = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = k.FieldB, BorderBrush = k.BorderB, BorderThickness = new Thickness(1), Child = playGlyph, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 14, 0) };
            playBtn.MouseLeftButtonUp += delegate { TogglePlay(); };
            transport.Children.Add(playBtn);
            scrubHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
            range = new Rectangle { Height = 4, Fill = k.Tint(110), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, RadiusX = 2, RadiusY = 2, IsHitTestVisible = false };
            scrubHost.Children.Add(range);
            scrub = new Slider { Minimum = 0, Maximum = Math.Max(0.1, info.Duration), Style = ScrubStyle(), SmallChange = 0.1, LargeChange = 1 };
            scrub.ValueChanged += delegate { OnScrub(); };
            scrubHost.Children.Add(scrub);
            scrubHost.SizeChanged += delegate { LayoutRange(); };
            Grid.SetColumn(scrubHost, 1);
            transport.Children.Add(scrubHost);
            timeText = k.Label("", 12, true, false);
            timeText.VerticalAlignment = VerticalAlignment.Center; timeText.Margin = new Thickness(14, 0, 0, 0);
            timeText.FontFamily = new FontFamily("Consolas, Segoe UI");
            Grid.SetColumn(timeText, 2);
            transport.Children.Add(timeText);
            DockPanel.SetDock(transport, Dock.Bottom);
            left.Children.Add(transport);
            left.Children.Add(stage);
            root.Children.Add(left);

            // ---------------- panel ----------------
            var side = new Border { BorderBrush = k.BorderB, BorderThickness = new Thickness(1, 0, 0, 0) };
            Grid.SetColumn(side, 1);
            root.Children.Add(side);
            var panel = new DockPanel { Margin = new Thickness(20, 18, 20, 18) };
            Grid.SetColumn(panel, 1);

            var head = new StackPanel();
            head.Children.Add(k.Label(files.Length == 1 ? System.IO.Path.GetFileName(files[0]) : files.Length + " files", 15, false, true));
            string facts = Clock(info.Duration) + (video && info.Width > 0 ? "  ·  " + info.Width + " × " + info.Height : "") + (video && !info.HasAudio ? "  ·  no sound" : "");
            var sub = k.Label(files.Length == 1 ? facts : "Changes apply to every file", 12, true, false);
            sub.Margin = new Thickness(0, 2, 0, 14);
            head.Children.Add(sub);
            string[] tabNames = video ? new[] { "Trim", "Frame", "Colour", "Text", "Audio", "Export" } : new[] { "Trim", "Audio", "Export" };
            List<Border> tabsOut;
            head.Children.Add(k.Tabs(tabNames, SelectTab, out tabsOut));
            tabItems = tabsOut;
            DockPanel.SetDock(head, Dock.Top);
            panel.Children.Add(head);

            var foot = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            sizeInfo = k.Label("", 12, true, false);
            sizeInfo.Margin = new Thickness(0, 0, 0, 10);
            foot.Children.Add(sizeInfo);
            var buttons = new Grid();
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            var cancel = k.Button("Cancel", false, delegate { if (!saving) Close(); });
            cancel.MinWidth = 0;
            buttons.Children.Add(cancel);
            saveBtn = k.Button(files.Length == 1 ? "Export" : "Export " + files.Length, true, Save);
            saveBtn.MinWidth = 0;
            Grid.SetColumn(saveBtn, 2);
            buttons.Children.Add(saveBtn);
            foot.Children.Add(buttons);
            DockPanel.SetDock(foot, Dock.Bottom);
            panel.Children.Add(foot);

            var pageHost = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            pages.Add(TrimPage());
            if (video) { pages.Add(FramePage()); pages.Add(ColourPage()); pages.Add(TextPage()); }
            pages.Add(AudioPage());
            pages.Add(ExportPage());
            foreach (var p in pages) pageHost.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p, Padding = new Thickness(0, 0, 4, 0) });
            panel.Children.Add(pageHost);
            root.Children.Add(panel);
            Content = root;

            // playback
            player.MediaOpened += delegate { canPlay = true; playBtn.Opacity = 1; };
            player.MediaFailed += delegate { canPlay = false; playBtn.Opacity = 0.4; statusNote.Text = "Playback isn't available for this file — scrub to preview frames."; };
            try { player.Source = new Uri(files[0]); player.Volume = 0.8; player.Pause(); } catch { }
            playBtn.Opacity = 0.4;
            playTimer.Tick += delegate { PlayTick(); };
            frameTimer.Tick += delegate { frameTimer.Stop(); RenderFrame(); };

            PreviewKeyDown += OnKey;
            Closing += delegate (object s, System.ComponentModel.CancelEventArgs e) { if (saving) e.Cancel = true; };
            Closed += delegate
            {
                try { player.Stop(); player.Close(); } catch { }

            };
            Loaded += delegate
            {
                scrub.Value = video ? Math.Min(info.Duration, Math.Max(0, info.Duration * 0.1)) : 0;
                if (!video) LoadWave();
                RequestFrame();
                UpdateInfo();
            };
            SelectTab(0);
        }

        Style ScrubStyle() { return k.SliderStyle; }

        static string Clock(double s)
        {
            if (s < 0) s = 0;
            int m = (int)(s / 60);
            double r = s - m * 60;
            return m + ":" + r.ToString("00.0", CultureInfo.InvariantCulture);
        }

        // =====================================================================
        // Pages
        // =====================================================================

        StackPanel Page() { return new StackPanel(); }

        FrameworkElement TrimPage()
        {
            var p = Page();
            p.Children.Add(k.Header("Trim"));
            double d = Math.Max(0.1, info.Duration);
            startSlider = k.SliderRow(p, "Start", 0, d, 0, 0, Clock, v =>
            {
                ed.Start = v;
                if (ed.End - ed.Start < 0.2 && endSlider != null) { endSlider.Value = Math.Min(d, ed.Start + 0.2); }
                LayoutRange(); UpdateInfo(); if (!playing) scrub.Value = v;
            });
            endSlider = k.SliderRow(p, "End", 0, d, d, d, Clock, v =>
            {
                ed.End = v;
                if (ed.End - ed.Start < 0.2) startSlider.Value = Math.Max(0, ed.End - 0.2);
                LayoutRange(); UpdateInfo(); if (!playing) scrub.Value = v;
            });
            startSlider.TickFrequency = 0.1; endSlider.TickFrequency = 0.1;
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            row.Children.Add(k.ActionChip("Start at playhead", delegate { startSlider.Value = Math.Min(scrub.Value, ed.End - 0.2); }));
            row.Children.Add(k.ActionChip("End at playhead", delegate { endSlider.Value = Math.Max(scrub.Value, ed.Start + 0.2); }));
            p.Children.Add(row);

            p.Children.Add(k.Header("Speed"));
            double[] speeds = { 0.5, 0.75, 1, 1.25, 1.5, 2, 4 };
            p.Children.Add(k.Chips(new[] { "0.5×", "0.75×", "1×", "1.25×", "1.5×", "2×", "4×" }, 2, delegate (int i) { ed.Speed = speeds[i]; UpdateInfo(); }));
            if (!video)
            {
                var note = k.Label("Speed keeps the pitch natural.", 12, true, false);
                note.Margin = new Thickness(0, 4, 0, 0);
                p.Children.Add(note);
            }
            return p;
        }

        FrameworkElement FramePage()
        {
            var p = Page();
            p.Children.Add(k.Header("Crop to"));
            double[] ar = { 0, 16.0 / 9, 9.0 / 16, 1, 4.0 / 5, 4.0 / 3, 21.0 / 9 };
            p.Children.Add(k.Chips(new[] { "Original", "16:9", "9:16", "1:1", "4:5", "4:3", "21:9" }, 0, delegate (int i) { ed.Aspect = ar[i]; Changed(); }));
            var hint = k.Label("Crops from the centre — 9:16 for Reels, Shorts and TikTok.", 12, true, false);
            hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 2, 0, 0);
            p.Children.Add(hint);
            p.Children.Add(k.Header("Rotate & flip"));
            var row = new WrapPanel();
            row.Children.Add(k.ActionChip("⟲  Left", delegate { ed.Rot = (ed.Rot + 3) % 4; Changed(); }));
            row.Children.Add(k.ActionChip("⟳  Right", delegate { ed.Rot = (ed.Rot + 1) % 4; Changed(); }));
            row.Children.Add(k.ActionChip("⇋  Flip", delegate { ed.FlipH = !ed.FlipH; Changed(); }));
            row.Children.Add(k.ActionChip("⇵  Flip", delegate { ed.FlipV = !ed.FlipV; Changed(); }));
            p.Children.Add(row);
            return p;
        }

        FrameworkElement ColourPage()
        {
            var p = Page();
            p.Children.Add(k.Header("Look"));
            var ids = new[] { "none", "vivid", "warm", "cool", "fade", "bw", "noir", "sepia", "invert" };
            p.Children.Add(k.Chips(new[] { "Original", "Vivid", "Warm", "Cool", "Fade", "B&W", "Noir", "Sepia", "Invert" }, 0, delegate (int i) { ed.Filter = ids[i]; Changed(); }));
            p.Children.Add(k.Header("Adjust"));
            Func<double, string> signed = v => v > 0 ? "+" + v : v.ToString();
            k.SliderRow(p, "Brightness", -100, 100, 0, 0, signed, v => { ed.Brightness = v; Changed(); });
            k.SliderRow(p, "Contrast", -100, 100, 0, 0, signed, v => { ed.Contrast = v; Changed(); });
            k.SliderRow(p, "Saturation", -100, 100, 0, 0, signed, v => { ed.Saturation = v; Changed(); });
            k.SliderRow(p, "Warmth", -100, 100, 0, 0, signed, v => { ed.Warmth = v; Changed(); });
            k.SliderRow(p, "Hue", -180, 180, 0, 0, v => (v > 0 ? "+" : "") + v + "°", v => { ed.Hue = v; Changed(); });
            k.SliderRow(p, "Vignette", 0, 100, 0, 0, v => v.ToString(), v => { ed.Vignette = v; Changed(); });
            return p;
        }

        FrameworkElement TextPage()
        {
            var p = Page();
            p.Children.Add(k.Header("Caption"));
            textBox = k.Field("", true);
            textBox.TextChanged += delegate { ed.Text.Text = textBox.Text; Changed(); };
            p.Children.Add(textBox);
            p.Children.Add(k.Header("Font"));
            var fonts = new[] { "Segoe UI", "Georgia", "Impact", "Consolas", "Segoe Script" };
            p.Children.Add(k.Chips(new[] { "Sans", "Serif", "Impact", "Mono", "Script" }, 0, delegate (int i) { ed.Text.Font = fonts[i]; Changed(); }));
            k.SliderRow(p, "Size", 2, 20, ed.Text.Size, 6, v => v + "%", v => { ed.Text.Size = v; Changed(); });
            p.Children.Add(k.Header("Colour"));
            var colors = new[] { Colors.White, Color.FromRgb(0x11, 0x11, 0x11), Color.FromRgb(0xFF, 0xD4, 0x3B), Color.FromRgb(0xFF, 0x5A, 0x4E), Color.FromRgb(0x3B, 0xD1, 0x6F), Color.FromRgb(0x4F, 0x8C, 0xFF), k.T.Accent };
            var sw = new WrapPanel();
            var swatches = new List<Border>();
            for (int i = 0; i < colors.Length; i++)
            {
                int idx = i;
                var s = k.Swatch(colors[i], i == 0, delegate
                {
                    ed.Text.Color = colors[idx];
                    for (int n = 0; n < swatches.Count; n++) swatches[n].BorderBrush = n == idx ? k.AccentB : Brushes.Transparent;
                    Changed();
                });
                swatches.Add(s); sw.Children.Add(s);
            }
            p.Children.Add(sw);
            p.Children.Add(k.Header("Style & position"));
            var st = new WrapPanel();
            st.Children.Add(k.Toggle("Bold", true, delegate (bool on) { ed.Text.Bold = on; Changed(); }));
            st.Children.Add(k.Toggle("Shadow", true, delegate (bool on) { ed.Text.Shadow = on; Changed(); }));
            st.Children.Add(k.Toggle("Label", false, delegate (bool on) { ed.Text.Box = on; Changed(); }));
            p.Children.Add(st);
            p.Children.Add(k.Chips(new[] { "Top", "Middle", "Bottom" }, 2, delegate (int i)
            {
                double[] ys = { 0.1, 0.5, 0.88 };
                ed.Text.Pos = new Point(0.5, ys[i]);
                Changed();
            }));
            return p;
        }

        FrameworkElement AudioPage()
        {
            var p = Page();
            p.Children.Add(k.Header("Sound"));
            if (video && !info.HasAudio)
            {
                var none = k.Label("This video has no sound.", 12.5, true, false);
                p.Children.Add(none);
                return p;
            }
            k.SliderRow(p, "Volume", 0, 300, 100, 100, v => v + "%", v => { ed.Volume = v; player.Volume = Math.Min(1, v / 125.0); });
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            if (video) row.Children.Add(k.Toggle("Mute", false, delegate (bool on) { ed.Mute = on; player.IsMuted = on; UpdateInfo(); }));
            row.Children.Add(k.Toggle("Fade in", false, delegate (bool on) { ed.FadeIn = on; }));
            row.Children.Add(k.Toggle("Fade out", false, delegate (bool on) { ed.FadeOut = on; }));
            row.Children.Add(k.Toggle("Normalize", false, delegate (bool on) { ed.Normalize = on; }));
            p.Children.Add(row);
            var note = k.Label("Normalize evens out loudness to streaming level (−16 LUFS).", 12, true, false);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 6, 0, 0);
            p.Children.Add(note);
            return p;
        }

        FrameworkElement ExportPage()
        {
            var p = Page();
            p.Children.Add(k.Header("Format"));
            string[] fmts, labels;
            string same = Formats.NormExt(files[0]).ToUpperInvariant();
            if (video) { fmts = new[] { "same", "mp4", "webm", "mov", "mkv", "gif", "mp3" }; labels = new[] { "Same (" + same + ")", "MP4", "WEBM", "MOV", "MKV", "GIF", "MP3 (sound)" }; }
            else { fmts = new[] { "same", "mp3", "m4a", "wav", "flac", "ogg", "opus" }; labels = new[] { "Same (" + same + ")", "MP3", "M4A", "WAV", "FLAC", "OGG", "OPUS" }; }
            p.Children.Add(k.Chips(labels, 0, delegate (int i) { ed.Format = fmts[i]; UpdateInfo(); }));
            p.Children.Add(k.Header("Quality"));
            p.Children.Add(k.Chips(new[] { "High", "Balanced", "Small file" }, 1, delegate (int i) { ed.Quality = i; }));
            if (video)
            {
                p.Children.Add(k.Header("Resolution"));
                int[] hs = { 0, 2160, 1080, 720, 480 };
                p.Children.Add(k.Chips(new[] { "Original", "4K", "1080p", "720p", "480p" }, 0, delegate (int i) { ed.Height = hs[i]; Changed(); }));
            }
            var note = k.Label("Your original is never changed — a new file is saved next to it.", 12, true, false);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 16, 0, 0);
            p.Children.Add(note);
            return p;
        }

        void SelectTab(int i)
        {
            for (int n = 0; n < tabItems.Count; n++)
            {
                k.StyleTab(tabItems[n], n == i);
                ((FrameworkElement)pages[n].Parent).Visibility = n == i ? Visibility.Visible : Visibility.Collapsed;
            }
            if (video && i == 3 && textBox != null) Dispatcher.BeginInvoke(new Action(delegate { textBox.Focus(); }), DispatcherPriority.Input);
        }

        // =====================================================================
        // Preview
        // =====================================================================

        void Changed() { UpdateInfo(); if (playing) Pause(); RequestFrame(); }

        void RequestFrame()
        {
            if (!video) return;
            frameTimer.Stop(); frameTimer.Start();
        }

        /// <summary>Renders the frame at the playhead through the same filters used for export, so what you see is what you get.</summary>
        void RenderFrame()
        {
            if (!video) return;
            int gen = ++frameGen;
            double at = Math.Max(0, Math.Min(scrub.Value, info.Duration - 0.05));
            var job = (MediaEdit)ed;   // read-only below
            string src = files[0];
            string textCopy = ed.Text.Text;
            int w = info.Width, h = info.Height;
            int maxPx = (int)Math.Max(640, Math.Min(1600, stage.ActualWidth * 1.25));
            ThreadPool.QueueUserWorkItem(delegate
            {
                string tf = null;
                try
                {
                    if (!string.IsNullOrWhiteSpace(textCopy)) tf = WriteTextFile(src, textCopy);
                    string chain = job.VideoChain(w, h, tf, false, maxPx);
                    string args = "-hide_banner -nostdin -loglevel error -ss " + Tools.N(at) + " -i \"" + src + "\" -frames:v 1 " +
                                  (chain.Length > 0 ? "-vf \"" + chain + "\" " : "") + "-f image2pipe -c:v png -";
                    byte[] png = RunToBytes(args);
                    if (png == null || png.Length == 0) return;
                    var dec = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    var bmp = dec.Frames[0];
                    bmp.Freeze();
                    Dispatcher.BeginInvoke(new Action(delegate { if (gen == frameGen) frameView.Source = bmp; }));
                }
                catch { }
                finally { if (tf != null) try { File.Delete(tf); } catch { } }
            });
        }

        static string WriteTextFile(string src, string text)
        {
            string p = Converter.TempNear(src, "txt");
            File.WriteAllText(p, text.Replace("\r\n", "\n"), new UTF8Encoding(false));
            try { File.SetAttributes(p, FileAttributes.Hidden); } catch { }
            return p;
        }

        static byte[] RunToBytes(string args)
        {
            string exe = Converter.FindFfmpeg();
            if (exe == null) return null;
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(psi))
            {
                p.ErrorDataReceived += delegate { };
                p.BeginErrorReadLine();
                var ms = new MemoryStream();
                p.StandardOutput.BaseStream.CopyTo(ms);
                p.WaitForExit();
                return ms.ToArray();
            }
        }

        void LoadWave()
        {
            string src = files[0];
            var c = k.T.Accent;
            string col = "0x" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    byte[] png = RunToBytes("-hide_banner -nostdin -loglevel error -i \"" + src + "\" -filter_complex \"aformat=channel_layouts=mono,showwavespic=s=1600x360:colors=" + col + ":scale=sqrt\" -frames:v 1 -f image2pipe -c:v png -");
                    if (png == null || png.Length == 0) return;
                    var dec = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    var bmp = dec.Frames[0]; bmp.Freeze();
                    Dispatcher.BeginInvoke(new Action(delegate { wave.Source = bmp; LayoutWave(); }));
                }
                catch { }
            });
        }

        void LayoutWave()
        {
            if (waveCanvas == null) return;
            double w = waveCanvas.ActualWidth, h = waveCanvas.ActualHeight;
            if (w < 1) return;
            wave.Width = w; wave.Height = h;
            double d = Math.Max(0.1, info.Duration);
            double x0 = ed.Start / d * w, x1 = (ed.End > 0 ? ed.End : d) / d * w;
            Canvas.SetLeft(waveCutL, 0); waveCutL.Width = Math.Max(0, x0); waveCutL.Height = h;
            Canvas.SetLeft(waveCutR, x1); waveCutR.Width = Math.Max(0, w - x1); waveCutR.Height = h;
            Canvas.SetLeft(waveHead, scrub.Value / d * w - 1); Canvas.SetTop(waveHead, -10); waveHead.Height = h + 20;
        }

        void LayoutRange()
        {
            double w = scrubHost.ActualWidth - 20;
            if (w <= 0) return;
            double d = Math.Max(0.1, info.Duration);
            double x0 = ed.Start / d * w, x1 = (ed.End > 0 ? ed.End : d) / d * w;
            range.Margin = new Thickness(10 + x0, 0, 0, 0);
            range.Width = Math.Max(2, x1 - x0);
            LayoutWave();
        }

        // =====================================================================
        // Playback
        // =====================================================================

        void OnScrub()
        {
            timeText.Text = Clock(scrub.Value) + " / " + Clock(info.Duration);
            LayoutWave();
            if (scrubbing) return;
            if (playing) { try { player.Position = TimeSpan.FromSeconds(scrub.Value); } catch { } }
            else RequestFrame();
        }

        void TogglePlay() { if (playing) Pause(); else Play(); }

        void Play()
        {
            if (!canPlay) return;
            double end = ed.End > 0 ? ed.End : info.Duration;
            if (scrub.Value < ed.Start || scrub.Value >= end - 0.1) { scrubbing = true; scrub.Value = ed.Start; scrubbing = false; }
            player.Position = TimeSpan.FromSeconds(scrub.Value);
            player.SpeedRatio = ed.Speed;
            if (video) { player.Visibility = Visibility.Visible; frameView.Visibility = Visibility.Hidden; }
            player.Play();
            playing = true;
            playGlyph.Text = "";
            playTimer.Start();
        }

        void Pause()
        {
            player.Pause();
            playing = false;
            playTimer.Stop();
            playGlyph.Text = "";
            if (video) { player.Visibility = Visibility.Collapsed; frameView.Visibility = Visibility.Visible; }
            RequestFrame();
        }

        void PlayTick()
        {
            double pos = player.Position.TotalSeconds;
            double end = ed.End > 0 ? ed.End : info.Duration;
            scrubbing = true; scrub.Value = Math.Min(scrub.Maximum, pos); scrubbing = false;
            if (pos >= end - 0.03) { Pause(); scrubbing = true; scrub.Value = end; scrubbing = false; }
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.OriginalSource is TextBox) { if (e.Key == Key.Escape) Close(); return; }
            if (e.Key == Key.Space) { TogglePlay(); e.Handled = true; }
            else if (e.Key == Key.Escape && !saving) { Close(); e.Handled = true; }
            else if (e.Key == Key.Left) { scrub.Value = Math.Max(0, scrub.Value - (Keyboard.Modifiers == ModifierKeys.Shift ? 5 : 0.5)); e.Handled = true; }
            else if (e.Key == Key.Right) { scrub.Value = Math.Min(info.Duration, scrub.Value + (Keyboard.Modifiers == ModifierKeys.Shift ? 5 : 0.5)); e.Handled = true; }
            else if (e.Key == Key.I) startSlider.Value = Math.Min(scrub.Value, ed.End - 0.2);
            else if (e.Key == Key.O) endSlider.Value = Math.Max(scrub.Value, ed.Start + 0.2);
        }

        // =====================================================================
        // Export
        // =====================================================================

        string OutExt(string file)
        {
            if (ed.Format != "same") return ed.Format;
            string e = Formats.NormExt(file);
            string[] okV = { "mp4", "webm", "mov", "mkv", "avi", "wmv", "m4v", "mpg", "ogv", "flv" };
            string[] okA = { "mp3", "wav", "flac", "m4a", "ogg", "opus", "wma" };
            if (video) return okV.Contains(e) ? e : "mp4";
            return okA.Contains(e) ? e : "m4a";
        }

        void UpdateInfo()
        {
            if (sizeInfo == null) return;
            double len = ((ed.End > 0 ? ed.End : info.Duration) - ed.Start) / ed.Speed;
            string ext = OutExt(files[0]);
            string s = Clock(len);
            if (video && ext != "mp3" && info.Width > 0)
            {
                int w, h, cw, ch;
                ed.OutSize(info.Width, info.Height, out w, out h, out cw, out ch);
                if (ext == "gif") { if (w > 640) { h = (int)(h * 640.0 / w); w = 640; } }
                s += "  ·  " + w + " × " + h;
            }
            sizeInfo.Text = s + "  ·  " + ext.ToUpperInvariant();
        }

        /// <summary>Codec arguments for the chosen format and quality.</summary>
        string Codec(string ext)
        {
            string a = Converter.CodecArgs(ext);
            int[] x264 = { 18, 22, 27 }, vp9 = { 28, 33, 38 };
            a = a.Replace("-crf 20", "-crf " + x264[ed.Quality]).Replace("-crf 32", "-crf " + vp9[ed.Quality]);
            if (ed.Quality == 2) a = a.Replace("-b:a 192k", "-b:a 128k").Replace("-q:a 2", "-q:a 5").Replace("-q:a 5 -c", "-q:a 3 -c");
            if (ed.Quality == 0) a = a.Replace("-preset medium", "-preset slow");
            return a;
        }

        string BuildArgs(string src, MediaInfo mi, string textFile, string ext, out string pre, out double outLen)
        {
            double end = ed.End > 0 && Math.Abs(ed.End - info.Duration) > 0.05 ? ed.End : 0;
            double dur = (end > 0 ? end : mi.Duration) - ed.Start;
            // for other files of a batch, keep the trim only where it fits
            if (dur <= 0.1) { dur = mi.Duration; }
            pre = ed.Start > 0.01 ? "-ss " + Tools.N(ed.Start) : "";
            outLen = dur / ed.Speed;
            string t = end > 0 ? " -t " + Tools.N(dur) : "";

            bool audioOut = ext == "mp3" || !video;
            bool withAudio = mi.HasAudio && !ed.Mute;
            string af = mi.HasAudio ? ed.AudioChain(dur) : "";
            var sb = new StringBuilder();
            sb.Append(t.Trim());

            if (audioOut)
            {
                sb.Append(" -vn");
                if (af.Length > 0) sb.Append(" -af \"" + af + "\"");
                sb.Append(" " + Codec(ext));
                return sb.ToString().Trim();
            }

            string vf = ed.VideoChain(mi.Width, mi.Height, textFile, true, 0);
            if (ext == "gif")
            {
                int w, h, cw, ch;
                ed.OutSize(mi.Width, mi.Height, out w, out h, out cw, out ch);
                string chain = (vf.Length > 0 ? vf + "," : "") + "fps=" + (ed.Quality == 0 ? 15 : 12) + (w > 640 ? ",scale=640:-2:flags=lanczos" : "") +
                               ",split[x][y];[x]palettegen=stats_mode=diff[p];[y][p]paletteuse=dither=sierra2_4a";
                sb.Append(" -an -filter_complex \"" + chain + "\" -loop 0");
                return sb.ToString().Trim();
            }
            if (vf.Length > 0) sb.Append(" -vf \"" + vf + "\"");
            if (!withAudio) sb.Append(" -an");
            else if (af.Length > 0) sb.Append(" -af \"" + af + "\"");
            string codec = Codec(ext);
            if (!withAudio) codec = System.Text.RegularExpressions.Regex.Replace(codec, @"-c:a \S+( -b:a \S+)?( -q:a \S+)?( -ar \S+)?", "");
            sb.Append(" " + codec);
            return sb.ToString().Trim();
        }

        void Save()
        {
            if (saving) return;
            if (playing) Pause();
            saving = true;
            saveBtn.IsEnabled = false;
            busy.Visibility = Visibility.Visible;
            busyText.Text = "Exporting…";
            var list = files.ToArray();
            var outputs = new List<string>();
            var errors = new List<string>();
            var t = new Thread(delegate ()
            {
                for (int i = 0; i < list.Length; i++)
                {
                    string src = list[i];
                    string tf = null, outPath = null;
                    int n = i;
                    try
                    {
                        var mi = i == 0 ? info : Tools.Probe(src);
                        if (!string.IsNullOrWhiteSpace(ed.Text.Text) && video) tf = WriteTextFile(src, ed.Text.Text);
                        string ext = OutExt(src);
                        outPath = Converter.UniquePath(src, ext, " (edited)");
                        string pre; double len;
                        string args = BuildArgs(src, mi, tf, ext, out pre, out len);
                        Converter.RunFfmpeg(pre, src, outPath, args, delegate (double f)
                        {
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                busyText.Text = (list.Length > 1 ? "Exporting " + (n + 1) + " of " + list.Length + " — " : "Exporting… ") + (int)(f * 100) + "%";
                            }));
                        }, len);
                        outputs.Add(outPath);
                    }
                    catch (Exception ex) { errors.Add(System.IO.Path.GetFileName(src) + ": " + ex.Message); }
                    finally { if (tf != null) try { File.Delete(tf); } catch { } }
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    saving = false;
                    if (Finished != null) Finished(outputs, errors);
                    Close();
                }));
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
