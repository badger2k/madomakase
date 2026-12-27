// UserSwitch: several users of one PC with madomakase, switched between without signing out.
//
// GlazeWM runs once per PC, not once per user: a second one stops with "Another instance of the application is already
// running" (its lock and its port 6123 are shared by all users). So the desktop is handed over:
//
//   MadomakaseHelper.exe --start     what the autostart runs. Starts madomakase-start.exe, a copy of the helper (GlazeWM's
//                                 shutdown command ends everything called MadomakaseHelper.exe), and that waits until this
//                                 user is the one at the screen, asks the helper of the other user to give way, and
//                                 starts GlazeWM as soon as theirs is gone.
//   the running helper            gives way only while its own user is not at the screen: it notes which window is on
//                                 which workspace, leaves a madomakase-start.exe --back behind and quits GlazeWM, which
//                                 ends the bar and the helper too. The programs keep running.
//   madomakase-start.exe --back   the same as --start when that user returns; then the windows go back to their workspaces.
//
// The request is a named event per session. Any user of the PC may set it: all it does is the above.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

static class UserSwitch
{
    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode)] static extern bool WTSQuerySessionInformation(IntPtr server, int session, int what, out IntPtr info, out int size);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);

    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    static string Places { get { return Path.Combine(Folder, "user-switch.json"); } }
    static string Starter { get { return Path.Combine(Folder, "madomakase-start.exe"); } }
    static string EventName(int session) { return @"Global\madomakase.GiveWay." + session; }
    static string OldEventName(int session) { return @"Global\winomarchy.GiveWay." + session; }     // old name: the other user may not have updated yet

    static Action<string> log = delegate { };

    // is this user the one at the screen (locked counts too)?
    static bool Active()
    {
        IntPtr info; int size;
        if (!WTSQuerySessionInformation(IntPtr.Zero, -1, 8 /* WTSConnectState */, out info, out size)) return true;
        try { return Marshal.ReadInt32(info) == 0 /* WTSActive */; } finally { WTSFreeMemory(info); }
    }

    static bool Own { get { return GlazeIpc.Running("glazewm"); } }

    // the sessions of other users in which GlazeWM runs
    static List<int> Others()
    {
        var result = new List<int>();
        foreach (var p in Process.GetProcessesByName("glazewm")) using (p) try { if (p.SessionId != GlazeIpc.Session && !result.Contains(p.SessionId)) result.Add(p.SessionId); } catch { }
        return result;
    }

    // ---------------------------------------------------------------- the running helper
    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        new Thread(Listen) { IsBackground = true, Name = "User switch" }.Start();
    }

    static void Listen()
    {
        try
        {
            var security = new EventWaitHandleSecurity();
            security.AddAccessRule(new EventWaitHandleAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize, AccessControlType.Allow));
            security.AddAccessRule(new EventWaitHandleAccessRule(WindowsIdentity.GetCurrent().User, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            bool created;
            using (var asked = new EventWaitHandle(false, EventResetMode.AutoReset, EventName(GlazeIpc.Session), out created, security))
            using (var askedOld = new EventWaitHandle(false, EventResetMode.AutoReset, OldEventName(GlazeIpc.Session), out created, security))
                while (true)
                {
                    WaitHandle.WaitAny(new WaitHandle[] { asked, askedOld });
                    if (Active() || !Own) continue;                      // asked again every second
                    try { if (GiveWay()) return; } catch (Exception e) { log(ErrorLog.Add("user switch", e)); }
                }
        }
        catch (Exception e) { log(ErrorLog.Add("user switch", e)); }
    }

    static bool GiveWay()
    {
        log("user switch: another user's desktop starts, this one makes room");
        try { Json.WriteFile(Places, Look()); } catch (Exception e) { log(ErrorLog.Add("user switch", e)); }
        if (!Wait("--back")) return false;                               // nobody would bring the desktop back
        return GlazeIpc.Command("wm-exit");
    }

    // ---------------------------------------------------------------- where the windows are
    static Dictionary<string, object> Look()
    {
        var windows = new List<object>();
        var shown = new List<object>();
        string focused = null;
        foreach (var m in GlazeIpc.Monitors())
            foreach (var ws in Json.List(Json.Get(m, "children")))
            {
                string name = Json.Get(ws, "name") as string;
                if (Json.Bool(Json.Get(ws, "isDisplayed"), false)) shown.Add(name);
                if (Json.Bool(Json.Get(ws, "hasFocus"), false)) focused = name;
                foreach (var w in Windows(ws))
                    windows.Add(new Dictionary<string, object> { { "handle", Convert.ToInt64(Json.Get(w, "handle") ?? 0L) }, { "process", Json.Get(w, "processName") }, { "workspace", name } });
            }
        return new Dictionary<string, object> { { "windows", windows }, { "shown", shown }, { "focused", focused } };
    }

    static IEnumerable<object> Windows(object container)
    {
        foreach (var c in Json.List(Json.Get(container, "children")))
            if (Json.Get(c, "type") as string == "window") yield return c; else foreach (var w in Windows(c)) yield return w;
    }

    static void PutBack()
    {
        if (!File.Exists(Places)) return;
        var then = Json.ReadFile(Places);
        File.Delete(Places);
        var home = new Dictionary<string, string>();
        foreach (var w in Json.List(Json.Get(then, "windows")))
            home[Convert.ToInt64(Json.Get(w, "handle") ?? 0L) + " " + Json.Get(w, "process")] = Json.Get(w, "workspace") as string;
        foreach (var m in GlazeIpc.Monitors())
            foreach (var ws in Json.List(Json.Get(m, "children")))
                foreach (var w in Windows(ws))
                {
                    string to;
                    if (home.TryGetValue(Convert.ToInt64(Json.Get(w, "handle") ?? 0L) + " " + Json.Get(w, "processName"), out to) && to != null && to != Json.Get(ws, "name") as string)
                        GlazeIpc.Command("--id " + Json.Get(w, "id") + " move --workspace " + to);
                }
        string focused = Json.Get(then, "focused") as string;
        foreach (var name in Json.List(Json.Get(then, "shown")).OfType<string>().Where(n => n != focused)) GlazeIpc.Command("focus --workspace " + name);
        if (focused != null) GlazeIpc.Command("focus --workspace " + focused);
    }

    // ---------------------------------------------------------------- starting
    // --start: leaves the waiting to the copy
    public static int Wait() { return Wait("--wait") ? 0 : 1; }

    static bool Wait(string how)
    {
        try
        {
            // still in use: one is waiting already, or it is as good as this one
            try { File.Copy(Application.ExecutablePath, Starter, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            using (Process.Start(new ProcessStartInfo(Starter, how) { UseShellExecute = false, WorkingDirectory = Folder })) return true;
        }
        catch (Exception e) { log(ErrorLog.Add("user switch", e)); return false; }
    }

    // madomakase-start.exe --wait / --back
    public static int Run(bool back)
    {
        bool created;
        using (var one = new Mutex(true, @"Local\madomakase.Start", out created))
        {
            if (!created) return 0;
            if (!back) try { File.Delete(Places); } catch { }             // of an earlier sign-in
            for (int i = 0; back && Own && i < 60; i++) Thread.Sleep(250);   // ours is just quitting
            int asked = 0;
            while (true)
            {
                if (!Active()) { asked = 0; Thread.Sleep(1000); continue; }
                if (Own) break;                                           // started by hand meanwhile
                var others = Others();
                if (others.Count == 0) { if (Launch()) break; return 1; }
                foreach (int s in others) Ask(s);
                if (++asked == 20) Tell();
                Thread.Sleep(1000);
            }
            if (!back) return 0;
            for (int i = 0; i < 60 && GlazeIpc.Monitors().Count == 0; i++) Thread.Sleep(250);
            Thread.Sleep(3000);                                           // the helper gives every monitor its workspaces first
            try { PutBack(); } catch { }
            return 0;
        }
    }

    static void Ask(int session)
    {
        foreach (string name in new[] { EventName(session), OldEventName(session) })
        {
            EventWaitHandle e;
            try { if (EventWaitHandle.TryOpenExisting(name, EventWaitHandleRights.Modify, out e)) using (e) e.Set(); } catch { }
        }
    }

    static bool Launch()
    {
        string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "glzr.io", "GlazeWM", "glazewm.exe");
        try { using (Process.Start(new ProcessStartInfo(File.Exists(exe) ? exe : Ai.Tool("glazewm") ?? exe, "start") { UseShellExecute = true })) return true; }
        catch { return false; }
    }

    // the other user has an earlier version, or a GlazeWM without madomakase; the waiting goes on
    static void Tell()
    {
        new Thread(delegate()
        {
            MessageBox.Show(Lang.T("GlazeWM is still running for another user of this PC, and it can only run once.\n\nmadomakase starts here by itself as soon as that user has signed out. " +
                "With the same version of madomakase for both users, switching works without that.",
                "GlazeWM l\u00e4uft noch bei einem anderen Benutzer dieses PCs, und es kann nur einmal laufen.\n\nmadomakase startet hier von selbst, sobald dieser Benutzer sich abgemeldet hat. " +
                "Mit derselben Version von madomakase bei beiden klappt der Wechsel auch ohne das."), "madomakase", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }) { IsBackground = true }.Start();
    }
}
