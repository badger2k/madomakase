// Layouts: tiling layouts per workspace. GlazeWM itself only knows "beside" and "below" (each container's tiling
// direction); this arranges a workspace's windows into
//   columns    side by side                     rows       below each other
//   main-left  one large, the rest stacked right  main-top   one large, the rest side by side below
//   spiral     every window halves the rest, turning each time
//   scrolling  two side by side, the others to the left and right of them (Scroller places the windows; for GlazeWM
//              they are columns)
// Win+Shift+L (MadomakaseHelper --next-layout) goes to the next one on the focused workspace; Settings > Windows sets the default
// for all others. Stored in settings.json: "default_layout" and "layouts" { "<workspace>": "<layout>" }. Without either
// nothing is arranged and GlazeWM's own behaviour stays.
// In every layout but Scrolling (which does it itself) tiles that are smaller than their program allows get the room from
// the others (MakeRoom), else those windows would stick out, maybe onto the next monitor.
// Arranged when the layout changes, and with the last three also when a window opens or closes. Only GlazeWM's own
// commands are used: windows move out of and into splits, so their order stays. Moving windows by hand works as ever;
// nothing is put back until the next window opens or closes.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

static class Layouts
{
    static Action<string> log = delegate { };
    static readonly object gate = new object();
    static Dictionary<string, object> settings = new Dictionary<string, object>();
    static readonly Dictionary<string, string> applied = new Dictionary<string, string>();   // workspace -> layout it was last arranged in
    static Timer timer;

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        timer = new Timer(delegate { Update(); }, null, Timeout.Infinite, Timeout.Infinite);
        LoadSettings();
    }

    // settings.json changed, or at start
    public static void LoadSettings()
    {
        if (timer == null) return;
        Use(HelperSettings.Load());
    }

    public static void Use(Dictionary<string, object> s) { lock (gate) settings = s; Changed(); }

    // a window opened, closed or moved to another workspace: look once things have settled
    public static void Changed() { if (timer != null) { pending = true; timer.Change(50, Timeout.Infinite); } }

    // something is still to be arranged (Cover waits for it)
    static volatile bool pending, running;
    public static Action<string, IntPtr> Arranging = delegate { };   // the windows of the workspace with the focus move: its id and window
    public static Action Arranged = delegate { };             // all windows are where they belong
    public static bool Busy { get { return pending || running; } }

    static void Update()
    {
        running = true; pending = false;
        try { Arrange(); Arranged(); } catch (Exception e) { log(ErrorLog.Add("layouts", e)); } finally { running = false; }
    }

    static void Arrange()
    {
        if (Fullscreen.Active) { timer.Change(3000, Timeout.Infinite); return; }        // a game in front: later
        lock (gate)
        {
            var room = new List<string>();
            try
            {
                foreach (var ws in GlazeIpc.Monitors().SelectMany(m => Json.List(Json.Get(m, "children"))))
                {
                    string name = Json.Get(ws, "name") as string, layout = name == null ? null : LayoutNames.Of(settings, name), before;
                    bool large = name != null && ScrollingGlaze.Large(settings, name);      // then ScrollingGlaze places them
                    if (layout == null) { if (name != null && !large) room.Add(name); continue; }
                    if (layout != "scrolling" && !large) room.Add(name);
                    applied.TryGetValue(name, out before);
                    int count = Leaves(ws).Count();
                    // columns and rows are left as they are while the layout stays: you may have arranged them by hand
                    // (scrolling needs one row: a window GlazeWM put into a split comes out again)
                    bool flat = layout == "columns" || layout == "rows";
                    if (count == 0) { applied.Remove(name); continue; }
                    if (before == layout && (flat || Matches(ws, layout))) continue;
                    if (before == null && (flat || layout == "scrolling") && count > 1 && !Splits(ws).Any() && Vertical(ws) == (layout == "rows")) { applied[name] = layout; if (started && flat) Even(Workspace(name)); continue; }
                    Arrange(name, layout);
                    // another layout starts with even tiles; while it stays, sizes set by hand do too
                    if (started && before != layout && layout != "scrolling") Even(Workspace(name));
                    applied[name] = layout;
                }
                started = true;
                MakeRoom(room);
            }
            catch (Exception e) { log(ErrorLog.Add("layouts", e)); }
        }
    }

    static bool started;                                                     // what was there before the helper keeps its sizes

    // Gives all tiles of every split the same size. GlazeWM takes the room for one tile from all others in proportion,
    // which leaves the ratio between those as it is: so the second gets the size that makes it equal to the first after
    // that, then the third, and so on; with the last one all are equal.
    const double Least = 0.01;                                               // GlazeWM's smallest share, which it leaves out of the proportion

    static void Even(object container)
    {
        if (container == null) return;
        var tiles = Tiles(container);
        var share = tiles.Select(t => Json.Num(Json.Get(t, "tilingSize"), 0)).ToArray();
        if (tiles.Count > 1 && share.Max() - share.Min() > 0.002)
        {
            bool wide = !Vertical(container), ok = true;
            // squashed to the smallest share (windows that came out of splits): some room first, or nothing is left to scale
            for (int j = 0; j < tiles.Count && ok; j++) if (share[j] < Least + 0.005) ok = Resize(container, tiles, share, j, 1.0 / tiles.Count, wide);
            for (int j = 1; j < tiles.Count && ok; j++)
            {
                double first = share[0] - Least, others = Others(share, j);
                ok = Resize(container, tiles, share, j, (Least + first + first * share[j] / others) / (1 + first / others), wide);
            }
        }
        foreach (var t in tiles.Where(IsSplit)) Even(t);
    }

    // ---------------------------------------------------------------- sized with the mouse (WinDrag)
    // One direction in which a tile can get larger or smaller.
    public sealed class Grip
    {
        public string Id; public bool Wide;
        public int Start, Min, Max, Sign;                                    // pixels; -1: its left or upper side is the one that moves
        int last = -1;
        public void Set(int moved)
        {
            int size = Math.Max(Min, Math.Min(Max, Start + Sign * moved));
            if (size == last || last < 0 && size == Start) return;
            last = size;
            Run(Id, "size --" + (Wide ? "width " : "height ") + size + "px");
        }
    }

    // The sides of this window that can move; null: it is not tiled. right, bottom: the half the mouse is in. At the edge of the
    // screen it is the other side that moves. GlazeWM takes the room from all others of the split in proportion: only as much as
    // each of them can do without.
    public static List<Grip> Grips(IntPtr h, bool right, bool bottom)
    {
        foreach (var ws in GlazeIpc.Monitors().SelectMany(m => Json.List(Json.Get(m, "children"))))
        {
            var path = Path(ws, h);
            if (path == null) continue;
            var result = new List<Grip>();
            foreach (bool wide in new[] { true, false })
                for (int i = path.Count - 2; i >= 0; i--)
                {
                    var tiles = Tiles(path[i]);
                    if (Vertical(path[i]) == wide || tiles.Count < 2) continue;
                    object mine = path[i + 1];
                    int at = tiles.IndexOf(mine), length = Length(mine, wide);
                    bool far = wide ? right : bottom, ask = false;
                    far = at == 0 || far && at < tiles.Count - 1;
                    int gap = Math.Max(0, (Length(path[i], wide) - tiles.Sum(t => Length(t, wide))) / (tiles.Count - 1)), others = 0;
                    double keep = 0;
                    foreach (var t in tiles.Where(t => t != mine))
                    {
                        int l = Math.Max(1, Length(t, wide));
                        others += l;
                        keep = Math.Max(keep, Math.Max(Smallest, Need(t, wide, gap, ref ask, true)) / (double)l);
                    }
                    result.Add(new Grip { Id = Id(path[path.Count - 1]), Wide = wide, Start = length, Sign = far ? 1 : -1,
                        Min = Math.Min(length, Math.Max(Smallest, Need(mine, wide, gap, ref ask, true))), Max = length + (int)(others * (1 - Math.Min(1, keep))) });
                    break;                                                   // the innermost split is the one GlazeWM takes
                }
            return result;
        }
        return null;
    }

    const int Smallest = 120;

    // from the workspace down to the window
    static List<object> Path(object container, IntPtr h)
    {
        foreach (var t in Tiles(container))
        {
            var rest = IsSplit(t) ? Path(t, h) : Handle(t) == h ? new List<object> { t } : null;
            if (rest == null) continue;
            rest.Insert(0, container);
            return rest;
        }
        return null;
    }

    static double Others(double[] share, int j) { return share.Where((s, i) => i != j).Sum(s => s - Least); }

    // One tile's share, and what that makes of the others. In pixels: GlazeWM takes "33.3%" for 33 pixels. It counts the
    // gaps between the windows next to the one that is named.
    static bool Resize(object container, List<object> tiles, double[] share, int j, double size, bool wide)
    {
        double others = Others(share, j), factor = 1 - (size - share[j]) / others;
        string id = Reach(tiles[j], wide);
        if (id == null || others < 0.001) return false;
        int total = Length(container, wide), gap = Math.Max(0, (total - tiles.Sum(t => Length(t, wide))) / (tiles.Count - 1));
        object beside = Parent(container, id);
        int length = total - gap * (beside == null ? 0 : Tiles(beside).Count - 1);
        if (!Run(id, "size --" + (wide ? "width " : "height ") + (int)Math.Round(size * length) + "px")) return false;
        for (int i = 0; i < share.Length; i++) share[i] = i == j ? size : Least + (share[i] - Least) * factor;
        return true;
    }

    // ---------------------------------------------------------------- minimum sizes
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

    static int Length(object c, bool wide) { return Json.Int(Json.Get(c, wide ? "width" : "height"), 0); }
    static IntPtr Handle(object c) { return new IntPtr(Convert.ToInt64(Json.Get(c, "handle") ?? 0L)); }

    static void MakeRoom(List<string> names)
    {
        bool ask = false;
        foreach (var name in names)
        {
            // giving one tile room takes it from all others alike, also from one that has just got its own: a few rounds
            for (int round = 0; round < 8; round++)
            {
                object ws = Workspace(name);
                if (ws == null || Leaves(ws).Count() < 2 || !(Grow(ws, true, 2 + 8 * round, ref ask) | Grow(ws, false, 2 + 8 * round, ref ask))) break;
            }
            KeepInside(name, ref ask);
        }
        if (ask) timer.Change(500, Timeout.Infinite);                        // not "pending": too long to wait for
    }

    // what a window, or all in a split together, need in one direction
    static int Need(object c, bool wide, int gap, ref bool ask, bool quick = false)
    {
        if (!IsSplit(c))
        {
            bool again;
            var min = quick ? MinSize.Quick(Handle(c), out again) : MinSize.Of(Handle(c), out again);
            ask |= again;
            return wide ? min.Width : min.Height;
        }
        var parts = new List<int>();
        foreach (var t in Tiles(c)) parts.Add(Need(t, wide, gap, ref ask, quick));
        return parts.Count == 0 ? 0 : Vertical(c) != wide ? parts.Sum() + gap * (parts.Count - 1) : parts.Max();
    }

    // Returns whether a tile was too small and got more. extra: GlazeWM can count a gap differently and end a little short.
    static bool Grow(object container, bool wide, int extra, ref bool ask)
    {
        var tiles = Tiles(container);
        bool grown = false;
        if (tiles.Count > 1 && Vertical(container) != wide)
        {
            int total = Length(container, wide), gap = Math.Max(0, (total - tiles.Sum(t => Length(t, wide))) / (tiles.Count - 1)), free = total - gap * (tiles.Count - 1);
            var need = new List<int>();
            foreach (var t in tiles) need.Add(Need(t, wide, gap, ref ask));
            if (need.Sum() <= free)
                for (int i = 0; i < tiles.Count; i++)
                {
                    if (Length(tiles[i], wide) >= need[i]) continue;
                    // GlazeWM resizes the part of this split that holds the window: one that no inner split comes before
                    string id = Reach(tiles[i], wide);
                    if (id == null) continue;
                    grown |= Run(id, "size --" + (wide ? "width " : "height ") + Math.Min(need[i] + extra, free) + "px");
                }
            if (grown) return true;                                          // the inner ones once this is done
        }
        foreach (var t in tiles.Where(IsSplit)) grown |= Grow(t, wide, extra, ref ask);
        return grown;
    }

    static string Reach(object c, bool wide)
    {
        if (!IsSplit(c)) return Id(c);
        return Vertical(c) != wide && Tiles(c).Count > 1 ? null : Tiles(c).Select(t => Reach(t, wide)).FirstOrDefault(id => id != null);
    }

    // Windows that are not where GlazeWM has them (they come from Scrolling) go there; only on this workspace, "wm-redraw"
    // would draw those of the other monitors again too. And more than fits: windows that stick out of their workspace are
    // moved back in, over their neighbours.
    static void KeepInside(string name, ref bool ask)
    {
        object ws = Workspace(name);
        if (ws == null || !Json.Bool(Json.Get(ws, "isDisplayed"), false)) return;
        int left = Json.Int(Json.Get(ws, "x"), 0), top = Json.Int(Json.Get(ws, "y"), 0), right = left + Length(ws, true), bottom = top + Length(ws, false);
        foreach (var w in Leaves(ws))
        {
            bool again;
            var min = MinSize.Of(Handle(w), out again);
            int x = Json.Int(Json.Get(w, "x"), 0), y = Json.Int(Json.Get(w, "y"), 0), width = Math.Max(min.Width, Length(w, true)), height = Math.Max(min.Height, Length(w, false));
            int inX = Math.Max(left, Math.Min(x, right - width)), inY = Math.Max(top, Math.Min(y, bottom - height));
            RECT o, f;
            if (!GetWindowRect(Handle(w), out o) || DwmGetWindowAttribute(Handle(w), 9, out f, 16) != 0) continue;
            if (Math.Abs(f.Left - inX) < 3 && Math.Abs(f.Top - inY) < 3 && Math.Abs(f.Right - f.Left - width) < 3 && Math.Abs(f.Bottom - f.Top - height) < 3) continue;
            SetWindowPos(Handle(w), IntPtr.Zero, inX - (f.Left - o.Left), inY - (f.Top - o.Top), width + (o.Right - o.Left) - (f.Right - f.Left), height + (o.Bottom - o.Top) - (f.Bottom - f.Top), 4 | 0x10 | 0x4000);
            log("layouts: " + Handle(w) + (inX != x || inY != y ? " does not fit, kept on its monitor" : " put into its tile"));
        }
    }

    // ---------------------------------------------------------------- GlazeWM's tree
    static string Id(object c) { return Json.Get(c, "id") as string; }
    static bool IsSplit(object c) { return Json.Get(c, "type") as string == "split"; }
    static bool Vertical(object c) { return Json.Get(c, "tilingDirection") as string == "vertical"; }

    // tiled windows and splits, without floating, minimised and fullscreen windows
    static List<object> Tiles(object container)
    {
        return Json.List(Json.Get(container, "children")).Where(c => IsSplit(c) || Json.Get(Json.Get(c, "state"), "type") as string == "tiling").ToList();
    }

    public static IEnumerable<object> Leaves(object container) { return Tiles(container).SelectMany(c => IsSplit(c) ? Leaves(c) : new[] { c }); }
    static IEnumerable<object> Splits(object container) { return Tiles(container).Where(IsSplit).SelectMany(s => new[] { s }.Concat(Splits(s))); }

    static object Workspace(string name)
    {
        return GlazeIpc.Monitors().SelectMany(m => Json.List(Json.Get(m, "children"))).FirstOrDefault(w => Json.Get(w, "name") as string == name);
    }

    static object Parent(object container, string id)
    {
        if (Tiles(container).Any(c => Id(c) == id)) return container;
        return Tiles(container).Where(IsSplit).Select(s => Parent(s, id)).FirstOrDefault(p => p != null);
    }

    static bool Run(string id, string command)
    {
        bool ok = GlazeIpc.Command("--id " + id + " " + command);
        if (!ok) log("layouts: failed: " + command);
        return ok;
    }

    // is the workspace arranged like this already?
    public static bool Matches(object ws, string layout)
    {
        if (Leaves(ws).Count() < 2) return true;
        if (layout == "columns" || layout == "rows" || layout == "scrolling") return Vertical(ws) == (layout == "rows") && !Splits(ws).Any();
        if (layout == "spiral") return !Vertical(ws) && Spiral(ws);
        if (Vertical(ws) != (layout == "main-top")) return false;
        var t = Tiles(ws);
        if (t.Count != 2 || IsSplit(t[0])) return false;
        return !IsSplit(t[1]) || (Vertical(t[1]) != Vertical(ws) && Tiles(t[1]).Count > 1 && !Splits(t[1]).Any());
    }

    static bool Spiral(object container)
    {
        var t = Tiles(container);
        if (t.Count != 2 || IsSplit(t[0])) return false;
        return !IsSplit(t[1]) || (Vertical(t[1]) != Vertical(container) && Spiral(t[1]));
    }

    // ---------------------------------------------------------------- arranging
    public static void Arrange(string name, string layout)
    {
        // moving windows about changes which one GlazeWM takes for the focused one
        object ws = Workspace(name);
        string focused = HasFocus(ws);
        if (focused != null) Arranging(focused, Handle(Leaves(ws).First(w => Id(w) == focused)));
        ArrangeAs(name, layout);
        if (focused != null && HasFocus(Workspace(name)) != focused) GlazeIpc.Command("focus --container-id " + focused);
    }

    static string HasFocus(object ws) { return ws == null ? null : Leaves(ws).Where(w => Json.Bool(Json.Get(w, "hasFocus"), false)).Select(Id).FirstOrDefault(); }

    static void ArrangeAs(string name, string layout)
    {
        if (!Flatten(name)) { log("layouts: workspace " + name + " could not be flattened"); return; }
        object ws = Workspace(name);
        if (ws == null) return;
        bool vertical = layout == "rows" || layout == "main-top";
        if (Vertical(ws) != vertical) Run(Id(ws), "set-tiling-direction " + (vertical ? "vertical" : "horizontal"));
        var ids = Leaves(ws).Select(Id).ToList();
        if (layout.StartsWith("main") && ids.Count > 2) Stack(name, ids.Skip(1).ToList(), vertical);
        if (layout == "spiral")
            for (; ids.Count > 2; vertical = !vertical) { ids = ids.Skip(1).ToList(); Stack(name, ids, vertical); }
        // (no "wm-redraw": that draws the workspaces of the other monitors again as well)
        log("layouts: workspace " + name + " arranged as " + layout);
    }

    // Every window directly on the workspace, order kept: the last window of an innermost split goes up one level,
    // a window alone in its split dissolves it.
    static bool Flatten(string name)
    {
        for (int step = 0; step < 100; step++)
        {
            object ws = Workspace(name);
            if (ws == null) return false;
            var inner = Splits(ws).LastOrDefault(s => !Splits(s).Any());
            if (inner == null) return true;
            var t = Tiles(inner);
            if (t.Count == 0) return false;
            if (!Run(Id(t[t.Count - 1]), t.Count == 1 ? "toggle-tiling-direction" : "move --direction " + (Vertical(inner) ? "right" : "down"))) return false;
        }
        return false;
    }

    // Puts the windows (the last ones of their container, in order) into one split across the container's direction.
    static void Stack(string name, List<string> ids, bool vertical)
    {
        if (!Run(ids[ids.Count - 1], "set-tiling-direction " + (vertical ? "horizontal" : "vertical"))) return;
        for (int i = ids.Count - 2; i >= 0; i--)
        {
            if (!Run(ids[i], "move --direction " + (vertical ? "down" : "right"))) return;
            // GlazeWM inserts beside the last focused window there: back to the front
            object split = Parent(Workspace(name), ids[i]);
            int at = split == null ? 0 : Tiles(split).FindIndex(c => Id(c) == ids[i]);
            for (; at > 0; at--) Run(ids[i], "move --direction " + (vertical ? "left" : "up"));
        }
    }
}
