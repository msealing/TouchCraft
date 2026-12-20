using System.Globalization;
using System.Runtime.InteropServices;

namespace TouchCraft;

/// <summary>
/// Keyboard chord parser and SendInput wrapper. Chord syntax: ctrl+shift+t, win+shift+s, alt+left,
/// plus, minus, volume_up, media_next, f5 … Unknown tokens are reported to the caller.
/// </summary>
public static class Hotkeys
{
    public const ushort VK_VOLUME_MUTE = 0xAD;
    public const ushort VK_VOLUME_DOWN = 0xAE;
    public const ushort VK_VOLUME_UP = 0xAF;
    public const ushort VK_MEDIA_NEXT_TRACK = 0xB0;
    public const ushort VK_MEDIA_PREV_TRACK = 0xB1;
    public const ushort VK_MEDIA_STOP = 0xB2;
    public const ushort VK_MEDIA_PLAY_PAUSE = 0xB3;

    private static readonly Dictionary<string, ushort> NameToVk = BuildNameMap();
    private static readonly HashSet<ushort> Modifiers = new HashSet<ushort> { 0x10, 0x11, 0x12, 0x5B, 0x5C };

    private static Dictionary<string, ushort> BuildNameMap()
    {
        var d = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase)
        {
            ["ctrl"] = 0x11, ["control"] = 0x11, ["shift"] = 0x10, ["alt"] = 0x12,
            ["win"] = 0x5B, ["windows"] = 0x5B, ["super"] = 0x5B, ["meta"] = 0x5B,
            ["enter"] = 0x0D, ["return"] = 0x0D, ["tab"] = 0x09, ["esc"] = 0x1B, ["escape"] = 0x1B,
            ["space"] = 0x20, ["backspace"] = 0x08, ["back"] = 0x08,
            ["delete"] = 0x2E, ["del"] = 0x2E, ["insert"] = 0x2D, ["ins"] = 0x2D,
            ["home"] = 0x24, ["end"] = 0x23, ["pageup"] = 0x21, ["pgup"] = 0x21,
            ["pagedown"] = 0x22, ["pgdn"] = 0x22,
            ["up"] = 0x26, ["down"] = 0x28, ["left"] = 0x25, ["right"] = 0x27,
            ["capslock"] = 0x14, ["printscreen"] = 0x2C, ["prtsc"] = 0x2C, ["pause"] = 0x13,
            ["apps"] = 0x5D, ["contextmenu"] = 0x5D, ["numlock"] = 0x90, ["scrolllock"] = 0x91,
            ["plus"] = 0xBB, ["minus"] = 0xBD, ["comma"] = 0xBC, ["period"] = 0xBE,
            ["semicolon"] = 0xBA, ["slash"] = 0xBF, ["backslash"] = 0xDC, ["backtick"] = 0xC0,
            ["grave"] = 0xC0, ["lbracket"] = 0xDB, ["rbracket"] = 0xDD, ["quote"] = 0xDE,
            ["playpause"] = VK_MEDIA_PLAY_PAUSE, ["play_pause"] = VK_MEDIA_PLAY_PAUSE,
            ["media_play_pause"] = VK_MEDIA_PLAY_PAUSE,
            ["nexttrack"] = VK_MEDIA_NEXT_TRACK, ["next_track"] = VK_MEDIA_NEXT_TRACK,
            ["media_next"] = VK_MEDIA_NEXT_TRACK,
            ["prevtrack"] = VK_MEDIA_PREV_TRACK, ["prev_track"] = VK_MEDIA_PREV_TRACK,
            ["media_prev"] = VK_MEDIA_PREV_TRACK,
            ["mediastop"] = VK_MEDIA_STOP, ["media_stop"] = VK_MEDIA_STOP,
            ["mute"] = VK_VOLUME_MUTE, ["volume_mute"] = VK_VOLUME_MUTE, ["volumemute"] = VK_VOLUME_MUTE,
            ["volume_up"] = VK_VOLUME_UP, ["volumeup"] = VK_VOLUME_UP, ["volup"] = VK_VOLUME_UP,
            ["volume_down"] = VK_VOLUME_DOWN, ["volumedown"] = VK_VOLUME_DOWN, ["voldown"] = VK_VOLUME_DOWN,
            ["browser_back"] = 0xA6, ["browser_forward"] = 0xA7, ["browser_refresh"] = 0xA8,
            ["browser_home"] = 0xAC,
        };
        return d;
    }

    /// <summary>Resolve a chord to virtual-key codes. Modifiers are included in the returned list.</summary>
    public static bool TryParse(string chord, out List<ushort> keys, out string error)
    {
        keys = new List<ushort>();
        error = null;
        if (string.IsNullOrWhiteSpace(chord)) { error = "按键为空"; return false; }

        string s = chord.Trim();
        if (s.EndsWith("++", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 2) + "+plus";
        string[] tokens = s.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0) { error = "按键为空"; return false; }

        foreach (string raw in tokens)
        {
            string t = raw.Trim();
            ushort vk;
            if (NameToVk.TryGetValue(t, out vk)) { keys.Add(vk); continue; }
            if (t.Length == 1)
            {
                char c = char.ToUpperInvariant(t[0]);
                if (c >= 'A' && c <= 'Z') { keys.Add(c); continue; }
                if (c >= '0' && c <= '9') { keys.Add(c); continue; }
            }
            if (t.Length >= 2 && (t[0] == 'f' || t[0] == 'F')
                && int.TryParse(t.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out int fn)
                && fn >= 1 && fn <= 24)
            {
                keys.Add((ushort)(0x70 + fn - 1));
                continue;
            }
            error = "未知按键：" + t;
            return false;
        }
        return true;
    }

    public static bool IsModifier(ushort vk) => Modifiers.Contains(vk);

    public static bool IsExtended(ushort vk)
    {
        return (vk >= 0x21 && vk <= 0x28) || vk == 0x2D || vk == 0x2E || vk == 0x2C || vk == 0x90 || vk == 0x5D;
    }

    public static bool SendChord(string chord, out string error)
    {
        List<ushort> keys;
        if (!TryParse(chord, out keys, out error)) return false;

        // Modifiers first (stable), then the key, then release in reverse order.
        var ordered = keys.OrderBy(k => IsModifier(k) ? 0 : 1).ToList();
        var inputs = new List<Native.INPUT>(ordered.Count * 2);
        foreach (ushort vk in ordered) inputs.Add(MakeKey(vk, false));
        for (int i = ordered.Count - 1; i >= 0; i--) inputs.Add(MakeKey(ordered[i], true));
        return Send(inputs);
    }

    public static bool SendVirtualKey(ushort vk, int presses = 1)
    {
        if (presses < 1) return true;
        bool ok = true;
        for (int i = 0; i < presses; i++)
        {
            ok &= Send(new[] { MakeKey(vk, false), MakeKey(vk, true) });
        }
        return ok;
    }

    /// <summary>Right mouse click at the current cursor position (SendInput, no cursor movement).</summary>
    public static bool SendRightClick()
    {
        var inputs = new[]
        {
            MakeMouse(0x0008), // MOUSEEVENTF_RIGHTDOWN
            MakeMouse(0x0010), // MOUSEEVENTF_RIGHTUP
        };
        return Send(inputs);
    }

    private static Native.INPUT MakeMouse(uint flags)
    {
        return new Native.INPUT
        {
            type = 0, // INPUT_MOUSE
            u = new Native.INPUTUNION
            {
                mi = new Native.MOUSEINPUT { dx = 0, dy = 0, mouseData = 0, dwFlags = flags, time = 0, dwExtraInfo = IntPtr.Zero }
            }
        };
    }

    private static Native.INPUT MakeKey(ushort vk, bool up)
    {
        uint flags = 0;
        if (up) flags |= 0x0002; // KEYEVENTF_KEYUP
        if (IsExtended(vk)) flags |= 0x0001; // KEYEVENTF_EXTENDEDKEY
        return new Native.INPUT
        {
            type = 1, // INPUT_KEYBOARD
            u = new Native.INPUTUNION
            {
                ki = new Native.KEYBDINPUT
                {
                    wVk = vk,
                    wScan = (ushort)Native.MapVirtualKey(vk, 0),
                    dwFlags = flags,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero,
                }
            }
        };
    }

    private static bool Send(IList<Native.INPUT> inputs)
    {
        if (inputs.Count == 0) return true;
        var arr = inputs is Native.INPUT[] a ? a : new List<Native.INPUT>(inputs).ToArray();
        uint sent = Native.SendInput((uint)arr.Length, arr, Marshal.SizeOf(typeof(Native.INPUT)));
        return sent == arr.Length;
    }
}
