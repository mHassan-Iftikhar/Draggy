using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Draggy
{
    /// <summary>
    /// Small, minimal dialog shown when several files are dropped: asks where the converted files should go.
    /// Mode is "new" (new folder, named by the user), "same" (next to each original) or "pick" (any folder).
    /// </summary>
    class BatchPrompt : Window
    {
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        const double CardWidth = 400;

        public string Mode;
        public string Folder;  // the resolved output folder for "new" and "pick"; null for "same"

        readonly Theme t = Theme.Current();
        readonly string baseDir;
        readonly List<Border> rows = new List<Border>();
        readonly List<Ellipse> dots = new List<Ellipse>();
        readonly string[] modes = { "new", "same", "pick" };
        readonly TextBox nameBox;
        readonly TextBlock pickSub, newSub;
        string pickedDir;
        int selected;

        public BatchPrompt(int count, FormatDef fmt, string baseDir, string lastMode, string lastPicked, Point centerDip)
        {
            this.baseDir = baseDir;
            pickedDir = lastPicked != null && Directory.Exists(lastPicked) ? lastPicked : null;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            Title = "Draggy — save " + count + " files";
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

            var text = new SolidColorBrush(t.Text);
            var sub = new SolidColorBrush(t.SubText);

            var card = new Border
            {
                Width = CardWidth,
                Margin = new Thickness(28),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(t.Dark ? Color.FromRgb(0x24, 0x24, 0x24) : Color.FromRgb(0xFB, 0xFB, 0xFB)),
                BorderBrush = new SolidColorBrush(t.Border),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(24, 22, 24, 20),
                Effect = new DropShadowEffect { BlurRadius = 36, ShadowDepth = 8, Direction = 270, Opacity = t.Dark ? 0.5 : 0.18, Color = Colors.Black }
            };
            card.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e) { if (e.OriginalSource == card || e.OriginalSource is TextBlock) try { DragMove(); } catch { } };

            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = (fmt.Ext == Ai.RemoveBgExt ? "Remove background from " + count + " images" : fmt.IsTool ? fmt.Label + " " + count + " files" : "Convert " + count + " files to " + fmt.Label), FontFamily = UiFont, FontSize = 18, FontWeight = FontWeights.SemiBold, Foreground = text });
            stack.Children.Add(new TextBlock { Text = "Where should the converted files go?", FontFamily = UiFont, FontSize = 12.5, Foreground = sub, Margin = new Thickness(0, 4, 0, 16) });

            // Option 1: new folder
            nameBox = new TextBox
            {
                Text = fmt.Done,
                FontFamily = UiFont, FontSize = 13, Foreground = text, CaretBrush = text,
                Background = new SolidColorBrush(t.Dark ? Color.FromArgb(18, 255, 255, 255) : Colors.White),
                BorderBrush = new SolidColorBrush(t.Border), BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 8, 0, 0),
                SelectionBrush = new SolidColorBrush(t.Accent)
            };
            nameBox.GotKeyboardFocus += delegate { Select(0); nameBox.SelectAll(); };
            nameBox.PreviewMouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e)
            {
                if (!nameBox.IsKeyboardFocusWithin) { e.Handled = true; nameBox.Focus(); }
            };
            newSub = new TextBlock();
            var newBody = new StackPanel();
            newBody.Children.Add(nameBox);
            stack.Children.Add(Row(0, "New folder", "Inside " + ShortName(baseDir), newSub, newBody));

            // Option 2: next to originals
            stack.Children.Add(Row(1, "Next to the originals", "Each file stays in its own folder", null, null));

            // Option 3: choose a folder
            pickSub = new TextBlock();
            stack.Children.Add(Row(2, "Choose a folder…", pickedDir ?? "Pick any location, or create one there", pickSub, null));

            // Buttons
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            buttons.Children.Add(Button("Cancel", false, delegate { DialogResult = false; }));
            buttons.Children.Add(Button(fmt.IsTool ? "Start" : "Convert", true, delegate { Accept(); }));
            stack.Children.Add(buttons);

            card.Child = stack;
            Content = card;

            int start = Array.IndexOf(modes, lastMode);
            if (start == 2 && pickedDir == null) start = 0;
            Select(start < 0 ? 0 : start);

            PreviewKeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { DialogResult = false; e.Handled = true; }
                else if (e.Key == Key.Enter) { Accept(); e.Handled = true; }
            };

            // Position centred on where the wheel was, kept on screen.
            Loaded += delegate
            {
                var wa = SystemParameters.WorkArea;
                Left = Math.Max(wa.Left, Math.Min(centerDip.X - ActualWidth / 2, wa.Right - ActualWidth));
                Top = Math.Max(wa.Top, Math.Min(centerDip.Y - ActualHeight / 2, wa.Bottom - ActualHeight));
                card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
                Activate();
                if (selected == 0) { nameBox.Focus(); nameBox.SelectAll(); }
            };
        }

        static string ShortName(string dir)
        {
            string n = System.IO.Path.GetFileName(dir.TrimEnd('\\'));
            return string.IsNullOrEmpty(n) ? dir : n;
        }

        Border Row(int index, string title, string subtitle, TextBlock subHolder, UIElement extra)
        {
            var text = new SolidColorBrush(t.Text);
            var dot = new Ellipse { Width = 16, Height = 16, StrokeThickness = 1.5, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 12, 0) };
            dots.Add(dot);

            var body = new StackPanel();
            body.Children.Add(new TextBlock { Text = title, FontFamily = UiFont, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = text });
            var subBlock = subHolder ?? new TextBlock();
            subBlock.Text = subtitle;
            subBlock.FontFamily = UiFont; subBlock.FontSize = 12; subBlock.Foreground = new SolidColorBrush(t.SubText);
            subBlock.TextTrimming = TextTrimming.CharacterEllipsis; subBlock.Margin = new Thickness(0, 2, 0, 0);
            body.Children.Add(subBlock);
            if (extra != null) body.Children.Add(extra);

            var dock = new DockPanel();
            DockPanel.SetDock(dot, Dock.Left);
            dock.Children.Add(dot);
            dock.Children.Add(body);

            var row = new Border
            {
                Child = dock, CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 8), BorderThickness = new Thickness(1), Cursor = Cursors.Hand,
                Background = Brushes.Transparent
            };
            row.MouseLeftButtonUp += delegate (object s, MouseButtonEventArgs e)
            {
                if (e.OriginalSource is TextBox || IsInside(e.OriginalSource as DependencyObject, nameBox)) return;
                if (index == 2) PickFolder(); else Select(index);
            };
            row.MouseEnter += delegate { if (selected != index) row.Background = new SolidColorBrush(t.Dark ? Color.FromArgb(12, 255, 255, 255) : Color.FromArgb(10, 0, 0, 0)); };
            row.MouseLeave += delegate { if (selected != index) row.Background = Brushes.Transparent; };
            rows.Add(row);
            return row;
        }

        static bool IsInside(DependencyObject o, DependencyObject parent)
        {
            while (o != null) { if (o == parent) return true; o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o); }
            return false;
        }

        void Select(int i)
        {
            selected = i;
            var acc = new SolidColorBrush(t.Accent);
            for (int k = 0; k < rows.Count; k++)
            {
                bool on = k == i;
                rows[k].BorderBrush = on ? acc : new SolidColorBrush(t.Border);
                rows[k].Background = on ? new SolidColorBrush(Color.FromArgb(t.Dark ? (byte)28 : (byte)18, t.Accent.R, t.Accent.G, t.Accent.B)) : Brushes.Transparent;
                dots[k].Stroke = on ? acc : new SolidColorBrush(t.SubText);
                dots[k].Fill = on ? (Brush)new RadialGradientBrush(new GradientStopCollection
                {
                    new GradientStop(t.Accent, 0), new GradientStop(t.Accent, 0.45),
                    new GradientStop(Colors.Transparent, 0.5), new GradientStop(Colors.Transparent, 1)
                }) : Brushes.Transparent;
            }
            nameBox.Opacity = i == 0 ? 1 : 0.55;
        }

        void PickFolder()
        {
            string start = pickedDir ?? baseDir;
            string p = FolderPicker.Pick(new WindowInteropHelper(this).Handle, "Choose where to save the converted files", start);
            if (p != null)
            {
                pickedDir = p;
                pickSub.Text = p;
                Select(2);
            }
        }

        public string PickedDir { get { return pickedDir; } }

        void Accept()
        {
            Mode = modes[selected];
            if (Mode == "new")
            {
                string name = new string(nameBox.Text.Trim().Where(c => Array.IndexOf(System.IO.Path.GetInvalidFileNameChars(), c) < 0).ToArray()).Trim().TrimEnd('.');
                if (name.Length == 0) { nameBox.Focus(); return; }
                Folder = System.IO.Path.Combine(baseDir, name);
            }
            else if (Mode == "pick")
            {
                if (pickedDir == null) { PickFolder(); if (pickedDir == null) return; }
                Folder = pickedDir;
            }
            else Folder = null;
            DialogResult = true;
        }

        UIElement Button(string label, bool primary, Action click)
        {
            var b = new Border
            {
                CornerRadius = new CornerRadius(6), Padding = new Thickness(18, 7, 18, 8), Margin = new Thickness(8, 0, 0, 0),
                MinWidth = 96, Cursor = Cursors.Hand, BorderThickness = new Thickness(1),
                Background = primary ? new SolidColorBrush(t.Accent) : new SolidColorBrush(t.Dark ? Color.FromArgb(16, 255, 255, 255) : Colors.White),
                BorderBrush = primary ? new SolidColorBrush(t.Accent) : new SolidColorBrush(t.Border),
                Child = new TextBlock
                {
                    Text = label, FontFamily = UiFont, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center,
                    FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = primary ? new SolidColorBrush(t.AccentText) : new SolidColorBrush(t.Text)
                }
            };
            b.MouseEnter += delegate { b.Opacity = 0.88; };
            b.MouseLeave += delegate { b.Opacity = 1; };
            b.MouseLeftButtonUp += delegate { click(); };
            return b;
        }
    }
}
