// Updates: is there a newer winomarchy? The helper asks GitHub once a day and says so once per version, in a notice like the
// one for layouts; Settings > Updates shows the rest and installs it (settings.json "update_check": false: never asks by
// itself). What is known is in update.json next to settings.json.
//
// "I'm feeling brave" (settings.json "update_channel": "dev") follows the dev branch instead: its newest commit, installed
// from GitHub's archive of exactly that commit with the normal installer, as version "<release>-dev.<commit>". Switched
// off again, the newest release is offered to go back.
// Shared by OmarchyHelper and OmarchySettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

public static class Updates
{
    public const string Repository = "badger2k/winomarchy", Key = "update_check", Program = "winomarchy-setup.exe", ChannelKey = "update_channel";

    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    public static string StateFile { get { return Path.Combine(Folder, "update.json"); } }

    // the installer leaves its number; before 0.6.2 only in Installed apps
    public static string Installed
    {
        get
        {
            try { string f = Path.Combine(Folder, "VERSION"); if (File.Exists(f)) return File.ReadAllText(f).Trim(); } catch { }
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\winomarchy")) return k == null ? "" : k.GetValue("DisplayVersion") as string ?? ""; }
            catch { return ""; }
        }
    }

    public static Dictionary<string, object> State()
    {
        try { if (File.Exists(StateFile)) return Json.ReadFile(StateFile) ?? new Dictionary<string, object>(); } catch { }
        return new Dictionary<string, object>();
    }

    static string Text(string key) { return Json.Get(State(), key) as string ?? ""; }
    static void Set(Action<Dictionary<string, object>> change) { var s = State(); change(s); Json.WriteFile(StateFile, s); }

    public static string Latest { get { return Text("latest"); } }
    public static string Notes { get { return Text("notes"); } }
    public static string Page { get { return Text("page"); } }
    public static bool Brave { get { return Json.Get(HelperSettings.Load(), ChannelKey) as string == "dev"; } }
    public static bool OnDev { get { return Installed.Contains("-dev."); } }
    static string InstalledCommit { get { string v = Installed; int i = v.IndexOf("-dev.", StringComparison.Ordinal); return i < 0 ? "" : v.Substring(i + 5); } }
    public static string DevCommit { get { return Text("dev_sha"); } }
    public static string DevDate { get { return Text("dev_date"); } }
    public static List<string> DevChanges { get { return Json.List(Json.Get(State(), "dev_changes")).OfType<string>().ToList(); } }

    // brave: a newer commit on dev; else a newer release, or the release to go back to from dev
    public static bool Available
    {
        get
        {
            if (Brave) return DevCommit.Length == 40 && (OnDev ? InstalledCommit.Length < 7 || !DevCommit.StartsWith(InstalledCommit, StringComparison.OrdinalIgnoreCase) : Json.Int(Json.Get(State(), "dev_ahead"), -1) != 0);
            if (OnDev) return Latest != "";
            return GitHubRelease.Newer(Latest, Installed);
        }
    }

