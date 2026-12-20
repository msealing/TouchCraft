using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace TouchCraft;

public sealed class SettingsForm : Form
{
    internal readonly TrayApp _app;
    internal AppConfig _cfg;
    private PadView _pad;
    private Label _statusLabel;
    private Label _lastLabel;
    private ListBox _eventsList;
    private Panel _rowsHost;
    private readonly List<BindingRow> _rows = new List<BindingRow>();
    private readonly System.Windows.Forms.Timer _tick = new System.Windows.Forms.Timer { Interval = 2000 };
    private readonly Dictionary<string, long> _lastLogAt = new Dictionary<string, long>();
    private bool _forceClose;
    private Label _pathLabel;
    private CheckBox _takeoverCheck;
    private Label _takeoverStatus;
    private LinkLabel _takeoverLink;
    private CheckBox _startupCheck;
    private CheckBox _startMinCheck;
    private bool _generalSyncing;
    private bool _uiSyncing;
    public float UiScale { get; private set; } = 1f;

    internal readonly Font _fontNormal = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
    internal readonly Font _fontSmall = new Font("Microsoft YaHei UI", 8.5f, FontStyle.Regular);
    internal readonly Font _fontTiny = new Font("Microsoft YaHei UI", 8f, FontStyle.Regular);
    internal readonly Font _fontBold = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);
    private readonly Font _fontTitle = new Font("Microsoft YaHei UI", 19f, FontStyle.Bold);
    private readonly Font _fontH2 = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);
    private readonly Font _fontSub = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
    private readonly Font _fontStatus = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold);

    internal static readonly Color Ink = Color.FromArgb(15, 23, 42);
    internal static readonly Color Muted = Color.FromArgb(100, 116, 139);
    internal static readonly Color Accent = Color.FromArgb(37, 99, 235);
    internal static readonly Color Line = Color.FromArgb(226, 232, 240);

    public SettingsForm(TrayApp app)
    {
        _app = app;
        _cfg = app.Config;

        Text = "TouchCraft — 触控板手势";
        // Design coordinates are in 96-DPI pixels. Fonts are point based and already follow the
        // monitor DPI, so instead of WinForms font autoscaling we scale the layout once, explicitly.
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(1160, 640);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(243, 245, 247);
        Font = _fontNormal;
        DoubleBuffered = true;
        Icon = AppIcon.Create(32);

        BuildHeader();
        BuildLeftCard();
        BuildRightCard();

        float scale = 1f;
        try
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
        }
        catch { }
        UiScale = scale;
        if (scale > 1.01f)
        {
            SuspendLayout();
            Scale(new SizeF(scale, scale));
            ResumeLayout(false);
        }

        _tick.Tick += (s, e) => { if (Visible) UpdateRuntimeStatus(); };
        _tick.Start();
        FormClosing += OnFormClosing;
    }

    private void BuildHeader()
    {
        var header = new Panel { Location = new Point(0, 0), Size = new Size(1160, 66), BackColor = BackColor };
        Controls.Add(header);
        header.Controls.Add(new Label { Text = "TouchCraft", Font = _fontTitle, ForeColor = Ink, AutoSize = true, Location = new Point(24, 6), BackColor = Color.Transparent });
        header.Controls.Add(new Label { Text = "精准触摸板 · 自定义手势", Font = _fontSub, ForeColor = Muted, AutoSize = true, Location = new Point(27, 42), BackColor = Color.Transparent });
        _statusLabel = new Label
        {
            AutoSize = false,
            Size = new Size(360, 26),
            Location = new Point(780, 20),
            TextAlign = ContentAlignment.MiddleRight,
            Font = _fontStatus,
            ForeColor = Color.FromArgb(5, 150, 105),
            BackColor = Color.Transparent,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Text = "● 正在初始化…",
        };
        header.Controls.Add(_statusLabel);
    }

    private Panel Card(int x, int y, int w, int h)
    {
        var card = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = Color.White };
        card.Paint += (s, e) =>
        {
            using var pen = new Pen(Line);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };
        Controls.Add(card);
        return card;
    }

    private Button MakeButton(string text, int x, int y, int w, EventHandler onClick)
    {
        var b = new Button
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(w, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.White,
            ForeColor = Ink,
            Font = _fontSmall,
            Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
        b.FlatAppearance.BorderSize = 1;
        b.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
        b.Click += onClick;
        return b;
    }

    private void BuildLeftCard()
    {
        var card = Card(20, 72, 510, 552);
        card.Controls.Add(new Label { Text = "触控板分区", Font = _fontH2, ForeColor = Ink, AutoSize = true, Location = new Point(18, 12) });

        _pad = new PadView { Location = new Point(12, 38), Size = new Size(486, 292), BackColor = Color.White };
        card.Controls.Add(_pad);

        _lastLabel = new Label
        {
            Location = new Point(20, 334),
            Size = new Size(470, 22),
            Font = _fontBold,
            ForeColor = Accent,
            AutoEllipsis = true,
            Text = "最近：等待触摸…",
        };
        card.Controls.Add(_lastLabel);
        card.Controls.Add(new Label { Text = "事件记录", Font = _fontBold, ForeColor = Ink, AutoSize = true, Location = new Point(20, 360) });

        _eventsList = new ListBox
        {
            Location = new Point(20, 380),
            Size = new Size(470, 96),
            Font = _fontSmall,
            BorderStyle = BorderStyle.None,
            BackColor = Color.FromArgb(248, 250, 252),
            ForeColor = Color.FromArgb(51, 65, 85),
            IntegralHeight = false,
            SelectionMode = SelectionMode.None,
            HorizontalScrollbar = false,
        };
        card.Controls.Add(_eventsList);

        card.Controls.Add(MakeButton("打开配置文件", 20, 484, 132, (s, e) => _app.OpenConfigFile()));
        card.Controls.Add(MakeButton("重新加载", 160, 484, 88, (s, e) => _app.ReloadConfigFromDisk()));
        card.Controls.Add(MakeButton("恢复默认", 256, 484, 88, (s, e) =>
        {
            var r = MessageBox.Show(this, "将全部手势、绑定和阈值恢复为默认值，并覆盖当前配置文件。\r\n继续吗？", "TouchCraft", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r == DialogResult.Yes) _app.ResetConfigToDefault();
        }));
        card.Controls.Add(MakeButton("打开配置位置", 352, 484, 116, (s, e) => _app.OpenConfigFolder()));

        _pathLabel = new Label
        {
            Location = new Point(20, 522),
            Size = new Size(470, 26),
            Font = _fontTiny,
            ForeColor = Muted,
            AutoEllipsis = true,
            Text = "配置：" + _app.ConfigPath + "\r\n修改绑定后自动保存；手动编辑文件后点“重新加载”。",
        };
        card.Controls.Add(_pathLabel);
    }

    private void BuildRightCard()
    {
        var card = Card(544, 72, 596, 552);
        card.Controls.Add(new Label { Text = "手势绑定", Font = _fontH2, ForeColor = Ink, AutoSize = true, Location = new Point(18, 12) });
        card.Controls.Add(new Label { Text = "修改即自动保存 · 共 26 项，向下滚动查看", Font = _fontSmall, ForeColor = Muted, AutoSize = true, Location = new Point(296, 18) });

        _rowsHost = new Panel
        {
            Location = new Point(14, 42),
            Size = new Size(570, 410),
            BackColor = Color.White,
            AutoScroll = true,
        };
        card.Controls.Add(_rowsHost);

        int y = 0;
        foreach (var info in TriggerCatalog.All)
        {
            var row = new BindingRow(this, info, 540) { Location = new Point(0, y) };
            _rows.Add(row);
            _rowsHost.Controls.Add(row);
            y += row.Height + 2;
        }

        var banner = new Panel { Location = new Point(14, 458), Size = new Size(568, 82), BackColor = Color.FromArgb(255, 251, 235) };
        _takeoverCheck = new CheckBox
        {
            Text = "运行时接管冲突的系统手势（退出后自动恢复）",
            Font = _fontBold,
            ForeColor = Ink,
            AutoSize = true,
            Location = new Point(8, 4),
            BackColor = Color.Transparent,
            FlatStyle = FlatStyle.System,
        };
        _takeoverCheck.CheckedChanged += (s, e) =>
        {
            if (_uiSyncing) return;
            _app.SetTakeoverEnabled(_takeoverCheck.Checked);
        };
        banner.Controls.Add(_takeoverCheck);
        _takeoverStatus = new Label
        {
            Text = "",
            Font = _fontTiny,
            ForeColor = Color.FromArgb(146, 64, 14),
            Location = new Point(28, 29),
            Size = new Size(444, 24),
            AutoEllipsis = true,
            BackColor = Color.Transparent,
        };
        banner.Controls.Add(_takeoverStatus);
        _takeoverLink = new LinkLabel
        {
            Text = "打开设置",
            Font = _fontSmall,
            LinkColor = Accent,
            ActiveLinkColor = Accent,
            LinkBehavior = LinkBehavior.HoverUnderline,
            AutoSize = true,
            Location = new Point(482, 20),
            BackColor = Color.Transparent,
        };
        _takeoverLink.LinkClicked += (s, e) =>
        {
            if (_app.LowIntegrity) _app.RestartElevated();
            else _app.OpenTouchpadSettings();
        };
        banner.Controls.Add(_takeoverLink);
        _startupCheck = new CheckBox
        {
            Text = "开机自启",
            Font = _fontSmall,
            ForeColor = Ink,
            AutoSize = true,
            Location = new Point(8, 55),
            BackColor = Color.Transparent,
            FlatStyle = FlatStyle.System,
        };
        _startupCheck.CheckedChanged += (s, e) =>
        {
            if (_generalSyncing) return;
            _app.SetStartup(_startupCheck.Checked);
            UpdateGeneralOptions();
        };
        banner.Controls.Add(_startupCheck);
        _startMinCheck = new CheckBox
        {
            Text = "启动时最小化到托盘",
            Font = _fontSmall,
            ForeColor = Ink,
            AutoSize = true,
            Location = new Point(118, 55),
            BackColor = Color.Transparent,
            FlatStyle = FlatStyle.System,
        };
        _startMinCheck.CheckedChanged += (s, e) =>
        {
            if (_generalSyncing) return;
            _app.SetStartMinimized(_startMinCheck.Checked);
            UpdateGeneralOptions();
        };
        banner.Controls.Add(_startMinCheck);
        card.Controls.Add(banner);
    }

    /// <summary>Re-stack rows after one of them expands (custom run arguments or custom key pair fields).</summary>
    public void RelayoutRows()
    {
        if (_rowsHost == null) return;
        int y = 0;
        foreach (var row in _rows)
        {
            row.Location = new Point(0, y);
            y += row.Height + 2;
        }
    }

    public void LoadConfigIntoUi(AppConfig cfg)
    {
        _cfg = cfg;
        _pad.UpdateConfig(cfg);
        foreach (var row in _rows) row.LoadFromConfig();
        UpdateRuntimeStatus();
        UpdateTakeoverStatus();
        UpdateGeneralOptions();
    }

    public void RefreshPreview(AppConfig cfg)
    {
        _cfg = cfg;
        _pad.UpdateConfig(cfg);
    }

    public void UpdateContacts(List<PointF> contactsMm)
    {
        _pad.SetContacts(contactsMm);
    }

    public void UpdateRuntimeStatus()
    {
        if (_statusLabel == null) return;
        if (_app.IsPaused)
        {
            _statusLabel.Text = "● 已暂停手势";
            _statusLabel.ForeColor = Color.FromArgb(180, 83, 9);
        }
        else if (_app.DeviceCount == 0)
        {
            _statusLabel.Text = "● 未找到精准触摸板";
            _statusLabel.ForeColor = Color.FromArgb(185, 28, 28);
        }
        else
        {
            _statusLabel.Text = "● 监听中 · " + _app.DeviceCount + " 个触摸板";
            _statusLabel.ForeColor = Color.FromArgb(5, 150, 105);
        }
    }

    public void UpdateTakeoverStatus()
    {
        if (_takeoverCheck == null || _takeoverCheck.IsDisposed) return;
        _uiSyncing = true;
        try
        {
            _takeoverCheck.Checked = _app.TakeoverEnabled;
            _takeoverCheck.Enabled = !_app.LowIntegrity;
            _takeoverStatus.Text = _app.TakeoverStatusText;
            _takeoverLink.Text = _app.LowIntegrity ? "以管理员重启" : "打开设置";
            if (_app.LowIntegrity) _takeoverStatus.ForeColor = Color.FromArgb(185, 28, 28);
            else if (!_app.TakeoverEnabled) _takeoverStatus.ForeColor = Color.FromArgb(146, 64, 14);
            else if (_app.TakeoverActive) _takeoverStatus.ForeColor = Color.FromArgb(4, 120, 87);
            else _takeoverStatus.ForeColor = Color.FromArgb(185, 28, 28);
        }
        finally { _uiSyncing = false; }
    }

    public void UpdateGeneralOptions()
    {
        if (_startupCheck == null || _startupCheck.IsDisposed) return;
        _generalSyncing = true;
        try
        {
            bool startup = _app.IsStartupEnabled();
            _startupCheck.Checked = startup;
            _startMinCheck.Checked = _app.Config.StartMinimized;
            _startMinCheck.Enabled = startup;
        }
        finally { _generalSyncing = false; }
    }

    public void OnPausedChanged(bool paused)
    {
        UpdateRuntimeStatus();
        AppendEvent(paused ? "手势已暂停" : "手势已恢复");
    }

    private string TriggerTitle(string trigger)
    {
        var info = TriggerCatalog.Find(trigger);
        return info != null ? info.Group : trigger;
    }

    public void OnGestureActivity(string trigger, string desc, bool fired, int steps)
    {
        _pad.Flash(trigger);
        string title = TriggerTitle(trigger);
        _lastLabel.Text = "最近：" + title + " → " + desc + (fired ? "" : (steps > 0 ? " +" + steps : " " + steps));

        long now = Environment.TickCount64;
        long last;
        if (!fired && _lastLogAt.TryGetValue(trigger, out last) && now - last < 300) return;
        _lastLogAt[trigger] = now;
        AppendEvent((fired ? "触发  " : "调节  ") + title + " → " + desc + (fired ? "" : "（" + (steps > 0 ? "+" : "") + steps + "）"));
    }

    public void OnActionError(string trigger, string text)
    {
        _lastLabel.Text = "最近：" + text;
        AppendEvent("⚠ " + text);
    }

    public void OnConfigError(string text)
    {
        _lastLabel.Text = text;
        AppendEvent("⚠ " + text);
    }

    private void AppendEvent(string text)
    {
        if (_eventsList == null || _eventsList.IsDisposed) return;
        try
        {
            _eventsList.Items.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "  " + text);
            while (_eventsList.Items.Count > 60) _eventsList.Items.RemoveAt(_eventsList.Items.Count - 1);
        }
        catch { }
    }

    internal void CommitFromRow()
    {
        try
        {
            _app.ApplyConfigFromEditor(_cfg);
        }
        catch (Exception ex)
        {
            Log.Write("CommitFromRow error: " + ex);
            OnConfigError("保存失败：" + ex.Message);
        }
    }

    private void OnFormClosing(object sender, FormClosingEventArgs e)
    {
        if (_forceClose || _app.Exiting) return;
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            _app.OnSettingsHidden();
            _app.ShowToast("已隐藏到托盘");
        }
    }

    public void ForceClose()
    {
        _forceClose = true;
        try { Close(); } catch { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tick.Dispose();
            _fontNormal.Dispose();
            _fontSmall.Dispose();
            _fontTiny.Dispose();
            _fontBold.Dispose();
            _fontTitle.Dispose();
            _fontH2.Dispose();
            _fontSub.Dispose();
            _fontStatus.Dispose();
        }
        base.Dispose(disposing);
    }
}
