// Health: is everything that belongs to madomakase there, running and answering? Settings > Health looks when the page is
// opened and with "Check again", never on its own. What is wrong gets a button that puts it right, where that is possible.
// Everything stays on this PC. "Copy report" is for a question on GitHub: it holds no names of the user, the PC or windows.
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Health
{
    // Detail: only for the report (English)
    public sealed class Result { public string Title, Text, Detail = "", Button; public bool Good; public System.Action Fix; }

    const string Again = "Run the setup again: your settings are kept";
    const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
    static string Link { get { return JustBar.Link; } }

    static string Local { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
    static string Helper { get { return Path.Combine(Sys.HelperDir, "MadomakaseHelper.exe"); } }

    public static List<Result> Look()
    {
        var list = new List<Result>();
        foreach (var check in new Func<Result>[] { LastUpdate, Manager, Bar, BarErrors, BarFiles, HelperRuns, Launcher, Autostart, SettingsFiles, Shortcuts, Programs, Command, Lock, Font, Port, Secure, WindowsUpdates.Check, Tasks, TaskServerRuns, PhonesHeard, Speech, Copies })
        {
            try { var r = check(); if (r != null) list.Add(r); }
            catch (Exception e) { list.Add(new Result { Title = check.Method.Name, Text = e.Message, Detail = e.GetType().Name }); }
        }
        // programs a widget on the bar cannot do without; the ones for other features have a list of their own on the page
        foreach (var each in Extras.Missing().Where(Extras.Needed))
        {
            var x = each;
            list.Add(new Result { Title = x.Name, Text = Extras.Why(x), Detail = "not installed", Button = x.Winget != null ? "Install" : "Open", Fix = () => Extras.Install(x) });
        }
        return list;
    }

    // only when there is something to say
    // connected to a server, but for a day it did not work
    static Result Tasks()
    {
        if (TaskSync.Load(HelperSettings.Load()) == null) return null;
        object s = null;
        try { s = Json.Get(Json.ReadFile(Path.Combine(Sys.HelperDir, "reminders.json")), "sync"); } catch { }
        string error = Json.Get(s, "error") as string ?? "";
        bool network = error == "The server does not answer";
        if (error == "" || network && TaskSync.Ms(DateTime.Now) - Json.Num(Json.Get(s, "at"), 0) < 24 * 3600000.0) return Ok("Tasks on other devices", "Connected", null);
        return Bad("Tasks on other devices", error, "Try again", () => { using (var p = Process.Start(new ProcessStartInfo(Helper, "--remind sync") { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit(60000); });
    }

    // the one that Settings > Sync Devices put on this PC
    static Result TaskServerRuns()
    {
        if (TaskServer.Installed == "") return null;
        return TaskServer.Answers ? Ok("Server for the tasks", "Runs", TaskServer.Installed) : Bad("Server for the tasks", "It does not answer, so your other devices do not reach the list", "Start again", TaskServer.Restart);
    }

    // the user's phones may ask the AI: does somebody listen?
    static Result PhonesHeard()
    {
        if (!Phones.On(HelperSettings.Load())) return null;
        bool heard = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == Phones.Port);
        return heard ? Ok("Phones ask the AI", "Runs", null) : Bad("Phones ask the AI", "Nobody answers them. Restart madomakase, or switch it off and on: Settings > AI", null, null);
    }

    // speaking is switched on: are its parts there?
    static Result Speech()
    {
        if (!VoiceSettings.On(HelperSettings.Load())) return null;
        return VoiceEngine.Ready ? Ok("Voice", "The speech recognition is there", VoiceSettings.KeysOf(HelperSettings.Load()).Name) : Bad("Voice", "The speech recognition is missing. Settings > Voice installs it again", null, null);
    }

    // the daily copy: a day without one can be a PC that was off
    static Result Copies()
    {
        string folder = CalendarBackup.Folder, day, error;
        if (folder == "" || TaskSync.Load(HelperSettings.Load()) == null) return null;
        CalendarBackup.State(out day, out error);
        DateTime last;
        bool old = !DateTime.TryParseExact(day, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out last) || (DateTime.Today - last).TotalDays > 2;
        return error == "" || !old ? Ok("Daily copy of tasks and calendar", "Made", folder) : Bad("Daily copy of tasks and calendar", error, "Try again", () => CalendarBackup.Now(folder));
    }

    static Result LastUpdate() { return Updates.Unfinished ? Bad("The last update was not finished", "Settings > Madomakase Updates > Install again puts it right; your settings are kept", null, null) : null; }

    static Result Ok(string title, string text, string detail) { return new Result { Title = title, Text = text, Detail = detail, Good = true }; }
    static Result Bad(string title, string text, string button, System.Action fix) { return new Result { Title = title, Text = text, Button = button, Fix = fix }; }

    static string Version(string process)
    {
        string v = "";
        foreach (var p in GlazeIpc.Mine(process)) { try { v = p.MainModule.FileVersionInfo.FileVersion; } catch { } p.Dispose(); }
        if (string.IsNullOrEmpty(v) && process == "glazewm")                        // it runs with more rights: only its file can be asked
            try { v = FileVersionInfo.GetVersionInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "glzr.io", "GlazeWM", "glazewm.exe")).FileVersion; } catch { }
        return v ?? "";
    }

    // ---------------------------------------------------------------- what runs
    static Result Manager()
    {
        const string title = "Window manager (GlazeWM)";
        if (JustBar.On) return null;
        if (!GlazeIpc.Running("glazewm")) return Bad(title, "Not running: no tiling and no shortcuts", "Start", () => Process.Start(new ProcessStartInfo(Helper, "--start") { UseShellExecute = false }));
        int n = GlazeIpc.Monitors().Count;
        if (n == 0) return Bad(title, "Running, but it does not answer. Sign out and back in", null, null);
        return Ok(title, "Runs and answers", Version("glazewm") + ", monitors: " + n);
    }

    static Result Bar()
    {
        const string title = "Bar (YASB)";
        if (!GlazeIpc.Running("yasb")) return Bad(title, "Not running", "Start", Sys.RestartBar);
        if (File.Exists(HelperSettings.LayoutFile))
        {
            bool none = BarConfig.NoCard(Json.ReadFile(HelperSettings.LayoutFile));
            if (!BarConfig.NoCardWritten(none)) return Bad(title, none ? "Still draws with the graphics card" : "Still draws without the graphics card", "Write again", delegate { BarConfig.WriteNoCard(none); Sys.StartBarAnew(); });
        }
        return Ok(title, "Runs", Version("yasb"));
    }

    // errors of madomakase's own widgets since the bar was started
    static Result BarErrors()
    {
        const string title = "Widgets of the bar";
        string file = Path.Combine(HelperSettings.BarDir, "yasb.log");
        if (!File.Exists(file)) return null;
        string text;
        using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            f.Seek(-Math.Min(f.Length, 1 << 20), SeekOrigin.End);                      // the last megabyte
            using (var r = new StreamReader(f, Encoding.UTF8)) text = r.ReadToEnd();
        }
        // The bar notes that it started or read the files anew after it did, so errors of that moment are just before that line.
        Func<string, DateTime> time = l => { DateTime t; return l.Length > 19 && DateTime.TryParseExact(l.Substring(0, 19), "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out t) ? t : DateTime.MinValue; };
        var lines = text.Split('\n');
        string last = lines.LastOrDefault(l => l.Contains(" YASB v") || Regex.IsMatch(l, @"\bBar \w+ reloaded\b"));
        if (last != null) text = string.Join("\n", lines.SkipWhile(l => time(l) < time(last).AddSeconds(-2)));
        var names = Regex.Matches(text, @"\b(Mado\w+)\.qml:\d+[^\r\n]*(Error|error|is not|Cannot|Unable|unavailable)").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
        return names.Count == 0 ? Ok(title, "No errors since the bar was started", "")
            : new Result { Title = title, Text = Lang.X("Errors in:") + " " + string.Join(", ", names), Detail = string.Join(", ", names), Button = "Restart bar", Fix = Sys.RestartBar };
    }

    static Result BarFiles()
    {
        const string title = "Files of the bar";
        if (!File.Exists(HelperSettings.LayoutFile)) return Bad(title, Again, null, null);
        var layout = Json.ReadFile(HelperSettings.LayoutFile);
        var hidden = Json.List(Json.Get(layout, "hidden")).OfType<string>().ToList();
        var missing = BarOrder.Parts.SelectMany(p => Json.List(Json.Get(layout, p)).OfType<string>()).Where(id => !hidden.Contains(id)).Select(BarConfig.Folder).Where(f => f != null)
            .Where(f => !File.Exists(Path.Combine(HelperSettings.BarDir, "widgets", f, f + ".qml"))).ToList();
        bool config = File.Exists(Path.Combine(HelperSettings.BarDir, "config.yaml"));
        if (missing.Count == 0 && config) return Ok(title, "Complete", "");
        // those written from Settings can be written again; the others come with the setup
        bool ours = missing.All(f => Regex.IsMatch(f, "^Mado(Time|Date|Tray|QuickLaunch|Spacer\\d+)$"));
        return new Result { Title = title, Text = ours ? "Something is missing" : Again, Detail = "missing: " + string.Join(", ", missing) + (config ? "" : " config.yaml"), Button = ours ? "Write again" : null, Fix = ours ? (System.Action)BarConfig.Write : null };
    }

    static Result HelperRuns()
    {
        const string title = "MadomakaseHelper";
        return GlazeIpc.Running("MadomakaseHelper") ? Ok(title, "Runs", "") : Bad(title, JustBar.On ? "Not running: no shortcuts and no reminders" : "Not running: no hover focus, layouts or Win key", "Start", SystemPage.StartHelper);
    }

    static Result Launcher()
    {
        const string title = "Launcher (Flow Launcher)";
        if (JustBar.On) return null;
        if (File.Exists(HelperSettings.LayoutFile) && BarConfig.QuickLaunch(Json.ReadFile(HelperSettings.LayoutFile))) return null;      // the bar's own is chosen
        string exe = Path.Combine(Local, "FlowLauncher", "Flow.Launcher.exe");
        string plugin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FlowLauncher", "Plugins", "madomakase");
        if (File.Exists(Path.Combine(plugin, "plugin.json")) && !File.Exists(Path.Combine(plugin, "Madomakase.Pages.dll"))) return new Result { Title = title, Text = "Its plugin for the pages of Settings is broken. " + Again, Detail = "missing: Madomakase.Pages.dll" };
        if (GlazeIpc.Running("Flow.Launcher")) return Ok(title, "Runs", Version("Flow.Launcher"));
        return File.Exists(exe) ? Bad(title, "Not running: Win+Space starts it", "Start", () => Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true })) : Bad(title, "Not installed. " + Again, null, null);
    }

    // the sandbox of the AI widget, only when it is wanted (AiSandbox.cs): once it was ready, there are no answers without it
    static Result Secure()
    {
        var s = HelperSettings.Load();
        var rules = AiSandbox.Load(s);
        string server = Ai.Server(s), title = server != "" ? "Your server for the AI widget" : "The sandbox of the AI widget";
        if (Ai.Off || server == "" && !rules.On) return null;
        Func<string, Result> bad = text => Bad(title, text, "Open", () => Process.Start(new ProcessStartInfo(Path.Combine(Sys.HelperDir, "MadomakaseSettings.exe"), "--page ai") { UseShellExecute = false }));
        if (server != "") { string wrong = AiServer.Wrong(); return wrong == null ? Ok(title, "Answers", "") : bad(wrong); }
        if (rules.Made && Ai.Tool("sbx") == null) return bad("Docker Sandbox is no longer on this PC, so the widget answers without it");
        string said;
        var step = AiSandbox.Next(rules, AiSandbox.Agent(AiSandbox.Who(s)), out said);
        if (step == AiSandbox.Step.Done || step == AiSandbox.Step.Sandbox) return Ok(title, "Ready", "step " + step);
        return bad((rules.Made ? Lang.X("Something is missing, so the AI widget does not answer") : Lang.X("It is not set up yet, so the widget answers without it")) + (said == "" ? "" : ": " + said));
    }
    // ---------------------------------------------------------------- the next sign-in
    static Result Autostart()
    {
        const string title = "Starts with Windows";
        if (!File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), Link))) return Bad(title, "The entry is missing. " + Again, null, null);
        // switched off in Task Manager > Startup apps: the first byte is odd
        using (var k = Registry.CurrentUser.OpenSubKey(Approved))
        {
            var v = k == null ? null : k.GetValue(Link) as byte[];
            if (v != null && v.Length > 0 && (v[0] & 1) == 1)
                return Bad(title, "Switched off in Windows' Task Manager", "Switch on", delegate { using (var w = Registry.CurrentUser.OpenSubKey(Approved, true)) w.DeleteValue(Link, false); });
        }
        return Ok(title, "Yes", "");
    }

    // ---------------------------------------------------------------- files
    static Result SettingsFiles()
    {
        const string title = "Settings files";
        var broken = new List<string>();
        foreach (var f in new[] { HelperSettings.FilePath, HelperSettings.LayoutFile, HelperSettings.Palette, Path.Combine(Sys.ThemeDir, "themes.json") })
            try { if (File.Exists(f)) Json.Parse(File.ReadAllText(f, Encoding.UTF8)); } catch (Exception) { broken.Add(Path.GetFileName(f)); }
        if (broken.Count == 0) return Ok(title, "Readable", "");
        return new Result { Title = title, Text = Lang.X("Not readable:") + " " + string.Join(", ", broken) + ". " + Lang.X("Older ones are in the folder .madomakase-backup"), Detail = string.Join(", ", broken) };
    }

    // GlazeWM starts the bar and the helper, and has the shortcuts
    static Result Shortcuts()
    {
        if (JustBar.On) return Keys();
        const string title = "GlazeWM configuration";
        if (!File.Exists(HelperSettings.GlazeConfig)) return Bad(title, Again, null, null);
        string text = File.ReadAllText(HelperSettings.GlazeConfig);
        var lines = text.Split('\n').Where(l => !l.TrimStart().StartsWith("#")).ToList();
        if (!lines.Any(l => l.Contains("shell-exec") && l.Contains("MadomakaseHelper.exe"))) return Bad(title, "It does not start MadomakaseHelper. " + Again, null, null);
        if (!lines.Any(l => Regex.IsMatch(l, @"shell-exec.*\byasb", RegexOptions.IgnoreCase) && !l.Contains("taskkill"))) return Bad(title, "It does not start the bar. " + Again, null, null);
        return Ok(title, "Starts the bar and MadomakaseHelper", "shortcuts: " + lines.Count(l => l.TrimStart().StartsWith("- commands:")));
    }

    // the helper has the shortcuts: another program may hold some of them (BarKeys.cs)
    static Result Keys()
    {
        const string title = "Shortcuts";
        if (!File.Exists(HelperSettings.GlazeConfig)) return Bad(title, Again, null, null);
        int n = Keybinds.Load().Count;
        return n == 0 ? Bad(title, "There are none", null, null) : Ok(title, "Readable", "shortcuts: " + n);
    }

    static Result Programs()
    {
        const string title = "Programs of madomakase";
        var missing = new[] { Helper, Path.Combine(Sys.HelperDir, "VirtToggle.exe"), Path.Combine(Sys.HelperDir, "bin", "mado.exe"), Path.Combine(Sys.HelperDir, "Set-LockKey.ps1"), Path.Combine(Sys.HelperDir, "Set-VpnAccess.ps1"), Path.Combine(Sys.HelperDir, "Set-PortGuard.ps1"), Path.Combine(Sys.HelperDir, "Set-ShellProfile.ps1"),
            Path.Combine(Sys.ThemeDir, "MadomakaseThemes.exe"), Path.Combine(Sys.ThemeDir, "Set-MadomakaseTheme.ps1") }.Where(f => !File.Exists(f) && !(JustBar.On && f.StartsWith(Sys.ThemeDir))).Select(Path.GetFileName).ToList();
        return missing.Count == 0 ? Ok(title, "Complete", Updates.Installed) : new Result { Title = title, Text = Again, Detail = "missing: " + string.Join(", ", missing) };
    }

    // tools/Mado.cs. Only when there is something to say
    static Result Command()
    {
        string dir = Path.Combine(Sys.HelperDir, "bin");
        if (!File.Exists(Path.Combine(dir, "mado.exe"))) return null;         // said by Programs
        using (var k = Registry.CurrentUser.OpenSubKey("Environment"))
            return ((k == null ? null : k.GetValue("Path") as string) ?? "").Split(';').Any(p => string.Equals(p.Trim('"', ' ').TrimEnd('\\'), dir, StringComparison.OrdinalIgnoreCase)) ? null
                : Bad("The command mado", "It is not in your Path: terminals do not find it. " + Again, null, null);
    }

    // Up to 0.8.7 Win+L switched the layouts, and Windows was forbidden to lock for that. An update ends it, if the admin rights
    // were given. Only when there is something to say
    static Result Lock()
    {
        return !PowerActions.Forbidden ? null : Bad("Locking the PC", "Windows may not lock this PC, also not when the lid is closed. madomakase 0.8.7 and older set it so, for Win+L", "Allow it",
            delegate { Elevated.Run(Path.Combine(Sys.HelperDir, "Set-LockKey.ps1"), ""); });
    }

    static Result Font()
    {
        const string title = "Font of the bar";
        var chosen = Json.Get(HelperSettings.Load(), Fonts.Key) as string;
        if (chosen != null && !Fonts.Installed(chosen)) return Bad(title, "The font you chose is gone. Choose one in Settings > Themes", null, null);
        return Fonts.Installed(Fonts.Standard) ? Ok(title, "Installed", chosen ?? "") : Bad(title, Lang.X("JetBrainsMono Nerd Font is missing: icons show as boxes.") + " " + Lang.X(Again), null, null);
    }

    // Web browsers have no business on the port that controls GlazeWM: Set-PortGuard.ps1 says why, keeps the list of the ones
    // that are blocked, and finds them in the same way
    static Result Port()
    {
        if (JustBar.On) return null;
        const string title = "GlazeWM's port and web browsers", clients = @"Software\Clients\StartMenuInternet";
        var blocked = new string[0];
        foreach (string key in new[] { @"SOFTWARE\winomarchy", @"SOFTWARE\madomakase" })              // the first is the old name
            using (var k = Registry.LocalMachine.OpenSubKey(key)) if (k != null) blocked = k.GetValue("PortGuard") as string[] ?? blocked;
        var open = new List<string>();
        foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
            using (var all = root.OpenSubKey(clients))
                foreach (var name in all == null ? new string[0] : all.GetSubKeyNames())
                    using (var browser = all.OpenSubKey(name))
                    using (var command = browser.OpenSubKey(@"shell\open\command"))
                    {
                        var m = Regex.Match(command == null ? "" : command.GetValue("") as string ?? "", "\\A\"?([A-Za-z]:\\\\[^\"<>|*?]+?\\.exe)", RegexOptions.IgnoreCase);
                        if (m.Success && File.Exists(m.Groups[1].Value) && !blocked.Contains(m.Groups[1].Value, StringComparer.OrdinalIgnoreCase)) open.Add(browser.GetValue("") as string ?? name);
                    }
        return open.Count == 0 ? Ok(title, "Web pages cannot control GlazeWM", "blocked: " + blocked.Length)
            : Bad(title, string.Format(Lang.X("A web page in {0} could start programs if you allow it access to this device"), string.Join(", ", open.Distinct())), "Block",
                delegate { if (!Elevated.Run(Path.Combine(Sys.HelperDir, "Set-PortGuard.ps1"), "")) throw new InvalidOperationException(Lang.X("Admin rights were declined")); });
    }

    // ---------------------------------------------------------------- errors
    // What was written down (ErrorLog.cs), and what the bar, GlazeWM and Windows noted about our programs. "": nothing.
    // The logs of the others hold names of windows and files: only what is needed is taken from them, never whole lines.
    public static string Errors()
    {
        var sb = new StringBuilder();
        System.Action<string, List<string>> part = (title, list) => { if (list.Count > 0) sb.Append((sb.Length > 0 ? "\r\n" : "") + title + "\r\n" + string.Join("\r\n", list) + "\r\n"); };
        foreach (var each in new[] {
            Tuple.Create("madomakase", (Func<List<string>>)(() => { var all = ErrorLog.Entries(); all.Reverse(); return all.Take(20).ToList(); })),
            Tuple.Create("Crashes noted by Windows", (Func<List<string>>)Crashes), Tuple.Create("Bar", (Func<List<string>>)BarLog), Tuple.Create("GlazeWM", (Func<List<string>>)GlazeLog) })
            try { part(each.Item1 + ":", each.Item2()); } catch (Exception e) { part(each.Item1 + ":", new List<string> { "not readable, " + e.GetType().Name }); }
        return sb.ToString().TrimEnd();
    }

    static List<string> Crashes()
    {
        var list = new List<string>();
        string query = "*[System[Provider[@Name='Application Error' or @Name='Application Hang'] and (EventID=1000 or EventID=1002) and TimeCreated[timediff(@SystemTime) <= 2592000000]]]";
        using (var reader = new System.Diagnostics.Eventing.Reader.EventLogReader(new System.Diagnostics.Eventing.Reader.EventLogQuery("Application", System.Diagnostics.Eventing.Reader.PathType.LogName, query) { ReverseDirection = true }))
            for (int i = 0; i < 500 && list.Count < 10; i++)
                using (var e = reader.ReadEvent())
                {
                    if (e == null) break;
                    var p = e.Properties.Select(x => Convert.ToString(x.Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();
                    if (p.Count < 2 || !Regex.IsMatch(p[0], @"^(glazewm|yasb|MadomakaseHelper|MadomakaseSettings|MadomakaseThemes)\.exe$", RegexOptions.IgnoreCase)) continue;
                    list.Add((e.TimeCreated ?? DateTime.MinValue).ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) + "  " + p[0] + " " + p[1] + (e.Id == 1002 ? "  did not answer any more" : p.Count > 7 ? "  crashed in " + Path.GetFileName(p[3]) + " " + p[4] + ", code " + p[6] + ", offset " + p[7] : "  crashed"));
                }
        return list;
    }

    static string Tail(string file)
    {
        if (!File.Exists(file)) return "";
        using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            f.Seek(-Math.Min(f.Length, 1 << 20), SeekOrigin.End);
            using (var r = new StreamReader(f, Encoding.UTF8)) return r.ReadToEnd();
        }
    }

    static List<string> Counted(IEnumerable<string> lines) { return lines.GroupBy(x => x).Select(g => "  " + g.Key + (g.Count() > 1 ? "  (" + g.Count() + " times)" : "")).Reverse().Take(15).ToList(); }

    // of our widgets the error in the code, of YASB itself only the place
    static List<string> BarLog()
    {
        string text = Tail(Path.Combine(HelperSettings.BarDir, "yasb.log"));
        var found = Regex.Matches(text, @"\b(Mado\w+\.qml:\d+)[^\r\n]*?((?:TypeError|ReferenceError|RangeError|SyntaxError|Error): |Unable to assign |Cannot |Binding loop )([^\r\n]*)|^[\d-]{10} [\d:,]+ \[(?:ERROR|CRITICAL)\] \[[^\]\r\n]*\] \[([\w/.-]+:\d+)\]", RegexOptions.Multiline).Cast<Match>();
        return Counted(found.Select(m => m.Groups[4].Success ? "YASB, error at " + m.Groups[4].Value
            // names in quotes are those of a variable here, if they look like one
            : m.Groups[1].Value + " " + m.Groups[2].Value + ErrorLog.Clean(Regex.Replace(m.Groups[3].Value, @"(property|method|of object|function) ['""]([A-Za-z_]\w{0,40})['""]", "$1 $2"))));
    }

    static List<string> GlazeLog()
    {
        if (JustBar.On) return new List<string>();
        string text = Regex.Replace(Tail(Path.Combine(Path.GetDirectoryName(HelperSettings.GlazeConfig), "errors.log")), @"\x1b\[[0-9;]*m", "");
        return Counted(Regex.Matches(text, @"\b(?:ERROR|WARN) ([^\r\n]*)").Cast<Match>().Select(m => ErrorLog.Clean(m.Groups[1].Value)));
    }

    // ---------------------------------------------------------------- the report
    public static string Report(List<Result> list)
    {
        var sb = new StringBuilder("madomakase " + Updates.Installed + (JustBar.On ? ", just features and bar" : "") + ", Windows build " + Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild", "?") + "\r\n");        // Environment.OSVersion says Windows 8 here
        foreach (var r in list) sb.Append((r.Good ? "ok       " : "PROBLEM  ") + r.Title + (r.Detail == "" ? "" : ": " + r.Detail) + (r.Good || r.Detail != "" ? "" : ": " + r.Text) + "\r\n");
        sb.Append("optional, not installed: " + string.Join(", ", Extras.Missing().Where(x => !Extras.Needed(x)).Select(x => x.Name)) + "\r\n");
        // an error text may hold a path with the user's name
        return Regex.Replace(sb.ToString(), Regex.Escape(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), "~", RegexOptions.IgnoreCase);
    }
}

