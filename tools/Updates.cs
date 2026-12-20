// Updates: is there a newer winomarchy? The helper asks GitHub once a day and says so once per version, in a notice like the
// one for layouts; Settings > Updates shows the rest and installs it (settings.json "update_check": false: never asks by
// itself). What is known is in update.json next to settings.json.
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
    public const string Repository = "badger2k/winomarchy", Key = "update_check", Program = "winomarchy-setup.exe";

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
    public static bool Available { get { return GitHubRelease.Newer(Latest, Installed); } }

    public static DateTime? Checked
    {
        get { DateTime t; return DateTime.TryParse(Text("checked"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t) ? t : (DateTime?)null; }
    }

    // asks GitHub now; throws when that does not work
    public static void Check()
    {
        var r = GitHubRelease.Latest(Repository);
        Set(s => { s["latest"] = r.Version; s["notes"] = r.Notes; s["page"] = r.Page; s["checked"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture); });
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
        string latest = Latest;
        if (Available && Text("told") != latest && notice("winomarchy " + latest + " is available", "Settings > Updates")) Set(s => s["told"] = latest);
    }
}
