// Caffeine: keeps the PC awake for a while, for the bar's widget and a shortcut.
//
//   MadomakaseHelper.exe --caffeine on | off | toggle | <minutes>     toggle also says so in a notice (for a shortcut)
//   MadomakaseHelper.exe --caffeine display | no-display
//
// The running helper asks Windows for it (a power request, "powercfg /requests" shows it with its reason), so it ends with
// the helper at the latest. Whether the display stays on, too, is settings.json "caffeine_display" (default: yes). Closing
// the lid and Sleep in the power menu still work. It ends by itself
//   after the minutes,
//   on battery, when that falls below 20 percent (not when it was started below that),
//   when the user signs out: what is asked for is in a key of the registry that Windows keeps until then only.
// caffeine.json next to settings.json is for the widget: {"on":true,"until":0,"display":true}; until: ms since 1970, 0: open.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Caffeine
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Reason { public uint Version, Flags; [MarshalAs(UnmanagedType.LPWStr)] public string Text; }
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr PowerCreateRequest(ref Reason why);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool PowerSetRequest(IntPtr request, int type);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool PowerClearRequest(IntPtr request, int type);
    const int Display = 0, System_ = 1, Low = 20;

    public const string DisplayKey = "caffeine_display";
    const string Session = @"Software\madomakase-session", Value = "caffeine", EventName = @"Local\MadomakaseHelper.Caffeine";
    static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    static long Now { get { return (long)(DateTime.UtcNow - Epoch).TotalMilliseconds; } }
    static string FilePath { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "caffeine.json"); } }

    // ---------------------------------------------------------------- what is asked for; -1: off, 0: until switched off
    static long Asked
    {
        get
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Session))
            {
                long until;
                string s = k == null ? null : k.GetValue(Value) as string;
                return s != null && long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out until) && (until == 0 || until > Now) ? until : -1;
            }
        }
        set
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Session, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile))
                if (value < 0) k.DeleteValue(Value, false); else k.SetValue(Value, value.ToString(CultureInfo.InvariantCulture));
        }
    }

    // --caffeine (a process of its own, started by the widget or a shortcut)
    public static int Command(string what)
    {
        if (what == "display" || what == "no-display")
        {
            var s = HelperSettings.Load();
            s[DisplayKey] = what == "display";
            HelperSettings.Save(s);                                 // the running helper sees it
            return 0;
        }
        int minutes = 0;
        bool toggle = what == "toggle", on = what == "on" || toggle && Asked < 0;
        if (!on && !toggle && what != "off" && !(int.TryParse(what, NumberStyles.None, CultureInfo.InvariantCulture, out minutes) && minutes > 0 && minutes <= 24 * 60)) return 2;
        EventWaitHandle changed;
        if (!EventWaitHandle.TryOpenExisting(EventName, out changed)) return 1;              // no helper: nobody would do it
        using (changed)
        {
            Asked = minutes > 0 ? Now + minutes * 60000L : on ? 0 : -1;
            changed.Set();
        }
        if (toggle) LayoutToast.Tell(on ? "The PC stays awake" : "The PC may sleep again", on ? "Until you switch it off" : "Caffeine is off");
        return 0;
    }

    // ---------------------------------------------------------------- the running helper
    static readonly object gate = new object();
    static Action<string> log = delegate { };
    static EventWaitHandle asked;
    static System.Threading.Timer end;
    static IntPtr request;
    static bool awake, lit, enough;                                 // what Windows was asked for; the battery was above the limit

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        asked = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        end = new System.Threading.Timer(delegate { Look(); });
        ThreadPool.RegisterWaitForSingleObject(asked, delegate { Look(); }, null, Timeout.Infinite, false);
        Look();
    }

    // something may have changed: a command, the time, the settings, the battery, the PC woke up
    public static void Look()
    {
        if (asked == null) return;
        lock (gate)
            try
            {
                long until = Asked;
                if (until >= 0)
                {
                    var p = SystemInformation.PowerStatus;
                    bool low = p.PowerLineStatus == PowerLineStatus.Offline && p.BatteryLifePercent * 100 < Low;
                    if (!low) enough = true;
                    else if (enough) { Asked = until = -1; LayoutToast.Tell("The PC may sleep again", "The battery is below " + Low + " %"); }
                }
                else enough = false;
                bool on = until >= 0, display = HelperSettings.Flag(HelperSettings.Load(), DisplayKey, true);
                Set(System_, on, ref awake);
                Set(Display, on && display, ref lit);
                end.Change(until > 0 ? Math.Min(int.MaxValue, Math.Max(0, until - Now) + 500) : Timeout.Infinite, Timeout.Infinite);
                Publish("{\"on\":" + (on ? "true" : "false") + ",\"until\":" + Math.Max(0, until).ToString(CultureInfo.InvariantCulture) + ",\"display\":" + (display ? "true" : "false") + "}");
            }
            catch (Exception e) { log(ErrorLog.Add("caffeine", e)); }
    }

    static void Set(int type, bool on, ref bool now)
    {
        if (on == now) return;
        if (request == IntPtr.Zero)
        {
            var why = new Reason { Flags = 1, Text = "madomakase: Caffeine is on" };
            var made = PowerCreateRequest(ref why);
            if (made == new IntPtr(-1)) throw new System.ComponentModel.Win32Exception();
            request = made;
        }
        if (!(on ? PowerSetRequest(request, type) : PowerClearRequest(request, type))) throw new System.ComponentModel.Win32Exception();
        now = on;
        log("caffeine: " + (type == Display ? "display " : "") + (on ? "on" : "off"));
    }

    static void Publish(string json)
    {
        for (int i = 0; i < 5; i++)
            try { if (!File.Exists(FilePath) || File.ReadAllText(FilePath) != json) File.WriteAllText(FilePath, json, new UTF8Encoding(false)); return; }
            catch (IOException) { Thread.Sleep(20); }                                 // the bar is reading it
    }
}
