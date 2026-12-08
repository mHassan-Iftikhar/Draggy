using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Draggy
{
    /// <summary>Flat, Windows 11–style renderer for the tray menu (rounded hover, hairline separators, light/dark).</summary>
    class FlatMenuRenderer : ToolStripRenderer
    {
        readonly Color bg, fg, dim, hover, border, sep, accent;

        public FlatMenuRenderer(Theme t)
        {
            accent = Theme.ToGdi(t.Accent);
            if (t.Dark)
            {
                bg = Color.FromArgb(0x2C, 0x2C, 0x2C); fg = Color.FromArgb(0xF3, 0xF3, 0xF3); dim = Color.FromArgb(0x9A, 0x9A, 0x9A);
                hover = Color.FromArgb(0x3A, 0x3A, 0x3A); border = Color.FromArgb(0x45, 0x45, 0x45); sep = Color.FromArgb(0x40, 0x40, 0x40);
            }
            else
            {
                bg = Color.FromArgb(0xF9, 0xF9, 0xF9); fg = Color.FromArgb(0x1A, 0x1A, 0x1A); dim = Color.FromArgb(0x80, 0x80, 0x80);
                hover = Color.FromArgb(0xEA, 0xEA, 0xEA); border = Color.FromArgb(0xDA, 0xDA, 0xDA); sep = Color.FromArgb(0xE3, 0xE3, 0xE3);
            }
        }

        static GraphicsPath Rounded(Rectangle r, int radius)
        {
            int d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(bg)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            using (var p = new Pen(border)) e.Graphics.DrawRectangle(p, r);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2);
            using (var path = Rounded(r, 4))
            using (var b = new SolidBrush(hover))
                g.FillPath(b, path);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? fg : dim;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (var p = new Pen(sep)) e.Graphics.DrawLine(p, 10, y, e.Item.Width - 10, y);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.ImageRectangle;
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (var p = new Pen(accent, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(p, new[] { new PointF(cx - 5, cy), new PointF(cx - 1.5f, cy + 3.5f), new PointF(cx + 5, cy - 4) });
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = fg;
            base.OnRenderArrow(e);
        }
    }
}
