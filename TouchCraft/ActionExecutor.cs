using System.Diagnostics;
using System.Management;

namespace TouchCraft;

public sealed class ActionOutcome
{
    public string Text { get; set; } = "";
    public int? Percent { get; set; }
    public bool Error { get; set; }
}

/// <summary>
/// Carries out actions with ordinary Windows interfaces: media keys via SendInput, brightness through
/// WMI (root\WMI WmiMonitorBrightnessMethods), shortcuts through SendInput and programs via ShellExecute.
/// Runs on the worker thread, never on the input/UI thread.
/// </summary>
public static class ActionExecutor
{
    public static ActionOutcome Execute(Binding binding, int steps)
    {
        if (binding == null || binding.IsNone) return new ActionOutcome();
        try
        {
            switch (binding.Type)
            {
                case "adjust": return Adjust(binding, steps);
                case "preset": return Preset(binding.Name);
                case "keys": return Chord(binding.Keys, "按键 " + binding.Keys);
                case "run": return Run(binding);
                default: return new ActionOutcome { Text = "未知动作类型：" + binding.Type, Error = true };
            }
        }
        catch (Exception ex)
        {
            return new ActionOutcome { Text = "执行失败：" + ex.Message, Error = true };
        }
    }

    private static ActionOutcome Adjust(Binding b, int steps)
    {
        int direction = steps > 0 ? 1 : -1;
        if (b.Reverse) direction = -direction;
        int notches = Math.Max(1, Math.Abs(steps));

        switch (b.Target)
        {
            case "volume":
            {
                int per = Math.Max(1, (int)Math.Round(b.Amount));
                int total = Math.Min(200, per * notches);
                Hotkeys.SendVirtualKey(direction > 0 ? Hotkeys.VK_VOLUME_UP : Hotkeys.VK_VOLUME_DOWN, total);
                return new ActionOutcome { Text = direction > 0 ? "音量 +" : "音量 −" };
            }
            case "brightness":
            {
                if (IntegrityLevel.IsLow())
                    return new ActionOutcome { Text = "当前以低权限运行，无法调亮度：请从桌面快捷方式启动 TouchCraft", Error = true };
                int delta = (int)Math.Round(b.Amount) * direction * notches;
                int? now = BrightnessController.Adjust(delta);
                if (now.HasValue) return new ActionOutcome { Text = "亮度 " + now.Value + "%", Percent = now.Value };
                return new ActionOutcome { Text = "亮度调节失败：WMI 拒绝访问或屏幕不支持", Error = true };
            }
            case "seek":
            {
                int per = Math.Max(1, (int)Math.Round(b.Amount));
                int total = Math.Min(60, per * notches);
                Hotkeys.SendVirtualKey(direction > 0 ? (ushort)0x27 : (ushort)0x25, total);
                return new ActionOutcome { Text = direction > 0 ? "进度 →" : "进度 ←" };
            }
            case "custom":
            {
                string chord = direction > 0 ? b.Up : b.Down;
                if (string.IsNullOrWhiteSpace(chord))
                    return new ActionOutcome { Text = "自定义按键对未填写（上滑/右滑 或 下滑/左滑）", Error = true };
                string error = null;
                bool ok = true;
                for (int i = 0; i < Math.Min(10, notches); i++) ok &= Hotkeys.SendChord(chord, out error);
                return new ActionOutcome { Text = ok ? "按键 " + chord : "快捷键失败：" + error, Error = !ok };
            }
            default:
                return new ActionOutcome { Text = "未知连续动作：" + b.Target, Error = true };
        }
    }

