using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TouchCraft;

/// <summary>One trigger -> action binding. Continuous triggers (edges) use Type="adjust".</summary>
public sealed class Binding
{
    /// <summary>none | adjust | preset | keys | run</summary>
    public string Type { get; set; } = "none";
    /// <summary>For adjust: volume | brightness | seek | custom.</summary>
    public string Target { get; set; } = "volume";
    /// <summary>Millimetres of finger travel per emitted notch.</summary>
    public double StepMm { get; set; } = 2.5;
    /// <summary>volume: media-key presses per notch; brightness: percent per notch; seek: arrow presses per notch; custom: chord repeats.</summary>
    public double Amount { get; set; } = 1;
    public bool Reverse { get; set; }
    /// <summary>For adjust/custom: chord sent when sliding "up/right".</summary>
    public string Up { get; set; } = "";
    /// <summary>For adjust/custom: chord sent when sliding "down/left".</summary>
    public string Down { get; set; } = "";
    /// <summary>For preset: preset id.</summary>
    public string Name { get; set; } = "";
    /// <summary>For keys: chord such as ctrl+shift+t.</summary>
    public string Keys { get; set; } = "";
    /// <summary>For run: executable, document or URL. If Args is empty a "program|args" form is accepted.</summary>
    public string Command { get; set; } = "";
    public string Args { get; set; } = "";

    [JsonIgnore] public bool IsNone => string.Equals(Type, "none", StringComparison.OrdinalIgnoreCase);

    public static Binding None() => new Binding { Type = "none" };

    public static Binding Adjust(string target, double stepMm = 2.5, double amount = 1)
        => new Binding { Type = "adjust", Target = target, StepMm = stepMm, Amount = amount };

    public static Binding Preset(string name) => new Binding { Type = "preset", Name = name };

    public static Binding Chord(string keys) => new Binding { Type = "keys", Keys = keys };

    public static Binding Run(string command) => new Binding { Type = "run", Command = command };

    public void Normalize()
    {
        Type = (Type ?? "none").Trim().ToLowerInvariant();
        if (Type != "none" && Type != "adjust" && Type != "preset" && Type != "keys" && Type != "run")
            Type = "none";

        if (Type == "adjust")
        {
            Target = (Target ?? "volume").Trim().ToLowerInvariant();
            if (Target != "volume" && Target != "brightness" && Target != "seek" && Target != "custom")
                Target = "volume";
            if (double.IsNaN(StepMm) || double.IsInfinity(StepMm) || StepMm < 0.5) StepMm = 2.5;
            if (StepMm > 30) StepMm = 30;
            if (double.IsNaN(Amount) || double.IsInfinity(Amount) || Amount <= 0) Amount = 1;
            if (Amount > 100) Amount = 100;
        }

        Name = (Name ?? "").Trim().ToLowerInvariant();
        Keys = (Keys ?? "").Trim();
        Up = (Up ?? "").Trim();
        Down = (Down ?? "").Trim();
        Command = (Command ?? "").Trim();
        Args = (Args ?? "").Trim();
    }

    public Binding Clone() => (Binding)MemberwiseClone();
}

