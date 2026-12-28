// Notices: who shows the notifications of Windows and its programs (Settings > Notifications):
//   windows   Windows, as usual
//   own       madomakase: popups below the bar and a list on the bar (MadoNotifications.qml, with YASB's notification service)
//   off       nobody; Windows then throws them away
// It is the default, for everybody who did not choose something else. For it Windows still has to take them in, or there would be
// nothing to show: its switch stays on, and the window of its popups is see-through (WindowsPopup.cs). Windows' notification service
// reads the switch when it starts, so it is started again.
//
// "Silent" and Windows' Do not disturb are one switch, whoever turns it: the helper hears of a change (Watch).
//
// Then there is only our sound: Windows' sounds for notifications are empty meanwhile (Hush), and so are those that the apps bring
// along (HushApps). Only Windows' clock keeps its own: an alarm has to ring. Windows' own switch "Allow notifications to play sounds"
// would silence that as well (measured on 26 December 2026), so it is left alone.
//
// Where Windows' popup window is not found (another Windows): Do not disturb (alarms only) hides the popups, as up to 0.8.11.
//
//   MadomakaseHelper.exe --notifications silent on|off      no popups, only the list
//   MadomakaseHelper.exe --notifications sound              a new popup has come (MadoNotifications.qml): the sound chosen in Settings > Sound
//   MadomakaseHelper.exe --notifications popup              opens or closes the list on the bar, for a shortcut (Launcher.cs)
//   MadomakaseHelper.exe --notifications block|allow <app>  the app's id in Windows
//   MadomakaseHelper.exe --notifications open|drop|clear    only in Just features and bar: OwnNotices.cs
//
// settings.json "notifications": what was chosen; notifications.json next to it: what the widget needs to know. What the
// notifications say is never written anywhere. Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

public static class Notices
{
    [ComImport, Guid("6BFF4732-81EC-4FFB-AE67-B6C1BC29631F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IQuietHoursSettings
    {
        [PreserveSig] int GetProfile([MarshalAs(UnmanagedType.LPWStr)] out string profile);
        [PreserveSig] int PutProfile([MarshalAs(UnmanagedType.LPWStr)] string profile);
    }
    [DllImport("advapi32.dll")] static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool subtree, uint filter, SafeWaitHandle done, bool asynchronous);
    // Some: what Windows' own switch turns on
    const string Quiet = "Microsoft.QuietHoursProfile.AlarmsOnly", Some = "Microsoft.QuietHoursProfile.PriorityOnly", Loud = "Microsoft.QuietHoursProfile.Unrestricted";
    static bool SeeThrough { get { return WindowsPopup.Title != null; } }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { void a(); void b(); [PreserveSig] int GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name); }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr bind, [MarshalAs(UnmanagedType.LPStruct)] Guid id, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    const string Key = "notifications", Push = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications";
    const string Known = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";

    static Dictionary<string, object> Mine(Dictionary<string, object> s)
    {
        var d = Json.Get(s, Key) as Dictionary<string, object>;
        if (d == null) s[Key] = d = new Dictionary<string, object>();
        return d;
    }

