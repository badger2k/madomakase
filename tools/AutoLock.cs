// AutoLock: locks the PC when the lid is closed and when it sleeps, while Win+L switches the layouts.
//
// Win+L can only be freed by forbidding Windows to lock at all (Set-LockKey.ps1), and then it does not lock on closing
// the lid or waking up either. The power menu has a way around that (PowerActions.Lock); this uses it at those moments,
// and only where Windows would have locked:
//   the lid is closed     unless closing it does nothing (Windows' power options)
//   the PC sleeps         before it does; Windows waits two seconds at most for an answer
//   it woke up            if that did not work in time
// Never if Windows is set to ask for no sign-in after sleep. Without the Win+L change it does nothing: Windows locks.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class AutoLock
{
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr RegisterPowerSettingNotification(IntPtr window, ref Guid setting, int flags);

    const int WM_POWERBROADCAST = 0x218, PBT_APMSUSPEND = 4, PBT_APMRESUMESUSPEND = 7, PBT_APMRESUMEAUTOMATIC = 18, PBT_POWERSETTINGCHANGE = 0x8013;
    static Guid LidSwitch = new Guid("ba3e0f4d-b817-4094-a2d1-d56379e6a0f3");
    static Guid Buttons = new Guid("4f971e89-eebd-4455-a8de-9e59040e7347"), LidAction = new Guid("5ca83367-6e45-459f-a27b-476b1d01c936");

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
        public Listener() { CreateHandle(new CreateParams { Caption = "madomakase power", Style = unchecked((int)0x80000000), ExStyle = 0x80 }); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_POWERBROADCAST) try { On(m.WParam.ToInt32(), m.LParam); } catch (Exception e) { log(ErrorLog.Add("auto lock", e)); }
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
            if (before == 1 && lid == 0 && PowerActions.Setting(Buttons, LidAction, 1) != 0) Lock("lid closed", 0, false);
        }
        else if (what == PBT_APMSUSPEND) { slept = true; Lock("going to sleep", 1700, false); }
        else if ((what == PBT_APMRESUMEAUTOMATIC || what == PBT_APMRESUMESUSPEND) && slept) { slept = false; Lock("woke up", 0, true); }
    }

    // ---------------------------------------------------------------- locking
    static readonly object gate = new object();

    // wait: how long to hold up Windows for it. certain: end the session at the sign-in screen if locking does not work
    static void Lock(string why, int wait, bool certain)
    {
        if (!PowerActions.LockKeyFree || PowerActions.Locked || !PowerActions.AsksAfterSleep()) return;
        var done = new ManualResetEvent(false);
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                lock (gate)                                   // the lid and the sleep after it come together
                    if (!PowerActions.Locked) log("auto lock, " + why + ": " + (PowerActions.Lock(certain) ? "locked" : "did not work"));
            }
            catch (Exception e) { log(ErrorLog.Add("auto lock", e)); }
            finally { done.Set(); }
        });
        if (wait > 0) done.WaitOne(wait);
    }
}
