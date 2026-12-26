// Notices: who shows the notifications of Windows and its programs (Settings > Notifications):
//   windows   Windows, as usual
//   own       madomakase: popups below the bar and a list on the bar (MadoNotifications.qml, with YASB's notification service)
//   off       nobody; Windows then throws them away
// For "own" Windows still has to take them in, or there would be nothing to show: its switch stays on, and its Do not disturb
// (alarms only) hides its own popups. Windows' notification service reads the switch when it starts, so it is started again.
//
//   MadomakaseHelper.exe --notifications silent on|off      no popups, only the list
//   MadomakaseHelper.exe --notifications sound              a new popup has come (MadoNotifications.qml): the sound chosen in Settings > Sound
//   MadomakaseHelper.exe --notifications popup              opens or closes the list on the bar, for a shortcut (Launcher.cs)
//   MadomakaseHelper.exe --notifications block|allow <app>  the app's id in Windows
//
// settings.json "notifications": what was chosen; notifications.json next to it: what the widget needs to know. What the
// notifications say is never written anywhere. Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Microsoft.Win32;

public static class Notices
{
    [ComImport, Guid("6BFF4732-81EC-4FFB-AE67-B6C1BC29631F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IQuietHoursSettings
    {
        [PreserveSig] int GetProfile([MarshalAs(UnmanagedType.LPWStr)] out string profile);
        [PreserveSig] int PutProfile([MarshalAs(UnmanagedType.LPWStr)] string profile);
    }
    const string Quiet = "Microsoft.QuietHoursProfile.AlarmsOnly", Loud = "Microsoft.QuietHoursProfile.Unrestricted";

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

    static void Disturb(string profile)
    {
        var q = (IQuietHoursSettings)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("F53321FA-34F8-4B7F-B9A3-361877CB94CF")));
        try { Marshal.ThrowExceptionForHR(q.PutProfile(profile)); } finally { Marshal.ReleaseComObject(q); }
    }

    public static string Mode(Dictionary<string, object> s) { return Json.Get(Mine(s), "mode") as string == "own" ? "own" : Switch ? "windows" : "off"; }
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
        if (mode == "own") { Disturb(Quiet); Switch = true; }
        else { if (old == "own") Disturb(Loud); Switch = mode == "windows"; }
        d["mode"] = mode;
        HelperSettings.Save(s);
        Publish(false);
    }

    static void Restore()
    {
        var s = HelperSettings.Load();
        var d = Mine(s);
        if (!d.ContainsKey("before")) return;
        if (Mode(s) == "own") Disturb(Loud);
        Switch = Json.Bool(Json.Get(d, "before"), true);
        s.Remove(Key);
        HelperSettings.Save(s);
        Publish(false);
    }

    public static void Change(Action<Dictionary<string, object>> what) { var s = HelperSettings.Load(); what(Mine(s)); HelperSettings.Save(s); Publish(false); }

    public static void Block(string app, bool on)
    {
        var list = Blocked(HelperSettings.Load());
        list.RemoveAll(x => x == app);
        if (on) list.Add(app);
        Change(d => d["blocked"] = list);
    }

    // busy: a game or a film in fullscreen, no popups over it
    public static void Publish(bool busy)
    {
        var s = HelperSettings.Load();
        Json.WriteFile(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "notifications.json"), new Dictionary<string, object>
            { { "own", Mode(s) == "own" }, { "silent", Silent(s) }, { "busy", busy }, { "sound", Sounds(s) && !Plop.Mute(s) }, { "seconds", Seconds(s) }, { "blocked", Blocked(s) } });
    }

    // when the helper starts: Do not disturb as it has to be, in case it was changed meanwhile
    public static void Start(Action<string> log)
    {
        try
        {
            if (Mode(HelperSettings.Load()) == "own") Disturb(Quiet);
            Publish(false);
        }
        catch (Exception e) { log(ErrorLog.Add("notifications", e)); }
    }

    public static int Command(string[] a)
    {
        string what = string.Join(" ", a.Skip(1));
        if (a.Length == 1 && a[0] == "restore") { Restore(); return 0; }
        if (a.Length == 1 && a[0] == "sound") { Plop.Ring(); return 0; }
        if (a.Length < 2 || what.Length > 300 || what.Any(char.IsControl)) return 2;
        switch (a[0])
        {
            case "silent": Change(d => d["silent"] = what == "on"); return 0;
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
