// MouseRules: "focus follows mouse" and "mouse follows focus", except where tiling is off, as on plain Windows.
//
//   focus follows mouse   the window the mouse came onto gets the focus after a moment. Windows' own setting for that is off,
//                         see HoverFocus.cs. If GlazeWM's is chosen (focus_follows_cursor in config.yaml), that does it as
//                         long as every workspace tiles: it is one switch for all of them.
//   mouse follows focus   settings.json "mouse_follows_focus". After a shortcut or a swipe the cursor goes to the middle of
//                         the window that got the focus, or of the monitor when its workspace is empty. GlazeWM's own
//                         (cursor_jump in config.yaml) is off: it also jumps when a workspace is clicked or scrolled to on
//                         the bar, where the mouse has to stay. What it was set to is taken over.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

static class MouseRules
{
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [StructLayout(LayoutKind.Sequential)] struct GUITHREADINFO { public int cbSize, flags; public IntPtr active, focus, capture, menuOwner, moveSize, caret; public RECT rcCaret; }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);

    public const string FollowKey = "mouse_follows_focus";
    const string PausedKey = "cursor_jump_paused";                   // of earlier versions
    static readonly Regex Marked = new Regex(@"^(\s*\w+:\s*)(true|false)(\s*#\s*madomakase:(cursor_jump|focus_follows_cursor)\s*)$");

    static Action<string> log = delegate { };
    static Func<IntPtr, bool> tiles = delegate { return true; };    // does the workspace this monitor shows tile?
    static System.Windows.Forms.Timer look;
    static Timer jump;
    static volatile bool some, all, jumps, hover;

    public static bool Some { get { return some; } }                 // a workspace, or all of them, without tiling
    public static bool Jumps { get { return jumps; } }               // mouse follows focus is wanted (where windows tile)

    // on the UI thread
    public static void Start(Action<string> logger, Func<IntPtr, bool> tilesOn)
    {
        log = logger ?? delegate { };
        tiles = tilesOn;
        jump = new Timer(delegate { Jump(); }, null, Timeout.Infinite, Timeout.Infinite);
        look = new System.Windows.Forms.Timer { Interval = Often };
        look.Tick += delegate { Look(); };
        Fullscreen.Second += delegate { if (watched && resting) Look(); };
        Fullscreen.Changed += delegate { Watch(hover && !Fullscreen.Now); };
        LoadSettings();
    }

    public static bool AnyOff(Dictionary<string, object> s) { return !FloatingWorkspaces.TilingOn(s) || FloatingWorkspaces.Read(s).Count > 0; }

    // settings.json changed, or at start (UI thread)
    public static void LoadSettings()
    {
        if (look == null) return;
        var s = HelperSettings.Load();
        all = !FloatingWorkspaces.TilingOn(s);
        some = AnyOff(s);
        if (Json.Get(s, FollowKey) != null) jumps = HelperSettings.Flag(s, FollowKey, true);
        string mode = HoverFocus.Mode(s);
        hover = !all && (mode == "windows" || mode == "glazewm" && some);
        Watch(hover && !Fullscreen.Now);
        ThreadPool.QueueUserWorkItem(delegate { Sync(); });
    }

    // ---------------------------------------------------------------- focus follows mouse
    static POINT at;
    static IntPtr over;                                              // the window under the mouse
    static int since;
    static bool entered;                                             // the mouse moved onto it, and it was not focused yet

    // Looking 20 times a second keeps a laptop's processor from sleeping (it was nine tenths of all the helper's wake-ups).
    // So once the mouse is still for a second, Windows is asked to say when it moves again, and until then there is only a
    // look every second (together with the one of Fullscreen.cs, so that it is one wake-up), for moves that Windows does not report that way (another program setting the position).
    const int Often = 50, Still = 1000, WM_INPUT = 0xFF;
    [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort page, usage; public uint flags; public IntPtr hwnd; }
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint n, uint size);
    static bool resting, watched;
    static int movedAt;
    static Sink sink;

    sealed class Sink : System.Windows.Forms.NativeWindow
    {
        public Sink() { CreateHandle(new System.Windows.Forms.CreateParams { Parent = new IntPtr(-3) /* message-only */ }); }
        protected override void WndProc(ref System.Windows.Forms.Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_INPUT && resting) Moved();
        }
    }

    static bool Report(bool on)
    {
        if (sink == null) sink = new Sink();
        var mouse = new[] { new RAWINPUTDEVICE { page = 1, usage = 2, flags = on ? 0x100u /* also in the background */ : 1u /* remove */, hwnd = on ? sink.Handle : IntPtr.Zero } };
        return RegisterRawInputDevices(mouse, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
    }

    static void Rest(bool on)
    {
        if (resting == on || on && !Report(true)) return;
        resting = on;
        if (!on) Report(false);
        look.Enabled = watched && !on;
        movedAt = Environment.TickCount;
    }

    static void Watch(bool on)
    {
        if (!on) Rest(false);
        else if (!watched)
        {
            // it was off, during a game or a screenshot: what the mouse did meanwhile is no move onto the window that is there now
            GetCursorPos(out at);
            over = GetAncestor(WindowFromPoint(at), 2);
            entered = false;
        }
        watched = on;
        look.Enabled = on && !resting;
    }

    static void Moved()
    {
        // a window that came to lie under the mouse while it was still: the mouse did not move onto that one
        IntPtr h = GetAncestor(WindowFromPoint(at), 2);
        if (h != over) { over = h; since = Environment.TickCount; entered = false; }
        Rest(false);
        Look();
    }

    static void Look()
    {
        POINT p;
        if (!GetCursorPos(out p)) return;
        bool moved = p.X != at.X || p.Y != at.Y;
        at = p;
        IntPtr h = GetAncestor(WindowFromPoint(p), 2);
        if (h != over) { over = h; since = Environment.TickCount; entered = moved; }
        if (moved) { movedAt = Environment.TickCount; Rest(false); }
        else if ((!entered || HoverFocus.Held) && unchecked(Environment.TickCount - movedAt) > Still) Rest(true);      // held: until the mouse moves
        if (!entered || unchecked(Environment.TickCount - since) < 100 || HoverFocus.Held) return;
        if (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || WinDrag.Now || InMenu()) return;          // dragging something, or a menu is open
        entered = false;
        IntPtr front = GetForegroundWindow();
        if (h != IntPtr.Zero && h != front && !LauncherFocus.IsLauncher(front) && tiles(MonitorFromPoint(p, 2))) ThreadPool.QueueUserWorkItem(delegate { Focus(h); });
    }

    // a menu of the program in front, or its window being moved
    static bool InMenu()
    {
        var g = new GUITHREADINFO { cbSize = Marshal.SizeOf(typeof(GUITHREADINFO)) };
        return GetGUIThreadInfo(0, ref g) && (g.flags & (2 | 4 | 8 | 16)) != 0;
    }

    static void Focus(IntPtr h)
    {
        try
        {
            string id = GlazeIpc.Monitors().SelectMany(m => Windows(m)).Where(w => Convert.ToInt64(Json.Get(w, "handle") ?? 0L) == h.ToInt64()).Select(w => Json.Get(w, "id") as string).FirstOrDefault();
            if (over != h || Fullscreen.Active) return;
            if (id != null) { GlazeIpc.Command("focus --container-id " + id); return; }
            // one that GlazeWM leaves alone: an ordinary window with a title bar, not the bar, a notice or a menu
            int style = GetWindowLong(h, -16), ex = GetWindowLong(h, -20);
            if ((style & 0x00C00000) != 0x00C00000 || (style & 0x08000000) != 0 || (ex & 0x08000080) != 0) return;
            WinKeyMask.TapMaskKey();                                 // Windows only lets the program with the last input do this
            SetForegroundWindow(h);
        }
        catch (Exception e) { log(ErrorLog.Add("mouse", e)); }
    }

    static IEnumerable<object> Windows(object container)
    {
        foreach (var c in Json.List(Json.Get(container, "children")))
            if (Json.Get(c, "type") as string == "window") yield return c; else foreach (var w in Windows(c)) yield return w;
    }

    // ---------------------------------------------------------------- GlazeWM's two settings
    static void Sync()
    {
        lock (TilingKeys.Gate)                                       // it writes config.yaml too
        {
            try
            {
                string path = HelperSettings.GlazeConfig;
                if (!File.Exists(path)) return;
                var s = HelperSettings.Load();
                bool off = AnyOff(s), changed = false;
                var lines = File.ReadAllText(path).Split('\n');
                bool now = lines.Select(l => Marked.Match(l.TrimEnd('\r'))).Any(m => m.Success && m.Groups[4].Value == "cursor_jump" && m.Groups[2].Value == "true");
                // the first time, or the default configuration was put back
                if (now || Json.Get(s, FollowKey) == null || Json.Get(s, PausedKey) != null)
                {
                    s[FollowKey] = now || HelperSettings.Flag(s, PausedKey, HelperSettings.Flag(s, FollowKey, false));
                    s.Remove(PausedKey);
                    HelperSettings.Save(s);
                }
                for (int i = 0; i < lines.Length; i++)
                {
                    string cr = lines[i].EndsWith("\r", StringComparison.Ordinal) ? "\r" : "";
                    var m = Marked.Match(lines[i].Substring(0, lines[i].Length - cr.Length));
                    if (!m.Success) continue;
                    bool on = !off && m.Groups[4].Value == "focus_follows_cursor" && HoverFocus.Mode(s) == "glazewm";
                    string value = on ? "true" : "false";
                    if (m.Groups[2].Value == value) continue;
                    lines[i] = m.Groups[1].Value + value + m.Groups[3].Value + cr;
                    changed = true;
                }
                if (changed)
                {
                    File.WriteAllText(path, string.Join("\n", lines), new UTF8Encoding(false));
                    GlazeIpc.Command("wm-reload-config");
                    log("mouse: GlazeWM's own focus settings changed" + (off ? ", some workspaces do not tile" : ""));
                }
                jumps = HelperSettings.Flag(s, FollowKey, true);
            }
            catch (Exception e) { log(ErrorLog.Add("mouse", e)); }
        }
    }

    // ---------------------------------------------------------------- mouse follows focus
    static volatile int swiped;
    static long target;                                              // the window that got the focus, 0: an empty workspace

    // The focus changed because of a shortcut or a swipe. Not so: a click, the mouse, a program, or a window that closed
    // (the launcher: Windows then focuses a window on any monitor).
    public static bool Asked { get { int t = swiped; return !WinDrag.Lately && WinKeyMask.ShortcutNow || t != 0 && unchecked(Environment.TickCount - t) < 1000; } }

    public static void Swiped() { swiped = Environment.TickCount | 1; }

    // GlazeWM's focus_changed
    public static void Focused(Dictionary<string, object> e)
    {
        if (all || !jumps || Fullscreen.Now) return;
        if (!Asked) return;
        var c = Json.Obj(Json.Get(e, "focusedContainer"));
        if (c == null) return;
        Interlocked.Exchange(ref target, Json.Get(c, "type") as string == "window" ? Convert.ToInt64(Json.Get(c, "handle") ?? 0L) : 0);
        tries = 0;
        jump.Change(30, Timeout.Infinite);                           // the workspace is drawn by then
    }

    static int tries;

    static void Jump()
    {
        try
        {
            POINT p;
            RECT r;
            if (WinDrag.Lately || !GetCursorPos(out p)) return;
            var h = new IntPtr(Interlocked.Read(ref target));
            // still being put in place; in Scrolling a window can wait outside the monitor until then
            if (h != IntPtr.Zero && tries++ < 30 && (Layouts.Busy || Scroller.Busy || DwmGetWindowAttribute(h, 9, out r, 16) == 0 && MonitorFromPoint(new POINT { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 }, 0) == IntPtr.Zero))
            {
                jump.Change(20, Timeout.Infinite);
                return;
            }
            if (h != IntPtr.Zero)
            {
                if (!tiles(MonitorFromWindow(h, 2)) || DwmGetWindowAttribute(h, 9, out r, 16) != 0 || r.Right <= r.Left) return;
                if (MonitorFromPoint(new POINT { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 }, 0) == IntPtr.Zero) return;
                if (p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom) return;
            }
            else
            {
                var monitor = GlazeIpc.Monitors().FirstOrDefault(m => Json.Bool(Json.Get(m, "hasFocus"), false));
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                var at = new IntPtr(Convert.ToInt64(Json.Get(monitor, "handle") ?? 0L));
                if (monitor == null || !tiles(at) || !GetMonitorInfo(at, ref mi)) return;
                r = mi.rcWork;
            }
            SetCursorPos((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
        }
        catch (Exception e) { log(ErrorLog.Add("mouse", e)); }
    }
}
