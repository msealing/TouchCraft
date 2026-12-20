using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace TouchCraft;

public sealed class ActionJob
{
    public Binding Binding;
    public int Steps;
    public string Trigger = "";
    public bool Fired;
}

/// <summary>Hidden window that receives WM_INPUT for the Raw Input (RIDEV_INPUTSINK) registration.</summary>
internal sealed class RawInputForm : Form
{
    public Action<IntPtr> RawInput;

    public RawInputForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-32000, -32000);
        Size = new Size(16, 16);
        Text = "TouchCraft Raw Input";
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x00FF) // WM_INPUT
        {
            try { RawInput?.Invoke(m.LParam); }
            catch (Exception ex) { Log.Write("WM_INPUT handler error: " + ex.Message); }
        }
        base.WndProc(ref m);
    }
}

/// <summary>
/// Owns the tray icon, the raw-input sink, the gesture engine and the action worker thread.
/// All touches of WinForms controls happen on the UI thread; actions run on a single worker.
/// </summary>
public sealed class TrayApp : ApplicationContext
{
    public const string AppVersion = "0.2.4";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "TouchCraft";

    private readonly string _configPath;
    private readonly bool _probeMode;
    private readonly int _probeSeconds;
    private readonly string _probeOut;
    private readonly EventWaitHandle _showEvent;
    private readonly EventWaitHandle _handoverEvent;

    private AppConfig _config;
    private GestureEngine _engine;
    private readonly TouchpadSource _source;
    private RawInputForm _rawForm;
    private NotifyIcon _tray;
    private ContextMenuStrip _menu;
    private ToolStripMenuItem _pauseItem;
    private ToolStripMenuItem _startupItem;
    private Icon _icon;
    private SettingsForm _settings;
    private ToastForm _toast;
    private RegisteredWaitHandle _showWait;
    private RegisteredWaitHandle _handoverWait;

    private readonly BlockingCollection<ActionJob> _jobs = new BlockingCollection<ActionJob>(new ConcurrentQueue<ActionJob>());
    private readonly Thread _worker;

    private bool _paused;
    private bool _exiting;
    private bool _cursorClipped;
    private int _frameCount;
    private int _loggedFrames;
    private bool _registerOk;
    private bool _deviceOk;
    private string _deviceMessage = "";
    private System.Windows.Forms.Timer _probeTimer;
    private readonly List<string> _probeLines = new List<string>();
    private SystemGestureTakeover _takeover;
    private string _appliedTakeoverKey = "";
    private bool _lowIntegrity;
    private string _lastToastText = "";
    private long _lastToastMs;

    public string ConfigPath => _configPath;
    public bool IsPaused => _paused;
    public bool Exiting => _exiting;
    public AppConfig Config => _config;
    public int DeviceCount => _source.DeviceCount;
    public bool DeviceOk => _deviceOk;
    public bool RegisterOk => _registerOk;
    public string DeviceMessage => _deviceMessage;
    public bool LowIntegrity => _lowIntegrity;
    public bool TakeoverActive => _takeover != null && _takeover.IsActive;
    public bool TakeoverEnabled => _config.TakeoverSystemGestures;

    public TrayApp(string configPath, EventWaitHandle showEvent, bool probeMode = false, int probeSeconds = 0, string probeOut = null, bool startHidden = false, int autoExitSeconds = 0, EventWaitHandle handoverEvent = null)
    {
        _configPath = configPath;
        _showEvent = showEvent;
        _handoverEvent = handoverEvent;
        _probeMode = probeMode;
        _probeSeconds = Math.Max(1, probeSeconds);
        _probeOut = probeOut;

        Log.Init();
        Log.Write("==== TouchCraft " + AppVersion + " starting (" + (_probeMode ? "probe" : "tray") + ") ====");
        _lowIntegrity = IntegrityLevel.IsLow();
        Log.Write("integrity: " + IntegrityLevel.Describe() + (_lowIntegrity ? " -> low-integrity launch: brightness/takeover limited; relaunch from the desktop shortcut" : ""));
        _config = ConfigStore.LoadOrCreate(_configPath);
        _engine = new GestureEngine(_config);
        _source = new TouchpadSource();
        _source.DeviceLog += line => Log.Write("[device] " + line);

        if (!_probeMode) BuildTray();

        _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "TouchCraft action worker" };
        _worker.Start();

        _rawForm = new RawInputForm();
        _rawForm.RawInput = OnRawInput;
        _rawForm.Show();

