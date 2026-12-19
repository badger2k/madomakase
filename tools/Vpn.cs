// Vpn: WireGuard tunnels for the bar's network popup (WinoNetwork.qml). Each command is a process of its own that ends by
// writing vpn.json next to settings.json, which the popup reads:
//   OmarchyHelper.exe --vpn state         which tunnels are on
//   OmarchyHelper.exe --vpn list          the same, after asking WireGuard for its tunnels again
//   OmarchyHelper.exe --vpn on:<name> | off:<name>
//   OmarchyHelper.exe --vpn setup         allow switching (one UAC prompt, see Set-VpnAccess.ps1)
// WireGuard for Windows keeps its tunnels where only administrators can read them, and a tunnel is switched by installing
// or removing a Windows service. The task that Set-VpnAccess.ps1 creates does both; this starts it. Whether a tunnel is on
// anybody may see: its service exists.
// Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

static class Vpn
{
    const string ServicePrefix = "WireGuardTunnel$";
    static readonly Regex Name = new Regex(@"^[a-zA-Z0-9_=+.-]{1,32}$");           // what WireGuard allows

    static string Programs { get { return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles); } }
    static string Sid { get { return System.Security.Principal.WindowsIdentity.GetCurrent().User.Value; } }
    static string Listed { get { return Path.Combine(Programs, "winomarchy", "vpn-" + Sid + ".json"); } }
    static string StateFile { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "vpn.json"); } }

    public static int Command(string what)
    {
        string error = "";
        try
        {
            if (what == "setup") { if (!Setup()) error = "Not set up: admin rights are needed"; }
            else if (what != "state")
            {
                string argument = what;
                int at = what.IndexOf(':');
                if (at > 0)
                {
                    string name = what.Substring(at + 1);
                    if (!Name.IsMatch(name)) return 2;
                    argument = what.Substring(0, at) + "." + Convert.ToBase64String(Encoding.ASCII.GetBytes(name)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                }
                error = Run(argument);
            }
        }
        catch (Exception e) { error = (e.InnerException ?? e).Message; }
        Write(error);
        return error == "" ? 0 : 1;
    }

    // ---------------------------------------------------------------- state
    static IEnumerable<string> Active()
    {
        using (var services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services"))
            foreach (var n in services.GetSubKeyNames().Where(n => n.StartsWith(ServicePrefix, StringComparison.OrdinalIgnoreCase)))
                using (var k = services.OpenSubKey(n))
                    if (k != null && Convert.ToInt32(k.GetValue("DeleteFlag", 0)) == 0) yield return n.Substring(ServicePrefix.Length);
    }

    static Dictionary<string, object> ReadList() { try { return File.Exists(Listed) ? Json.ReadFile(Listed) : null; } catch { return null; } }

    static void Write(string error)
    {
        var on = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try { on.UnionWith(Active()); } catch { }
        var names = Json.List(Json.Get(ReadList(), "tunnels")).OfType<string>().Union(on, StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase);
        var state = new Dictionary<string, object>
        {
            { "installed", File.Exists(Path.Combine(Programs, "WireGuard", "wireguard.exe")) },
            { "ready", Task() != null },
            { "error", error },
            { "at", DateTime.UtcNow.Ticks.ToString() },                  // tells the popup a new answer from the last one
            { "tunnels", names.Select(n => (object)new Dictionary<string, object> { { "name", n }, { "on", on.Contains(n) } }).ToList() },
        };
        for (int i = 0; i < 5; i++) try { Json.WriteFile(StateFile, state); return; } catch (IOException) { Thread.Sleep(30); }      // the bar is reading it
    }

    // ---------------------------------------------------------------- the task
    static object Call(object o, string member, BindingFlags kind, params object[] args) { return o.GetType().InvokeMember(member, kind, null, o, args); }

    static object Task()
    {
        try
        {
            var service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            Call(service, "Connect", BindingFlags.InvokeMethod);
            return Call(Call(service, "GetFolder", BindingFlags.InvokeMethod, "\\"), "GetTask", BindingFlags.InvokeMethod, "winomarchy-vpn-" + Sid);
        }
        catch { return null; }
    }

    // Starts it and waits for its end. Returns what went wrong, or "".
    static string Run(string argument)
    {
        var task = Task();
        if (task == null) return argument == "list" ? "" : "Not set up yet";
        string id = DateTime.UtcNow.Ticks.ToString();
        Call(task, "Run", BindingFlags.InvokeMethod, argument + "." + id);
        for (int i = 0; i < 300; i++)                                // half a minute
        {
            Thread.Sleep(100);
            var list = ReadList();
            if (Json.Get(list, "id") as string == id) return Json.Get(list, "error") as string ?? "";
        }
        return "WireGuard did not answer";
    }

    static bool Setup()
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "Set-VpnAccess.ps1") + "\" -Sid " + Sid)
            { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        try { using (var p = Process.Start(psi)) p.WaitForExit(60000); } catch (System.ComponentModel.Win32Exception) { }      // UAC declined
        if (Task() == null) return false;
        Run("list");
        return true;
    }
}
