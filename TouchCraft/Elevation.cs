using System.Runtime.InteropServices;

namespace TouchCraft;

/// <summary>
/// UAC elevation helper. A Low-integrity launch (for example an EXE under a Low-labelled folder,
/// or a file opened through a sandboxed broker) cannot write HKCU touchpad settings, so when the
/// takeover switch is on we ask Windows to relaunch the app elevated. If the user cancels UAC the
/// caller simply continues in low-integrity mode and the settings window offers a retry link.
/// </summary>
internal static class Elevation
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHELLEXECUTEINFO
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpVerb;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpFile;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpParameters;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpClass;
        public IntPtr hkeyClass;
        public IntPtr hIconOrMonitor;
        public IntPtr hProcess;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ShellExecuteExW(ref SHELLEXECUTEINFO info);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int infoClass, out int value, int length, out int returnLength);
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    public static bool IsElevated()
    {
        IntPtr token = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), 0x0008 /* TOKEN_QUERY */, out token)) return false;
            int value, ret;
            if (!GetTokenInformation(token, 20 /* TokenElevation */, out value, 4, out ret)) return false;
            return value != 0;
        }
        catch { return false; }
        finally { if (token != IntPtr.Zero) CloseHandle(token); }
    }

    /// <summary>
    /// Start a copy of this EXE through the "runas" verb (UAC). Returns true once the elevated
    /// process has been created. <paramref name="configPathOrNull"/> adds --config; pass null to let
    /// the elevated instance use its normal default (%APPDATA%). --no-elevate prevents UAC loops.
    /// </summary>
    public static bool TryRelaunchElevated(string configPathOrNull, string[] originalArgs, out string error)
    {
        error = "";
        try
        {
            string exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) exe = Application.ExecutablePath;
            var parts = new List<string>();
            if (originalArgs != null)
            {
                foreach (string a in originalArgs)
                {
                    if (a == "--no-elevate") continue;
                    parts.Add(QuoteArg(a));
                }
            }
            if (!string.IsNullOrEmpty(configPathOrNull))
            {
                parts.Add("--config");
                parts.Add(QuoteArg(configPathOrNull));
            }
            parts.Add("--no-elevate");

            var info = new SHELLEXECUTEINFO
            {
                cbSize = Marshal.SizeOf(typeof(SHELLEXECUTEINFO)),
                fMask = 0x00000100, // SEE_MASK_NOASYNC
                hwnd = IntPtr.Zero,
                lpVerb = "runas",
                lpFile = exe,
                lpParameters = string.Join(" ", parts),
                lpDirectory = Environment.CurrentDirectory,
                nShow = 1,
            };
            bool ok = ShellExecuteExW(ref info);
            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                error = "UAC 被取消或提权失败 (Win32 " + err + ")";
                return false;
            }
            if (info.hProcess != IntPtr.Zero) CloseHandle(info.hProcess);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static string QuoteArg(string a)
    {
        if (string.IsNullOrEmpty(a)) return "\"\"";
        if (a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
        return "\"" + a.Replace("\"", "\\\"") + "\"";
    }
}
