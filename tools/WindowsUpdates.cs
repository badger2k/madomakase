// WindowsUpdates: Settings > Updates > Windows Update: the three profiles of Chris Titus Tech's WinUtil, what each changes, and
// which one is in use. What is set is read from Windows itself, so it is also right for a PC where WinUtil did it.
// Set-WindowsUpdate.ps1 makes the changes, with admin rights, and keeps what was there before for the uninstaller.
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

static class WindowsUpdates
{
    const string Policy = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", Services = @"SYSTEM\CurrentControlSet\Services\";
    static readonly string[] Ours = { "BITS", "wuauserv", "UsoSvc" };

    static object Read(string key, string name)
    {
        using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        using (var k = root.OpenSubKey(key)) return k == null ? null : k.GetValue(name);
    }
    static int Number(string key, string name) { return Read(key, name) as int? ?? -1; }

    // "default", "recommended", "off", "partly" (switched off, but some of it is on again), "other" (somebody else's settings)
    public static string Now
    {
        get
        {
            int stopped = Ours.Count(s => Number(Services + s, "Start") == 4);
            bool none = Number(Policy + @"\AU", "NoAutoUpdate") == 1;
            if (none && stopped == Ours.Length) return "off";
            if (none || stopped > 0) return "partly";
            var set = new[] { "ExcludeWUDriversInQualityUpdate", "DeferFeatureUpdatesPeriodInDays", "DeferQualityUpdatesPeriodInDays" }.Select(n => Number(Policy, n)).Concat(new[] { Number(Policy + @"\AU", "AUOptions") }).ToArray();
            return set.SequenceEqual(new[] { 1, 365, 4, 3 }) ? "recommended" : set.All(v => v == -1) && Number(Policy, "DisableWindowsUpdateAccess") < 1 ? "default" : "other";
        }
    }

    public static string Chosen { get { return Read(@"SOFTWARE\madomakase", "Updates") as string ?? ""; } }

    // updates from a server of an organisation: nothing for us to change
    public static bool Managed { get { string s = Read(Policy, "WUServer") as string; return !string.IsNullOrEmpty(s) && s != "http://localhost:8080"; } }

    // Microsoft lets only Pro, Enterprise and Education put updates off
    public static bool Home { get { return (Read(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "EditionID") as string ?? "").StartsWith("Core", StringComparison.Ordinal); } }

    // Throws where it did not work. Disabling services and tasks can take a while.
    public static void Set(string profile)
    {
        int code = Elevated.Code(Path.Combine(Sys.HelperDir, "Set-WindowsUpdate.ps1"), profile == "off" ? "-Off" : profile == "recommended" ? "-Recommended" : "-Default", 180000);
        if (code == Elevated.Declined) throw new InvalidOperationException(Lang.X("Admin rights were declined"));
        if (code == 5) throw new InvalidOperationException(Lang.X("Your organisation manages the updates of this PC"));
        if (code != 0 || Now != profile) throw new InvalidOperationException(Lang.X("Windows did not take all of it. Restart the PC and try again") + " (" + code + ")");
    }

    // for Settings > Health: only where one was chosen here. Windows' own big updates can switch things on again
    public static Health.Result Check()
    {
        string chosen = Chosen, now = Now;
        if (chosen == "" || (chosen == "default" && now == "default")) return null;
        const string title = "Windows Update";
        if (chosen != now) return new Health.Result { Title = title, Text = "It is no longer set as you chose it. Settings > Updates shows how it is, and sets it again", Detail = chosen + " -> " + now };
        return new Health.Result { Title = title, Good = true, Detail = now, Text = now == "off" ? "Off, as you chose: this PC gets no security updates" : "Recommended profile, as you chose" };
    }
}

partial class UpdatesPage
{
    bool details;

