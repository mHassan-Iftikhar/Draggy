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

namespace Draggy
{
    /// <summary>
    /// Settings window for tools marked "…" (Resize…, Compress…, Speed…). With several files it also asks
    /// where to save, so there is only one dialog. Result: Spec (e.g. "tool:resize?mode=exact&w=1080&h=1080&fit=fill") and Folder.
    /// </summary>
    class ToolDialog : Window
    {
        public string Spec;
        public string Folder;      // null = next to the originals
        public string Mode;        // "same", "new", "pick" (remembered for next time)
        public string PickedDir;

        readonly EditorKit k = new EditorKit();
        readonly Dictionary<string, string> opts = new Dictionary<string, string>();
        readonly FormatDef fmt;
        readonly string[] files;
        readonly string baseDir;
        TextBox folderName;
        TextBlock pickLabel;
        int saveMode;

        public ToolDialog(string[] files, FormatDef fmt, string lastMode, string lastPicked, Point centerDip)
        {
            this.files = files;
            this.fmt = fmt;
            baseDir = System.IO.Path.GetDirectoryName(files[0]);
            PickedDir = lastPicked != null && Directory.Exists(lastPicked) ? lastPicked : null;
            Kind kind = Formats.KindOf(files[0]);

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            Title = "Draggy — " + fmt.Label.TrimEnd('…');
            UseLayoutRounding = true;
            FontFamily = EditorKit.UiFont;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

            var card = new Border
            {
                Width = 440, Margin = new Thickness(28), CornerRadius = new CornerRadius(10),
                Background = k.PanelB, BorderBrush = k.BorderB, BorderThickness = new Thickness(1),
                Padding = new Thickness(24, 22, 24, 20),
                Effect = new DropShadowEffect { BlurRadius = 36, ShadowDepth = 8, Direction = 270, Opacity = k.T.Dark ? 0.5 : 0.18, Color = Colors.Black }
            };
            card.MouseLeftButtonDown += delegate (object s, MouseButtonEventArgs e) { if (e.OriginalSource == card || e.OriginalSource is TextBlock) try { DragMove(); } catch { } };
            var stack = new StackPanel();
            string what = files.Length == 1 ? System.IO.Path.GetFileName(files[0]) : files.Length + " files";
            stack.Children.Add(k.Label(fmt.Label.TrimEnd('…') + " " + (files.Length == 1 ? "" : what), 18, false, true));
            var sub = k.Label(files.Length == 1 ? what : "The same settings are used for every file.", 12.5, true, false);
            sub.Margin = new Thickness(0, 3, 0, 4);
            stack.Children.Add(sub);

            string tool = fmt.ToolName;
            if (kind == Kind.Image && tool == "resize") BuildImageResize(stack);
            else if (kind == Kind.Image && tool == "compress") BuildImageCompress(stack);
            else if (kind == Kind.Video && tool == "compress") BuildVideoCompress(stack);
            else if (kind == Kind.Video && tool == "resize") BuildVideoResize(stack);
            else if (kind == Kind.Audio && tool == "compress") BuildAudioCompress(stack);
            else if (tool == "speed") BuildSpeed(stack, kind == Kind.Video ? 5 : 3);

            if (files.Length > 1) BuildSave(stack, lastMode);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
            var cancel = k.Button("Cancel", false, delegate { DialogResult = false; });
            var ok = k.Button(files.Length == 1 ? fmt.Label.TrimEnd('…') : fmt.Label.TrimEnd('…') + " " + files.Length, true, Accept);
            ok.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(cancel); buttons.Children.Add(ok);
            stack.Children.Add(buttons);
            card.Child = stack;
            Content = card;

            PreviewKeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) { DialogResult = false; e.Handled = true; }
                else if (e.Key == Key.Enter) { Accept(); e.Handled = true; }
            };
            Loaded += delegate
            {
                var wa = SystemParameters.WorkArea;
                Left = Math.Max(wa.Left, Math.Min(centerDip.X - ActualWidth / 2, wa.Right - ActualWidth));
                Top = Math.Max(wa.Top, Math.Min(centerDip.Y - ActualHeight / 2, wa.Bottom - ActualHeight));
                card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
                Activate();
            };
        }

        // ------------------------------------------------------------------ building blocks

        ChipRow Choice(Panel parent, string title, string key, string[] labels, string[] values, int def)
        {
            if (title != null) parent.Children.Add(k.Header(title));
            opts[key] = values[def];
            var row = k.Chips(labels, def, delegate (int i) { opts[key] = values[i]; });
            parent.Children.Add(row);
            return row;
        }

        void Note(Panel parent, string text)
        {
            var l = k.Label(text, 12, true, false);
            l.TextWrapping = TextWrapping.Wrap; l.Margin = new Thickness(0, 2, 0, 0);
            parent.Children.Add(l);
        }

        // ------------------------------------------------------------------ tools

        void BuildImageResize(StackPanel p)
        {
            var pct = new StackPanel();
            var lng = new StackPanel();
            var exact = new StackPanel();
            opts["mode"] = "exact";
            p.Children.Add(k.Header("Resize by"));
            var panels = new[] { exact, pct, lng };
            var modes = new[] { "exact", "pct", "long" };
            p.Children.Add(k.Chips(new[] { "Exact size", "Percentage", "Longest side" }, 0, delegate (int i)
            {
                opts["mode"] = modes[i];
                for (int n = 0; n < 3; n++) panels[n].Visibility = n == i ? Visibility.Visible : Visibility.Collapsed;
            }));

            // exact size: presets + custom fields + how to fit
            exact.Children.Add(k.Header("Size"));
            string[] presets = { "1080x1080", "1080x1350", "1920x1080", "1080x1920", "1200x630", "512x512" };
            string[] names = { "1080 × 1080  Square", "1080 × 1350  Portrait", "1920 × 1080  Landscape", "1080 × 1920  Story", "1200 × 630  Link", "512 × 512  Icon" };
            var wBox = k.Field("1080", false); var hBox = k.Field("1080", false);
            wBox.Width = 90; hBox.Width = 90;
            opts["w"] = "1080"; opts["h"] = "1080";
            bool setting = false;
            ChipRow presetRow = null;
            presetRow = k.Chips(names, 0, delegate (int i)
            {
                var wh = presets[i].Split('x');
                setting = true; wBox.Text = wh[0]; hBox.Text = wh[1]; setting = false;
            });
            exact.Children.Add(presetRow);
            var fields = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
            fields.Children.Add(wBox);
            var x = k.Label("×", 14, true, false); x.Margin = new Thickness(10, 4, 10, 0);
            fields.Children.Add(x);
            fields.Children.Add(hBox);
            var px = k.Label("px", 12.5, true, false); px.Margin = new Thickness(10, 6, 0, 0);
            fields.Children.Add(px);
            exact.Children.Add(fields);
            TextChangedEventHandler changed = delegate
            {
                opts["w"] = new string(wBox.Text.Where(char.IsDigit).ToArray());
                opts["h"] = new string(hBox.Text.Where(char.IsDigit).ToArray());
                if (!setting) presetRow.Select(-1, false);
            };
            wBox.TextChanged += changed; hBox.TextChanged += changed;
            Choice(exact, "Fit", "fit", new[] { "Crop to fill", "Fit inside", "Stretch" }, new[] { "fill", "pad", "stretch" }, 0);
            Note(exact, "Crop to fill keeps the centre and trims the edges, so every picture comes out exactly this size.");

            Choice(pct, "Scale", "pct", new[] { "25%", "50%", "75%", "150%", "200%" }, new[] { "25", "50", "75", "150", "200" }, 1);
            Choice(lng, "Longest side", "px", new[] { "3840", "2560", "1920", "1280", "1080", "800", "512" }, new[] { "3840", "2560", "1920", "1280", "1080", "800", "512" }, 2);
            Note(lng, "Keeps the proportions. Good for photos of different shapes.");
            pct.Visibility = Visibility.Collapsed; lng.Visibility = Visibility.Collapsed;
            p.Children.Add(exact); p.Children.Add(pct); p.Children.Add(lng);
        }

        void BuildImageCompress(StackPanel p)
        {
            Choice(p, "Strength", "q", new[] { "Light", "Balanced", "Strong" }, new[] { "90", "78", "62" }, 1);
            Choice(p, "Largest side", "max", new[] { "Keep", "3840", "2560", "1920", "1280" }, new[] { "0", "3840", "2560", "1920", "1280" }, 2);
            Choice(p, "Format", "fmt", new[] { "Auto", "Same", "JPG", "WEBP", "AVIF" }, new[] { "auto", "same", "jpg", "webp", "avif" }, 0);
            Note(p, "Auto picks JPG for photos and WEBP for pictures with transparency. Files that wouldn't get smaller are skipped.");
        }

        void BuildVideoCompress(StackPanel p)
        {
            Choice(p, "Quality", "crf", new[] { "High", "Balanced", "Small file" }, new[] { "23", "28", "32" }, 1);
            Choice(p, "Resolution", "h", new[] { "Keep", "1080p", "720p", "480p" }, new[] { "0", "1080", "720", "480" }, 1);
            Choice(p, "Codec", "codec", new[] { "H.264 · plays everywhere", "HEVC · about half the size" }, new[] { "h264", "hevc" }, 0);
        }

        void BuildVideoResize(StackPanel p)
        {
            Choice(p, "Resolution", "h", new[] { "4K", "1440p", "1080p", "720p", "480p", "360p" }, new[] { "2160", "1440", "1080", "720", "480", "360" }, 3);
            Note(p, "Sets the short side, so portrait videos work too. Proportions are kept.");
        }

        void BuildAudioCompress(StackPanel p)
        {
            Choice(p, "Bitrate", "br", new[] { "64 kbps", "96 kbps", "128 kbps", "192 kbps" }, new[] { "64", "96", "128", "192" }, 2);
            Choice(p, "Format", "fmt", new[] { "MP3", "M4A", "OPUS" }, new[] { "mp3", "m4a", "opus" }, 0);
            Note(p, "64–96 kbps is fine for speech, 128 kbps and up for music. Opus sounds best at low bitrates.");
        }

        void BuildSpeed(StackPanel p, int def)
        {
            Choice(p, "Speed", "x", new[] { "0.25×", "0.5×", "0.75×", "1.25×", "1.5×", "2×", "3×", "4×" }, new[] { "0.25", "0.5", "0.75", "1.25", "1.5", "2", "3", "4" }, def);
            Note(p, "Sound keeps its natural pitch.");
        }

        // ------------------------------------------------------------------ where to save

        void BuildSave(StackPanel p, string lastMode)
        {
            p.Children.Add(k.Header("Save to"));
            string[] modes = { "new", "same", "pick" };
            int start = Math.Max(0, Array.IndexOf(modes, lastMode));
            if (start == 2 && PickedDir == null) start = 0;
            saveMode = start;
            folderName = k.Field(fmt.Done, false);
            pickLabel = k.Label(PickedDir ?? "", 12, true, false);
            pickLabel.Margin = new Thickness(0, 2, 0, 0);
            ChipRow row = null;
            row = k.Chips(new[] { "New folder", "Next to originals", "Choose folder…" }, start, delegate (int i)
            {
                if (i == 2 && !Pick()) { row.Select(saveMode, false); return; }
                saveMode = i;
                folderName.Visibility = i == 0 ? Visibility.Visible : Visibility.Collapsed;
                pickLabel.Visibility = i == 2 ? Visibility.Visible : Visibility.Collapsed;
            });
            p.Children.Add(row);
            p.Children.Add(folderName);
            p.Children.Add(pickLabel);
            folderName.Visibility = start == 0 ? Visibility.Visible : Visibility.Collapsed;
            pickLabel.Visibility = start == 2 ? Visibility.Visible : Visibility.Collapsed;
        }

        bool Pick()
        {
            string d = FolderPicker.Pick(new WindowInteropHelper(this).Handle, "Choose where to save", PickedDir ?? baseDir);
            if (d == null) return false;
            PickedDir = d; pickLabel.Text = d;
            return true;
        }

        void Accept()
        {
            if (opts.ContainsKey("w") && (opts["w"].Length == 0 || opts["h"].Length == 0 || opts["w"] == "0" || opts["h"] == "0") && opts["mode"] == "exact") return;
            var parts = opts.Select(kv => kv.Key + "=" + Uri.EscapeDataString(kv.Value));
            Spec = "tool:" + fmt.ToolName + "?" + string.Join("&", parts);
            Mode = files.Length > 1 ? new[] { "new", "same", "pick" }[saveMode] : null;
            Folder = null;
            if (files.Length > 1)
            {
                if (saveMode == 0)
                {
                    string name = new string(folderName.Text.Trim().Where(c => Array.IndexOf(System.IO.Path.GetInvalidFileNameChars(), c) < 0).ToArray()).Trim().TrimEnd('.');
                    if (name.Length == 0) { folderName.Focus(); return; }
                    Folder = System.IO.Path.Combine(baseDir, name);
                }
                else if (saveMode == 2) Folder = PickedDir;
            }
            DialogResult = true;
        }
    }
}