    public static DateTime? Checked
    {
        get { DateTime t; return DateTime.TryParse(Text("checked"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t) ? t : (DateTime?)null; }
    }

    // asks GitHub now; throws when that does not work
    public static void Check()
    {
        var r = GitHubRelease.Latest(Repository);
        Set(s => { s["latest"] = r.Version; s["notes"] = r.Notes; s["page"] = r.Page; s["checked"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture); });
        if (Brave) CheckDev();
    }

    // the newest commit on dev, and the changes since the installed one (or the installed release)
    static void CheckDev()
    {
        var c = GitHubRelease.Get("https://api.github.com/repos/" + Repository + "/commits/dev");
        string sha = Json.Get(c, "sha") as string ?? "";
        if (!System.Text.RegularExpressions.Regex.IsMatch(sha, "^[0-9a-f]{40}$")) throw new InvalidDataException("GitHub's answer has no commit");
        var commit = Json.Get(c, "commit");
        var changes = new List<object>();
        int ahead = -1;                                              // not known
        string from = OnDev ? InstalledCommit : "v" + Installed;
        try
        {
            var d = GitHubRelease.Get("https://api.github.com/repos/" + Repository + "/compare/" + Uri.EscapeDataString(from) + "..." + sha);
            ahead = Json.Int(Json.Get(d, "ahead_by"), -1);
            changes = Json.List(Json.Get(d, "commits")).Select(x => (object)First(Json.Get(Json.Get(x, "commit"), "message") as string)).Reverse().Take(30).ToList();
        }
        catch { changes.Add(First(Json.Get(commit, "message") as string)); }      // the one before is not known there
        Set(s => { s["dev_sha"] = sha; s["dev_date"] = Json.Get(Json.Get(commit, "committer"), "date") as string ?? ""; s["dev_changes"] = changes; s["dev_ahead"] = ahead; });
    }

    static string First(string message) { return (message ?? "").Replace("\r", "").Split('\n')[0].Trim(); }

    // Downloads exactly the newest commit on dev and writes the script that installs it. Returns the script.
    public static string FetchDev(Action<long> progress)
    {
        string sha = DevCommit;
        if (sha.Length != 40) throw new InvalidDataException("dev was not checked yet");
        string folder = Path.Combine(Path.GetTempPath(), "winomarchy-update", "dev-" + sha.Substring(0, 7));
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        GitHubRelease.Save("https://api.github.com/repos/" + Repository + "/zipball/" + sha, Path.Combine(folder, "dev.zip"), 60L << 20, progress);
        string script = Path.Combine(folder, "install-dev.ps1");
        File.WriteAllText(script, string.Join("\r\n", new[]
        {
            "# installs winomarchy from the dev branch, commit " + sha + " (Settings > Updates, I'm feeling brave)",
            "$ErrorActionPreference = 'Stop'",
            "$host.UI.RawUI.WindowTitle = 'winomarchy dev " + sha.Substring(0, 7) + "'",
            "try {",
            "    Add-Type -AssemblyName System.IO.Compression.FileSystem      # not Expand-Archive: PowerShell 7's version of it can be found first",
            "    [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $PSScriptRoot 'dev.zip'), (Join-Path $PSScriptRoot 'src'))",
            "    $root = (Get-ChildItem (Join-Path $PSScriptRoot 'src') -Directory | Select-Object -First 1).FullName",
            "    if (-not (Test-Path (Join-Path $root 'setup\\Common.ps1'))) { throw 'the archive does not look like winomarchy' }",
            "    $version = ([IO.File]::ReadAllText((Join-Path $root 'VERSION'))).Trim() + '-dev." + sha.Substring(0, 7) + "'",
            "    [IO.File]::WriteAllText((Join-Path $root 'VERSION'), $version)",
            "    & (Join-Path $root 'install.ps1') -Quiet",
            "    $failed = $LASTEXITCODE -ne 0",
            "} catch { Write-Host $_.Exception.Message -ForegroundColor Red; $failed = $true }",
            "if ($failed) { Read-Host 'It did not work. Press Enter to close this window' }",
            ""
        }), new System.Text.UTF8Encoding(true));
        return script;
    }

    // Downloads the setup program of the newest release. Returns where it is.
    public static string Fetch(Action<int> progress)
    {
        var a = GitHubRelease.Latest(Repository).Assets.FirstOrDefault(x => x.Name == Program);
        if (a == null) throw new InvalidDataException("the release has no " + Program);
        string folder = Path.Combine(Path.GetTempPath(), "winomarchy-update");
        Directory.CreateDirectory(folder);
        string to = Path.Combine(folder, Program);
        GitHubRelease.Download(a, to, progress);
        return to;
    }

    // ---------------------------------------------------------------- the running helper
    static Timer timer;

    // notice: title, note; returns false if it cannot be shown now (a game)
    public static void Start(Action<string> log, Func<string, string, bool> notice)
    {
        timer = new Timer(delegate
        {
            try { Look(log, notice); } catch (Exception e) { log("updates: " + e.Message); }
            timer.Change(30 * 60000, Timeout.Infinite);
        }, null, 60000, Timeout.Infinite);                           // not in the rush of signing in
    }

    public static void Look(Action<string> log, Func<string, string, bool> notice)
    {
        string installed = Installed, was = Text("installed");
        if (installed != was && installed != "" && (was == "" || notice("winomarchy " + installed + " is installed", "Before: " + was))) Set(s => s["installed"] = installed);
        if (!HelperSettings.Flag(HelperSettings.Load(), Key, true)) return;
        var last = Checked;
        if (last == null || DateTime.UtcNow - last.Value.ToUniversalTime() > TimeSpan.FromHours(24) || last.Value.ToUniversalTime() > DateTime.UtcNow)
            try { Check(); log("updates: newest " + Latest + ", installed " + installed); }
            catch (Exception e) { log("updates: " + e.Message); return; }                      // no network: at the next look
        bool brave = Brave;
        string latest = brave ? "dev " + DevCommit : Latest;
        if (Available && Text("told") != latest && notice(brave ? "New changes on dev" : "winomarchy " + latest + " is available", "Settings > Updates")) Set(s => s["told"] = latest);
    }
}