// Settings > Health
sealed class HealthPage : Page
{
    List<Health.Result> last;
    List<Extras.Extra> extras;
    bool looking;

    public HealthPage() : base("health", "Health", "Is everything of madomakase there and running? Looked up when you open this page.") { }

    protected override void Build() { }
    public override void Shown() { Look(); }

    void Look()
    {
        if (looking) return;
        looking = true;
        if (last == null) { Body.Clear(); Body.Add(new Note("Checking...", 1), 0); }
        ThreadPool.QueueUserWorkItem(delegate
        {
            var found = Health.Look();
            var more = Extras.Missing().Where(x => !Extras.Needed(x)).ToList();
            try { BeginInvoke((System.Action)delegate { looking = false; last = found; extras = more; Render(); }); } catch { looking = false; }
        });
    }

    void Render()
    {
        Body.SuspendLayout();
        Body.Clear();
        int bad = last.Count(r => !r.Good);
        var again = new Btn("Check again", false) { Width = Theme.Px(130) };
        again.Pressed += delegate { Say("Checking..."); Look(); };
        var copy = new Btn("Copy report", false) { Width = Theme.Px(130) };
        copy.Pressed += delegate { try { Clipboard.SetText(Health.Report(last)); Say("Report copied"); } catch (Exception e) { Fail(e.Message); } };
        Body.Add(new Row(bad == 0 ? "Everything is fine" : bad == 1 ? "1 problem" : string.Format(Lang.X("{0} problems"), bad), "The report has versions and results, no personal data", copy, again), Theme.Px(8));
        AddRows(last.Where(x => !x.Good));
        int errors = 0;
        try { errors = ErrorLog.Entries().Count; } catch { }
        if (errors > 0)
        {
            var look = new Btn("Show", false) { Width = Theme.Px(130) };
            look.Pressed += delegate { var m = FindForm() as MainForm; if (m != null) m.Go("feedback", null); };
            Body.Add(new Row(errors == 1 ? "1 error was written down" : string.Format(Lang.X("{0} errors were written down"), errors), "In the last 30 days. If something does not work: Settings > Feedback", look), 0);
        }
        if (extras.Count > 0)
        {
            var more = new Btn("Show", false) { Width = Theme.Px(130) };
            more.Pressed += delegate { var m = FindForm() as MainForm; if (m != null) m.Go("software", extras[0].Id == "everything" ? "Everything in Flow Launcher" : extras[0].Name); };
            Body.Add(new Row("Programs for more features", string.Format(Lang.X("Not installed, and only needed for some features: {0}"), string.Join(", ", extras.Select(x => x.Name))), more), 0);
        }
        AddRows(last.Where(x => x.Good));
        Body.ResumeLayout();
        Body.Restack();
    }

