// Scroller: the Scrolling layout. Two windows side by side (one with Win+F), the others of the workspace to the left and
// right of them, with a piece of the next one showing at the edge of the screen. Scrolls so that the focused window is
// in view. GlazeWM has nothing like it, so this places the windows; ScrollingGlaze
// says which windows, in which order, and which one has the focus.
//
// The windows out of view wait whole, at their usual size, just outside their own monitor, on a side where there is no
// other one (above, if possible): window managers go by a window's position, and one that lies on the monitor next door
// would count as that monitor's. The piece at the edge is a narrow window of our own with a live picture (DWM
// thumbnail, like Alt+Tab's) of the side of the neighbour that comes next. A click on it focuses the neighbour, so it
// never lands on a button in it. Nothing is cut off or resized, so the apps draw as ever.
// Placing happens on a thread of its own: a window that does not answer holds up nothing else.
// Part of MadomakaseHelper. C# 5, ASCII only.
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
    public bool Pieces = true;                                // the neighbours show at the edges; else a window has all the room

    // Rect: the window's place. Out of view it is outside the monitor; Piece: where its picture shows (empty: nowhere),
    // FromRight: the picture is its right side; Home: a place on the monitor, for when this ends
    public class Place { public IntPtr Window; public Rectangle Rect, Piece, Home; public bool Out, FromRight; }

    // some programs refuse to get narrower (Steam: 1010 px); 0: not known to
    public Func<IntPtr, int> MinWidth = delegate { return 0; };

    public Func<IntPtr, double> Weight = delegate { return 1; };     // its part of the width; 1: like the others

    // the widths of windows side by side: equal if nobody changed them, but none below its minimum; the others make room
    int[] Fit(List<IntPtr> windows, int total)
    {
        var min = windows.Select(w => MinWidth(w)).ToArray();
        var result = new int[min.Length];
        var set = new bool[min.Length];
        int left = total, open = min.Length;
        var part = windows.Select(w => Weight(w)).ToArray();
        Func<int, int> share = i => (int)(left * part[i] / part.Where((p, j) => !set[j]).Sum());
        for (bool again = true; again && open > 0; )
        {
            again = false;
            for (int i = 0; i < min.Length; i++)
                if (!set[i] && min[i] > 0 && min[i] > share(i)) { set[i] = true; result[i] = min[i]; left -= min[i]; open--; again = true; break; }
        }
        for (int i = 0; i < min.Length; i++) if (!set[i]) result[i] = Math.Max(200, share(i));
        return result;
    }

    // never beyond the monitor: if the windows do not fit, they overlap
    int Inside(int x, int width) { return Math.Max(Area.Left + Outer, Math.Min(x, Area.Right - Outer - width)); }

    static int PieceWidth(Rectangle monitor) { return Math.Max(48, monitor.Width / 40); }

    // Just outside the monitor, off every other one, and nearest to this one.
    Rectangle Park(Rectangle r, List<Rectangle> others)
    {
        const int Off = 8;
        foreach (var p in new[] {
            new Rectangle(r.X, Monitor.Top - r.Height - Off, r.Width, r.Height), new Rectangle(r.X, Monitor.Bottom + Off, r.Width, r.Height),
            new Rectangle(Monitor.Left - r.Width - Off, r.Y, r.Width, r.Height), new Rectangle(Monitor.Right + Off, r.Y, r.Width, r.Height) })
            if (others.All(m => !m.IntersectsWith(p) && Distance(m, p) > Distance(Monitor, p))) return p;
        return r;                                             // monitors all around: behind the windows in view
    }

    static long Distance(Rectangle a, Rectangle b)
    {
        long dx = Math.Max(0, Math.Max(a.Left - b.Right, b.Left - a.Right)), dy = Math.Max(0, Math.Max(a.Top - b.Bottom, b.Top - a.Bottom));
        return dx * dx + dy * dy;
    }

    // Where every window goes. first: the first one in view, kept between calls.
    public List<Place> Arrange(ref int first, IEnumerable<Rectangle> otherMonitors)
    {
        var result = new List<Place>();
        int n = Windows.Count, columns = Math.Max(1, Columns), piece = Pieces ? PieceWidth(Monitor) : 0;
        if (n == 0) return result;
        int top = Area.Top + Outer, height = Area.Height - 2 * Outer;
        if (n <= columns)
        {
            first = 0;
            var all = Fit(Windows, Area.Width - 2 * Outer - (n - 1) * Inner);
            for (int i = 0, at = Area.Left + Outer; i < n; at += all[i++] + Inner) result.Add(new Place { Window = Windows[i], Rect = new Rectangle(Inside(at, all[i]), top, all[i], height) });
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
        var widths = Fit(Windows.GetRange(first, columns), columns * width);
        int start = Area.Left + Outer + shift, after = start + widths.Sum() + columns * Inner, x = start;
        for (int i = 0; i < n; i++)
        {
            bool view = i >= first && i < first + columns;
            int w = view ? widths[i - first] : Math.Min(Area.Width - 2 * Outer, Math.Max(columns > 1 ? (int)(width * Weight(Windows[i])) : width, MinWidth(Windows[i])));
            var r = new Rectangle(view ? Inside(x, w) : i < first ? start - Inner - w : after, top, w, height);
            if (view) x += w + Inner;
            if (i >= first && i < first + columns) { result.Add(new Place { Window = Windows[i], Rect = r }); continue; }
            bool left = i < first, next = i == first - 1 || i == first + columns;
            var part = next && Pieces ? Rectangle.Intersect(r, Monitor) : Rectangle.Empty;
            if (part.Width <= 0) part = Rectangle.Empty;
            r.X = left ? Area.Left + Outer : Area.Right - Outer - w;
            result.Add(new Place { Window = Windows[i], Rect = Park(r, others), Home = r, Piece = part, Out = true, FromRight = left });
        }
        return result;
    }
}

