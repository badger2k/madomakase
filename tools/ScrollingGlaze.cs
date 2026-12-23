// ScrollingGlaze: GlazeWM's side of the Scrolling layout (see Scroller.cs). For GlazeWM the windows are tiled side by
// side on the workspace as ever, so the order, the focus and all its shortcuts stay its own; it does not mind where a
// tiled window really is. Scroller puts them in their places after every change of the windows, the order or the focus,
// and again when GlazeWM has drawn its own columns (a window opened or closed, another workspace, gaps changed).
// Which workspaces: layout "scrolling" in settings.json (see Layouts.cs); one column instead of two (Win+Ctrl+F):
// "scroll_single". Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

static class ScrollingGlaze
{
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B, WINEVENT_SKIPOWNPROCESS = 2;
    const int OBJID_WINDOW = 0, OBJID_CURSOR = -9;
    public const string Layout = "scrolling", SingleKey = "scroll_single";

    static Action<string> log = delegate { };
    static SynchronizationContext ui;
    static Timer timer;
    static readonly object gate = new object();
    static Dictionary<string, object> settings = new Dictionary<string, object>();
    static readonly WinEventProc onMove = OnMove;             // kept alive
    static IntPtr hook;
    static volatile bool any;

    // on the UI thread
    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        ui = SynchronizationContext.Current;
        Scroller.Settle = 15;                                 // GlazeWM draws its columns first: put right at once
        Scroller.CursorFollows = delegate { return MouseRules.Jumps && MouseRules.Asked; };
        Scroller.FocusWindow = h => SetForegroundWindow(h);
        Scroller.Start(logger);
        timer = new Timer(delegate { Update(); }, null, Timeout.Infinite, Timeout.Infinite);
        Fullscreen.Changed += delegate { Watch(); if (!Fullscreen.Now) Changed(); };
        LoadSettings();
    }

    public static void LoadSettings() { if (timer != null) Use(HelperSettings.Load()); }
    public static void Use(Dictionary<string, object> s) { lock (gate) settings = s; Changed(); }

    // anything changed in GlazeWM: windows, order, focus, workspace
    public static void Changed() { if (timer != null) timer.Change(8, Timeout.Infinite); }

    public static bool On(Dictionary<string, object> s, string workspace)
    {
        return LayoutNames.Of(s, workspace) == Layout && FloatingWorkspaces.TilingOn(s)
            && !Json.List(Json.Get(s, "floating_workspaces")).Any(x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture) == workspace);
    }

    static int waited;
    static List<ScrollView> last = new List<ScrollView>();

    static void Update()
    {
        if (Fullscreen.Active) return;
        // GlazeWM's layout first, then Scrolling, once; but workspaces that no longer scroll are let go at once
        if (Layouts.Busy && waited < 30)
        {
            if (waited++ == 0)
                lock (gate)
                    if (last.Any(v => !On(settings, v.Key))) { last = last.Where(v => On(settings, v.Key)).ToList(); Scroller.Show(last); }
            timer.Change(15, Timeout.Infinite);
            return;
        }
        waited = 0;
        lock (gate)
        {
            try
            {
                var views = new List<ScrollView>();
                if (LayoutNames.Uses(settings, Layout))
                {
                    var single = new HashSet<string>(Json.List(Json.Get(settings, SingleKey)).OfType<string>());
                    foreach (var m in GlazeIpc.Monitors())
                        foreach (var ws in Json.List(Json.Get(m, "children")))
                        {
                            string name = Json.Get(ws, "name") as string;
                            if (name != null && On(settings, name)) { var v = View(m, ws, name, single.Contains(name)); if (v.Windows.Count > 0) views.Add(v); }
                        }
                }
                any = views.Count > 0;
                ui.Post(delegate { Watch(); }, null);
                last = views;
                Scroller.Show(views);
            }
            catch (Exception e) { log("scrolling: " + e.Message); }
        }
    }

    static ScrollView View(object monitor, object workspace, string name, bool single)
    {
        double scale = Json.Num(Json.Get(monitor, "scaleFactor"), 1);
        Func<string, int, int> gap = (key, fallback) => (int)Math.Round(Gap(key, fallback) * scale);
        var screen = new Rectangle(Json.Int(Json.Get(monitor, "x"), 0), Json.Int(Json.Get(monitor, "y"), 0), Json.Int(Json.Get(monitor, "width"), 0), Json.Int(Json.Get(monitor, "height"), 0));
        var shown = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => s.Bounds == screen);
        var work = shown == null ? screen : shown.WorkingArea;                          // without Windows' taskbar
        int outer = gap("outer_gap", 8), top = gap("outer_gap_top", 38), bottom = gap("outer_gap_bottom", 8);
        var windows = Layouts.Leaves(workspace).ToList();
        // the window with the focus, else the one focused last on this workspace
        var order = windows.Where(w => Json.Bool(Json.Get(w, "hasFocus"), false)).Select(w => Json.Get(w, "id") as string).Concat(Focused(workspace)).ToList();
        string focus = order.FirstOrDefault(id => windows.Any(w => Json.Get(w, "id") as string == id));
        return new ScrollView
        {
            Key = name, Monitor = screen, Area = Rectangle.FromLTRB(work.Left, work.Top + top - outer, work.Right, work.Bottom - bottom + outer),
            Outer = outer, Inner = gap("inner_gap", 8), Columns = single ? 1 : 2,
            Windows = windows.Select(w => new IntPtr(Convert.ToInt64(Json.Get(w, "handle") ?? 0L))).ToList(),
            Focus = Math.Max(0, windows.FindIndex(w => Json.Get(w, "id") as string == focus)),
            Shown = Json.Bool(Json.Get(workspace, "isDisplayed"), false), Active = Json.Bool(Json.Get(workspace, "hasFocus"), false) || windows.Any(w => Json.Bool(Json.Get(w, "hasFocus"), false))
        };
    }

    // ids of the windows, last focused first
    static IEnumerable<string> Focused(object container)
    {
        var children = Json.List(Json.Get(container, "children"));
        foreach (var id in Json.List(Json.Get(container, "childFocusOrder")).OfType<string>())
        {
            var c = children.FirstOrDefault(x => Json.Get(x, "id") as string == id);
            if (c == null) continue;
            if (Json.Get(c, "type") as string == "window") yield return id;
            else foreach (var inner in Focused(c)) yield return inner;
        }
    }

    // values of config.yaml on the lines marked "# omarchy:<name>" ("8px", true), read when it changes
    static readonly Dictionary<string, int> gaps = new Dictionary<string, int>();
    static DateTime readAt;

    static int Gap(string name, int fallback)
    {
        lock (gaps)
        {
            try
            {
                var at = File.GetLastWriteTimeUtc(HelperSettings.GlazeConfig);
                if (at != readAt)
                {
                    gaps.Clear();
                    foreach (Match m in Regex.Matches(File.ReadAllText(HelperSettings.GlazeConfig), @"(?m):\s*""?(\d+|true|false)(?:px)?""?\s*#\s*omarchy:(\w+)\s*$"))
                        gaps[m.Groups[2].Value] = m.Groups[1].Value == "true" ? 1 : m.Groups[1].Value == "false" ? 0 : int.Parse(m.Groups[1].Value);
                    readAt = at;
                }
            }
            catch { }
            int v;
            return gaps.TryGetValue(name, out v) ? v : name == "outer_gap_bottom" && gaps.TryGetValue("outer_gap", out v) ? v : fallback;
        }
    }

    // window and mouse moves are only watched while something scrolls and no game is in front (UI thread)
    static void Watch()
    {
        bool on = any && !Fullscreen.Now;
        if (on && hook == IntPtr.Zero) hook = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, onMove, 0, 0, WINEVENT_SKIPOWNPROCESS);
        else if (!on && hook != IntPtr.Zero) { UnhookWinEvent(hook); hook = IntPtr.Zero; }
    }

    static void OnMove(IntPtr h, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject == OBJID_CURSOR) Scroller.CursorMoved();
        else if (idObject == OBJID_WINDOW && idChild == 0 && hwnd != IntPtr.Zero && Scroller.OnWindowEvent(hwnd)) Changed();   // GlazeWM drew it: maybe something else changed too
    }

    // --single (Win+Ctrl+F, separate process): one column instead of two; in the other layouts GlazeWM's maximise
    public static int ToggleSingle(string workspace)
    {
        var s = HelperSettings.Load();
        if (workspace == null || !On(s, workspace)) return GlazeIpc.Command("toggle-fullscreen --maximized") ? 0 : 1;
        var list = Json.List(Json.Get(s, SingleKey)).OfType<string>().ToList();
        if (!list.Remove(workspace)) list.Add(workspace);
        s[SingleKey] = list.Cast<object>().ToList();
        HelperSettings.Save(s);
        return 0;
    }
}
