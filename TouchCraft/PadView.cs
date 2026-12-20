using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace TouchCraft;

/// <summary>
/// Visual touchpad map: edge bands, corners, three-finger pinch binding, live finger dots and a
/// short flash when a trigger fires. All geometry comes from the active AppConfig (millimetres).
/// </summary>
public sealed class PadView : Control
{
    private AppConfig _config;
    private List<PointF> _contacts = new List<PointF>();
    private string _flashTrigger = "";
    private long _flashUntil;
    private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 40 };

    private readonly Font _labelFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
    private readonly Font _smallFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
    private readonly Font _centerFont = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
    private readonly Font _dotFont = new Font("Microsoft YaHei UI", 7.5f, FontStyle.Bold);

    private static readonly Color Blue = Color.FromArgb(37, 99, 235);
    private static readonly Color Green = Color.FromArgb(5, 150, 105);
    private static readonly Color Amber = Color.FromArgb(217, 119, 6);
    private static readonly Color Slate = Color.FromArgb(100, 116, 139);
    private static readonly Color Purple = Color.FromArgb(124, 58, 237);
    private static readonly Color Ink = Color.FromArgb(71, 85, 105);

    public PadView()
    {
        DoubleBuffered = true;
        BackColor = Color.White;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        _timer.Tick += (s, e) => { if (Visible) Invalidate(); };
    }

    public void UpdateConfig(AppConfig config)
    {
        _config = config;
        Invalidate();
    }

    public void SetContacts(List<PointF> contactsMm)
    {
        _contacts = contactsMm ?? new List<PointF>();
        Invalidate();
    }

    public void Flash(string trigger)
    {
        string mapped = trigger ?? "";
        if (mapped.StartsWith("inward_", StringComparison.Ordinal))
        {
            string suffix = mapped.Substring("inward_".Length);
            if (suffix == "left" || suffix == "right" || suffix == "top" || suffix == "bottom") mapped = "edge_" + suffix;
            else mapped = "corner_" + suffix;
        }
        else if (mapped.StartsWith("swipe2_", StringComparison.Ordinal) || mapped.StartsWith("pinch2_", StringComparison.Ordinal)
                 || mapped == "tap2" || mapped == "hold2")
        {
            mapped = "two";
        }
        _flashTrigger = mapped;
        _flashUntil = Environment.TickCount64 + 420;
        Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        _timer.Enabled = Visible;
        if (Visible) Invalidate();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _timer.Stop();
        base.OnHandleDestroyed(e);
    }

    private Binding Bind(string id)
    {
        Binding b;
        if (_config != null && _config.Bindings.TryGetValue(id, out b)) return b;
        return null;
    }

    private string Desc(string id, int max = 99)
    {
        string d = Catalog.Describe(Bind(id));
        if (d.Length > max) d = d.Substring(0, Math.Max(1, max - 1)) + "…";
        return d;
    }

    private bool IsBound(string id)
    {
        var b = Bind(id);
        return b != null && !b.IsNone;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Color.White);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        if (_config == null) return;
        var c = _config;

        float W = ClientSize.Width, H = ClientSize.Height;
        const float side = 70f, top = 38f, bottom = 78f;
        float availW = Math.Max(80, W - 2 * side);
        float availH = Math.Max(80, H - top - bottom);
        float aspect = (float)Math.Clamp(c.PadWidthMm / c.PadHeightMm, 0.8, 2.6);
        float padW, padH;
        if (availW / availH > aspect) { padH = availH; padW = padH * aspect; }
        else { padW = availW; padH = padW / aspect; }
        var pad = new RectangleF(side + (availW - padW) / 2f, top + (availH - padH) / 2f, padW, padH);

        long now = Environment.TickCount64;
        bool flashing = now < _flashUntil;
        string hot = flashing ? _flashTrigger : "";

        // drop shadow
        using (var shadowPath = AppIcon.Rounded(new RectangleF(pad.X + 1, pad.Y + 5, pad.Width, pad.Height), 16))
        using (var shadow = new SolidBrush(Color.FromArgb(16, 15, 23, 42)))
            g.FillPath(shadow, shadowPath);

        using var padPath = AppIcon.Rounded(pad, 16);
        using (var bg = new LinearGradientBrush(new RectangleF(pad.X, pad.Y - 1, pad.Width, pad.Height + 2),
                   Color.FromArgb(249, 250, 252), Color.FromArgb(230, 236, 243), 90f))
            g.FillPath(bg, padPath);

        var state = g.Save();
        g.SetClip(padPath, CombineMode.Intersect);

        float ew = pad.Width * (float)(c.EdgeWidthMm / c.PadWidthMm);
        float eh = pad.Height * (float)(c.EdgeWidthMm / c.PadHeightMm);

        // edge bands
        DrawBand(g, "edge_left", new RectangleF(pad.X, pad.Y, ew, pad.Height), Blue, hot, IsBound("edge_left"));
        DrawBand(g, "edge_right", new RectangleF(pad.Right - ew, pad.Y, ew, pad.Height), Green, hot, IsBound("edge_right"));
        DrawBand(g, "edge_top", new RectangleF(pad.X, pad.Y, pad.Width, eh), Amber, hot, IsBound("edge_top"));
        DrawBand(g, "edge_bottom", new RectangleF(pad.X, pad.Bottom - eh, pad.Width, eh), Slate, hot, IsBound("edge_bottom"));

        // corner hold markers
        float cw = pad.Width * (float)(c.CornerSizeMm / c.PadWidthMm);
        float chh = pad.Height * (float)(c.CornerSizeMm / c.PadHeightMm);
        float mark = Math.Max(10f, Math.Min(cw, chh) * 0.46f);
        DrawCornerMark(g, "corner_top_left", new RectangleF(pad.X + 7, pad.Y + 7, mark, mark), hot, IsBound("corner_top_left"));
        DrawCornerMark(g, "corner_top_right", new RectangleF(pad.Right - 7 - mark, pad.Y + 7, mark, mark), hot, IsBound("corner_top_right"));
        DrawCornerMark(g, "corner_bottom_left", new RectangleF(pad.X + 7, pad.Bottom - 7 - mark, mark, mark), hot, IsBound("corner_bottom_left"));
        DrawCornerMark(g, "corner_bottom_right", new RectangleF(pad.Right - 7 - mark, pad.Bottom - 7 - mark, mark, mark), hot, IsBound("corner_bottom_right"));

        if (hot == "pinch3_in" || hot == "pinch3_out" || hot == "two")
        {
            using var halo = new SolidBrush(Color.FromArgb(36, Blue));
            g.FillEllipse(halo, pad.X + pad.Width / 2 - 52, pad.Y + pad.Height / 2 - 52, 104, 104);
        }

        // inner rim
        using (var rim = new Pen(Color.FromArgb(203, 213, 225), 1.2f))
            g.DrawPath(rim, padPath);
        g.Restore(state);

        // labels around the pad
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var far = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };
        using var near = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center };

        using (var topBrush = new SolidBrush(IsBound("edge_top") ? Color.FromArgb(180, 83, 9) : Color.FromArgb(148, 163, 184)))
            g.DrawString("上缘  " + Desc("edge_top", 9), _labelFont, topBrush, new RectangleF(pad.X, pad.Y - 28, pad.Width, 22), center);

        using (var leftBrush = new SolidBrush(IsBound("edge_left") ? Color.FromArgb(29, 78, 216) : Color.FromArgb(148, 163, 184)))
            g.DrawString("左缘\n" + Desc("edge_left", 5), _labelFont, leftBrush, new RectangleF(0, pad.Y + pad.Height / 2 - 26, pad.X - 8, 52), far);

        using (var rightBrush = new SolidBrush(IsBound("edge_right") ? Color.FromArgb(4, 120, 87) : Color.FromArgb(148, 163, 184)))
            g.DrawString("右缘\n" + Desc("edge_right", 5), _labelFont, rightBrush, new RectangleF(pad.Right + 8, pad.Y + pad.Height / 2 - 26, W - pad.Right - 10, 52), near);

        using (var bottomBrush = new SolidBrush(IsBound("edge_bottom") ? Slate : Color.FromArgb(148, 163, 184)))
            g.DrawString("下缘  " + Desc("edge_bottom", 8), _smallFont, bottomBrush, new RectangleF(pad.X, pad.Bottom + 5, pad.Width, 18), center);

        // centre text: pinch hint
        string centreColor = (hot == "pinch3_in" || hot == "pinch3_out") ? "#2563EB" : "#475569";
        bool anyPinch = IsBound("pinch3_in") || IsBound("pinch3_out");
        using (var titleBrush = new SolidBrush((hot == "pinch3_in" || hot == "pinch3_out" || hot == "two") ? Blue : Color.FromArgb(71, 85, 105)))
            g.DrawString(anyPinch ? "三指捏合" : "三指捏合 · 未设置", _centerFont, titleBrush, new RectangleF(pad.X, pad.Y + pad.Height / 2 - (anyPinch ? 30 : 14), pad.Width, 26), center);
        if (anyPinch)
        {
            using var detail = new SolidBrush(IsBound("pinch3_in") ? Color.FromArgb(30, 64, 175) : Color.FromArgb(148, 163, 184));
            g.DrawString("向内  " + Desc("pinch3_in", 14), _smallFont, detail, new RectangleF(pad.X, pad.Y + pad.Height / 2 + 1, pad.Width, 20), center);
            using var detail2 = new SolidBrush(IsBound("pinch3_out") ? Color.FromArgb(30, 64, 175) : Color.FromArgb(148, 163, 184));
            g.DrawString("向外  " + Desc("pinch3_out", 14), _smallFont, detail2, new RectangleF(pad.X, pad.Y + pad.Height / 2 + 20, pad.Width, 20), center);
        }

        // corner / pinch summary rows at the bottom of the control
        string corners = "";
        foreach (var pair in new[]
                 {
                     new KeyValuePair<string, string>("corner_top_left", "左上"), new KeyValuePair<string, string>("corner_top_right", "右上"),
                     new KeyValuePair<string, string>("corner_bottom_left", "左下"), new KeyValuePair<string, string>("corner_bottom_right", "右下"),
                 })
        {
            if (!IsBound(pair.Key)) continue;
            if (corners.Length > 0) corners += "  ·  ";
            corners += pair.Value + " " + Desc(pair.Key, 9);
        }
        if (corners.Length == 0) corners = "未设置";
        using (var infoBrush = new SolidBrush(Color.FromArgb(100, 116, 139)))
            g.DrawString("四角长按   " + corners, _smallFont, infoBrush, new RectangleF(4, H - 40, W - 8, 18), center);

        string pinchSummary = anyPinch
            ? "内 " + Desc("pinch3_in", 10) + "   ·   外 " + Desc("pinch3_out", 10)
            : "未设置";
        using (var infoBrush2 = new SolidBrush(Color.FromArgb(100, 116, 139)))
            g.DrawString("三指捏合   " + pinchSummary, _smallFont, infoBrush2, new RectangleF(4, H - 21, W - 8, 18), center);

        // live contacts
        int idx = 1;
        foreach (var pt in _contacts)
        {
            float px = pad.X + (float)Math.Clamp(pt.X / c.PadWidthMm, 0, 1) * pad.Width;
            float py = pad.Y + (float)Math.Clamp(pt.Y / c.PadHeightMm, 0, 1) * pad.Height;
            using (var glow = new SolidBrush(Color.FromArgb(40, 37, 99, 235)))
                g.FillEllipse(glow, px - 15, py - 15, 30, 30);
            using (var ring = new SolidBrush(Color.White))
                g.FillEllipse(ring, px - 10, py - 10, 20, 20);
            using (var dot = new SolidBrush(Color.FromArgb(37, 99, 235)))
                g.FillEllipse(dot, px - 8, py - 8, 16, 16);
            using var white = new SolidBrush(Color.White);
            g.DrawString(idx.ToString(), _dotFont, white, new RectangleF(px - 8, py - 9, 16, 16), center);
            idx++;
        }
    }

    private static void DrawBand(Graphics g, string id, RectangleF rect, Color color, string hot, bool bound)
    {
        bool isHot = hot == id;
        int alpha = bound ? (isHot ? 125 : 36) : (isHot ? 70 : 18);
        using (var b = new SolidBrush(Color.FromArgb(alpha, color)))
            g.FillRectangle(b, rect);
        if (isHot)
        {
            using var glow = new SolidBrush(Color.FromArgb(90, color));
            if (id == "edge_left") g.FillRectangle(glow, rect.X, rect.Y, 4, rect.Height);
            else if (id == "edge_right") g.FillRectangle(glow, rect.Right - 4, rect.Y, 4, rect.Height);
            else if (id == "edge_top") g.FillRectangle(glow, rect.X, rect.Y, rect.Width, 4);
            else g.FillRectangle(glow, rect.X, rect.Bottom - 4, rect.Width, 4);
        }
    }

    private static void DrawCornerMark(Graphics g, string id, RectangleF rect, string hot, bool bound)
    {
        bool isHot = hot == id;
        int alpha = isHot ? 200 : (bound ? 66 : 24);
        using var b = new SolidBrush(Color.FromArgb(alpha, Purple));
        using var path = AppIcon.Rounded(rect, 5f);
        g.FillPath(b, path);
        if (bound && !isHot)
        {
            using var ring = new Pen(Color.FromArgb(90, Purple), 1f);
            g.DrawPath(ring, path);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _labelFont.Dispose();
            _smallFont.Dispose();
            _centerFont.Dispose();
            _dotFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