    static bool Switch
    {
        get { using (var k = Registry.CurrentUser.OpenSubKey(Push)) return k == null || !0.Equals(k.GetValue("ToastEnabled")); }
        set
        {
            if (Switch == value) return;
            using (var k = Registry.CurrentUser.CreateSubKey(Push)) k.SetValue("ToastEnabled", value ? 1 : 0, RegistryValueKind.DWord);
            // one per user who is signed in; it may be started again without admin rights
            foreach (var s in ServiceController.GetServices().Where(x => x.ServiceName.StartsWith("WpnUserService_", StringComparison.Ordinal)))
                using (s)
                    try
                    {
                        if (s.Status == ServiceControllerStatus.Running) { s.Stop(); s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10)); }
                        s.Start(); s.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
                    }
                    catch (InvalidOperationException) { }                     // then from the next sign-in on
                    catch (System.ServiceProcess.TimeoutException) { }
        }
    }

    static IQuietHoursSettings QuietHours() { return (IQuietHoursSettings)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("F53321FA-34F8-4B7F-B9A3-361877CB94CF"))); }
    static void Disturb(string profile)
    {
        var q = QuietHours();
        try { Marshal.ThrowExceptionForHR(q.PutProfile(profile)); } finally { Marshal.ReleaseComObject(q); }
    }
    static string Profile()
    {
        var q = QuietHours();
        string p;
        try { Marshal.ThrowExceptionForHR(q.GetProfile(out p)); } finally { Marshal.ReleaseComObject(q); }
        return p;
    }

    // ---------------------------------------------------------------- Windows' own sounds (Control Panel > Sound > Sounds)
    const string Schemes = @"AppEvents\Schemes", SoundsBefore = "sounds_before", SchemeBefore = "scheme_before";
    static readonly string[] Events = { "Notification.Default", "Notification.IM", "Notification.Mail", "Notification.Reminder", "Notification.SMS", "SystemNotification", "MailBeep", "MessageNudge" };

    static RegistryKey Event(string name) { return Registry.CurrentUser.OpenSubKey(Schemes + @"\Apps\.Default\" + name + @"\.Current", true); }
    static string FileOf(RegistryKey k) { return k.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string; }
    static string Scheme() { using (var k = Registry.CurrentUser.OpenSubKey(Schemes)) return k == null ? "" : k.GetValue("") as string ?? ""; }

    // Those that have a sound lose it, and what it was is written down first. Again after the user chose another scheme.
    static void Hush()
    {
        var s = HelperSettings.Load();
        var d = Mine(s);
        string scheme = Scheme();
        var before = Json.Get(d, SchemeBefore) as string == scheme ? Json.Obj(Json.Get(d, SoundsBefore)) : null;
        if (before == null) before = new Dictionary<string, object>();
        var now = new List<string>();
        foreach (var name in Events)
            using (var k = Event(name))
            {
                string file = k == null ? null : FileOf(k);
                if (string.IsNullOrEmpty(file)) continue;
                before[name] = file;
                now.Add(name);
            }
        if (now.Count == 0) return;
        d[SoundsBefore] = before;
        d[SchemeBefore] = scheme;
        HelperSettings.Save(s);
        foreach (var name in now) using (var k = Event(name)) k.SetValue("", "", RegistryValueKind.String);
    }

    // d: what was written down. Not where the user has chosen another scheme or another sound since
    static void Unhush(Dictionary<string, object> d)
    {
        var before = Json.Obj(Json.Get(d, SoundsBefore));
        if (before != null && Json.Get(d, SchemeBefore) as string == Scheme())
            foreach (var name in Events)
            {
                string file = Json.Get(before, name) as string;
                if (string.IsNullOrEmpty(file)) continue;
                using (var k = Event(name))
                    if (k != null && string.IsNullOrEmpty(FileOf(k))) k.SetValue("", file, file.Contains("%") ? RegistryValueKind.ExpandString : RegistryValueKind.String);
            }
        d.Remove(SoundsBefore);
        d.Remove(SchemeBefore);
        using (var all = Registry.CurrentUser.OpenSubKey(Known))
            foreach (var id in Json.List(Json.Get(d, AppsBefore)).OfType<string>())
                using (var k = all == null ? null : all.OpenSubKey(id, true))
                    if (k != null && k.GetValue(AppSound) as string == "") k.DeleteValue(AppSound, false);
        d.Remove(AppsBefore);
    }

    // A sound that an app brings along itself: each app has a switch for it in Windows' settings. "" is off, nothing is on.
    const string AppSound = "SoundFile", AppsBefore = "apps_silenced", Clock = "Microsoft.WindowsAlarms_";
    static void HushApps()
    {
        var now = new List<string>();
        using (var all = Registry.CurrentUser.OpenSubKey(Known))
        {
            if (all == null) return;
            var ids = new HashSet<string>();
            Walk(all, "", ids);
            foreach (var id in ids.Where(x => !x.StartsWith(Clock, StringComparison.Ordinal)))
                using (var k = all.OpenSubKey(id)) if (k != null && k.GetValue(AppSound) == null) now.Add(id);
            if (now.Count == 0) return;
            Change(d => d[AppsBefore] = Json.List(Json.Get(d, AppsBefore)).OfType<string>().Union(now).ToList());
            foreach (var id in now) using (var k = all.OpenSubKey(id, true)) if (k != null) k.SetValue(AppSound, "", RegistryValueKind.String);
        }
    }

    // ---------------------------------------------------------------- Windows' popups, and Do not disturb
    // They are hidden only while somebody else shows them: the bell is on the bar, and the bar runs
    static bool Hidden()
    {
        if (!SeeThrough || Mode(HelperSettings.Load()) != "own" || !Bell()) return false;
        if (!WindowsPopup.Up) return true;                                    // time enough to look for the bar when one comes
        int session = System.Diagnostics.Process.GetCurrentProcess().SessionId;
        var bars = System.Diagnostics.Process.GetProcessesByName("yasb");
        try { return bars.Any(p => p.SessionId == session); } finally { foreach (var p in bars) p.Dispose(); }
    }
    public static bool Bell()
    {
        try
        {
            var l = Json.ReadFile(HelperSettings.LayoutFile);
            return new[] { "left", "center", "right" }.Any(p => Json.List(Json.Get(l, p)).Contains("notifications")) && !Json.List(Json.Get(l, "hidden")).Contains("notifications");
        }
        catch { return false; }
    }

    // settings.json changed; a popup of Windows comes or goes: the widget keeps ours as long (an alarm stays until it is answered)
    static readonly object turn = new object();
    public static void Look(Action<string> log)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                if (HelperSettings.JustBar) { Publish(null); return; }
                lock (turn)
                {
                    WindowsPopup.See(!Hidden());
                    Publish(null);
                    if (Mode(HelperSettings.Load()) == "own") HushApps();
                }
            }
            catch (Exception e) { log(ErrorLog.Add("notifications", e)); }
        });
    }

    // the switch, here
    public static void SetSilent(bool on)
    {
        // Windows first: the helper goes by it when it hears of the change
        if ((SeeThrough || Mode(HelperSettings.Load()) != "own") && (Profile() != Loud) != on) Disturb(on ? Some : Loud);
        Change(d => d["silent"] = on);
    }

    // and what Windows says
    static void Sync(Action<string> log)
    {
        bool on = Profile() != Loud;
        if (Silent(HelperSettings.Load()) == on) return;
        Change(d => d["silent"] = on);
        log("notifications: silent " + (on ? "on" : "off") + ", as Do not disturb in Windows");
    }

    // Do not disturb was switched, here or in Windows. Sleeps until then.
    static void Watch(Action<string> log)
    {
        const string where = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\default$windows.data.donotdisturb.quiethourssettings";
        var times = new Queue<DateTime>();
        while (true)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(where))
                using (var changed = new AutoResetEvent(false))
                    while (k != null && RegNotifyChangeKeyValue(k.Handle, true, 5, changed.SafeWaitHandle, true) == 0)       // NAME | LAST_SET
                    {
                        // after asking: no change is missed
                        if (SeeThrough || Mode(HelperSettings.Load()) != "own") Sync(log);
                        else if (Profile() != Quiet)
                        {
                            while (times.Count > 0 && DateTime.UtcNow - times.Peek() > TimeSpan.FromMinutes(1)) times.Dequeue();
                            // another program wants it otherwise again and again: no fight that never ends
                            if (times.Count >= 5) { log("notifications: Do not disturb is switched off again and again, left so"); return; }
                            times.Enqueue(DateTime.UtcNow);
                            Disturb(Quiet);
                            log("notifications: Do not disturb is on again");
                        }
                        changed.WaitOne();
                        Thread.Sleep(300);                                    // one switch writes more than once
                    }
            }
            catch (Exception e) { log(ErrorLog.Add("notifications", e)); }
            Thread.Sleep(600000);                                             // Windows has not kept anything there yet
        }
    }

    // in Just features and bar Windows always shows them itself; ours are another list (OwnNotices.cs)
    public static string Mode(Dictionary<string, object> s) { return Json.Get(Mine(s), "mode") as string == "own" && !HelperSettings.JustBar ? "own" : Switch ? "windows" : "off"; }
    public static bool Silent(Dictionary<string, object> s) { return Json.Bool(Json.Get(Mine(s), "silent"), false); }
    public static bool Sounds(Dictionary<string, object> s) { return Json.Bool(Json.Get(Mine(s), "sound"), true); }
    public static int Seconds(Dictionary<string, object> s) { return Math.Max(2, Math.Min(30, Json.Int(Json.Get(Mine(s), "seconds"), 6))); }
    public static List<string> Blocked(Dictionary<string, object> s) { return Json.List(Json.Get(Mine(s), "blocked")).OfType<string>().ToList(); }

    // for the uninstaller too (--notifications restore): Windows' switch as it was before
    public static void SetMode(string mode)
    {
        var s = HelperSettings.Load();
        string old = Mode(s);
        if (mode == old) return;
        var d = Mine(s);
        if (!d.ContainsKey("before")) d["before"] = Switch;
        // written down first: the running helper looks there when Do not disturb changes
        object was = Json.Get(d, "mode");
        d["mode"] = mode;
        HelperSettings.Save(s);
        try
        {
            if (mode == "own") { if (!SeeThrough) Disturb(Quiet); Switch = true; Hush(); HushApps(); }
            else
            {
                if (old == "own") { if (!SeeThrough) Disturb(Loud); Unhush(d); HelperSettings.Save(s); }
                Switch = mode == "windows";
            }
            WindowsPopup.See(!Hidden());
        }
        catch { Change(x => { if (was == null) x.Remove("mode"); else x["mode"] = was; }); if (mode == "own" && old != "own" && !SeeThrough) try { Disturb(Loud); } catch { } throw; }
        Publish(null);
    }

    static void Restore()
    {
        var s = HelperSettings.Load();
        var d = Mine(s);
        if (!d.ContainsKey("before")) return;
        // up to 0.8.11 Do not disturb was ours
        bool ours = Mode(s) == "own" && (!SeeThrough || !Json.Bool(Json.Get(d, Synced), false));
        Unhush(d);
        s.Remove(Key);
        HelperSettings.Save(s);
        WindowsPopup.See(true);
        if (ours) Disturb(Loud);
        Switch = Json.Bool(Json.Get(d, "before"), true);
        Publish(null);
    }

    public static void Change(Action<Dictionary<string, object>> what) { var s = HelperSettings.Load(); what(Mine(s)); HelperSettings.Save(s); Publish(null); }

    public static void Block(string app, bool on)
    {
        var list = Blocked(HelperSettings.Load());
        list.RemoveAll(x => x == app);
        if (on) list.Add(app);
        Change(d => d["blocked"] = list);
    }

    // busy: a game or a film in fullscreen, no popups over it; null: as it was. showing: Windows has a popup up, hidden or not
    static readonly object gate = new object();
    public static void Publish(bool? busy)
    {
        lock (gate)
        {
            string file = Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "notifications.json");
            if (busy == null) try { busy = Json.Bool(Json.Get(Json.ReadFile(file), "busy"), false); } catch { busy = false; }
            var s = HelperSettings.Load();
            var now = new Dictionary<string, object>
                { { "own", Mode(s) == "own" }, { "silent", Silent(s) }, { "busy", busy.Value }, { "showing", WindowsPopup.Up }, { "sound", Sounds(s) && !Plop.Mute(s) }, { "seconds", Seconds(s) }, { "blocked", Blocked(s) } };
            if (HelperSettings.JustBar) { now["mine"] = true; now["news"] = OwnNotices.State; }
            Json.WriteFile(file, now);
        }
    }

    // when the helper starts: everything as it has to be, in case it was changed meanwhile
    const string Synced = "synced";
    static void Begin(Action<string> log)
    {
        if (HelperSettings.JustBar)
        {
            Sync(log);
            Publish(false);
            return;
        }
        var s = HelperSettings.Load();
        // nobody has chosen so far, and Windows' notifications are not switched off: they come from madomakase, if its bell is there
        if (s.Count > 0 && !Mine(s).ContainsKey("mode") && Switch && Bell()) { SetMode("own"); s = HelperSettings.Load(); log("notifications: from madomakase now"); }
        bool own = Mode(s) == "own";
        if (own && !SeeThrough) Disturb(Quiet);
        else if (s.Count > 0)
        {
            // up to 0.8.11 it was on all the time, to hide Windows' popups. Windows' own switch never chooses this one
            if (own && Profile() == Quiet) Disturb(Silent(s) ? Some : Loud);
            if (!Json.Bool(Json.Get(Mine(s), Synced), false)) Change(d => d[Synced] = true);
            Sync(log);
        }
        if (own) Hush();
        Publish(false);
    }

    // on the thread with the messages
    public static void Start(Action<string> log)
    {
        try { Begin(log); } catch (Exception e) { log(ErrorLog.Add("notifications", e)); }
        if (!HelperSettings.JustBar)
        {
            WindowsPopup.Start(delegate { Look(log); });
            Look(log);
        }
        new Thread(delegate() { Watch(log); }) { IsBackground = true, Name = "notifications", Priority = ThreadPriority.BelowNormal }.Start();
    }

    public static int Command(string[] a)
    {
        string what = string.Join(" ", a.Skip(1));
        if (a.Length == 1 && a[0] == "restore") { Restore(); return 0; }
        if (a.Length == 1 && a[0] == "sound") { Plop.Ring(); return 0; }
        if (HelperSettings.JustBar && (a[0] == "open" || a[0] == "drop" || a[0] == "clear")) return OwnNotices.Command(a);
        if (a.Length < 2 || what.Length > 300 || what.Any(char.IsControl)) return 2;
        switch (a[0])
        {
            case "silent": SetSilent(what == "on"); return 0;
            case "block": Block(what, true); return 0;
            case "allow": Block(what, false); return 0;
        }
        return 2;
    }

    // ---------------------------------------------------------------- the apps
    public sealed class App { public string Id, Name; }

    // those that Windows has seen notifications of
    public static List<App> Apps()
    {
        var ids = new HashSet<string>(Blocked(HelperSettings.Load()));
        using (var k = Registry.CurrentUser.OpenSubKey(Known)) if (k != null) Walk(k, "", ids);
        return ids.Select(id => new App { Id = id, Name = Name(id) }).Where(x => x.Name != null).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // an id with a \ in it is a key inside a key
    static void Walk(RegistryKey k, string before, HashSet<string> ids)
    {
        foreach (var name in k.GetSubKeyNames())
            using (var s = k.OpenSubKey(name))
            {
                if (s == null) continue;
                if (s.SubKeyCount == 0 || s.ValueCount > 0) ids.Add(before + name);
                Walk(s, before + name + "\\", ids);
            }
    }

    static string Name(string id)
    {
        // a program with a tray icon and no id of its own: Windows made one up and keeps its path with the tray icons
        const string tray = "NotifyIconGeneratedAumid_";
        if (id.StartsWith(tray, StringComparison.Ordinal))
            using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings\" + id.Substring(tray.Length)))
            {
                string exe = k == null ? null : k.GetValue("ExecutablePath") as string;
                if (string.IsNullOrEmpty(exe)) return null;                   // it is gone
                try { var d = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileDescription; if (!string.IsNullOrEmpty(d)) return d.Trim(); } catch { }
                return Path.GetFileNameWithoutExtension(exe);
            }
        IShellItem item = null;
        string name;
        try { if (SHCreateItemFromParsingName("shell:AppsFolder\\" + id, IntPtr.Zero, typeof(IShellItem).GUID, out item) == 0 && item.GetDisplayName(0, out name) == 0 && !string.IsNullOrEmpty(name)) return name; }
        catch { }
        finally { if (item != null) Marshal.ReleaseComObject(item); }
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            using (var k = root.OpenSubKey(@"Software\Classes\AppUserModelId\" + id))
            {
                name = k == null ? null : k.GetValue("DisplayName") as string;
                if (!string.IsNullOrEmpty(name) && name[0] != '@') return name;
            }
        const string system = "Windows.SystemToast.";
        return id.StartsWith(system, StringComparison.Ordinal) ? "Windows: " + id.Substring(system.Length) : id.StartsWith("Windows.", StringComparison.Ordinal) ? null : id;
    }
}
