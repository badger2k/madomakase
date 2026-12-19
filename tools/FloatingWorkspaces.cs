// FloatingWorkspaces: workspaces where GlazeWM does not tile. GlazeWM has no such option, so OmarchyHelper floats
// the windows there itself: new windows that open on such a workspace, windows moved onto one, and the windows
// already on it when it is switched on. Switching it off tiles again the windows this made float (windows a rule
// or Win+T floated stay floating). Stored in settings.json "floating_workspaces" (GlazeWM workspace names, so
// "13" = workspace 3 of the second monitor); Win+Shift+T (OmarchyHelper --toggle-workspace-tiling) and
// Settings > Windows change it. The bar gets the list through BarState (bar-state.json).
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

    public static HashSet<string> Read(Dictionary<string, object> settings)
    {
        return new HashSet<string>(Json.List(Json.Get(settings, Key)).Select(x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture)).Where(x => !string.IsNullOrEmpty(x)));
    }

    public static bool TilingOn(Dictionary<string, object> settings) { return HelperSettings.Flag(settings, TilingKey, true); }

    static readonly object applyGate = new object();                                    // one Apply at a time

    public static void Start(Action<string> logger)
    {
        log = logger;
        var s = HelperSettings.Load();
        lock (gate) { names = Read(s); allOff = !TilingOn(s); LoadFloated(); }
        started = true;
        Publish();
        WorkArea.SetEnabled(allOff);
        bool off0 = allOff;
        ThreadPool.QueueUserWorkItem(delegate { WriteBar(); TilingKeys.Apply(off0, log); Apply(); });   // Apply also re-tiles what a previous run floated
    }

    // settings.json changed (OmarchyHelper watches it)
    public static void LoadSettings()
    {
        if (!started) return;
        HashSet<string> set; bool off, switched;
        try { var s = HelperSettings.Load(); set = Read(s); off = !TilingOn(s); } catch { return; }
        lock (gate)
        {
            if (off == allOff && set.SetEquals(names)) return;
            switched = off != allOff;
            if (switched) log("tiling " + (off ? "off" : "on") + " for every workspace");
            names = set; allOff = off;
        }
        Publish();
        WorkArea.SetEnabled(off);
        ThreadPool.QueueUserWorkItem(delegate { if (switched) TilingKeys.Apply(off, log); Apply(); });
    }

    // the bar's files may be those of an earlier version
    static void WriteBar() { try { BarConfig.Write(); } catch (Exception e) { log("bar config: " + e.Message); } }

    public static bool IsFloating(string workspace) { lock (gate) return allOff || names.Contains(workspace); }

    // A window was opened or moved: float it if it is now on a floating workspace.
    public static void Check(string windowId)
    {
        lock (gate) if (names.Count == 0 && !allOff) return;
        foreach (var ws in Workspaces())
        {
            var w = FindWindow(ws, windowId);
            if (w == null) continue;
            string name = Json.Get(ws, "name") as string;
            if (IsFloating(name) && State(w) == "tiling" && Float(windowId, name)) SaveFloated();
            return;
        }
    }

    // Brings every window in line with the settings (safe to run any time): on workspaces without tiling the tiled
    // windows float; on the others the windows this floated tile again. Forgets windows that were closed.
    static void Apply()
    {
        lock (applyGate)
        {
            try
            {
                var seen = new HashSet<string>();
                int floatedNow = 0, tiled = 0;
                foreach (var ws in Workspaces())
                {
                    string name = Json.Get(ws, "name") as string;
                    if (name == null) continue;
                    bool floating = IsFloating(name);
                    foreach (var w in Windows(ws))
                    {
                        string id = Json.Get(w, "id") as string;
                        if (id == null) continue;
                        seen.Add(id);
                        if (floating) { if (State(w) == "tiling" && Float(id, name)) floatedNow++; continue; }
                        bool mine; lock (gate) mine = floated.Remove(id);
                        if (mine && State(w) == "floating" && GlazeIpc.Command("--id " + id + " set-tiling")) tiled++;
                    }
                }
                lock (gate) foreach (var id in floated.Keys.Where(k => !seen.Contains(k)).ToList()) floated.Remove(id);   // closed windows
                SaveFloated();
                if (floatedNow + tiled > 0) log("floating workspaces: " + floatedNow + " windows floated, " + tiled + " tiled again");
            }
            catch (Exception e) { log("floating workspaces: " + e.Message); }
        }
    }

    // returns whether it worked
    static bool Float(string id, string workspace)
    {
        if (id == null) return false;
        // an ordinary window, not "always on top" as GlazeWM's config has it for single floating windows: here every
        // window floats, and a maximised one has to be able to cover the others
        bool ok = GlazeIpc.Command("--id " + id + " set-floating --shown-on-top=false");
        if (ok) lock (gate) floated[id] = workspace;
        log("  workspace " + workspace + " does not tile: floated " + id + (ok ? "" : " (failed)"));
        return ok;
    }

    // The windows this floated, kept in floated.json next to settings.json: a helper restart while tiling is off
    // still knows which windows to tile again (GlazeWM keeps its window ids until it restarts itself; after that it
    // starts the helper again, which floats the windows anew).
    static string FloatedPath { get { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(HelperSettings.FilePath), "floated.json"); } }

    static void LoadFloated()
    {
        try
        {
            if (!System.IO.File.Exists(FloatedPath)) return;
            foreach (var kv in Json.ReadFile(FloatedPath) ?? new Dictionary<string, object>()) floated[kv.Key] = kv.Value as string ?? "";
        }
        catch { }
    }

    static void SaveFloated()
    {
        try
        {
            Dictionary<string, object> copy;
            lock (gate) copy = floated.ToDictionary(kv => kv.Key, kv => (object)kv.Value);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FloatedPath));
            Json.WriteFile(FloatedPath, copy);
        }
        catch { }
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

    // the bar marks workspaces without tiling; with tiling off altogether no mark is needed (nothing tiles)
    static void Publish()
    {
        List<string> list;
        lock (gate) list = allOff ? new List<string>() : names.ToList();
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
