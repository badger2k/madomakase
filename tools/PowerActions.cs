// PowerActions: lock, sign off, sleep, hibernate, restart, shut down, for the power menu (Win+Esc, OmarchySettings --panel power).
// Programs with unsaved work can hold up signing off, a restart or shutdown: Windows asks, nothing is forced.
// Shared by OmarchySettings and OmarchyHelper (AutoLock.cs). C# 5, ASCII only.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

static class PowerActions
{
    [DllImport("user32.dll", SetLastError = true)] static extern bool LockWorkStation();
    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode)] static extern bool WTSQuerySessionInformation(IntPtr server, int session, int what, out IntPtr info, out int size);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
    [DllImport("wtsapi32.dll", SetLastError = true)] static extern bool WTSDisconnectSession(IntPtr server, int session, bool wait);
    [DllImport("user32.dll", SetLastError = true)] static extern bool ExitWindowsEx(uint flags, uint reason);
    [DllImport("powrprof.dll", SetLastError = true)] static extern bool SetSuspendState(bool hibernate, bool force, bool disableWake);
    [DllImport("powrprof.dll")] static extern bool IsPwrHibernateAllowed();
    [DllImport("powrprof.dll")] static extern bool IsPwrSuspendAllowed();

    public static bool CanSleep { get { try { return IsPwrSuspendAllowed(); } catch { return false; } } }
    public static bool CanHibernate { get { try { return IsPwrHibernateAllowed(); } catch { return false; } } }

    // Win+L is free for the layouts (Set-LockKey.ps1): Windows then refuses every request to lock
    public static bool LockKeyFree
    {
        get
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\System"))
                    return k != null && Convert.ToInt32(k.GetValue("DisableLockWorkstation", 0)) == 1;
            }
            catch { return false; }
        }
    }

    // While Windows refuses to lock, the task of Set-LockKey.ps1 lets it for a few seconds. Only if that does not work
    // the session is disconnected instead, which also ends at the sign-in screen: after that Windows can lose the
    // mouse pointer until the next sign-in.
    public static bool Lock() { return Lock(true); }

    public static bool Lock(bool certain)
    {
        if (!LockKeyFree) return LockWorkStation();
        if (RunLockTask())
        {
            for (int i = 0; i < 60 && LockKeyFree; i++) Thread.Sleep(50);
            if (!LockKeyFree && LockWorkStation())
                for (int i = 0; i < 60; i++) { if (Locked) return true; Thread.Sleep(50); }
        }
        return Locked || certain && WTSDisconnectSession(IntPtr.Zero, -1 /* this session */, false);
    }

    static object Call(object o, string method, params object[] args) { return o.GetType().InvokeMember(method, System.Reflection.BindingFlags.InvokeMethod, null, o, args); }

    static bool RunLockTask()
    {
        try
        {
            var service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            Call(service, "Connect");
            Call(Call(Call(service, "GetFolder", "\\"), "GetTask", "winomarchy-lock-" + System.Security.Principal.WindowsIdentity.GetCurrent().User.Value), "Run", new object[] { null });
            return true;
        }
        catch { return false; }                                        // not there: set up by an earlier version
    }

    public static bool Locked
    {
        get
        {
            IntPtr info;
            int size;
            if (!WTSQuerySessionInformation(IntPtr.Zero, -1, 25 /* WTSSessionInfoEx */, out info, out size)) return false;
            try { return size >= 20 && Marshal.ReadInt32(info) == 1 && Marshal.ReadInt32(info, 16) == 0 /* WTS_SESSIONSTATE_LOCK */; }
            finally { WTSFreeMemory(info); }
        }
    }

    public static bool SignOff() { return ExitWindowsEx(0 /* EWX_LOGOFF, without force */, 0x80000000 /* planned */); }
    public static bool Sleep() { return SetSuspendState(false, false, false); }
    public static bool Hibernate() { return SetSuspendState(true, false, false); }
    public static bool Restart() { return Shutdown("/r"); }
    public static bool PowerOff() { return Shutdown("/s"); }

    static bool Shutdown(string how)
    {
        string exe = Path.Combine(Environment.SystemDirectory, "shutdown.exe");
        Process.Start(new ProcessStartInfo(exe, how + " /t 0") { UseShellExecute = false, CreateNoWindow = true }).Dispose();
        return true;
    }
}
