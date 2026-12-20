namespace TouchCraft;

public static class Log
{
    private static readonly object Gate = new object();

    public static string DirectoryPath { get; private set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TouchCraft");

    public static string FilePath { get; private set; } = Path.Combine(DirectoryPath, "touchcraft.log");

    /// <summary>Put the log next to the active config file (so custom --config runs keep logs with them).</summary>
    public static void Configure(string logFile)
    {
        if (string.IsNullOrWhiteSpace(logFile)) return;
        FilePath = Path.GetFullPath(logFile);
        DirectoryPath = Path.GetDirectoryName(FilePath) ?? ".";
    }

    public static void Init()
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            var fi = new FileInfo(FilePath);
            if (fi.Exists && fi.Length > 1024 * 1024) File.Move(FilePath, FilePath + ".old", true);
        }
        catch { }
    }

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(DirectoryPath);
                File.AppendAllText(FilePath, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + message + Environment.NewLine);
            }
        }
        catch { }
    }
}
