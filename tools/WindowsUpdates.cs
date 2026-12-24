// WindowsUpdates: Settings > Windows Update: the three profiles of Chris Titus Tech's WinUtil, what each changes, and
// which one is in use; and, whatever profile it is, whether Windows takes drivers from there. What is set is read from Windows itself, so it is also right for a PC where WinUtil did it.
// Set-WindowsUpdate.ps1 makes the changes, with admin rights, and keeps what was there before for the uninstaller.
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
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
            var set = new[] { "DeferFeatureUpdatesPeriodInDays", "DeferQualityUpdatesPeriodInDays" }.Select(n => Number(Policy, n)).Concat(new[] { Number(Policy + @"\AU", "AUOptions") }).ToArray();
            return set.SequenceEqual(new[] { 365, 4, 3 }) ? "recommended" : set.All(v => v == -1) && Number(Policy, "DisableWindowsUpdateAccess") < 1 ? "default" : "other";
        }
    }

    // drivers come along: neither the policy nor "Device installation settings" in the Control Panel says no
    public static bool Drivers
    {
        get { return Number(Policy, "ExcludeWUDriversInQualityUpdate") != 1 && Number(@"SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching", "SearchOrderConfig") != 0; }
    }

    public static string Chosen { get { return Read(@"SOFTWARE\madomakase", "Updates") as string ?? ""; } }

    // updates from a server of an organisation: nothing for us to change
    public static bool Managed { get { string s = Read(Policy, "WUServer") as string; return !string.IsNullOrEmpty(s) && s != "http://localhost:8080"; } }

    // Microsoft lets only Pro, Enterprise and Education put updates off
    public static bool Home { get { return (Read(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "EditionID") as string ?? "").StartsWith("Core", StringComparison.Ordinal); } }

    // Throws where it did not work. Disabling services and tasks can take a while.
    public static void Set(string profile) { Run(profile == "off" ? "-Off" : profile == "recommended" ? "-Recommended" : "-Default", () => Now == profile); }
    public static void SetDrivers(bool on) { Run(on ? "-DriversOn" : "-DriversOff", () => Drivers == on); }

    static void Run(string what, Func<bool> done)
    {
        int code = Elevated.Code(Path.Combine(Sys.HelperDir, "Set-WindowsUpdate.ps1"), what, 180000);
        if (code == Elevated.Declined) throw new InvalidOperationException(Lang.X("Admin rights were declined"));
        if (code == 5) throw new InvalidOperationException(Lang.X("Your organisation manages the updates of this PC"));
        if (code != 0 || !done()) throw new InvalidOperationException(Lang.X("Windows did not take all of it. Restart the PC and try again") + " (" + code + ")");
    }

    // for Settings > Health: only where one was chosen here. Windows' own big updates can switch things on again
    public static Health.Result Check()
    {
        string chosen = Chosen, now = Now;
        if (chosen == "" || (chosen == "default" && now == "default")) return null;
        const string title = "Windows Update";
        if (chosen != now) return new Health.Result { Title = title, Text = "It is no longer set as you chose it. Settings > Windows Update shows how it is, and sets it again", Detail = chosen + " -> " + now };
        return new Health.Result { Title = title, Good = true, Detail = now, Text = now == "off" ? "Off, as you chose: this PC gets no security updates" : "Recommended profile, as you chose" };
    }
}

// A page of its own, away from the one with madomakase's updates: the two must not be mixed up, and no choice counts at the first press.
class WindowsUpdatePage : Page
{
    public WindowsUpdatePage() : base("winupdate", "Windows Update", "When Windows gets its updates. This changes Windows, not madomakase.") { }

    bool details, busy;

    protected override void Build() { Render(); }
    public override void Shown() { if (!busy) Render(); }

    void Render()
    {
        Body.SuspendLayout();
        Body.Clear();
        string now = null;
        try { if (!WindowsUpdates.Managed) now = WindowsUpdates.Now; else Body.Add(new Note("Your organisation manages the updates of this PC, so there is nothing to change here.", 2), Theme.Px(6)); }
        catch (Exception e) { Body.Add(new Note(e.Message, 2), Theme.Px(6)); }
        if (now != null) Profiles(now);
        OtherPrograms();
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
    }