    void WindowsUpdate()
    {
        Body.Space(8);
        Body.Add(new Heading("Windows Update", "Three profiles from Chris Titus Tech's WinUtil. Each change asks for admin rights once"), 0);
        if (WindowsUpdates.Managed) { Body.Add(new Note("Your organisation manages the updates of this PC, so there is nothing to change here.", 2), Theme.Px(6)); return; }
        string now;
        try { now = WindowsUpdates.Now; } catch (Exception e) { Body.Add(new Note(e.Message, 2), Theme.Px(6)); return; }
        Profile(now, "default", "Windows default", "Everything comes and installs by itself as soon as Microsoft offers it: security updates, new versions of Windows, drivers");
        Profile(now, "recommended", "Recommended", "Security updates come 4 days later, new versions of Windows up to a year later, when others have found their bugs. They load by themselves, and you start the installation. No drivers from Windows Update: those come from the maker of the PC");
        Profile(now, "off", "Off", "No updates at all. The PC gets no security updates and becomes unsafe with time. The Microsoft Store, Windows features and new virus signatures can fail, too. Only for special cases");
        if (now == "partly") Body.Add(new Note("Right now it is partly off: Windows or a program switched some of it on again. Choose one of the three.", 2), Theme.Px(6));
        if (now == "other") Body.Add(new Note("Right now other settings are in place, from another program or by hand. A choice here replaces them.", 2), Theme.Px(6));
        if (WindowsUpdates.Home) Body.Add(new Note("This is Windows Home. Microsoft lets only Pro, Enterprise and Education put updates off, so Recommended does less here.", 2), Theme.Px(6));
        var show = new Btn(details ? "Hide" : "Show", false) { Width = Theme.Px(120) };
        show.Pressed += delegate { if (busy) return; details = !details; Say(""); Render(); };
        Body.Add(new Row("What exactly they change", "Every setting, service and task. Uninstalling madomakase puts back what was there before", show), 0);
        if (!details) return;
        Body.Space(12);
        Changes("Windows default", "Takes away the settings of the other two", "Switches the services BITS, wuauserv and UsoSvc and the tasks for updates on again, where they were off");
        Changes("Recommended", "Switches updates on again where they were off, as Windows default does",
            "Security updates 4 days later (DeferQualityUpdatesPeriodInDays), new versions of Windows 365 days later (DeferFeatureUpdatesPeriodInDays)",
            "Loads updates and tells you when they are ready (AUOptions 3), and does not wake the PC for them (AUPowerManagement 0)",
            "No drivers and no device pictures from Microsoft (ExcludeWUDriversInQualityUpdate, DriverSearching, PreventDeviceMetadataFromNetwork)");
        Changes("Off", "No automatic updates (NoAutoUpdate), and none from or to other PCs (DODownloadMode 0)",
            "Stops the services BITS, wuauserv and UsoSvc and keeps them from starting. BITS also loads files for other programs",
            "Switches off the tasks for updates, as far as Windows allows it", "Deletes updates that were loaded but not installed yet");
        Body.Space(8);
    }

    void Changes(string name, params string[] what)
    {
        Body.Add(new Notes("**" + Lang.X(name) + "**\n" + string.Join("\n", what.Select(w => "- " + Lang.X(w)))), Theme.Px(6));
    }

    void Profile(string now, string id, string name, string text)
    {
        if (now == id) { Body.Add(new Row(name, text, new Note("In use", 1) { Width = Theme.Px(120), Tag = "fixed" }), 0); return; }
        var use = new Btn("Use", false) { Width = Theme.Px(120) };
        bool sure = id != "off";
        use.Pressed += delegate
        {
            if (busy) return;
            if (!sure) { sure = true; use.Text = "Really?"; use.Invalidate(); Say("No security updates from then on, until you choose another one. Press again to do it"); return; }
            Work("Windows asks for admin rights. This can take a minute...", () => WindowsUpdates.Set(id), delegate { Render(); Say("Done. Restart Windows, so that all of it counts"); });
        };
        Body.Add(new Row(name, text, use), 0);
    }
}
