using System;
using Microsoft.Win32;
using System.Windows.Media;

namespace Draggy
{
    /// <summary>Follows the Windows light/dark setting and accent colour so Draggy looks native.</summary>
    public class Theme
    {
        public bool Dark;
        public Color Accent, AccentText;
        public Color Surface, Border, Divider, Text, SubText, HoverText;

        public static Theme Current()
        {
            var t = new Theme();
            t.Dark = ReadDword(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) == 0;
            t.Accent = ReadAccent();
            // Accent text: white on dark accents, near-black on light ones.
            double lum = (0.299 * t.Accent.R + 0.587 * t.Accent.G + 0.114 * t.Accent.B) / 255;
            t.AccentText = lum > 0.62 ? Color.FromRgb(0x10, 0x10, 0x10) : Colors.White;

            if (t.Dark)
            {
                t.Surface = Color.FromArgb(246, 0x20, 0x20, 0x20);
                t.Border = Color.FromArgb(40, 255, 255, 255);
                t.Divider = Color.FromArgb(22, 255, 255, 255);
                t.Text = Color.FromRgb(0xF3, 0xF3, 0xF3);
                t.SubText = Color.FromArgb(150, 255, 255, 255);
            }
            else
            {
                t.Surface = Color.FromArgb(248, 0xFB, 0xFB, 0xFB);
                t.Border = Color.FromArgb(30, 0, 0, 0);
                t.Divider = Color.FromArgb(18, 0, 0, 0);
                t.Text = Color.FromRgb(0x1A, 0x1A, 0x1A);
                t.SubText = Color.FromArgb(140, 0, 0, 0);
            }
            return t;
        }

        /// <summary>Taskbar (system) theme, which can differ from the apps theme.</summary>
        public static bool TaskbarDark()
        {
            return ReadDword(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) == 0;
        }

        static int ReadDword(string key, string name, int fallback)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(key))
                {
                    object v = k == null ? null : k.GetValue(name);
                    return v is int ? (int)v : fallback;
                }
            }
            catch { return fallback; }
        }

        static Color ReadAccent()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    object v = k == null ? null : k.GetValue("AccentColor");
                    if (v is int)
                    {
                        uint abgr = unchecked((uint)(int)v);
                        return Color.FromRgb((byte)(abgr & 0xFF), (byte)((abgr >> 8) & 0xFF), (byte)((abgr >> 16) & 0xFF));
                    }
                }
            }
            catch { }
            return Color.FromRgb(0x00, 0x78, 0xD4); // Windows default blue
        }

        public static System.Drawing.Color ToGdi(Color c) { return System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B); }
    }
}