        _deviceOk = _source.Initialize(out _deviceMessage);
        Log.Write("touchpad: " + _deviceMessage);
        if (_deviceOk) Log.Write("devices:\n" + _source.DescribeDevices());
        _registerOk = _source.Register(_rawForm.Handle);
        Log.Write("RegisterRawInputDevices(usage 0x0D/0x05, INPUTSINK)=" + _registerOk + " hwnd=0x" + _rawForm.Handle.ToInt64().ToString("X"));
        if (!_registerOk) Log.Write("RegisterRawInputDevices failed, win32=" + Marshal.GetLastWin32Error());
        Log.Write("config path: " + _configPath + " :: " + Summary(_config));

        if (_showEvent != null)
        {
            _showWait = ThreadPool.RegisterWaitForSingleObject(_showEvent, (state, timedOut) =>
            {
                if (_exiting) return;
                try { if (_rawForm != null && _rawForm.IsHandleCreated) _rawForm.BeginInvoke(new Action(ShowSettings)); }
                catch { }
            }, null, -1, false);
        }
        if (_handoverEvent != null)
        {
            _handoverWait = ThreadPool.RegisterWaitForSingleObject(_handoverEvent, (state, timedOut) =>
            {
                if (_exiting) return;
                try
                {
                    if (_rawForm != null && _rawForm.IsHandleCreated)
                        _rawForm.BeginInvoke(new Action(() =>
                        {
                            if (_exiting) return;
                            Log.Write("[instance] handover requested by a newer instance; exiting");
                            ExitApp();
                        }));
                }
                catch { }
            }, null, -1, false);
        }

        if (_probeMode)
        {
            _probeTimer = new System.Windows.Forms.Timer { Interval = _probeSeconds * 1000 };
            _probeTimer.Tick += (s, e) => FinishProbe();
            _probeTimer.Start();
            Log.Write("probe: listening for " + _probeSeconds + "s, report -> " + ProbeReportPath);
        }
        else
        {
            _takeover = new SystemGestureTakeover(Path.Combine(Path.GetDirectoryName(_configPath) ?? ".", "takeover-backup.json"));
            try { _takeover.RecoverIfNeeded(); } catch (Exception ex) { Log.Write("[takeover] recover error: " + ex.Message); }
            SyncTakeover(true);
            AppDomain.CurrentDomain.ProcessExit += (s, e) => { try { _takeover?.Restore(); } catch { } };
        }

        if (!_probeMode && !startHidden) ShowSettings();

