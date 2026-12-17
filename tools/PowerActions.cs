// PowerActions: lock, sign off, sleep, hibernate, restart, shut down, for the power menu (Win+Esc, OmarchySettings --panel power).
// Programs with unsaved work can hold up signing off, a restart or shutdown: Windows asks, nothing is forced.
// Part of OmarchySettings. C# 5, ASCII only.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

static class PowerActions
{
    [DllImport("user32.dll", SetLastError = true)] static extern bool LockWorkStation();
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

    // While Windows refuses to lock, disconnecting the session does the same: programs keep running, the sign-in screen
    // comes up and wants the password or PIN.
    public static bool Lock()
    {
        return LockKeyFree ? WTSDisconnectSession(IntPtr.Zero, -1 /* this session */, false) : LockWorkStation();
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
