// WelcomeStart: opens the quick start guide (Welcome.cs) after the sign-in while "welcome" is set in settings.json.
//
// Once per sign-in, also when the helper is started again in between (an update, Settings > System): that is kept in a
// registry key that Windows itself forgets when the user signs out. Not over a fullscreen game: it waits for its end.
// Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using Microsoft.Win32;

static class WelcomeStart
{
    const string Session = @"Software\winomarchy-session";
    static Timer timer;

    public static void Start(Action<string> log)
    {
        // the bar and the window manager first
        timer = new Timer(delegate
        {
            bool again = false;
            try { again = !Look(log); } catch (Exception e) { log("welcome: " + e.Message); }
            if (again) timer.Change(5000, Timeout.Infinite);
        }, null, 4000, Timeout.Infinite);
    }

    // false: later
    static bool Look(Action<string> log)
    {
        if (!HelperSettings.Flag(HelperSettings.Load(), "welcome", false)) return true;
        if (Fullscreen.Now) return false;
        using (var k = Registry.CurrentUser.CreateSubKey(Session, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile))
        {
            if (k.GetValue("welcome") != null) return true;
            k.SetValue("welcome", 1);
        }
        log("welcome: the quick start guide");
        string exe = Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "OmarchySettings.exe");
        Process.Start(new ProcessStartInfo(exe, "--welcome") { UseShellExecute = false }).Dispose();
        return true;
    }
}
