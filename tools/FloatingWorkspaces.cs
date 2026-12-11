// FloatingWorkspaces: workspaces where GlazeWM does not tile. GlazeWM has no such option, so OmarchyHelper floats
// the windows there itself: new windows that open on such a workspace, windows moved onto one, and the windows
// already on it when it is switched on. Switching it off tiles again the windows this made float (windows a rule
// or Win+T floated stay floating). Stored in settings.json "floating_workspaces" (GlazeWM workspace names, so
// "13" = workspace 3 of the second monitor); Win+Shift+T (OmarchyHelper --toggle-workspace-tiling) and
// Settings > Windows change it. The list also goes to floating-workspaces.json of the widget pack for the bar.
// Part of OmarchyHelper.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

static class FloatingWorkspaces
{
    static readonly object gate = new object();
    static HashSet<string> names = new HashSet<string>();
    static readonly Dictionary<string, string> floated = new Dictionary<string, string>();   // window id -> workspace
    static Action<string> log = delegate { };
    static bool started;

    public const string Key = "floating_workspaces";

    public static HashSet<string> Read(Dictionary<string, object> settings)
    {
        return new HashSet<string>(Json.List(Json.Get(settings, Key)).Select(x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture)).Where(x => !string.IsNullOrEmpty(x)));
    }

    public static void Start(Action<string> logger)
    {
        log = logger;
        lock (gate) names = Read(HelperSettings.Load());
        started = true;
        WritePackFile();
        var now = names.ToList();
        if (now.Count > 0) ThreadPool.QueueUserWorkItem(delegate { Apply(now, new List<string>()); });
    }

    // settings.json changed (OmarchyHelper watches it)
    public static void LoadSettings()
    {
        if (!started) return;
        HashSet<string> now;
        try { now = Read(HelperSettings.Load()); } catch { return; }
        List<string> added, removed;
        lock (gate)
        {
            added = now.Where(n => !names.Contains(n)).ToList();
            removed = names.Where(n => !now.Contains(n)).ToList();
            names = now;
        }
        if (added.Count == 0 && removed.Count == 0) return;
        WritePackFile();
        ThreadPool.QueueUserWorkItem(delegate { Apply(added, removed); });
    }

    // A window was opened or moved: float it if it is now on a floating workspace.
    public static void Check(string windowId)
    {
        lock (gate) if (names.Count == 0) return;
        foreach (var ws in Workspaces())
        {
            var w = FindWindow(ws, windowId);
            if (w == null) continue;
            string name = Json.Get(ws, "name") as string;
            bool floating; lock (gate) floating = names.Contains(name);
            if (floating && State(w) == "tiling") Float(windowId, name);
            return;
        }
    }

    static void Apply(List<string> added, List<string> removed)
    {
        try
        {
            foreach (var ws in Workspaces())
            {
                string name = Json.Get(ws, "name") as string;
                if (added.Contains(name))
                    foreach (var w in Windows(ws)) if (State(w) == "tiling") Float(Json.Get(w, "id") as string, name);
                if (removed.Contains(name))
                    foreach (var w in Windows(ws))
                    {
                        string id = Json.Get(w, "id") as string;
                        bool mine; lock (gate) mine = floated.ContainsKey(id);
                        if (!mine) continue;
                        lock (gate) floated.Remove(id);
                        if (State(w) == "floating") GlazeIpc.Command("--id " + id + " set-tiling");
                    }
            }
            foreach (var n in added) log("workspace " + n + ": tiling off");
            foreach (var n in removed) log("workspace " + n + ": tiling on");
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

    static void WritePackFile()
    {
        try
        {
            if (!Directory.Exists(HelperSettings.ZebarPack)) return;
            List<string> list; lock (gate) list = names.OrderBy(n => n.Length).ThenBy(n => n).ToList();
            string json = "{\"names\":[" + string.Join(",", list.Select(n => "\"" + n.Replace("\\", "").Replace("\"", "") + "\"")) + "]}";
            File.WriteAllText(Path.Combine(HelperSettings.ZebarPack, "floating-workspaces.json"), json, new UTF8Encoding(false));
        }
        catch (Exception e) { log("floating workspaces: " + e.Message); }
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
}
