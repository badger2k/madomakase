// Scroller: the Scrolling layout. Two windows side by side (one with Win+F), the others of the workspace to the left and
// right of them, with a piece of the next one showing at the edge of the screen. Scrolls so that the focused window is
// in view. The window managers have nothing like it that works with several monitors, so this places the windows; the
// adapter (ScrollingKomorebi / ScrollingGlaze) says which windows, in which order, and which one has the focus.
//
// Every window stays on its own monitor: window managers go by a window's position, and one that lies on the monitor
// next door would count as that monitor's. Where another monitor follows, a neighbour therefore waits behind the
// windows in view and only its piece at the edge is drawn (a window region); windows further away are not drawn.
// The piece is covered by an invisible window of our own that takes the click and focuses the neighbour, so a click
// never lands on a button in it.
// Placing happens on a thread of its own: a window that does not answer holds up nothing else.
// Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// one workspace in the Scrolling layout
public class ScrollView
{
    public string Key;                                        // which workspace
    public Rectangle Monitor, Area;                           // the whole screen; without the bar
    public int Outer, Inner, Columns = 2;                     // gap to the edge, between windows
    public List<IntPtr> Windows = new List<IntPtr>();
    public int Focus;                                         // index of the focused (or last focused) window
    public bool Shown, Active;                                // on the screen; has the keyboard focus

    // Part: what is drawn (screen coordinates), empty = nothing; null = all of it
    public class Place { public IntPtr Window; public Rectangle Rect; public Rectangle? Part; }

    static int Piece(Rectangle monitor) { return Math.Max(48, monitor.Width / 40); }

    // Where every window goes. first: the first one in view, kept between calls.
    public List<Place> Arrange(ref int first, IEnumerable<Rectangle> otherMonitors)
    {
        var result = new List<Place>();
        int n = Windows.Count, columns = Math.Max(1, Columns), piece = Piece(Monitor);
        if (n == 0) return result;
        int top = Area.Top + Outer, height = Area.Height - 2 * Outer;
        if (n <= columns)
        {
            first = 0;
            int w = (Area.Width - 2 * Outer - (n - 1) * Inner) / n;
            for (int i = 0; i < n; i++) result.Add(new Place { Window = Windows[i], Rect = new Rectangle(Area.Left + Outer + i * (w + Inner), top, w, height) });
            return result;
        }
        int focus = Math.Max(0, Math.Min(n - 1, Focus));
        if (focus < first) first = focus;
        if (focus >= first + columns) first = focus - columns + 1;
        first = Math.Max(0, Math.Min(first, n - columns));
        // the first and the last window have the usual gap to the edge; in between a piece shows on both sides
        int shift = first == 0 ? 0 : first == n - columns ? 2 * piece : piece;
        int width = (Area.Width - 2 * piece - 2 * Outer - (columns - 1) * Inner) / columns;
        var others = otherMonitors.ToList();
        for (int i = 0; i < n; i++)
        {
            var r = new Rectangle(Area.Left + Outer + shift + (i - first) * (width + Inner), top, width, height);
            if (i >= first && i < first + columns) { result.Add(new Place { Window = Windows[i], Rect = r }); continue; }
            bool left = i < first, next = i == first - 1 || i == first + columns;
            var part = next ? Rectangle.Intersect(r, Monitor) : Rectangle.Empty;
            if (part.Width <= 0) part = Rectangle.Empty;
            // onto its own monitor, at the edge where its piece shows
            if (part.IsEmpty || others.Any(m => m.IntersectsWith(r))) r.X = left ? Monitor.Left : Monitor.Right - width;
            result.Add(new Place { Window = Windows[i], Rect = r, Part = part });
        }
        return result;
    }
}