    void AddRows(IEnumerable<Health.Result> list)
    {
        foreach (var r in list)
        {
            var it = r;
            var mark = new Mark(r.Good);
            if (r.Fix == null) { Body.Add(new Row(r.Title, r.Text, mark), 0); continue; }
            var fix = new Btn(r.Button, true) { Width = Theme.Px(130) };
            fix.Pressed += delegate { Repair(it); };
            Body.Add(new Row(r.Title, r.Text, fix, mark), 0);
        }
    }

    void Repair(Health.Result r)
    {
        Say(r.Button == "Install" ? "Installing. Windows may ask for admin rights" : "One moment...");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = null;
            try { r.Fix(); Thread.Sleep(4000); } catch (Exception e) { error = e.Message; }      // a program needs a moment to be there
            try { BeginInvoke((System.Action)delegate { if (error != null) Fail(error); else Say("Checked again"); Look(); }); } catch { }
        });
    }

    // a tick, or an exclamation mark
    sealed class Mark : Ctl
    {
        readonly bool good;
        public Mark(bool good) { this.good = good; Width = Height = Theme.Px(24); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(BackColor);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var p = new Pen(good ? Theme.Accent : Theme.Red, (float)Theme.Px(2)))
                if (good) g.DrawLines(p, new[] { new PointF(Width * 0.25f, Height * 0.52f), new PointF(Width * 0.43f, Height * 0.70f), new PointF(Width * 0.76f, Height * 0.32f) });
                else { g.DrawLine(p, Width / 2f, Height * 0.22f, Width / 2f, Height * 0.60f); g.DrawLine(p, Width / 2f, Height * 0.70f, Width / 2f, Height * 0.80f); }
        }
    }
}
