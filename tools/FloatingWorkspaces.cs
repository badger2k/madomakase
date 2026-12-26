// FloatingWorkspaces: workspaces where GlazeWM does not tile. GlazeWM has no such option, so MadomakaseHelper floats
// the windows there itself: new windows that open on such a workspace, windows moved onto one, and the windows
// already on it when it is switched on. Switching it off tiles again the windows this made float (windows a rule
// or Win+T floated stay floating). Stored in settings.json "floating_workspaces" (GlazeWM workspace names, so
// "13" = workspace 3 of the second monitor); Win+Shift+T (MadomakaseHelper --toggle-workspace-tiling) and
// Settings > Windows change it. The bar gets the list through BarState (bar-state.json).
//
// Tiling off altogether: settings.json "tiling": false (Win+Alt+T, MadomakaseHelper --toggle-tiling, or Settings >
// Windows) makes every workspace one without tiling. Everything else (workspaces, borders, focus, the helper's
// features) stays on; WorkArea then keeps the windows clear of the bar, and GlazeWM floats new ones itself (TilingKeys).
//
// GlazeWM tiles windows again by itself: one that was minimised or maximised before it floated, when it is restored, and
// a maximised one that is dragged off the top of the screen, when it is dropped. WorkArea tells of those, and they float
// again, where they were dropped.
// Part of MadomakaseHelper.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class FloatingWorkspaces
{
    static readonly object gate = new object();
    static HashSet<string> names = new HashSet<string>();
    static bool allOff;                                                                  // "tiling": false
    static bool one;                                                                     // "workspaces": false, one per monitor
    static readonly Dictionary<string, string> floated = new Dictionary<string, string>();   // window id -> workspace
    static Action<string> log = delegate { };
    static bool started;

    public const string Key = "floating_workspaces", TilingKey = "tiling";

    public static HashSet<string> Read(Dictionary<string, object> settings)
    {
        return new HashSet<string>(Json.List(Json.Get(settings, Key)).Select(x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture)).Where(x => !string.IsNullOrEmpty(x)));
    }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);

    public static bool AllOff { get { lock (gate) return allOff; } }

    public static bool TilingOn(Dictionary<string, object> settings) { return HelperSettings.Flag(settings, TilingKey, true); }

    static readonly object applyGate = new object();                                    // one Apply at a time

    public static void Start(Action<string> logger)
    {
        log = logger;
        var s = HelperSettings.Load();
        lock (gate) { names = Read(s); allOff = !TilingOn(s); one = !HelperSettings.Workspaces(s); LoadFloated(); }
        started = true;
        Publish();
        bool off0 = allOff;
        adopt = off0;
        again = new Timer(delegate
        {
            if (Interlocked.Increment(ref runs) >= 2) { runs = 0; again.Change(Timeout.Infinite, Timeout.Infinite); }
            Apply();
        }, null, Timeout.Infinite, Timeout.Infinite);
        WorkArea.Placed += OnPlaced;
        WorkArea.SetMode(off0, names.Count > 0);
        ThreadPool.QueueUserWorkItem(delegate { WriteBar(); TilingKeys.Apply(off0, log); Apply(); });   // Apply also re-tiles what a previous run floated
    }

    // settings.json changed (MadomakaseHelper watches it)
    public static void LoadSettings()
    {
        if (!started) return;
        HashSet<string> set; bool off, switched, single, number;
        try { var s = HelperSettings.Load(); set = Read(s); off = !TilingOn(s); single = !HelperSettings.Workspaces(s); } catch { return; }
        lock (gate)
        {
            number = single != one;
            if (off == allOff && !number && set.SetEquals(names)) return;
            one = single;
            if (number) log("workspaces: " + (one ? "one" : "ten") + " per monitor");
            switched = off != allOff;
            if (switched) log("tiling " + (off ? "off" : "on") + " for every workspace");
            names = set; allOff = off;
        }
        Publish();
        WorkArea.SetMode(off, set.Count > 0);
        ThreadPool.QueueUserWorkItem(delegate
        {
            if (number) { WriteBar(); MonitorLayout.Changed(1); }                         // the bar's widget goes or comes back
            if (switched || number) TilingKeys.Apply(off, log);
            Apply();
        });
    }

    // the bar's files may be those of an earlier version
    static void WriteBar() { try { BarConfig.Write(); } catch (Exception e) { log(ErrorLog.Add("bar config", e)); } }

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
            if (!IsFloating(name)) return;
            // with tiling off GlazeWM floats it itself: noted, so that it tiles when tiling is switched on
            if (State(w) != "tiling") { if (AllOff && Note(w, windowId, name)) SaveFloated(); return; }
            if (!Float(windowId, name)) return;
            PutBack(w, windowId);
            SaveFloated();
            return;
        }
    }

    // A window GlazeWM floated only because tiling is off: not a dialog, one of a fixed size, or one a window rule or Win+T
    // floated (those are "centered"). Returns whether it is new.
    static bool Note(object w, string id, string workspace)
    {
        var state = Json.Get(w, "state");
        if (State(w) != "floating" || Json.Bool(Json.Get(state, "centered"), true)) return false;
        IntPtr h = Handle(w);
        var c = new StringBuilder(64);
        GetClassName(h, c, c.Capacity);
        if ((GetWindowLong(h, -16) & 0x00040000 /* WS_THICKFRAME */) == 0 || c.ToString() == "#32770") return false;
        lock (gate) { if (floated.ContainsKey(id)) return false; floated[id] = workspace; }
        return true;
    }

    static IntPtr Handle(object w) { return new IntPtr(Convert.ToInt64(Json.Get(w, "handle") ?? 0L)); }

    // ---------------------------------------------------------------- windows GlazeWM tiles again
    sealed class Drop { public int[] Place; public int At; }
    static readonly Dictionary<IntPtr, Drop> drops = new Dictionary<IntPtr, Drop>();       // under gate
    static Timer again;
    static int runs;                                                                     // of the timer: twice, then it stops
    static bool adopt;                                                                   // the first Apply with tiling off
    static volatile bool waiting;                                                        // minimised windows still to be tiled

    static void OnPlaced(IntPtr h, int[] place)
    {
        lock (gate)
        {
            if (drops.Count > 100) drops.Clear();
            if (place == null) drops.Remove(h); else drops[h] = new Drop { Place = place, At = Environment.TickCount };
        }
        runs = 0;
        again.Change(60, 500);                                                           // GlazeWM hears of it at the same time; once more later
    }

    // the focus changed: maybe a window came back that was minimised while tiling was switched on
    public static void Focused() { if (waiting) { runs = 0; again.Change(60, 500); } }

    static void PutBack(object w, string id)
    {
        Drop d;
        lock (gate)
        {
            if (!drops.TryGetValue(Handle(w), out d)) return;
            drops.Remove(Handle(w));
        }
        if (unchecked(Environment.TickCount - d.At) > 2000) return;
        GlazeIpc.Command("--id " + id + " size --width " + d.Place[2] + "px --height " + d.Place[3] + "px",
                         "--id " + id + " position --x-pos " + d.Place[0] + " --y-pos " + d.Place[1]);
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
                bool changed = false, later = false;
                var all = Workspaces();
                if (all.Count == 0) return;                                              // GlazeWM did not answer
                // GlazeWM was started with tiling off, and opened these before the helper listened
                bool first = adopt && AllOff;
                adopt = false;
                if (first) lock (gate) first = !all.SelectMany(ws => Windows(ws)).Any(w => floated.ContainsKey(Json.Get(w, "id") as string ?? ""));
                foreach (var ws in all)
                {
                    string name = Json.Get(ws, "name") as string;
                    if (name == null) continue;
                    bool floating = IsFloating(name);
                    foreach (var w in Windows(ws))
                    {
                        string id = Json.Get(w, "id") as string;
                        if (id == null) continue;
                        seen.Add(id);
                        if (floating)
                        {
                            if (State(w) == "tiling" && Float(id, name)) { floatedNow++; PutBack(w, id); }
                            else if (first && Note(w, id, name)) changed = true;
                            continue;
                        }
                        bool mine; lock (gate) mine = floated.ContainsKey(id);
                        if (!mine) continue;
                        string state = State(w);
                        // minimised: it would come back for that, so it tiles once it does; a real fullscreen one too
                        if (state == "minimized" || state == "fullscreen" && !Json.Bool(Json.Get(Json.Get(w, "state"), "maximized"), false)) { later = true; continue; }
                        lock (gate) floated.Remove(id);
                        changed = true;
                        if (state != "tiling" && GlazeIpc.Command("--id " + id + " set-tiling")) tiled++;
                    }
                }
                waiting = later;
                lock (gate) foreach (var id in floated.Keys.Where(k => !seen.Contains(k)).ToList()) { floated.Remove(id); changed = true; }   // closed windows
                if (changed || floatedNow > 0) SaveFloated();
                if (floatedNow + tiled > 0) log("floating workspaces: " + floatedNow + " windows floated, " + tiled + " tiled again");
            }
            catch (Exception e) { log(ErrorLog.Add("floating workspaces", e)); }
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
    // --toggle-workspaces (separate process): one per monitor, or ten again
    public static int ToggleNumber()
    {
        var s = HelperSettings.Load();
        s[HelperSettings.WorkspacesKey] = !HelperSettings.Workspaces(s);
        HelperSettings.Save(s);
        return 0;
    }

    public static bool One { get { return one; } }

    public static int ToggleAll()
    {
        var s = HelperSettings.Load();
        s[TilingKey] = !TilingOn(s);
        HelperSettings.Save(s);
        return 0;
    }
}
