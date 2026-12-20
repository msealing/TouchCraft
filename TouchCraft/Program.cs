namespace TouchCraft;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        string configPath = ConfigStore.DefaultPath;
        bool probe = false;
        bool trayOnly = false;
        int probeSeconds = 10;
        int autoExitSeconds = 0;
        string probeOut = null;
        bool noElevate = false;

        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a == "--tray" || a == "--minimized") trayOnly = true;
            else if (a == "--probe")
            {
                probe = true;
                if (i + 1 < args.Length && int.TryParse(args[i + 1], out int seconds)) { probeSeconds = seconds; i++; }
            }
            else if (a == "--probe-out" && i + 1 < args.Length) probeOut = args[++i];
            else if (a == "--auto-exit" && i + 1 < args.Length && int.TryParse(args[i + 1], out int autoSec)) { autoExitSeconds = autoSec; i++; }
            else if (a == "--config" && i + 1 < args.Length) configPath = args[++i];
            else if (a == "--no-elevate") noElevate = true;
        }

        bool explicitConfig = args.Any(a => a == "--config");
        string envConfig = Environment.GetEnvironmentVariable("TOUCHCRAFT_CONFIG");
        if (!string.IsNullOrWhiteSpace(envConfig)) { configPath = envConfig; explicitConfig = true; }
        else if (!explicitConfig)
            configPath = ResolveDefaultConfigPath();

        // Keep the log next to the active config file.
        try
        {
            Log.Configure(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(configPath)) ?? ".", "touchcraft.log"));
        }
        catch { }

        if (probe)
        {
            var probeApp = new TrayApp(configPath, null, true, probeSeconds, probeOut);
            Application.Run(probeApp);
            return;
        }

        // A Low-integrity launch cannot write HKCU touchpad settings. When takeover is wanted,
        // ask Windows for UAC elevation and hand over to the elevated copy; if the user cancels,
        // continue in low-integrity mode (the settings window then offers a retry link).
        bool noSingleton = Environment.GetEnvironmentVariable("TOUCHCRAFT_NO_SINGLETON") == "1";
        string suffix = noSingleton ? ".preview-" + Environment.ProcessId : "";

        if (!noElevate && !noSingleton && IntegrityLevel.IsLow())
        {
            bool wantTakeover = true;
            try { wantTakeover = ConfigStore.LoadOrCreate(configPath).TakeoverSystemGestures; } catch { }
            if (wantTakeover)
            {
                Log.Write("[elevate] low-integrity launch; requesting administrator elevation for gesture takeover");
                if (Elevation.TryRelaunchElevated(explicitConfig ? configPath : null, args, out string elevErr))
                {
                    Log.Write("[elevate] elevated instance launched; exiting low-integrity instance");
                    return;
                }
                Log.Write("[elevate] " + elevErr + "; continuing at low integrity");
            }
        }

        bool createdNew = true;
        using var mutex = noSingleton ? null : new Mutex(true, @"Local\TouchCraft.SingleInstance", out createdNew);
        bool primary = createdNew;
        if (!primary)
        {
            // A Medium/High instance replaces an older instance (for example a low-integrity copy
            // started from a sandboxed launcher or the workspace folder) so that launching normally
            // or as administrator always ends with the new instance taking over system gestures.
            if (!IntegrityLevel.IsLow())
            {
                Log.Write("[instance] " + IntegrityLevel.Describe() + " instance taking over from existing instance");
                bool signaled = false;
                try
                {
                    using var ev = EventWaitHandle.OpenExisting(@"Local\TouchCraft.ExitForHandover" + suffix);
                    ev.Set();
                    signaled = true;
                }
                catch { }
                if (signaled)
                {
                    for (int i = 0; i < 50 && !primary; i++)
                    {
                        Thread.Sleep(200);
                        try { primary = mutex.WaitOne(0); }
                        catch (AbandonedMutexException) { primary = true; }
                    }
                    if (primary) Log.Write("[instance] previous instance exited; continuing as primary");
                }
            }
            if (!primary)
            {
                // Another instance is already running: ask it to show the settings window.
                try
                {
                    using var ev = EventWaitHandle.OpenExisting(@"Local\TouchCraft.ShowSettings" + suffix);
                    ev.Set();
                }
                catch { }
                return;
            }
        }

        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\TouchCraft.ShowSettings" + suffix);
        using var handoverEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\TouchCraft.ExitForHandover" + suffix);
        var app = new TrayApp(configPath, showEvent, false, 0, null, trayOnly, autoExitSeconds, handoverEvent);
        Application.Run(app);
    }

    /// <summary>
    /// Prefer %APPDATA%\TouchCraft. If that location is not writable in the current session
    /// (locked-down profiles, sandboxed test runs), fall back to a data folder next to the exe.
    /// </summary>
    private static string ResolveDefaultConfigPath()
    {
        string appData = "";
        try { appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); } catch { }
        var candidates = new List<string>();
        if (!string.IsNullOrEmpty(appData)) candidates.Add(Path.Combine(appData, "TouchCraft", "config.json"));
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "TouchCraftData", "config.json"));
        candidates.Add(Path.Combine(Path.GetTempPath(), "TouchCraft", "config.json"));

        foreach (string c in candidates)
        {
            try
            {
                string dir = Path.GetDirectoryName(c);
                Directory.CreateDirectory(dir);
                string test = Path.Combine(dir, ".write-test-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(test, "ok");
                File.Delete(test);
                return c;
            }
            catch { }
        }
        return Path.Combine(AppContext.BaseDirectory, "TouchCraftData", "config.json");
    }
}