static class Scroller
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref uint val, int size);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    const uint SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    const int DWMWA_FRAME = 9, DWMWA_BORDER_COLOR = 34, SW_SHOWNOACTIVATE = 4;
    const uint COLOR_NONE = 0xFFFFFFFE, COLOR_DEFAULT = 0xFFFFFFFF;

    // set by the adapter
    public static Func<bool> CursorFollows = delegate { return false; };     // mouse follows focus
    public static Action<IntPtr> FocusWindow = delegate { };                 // a neighbour's piece was clicked
    public static Func<uint?[]> BorderColours = delegate { return null; };   // { focused, others } when nobody else draws borders

    public static int Settle = 350;                                          // ms before a window that moved by itself goes back

    static Action<string> log = delegate { };
    static SynchronizationContext ui;
    static readonly AutoResetEvent wake = new AutoResetEvent(false);
    static readonly object gate = new object();
    static List<ScrollView> wanted;                                          // newest request
    static readonly Dictionary<string, int> firsts = new Dictionary<string, int>();
    static volatile Dictionary<IntPtr, ScrollView.Place> placed = new Dictionary<IntPtr, ScrollView.Place>();   // replaced as a whole
    static readonly Dictionary<IntPtr, Rectangle> clipped = new Dictionary<IntPtr, Rectangle>();       // windows with a region of ours
    static readonly Dictionary<IntPtr, uint> colours = new Dictionary<IntPtr, uint>();
    static readonly Dictionary<IntPtr, int> again = new Dictionary<IntPtr, int>();                     // put back after moving by themselves
    static readonly HashSet<IntPtr> seen = new HashSet<IntPtr>();
    static readonly List<Strip> strips = new List<Strip>();
    static Rectangle[] pieces = new Rectangle[0];
    static IntPtr lastFocus;
    static int clicked = Environment.TickCount - 60000;
    static System.Threading.Timer later;

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        ui = SynchronizationContext.Current;
        later = new System.Threading.Timer(delegate { wake.Set(); }, null, Timeout.Infinite, Timeout.Infinite);
        new Thread(Loop) { IsBackground = true, Name = "scroller" }.Start();
        Application.ApplicationExit += delegate { ReleaseAll(); };
        AppDomain.CurrentDomain.ProcessExit += delegate { ReleaseAll(); };
    }

    // every workspace in the Scrolling layout; windows no longer in one are let go
    public static void Show(List<ScrollView> views) { lock (gate) wanted = views; wake.Set(); }

    // A window moved or was shown (window event, UI thread): one of ours that moved by itself goes back, but not while
    // a mouse button is down, and an app that insists gets its way. Returns whether it is out of place.
    public static bool OnWindowEvent(IntPtr h)
    {
        ScrollView.Place p;
        if (!placed.TryGetValue(h, out p) || IsIconic(h) || Frame(h) == p.Rect) return false;
        lock (gate)
        {
            int n; again.TryGetValue(h, out n);
            if (n >= 5) return false;
            again[h] = n + 1;
        }
        later.Change(Settle, Timeout.Infinite);
        return true;
    }

    static void Loop()
    {
        List<ScrollView> views = null;
        while (true)
        {
            wake.WaitOne();
            bool fresh;
            lock (gate) { fresh = wanted != null; if (fresh) { views = wanted; wanted = null; } }
            if (views == null) continue;
            if (!fresh && ((GetAsyncKeyState(1) | GetAsyncKeyState(2)) & 0x8000) != 0) { later.Change(350, Timeout.Infinite); continue; }
            try { Apply(views); } catch (Exception e) { log("scrolling: " + e.Message); }
        }
    }

    static Rectangle Frame(IntPtr h)
    {
        RECT r;
        if (DwmGetWindowAttribute(h, DWMWA_FRAME, out r, 16) != 0 && !GetWindowRect(h, out r)) return Rectangle.Empty;
        return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }

    static void Apply(List<ScrollView> views)
    {
        var screens = Screen.AllScreens.Select(s => s.Bounds).ToList();
        var now = new Dictionary<IntPtr, ScrollView.Place>();
        var showing = new List<KeyValuePair<Rectangle, IntPtr>>();
        ScrollView.Place focused = null;
        uint?[] border = BorderColours();
        foreach (var v in views)
        {
            int first; firsts.TryGetValue(v.Key, out first);
            var places = v.Arrange(ref first, screens.Where(s => s != v.Monitor));
            firsts[v.Key] = first;
            for (int i = 0; i < places.Count; i++)
            {
                var p = places[i];
                now[p.Window] = p;
                if (v.Shown && p.Part.HasValue && !p.Part.Value.IsEmpty) showing.Add(new KeyValuePair<Rectangle, IntPtr>(p.Part.Value, p.Window));
                if (v.Active && i == v.Focus) focused = p;
            }
        }
        foreach (var h in placed.Keys.Where(h => !now.ContainsKey(h)).ToList()) Release(h);
        lock (gate)                                                          // a new place: the count starts again
            foreach (var h in again.Keys.Where(h => !now.ContainsKey(h) || !placed.ContainsKey(h) || placed[h].Rect != now[h].Rect).ToList()) again.Remove(h);
        placed = now;
        // those that go out of view first, so that nothing shows twice
        foreach (var p in now.Values.OrderBy(p => p.Part.HasValue ? 0 : 1))
            Put(p, border == null ? null : p.Part.HasValue ? COLOR_NONE : p == focused ? border[0] : border[1]);
        ui.Post(delegate { ShowStrips(showing); }, null);
        if (focused != null && focused.Window != lastFocus)
        {
            bool follow = lastFocus != IntPtr.Zero && CursorFollows() && unchecked(Environment.TickCount - clicked) > 1000;
            lastFocus = focused.Window;
            POINT c;
            if (follow && GetCursorPos(out c) && !focused.Rect.Contains(c.X, c.Y))
                SetCursorPos(focused.Rect.Left + focused.Rect.Width / 2, focused.Rect.Top + focused.Rect.Height / 2);
        }
    }

    static void Put(ScrollView.Place p, uint? colour)
    {
        IntPtr h = p.Window;
        if (!IsWindow(h) || IsIconic(h) || IsHungAppWindow(h)) return;
        if (seen.Add(h)) SetWindowRgn(h, IntPtr.Zero, true);          // an earlier run of the helper may have left one
        if (IsZoomed(h)) { ShowWindowAsync(h, SW_SHOWNOACTIVATE); Thread.Sleep(30); }
        RECT o;
        Rectangle frame = Frame(h);
        if (!GetWindowRect(h, out o) || frame.IsEmpty) return;
        // the invisible resize border around the frame
        int l = frame.Left - o.Left, t = frame.Top - o.Top, r = o.Right - frame.Right, b = o.Bottom - frame.Bottom;
        if (l < 0 || t < 0 || r < 0 || b < 0 || l > 40 || r > 40 || b > 40) l = t = r = b = 0;
        var outer = Rectangle.FromLTRB(p.Rect.Left - l, p.Rect.Top - t, p.Rect.Right + r, p.Rect.Bottom + b);
        if (p.Part.HasValue) Clip(h, p.Part.Value, outer);
        if (frame != p.Rect) SetWindowPos(h, IntPtr.Zero, outer.X, outer.Y, outer.Width, outer.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        if (!p.Part.HasValue) Unclip(h);
        if (colour.HasValue) Colour(h, colour.Value);
    }

    // draw only this part of the window (screen coordinates)
    static void Clip(IntPtr h, Rectangle part, Rectangle window)
    {
        var local = part.IsEmpty ? Rectangle.Empty : new Rectangle(part.X - window.X, part.Y - window.Y, part.Width, part.Height);
        Rectangle old;
        if (clipped.TryGetValue(h, out old) && old == local) return;
        if (SetWindowRgn(h, CreateRectRgn(local.Left, local.Top, local.Right, local.Bottom), true) != 0) clipped[h] = local;   // the system owns the region now
    }

    static void Unclip(IntPtr h) { if (clipped.Remove(h)) SetWindowRgn(h, IntPtr.Zero, true); }

    static void Colour(IntPtr h, uint c)
    {
        uint old;
        if (colours.TryGetValue(h, out old) && old == c) return;
        DwmSetWindowAttribute(h, DWMWA_BORDER_COLOR, ref c, 4);
        colours[h] = c;
    }

    static void Release(IntPtr h)
    {
        Unclip(h);
        if (colours.Remove(h)) { uint c = COLOR_DEFAULT; DwmSetWindowAttribute(h, DWMWA_BORDER_COLOR, ref c, 4); }
    }

    static void ReleaseAll() { try { foreach (var h in clipped.Keys.Concat(colours.Keys).Distinct().ToList()) Release(h); } catch { } }

    // ---------------------------------------------------------------- the neighbours' pieces
    sealed class Strip : Form
    {
        public IntPtr Window;
        public Strip()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black; Opacity = 0.01; Cursor = Cursors.Hand; Text = "winomarchy scroll";
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80; return c; } }   // no activation, no taskbar button
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }         // WM_MOUSEACTIVATE: MA_NOACTIVATE
            base.WndProc(ref m);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            clicked = Environment.TickCount;
            FocusWindow(Window);
        }
    }

    static void ShowStrips(List<KeyValuePair<Rectangle, IntPtr>> showing)
    {
        while (strips.Count < showing.Count) strips.Add(new Strip());
        for (int i = 0; i < strips.Count; i++)
        {
            if (i >= showing.Count) { if (strips[i].Visible) strips[i].Hide(); continue; }
            var s = strips[i];
            var r = showing[i].Key;
            s.Window = showing[i].Value;
            if (!s.Visible) s.Show();
            // right above the neighbour, below everything that lies on top of it
            IntPtr above = GetWindow(s.Window, 3 /* GW_HWNDPREV */);
            bool there = above == s.Handle;
            SetWindowPos(s.Handle, there ? IntPtr.Zero : above, r.X, r.Y, r.Width, r.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW | (there ? SWP_NOZORDER : 0));
        }
        pieces = showing.Select(x => x.Key).ToArray();
        CursorMoved();
    }

    // Hover focus is off over a piece, else passing over it would scroll (the mouse moved, UI thread)
    public static void CursorMoved()
    {
        if (pieces.Length == 0 && !HoverFocus.Held) return;
        POINT p;
        if (!GetCursorPos(out p)) return;
        bool over = false;
        foreach (var r in pieces) if (r.Contains(p.X, p.Y)) { over = true; break; }
        HoverFocus.Hold(over);
    }
}
