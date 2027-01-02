// MadomakaseHelper: small headless helper for the madomakase desktop (GlazeWM + YASB, Windows 11).
// GlazeWM starts it (startup_commands) and stops it (shutdown_commands).
//
//  1. Square corners: sets DWMWCP_DONOTROUND on every top-level window (GlazeWM's corner_style only
//     reaches the windows it manages; this also covers menus, dialogs and ignored windows).
//  2. Spawn at cursor: a new app window that GlazeWM put on another monitor than the mouse cursor is
//     moved to the workspace shown under the cursor (like Hyprland). GlazeWM itself opens new windows
//     on the focused workspace, which is often the other monitor when nothing there has focus.
//     Then the new window gets the focus and the cursor jumps to it (Settings > Windows, "focus_new_windows").
//  3. Games: GlazeWM cannot match windows by exe path, so windows of games installed in a Steam / Epic /
//     GOG / Xbox / Riot / EA / Ubisoft / Rockstar folder are handed back with GlazeWM's "ignore".
//  4. The Windows key alone no longer opens Start, and GlazeWM's Win+... shortcuts never do (see WinKeyMask.cs).
//  5. Optionally hides the mouse pointer while the mouse is idle (see CursorHider.cs; off by default).
//  6. Focus follows mouse and mouse follows focus (see MouseRules.cs, HoverFocus.cs).
//  7. Tells the bar which workspaces do not tile (see BarState.cs) and writes the bar's config (see BarConfig.cs).
//  8. Workspaces that do not tile: their windows float (see FloatingWorkspaces.cs).
//     The dock at the bottom of the screen, where it is switched on (see Dock.cs; --dock on | off | toggle).
//  9. The launcher opened with Win+Space always gets the keyboard focus (see LauncherFocus.cs).
// 10. Tiling off altogether (Win+Alt+T): every workspace floats, the rest stays on; maximise and Snap then stop
//     below the bar, Win+arrows are Windows' Snap keys (see FloatingWorkspaces.cs, WorkArea.cs, TilingKeys.cs).
//
//  MadomakaseHelper.exe --monitor next|previous         focus the next / previous monitor (Ctrl+Alt+Tab)
//  MadomakaseHelper.exe --move-monitor next|previous    move the focused window to the next / previous monitor
//  MadomakaseHelper.exe --workspace 1-10|next|previous|next-active|previous-active
//                                                    switch the workspace of the monitor under the mouse
//                                                    (Win+1..0, Win+Ctrl+arrows, Win+Tab)
//  MadomakaseHelper.exe --move-to-workspace 1-10        send the focused window there (Win+Shift+Alt+N)
//  MadomakaseHelper.exe --follow-to-workspace 1-10      move the focused window there and follow it (Win+Shift+N)
//  MadomakaseHelper.exe --toggle-workspace-tiling       tiling on / off for the focused workspace (Win+Shift+T)
//  MadomakaseHelper.exe --toggle-tiling                 tiling on / off for every workspace (Win+Alt+T)
//  MadomakaseHelper.exe --toggle-workspaces             one workspace per monitor, or ten again
//  MadomakaseHelper.exe --launcher                    open the launcher chosen in Settings > Bar (Win+Space)
//  MadomakaseHelper.exe --next-layout                 the focused workspace's next tiling layout (Win+Shift+L)
//  MadomakaseHelper.exe --single                      one window large, inside the gaps (Win+F)
//  MadomakaseHelper.exe --toggle-see-through window|workspace  see-through or solid (Win+O, Win+Alt+O)
//  MadomakaseHelper.exe --toggle-taskbar              Windows' taskbar hidden / shown (Win+Ctrl+T)
//  MadomakaseHelper.exe --night-light on|off|toggle|0-100  Windows' Night Light (the bar's widget)
//  MadomakaseHelper.exe --mic mute|unmute|toggle      all microphones off / on (the bar's widget)
//  MadomakaseHelper.exe --vpn state|list|on:<name>|off:<name>|setup  WireGuard tunnels (the bar's network popup, see Vpn.cs)
//  MadomakaseHelper.exe --nettools ...                the bar's network tools (NetTools.cs)
//  MadomakaseHelper.exe --ai ...                      the bar's AI widget (AiLaunch.cs)
//  MadomakaseHelper.exe --launcher-settings           Flow Launcher's own settings window
//  MadomakaseHelper.exe --localsend ...               the bar's LocalSend widget (see LocalSend.cs)
//  MadomakaseHelper.exe --bar-config                  write the bar's YASB files (see BarConfig.cs)
//
// Flags: --no-square-corners   --no-spawn-at-cursor   --no-games   --keep-start-menu-key   --log
// Built by Install-Helper (setup/Steps.ps1) from the first list of files in install.ps1.
// C# 5 / .NET Framework 4.5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