    private static ActionOutcome Preset(string name)
    {
        name = (name ?? "").Trim().ToLowerInvariant();
        switch (name)
        {
            case "play_pause": return Tap(Hotkeys.VK_MEDIA_PLAY_PAUSE, "播放 / 暂停");
            case "mute": return Tap(Hotkeys.VK_VOLUME_MUTE, "静音切换");
            case "volume_up": return Tap(Hotkeys.VK_VOLUME_UP, 2, "音量 +");
            case "volume_down": return Tap(Hotkeys.VK_VOLUME_DOWN, 2, "音量 −");
            case "prev_track": return Tap(Hotkeys.VK_MEDIA_PREV_TRACK, "上一曲");
            case "next_track": return Tap(Hotkeys.VK_MEDIA_NEXT_TRACK, "下一曲");
            case "prev_desktop": return Chord("win+ctrl+left", "上一个桌面");
            case "next_desktop": return Chord("win+ctrl+right", "下一个桌面");
            case "right_click":
                return Hotkeys.SendRightClick()
                    ? new ActionOutcome { Text = "鼠标右键" }
                    : new ActionOutcome { Text = "右键点击失败（SendInput 被拒绝）", Error = true };
            case "screenshot": return Chord("win+shift+s", "截屏");
            case "task_view": return Chord("win+tab", "任务视图");
            case "show_desktop": return Chord("win+d", "显示桌面");
            case "lock":
                Native.LockWorkStation();
                return new ActionOutcome { Text = "锁定屏幕" };
            case "touchpad_settings":
                Process.Start(new ProcessStartInfo("ms-settings:devices-touchpad") { UseShellExecute = true });
                return new ActionOutcome { Text = "已打开触摸板设置" };
            case "copy": return Chord("ctrl+c", "复制");
            case "paste": return Chord("ctrl+v", "粘贴");
            case "undo": return Chord("ctrl+z", "撤销");
            case "new_tab": return Chord("ctrl+t", "新建标签页");
            case "reopen_tab": return Chord("ctrl+shift+t", "恢复标签页");
            case "close_window": return Chord("alt+f4", "关闭窗口");
            case "next_tab": return Chord("ctrl+tab", "下一个标签页");
            case "prev_tab": return Chord("ctrl+shift+tab", "上一个标签页");
            case "browser_back": return Chord("alt+left", "后退");
            case "browser_forward": return Chord("alt+right", "前进");
            case "zoom_in": return Chord("ctrl+plus", "放大");
            case "zoom_out": return Chord("ctrl+minus", "缩小");
            case "file_explorer": return Chord("win+e", "打开文件资源管理器");
            case "settings": return Chord("win+i", "打开 Windows 设置");
            case "task_manager": return Chord("ctrl+shift+esc", "打开任务管理器");
            case "run_dialog": return Chord("win+r", "打开运行对话框");
            case "terminal": return Launch("wt.exe", "打开终端");
            case "calculator": return Launch("calc.exe", "打开计算器");
            case "notepad": return Launch("notepad.exe", "打开记事本");
            case "windows_search": return Chord("win+s", "Windows 搜索");
            case "quick_settings": return Chord("win+a", "快速设置");
            case "notifications": return Chord("win+n", "通知中心");
            case "clipboard": return Chord("win+v", "剪贴板历史");
            case "emoji": return Chord("win+period", "表情符号面板");
            case "alt_tab": return Chord("alt+tab", "切换窗口");
            case "minimize_all": return Chord("win+m", "最小化所有窗口");
            case "maximize_window": return Chord("win+up", "最大化当前窗口");
            case "minimize_window": return Chord("win+down", "最小化当前窗口");
            case "window_left": return Chord("win+left", "窗口贴左");
            case "window_right": return Chord("win+right", "窗口贴右");
            case "close_tab": return Chord("ctrl+w", "关闭标签页");
            case "new_window": return Chord("ctrl+n", "新建窗口");
            case "cut": return Chord("ctrl+x", "剪切");
            case "select_all": return Chord("ctrl+a", "全选");
            case "redo": return Chord("ctrl+y", "重做");
            case "save": return Chord("ctrl+s", "保存");
            case "find": return Chord("ctrl+f", "查找");
            case "print": return Chord("ctrl+p", "打印");
            case "refresh": return Chord("f5", "刷新");
            case "fullscreen": return Chord("f11", "全屏");
            case "snap_layouts": return Chord("win+z", "分屏布局");
            case "project": return Chord("win+p", "投影 / 投屏");
            case "game_bar": return Chord("win+g", "Xbox Game Bar");
            case "screen_record": return Chord("win+alt+r", "开始/停止录屏");
            case "voice_typing": return Chord("win+h", "语音输入");
            case "touch_keyboard": return Chord("win+ctrl+o", "屏幕键盘");
            case "magnifier": return Chord("win+plus", "放大镜");
            case "connect": return Chord("win+k", "连接");
            default:
                return new ActionOutcome { Text = "未知预设：" + name, Error = true };
        }
    }

    private static ActionOutcome Launch(string file, string text)
    {
        Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
        return new ActionOutcome { Text = text };
    }

    private static ActionOutcome Tap(ushort vk, string text) => Tap(vk, 1, text);

    private static ActionOutcome Tap(ushort vk, int presses, string text)
    {
        bool ok = Hotkeys.SendVirtualKey(vk, presses);
        return new ActionOutcome { Text = ok ? text : text + "（SendInput 被拒绝）", Error = !ok };
    }

    private static ActionOutcome Chord(string chord, string text)
    {
        bool ok = Hotkeys.SendChord(chord, out string err);
        return ok ? new ActionOutcome { Text = text } : new ActionOutcome { Text = "快捷键失败：" + err, Error = true };
    }

