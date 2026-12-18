// Layouts: tiling layouts per workspace. GlazeWM itself only knows "beside" and "below" (each container's tiling
// direction); this arranges a workspace's windows into
//   columns    side by side                     rows       below each other
//   main-left  one large, the rest stacked right  main-top   one large, the rest side by side below
//   spiral     every window halves the rest, turning each time
//   scrolling  two side by side, the others to the left and right of them (Scroller places the windows; for GlazeWM
//              they are columns)
// Win+L (OmarchyHelper --next-layout) goes to the next one on the focused workspace; Settings > Windows sets the default
// for all others. Stored in settings.json: "default_layout" and "layouts" { "<workspace>": "<layout>" }. Without either
// nothing is arranged and GlazeWM's own behaviour stays.
// Arranged when the layout changes, and with the last three also when a window opens or closes. Only GlazeWM's own
// commands are used: windows move out of and into splits, so their order stays. Moving windows by hand works as ever;
// nothing is put back until the next window opens or closes.
// Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;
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
    public static void Changed() { if (timer != null) timer.Change(150, Timeout.Infinite); }

    static void Update()
    {
        if (Fullscreen.Active) { timer.Change(3000, Timeout.Infinite); return; }        // a game in front: later
        lock (gate)
        {
            try
            {
                if (LayoutNames.Default(settings) == null && Json.Obj(Json.Get(settings, LayoutNames.OwnKey)) == null) return;
                foreach (var ws in GlazeIpc.Monitors().SelectMany(m => Json.List(Json.Get(m, "children"))))
                {
                    string name = Json.Get(ws, "name") as string, layout = name == null ? null : LayoutNames.Of(settings, name), before;
                    if (layout == null) continue;
                    applied.TryGetValue(name, out before);
                    int count = Leaves(ws).Count();
                    // columns and rows are left as they are while the layout stays: you may have arranged them by hand
                    // (scrolling needs one row: a window GlazeWM put into a split comes out again)
                    bool flat = layout == "columns" || layout == "rows";
                    if (count == 0) { applied.Remove(name); continue; }
                    if (before == layout && (flat || Matches(ws, layout))) continue;
                    if (before == null && (flat || layout == "scrolling") && count > 1 && !Splits(ws).Any() && Vertical(ws) == (layout == "rows")) { applied[name] = layout; continue; }
                    Arrange(name, layout);
                    applied[name] = layout;
                }
            }
            catch (Exception e) { log("layouts: " + e.Message); }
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
        if (!Flatten(name)) { log("layouts: workspace " + name + " could not be flattened"); return; }
        object ws = Workspace(name);
        if (ws == null) return;
        bool vertical = layout == "rows" || layout == "main-top";
        if (Vertical(ws) != vertical) Run(Id(ws), "set-tiling-direction " + (vertical ? "vertical" : "horizontal"));
        var ids = Leaves(ws).Select(Id).ToList();
        if (layout.StartsWith("main") && ids.Count > 2) Stack(name, ids.Skip(1).ToList(), vertical);
        if (layout == "spiral")
            for (; ids.Count > 2; vertical = !vertical) { ids = ids.Skip(1).ToList(); Stack(name, ids, vertical); }
        GlazeIpc.Command("wm-redraw");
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
