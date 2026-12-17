// HoverFocus: keeps Windows' own focus follows mouse ("Activate a window by hovering over it") switched on
// when that is the chosen mode (the default). Something at sign-in may switch it off again, so it is checked every
// 10 seconds (one cheap SystemParametersInfo call). Mode: settings.json
// "focus_follows_mouse": "windows" (default), "glazewm" (GlazeWM's focus_follows_cursor) or "off"; Settings writes it.
// While a fullscreen app (a game) is in front it is paused (in memory only, nothing broadcast): moving the mouse onto
// another monitor must not take the focus from the game, which would minimise it. It comes back when the game goes.
// Part of OmarchyHelper.
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class HoverFocus
{
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint ui, ref int pv, uint winIni);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint ui, IntPtr pv, uint winIni);
    const uint GET = 0x1000, SET = 0x1001, SET_ZORDER = 0x100D, SET_TIMEOUT = 0x2003, SAVE = 0x1 | 0x2;

    static Action<string> log = delegate { };
    static string mode = "windows";
    static Timer timer;

    public static void Start(Action<string> logger)
    {
        log = logger;
        timer = new Timer { Interval = 10000 };
        timer.Tick += delegate { Check(); };
        Fullscreen.Changed += Pause;
        LoadSettings();
    }

    public static string Mode(System.Collections.Generic.Dictionary<string, object> s)
    {
        var m = Json.Get(s, "focus_follows_mouse") as string;
        return m == "glazewm" || m == "off" ? m : "windows";   // anything else: Windows' own
    }

    // settings.json changed (OmarchyHelper watches it) or at start
    public static void LoadSettings()
    {
        if (timer == null) return;
        try { mode = Mode(HelperSettings.Load()); } catch { }
        timer.Enabled = mode == "windows";                 // nothing to watch in the other modes
        Check();
    }

    // off for the moment while the mouse is over something that a mere touch must not focus (Scroller)
    public static bool Held { get; private set; }

    public static void Hold(bool hold)
    {
        if (hold == Held) return;
        Held = hold;
        if (mode != "windows" || paused) return;
        SystemParametersInfo(SET, 0, new IntPtr(hold ? 0 : 1), 0);         // in memory only
    }

    static bool paused;

    static void Pause(bool game)
    {
        if (game && mode == "windows" && !paused)
        {
            SystemParametersInfo(SET, 0, IntPtr.Zero, 0);                 // off, in memory only: no broadcast to the game
            paused = true;
        }
        else if (!game && paused)
        {
            paused = false;
            if (mode == "windows") SystemParametersInfo(SET, 0, new IntPtr(1), 0);
        }
    }

    static void Check()
    {
        if (mode != "windows" || paused || Held) return;
        try
        {
            int on = 0;
            SystemParametersInfo(GET, 0, ref on, 0);
            if (on != 0) return;
            SystemParametersInfo(SET, 0, new IntPtr(1), SAVE);
            SystemParametersInfo(SET_ZORDER, 0, IntPtr.Zero, SAVE);       // focus only, never bring to front
            SystemParametersInfo(SET_TIMEOUT, 0, new IntPtr(150), SAVE);   // crossing the gaps does nothing
            log("hover focus: was off, switched Windows' focus follows mouse back on");
        }
        catch { }
    }
}
