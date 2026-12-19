// AutoLock: locks the PC when the lid is closed and when it sleeps, while Win+L switches the layouts.
//
// Win+L can only be freed by forbidding Windows to lock at all (Set-LockKey.ps1), and then it does not lock on closing
// the lid or waking up either. The power menu has a way around that (PowerActions.Lock); this uses it at those moments,
// and only where Windows would have locked:
//   the lid is closed     unless closing it does nothing (Windows' power options)
//   the PC sleeps         before it does; Windows waits two seconds at most for an answer
//   it woke up            if that did not work in time
// Never if Windows is set to ask for no sign-in after sleep. Without the Win+L change it does nothing: Windows locks.
// Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class AutoLock
{
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr RegisterPowerSettingNotification(IntPtr window, ref Guid setting, int flags);
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, IntPtr scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, IntPtr scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

    const int WM_POWERBROADCAST = 0x218, PBT_APMSUSPEND = 4, PBT_APMRESUMESUSPEND = 7, PBT_APMRESUMEAUTOMATIC = 18, PBT_POWERSETTINGCHANGE = 0x8013;
    static Guid LidSwitch = new Guid("ba3e0f4d-b817-4094-a2d1-d56379e6a0f3");
    static Guid Buttons = new Guid("4f971e89-eebd-4455-a8de-9e59040e7347"), LidAction = new Guid("5ca83367-6e45-459f-a27b-476b1d01c936");
    static Guid NoGroup = new Guid("fea3413e-7e05-4911-9a71-700331f1c294"), AskOnWaking = new Guid("0e796bdb-100d-47d6-a2d5-f7d2daa51f51");

    static Action<string> log = delegate { };
    static Listener listener;
    static int lid = -1;                                      // 0 closed, 1 open, -1 not known yet
    static bool slept;

    // on the UI thread
    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        listener = new Listener();
        RegisterPowerSettingNotification(listener.Handle, ref LidSwitch, 0);      // tells the present state at once
    }

    // a window of its own, never shown: Windows tells only top-level windows about sleep
    sealed class Listener : NativeWindow
    {
        public Listener() { CreateHandle(new CreateParams { Caption = "winomarchy power", Style = unchecked((int)0x80000000), ExStyle = 0x80 }); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_POWERBROADCAST) try { On(m.WParam.ToInt32(), m.LParam); } catch (Exception e) { log("auto lock: " + e.Message); }
            base.WndProc(ref m);
        }
    }

    static void On(int what, IntPtr data)
    {
        if (what == PBT_POWERSETTINGCHANGE)
        {
            if (data == IntPtr.Zero || (Guid)Marshal.PtrToStructure(data, typeof(Guid)) != LidSwitch) return;
            int before = lid;
            lid = Marshal.ReadInt32(data, 20);
            log("lid: " + (lid == 0 ? "closed" : "open"));
            if (before == 1 && lid == 0 && Setting(Buttons, LidAction, 1) != 0) Lock("lid closed", 0, false);
        }
        else if (what == PBT_APMSUSPEND) { slept = true; Lock("going to sleep", 1700, false); }
        else if ((what == PBT_APMRESUMEAUTOMATIC || what == PBT_APMRESUMESUSPEND) && slept) { slept = false; Lock("woke up", 0, true); }
    }

    // ---------------------------------------------------------------- locking
    static readonly object gate = new object();

    // wait: how long to hold up Windows for it. certain: end the session at the sign-in screen if locking does not work
    static void Lock(string why, int wait, bool certain)
    {
        if (!PowerActions.LockKeyFree || PowerActions.Locked || !Asks()) return;
        var done = new ManualResetEvent(false);
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                lock (gate)                                   // the lid and the sleep after it come together
                    if (!PowerActions.Locked) log("auto lock, " + why + ": " + (PowerActions.Lock(certain) ? "locked" : "did not work"));
            }
            catch (Exception e) { log("auto lock: " + e.Message); }
            finally { done.Set(); }
        });
        if (wait > 0) done.WaitOne(wait);
    }

    // does Windows ask for the sign-in after sleep? (Settings > Accounts > Sign-in options)
    static bool Asks()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))
            if (k != null && Convert.ToString(k.GetValue("DelayLockInterval")) == "-1") return false;        // "Never"
        return Setting(NoGroup, AskOnWaking, 1) != 0;
    }

    // a value of the active power plan, for mains or battery, whichever it runs on
    static uint Setting(Guid group, Guid setting, uint fallback)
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
