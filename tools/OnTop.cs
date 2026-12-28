// OnTop: floating windows stay above the tiled ones. GlazeWM sees to that itself (config.yaml, "shown_on_top"), but loses it when
//   - a floating window is tiled again (Win+T, and every tiled window that is dragged): the others are put behind it while it is
//     still always on top, which makes them so, too, and then they cover the floating ones;
//   - a program with a dialog gets the focus: Windows takes the dialog down together with its window;
//   - a program switches it off for its own window.
// So it is looked at after each change in GlazeWM, and once more a moment later, as the programs move their windows themselves and
// in their own time. No timer runs otherwise, and nothing is touched that is right already.
// Not on workspaces without tiling (every window floats there, and the one in front has to be able to cover the others), and
// nothing is put above a window in fullscreen.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

static class OnTop
{
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

    // size and place stay, no focus, and without waiting for the program
    const uint Flags = 1 | 2 | 0x10 | 0x4000;
    static readonly IntPtr Top = new IntPtr(-1), NotTop = new IntPtr(-2);

    sealed class Room { public bool Tiles, Full; public IntPtr Front; public List<IntPtr> Floating = new List<IntPtr>(), Tiled = new List<IntPtr>(); }

    static Action<string> log = delegate { };
    static readonly object gate = new object();
    static List<Room> rooms = new List<Room>();                      // the workspaces on the screens
    static readonly HashSet<IntPtr> raised = new HashSet<IntPtr>();   // by us: GlazeWM does not take these down again
    static Timer again;

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        again = new Timer(delegate { try { if (!Fullscreen.Now) lock (gate) if (Look()) Frames.Again(); } catch (Exception e) { log(ErrorLog.Add("on top", e)); } }, null, Timeout.Infinite, Timeout.Infinite);
    }

    // after every change in GlazeWM, with what it answered to "query monitors" (any thread)
    public static void Update(List<object> monitors)
    {
        if (again == null || monitors.Count == 0) return;
        var now = new List<Room>();
        foreach (var ws in monitors.Select(m => MonitorLayout.Shown(m)).Where(w => w != null))
        {
            var r = new Room { Tiles = !FloatingWorkspaces.IsFloating(Json.Get(ws, "name") as string) };
            foreach (var w in GlazeIpc.Windows(ws))
            {
                var h = new IntPtr(Convert.ToInt64(Json.Get(w, "handle") ?? 0L));
                bool focus = Json.Bool(Json.Get(w, "hasFocus"), false);
                string state = Json.Get(Json.Get(w, "state"), "type") as string;
                if (state == "floating") r.Floating.Add(h);
                else if (state == "tiling") { r.Tiled.Add(h); if (focus) r.Front = h; }
                else if (state == "fullscreen" && focus) r.Full = true;
            }
            now.Add(r);
        }
        lock (gate)
        {
            rooms = now;
            Look();
            if (now.Any(r => r.Tiles && r.Floating.Count + r.Tiled.Count > 1)) again.Change(80, Timeout.Infinite);
        }
    }

    static bool Is(IntPtr h) { return (GetWindowLong(h, -20) & 8 /* WS_EX_TOPMOST */) != 0; }

    // returns whether something had to be put right
    static bool Look()
    {
        bool changed = false;
        raised.RemoveWhere(h => !IsWindow(h));
        foreach (var r in rooms)
        {
            if (!r.Tiles)
            {
                foreach (var h in r.Floating.Where(raised.Contains).ToList()) { raised.Remove(h); if (Is(h)) changed |= SetWindowPos(h, NotTop, 0, 0, 0, 0, Flags); }
                continue;
            }
            // first these: a window takes its dialogs along
            var wrong = r.Tiled.Where(Is).ToList();
            var behind = r.Front != IntPtr.Zero && !wrong.Contains(r.Front) ? r.Front : NotTop;
            foreach (var h in wrong) changed |= SetWindowPos(h, behind, 0, 0, 0, 0, Flags);
            int up = 0;
            if (!r.Full) foreach (var h in r.Floating.Where(h => !Is(h))) if (SetWindowPos(h, Top, 0, 0, 0, 0, Flags)) { raised.Add(h); up++; }
            changed |= up > 0;
            if (wrong.Count + up > 0) log("on top: " + up + " floating up, " + wrong.Count + " tiled down");
        }
        return changed;
    }
}