public sealed class AppConfig
{
    public int Version { get; set; } = 1;
    public bool Enabled { get; set; } = true;
    /// <summary>Pin the cursor to its current position while an edge slide owns the touch (ClipCursor).</summary>
    public bool FreezeCursor { get; set; } = true;
    public double EdgeWidthMm { get; set; } = 6.0;
    public double CornerSizeMm { get; set; } = 12.0;
    public int CornerHoldMs { get; set; } = 450;
    public double DragThresholdMm { get; set; } = 3.0;
    /// <summary>Single-finger inward swipe: perpendicular travel needed to fire.</summary>
    public double InwardThresholdMm { get; set; } = 8.0;
    /// <summary>Single-finger diagonal inward swipe from a corner: diagonal travel needed to fire.</summary>
    public double DiagonalThresholdMm { get; set; } = 10.0;
    /// <summary>Two-finger swipe: centroid travel needed to fire.</summary>
    public double TwoSwipeDistanceMm { get; set; } = 12.0;
    public int TwoTapMs { get; set; } = 300;
    public int TwoHoldMs { get; set; } = 500;
    public double TwoTapSlopMm { get; set; } = 4.0;
    /// <summary>While running, disable the conflicting Windows touchpad gestures and restore them on exit.</summary>
    public bool TakeoverSystemGestures { get; set; } = true;
    /// <summary>When "start with Windows" is on, start hidden in the notification area.</summary>
    public bool StartMinimized { get; set; } = true;
    public double PadWidthMm { get; set; } = 120.0;
    public double PadHeightMm { get; set; } = 75.0;
    public double PinchInRatio { get; set; } = 0.78;
    public double PinchOutRatio { get; set; } = 1.24;
    public double PinchMinDeltaMm { get; set; } = 2.5;
    public double PinchMaxDriftMm { get; set; } = 4.5;
    public Dictionary<string, Binding> Bindings { get; set; } = new Dictionary<string, Binding>();

    public static AppConfig CreateDefault()
    {
        var c = new AppConfig();
        c.Bindings = CreateDefaultBindings();
        return c;
    }

    /// <summary>Fresh copies of the shipped default binding for every trigger.</summary>
    public static Dictionary<string, Binding> CreateDefaultBindings()
    {
        var edgeBottom = Binding.Adjust("custom", 2.5, 1);
        edgeBottom.Up = "win+right";   // slide right -> snap the window right
        edgeBottom.Down = "win+left";  // slide left  -> snap the window left
        return new Dictionary<string, Binding>(StringComparer.Ordinal)
        {
            ["edge_left"] = Binding.Adjust("volume", 2.5, 2),
            ["edge_right"] = Binding.Adjust("brightness", 2.5, 4),
            ["edge_top"] = Binding.Adjust("seek", 4.0, 1),
            ["edge_bottom"] = edgeBottom,
            ["corner_top_left"] = Binding.Preset("play_pause"),
            ["corner_top_right"] = Binding.Preset("mute"),
            ["corner_bottom_left"] = Binding.Preset("prev_track"),
            ["corner_bottom_right"] = Binding.None(),
            ["pinch3_in"] = Binding.Preset("screenshot"),
            ["pinch3_out"] = Binding.Preset("file_explorer"),
            // One-finger inward swipes: start in an edge strip (middle section) and slide inward.
            ["inward_left"] = Binding.Preset("prev_desktop"),
            ["inward_right"] = Binding.Preset("notifications"),
            ["inward_top"] = Binding.Preset("task_view"),
            ["inward_bottom"] = Binding.Preset("show_desktop"),
            // One-finger diagonal inward swipes: start inside a corner and slide toward the centre.
            ["inward_top_left"] = Binding.Preset("window_left"),
            ["inward_top_right"] = Binding.Preset("window_right"),
            ["inward_bottom_left"] = Binding.Preset("snap_layouts"),
            ["inward_bottom_right"] = Binding.Preset("task_manager"),
            // Two-finger gestures: tap2/hold2/pinch2 carry the familiar system functions (right
            // click, clipboard history, zoom) without taking away native two-finger scrolling.
            // The discrete two-finger swipe triggers stay unbound by default because binding any
            // swipe2_* turns off native two-finger pan while TouchCraft runs.
            ["tap2"] = Binding.Preset("right_click"),
            ["hold2"] = Binding.Preset("clipboard"),
            ["swipe2_up"] = Binding.None(),
            ["swipe2_down"] = Binding.None(),
            ["swipe2_left"] = Binding.None(),
            ["swipe2_right"] = Binding.None(),
            ["pinch2_in"] = Binding.Preset("zoom_out"),
            ["pinch2_out"] = Binding.Preset("zoom_in"),
        };
    }

