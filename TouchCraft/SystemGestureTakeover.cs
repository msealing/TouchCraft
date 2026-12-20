using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace TouchCraft;

/// <summary>Which Windows built-in touchpad gestures must be paused for the current bindings.</summary>
public sealed class TakeoverPlan
{
    public bool DisableThreeFourFinger { get; set; }
    public bool DisableZoom { get; set; }
    public bool DisablePan { get; set; }
    public bool DisableTwoFingerTap { get; set; }

    public bool Any => DisableThreeFourFinger || DisableZoom || DisablePan || DisableTwoFingerTap;

    public string Key =>
        (DisableThreeFourFinger ? "1" : "0") + (DisableZoom ? "1" : "0") + (DisablePan ? "1" : "0") + (DisableTwoFingerTap ? "1" : "0");
}

/// <summary>
/// Temporarily turns off the Windows Precision Touchpad gestures that would collide with TouchCraft,
/// then restores the exact previous state on exit.
///
///  - Two-finger zoom, two-finger pan/scroll and two-finger tap are changed through the documented
///    SystemParametersInfo(SPI_SETTOUCHPADPARAMETERS) API (Windows 11 24H2+). It applies immediately.
///  - Three/four-finger tap/slide have no public setter. Their HKCU values are written and Explorer
///    is asked to reload its settings cache through the undocumented IImmersiveSettingsCache COM
///    interface (as used by the Settings app). Setting ids inside that interface are not stable
///    across Windows builds, so notifications are broadcast over a range of ids; this only makes
///    Explorer re-read settings from the registry. If the COM call is unavailable the registry
///    changes still persist but take effect after Explorer restarts / next sign-in.
///  - A snapshot is written before any change. On exit (including ProcessExit) values are restored
///    only if they are still in the state TouchCraft put them in, so manual changes made while
///    running are respected. If the process was killed, the next launch recovers the snapshot first.
/// </summary>
public sealed class SystemGestureTakeover
{
    private const string RegPath = @"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad";
    private const uint SpiGetTouchpadParameters = 0x00AE;
    private const uint SpiSetTouchpadParameters = 0x00AF;
    private const uint ZoomBit = 1u << 8;
    private const uint PanBit = 1u << 7;
    private const uint TwoFingerTapBit = 1u << 4;

    private static readonly string[] FingerFlags =
    {
        "ThreeFingerTapEnabled", "ThreeFingerSlideEnabled", "FourFingerTapEnabled", "FourFingerSlideEnabled",
    };

    private static readonly string[] AllRegistryNames =
    {
        "ThreeFingerTapEnabled", "ThreeFingerSlideEnabled", "FourFingerTapEnabled", "FourFingerSlideEnabled",
        "ZoomEnabled", "PanEnabled", "TwoFingerTapEnabled",
    };

    private readonly string _backupPath;
    private readonly object _gate = new object();
    private TakeoverSnapshot _current;
    private bool _active;

    public SystemGestureTakeover(string backupPath)
    {
        _backupPath = backupPath;
    }

    public bool IsActive { get { lock (_gate) return _active; } }
    public string LastError { get; private set; } = "";
    public bool NotifyOk { get; private set; }
    public bool SpiSupported { get; private set; }

    // ---------------------------------------------------------------- snapshot model

    private sealed class RegValueSnapshot
    {
        public bool Exists { get; set; }
        public long Value { get; set; }
    }

    private sealed class TakeoverSnapshot
    {
        public int Version { get; set; } = 1;
        public string Created { get; set; } = "";
        public bool DisableThreeFourFinger { get; set; }
        public bool DisableZoom { get; set; }
        public bool DisablePan { get; set; }
        public bool DisableTwoFingerTap { get; set; }
        public bool ZoomOriginal { get; set; }
        public bool PanOriginal { get; set; }
        public bool TwoFingerTapOriginal { get; set; }
        public Dictionary<string, RegValueSnapshot> Registry { get; set; } = new Dictionary<string, RegValueSnapshot>();
    }

    // ---------------------------------------------------------------- public API

