// MonitorLayout: every monitor has its own workspaces 1-10, at all times, however monitors come and go.
// Part of OmarchyHelper.
//
// GlazeWM only knows one list of workspaces. config.yaml names them 1-10, 11-20, ... 51-60 ("blocks" 0-5, labelled
// 1-10) and binds none of them to a monitor (GlazeWM's monitor numbers shift when monitors are added or removed).
// The rules:
//   1. Every physical monitor owns one block, remembered by its device path in monitors.json (next to
//      settings.json). The first time, blocks go out left to right; a monitor that comes back gets its block back.
//   2. A monitor only holds workspaces of its own block. A workspace of another block on it (GlazeWM moved it there
//      when a monitor was unplugged, gave a new monitor one, or a workspace was moved across with Win+Alt+arrows)
//      is folded in: its windows move to the same number of this monitor's block, where they are, and the foreign
//      workspace closes. So no number ever exists twice and no window is out of reach.
//   3. Unplugged: GlazeWM moves the windows to another monitor, rule 2 files them under its numbers.
//      Plugged in: the new monitor shows its own workspace 1, empty; no window moves there by itself.
// Applied at start, when GlazeWM (re)connects, after every monitor event (settled for 1.5 s) and every 10 s as a
// safety net (one query when nothing is wrong). Never while a fullscreen game is in front (see Fullscreen.cs).
// When the monitors' positions, sizes or scaling changed, Zebar is restarted so every bar is drawn afresh.
// The helper's workspace keys ask Block() which block a monitor has; the bar and Settings use the block of the
// workspace a monitor shows, which rule 2 keeps right.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

static class MonitorLayout
{
    public const int PerMonitor = 10, Blocks = 6;
    const int SettleMs = 1500, SafetyMs = 10000;

