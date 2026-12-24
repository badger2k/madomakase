// CursorHider: hides the mouse pointer after it has not moved for a while (like Hyprland's
// cursor:inactive_timeout) and shows it again on the next move or click. Off unless turned on in
// Madomakase Settings (Windows page): settings.json keys "hide_cursor" (bool) and "hide_cursor_seconds".
// While the pointer shows, a slow timer (0.5 s) checks whether it moved; only while it is hidden does a WinEvent hook
// report mouse moves, so it comes back at once. Nothing runs while the feature is off.
// Hiding swaps the system cursors for an empty one; Windows' own cursor scheme is reloaded to show it again
// (also when MadomakaseHelper exits, and at the next start if it ever exited while the cursor was hidden).
// Part of MadomakaseHelper.
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class CursorHider
{
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern IntPtr CreateCursor(IntPtr inst, int x, int y, int w, int h, byte[] and, byte[] xor);
    [DllImport("user32.dll")] static extern bool SetSystemCursor(IntPtr cursor, uint id);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint ui, IntPtr pv, uint winIni);
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    const int OBJID_CURSOR = -9;
    static readonly WinEventProc onMove = (h, e, w, obj, c, t, time) => { if (obj == OBJID_CURSOR) Moved(); };   // kept alive
    static IntPtr moveHook;
    const uint SPI_SETCURSORS = 0x57;

    // every standard cursor: arrow, ibeam, wait, cross, up, size*, no, hand, app starting, help, pin, person
    static readonly uint[] Ids = { 32512, 32513, 32514, 32515, 32516, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650, 32651, 32671, 32672 };

    static bool enabled, hidden;
    static int seconds = 3, lastMove = Environment.TickCount;
    static Point hiddenAt, lastPos;
    static Timer timer;
    static readonly string marker = Path.Combine(Path.GetTempPath(), "MadomakaseHelper.cursor-hidden");

    public static void Start()
    {
        if (File.Exists(marker)) Show();                 // left hidden by a previous run that was killed
        timer = new Timer { Interval = 500 };
        timer.Tick += delegate { Tick(); };
        Application.ApplicationExit += delegate { Show(); };
        AppDomain.CurrentDomain.ProcessExit += delegate { Show(); };
        LoadSettings();
    }

    // settings.json changed (MadomakaseHelper watches it) or at start
    public static void LoadSettings()
    {
        if (timer == null) return;
        try
        {
            var s = HelperSettings.Load();
            enabled = HelperSettings.Flag(s, "hide_cursor", false);
            seconds = Math.Max(1, Math.Min(60, Json.Int(Json.Get(s, "hide_cursor_seconds"), 5)));
        }
        catch { enabled = false; }
        if (enabled) { lastMove = Environment.TickCount; timer.Start(); }
        else { timer.Stop(); Show(); }
    }

    // the mouse moved while hidden (UI thread)
    static void Moved()
    {
        if (!enabled) return;
        lastMove = Environment.TickCount;
        if (hidden) Show();
    }

    static void Tick()
    {
        if (hidden)
        {
            // moves over MadomakaseHelper's own windows are not reported by the hook, and clicks never are
            Point p;
            bool clicked = (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0 || (GetAsyncKeyState(0x04) & 0x8000) != 0;
            if (clicked || (GetCursorPos(out p) && p != hiddenAt)) { lastMove = Environment.TickCount; Show(); }
            return;
        }
        Point now;                                         // moves over our own bar widgets skip the hook
        if (GetCursorPos(out now) && now != lastPos) { lastPos = now; lastMove = Environment.TickCount; return; }
        if (Fullscreen.Now) { lastMove = Environment.TickCount; return; }   // never swap the system cursors under a game
        if (unchecked(Environment.TickCount - lastMove) >= seconds * 1000) Hide();
    }

    static void Hide()
    {
        var and = new byte[32 * 4]; for (int i = 0; i < and.Length; i++) and[i] = 0xFF;   // fully transparent 32x32
        var xor = new byte[32 * 4];
        foreach (var id in Ids)
        {
            var c = CreateCursor(IntPtr.Zero, 0, 0, 32, 32, and, xor);           // SetSystemCursor takes ownership
            if (c != IntPtr.Zero) SetSystemCursor(c, id);
        }
        hidden = true;
        GetCursorPos(out hiddenAt);
        timer.Interval = 250;                              // clicks are polled while hidden
        if (moveHook == IntPtr.Zero) moveHook = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, onMove, 0, 0, 0);
        try { File.WriteAllText(marker, ""); } catch { }
    }

    static void Show()
    {
        if (!hidden && !File.Exists(marker)) return;
        SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, 0);   // reload the user's cursor scheme
        hidden = false;
        if (moveHook != IntPtr.Zero) { UnhookWinEvent(moveHook); moveHook = IntPtr.Zero; }
        if (timer != null) timer.Interval = 500;
        try { File.Delete(marker); } catch { }
    }
}