    public void Normalize()
    {
        if (Version <= 0) Version = 1;
        EdgeWidthMm = Clamp(EdgeWidthMm, 2, 25, 6);
        CornerSizeMm = Clamp(CornerSizeMm, 4, 30, 12);
        CornerHoldMs = (int)Math.Round(Clamp(CornerHoldMs, 150, 2500, 450));
        DragThresholdMm = Clamp(DragThresholdMm, 1.5, 10, 3);
        InwardThresholdMm = Clamp(InwardThresholdMm, 3, 40, 8);
        DiagonalThresholdMm = Clamp(DiagonalThresholdMm, 4, 50, 10);
        TwoSwipeDistanceMm = Clamp(TwoSwipeDistanceMm, 5, 40, 12);
        TwoTapMs = (int)Math.Round(Clamp(TwoTapMs, 100, 700, 300));
        TwoHoldMs = (int)Math.Round(Clamp(TwoHoldMs, 250, 2500, 500));
        TwoTapSlopMm = Clamp(TwoTapSlopMm, 1, 12, 4);
        PadWidthMm = Clamp(PadWidthMm, 40, 300, 120);
        PadHeightMm = Clamp(PadHeightMm, 25, 220, 75);
        PinchInRatio = Clamp(PinchInRatio, 0.4, 0.95, 0.78);
        PinchOutRatio = Clamp(PinchOutRatio, 1.05, 2.5, 1.24);
        if (PinchOutRatio <= PinchInRatio + 0.05) PinchOutRatio = Math.Min(2.5, PinchInRatio + 0.1);
        PinchMinDeltaMm = Clamp(PinchMinDeltaMm, 1, 15, 2.5);
        PinchMaxDriftMm = Clamp(PinchMaxDriftMm, 1, 20, 4.5);

        if (Bindings == null) Bindings = new Dictionary<string, Binding>(StringComparer.Ordinal);
        var defaultBindings = CreateDefaultBindings();
        foreach (var info in TriggerCatalog.All)
            if (!Bindings.ContainsKey(info.Id) && defaultBindings.TryGetValue(info.Id, out var db)) Bindings[info.Id] = db;
        foreach (var key in Bindings.Keys.ToList())
        {
            if (Bindings[key] == null) { Bindings[key] = Binding.None(); continue; }
            Bindings[key].Normalize();
        }
    }

    private static double Clamp(double v, double min, double max, double fallback)
    {
        if (double.IsNaN(v) || double.IsInfinity(v)) return fallback;
        if (v < min) return min;
        if (v > max) return max;
        return v;
    }

    public AppConfig Clone()
    {
        Normalize();
        var json = JsonSerializer.Serialize(this, ConfigStore.JsonOptions);
        var copy = JsonSerializer.Deserialize<AppConfig>(json, ConfigStore.JsonOptions) ?? CreateDefault();
        copy.Normalize();
        return copy;
    }
}

public static class ConfigStore
{
    public static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TouchCraft", "config.json");

    public static AppConfig LoadOrCreate(string path)
    {
        if (File.Exists(path))
        {
            var cfg = Load(path);
            if (cfg != null) return cfg;
            try { File.Copy(path, path + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true); } catch { }
        }
        var def = AppConfig.CreateDefault();
        try { Save(path, def); } catch { }
        return def;
    }

    public static AppConfig Load(string path)
    {
        try
        {
            string json = File.ReadAllText(path);
            var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
            if (cfg == null) return null;
            cfg.Normalize();
            return cfg;
        }
        catch
        {
            return null;
        }
    }

    public static void Save(string path, AppConfig config)
    {
        config.Normalize();
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(config, JsonOptions));
        File.Move(tmp, path, true);
    }
}

public sealed class TriggerInfo
{
    public string Id { get; }
    public string Group { get; }
    public string Label { get; }
    public string Hint { get; }
    public bool Continuous { get; }
    public int Fingers { get; }