        if (autoExitSeconds > 0)
        {
            var autoTimer = new System.Windows.Forms.Timer { Interval = autoExitSeconds * 1000 };
            autoTimer.Tick += (s, e) =>
            {
                autoTimer.Stop();
                Log.Write("[test] auto-exit after " + autoExitSeconds + "s");
                ExitApp();
            };
            autoTimer.Start();
        }
    }

    private string ProbeReportPath => string.IsNullOrEmpty(_probeOut)
        ? Path.Combine(Path.GetTempPath(), "touchcraft-probe.txt")
        : _probeOut;

    // ---------------------------------------------------------------- tray

    private void BuildTray()
    {
        _icon = AppIcon.Create(32);
        _menu = new ContextMenuStrip();
        var open = new ToolStripMenuItem("打开设置…") { Font = new Font(_menu.Font, FontStyle.Bold) };
        open.Click += (s, e) => ShowSettings();
        _menu.Items.Add(open);
        _menu.Items.Add(new ToolStripSeparator());

        _pauseItem = new ToolStripMenuItem("暂停手势");
        _pauseItem.Click += (s, e) => SetPaused(!_paused);
        _menu.Items.Add(_pauseItem);

        _startupItem = new ToolStripMenuItem("开机自启") { Checked = IsStartupEnabled() };
        _startupItem.Click += (s, e) =>
        {
            bool target = !IsStartupEnabled();
            SetStartup(target);
            _startupItem.Checked = IsStartupEnabled();
        };
        _menu.Items.Add(_startupItem);
        _menu.Items.Add(new ToolStripSeparator());

        var cfgItem = new ToolStripMenuItem("打开配置文件…");
        cfgItem.Click += (s, e) => OpenConfigFolder();
        _menu.Items.Add(cfgItem);

        var tpItem = new ToolStripMenuItem("打开 Windows 触摸板设置");
        tpItem.Click += (s, e) => OpenTouchpadSettings();
        _menu.Items.Add(tpItem);
        _menu.Items.Add(new ToolStripSeparator());

        var exit = new ToolStripMenuItem("退出 TouchCraft");
        exit.Click += (s, e) => ExitApp();
        _menu.Items.Add(exit);

        _tray = new NotifyIcon
        {
            Icon = _icon,
            Text = "TouchCraft · 触控板手势",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _tray.MouseClick += (s, e) =>
        {
            if (e.Button == MouseButtons.Left) ShowSettings();
        };
    }

    public void ShowSettings()
    {
        if (_exiting) return;
        if (_settings == null || _settings.IsDisposed)
        {
            _settings = new SettingsForm(this);
        }
        _settings.LoadConfigIntoUi(_config);
        if (!_settings.Visible) _settings.Show();
        if (_settings.WindowState == FormWindowState.Minimized) _settings.WindowState = FormWindowState.Normal;
        _settings.Activate();
        _settings.BringToFront();
        _settings.UpdateRuntimeStatus();
    }

    public void OnSettingsHidden()
    {
        // Keep the form and its event list alive while hidden in the tray.
    }

    // ---------------------------------------------------------------- raw input

    private void OnRawInput(IntPtr lParam)
    {
        _source.ReadReports(lParam, OnFrame);
    }

    private void OnFrame(List<Contact> contacts, int reportCc, int maxX, int maxY)
    {
        _frameCount++;
        if (_loggedFrames < 5)
        {
            _loggedFrames++;
            var sb = new StringBuilder();
            foreach (var c in contacts) sb.Append(" (id=").Append(c.Id).Append(" x=").Append(c.X.ToString("0")).Append(" y=").Append(c.Y.ToString("0")).Append(')');
            Log.Write("frame#" + _frameCount + " n=" + contacts.Count + " reportCount=" + reportCc + " max=" + maxX + "x" + maxY + sb);
        }

        var mm = new List<GestureContact>(contacts.Count);
        var pts = new List<PointF>(contacts.Count);
        foreach (var c in contacts)
        {
            double nx = Math.Clamp(c.X / Math.Max(1.0, maxX), 0, 1);
            double ny = Math.Clamp(c.Y / Math.Max(1.0, maxY), 0, 1);
            double x = nx * _config.PadWidthMm;
            double y = ny * _config.PadHeightMm;
            mm.Add(new GestureContact { Id = c.Id, X = x, Y = y });
            pts.Add(new PointF((float)x, (float)y));
        }

        if (_probeMode)
        {
            var sb = new StringBuilder();
            sb.Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append(" n=").Append(contacts.Count);
            foreach (var c in contacts) sb.Append(" [").Append(c.Id).Append(':').Append(c.X).Append(',').Append(c.Y).Append(']');
            lock (_probeLines) { if (_probeLines.Count < 20000) _probeLines.Add(sb.ToString()); }
            return;
        }

        if (!_paused)
        {
            var events = _engine.OnFrame(new EngineFrame
            {
                Contacts = mm,
                WidthMm = _config.PadWidthMm,
                HeightMm = _config.PadHeightMm,
                TimeMs = Environment.TickCount64,
            });
            foreach (var ev in events) HandleEvent(ev);
        }

        if (_settings != null && !_settings.IsDisposed) _settings.UpdateContacts(pts);
    }

    private void HandleEvent(GestureEvent ev)
    {
        if (ev.Kind == GestureEventKind.Freeze)
        {
            SetFreeze(ev.Frozen);
            return;
        }

        Binding b;
        if (!_config.Bindings.TryGetValue(ev.Trigger, out b) || b == null || b.IsNone) return;
        string desc = Catalog.Describe(b);
        if (ev.Kind == GestureEventKind.Fired)
        {
            Log.Write("FIRED " + ev.Trigger + " -> " + desc);
        }
        else
        {
            Log.Write("ADJUST " + ev.Trigger + " x" + ev.Steps + " -> " + desc);
        }

        _jobs.Add(new ActionJob
        {
            Binding = b.Clone(),
            Steps = ev.Steps,
            Trigger = ev.Trigger,
            Fired = ev.Kind == GestureEventKind.Fired,
        });

        if (_settings != null && !_settings.IsDisposed)
            _settings.OnGestureActivity(ev.Trigger, desc, ev.Kind == GestureEventKind.Fired, ev.Steps);
    }

    private void SetFreeze(bool on)
    {
        if (on)
        {
            Native.POINT p;
            if (!_cursorClipped && Native.GetCursorPos(out p))
            {
                var r = new Native.RECT { Left = p.X, Top = p.Y, Right = p.X + 1, Bottom = p.Y + 1 };
                if (Native.ClipCursor(ref r)) _cursorClipped = true;
            }
        }
        else if (_cursorClipped)
        {
            Native.ClipCursor(IntPtr.Zero);
            _cursorClipped = false;
        }
    }

    private void ReleaseFreeze()
    {
        if (!_cursorClipped) return;
        Native.ClipCursor(IntPtr.Zero);
        _cursorClipped = false;
    }

    // ---------------------------------------------------------------- action worker

    private void WorkerLoop()
    {
        try
        {
            foreach (var job in _jobs.GetConsumingEnumerable())
            {
                ActionOutcome outcome = ActionExecutor.Execute(job.Binding, job.Steps);
                if (outcome == null) continue;
                if (!string.IsNullOrEmpty(outcome.Text))
                {
                    if (outcome.Error) Log.Write("ACTION-ERR " + job.Trigger + ": " + outcome.Text);
                    else if (job.Fired) Log.Write("ACTION " + job.Trigger + ": " + outcome.Text);
                    else if (outcome.Percent.HasValue) Log.Write("ACTION " + job.Trigger + ": " + outcome.Text);
                }

                if (_rawForm != null && _rawForm.IsHandleCreated && !_exiting)
                {
                    try
                    {
                        _rawForm.BeginInvoke(new Action(() =>
                        {
                            try { OnActionCompleted(job, outcome); }
                            catch (Exception ex) { Log.Write("OnActionCompleted error: " + ex.Message); }
                        }));
                    }
                    catch { }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Write("worker stopped: " + ex);
        }
    }

    private void OnActionCompleted(ActionJob job, ActionOutcome outcome)
    {
        if (_exiting) return;
        if (outcome.Error)
        {
            ShowToast("无法执行：" + outcome.Text);
            _settings?.OnActionError(job.Trigger, outcome.Text);
            return;
        }
        if (outcome.Percent.HasValue)
        {
            // Brightness has no Windows OSD driven by WMI; show our own continuous pill.
            ShowToast("亮度 " + outcome.Percent.Value + "%", outcome.Percent);
        }
        else if (job.Fired)
        {
            ShowToast(outcome.Text);
        }
    }

    public void ShowToast(string title, int? percent = null)
    {
        if (_exiting) return;
        try
        {
            long now = Environment.TickCount64;
            if (!percent.HasValue && title == _lastToastText && now - _lastToastMs < 1500) return;
            _lastToastText = title;
            _lastToastMs = now;
            if (_toast == null || _toast.IsDisposed) _toast = new ToastForm();
            _toast.ShowToast(title, percent);
        }
        catch (Exception ex) { Log.Write("toast error: " + ex.Message); }
    }

    // ---------------------------------------------------------------- config / state

    private void SaveConfig()
    {
        try { ConfigStore.Save(_configPath, _config); }
        catch (Exception ex)
        {
            Log.Write("config save failed: " + ex.Message);
            _settings?.OnConfigError("保存配置失败：" + ex.Message);
        }
    }

    public void ApplyConfigFromEditor(AppConfig cfg)
    {
        cfg.Normalize();
        _config = cfg;
        _engine = new GestureEngine(cfg);
        ReleaseFreeze();
        SaveConfig();
        SyncTakeover();
        _settings?.RefreshPreview(cfg);
        Log.Write("config saved (editor): " + Summary(cfg));
    }

    private void ApplyConfigReloaded(AppConfig cfg)
    {
        cfg.Normalize();
        _config = cfg;
        _engine = new GestureEngine(cfg);
        ReleaseFreeze();
        SaveConfig();
        SyncTakeover();
        if (_settings != null && !_settings.IsDisposed) _settings.LoadConfigIntoUi(cfg);
        Log.Write("config replaced: " + Summary(cfg));
    }

    public void ReloadConfigFromDisk()
    {
        var loaded = ConfigStore.Load(_configPath);
        if (loaded == null)
        {
            Log.Write("reload failed: invalid JSON");
            _settings?.OnConfigError("配置文件解析失败，保留当前设置");
            return;
        }
        ApplyConfigReloaded(loaded);
    }

    public void ResetConfigToDefault()
    {
        ApplyConfigReloaded(AppConfig.CreateDefault());
    }

    // ---------------------------------------------------------------- system gesture takeover

    private static bool IsBound(AppConfig c, string id)
    {
        Binding b;
        return c.Bindings.TryGetValue(id, out b) && b != null && !b.IsNone;
    }

    private static TakeoverPlan BuildTakeoverPlan(AppConfig c)
    {
        var p = new TakeoverPlan();
        if (!c.TakeoverSystemGestures) return p;
        // Three-finger pinch is always part of the gesture set, so Windows' three/four-finger
        // gestures are paused while TouchCraft runs.
        p.DisableThreeFourFinger = true;
        bool pinchBound = IsBound(c, "pinch2_in") || IsBound(c, "pinch2_out") || IsBound(c, "pinch3_in") || IsBound(c, "pinch3_out");
        // Two-finger pinch (pinch2) works while native two-finger pan/scroll stays enabled: the
        // pinch detector requires the centroid to stay nearly still, so scrolling is not needed
        // during a pinch and native scrolling remains available the rest of the time. Only an
        // explicit two-finger swipe binding (swipe2_*) conflicts with native panning.
        bool twoFingerMotionBound = IsBound(c, "swipe2_up") || IsBound(c, "swipe2_down") || IsBound(c, "swipe2_left")
                                    || IsBound(c, "swipe2_right");
        p.DisableZoom = pinchBound;
        p.DisablePan = twoFingerMotionBound;
        p.DisableTwoFingerTap = IsBound(c, "tap2");
        return p;
    }

    private void SyncTakeover(bool force = false)
    {
        if (_takeover == null) return;
        if (_lowIntegrity)
        {
            Log.Write("[takeover] skipped: low integrity process");
            _settings?.UpdateTakeoverStatus();
            return;
        }
        TakeoverPlan plan = BuildTakeoverPlan(_config);
        string key = plan.Any ? plan.Key : "";
        if (!force && key == _appliedTakeoverKey && _takeover.IsActive == plan.Any)
        {
            _settings?.UpdateTakeoverStatus();
            return;
        }
        try
        {
            if (_takeover.IsActive) _takeover.Restore();
            if (plan.Any) _takeover.Apply(plan);
        }
        catch (Exception ex)
        {
            Log.Write("[takeover] sync error: " + ex.Message);
        }
        _appliedTakeoverKey = plan.Any ? key : "";
        Log.Write("[takeover] sync plan=" + (plan.Any ? key : "none") + " active=" + _takeover.IsActive
                  + " error=" + (_takeover.LastError ?? ""));
        _settings?.UpdateTakeoverStatus();
    }

    public void SetTakeoverEnabled(bool on)
    {
        if (_config.TakeoverSystemGestures == on) return;
        _config.TakeoverSystemGestures = on;
        ApplyConfigFromEditor(_config);
    }

    /// <summary>Low-integrity instance: ask Windows for UAC elevation and hand over to the elevated copy.</summary>
    public void RestartElevated()
    {
        if (!_lowIntegrity)
        {
            OpenTouchpadSettings();
            return;
        }
        Log.Write("[elevate] user requested administrator restart");
        if (Elevation.TryRelaunchElevated(null, null, out string err))
        {
            Log.Write("[elevate] elevated instance launched; low instance exits");
            ExitApp();
        }
        else
        {
            Log.Write("[elevate] " + err);
            ShowToast("未获得管理员授权：" + err);
        }
    }

    public string TakeoverStatusText
    {
        get
        {
            if (_lowIntegrity) return "低权限运行：无法接管系统手势；请点右侧「以管理员重启」";
            if (_takeover == null) return "";
            if (_takeover.IsActive)
            {
                var plan = BuildTakeoverPlan(_config);
                var parts = new List<string>();
                if (plan.DisableThreeFourFinger) parts.Add("三/四指手势");
                if (plan.DisableZoom) parts.Add("双指缩放");
                if (plan.DisablePan) parts.Add("双指滚动");
                if (plan.DisableTwoFingerTap) parts.Add("双指轻点");
                string s = "已接管：" + string.Join("、", parts) + "（退出后自动恢复）";
                if (!string.IsNullOrEmpty(_takeover.LastError)) s += " · " + _takeover.LastError;
                return s;
            }
            if (!_config.TakeoverSystemGestures) return "未接管系统手势（可能与 Windows 内置手势同时触发）";
            if (!string.IsNullOrEmpty(_takeover.LastError)) return "接管失败：" + _takeover.LastError;
            return "系统手势接管未生效";
        }
    }

    public void SetPaused(bool paused)
    {
        if (_paused == paused) return;
        _paused = paused;
        if (_pauseItem != null) _pauseItem.Text = paused ? "恢复手势" : "暂停手势";
        ReleaseFreeze();
        _engine = new GestureEngine(_config);
        Log.Write(paused ? "PAUSED" : "RESUMED");
        _settings?.OnPausedChanged(paused);
    }

    public bool IsStartupEnabled()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKeyPath, false);
            return k != null && k.GetValue(RunValueName) != null;
        }
        catch { return false; }
    }

    public void SetStartup(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (on) k.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\"" + (_config.StartMinimized ? " --tray" : ""));
            else k.DeleteValue(RunValueName, false);
            Log.Write("startup=" + on);
            _settings?.UpdateGeneralOptions();
        }
        catch (Exception ex) { Log.Write("startup change failed: " + ex.Message); }
    }

    public void SetStartMinimized(bool on)
    {
        if (_config.StartMinimized == on) return;
        _config.StartMinimized = on;
        SaveConfig();
        if (IsStartupEnabled()) SetStartup(true);
        Log.Write("start_minimized=" + on);
        _settings?.UpdateGeneralOptions();
    }

    public void OpenConfigFolder()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_configPath));
            if (File.Exists(_configPath))
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + _configPath + "\"") { UseShellExecute = true });
            else
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Path.GetDirectoryName(_configPath) + "\"") { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Write("open config folder failed: " + ex.Message); }
    }

    public void OpenConfigFile()
    {
        try
        {
            if (!File.Exists(_configPath)) SaveConfig();
            Process.Start(new ProcessStartInfo(_configPath) { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Write("open config failed: " + ex.Message); }
    }

    public void OpenTouchpadSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:devices-touchpad") { UseShellExecute = true }); }
        catch (Exception ex) { Log.Write("open touchpad settings failed: " + ex.Message); }
    }

    private static string Summary(AppConfig c)
    {
        var sb = new StringBuilder();
        foreach (var info in TriggerCatalog.All)
        {
            Binding b;
            if (c.Bindings.TryGetValue(info.Id, out b) && b != null && !b.IsNone)
            {
                sb.Append(info.Id).Append('=').Append(Catalog.Describe(b));
                if (b.Type == "adjust") sb.Append("(step ").Append(b.StepMm.ToString("0.##")).Append("mm, amount ").Append(b.Amount.ToString("0.##")).Append(')');
                sb.Append("; ");
            }
        }
        return sb.ToString();
    }

    // ---------------------------------------------------------------- probe mode

    private void FinishProbe()
    {
        if (_probeTimer != null) { _probeTimer.Stop(); _probeTimer.Dispose(); _probeTimer = null; }
        lock (_probeLines)
        {
            var sb = new StringBuilder();
            sb.AppendLine("TouchCraft probe report");
            sb.AppendLine("time: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("deviceOk: " + _deviceOk);
            sb.AppendLine("deviceMessage: " + _deviceMessage);
            sb.AppendLine("registerOk: " + _registerOk);
            if (_deviceOk) sb.AppendLine("devices:\n" + _source.DescribeDevices());
            sb.AppendLine("frames: " + _frameCount);
            sb.AppendLine("---- frame log ----");
            foreach (var line in _probeLines) sb.AppendLine(line);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ProbeReportPath));
                File.WriteAllText(ProbeReportPath, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex) { Log.Write("probe write failed: " + ex.Message); }
        }
        Log.Write("probe done: frames=" + _frameCount + " deviceOk=" + _deviceOk + " registerOk=" + _registerOk);
        ExitApp();
    }

    // ---------------------------------------------------------------- exit

    public void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        try { _takeover?.Restore(); } catch (Exception ex) { Log.Write("[takeover] exit restore failed: " + ex.Message); }
        try { Native.ClipCursor(IntPtr.Zero); } catch { }
        try { _showWait?.Unregister(null); } catch { }
        try { _handoverWait?.Unregister(null); } catch { }
        try { _jobs.CompleteAdding(); } catch { }
        try { if (_tray != null) { _tray.Visible = false; _tray.Dispose(); } } catch { }
        try { if (_settings != null && !_settings.IsDisposed) _settings.ForceClose(); } catch { }
        try { if (_toast != null && !_toast.IsDisposed) _toast.Close(); } catch { }
        try { if (_rawForm != null) { _rawForm.Close(); _rawForm.Dispose(); } } catch { }
        Log.Write("exit");
        ExitThread();
    }
}
