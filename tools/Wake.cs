// Wake: the PC woke up from sleep or hibernation. The bar then draws itself anew, because some of its widgets keep showing
// what was true before (the battery most of all), Caffeine looks whether its time is over, Remind and Timers whether something was due.
//
// Windows says when it wakes up, but with Modern Standby not always to every program; so the display coming on is a sign,
// too. Whether the PC really slept is told by two clocks of Windows: one stands still during sleep, the other does not.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class Wake
{
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr RegisterPowerSettingNotification(IntPtr window, ref Guid setting, int flags);
    [DllImport("kernel32.dll")] static extern bool QueryUnbiasedInterruptTime(out ulong time);
    [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
    const int WM_TIMECHANGE = 0x1E, WM_POWERBROADCAST = 0x218, PBT_APMRESUMESUSPEND = 7, PBT_APMPOWERSTATUSCHANGE = 10, PBT_APMRESUMEAUTOMATIC = 18, PBT_POWERSETTINGCHANGE = 0x8013;
    static Guid DisplayState = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47");
    const long Short = 30000;                                       // asleep for less than that: nothing is out of date

    static Action<string> log = delegate { };
    static Listener listener;
    static System.Threading.Timer soon;
    static long asleep;                                             // since the PC started, as of the last look (ms)

    // on the UI thread
    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        asleep = Asleep();
        soon = new System.Threading.Timer(delegate { try { Look(); } catch (Exception e) { log(ErrorLog.Add("wake", e)); } });
        listener = new Listener();
        RegisterPowerSettingNotification(listener.Handle, ref DisplayState, 0);
    }

    static long Asleep()
    {
        ulong awake;
        QueryUnbiasedInterruptTime(out awake);
        return (long)GetTickCount64() - (long)(awake / 10000);
    }

    // a window of its own, never shown: Windows tells only top-level windows about sleep
    sealed class Listener : NativeWindow
    {
        public Listener() { CreateHandle(new CreateParams { Caption = "madomakase wake", Style = unchecked((int)0x80000000), ExStyle = 0x80 }); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_POWERBROADCAST)
            {
                int what = m.WParam.ToInt32();
                if (what == PBT_APMPOWERSTATUSCHANGE) ThreadPool.QueueUserWorkItem(delegate { Caffeine.Look(); });
                else if (what == PBT_APMRESUMEAUTOMATIC || what == PBT_APMRESUMESUSPEND || what == PBT_POWERSETTINGCHANGE) soon.Change(2500, Timeout.Infinite);      // the graphics and the monitors first
            }
            else if (m.Msg == WM_TIMECHANGE) ThreadPool.QueueUserWorkItem(delegate { Remind.Look(); Timers.Look(true); });      // somebody set the clock
            base.WndProc(ref m);
        }
    }

    static void Look()
    {
        long now = Asleep(), slept = now - asleep;
        asleep = now;
        if (slept < Short) return;
        log("woke up after " + slept / 1000 + " s: the bar draws itself anew");
        BarConfig.Again();
        Caffeine.Look();
        Remind.Look();
        Timers.Look(false);
    }
}
