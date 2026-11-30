using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SerialSpy;

/// <summary>Draws the tray icon: a D-sub style connector with a badge showing the number of ports.</summary>
internal static class TrayIconRenderer
{
    public static Icon Render(int portCount)
    {
        const int size = 32;
        using var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            Color body = portCount > 0 ? Color.FromArgb(0x1F, 0x7A, 0xE0) : Color.FromArgb(0x7A, 0x7A, 0x7A);

            using var shell = new GraphicsPath();
            shell.AddPolygon(new[]
            {
                new PointF(2.5f, 7.5f), new PointF(29.5f, 7.5f),
                new PointF(25.0f, 23.5f), new PointF(7.0f, 23.5f),
            });
            using (var brush = new SolidBrush(body)) g.FillPath(brush, shell);
            using (var pen = new Pen(Color.White, 1.6f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, shell);

            using var pin = new SolidBrush(Color.White);
            for (int i = 0; i < 5; i++) g.FillEllipse(pin, 7.4f + i * 4.3f, 11.0f, 2.6f, 2.6f);
            for (int i = 0; i < 4; i++) g.FillEllipse(pin, 9.6f + i * 4.3f, 16.6f, 2.6f, 2.6f);

            if (portCount > 0)
            {
                var badge = new RectangleF(16, 15, 16, 16);
                using (var badgeBrush = new SolidBrush(Color.FromArgb(0xF0, 0x7B, 0x1A))) g.FillEllipse(badgeBrush, badge);
                using (var pen = new Pen(Color.White, 1.2f)) g.DrawEllipse(pen, badge);

                string text = portCount > 9 ? "9+" : portCount.ToString();
                using var font = new Font("Segoe UI", portCount > 9 ? 7.5f : 9.5f, FontStyle.Bold, GraphicsUnit.Pixel);
                var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(text, font, Brushes.White, new RectangleF(badge.X, badge.Y + 0.5f, badge.Width, badge.Height), fmt);
            }
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