    private static ActionOutcome Run(Binding b)
    {
        string command = Environment.ExpandEnvironmentVariables((b.Command ?? "").Trim());
        string args = Environment.ExpandEnvironmentVariables((b.Args ?? "").Trim());
        if (args.Length == 0)
        {
            int bar = command.IndexOf('|');
            if (bar >= 0)
            {
                args = command.Substring(bar + 1).Trim();
                command = command.Substring(0, bar).Trim();
            }
        }
        if (command.Length == 0) return new ActionOutcome { Text = "运行命令为空", Error = true };

        Process.Start(new ProcessStartInfo { FileName = command, Arguments = args, UseShellExecute = true });
        string shown = command.Length > 28 ? command.Substring(0, 25) + "…" : command;
        return new ActionOutcome { Text = "已运行 " + shown };
    }
}

/// <summary>Laptop panel brightness through WMI; tracks the optimistic level so fast sliding stays smooth.</summary>
internal static class BrightnessController
{
    private static readonly object Gate = new object();
    private static int _known = -1;

    public static int? Adjust(int delta)
    {
        lock (Gate)
        {
            int current = _known >= 0 ? _known : (Read() ?? -1);
            if (current < 0) { Console.Error.WriteLine("[brightness] Read() returned null"); return null; }

            int target = Math.Max(0, Math.Min(100, current + delta));
            if (target == current)
            {
                _known = current;
                return target;
            }
            if (!Write(target))
            {
                Console.Error.WriteLine("[brightness] Write(" + target + ") failed; current=" + current);
                _known = -1;
                return null;
            }
            _known = target;
            return target;
        }
    }

    private static int? Read()
    {
        try
        {
            using (var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE"))
            {
                foreach (ManagementBaseObject item in searcher.Get())
                {
                    object v = item["CurrentBrightness"];
                    if (v != null) return Convert.ToInt32(v);
                }
            }
        }
        catch { }
        return null;
    }

    private static bool Write(int value)
    {
        bool any = false;
        try
        {
            using (var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"))
            {
                foreach (ManagementBaseObject item in searcher.Get())
                {
                    try
                    {
                        var mo = (ManagementObject)item;
                        var args = mo.GetMethodParameters("WmiSetBrightness");
                        args["Timeout"] = (uint)1;
                        args["Brightness"] = (byte)value;
                        mo.InvokeMethod("WmiSetBrightness", args, null);
                        any = true;
                    }
                    catch { }
                }
            }
        }
        catch { }
        // Some launch contexts deny classic WMI method invocation while CIM (what
        // Invoke-CimMethod uses) still works. A tiny persistent PowerShell bridge is the fallback.
        if (!any) any = CimBrightnessBridge.Set(value);
        return any;
    }
}

/// <summary>
/// Persistent hidden PowerShell helper that applies brightness through Invoke-CimMethod.
/// Started lazily on the first failed classic-WMI write, so normal systems never pay for it.
/// </summary>
internal static class CimBrightnessBridge
{
    private static readonly object Gate = new object();
    private static Process _proc;
    private static StreamWriter _stdin;
    private static StreamReader _stdout;

    private const string Script =
        "$ProgressPreference='SilentlyContinue'; " +
        "while($true){ $l=[Console]::In.ReadLine(); if($l -eq $null -or $l -eq 'QUIT'){ break }; " +
        "if($l.StartsWith('SET ')){ $v=[int]$l.Substring(4); try { " +
        "$m=Get-CimInstance -Namespace root/WMI -ClassName WmiMonitorBrightnessMethods -ErrorAction Stop | Select-Object -First 1; " +
        "Invoke-CimMethod -InputObject $m -MethodName WmiSetBrightness -Arguments @{ Timeout=[uint32]1; Brightness=[byte]$v } -ErrorAction Stop | Out-Null; " +
        "Write-Output ('OK ' + $v) } catch { Write-Output ('ERR ' + $_.Exception.Message) } }; [Console]::Out.Flush() }";

    public static bool Set(int value)
    {
        lock (Gate)
        {
            try
            {
                if (_proc == null || _proc.HasExited) Start();
                _stdin.WriteLine("SET " + value);
                _stdin.Flush();
                string line = _stdout.ReadLine();
                if (line == null) { Console.Error.WriteLine("[brightness-bridge] EOF from helper"); Kill(); return false; }
                bool ok = line.StartsWith("OK", StringComparison.Ordinal);
                if (!ok) { Console.Error.WriteLine("[brightness-bridge] " + line); Log.Write("brightness bridge: " + line); }
                return ok;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[brightness-bridge] exception: " + ex.Message);
                Log.Write("brightness bridge error: " + ex.Message);
                Kill();
                return false;
            }
        }
    }

    private static void Start()
    {
        Kill();
        string encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(Script));
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        var p = Process.Start(psi);
        _proc = p;
        _stdin = p.StandardInput;
        _stdout = p.StandardOutput;
    }

    private static void Kill()
    {
        try { if (_proc != null && !_proc.HasExited) _proc.Kill(); } catch { }
        try { _proc?.Dispose(); } catch { }
        _proc = null;
        _stdin = null;
        _stdout = null;
    }
}
