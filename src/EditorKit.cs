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
            b.MouseLeftButtonUp += delegate { if (b.IsEnabled) click(); };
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
                var tb = new TextBlock { Text = names[i], FontFamily = UiFont, FontSize = 12.5, HorizontalAlignment = HorizontalAlignment.Center, Foreground = TextB };
                var b = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(4, 5, 4, 6), Cursor = Cursors.Hand, Child = tb, Background = Brushes.Transparent };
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
            var tb = (TextBlock)tab.Child;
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
