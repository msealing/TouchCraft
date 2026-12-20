using System.Runtime.InteropServices;

namespace TouchCraft;

/// <summary>
/// Reads the mandatory integrity level of the current process. Launchers that broker a file open
/// from a low-integrity app can start TouchCraft at Low integrity; in that mode Windows refuses
/// writes to %APPDATA%, WMI brightness calls and HKCU PrecisionTouchPad changes. Volume, cursor and
/// SendInput shortcuts still work, so we degrade gracefully and tell the user how to relaunch.
/// </summary>
public static class IntegrityLevel
{
    private const int TokenIntegrityLevel = 25;
    private const int SecurityMandatoryLowRid = 0x1000;
    private const int SecurityMandatoryMediumRid = 0x2000;

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr buffer, int length, out int returnLength);
    [DllImport("advapi32.dll")]
    private static extern IntPtr GetSidSubAuthority(IntPtr sid, uint index);
    [DllImport("advapi32.dll")]
    private static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);
    [DllImport("advapi32.dll")]
    private static extern bool IsTokenRestricted(IntPtr token);
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);

    public static int GetRid()
    {
        IntPtr token = IntPtr.Zero;
        IntPtr buffer = IntPtr.Zero;
        try
        {
            if (!OpenProcessToken(GetCurrentProcess(), 0x0008 /* TOKEN_QUERY */, out token)) return -1;
            int size = 256;
            buffer = Marshal.AllocHGlobal(size);
            int ret;
            if (!GetTokenInformation(token, TokenIntegrityLevel, buffer, size, out ret)) return -1;
            IntPtr sid = Marshal.ReadIntPtr(buffer);
            byte count = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
            if (count == 0) return -1;
            IntPtr sub = GetSidSubAuthority(sid, (uint)(count - 1));
            return Marshal.ReadInt32(sub);
        }
        catch { return -1; }
        finally
        {
            if (buffer != IntPtr.Zero) LocalFree(buffer);
            if (token != IntPtr.Zero) CloseHandle(token);
        }
    }

    public static bool IsLow()
    {
        int rid = GetRid();
        return rid >= 0 && rid < SecurityMandatoryMediumRid;
    }

    public static string Describe()
    {
        int rid = GetRid();
        if (rid < 0) return "unknown";
        if (rid < SecurityMandatoryLowRid) return "Untrusted (0x" + rid.ToString("X") + ")";
        if (rid < SecurityMandatoryMediumRid) return "Low (0x" + rid.ToString("X") + ")";
        if (rid < 0x3000) return "Medium (0x" + rid.ToString("X") + ")";
        if (rid < 0x4000) return "High (0x" + rid.ToString("X") + ")";
        return "System (0x" + rid.ToString("X") + ")";
    }
}
