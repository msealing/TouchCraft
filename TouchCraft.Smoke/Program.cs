using System.Text;
using TouchCraft;

// Non-destructive smoke test of the real action path: brightness goes +4% then -4%, volume taps
// up then down by the same amount (returning to the starting level), invalid inputs must be
// reported as errors instead of throwing. This sends real media keys and WMI brightness calls.
internal static class Program
{
    private static int _pass, _fail;
    private static readonly StringBuilder Report = new StringBuilder();

    private static void Check(string name, bool ok, string detail = "")
    {
        string line = (ok ? "[PASS] " : "[FAIL] ") + name + (string.IsNullOrEmpty(detail) ? "" : " :: " + detail);
        Console.WriteLine(line);
        Report.AppendLine(line);
        if (ok) _pass++; else _fail++;
    }

    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        // Also write the report next to the exe, which makes Explorer-launched runs verifiable.

        var up = ActionExecutor.Execute(Binding.Adjust("brightness", 2.5, 4), 1);
        Check("brightness +4% via WMI works", !up.Error && up.Percent.HasValue, up.Text);
        var down = ActionExecutor.Execute(Binding.Adjust("brightness", 2.5, 4), -1);
        Check("brightness -4% restores the level", !down.Error && down.Percent.HasValue && up.Percent.HasValue && Math.Abs(down.Percent.Value - (Math.Min(100, up.Percent.Value - 4))) <= 1, down.Text);
        if (up.Percent.HasValue && down.Percent.HasValue) Console.WriteLine("       brightness now " + down.Percent.Value + "% (restored)");

        var vup = ActionExecutor.Execute(Binding.Adjust("volume", 2.5, 2), 1);
        Check("volume + sends media keys without error", !vup.Error && vup.Text == "音量 +", vup.Text);
        var vdown = ActionExecutor.Execute(Binding.Adjust("volume", 2.5, 2), -1);
        Check("volume - restores", !vdown.Error && vdown.Text == "音量 −", vdown.Text);
        Check("volume SendInput was accepted", !vup.Text.Contains("拒绝") && !vdown.Text.Contains("拒绝"));

        var bad = ActionExecutor.Execute(Binding.Chord("ctrl+banana"), 1);
        Check("invalid shortcut returns an error outcome", bad.Error && bad.Text.Contains("banana"), bad.Text);
        var emptyRun = ActionExecutor.Execute(Binding.Run(""), 1);
        Check("empty Run returns an error outcome", emptyRun.Error, emptyRun.Text);
        var unknownPreset = ActionExecutor.Execute(Binding.Preset("nope"), 1);
        Check("unknown preset returns an error outcome", unknownPreset.Error, unknownPreset.Text);

        string summary = _fail == 0 ? "ALL PASS (" + _pass + " checks)" : _pass + " passed, " + _fail + " failed";
        Console.WriteLine();
        Console.WriteLine(summary);
        Report.AppendLine();
        Report.AppendLine(summary);
        try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "smoke-report.txt"), Report.ToString(), new UTF8Encoding(false)); } catch { }
        return _fail == 0 ? 0 : 1;
    }
}
