// HoverFocus: keeps Windows' own focus follows mouse ("Activate a window by hovering over it") switched on
// when that is the chosen mode (the default). Something at sign-in may switch it off again, so it is checked every
// 10 seconds (one cheap SystemParametersInfo call). Mode: settings.json
// "focus_follows_mouse": "windows" (default), "glazewm" (GlazeWM's focus_follows_cursor) or "off"; Settings writes it.
// While a fullscreen app (a game) is in front it is paused (in memory only, nothing broadcast): moving the mouse onto
// another monitor must not take the focus from the game, which would minimise it. It comes back when the game goes.
// While tiling is off, everywhere or on some workspaces, it is off as well, also in memory only (see MouseRules.cs).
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
        Check();                                           // first: it also repairs what Windows has saved
        Apply();
        timer.Enabled = mode == "windows";                 // nothing to watch in the other modes
    }

    public static bool Wished { get { return mode != "off"; } }           // in either way

    // on or off as it should be right now; in memory only: no broadcast, and the next sign-in starts as before
    public static void Apply()
    {
        if (mode != "windows") return;                     // not ours to set
        bool on = !paused && !Held && !MouseRules.Some;
        if (On != on) SystemParametersInfo(SET, 0, new IntPtr(on ? 1 : 0), 0);
    }

    public static bool On { get { int now = 0; SystemParametersInfo(GET, 0, ref now, 0); return now != 0; } }

    // off for the moment while the mouse is over something that a mere touch must not focus (Scroller)
    public static bool Held { get; private set; }

    public static void Hold(bool hold)
    {
        if (hold == Held) return;
        Held = hold;
        Apply();
    }

    static bool paused;

    static void Pause(bool game)
    {
        paused = game;
        Apply();
    }

    static void Check()
    {
        if (mode != "windows" || paused || Held) return;
        if (MouseRules.Some) { Apply(); return; }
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