    void Profiles(string now)
    {
        Body.Add(new Heading("Windows gets updates", "Two profiles from Chris Titus Tech's WinUtil. Each change asks for admin rights once"), 0);
        Profile(now, "default", "Windows default", "Everything comes and installs by itself as soon as Microsoft offers it: security updates and new versions of Windows");
        Profile(now, "recommended", "Recommended", "Security updates come 4 days later, new versions of Windows up to a year later, when others have found their bugs. They load by themselves, and you start the installation");
        if (WindowsUpdates.Home) Body.Add(new Note("This is Windows Home. Microsoft lets only Pro, Enterprise and Education put updates off, so Recommended does less here.", 2), Theme.Px(6));
        if (now == "partly") Body.Add(new Note("Right now it is partly off: Windows or a program switched some of it on again. Choose one of the three.", 2), Theme.Px(6));
        if (now == "other") Body.Add(new Note("Right now other settings are in place, from another program or by hand. A choice here replaces them.", 2), Theme.Px(6));
        Body.Space(8);
        Body.Add(new Heading("Windows gets no updates", null), 0);
        Body.Add(new Note("Not safe for a PC that is used every day: holes in Windows stay open.", 1) { Colour = Theme.Red }, 0);
        Profile(now, "off", "Off", "Also no security updates. The Microsoft Store, Windows features and new virus signatures can fail, too. Only for special cases");
        Body.Space(8);
        Drivers(now);
        Body.Space(8);
        Body.Add(new Heading("Good to know", null), 0);
        var show = new Btn(details ? "Hide" : "Show", false) { Width = Theme.Px(120) };
        show.Pressed += delegate { if (busy) return; details = !details; Say(""); Render(); };
        Body.Add(new Row("What exactly they change", "Every setting, service and task. Uninstalling madomakase puts back what was there before", show), 0);
        if (!details) return;
        Body.Space(12);
        Changes("Windows default", "Takes away the settings of the other two", "Switches the services BITS, wuauserv and UsoSvc and the tasks for updates on again, where they were off");
        Changes("Recommended", "Switches updates on again where they were off, as Windows default does",
            "Security updates 4 days later (DeferQualityUpdatesPeriodInDays), new versions of Windows 365 days later (DeferFeatureUpdatesPeriodInDays)",
            "Loads updates and tells you when they are ready (AUOptions 3), and does not wake the PC for them (AUPowerManagement 0)");
        Changes("Off", "No automatic updates (NoAutoUpdate), and none from or to other PCs (DODownloadMode 0)",
            "Stops the services BITS, wuauserv and UsoSvc and keeps them from starting. BITS also loads files for other programs",
            "Switches off the tasks for updates, as far as Windows allows it", "Deletes updates that were loaded but not installed yet");
        Changes("Drivers off", "No drivers with the updates (ExcludeWUDriversInQualityUpdate), and Windows does not look online for a new device (DriverSearching, SearchOrderConfig)",
            "No names and pictures of devices from Microsoft (PreventDeviceMetadataFromNetwork)");
    }

    // apart from the profiles: none of them changes it
    void Drivers(string now)
    {
        Body.Add(new Heading("Drivers", "Your own choice, whatever is chosen above. It asks for admin rights, too"), 0);
        const string title = "Drivers through Windows Update";
        if (now == "off") { Body.Add(new Row(title, "Windows gets no updates now, so no drivers either", new Note("Off", 1) { Width = Theme.Px(120), Tag = "fixed" }), 0); return; }
        var t = new Toggle { Checked = WindowsUpdates.Drivers };
        t.Changed += on =>
        {
            if (busy) { t.Checked = !on; return; }
            Change(delegate { WindowsUpdates.SetDrivers(on); }, on ? "Drivers come with the updates again" : "No more drivers from Windows Update. Those that are installed stay");
        };
        Body.Add(new Row(title, "On, as Windows has it: a new device works at once, but sometimes a newer driver of the maker is replaced by an older one. Off: you get drivers from the maker of the PC or the graphics card, and a new device can stay without one until then", t), 0);
    }

    // with one question of Windows, and in the background; the page shows afterwards what Windows says
    void Change(Action what, string done)
    {
        busy = true;
        Say("Windows asks for admin rights. This can take a minute...");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = null;
            try { what(); } catch (Exception e) { error = e.Message; }
            try { BeginInvoke((Action)delegate { busy = false; Render(); if (error != null) Fail("That did not work: " + error); else Say(done); }); } catch { }
        });
    }

    void Changes(string name, params string[] what)
    {
        Body.Add(new Notes("**" + Lang.X(name) + "**\n" + string.Join("\n", what.Select(w => "- " + Lang.X(w)))), Theme.Px(6));
    }

    void Profile(string now, string id, string name, string text)
    {
        if (now == id) { Body.Add(new Row(name, text, new Note("In use", 1) { Width = Theme.Px(120), Tag = "fixed" }), 0); return; }
        var use = new Btn("Use", false) { Width = Theme.Px(120) };
        bool sure = false;
        use.Pressed += delegate
        {
            if (busy) return;
            if (!sure)
            {
                sure = true; use.Text = "Really?"; use.Invalidate();
                Say(id == "off" ? "No security updates from then on, until you choose another one. Press again to do it" : "This changes how Windows itself gets updates. Press again to do it");
                return;
            }
            Change(delegate { WindowsUpdates.Set(id); }, "Done. Restart Windows, so that all of it counts");
        };
        Body.Add(new Row(name, text, use), 0);
    }

    // for all the other programs there is UniGetUI, for whoever wants it
    void OtherPrograms()
    {
        const string what = "One window to find, install, update and remove programs. It works with winget, the Microsoft Store, Scoop, Chocolatey, npm, pip and more, so you need no commands for them";
        Body.Space(8);
        Body.Add(new Heading("Your other programs", "For everything that is neither Windows nor madomakase"), 0);
        string exe = Extras.UniGetUI;
        if (exe == null) Body.Add(Extras.Line(Extras.All.First(x => x.Id == "unigetui"), what, delegate { if (!busy) Render(); }), 0);
        else
        {
            var open = new Btn("Open", false) { Width = Theme.Px(120) };
            open.Pressed += delegate { Sys.Open(exe); };
            Body.Add(new Row("UniGetUI", what, open), 0);
        }
        Body.Add(new Note("Free and open source, by Devolutions; not a part of madomakase. It can stay in the tray, start with Windows and look for updates by itself: its own settings switch that off."
            + (exe == null ? " Install takes it from winget and accepts its terms." : ""), exe == null ? 3 : 2), Theme.Px(6));
    }
}
