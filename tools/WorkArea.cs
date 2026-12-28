// WorkArea: where windows do not tile (FloatingWorkspaces) they stay clear of the bar.
//
// Tiling off altogether (settings.json "tiling": false): the helper reserves the bar's strip on every monitor, as a
// taskbar does (an invisible "app bar" per monitor): Windows' own maximise and Snap go by it. Only setting the work area
// is not enough, Snap does not notice that; and YASB's own "reserve_space" had no effect when it was switched on while
// running.
//
// That alone does not keep the bar free, so windows that cover it are moved:
//   maximised   GlazeWM places a maximised window over the whole monitor whenever it draws its workspace (its fullscreen
//               state ignores the work area). It is put where Windows would have it: the work area, grown by the part
//               of the frame that is out of sight then. How much that is differs: 8 px around an ordinary window, nothing
//               for one that draws its own frame (AnyDesk). So it is measured on the window itself.
//   others      A program puts its window where it was last time, or at the top of the screen: moved below the bar, and
//               made lower if it does not fit. Never while a mouse button is down, and never a window that fills the
//               monitor (a video in fullscreen).
// Where windows tile, only maximised ones (Win+F, a title bar) are kept clear of the bar. GlazeWM tells nobody when it
// maximises one, so the moves of the program in front and of the maximised windows are watched, and no others: see Follow.
// A program that insists on another place is left alone after a few attempts, instead of the window jumping to and fro.
//
// Also tells FloatingWorkspaces when a window was dropped or restored: GlazeWM tiles some of those again.
// A bar that hides by itself (Settings > Bar) has no strip: then all of this is only about the dock.
//
// Runs on the helper's UI thread and never waits for a window; does nothing while a game is in front.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;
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

    [DllImport("user32.dll")] static extern bool GetWindowInfo(IntPtr h, ref WINDOWINFO wi);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
    [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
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

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
    static readonly int TaskbarCreated = RegisterWindowMessage("TaskbarCreated");      // Explorer started again, and has forgotten the strips
    sealed class Strip : System.Windows.Forms.NativeWindow
    {
        public RECT Place; public bool Bottom;
        protected override void WndProc(ref System.Windows.Forms.Message m) { base.WndProc(ref m); if (m.Msg == TaskbarCreated && keep != null) Keep(3000); }
    }
    static readonly System.Collections.Generic.List<Strip> strips = new System.Collections.Generic.List<Strip>();
    static int reservedAt, again = 10000;

    static bool Same(RECT a, RECT b) { return a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom; }

    static int bar = 30;
    static bool bottom;

    static void ReadBar() { try { var l = Json.ReadFile(HelperSettings.LayoutFile); bar = BarConfig.Room(l); bottom = BarConfig.Bottom(l); } catch { } }

    // The dock, where windows leave room for it (Dock.cs): from the edge of the screen or from the bar, in pixels at 100 %, 0: none
    public static int DockRoom;
    public static bool DockEverywhere = true;                    // else only on the main monitor
    public static event Action Moved;                            // a window of a program that is watched moved. UI thread.

    // it is a second strip, at the bottom, or makes the one of the bar higher there
    static int DockHeight(IntPtr monitor, RECT m)
    {
        if (DockRoom == 0 || !DockEverywhere && (m.Left != 0 || m.Top != 0)) return 0;
        return (int)Math.Round(DockRoom * Dpi(monitor) / 96.0) + Taskbar.Room(System.Drawing.Rectangle.FromLTRB(m.Left, m.Top, m.Right, m.Bottom));
    }

    static uint Dpi(IntPtr monitor)
    {
        uint dpi, y;
        try { return GetDpiForMonitor(monitor, 0, out dpi, out y) == 0 ? dpi : 96; } catch { return 96; }
    }

    static RECT BarStrip(IntPtr monitor, RECT r)
    {
        int height = (int)Math.Round(bar * Dpi(monitor) / 96.0);
        if (bottom) r.Top = r.Bottom - height; else r.Bottom = r.Top + height;
        return r;
    }

    // every monitor and the room that the bar and Windows' taskbar leave on it, for DesktopIcons. From any thread.
    public sealed class Monitor { public int Left, Top, Right, Bottom, FreeTop, FreeBottom; public bool BarBelow; }
    public static List<Monitor> Monitors()
    {
        ReadBar();
        var list = new List<Monitor>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, ref RECT unused, IntPtr d)
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(m, ref mi)) return true;
            RECT r = mi.rcMonitor, s = BarStrip(m, r);
            list.Add(new Monitor { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom, BarBelow = bottom,
                FreeTop = bottom ? mi.rcWork.Top : Math.Max(mi.rcWork.Top, s.Bottom), FreeBottom = bottom ? Math.Min(mi.rcWork.Bottom, s.Top) : mi.rcWork.Bottom });
            return true;
        }, IntPtr.Zero);
        return list;
    }

    // Reserves the bar's strip on every monitor. Does nothing while that is so already; monitors, the bar's height or
    // edge changed, or Explorer started again: anew.
    static void Reserve()
    {
        var want = new System.Collections.Generic.List<KeyValuePair<RECT, bool>>();            // the strip, and whether it is at the bottom
        bool free = true;
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, ref RECT unused, IntPtr d)
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(m, ref mi)) return true;
            RECT r = BarStrip(m, mi.rcMonitor), low = mi.rcMonitor;
            int dock = DockHeight(m, mi.rcMonitor);
            if (bottom) r.Top -= dock;
            if (r.Bottom > r.Top) want.Add(new KeyValuePair<RECT, bool>(r, bottom));          // none for a bar that hides by itself
            if (bottom ? mi.rcWork.Bottom > r.Top : mi.rcWork.Top < r.Bottom) free = false;
            if (bottom || dock == 0) return true;
            low.Top = low.Bottom - dock;
            want.Add(new KeyValuePair<RECT, bool>(low, true));
            if (mi.rcWork.Bottom > low.Top) free = false;
            return true;
        }, IntPtr.Zero);
        bool same = want.Count == strips.Count;
        for (int i = 0; same && i < want.Count; i++) same = strips[i].Bottom == want[i].Value && Same(strips[i].Place, want[i].Key);
        if (same && free) { again = 10000; return; }
        // Right places, but Windows does not keep them free (Explorer restarted): again after 10 s, then ever more seldom,
        // as GlazeWM draws all windows anew every time.
        if (same && unchecked(Environment.TickCount - reservedAt) < again) return;
        again = same ? Math.Min(again * 2, 600000) : 10000;
        Release();
        foreach (var each in want)
        {
            var r = each.Key;
            var s = new Strip { Place = r, Bottom = each.Value };
            s.CreateHandle(new System.Windows.Forms.CreateParams { Caption = "madomakase bar space", X = r.Left, Y = r.Top, Width = r.Right - r.Left, Height = r.Bottom - r.Top, Style = WS_POPUP, ExStyle = WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE });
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

    // ---------------------------------------------------------------- Just features and bar: only the strip
    // Windows arranges its windows itself and goes by the strip. So nothing is watched here: it is looked at when something happens that
    // could have changed it, and once more a little later, as Windows needs a moment for its own part.
    static System.Windows.Forms.Timer keep;
    static int keepLooks;
    static FileWatch keepLayout;

    // on the UI thread
    public static void KeepStrip(Action<string> logger)
    {
        log = logger ?? delegate { };
        keep = new System.Windows.Forms.Timer();
        keep.Tick += delegate
        {
            keep.Stop();
            try { ReadBar(); if (strips.Count > 0 || bar > 0) Reserve(); } catch (Exception e) { log(ErrorLog.Add("work area", e)); }
            if (++keepLooks < 3) { keep.Interval = 11000; keep.Start(); }
        };
        System.Windows.Forms.Application.ApplicationExit += delegate { Release(); };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate { Keep(700); };
        keepLayout = new FileWatch(HelperSettings.LayoutFile, SynchronizationContext.Current, delegate { Keep(50); });
        Keep(1);
    }
    static void Keep(int ms) { keepLooks = 0; keep.Stop(); keep.Interval = ms; keep.Start(); }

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

    const uint MONITOR_DEFAULTTONEAREST = 2, GA_ROOT = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_NOSENDCHANGING = 0x400, SWP_ASYNCWINDOWPOS = 0x4000;
    const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B, EVENT_SYSTEM_MINIMIZEEND = 0x0017, EVENT_OBJECT_LOCATIONCHANGE = 0x800B, EVENT_OBJECT_UNCLOAKED = 0x8018;
    const uint WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
    const uint WS_CHILD = 0x40000000, WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000, WS_MAXIMIZE = 0x01000000;
    const int OBJID_WINDOW = 0, DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14;

    static Action<string> log = delegate { };
    static Func<IntPtr, bool> tiles = delegate { return false; };                       // does the workspace this monitor shows tile?
    static Func<IntPtr, bool> leave = delegate { return false; };                       // games, the launcher
    static bool reserve, watching;                                                      // tiling off altogether; some or all workspaces do not tile
    static SynchronizationContext ui;
    static System.Windows.Forms.Timer timer, soon;
    static readonly WinEventProc hookProc = OnWinEvent;                                 // keep the delegate alive

    // A window was dropped (with the place where), or is no longer minimised or maximised (null). UI thread.
    public static event Action<IntPtr, int[]> Placed;

    // Call on the UI thread (message loop), after its SynchronizationContext is set.
    public static void Start(Action<string> logger, Func<IntPtr, bool> tilesOn, Func<IntPtr, bool> leaveAlone)
    {
        log = logger ?? delegate { };
        tiles = tilesOn;
        leave = leaveAlone;
        ui = SynchronizationContext.Current;
        Fullscreen.Changed += delegate { Sync(); Follow(); };    // a game came or went: hook off / on at once
        SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, frontProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        Follow();
        timer = new System.Windows.Forms.Timer { Interval = 2000 };
        System.Windows.Forms.Application.ApplicationExit += delegate { Release(); };
        timer.Tick += delegate { Sync(); };
        soon = new System.Windows.Forms.Timer { Interval = 30 };
        soon.Tick += delegate { Due(); };
    }

    // all: tiling is off altogether; some: at least one workspace does not tile. After Start, from any thread.
    public static void SetMode(bool all, bool some)
    {
        ui.Post(delegate
        {
            some |= all;
            if (reserve == all && watching == some) return;
            if (!all) Release();
            reserve = all; watching = some;
            timer.Enabled = some;
            tries.Clear();
            Sync();
            Follow();
        }, null);
    }

    // ---------------------------------------------------------------- maximised windows where the rest tiles
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    const uint EVENT_SYSTEM_FOREGROUND = 3;
    static readonly WinEventProc frontProc = delegate { Follow(); }, moveProc = OnMove;
    static readonly Dictionary<uint, IntPtr> followed = new Dictionary<uint, IntPtr>();   // thread -> hook
    static HashSet<IntPtr> large = new HashSet<IntPtr>();                                // the maximised ones
    public static event Action Resized;                                                  // others than before are maximised. UI thread.

    // Watches the threads of the window in front and of all maximised ones. With a workspace that does not tile all
    // windows are watched anyway (Watch), and with a game in front none.
    static void Follow()
    {
        try
        {
            var threads = new HashSet<uint>();
            var before = large;
            large = new HashSet<IntPtr>();
            if (!watching && !Fullscreen.Active)
            {
                uint pid;
                IntPtr front = GetForegroundWindow();
                if (front != IntPtr.Zero) threads.Add(GetWindowThreadProcessId(front, out pid));
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    if (IsZoomed(h) && IsWindowVisible(h)) { large.Add(h); threads.Add(GetWindowThreadProcessId(h, out pid)); }
                    return true;
                }, IntPtr.Zero);
                threads.Remove(0);
            }
            foreach (uint t in followed.Keys.Where(t => !threads.Contains(t)).ToList()) { UnhookWinEvent(followed[t]); followed.Remove(t); }
            foreach (uint t in threads.Where(t => !followed.ContainsKey(t)))
            {
                IntPtr hook = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, moveProc, 0, t, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
                if (hook != IntPtr.Zero) followed[t] = hook;
            }
            if (large.Count > 0) ReadBar();
            foreach (var h in large) Clear(h);
            var changed = Resized;
            if (changed != null && !large.SetEquals(before)) changed();
            if (!watching) foreach (var h in tries.Keys.Where(k => !large.Contains(k)).ToList()) tries.Remove(h);
        }
        catch (Exception e) { log(ErrorLog.Add("work area", e)); }
    }

    static void OnMove(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (watching || idObject != OBJID_WINDOW || idChild != 0 || hwnd == IntPtr.Zero) return;
        var moved = Moved;
        if (moved != null) moved();
        TerminalSize.Moved(hwnd);
        bool now = IsZoomed(hwnd);
        if (now != large.Contains(hwnd)) { if (GetAncestor(hwnd, GA_ROOT) == hwnd) Follow(); }
        else if (now) Clear(hwnd);
    }

    static void Clear(IntPtr h)
    {
        RECT to, now;
        bool maximised;
        Tries t;
        if (Covers(h, out to, out maximised))
        {
            // The size it got here, but elsewhere: it is on its way back to an ordinary window. Moved now, it would arrive there
            // as big as this, and GlazeWM would take it for fullscreen.
            if (GetWindowRect(h, out now) && now.Right - now.Left == to.Right - to.Left && now.Bottom - now.Top == to.Bottom - to.Top) return;
            Look(h);
        }
        else if (tries.TryGetValue(h, out t)) t.Failed = 0;
    }

    static void Sync()
    {
        try
        {
            bool on = watching && !Fullscreen.Active;
            // Window moves are only watched while something does not tile and no game is in front: the hook is called for
            // every window move and every mouse move in the whole system.
            Watch(on);
            if (!on) return;
            ReadBar();
            if (reserve) Reserve();
            foreach (var h in tries.Keys.ToList())
            {
                RECT to;
                bool maximised;
                if (!IsWindow(h)) tries.Remove(h);
                else if (!Covers(h, out to, out maximised)) tries[h].Failed = 0;
            }
            zoomed.RemoveWhere(k => !IsWindow(k));
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h)) return true;
                if (IsZoomed(h)) { zoomed.Add(h); Look(h); } else Later(h, 0);
                return true;
            }, IntPtr.Zero);
        }
        catch (Exception e) { log(ErrorLog.Add("work area", e)); }
    }

    static readonly List<IntPtr> hooks = new List<IntPtr>();
    static void Watch(bool on)
    {
        if (on && hooks.Count == 0)
        {
            foreach (uint ev in new[] { EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_UNCLOAKED, EVENT_SYSTEM_MOVESIZEEND, EVENT_SYSTEM_MINIMIZEEND })
                hooks.Add(SetWinEventHook(ev, ev, IntPtr.Zero, hookProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS));
        }
        else if (!on && hooks.Count > 0)
        {
            foreach (var h in hooks) UnhookWinEvent(h);
            hooks.Clear();
            due.Clear(); soon.Stop();
        }
    }

    // ---------------------------------------------------------------- windows that cover the bar
    static readonly HashSet<IntPtr> zoomed = new HashSet<IntPtr>();                     // the maximised ones
    static readonly Dictionary<IntPtr, int> due = new Dictionary<IntPtr, int>();        // looked at once they keep still

    static void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (!watching || idObject != OBJID_WINDOW || idChild != 0 || hwnd == IntPtr.Zero) return;
        if (GetAncestor(hwnd, GA_ROOT) != hwnd) return;
        var moved = Moved;
        if (moved != null) moved();
        TerminalSize.Moved(hwnd);
        try
        {
            if (ev == EVENT_SYSTEM_MINIMIZEEND) Tell(hwnd, null);
            if (IsZoomed(hwnd)) { zoomed.Add(hwnd); Look(hwnd); return; }
            if (!IsIconic(hwnd))
            {
                RECT f;
                bool was = zoomed.Remove(hwnd);
                if (ev == EVENT_SYSTEM_MOVESIZEEND) { if (Frame(hwnd, out f)) Tell(hwnd, new[] { f.Left, f.Top, f.Right - f.Left, f.Bottom - f.Top }); }
                else if (was) Tell(hwnd, null);
            }
            Later(hwnd, 120);
        }
        catch (Exception e) { log(ErrorLog.Add("work area", e)); }
    }

    static void Tell(IntPtr h, int[] place) { var p = Placed; if (p != null) p(h, place); }

    static void Later(IntPtr h, int ms) { due[h] = unchecked(Environment.TickCount + ms); if (!soon.Enabled) soon.Start(); }

    static void Due()
    {
        try
        {
            if (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || WinDrag.Now) return;             // maybe dragging one
            int now = Environment.TickCount;
            foreach (var h in due.Where(d => unchecked(now - d.Value) >= 0).Select(d => d.Key).ToList()) { due.Remove(h); Look(h); }
            if (due.Count == 0) soon.Stop();
        }
        catch (Exception e) { log(ErrorLog.Add("work area", e)); }
    }

    static bool Frame(IntPtr h, out RECT r) { return DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out r, 16) == 0 && r.Right > r.Left; }

    // moves the window clear of the bar if it covers it
    static void Look(IntPtr h)
    {
        RECT to;
        bool maximised;
        if (!Covers(h, out to, out maximised) || Fullscreen.Active || leave(h) || !May(h)) return;
        // Without asking the program (it may put the window back over the bar), and without waiting for it.
        SetWindowPos(h, IntPtr.Zero, to.Left, to.Top, to.Right - to.Left, to.Bottom - to.Top, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOSENDCHANGING | SWP_ASYNCWINDOWPOS);
        log((maximised ? "maximised window " : "window ") + h + " moved clear of the bar: " + to.Left + "," + to.Top + "," + to.Right + "," + to.Bottom);
    }

    // More than eight moves within three seconds, or without the window being in its place in between: something puts it
    // back every time. Left alone for a while then, longer each time.
    sealed class Tries { public int Count, Failed, Since, Until, Pause; }
    static readonly Dictionary<IntPtr, Tries> tries = new Dictionary<IntPtr, Tries>();

    static bool May(IntPtr h)
    {
        Tries t;
        int now = Environment.TickCount;
        if (!tries.TryGetValue(h, out t)) tries[h] = t = new Tries { Since = now };
        if (t.Pause > 0 && unchecked(now - t.Until) < 0) return false;
        if (unchecked(now - t.Since) > 3000) { t.Since = now; t.Count = 0; }
        t.Count++; t.Failed++;
        if (t.Count <= 8 && t.Failed <= 8) return true;
        t.Pause = t.Pause == 0 ? 15000 : Math.Min(t.Pause * 2, 600000);
        t.Until = unchecked(now + t.Pause);
        t.Count = t.Failed = 0;
        log("window " + h + " does not stay clear of the bar: left alone for " + t.Pause / 1000 + " s");
        return false;
    }

    static int Within(int v, int max) { return Math.Max(0, Math.Min(max, v)); }

    // Does the window cover the bar, and where does it belong?
    static bool Covers(IntPtr h, out RECT to, out bool maximised)
    {
        to = new RECT();
        maximised = false;
        var wi = new WINDOWINFO { cbSize = Marshal.SizeOf(typeof(WINDOWINFO)) };
        if (!IsWindowVisible(h) || IsIconic(h) || !GetWindowInfo(h, ref wi)) return false;
        bool sizable = (wi.dwStyle & WS_THICKFRAME) != 0;
        maximised = (wi.dwStyle & WS_MAXIMIZE) != 0;
        // no frame at all: a game, a video in fullscreen, a menu
        if ((wi.dwStyle & WS_CHILD) != 0 || (wi.dwExStyle & WS_EX_TOOLWINDOW) != 0 || !sizable && (wi.dwStyle & WS_CAPTION) != WS_CAPTION) return false;
        // On another workspace. A maximised one is put right there already, before it is seen: GlazeWM places it first and
        // then shows it.
        int cloaked;
        if (!maximised && DwmGetWindowAttribute(h, DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0) return false;
        IntPtr monitor = MonitorFromWindow(h, MONITOR_DEFAULTTONEAREST);
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
        if (!GetMonitorInfo(monitor, ref mi) || !reserve && !maximised && tiles(monitor)) return false;
        RECT m = mi.rcMonitor, free = mi.rcWork, strip = BarStrip(monitor, m), w = wi.rcWindow, c = wi.rcClient;
        int dock = DockHeight(monitor, m);
        if (bottom) free.Bottom = Math.Min(free.Bottom, strip.Top - dock); else free.Top = Math.Max(free.Top, strip.Bottom);
        if (dock > 0 && !bottom) free.Bottom = Math.Min(free.Bottom, m.Bottom - dock);
        if (maximised)
        {
            // the frame, at most as wide as Windows' own (the title bar is not a part of it)
            int bx = (int)wi.cxWindowBorders, by = (int)wi.cyWindowBorders;
            if (sizable)
            {
                uint dpi = Dpi(monitor);
                int padded = GetSystemMetricsForDpi(92, dpi);
                bx = Math.Max(bx, GetSystemMetricsForDpi(32, dpi) + padded);
                by = Math.Max(by, GetSystemMetricsForDpi(33, dpi) + padded);
            }
            int left = Within(c.Left - w.Left, bx), top = Within(c.Top - w.Top, by), right = Within(w.Right - c.Right, bx), low = Within(w.Bottom - c.Bottom, by);
            // Where the bar's strip is not reserved a maximised window lies over the bar: not even its frame may reach there.
            // A bar that hides by itself has none.
            if (!reserve) { if (bar == 0 && dock == 0) return false; if (bar > 0) { if (bottom) low = 0; else top = 0; } if (dock > 0) low = 0; }
            if (w.Top + top >= free.Top - 1 && w.Bottom - low <= free.Bottom + 1) return false;              // one pixel does not matter
            to = new RECT { Left = free.Left - left, Top = free.Top - top, Right = free.Right + right, Bottom = free.Bottom + low };
            // Windows puts a maximised window that covers the whole work area back to 8 px beyond it on every side, where the
            // bar would cover the top of one that has no frame there. One pixel less and it stays: at the edge across from
            // the bar, or at a side if the window has less of a frame there.
            RECT all = mi.rcWork;
            if ((left < bx || top < by || right < bx || low < by) && to.Left <= all.Left && to.Top <= all.Top && to.Right >= all.Right && to.Bottom >= all.Bottom)
            {
                int across = bottom ? top : low;
                if (right < across) to.Right = all.Right - 1;
                else if (left < across) to.Left = all.Left + 1;
                else if (bottom) to.Top = all.Top + 1;
                else to.Bottom = all.Bottom - 1;
            }
            return !Same(w, to);
        }
        RECT f;
        if (!Frame(h, out f)) f = w;
        if (f.Left <= m.Left && f.Top <= m.Top && f.Right >= m.Right && f.Bottom >= m.Bottom) return false;  // fullscreen
        if (f.Right <= m.Left || f.Left >= m.Right) return false;
        int height = f.Bottom - f.Top, y;
        if (sizable) height = Math.Min(height, free.Bottom - free.Top);
        if (bottom)
        {
            if (f.Bottom <= free.Bottom || f.Bottom > m.Bottom) return false;           // half off the screen: somebody put it there
            y = Math.Max(free.Top, free.Bottom - height);
        }
        else
        {
            bool high = f.Top < free.Top && f.Bottom > m.Top;
            // reaches onto a monitor above: somebody put it there
            if (high && f.Top < m.Top - 16 && MonitorFromPoint(new POINT { X = (f.Left + f.Right) / 2, Y = m.Top - 1 }, 0) != IntPtr.Zero) high = false;
            // onto the dock; half off the screen: somebody put it there
            bool deep = dock > 0 && f.Bottom > free.Bottom && f.Bottom <= m.Bottom;
            if (!high && !deep) return false;
            y = high ? free.Top : Math.Max(free.Top, free.Bottom - height);
        }
        to = new RECT { Left = w.Left, Top = y - (f.Top - w.Top), Right = w.Right, Bottom = y + height + (w.Bottom - f.Bottom) };
        return !Same(w, to);
    }
}
