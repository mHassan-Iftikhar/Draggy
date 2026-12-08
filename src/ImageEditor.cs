using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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
    /// <summary>Text added on top of an image. Size is a percentage of the image width; Pos is the centre (0..1) in the cropped picture.</summary>
    public class TextSpec
    {
        public string Text = "";
        public string Font = "Segoe UI";
        public double Size = 8;
        public Color Color = Colors.White;
        public bool Bold = true, Shadow = true, Box = false;
        public Point Pos = new Point(0.5, 0.85);

        public bool Empty { get { return string.IsNullOrWhiteSpace(Text); } }

        /// <summary>Draws the text into area; returns its bounds. Used for both the preview and the saved file, so they match.</summary>
        public Rect Draw(DrawingContext dc, Rect area)
        {
            if (Empty || area.Width < 2) return Rect.Empty;
            double em = Math.Max(4, Size / 100.0 * area.Width);
            var tf = new Typeface(new FontFamily(Font), FontStyles.Normal, Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
            var ft = new FormattedText(Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, em, new SolidColorBrush(Color), 1.0);
            ft.TextAlignment = TextAlignment.Center;
            ft.MaxTextWidth = area.Width * 0.92;
            double cx = area.X + Pos.X * area.Width, cy = area.Y + Pos.Y * area.Height;
            var origin = new Point(cx - ft.MaxTextWidth / 2, cy - ft.Height / 2);
            var bounds = new Rect(cx - ft.Width / 2, cy - ft.Height / 2, ft.Width, ft.Height);
            if (Box)
            {
                double pad = em * 0.35;
                var r = new Rect(bounds.X - pad, bounds.Y - pad * 0.5, bounds.Width + pad * 2, bounds.Height + pad);
                double lum = 0.299 * Color.R + 0.587 * Color.G + 0.114 * Color.B;
                var bg = lum > 140 ? Color.FromArgb(160, 0, 0, 0) : Color.FromArgb(200, 255, 255, 255);
                dc.DrawRoundedRectangle(new SolidColorBrush(bg), null, r, pad * 0.7, pad * 0.7);
            }
            else if (Shadow)
            {
                double lum = 0.299 * Color.R + 0.587 * Color.G + 0.114 * Color.B;
                var sc = lum > 100 ? Color.FromArgb(150, 0, 0, 0) : Color.FromArgb(150, 255, 255, 255);
                var g = ft.BuildGeometry(new Point(origin.X + em * 0.035, origin.Y + em * 0.045));
                dc.DrawGeometry(new SolidColorBrush(sc), null, g);
            }
            dc.DrawText(ft, origin);
            return bounds;
        }

        public TextSpec Clone() { return (TextSpec)MemberwiseClone(); }
    }

    /// <summary>Everything the user set in the editor, applied the same way to every file.</summary>
    public class ImageEdit
    {
        public int Rot;                      // quarter turns clockwise
        public bool FlipH, FlipV;
        public Rect Crop = new Rect(0, 0, 1, 1);   // normalised, in the rotated picture
        public double Aspect;                // 0 free, -1 original, else w/h
        public double CropFill = 1;          // crop width / widest crop of that aspect (for other files)
        public bool Auto;
        public Adjust Adj = new Adjust();
        public TextSpec Text = new TextSpec();
        public string Format = "same";
        public int Quality = 90;
        public double Scale = 1;
        public int ExactW, ExactH;           // > 0: every picture comes out exactly this size

        public static BitmapSource Orient(BitmapSource img, int rot, bool fh, bool fv)
        {
            if (rot % 4 == 0 && !fh && !fv) return img;
            var tg = new TransformGroup();
            if (fh || fv) tg.Children.Add(new ScaleTransform(fh ? -1 : 1, fv ? -1 : 1));
            if (rot % 4 != 0) tg.Children.Add(new RotateTransform(90 * (rot % 4)));
            var tb = new TransformedBitmap(img, tg);
            tb.Freeze();
            return tb;
        }

        /// <summary>Largest rect of aspect ar (w/h, in pixels) inside W×H, as a normalised size.</summary>
        public static Size MaxCrop(double W, double H, double ar)
        {
            double w = W, h = W / ar;
            if (h > H) { h = H; w = H * ar; }
            return new Size(w / W, h / H);
        }

        public Int32Rect CropFor(int W, int H, bool first)
        {
            Rect c = Crop;
            if (!first && Aspect > 0)
            {
                var m = MaxCrop(W, H, Aspect);
                double w = m.Width * CropFill, h = m.Height * CropFill;
                double cx = Crop.X + Crop.Width / 2, cy = Crop.Y + Crop.Height / 2;
                c = new Rect(Math.Max(0, Math.Min(1 - w, cx - w / 2)), Math.Max(0, Math.Min(1 - h, cy - h / 2)), w, h);
            }
            int x = (int)Math.Round(c.X * W), y = (int)Math.Round(c.Y * H);
            int cw = Math.Max(1, Math.Min(W - x, (int)Math.Round(c.Width * W)));
            int ch = Math.Max(1, Math.Min(H - y, (int)Math.Round(c.Height * H)));
            return new Int32Rect(x, y, cw, ch);
        }

        /// <summary>Full-resolution result for one file.</summary>
        public BitmapSource Render(string file, bool first)
        {
            BitmapSource img = Orient(Converter.ReadImage(file), Rot, FlipH, FlipV);
            int W = img.PixelWidth, H = img.PixelHeight;
            var r = CropFor(W, H, first);
            if (r.X != 0 || r.Y != 0 || r.Width != W || r.Height != H) img = new CroppedBitmap(img, r);
            if (Auto) img = Pixels.AutoEnhance(img);
            img = Pixels.Apply(img, Adj);
            if (ExactW > 0 && ExactH > 0) img = Tools.ExactSize(img, ExactW, ExactH, "fill");
            else if (Scale < 0.999) img = Tools.Scale(img, Scale);
            if (!Text.Empty)
            {
                int w = img.PixelWidth, h = img.PixelHeight;
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawImage(img, new Rect(0, 0, w, h));
                    Text.Draw(dc, new Rect(0, 0, w, h));
                }
                var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                rtb.Freeze();
                img = rtb;
            }
            return img;
        }

        public string OutExt(string file, BitmapSource result)
        {
            if (Format != "same") return Format;
            string e = Formats.NormExt(file);
            if (Converter.WritableImage.Contains(e)) return e;
            return Converter.HasAlpha(result) ? "png" : "jpg";
        }
    }

    /// <summary>Image editor: crop, rotate, adjust colours, filters, text, resize and export. Opens from "Tools › Edit…".</summary>
    class ImageEditor : Window
    {
        public event Action<List<string>, List<string>> Finished;   // outputs, errors

        readonly EditorKit k = new EditorKit();
        readonly string[] files;
        readonly ImageEdit ed = new ImageEdit();
        int cur;                  // which file is previewed
        int fullW, fullH;         // its real size
        readonly List<Border> stripItems = new List<Border>();
        ChipRow outSizeChips;
        TextBox exactW, exactH;
        TextBlock subLabel;

        BitmapSource source;      // first file, EXIF-oriented, at most 1600 px
        BitmapSource oriented;    // source with rotation/flip
        BitmapSource autoBase;    // oriented + auto enhance (cached)
        BitmapSource shown;       // what the stage shows

        readonly Grid stageHost;
        readonly Canvas stage;
        readonly Image picture = new Image { Stretch = Stretch.Fill };
        readonly Image textLayer = new Image { IsHitTestVisible = false };
        readonly Rectangle[] shades = new Rectangle[4];
        readonly Rectangle frame = new Rectangle { StrokeThickness = 1.5, IsHitTestVisible = false };
        readonly Rectangle[] handles = new Rectangle[4];
        readonly Line[] thirds = new Line[4];
        readonly Border busy;
        readonly TextBlock busyText, sizeInfo, compareHint;
        readonly List<Border> tabItems;
        readonly List<FrameworkElement> pages = new List<FrameworkElement>();
        readonly Border saveBtn;
        readonly DispatcherTimer renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        int tab;
        Rect imgRect;             // where the picture sits on the stage
        Rect textBounds = Rect.Empty;
        bool comparing, saving;

        // drag state
        string drag;              // "move", "nw", "ne", "sw", "se", "new", "text"
        Point dragStart; Rect cropStart; Point textStart;

        ChipRow aspectChips, filterChips, formatChips, sizeChips;
        readonly List<Slider> adjustSliders = new List<Slider>();
        Slider qualitySlider;
        FrameworkElement qualityRow;
        TextBox textBox;
        readonly List<Image> filterThumbs = new List<Image>();
        static readonly string[] FilterIds = { "none", "vivid", "warm", "cool", "fade", "bw", "noir", "sepia", "invert" };
        static readonly string[] FilterNames = { "Original", "Vivid", "Warm", "Cool", "Fade", "B&W", "Noir", "Sepia", "Invert" };

        public ImageEditor(string[] files, bool cropFirst)
        {
            this.files = files;
            k.Dress(this);
            Title = files.Length == 1 ? "Edit — " + System.IO.Path.GetFileName(files[0]) : "Edit " + files.Length + " images";
            Width = 1180; Height = 760;

            LoadSource(0);

            var root = new Grid { Background = k.PanelB };
            root.ColumnDefinitions.Add(new ColumnDefinition());
            var sideCol = new ColumnDefinition { Width = new GridLength(320) };
            root.ColumnDefinitions.Add(sideCol);
            EditorKit.FitEditor(this, 1180, 760, 880, 560, sideCol);

            // ---------------- stage ----------------
            stage = new Canvas { Background = k.StageB, ClipToBounds = true };
            stageHost = new Grid { Background = k.StageB };
            stageHost.Children.Add(stage);
            stage.Children.Add(picture);
            var shadeBrush = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));
            for (int i = 0; i < 4; i++) { shades[i] = new Rectangle { Fill = shadeBrush, IsHitTestVisible = false }; stage.Children.Add(shades[i]); }
            for (int i = 0; i < 4; i++) { thirds[i] = new Line { Stroke = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), StrokeThickness = 1, IsHitTestVisible = false }; stage.Children.Add(thirds[i]); }
            frame.Stroke = Brushes.White;
            stage.Children.Add(frame);
            for (int i = 0; i < 4; i++)
            {
                handles[i] = new Rectangle { Width = 14, Height = 14, Fill = Brushes.White, Stroke = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), StrokeThickness = 1, RadiusX = 3, RadiusY = 3, IsHitTestVisible = false };
                stage.Children.Add(handles[i]);
            }
            stage.Children.Add(textLayer);

            compareHint = new TextBlock
            {
                Text = "Hold to compare", FontFamily = EditorKit.UiFont, FontSize = 12, Foreground = Brushes.White,
                Margin = new Thickness(10, 5, 10, 6)
            };
            var compare = new Border
            {
                Child = compareHint, Background = new SolidColorBrush(Color.FromArgb(150, 20, 20, 20)), CornerRadius = new CornerRadius(6),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(14), Cursor = Cursors.Hand
            };
            compare.MouseLeftButtonDown += delegate { comparing = true; compare.CaptureMouse(); ShowPicture(); };
            compare.MouseLeftButtonUp += delegate { comparing = false; compare.ReleaseMouseCapture(); ShowPicture(); };
            stageHost.Children.Add(compare);

            busyText = new TextBlock { FontFamily = EditorKit.UiFont, FontSize = 14, Foreground = Brushes.White, Margin = new Thickness(18, 10, 18, 12) };
            busy = new Border
            {
                Child = busyText, Background = new SolidColorBrush(Color.FromArgb(200, 20, 20, 20)), CornerRadius = new CornerRadius(8),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed
            };
            stageHost.Children.Add(busy);

            stage.SizeChanged += delegate { Layout(); };
            stage.MouseLeftButtonDown += StageDown;
            stage.MouseMove += StageMove;
            stage.MouseLeftButtonUp += delegate { if (drag != null) { drag = null; stage.ReleaseMouseCapture(); } };
            if (files.Length > 1)
            {
                var dock = new DockPanel { Background = k.StageB };
                var strip = Filmstrip();
                DockPanel.SetDock(strip, Dock.Bottom);
                dock.Children.Add(strip);
                dock.Children.Add(stageHost);
                root.Children.Add(dock);
            }
            else root.Children.Add(stageHost);

            // ---------------- panel ----------------
            var panel = new DockPanel { Margin = new Thickness(20, 18, 20, 18) };
            Grid.SetColumn(panel, 1);
            var side = new Border { BorderBrush = k.BorderB, BorderThickness = new Thickness(1, 0, 0, 0) };
            Grid.SetColumn(side, 1);
            root.Children.Add(side);

            var head = new StackPanel();
            var title = k.Label(files.Length == 1 ? System.IO.Path.GetFileName(files[0]) : files.Length + " images", 15, false, true);
            head.Children.Add(title);
            subLabel = k.Label("", 12, true, false);
            subLabel.Margin = new Thickness(0, 2, 0, 14);
            head.Children.Add(subLabel);
            UpdateSub();
            List<Border> tabsOut;
            head.Children.Add(k.Tabs(new[] { "Crop", "Adjust", "Filters", "Text", "Export" }, SelectTab, out tabsOut));
            tabItems = tabsOut;
            DockPanel.SetDock(head, Dock.Top);
            panel.Children.Add(head);

            // footer
            var foot = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            var infoRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var resetLink = k.Label("Reset all", 12, false, false);
            resetLink.Foreground = k.AccentB; resetLink.Cursor = Cursors.Hand; resetLink.Margin = new Thickness(10, 0, 0, 0);
            resetLink.ToolTip = "Undo every change";
            resetLink.MouseLeftButtonUp += delegate { if (!saving) ResetAll(); };
            DockPanel.SetDock(resetLink, Dock.Right);
            infoRow.Children.Add(resetLink);
            sizeInfo = k.Label("", 12, true, false);
            infoRow.Children.Add(sizeInfo);
            foot.Children.Add(infoRow);
            var buttons = new Grid();
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            buttons.ColumnDefinitions.Add(new ColumnDefinition());
            var cancel = k.Button("Cancel", false, delegate { if (!saving) Close(); });
            cancel.MinWidth = 0;
            saveBtn = k.Button(files.Length == 1 ? "Save copy" : "Save " + files.Length, true, Save);
            saveBtn.MinWidth = 0;
            Grid.SetColumn(saveBtn, 2);
            buttons.Children.Add(cancel); buttons.Children.Add(saveBtn);
            foot.Children.Add(buttons);
            DockPanel.SetDock(foot, Dock.Bottom);
            panel.Children.Add(foot);

            var pageHost = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            pages.Add(CropPage()); pages.Add(AdjustPage()); pages.Add(FiltersPage()); pages.Add(TextPage()); pages.Add(ExportPage());
            foreach (var p in pages)
            {
                var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = p, Padding = new Thickness(0, 0, 4, 0) };
                pageHost.Children.Add(sv);
            }
            panel.Children.Add(pageHost);
            root.Children.Add(panel);
            Content = root;

            renderTimer.Tick += delegate { renderTimer.Stop(); RenderPreview(); };
            PreviewKeyDown += OnKey;
            Closing += delegate (object s, System.ComponentModel.CancelEventArgs e) { if (saving) e.Cancel = true; };
            if (cropFirst) Title = files.Length == 1 ? "Crop — " + System.IO.Path.GetFileName(files[0]) : "Crop " + files.Length + " images";
            SelectTab(0);
            RenderPreview();
            UpdateInfo();
        }

        // =====================================================================
        // Panel pages
        // =====================================================================

        StackPanel Page() { return new StackPanel(); }

        FrameworkElement CropPage()
        {
            var p = Page();
            p.Children.Add(k.Header("Aspect ratio"));
            var names = new[] { "Free", "Original", "1:1", "4:5", "3:2", "4:3", "16:9", "9:16" };
            aspectChips = k.Chips(names, 0, delegate (int i)
            {
                double[] ar = { 0, -1, 1, 0.8, 1.5, 4.0 / 3, 16.0 / 9, 9.0 / 16 };
                if (outSizeChips != null && ed.ExactW > 0) { outSizeChips.Select(0, false); ed.ExactW = ed.ExactH = 0; }
                SetAspect(ar[i]);
            });
            p.Children.Add(aspectChips);

            p.Children.Add(k.Header("Output size"));
            string[] sizes = { "", "1080x1080", "1080x1350", "1920x1080", "1080x1920", "custom" };
            exactW = k.Field("1200", false); exactH = k.Field("800", false);
            exactW.Width = 80; exactH.Width = 80;
            var fields = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4), Visibility = Visibility.Collapsed };
            fields.Children.Add(exactW);
            var xl = k.Label("×", 14, true, false); xl.Margin = new Thickness(8, 4, 8, 0);
            fields.Children.Add(xl); fields.Children.Add(exactH);
            var pxl = k.Label("px", 12.5, true, false); pxl.Margin = new Thickness(8, 6, 0, 0);
            fields.Children.Add(pxl);
            outSizeChips = k.Chips(new[] { "Any", "1080²", "1080×1350", "1920×1080", "1080×1920", "Custom" }, 0, delegate (int i)
            {
                fields.Visibility = i == 5 ? Visibility.Visible : Visibility.Collapsed;
                if (i == 0) { ed.ExactW = ed.ExactH = 0; aspectChips.Select(0, false); SetAspect(0); return; }
                if (i == 5) { ApplyExact(); return; }
                var wh = sizes[i].Split('x');
                SetExact(int.Parse(wh[0]), int.Parse(wh[1]));
            });
            TextChangedEventHandler changed = delegate { if (outSizeChips.Selected == 5) ApplyExact(); };
            exactW.TextChanged += changed; exactH.TextChanged += changed;
            p.Children.Add(outSizeChips);
            p.Children.Add(fields);
            if (files.Length > 1)
            {
                var same = k.Label("Every image gets the same crop and comes out at this exact size.", 12, true, false);
                same.TextWrapping = TextWrapping.Wrap; same.Margin = new Thickness(0, 0, 0, 2);
                p.Children.Add(same);
            }

            p.Children.Add(k.Header("Rotate & flip"));
            var row = new WrapPanel();
            row.Children.Add(k.ActionChip("⟲  Left", delegate { Rotate(-1); }));
            row.Children.Add(k.ActionChip("⟳  Right", delegate { Rotate(1); }));
            row.Children.Add(k.ActionChip("⇋  Flip", delegate { ed.FlipH = !ed.FlipH; Reorient(false); }));
            row.Children.Add(k.ActionChip("⇵  Flip", delegate { ed.FlipV = !ed.FlipV; Reorient(false); }));
            p.Children.Add(row);
            var hint = k.Label("Drag the corners to crop, or drag inside to move the frame.", 12, true, false);
            hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 14, 0, 0);
            p.Children.Add(hint);
            p.Children.Add(k.ActionChip("Reset crop", delegate { aspectChips.Select(0, false); outSizeChips.Select(0, false); ed.ExactW = ed.ExactH = 0; ed.Aspect = 0; ed.Crop = new Rect(0, 0, 1, 1); Layout(); UpdateInfo(); }));
            return p;
        }

        FrameworkElement AdjustPage()
        {
            var p = Page();
            var auto = k.Toggle("✦  Auto enhance", false, delegate (bool on) { ed.Auto = on; autoBase = null; Schedule(); });
            auto.Margin = new Thickness(0, 10, 0, 6);
            auto.HorizontalAlignment = HorizontalAlignment.Left;
            p.Children.Add(auto);
            p.Children.Add(k.Header("Light"));
            Func<double, string> signed = v => v > 0 ? "+" + v : v.ToString();
            adjustSliders.Add(k.SliderRow(p, "Exposure", -100, 100, 0, 0, signed, v => { ed.Adj.Exposure = v; Schedule(); }));
            adjustSliders.Add(k.SliderRow(p, "Brightness", -100, 100, 0, 0, signed, v => { ed.Adj.Brightness = v; Schedule(); }));
            adjustSliders.Add(k.SliderRow(p, "Contrast", -100, 100, 0, 0, signed, v => { ed.Adj.Contrast = v; Schedule(); }));
            adjustSliders.Add(k.SliderRow(p, "Vignette", 0, 100, 0, 0, v => v.ToString(), v => { ed.Adj.Vignette = v; Schedule(); }));
            p.Children.Add(k.Header("Colour"));
            adjustSliders.Add(k.SliderRow(p, "Saturation", -100, 100, 0, 0, signed, v => { ed.Adj.Saturation = v; Schedule(); }));
            adjustSliders.Add(k.SliderRow(p, "Warmth", -100, 100, 0, 0, signed, v => { ed.Adj.Warmth = v; Schedule(); }));
            adjustSliders.Add(k.SliderRow(p, "Tint", -100, 100, 0, 0, signed, v => { ed.Adj.Tint = v; Schedule(); }));
            adjustSliders.Add(k.SliderRow(p, "Hue", -180, 180, 0, 0, v => (v > 0 ? "+" : "") + v + "°", v => { ed.Adj.Hue = v; Schedule(); }));
            return p;
        }

        FrameworkElement FiltersPage()
        {
            var p = Page();
            p.Children.Add(k.Header("Filters"));
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
            var thumbBase = Tools.FitWithin(source, 160);
            var tiles = new List<Border>();
            filterChips = new ChipRow(k);
            for (int i = 0; i < FilterIds.Length; i++)
            {
                int idx = i;
                var img = new Image { Source = Pixels.Apply(thumbBase, new Adjust { Filter = FilterIds[i] }), Stretch = Stretch.UniformToFill, Height = 62 };
                filterThumbs.Add(img);
                var stack = new StackPanel();
                stack.Children.Add(new Border { CornerRadius = new CornerRadius(5), Child = img, Margin = new Thickness(0, 0, 0, 4) });
                var lbl = k.Label(FilterNames[i], 12, false, false);
                lbl.HorizontalAlignment = HorizontalAlignment.Center;
                stack.Children.Add(lbl);
                var tile = new Border { Child = stack, Padding = new Thickness(4), Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1.5), Cursor = Cursors.Hand };
                tile.MouseLeftButtonUp += delegate { SelectFilter(idx); };
                tiles.Add(tile);
                grid.Children.Add(tile);
            }
            filterChips.Items.AddRange(tiles);
            p.Children.Add(grid);
            SelectFilter(0);
            return p;
        }

        void SelectFilter(int i)
        {
            ed.Adj.Filter = FilterIds[i];
            for (int n = 0; n < filterChips.Items.Count; n++)
            {
                filterChips.Items[n].BorderBrush = n == i ? k.AccentB : Brushes.Transparent;
                filterChips.Items[n].Background = n == i ? k.Tint(k.T.Dark ? (byte)40 : (byte)24) : Brushes.Transparent;
            }
            filterChips.Selected = i;
            Schedule();
        }

        FrameworkElement TextPage()
        {
            var p = Page();
            p.Children.Add(k.Header("Text"));
            textBox = k.Field("", true);
            textBox.TextChanged += delegate { ed.Text.Text = textBox.Text; DrawTextLayer(); };
            p.Children.Add(textBox);
            var hint = k.Label("Drag the text on the picture to move it.", 12, true, false);
            hint.Margin = new Thickness(0, 6, 0, 0);
            p.Children.Add(hint);

            p.Children.Add(k.Header("Font"));
            var fonts = new[] { "Segoe UI", "Georgia", "Impact", "Consolas", "Segoe Script" };
            p.Children.Add(k.Chips(new[] { "Sans", "Serif", "Impact", "Mono", "Script" }, 0, delegate (int i) { ed.Text.Font = fonts[i]; DrawTextLayer(); }));
            k.SliderRow(p, "Size", 2, 30, ed.Text.Size, 8, v => v + "%", v => { ed.Text.Size = v; DrawTextLayer(); });

            p.Children.Add(k.Header("Colour"));
            var colors = new[] { Colors.White, Color.FromRgb(0x11, 0x11, 0x11), Color.FromRgb(0xFF, 0xD4, 0x3B), Color.FromRgb(0xFF, 0x5A, 0x4E), Color.FromRgb(0x3B, 0xD1, 0x6F), Color.FromRgb(0x4F, 0x8C, 0xFF), Color.FromRgb(0xC0, 0x84, 0xFC), k.T.Accent };
            var sw = new WrapPanel();
            var swatches = new List<Border>();
            for (int i = 0; i < colors.Length; i++)
            {
                int idx = i;
                var s = k.Swatch(colors[i], i == 0, delegate
                {
                    ed.Text.Color = colors[idx];
                    for (int n = 0; n < swatches.Count; n++) swatches[n].BorderBrush = n == idx ? k.AccentB : Brushes.Transparent;
                    DrawTextLayer();
                });
                swatches.Add(s); sw.Children.Add(s);
            }
            p.Children.Add(sw);

            p.Children.Add(k.Header("Style"));
            var st = new WrapPanel();
            st.Children.Add(k.Toggle("Bold", true, delegate (bool on) { ed.Text.Bold = on; DrawTextLayer(); }));
            st.Children.Add(k.Toggle("Shadow", true, delegate (bool on) { ed.Text.Shadow = on; DrawTextLayer(); }));
            st.Children.Add(k.Toggle("Label", false, delegate (bool on) { ed.Text.Box = on; DrawTextLayer(); }));
            p.Children.Add(st);

            p.Children.Add(k.Header("Position"));
            p.Children.Add(k.Chips(new[] { "Top", "Middle", "Bottom" }, 2, delegate (int i)
            {
                double[] ys = { 0.12, 0.5, 0.86 };
                ed.Text.Pos = new Point(0.5, ys[i]);
                DrawTextLayer();
            }));
            return p;
        }

        FrameworkElement ExportPage()
        {
            var p = Page();
            p.Children.Add(k.Header("Format"));
            string same = Formats.NormExt(files[0]).ToUpperInvariant();
            var fmts = new[] { "same", "png", "jpg", "webp", "avif", "pdf" };
            var labels = new[] { files.Length == 1 && Converter.WritableImage.Contains(Formats.NormExt(files[0])) ? "Same (" + same + ")" : "Same", "PNG", "JPG", "WEBP", "AVIF", "PDF" };
            formatChips = k.Chips(labels, 0, delegate (int i) { ed.Format = fmts[i]; UpdateQualityVisibility(); UpdateInfo(); });
            p.Children.Add(formatChips);

            var q = Page();
            qualitySlider = k.SliderRow(q, "Quality", 40, 100, ed.Quality, 90, v => v.ToString(), v => { ed.Quality = (int)v; });
            q.Margin = new Thickness(0, 10, 0, 0);
            qualityRow = q;
            p.Children.Add(q);

            p.Children.Add(k.Header("Size"));
            double[] scales = { 1, 0.75, 0.5, 0.25 };
            sizeChips = k.Chips(new[] { "100%", "75%", "50%", "25%" }, 0, delegate (int i) { ed.Scale = scales[i]; UpdateInfo(); });
            p.Children.Add(sizeChips);

            var note = k.Label("Your original is never changed — a new file is saved next to it.", 12, true, false);
            note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 16, 0, 0);
            p.Children.Add(note);
            UpdateQualityVisibility();
            return p;
        }

        void UpdateQualityVisibility()
        {
            if (qualityRow == null) return;
            string f = ed.Format == "same" ? Formats.NormExt(files[0]) : ed.Format;
            bool lossy = f == "jpg" || f == "webp" || f == "avif" || f == "jxl" || f == "pdf";
            qualityRow.Visibility = lossy ? Visibility.Visible : Visibility.Collapsed;
        }

        void SelectTab(int i)
        {
            tab = i;
            for (int n = 0; n < tabItems.Count; n++)
            {
                k.StyleTab(tabItems[n], n == i);
                ((FrameworkElement)pages[n].Parent).Visibility = n == i ? Visibility.Visible : Visibility.Collapsed;
            }
            if (i == 3 && textBox != null) Dispatcher.BeginInvoke(new Action(delegate { textBox.Focus(); }), DispatcherPriority.Input);
            Layout();
        }

        // =====================================================================
        // Preview
        // =====================================================================

        void Schedule() { renderTimer.Stop(); renderTimer.Start(); }

        void RenderPreview()
        {
            BitmapSource b = oriented;
            if (ed.Auto) { if (autoBase == null) autoBase = Pixels.AutoEnhance(oriented); b = autoBase; }
            shown = Pixels.Apply(b, ed.Adj);
            ShowPicture();
        }

        void ShowPicture() { picture.Source = comparing ? oriented : shown; }

        void Reorient(bool resetCrop)
        {
            oriented = ImageEdit.Orient(source, ed.Rot, ed.FlipH, ed.FlipV);
            autoBase = null;
            if (resetCrop) { ed.Crop = new Rect(0, 0, 1, 1); if (ed.Aspect != 0) SetAspect(ed.Aspect); }
            RenderPreview();
            Layout();
            UpdateInfo();
        }

        void Rotate(int dir)
        {
            ed.Rot = ((ed.Rot + dir) % 4 + 4) % 4;
            Reorient(true);
        }

        void SetAspect(double a)
        {
            ed.Aspect = a;
            if (a != 0)
            {
                double W = oriented.PixelWidth, H = oriented.PixelHeight;
                double ar = a < 0 ? W / H : a;
                var m = ImageEdit.MaxCrop(W, H, ar);
                ed.Crop = new Rect((1 - m.Width) / 2, (1 - m.Height) / 2, m.Width, m.Height);
                ed.CropFill = 1;
            }
            Layout();
            UpdateInfo();
        }

        void SetExact(int w, int h)
        {
            ed.ExactW = w; ed.ExactH = h;
            aspectChips.Select(-1, false);
            SetAspect((double)w / h);
        }

        void ApplyExact()
        {
            int w, h;
            if (int.TryParse(exactW.Text.Trim(), out w) && int.TryParse(exactH.Text.Trim(), out h) && w > 0 && h > 0 && w <= 20000 && h <= 20000) SetExact(w, h);
        }

        void LoadSource(int index)
        {
            cur = index;
            var full = Converter.ReadImage(files[index]);
            fullW = full.PixelWidth; fullH = full.PixelHeight;
            source = Tools.FitWithin(full, 1600);
            oriented = ImageEdit.Orient(source, ed.Rot, ed.FlipH, ed.FlipV);
            autoBase = null;
        }

        void ShowFile(int index)
        {
            if (index == cur || saving) return;
            // keep the crop: same aspect and relative size, recentred for this picture
            var keepCenter = new Point(ed.Crop.X + ed.Crop.Width / 2, ed.Crop.Y + ed.Crop.Height / 2);
            try { LoadSource(index); }
            catch (Exception ex) { busyText.Text = ex.Message; return; }
            if (ed.Aspect != 0)
            {
                double W = oriented.PixelWidth, H = oriented.PixelHeight;
                var m = ImageEdit.MaxCrop(W, H, PixelAspect());
                double w = m.Width * (ed.Aspect > 0 ? ed.CropFill : 1), h = m.Height * (ed.Aspect > 0 ? ed.CropFill : 1);
                ed.Crop = new Rect(Math.Max(0, Math.Min(1 - w, keepCenter.X - w / 2)), Math.Max(0, Math.Min(1 - h, keepCenter.Y - h / 2)), w, h);
            }
            for (int n = 0; n < stripItems.Count; n++) stripItems[n].BorderBrush = n == cur ? k.AccentB : Brushes.Transparent;
            UpdateSub();
            RenderPreview();
            Layout();
            UpdateInfo();
        }

        void UpdateSub()
        {
            if (subLabel == null) return;
            subLabel.Text = files.Length == 1 ? fullW + " × " + fullH + " px"
                : "Image " + (cur + 1) + " of " + files.Length + "  ·  settings apply to all";
        }

        FrameworkElement Filmstrip()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 0, 16, 14) };
            for (int i = 0; i < files.Length && i < 200; i++)
            {
                int idx = i;
                var img = new Image { Height = 52, MaxWidth = 90, Stretch = Stretch.Uniform };
                var b = new Border { Child = img, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(2), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6), Cursor = Cursors.Hand, ToolTip = System.IO.Path.GetFileName(files[i]), BorderBrush = i == 0 ? k.AccentB : Brushes.Transparent };
                b.MouseLeftButtonUp += delegate { ShowFile(idx); };
                stripItems.Add(b);
                row.Children.Add(b);
            }
            // thumbnails load on one STA thread (WPF imaging needs STA)
            var list = files.Take(200).ToArray();
            var th = new Thread(delegate ()
            {
                for (int i = 0; i < list.Length; i++)
                {
                    int idx = i;
                    try
                    {
                        var t = Tools.FitWithin(Converter.ReadImage(list[i]), 180);
                        if (!t.IsFrozen) t.Freeze();
                        Dispatcher.BeginInvoke(new Action(delegate { ((Image)stripItems[idx].Child).Source = t; }));
                    }
                    catch { }
                }
            });
            th.SetApartmentState(ApartmentState.STA); th.IsBackground = true; th.Start();
            return new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = row };
        }

        double PixelAspect() { return ed.Aspect < 0 ? (double)oriented.PixelWidth / oriented.PixelHeight : ed.Aspect; }

        /// <summary>Places the picture. While cropping, the whole picture is shown; on other tabs the crop fills the stage.</summary>
        void Layout()
        {
            double sw = stage.ActualWidth, sh = stage.ActualHeight;
            if (sw < 10 || sh < 10 || oriented == null) return;
            double W = oriented.PixelWidth, H = oriented.PixelHeight;
            const double pad = 36;
            bool cropping = tab == 0;
            Rect c = ed.Crop;
            double vw = cropping ? W : W * c.Width, vh = cropping ? H : H * c.Height;
            double s = Math.Min((sw - pad * 2) / vw, (sh - pad * 2) / vh);
            double dispW = W * s, dispH = H * s;
            double x = (sw - vw * s) / 2 - (cropping ? 0 : c.X * dispW);
            double y = (sh - vh * s) / 2 - (cropping ? 0 : c.Y * dispH);
            imgRect = new Rect(x, y, dispW, dispH);

            Canvas.SetLeft(picture, x); Canvas.SetTop(picture, y);
            picture.Width = dispW; picture.Height = dispH;
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);

            Rect cr = CropOnStage();
            // shades: dim while cropping, hide outside entirely otherwise
            var shadeFill = cropping ? (Brush)new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)) : k.StageB;
            Place(shades[0], 0, 0, sw, Math.Max(0, cr.Top));
            Place(shades[1], 0, cr.Bottom, sw, Math.Max(0, sh - cr.Bottom));
            Place(shades[2], 0, cr.Top, Math.Max(0, cr.Left), cr.Height);
            Place(shades[3], cr.Right, cr.Top, Math.Max(0, sw - cr.Right), cr.Height);
            foreach (var r in shades) r.Fill = shadeFill;

            var vis = cropping ? Visibility.Visible : Visibility.Collapsed;
            frame.Visibility = vis;
            Place(frame, cr.X, cr.Y, cr.Width, cr.Height);
            Point[] corners = { cr.TopLeft, cr.TopRight, cr.BottomLeft, cr.BottomRight };
            for (int i = 0; i < 4; i++)
            {
                handles[i].Visibility = vis;
                Canvas.SetLeft(handles[i], corners[i].X - 7); Canvas.SetTop(handles[i], corners[i].Y - 7);
            }
            for (int i = 0; i < 4; i++)
            {
                thirds[i].Visibility = cropping && drag != null ? Visibility.Visible : Visibility.Collapsed;
                if (i < 2) { double xx = cr.X + cr.Width * (i + 1) / 3; thirds[i].X1 = xx; thirds[i].X2 = xx; thirds[i].Y1 = cr.Top; thirds[i].Y2 = cr.Bottom; }
                else { double yy = cr.Y + cr.Height * (i - 1) / 3; thirds[i].Y1 = yy; thirds[i].Y2 = yy; thirds[i].X1 = cr.Left; thirds[i].X2 = cr.Right; }
            }
            DrawTextLayer();
        }

        static void Place(FrameworkElement e, double x, double y, double w, double h)
        {
            Canvas.SetLeft(e, x); Canvas.SetTop(e, y);
            e.Width = Math.Max(0, w); e.Height = Math.Max(0, h);
        }

        Rect CropOnStage()
        {
            var c = ed.Crop;
            return new Rect(imgRect.X + c.X * imgRect.Width, imgRect.Y + c.Y * imgRect.Height, c.Width * imgRect.Width, c.Height * imgRect.Height);
        }

        void DrawTextLayer()
        {
            double sw = stage.ActualWidth, sh = stage.ActualHeight;
            if (sw < 1 || sh < 1) return;
            var g = new DrawingGroup();
            using (var dc = g.Open())
            {
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, sw, sh));   // fixes the drawing's bounds to the stage
                textBounds = ed.Text.Draw(dc, CropOnStage());
            }
            textLayer.Source = new DrawingImage(g);
            Canvas.SetLeft(textLayer, 0); Canvas.SetTop(textLayer, 0);
            textLayer.Width = sw; textLayer.Height = sh;
        }

        // =====================================================================
        // Mouse: crop and text dragging
        // =====================================================================

        void StageDown(object sender, MouseButtonEventArgs e)
        {
            if (saving) return;
            Point p = e.GetPosition(stage);
            Rect cr = CropOnStage();
            drag = null;
            if (!textBounds.IsEmpty && (tab == 3 || tab != 0) && Inflate(textBounds, 8).Contains(p)) { drag = "text"; textStart = ed.Text.Pos; }
            else if (tab == 0)
            {
                string[] ids = { "nw", "ne", "sw", "se" };
                Point[] corners = { cr.TopLeft, cr.TopRight, cr.BottomLeft, cr.BottomRight };
                for (int i = 0; i < 4; i++) if ((corners[i] - p).Length < 16) { drag = ids[i]; break; }
                if (drag == null && cr.Contains(p)) drag = "move";
                if (drag == null && imgRect.Contains(p)) drag = "new";
            }
            else if (tab == 3 && !ed.Text.Empty && cr.Contains(p))
            {
                ed.Text.Pos = new Point((p.X - cr.X) / cr.Width, (p.Y - cr.Y) / cr.Height);
                DrawTextLayer();
                drag = "text"; textStart = ed.Text.Pos;
            }
            if (drag == null) return;
            dragStart = p; cropStart = ed.Crop;
            stage.CaptureMouse();
            e.Handled = true;
        }

        static Rect Inflate(Rect r, double d) { r.Inflate(d, d); return r; }

        void StageMove(object sender, MouseEventArgs e)
        {
            Point p = e.GetPosition(stage);
            if (drag == null)
            {
                Rect cr = CropOnStage();
                Cursor cur = null;
                if (!textBounds.IsEmpty && tab != 0 && Inflate(textBounds, 8).Contains(p)) cur = Cursors.SizeAll;
                else if (tab == 0)
                {
                    if ((cr.TopLeft - p).Length < 16 || (cr.BottomRight - p).Length < 16) cur = Cursors.SizeNWSE;
                    else if ((cr.TopRight - p).Length < 16 || (cr.BottomLeft - p).Length < 16) cur = Cursors.SizeNESW;
                    else if (cr.Contains(p)) cur = Cursors.SizeAll;
                    else if (imgRect.Contains(p)) cur = Cursors.Cross;
                }
                stage.Cursor = cur;
                return;
            }
            if (e.LeftButton != MouseButtonState.Pressed) { drag = null; stage.ReleaseMouseCapture(); return; }

            if (drag == "text")
            {
                Rect cr = CropOnStage();
                ed.Text.Pos = new Point(
                    Math.Max(0, Math.Min(1, textStart.X + (p.X - dragStart.X) / cr.Width)),
                    Math.Max(0, Math.Min(1, textStart.Y + (p.Y - dragStart.Y) / cr.Height)));
                DrawTextLayer();
                return;
            }

            double nx = Math.Max(0, Math.Min(1, (p.X - imgRect.X) / imgRect.Width));
            double ny = Math.Max(0, Math.Min(1, (p.Y - imgRect.Y) / imgRect.Height));
            Rect c = cropStart;
            if (drag == "move")
            {
                double dx = (p.X - dragStart.X) / imgRect.Width, dy = (p.Y - dragStart.Y) / imgRect.Height;
                ed.Crop = new Rect(Math.Max(0, Math.Min(1 - c.Width, c.X + dx)), Math.Max(0, Math.Min(1 - c.Height, c.Y + dy)), c.Width, c.Height);
            }
            else
            {
                Point anchor;
                if (drag == "new") anchor = new Point(Math.Max(0, Math.Min(1, (dragStart.X - imgRect.X) / imgRect.Width)), Math.Max(0, Math.Min(1, (dragStart.Y - imgRect.Y) / imgRect.Height)));
                else anchor = new Point(drag.Contains("w") ? c.Right : c.Left, drag.Contains("n") ? c.Bottom : c.Top);
                ed.Crop = CropFromCorners(anchor, new Point(nx, ny));
            }
            Layout();
            UpdateInfo();
        }

        /// <summary>Crop between a fixed corner and the pointer, honouring the aspect ratio and the picture's edges.</summary>
        Rect CropFromCorners(Point a, Point b)
        {
            double W = oriented.PixelWidth, H = oriented.PixelHeight;
            double sx = b.X >= a.X ? 1 : -1, sy = b.Y >= a.Y ? 1 : -1;
            double wpx = Math.Abs(b.X - a.X) * W, hpx = Math.Abs(b.Y - a.Y) * H;
            double minPx = Math.Max(16, Math.Min(W, H) * 0.03);
            if (ed.Aspect != 0)
            {
                double ar = PixelAspect();
                if (wpx / ar > hpx) hpx = wpx / ar; else wpx = hpx * ar;
                // keep inside the picture
                double maxW = (sx > 0 ? 1 - a.X : a.X) * W, maxH = (sy > 0 ? 1 - a.Y : a.Y) * H;
                if (wpx > maxW) { wpx = maxW; hpx = wpx / ar; }
                if (hpx > maxH) { hpx = maxH; wpx = hpx * ar; }
                if (wpx < minPx) { wpx = minPx; hpx = wpx / ar; }
            }
            else { wpx = Math.Max(minPx, wpx); hpx = Math.Max(minPx, hpx); }
            double w = wpx / W, h = hpx / H;
            double x = sx > 0 ? a.X : a.X - w, y = sy > 0 ? a.Y : a.Y - h;
            x = Math.Max(0, Math.Min(1 - w, x)); y = Math.Max(0, Math.Min(1 - h, y));
            if (ed.Aspect > 0)
            {
                var m = ImageEdit.MaxCrop(W, H, ed.Aspect);
                ed.CropFill = Math.Min(1, w / m.Width);
            }
            return new Rect(x, y, Math.Min(1, w), Math.Min(1, h));
        }

        void UpdateInfo()
        {
            if (sizeInfo == null || oriented == null) return;
            // size of the full-resolution result for the first file
            double k0 = (double)Math.Max(fullW, fullH) / Math.Max(source.PixelWidth, source.PixelHeight);
            int w = (int)Math.Round(oriented.PixelWidth * k0 * ed.Crop.Width * ed.Scale);
            int h = (int)Math.Round(oriented.PixelHeight * k0 * ed.Crop.Height * ed.Scale);
            if (ed.ExactW > 0) { w = ed.ExactW; h = ed.ExactH; }
            string f = ed.Format == "same" ? Formats.NormExt(files[0]) : ed.Format;
            sizeInfo.Text = w + " × " + h + " px  ·  " + f.ToUpperInvariant();
        }


        void ResetAll()
        {
            ed.Rot = 0; ed.FlipH = ed.FlipV = false; ed.Aspect = 0; ed.Crop = new Rect(0, 0, 1, 1); ed.ExactW = ed.ExactH = 0;
            outSizeChips.Select(0, false);
            ed.Auto = false; ed.Adj = new Adjust();
            foreach (var s in adjustSliders) s.Value = 0;
            ed.Adj = new Adjust();
            SelectFilter(0);
            aspectChips.Select(0, false);
            textBox.Text = "";
            Reorient(true);
        }

        void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && !saving) { Close(); e.Handled = true; }
            else if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control) { Save(); e.Handled = true; }
            else if (e.Key == Key.R && Keyboard.Modifiers == ModifierKeys.Control) { Rotate(1); e.Handled = true; }
        }

        // =====================================================================
        // Save
        // =====================================================================

        void Save()
        {
            if (saving) return;
            saving = true;
            saveBtn.IsEnabled = false;
            busy.Visibility = Visibility.Visible;
            busyText.Text = files.Length == 1 ? "Saving…" : "Saving 1 of " + files.Length + "…";
            var job = ed;   // ImageEdit is only read from here on
            job.Text = ed.Text.Clone();
            var list = files.ToArray();
            int refIndex = cur;
            var outputs = new List<string>();
            var errors = new List<string>();
            var t = new Thread(delegate ()
            {
                for (int i = 0; i < list.Length; i++)
                {
                    int n = i;
                    Dispatcher.BeginInvoke(new Action(delegate { busyText.Text = list.Length == 1 ? "Saving…" : "Saving " + (n + 1) + " of " + list.Length + "…"; }));
                    try
                    {
                        var result = job.Render(list[i], i == refIndex);
                        string ext = job.OutExt(list[i], result);
                        string outPath = Converter.UniquePath(list[i], ext, " (edited)");
                        Converter.WriteImage(result, ext, outPath, job.Quality);
                        outputs.Add(outPath);
                    }
                    catch (Exception ex) { errors.Add(System.IO.Path.GetFileName(list[i]) + ": " + ex.Message); }
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    saving = false;
                    if (Finished != null) Finished(outputs, errors);
                    Close();
                }));
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }
    }
}