    /// <summary>If a previous run left a backup behind (crash/kill), restore it before doing anything else.</summary>
    public void RecoverIfNeeded()
    {
        lock (_gate)
        {
            if (_active) return;
            var snap = LoadSnapshot();
            if (snap == null) return;
            Log.Write("[takeover] leftover backup from " + snap.Created + " found, restoring first");
            bool ok = RestoreLocked(snap);
            if (ok)
            {
                _current = null;
                TryDeleteBackup();
                Log.Write("[takeover] leftover backup restored");
            }
            else
            {
                Log.Write("[takeover] leftover restore failed: " + LastError);
            }
        }
    }

    public bool Apply(TakeoverPlan plan)
    {
        lock (_gate)
        {
            if (_active) return true;
            if (plan == null || !plan.Any) return false;
            LastError = "";
            TakeoverSnapshot snap = null;
            try
            {
                var reg = ReadRegistrySnapshot();
                snap = new TakeoverSnapshot
                {
                    Created = DateTime.Now.ToString("o"),
                    DisableThreeFourFinger = plan.DisableThreeFourFinger,
                    DisableZoom = plan.DisableZoom,
                    DisablePan = plan.DisablePan,
                    DisableTwoFingerTap = plan.DisableTwoFingerTap,
                    Registry = reg,
                };

                TouchpadParameters p;
                SpiSupported = SpiGet(out p);
                if (SpiSupported)
                {
                    snap.ZoomOriginal = (p.flags2 & ZoomBit) != 0;
                    snap.PanOriginal = (p.flags2 & PanBit) != 0;
                    snap.TwoFingerTapOriginal = (p.flags2 & TwoFingerTapBit) != 0;
                }
                else
                {
                    snap.ZoomOriginal = ReadBoolFallback(reg, "ZoomEnabled");
                    snap.PanOriginal = ReadBoolFallback(reg, "PanEnabled");
                    snap.TwoFingerTapOriginal = ReadBoolFallback(reg, "TwoFingerTapEnabled");
                }

                // Persist the original state before touching anything.
                SaveSnapshot(snap);

                if (plan.DisableZoom || plan.DisablePan || plan.DisableTwoFingerTap)
                {
                    if (SpiSupported && SpiGet(out p))
                    {
                        uint f = p.flags2;
                        if (plan.DisableZoom) f &= ~ZoomBit;
                        if (plan.DisablePan) f &= ~PanBit;
                        if (plan.DisableTwoFingerTap) f &= ~TwoFingerTapBit;
                        p.flags2 = f;
                        bool ok = SpiSet(p);
                        Log.Write("[takeover] SPI clear zoom=" + plan.DisableZoom + " pan=" + plan.DisablePan
                                  + " twoFingerTap=" + plan.DisableTwoFingerTap + " -> " + ok);
                        if (!ok) LastError = "SPI_SETTOUCHPADPARAMETERS 调用失败";
                    }
                    else
                    {
                        if (plan.DisableZoom) WriteDword("ZoomEnabled", 0);
                        if (plan.DisablePan) WriteDword("PanEnabled", 0);
                        if (plan.DisableTwoFingerTap) WriteDword("TwoFingerTapEnabled", 0);
                        LastError = "此系统不支持 SPI_SETTOUCHPADPARAMETERS（需 Win11 24H2+），缩放/滚动需重新登录生效";
                    }
                }

                bool regChanged = false;
                if (plan.DisableThreeFourFinger)
                {
                    foreach (string name in FingerFlags)
                    {
                        WriteDword(name, 0);
                        regChanged = true;
                    }
                }

                if (regChanged)
                {
                    int okCount;
                    NotifyOk = NotifyExplorerRange(0, 0x5F, out okCount);
                    Log.Write("[takeover] notified ImmersiveSettingsCache ids 0..0x5F: S_OK=" + okCount + " ok=" + NotifyOk);
                    if (!NotifyOk)
                        LastError = "无法通知 Explorer 刷新三/四指手势缓存（改动已写注册表，可能需重新登录才生效）";
                }

                _current = snap;
                _active = true;
                Log.Write("[takeover] applied " + plan.Key + ": zoom " + snap.ZoomOriginal + "->" + (plan.DisableZoom ? false : snap.ZoomOriginal)
                          + ", pan " + snap.PanOriginal + "->" + (plan.DisablePan ? false : snap.PanOriginal)
                          + ", twoFingerTap " + snap.TwoFingerTapOriginal + "->" + (plan.DisableTwoFingerTap ? false : snap.TwoFingerTapOriginal)
                          + ", three/four finger " + (plan.DisableThreeFourFinger ? "off" : "unchanged") + ", spi=" + SpiSupported);
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Log.Write("[takeover] apply failed: " + ex);
                if (snap != null)
                {
                    bool restored = RestoreLocked(snap);
                    if (restored) TryDeleteBackup();
                }
                return false;
            }
        }
    }

