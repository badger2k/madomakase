// WorkArea: with tiling off (FloatingWorkspaces, settings.json "tiling": false) Windows' own maximise and Snap
// keep clear of the bar.
//
// The bar itself does not reserve screen space (zpack.json dockToEdge is off: with tiling on, GlazeWM keeps the
// windows below the bar with its top gap, and a reserved strip would double that gap). With tiling off the helper
// registers an invisible app bar (SHAppBarMessage, the way the taskbar and docked bars do it) along the top of each
// monitor that shows a bar, as tall as the bar. Explorer then takes that strip out of the work area that maximise
// and Snap use. (Setting the work area directly with SPI_SETWORKAREA does not last: Explorer resets it within a
// fraction of a second.) The app bars are checked every 2 s (Explorer can drop them, e.g. after a fullscreen game,
// and the bar can change height) and removed when tiling is switched on again or the helper exits.
// GlazeWM places a maximised window over the whole monitor (its fullscreen state ignores the work area), so a
// maximised window that covers the bar is moved into the work area, the way Windows itself maximises.
// Everything runs on the helper's UI thread (the app bar windows get Explorer's notifications there).
// Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class WorkArea
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct WINDOWINFO { public int cbSize; public RECT rcWindow, rcClient; public uint dwStyle, dwExStyle, dwWindowStatus, cxWindowBorders, cyWindowBorders; public ushort atomWindowType, wCreatorVersion; }
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern bool GetWindowInfo(IntPtr h, ref WINDOWINFO wi);
    [StructLayout(LayoutKind.Sequential)] struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public RECT rc; public IntPtr lParam; }
    delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref RECT rect, IntPtr data);
    delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);

    const uint ABM_NEW = 0, ABM_REMOVE = 1, ABM_QUERYPOS = 2, ABM_SETPOS = 3, ABE_TOP = 1, ABN_POSCHANGED = 1;
    const int CallbackMessage = 0x0400 + 0x2F1;                  // WM_USER + n: Explorer's notifications
    const uint MONITOR_DEFAULTTONEAREST = 2, GA_ROOT = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10;
    const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B, WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
    const int OBJID_WINDOW = 0, DWMWA_EXTENDED_FRAME_BOUNDS = 9;

    static Action<string> log = delegate { };
    static bool enabled;
    static SynchronizationContext ui;
    static System.Windows.Forms.Timer timer;
    static readonly Dictionary<IntPtr, AppBar> bars = new Dictionary<IntPtr, AppBar>();   // monitor -> its app bar
    static readonly WinEventProc hookProc = OnLocationChange;                           // keep the delegate alive

    // Call on the UI thread (message loop), after its SynchronizationContext is set.
    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        ui = SynchronizationContext.Current;
        Fullscreen.Changed += delegate { Sync(); };              // a game came or went: hook off / on at once
        timer = new System.Windows.Forms.Timer { Interval = 2000 };
        timer.Tick += delegate { Sync(); };
        timer.Start();
        Application.ApplicationExit += delegate { RemoveAll(); };
        AppDomain.CurrentDomain.ProcessExit += delegate { RemoveAll(); };
    }

    // The bar is being restarted (MonitorLayout): keep the reserved strips for up to 15 s while its windows are
    // missing, so maximised windows do not jump up and down. Safe to call from any thread.
    static volatile int keepSince = Environment.TickCount - 60000;
    public static void KeepThroughRestart() { keepSince = Environment.TickCount; }

    // Tiling off: reserve the bar's strip. Safe to call from any thread.
    public static void SetEnabled(bool on)
    {
        if (ui == null) { enabled = on; return; }
        ui.Post(delegate { if (enabled == on) return; enabled = on; Sync(); }, null);
    }

    // ---------------------------------------------------------------- app bars
    static void Sync()
    {
        try
        {
            bool game = Fullscreen.Active;
            // Window moves are only watched while tiling is off and no game is in front: the hook is called for every
            // window move and every mouse move in the whole system.
            Watch(enabled && !game);
            if (game) return;                                 // a game in front: nothing that broadcasts or moves (see Fullscreen.cs)
            var want = enabled ? BarBottoms() : new Dictionary<IntPtr, int>();
            bool grace = enabled && Environment.TickCount - keepSince < 15000;
            foreach (var m in new List<IntPtr>(bars.Keys))
            {
                if (want.ContainsKey(m)) continue;
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (grace && GetMonitorInfo(m, ref mi)) continue;     // the bar is restarting: keep its space meanwhile
                bars[m].Remove(); bars.Remove(m); log("work area: monitor " + m + " given back");
            }
            foreach (var kv in want)
            {
                AppBar bar;
                if (!bars.TryGetValue(kv.Key, out bar)) { bar = new AppBar(kv.Key); bars[kv.Key] = bar; }
                bar.Ensure(kv.Value);
            }
            if (enabled) FixMaximized();
        }
        catch (Exception e) { log("work area: " + e.Message); }
    }

    static void RemoveAll()
    {
        foreach (var b in bars.Values) try { b.Remove(); } catch { }
        bars.Clear();
    }

    // One invisible app bar window along the top of a monitor.
    class AppBar : NativeWindow
    {
        readonly IntPtr monitor;
        bool registered;
        int height;

        public AppBar(IntPtr monitor)
        {
            this.monitor = monitor;
            CreateHandle(new CreateParams { Caption = "Winomarchy bar space", Style = unchecked((int)0x80000000) /* WS_POPUP */, ExStyle = 0x80 | 0x08000000 /* TOOLWINDOW | NOACTIVATE */ });
        }

        APPBARDATA Data() { return new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)), hWnd = Handle, uCallbackMessage = CallbackMessage, uEdge = ABE_TOP }; }

        // bottom: the bar's bottom edge (real pixels). Registers or re-applies when the work area lost the strip.
        public void Ensure(int bottom)
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(monitor, ref mi)) return;
            int h = bottom - mi.rcMonitor.Top;
            if (h <= 0) return;
            if (registered && h == height && mi.rcWork.Top >= bottom) return;     // in place
            var d = Data();
            if (!registered)
            {
                registered = SHAppBarMessage(ABM_NEW, ref d) != IntPtr.Zero;
                if (!registered) { log("work area: Explorer refused the app bar"); return; }
            }
            height = h;
            Place(mi.rcMonitor);
            log("work area: monitor " + monitor + " keeps " + h + " px free for the bar");
        }

        void Place(RECT screen)
        {
            var d = Data();
            d.rc = new RECT { Left = screen.Left, Top = screen.Top, Right = screen.Right, Bottom = screen.Top + height };
            SHAppBarMessage(ABM_QUERYPOS, ref d);
            d.rc.Bottom = d.rc.Top + height;                                         // Explorer may move the top down
            SHAppBarMessage(ABM_SETPOS, ref d);
        }

        public void Remove()
        {
            if (registered) { var d = Data(); SHAppBarMessage(ABM_REMOVE, ref d); registered = false; }
            DestroyHandle();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == CallbackMessage && m.WParam.ToInt64() == ABN_POSCHANGED && registered && !Fullscreen.Active)
            {
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (GetMonitorInfo(monitor, ref mi)) Place(mi.rcMonitor);
                return;
            }
            base.WndProc(ref m);
        }
    }

    // Bottom edge of the bar on each monitor: a visible zebar window along the top of the monitor.
    static IntPtr locationHook;
    static void Watch(bool on)
    {
        if (on && locationHook == IntPtr.Zero)
            locationHook = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, hookProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        else if (!on && locationHook != IntPtr.Zero) { UnhookWinEvent(locationHook); locationHook = IntPtr.Zero; }
    }

    // Zebar's process ids, looked up again only when its bars are not found (it was restarted) or once a minute:
    // listing all processes every 2 s would be wasted work.
    static HashSet<uint> zebar = new HashSet<uint>();
    static int zebarAt = Environment.TickCount - 600000;

    static Dictionary<IntPtr, int> BarBottoms()
    {
        var result = BarBottoms(zebar);
        if (result.Count > 0 && unchecked(Environment.TickCount - zebarAt) < 60000) return result;
        var pids = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName("zebar")) { pids.Add((uint)p.Id); p.Dispose(); }
        zebar = pids; zebarAt = Environment.TickCount;
        return BarBottoms(pids);
    }

    static Dictionary<IntPtr, int> BarBottoms(HashSet<uint> pids)
    {
        var result = new Dictionary<IntPtr, int>();
        if (pids.Count == 0) return result;
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (!pids.Contains(pid) || !IsWindowVisible(h)) return true;
            RECT r;
            if (!Frame(h, out r)) return true;
            IntPtr m = MonitorFromWindow(h, MONITOR_DEFAULTTONEAREST);
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(m, ref mi)) return true;
            int width = mi.rcMonitor.Right - mi.rcMonitor.Left, height = mi.rcMonitor.Bottom - mi.rcMonitor.Top;
            bool topBar = Math.Abs(r.Top - mi.rcMonitor.Top) <= 16 && r.Right - r.Left >= width / 2 && r.Bottom > mi.rcMonitor.Top && r.Bottom - r.Top < height / 4;
            if (!topBar) return true;
            int old;
            if (!result.TryGetValue(m, out old) || r.Bottom > old) result[m] = r.Bottom;
            return true;
        }, IntPtr.Zero);
        return result;
    }

    static bool Frame(IntPtr h, out RECT r)
    {
        if (DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(RECT))) == 0) return true;
        return GetWindowRect(h, out r);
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
        if (work.Top == mi.rcMonitor.Top) return;                     // nothing reserved on this monitor
        var client = new POINT();
        if (!ClientToScreen(h, ref client) || client.Y >= work.Top) return;
        var wi = new WINDOWINFO { cbSize = Marshal.SizeOf(typeof(WINDOWINFO)) };
        if (!GetWindowInfo(h, ref wi)) return;
        int bx = (int)wi.cxWindowBorders, by = (int)wi.cyWindowBorders;
        RECT r = wi.rcWindow;
        if (r.Left == work.Left - bx && r.Top == work.Top - by && r.Right == work.Right + bx && r.Bottom == work.Bottom + by) return;   // already there
        SetWindowPos(h, IntPtr.Zero, work.Left - bx, work.Top - by, work.Right - work.Left + 2 * bx, work.Bottom - work.Top + 2 * by,
                     SWP_NOZORDER | SWP_NOACTIVATE);
        log("maximised window " + h + " moved below the bar");
    }
}
