// WorkArea: with tiling off (FloatingWorkspaces, settings.json "tiling": false) maximised windows stop below the bar.
//
// The helper reserves the bar's strip on every monitor then, as a taskbar does (an invisible "app bar" per monitor):
// Windows' own maximise and Snap go by it. Only setting the work area is not enough, Snap does not notice that; and
// YASB's own "reserve_space" had no effect when it was switched on while running. GlazeWM however places a maximised
// window over the whole monitor (its fullscreen state ignores the work area), so a maximised window that covers the bar
// is moved into the work area, the way Windows itself maximises. Runs on the helper's UI thread; does nothing while tiling is on or a game is in front.
// Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Runtime.InteropServices;
using System.Threading;

static class WorkArea
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] struct WINDOWINFO { public int cbSize; public RECT rcWindow, rcClient; public uint dwStyle, dwExStyle, dwWindowStatus, cxWindowBorders, cyWindowBorders; public ushort atomWindowType, wCreatorVersion; }
    delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern bool GetWindowInfo(IntPtr h, ref WINDOWINFO wi);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);

    // ---------------------------------------------------------------- the bar's strip
    [StructLayout(LayoutKind.Sequential)] struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public RECT rc; public IntPtr lParam; }
    delegate bool MonitorProc(IntPtr monitor, IntPtr dc, ref RECT rect, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
    [DllImport("shell32.dll")] static extern UIntPtr SHAppBarMessage(uint message, ref APPBARDATA data);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_SETPOS = 3, ABE_TOP = 1, ABE_BOTTOM = 3;
    const int WS_POPUP = unchecked((int)0x80000000), WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

    sealed class Strip : System.Windows.Forms.NativeWindow { public RECT Place; public bool Bottom; }
    static readonly System.Collections.Generic.List<Strip> strips = new System.Collections.Generic.List<Strip>();
    static int reservedAt;

    static bool Same(RECT a, RECT b) { return a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom; }

    // Reserves the bar's strip on every monitor. Does nothing while that is so already; monitors, the bar's height or
    // edge changed, or Explorer started again: anew.
    static void Reserve()
    {
        int bar = 30;
        bool bottom = false;
        try { var l = Json.ReadFile(HelperSettings.LayoutFile); bar = BarConfig.Height(l); bottom = BarConfig.Bottom(l); } catch { }
        var want = new System.Collections.Generic.List<RECT>();
        bool free = true;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, ref RECT unused, IntPtr d)
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(m, ref mi)) return true;
            uint dpi = 96, y;
            try { if (GetDpiForMonitor(m, 0, out dpi, out y) != 0) dpi = 96; } catch { }
            int height = (int)Math.Round(bar * dpi / 96.0);
            RECT r = mi.rcMonitor;
            if (bottom) r.Top = r.Bottom - height; else r.Bottom = r.Top + height;
            want.Add(r);
            if (bottom ? mi.rcWork.Bottom > r.Top : mi.rcWork.Top < r.Bottom) free = false;
            return true;
        }, IntPtr.Zero);
        bool same = want.Count == strips.Count;
        for (int i = 0; same && i < want.Count; i++) same = strips[i].Bottom == bottom && Same(strips[i].Place, want[i]);
        // right places, but Windows does not keep them free (Explorer restarted): again, not more often than every 10 s
        if (same && (free || unchecked(Environment.TickCount - reservedAt) < 10000)) return;
        Release();
        foreach (var r in want)
        {
            var s = new Strip { Place = r, Bottom = bottom };
            s.CreateHandle(new System.Windows.Forms.CreateParams { Caption = "winomarchy bar space", X = r.Left, Y = r.Top, Width = r.Right - r.Left, Height = r.Bottom - r.Top, Style = WS_POPUP, ExStyle = WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE });
            var data = Data(s);
            bool ok = SHAppBarMessage(ABM_NEW, ref data) != UIntPtr.Zero;
            data = Data(s);
            SHAppBarMessage(ABM_SETPOS, ref data);
            strips.Add(s);
            log("bar space reserved: " + r.Left + "," + r.Top + "," + r.Right + "," + r.Bottom + (ok ? "" : " (refused)"));
        }
        reservedAt = Environment.TickCount;
    }

    static APPBARDATA Data(Strip s)
    {
        return new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = s.Handle, uCallbackMessage = 0x8123, uEdge = s.Bottom ? ABE_BOTTOM : ABE_TOP, rc = s.Place };
    }

    static void Release()
    {
        foreach (var s in strips)
        {
            var data = Data(s);
            SHAppBarMessage(ABM_REMOVE, ref data);
            s.DestroyHandle();
        }
        if (strips.Count > 0) log("bar space given back");
        strips.Clear();
    }

    const uint MONITOR_DEFAULTTONEAREST = 2, GA_ROOT = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10;
    const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B, WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
    const int OBJID_WINDOW = 0;

    static Action<string> log = delegate { };
    static bool enabled;
    static SynchronizationContext ui;
    static System.Windows.Forms.Timer timer;
    static readonly WinEventProc hookProc = OnLocationChange;                           // keep the delegate alive

    // Call on the UI thread (message loop), after its SynchronizationContext is set.
    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        ui = SynchronizationContext.Current;
        Fullscreen.Changed += delegate { Sync(); };              // a game came or went: hook off / on at once
        timer = new System.Windows.Forms.Timer { Interval = 2000 };
        System.Windows.Forms.Application.ApplicationExit += delegate { Release(); };
        timer.Tick += delegate { Sync(); };
    }

    // Tiling off: keep maximised windows below the bar. Safe to call from any thread.
    public static void SetEnabled(bool on)
    {
        if (ui == null) { enabled = on; return; }
        ui.Post(delegate { if (enabled == on) return; enabled = on; timer.Enabled = on; if (!on) Release(); Sync(); }, null);
    }

    static void Sync()
    {
        try
        {
            bool game = Fullscreen.Active;
            // Window moves are only watched while tiling is off and no game is in front: the hook is called for every
            // window move and every mouse move in the whole system.
            Watch(enabled && !game);
            if (enabled && !game) { Reserve(); FixMaximized(); }
        }
        catch (Exception e) { log("work area: " + e.Message); }
    }

    static IntPtr locationHook;
    static void Watch(bool on)
    {
        if (on && locationHook == IntPtr.Zero)
            locationHook = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, hookProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        else if (!on && locationHook != IntPtr.Zero) { UnhookWinEvent(locationHook); locationHook = IntPtr.Zero; }
    }

    // ---------------------------------------------------------------- maximised windows
    static void OnLocationChange(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (!enabled || idObject != OBJID_WINDOW || idChild != 0 || hwnd == IntPtr.Zero) return;
        if (!IsZoomed(hwnd) || GetAncestor(hwnd, GA_ROOT) != hwnd) return;
        if (Fullscreen.Active) return;
        try { FixMaximized(hwnd); } catch { }
    }

    static void FixMaximized()
    {
        EnumWindows(delegate(IntPtr h, IntPtr l) { if (IsWindowVisible(h) && IsZoomed(h)) FixMaximized(h); return true; }, IntPtr.Zero);
    }

    // A maximised window whose client area starts above the work area (GlazeWM put it over the whole monitor): place
    // it the way Windows maximises, the work area grown by the window's border on every side. (DWM's frame bounds do
    // not help here: for a maximised window they include the border that hangs off the work area.)
    static void FixMaximized(IntPtr h)
    {
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
        if (!GetMonitorInfo(MonitorFromWindow(h, MONITOR_DEFAULTTONEAREST), ref mi)) return;
        RECT work = mi.rcWork;
        if (work.Top == mi.rcMonitor.Top && work.Bottom == mi.rcMonitor.Bottom) return;   // nothing reserved on this monitor
        var client = new POINT();
        var wi = new WINDOWINFO { cbSize = Marshal.SizeOf(typeof(WINDOWINFO)) };
        if (!ClientToScreen(h, ref client) || !GetWindowInfo(h, ref wi)) return;
        if (client.Y >= work.Top && wi.rcClient.Bottom <= work.Bottom) return;             // clear of the bar, at the top or bottom
        int bx = (int)wi.cxWindowBorders, by = (int)wi.cyWindowBorders;
        RECT r = wi.rcWindow;
        if (r.Left == work.Left - bx && r.Top == work.Top - by && r.Right == work.Right + bx && r.Bottom == work.Bottom + by) return;   // already there
        SetWindowPos(h, IntPtr.Zero, work.Left - bx, work.Top - by, work.Right - work.Left + 2 * bx, work.Bottom - work.Top + 2 * by,
                     SWP_NOZORDER | SWP_NOACTIVATE);
        log("maximised window " + h + " moved clear of the bar");
    }
}
