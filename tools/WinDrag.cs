// WinDrag: hold the Windows key and drag a window with the left button, from anywhere in it; with the right button it gets
// larger or smaller, by the side or corner that is nearest to the mouse. settings.json "win_drag" (on).
//
// The mouse is only listened to while the Windows key is down: a low-level mouse hook makes every mouse move of every program
// wait for it, so it is not there otherwise, nor while something is fullscreen. The press is held back from the program. Let go
// without moving, it is given to the program after all: Win+click stays a click.
//
// Windows' own move loop wants the button for itself and does not start (or end) for a press that was held back. So the window
// is moved from here, with the two signals Windows gives at the start and the end of a drag: GlazeWM, Scroller and WorkArea do the
// same as when its title bar is dragged. The second signal must always follow the first, or GlazeWM takes it for dragged on.
//
// The size, by who places the window: tiled ones through GlazeWM's own size command, so that the neighbours make room at once
// (Layouts.Grips); in the Scrolling layout the two in view share the width (Scroller.Share); one that floats is sized from here.
//
// Left alone: maximised and fullscreen windows, the bar, the desktop, menus, and programs with admin rights (not ours to move).
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class WinDrag
{
    delegate IntPtr LowLevelMouseProc(int code, IntPtr wParam, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr extraInfo; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public MOUSEINPUT mi; }      // x64

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, LowLevelMouseProc proc, IntPtr mod, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern int GetMessage(out MSG msg, IntPtr h, uint min, uint max);
    [DllImport("user32.dll")] static extern bool PeekMessage(out MSG msg, IntPtr h, uint min, uint max, uint remove);
    [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int g, uint flags);
    [DllImport("user32.dll")] static extern void NotifyWinEvent(uint ev, IntPtr h, int idObject, int idChild);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr d);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr token, int what, IntPtr to, int size, out int needed);
    [DllImport("advapi32.dll")] static extern IntPtr GetSidSubAuthority(IntPtr sid, uint n);
    [DllImport("advapi32.dll")] static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);

    public const string Key = "win_drag";
    const int WH_MOUSE_LL = 14, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205;
    const uint Listen = 0x8001, Rest = 0x8002, MoveStart = 0x000A, MoveEnd = 0x000B;
    const uint NoSize = 1, NoZOrder = 4, NoActivate = 0x10, Async = 0x4000;
    const int Slack = 2;                                         // pixels: up to that it is a click
    static readonly IntPtr Mark = new IntPtr(0x4F4D4C);          // tags our own injected click

    static Action<string> log = delegate { };
    static readonly LowLevelMouseProc proc = Hook;               // keep the delegate alive
    static IntPtr hook;
    static uint thread;
    static volatile bool enabled, winDown;
    static int own;                                              // this process' rights

    // One press, from down to up. The hook writes it, the drag's own thread reads it.
    sealed class Press { public IntPtr Window; public POINT From; public bool Size; public volatile bool Moving, Over; public readonly AutoResetEvent Told = new AutoResetEvent(false); }
    static volatile Press press;                                 // only written on the hook's thread
    static int ended = Environment.TickCount - 60000;

    // The mouse has the word, now or a moment ago: a window that gets the focus got it by that and not by a shortcut, though the
    // Windows key is down. "Mouse follows focus" must not pull the mouse away then.
    public static bool Lately { get { return press != null || now || unchecked(Environment.TickCount - ended) < 1000; } }
    static volatile bool now;
    static IntPtr dragged;
    public static bool Has(IntPtr h) { return now && h == dragged; }             // it is moved: nobody else does that meanwhile
    public static bool Now { get { return now; } }               // Windows does not know that the button is down: those who look at it ask here, too

    public static bool Held { get { return press != null || now; } }             // from the press on, also while it does not move yet

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        own = Rights(GetCurrentProcess());
        LoadSettings();
        using (var ready = new ManualResetEvent(false))
        {
            var t = new Thread(delegate()
            {
                MSG m;
                PeekMessage(out m, IntPtr.Zero, 0, 0, 0);        // makes the queue that Win() posts to
                thread = GetCurrentThreadId();
                ready.Set();
                while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0)  // the hook is called from this message loop
                {
                    // "Now" can be a second old, and something fullscreen may be gone since
                    if (m.message == Listen && winDown && hook == IntPtr.Zero && Fullscreen.Now && Fullscreen.Active) winDown = false;
                    else if (m.message == Listen && winDown && hook == IntPtr.Zero) hook = SetWindowsHookEx(WH_MOUSE_LL, proc, GetModuleHandle(null), 0);
                    else if (m.message == Rest && press == null) Unhook();
                }
            }) { IsBackground = true, Name = "Win drag hook", Priority = ThreadPriority.Highest };
            t.Start();
            ready.WaitOne(5000);
        }
    }

    public static bool Ready { get { return winDown; } }

    public static void LoadSettings() { try { enabled = HelperSettings.Flag(HelperSettings.Load(), Key, true); } catch { } }

    // the Windows key went down or up (WinKeyMask, in the keyboard hook: only a message to our thread)
    public static void Win(bool down)
    {
        winDown = down && enabled;
        if (thread != 0 && (winDown || !down)) PostThreadMessage(thread, winDown ? Listen : Rest, IntPtr.Zero, IntPtr.Zero);
    }

    static void Unhook() { if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; } }

    static bool Down(int vk) { return GetAsyncKeyState(vk) < 0; }

    static IntPtr Hook(int code, IntPtr wParam, IntPtr lParam)
    {
        IntPtr mine = hook;
        if (code >= 0)
        {
            var m = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
            int what = (int)wParam;
            if (m.extraInfo == Mark) return CallNextHookEx(mine, code, wParam, lParam);
            var p = press;
            int up = p != null && p.Size ? WM_RBUTTONUP : WM_LBUTTONUP;              // the other button is not ours meanwhile
            if (p != null && (p.Over || what == (p.Size ? WM_RBUTTONDOWN : WM_LBUTTONDOWN)))        // the drag ended by itself, or its "up" never came (lock screen)
            {
                End(p);
                if (what == up) { if (!winDown) PostThreadMessage(thread, Rest, IntPtr.Zero, IntPtr.Zero); return (IntPtr)1; }
                p = null;
            }
            if (p == null)
            {
                if (!Down(0x5B) && !Down(0x5C)) { winDown = false; PostThreadMessage(thread, Rest, IntPtr.Zero, IntPtr.Zero); }     // let go where the keyboard hook did not hear of it
                else if ((what == WM_LBUTTONDOWN || what == WM_RBUTTONDOWN) && !Down(0x10) && !Down(0x11) && !Down(0x12))
                {
                    IntPtr h = GetAncestor(WindowFromPoint(m.pt), 2);
                    if (May(h))
                    {
                        var begun = press = new Press { Window = h, From = m.pt, Size = what == WM_RBUTTONDOWN };
                        new Thread(delegate() { Drag(begun); }) { IsBackground = true, Name = "Win drag", Priority = ThreadPriority.AboveNormal }.Start();
                        return (IntPtr)1;
                    }
                }
            }
            else if (what == WM_MOUSEMOVE)
            {
                if (!p.Moving && Math.Abs(m.pt.X - p.From.X) + Math.Abs(m.pt.Y - p.From.Y) > Slack)
                {
                    dragged = p.Size ? IntPtr.Zero : p.Window;
                    p.Moving = now = true;
                    WinKeyMask.Used();                                   // letting go of the key opens no Start menu
                }
                p.Told.Set();
            }
            else if (what == up)
            {
                bool click = !p.Moving;
                End(p);
                if (click) ThreadPool.QueueUserWorkItem(delegate { Click(p.Size); });      // not in the hook: this "up" has to be done with first
                if (!winDown) PostThreadMessage(thread, Rest, IntPtr.Zero, IntPtr.Zero);
                return (IntPtr)1;
            }
        }
        return CallNextHookEx(mine, code, wParam, lParam);
    }

    static void End(Press p) { ended = Environment.TickCount; press = null; p.Over = true; p.Told.Set(); }

    // the click that was held back
    static void Click(bool right)
    {
        var i = new INPUT[2];
        if (SwapButton) right = !right;
        i[0].mi.dwFlags = right ? 8u : 2u; i[1].mi.dwFlags = right ? 16u : 4u;
        i[0].mi.dwExtraInfo = i[1].mi.dwExtraInfo = Mark;
        SendInput(2, i, Marshal.SizeOf(typeof(INPUT)));
    }

    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    static bool SwapButton { get { return GetSystemMetrics(23) != 0; } }         // buttons changed over: what is sent is the button, not its meaning

    // ---------------------------------------------------------------- which windows
    static bool May(IntPtr h)
    {
        if (h == IntPtr.Zero || !IsWindowEnabled(h) || IsIconic(h) || IsZoomed(h) || IsHungAppWindow(h)) return false;
        int style = GetWindowLong(h, -16), ex = GetWindowLong(h, -20);
        bool title = (style & 0x00C00000) == 0x00C00000;
        if ((ex & 0x08000000) != 0 || !title && ((ex & 0x80) != 0 || GetWindow(h, 4) != IntPtr.Zero)) return false;       // the bar, notices, menus
        var c = new StringBuilder(64);
        GetClassName(h, c, c.Capacity);
        switch (c.ToString()) { case "Progman": case "WorkerW": case "Shell_TrayWnd": case "Shell_SecondaryTrayWnd": case "Windows.UI.Core.CoreWindow": case "XamlExplorerHostIslandWindow": case "#32768": return false; }
        RECT r;
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
        if (!GetWindowRect(h, out r) || !GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)) return false;
        if (r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom) return false;
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        if (pid == 0 || pid == Me) return false;               // the helper's own: pieces of windows in the Scrolling layout
        IntPtr process = OpenProcess(0x1000, false, pid);
        if (process == IntPtr.Zero) return false;
        try { int rights = Rights(process); return rights >= 0 && rights <= own; } finally { CloseHandle(process); }
    }

    static readonly uint Me = (uint)Process.GetCurrentProcess().Id;

    // the integrity level; -1: not told, so higher than ours
    static int Rights(IntPtr process)
    {
        IntPtr token;
        if (!OpenProcessToken(process, 8, out token)) return -1;
        IntPtr b = Marshal.AllocHGlobal(128);
        try
        {
            int n;
            if (!GetTokenInformation(token, 25, b, 128, out n)) return -1;
            IntPtr sid = Marshal.ReadIntPtr(b);
            return Marshal.ReadInt32(GetSidSubAuthority(sid, (uint)(Marshal.ReadByte(GetSidSubAuthorityCount(sid)) - 1)));
        }
        finally { Marshal.FreeHGlobal(b); CloseHandle(token); }
    }

    // ---------------------------------------------------------------- the drag, on a thread of its own
    // It starts with the press and not with the first move: what takes time (the sizes of the others, the focus) is done by then.
    static void Drag(Press p)
    {
        IntPtr h = p.Window;
        RECT r = new RECT(), at;
        Action<POINT, uint> step = null;
        DragFit.Fit fit = null;
        bool self = true, told = false;                                  // self: it is moved or sized from here
        int began = Environment.TickCount;
        try
        {
            GetWindowRect(h, out r);
            if (p.Size) step = Sizing(p, r, out self);
            if (!p.Over && GetForegroundWindow() != h) { WinKeyMask.TapMaskKey(); SetForegroundWindow(h); }       // as a press on its title bar does
            if (!p.Size && !p.Over) fit = DragFit.Of(h);
        }
        catch (Exception e) { step = null; log(ErrorLog.Add("win drag", e)); }
        while (!p.Moving && !p.Over) p.Told.WaitOne();
        if (!p.Moving) return;                                           // it was a click
        p.Told.Set();                                                    // the first move is still to be done
        try
        {
            if (!GetWindowRect(h, out at)) return;
            // held for a while before it moved: the others may have changed
            if (p.Size && (step == null || unchecked(Environment.TickCount - began) > 500 || !at.Equals(r))) step = Sizing(p, at, out self);
            r = at;
            int dx = p.From.X - r.Left, dy = p.From.Y - r.Top;
            if (!p.Size) step = (to, how) => { Move(h, to.X, to.Y, dx, dy, how); if (fit != null) fit.Keep(h, to.X, to.Y, ref dx, ref dy, how == 0); };
            if (self) NotifyWinEvent(MoveStart, h, 0, 0);
            told = self;
            POINT c, rest = new POINT();
            bool resting = false, heard = false;
            while (!p.Over)
            {
                // still for a moment: is it where it belongs? Something may have been about to move it when the drag began
                // (soon after a move: the hook hears of it before the pointer is there)
                heard = p.Told.WaitOne(heard ? 15 : 100);
                // where the pointer is, not what the hook was told: that goes on past the edge of the screen
                if (p.Over || !IsWindow(h) || !GetCursorPos(out c)) break;
                if (!heard && (Away() || resting && (c.X != rest.X || c.Y != rest.Y))) { log("win drag: given up, the mouse was elsewhere"); break; }
                resting = !heard;
                rest = c;
                step(c, Async);
                DwmFlush();                                              // once per picture on the screen is enough
            }
            if (IsWindow(h) && !IsHungAppWindow(h) && GetCursorPos(out c)) step(c, 0);        // waits: it is there before the end is told
        }
        catch (Exception e) { log(ErrorLog.Add("win drag", e)); }
        finally
        {
            p.Over = true;
            ended = Environment.TickCount;
            var next = press;
            if (next == null || next == p || !next.Moving) now = false;          // else the next drag has begun already
            if (told) NotifyWinEvent(MoveEnd, h, 0, 0);
        }
    }

    // GlazeWM may make it smaller when it leaves its tile: the mouse stays on it
    static void Move(IntPtr h, int x, int y, int dx, int dy, uint how)
    {
        RECT r;
        if (!GetWindowRect(h, out r)) return;
        dx = Math.Max(0, Math.Min(dx, r.Right - r.Left - 20)); dy = Math.Max(0, Math.Min(dy, r.Bottom - r.Top - 20));
        if (r.Left != x - dx || r.Top != y - dy) SetWindowPos(h, IntPtr.Zero, x - dx, y - dy, 0, 0, NoSize | NoZOrder | NoActivate | how);
    }

    // What a move of the mouse does to the size. self: nobody else places the window.
    static Action<POINT, uint> Sizing(Press p, RECT r, out bool self)
    {
        IntPtr h = p.Window;
        self = false;
        bool right = p.From.X >= (r.Left + r.Right) / 2, bottom = p.From.Y >= (r.Top + r.Bottom) / 2;
        if (Scroller.Has(h))
        {
            var s = Scroller.Shared(h);
            if (s == null) return delegate { };                          // alone in view: nothing to share
            return (c, how) => s.Set(c.X - p.From.X);
        }
        var grips = Layouts.Grips(h, right, bottom);
        if (grips != null) return (c, how) => { foreach (var g in grips) g.Set(g.Wide ? c.X - p.From.X : c.Y - p.From.Y); };
        if ((GetWindowLong(h, -16) & 0x00040000) == 0) return delegate { };     // its size is fixed
        self = true;
        bool again;
        var min = MinSize.Quick(h, out again);
        int w = r.Right - r.Left, t = r.Bottom - r.Top, leastW = Math.Min(w, Math.Max(200, min.Width + 16)), leastT = Math.Min(t, Math.Max(100, min.Height + 16));
        return (c, how) =>
        {
            int x = c.X - p.From.X, y = c.Y - p.From.Y, nw = Math.Max(leastW, right ? w + x : w - x), nt = Math.Max(leastT, bottom ? t + y : t - y);
            RECT now;
            if (GetWindowRect(h, out now) && now.Right - now.Left == nw && now.Bottom - now.Top == nt) return;
            SetWindowPos(h, IntPtr.Zero, right ? r.Left : r.Right - nw, bottom ? r.Top : r.Bottom - nt, nw, nt, NoZOrder | NoActivate | how);
        };
    }

    // The lock screen or an admin prompt is there: the "up" goes to that one. (The other way to lose it: the pointer moves and the
    // hook hears nothing, so Windows took it away.)
    static bool Away()
    {
        IntPtr d = OpenInputDesktop(0, false, 0x100);
        if (d == IntPtr.Zero) return true;
        CloseDesktop(d);
        return false;
    }
}
