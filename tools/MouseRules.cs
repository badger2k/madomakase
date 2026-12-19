// MouseRules: where tiling is off, "focus follows mouse" and "mouse follows focus" are off too, as on plain Windows.
//
// Both are one switch for everything, in Windows (hover to activate) and in GlazeWM (focus_follows_cursor, cursor_jump).
// With tiling off everywhere they are simply switched off. With only some workspaces without tiling:
//   focus follows mouse   Windows' own (or GlazeWM's, if chosen) is off and this does it, only where windows tile: the window
//                         the mouse came onto gets the focus after a moment. Switching Windows' own on and off by where the
//                         mouse is would come too late, it can focus within a few milliseconds.
//   mouse follows focus   GlazeWM's is off, and this moves the cursor itself after a shortcut or a swipe, the same way: to
//                         the middle of the window that got the focus, or of the monitor when its workspace is empty.
// GlazeWM's two settings (config.yaml) come back when every workspace tiles again. That mouse follows focus is wanted is
// kept in settings.json meanwhile ("cursor_jump_paused").
// Part of OmarchyHelper. C# 5, ASCII only.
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
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);

    public const string PausedKey = "cursor_jump_paused";
    static readonly Regex Marked = new Regex(@"^(\s*\w+:\s*)(true|false)(\s*#\s*omarchy:(cursor_jump|focus_follows_cursor)\s*)$");

    static Action<string> log = delegate { };
    static Func<IntPtr, bool> tiles = delegate { return true; };    // does the workspace this monitor shows tile?
    static System.Windows.Forms.Timer look;
    static Timer jump;
    static volatile bool some, all, jumps;

    public static bool Some { get { return some; } }                 // a workspace, or all of them, without tiling
    public static bool Jumps { get { return jumps; } }               // mouse follows focus is wanted (where windows tile)

    // on the UI thread
    public static void Start(Action<string> logger, Func<IntPtr, bool> tilesOn)
    {
        log = logger ?? delegate { };
        tiles = tilesOn;
        jump = new Timer(delegate { Jump(); }, null, Timeout.Infinite, Timeout.Infinite);
        look = new System.Windows.Forms.Timer { Interval = 50 };
        look.Tick += delegate { Look(); };
        Fullscreen.Changed += delegate { look.Enabled = some && !all && !Fullscreen.Now; };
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
        look.Enabled = some && !all && !Fullscreen.Now;
        HoverFocus.Apply();
        ThreadPool.QueueUserWorkItem(delegate { Sync(); });
    }

    // ---------------------------------------------------------------- focus follows mouse, while Windows' own is off
    static POINT at;
    static IntPtr over;                                              // the window under the mouse
    static int since;
    static bool entered;                                             // the mouse moved onto it, and it was not focused yet

    static void Look()
    {
        POINT p;
        if (!HoverFocus.Wished || !GetCursorPos(out p)) return;
        bool moved = p.X != at.X || p.Y != at.Y;
        at = p;
        IntPtr h = GetAncestor(WindowFromPoint(p), 2);
        if (h != over) { over = h; since = Environment.TickCount; entered = moved; }
        if (!entered || unchecked(Environment.TickCount - since) < 100 || HoverFocus.Held) return;
        if (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0) return;                      // dragging something
        entered = false;
        if (h != IntPtr.Zero && h != GetForegroundWindow() && tiles(MonitorFromPoint(p, 2))) ThreadPool.QueueUserWorkItem(delegate { Focus(h); });
    }

    static void Focus(IntPtr h)
    {
        try
        {
            string id = GlazeIpc.Monitors().SelectMany(m => Windows(m)).Where(w => Convert.ToInt64(Json.Get(w, "handle") ?? 0L) == h.ToInt64()).Select(w => Json.Get(w, "id") as string).FirstOrDefault();
            if (id != null && over == h) GlazeIpc.Command("focus --container-id " + id);
        }
        catch (Exception e) { log("mouse: " + e.Message); }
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
                bool off = AnyOff(s), paused = HelperSettings.Flag(s, PausedKey, false), changed = false;
                var lines = File.ReadAllText(path).Split('\n');
                bool now = lines.Select(l => Marked.Match(l.TrimEnd('\r'))).Any(m => m.Success && m.Groups[4].Value == "cursor_jump" && m.Groups[2].Value == "true");
                if (off && now && !paused) { s[PausedKey] = true; HelperSettings.Save(s); }
                bool wanted = now || paused;
                for (int i = 0; i < lines.Length; i++)
                {
                    string cr = lines[i].EndsWith("\r", StringComparison.Ordinal) ? "\r" : "";
                    var m = Marked.Match(lines[i].Substring(0, lines[i].Length - cr.Length));
                    if (!m.Success) continue;
                    bool on = !off && (m.Groups[4].Value == "cursor_jump" ? wanted : HoverFocus.Mode(s) == "glazewm");
                    string value = on ? "true" : "false";
                    if (m.Groups[2].Value == value) continue;
                    lines[i] = m.Groups[1].Value + value + m.Groups[3].Value + cr;
                    changed = true;
                }
                if (changed)
                {
                    File.WriteAllText(path, string.Join("\n", lines), new UTF8Encoding(false));
                    GlazeIpc.Command("wm-reload-config");
                    log("mouse: GlazeWM's own focus settings " + (off ? "off, some workspaces do not tile" : "back"));
                }
                if (!off && paused) { s = HelperSettings.Load(); s.Remove(PausedKey); HelperSettings.Save(s); }
                jumps = wanted;
            }
            catch (Exception e) { log("mouse: " + e.Message); }
        }
    }

    // ---------------------------------------------------------------- mouse follows focus, while GlazeWM's is off
    static volatile int swiped;
    static long target;                                              // the window that got the focus, 0: an empty workspace

    // The focus changed because of a shortcut or a swipe. Not so: a click, the mouse, a program, or a window that closed
    // (the launcher: Windows then focuses a window on any monitor).
    public static bool Asked { get { int t = swiped; return WinKeyMask.ShortcutNow || t != 0 && unchecked(Environment.TickCount - t) < 1000; } }

    public static void Swiped() { swiped = Environment.TickCount | 1; }

    // GlazeWM's focus_changed
    public static void Focused(Dictionary<string, object> e)
    {
        if (!some || all || !jumps || Fullscreen.Now) return;
        if (!Asked) return;
        var c = Json.Obj(Json.Get(e, "focusedContainer"));
        if (c == null) return;
        Interlocked.Exchange(ref target, Json.Get(c, "type") as string == "window" ? Convert.ToInt64(Json.Get(c, "handle") ?? 0L) : 0);
        jump.Change(50, Timeout.Infinite);                           // the workspace is drawn by then
    }

    static void Jump()
    {
        try
        {
            POINT p;
            RECT r;
            if (!GetCursorPos(out p)) return;
            var h = new IntPtr(Interlocked.Read(ref target));
            if (h != IntPtr.Zero)
            {
                if (!tiles(MonitorFromWindow(h, 2)) || DwmGetWindowAttribute(h, 9, out r, 16) != 0 || r.Right <= r.Left) return;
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
        catch (Exception e) { log("mouse: " + e.Message); }
    }
}
