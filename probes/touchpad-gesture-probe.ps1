# Probe: verify that the documented SPI touchpad flags and the undocumented
# IImmersiveSettingsCache notification work on this Windows build. Changes are restored in finally.
$ErrorActionPreference = 'Stop'
$source = @'
using System;
using System.Runtime.InteropServices;

[ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IServiceProviderProbe {
    [PreserveSig] int QueryService(ref Guid service, ref Guid riid, out IntPtr ppv);
}
[ComImport, Guid("4214f6fa-eb36-4e2f-9ca2-23fdc1832df7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IImmersiveSettingsCacheProbe {
    [PreserveSig] int OnSettingChanged(int settingId);
    [PreserveSig] int GetBOOL(int settingId, out int value);
    [PreserveSig] int GetDWORD(int settingId, out uint value);
    [PreserveSig] int RegisterForSettingChange(IntPtr unknown, out uint cookie);
    [PreserveSig] int UnregisterForSettingChange(uint cookie);
}
public static class TouchpadGestureProbe {
    [StructLayout(LayoutKind.Sequential)]
    public struct TP { public uint versionNumber, maxSupportedContacts, legacyTouchpadFeatures, flags1, flags2; public int sensitivityLevel; public uint cursorSpeed, feedbackIntensity, clickForceSensitivity, rightClickZoneWidth, rightClickZoneHeight; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool SystemParametersInfoW(uint action, uint uiParam, ref TP p, uint fWinIni);
    [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr pv, uint coinit);
    [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid clsid, IntPtr unk, uint ctx, ref Guid iid, out IntPtr ppv);

    public static string GetFlags() {
        var p = new TP(); p.versionNumber = 1; int size = Marshal.SizeOf(typeof(TP));
        bool ok = SystemParametersInfoW(0xAE, (uint)size, ref p, 0);
        return "SPI_GET ok=" + ok + " err=" + Marshal.GetLastWin32Error() + " size=" + size + " flags1=0x" + p.flags1.ToString("X") + " flags2=0x" + p.flags2.ToString("X")
            + " pan=" + ((p.flags2 & 0x80) != 0) + " zoom=" + ((p.flags2 & 0x100) != 0) + " twoFingerTap=" + ((p.flags2 & 0x10) != 0);
    }
    public static string SetFlags(bool zoom, bool pan, bool twoFingerTap) {
        var p = new TP(); p.versionNumber = 1; int size = Marshal.SizeOf(typeof(TP));
        if (!SystemParametersInfoW(0xAE, (uint)size, ref p, 0)) return "SPI_GET failed err=" + Marshal.GetLastWin32Error();
        p.flags2 = (p.flags2 & ~0x190u) | (zoom ? 0x100u : 0u) | (pan ? 0x80u : 0u) | (twoFingerTap ? 0x10u : 0u);
        bool ok = SystemParametersInfoW(0xAF, (uint)size, ref p, 3);
        return "SPI_SET ok=" + ok + " err=" + Marshal.GetLastWin32Error();
    }

    static IImmersiveSettingsCacheProbe OpenCache(out object spObj) {
        CoInitializeEx(IntPtr.Zero, 2);
        spObj = null;
        var clsid = new Guid("c2f03a33-21f5-47fa-b4bb-156362a2f239");
        var iidSp = new Guid("6d5140c1-7436-11ce-8034-00aa006009fa");
        IntPtr spPtr;
        int hr = CoCreateInstance(ref clsid, IntPtr.Zero, 4, ref iidSp, out spPtr);
        if (hr != 0) throw new Exception("CoCreateInstance hr=0x" + hr.ToString("X8"));
        object sp = Marshal.GetObjectForIUnknown(spPtr);
        spObj = sp;
        var provider = (IServiceProviderProbe)sp;
        var sid = new Guid("53660488-8855-460b-a9ab-5cfc6b5012ca");
        var iidCache = new Guid("4214f6fa-eb36-4e2f-9ca2-23fdc1832df7");
        IntPtr cachePtr;
        hr = provider.QueryService(ref sid, ref iidCache, out cachePtr);
        if (hr != 0) throw new Exception("QueryService hr=0x" + hr.ToString("X8"));
        return (IImmersiveSettingsCacheProbe)Marshal.GetObjectForIUnknown(cachePtr);
    }

    public static string GetCacheBool(int id) {
        object sp = null;
        try {
            var c = OpenCache(out sp);
            int v; int hr = c.GetBOOL(id, out v);
            return "GetBOOL(0x" + id.ToString("X") + ") hr=0x" + hr.ToString("X8") + " value=" + v;
        } catch (Exception ex) { return "cache error: " + ex.Message; }
        finally { if (sp != null) try { Marshal.FinalReleaseComObject(sp); } catch {} }
    }
    public static string Notify(int id) {
        object sp = null;
        try {
            var c = OpenCache(out sp);
            int hr = c.OnSettingChanged(id);
            return "OnSettingChanged(0x" + id.ToString("X") + ") hr=0x" + hr.ToString("X8");
        } catch (Exception ex) { return "notify error: " + ex.Message; }
        finally { if (sp != null) try { Marshal.FinalReleaseComObject(sp); } catch {} }
    }
}
'@
Add-Type -TypeDefinition $source -Language CSharp

$regPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad'
function Get-Reg($name) {
    $k = Get-Item $regPath
    if ($k.GetValueNames() -contains $name) { return @{ Exists = $true; Value = $k.GetValue($name) } }
    return @{ Exists = $false; Value = $null }
}
function Set-Reg($name, $value) {
    $k = Get-Item $regPath
    if ($value.Exists) { Set-ItemProperty -Path $regPath -Name $name -Value ([int]$value.Value) -Type DWord }
    else { if ($k.GetValueNames() -contains $name) { Remove-ItemProperty -Path $regPath -Name $name } }
}
$names = 'ThreeFingerSlideEnabled','ThreeFingerTapEnabled','FourFingerSlideEnabled','FourFingerTapEnabled','ZoomEnabled','PanEnabled','TwoFingerTapEnabled'
$orig = @{}; foreach ($n in $names) { $orig[$n] = Get-Reg $n }
try {
    Write-Host '=== before ==='
    Write-Host ([TouchpadGestureProbe]::GetFlags())
    foreach ($id in 0x0F,0x10,0x11,0x12) { Write-Host ([TouchpadGestureProbe]::GetCacheBool($id)) }
    foreach ($n in $names) { Write-Host ("reg {0} exists={1} value={2}" -f $n, $orig[$n].Exists, $orig[$n].Value) }

    Write-Host '=== registry 0 + OnSettingChanged test ==='
    Set-ItemProperty -Path $regPath -Name 'ThreeFingerSlideEnabled' -Value 0 -Type DWord
    Set-ItemProperty -Path $regPath -Name 'FourFingerSlideEnabled' -Value 0 -Type DWord
    Set-ItemProperty -Path $regPath -Name 'ThreeFingerTapEnabled' -Value 0 -Type DWord
    Set-ItemProperty -Path $regPath -Name 'FourFingerTapEnabled' -Value 0 -Type DWord
    foreach ($id in 0x0F,0x10,0x11,0x12) { Write-Host ([TouchpadGestureProbe]::Notify($id)) }
    Start-Sleep -Milliseconds 300
    foreach ($id in 0x0F,0x10,0x11,0x12) { Write-Host ([TouchpadGestureProbe]::GetCacheBool($id)) }

    Write-Host '=== SPI flags test ==='
    Write-Host ([TouchpadGestureProbe]::SetFlags($false, $false, $false))
    Start-Sleep -Milliseconds 300
    Write-Host ([TouchpadGestureProbe]::GetFlags())
    foreach ($n in 'ZoomEnabled','PanEnabled','TwoFingerTapEnabled') { $v = Get-Reg $n; Write-Host ("reg after SPI {0} exists={1} value={2}" -f $n, $v.Exists, $v.Value) }
}
finally {
    Write-Host '=== restore ==='
    foreach ($n in $names) { Set-Reg $n $orig[$n] }
    foreach ($id in 0x0F,0x10,0x11,0x12) { Write-Host ([TouchpadGestureProbe]::Notify($id)) }
    # restore SPI-controlled booleans from originals (registry defaults: -1/0xFFFFFFFF or 1 means on)
    $zoom = if ($orig['ZoomEnabled'].Exists) { [int]$orig['ZoomEnabled'].Value -ne 0 } else { $true }
    $pan = if ($orig['PanEnabled'].Exists) { [int]$orig['PanEnabled'].Value -ne 0 } else { $true }
    $tft = if ($orig['TwoFingerTapEnabled'].Exists) { [int]$orig['TwoFingerTapEnabled'].Value -ne 0 } else { $true }
    Write-Host ([TouchpadGestureProbe]::SetFlags($zoom, $pan, $tft))
    # put exact raw registry values back
    foreach ($n in 'ZoomEnabled','PanEnabled','TwoFingerTapEnabled') { Set-Reg $n $orig[$n] }
    Start-Sleep -Milliseconds 300
    Write-Host '=== after restore ==='
    Write-Host ([TouchpadGestureProbe]::GetFlags())
    foreach ($id in 0x0F,0x10,0x11,0x12) { Write-Host ([TouchpadGestureProbe]::GetCacheBool($id)) }
    foreach ($n in $names) { $v = Get-Reg $n; Write-Host ("reg {0} exists={1} value={2}" -f $n, $v.Exists, $v.Value) }
}
