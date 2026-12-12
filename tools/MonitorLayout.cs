// MonitorLayout: every monitor gets its own workspaces 1-10, however many monitors there are and whenever they
// come and go (laptop docked / undocked, a screen switched on later). Part of OmarchyHelper.
//
// GlazeWM only knows one list of workspaces. config.yaml names them 1-10, 11-20, ... 51-60 ("blocks" 0-5, labelled
// 1-10) and binds none of them to a monitor, because GlazeWM's monitor numbers shift when monitors are added or
// removed. Instead this keeps the blocks apart, at start and after every monitor_added / monitor_removed /
// monitor_updated event (debounced):
//   - a monitor's block is the block of the workspace it shows; the first monitor showing a block keeps it
//   - a monitor without a block of its own (new monitor, or GlazeWM gave it a workspace of another block) gets a
//     free block, its own position if free: it switches to an unused workspace of that block and the windows of
//     the workspace it showed move along
//   - windows of a block that no monitor shows any more (its monitor was unplugged; GlazeWM moved them to another
//     monitor) move to the same workspace number of the monitor they are on
//   - empty workspaces of another monitor's block that stay behind are closed (no workspace twice)
//   - when the monitors' positions, sizes or scaling changed, Zebar is restarted so every bar is drawn afresh
// The helper's workspace commands and the bar ask Block() which block a monitor has.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

static class MonitorLayout
{
    public const int PerMonitor = 10, Blocks = 6;

    static Action<string> log = delegate { };
    static Timer timer;
    static readonly object gate = new object();
    static int retries;

    public static void Start(Action<string> logger)
    {
        log = logger;
        timer = new Timer(delegate { Reconcile(); }, null, 1500, Timeout.Infinite);   // GlazeWM's start-up layout
    }

    // monitor events come in bursts (a dock connects several displays): act once it has settled
    public static void Changed()
    {
        retries = 0;
        if (timer != null) timer.Change(1500, Timeout.Infinite);
    }

    // workspace name -> block, or -1 for names outside 1..60
    public static int BlockOfName(string name)
    {
        int n;
        return int.TryParse(name, out n) && n >= 1 && n <= PerMonitor * Blocks ? (n - 1) / PerMonitor : -1;
    }

    public static object Shown(object monitor)
    {
        return Json.List(Json.Get(monitor, "children")).FirstOrDefault(ws => Json.Bool(Json.Get(ws, "isDisplayed"), false));
    }

    // the block of the workspace this monitor shows (its position if that says nothing)
    public static int Block(List<object> monitors, int index)
    {
        var shown = Shown(monitors[index]);
        int b = shown == null ? -1 : BlockOfName(Json.Get(shown, "name") as string);
        return b >= 0 ? b : Math.Min(index, Blocks - 1);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);

    static string layout;                                 // monitors' positions, sizes and scaling when last checked

    static void Reconcile()
    {
        lock (gate)
        {
            try
            {
                // A fullscreen game in front: its resolution change looks like a monitor change, and any focus
                // change or bar restart now would minimise it. Look again in 3 s (after the game, the resolution
                // is back and usually nothing is left to do).
                if (Fullscreen.Active)
                {
                    if (timer != null) timer.Change(3000, Timeout.Infinite);
                    return;
                }
                // the focus changes below make GlazeWM move the cursor (cursor_jump): put it back afterwards, if
                // the spot is still on a monitor
                POINT cursor;
                bool hadCursor = GetCursorPos(out cursor);
                bool moved = Run();
                if (moved && hadCursor && MonitorFromPoint(cursor, 0 /* MONITOR_DEFAULTTONULL */) != IntPtr.Zero) SetCursorPos(cursor.X, cursor.Y);

                // Zebar follows monitor changes by itself, but bars can end up misplaced or scaled wrong after
                // a resolution / scaling change or a dock: once the layout has settled, start it afresh
                string now = Layout(GlazeIpc.Monitors());
                if (now == null) return;
                if (layout != null && now != layout) RestartBar();
                layout = now;
            }
            catch (Exception e) { log("monitors: " + e.Message); }
        }
    }

