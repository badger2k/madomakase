// WorkArea: with tiling off (FloatingWorkspaces, settings.json "tiling": false) Windows' own maximise and Snap
// keep clear of the bar.
//
// The bar does not reserve screen space through Windows (zpack.json dockToEdge is off: after a fullscreen game
// Windows can drop that reservation, and GlazeWM keeps the tiled windows below the bar with its top gap). Without
// tiling, Snap and maximise use Windows' work area, so the helper takes the bar's strip out of the work area of each
// monitor that has a bar (SPI_SETWORKAREA), checks it every 2 s (Explorer recalculates it now and then) and gives
// it back when tiling is switched on again.
// GlazeWM places a maximised window over the whole monitor (its fullscreen state ignores the work area), so a
// maximised window that covers the bar is moved into the work area, the way Windows itself maximises.
// Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

static class WorkArea
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref RECT rect, IntPtr data);
    delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, ref RECT rect, uint flags);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);

    const uint SPI_SETWORKAREA = 0x2F, SPIF_SENDCHANGE = 2, MONITOR_DEFAULTTONEAREST = 2, GA_ROOT = 2;
    const uint SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10;
    const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B, WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
    const int OBJID_WINDOW = 0, DWMWA_EXTENDED_FRAME_BOUNDS = 9;

    static Action<string> log = delegate { };
    static readonly object gate = new object();
    static volatile bool enabled;
    static readonly Dictionary<IntPtr, int> reserved = new Dictionary<IntPtr, int>();   // monitor -> work area top we set
    static Timer timer;
    static readonly WinEventProc hookProc = OnLocationChange;                           // keep the delegate alive

    // Call on the thread with the message loop (the WinEvent hook needs it).
    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, hookProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        timer = new Timer(delegate { Sync(); }, null, 0, 2000);
    }

    public static bool Enabled
    {
        get { return enabled; }
        set
        {
            if (enabled == value) return;
            enabled = value;
            ThreadPool.QueueUserWorkItem(delegate { Sync(); });
        }
    }

    // ---------------------------------------------------------------- work area
    static void Sync()
    {
        lock (gate)
        {
            try
            {
                var bars = BarBottoms();
                foreach (var m in Monitors())
                {
                    var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                    if (!GetMonitorInfo(m, ref mi)) continue;
                    RECT work = mi.rcWork;
                    int bar;
                    int top = work.Top;
                    if (enabled && bars.TryGetValue(m, out bar) && bar > mi.rcMonitor.Top) top = Math.Max(bar, mi.rcMonitor.Top);
                    else if (!enabled)
                    {
                        // give back what we took (also after a helper restart: the work area then starts at the bar)
                        int mine;
                        bool ours = reserved.TryGetValue(m, out mine) && mine == work.Top;
                        if (!ours && bars.TryGetValue(m, out bar) && bar == work.Top) ours = true;
                        if (ours) top = mi.rcMonitor.Top;
                        reserved.Remove(m);
                    }
                    else continue;
                    if (top == work.Top) continue;
                    work.Top = top;
                    if (SystemParametersInfo(SPI_SETWORKAREA, 0, ref work, SPIF_SENDCHANGE))
                    {
                        if (enabled) reserved[m] = top;
                        log("work area of monitor " + m + ": top " + (enabled ? "below the bar (" + top + ")" : "back to the screen edge"));
                    }
                }
                if (enabled) FixMaximized();
            }
            catch (Exception e) { log("work area: " + e.Message); }
        }
    }

    static List<IntPtr> Monitors()
    {
        var list = new List<IntPtr>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr hdc, ref RECT r, IntPtr d) { list.Add(m); return true; }, IntPtr.Zero);
        return list;
    }

    // Bottom edge of the bar on each monitor: a visible zebar window along the top of the monitor.
    static Dictionary<IntPtr, int> BarBottoms()
    {
        var result = new Dictionary<IntPtr, int>();
        var pids = new HashSet<uint>();
        foreach (var p in Process.GetProcessesByName("zebar")) { pids.Add((uint)p.Id); p.Dispose(); }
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
            bool topBar = Math.Abs(r.Top - mi.rcMonitor.Top) <= 16 && r.Right - r.Left >= width / 2 && r.Bottom - r.Top > 0 && r.Bottom - r.Top < height / 4;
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
        IntPtr h = hwnd;
        ThreadPool.QueueUserWorkItem(delegate { lock (gate) try { FixMaximized(h); } catch { } });
    }

    static void FixMaximized()
    {
        EnumWindows(delegate(IntPtr h, IntPtr l) { if (IsWindowVisible(h) && IsZoomed(h)) FixMaximized(h); return true; }, IntPtr.Zero);
    }

    // A maximised window whose visible frame reaches above the work area: fit it into the work area, keeping the
    // invisible border it has outside its visible frame (as Windows' own maximise does).
    static void FixMaximized(IntPtr h)
    {
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
        if (!GetMonitorInfo(MonitorFromWindow(h, MONITOR_DEFAULTTONEAREST), ref mi)) return;
        RECT work = mi.rcWork;
        if (work.Top == mi.rcMonitor.Top) return;                     // nothing reserved on this monitor
        RECT frame, win;
        if (!Frame(h, out frame) || !GetWindowRect(h, out win)) return;
        if (frame.Top >= work.Top || frame.Bottom <= work.Top) return;
        // full-monitor windows that are not maximised (games, video) never get here: IsZoomed is false for them
        int left = work.Left - (frame.Left - win.Left), top = work.Top - (frame.Top - win.Top);
        int right = work.Right + (win.Right - frame.Right), bottom = work.Bottom + (win.Bottom - frame.Bottom);
        SetWindowPos(h, IntPtr.Zero, left, top, right - left, bottom - top, SWP_NOZORDER | SWP_NOACTIVATE);
        log("maximised window " + h + " moved below the bar");
    }
}