    static Action<string> log = delegate { };
    static Timer timer;
    static readonly object gate = new object();
    static string layout;                                 // monitors' positions, sizes and scaling when last checked

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);

    public static void Start(Action<string> logger)
    {
        log = logger;
        timer = new Timer(delegate { Reconcile(); }, null, SettleMs, Timeout.Infinite);
    }

    // monitor events come in bursts (a dock connects several displays): act once it has settled
    public static void Changed()
    {
        if (timer != null) timer.Change(SettleMs, Timeout.Infinite);
    }

    // workspace name -> block, or -1 for names outside 1..60
    public static int BlockOfName(string name)
    {
        int n;
        return int.TryParse(name, out n) && n >= 1 && n <= PerMonitor * Blocks ? (n - 1) / PerMonitor : -1;
    }

    // workspace name -> its number 1-10 within its block
    static int NumberOfName(string name) { return (int.Parse(name) - 1) % PerMonitor + 1; }

    static string NameOf(int block, int number) { return (block * PerMonitor + number).ToString(); }

    public static object Shown(object monitor)
    {
        return Json.List(Json.Get(monitor, "children")).FirstOrDefault(ws => Json.Bool(Json.Get(ws, "isDisplayed"), false));
    }

    // The block of monitor `index` (GlazeWM's order, as "query monitors" lists them). Read-only: also used by the
    // helper's separate --workspace processes.
    public static int Block(List<object> monitors, int index)
    {
        bool dirty;
        var blocks = Assign(monitors, Load(), out dirty);
        if (index >= 0 && index < blocks.Length && blocks[index] >= 0) return blocks[index];
        var shown = Shown(monitors[index]);
        int b = shown == null ? -1 : BlockOfName(Json.Get(shown, "name") as string);
        return b >= 0 ? b : Math.Min(index, Blocks - 1);
    }

    // ---------------------------------------------------------------- which monitor owns which block
    static string FilePath { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "monitors.json"); } }

    static string Key(object monitor)
    {
        foreach (var k in new[] { "devicePath", "hardwareId", "deviceName" })
        {
            var v = Json.Get(monitor, k) as string;
            if (!string.IsNullOrEmpty(v)) return v;
        }
        return null;
    }

    static Dictionary<string, int> Load()
    {
        var map = new Dictionary<string, int>();
        try
        {
            if (File.Exists(FilePath))
                foreach (var kv in Json.ReadFile(FilePath) ?? new Dictionary<string, object>())
                {
                    int b = Json.Int(kv.Value, -1);
                    if (b >= 0 && b < Blocks) map[kv.Key] = b;
                }
        }
        catch { }
        return map;
    }

    static void Save(Dictionary<string, int> map)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            Json.WriteFile(FilePath, map.ToDictionary(kv => kv.Key, kv => (object)kv.Value));
        }
        catch (Exception e) { log("monitors: could not save monitors.json: " + e.Message); }
    }

    // index -> block (-1: more monitors than blocks). Remembered blocks first; new monitors, left to right, get the
    // lowest block no connected monitor uses, preferably one no other known monitor owns.
    static int[] Assign(List<object> monitors, Dictionary<string, int> map, out bool dirty)
    {
        dirty = false;
        var blocks = Enumerable.Repeat(-1, monitors.Count).ToArray();
        var order = Enumerable.Range(0, monitors.Count)
            .OrderBy(i => Json.Int(Json.Get(monitors[i], "x"), 0)).ThenBy(i => Json.Int(Json.Get(monitors[i], "y"), 0)).ToList();
        var used = new HashSet<int>();
        foreach (int i in order)
        {
            string key = Key(monitors[i]);
            int b;
            if (key != null && map.TryGetValue(key, out b) && used.Add(b)) blocks[i] = b;
        }
        foreach (int i in order)
        {
            if (blocks[i] >= 0) continue;
            var reserved = new HashSet<int>(map.Values);
            int b = Enumerable.Range(0, Blocks).Where(x => !used.Contains(x) && !reserved.Contains(x)).DefaultIfEmpty(-1).First();
            if (b < 0) b = Enumerable.Range(0, Blocks).Where(x => !used.Contains(x)).DefaultIfEmpty(-1).First();
            if (b < 0) continue;
            used.Add(b);
            blocks[i] = b;
            string key = Key(monitors[i]);
            if (key != null)
            {
                // a block handed to this monitor is no longer another (unplugged) monitor's
                foreach (var other in map.Where(kv => kv.Value == b).Select(kv => kv.Key).ToList()) map.Remove(other);
                map[key] = b;
                dirty = true;
            }
        }
        return blocks;
    }

    // ---------------------------------------------------------------- applying the rules
    static void Reconcile()
    {
        lock (gate)
        {
            try
            {
                // A fullscreen game in front: its resolution change looks like a monitor change, and any focus
                // change or bar restart now would minimise it. Look again shortly.
                if (Fullscreen.Active) { if (timer != null) timer.Change(3000, Timeout.Infinite); return; }

                // the focus changes below make GlazeWM move the cursor (cursor_jump): put it back afterwards, if
                // the spot is still on a monitor
                POINT cursor;
                bool hadCursor = GetCursorPos(out cursor);
                bool moved = Run();
                if (moved && hadCursor && MonitorFromPoint(cursor, 0 /* MONITOR_DEFAULTTONULL */) != IntPtr.Zero) SetCursorPos(cursor.X, cursor.Y);

                // Zebar follows monitor changes by itself, but bars can end up misplaced or scaled wrong after a
                // resolution / scaling change or a dock: once the layout has settled, start it afresh
                string now = Layout(GlazeIpc.Monitors());
                if (now != null)
                {
                    if (layout != null && now != layout) RestartBar();
                    layout = now;
                }
            }
            catch (Exception e) { log("monitors: " + e.Message); }
            finally { if (timer != null) timer.Change(SafetyMs, Timeout.Infinite); }
        }
    }

    // Returns whether it changed anything.
    static bool Run()
    {
        bool changed = false;
        string focusedWindow = null;
        for (int pass = 0; pass < 8; pass++)
        {
            var monitors = GlazeIpc.Monitors();
            if (monitors.Count == 0) return changed;
            if (pass == 0) focusedWindow = FocusedWindow(monitors);
            var map = Load();
            bool dirty;
            var blocks = Assign(monitors, map, out dirty);
            if (dirty) { Save(map); LogBlocks(monitors, blocks); }

            if (!Step(monitors, blocks, false) && !Step(monitors, blocks, true)) break;
            changed = true;
        }
        if (changed && focusedWindow != null) GlazeIpc.Command("focus --container-id " + focusedWindow);
        return changed;
    }

    // One step towards the rules; returns whether it did something (then the caller looks again). crosswise: the
    // target number is open on another monitor that waits for this one (A holds B's "13", B holds A's "3"): use a
    // free number of the own block instead.
    static bool Step(List<object> monitors, int[] blocks, bool crosswise)
    {
        // where each workspace is: name -> monitor index
        var where = new Dictionary<string, int>();
        for (int i = 0; i < monitors.Count; i++)
            foreach (var ws in Json.List(Json.Get(monitors[i], "children")))
            {
                var n = Json.Get(ws, "name") as string;
                if (n != null) where[n] = i;
            }

        for (int i = 0; i < monitors.Count; i++)
        {
            int own = blocks[i];
            if (own < 0) continue;
            var shown = Shown(monitors[i]);
            string shownName = shown == null ? null : Json.Get(shown, "name") as string;

            foreach (var ws in Json.List(Json.Get(monitors[i], "children")))
            {
                string name = Json.Get(ws, "name") as string;
                int b = BlockOfName(name);
                if (b < 0 || b == own) continue;
                string target = NameOf(own, NumberOfName(name));
                var windows = Windows(ws);
                int at;
                if (where.TryGetValue(target, out at) && at != i && windows.Count > 0)
                {
                    if (!crosswise) continue;                                  // the other monitor folds that one first
                    target = Enumerable.Range(1, PerMonitor).Select(k => NameOf(own, k)).FirstOrDefault(n => !where.ContainsKey(n));
                    if (target == null) continue;
                }
                bool isShown = name == shownName;
                if (windows.Count > 0)
                {
                    log("monitors: workspace " + name + " is on the monitor of " + NameOf(own, 1) + "-" + NameOf(own, PerMonitor)
                        + ": " + windows.Count + " window(s) -> " + target);
                    // an unbound workspace opens on the focused monitor: focus this one first
                    GlazeIpc.Command("focus --monitor " + i);
                    foreach (var w in windows) GlazeIpc.Command("--id " + w + " move --workspace " + target);
                    if (isShown) GlazeIpc.Command("focus --workspace " + target);
                    return true;
                }
                if (isShown)
                {
                    // empty, e.g. what GlazeWM gave a new monitor: show this monitor's own workspace instead
                    string show = OwnShowable(monitors[i], own, where, i);
                    log("monitors: monitor " + i + " showed workspace " + name + " of another monitor, now " + show);
                    GlazeIpc.Command("focus --monitor " + i, "focus --workspace " + show);
                    return true;
                }
                // empty and hidden: GlazeWM closes one empty hidden workspace on every switch, so switch to it and back
                if (shownName != null && BlockOfName(shownName) == own)
                {
                    log("monitors: closing the empty workspace " + name);
                    GlazeIpc.Command("focus --workspace " + name, "focus --workspace " + shownName);
                    return true;
                }
            }
        }
        return false;
    }

    // a workspace of the block to show on monitor i: an open one of its own, else the first that is not open
    static string OwnShowable(object monitor, int own, Dictionary<string, int> where, int i)
    {
        foreach (var ws in Json.List(Json.Get(monitor, "children")))
        {
            string n = Json.Get(ws, "name") as string;
            if (BlockOfName(n) == own) return n;
        }
        for (int k = 1; k <= PerMonitor; k++)
        {
            string n = NameOf(own, k);
            if (!where.ContainsKey(n)) return n;
        }
        return NameOf(own, 1);
    }

    static void LogBlocks(List<object> monitors, int[] blocks)
    {
        for (int i = 0; i < monitors.Count; i++)
            log("monitors: " + (Json.Get(monitors[i], "hardwareId") as string ?? "monitor " + i) + " owns workspaces "
                + (blocks[i] < 0 ? "none (more monitors than blocks)" : NameOf(blocks[i], 1) + "-" + NameOf(blocks[i], PerMonitor)));
    }

    static string Layout(List<object> monitors)
    {
        if (monitors.Count == 0) return null;
        return string.Join(";", monitors.Select(m => (Key(m) ?? "") + "," + string.Join(",", new[] { "x", "y", "width", "height", "scaleFactor" }
            .Select(k => Convert.ToString(Json.Get(m, k), System.Globalization.CultureInfo.InvariantCulture)))).OrderBy(s => s, StringComparer.Ordinal));
    }

    // Zebar has no restart command: end it and start it again (GlazeWM's shutdown_commands end it the same way).
    static void RestartBar()
    {
        string exe = null;
        var running = System.Diagnostics.Process.GetProcessesByName("zebar");
        if (running.Length == 0) return;                  // not running: nothing to refresh
        WorkArea.KeepThroughRestart();                    // tiling off: the bar's reserved space stays meanwhile
        foreach (var p in running)
        {
            try { if (exe == null) exe = p.MainModule.FileName; } catch { }
            try { p.Kill(); p.WaitForExit(3000); } catch { }
            p.Dispose();
        }
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo(exe ?? "zebar") { UseShellExecute = exe == null };
            System.Diagnostics.Process.Start(psi);
            log("monitors: layout changed, bar restarted");
        }
        catch (Exception e) { log("monitors: could not start the bar again: " + e.Message); }
    }

    static List<string> Windows(object container)
    {
        var list = new List<string>();
        foreach (var c in Json.List(Json.Get(container, "children")))
        {
            if (Json.Get(c, "type") as string == "window") { var id = Json.Get(c, "id") as string; if (id != null) list.Add(id); }
            else list.AddRange(Windows(c));
        }
        return list;
    }

    static string FocusedWindow(List<object> monitors)
    {
        foreach (var m in monitors)
            foreach (var ws in Json.List(Json.Get(m, "children")))
            {
                var id = Focused(ws);
                if (id != null) return id;
            }
        return null;
    }

    static string Focused(object container)
    {
        foreach (var c in Json.List(Json.Get(container, "children")))
        {
            if (Json.Get(c, "type") as string == "window" && Json.Bool(Json.Get(c, "hasFocus"), false)) return Json.Get(c, "id") as string;
            var inner = Focused(c);
            if (inner != null) return inner;
        }
        return null;
    }
}
