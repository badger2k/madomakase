// WelcomeStart: opens the quick start guide (Welcome.cs) after the sign-in while "welcome" is set in settings.json, and
// after an update once on its "What's new" page (settings.json "seen_version": the version it was shown for).
//
// Once per sign-in, also when the helper is started again in between (an update, Settings > System): that is kept in a
// registry key that Windows itself forgets when the user signs out. Not over a fullscreen game: it waits for its end.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Microsoft.Win32;

static class WelcomeStart
{
    const string Session = @"Software\madomakase-session", Seen = "seen_version";
    static Timer timer;

    public static void Start(Action<string> log)
    {
        // the bar and the window manager first
        timer = new Timer(delegate
        {
            bool again = false;
            try { again = !Look(log); } catch (Exception e) { log(ErrorLog.Add("welcome", e)); }
            if (again) timer.Change(5000, Timeout.Infinite);
        }, null, 4000, Timeout.Infinite);
    }

    // false: later
    static bool Look(Action<string> log)
    {
        var s = HelperSettings.Load();
        bool guide = HelperSettings.Flag(s, "welcome", false);
        string version = Updates.Installed, seen = Json.Get(s, Seen) as string ?? "";
        // a newer version than the one last shown; none known yet: one from before this existed, updated
        bool news = version != "" && !Updates.Preview(version) && seen != version && (seen == "" || GitHubRelease.Newer(version, seen));
        if (!guide && !news) return true;
        if (Fullscreen.Now) return false;
        using (var k = Registry.CurrentUser.CreateSubKey(Session, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile))
        {
            if (k.GetValue("welcome") != null) return true;
            k.SetValue("welcome", 1);
        }
        if (version != "")
        {
            if (seen != "" && seen != version) s["seen_before"] = seen;      // for the list of new features (Features.cs)
            s[Seen] = version;
            HelperSettings.Save(s);
        }
        log("welcome: " + (guide ? "the quick start guide" : "what is new in " + version));
        string exe = Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "MadomakaseSettings.exe");
        Process.Start(new ProcessStartInfo(exe, guide ? "--welcome" : "--welcome --page news") { UseShellExecute = false }).Dispose();
        return true;
    }
}
