using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Draggy
{
    /// <summary>A row of selectable chips (one selected at a time).</summary>
    class ChipRow : WrapPanel
    {
        public readonly List<Border> Items = new List<Border>();
        public int Selected = -1;
        public Action<int> Changed;
        readonly EditorKit k;

        public ChipRow(EditorKit k) { this.k = k; }

        public void Select(int i, bool notify)
        {
            Selected = i;
            for (int n = 0; n < Items.Count; n++) k.StyleChip(Items[n], n == i);
            if (notify && Changed != null) Changed(i);
        }
    }

    /// <summary>Shared look for the editors: Windows 11 style, following the system theme and accent.</summary>
    class EditorKit
    {
        public static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public readonly Theme T = Theme.Current();
        public readonly Brush TextB, SubB, BorderB, AccentB, PanelB, StageB, FieldB, ChipB, HoverB;
        public readonly Style SliderStyle;

        public EditorKit()
        {
            TextB = Frozen(T.Text);
            SubB = Frozen(T.SubText);
            BorderB = Frozen(T.Border);
            AccentB = Frozen(T.Accent);
            PanelB = Frozen(T.Dark ? Color.FromRgb(0x20, 0x20, 0x20) : Color.FromRgb(0xF9, 0xF9, 0xF9));
            StageB = Frozen(T.Dark ? Color.FromRgb(0x14, 0x14, 0x14) : Color.FromRgb(0xE9, 0xE9, 0xEB));
            FieldB = Frozen(T.Dark ? Color.FromArgb(18, 255, 255, 255) : Colors.White);
            ChipB = Frozen(T.Dark ? Color.FromArgb(12, 255, 255, 255) : Color.FromArgb(200, 255, 255, 255));
            HoverB = Frozen(T.Dark ? Color.FromArgb(24, 255, 255, 255) : Color.FromArgb(14, 0, 0, 0));

            string acc = Hex(T.Accent);
            string track = T.Dark ? "#38FFFFFF" : "#26000000";
            string ring = T.Dark ? "#FF454545" : "#FFFFFFFF";
            string ringStroke = T.Dark ? "#30FFFFFF" : "#28000000";
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>" +
                "<Setter Property='IsMoveToPointEnabled' Value='True'/><Setter Property='Focusable' Value='False'/>" +
                "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'>" +
                "<Grid Height='24' Background='Transparent'>" +
                "<Border Height='4' CornerRadius='2' Background='" + track + "' VerticalAlignment='Center' Margin='2,0'/>" +
                "<Track x:Name='PART_Track'>" +
                "<Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>" +
                "<Grid Background='Transparent'><Border Height='4' CornerRadius='2' Background='" + acc + "' VerticalAlignment='Center' Margin='2,0,-2,0'/></Grid>" +
                "</ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>" +
                "<Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'>" +
                "<Grid Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>" +
                "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>" +
                "<Grid Width='20' Height='20' Background='Transparent'><Ellipse Fill='" + ring + "' Stroke='" + ringStroke + "' StrokeThickness='1'/>" +
                "<Ellipse x:Name='dot' Margin='5' Fill='" + acc + "'/></Grid>" +
                "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='dot' Property='Margin' Value='4'/></Trigger>" +
                "<Trigger Property='IsDragging' Value='True'><Setter TargetName='dot' Property='Margin' Value='6'/></Trigger></ControlTemplate.Triggers>" +
                "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                "</Track></Grid></ControlTemplate></Setter.Value></Setter></Style>";
            SliderStyle = (Style)XamlReader.Parse(xaml);
        }

        // ------------------------------------------------------------------ window helpers

        /// <summary>
        /// Button-style click for a plain element: the press captures the mouse, and the action runs when the button is
        /// released over the element, like a real Windows button. A release elsewhere cancels the click.
        /// </summary>
        public static void OnClick(FrameworkElement el, Action click)
        {
            el.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
            {
                if (!el.IsEnabled) return;
                el.CaptureMouse();
                e.Handled = true;
            };
            el.MouseLeftButtonUp += delegate (object s, MouseButtonEventArgs e)
            {
                bool wasCaptured = el.IsMouseCaptured;
                if (wasCaptured) el.ReleaseMouseCapture();
                var p = e.GetPosition(el);
                bool inside = p.X >= -4 && p.Y >= -4 && p.X <= el.ActualWidth + 4 && p.Y <= el.ActualHeight + 4;
                if (wasCaptured && inside && el.IsEnabled) { e.Handled = true; click(); }
            };
        }

        /// <summary>
        /// Lets a borderless dialog be moved by dragging its background or plain text, but never when the press lands on
        /// something clickable (buttons, chips, fields). Starting DragMove there swallows the click, which is what made
        /// Cancel and the chips stop working when the press hit their label.
        /// </summary>
        public static void MakeDraggable(Window w, FrameworkElement card)
        {
            card.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
            {
                if (IsInteractive(e.OriginalSource as DependencyObject, card)) return;
                try { w.DragMove(); } catch { }
            };
        }

        static bool IsInteractive(DependencyObject d, DependencyObject stop)
        {
            while (d != null && d != stop)
            {
                if (d is System.Windows.Controls.Primitives.TextBoxBase || d is System.Windows.Controls.Primitives.ButtonBase ||
                    d is Slider || d is ScrollBar || d is System.Windows.Controls.Primitives.Thumb) return true;
                var fe = d as FrameworkElement;
                if (fe != null && fe.Cursor == Cursors.Hand) return true;
                d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        /// <summary>Work area (taskbar excluded) of the monitor that contains a point, in this window's DIPs.</summary>
        public static Rect WorkAreaAt(Window w, Point dip)
        {
            double sx = 1, sy = 1;
            var src = PresentationSource.FromVisual(w);
            if (src != null && src.CompositionTarget != null)
            {
                var m = src.CompositionTarget.TransformToDevice;
                if (m.M11 > 0) sx = m.M11;
                if (m.M22 > 0) sy = m.M22;
            }
            try
            {
                var scr = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)(dip.X * sx), (int)(dip.Y * sy)));
                var r = scr.WorkingArea;
                return new Rect(r.Left / sx, r.Top / sy, r.Width / sx, r.Height / sy);
            }
            catch { return SystemParameters.WorkArea; }
        }

        /// <summary>The cursor position in this window's DIPs.</summary>
        public static Point CursorDip(Window w)
        {
            var p = System.Windows.Forms.Cursor.Position;
            var src = PresentationSource.FromVisual(w);
            if (src != null && src.CompositionTarget != null)
            {
                var m = src.CompositionTarget.TransformFromDevice;
                return m.Transform(new Point(p.X, p.Y));
            }
            return new Point(p.X, p.Y);
        }

        /// <summary>
        /// Sizes an editor to the monitor it opens on: the preferred size when it fits, otherwise the whole work area
        /// with a small gap, and never with a minimum size larger than the screen. The side panel narrows on small windows.
        /// </summary>
        public static void FitEditor(Window w, double prefW, double prefH, double minW, double minH, ColumnDefinition side)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            w.SourceInitialized += delegate
            {
                var wa = WorkAreaAt(w, CursorDip(w));
                double gap = 16;
                double width = Math.Min(prefW, wa.Width - gap * 2), height = Math.Min(prefH, wa.Height - gap * 2);
                w.MinWidth = Math.Min(minW, Math.Max(320, wa.Width - gap * 2));
                w.MinHeight = Math.Min(minH, Math.Max(300, wa.Height - gap * 2));
                w.Width = Math.Max(w.MinWidth, width);
                w.Height = Math.Max(w.MinHeight, height);
                w.Left = wa.Left + (wa.Width - w.Width) / 2;
                w.Top = wa.Top + (wa.Height - w.Height) / 2;
            };
            if (side != null)
                w.SizeChanged += delegate
                {
                    double sw = w.ActualWidth < 760 ? 260 : w.ActualWidth < 1000 ? 300 : 320;
                    if (side.Width.Value != sw) side.Width = new GridLength(sw);
                };
        }

        /// <summary>
        /// Builds a borderless dialog card: scrollable body, buttons pinned at the bottom, and a close (✕) button.
        /// FitDialog then keeps it inside the monitor it opens on.
        /// </summary>
        public FrameworkElement DialogBody(UIElement body, UIElement buttons, Action close)
        {
            var dock = new DockPanel();
            if (buttons != null) { DockPanel.SetDock(buttons, Dock.Bottom); dock.Children.Add(buttons); }
            var sv = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = body, Focusable = false
            };
            dock.Children.Add(sv);
            var grid = new Grid();
            grid.Children.Add(dock);
            grid.Children.Add(CloseButton(close));
            return grid;
        }

        public Border CloseButton(Action click)
        {
            var glyph = new TextBlock
            {
                Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 10,
                Foreground = SubB, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            var b = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, -10, -12, 0), Child = glyph, ToolTip = "Close (Esc)"
            };
            b.MouseEnter += delegate { b.Background = HoverB; glyph.Foreground = TextB; };
            b.MouseLeave += delegate { b.Background = Brushes.Transparent; glyph.Foreground = SubB; };
            OnClick(b, click);
            return b;
        }

        /// <summary>Keeps a borderless dialog card on the monitor it opens on, centred on a point.</summary>
        public static void FitDialog(Window w, FrameworkElement card, double cardWidth, Point centerDip)
        {
            var wa = WorkAreaAt(w, centerDip);
            double margin = card.Margin.Left + card.Margin.Right;
            card.Width = Math.Max(280, Math.Min(cardWidth, wa.Width - margin - 16));
            card.MaxHeight = Math.Max(240, wa.Height - (card.Margin.Top + card.Margin.Bottom) - 8);
            w.UpdateLayout();
            double aw = w.ActualWidth, ah = w.ActualHeight;
            w.Left = Math.Max(wa.Left, Math.Min(centerDip.X - aw / 2, wa.Right - aw));
            w.Top = Math.Max(wa.Top, Math.Min(centerDip.Y - ah / 2, wa.Bottom - ah));
        }

        static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        public static string Hex(Color c) { return "#" + c.A.ToString("X2") + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }
        public Brush Tint(byte alpha) { return Frozen(Color.FromArgb(alpha, T.Accent.R, T.Accent.G, T.Accent.B)); }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Standard window with a title bar that follows the theme.</summary>
        public void Dress(Window w)
        {
            w.Background = PanelB;
            w.FontFamily = UiFont;
            w.UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(w, TextFormattingMode.Ideal);
            w.SourceInitialized += delegate
            {
                try
                {
                    var h = new WindowInteropHelper(w).Handle;
                    int dark = T.Dark ? 1 : 0;
                    DwmSetWindowAttribute(h, 20, ref dark, 4);           // immersive dark title bar
                    int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4);   // rounded corners
                }
                catch { }
            };
        }

        public TextBlock Label(string text, double size, bool sub, bool bold)
        {
            return new TextBlock
            {
                Text = text, FontFamily = UiFont, FontSize = size, Foreground = sub ? SubB : TextB,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis
            };
        }

        public TextBlock Header(string text)
        {
            var l = Label(text, 12, true, true);
            l.Margin = new Thickness(0, 14, 0, 8);
            return l;
        }

        public Border Button(string label, bool primary, Action click)
        {
            var tb = new TextBlock
            {
                Text = label, FontFamily = UiFont, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center,
                FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = primary ? Frozen(T.AccentText) : TextB
            };
            var b = new Border
            {
                CornerRadius = new CornerRadius(6), Padding = new Thickness(16, 7, 16, 8),
                MinWidth = 84, Cursor = Cursors.Hand, BorderThickness = new Thickness(1),
                Background = primary ? AccentB : FieldB, BorderBrush = primary ? AccentB : BorderB, Child = tb
            };
            b.MouseEnter += delegate { if (b.IsEnabled) b.Opacity = 0.86; };
            b.MouseLeave += delegate { b.Opacity = 1; };
            OnClick(b, click);
            b.IsEnabledChanged += delegate { b.Opacity = b.IsEnabled ? 1 : 0.45; };
            return b;
        }

        public void StyleChip(Border chip, bool on)
        {
            chip.Background = on ? Tint(T.Dark ? (byte)46 : (byte)30) : ChipB;
            chip.BorderBrush = on ? AccentB : BorderB;
            var tb = chip.Child as TextBlock;
            if (tb != null) tb.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
        }

        Border Chip(string label)
        {
            var b = new Border
            {
                CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 5, 10, 6), Margin = new Thickness(0, 0, 6, 6),
                BorderThickness = new Thickness(1), Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { Text = label, FontFamily = UiFont, FontSize = 12.5, Foreground = TextB }
            };
            return b;
        }

        public ChipRow Chips(string[] labels, int selected, Action<int> changed)
        {
            var row = new ChipRow(this) { Changed = changed };
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                var c = Chip(labels[i]);
                c.MouseLeftButtonUp += delegate { row.Select(idx, true); };
                row.Items.Add(c);
                row.Children.Add(c);
            }
            row.Select(selected, false);
            return row;
        }

        /// <summary>A chip that toggles on/off on its own.</summary>
        public Border Toggle(string label, bool on, Action<bool> changed)
        {
            var c = Chip(label);
            bool state = on;
            StyleChip(c, state);
            c.MouseLeftButtonUp += delegate { state = !state; StyleChip(c, state); changed(state); };
            return c;
        }

        /// <summary>A plain action chip (no selected state).</summary>
        public Border ActionChip(string label, Action click)
        {
            var c = Chip(label);
            StyleChip(c, false);
            c.MouseEnter += delegate { c.Background = HoverB; };
            c.MouseLeave += delegate { StyleChip(c, false); };
            c.MouseLeftButtonUp += delegate { click(); };
            return c;
        }

        public Slider SliderRow(Panel parent, string label, double min, double max, double val, double def, Func<double, string> fmt, Action<double> changed)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = Label(label, 12.5, false, false);
            l.ToolTip = "Double-click to reset";
            var v = Label(fmt(val), 12, true, false);
            Grid.SetColumn(v, 1);
            var s = new Slider { Minimum = min, Maximum = max, Value = val, Style = SliderStyle, IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(-2, 0, -2, 0) };
            Grid.SetRow(s, 1); Grid.SetColumnSpan(s, 2);
            s.ValueChanged += delegate { v.Text = fmt(s.Value); changed(s.Value); };
            l.MouseLeftButtonDown += delegate (object o, MouseButtonEventArgs e) { if (e.ClickCount == 2) s.Value = def; };
            v.MouseLeftButtonDown += delegate (object o, MouseButtonEventArgs e) { if (e.ClickCount == 2) s.Value = def; };
            g.Children.Add(l); g.Children.Add(v); g.Children.Add(s);
            parent.Children.Add(g);
            return s;
        }

        public TextBox Field(string text, bool multiline)
        {
            return new TextBox
            {
                Text = text, FontFamily = UiFont, FontSize = 13, Foreground = TextB, CaretBrush = TextB,
                Background = FieldB, BorderBrush = BorderB, BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6), SelectionBrush = AccentB,
                AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                MinHeight = multiline ? 60 : 0, VerticalContentAlignment = VerticalAlignment.Top
            };
        }

        /// <summary>Segmented tab bar; returns the bar and calls select(i) when a tab is picked.</summary>
        public Border Tabs(string[] names, Action<int> select, out List<Border> items)
        {
            var grid = new UniformGrid { Rows = 1 };
            var list = new List<Border>();
            var bar = new Border
            {
                Background = T.Dark ? Frozen(Color.FromArgb(14, 255, 255, 255)) : Frozen(Color.FromArgb(12, 0, 0, 0)),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(3), Child = grid
            };
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                var tb = new TextBlock { Text = names[i], FontFamily = UiFont, FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, Foreground = TextB, ToolTip = names[i] };
                var b = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(2, 5, 2, 6), Cursor = Cursors.Hand, Background = Brushes.Transparent };
                // shrinks the label instead of clipping it when the side panel is narrow
                b.Child = new Viewbox { Child = tb, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
                b.MouseLeftButtonUp += delegate { select(idx); };
                list.Add(b);
                grid.Children.Add(b);
            }
            items = list;
            return bar;
        }

        public void StyleTab(Border tab, bool on)
        {
            tab.Background = on ? (T.Dark ? Frozen(Color.FromRgb(0x3A, 0x3A, 0x3A)) : Brushes.White) : Brushes.Transparent;
            var tb = (TextBlock)((Viewbox)tab.Child).Child;
            tb.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal;
            tb.Foreground = on ? TextB : SubB;
            tab.Effect = on && !T.Dark ? new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = 0.12 } : null;
        }

        public Border Swatch(Color c, bool on, Action click)
        {
            var e = new Ellipse { Width = 20, Height = 20, Fill = new SolidColorBrush(c), Stroke = BorderB, StrokeThickness = 1 };
            var ring = new Border
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(2),
                BorderBrush = on ? AccentB : Brushes.Transparent, Margin = new Thickness(0, 0, 4, 4), Cursor = Cursors.Hand,
                Child = e, Background = Brushes.Transparent
            };
            ring.MouseLeftButtonUp += delegate { click(); };
            return ring;
        }
    }
}
