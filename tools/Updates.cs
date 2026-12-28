// Updates: is there a newer madomakase? The helper asks GitHub once a day and says so once per version, in a notice like the
// one for layouts; Settings > Madomakase Updates shows the rest and installs it (settings.json "update_check": false: never asks by
// itself). What is known is in update.json next to settings.json.
//
// settings.json "update_channel": "testing" (what is about to be released) or "dev" ("I'm feeling brave") follows that
// branch instead: its newest commit, installed from GitHub's archive of exactly that commit with the normal installer, as
// version "<release>-dev.<commit>". Back on releases, the newest one is offered to go back.
//
// The versions that updates replaced are kept on this PC (setup/Rollback.ps1); Kept lists them and GoBack returns to one.
// Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

public static class Updates
{
    // the project by its number: GitHub finds it under that whatever its name is, or was
    const string Project = "https://api.github.com/repositories/1492704375/";
    public const string Key = "update_check", Program = "madomakase-setup.exe", ChannelKey = "update_channel";

    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    public static string StateFile { get { return Path.Combine(Folder, "update.json"); } }

    // the installer leaves its number; before 0.6.2 only in Installed apps
    public static string Installed
    {
        get
        {
            try { string f = Path.Combine(Folder, "VERSION"); if (File.Exists(f)) return File.ReadAllText(f).Trim(); } catch { }
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\madomakase")) return k == null ? "" : k.GetValue("DisplayVersion") as string ?? ""; }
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
    // the branch that is followed; "": releases
    public static readonly string[] Branches = { "testing", "dev" };
    public static string Branch { get { string b = Json.Get(HelperSettings.Load(), ChannelKey) as string; return Array.IndexOf(Branches, b) >= 0 ? b : ""; } }
    public static bool Brave { get { return Branch != ""; } }
    static readonly Regex FromBranch = new Regex(@"-(?:dev|testing)\.([0-9a-f]*)$");
    public static bool Preview(string version) { return FromBranch.IsMatch(version); }
    public static bool OnDev { get { return Preview(Installed); } }
    static string InstalledCommit { get { return FromBranch.Match(Installed).Groups[1].Value; } }
    // of the branch that is followed; one of the other branch does not count
    public static string DevCommit { get { return (Text("dev_branch") == "" ? "dev" : Text("dev_branch")) == Branch ? Text("dev_sha") : ""; } }
    public static string DevDate { get { return Text("dev_date"); } }
    public static List<string> DevChanges { get { return Json.List(Json.Get(State(), "dev_changes")).OfType<string>().ToList(); } }

    // a branch: a newer commit there; else a newer release, or the release to go back to from dev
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
        var r = GitHubRelease.Latest(Project);
        Set(s => { s["latest"] = r.Version; s["notes"] = r.Notes; s["page"] = r.Page; s["checked"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture); });
        if (Brave) CheckDev();
    }

    // the newest commit on the branch, and the changes since the installed one (or the installed release)
    static void CheckDev()
    {
        string branch = Branch;
        var c = GitHubRelease.Get(Project + "commits/" + branch);
        string sha = Json.Get(c, "sha") as string ?? "";
        if (!Regex.IsMatch(sha, "\\A[0-9a-f]{40}\\z")) throw new InvalidDataException("GitHub's answer has no commit");
        var commit = Json.Get(c, "commit");
        var changes = new List<object>();
        int ahead = -1;                                              // not known
        string from = OnDev ? InstalledCommit : "v" + Installed;
        try
        {
            var d = GitHubRelease.Get(Project + "compare/" + Uri.EscapeDataString(from) + "..." + sha);
            ahead = Json.Int(Json.Get(d, "ahead_by"), -1);
            changes = Json.List(Json.Get(d, "commits")).Select(x => (object)First(Json.Get(Json.Get(x, "commit"), "message") as string)).Reverse().Take(30).ToList();
        }
        catch { changes.Add(First(Json.Get(commit, "message") as string)); }      // the one before is not known there
        Set(s => { s["dev_branch"] = branch; s["dev_sha"] = sha; s["dev_date"] = Json.Get(Json.Get(commit, "committer"), "date") as string ?? ""; s["dev_changes"] = changes; s["dev_ahead"] = ahead; });
    }

    static string First(string message) { return (message ?? "").Replace("\r", "").Split('\n')[0].Trim(); }

    // Downloads exactly the newest commit on the branch and writes the script that installs it. Returns the script.
    public static string FetchDev(Action<long> progress)
    {
        string sha = DevCommit, branch = Branch;
        if (sha.Length != 40) throw new InvalidDataException(branch + " was not checked yet");
        return FetchCommit(branch, sha, progress);
    }

    static string FetchCommit(string branch, string sha, Action<long> progress)
    {
        string folder = Path.Combine(Path.GetTempPath(), "madomakase-update", branch + "-" + sha.Substring(0, 7));
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        GitHubRelease.Save(Project + "zipball/" + sha, Path.Combine(folder, "dev.zip"), 60L << 20, progress);
        string script = Path.Combine(folder, "install-dev.ps1");
        File.WriteAllText(script, string.Join("\r\n", new[]
        {
            "# installs madomakase from the " + branch + " branch, commit " + sha + " (Settings > Madomakase Updates > Versions)",
            "$ErrorActionPreference = 'Stop'",
            "$host.UI.RawUI.WindowTitle = 'madomakase " + branch + " " + sha.Substring(0, 7) + "'",
            "try {",
            "    Add-Type -AssemblyName System.IO.Compression.FileSystem      # not Expand-Archive: PowerShell 7's version of it can be found first",
            "    [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $PSScriptRoot 'dev.zip'), (Join-Path $PSScriptRoot 'src'))",
            "    $root = (Get-ChildItem (Join-Path $PSScriptRoot 'src') -Directory | Select-Object -First 1).FullName",
            "    if (-not (Test-Path (Join-Path $root 'setup\\Common.ps1'))) { throw 'the archive does not look like madomakase' }",
            "    $version = ([IO.File]::ReadAllText((Join-Path $root 'VERSION'))).Trim() + '-" + branch + "." + sha.Substring(0, 7) + "'",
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
    public static string Fetch(Action<int> progress) { return Fetch(GitHubRelease.Latest(Project), progress); }

    static string Fetch(GitHubRelease release, Action<int> progress)
    {
        var a = release.Assets.FirstOrDefault(x => x.Name == Program);
        if (a == null) throw new InvalidDataException("the release has no " + Program);
        string folder = Path.Combine(Path.GetTempPath(), "madomakase-update");
        Directory.CreateDirectory(folder);
        string to = Path.Combine(folder, Program);
        GitHubRelease.Download(a, to, progress);
        return to;
    }

    // ---------------------------------------------------------------- the setup that needs no internet (tools/Build-Offline.ps1)
    public const string Offline = "madomakase-setup-offline.exe";

    static string Downloads
    {
        get
        {
            string d = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders", "{374DE290-123F-4565-9164-39C4925E467B}", null) as string;
            return !string.IsNullOrEmpty(d) && Path.IsPathRooted(d) && Directory.Exists(d) ? d : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
    }

    // Saves the one of the newest release in Downloads, with its number in the name. Returns where it is.
    public static string FetchOffline(Action<int> progress, string folder = null)
    {
        var r = GitHubRelease.Latest(Project);
        var a = r.Assets.FirstOrDefault(x => x.Name == Offline);
        if (a == null) throw new InvalidDataException("the newest release has no offline setup yet");
        if (!Regex.IsMatch(r.Version, @"^\d+(\.\d+){1,3}$")) throw new InvalidDataException("GitHub's answer has no version");
        string to = Path.Combine(folder ?? Downloads, "madomakase-setup-offline-" + r.Version + ".exe");
        var drive = new DriveInfo(Path.GetPathRoot(to));
        if (drive.AvailableFreeSpace < a.Size + (200L << 20)) throw new IOException("there is not enough room on " + drive.Name);
        Directory.CreateDirectory(Path.GetDirectoryName(to));
        GitHubRelease.Download(a, to, progress);
        return to;
    }

    // ---------------------------------------------------------------- the same version once more (setup/Repair.ps1)
    static string BackupFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".madomakase-backup"); } }
    static string KeptInstaller { get { return Path.Combine(BackupFolder, "installer"); } }

    // the installer leaves this file and takes it away at its end
    public static bool Unfinished { get { return File.Exists(Path.Combine(BackupFolder, "unfinished.json")); } }

    // the version that should be here: the one that was being installed, else the installed one
    public static string Wanted
    {
        get
        {
            try { string v = Unfinished ? Json.Get(Json.ReadFile(Path.Combine(BackupFolder, "unfinished.json")), "version") as string : null; if (!string.IsNullOrEmpty(v)) return v; } catch { }
            return Installed;
        }
    }

    // Fetches it from GitHub: the release of that number, or that commit of a branch. Without the internet the installer kept on
    // this PC, if it is of that version. Returns what to start: the setup program or a script.
    public static string FetchAgain(Action<string> progress)
    {
        string v = Wanted;
        try
        {
            var m = Regex.Match(v, @"^\d+(\.\d+){1,3}-(dev|testing)\.([0-9a-f]{7,40})$");
            if (m.Success)
            {
                string sha = Json.Get(GitHubRelease.Get(Project + "commits/" + m.Groups[3].Value), "sha") as string ?? "";
                if (!Regex.IsMatch(sha, "\\A[0-9a-f]{40}\\z") || !sha.StartsWith(m.Groups[3].Value, StringComparison.Ordinal)) throw new InvalidDataException("GitHub's answer has no commit");
                return FetchCommit(m.Groups[2].Value, sha, n => { if (n % (1 << 20) < 81920) progress((n >> 20) + " MB"); });
            }
            if (!Regex.IsMatch(v, @"^\d+(\.\d+){1,3}$")) throw new InvalidDataException("the installed version is not known");
            return Fetch(GitHubRelease.Read(GitHubRelease.Get(Project + "releases/tags/v" + v)), p => { if (p % 10 == 0) progress(p + " %"); });
        }
        catch (Exception)
        {
            string script = Path.Combine(KeptInstaller, "setup", "Repair.ps1"), number = Path.Combine(KeptInstaller, "VERSION");
            if (File.Exists(script) && File.Exists(number) && File.ReadAllText(number).Trim() == v) return script;
            throw;
        }
    }

    // Never in the folder this was started from: that can be Flow Launcher's, and Windows' compiler would take the System.dll there
    // (setup/Common.ps1). The setup of 0.8.11 and before does not look after that itself.
    public static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    // in a window of its own
    public static void RunSetup(string file)
    {
        bool script = file.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase);
        System.Diagnostics.Process.Start(script ? new System.Diagnostics.ProcessStartInfo(Trusted.PowerShell, "-NoProfile -ExecutionPolicy Bypass -File \"" + file + "\"" + (Path.GetFileName(file) == "Repair.ps1" ? " -RepairMode now" : "")) { UseShellExecute = true, WorkingDirectory = Home }
            : new System.Diagnostics.ProcessStartInfo(file, "-Quiet") { UseShellExecute = true, WorkingDirectory = Home }).Dispose();
    }

    // ---------------------------------------------------------------- versions from before (setup/Rollback.ps1)
    public sealed class Old { public string Folder, Version; public DateTime Saved; }

    static string KeptFolder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".madomakase-backup", "versions"); } }

    // the newest first; only finished ones, and none from before the new name (setup/Rename.ps1): those are only a backup
    public static List<Old> Kept()
    {
        var list = new List<Old>();
        if (!Directory.Exists(KeptFolder)) return list;
        foreach (string d in Directory.GetDirectories(KeptFolder))
            try
            {
                string f = Path.Combine(d, "version.json");
                if (!File.Exists(f) || !File.Exists(Path.Combine(d, "helper", "MadomakaseHelper.exe")) || !Regex.IsMatch(Path.GetFileName(d), @"^[\w.-]+-\d{8}-\d{6}$")) continue;
                var o = Json.ReadFile(f);
                if ((Json.Get(o, "just_bar") as bool? == true) != JustBar.On) continue;      // only the setup changes between the two
                list.Add(new Old { Folder = Path.GetFileName(d), Version = Json.Get(o, "version") as string ?? "?", Saved = DateTime.Parse(Json.Get(o, "saved") as string, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).ToLocalTime() });
            }
            catch { }                                                // not readable: not one to go back to
        return list.OrderByDescending(o => o.Saved).ToList();
    }

    // In a window of its own. From a copy: going back replaces the folder that the script is in.
    public static void GoBack(Old to)
    {
        string setup = Path.Combine(Folder, "setup"), copy = Path.Combine(Path.GetTempPath(), "madomakase-back-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(copy);
        foreach (string f in new[] { "Common.ps1", "Edition.ps1", "Rollback.ps1", "Repair.ps1" }) if (f != "Repair.ps1" || File.Exists(Path.Combine(setup, f))) File.Copy(Path.Combine(setup, f), Path.Combine(copy, f));
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Trusted.PowerShell, "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(copy, "Rollback.ps1") + "\" -To \"" + to.Folder + "\"") { UseShellExecute = true, WorkingDirectory = copy }).Dispose();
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
        if (installed != was && installed != "" && (was == "" || notice("madomakase " + installed + " is installed", "Before: " + was))) Set(s => s["installed"] = installed);
        if (!HelperSettings.Flag(HelperSettings.Load(), Key, true)) return;
        var last = Checked;
        if (last == null || DateTime.UtcNow - last.Value.ToUniversalTime() > TimeSpan.FromHours(24) || last.Value.ToUniversalTime() > DateTime.UtcNow)
            try { Check(); log("updates: newest " + Latest + ", installed " + installed); }
            catch (Exception e) { log("updates: " + e.Message); return; }                      // no network: at the next look
        bool brave = Brave;
        string latest = brave ? Branch + " " + DevCommit : Latest;
        if (Available && Text("told") != latest && notice(brave ? "New changes on " + Branch : "madomakase " + latest + " is available", "Settings > Madomakase Updates")) Set(s => s["told"] = latest);
    }
}
