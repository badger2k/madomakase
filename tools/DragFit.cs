// DragFit: a window dragged to a smaller monitor stays an ordinary window.
//
// When a drag ends, GlazeWM first looks whether the window covers the whole workspace of a monitor and then makes it fullscreen,
// back on the monitor it came from, before it thinks of tiling it. A window that fills a large monitor covers a smaller one
// wherever it is dropped.
//
// Dragged with the Windows key (WinDrag): it gets smaller as soon as it would cover a workspace. By its title bar, Windows moves
// it and gives it the old size again with each move: there it is looked at after the drag, and if GlazeWM made it fullscreen, it
// is tiled where it was dropped.
//
// Nothing happens here with one monitor, or with a window that is smaller than all of them. No timer: Windows tells when a
// drag starts and ends. Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class DragFit
{
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int idObject, int idChild, uint thread, uint time);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int g, uint flags);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);

    const uint MoveStart = 0x000A, MoveEnd = 0x000B, NoZOrder = 4, NoActivate = 0x10;

    sealed class Area { public string Name; public Rectangle Monitor, Room; }          // Room: the workspace, without bar and gaps

    static Action<string> log = delegate { };
    static readonly WinEventProc proc = On;                          // keep the delegate alive

    // on the helper's UI thread
    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        SetWinEventHook(MoveStart, MoveEnd, IntPtr.Zero, proc, 0, 0, 0);
    }

    // Could it cover a monitor? Most cannot, and GlazeWM is not asked then. A workspace is a little smaller than its monitor.
    static bool Large(Rectangle r)
    {
        var all = Screen.AllScreens;
        return all.Length > 1 && all.Any(s => r.Width > s.Bounds.Width * 3 / 4 && r.Height > s.Bounds.Height * 3 / 4);
    }

    static Rectangle Place(IntPtr h) { RECT r; return GetWindowRect(h, out r) ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : Rectangle.Empty; }

    static Rectangle Box(object c) { return new Rectangle(Json.Int(Json.Get(c, "x"), 0), Json.Int(Json.Get(c, "y"), 0), Json.Int(Json.Get(c, "width"), 0), Json.Int(Json.Get(c, "height"), 0)); }

    // the workspace that each monitor shows
    static List<Area> Areas()
    {
        var all = new List<Area>();
        foreach (var m in GlazeIpc.Monitors())
            foreach (var w in Json.List(Json.Get(m, "children")).Where(w => Json.Bool(Json.Get(w, "isDisplayed"), false)))
                all.Add(new Area { Name = Json.Get(w, "name") as string, Monitor = Box(m), Room = Box(w) });
        return all.Where(a => a.Room.Width > 0 && a.Room.Height > 0).ToList();
    }

    // GlazeWM's own entry of this window; null: it does not manage it
    static object Entry(IntPtr h)
    {
        return Json.List(Json.Get(GlazeIpc.Request("query windows"), "windows")).FirstOrDefault(w => Convert.ToInt64(Json.Get(w, "handle") ?? 0L) == h.ToInt64());
    }

    static string State(object w) { return Json.Get(Json.Get(w, "state"), "type") as string; }
    static bool Full(object w) { return State(w) == "fullscreen" && !Json.Bool(Json.Get(Json.Get(w, "state"), "maximized"), false); }

    // ---------------------------------------------------------------- dragged with the Windows key
    public sealed class Fit
    {
        List<Area> areas;
        bool managed, tiled, refused, smaller;
        Size size; int gripX, gripY;                                 // as it was

        internal static Fit Of(IntPtr h)
        {
            var place = Place(h);
            if (!Large(place)) return null;
            var w = Entry(h);
            if (w == null && (GetWindowLong(h, -16) & 0x00040000) == 0) return null;        // its size is fixed
            return new Fit { areas = Areas(), managed = w != null, tiled = w != null && State(w) != "floating", size = place.Size };
        }

        // The window has just been moved, x and y: the mouse, dx and dy: where in the window it is. last: the drag is over.
        public void Keep(IntPtr h, int x, int y, ref int dx, ref int dy, bool last)
        {
            var now = Place(h);
            if (now.IsEmpty) return;
            var a = refused ? null : areas.FirstOrDefault(q => now.Contains(q.Room));
            if (a == null)
            {
                // it was not tiled: what it was given for a small monitor is not for keeps
                if (!last || !smaller || tiled) return;
                var before = new Rectangle(x - gripX, y - gripY, size.Width, size.Height);
                if (!areas.Any(q => before.Contains(q.Room))) SetWindowPos(h, IntPtr.Zero, before.X, before.Y, before.Width, before.Height, NoZOrder | NoActivate);
                return;
            }
            // GlazeWM decides by the first change it sees whether this is a move: it has to know that before the size changes
            for (int i = 0; managed && tiled && State(Entry(h)) != "floating"; i++)
            {
                if (!last || i >= 30) return;                        // the next move will do; at the end: it has not moved far enough to count
                Thread.Sleep(10);
            }
            if (!smaller) { gripX = dx; gripY = dy; smaller = true; }
            int w = Math.Min(now.Width, a.Room.Width * 9 / 10), t = Math.Min(now.Height, a.Room.Height * 9 / 10);
            dx = dx * w / now.Width; dy = dy * t / now.Height;       // the mouse stays at the same part of it
            SetWindowPos(h, IntPtr.Zero, x - dx, y - dy, w, t, NoZOrder | NoActivate);
            refused = Place(h).Contains(a.Room);                     // a program that needs more than this monitor has: see below
            log("drag: " + h + (refused ? " does not get smaller" : " made smaller for the monitor with workspace " + a.Name));
        }
    }

    // null: it fits on every monitor
    public static Fit Of(IntPtr h) { try { return Fit.Of(h); } catch (Exception e) { log(ErrorLog.Add("drag", e)); return null; } }

    // ---------------------------------------------------------------- after any drag
    sealed class Dragged { public IntPtr Window; public bool Leave, Tiled = true; public readonly ManualResetEvent Known = new ManualResetEvent(false); }
    static Dragged dragged;

    static void On(IntPtr hook, uint ev, IntPtr h, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            if (idObject != 0 || h == IntPtr.Zero) return;
            var d = dragged;
            dragged = null;
            if (ev == MoveStart)
            {
                if (!Large(Place(h))) return;
                dragged = d = new Dragged { Window = h };
                ThreadPool.QueueUserWorkItem(delegate { Before(d); });
            }
            else if (d != null && d.Window == h)
            {
                var at = Cursor.Position;
                ThreadPool.QueueUserWorkItem(delegate { After(d, at); });
            }
        }
        catch (Exception e) { log(ErrorLog.Add("drag", e)); }
    }

    static void Before(Dragged d)
    {
        try
        {
            var w = Entry(d.Window);
            d.Leave = w == null || Full(w);                          // it was fullscreen before: not our business
            // floating: since before, or only for the drag?
            if (State(w) == "floating") { var drag = Json.Get(w, "activeDrag"); d.Tiled = drag != null && !Json.Bool(Json.Get(drag, "isFromFloating"), true); }
        }
        catch (Exception e) { d.Leave = true; log(ErrorLog.Add("drag", e)); }
        finally { d.Known.Set(); }
    }

    static void After(Dragged d, Point at)
    {
        try
        {
            if (!d.Known.WaitOne(2000) || d.Leave) return;
            object w = null;
            for (int i = 0; i < 12; i++)                             // GlazeWM hears of the end when we do
            {
                w = Entry(d.Window);
                if (w == null || State(w) == "tiling") return;
                if (Full(w)) break;
                Thread.Sleep(i < 6 ? 15 : 50);
            }
            if (!Full(w)) return;
            string id = Json.Get(w, "id") as string;
            var to = Areas().FirstOrDefault(a => a.Monitor.Contains(at));
            if (d.Tiled)
            {
                GlazeIpc.Command("--id " + id + " set-tiling");
                if (to != null && to.Name != Home(id)) GlazeIpc.Command("--id " + id + " move --workspace " + to.Name);
            }
            else
            {
                // Floating, GlazeWM puts it back to where it was before the drag, in the size it had. Moved from here and not
                // with "move": that would take the old size along, and it would be fullscreen again.
                GlazeIpc.Command("--id " + id + " set-floating --shown-on-top=false");
                if (to != null)
                {
                    var r = to.Room;
                    Thread.Sleep(80);
                    SetWindowPos(d.Window, IntPtr.Zero, r.X + r.Width / 20, r.Y + r.Height / 20, r.Width * 9 / 10, r.Height * 9 / 10, NoZOrder | NoActivate);
                }
            }
            log("drag: " + d.Window + " was taken for fullscreen, " + (d.Tiled ? "tiled" : "floats") + " again");
        }
        catch (Exception e) { log(ErrorLog.Add("drag", e)); }
    }

    // the workspace this window is on
    static string Home(string id)
    {
        foreach (var ws in GlazeIpc.Monitors().SelectMany(m => Json.List(Json.Get(m, "children"))))
            if (Holds(ws, id)) return Json.Get(ws, "name") as string;
        return null;
    }

    static bool Holds(object c, string id) { return Json.List(Json.Get(c, "children")).Any(t => Json.Get(t, "id") as string == id || Holds(t, id)); }
}
