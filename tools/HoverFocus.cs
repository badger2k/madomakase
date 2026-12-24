// HoverFocus: which kind of "focus follows mouse" there is, settings.json "focus_follows_mouse": "windows" (default: every
// window), "glazewm" (GlazeWM's focus_follows_cursor, the windows it manages) or "off".
//
// "windows" is done by MouseRules.cs and not by Windows' own setting ("Activate a window by hovering over it") any more:
// while that is on, Windows also pulls the mouse onto every window that is activated in another way, by a shortcut or by a
// click on a workspace in the bar, whatever "mouse follows focus" says. So it is kept off, in memory only: no broadcast,
// and what was saved stays. Something at sign-in may switch it on again, so it is looked at every 10 seconds.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class HoverFocus
{
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint ui, ref int pv, uint winIni);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint ui, IntPtr pv, uint winIni);
    const uint GET = 0x1000, SET = 0x1001;

    static Action<string> log = delegate { };
    static Timer timer;
    static volatile string mode = "windows";

    public static void Start(Action<string> logger)
    {
        log = logger;
        timer = new Timer { Interval = 10000 };
        timer.Tick += delegate { WindowsOff(); };
        LoadSettings();
    }

    public static string Mode(System.Collections.Generic.Dictionary<string, object> s)
    {
        var m = Json.Get(s, "focus_follows_mouse") as string;
        return m == "glazewm" || m == "off" ? m : "windows";   // anything else: every window
    }

    // settings.json changed (MadomakaseHelper watches it) or at start
    public static void LoadSettings()
    {
        if (timer == null) return;
        try { mode = Mode(HelperSettings.Load()); } catch { }
        timer.Enabled = mode == "windows";                     // in the other modes the setting is the user's own
        WindowsOff();
    }

    static void WindowsOff()
    {
        if (mode != "windows") return;
        int on = 0;
        SystemParametersInfo(GET, 0, ref on, 0);
        if (on == 0) return;
        SystemParametersInfo(SET, 0, IntPtr.Zero, 0);
        log("hover focus: Windows' own switched off, the helper does it");
    }

    // off for the moment while the mouse is over something that a mere touch must not focus (Scroller)
    public static bool Held { get; private set; }
    public static void Hold(bool hold) { Held = hold; }
}
