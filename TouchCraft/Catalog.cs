namespace TouchCraft;

public sealed class PresetInfo
{
    public string Id { get; }
    public string Label { get; }
    public string Group { get; }
    public PresetInfo(string id, string label, string group) { Id = id; Label = label; Group = group; }
}

/// <summary>User-facing labels and the preset catalogue shared by the UI and the executor.</summary>
public static class Catalog
{
    public static readonly PresetInfo[] Presets =
    {
        new PresetInfo("play_pause", "播放 / 暂停", "媒体"),
        new PresetInfo("mute", "静音", "媒体"),
        new PresetInfo("volume_up", "音量 +", "媒体"),
        new PresetInfo("volume_down", "音量 −", "媒体"),
        new PresetInfo("prev_track", "上一曲", "媒体"),
        new PresetInfo("next_track", "下一曲", "媒体"),
        new PresetInfo("prev_desktop", "上一个桌面（Win+Ctrl+←）", "桌面"),
        new PresetInfo("next_desktop", "下一个桌面（Win+Ctrl+→）", "桌面"),
        new PresetInfo("screenshot", "区域截图（Win+Shift+S）", "截图与系统"),
        new PresetInfo("task_view", "任务视图（Win+Tab）", "截图与系统"),
        new PresetInfo("show_desktop", "显示桌面（Win+D）", "截图与系统"),
        new PresetInfo("lock", "锁定屏幕（Win+L）", "截图与系统"),
        new PresetInfo("right_click", "鼠标右键点击", "截图与系统"),
        new PresetInfo("touchpad_settings", "打开 Windows 触摸板设置", "截图与系统"),
        new PresetInfo("copy", "复制（Ctrl+C）", "编辑"),
        new PresetInfo("paste", "粘贴（Ctrl+V）", "编辑"),
        new PresetInfo("undo", "撤销（Ctrl+Z）", "编辑"),
        new PresetInfo("new_tab", "新建标签页（Ctrl+T）", "标签页与窗口"),
        new PresetInfo("reopen_tab", "恢复关闭的标签页（Ctrl+Shift+T）", "标签页与窗口"),
        new PresetInfo("close_window", "关闭窗口（Alt+F4）", "标签页与窗口"),
        new PresetInfo("next_tab", "下一个标签页（Ctrl+Tab）", "标签页与窗口"),
        new PresetInfo("prev_tab", "上一个标签页（Ctrl+Shift+Tab）", "标签页与窗口"),
        new PresetInfo("browser_back", "后退（Alt+←）", "标签页与窗口"),
        new PresetInfo("browser_forward", "前进（Alt+→）", "标签页与窗口"),
        new PresetInfo("zoom_in", "放大（Ctrl++）", "标签页与窗口"),
        new PresetInfo("zoom_out", "缩小（Ctrl+-）", "标签页与窗口"),
        new PresetInfo("file_explorer", "文件资源管理器（Win+E）", "系统"),
        new PresetInfo("settings", "Windows 设置（Win+I）", "系统"),
        new PresetInfo("task_manager", "任务管理器（Ctrl+Shift+Esc）", "系统"),
        new PresetInfo("run_dialog", "运行对话框（Win+R）", "系统"),
        new PresetInfo("terminal", "打开终端（Windows Terminal）", "系统"),
        new PresetInfo("calculator", "打开计算器", "系统"),
        new PresetInfo("notepad", "打开记事本", "系统"),
        new PresetInfo("windows_search", "Windows 搜索（Win+S）", "系统"),
        new PresetInfo("quick_settings", "快速设置（Win+A）", "系统"),
        new PresetInfo("notifications", "通知中心（Win+N）", "系统"),
        new PresetInfo("clipboard", "剪贴板历史（Win+V）", "系统"),
        new PresetInfo("emoji", "表情符号（Win+.）", "系统"),
        new PresetInfo("alt_tab", "切换窗口（Alt+Tab）", "窗口"),
        new PresetInfo("minimize_all", "最小化所有窗口（Win+M）", "窗口"),
        new PresetInfo("maximize_window", "最大化当前窗口（Win+↑）", "窗口"),
        new PresetInfo("minimize_window", "最小化当前窗口（Win+↓）", "窗口"),
        new PresetInfo("window_left", "窗口贴左（Win+←）", "窗口"),
        new PresetInfo("window_right", "窗口贴右（Win+→）", "窗口"),
        new PresetInfo("close_tab", "关闭标签页（Ctrl+W）", "窗口"),
        new PresetInfo("new_window", "新建窗口（Ctrl+N）", "窗口"),
        new PresetInfo("cut", "剪切（Ctrl+X）", "编辑"),
        new PresetInfo("select_all", "全选（Ctrl+A）", "编辑"),
        new PresetInfo("redo", "重做（Ctrl+Y）", "编辑"),
        new PresetInfo("save", "保存（Ctrl+S）", "编辑"),
        new PresetInfo("find", "查找（Ctrl+F）", "编辑"),
        new PresetInfo("print", "打印（Ctrl+P）", "编辑"),
        new PresetInfo("refresh", "刷新（F5）", "编辑"),
        new PresetInfo("fullscreen", "全屏（F11）", "编辑"),
        new PresetInfo("snap_layouts", "分屏布局（Win+Z）", "高级"),
        new PresetInfo("project", "投影 / 投屏（Win+P）", "高级"),
        new PresetInfo("game_bar", "Xbox Game Bar（Win+G）", "高级"),
        new PresetInfo("screen_record", "开始/停止录屏（Win+Alt+R）", "高级"),
        new PresetInfo("voice_typing", "语音输入（Win+H）", "高级"),
        new PresetInfo("touch_keyboard", "屏幕键盘（Win+Ctrl+O）", "高级"),
        new PresetInfo("magnifier", "放大镜（Win++）", "高级"),
        new PresetInfo("connect", "连接（Win+K）", "高级"),
    };

    public static string PresetLabel(string id)
    {
        if (string.IsNullOrEmpty(id)) return "未选择动作";
        foreach (var p in Presets) if (p.Id == id) return p.Label;
        return id;
    }

    public static string Describe(Binding b)
    {
        if (b == null || b.IsNone) return "未设置";
        switch (b.Type)
        {
            case "adjust":
                switch (b.Target)
                {
                    case "volume": return "音量";
                    case "brightness": return "亮度";
                    case "seek": return "视频进度";
                    case "custom": return "自定义按键";
                    default: return b.Target;
                }
            case "preset":
                return PresetLabel(b.Name);
            case "keys":
                return string.IsNullOrEmpty(b.Keys) ? "按键（未填写）" : "按键 " + b.Keys;
            case "run":
                return string.IsNullOrEmpty(b.Command) ? "运行（未填写）" : "运行 " + b.Command;
            default:
                return b.Type;
        }
    }

    public static string DescribeAdjustUnit(Binding b)
    {
        if (b == null || b.Type != "adjust") return "";
        switch (b.Target)
        {
            case "volume": return "每档为媒体音量键按下次数的整数倍";
            case "brightness": return "每档亮度百分比";
            case "seek": return "每档方向键次数";
            default: return "";
        }
    }
}