// The smallest a program lets its window get, without the invisible border (it says so when asked; Steam: 1010 x 600).
// Asked again every few seconds. Any thread.
static class MinSize
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MINMAXINFO { public int A, B, C, D, E, F, MinX, MinY, MaxX, MaxY; }
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, ref MINMAXINFO l, uint flags, uint ms, out IntPtr result);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    sealed class Known { public Size Size; public int At, Unanswered; public bool Answered; }
    static readonly Dictionary<IntPtr, Known> known = new Dictionary<IntPtr, Known>();

    // For the mouse (WinDrag), which must not wait for a busy program: what it said the last time, and it is asked again
    // in the background. Only a window that never answered is waited for.
    public static Size Quick(IntPtr h, out bool again)
    {
        Known k;
        lock (known)
            if (known.TryGetValue(h, out k) && k.Answered)
            {
                again = false;
                if (unchecked(Environment.TickCount - k.At) >= 3000) System.Threading.ThreadPool.QueueUserWorkItem(delegate { bool a; Of(h, out a); });
                return k.Size;
            }
        return Of(h, out again);
    }

    // again: it was too busy to answer, worth another try soon
    public static Size Of(IntPtr h, out bool again)
    {
        again = false;
        Known k;
        lock (known)
        {
            if (known.Count > 300) known.Clear();
            if (!known.TryGetValue(h, out k)) known[h] = k = new Known { At = Environment.TickCount - 60000 };
            if (unchecked(Environment.TickCount - k.At) < 3000) return k.Size;
        }
        RECT o, f;
        IntPtr done;
        var m = new MINMAXINFO();
        bool ok = GetWindowRect(h, out o) && DwmGetWindowAttribute(h, 9, out f, 16) == 0
               && SendMessageTimeout(h, 0x24 /* WM_GETMINMAXINFO */, IntPtr.Zero, ref m, 2 /* not if it hangs */, 60, out done) != IntPtr.Zero && m.MinX > 0 && m.MinX < 10000 && m.MinY >= 0 && m.MinY < 10000;
        lock (known)
        {
            if (ok)
            {
                DwmGetWindowAttribute(h, 9, out f, 16);
                k.Size = new Size(Math.Max(0, m.MinX - (o.Right - o.Left - (f.Right - f.Left))), Math.Max(0, m.MinY - (o.Bottom - o.Top - (f.Bottom - f.Top))));
                k.Unanswered = 0;
                k.Answered = true;
            }
            else if (++k.Unanswered < 7) { again = true; return k.Size; }
            k.At = Environment.TickCount;
            return k.Size;
        }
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
    [StructLayout(LayoutKind.Sequential)] struct THUMBNAIL { public uint flags; public RECT dest, source; public byte opacity; public bool visible, clientOnly; }
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr source, out IntPtr id);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr id);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr id, ref THUMBNAIL p);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int Left, Right, Top, Bottom; }
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);
    [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr rgn, uint flags);
    static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
    const uint SWP_NOSIZE = 1, SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_ASYNC = 0x4000;
    const int DWMWA_FRAME = 9, DWMWA_BORDER_COLOR = 34, SW_SHOWNOACTIVATE = 4;
    const uint COLOR_DEFAULT = 0xFFFFFFFF;

    // set by the adapter
    public static bool Has(IntPtr window) { return placed.ContainsKey(window); }              // it places this window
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
    static readonly Dictionary<IntPtr, uint> colours = new Dictionary<IntPtr, uint>();
    static readonly Dictionary<IntPtr, int> again = new Dictionary<IntPtr, int>();                     // put back after moving by themselves
    static readonly Dictionary<IntPtr, int> againAt = new Dictionary<IntPtr, int>();                   // when last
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
        later = new System.Threading.Timer(delegate { due = true; wake.Set(); }, null, Timeout.Infinite, Timeout.Infinite);
        new Thread(Loop) { IsBackground = true, Name = "scroller" }.Start();
        Application.ApplicationExit += delegate { HoverFocus.Hold(false); ReleaseAll(); };
        AppDomain.CurrentDomain.ProcessExit += delegate { ReleaseAll(); };
    }

    // every workspace in the Scrolling layout; windows no longer in one are let go
    public static void Show(List<ScrollView> views) { lock (gate) wanted = views; wake.Set(); }

    // A window moved or was shown (window event, UI thread): one of ours that moved by itself goes back, but not while
    // a mouse button is down, and an app that insists gets its way. Returns whether it is out of place.
    public static bool OnWindowEvent(IntPtr h)
    {
        ScrollView.Place p;
        if (!placed.TryGetValue(h, out p) || IsIconic(h) || Frame(h) == p.Rect || Fills(h)) return false;
        lock (gate)
        {
            // only five times in a row: GlazeWM moving it now and then (a reload, a redraw) is not insisting
            int n, at; again.TryGetValue(h, out n);
            if (!againAt.TryGetValue(h, out at) || unchecked(Environment.TickCount - at) > 1000) n = 0;
            if (n >= 5) return false;
            again[h] = n + 1; againAt[h] = Environment.TickCount;
        }
        later.Change(Settle, Timeout.Infinite);
        return true;
    }

    // Windows can lose the border colour when a window becomes see-through or solid (Fader.cs): set it once more (any thread)
    static readonly HashSet<IntPtr> restyled = new HashSet<IntPtr>();
    static volatile bool due;                                                // "later" has run out

    public static void Restyled(IEnumerable<IntPtr> windows) { lock (gate) restyled.UnionWith(windows); wake.Set(); }

    // the last size asked for each waiting window with what came of it: one that refuses is not asked over and over

    static int Narrowest(IntPtr h)
    {
        bool again;
        int width = MinSize.Of(h, out again).Width;
        if (again) later.Change(400, Timeout.Infinite);
        return width;
    }

    // ---------------------------------------------------------------- sized with the mouse (WinDrag)
    // Each window keeps its part of the width until it closes or leaves the layout. Two in view: together always 2.
    static readonly Dictionary<IntPtr, double> weights = new Dictionary<IntPtr, double>();
    static volatile bool sized;

    static double Weight(IntPtr h) { double w; lock (weights) return weights.TryGetValue(h, out w) ? w : 1; }

    public sealed class Pair
    {
        public IntPtr Left, Right; public int LeftWidth, Total, Min, Max;
        int last = -1;
        public void Set(int moved)                                           // the line between the two
        {
            int w = Math.Max(Min, Math.Min(Max, LeftWidth + moved));
            if (w == last || last < 0 && w == LeftWidth) return;
            last = w;
            lock (weights) { weights[Left] = 2.0 * w / Total; weights[Right] = 2 - weights[Left]; }
            sized = due = true;
            wake.Set();
        }
    }

    static int Least(IntPtr h) { bool again; return MinSize.Quick(h, out again).Width; }

    // this window and the one beside it; null: it is alone in view
    public static Pair Shared(IntPtr h)
    {
        var now = placed;
        var v = current == null ? null : current.FirstOrDefault(x => x.Windows.Contains(h));
        if (v == null || v.Columns < 2) return null;
        var two = v.Windows.Where(w => now.ContainsKey(w) && !now[w].Out).OrderBy(w => now[w].Rect.Left).ToList();
        if (two.Count != 2 || !two.Contains(h)) return null;
        int l = now[two[0]].Rect.Width, r = now[two[1]].Rect.Width;
        return new Pair { Left = two[0], Right = two[1], LeftWidth = l, Total = l + r, Min = Math.Min(l, Math.Max(200, Least(two[0]))), Max = Math.Max(l, l + r - Math.Max(200, Least(two[1]))) };
    }

    static volatile List<ScrollView> current;

    static readonly Dictionary<IntPtr, int> refused = new Dictionary<IntPtr, int>();                  // how often in a row
    static readonly Dictionary<IntPtr, KeyValuePair<Size, Size>> answered = new Dictionary<IntPtr, KeyValuePair<Size, Size>>();

    static void Loop()
    {
        List<ScrollView> views = null;
        while (true)
        {
            wake.WaitOne();
            bool fresh;
            List<IntPtr> lost = null;
            lock (gate)
            {
                fresh = wanted != null; if (fresh) { views = wanted; wanted = null; }
                if (restyled.Count > 0) { lost = restyled.ToList(); restyled.Clear(); }
            }
            if (lost != null)
            {
                foreach (var h in lost)
                {
                    uint c, none = COLOR_DEFAULT;
                    if (!colours.TryGetValue(h, out c)) continue;
                    DwmSetWindowAttribute(h, DWMWA_BORDER_COLOR, ref none, 4);       // the same colour again may count as no change
                    DwmSetWindowAttribute(h, DWMWA_BORDER_COLOR, ref c, 4);
                }
                if (!fresh && !due) continue;
            }
            due = false;
            if (views == null) continue;
            bool sizing = sized;
            sized = false;
            if (!fresh && !sizing && ((GetAsyncKeyState(1) | GetAsyncKeyState(2)) & 0x8000) != 0 || !fresh && !sizing && WinDrag.Now) { later.Change(350, Timeout.Infinite); continue; }
            working = true;
            current = views;
            // The mouse is at it: no waiting for a busy program then, and one more look once it is over
            bool quick = sizing || WinDrag.Held;
            try { Apply(views, quick); } catch (Exception e) { log(ErrorLog.Add("scrolling", e)); }
            if (quick) later.Change(350, Timeout.Infinite);
            working = false;
        }
    }

    static volatile bool working;
    public static bool Busy { get { return working || wanted != null; } }

    static Rectangle Frame(IntPtr h)
    {
        RECT r;
        if (DwmGetWindowAttribute(h, DWMWA_FRAME, out r, 16) != 0 && !GetWindowRect(h, out r)) return Rectangle.Empty;
        return Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    }

    // Fullscreen (Win+Alt+F, a video): it is not put back. The list of windows still has it then, as nothing is looked at
    // while something is fullscreen in front (ScrollingGlaze.Update); and GlazeWM would take it for tiled again.
    static bool Fills(IntPtr h)
    {
        if (IsZoomed(h)) return false;
        Rectangle f = Frame(h);
        return !f.IsEmpty && f.Contains(Screen.FromHandle(h).Bounds);
    }

    static void Apply(List<ScrollView> views, bool quick)
    {
        var screens = Screen.AllScreens.Select(s => s.Bounds).ToList();
        var now = new Dictionary<IntPtr, ScrollView.Place>();
        var showing = new List<Picture>();
        ScrollView.Place focused = null;
        uint?[] border = BorderColours();
        foreach (var v in views)
        {
            int first; firsts.TryGetValue(v.Key, out first);
            v.MinWidth = quick ? (Func<IntPtr, int>)Least : Narrowest;
            v.Weight = Weight;
            var places = v.Arrange(ref first, screens.Where(s => s != v.Monitor));
            firsts[v.Key] = first;
            for (int i = 0; i < places.Count; i++)
            {
                var p = places[i];
                now[p.Window] = p;
                if (v.Shown && !p.Piece.IsEmpty) showing.Add(new Picture { Place = p, Behind = places.First(x => !x.Out).Window });
                if (v.Active && i == v.Focus) focused = p;
            }
        }
        foreach (var h in placed.Keys.Where(h => !now.ContainsKey(h)).ToList()) Release(h);
        lock (gate)                                                          // a new place: the count starts again
            foreach (var h in again.Keys.Where(h => !now.ContainsKey(h) || !placed.ContainsKey(h) || placed[h].Rect != now[h].Rect).ToList()) { again.Remove(h); againAt.Remove(h); }
        bool moved = now.Values.Any(p => !placed.ContainsKey(p.Window) || placed[p.Window].Rect != p.Rect);
        var were = placed;
        placed = now;
        bool paint = false;
        var those = now.Values.Where(p => !quick || !p.Out || !were.ContainsKey(p.Window) || were[p.Window].Rect != p.Rect).ToList();
        foreach (var p in those.Where(p => p.Out)) paint |= Resize(p);
        if (paint) Thread.Sleep(40);                                          // and for those that draw on their own (browsers)
        // those that go out of view first, so that nothing shows twice
        foreach (var p in those.OrderBy(p => p.Out ? 0 : 1)) Put(p, border == null ? null : p == focused ? border[0] : border[1], quick);
        ui.Post(delegate { ShowStrips(showing, moved); }, null);
        if (focused != null && focused.Window != lastFocus)
        {
            bool follow = lastFocus != IntPtr.Zero && !WinDrag.Lately && CursorFollows() && unchecked(Environment.TickCount - clicked) > 1000;
            lastFocus = focused.Window;
            POINT c;
            if (follow && GetCursorPos(out c) && !focused.Rect.Contains(c.X, c.Y))
                SetCursorPos(focused.Rect.Left + focused.Rect.Width / 2, focused.Rect.Top + focused.Rect.Height / 2);
        }
    }

    // A window only paints itself while it is on a monitor: one that waits outside and gets another size (GlazeWM gives
    // every window a new one when one opens or closes) would stay black there, and so would its piece. It gets the size
    // on the monitor, behind the others. Returns whether it has to paint now.
    static bool Resize(ScrollView.Place p)
    {
        IntPtr h = p.Window;
        RECT o;
        if (WinDrag.Has(h)) return false;
        if (!IsWindow(h) || IsIconic(h) || IsZoomed(h) || IsHungAppWindow(h)) return false;
        Rectangle frame = Frame(h);
        if (frame.IsEmpty || frame.Size == p.Rect.Size || !GetWindowRect(h, out o)) return false;
        KeyValuePair<Size, Size> a;
        int n; refused.TryGetValue(h, out n);
        bool same = answered.TryGetValue(h, out a) && a.Key == p.Rect.Size && a.Value == frame.Size;
        if (same && n >= 4) return false;
        SetWindowPos(h, HWND_BOTTOM, p.Home.X - (frame.Left - o.Left), p.Home.Y - (frame.Top - o.Top),
                     p.Rect.Width + (o.Right - o.Left - frame.Width), p.Rect.Height + (o.Bottom - o.Top - frame.Height), SWP_NOACTIVATE);
        // invalidate, erase, children too, frame, and now: it returns once the program has painted (a slow one: at most 250 ms)
        using (var painted = new ManualResetEvent(false))
        {
            var done = painted;
            ThreadPool.QueueUserWorkItem(delegate { try { RedrawWindow(h, IntPtr.Zero, IntPtr.Zero, 1 | 4 | 0x80 | 0x400 | 0x100); done.Set(); } catch { } });
            painted.WaitOne(250);
        }
        var got = Frame(h).Size;                                                 // only now: the program may take a moment for it
        // once is no refusal: GlazeWM may have given it another size in that very moment
        if (got == p.Rect.Size) { answered.Remove(h); refused.Remove(h); }
        else { answered[h] = new KeyValuePair<Size, Size>(p.Rect.Size, got); refused[h] = same ? n + 1 : 1; }
        return true;
    }

    static readonly Dictionary<IntPtr, int> zoomedAt = new Dictionary<IntPtr, int>();

    static void Put(ScrollView.Place p, uint? colour, bool quick)
    {
        IntPtr h = p.Window;
        if (WinDrag.Has(h)) { later.Change(350, Timeout.Infinite); return; }      // the mouse has it; its place once it is let go
        if (!IsWindow(h) || IsIconic(h) || IsHungAppWindow(h) || Fills(h) && !p.Rect.Contains(Frame(h))) return;
        if (seen.Add(h)) SetWindowRgn(h, IntPtr.Zero, true);          // an earlier run of the helper may have left one
        // Maximised just now (Win+F, its title bar): GlazeWM lets go of it in a moment. If it still tiles it after that, it
        // has to be an ordinary window.
        if (IsZoomed(h))
        {
            int since, now = Environment.TickCount;
            if (!zoomedAt.TryGetValue(h, out since)) zoomedAt[h] = since = now;
            if (unchecked(now - since) < 400) { later.Change(450, Timeout.Infinite); return; }
            ShowWindowAsync(h, SW_SHOWNOACTIVATE); Thread.Sleep(30);
        }
        zoomedAt.Remove(h);
        RECT o;
        Rectangle frame = Frame(h);
        if (!GetWindowRect(h, out o) || frame.IsEmpty) return;
        // the invisible resize border around the frame
        int l = frame.Left - o.Left, t = frame.Top - o.Top, r = o.Right - frame.Right, b = o.Bottom - frame.Bottom;
        if (l < 0 || t < 0 || r < 0 || b < 0 || l > 40 || r > 40 || b > 40) l = t = r = b = 0;
        var outer = Rectangle.FromLTRB(p.Rect.Left - l, p.Rect.Top - t, p.Rect.Right + r, p.Rect.Bottom + b);
        if (p.Out)
        {
            // Never another size outside the monitors (see Resize), and GlazeWM may give it one at any moment: only moved,
            // then looked at, and back if it was changed meanwhile.
            for (int i = 0; i < 5 && Frame(h) != p.Rect; i++)
            {
                if (Resize(p)) Thread.Sleep(20);
                SetWindowPos(h, IntPtr.Zero, outer.X, outer.Y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            }
        }
        else if (frame != p.Rect) SetWindowPos(h, IntPtr.Zero, outer.X, outer.Y, outer.Width, outer.Height, SWP_NOZORDER | SWP_NOACTIVATE | (quick ? SWP_ASYNC : 0));
        if (colour.HasValue) Colour(h, colour.Value);
    }

    static void Colour(IntPtr h, uint c)
    {
        uint old;
        if (colours.TryGetValue(h, out old) && old == c) return;
        DwmSetWindowAttribute(h, DWMWA_BORDER_COLOR, ref c, 4);
        colours[h] = c;
    }

    // no longer ours: never leave it outside the monitors
    static void Release(IntPtr h)
    {
        zoomedAt.Remove(h);
        answered.Remove(h); refused.Remove(h);
        if (!WinDrag.Has(h)) lock (weights) weights.Remove(h);
        if (colours.Remove(h)) { uint c = COLOR_DEFAULT; DwmSetWindowAttribute(h, DWMWA_BORDER_COLOR, ref c, 4); }
        ScrollView.Place p;
        RECT o;
        if (placed.TryGetValue(h, out p) && p.Out && !WinDrag.Has(h) && IsWindow(h) && !IsIconic(h) && Frame(h) == p.Rect && GetWindowRect(h, out o))
            SetWindowPos(h, IntPtr.Zero, p.Home.X - (p.Rect.Left - o.Left), p.Home.Y - (p.Rect.Top - o.Top), 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    static void ReleaseAll() { try { foreach (var h in placed.Keys.ToList()) Release(h); } catch { } }

    // ---------------------------------------------------------------- the neighbours' pieces
    sealed class Picture { public ScrollView.Place Place; public IntPtr Behind; }

    sealed class Strip : Form
    {
        public IntPtr Window;
        IntPtr thumbnail;

        public Strip()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black; Cursor = Cursors.Hand; Text = "madomakase scroll";
        }
        // see-through where the picture is (a terminal with its own opacity shows the wallpaper as it does in view):
        // with the frame extended over all of it, black counts as clear
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            DwmExtendFrameIntoClientArea(Handle, ref m);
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

        // the side of the window that comes next, at its real size
        public void Picture(ScrollView.Place p)
        {
            if (Window != p.Window || thumbnail == IntPtr.Zero)
            {
                Drop();
                Window = p.Window;
                if (DwmRegisterThumbnail(Handle, Window, out thumbnail) != 0) { thumbnail = IntPtr.Zero; return; }
            }
            RECT o;
            var frame = Frame(Window);
            if (!GetWindowRect(Window, out o) || frame.IsEmpty) return;
            int x = (p.FromRight ? frame.Right - p.Piece.Width : frame.Left) - o.Left, y = frame.Top - o.Top;
            var t = new THUMBNAIL
            {
                flags = 1 | 2 | 4 | 8 | 16,                                  // destination, source, opacity, visible, whole window
                dest = new RECT { Right = p.Piece.Width, Bottom = p.Piece.Height },
                source = new RECT { Left = x, Top = y, Right = x + p.Piece.Width, Bottom = y + p.Piece.Height },
                opacity = SourceAlpha(Window), visible = true, clientOnly = false
            };
            DwmUpdateThumbnailProperties(thumbnail, ref t);
        }

        // A picture ignores the window's own fading (see-through windows without focus): fade it alike
        static byte SourceAlpha(IntPtr h)
        {
            uint key, flags; byte alpha;
            if ((GetWindowLong(h, -20) & 0x80000) != 0 && GetLayeredWindowAttributes(h, out key, out alpha, out flags) && (flags & 2) != 0) return alpha;
            return 255;
        }

        public void Drop() { if (thumbnail != IntPtr.Zero) DwmUnregisterThumbnail(thumbnail); thumbnail = IntPtr.Zero; Window = IntPtr.Zero; }
    }

    static System.Windows.Forms.Timer recheck;

    // windows faded or made solid (any thread): the pictures follow
    public static void Repaint()
    {
        if (ui != null) ui.Post(delegate { foreach (var q in shownPairs) if (q.Key.Visible && q.Key.Window == q.Value.Place.Window) q.Key.Picture(q.Value.Place); }, null);
    }
    static List<KeyValuePair<Strip, Picture>> shownPairs = new List<KeyValuePair<Strip, Picture>>();

    static void ShowStrips(List<Picture> showing, bool moved)
    {
        while (strips.Count < showing.Count) strips.Add(new Strip());
        // a strip keeps its window where possible
        var free = strips.ToList();
        var pairs = new List<KeyValuePair<Strip, Picture>>();
        foreach (var x in showing.ToList())
        {
            var s = free.FirstOrDefault(f => f.Window == x.Place.Window);
            if (s != null) { free.Remove(s); pairs.Add(new KeyValuePair<Strip, Picture>(s, x)); }
        }
        foreach (var x in showing.Where(x => pairs.All(q => q.Value != x)).ToList())
        {
            var s = free[0]; free.RemoveAt(0);
            pairs.Add(new KeyValuePair<Strip, Picture>(s, x));
        }
        foreach (var s in free) { if (s.Visible) s.Hide(); s.Drop(); }
        foreach (var q in pairs)
        {
            var r = q.Value.Place.Piece;
            if (!q.Key.Visible) { q.Key.Bounds = r; q.Key.Show(); }
            q.Key.Picture(q.Value.Place);
            // behind a window in view, so that nothing that lies on top of those is covered
            SetWindowPos(q.Key.Handle, q.Value.Behind, r.X, r.Y, r.Width, r.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }
        pieces = showing.Select(x => x.Place.Piece).ToArray();
        Frames.Pieces(pairs.Select(q => q.Key.Handle).ToList());
        if (pairs.Count > 0)
        {
            if (recheck == null) { recheck = new System.Windows.Forms.Timer { Interval = 400 }; recheck.Tick += delegate { recheck.Stop(); if (recheck.Interval == 400) { recheck.Interval = 1200; recheck.Start(); } foreach (var q in shownPairs) if (q.Key.Visible && q.Key.Window == q.Value.Place.Window) q.Key.Picture(q.Value.Place); }; }
            shownPairs = pairs; recheck.Stop(); recheck.Interval = 400; recheck.Start();
        }
        POINT c;
        if (moved && GetCursorPos(out c)) { restingAt = c; HoverFocus.Hold(true); }
        else
        {
            if (placed.Count == 0) restingAt = null;                         // no Scrolling left: hover focus as usual
            CursorMoved();
        }
    }

    // Hover focus is off over a piece, else passing over it would scroll; and after scrolling until the mouse moves, else
    // the window that came to lie under the resting mouse would take the focus (the mouse moved, UI thread)
    static POINT? restingAt;

    public static void CursorMoved()
    {
        if (pieces.Length == 0 && !HoverFocus.Held) return;
        POINT p;
        if (!GetCursorPos(out p)) return;
        if (restingAt.HasValue && restingAt.Value.X == p.X && restingAt.Value.Y == p.Y) return;
        restingAt = null;
        bool over = false;
        foreach (var r in pieces) if (r.Contains(p.X, p.Y)) { over = true; break; }
        HoverFocus.Hold(over);
    }
}
