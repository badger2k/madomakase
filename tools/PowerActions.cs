// PowerActions: lock, sign off, sleep, hibernate, restart, shut down, for the power menu (Win+Esc, MadomakaseSettings --panel power).
// Programs with unsaved work can hold up signing off, a restart or shutdown: Windows asks, nothing is forced.
// Shared by MadomakaseSettings and MadomakaseHelper (AutoLock.cs). C# 5, ASCII only.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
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

    [DllImport("powrprof.dll")] static extern bool GetPwrCapabilities(byte[] capabilities);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, IntPtr scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, IntPtr scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    static Guid NoGroup = new Guid("fea3413e-7e05-4911-9a71-700331f1c294"), AskOnWaking = new Guid("0e796bdb-100d-47d6-a2d5-f7d2daa51f51");

    public static bool CanSleep { get { return ClassicSleep || ModernStandby; } }
    static bool ClassicSleep { get { try { return IsPwrSuspendAllowed(); } catch { return false; } } }

    // Many laptops have "Modern Standby" (S0) instead of the classic sleep (S3); IsPwrSuspendAllowed says no there.
    static bool ModernStandby
    {
        get
        {
            var c = new byte[256];                                      // SYSTEM_POWER_CAPABILITIES, 76 bytes
            try { return GetPwrCapabilities(c) && c[20] != 0 /* AoAc */; } catch { return false; }
        }
    }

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
        foreach (string name in new[] { "madomakase-lock-", "winomarchy-lock-" })      // the second is the old name: it stays when the admin rights for the new one were declined
            try
            {
                var service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
                Call(service, "Connect");
                Call(Call(Call(service, "GetFolder", "\\"), "GetTask", name + System.Security.Principal.WindowsIdentity.GetCurrent().User.Value), "Run", new object[] { null });
                return true;
            }
            catch { }                                                  // not there: set up by an earlier version
        return false;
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
    public static bool Sleep() { return ClassicSleep ? SetSuspendState(false, false, false) : ModernStandby && StandBy(); }

    // SetSuspendState fails with Modern Standby. Windows goes there when the display is switched off (as Sysinternals'
    // PsShutdown does it); it is locked before, as by the Start menu's "Sleep".
    static bool StandBy()
    {
        if (AsksAfterSleep())
        {
            Lock();
            for (int i = 0; i < 40 && !Locked; i++) Thread.Sleep(50);
        }
        Thread.Sleep(1000);                                             // the key or button is let go, the lock screen is there: else the display comes on again
        var w = new NativeWindow();
        w.CreateHandle(new CreateParams());
        try { SendMessage(w.Handle, 0x112 /* WM_SYSCOMMAND */, new IntPtr(0xF170 /* SC_MONITORPOWER */), new IntPtr(2)); }
        finally { w.DestroyHandle(); }
        return true;
    }

    public static bool Hibernate() { return SetSuspendState(true, false, false); }
    public static bool Restart() { return Shutdown("/r"); }
    public static bool PowerOff() { return Shutdown("/s"); }

    static bool Shutdown(string how)
    {
        string exe = Path.Combine(Environment.SystemDirectory, "shutdown.exe");
        Process.Start(new ProcessStartInfo(exe, how + " /t 0") { UseShellExecute = false, CreateNoWindow = true }).Dispose();
        return true;
    }

    // does Windows ask for the sign-in after sleep? (Settings > Accounts > Sign-in options)
    public static bool AsksAfterSleep()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
            if (k != null && Convert.ToString(k.GetValue("DelayLockInterval")) == "-1") return false;        // "Never"
        return Setting(NoGroup, AskOnWaking, 1) != 0;
    }

    // a value of the active power plan, for mains or battery, whichever it runs on
    public static uint Setting(Guid group, Guid setting, uint fallback)
    {
        IntPtr scheme;
        if (PowerGetActiveScheme(IntPtr.Zero, out scheme) != 0) return fallback;
        try
        {
            uint value;
            bool battery = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
            uint error = battery ? PowerReadDCValueIndex(IntPtr.Zero, scheme, ref group, ref setting, out value) : PowerReadACValueIndex(IntPtr.Zero, scheme, ref group, ref setting, out value);
            return error == 0 ? value : fallback;
        }
        finally { LocalFree(scheme); }
    }
}
