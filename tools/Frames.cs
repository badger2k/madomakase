// Frames: window borders thicker than one pixel (Settings > Windows > Borders). settings.json "border_width", 1 to 10.
//
// Windows draws a window's border itself, always one pixel wide; GlazeWM can only colour it. From 2 on the rest is drawn here,
// around the window, in the gap: four thin windows of our own per window (one large one would cost as much memory as the
// screen), which let the mouse through and lie directly above their window. They follow it by its own events; there is no
// timer. At 1 nothing of this runs.
// The colours and on / off are those of config.yaml, which the theme and Settings write.
// Everything here runs on the UI thread, except Update. Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

static class Frames
{
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref RECT r, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT at, ref SIZE size, IntPtr src, ref POINT from, uint key, ref BLEND blend, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    const uint DESTROY = 0x8001, HIDE = 0x8003, LOCATION = 0x800B, CLOAKED = 0x8017, UNCLOAKED = 0x8018, FOREGROUND = 3;
    const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
    const int WS_EX_TOPMOST = 8;

    static Action<string> log = delegate { };
    static SynchronizationContext ui;
    static readonly WinEventProc proc = OnEvent;                 // keep the delegate alive
    static readonly Dictionary<IntPtr, Frame> frames = new Dictionary<IntPtr, Frame>();
    static readonly Dictionary<uint, List<IntPtr>> hooks = new Dictionary<uint, List<IntPtr>>();       // by thread of the windows
    static IntPtr front;
    static List<IntPtr> pieces = new List<IntPtr>();             // the neighbours at the edges in Scrolling: pictures, not windows
    static FileWatch config;
    static volatile bool on;
    static int width = 1, radius, outside;                       // the corners of the window, and of the border's outer edge
    static Color focused, others;

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        ui = SynchronizationContext.Current;
        LoadSettings();
    }

    // settings.json or config.yaml changed (UI thread); the caller of the first has the windows looked at again
    public static void LoadSettings()
    {
        if (ui == null) return;
        var s = HelperSettings.Load();
        width = Borders.Width(s);
        bool drawn = false;
        if (width > 1)
        {
            radius = Corners.Inner(s); outside = Corners.Radius(s);
            if (config == null) config = new FileWatch(HelperSettings.GlazeConfig, ui, LoadSettings);
            drawn = ReadConfig();
        }
        else if (config != null) { config.Dispose(); config = null; }
        if (drawn == on) { if (on) foreach (var f in frames.Values.ToList()) f.Place(); return; }
        on = drawn;
        if (on) ThreadPool.QueueUserWorkItem(delegate { try { Update(GlazeIpc.Monitors()); } catch (Exception e) { log(ErrorLog.Add("borders", e)); } });
        else Show(new Dictionary<IntPtr, bool>());
        log("borders: " + (on ? width + " px" : "Windows' own"));
    }

    // whether there are borders, and their colours
    static bool ReadConfig()
    {
        try
        {
            string text = File.ReadAllText(HelperSettings.GlazeConfig);
            focused = Colour(text, "border_focused", focused); others = Colour(text, "border_other", others);
            return !focused.IsEmpty && !Regex.IsMatch(text, @"(?m)^\s*enabled:\s*false\s*#\s*madomakase:border\s*$");
        }
        catch { return on; }                                     // being written: the next change of the file comes
    }

    static Color Colour(string text, string name, Color before)
    {
        var m = Regex.Match(text, @"(?m)^\s*color:\s*[""']#([0-9a-fA-F]{6})[""']\s*#\s*madomakase:" + name + @"\s*$");
        return m.Success ? Color.FromArgb(255, Color.FromArgb(Convert.ToInt32(m.Groups[1].Value, 16))) : before;
    }

    // after every change in GlazeWM, with what it answered to "query monitors" (any thread)
    public static void Update(List<object> monitors)
    {
        if (!on || monitors.Count == 0) return;
        var now = new Dictionary<IntPtr, bool>();                // window: has the focus
        foreach (var w in monitors.SelectMany(m => GlazeIpc.Windows(MonitorLayout.Shown(m))))
        {
            string state = Json.Get(Json.Get(w, "state"), "type") as string;
            if (state != "tiling" && state != "floating") continue;
            var h = new IntPtr(Convert.ToInt64(Json.Get(w, "handle") ?? 0L));
            if (h != IntPtr.Zero) now[h] = Json.Bool(Json.Get(w, "hasFocus"), false);
        }
        ui.Post(delegate { if (on) Show(now); }, null);
    }

    // the neighbours' pieces in the Scrolling layout (Scroller.cs), after each change (UI thread)
    public static void Pieces(List<IntPtr> strips)
    {
        pieces = strips;
        if (!on) return;
        foreach (var h in frames.Where(f => f.Value.Piece && !strips.Contains(f.Key)).Select(f => f.Key).ToList()) { frames[h].Dispose(); frames.Remove(h); }
        foreach (var h in strips) Get(h, true).Place();
    }

    // the order of the windows was changed (any thread)
    public static void Again() { if (on) ui.Post(delegate { if (on) foreach (var f in frames.Values.ToList()) f.Place(); }, null); }

    static Frame Get(IntPtr h, bool piece)
    {
        Frame f;
        if (!frames.TryGetValue(h, out f)) frames[h] = f = new Frame(h, piece);
        return f;
    }

    static void Show(Dictionary<IntPtr, bool> now)
    {
        foreach (var h in frames.Where(f => !(on && f.Value.Piece) && !now.ContainsKey(f.Key)).Select(f => f.Key).ToList()) { frames[h].Dispose(); frames.Remove(h); }
        foreach (var w in now) { var f = Get(w.Key, false); f.Focused = w.Value; f.Place(); }
        if (on) foreach (var h in pieces) Get(h, true).Place();

        // only the events of the threads these windows belong to
        uint pid;
        var threads = new Dictionary<uint, uint>();
        foreach (var h in now.Keys) { uint t = GetWindowThreadProcessId(h, out pid); if (t != 0) threads[t] = pid; }
        foreach (var t in hooks.Keys.Where(t => !threads.ContainsKey(t)).ToList()) { foreach (var h in hooks[t]) UnhookWinEvent(h); hooks.Remove(t); }
        foreach (var t in threads.Where(t => !hooks.ContainsKey(t.Key)))
            hooks[t.Key] = new List<IntPtr> { SetWinEventHook(DESTROY, HIDE, IntPtr.Zero, proc, t.Value, t.Key, 0), SetWinEventHook(LOCATION, LOCATION, IntPtr.Zero, proc, t.Value, t.Key, 0), SetWinEventHook(CLOAKED, UNCLOAKED, IntPtr.Zero, proc, t.Value, t.Key, 0) };
        if (on && front == IntPtr.Zero) front = SetWinEventHook(FOREGROUND, FOREGROUND, IntPtr.Zero, proc, 0, 0, 0);
        if (!on && front != IntPtr.Zero) { UnhookWinEvent(front); front = IntPtr.Zero; }
    }

    static void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        Frame f;
        if (idObject != 0 || idChild != 0 || !on || !frames.TryGetValue(hwnd, out f)) return;
        if (ev == DESTROY) { f.Dispose(); frames.Remove(hwnd); return; }
        if (ev == FOREGROUND) foreach (var x in frames.Values) x.Focused = x == f;               // sooner than GlazeWM says it
        if (ev == FOREGROUND) foreach (var x in frames.Values.ToList()) x.Place(); else f.Place();
    }

    // ---------------------------------------------------------------- one window's border
    sealed class Frame : IDisposable
    {
        public readonly bool Piece;
        public bool Focused;
        readonly IntPtr target;
        readonly Side[] sides = new Side[4];
        string drawn, shape;                                     // what is on the screen, and that without its place

        public Frame(IntPtr h, bool piece) { target = h; Piece = piece; }

        public void Dispose() { for (int i = 0; i < 4; i++) if (sides[i] != null) { sides[i].DestroyHandle(); sides[i] = null; } drawn = null; }

        void Hide() { if (drawn == null) return; drawn = null; foreach (var s in sides) if (s != null) ShowWindow(s.Handle, 0); }

        public void Place()
        {
            RECT r = new RECT();
            int cloaked = 0, own;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!IsWindowVisible(target) || IsIconic(target) || IsZoomed(target) || DwmGetWindowAttribute(target, 14, out cloaked, 4) == 0 && cloaked != 0) { Hide(); return; }
            if ((Piece || DwmGetWindowAttribute(target, 9, out r, 16) != 0) && !GetWindowRect(target, out r)) { Hide(); return; }
            IntPtr monitor = MonitorFromRect(ref r, 0);                      // none: Scrolling keeps it outside
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref mi)) { Hide(); return; }
            var m = Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);
            var box = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            if (box.Contains(m)) { Hide(); return; }                         // the whole screen
            double scale = Math.Max(96u, GetDpiForWindow(target)) / 96.0;
            // Windows' own line is a part of it
            if (Piece || DwmGetWindowAttribute(target, 37, out own, 4) != 0 || own < 1 || own > 8) own = Piece ? 0 : 1;
            int n = Math.Max(1, (int)Math.Round(width * scale) - own), round = Piece ? 0 : (int)Math.Round(radius * scale), outer = Piece ? 0 : (int)Math.Round(outside * scale);
            Color c = Focused ? focused : others;
            string want = box + " " + m + " " + n + " " + round + " " + outer + " " + c.ToArgb();
            if (want != drawn) { Draw(box, m, n, round, outer, c); drawn = want; }
            Raise();
        }

        static bool Topmost(IntPtr h) { return (GetWindowLong(h, -20) & WS_EX_TOPMOST) != 0; }

        // above its window, below everything that lies on top of that
        void Raise()
        {
            var ours = sides.Where(s => s != null).Select(s => s.Handle).ToList();
            IntPtr above = GetWindow(target, 3);
            int n = 0;
            for (var h = above; n < 4 && ours.Contains(h); h = GetWindow(h, 3)) n++;
            // its window was always on top until now: down with it, or they would cover what is on top now
            if (!Topmost(target)) foreach (var h in ours.Where(Topmost)) { SetWindowPos(h, new IntPtr(-2), 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER); n = 0; above = GetWindow(target, 3); }
            if (n == 4) return;
            while (above != IntPtr.Zero && ours.Contains(above)) above = GetWindow(above, 3);
            // right after a window that is always on top it would be so, too
            if (above != IntPtr.Zero && Topmost(above) && !Topmost(target)) above = IntPtr.Zero;
            // it is the topmost of all: "above everything" would only be so among the ordinary ones
            if (above == IntPtr.Zero && Topmost(target)) above = new IntPtr(-1);
            foreach (var h in ours) SetWindowPos(h, above, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        }

        // round, outer: the radius of the window's corners and of the border's; top and bottom hold them, left and right what is between
        void Draw(Rectangle box, Rectangle monitor, int n, int round, int outer, Color c)
        {
            var all = Rectangle.Inflate(box, n, n);
            int end = Math.Min(Math.Max(n + round, outer), all.Height / 2);
            outer = Math.Min(outer, Math.Min(all.Width, all.Height) / 2);
            var parts = new[]
            {
                new Rectangle(all.X, all.Y, all.Width, end), new Rectangle(all.X, all.Bottom - end, all.Width, end),
                new Rectangle(all.X, all.Y + end, n, all.Height - 2 * end), new Rectangle(all.Right - n, all.Y + end, n, all.Height - 2 * end)
            };
            // what is seen of each: never on the monitor next to it
            var seen = parts.Select(p => Rectangle.Intersect(p, monitor)).Select(p => p.Width < 1 || p.Height < 1 ? Rectangle.Empty : p).ToArray();
            string now = n + " " + round + " " + outer + " " + c.ToArgb() + string.Concat(seen.Select(p => p.IsEmpty ? " -" : " " + new Rectangle(p.X - all.X, p.Y - all.Y, p.Width, p.Height)));
            if (drawn != null && now == shape)                                   // only moved
            {
                for (int i = 0; i < 4; i++) if (!seen[i].IsEmpty) SetWindowPos(sides[i].Handle, IntPtr.Zero, seen[i].X, seen[i].Y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                return;
            }
            shape = now;
            using (var ring = new GraphicsPath { FillMode = FillMode.Alternate })
            {
                Around(ring, all, outer);
                // a little under Windows' own rounded line, or the wallpaper would shine through between them
                Around(ring, round == 0 ? box : Rectangle.Inflate(box, -1, -1), Math.Max(0, round - 1));
                for (int i = 0; i < 4; i++)
                {
                    if (sides[i] == null) sides[i] = new Side();
                    if (seen[i].IsEmpty) ShowWindow(sides[i].Handle, 0); else sides[i].Paint(seen[i], ring, c, round + outer > 0);
                }
            }
        }

        static void Around(GraphicsPath path, Rectangle r, int round)
        {
            if (round == 0) { path.AddRectangle(r); return; }
            int d = 2 * round;
            path.StartFigure();
            path.AddArc(r.X, r.Y, d, d, 180, 90); path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
        }
    }

    sealed class Side : NativeWindow
    {
        public Side()
        {
            // popup; layered, clicks go through, no activation, no taskbar button (GlazeWM leaves such windows alone)
            CreateHandle(new CreateParams { Caption = "madomakase border", Style = unchecked((int)0x80000000), ExStyle = 0x80000 | 0x20 | 0x08000000 | 0x80 });
        }

        public void Paint(Rectangle r, GraphicsPath ring, Color c, bool smooth)
        {
            using (var b = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(b))
                using (var brush = new SolidBrush(c))
                {
                    if (smooth) { g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half; }
                    g.TranslateTransform(-r.X, -r.Y);
                    g.FillPath(brush, ring);
                }
                IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), bits = b.GetHbitmap(Color.FromArgb(0)), old = SelectObject(dc, bits);
                POINT at = new POINT { X = r.X, Y = r.Y }, from = new POINT();
                var size = new SIZE { W = r.Width, H = r.Height };
                var blend = new BLEND { Alpha = 255, Format = 1 };
                UpdateLayeredWindow(Handle, screen, ref at, ref size, dc, ref from, 0, ref blend, 2);
                SelectObject(dc, old); DeleteObject(bits); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen);
            }
            ShowWindow(Handle, 8);                                   // SW_SHOWNA
        }
    }
}