    /// <summary>Restore the snapshot saved by Apply (or left by a previous crashed run).</summary>
    public bool Restore()
    {
        lock (_gate)
        {
            TakeoverSnapshot snap = _current ?? LoadSnapshot();
            if (snap == null)
            {
                _active = false;
                return true;
            }
            bool ok = RestoreLocked(snap);
            if (ok)
            {
                _active = false;
                _current = null;
                TryDeleteBackup();
            }
            return ok;
        }
    }

    // ---------------------------------------------------------------- restore

    private bool RestoreLocked(TakeoverSnapshot snap)
    {
        try
        {
            LastError = "";
            bool ok = true;
            bool anyRegistryChanged = false;

            TouchpadParameters p;
            bool spiNow = SpiGet(out p);
            bool spiChanged = false;

            // Zoom / pan / two-finger tap: restore only values that are still disabled (i.e. ours).
            bool wantZoom = snap.DisableZoom && snap.ZoomOriginal && !SpiBool(p, spiNow, ZoomBit, snap, "ZoomEnabled", spiNow);
            bool wantPan = snap.DisablePan && snap.PanOriginal && !SpiBool(p, spiNow, PanBit, snap, "PanEnabled", spiNow);
            bool wantTft = snap.DisableTwoFingerTap && snap.TwoFingerTapOriginal && !SpiBool(p, spiNow, TwoFingerTapBit, snap, "TwoFingerTapEnabled", spiNow);

            if (spiNow && (wantZoom || wantPan || wantTft))
            {
                uint f = p.flags2;
                if (wantZoom) f |= ZoomBit;
                if (wantPan) f |= PanBit;
                if (wantTft) f |= TwoFingerTapBit;
                p.flags2 = f;
                bool setOk = SpiSet(p);
                Log.Write("[takeover] SPI restore zoom=" + wantZoom + " pan=" + wantPan + " twoFingerTap=" + wantTft + " -> " + setOk);
                if (!setOk) { ok = false; LastError = "SPI 恢复失败"; }
                spiChanged = setOk;
            }
            else if (!spiNow)
            {
                // Legacy fallback: registry only.
                if (snap.DisableZoom && snap.ZoomOriginal && IsCurrentZero("ZoomEnabled")) { RestoreReg("ZoomEnabled", snap); anyRegistryChanged = true; }
                if (snap.DisablePan && snap.PanOriginal && IsCurrentZero("PanEnabled")) { RestoreReg("PanEnabled", snap); anyRegistryChanged = true; }
                if (snap.DisableTwoFingerTap && snap.TwoFingerTapOriginal && IsCurrentZero("TwoFingerTapEnabled")) { RestoreReg("TwoFingerTapEnabled", snap); anyRegistryChanged = true; }
            }

            // Put the exact original raw DWORDs back for the SPI-controlled keys we restored.
            if (spiChanged)
            {
                if (wantZoom) RestoreRegRaw("ZoomEnabled", snap);
                if (wantPan) RestoreRegRaw("PanEnabled", snap);
                if (wantTft) RestoreRegRaw("TwoFingerTapEnabled", snap);
            }

            // Three / four finger gesture switches: restore entries still equal to 0 (what we wrote).
            if (snap.DisableThreeFourFinger)
            {
                foreach (string name in FingerFlags)
                {
                    var cur = ReadOne(name);
                    if (cur.Exists && cur.Value == 0)
                    {
                        RegValueSnapshot orig;
                        if (snap.Registry != null && snap.Registry.TryGetValue(name, out orig))
                        {
                            if (orig.Exists != cur.Exists || orig.Value != cur.Value)
                            {
                                RestoreReg(name, orig);
                                anyRegistryChanged = true;
                            }
                        }
                    }
                }
            }

            if (anyRegistryChanged)
            {
                int okCount;
                bool notified = NotifyExplorerRange(0, 0x5F, out okCount);
                Log.Write("[takeover] restore notify ids 0..0x5F: S_OK=" + okCount + " ok=" + notified);
            }

            if (spiChanged || anyRegistryChanged) Log.Write("[takeover] restored snapshot from " + snap.Created);
            return ok;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Log.Write("[takeover] restore failed: " + ex);
            return false;
        }
    }

