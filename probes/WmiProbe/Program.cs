using System.Management;
using Microsoft.Management.Infrastructure;
using Microsoft.Management.Infrastructure.Options;

foreach (var scope in new[] { @"root\WMI", @"\\.\root\WMI", "root/WMI", @"root\wmi" })
{
    Console.WriteLine("=== scope: " + scope);
    try
    {
        using var s = new ManagementObjectSearcher(scope, "SELECT CurrentBrightness, Active, InstanceName FROM WmiMonitorBrightness WHERE Active=TRUE");
        foreach (ManagementBaseObject m in s.Get())
            Console.WriteLine("  brightness: " + m["CurrentBrightness"] + " active=" + m["Active"] + " " + m["InstanceName"]);
    }
    catch (Exception ex) { Console.WriteLine("  read ERR " + ex.GetType().Name + ": " + ex.Message); }

    try
    {
        using var s = new ManagementObjectSearcher(scope, "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE");
        int n = 0;
        foreach (ManagementBaseObject item in s.Get())
        {
            n++;
            var mo = (ManagementObject)item;
            Console.WriteLine("  methods item: " + item["InstanceName"]);
            var mp = mo.GetMethodParameters("WmiSetBrightness");
            Console.WriteLine("  args keys: " + string.Join(",", mp.Properties.Cast<PropertyData>().Select(p => p.Name + ":" + p.Type)));
        }
        Console.WriteLine("  methods count=" + n);
    }
    catch (Exception ex) { Console.WriteLine("  methods ERR " + ex.GetType().Name + ": " + ex.Message); }
    break;
}

try
{
    using var s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE");
    foreach (ManagementBaseObject item in s.Get())
    {
        var mo = (ManagementObject)item;
        var mp = mo.GetMethodParameters("WmiSetBrightness");
        mp["Timeout"] = (uint)1;
        mp["Brightness"] = (byte)80;
        var result = mo.InvokeMethod("WmiSetBrightness", mp, null);
        Console.WriteLine("invoke result: " + (result == null ? "null" : string.Join(",", result.Properties.Cast<PropertyData>().Select(p => p.Name + "=" + p.Value))));
    }
    using var r2 = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
    foreach (ManagementBaseObject m in r2.Get()) Console.WriteLine("after invoke: " + m["CurrentBrightness"]);
}
catch (Exception ex) { Console.WriteLine("invoke ERR " + ex.GetType().FullName + ": " + ex.Message + "\n" + ex.StackTrace); }

try
{
    var scope = new ManagementScope(@"\\.\root\WMI");
    scope.Options.Impersonation = ImpersonationLevel.Impersonate;
    scope.Options.EnablePrivileges = true;
    scope.Options.Authentication = AuthenticationLevel.PacketPrivacy;
    scope.Connect();
    using var s = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"));
    foreach (ManagementBaseObject item in s.Get())
    {
        var mo = (ManagementObject)item;
        var mp = mo.GetMethodParameters("WmiSetBrightness");
        mp["Timeout"] = (uint)1;
        mp["Brightness"] = (byte)80;
        var result = mo.InvokeMethod("WmiSetBrightness", mp, null);
        Console.WriteLine("scoped invoke result: " + (result == null ? "null" : string.Join(",", result.Properties.Cast<PropertyData>().Select(p => p.Name + "=" + p.Value))));
    }
}
catch (Exception ex) { Console.WriteLine("scoped invoke ERR " + ex.GetType().FullName + ": " + ex.Message); }

try
{
    using var session = CimSession.Create(null);
    var insts = session.QueryInstances(@"root\wmi", "WQL", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE");
    foreach (CimInstance ci in insts) Console.WriteLine("MMI current: " + ci.CimInstanceProperties["CurrentBrightness"]?.Value);
    var methods = session.QueryInstances(@"root\wmi", "WQL", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE");
    foreach (CimInstance ci in methods)
    {
        var mp = new CimMethodParametersCollection
        {
            CimMethodParameter.Create("Timeout", (uint)1, Microsoft.Management.Infrastructure.CimType.UInt32, CimFlags.In),
            CimMethodParameter.Create("Brightness", (byte)80, Microsoft.Management.Infrastructure.CimType.UInt8, CimFlags.In),
        };
        var res = session.InvokeMethod(@"root\wmi", ci, "WmiSetBrightness", mp);
        Console.WriteLine("MMI invoke return: " + (res.ReturnValue == null ? "null" : res.ReturnValue.ToString()));
    }
}
catch (Exception ex) { Console.WriteLine("MMI ERR " + ex.GetType().FullName + ": " + ex.Message); }
