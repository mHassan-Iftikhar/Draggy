using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace Draggy
{
    /// <summary>
    /// Minimal radial format picker. A transparent, topmost, non-activating window that opens under the
    /// cursor during a Shift+drag; it is an OLE drop target, so dropping on a sector converts the files.
    /// </summary>
    class WheelWindow : Window
    {
        const double Size = 360, C = Size / 2, ROut = 148, RIn = 80;
        const double Inset = 5, GapDeg = 1.6;
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Display, Segoe UI");
        static readonly Duration Fast = new Duration(TimeSpan.FromMilliseconds(90));

        readonly Canvas root = new Canvas { Width = Size, Height = Size };
        readonly Canvas ring = new Canvas { Width = Size, Height = Size };
        readonly Ellipse disc, hubLine;
        readonly TextBlock centerTitle, centerSub;
        readonly ScaleTransform zoom = new ScaleTransform(1, 1, C, C);

        Theme theme = Theme.Current();
        List<FormatDef> targets = new List<FormatDef>();
        readonly List<SolidColorBrush> tileBrushes = new List<SolidColorBrush>();
        readonly List<TextBlock> labels = new List<TextBlock>();
        string[] files;
        int hover = -1;

        // Sub-wheels: hovering a "Tools ›" / "More ›" sector opens it; hovering the centre goes back.
        readonly Stack<List<FormatDef>> levels = new Stack<List<FormatDef>>();
        string levelTitle;
        readonly System.Windows.Threading.DispatcherTimer dwell = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(380) };
        int dwellOn = int.MinValue;   // sector index, or -2 for the centre

        public event Action<string[], FormatDef> FormatChosen;

        public WheelWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            Width = Size; Height = Size;
            AllowDrop = true;
            Title = "Draggy";
            UseLayoutRounding = true;

            disc = new Ellipse { Width = ROut * 2, Height = ROut * 2, StrokeThickness = 1 };
            Canvas.SetLeft(disc, C - ROut); Canvas.SetTop(disc, C - ROut);
            root.Children.Add(disc);
            root.Children.Add(ring);

            hubLine = new Ellipse { Width = RIn * 2, Height = RIn * 2, StrokeThickness = 1, IsHitTestVisible = false };
            Canvas.SetLeft(hubLine, C - RIn); Canvas.SetTop(hubLine, C - RIn);
            root.Children.Add(hubLine);

            const double hubW = RIn * 2 - 24;
            var stack = new StackPanel { Width = hubW, IsHitTestVisible = false };
            centerTitle = new TextBlock { FontFamily = UiFont, FontSize = 20, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            centerSub = new TextBlock { FontFamily = UiFont, FontSize = 11.5, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
            stack.Children.Add(centerTitle);
            stack.Children.Add(centerSub);
            Canvas.SetLeft(stack, C - hubW / 2); Canvas.SetTop(stack, C - 22);
            root.Children.Add(stack);

            root.RenderTransform = zoom;
            Content = root;
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(root, TextRenderingMode.ClearType);

            SourceInitialized += delegate
            {
                var h = new WindowInteropHelper(this).Handle;
                int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
                Native.SetWindowLong(h, Native.GWL_EXSTYLE, ex | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW);
            };

            dwell.Tick += delegate { dwell.Stop(); RunDwell(); };

            DragEnter += OnDragEnter;
            DragOver += OnDragOver;
            DragLeave += delegate { SetHover(-1); StopDwell(); };
            Drop += OnDrop;
        }

        void ApplyTheme()
        {
            theme = Theme.Current();
            disc.Fill = new SolidColorBrush(theme.Surface);
            disc.Stroke = new SolidColorBrush(theme.Border);
            disc.Effect = new DropShadowEffect { BlurRadius = 32, ShadowDepth = 6, Direction = 270, Opacity = theme.Dark ? 0.45 : 0.16, Color = Colors.Black };
            hubLine.Stroke = new SolidColorBrush(theme.Divider);
            centerTitle.Foreground = new SolidColorBrush(theme.Text);
            centerSub.Foreground = new SolidColorBrush(theme.SubText);
        }

        /// <summary>Show centred on a point given in physical screen pixels.</summary>
        public void ShowAt(POINT p, double dpiScale)
        {
            ApplyTheme();
            files = null;
            targets = new List<FormatDef>();
            levels.Clear(); levelTitle = null; StopDwell();
            BuildSectors();
            SetCenter("Convert", "");
            Left = p.X / dpiScale - C;
            Top = p.Y / dpiScale - C;
            if (!IsVisible) Show();

            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var grow = new DoubleAnimation(0.94, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease };
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
        }

        void SetCenter(string title, string sub)
        {
            centerTitle.Text = title;
            centerSub.Text = sub;
        }

        // ---------- geometry ----------

        static Point P(double r, double deg)
        {
            double a = deg * Math.PI / 180;
            return new Point(C + r * Math.Sin(a), C - r * Math.Cos(a));
        }

        static Geometry Sector(double r1, double r2, double a0, double a1)
        {
            bool large = (a1 - a0) > 180;
            var fig = new PathFigure { StartPoint = P(r2, a0), IsClosed = true };
            fig.Segments.Add(new ArcSegment(P(r2, a1), new Size(r2, r2), 0, large, SweepDirection.Clockwise, true));
            fig.Segments.Add(new LineSegment(P(r1, a1), true));
            fig.Segments.Add(new ArcSegment(P(r1, a0), new Size(r1, r1), 0, large, SweepDirection.Counterclockwise, true));
            var g = new PathGeometry(new[] { fig });
            g.Freeze();
            return g;
        }

        void BuildSectors()
        {
            ring.Children.Clear();
            tileBrushes.Clear();
            labels.Clear();
            hover = -1;
            int n = targets.Count;
            if (n == 0) return;
            double span = 360.0 / n;
            var divider = new SolidColorBrush(theme.Divider);

            for (int i = 0; i < n; i++)
            {
                double mid = i * span;

                // Hairline divider on the boundary before this sector.
                if (n > 1)
                {
                    var a = P(RIn + 14, mid - span / 2);
                    var b = P(ROut - 14, mid - span / 2);
                    ring.Children.Add(new Line { X1 = a.X, Y1 = a.Y, X2 = b.X, Y2 = b.Y, Stroke = divider, StrokeThickness = 1, IsHitTestVisible = false });
                }

                // Highlight tile: invisible until hovered (but still hit-testable).
                var brush = new SolidColorBrush(Color.FromArgb(0, theme.Accent.R, theme.Accent.G, theme.Accent.B));
                ring.Children.Add(new Path { Data = Sector(RIn + Inset, ROut - Inset, mid - span / 2 + GapDeg, mid + span / 2 - GapDeg), Fill = brush });
                tileBrushes.Add(brush);

                var lbl = new TextBlock
                {
                    Text = targets[i].Label, FontFamily = UiFont, FontSize = targets[i].Label.Length > 5 ? 12.5 : 14, FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(targets[i].IsMenu ? theme.Accent : theme.Text), IsHitTestVisible = false
                };
                lbl.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var at = P((RIn + ROut) / 2, mid);
                Canvas.SetLeft(lbl, Math.Round(at.X - lbl.DesiredSize.Width / 2));
                Canvas.SetTop(lbl, Math.Round(at.Y - lbl.DesiredSize.Height / 2));
                ring.Children.Add(lbl);
                labels.Add(lbl);
            }
        }

        /// <summary>Dropping straight on "Tools ›" (without waiting for it to open) opens the editor.</summary>
        static FormatDef MenuDrop(FormatDef menu)
        {
            return menu.Children.FirstOrDefault(c => c.Ext == "edit");
        }

        bool InCenter(Point pt)
        {
            double dx = pt.X - C, dy = pt.Y - C;
            return Math.Sqrt(dx * dx + dy * dy) < RIn - 6;
        }

        void StartDwell(int target)
        {
            if (dwellOn == target && dwell.IsEnabled) return;
            if (dwellOn == target) return; // already fired for this target; wait until the pointer moves away
            dwellOn = target;
            dwell.Stop(); dwell.Start();
        }

        void StopDwell() { dwell.Stop(); dwellOn = int.MinValue; }

        void RunDwell()
        {
            if (dwellOn == -2 && levels.Count > 0)
            {
                targets = levels.Pop();
                levelTitle = levels.Count > 0 ? levelTitle : null;
                Rebuild();
            }
            else if (dwellOn >= 0 && dwellOn < targets.Count && targets[dwellOn].IsMenu)
            {
                var menu = targets[dwellOn];
                levels.Push(targets);
                levelTitle = menu.Label.TrimEnd('\u203A', ' ');
                targets = menu.Children;
                Rebuild();
            }
            dwellOn = int.MinValue;
        }

        void Rebuild()
        {
            BuildSectors();
            ShowIdleCenter();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var pulse = new DoubleAnimation(0.9, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease };
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
            ring.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(160)));
        }

        int HitIndex(Point pt)
        {
            double dx = pt.X - C, dy = pt.Y - C;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            int n = targets.Count;
            if (n == 0 || dist < RIn || dist > ROut + 6) return -1;
            double ang = Math.Atan2(dx, -dy) * 180 / Math.PI;
            if (ang < 0) ang += 360;
            double span = 360.0 / n;
            return (int)Math.Floor((ang + span / 2) / span) % n;
        }

        void Animate(SolidColorBrush b, Color to)
        {
            b.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(to, Fast));
        }

        void SetHover(int i)
        {
            if (i == hover) return;
            var acc = theme.Accent;
            if (hover >= 0 && hover < tileBrushes.Count)
            {
                Animate(tileBrushes[hover], Color.FromArgb(0, acc.R, acc.G, acc.B));
                labels[hover].Foreground = new SolidColorBrush(targets[hover].IsMenu ? theme.Accent : theme.Text);
            }
            hover = i;
            if (hover >= 0)
            {
                Animate(tileBrushes[hover], acc);
                labels[hover].Foreground = new SolidColorBrush(theme.AccentText);
                var f = targets[hover];
                SetCenter(f.IsMenu ? f.Label.TrimEnd('\u203A', ' ') : f.Label, f.IsMenu ? (MenuDrop(f) != null ? "hold to open · drop to edit" : "hold to open") : Capitalize(f.Hint));
            }
            else if (files != null)
            {
                ShowIdleCenter();
            }
        }

        void ShowIdleCenter()
        {
            if (levelTitle != null) { SetCenter("\u2039 " + levelTitle, "hover here to go back"); return; }
            if (files == null) { SetCenter("Convert", ""); return; }
            if (files.Length == 0) { SetCenter("—", "Files only"); return; }
            string sub = files.Length == 1 ? "1 file" : files.Length + " files";
            if (targets.Count == 0) sub = "Not supported";
            SetCenter(Describe(files), sub);
        }

        static string Capitalize(string s)
        {
            return string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        static string Describe(string[] fs)
        {
            var exts = fs.Select(f => System.IO.Path.GetExtension(f).TrimStart('.').ToUpperInvariant()).Distinct().ToList();
            if (exts.Count == 1 && exts[0].Length > 0) return exts[0];
            return "Mixed";
        }

        // ---------- drag & drop ----------

        void OnDragEnter(object sender, DragEventArgs e)
        {
            if (files == null)
            {
                string[] dropped = e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
                files = dropped != null ? dropped.Where(File.Exists).ToArray() : new string[0];
                levels.Clear(); levelTitle = null;
                targets = Formats.TargetsFor(files);
                BuildSectors();
                ShowIdleCenter();
            }
            OnDragOver(sender, e);
        }

        void OnDragOver(object sender, DragEventArgs e)
        {
            var pos = e.GetPosition(root);
            int i = HitIndex(pos);
            SetHover(i);
            if (i >= 0 && targets[i].IsMenu) StartDwell(i);
            else if (i < 0 && levels.Count > 0 && InCenter(pos)) StartDwell(-2);
            else StopDwell();
            if (i >= 0 && targets[i].IsMenu && MenuDrop(targets[i]) == null) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
            // Always Copy, never Move: with Move, Explorer would delete the original after the drop.
            e.Effects = (i >= 0 && (e.AllowedEffects & DragDropEffects.Copy) != 0) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        void OnDrop(object sender, DragEventArgs e)
        {
            int i = HitIndex(e.GetPosition(root));
            e.Effects = i >= 0 ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
            StopDwell();
            var chosen = i < 0 ? null : targets[i].IsMenu ? MenuDrop(targets[i]) : targets[i];
            var fs = files;
            Hide();
            if (chosen != null && fs != null && fs.Length > 0 && FormatChosen != null)
                FormatChosen(fs, chosen);
        }

        /// <summary>Test hook: render the wheel for a set of files with one sector highlighted.</summary>
        public void Preview(string[] fs, int hoverIndex)
        {
            ApplyTheme();
            files = fs;
            targets = Formats.TargetsFor(fs);
            BuildSectors();
            ShowIdleCenter();
            if (hoverIndex >= 0)
            {
                SetHover(hoverIndex);
                tileBrushes[hoverIndex].BeginAnimation(SolidColorBrush.ColorProperty, null);
                tileBrushes[hoverIndex].Color = theme.Accent;
            }
        }
    }
}
