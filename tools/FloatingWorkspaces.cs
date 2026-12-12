// FloatingWorkspaces: workspaces where GlazeWM does not tile. GlazeWM has no such option, so OmarchyHelper floats
// the windows there itself: new windows that open on such a workspace, windows moved onto one, and the windows
// already on it when it is switched on. Switching it off tiles again the windows this made float (windows a rule
// or Win+T floated stay floating). Stored in settings.json "floating_workspaces" (GlazeWM workspace names, so
// "13" = workspace 3 of the second monitor); Win+Shift+T (OmarchyHelper --toggle-workspace-tiling) and
// Settings > Windows change it. The bar gets the list through BarState (state.json).
//
// Tiling off altogether: settings.json "tiling": false (Win+Alt+T, OmarchyHelper --toggle-tiling, or Settings >
// Windows) makes every workspace one without tiling. Everything else (workspaces, borders, focus, the helper's
// features) stays on; WorkArea then keeps maximised and snapped windows below the bar.
// Part of OmarchyHelper.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

static class FloatingWorkspaces
{
    static readonly object gate = new object();
    static HashSet<string> names = new HashSet<string>();
    static bool allOff;                                                                  // "tiling": false
    static readonly Dictionary<string, string> floated = new Dictionary<string, string>();   // window id -> workspace
    static Action<string> log = delegate { };
    static bool started;

    public const string Key = "floating_workspaces", TilingKey = "tiling";
    const int AllWorkspaces = MonitorLayout.PerMonitor * MonitorLayout.Blocks;

    public static HashSet<string> Read(Dictionary<string, object> settings)
    {
        return new HashSet<string>(Json.List(Json.Get(settings, Key)).Select(x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture)).Where(x => !string.IsNullOrEmpty(x)));
    }

    public static bool TilingOn(Dictionary<string, object> settings) { return HelperSettings.Flag(settings, TilingKey, true); }

    // a snapshot: does the workspace tile?
    static Func<string, bool> Floating(HashSet<string> set, bool off) { return n => off || set.Contains(n); }

    public static void Start(Action<string> logger)
    {
        log = logger;
        var s = HelperSettings.Load();
        lock (gate) { names = Read(s); allOff = !TilingOn(s); }
        started = true;
        Publish();
        WorkArea.Enabled = allOff;
        var now = Floating(names, allOff);
        if (allOff || names.Count > 0) ThreadPool.QueueUserWorkItem(delegate { Apply(n => false, now); });
    }

    // settings.json changed (OmarchyHelper watches it)
    public static void LoadSettings()
    {
        if (!started) return;
        HashSet<string> set; bool off;
        try { var s = HelperSettings.Load(); set = Read(s); off = !TilingOn(s); } catch { return; }
        Func<string, bool> was, now;
        lock (gate)
        {
            if (off == allOff && set.SetEquals(names)) return;
            was = Floating(names, allOff);
            now = Floating(set, off);
            if (off != allOff) log("tiling " + (off ? "off" : "on") + " for every workspace");
            names = set; allOff = off;
        }
        Publish();
        WorkArea.Enabled = off;
        ThreadPool.QueueUserWorkItem(delegate { Apply(was, now); });
    }

    // A window was opened or moved: float it if it is now on a floating workspace.
    public static void Check(string windowId)
    {
        lock (gate) if (names.Count == 0 && !allOff) return;
        foreach (var ws in Workspaces())
        {
            var w = FindWindow(ws, windowId);
            if (w == null) continue;
            string name = Json.Get(ws, "name") as string;
            bool floating; lock (gate) floating = allOff || names.Contains(name);
            if (floating && State(w) == "tiling") Float(windowId, name);
            return;
        }
    }

    static void Apply(Func<string, bool> was, Func<string, bool> now)
    {
        try
        {
            foreach (var ws in Workspaces())
            {
                string name = Json.Get(ws, "name") as string;
                if (name == null || was(name) == now(name)) continue;
                if (now(name))
                    foreach (var w in Windows(ws)) { if (State(w) == "tiling") Float(Json.Get(w, "id") as string, name); }
                else
                    foreach (var w in Windows(ws))
                    {
                        string id = Json.Get(w, "id") as string;
                        bool mine; lock (gate) mine = id != null && floated.ContainsKey(id);
                        if (!mine) continue;
                        lock (gate) floated.Remove(id);
                        if (State(w) == "floating") GlazeIpc.Command("--id " + id + " set-tiling");
                    }
                log("workspace " + name + ": tiling " + (now(name) ? "off" : "on"));
            }
        }
        catch (Exception e) { log("floating workspaces: " + e.Message); }
    }

    static void Float(string id, string workspace)
    {
        if (id == null) return;
        bool ok = GlazeIpc.Command("--id " + id + " set-floating");
        if (ok) lock (gate) floated[id] = workspace;
        log("  workspace " + workspace + " does not tile: floated " + id + (ok ? "" : " (failed)"));
    }

    static List<object> Workspaces()
    {
        return GlazeIpc.Monitors().SelectMany(m => Json.List(Json.Get(m, "children"))).ToList();
    }

    static IEnumerable<object> Windows(object container)
    {
        foreach (var c in Json.List(Json.Get(container, "children")))
        {
            if (Json.Get(c, "type") as string == "window") yield return c;
            else foreach (var w in Windows(c)) yield return w;
        }
    }

    static object FindWindow(object container, string id)
    {
        return Windows(container).FirstOrDefault(w => Json.Get(w, "id") as string == id);
    }

    static string State(object window) { return Json.Get(Json.Get(window, "state"), "type") as string; }

    // the bar marks workspaces without tiling; with tiling off altogether that is every one
    static void Publish()
    {
        List<string> list;
        lock (gate) list = allOff ? Enumerable.Range(1, AllWorkspaces).Select(n => n.ToString()).ToList() : names.ToList();
        BarState.SetFloating(list);
    }

    // --toggle-workspace-tiling (separate process): switch the focused workspace; the running helper applies it.
    public static int Toggle()
    {
        var focused = GlazeIpc.Monitors().Where(m => Json.Bool(Json.Get(m, "hasFocus"), false))
            .SelectMany(m => Json.List(Json.Get(m, "children"))).FirstOrDefault(ws => Json.Bool(Json.Get(ws, "isDisplayed"), false));
        string name = focused == null ? null : Json.Get(focused, "name") as string;
        if (name == null) return 1;
        var s = HelperSettings.Load();
        var set = Read(s);
        if (!set.Remove(name)) set.Add(name);
        s[Key] = set.OrderBy(n => n.Length).ThenBy(n => n).Cast<object>().ToList();
        HelperSettings.Save(s);
        return 0;
    }

    // --toggle-tiling (separate process): tiling on / off for every workspace; the running helper applies it.
    public static int ToggleAll()
    {
        var s = HelperSettings.Load();
        s[TilingKey] = !TilingOn(s);
        HelperSettings.Save(s);
        return 0;
    }
}