    private static bool SpiBool(TouchpadParameters p, bool spiNow, uint bit, TakeoverSnapshot snap, string regName, bool _)
    {
        if (spiNow) return (p.flags2 & bit) != 0;
        return ReadBoolFallback(snap.Registry, regName);
    }

    private static bool IsCurrentZero(string name)
    {
        var cur = ReadOne(name);
        return cur.Exists && cur.Value == 0;
    }

    private void RestoreRegRaw(string name, TakeoverSnapshot snap)
    {
        RegValueSnapshot orig;
        if (snap.Registry != null && snap.Registry.TryGetValue(name, out orig)) RestoreReg(name, orig);
    }

    // ---------------------------------------------------------------- SPI (documented, Win11 24H2+)

    [StructLayout(LayoutKind.Sequential)]
    private struct TouchpadParameters
    {
        public uint versionNumber;
        public uint maxSupportedContacts;
        public uint legacyTouchpadFeatures;
        public uint flags1;
        public uint flags2;
        public int sensitivityLevel;
        public uint cursorSpeed;
        public uint feedbackIntensity;
        public uint clickForceSensitivity;
        public uint rightClickZoneWidth;
        public uint rightClickZoneHeight;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, ref TouchpadParameters pvParam, uint fWinIni);

    private static bool SpiGet(out TouchpadParameters p)
    {
        p = new TouchpadParameters { versionNumber = 1 };
        uint size = (uint)Marshal.SizeOf(typeof(TouchpadParameters));
        try { return SystemParametersInfoW(SpiGetTouchpadParameters, size, ref p, 0); }
        catch { return false; }
    }

    private static bool SpiSet(TouchpadParameters p)
    {
        p.versionNumber = 1;
        uint size = (uint)Marshal.SizeOf(typeof(TouchpadParameters));
        try { return SystemParametersInfoW(SpiSetTouchpadParameters, size, ref p, 3); }
        catch { return false; }
    }

    // ---------------------------------------------------------------- registry helpers

