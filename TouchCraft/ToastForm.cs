using System.Drawing.Drawing2D;

namespace TouchCraft;

/// <summary>A small, non-activating, click-through notice in the corner of the active screen.</summary>
public sealed class ToastForm : Form
{
    private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = 1500 };
    private readonly Font _titleFont = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
    private readonly Font _hintFont = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
    private string _title = "";
    private string _hint = "";
    private int? _percent;

    public ToastForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(292, 82);
        BackColor = Color.FromArgb(17, 24, 39);
        DoubleBuffered = true;
        Opacity = 0.97;
        using (var path = AppIcon.Rounded(new RectangleF(0, 0, Width, Height), 16))
            Region = new Region(path);
        _timer.Tick += (s, e) => { _timer.Stop(); Hide(); };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
            cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT (click-through)
            return cp;
        }
    }

    public void ShowToast(string title, int? percent = null, string hint = null)
    {
        _title = title ?? "";
        _hint = hint ?? "";
        _percent = percent;
        if (_percent.HasValue && string.IsNullOrEmpty(_hint)) _hint = "屏幕亮度";
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Right - Width - 24, area.Bottom - Height - 24);
        if (!Visible) Show();
        Invalidate();
        _timer.Stop();
        _timer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var bg = new SolidBrush(Color.FromArgb(17, 24, 39))) g.FillRectangle(bg, ClientRectangle);

        // accent stripe
        using (var stripe = new SolidBrush(Color.FromArgb(59, 130, 246))) g.FillRectangle(stripe, 0, 0, 5, Height);

        using (var white = new SolidBrush(Color.White))
            g.DrawString(_title, _titleFont, white, 22, _percent.HasValue ? 14 : (Height - _titleFont.GetHeight(g)) / 2 - 2);

        if (_percent.HasValue)
        {
            using var hintBrush = new SolidBrush(Color.FromArgb(203, 213, 225));
            g.DrawString(_hint + "  " + _percent.Value + "%", _hintFont, hintBrush, 22, 42);
            float trackX = 22, trackY = 65, trackW = Width - 44, trackH = 5;
            using (var track = new SolidBrush(Color.FromArgb(55, 65, 81)))
            using (var trackPath = AppIcon.Rounded(new RectangleF(trackX, trackY, trackW, trackH), trackH / 2))
                g.FillPath(track, trackPath);
            float fillW = Math.Max(trackH, trackW * Math.Max(0, _percent.Value) / 100f);
            using (var fill = new SolidBrush(Color.FromArgb(59, 130, 246)))
            using (var fillPath = AppIcon.Rounded(new RectangleF(trackX, trackY, fillW, trackH), trackH / 2))
                g.FillPath(fill, fillPath);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _titleFont.Dispose();
            _hintFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