    public TriggerInfo(string id, string group, string label, string hint, bool continuous, int fingers)
    {
        Id = id; Group = group; Label = label; Hint = hint; Continuous = continuous; Fingers = fingers;
    }
}

public static class TriggerCatalog
{
    public static readonly TriggerInfo[] All =
    {
        new TriggerInfo("edge_left", "左缘", "左边缘 · 上下滑", "上滑增加 / 下滑减少", true, 1),
        new TriggerInfo("edge_right", "右缘", "右边缘 · 上下滑", "上滑增加 / 下滑减少", true, 1),
        new TriggerInfo("edge_top", "上缘", "上边缘 · 左右滑", "右滑向前 / 左滑向后", true, 1),
        new TriggerInfo("edge_bottom", "下缘", "下边缘 · 左右滑", "右滑向前 / 左滑向后", true, 1),
        new TriggerInfo("corner_top_left", "四角 · 长按", "左上角 · 长按", "单指按住不动", false, 1),
        new TriggerInfo("corner_top_right", "四角 · 长按", "右上角 · 长按", "单指按住不动", false, 1),
        new TriggerInfo("corner_bottom_left", "四角 · 长按", "左下角 · 长按", "单指按住不动", false, 1),
        new TriggerInfo("corner_bottom_right", "四角 · 长按", "右下角 · 长按", "单指按住不动（默认留空防误触）", false, 1),
        new TriggerInfo("pinch3_in", "三指", "三指捏合 · 向内", "三指收拢；建议关闭系统缩放以免叠加", false, 3),
        new TriggerInfo("pinch3_out", "三指", "三指捏合 · 向外", "三指张开；建议关闭系统缩放以免叠加", false, 3),
        new TriggerInfo("inward_left", "向内滑 · 四向", "向内滑 · 左缘 → 右", "从左边缘中段向右滑入", false, 1),
        new TriggerInfo("inward_right", "向内滑 · 四向", "向内滑 · 右缘 → 左", "从右边缘中段向左滑入", false, 1),
        new TriggerInfo("inward_top", "向内滑 · 四向", "向内滑 · 上缘 → 下", "从上边缘中段向下滑入", false, 1),
        new TriggerInfo("inward_bottom", "向内滑 · 四向", "向内滑 · 下缘 → 上", "从下边缘中段向上滑入", false, 1),
        new TriggerInfo("inward_top_left", "向内滑 · 对角", "对角内滑 · 左上角", "从左上角向右下方滑入", false, 1),
        new TriggerInfo("inward_top_right", "向内滑 · 对角", "对角内滑 · 右上角", "从右上角向左下方滑入", false, 1),
        new TriggerInfo("inward_bottom_left", "向内滑 · 对角", "对角内滑 · 左下角", "从左下角向右上方滑入", false, 1),
        new TriggerInfo("inward_bottom_right", "向内滑 · 对角", "对角内滑 · 右下角", "从右下角向左上方滑入（默认留空）", false, 1),
        new TriggerInfo("tap2", "双指", "双指轻点", "两指同时轻点一下", false, 2),
        new TriggerInfo("hold2", "双指", "双指长按", "两指按住不动", false, 2),
        new TriggerInfo("swipe2_up", "双指", "双指上滑", "两指整体向上滑", false, 2),
        new TriggerInfo("swipe2_down", "双指", "双指下滑", "两指整体向下滑", false, 2),
        new TriggerInfo("swipe2_left", "双指", "双指左滑", "两指整体向左滑", false, 2),
        new TriggerInfo("swipe2_right", "双指", "双指右滑", "两指整体向右滑", false, 2),
        new TriggerInfo("pinch2_in", "双指", "双指捏合 · 向内", "两指收拢", false, 2),
        new TriggerInfo("pinch2_out", "双指", "双指捏合 · 向外", "两指张开", false, 2),
    };

    public static TriggerInfo Find(string id)
    {
        foreach (var t in All) if (t.Id == id) return t;
        return null;
    }
}