static class MadomakaseHelper
{
    // ---------------------------------------------------------------- Win32
    const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_DONOTROUND = 1, DWMWCP_ROUNDSMALL = 3;
    const uint EVENT_OBJECT_CREATE = 0x8000, EVENT_OBJECT_DESTROY = 0x8001, EVENT_OBJECT_SHOW = 0x8002, EVENT_OBJECT_HIDE = 0x8003;
    const uint WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
    const int OBJID_WINDOW = 0;
    const uint GA_ROOT = 2, MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    // ---------------------------------------------------------------- state
    static int shape = DWMWCP_DONOTROUND;                 // of the windows' corners; 0: as each program wants it
    static bool spawnAtCursor = true, games = true, maskWinKey = true;
    static volatile bool focusNew = true;                 // settings.json "focus_new_windows": focus + cursor to new windows
    static void LoadFocusNew() { focusNew = HelperSettings.Flag(HelperSettings.Load(), "focus_new_windows", true); }
    static string logPath;                                // --log: write decisions to %TEMP%\MadomakaseHelper.log
    static void Log(string s) { if (logPath != null) try { File.AppendAllText(logPath, DateTime.Now.ToString("HH:mm:ss.fff ") + s + Environment.NewLine); } catch { } }
    static readonly WinEventProc hookProc = OnEvent;      // keep delegates alive
    static readonly EnumProc enumProc = (h, l) => { Corner(h); return true; };
    // chosen in Settings (Corners.cs): counts before the switch, and at once
    static readonly EnumProc letGo = (h, l) => { if (!ourLook.Contains(Path.GetFileNameWithoutExtension(ProcessPath(h)))) { int v = 0; DwmSetWindowAttribute(h, DWMWA_WINDOW_CORNER_PREFERENCE, ref v, 4); } return true; };
    static readonly HashSet<string> ourLook = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "MadomakaseSettings", "MadomakaseThemes", "MadomakaseHelper", "yasb" };
    static string corners;

    // --let-go, for the uninstaller, once GlazeWM and the running helper are stopped: open windows get Windows' own corners and borders
    // back, are solid again, and those that Scrolling had beside the monitor come back onto it. Else that would last until they are closed.
    static int LeaveWindows()
    {
        EnumWindows((h, l) =>
        {
            if (!IsWindowVisible(h)) return true;
            letGo(h, l);
            int none = -1;                                             // DWMWA_COLOR_DEFAULT
            DwmSetWindowAttribute(h, 34 /* DWMWA_BORDER_COLOR */, ref none, 4);
            Fader.Solid(h);
            RECT r;
            if (GetWindowRect(h, out r) && r.Left > -32000 && !OnScreen(r) && IsAppWindow(h, r)) Origin(h, r);
            return true;
        }, IntPtr.Zero);
        return 0;
    }

    static void LoadCorners()
    {
        var s = HelperSettings.Load();
        string now = Corners.Chosen(s);
        if (now == null || now == corners) return;
        int before = shape;
        corners = now; shape = now == "square" ? DWMWCP_DONOTROUND : now == "small_rounded" ? DWMWCP_ROUNDSMALL : 0;
        ThreadPool.QueueUserWorkItem(delegate
        {
            // the windows GlazeWM does not manage, then its own
            if (shape != before) EnumWindows(shape != 0 ? enumProc : letGo, IntPtr.Zero);
            try { using (new InTurn("Config")) if (Corners.Write(s)) { GlazeIpc.Command("wm-reload-config"); Log("corners: " + now); } } catch (Exception e) { Log(ErrorLog.Add("corners", e)); }
        });
    }
    static FileWatch settingsWatch;
    static GlazeIpc.Subscription subscription;

    // when each top-level window was first shown (Environment.TickCount); only fresh windows are moved
    static readonly Dictionary<IntPtr, int> firstShown = new Dictionary<IntPtr, int>();
    static readonly object shownLock = new object();

    // Where a new window belongs: the monitor the cursor was on when the window was created. Asked once and kept: GlazeWM
    // opens it on its focused monitor and lets the cursor jump there, maybe before the helper hears of it.
    class Spawn { public IntPtr Monitor; public int At; }
    static readonly Dictionary<IntPtr, Spawn> spawns = new Dictionary<IntPtr, Spawn>();      // under shownLock

    static void KeepMonitor(IntPtr hwnd)
    {
        lock (shownLock)
        {
            Spawn s;
            // created long before it is shown (an app in the tray): what counts is where the cursor is now
            if (spawns.TryGetValue(hwnd, out s) && unchecked(Environment.TickCount - s.At) < 2000) return;
            POINT p; if (!GetCursorPos(out p)) return;
            int px, py;                                              // better: where it was when the shortcut was pressed
            if (WinKeyMask.Pressed(out px, out py)) { p.X = px; p.Y = py; }
            if (spawns.Count > 512) spawns.Clear();
            spawns[hwnd] = new Spawn { Monitor = MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST), At = Environment.TickCount };
        }
    }

    // ---------------------------------------------------------------- before a new window is visible
    // Windows shows a new window where its program last had it, and GlazeWM then draws it on the workspace it has focused:
    // both can be another monitor than the one it belongs on, and it would flash up there before the helper moves it
    // (MoveToCursorMonitor). So a window is moved there while it is still hidden, and GlazeWM focuses that monitor's
    // workspace before it hears of the window.
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_NOSENDCHANGING = 0x400, SWP_NOSIZE = 1, SWP_ASYNC = 0x4000;
    [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref RECT r, uint flags);
    static readonly HashSet<string> never = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "glazewm", "yasb", "Flow.Launcher", "MadomakaseSettings", "MadomakaseThemes", "Moonlight", "mstsc", "msrdc",
        "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "TextInputHost", "LockApp", "ShellHost" };

    // moves of hidden windows are only watched in a program that has just created one, for some seconds (UI thread)
    sealed class Watched { public IntPtr Hook; public int Since; }
    static readonly Dictionary<uint, Watched> watched = new Dictionary<uint, Watched>();
    static readonly HashSet<uint> firstWatch = new HashSet<uint>();
    static System.Windows.Forms.Timer unwatch;

    static void Watch(uint pid)
    {
        Watched w;
        if (watched.TryGetValue(pid, out w)) { w.Since = Environment.TickCount; return; }
        IntPtr hook = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, hookProc, pid, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        if (hook == IntPtr.Zero) return;
        if (!firstWatch.Contains(pid)) { if (firstWatch.Count > 500) firstWatch.Clear(); firstWatch.Add(pid); Cover.PrepareAtMouse(); }       // a program starts
        watched[pid] = new Watched { Hook = hook, Since = Environment.TickCount };
        if (unwatch == null)
        {
            unwatch = new System.Windows.Forms.Timer { Interval = 2000 };
            unwatch.Tick += delegate
            {
                foreach (var p in watched.Where(x => unchecked(Environment.TickCount - x.Value.Since) > 5000).ToList()) { UnhookWinEvent(p.Value.Hook); watched.Remove(p.Key); }
                unwatch.Enabled = watched.Count > 0;
            };
        }
        unwatch.Start();
    }

    // a normal window of a program, not a dialog, a menu or a game
    static bool IsAppWindow(IntPtr h, RECT r)
    {
        if (r.Right - r.Left < 200 || r.Bottom - r.Top < 150 || GetWindow(h, 4 /* GW_OWNER */) != IntPtr.Zero) return false;
        int style = GetWindowLong(h, -16), ex = GetWindowLong(h, -20);
        if ((style & 0x40000000) != 0 || (style & 0x00C00000) != 0x00C00000 || (style & 0x20000000) != 0 || (ex & 0x08000080) != 0) return false;   // child, no title bar, minimised, tool window
        string path = ProcessPath(h);
        return !never.Contains(Path.GetFileNameWithoutExtension(path)) && !gamePath.IsMatch(path);
    }

    // A description, a list or a menu a program pops up: it belongs to another window and has no title bar, at most a thin
    // border. (GlazeWM takes one with a border for an ordinary window: it only asks for any part of the title bar's style.)
    static bool IsPopup(IntPtr h)
    {
        int style = GetWindowLong(h, -16);
        if ((style & 0x00C00000) == 0x00C00000 || (style & 0x00040000) != 0) return false;                   // title bar, or a frame that can be sized
        if (GetWindow(h, 4 /* GW_OWNER */) != IntPtr.Zero) return true;
        RECT r;
        return GetWindowTextLength(h) == 0 && GetWindowRect(h, out r) && (r.Right - r.Left < 200 || r.Bottom - r.Top < 150);
    }

    // how a popup opened: where, and whether it had the focus itself (a list to pick from)
    sealed class Popup { public RECT Place; public bool OnTop, Focus; }
    static readonly Dictionary<IntPtr, Popup> popups = new Dictionary<IntPtr, Popup>();      // under shownLock

    static void NotePopup(IntPtr h)
    {
        var p = new Popup { Focus = GetForegroundWindow() == h, OnTop = (GetWindowLong(h, -20) & 8) != 0 };
        if (!GetWindowRect(h, out p.Place)) return;
        lock (shownLock) { if (popups.Count > 256) popups.Clear(); popups[h] = p; }
    }

    // GlazeWM has taken it for a window, centered it above all others and given it the focus: back to the program and to
    // its place, and the focus to the window that had it.
    static void LetGo(string id, IntPtr hwnd)
    {
        bool ok = GlazeIpc.Command("--id " + id + " ignore");
        Popup p;
        for (int i = 0; ; i++)                                       // GlazeWM's word can come before Windows' own event
        {
            lock (shownLock) if (popups.TryGetValue(hwnd, out p)) { popups.Remove(hwnd); break; }
            if (i == 5) break;
            Thread.Sleep(10);
        }
        Log("  a popup: handed back to Windows (" + (ok ? "ok" : "failed") + ")");
        if (!ok || p == null) return;
        SetWindowPos(hwnd, new IntPtr(p.OnTop ? -1 : -2), p.Place.Left, p.Place.Top, p.Place.Right - p.Place.Left, p.Place.Bottom - p.Place.Top, SWP_NOACTIVATE | SWP_ASYNC);
        if (p.Focus || Fullscreen.Active) return;
        for (int i = 0; i < 15 && GetForegroundWindow() != hwnd; i++) Thread.Sleep(10);      // it gets it a moment later
        string before = FocusedWindow(GlazeIpc.Monitors());
        if (before != null && GetForegroundWindow() == hwnd) GlazeIpc.Command("focus --container-id " + before);
    }

    static string FocusedWindow(IEnumerable<object> containers)
    {
        foreach (var c in containers)
        {
            if (!Json.Bool(Json.Get(c, "hasFocus"), false)) continue;
            if (Json.Get(c, "type") as string == "window") return Json.Get(c, "id") as string;
            var inner = FocusedWindow(Json.List(Json.Get(c, "children")));
            if (inner != null) return inner;
        }
        return null;
    }

    // ---------------------------------------------------------------- opened maximised, with tiling off
    // GlazeWM restores a window that opens maximised (Outlook) and gives it nearly the whole workspace. With tiling off it is
    // maximised again, with the size it had before for when it is restored.
    [StructLayout(LayoutKind.Sequential)] struct WINDOWPLACEMENT { public int length, flags, showCmd; public POINT min, max; public RECT normal; }
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT p);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT p);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    static readonly Dictionary<IntPtr, WINDOWPLACEMENT> openedBig = new Dictionary<IntPtr, WINDOWPLACEMENT>();      // under shownLock

    static void NoteBig(IntPtr h)
    {
        if (!FloatingWorkspaces.AllOff || !IsZoomed(h)) return;
        var p = new WINDOWPLACEMENT { length = Marshal.SizeOf(typeof(WINDOWPLACEMENT)) };
        if (!GetWindowPlacement(h, ref p)) return;
        lock (shownLock) { if (openedBig.Count > 100) openedBig.Clear(); openedBig[h] = p; }
    }

    static void BigAgain(IntPtr h)
    {
        WINDOWPLACEMENT p;
        lock (shownLock) { if (!openedBig.TryGetValue(h, out p)) return; openedBig.Remove(h); }
        ThreadPool.QueueUserWorkItem(delegate
        {
            for (int i = 0; IsZoomed(h); i++) { if (i == 40) return; Thread.Sleep(15); }                     // GlazeWM left it as it is
            Thread.Sleep(30);
            if (!IsWindowVisible(h) || IsIconic(h) || !FloatingWorkspaces.AllOff) return;
            // on the monitor it is on now: on another one GlazeWM would move it to that one's workspace, and restore it for that
            MONITORINFO a = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) }, b = a;
            RECT n = p.normal;
            if (n.Right - n.Left >= 200 && n.Bottom - n.Top >= 150 && GetMonitorInfo(MonitorFromRect(ref n, MONITOR_DEFAULTTONEAREST), ref a) && GetMonitorInfo(MonitorFromWindow(h, MONITOR_DEFAULTTONEAREST), ref b))
            {
                RECT t = b.rcWork;
                int w = Math.Min(n.Right - n.Left, t.Right - t.Left), hgt = Math.Min(n.Bottom - n.Top, t.Bottom - t.Top);
                int x = Math.Max(t.Left, Math.Min(t.Right - w, n.Left - a.rcMonitor.Left + b.rcMonitor.Left)), y = Math.Max(t.Top, Math.Min(t.Bottom - hgt, n.Top - a.rcMonitor.Top + b.rcMonitor.Top));
                p.normal = new RECT { Left = x, Top = y, Right = x + w, Bottom = y + hgt };
                p.flags = 4 /* WPF_ASYNCWINDOWPLACEMENT */;
                p.showCmd = 4 /* SW_SHOWNOACTIVATE */;
                SetWindowPlacement(h, ref p);
                Thread.Sleep(120);                                   // GlazeWM notes that place
            }
            ShowWindowAsync(h, 3 /* SW_MAXIMIZE */);
            Thread.Sleep(400);
            if (!IsZoomed(h) && IsWindowVisible(h) && !IsIconic(h)) ShowWindowAsync(h, 3);       // GlazeWM was still placing it
            Log("  opened maximised: maximised again");
        });
    }

    // not to be moved off the bar
    static bool LeftAlone(IntPtr h)
    {
        string path = ProcessPath(h);
        return never.Contains(Path.GetFileNameWithoutExtension(path)) || gamePath.IsMatch(path);
    }

    // UI thread
    static void BeforeShown(IntPtr h)
    {
        if (spawnAtCursor && !Fullscreen.Now && !IsWindowVisible(h) && !ToItsMonitor(h)) Aside(h);
    }

    // Windows tells about a new window when it is visible already: for a moment it would be seen where its program put it,
    // before the cover is in front (through see-through windows too). So where windows tile it waits just outside its
    // monitor while it is still hidden, and GlazeWM takes it from there. Never one that fills the monitor or has no normal
    // frame: a game has to be where it wants to be, or GlazeWM does not see that it is fullscreen.
    sealed class Waiting { public RECT From; public int At; }
    static readonly Dictionary<IntPtr, Waiting> aside = new Dictionary<IntPtr, Waiting>();      // UI thread
    static System.Windows.Forms.Timer back;

    static void Aside(IntPtr h)
    {
        Spawn s;
        RECT r, to;
        Waiting w;
        if (aside.TryGetValue(h, out w) && !Ordinary(h))                     // it has become one meanwhile
        {
            aside.Remove(h);
            if (GetWindowRect(h, out r) && !OnScreen(r)) Origin(h, w.From);
            return;
        }
        lock (shownLock) if (!spawns.TryGetValue(h, out s) || unchecked(Environment.TickCount - s.At) > 5000) return;
        if (!Cover.Ready || !Tiles(s.Monitor) || !GetWindowRect(h, out r) || !IsAppWindow(h, r) || !Ordinary(h) || !OnScreen(r) || !Beside(s.Monitor, r, out to)) return;
        if (!aside.ContainsKey(h)) aside[h] = new Waiting { From = r, At = Environment.TickCount };
        ThreadPool.QueueUserWorkItem(delegate { if (!IsWindowVisible(h) && Ordinary(h)) SetWindowPos(h, IntPtr.Zero, to.Left, to.Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOSENDCHANGING); });
        if (back == null) { back = new System.Windows.Forms.Timer { Interval = 250 }; back.Tick += delegate { BringBack(false); }; System.Windows.Forms.Application.ApplicationExit += delegate { BringBack(true); }; }
        back.Start();
    }

    // a frame that can be sized, and clearly smaller than the monitor
    static bool Ordinary(IntPtr h)
    {
        RECT r;
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
        if ((GetWindowLong(h, -16) & 0x00C40000) != 0x00C40000 || !GetWindowRect(h, out r) || !GetMonitorInfo(MonitorFromWindow(h, MONITOR_DEFAULTTONEAREST), ref mi)) return false;
        return r.Right - r.Left < mi.rcMonitor.Right - mi.rcMonitor.Left || r.Bottom - r.Top < mi.rcMonitor.Bottom - mi.rcMonitor.Top;
    }

    // the corner of the monitor it came from
    static void Origin(IntPtr h, RECT from)
    {
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
        if (GetMonitorInfo(MonitorFromRect(ref from, MONITOR_DEFAULTTONEAREST), ref mi)) SetWindowPos(h, IntPtr.Zero, mi.rcMonitor.Left, mi.rcMonitor.Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNC);
    }

    // Nobody placed it (GlazeWM leaves some windows alone), or it stayed hidden: back where its program had it.
    static void BringBack(bool all)
    {
        foreach (var w in aside.ToList())
        {
            bool visible = IsWindowVisible(w.Key);
            int at, age = unchecked(Environment.TickCount - w.Value.At);
            if (visible) lock (shownLock) if (firstShown.TryGetValue(w.Key, out at)) age = unchecked(Environment.TickCount - at);
            if (!all && age < (visible ? 500 : 5000)) continue;
            aside.Remove(w.Key);
            RECT r;
            if (!GetWindowRect(w.Key, out r) || r.Left <= -32000 || OnScreen(r) || Scroller.Has(w.Key)) continue;      // gone, minimised, in its place
            RECT f = w.Value.From;
            IntPtr h = w.Key;
            Log("put back: " + h + (visible ? ", nobody placed it" : ", still hidden"));
            if (all) SetWindowPos(h, IntPtr.Zero, f.Left, f.Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNC);
            else ThreadPool.QueueUserWorkItem(delegate { SetWindowPos(h, IntPtr.Zero, f.Left, f.Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE); });
        }
        if (aside.Count == 0 && back != null) back.Stop();
    }

    static bool OnScreen(RECT r) { return MonitorFromRect(ref r, 0 /* MONITOR_DEFAULTTONULL */) != IntPtr.Zero; }

    // a place just outside the monitor where no other one is, and from where it still counts as this monitor's
    static bool Beside(IntPtr monitor, RECT r, out RECT to)
    {
        to = r;
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
        if (!GetMonitorInfo(monitor, ref mi)) return false;
        RECT m = mi.rcMonitor;
        int w = r.Right - r.Left, h = r.Bottom - r.Top, x = Math.Max(m.Left, Math.Min(m.Right - w, r.Left)), y = Math.Max(m.Top, Math.Min(m.Bottom - h, r.Top));
        foreach (var p in new[] { new[] { x, m.Top - h - 8 }, new[] { x, m.Bottom + 8 }, new[] { m.Left - w - 8, y }, new[] { m.Right + 8, y } })
        {
            to = new RECT { Left = p[0], Top = p[1], Right = p[0] + w, Bottom = p[1] + h };
            if (!OnScreen(to) && MonitorFromRect(ref to, MONITOR_DEFAULTTONEAREST) == monitor) return true;
        }
        return false;
    }

    // Some programs show a window at once, or put it back where it was as they show it: moved at that moment then.
    // GlazeWM may be placing it already, so it draws the workspace again afterwards.
    static Timer redraw;

    static void AtShown(IntPtr h)
    {
        CoverFor(h);
        if (!spawnAtCursor || Fullscreen.Now || !IsWindowVisible(h) || !ToItsMonitor(h)) return;
        if (redraw == null) redraw = new Timer(delegate { GlazeIpc.Command("wm-redraw"); }, null, Timeout.Infinite, Timeout.Infinite);
        redraw.Change(150, Timeout.Infinite);
    }

    // the windows around a new one move: not on the screen before all are in place (Cover.cs)
    static void CoverFor(IntPtr h)
    {
        Spawn s;
        RECT r;
        if (!spawnAtCursor || !IsWindowVisible(h)) return;
        lock (shownLock) if (!spawns.TryGetValue(h, out s) || unchecked(Environment.TickCount - s.At) > 10000) return;
        if (GetWindowRect(h, out r) && IsAppWindow(h, r)) Cover.Show(s.Monitor, h, false);
    }

    static bool Tiles(IntPtr monitor)
    {
        var p = places;
        string name;
        if (p == null || !p.Workspaces.TryGetValue(monitor, out name)) return false;
        var s = settings;
        return s == null || FloatingWorkspaces.TilingOn(s) && !Json.List(Json.Get(s, "floating_workspaces")).Any(x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture) == name);
    }

    // settings.json changed (Win+Shift+L, Win+F, Win+Shift+T, Settings): if that moves the windows of a workspace in view, cover it
    static Dictionary<string, object> settings;

    static string Shape(Dictionary<string, object> s, string name)
    {
        Func<string, bool> has = key => Json.List(Json.Get(s, key)).Any(x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture) == name);
        return LayoutNames.Of(s, name) + has("floating_workspaces") + has(ScrollingGlaze.SingleKey) + FloatingWorkspaces.TilingOn(s);
    }

    // Just features and bar (JustBar.cs): only what the bar and its widgets need. Nothing here looks at windows, but for the popups of the
    // bar, which get the keyboard.
    static void OnlyTheBar()
    {
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Forms.WindowsFormsSynchronizationContext());
        System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;
        try { BarConfig.Write(); } catch (Exception e) { Log(ErrorLog.Add("bar config", e)); }      // Windows may be light now, and was dark
        try { JustBar.StartBar(); } catch (Exception e) { Log(ErrorLog.Add("the bar", e)); }
        JustBar.Watch(Log);
        SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, IntPtr.Zero, popupProc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        Fullscreen.Start(Log);
        settings = HelperSettings.Load();
        BarKeys.Start(Log);
        WorkArea.KeepStrip(Log);
        LayoutToast.Start();
        LauncherFocus.Start(Log);
        NightLight.Start(Log);
        Mic.Start(Log);
        Vpn.Start(Log);
        Updates.Start(Log, (title, text) => LayoutToast.Notify("updates", title, text));
        LocalSend.Start(Log);
        Notices.Start(Log);
        Fullscreen.Changed += delegate(bool busy) { ThreadPool.QueueUserWorkItem(delegate { try { Notices.Publish(busy); } catch { } }); };
        WelcomeStart.Start(Log);
        Caffeine.Start(Log);
        try { LockPower.Start(Log); } catch (Exception e) { Log(ErrorLog.Add("power plan", e)); }
        Remind.Start(Log);
        Timers.Start(Log);
        PhoneDoor.Start(Log);
        Voice.Start(Log);
        Wake.Start(Log);
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { if (ErrorLog.Start()) { Thread.Sleep(15000); LayoutToast.Notify("feedback", "MadomakaseHelper had crashed", "What happened is written down: Settings > Feedback"); } } catch { }
        });
        settingsWatch = new FileWatch(HelperSettings.FilePath, SynchronizationContext.Current, delegate
        {
            if (logPath != null && !ErrorLog.On) { logPath = null; try { ErrorLog.Delete(); } catch { } }
            Lang.Again();
            Caffeine.Look();
            try { LockPower.LoadSettings(); } catch (Exception e) { Log(ErrorLog.Add("power plan", e)); }
            Notices.Look(Log);
            PhoneDoor.LoadSettings();
            Voice.LoadSettings();
        });
        System.Windows.Forms.Application.Run();
    }
    static readonly WinEventProc popupProc = delegate(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (hwnd == IntPtr.Zero || idObject != OBJID_WINDOW || idChild != 0 || GetAncestor(hwnd, GA_ROOT) != hwnd) return;
        LauncherFocus.OnShow(hwnd);
    };

    static void ApplySettings()
    {
        var now = HelperSettings.Load();
        var old = settings;
        var p = places;
        settings = now;
        rules = null;
        if (logPath != null && !ErrorLog.On) { logPath = null; try { ErrorLog.Delete(); } catch { } }      // switched off meanwhile
        Lang.Again();
        Cover.LoadSettings();
        if (old != null && p != null)
            foreach (var w in p.Workspaces) if (p.Filled.Contains(w.Value) && Shape(old, w.Value) != Shape(now, w.Value)) Cover.Show(w.Key, IntPtr.Zero, true);
        Fader.LoadSettings(); LoadCorners(); Frames.LoadSettings(); LookAgain();
        TerminalFont.LoadSettings();
        Caffeine.Look();
        try { LockPower.LoadSettings(); } catch (Exception e) { Log(ErrorLog.Add("power plan", e)); }
        LoadFocusNew(); CursorHider.LoadSettings(); WinDrag.LoadSettings(); MouseRules.LoadSettings(); HoverFocus.LoadSettings(); FloatingWorkspaces.LoadSettings(); Layouts.LoadSettings(); ScrollingGlaze.LoadSettings(); Touchpad.LoadSettings(); Taskbar.LoadSettings();
        Dock.LoadSettings();
        PhoneDoor.LoadSettings();
        Voice.LoadSettings();
        Notices.Look(Log);
    }

    // returns whether it was on another one
    static bool ToItsMonitor(IntPtr h)
    {
        Spawn s;
        lock (shownLock) if (!spawns.TryGetValue(h, out s) || unchecked(Environment.TickCount - s.At) > 5000) return false;
        RECT r;
        if (!GetWindowRect(h, out r) || !IsAppWindow(h, r)) return false;
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        if (!IsWindowVisible(h)) Cover.Prepare(s.Monitor);
        FocusFor(s.Monitor, pid);
        IntPtr on = MonitorFromWindow(h, MONITOR_DEFAULTTONEAREST);
        if (on == s.Monitor) return false;
        MONITORINFO a = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) }, b = a;
        if (!GetMonitorInfo(on, ref a) || !GetMonitorInfo(s.Monitor, ref b)) return false;
        // the same place there, as far as it fits; smaller than the monitor, or GlazeWM takes it for a fullscreen window
        RECT f = a.rcWork, t = b.rcWork;
        int w = Math.Min(r.Right - r.Left, (t.Right - t.Left) * 9 / 10), hgt = Math.Min(r.Bottom - r.Top, (t.Bottom - t.Top) * 8 / 10);
        double x = (double)(r.Left - f.Left) / Math.Max(1, f.Right - f.Left - (r.Right - r.Left)), y = (double)(r.Top - f.Top) / Math.Max(1, f.Bottom - f.Top - (r.Bottom - r.Top));
        int left = t.Left + (int)(Math.Max(0, Math.Min(1, x)) * (t.Right - t.Left - w)), top = t.Top + (int)(Math.Max(0, Math.Min(1, y)) * (t.Bottom - t.Top - hgt));
        // Without asking the program first the window moves at once, even while the program is busy starting; the call
        // only returns when it has noticed, so not on this thread.
        ThreadPool.QueueUserWorkItem(delegate { if (MonitorFromWindow(h, MONITOR_DEFAULTTONEAREST) != s.Monitor) SetWindowPos(h, IntPtr.Zero, left, top, w, hgt, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOSENDCHANGING); });
        Log((IsWindowVisible(h) ? "as it is shown: " : "before it is shown: ") + h + " " + Path.GetFileName(ProcessPath(h)) + " moved to its monitor");
        return true;
    }

    // Only for a window somebody asked for (a shortcut, Enter, a program that has just started): a hidden window that some
    // program in the background creates must not take the focus.
    static IntPtr focusedFor;
    static int focusedAt;

    static void FocusFor(IntPtr monitor, uint pid)
    {
        if (monitor == focusedFor && unchecked(Environment.TickCount - focusedAt) < 1500) return;
        var shown = places;
        string workspace;
        if (shown == null || shown.Focused == monitor || !shown.Workspaces.TryGetValue(monitor, out workspace)) return;
        if (!WinKeyMask.Launching)
            try { using (var p = System.Diagnostics.Process.GetProcessById((int)pid)) if ((DateTime.Now - p.StartTime).TotalSeconds > 8) return; } catch { return; }
        focusedFor = monitor; focusedAt = Environment.TickCount;
        ThreadPool.QueueUserWorkItem(delegate { bool ok = GlazeIpc.Command("focus --workspace " + workspace); Log("before it is shown: workspace " + workspace + " focused" + (ok ? "" : " (failed)")); });
    }

    // what every monitor shows and which one GlazeWM has focused, asked for after each of its events
    sealed class Places { public IntPtr Focused; public Dictionary<IntPtr, string> Workspaces = new Dictionary<IntPtr, string>(); public HashSet<string> Filled = new HashSet<string>(); public HashSet<IntPtr> Windows = new HashSet<IntPtr>(); }
    static volatile Places places;
    static Timer look;

    static void LookAgain() { var t = look; if (t != null) t.Change(5, Timeout.Infinite); }

    static int looking;                                             // 0: nobody looks, 1: somebody does, 2: and something changed since
    static void StartPlaces()
    {
        look = new Timer(delegate
        {
            // one at a time, or an older answer of GlazeWM could come after a newer one
            if (Interlocked.Exchange(ref looking, 2) != 0) return;
            Interlocked.Exchange(ref looking, 1);
            Part("places", LookNow);
            if (Interlocked.Exchange(ref looking, 0) == 2) LookAgain();
        }, null, 0, Timeout.Infinite);
        Fullscreen.Changed += delegate { LookAgain(); };
        WorkArea.Resized += LookAgain;
    }

    // an error in one of them stops neither the others nor the helper
    static void Part(string name, Action what) { try { what(); } catch (Exception e) { Log(ErrorLog.Add(name, e)); } }

    static void LookNow()
    {
        if (Fullscreen.Now) return;
        var p = new Places();
        var all = GlazeIpc.Monitors();
        Part("see-through", () => Fader.Update(all));                                       // first: it is on the screen
        Part("on top", () => OnTop.Update(all));
        Part("borders", () => Frames.Update(all));
        Part("dock", () => Dock.Update(all));
        Part("terminal size", () => TerminalSize.Update(all));
        foreach (var m in all)
        {
            var h = new IntPtr(Convert.ToInt64(Json.Get(m, "handle") ?? 0L));
            if (Json.Bool(Json.Get(m, "hasFocus"), false)) p.Focused = h;
            string name = Json.Get(MonitorLayout.Shown(m), "name") as string;
            if (name != null) p.Workspaces[h] = name;
            foreach (var ws in Json.List(Json.Get(m, "children")))
            {
                var tiles = Layouts.Leaves(ws).ToList();
                if (tiles.Count > 1) p.Filled.Add(Json.Get(ws, "name") as string);
                if (Json.Get(ws, "name") as string == name) foreach (var w in tiles) p.Windows.Add(new IntPtr(Convert.ToInt64(Json.Get(w, "handle") ?? 0L)));
            }
        }
        var before = places;
        places = p;
        // GlazeWM has drawn another workspace: windows too big for their tile
        if (before != null && p.Workspaces.Any(w => !before.Workspaces.ContainsKey(w.Key) || before.Workspaces[w.Key] != w.Value)) Layouts.Changed();
    }

    static IntPtr SpawnMonitor(IntPtr hwnd)
    {
        Spawn s; POINT p;
        lock (shownLock) if (spawns.TryGetValue(hwnd, out s)) return s.Monitor;
        return GetCursorPos(out p) ? MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST) : IntPtr.Zero;
    }

    static void Corner(IntPtr h)
    {
        if (shape == 0 || shape != DWMWCP_DONOTROUND && ourLook.Contains(Path.GetFileNameWithoutExtension(ProcessPath(h)))) return;
        int v = shape;
        DwmSetWindowAttribute(h, DWMWA_WINDOW_CORNER_PREFERENCE, ref v, 4);
    }

    // Games are let go: fullscreen games break when GlazeWM moves or resizes them.
    static readonly Regex gamePath = new Regex(
        @"\\(steamapps\\common|Epic Games|GOG Games|GOG Galaxy\\Games|XboxGames|Riot Games|EA Games|Ubisoft Game Launcher\\games|Rockstar Games|Moonlight Game Streaming)\\",
        RegexOptions.IgnoreCase);

    static string ProcessPath(IntPtr h)
    {
        uint pid; GetWindowThreadProcessId(h, out pid);
        string name = "";
        IntPtr hp = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (hp != IntPtr.Zero)
        {
            var sb = new StringBuilder(1024); int size = sb.Capacity;
            if (QueryFullProcessImageName(hp, 0, sb, ref size)) name = sb.ToString();
            CloseHandle(hp);
        }
        return name;
    }

    // ---------------------------------------------------------------- window events
    static void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (hwnd == IntPtr.Zero || idObject != OBJID_WINDOW || idChild != 0) return;
        if (GetAncestor(hwnd, GA_ROOT) != hwnd) return;                              // top-level only
        if (ev == EVENT_OBJECT_LOCATIONCHANGE) { BeforeShown(hwnd); return; }
        if (ev != EVENT_OBJECT_CREATE) Dock.OnWindow(ev, hwnd);
        if ((ev == EVENT_OBJECT_DESTROY || ev == EVENT_OBJECT_HIDE) && places != null && places.Windows.Contains(hwnd)) Log("win event " + ev.ToString("X") + " " + hwnd);
        if (ev == EVENT_OBJECT_DESTROY || ev == EVENT_OBJECT_HIDE)
        {
            // a tiled window in view goes: the others take its place
            var shown = places;
            if (ev == EVENT_OBJECT_HIDE && shown != null && shown.Windows.Count > 1 && shown.Windows.Contains(hwnd)) Cover.Show(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST), IntPtr.Zero, false);
            lock (shownLock) { firstShown.Remove(hwnd); if (ev == EVENT_OBJECT_DESTROY) spawns.Remove(hwnd); }
            return;
        }
        if (spawnAtCursor && (ev == EVENT_OBJECT_CREATE || ev == EVENT_OBJECT_SHOW)) KeepMonitor(hwnd);
        if (ev == EVENT_OBJECT_CREATE && spawnAtCursor && !Fullscreen.Now)
        {
            uint pid;
            if (GetWindowThreadProcessId(hwnd, out pid) != 0) Watch(pid);
            BeforeShown(hwnd);
        }
        if (ev != EVENT_OBJECT_SHOW) return;
        bool first;
        lock (shownLock) first = !firstShown.ContainsKey(hwnd);
        if (first) { if (aside.ContainsKey(hwnd) && !Ordinary(hwnd)) Aside(hwnd); AtShown(hwnd); }
        if (IsPopup(hwnd)) NotePopup(hwnd);
        else if (first) NoteBig(hwnd);
        LauncherFocus.OnShow(hwnd);
        AdminPrompt.OnShow(hwnd);
        Taskbar.OnShow(hwnd);
        WindowsPopup.OnShow(hwnd);
        Corner(hwnd);
        lock (shownLock)
        {
            if (!firstShown.ContainsKey(hwnd)) firstShown[hwnd] = Environment.TickCount;
            if (firstShown.Count > 4096) firstShown.Clear();
        }
    }

    static bool IsFresh(IntPtr hwnd)
    {
        int at;
        // GlazeWM's word can come before Windows' own event of the same window: wait for that a moment
        for (int i = 0; i < 10; i++)
        {
            lock (shownLock) if (firstShown.TryGetValue(hwnd, out at)) return unchecked(Environment.TickCount - at) < 5000;
            Thread.Sleep(20);
        }
        return false;
    }

    // ---------------------------------------------------------------- GlazeWM events (background thread)
    static void OnGlazeEvent(Dictionary<string, object> e)
    {
        string type = Json.Get(e, "eventType") as string;
        Log("event " + type);
        ScrollingGlaze.Changed();
        LookAgain();
        if (type == "focus_changed") { MouseRules.Focused(e); FloatingWorkspaces.Focused(); }
        if (type == "workspace_activated" && FloatingWorkspaces.One) MonitorLayout.Changed(150);          // one too many
        if (type == "focus_changed" || type == "workspace_activated" || type == "workspace_deactivated") return;
        Layouts.Changed();                                           // the others can change what a workspace holds
        if (type == "monitor_added" || type == "monitor_removed" || type == "monitor_updated" || type == "subscribed") { MonitorLayout.Changed(); return; }
        if (type == "focused_container_moved")
        {
            // a window moved to another workspace: it may now be on one that does not tile
            var moved = Json.Obj(Json.Get(e, "movedContainer")) ?? e.Values.Select(v => Json.Obj(v)).FirstOrDefault(v => v != null && Json.Get(v, "type") as string == "window");
            if (moved != null && Json.Get(moved, "type") as string == "window") FloatingWorkspaces.Check(Json.Get(moved, "id") as string);
            return;
        }
        if (type != "window_managed") return;                        // window_unmanaged: only the layouts
        var w = Json.Obj(Json.Get(e, "managedWindow"));
        if (w == null) return;
        string id = Json.Get(w, "id") as string;
        var hwnd = new IntPtr(Convert.ToInt64(Json.Get(w, "handle") ?? 0L));
        if (id == null || hwnd == IntPtr.Zero) return;
        string path = ProcessPath(hwnd);
        Log("managed " + hwnd + " " + Path.GetFileName(path) + " \"" + (Json.Get(w, "title") as string) + "\"");

        if (games && gamePath.IsMatch(path))
        {
            bool ok = GlazeIpc.Command("--id " + id + " ignore");
            Log("  game: handed back to Windows (" + (ok ? "ok" : "failed") + ")");
            return;
        }
        if (IsPopup(hwnd)) { LetGo(id, hwnd); return; }               // no place of its own, and nothing to jump to
        bool fresh = IsFresh(hwnd);
        if (spawnAtCursor && fresh) MoveToCursorMonitor(id, hwnd);
        if (fresh && ApplyRule(id, hwnd, Json.Get(w, "processName") as string ?? Path.GetFileNameWithoutExtension(path), w)) return;
        FloatingWorkspaces.Check(id);                                // after the move: the workspace it ends up on
        BigAgain(hwnd);
        if (focusNew && fresh) FocusNew(id);                         // and where it ends up there
        Cover.Managed(hwnd);
    }

    // Settings > Make your own > window rules. Returns true when the window is left alone from now on.
    static List<WindowRules.Rule> rules;
    static bool ApplyRule(string id, IntPtr hwnd, string process, Dictionary<string, object> w)
    {
        var all = rules;
        if (all == null) rules = all = WindowRules.All(settings);
        if (all.Count == 0) return false;
        var r = WindowRules.For(all, process, Json.Get(w, "className") as string, Json.Get(w, "title") as string);
        if (r == null) return false;
        if (r.State == "ignore") { Log("  rule " + r.Id + ": left alone"); return GlazeIpc.Command("--id " + id + " ignore"); }
        bool ok = true;
        if (r.Workspace > 0 && (r.Main || !FloatingWorkspaces.One))
        {
            var monitors = GlazeIpc.Monitors();
            int from = monitors.FindIndex(m => Json.List(Json.Get(m, "children")).Any(ws => Contains(ws, id))), to = from;
            if (r.Main) { long main = MonitorFromPoint(new POINT(), MONITOR_DEFAULTTONEAREST).ToInt64(); to = monitors.FindIndex(m => Convert.ToInt64(Json.Get(m, "handle") ?? 0L) == main); }
            if (from >= 0 && to >= 0)
            {
                string name = (MonitorLayout.Block(monitors, to) * WorkspacesPerMonitor + (FloatingWorkspaces.One ? 1 : r.Workspace)).ToString();
                var at = Json.List(Json.Get(monitors[from], "children")).First(ws => Contains(ws, id));
                if (Json.Get(at, "name") as string != name)
                {
                    // a workspace that is not open yet opens on the monitor the window is on: go there first
                    string there = Json.Get(MonitorLayout.Shown(monitors[to]), "name") as string;
                    if (from != to && there != null && there != name) ok = GlazeIpc.Command("--id " + id + " move --workspace " + there);
                    ok &= GlazeIpc.Command("--id " + id + " move --workspace " + name);
                }
                if (r.Follow && !Fullscreen.Active) ok &= GlazeIpc.Command("focus --workspace " + name);
            }
        }
        if (r.State != null) ok &= GlazeIpc.Command("--id " + id + (r.State == "float" ? " set-floating --centered" : " set-tiling"));
        Log("  rule " + r.Id + ": " + r.What + (ok ? "" : " (failed)"));
        return false;
    }

    // The window opened on another monitor than the mouse: move it to the workspace shown there and keep
    // it focused. Windows that a window rule sent to a hidden workspace are left alone.
    static void MoveToCursorMonitor(string id, IntPtr hwnd)
    {
        if (Fullscreen.Active) return;                               // a game in front keeps the focus
        IntPtr target = SpawnMonitor(hwnd);
        if (target == IntPtr.Zero) return;
        // GlazeWM files a new window into the *focused* workspace, wherever Windows first drew it, so compare
        // workspaces (not where the window is right now)
        string workspace = null, current = null;
        foreach (var m in GlazeIpc.Monitors())
        {
            var shown = Json.List(Json.Get(m, "children")).FirstOrDefault(ws => Json.Bool(Json.Get(ws, "isDisplayed"), false));
            if (shown == null) continue;
            if (Contains(shown, id)) current = Json.Get(shown, "name") as string;
            if (Convert.ToInt64(Json.Get(m, "handle") ?? 0L) == target.ToInt64()) workspace = Json.Get(shown, "name") as string;
        }
        if (workspace == null || current == null || current == workspace) return;
        bool ok = GlazeIpc.Command("--id " + id + " move --workspace " + workspace, "focus --container-id " + id);
        Log("  opened away from the cursor: moved to workspace " + workspace + (ok ? "" : " (failed)"));
    }

    // A new window gets the focus and the cursor jumps to its middle, so it can be used (and typed into) at once.
    // Only when it ends up on a workspace that is shown: one a window rule sent elsewhere is left alone.
    static void FocusNew(string id)
    {
        if (Fullscreen.Active) return;                               // never take the focus from a game in front
        Dictionary<string, object> w = null;
        string workspace = null;
        foreach (var m in GlazeIpc.Monitors())
        {
            var shown = Json.List(Json.Get(m, "children")).FirstOrDefault(ws => Json.Bool(Json.Get(ws, "isDisplayed"), false));
            if (shown != null && (w = Find(shown, id)) != null) { workspace = Json.Get(shown, "name") as string; break; }
        }
        if (w == null) return;
        if (!Json.Bool(Json.Get(w, "hasFocus"), false)) GlazeIpc.Command("focus --container-id " + id);
        if (FloatingWorkspaces.IsFloating(workspace)) return;         // without tiling the cursor stays where it is
        // GlazeWM's layout position (real pixels, as this process): Windows may not have moved the window yet
        int x = Json.Int(Json.Get(w, "x"), 0), y = Json.Int(Json.Get(w, "y"), 0);
        int width = Json.Int(Json.Get(w, "width"), 0), height = Json.Int(Json.Get(w, "height"), 0);
        if (width <= 0 || height <= 0) return;
        POINT p;
        if (GetCursorPos(out p) && p.X >= x && p.X < x + width && p.Y >= y && p.Y < y + height)           // already on it
        {
            jumped = new Jump { Id = id, Window = new IntPtr(Convert.ToInt64(Json.Get(w, "handle") ?? 0L)), X = p.X, Y = p.Y, At = Environment.TickCount };
            return;
        }
        SetCursorPos(x + width / 2, y + height / 2);
        jumped = new Jump { Id = id, Window = new IntPtr(Convert.ToInt64(Json.Get(w, "handle") ?? 0L)), X = x + width / 2, Y = y + height / 2, At = Environment.TickCount };
        Log("  new window: focused, cursor moved to it");
    }

    // The layout may move the new window away from under the cursor just after that, and the one that comes to lie there
    // takes the focus (focus follows mouse): the cursor goes along then, unless the mouse was moved meanwhile.
    // The same when the layout changes: the window with the focus keeps it. There the cursor only goes along if it was on
    // that window (not from the bar, where a workspace was clicked) and "mouse follows focus" is on.
    sealed class Jump { public string Id; public IntPtr Window; public int X, Y, At; public bool Stay; }
    static volatile Jump jumped;

    static void AfterArranging()
    {
        var j = jumped;
        if (j == null || unchecked(Environment.TickCount - j.At) > 2000) return;
        jumped = null;
        ThreadPool.QueueUserWorkItem(delegate
        {
            // Scrolling places the windows after GlazeWM's layout
            for (int i = 0, still = 0; i < 60 && still < 4; i++) { Thread.Sleep(10); still = Layouts.Busy || Scroller.Busy ? 0 : still + 1; }
            POINT p;
            RECT r;
            if (Fullscreen.Active || !GetCursorPos(out p) || p.X != j.X || p.Y != j.Y || !IsWindowVisible(j.Window) || DwmGetWindowAttribute(j.Window, 9, out r, 16) != 0) return;
            bool over = p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
            if (!over && !j.Stay && !WinDrag.Lately) SetCursorPos((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
            if (GetForegroundWindow() != j.Window) GlazeIpc.Command("focus --container-id " + j.Id);
        });
    }

    static void BeforeArranging(string id, IntPtr window)
    {
        var j = jumped;
        POINT p;
        if (j != null && unchecked(Environment.TickCount - j.At) < 1000 || !GetCursorPos(out p)) return;      // a new window is it
        RECT r;
        bool on = DwmGetWindowAttribute(window, 9, out r, 16) == 0 && p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
        jumped = new Jump { Id = id, Window = window, X = p.X, Y = p.Y, At = Environment.TickCount, Stay = !on || !MouseRules.Jumps };
    }

    static Dictionary<string, object> Find(object container, string id)
    {
        foreach (var c in Json.List(Json.Get(container, "children")))
        {
            var d = Json.Obj(c);
            if (d == null) continue;
            if (Json.Get(d, "id") as string == id) return d;
            var inner = Find(d, id);
            if (inner != null) return inner;
        }
        return null;
    }

    static bool Contains(object container, string id)
    {
        foreach (var c in Json.List(Json.Get(container, "children")))
            if (Json.Get(c, "id") as string == id || Contains(c, id)) return true;
        return false;
    }

    // ---------------------------------------------------------------- monitor cycling (separate process)
    static int CycleMonitor(bool move, string direction)
    {
        var monitors = GlazeIpc.Monitors();
        if (monitors.Count < 2) return monitors.Count == 0 ? 1 : 0;
        int focused = monitors.FindIndex(m => Json.Bool(Json.Get(m, "hasFocus"), false));
        if (focused < 0) focused = 0;
        int next = (focused + (direction == "previous" || direction == "prev" ? monitors.Count - 1 : 1)) % monitors.Count;
        if (!move) return GlazeIpc.Command("focus --monitor " + next) ? 0 : 1;
        var shown = Json.List(Json.Get(monitors[next], "children")).FirstOrDefault(ws => Json.Bool(Json.Get(ws, "isDisplayed"), false));
        string name = shown == null ? null : Json.Get(shown, "name") as string;
        if (name == null) return 1;
        return GlazeIpc.Command("move --workspace " + name, "focus --workspace " + name) ? 0 : 1;
    }

    // touchpad (see Touchpad.cs), like natural scrolling: three fingers focus a window, four switch workspaces like Win+Tab
    static void OnSwipe(int fingers, string direction)
    {
        MouseRules.Swiped();
        if (fingers == 3) GlazeIpc.Command("focus --direction " + Touchpad.Opposite(direction));
        else if (FloatingWorkspaces.One) return;
        else if (direction == "left") Workspace("focus", "swipe-next");
        else if (direction == "right") Workspace("focus", "swipe-previous");
    }

    // --next-layout (Win+Shift+L, separate process): the focused workspace's next tiling layout; the running helper applies it
    static int NextLayout()
    {
        string name = FocusedWorkspace();
        if (name == null) return 1;
        var s = HelperSettings.Load();
        LayoutNames.Next(s, name);
        HelperSettings.Save(s);
        // a short notice of it, shown by the running helper
        var monitor = GlazeIpc.Monitors().FirstOrDefault(m => Json.Bool(Json.Get(m, "hasFocus"), false));
        bool tiles = FloatingWorkspaces.TilingOn(s) && !Json.List(Json.Get(s, "floating_workspaces")).Any(x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture) == name);
        int n;
        LayoutToast.Tell(LayoutNames.Of(s, name), tiles && int.TryParse(name, out n) ? (n - 1) % WorkspacesPerMonitor + 1 : 0, Convert.ToInt64(Json.Get(monitor, "handle") ?? 0L));
        return 0;
    }

    static string FocusedWorkspace()
    {
        var shown = GlazeIpc.Monitors().Where(m => Json.Bool(Json.Get(m, "hasFocus"), false))
            .SelectMany(m => Json.List(Json.Get(m, "children"))).FirstOrDefault(ws => Json.Bool(Json.Get(ws, "isDisplayed"), false));
        return shown == null ? null : Json.Get(shown, "name") as string;
    }

    // ---------------------------------------------------------------- per-monitor workspaces (separate process)
    // Every monitor has its own workspaces 1-10: one block of GlazeWM workspaces ("1".."10", "11".."20", ...;
    // display_name 1-10, see config.yaml), kept apart by MonitorLayout, also when monitors come and go.
    // Switching (Win+1..0, Win+Tab, Win+Ctrl+arrows) acts on the monitor under the mouse: a monitor showing an
    // empty workspace has no window that hover focus could focus, so GlazeWM's focused monitor may be the other
    // one. Moving the focused window (Win+Shift+N) uses the monitor that window is on.
    public const int WorkspacesPerMonitor = MonitorLayout.PerMonitor;

    static int Workspace(string mode, string target)
    {
        if (!HelperSettings.Workspaces(HelperSettings.Load())) return 0;             // there is only one
        var monitors = GlazeIpc.Monitors();
        if (monitors.Count == 0) return 1;
        int index = monitors.FindIndex(m => Json.Bool(Json.Get(m, "hasFocus"), false));
        if (mode == "focus")
        {
            POINT p;
            SetProcessDpiAwarenessContext(new IntPtr(-4));                           // real pixels, as GlazeWM
            if (GetCursorPos(out p))
            {
                long under = MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST).ToInt64();
                int i = monitors.FindIndex(m => Convert.ToInt64(Json.Get(m, "handle") ?? 0L) == under);
                if (i >= 0) index = i;
            }
        }
        if (index < 0) index = 0;
        var workspaces = Json.List(Json.Get(monitors[index], "children"));
        var shown = workspaces.FirstOrDefault(ws => Json.Bool(Json.Get(ws, "isDisplayed"), false));
        string shownName = shown == null ? null : Json.Get(shown, "name") as string;
        string name;
        if (target == "next-active" || target == "previous-active")
        {
            // the open workspaces of this monitor, in order, wrapping around
            var open = workspaces.Select(ws => Json.Get(ws, "name") as string).Where(x => x != null)
                .OrderBy(x => { int v; return int.TryParse(x, out v) ? v : int.MaxValue; }).ToList();
            if (open.Count < 2) return 0;
            int at = Math.Max(0, open.IndexOf(shownName));
            name = open[(at + (target == "next-active" ? 1 : open.Count - 1)) % open.Count];
        }
        else
        {
            int n;
            bool swipe = target == "swipe-next" || target == "swipe-previous";
            if (swipe || target == "next" || target == "previous" || target == "prev")
            {
                // next / previous of the workspace shown on this monitor, empty ones included; the shortcuts wrap 10 -> 1,
                // a swipe stops at both ends
                int current;
                if (!int.TryParse(shownName, out current) || current < 1) current = 1;
                int local = (current - 1) % WorkspacesPerMonitor;
                if (target == (swipe ? "swipe-next" : "next")) local++; else local--;
                if (swipe && (local < 0 || local >= WorkspacesPerMonitor)) return 0;
                n = (local + WorkspacesPerMonitor) % WorkspacesPerMonitor + 1;
            }
            else if (!int.TryParse(target, out n) || n < 1 || n > WorkspacesPerMonitor) return 2;
            name = (MonitorLayout.Block(monitors, index) * WorkspacesPerMonitor + n).ToString();
        }
        if (mode == "move") return GlazeIpc.Command("move --workspace " + name) ? 0 : 1;
        if (mode == "follow") return GlazeIpc.Command("move --workspace " + name, "focus --workspace " + name) ? 0 : 1;
        // a workspace that is not open yet opens on the focused monitor (none is bound to one): focus this one first
        bool isOpen = monitors.Any(m => Json.List(Json.Get(m, "children")).Any(ws => Json.Get(ws, "name") as string == name));
        if (!isOpen && !Json.Bool(Json.Get(monitors[index], "hasFocus"), false))
            return GlazeIpc.Command("focus --monitor " + index, "focus --workspace " + name) ? 0 : 1;
        return GlazeIpc.Command("focus --workspace " + name) ? 0 : 1;
    }

    // --own (Own.cs): for the agent that makes something, and for Settings
    static int OwnCommand(string[] a)
    {
        try
        {
            if (a[0] == "make" && a.Length == 3 && Own.Kinds.Contains(a[1])) { AiLaunch.Unmark(); return AiLaunch.Make(a[1], a[2]); }
            if (a.Length == 3 && !Own.Kinds.Contains(a[1])) { Console.WriteLine("theme, widget, tool, shortcut or rule?"); return 2; }
            if (a[0] == "keys" && a.Length == 1) { Console.Write(Shortcuts.List()); return 0; }
            if (a[0] == "windows" && a.Length <= 2) { Console.Write(WindowRules.List(a.Length == 2 ? a[1] : null)); return 0; }
            if (a[0] == "check" && (a.Length == 1 || a.Length == 3))
            {
                var all = a.Length == 1 ? Own.All() : new List<Own.Item> { Own.Look(a[1], a[2]) };
                foreach (var i in all)
                {
                    Console.WriteLine(i.Kind + " " + i.Id + ": " + (i.Wrong.Count > 0 ? "not ready" : "fine") + (i.Kind == "tool" ? "" : !i.Added ? ", not added" : i.Changed ? ", added, changed since" : ", added"));
                    foreach (var c in i.Changes) Console.WriteLine("  " + c);
                    foreach (var w in i.Wrong) Console.WriteLine("  wrong: " + w);
                    foreach (var h in i.Hints) Console.WriteLine("  hint: " + h);
                }
                if (all.Count == 0) Console.WriteLine("nothing there yet");
                return all.Any(i => i.Wrong.Count > 0) ? 1 : 0;
            }
            if (a.Length != 3 || a[0] != "add" && a[0] != "remove") return 2;
            if (Own.ByUser(a[1]))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "MadomakaseSettings.exe"), "--page own") { UseShellExecute = false }).Dispose();
                Console.WriteLine("nothing changed: Settings > Make your own is open, there the user sees what it does and presses the button");
                return 0;
            }
            if (a[0] == "add") Own.Add(a[1], a[2]); else Own.Remove(a[1], a[2]);
            Console.WriteLine(a[1] + " " + a[2] + (a[0] == "add" ? ": added" : ": taken out"));
            return 0;
        }
        catch (Exception e) { Console.WriteLine(e.Message); return 1; }
    }

    // --problem (Problem.cs)
    static int ProblemCommand(string[] a)
    {
        if (a[0] == "crashed") { LayoutToast.Tell(Lang.X("Something crashed"), Lang.X(ErrorLog.On ? "What happened is written down: Settings > Feedback" : "Settings > Feedback")); return 0; }
        if (a.Length == 3 && a[0] == "agent") return AiLaunch.Look(a[1], a[2]);
        if (a.Length != 2 || a[0] != "issue") return 2;
        var i = Problem.Issue(a[1]);
        if (i == null) { Console.WriteLine("no issue.md there, or it has no title and text"); return 1; }
        try { if (Problem.Open(i[0], i[1])) LayoutToast.Tell(Lang.X("The text is in the clipboard"), Lang.X(Problem.PasteHere)); return 0; }
        catch (Exception e) { Console.WriteLine(e.Message); return 1; }
    }

    static void SayCrashed() { using (System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--problem crashed") { UseShellExecute = false })) { } }

    [STAThread]
    static int Main(string[] args)
    {
        Trusted.Home();
        BarConfig.Forget();
        Lang.More = name => { string de; return Keybinds.German.TryGetValue(name, out de) ? de : null; };
        // options of the helper that stays are no commands; an error while it says that something crashed is not said again
        string command = args.FirstOrDefault(x => System.Text.RegularExpressions.Regex.IsMatch(x, "^--(?!no-|keep-|log$)[a-z-]+$"));
        if (command == null) ErrorLog.Watch("MadomakaseHelper", true, null, delegate { });
        else ErrorLog.Watch("MadomakaseHelper " + command, command == "--screenshot", command == "--problem" ? (Action)null : SayCrashed, null);
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if ((a == "--monitor" || a == "--move-monitor") && i + 1 < args.Length) return CycleMonitor(a == "--move-monitor", args[i + 1].ToLowerInvariant());
            if (a == "--toggle-workspace-tiling") return FloatingWorkspaces.Toggle();
            if (a == "--toggle-tiling") return FloatingWorkspaces.ToggleAll();
            if (a == "--toggle-workspaces") return FloatingWorkspaces.ToggleNumber();
            if (a == "--next-layout") return NextLayout();
            if (a == "--let-go") { try { LockPower.Back(); } catch { } return LeaveWindows(); }
            if (a == "--toggle-taskbar") return Taskbar.Toggle();
            if (a == "--dock" && i + 1 < args.Length) return DockConfig.Command(args[i + 1].ToLowerInvariant());
            if ((a == "--mac-mode" || a == "--windows-mode") && i + 1 < args.Length) return DockConfig.ModeCommand(a == "--windows-mode", args[i + 1].ToLowerInvariant());
            if (a == "--apps") return LayoutToast.TellApps();
            if (a == "--night-light" && i + 1 < args.Length) return NightLight.Command(args[i + 1].ToLowerInvariant());
            if (a == "--calendar" && i + 1 < args.Length && args[i + 1] == "popup") return Launcher.CalendarPopup();
            if (a == "--calendar" && i + 1 < args.Length) return Calendar.Command(args.Skip(i + 1).ToArray());
            if (a == "--mic" && i + 1 < args.Length) return Mic.Command(args[i + 1].ToLowerInvariant());
            if (a == "--caffeine" && i + 1 < args.Length) return Caffeine.Command(args[i + 1].ToLowerInvariant());
            if (a == "--terminal-size" && i + 1 < args.Length) { try { return TerminalSize.Command(args[i + 1]); } catch { return 1; } }
            if (a == "--terminal") return Terminals.Command(args.Skip(i + 1).ToArray());
            if (a == "--launcher-settings") return Launcher.OpenSettings();
            if (a == "--nettools" && i + 1 < args.Length) return NetTools.Command(args.Skip(i + 1).ToArray());
            if (a == "--ai" && i + 1 < args.Length) return AiLaunch.Command(args.Skip(i + 1).ToArray());
            if (a == "--remote" && i + 1 < args.Length) return Remote.Command(args.Skip(i + 1).ToArray());
            if (a == "--contacts" && i + 1 < args.Length && args[i + 1] == "popup") return Launcher.ContactsPopup();
            if (a == "--contacts" && i + 1 < args.Length) return Contacts.Command(args.Skip(i + 1).ToArray());
            if (a == "--remind" && i + 1 < args.Length) return Remind.Command(args.Skip(i + 1).ToArray());
            if (a == "--phone" && i + 1 < args.Length) return PhoneDoor.Command(args.Skip(i + 1).ToArray());
            if (a == "--voice" && i + 1 < args.Length) return Voice.Command(args[i + 1].ToLowerInvariant(), i + 2 < args.Length ? args[i + 2] : "");
            if (a == "--timer" && i + 1 < args.Length) return Timers.Command(args.Skip(i + 1).ToArray());
            if (a == "--shells" && i + 1 < args.Length) return Shells.Command(args.Skip(i + 1).ToArray());
            if (a == "--screenshot") return Shot.Command();
            if (a == "--record") return Launcher.Record();
            if (a == "--own" && i + 1 < args.Length) return OwnCommand(args.Skip(i + 1).ToArray());
            if (a == "--notifications" && i + 1 < args.Length && args[i + 1] == "popup") return Launcher.Notifications();
            if (a == "--notifications" && i + 1 < args.Length) { try { return Notices.Command(args.Skip(i + 1).ToArray()); } catch { return 1; } }
            if (a == "--localsend" && i + 1 < args.Length) return LocalSend.Command(args.Skip(i + 1).ToArray());
            if (a == "--vpn" && i + 1 < args.Length) return Vpn.Command(args[i + 1]);
            if (a == "--toggle-see-through" && i + 1 < args.Length) return Fader.Toggle(args[i + 1].ToLowerInvariant());
            if (a == "--problem" && i + 1 < args.Length) return ProblemCommand(args.Skip(i + 1).ToArray());
            if (a == "--single") return ScrollingGlaze.ToggleSingle(FocusedWorkspace());
            if (a == "--launcher") return Launcher.Open();
            if (a == "--wallpaper" && i + 1 < args.Length) { try { return Wallpaper.Command(args[i + 1]); } catch { return 1; } }
            if (a == "--sign-in" && i + 1 < args.Length && args[i + 1] == "restore") { try { return SignIn.Restore(true) ? 0 : 1; } catch { return 1; } }
            if (a == "--start" && !HelperSettings.JustBar) return UserSwitch.Wait();      // without GlazeWM nobody has to make room: the helper itself stays
            if (a == "--wait" || a == "--back") return UserSwitch.Run(a == "--back");
            if (a == "--bar-config") { try { BarConfig.Write(); return 0; } catch { return 1; } }   // no crash dialog: callers wait for it
            if ((a == "--workspace" || a == "--move-to-workspace" || a == "--follow-to-workspace") && i + 1 < args.Length)
                return Workspace(a == "--workspace" ? "focus" : a == "--move-to-workspace" ? "move" : "follow", args[i + 1].ToLowerInvariant());
            if (a == "--no-square-corners") shape = 0;
            if (a == "--no-spawn-at-cursor") spawnAtCursor = false;
            if (a == "--no-games") games = false;
            if (a == "--keep-start-menu-key") maskWinKey = false;
            if (a == "--log" && ErrorLog.On) logPath = ErrorLog.DetailsPath;
        }
        bool created;
        using (var m = new Mutex(true, @"Local\MadomakaseHelper.SingleInstance", out created))
        {
            if (!created) return 0;
            SetProcessDpiAwarenessContext(new IntPtr(-4));                         // per-monitor v2: real pixels
            MadoServer.Settle();
            if (HelperSettings.JustBar) { OnlyTheBar(); return 0; }
            LoadCorners();
            EnumWindows(enumProc, IntPtr.Zero);                                    // existing windows: square
            SetWinEventHook(EVENT_OBJECT_CREATE, EVENT_OBJECT_HIDE, IntPtr.Zero, hookProc, 0, 0,
                            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Forms.WindowsFormsSynchronizationContext());
            // short garbage collections only: the helper must never stall (see WinKeyMask.cs, Fullscreen.cs)
            System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;
            Fullscreen.Start(Log);                                    // a game in front: the helper steps back
            subscription = new GlazeIpc.Subscription("window_managed window_unmanaged focus_changed workspace_activated workspace_deactivated focused_container_moved monitor_added monitor_removed monitor_updated", OnGlazeEvent, Log);
            settings = HelperSettings.Load();
            Cover.Start(Log, () => Layouts.Busy || Scroller.Busy);    // the old picture stays while windows are arranged
            Layouts.Arranging = BeforeArranging;
            Layouts.Arranged = AfterArranging;
            LayoutToast.Told = ApplySettings;                         // at once, not when the file watcher hears of it
            Fader.Start(Log);                                         // see-through windows
            Frames.Start(Log);                                        // borders thicker than Windows' own
            OnTop.Start(Log);                                         // floating windows above the tiled ones
            StartPlaces();
            MonitorLayout.Start(Log);                                 // every monitor its own workspaces, also on hotplug
            TerminalSize.Start(Log);                                  // Alacritty opens as big as it was made last
            WorkArea.Start(Log, Tiles, LeftAlone);                    // without tiling: windows stay clear of the bar
            DesktopIcons.Start(Log);                                  // none behind the bar
            TerminalFont.Start(Log, (title, text) => LayoutToast.Tell(title, text));   // a font just installed, once Windows Terminal can see it
            FloatingWorkspaces.Start(Log);
            ScrollingGlaze.Start(Log);                                // the Scrolling layout
            LayoutToast.Start();                                   // Win+Shift+L: a short notice of the layout
            Layouts.Start(Log);                                       // tiling layouts (Win+Shift+L)
            CursorHider.Start();                                      // does nothing until turned on in the settings
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { Terminals.AtStart(); });
            DragFit.Start(Log);                                       // a large window dragged to a smaller monitor does not get fullscreen
            MouseRules.Start(Log, Tiles);                             // without tiling: no focus follows mouse, no cursor jumps
            HoverFocus.Start(Log);                                    // keeps Windows' own focus follows mouse off
            AdminPrompt.Start(Log);                                   // Windows' question for admin rights comes to the front
            LauncherFocus.Start(Log);                                 // the launcher opened with Win+Space gets the keyboard
            Taskbar.Start(Log);                                       // Windows' taskbar: auto-hide, hidden or shown
            Dock.Start(Log);                                          // the dock, where it is switched on
            LookAgain();
            NightLight.Start(Log);                                    // Windows' Night Light for the bar
            Mic.Start(Log);                                           // all microphones off / on, for the bar
            Vpn.Start(Log);                                           // what is below a VPN, for the bar's network icon
            Updates.Start(Log, LayoutToast.Tell);                     // a newer version?
            LocalSend.Start(Log);                                     // for the bar's widget; says when something was received
            Wallpaper.Start(Log, () => Fullscreen.Active);            // changes it by itself, where that is chosen
            Notices.Start(Log);                                       // notifications in the bar instead of Windows' own, where that is chosen
            Fullscreen.Changed += delegate(bool busy) { System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { Notices.Publish(busy); } catch { } }); };
            UserSwitch.Start(Log);                                    // another user's desktop starts: this one makes room
            WelcomeStart.Start(Log);                                  // the quick start guide, until "I am ready" is ticked
            Caffeine.Start(Log);                                      // keeps the PC awake while the bar's cup is full
            try { LockPower.Start(Log); } catch (Exception e) { Log(ErrorLog.Add("power plan", e)); }      // saves energy while the PC is locked, where that is chosen
            Drives.Start(Log);                                        // network folders of a server at home
            Remind.Start(Log);                                        // the to-do list: says when something is due
            PhoneDoor.Start(Log);                                     // the user's phones ask the AI, where that is switched on
            Timers.Start(Log);                                        // alarms and timers: rings when it is time
            Voice.Start(Log);                                         // speak instead of typing, where that is switched on
            Wake.Start(Log);                                          // after sleep: the bar shows what is true now
            Touchpad.Start(Log, OnSwipe);                             // three- and four-finger swipes on laptops
            ThreadPool.QueueUserWorkItem(delegate                     // errors.log: old entries go; did it crash the last time?
            {
                try { if (ErrorLog.Start()) { Thread.Sleep(15000); LayoutToast.Tell(Lang.X("MadomakaseHelper had crashed"), Lang.X("What happened is written down: Settings > Feedback")); } } catch { }
            });
            LoadFocusNew();
            settingsWatch = new FileWatch(HelperSettings.FilePath, System.Threading.SynchronizationContext.Current, ApplySettings);
            WinKeyMask.KeepStartKey = !maskWinKey;                    // Win+... shortcuts are masked either way
            WinDrag.Start(Log);                                       // Win + left button drags a window
            if (!WinKeyMask.Start()) Log("win key mask: hook failed");
            System.Windows.Forms.Application.Run();
        }
        return 0;
    }
}
