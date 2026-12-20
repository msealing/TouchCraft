using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace TouchCraft;

/// <summary>Draws the app/tray icon at runtime so the build needs no binary asset pipeline.</summary>
internal static class AppIcon
{
    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Icon Create(int size = 32)
    {
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var bg = Rounded(new RectangleF(0.5f, 0.5f, size - 1, size - 1), size * 0.24f);
            using var brush = new LinearGradientBrush(new PointF(0, 0), new PointF(size, size), Color.FromArgb(37, 99, 235), Color.FromArgb(16, 185, 129));
            g.FillPath(brush, bg);

            // A tiny touchpad with a finger dot.
            float m = size * 0.24f;
            using var pen = new Pen(Color.White, Math.Max(1.5f, size * 0.065f)) { LineJoin = LineJoin.Round };
            using var pad = Rounded(new RectangleF(m, size * 0.30f, size - 2 * m, size * 0.50f), size * 0.07f);
            g.DrawPath(pen, pad);
            using var dot = new SolidBrush(Color.White);
            float r = size * 0.065f;
            g.FillEllipse(dot, size * 0.5f - r, size * 0.52f - r, r * 2, r * 2);
        }

        IntPtr h = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(h);
            return (Icon)tmp.Clone();
        }
        finally
        {
            DestroyIcon(h);
        }
    }

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0.5f)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