    static string Layout(List<object> monitors)
    {
        if (monitors.Count == 0) return null;
        return string.Join(";", monitors.Select(m => string.Join(",", new[] { "x", "y", "width", "height", "scaleFactor" }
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

    static bool Run()                                     // returns whether it changed anything
    {
        var monitors = GlazeIpc.Monitors();
        if (monitors.Count == 0) return false;
        var active = new HashSet<string>(monitors.SelectMany(m => Json.List(Json.Get(m, "children")))
            .Select(ws => Json.Get(ws, "name") as string).Where(n => n != null));
        string focusedWindow = FocusedWindow(monitors);

        // 1. who keeps which block
        var block = new int[monitors.Count];
        var taken = new HashSet<int>();
        var need = new List<int>();
        for (int i = 0; i < monitors.Count; i++)
        {
            var shown = Shown(monitors[i]);
            int b = shown == null ? -1 : BlockOfName(Json.Get(shown, "name") as string);
            if (b >= 0 && taken.Add(b)) block[i] = b; else need.Add(i);
        }
        bool changed = false;
        foreach (int i in need)
        {
            int b = i < Blocks && !taken.Contains(i) ? i : Enumerable.Range(0, Blocks).Where(x => !taken.Contains(x)).DefaultIfEmpty(-1).First();
            if (b < 0) { log("monitors: more monitors than workspace blocks"); block[i] = -1; continue; }
            taken.Add(b);
            block[i] = b;
            string target = FreeName(b, active);
            if (target == null) continue;
            var shown = Shown(monitors[i]);
            var windows = shown == null ? new List<string>() : Windows(shown);
            log("monitors: monitor " + i + " gets workspaces " + (b * PerMonitor + 1) + "-" + (b * PerMonitor + PerMonitor)
                + (windows.Count > 0 ? ", " + windows.Count + " window(s) move along" : ""));
            // focus the monitor first: an unbound workspace opens on the focused monitor
            GlazeIpc.Command("focus --monitor " + i, "focus --workspace " + target);
            foreach (var w in windows) GlazeIpc.Command("--id " + w + " move --workspace " + target);
            active.Add(target);
            changed = true;
        }

        // 2. windows of blocks no monitor shows any more: to the same number on the monitor they are on
        if (changed) monitors = GlazeIpc.Monitors();
        var shownBlocks = new HashSet<int>(Enumerable.Range(0, monitors.Count).Select(i => Block(monitors, i)));
        for (int i = 0; i < monitors.Count; i++)
        {
            int own = Block(monitors, i);
            foreach (var ws in Json.List(Json.Get(monitors[i], "children")))
            {
                string name = Json.Get(ws, "name") as string;
                int b = BlockOfName(name);
                if (b < 0 || b == own || shownBlocks.Contains(b) || Json.Bool(Json.Get(ws, "isDisplayed"), false)) continue;
                var windows = Windows(ws);
                if (windows.Count == 0) continue;
                string target = (own * PerMonitor + (int.Parse(name) - 1) % PerMonitor + 1).ToString();
                // GlazeWM drops empty hidden workspaces one per focus change: if the target still sits on another
                // monitor, look again shortly
                if (Enumerable.Range(0, monitors.Count).Any(j => j != i && Json.List(Json.Get(monitors[j], "children")).Any(x => Json.Get(x, "name") as string == target)))
                {
                    if (retries < 3 && timer != null) { retries++; timer.Change(1000, Timeout.Infinite); continue; }
                    // still there after the retries: move them anyway (they land on that monitor's workspace of the
                    // same number) rather than leave them where no key reaches them
                }
                log("monitors: " + windows.Count + " window(s) of workspace " + name + " (monitor gone) -> " + target);
                GlazeIpc.Command("focus --monitor " + i);
                foreach (var w in windows) GlazeIpc.Command("--id " + w + " move --workspace " + target);
                changed = true;
            }
        }
        // 3. no workspace of another monitor's block stays behind empty (it would show up as a second "3" in
        //    Win+Tab and mark a workspace on the bar as open). GlazeWM has no command for closing a workspace; every
        //    switch closes one empty hidden one, so: show the leftover for a moment and go back.
        for (int round = 0; round < 12; round++)
        {
            if (changed || round > 0) monitors = GlazeIpc.Monitors();
            string leftover = null, back = null;
            for (int i = 0; i < monitors.Count && leftover == null; i++)
            {
                int own = Block(monitors, i);
                var shown = Shown(monitors[i]);
                foreach (var ws in Json.List(Json.Get(monitors[i], "children")))
                {
                    string name = Json.Get(ws, "name") as string;
                    int b = BlockOfName(name);
                    if (b < 0 || b == own || Json.Bool(Json.Get(ws, "isDisplayed"), false) || Windows(ws).Count > 0) continue;
                    leftover = name;
                    back = shown == null ? null : Json.Get(shown, "name") as string;
                    break;
                }
            }
            if (leftover == null || back == null) break;
            log("monitors: closing the empty leftover workspace " + leftover);
            GlazeIpc.Command("focus --workspace " + leftover, "focus --workspace " + back);
            changed = true;
        }

        if (changed && focusedWindow != null) GlazeIpc.Command("focus --container-id " + focusedWindow);
        return changed;
    }

    // first workspace of the block that is not open anywhere
    static string FreeName(int b, HashSet<string> active)
    {
        for (int n = 1; n <= PerMonitor; n++)
        {
            string name = (b * PerMonitor + n).ToString();
            if (!active.Contains(name)) return name;
        }
        return null;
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
