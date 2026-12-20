using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using TouchCraft;

// Exercises the real SystemGestureTakeover against HKCU + SystemParametersInfo + Explorer COM.
// It briefly disables the conflicting Windows touchpad gestures, verifies the state, restores it,
// then simulates a crash (Apply without Restore) and checks that RecoverIfNeeded puts everything back.
internal static class Program
{
    private const string RegPath = @"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad";
    private static readonly string[] Names =
    {
        "ThreeFingerTapEnabled", "ThreeFingerSlideEnabled", "FourFingerTapEnabled", "FourFingerSlideEnabled",
        "ZoomEnabled", "PanEnabled", "TwoFingerTapEnabled",
    };

    private static int _pass, _fail;
    private static readonly StringBuilder Report = new StringBuilder();

    private static void Check(string name, bool ok, string detail = "")
    {
        string line = (ok ? "[PASS] " : "[FAIL] ") + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail);
        Console.WriteLine(line);
        Report.AppendLine(line);
        if (ok) _pass++; else _fail++;
    }

    private static Dictionary<string, (bool Exists, int Value)> SnapshotRegistry()
    {
        var d = new Dictionary<string, (bool, int)>();
        using var key = Registry.CurrentUser.OpenSubKey(RegPath, false);
        foreach (string n in Names)
        {
            bool exists = key != null && Array.Exists(key.GetValueNames(), x => string.Equals(x, n, StringComparison.OrdinalIgnoreCase));
            int v = exists ? Convert.ToInt32(key.GetValue(n)) : 0;
            d[n] = (exists, v);
        }
        return d;
    }

    private static bool SameRegistry(Dictionary<string, (bool Exists, int Value)> a, Dictionary<string, (bool Exists, int Value)> b)
    {
        foreach (string n in Names)
            if (a[n].Exists != b[n].Exists || (a[n].Exists && a[n].Value != b[n].Value)) return false;
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TP { public uint versionNumber, maxSupportedContacts, legacyTouchpadFeatures, flags1, flags2; public int sensitivityLevel; public uint cursorSpeed, feedbackIntensity, clickForceSensitivity, rightClickZoneWidth, rightClickZoneHeight; }
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SystemParametersInfoW(uint action, uint uiParam, ref TP p, uint fWinIni);

    private static TP Spi()
    {
        var p = new TP { versionNumber = 1 };
        SystemParametersInfoW(0xAE, (uint)Marshal.SizeOf(typeof(TP)), ref p, 0);
        return p;
    }

    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine("integrity: " + IntegrityLevel.Describe());
        if (IntegrityLevel.IsLow())
        {
            Console.WriteLine("SKIPPED: running at low integrity; relaunch this test from a normal terminal/Explorer.");
            return 2;
        }

        string dir = Path.Combine(Path.GetTempPath(), "TouchCraftTakeoverTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string backup = Path.Combine(dir, "takeover-backup.json");
        var baselineReg = SnapshotRegistry();
        var baselineSpi = Spi();
        bool baseZoom = (baselineSpi.flags2 & (1u << 8)) != 0, basePan = (baselineSpi.flags2 & (1u << 7)) != 0, baseTft = (baselineSpi.flags2 & (1u << 4)) != 0;
        Console.WriteLine($"baseline: zoom={baseZoom} pan={basePan} twoFingerTap={baseTft}");

        var plan = new TakeoverPlan { DisableThreeFourFinger = true, DisableZoom = true, DisablePan = true, DisableTwoFingerTap = true };
        var t = new SystemGestureTakeover(backup);
        try
        {
            t.RecoverIfNeeded();
            bool applied = t.Apply(plan);
            Check("Apply returns true", applied, t.LastError);
            Check("IsActive after Apply", t.IsActive);
            Check("backup snapshot exists", File.Exists(backup));
            var afterApply = SnapshotRegistry();
            bool allZero = true;
            foreach (string n in Names) allZero &= afterApply[n].Exists && afterApply[n].Value == 0;
            Check("all 7 managed registry values are 0 while active", allZero, string.Join(",", Names.Select(n => n + "=" + (afterApply[n].Exists ? afterApply[n].Value.ToString() : "absent"))));
            var spiApply = Spi();
            Check("SPI flags cleared (zoom/pan/twoFingerTap)", (spiApply.flags2 & ((1u << 8) | (1u << 7) | (1u << 4))) == 0, "flags2=0x" + spiApply.flags2.ToString("X"));

            bool restored = t.Restore();
            Check("Restore returns true", restored, t.LastError);
            Check("IsActive false after Restore", !t.IsActive);
            Check("backup deleted after Restore", !File.Exists(backup));
            var afterRestore = SnapshotRegistry();
            Check("registry equals baseline after Restore", SameRegistry(baselineReg, afterRestore),
                string.Join("; ", Names.Select(n => n + ": " + (baselineReg[n].Exists ? baselineReg[n].Value.ToString() : "absent") + " -> " + (afterRestore[n].Exists ? afterRestore[n].Value.ToString() : "absent"))));
            var spiRestore = Spi();
            bool z = (spiRestore.flags2 & (1u << 8)) != 0, p = (spiRestore.flags2 & (1u << 7)) != 0, tf = (spiRestore.flags2 & (1u << 4)) != 0;
            Check("SPI flags restored to baseline", z == baseZoom && p == basePan && tf == baseTft, $"zoom={z} pan={p} twoFingerTap={tf}");

            // Simulate a crash: Apply and abandon the object, then a new instance recovers on startup.
            var crash = new SystemGestureTakeover(backup);
            bool applied2 = crash.Apply(plan);
            Check("second Apply works", applied2, crash.LastError);
            var crashedReg = SnapshotRegistry();
            Check("values disabled after simulated crash", crashedReg["ThreeFingerSlideEnabled"].Exists && crashedReg["ThreeFingerSlideEnabled"].Value == 0 && crashedReg["ZoomEnabled"].Value == 0);
            var recover = new SystemGestureTakeover(backup);
            recover.RecoverIfNeeded();
            var afterRecover = SnapshotRegistry();
            Check("RecoverIfNeeded restores registry after simulated crash", SameRegistry(baselineReg, afterRecover), recover.LastError);
            Check("backup removed after recovery", !File.Exists(backup));
            var spiRecover = Spi();
            Check("SPI flags restored after recovery", ((spiRecover.flags2 & (1u << 8)) != 0) == baseZoom && ((spiRecover.flags2 & (1u << 7)) != 0) == basePan && ((spiRecover.flags2 & (1u << 4)) != 0) == baseTft, "flags2=0x" + spiRecover.flags2.ToString("X"));

            // Plan with only three/four-finger takeover.
            var plan2 = new TakeoverPlan { DisableThreeFourFinger = true };
            var t2 = new SystemGestureTakeover(backup);
            bool a2 = t2.Apply(plan2);
            var mid = SnapshotRegistry();
            var spiMid = Spi();
            Check("3/4-finger-only plan keeps zoom/pan/twoFingerTap intact",
                a2 && mid["ThreeFingerSlideEnabled"].Value == 0 && mid["ThreeFingerTapEnabled"].Value == 0
                && ((spiMid.flags2 & (1u << 8)) != 0) == baseZoom && ((spiMid.flags2 & (1u << 7)) != 0) == basePan,
                t2.LastError);
            t2.Restore();
            Check("final registry equals baseline", SameRegistry(baselineReg, SnapshotRegistry()));
        }
        finally
        {
            try { if (t.IsActive) t.Restore(); } catch { }
            // Safety: if anything above left values changed, restore from the baseline snapshot manually.
            try
            {
                var cur = SnapshotRegistry();
                if (!SameRegistry(baselineReg, cur))
                {
                    using var key = Registry.CurrentUser.OpenSubKey(RegPath, true);
                    foreach (string n in Names)
                    {
                        if (baselineReg[n].Exists) key.SetValue(n, baselineReg[n].Value, RegistryValueKind.DWord);
                        else key.DeleteValue(n, false);
                    }
                }
            }
            catch { }
            try { Directory.Delete(dir, true); } catch { }
        }

        string summary = _fail == 0 ? "ALL PASS (" + _pass + " checks)" : _pass + " passed, " + _fail + " failed";
        Console.WriteLine();
        Console.WriteLine(summary);
        Report.AppendLine(summary);
        try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "takeover-test-report.txt"), Report.ToString(), new UTF8Encoding(false)); } catch { }
        return _fail == 0 ? 0 : 1;
    }
}
