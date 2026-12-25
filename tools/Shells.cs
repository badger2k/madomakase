// Shells: what the bar's Terminal widget (MadoTerminal.qml) lists and opens: the WSL distributions that are installed, and the
// profiles of Windows Terminal (PowerShell, and the others).
//
//   MadomakaseHelper.exe --shells state               shells.json next to settings.json: the list
//   MadomakaseHelper.exe --shells open wsl <name>     a distribution, in its home folder
//   MadomakaseHelper.exe --shells open profile <id>   a profile of Windows Terminal
//   MadomakaseHelper.exe --shells admin <kind> <id>    the same with admin rights: Windows asks first
//   MadomakaseHelper.exe --shells popup              opens or closes the list, for a shortcut (Win+Shift+Enter)
//
// Distributions come from Windows' own list, as Windows Terminal keeps profiles of ones that are long gone, and some twice.
// Both are only read. Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

static class Shells
{
    sealed class Shell { public string Group, Kind, Id, Name, Program; public bool Default; }

    const string Wsl = "wsl", Profile = "profile", Lxss = @"Software\Microsoft\Windows\CurrentVersion\Lxss";
    static string System32(string file) { return Path.Combine(Environment.SystemDirectory, file); }

    public static int Command(string[] a)
    {
        if (a.Length == 0) return 2;
        if (a[0] == "state")
        {
            Json.WriteFile(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "shells.json"), new Dictionary<string, object> { { "shells", List().Select(s => (object)new Dictionary<string, object>
                { { "group", s.Group }, { "kind", s.Kind }, { "id", s.Id }, { "name", s.Name }, { "standard", s.Default } }).ToList() } });
            return 0;
        }
        if (a[0] == "popup")
        {
            // its icon can be off, the widget listens all the same (BarConfig.cs). Without a bar: the usual terminal
            if (!GlazeIpc.Running("yasb")) return Terminals.Command(new string[0]);
            WinKeyMask.Press(0x11, 0x10, 0x7D);                                // Ctrl+Shift+F14, see Launcher.cs
            return 0;
        }
        if (a[0] != "open" && a[0] != "admin" || a.Length < 3) return 2;
        Terminals.AsAdmin = a[0] == "admin";
        string id = string.Join(" ", a.Skip(2));
        var shell = List().FirstOrDefault(s => s.Kind == a[1] && s.Id == id);                 // only what is in the list gets onto a command line
        return shell == null ? 2 : Open(shell);
    }

    static int Open(Shell s)
    {
        try
        {
            // PowerShell's own profiles are nothing but the program, so they open in the terminal that was chosen; the others stay in Windows Terminal
            if (s.Kind == Wsl) Terminals.Open(s.Name, null, System32("wsl.exe"), "-d", s.Id, "--cd", "~");
            else if (s.Program != null && Terminals.Chosen && Terminals.Alacritty != null) Terminals.Open(s.Name, null, s.Program, "-NoLogo");
            else Terminals.Run("wt.exe", "-w new new-tab -p " + s.Id);
            return 0;
        }
        catch (System.ComponentModel.Win32Exception e) { if (e.NativeErrorCode == 1223) return 0; }      // "No" to Windows' question
        catch { }
        // without Windows Terminal: a window of its own
        try
        {
            string exe = s.Kind == Wsl ? System32("wsl.exe") : System32(@"WindowsPowerShell\v1.0\powershell.exe");
            Terminals.Run(exe, s.Kind == Wsl ? "-d " + LocalSend.Quote(s.Id) + " --cd ~" : "");
            return 0;
        }
        catch (System.ComponentModel.Win32Exception e) { if (e.NativeErrorCode == 1223) return 0; LayoutToast.Tell(s.Name, e.Message); return 1; }
        catch (Exception e) { LayoutToast.Tell(s.Name, e.Message); return 1; }
    }

    static List<Shell> List()
    {
        var all = new List<Shell>();
        try { all.AddRange(Distributions()); } catch { }
        try { all.AddRange(Profiles()); } catch { }
        if (all.All(s => s.Kind != Profile)) all.Add(new Shell { Group = "PowerShell", Kind = Profile, Id = "powershell", Name = "Windows PowerShell" });       // no Windows Terminal
        var order = new[] { "WSL", "PowerShell", "More" };
        return all.OrderBy(s => Array.IndexOf(order, s.Group)).ThenBy(s => !s.Default).ThenBy(s => s.Kind).ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static IEnumerable<Shell> Distributions()
    {
        using (var root = Registry.CurrentUser.OpenSubKey(Lxss))
        {
            if (root == null) yield break;
            string standard = root.GetValue("DefaultDistribution") as string;
            foreach (var key in root.GetSubKeyNames())
                using (var k = root.OpenSubKey(key))
                {
                    string name = k.GetValue("DistributionName") as string;
                    // 1: installed, not on its way in or out. Docker's own are no systems to work in
                    if (name == null || !Regex.IsMatch(name, @"\A[A-Za-z0-9][A-Za-z0-9._-]{0,80}\z") || !1.Equals(k.GetValue("State")) || name.StartsWith("docker-desktop", StringComparison.Ordinal)) continue;
                    yield return new Shell { Group = "WSL", Kind = Wsl, Id = name, Name = name, Default = key == standard };
                }
        }
    }

    static IEnumerable<Shell> Profiles()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string file = new[] { @"Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json", @"Packages\Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe\LocalState\settings.json", @"Microsoft\Windows Terminal\settings.json" }
            .Select(f => Path.Combine(local, f)).FirstOrDefault(File.Exists);
        if (file == null) return new Shell[0];
        var root = Json.Parse(Regex.Replace(File.ReadAllText(file, Encoding.UTF8), @"(?m)^\s*//.*$", ""));
        string standard = Json.Get(root, "defaultProfile") as string;
        var profiles = Json.Get(root, "profiles");
        var result = new List<Shell>();
        foreach (var p in Json.List(profiles is Dictionary<string, object> ? Json.Get(profiles, "list") : profiles))
        {
            string id = Json.Get(p, "guid") as string ?? "", name = Json.Get(p, "name") as string ?? "", source = Json.Get(p, "source") as string ?? "", line = Json.Get(p, "commandline") as string ?? "";
            if (name == "" || !Regex.IsMatch(id, @"\A\{[0-9A-Fa-f-]{36}\}\z") || Json.Bool(Json.Get(p, "hidden"), false)) continue;
            if (source.EndsWith("WSL", StringComparison.OrdinalIgnoreCase)) continue;                    // those are listed above
            string group = Regex.IsMatch(line, @"\bwsl(\.exe)?\b", RegexOptions.IgnoreCase) ? "WSL"
                : source == "Windows.Terminal.PowershellCore" || Regex.IsMatch(line, @"\b(powershell|pwsh)(\.exe)?\b", RegexOptions.IgnoreCase) ? "PowerShell" : "More";
            string program = source == "Windows.Terminal.PowershellCore" ? "pwsh.exe" : Regex.IsMatch(line, @"\A[^""]*\\powershell\.exe\z", RegexOptions.IgnoreCase) ? System32(@"WindowsPowerShell\v1.0\powershell.exe") : null;
            result.Add(new Shell { Group = group, Kind = Profile, Id = id, Name = name, Program = program, Default = group != "WSL" && id == standard });
        }
        return result;
    }
}