    private static RegValueSnapshot ReadOne(string name)
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RegPath, false))
            {
                if (key == null) return new RegValueSnapshot();
                bool found = false;
                foreach (string n in key.GetValueNames()) { if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) { found = true; break; } }
                if (!found) return new RegValueSnapshot();
                object raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                long v = 0;
                if (raw is int i) v = unchecked((uint)i);
                else if (raw is uint u) v = u;
                else if (raw is long l) v = unchecked((uint)l);
                else if (raw != null) { try { v = Convert.ToUInt32(raw); } catch { } }
                return new RegValueSnapshot { Exists = true, Value = v };
            }
        }
        catch { return new RegValueSnapshot(); }
    }

    private static Dictionary<string, RegValueSnapshot> ReadRegistrySnapshot()
    {
        var d = new Dictionary<string, RegValueSnapshot>(StringComparer.Ordinal);
        foreach (string n in AllRegistryNames) d[n] = ReadOne(n);
        return d;
    }

    private static void WriteDword(string name, uint value)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(RegPath, true))
        {
            if (key == null) throw new InvalidOperationException("Cannot open PrecisionTouchPad registry key for writing");
            key.SetValue(name, unchecked((int)value), RegistryValueKind.DWord);
        }
    }

    private static void RestoreReg(string name, RegValueSnapshot snap)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(RegPath, true))
        {
            if (key == null) throw new InvalidOperationException("Cannot open PrecisionTouchPad registry key for writing");
            if (snap.Exists) key.SetValue(name, unchecked((int)snap.Value), RegistryValueKind.DWord);
            else key.DeleteValue(name, false);
        }
    }

    private static void RestoreReg(string name, TakeoverSnapshot snap)
    {
        RegValueSnapshot orig;
        if (snap.Registry != null && snap.Registry.TryGetValue(name, out orig)) RestoreReg(name, orig);
    }

    private static bool ReadBoolFallback(Dictionary<string, RegValueSnapshot> reg, string name)
    {
        RegValueSnapshot v;
        if (reg != null && reg.TryGetValue(name, out v) && v.Exists) return v.Value != 0;
        return true;
    }

    private void SaveSnapshot(TakeoverSnapshot snap)
    {
        string dir = Path.GetDirectoryName(_backupPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = _backupPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(snap, ConfigStore.JsonOptions));
        File.Move(tmp, _backupPath, true);
    }

    private TakeoverSnapshot LoadSnapshot()
    {
        try
        {
            if (!File.Exists(_backupPath)) return null;
            var s = JsonSerializer.Deserialize<TakeoverSnapshot>(File.ReadAllText(_backupPath), ConfigStore.JsonOptions);
            if (s == null || s.Registry == null) return null;
            return s;
        }
        catch { return null; }
    }

    private void TryDeleteBackup()
    {
        try { if (File.Exists(_backupPath)) File.Delete(_backupPath); } catch { }
    }

    // ---------------------------------------------------------------- Explorer cache notification

    [ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IServiceProviderCom
    {
        [PreserveSig] int QueryService(ref Guid service, ref Guid riid, out IntPtr ppv);
    }

    [ComImport, Guid("4214f6fa-eb36-4e2f-9ca2-23fdc1832df7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImmersiveSettingsCacheCom
    {
        [PreserveSig] int OnSettingChanged(int settingId);
        [PreserveSig] int GetBOOL(int settingId, out int value);
        [PreserveSig] int GetDWORD(int settingId, out uint value);
        [PreserveSig] int RegisterForSettingChange(IntPtr unknown, out uint cookie);
        [PreserveSig] int UnregisterForSettingChange(uint cookie);
    }

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);
    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();
    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, ref Guid riid, out IntPtr ppv);

    /// <summary>
    /// Broadcast OnSettingChanged over an id range. Setting ids are an internal enum that differs
    /// between Windows versions (e.g. ThreeFingerSlideEnabled was 0x0B, 0x10, 0x11 across releases);
    /// each notification only asks Explorer to re-read that setting from the registry, so covering a
    /// wider range is harmless and future-proofs the takeover.
    /// </summary>
    private static bool NotifyExplorerRange(int firstId, int lastId, out int okCount)
    {
        okCount = 0;
        object spObj = null;
        object cacheObj = null;
        int coHr = 0;
        bool needUninit = false;
        try
        {
            coHr = CoInitializeEx(IntPtr.Zero, 2);
            needUninit = coHr == 0 || coHr == 1;

            Guid clsid = new Guid("c2f03a33-21f5-47fa-b4bb-156362a2f239");   // CLSID_ImmersiveShell
            Guid iidSp = new Guid("6d5140c1-7436-11ce-8034-00aa006009fa");   // IID_IServiceProvider
            IntPtr spPtr;
            int hr = CoCreateInstance(ref clsid, IntPtr.Zero, 4 /* CLSCTX_LOCAL_SERVER */, ref iidSp, out spPtr);
            if (hr != 0) { Log.Write("[takeover] CoCreateInstance(ImmersiveShell) hr=0x" + hr.ToString("X8")); return false; }
            spObj = Marshal.GetObjectForIUnknown(spPtr);
            var provider = (IServiceProviderCom)spObj;

            Guid sid = new Guid("53660488-8855-460b-a9ab-5cfc6b5012ca");      // SID_ImmersiveSettingsCache
            Guid iidCache = new Guid("4214f6fa-eb36-4e2f-9ca2-23fdc1832df7"); // IID_IImmersiveSettingsCache
            IntPtr cachePtr;
            hr = provider.QueryService(ref sid, ref iidCache, out cachePtr);
            if (hr != 0) { Log.Write("[takeover] QueryService(ImmersiveSettingsCache) hr=0x" + hr.ToString("X8")); return false; }
            cacheObj = Marshal.GetObjectForIUnknown(cachePtr);
            var cache = (IImmersiveSettingsCacheCom)cacheObj;

            for (int id = firstId; id <= lastId; id++)
            {
                if (cache.OnSettingChanged(id) == 0) okCount++;
            }
            return okCount > 0;
        }
        catch (Exception ex)
        {
            Log.Write("[takeover] ImmersiveSettingsCache notify failed: " + ex.Message);
            return false;
        }
        finally
        {
            if (cacheObj != null) { try { Marshal.FinalReleaseComObject(cacheObj); } catch { } }
            if (spObj != null) { try { Marshal.FinalReleaseComObject(spObj); } catch { } }
            if (needUninit) { try { CoUninitialize(); } catch { } }
        }
    }
}
