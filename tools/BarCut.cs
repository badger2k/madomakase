// BarCut: a bar that is as wide as its widgets (Settings > Bar > Width) has a window as wide as the screen all the same: YASB draws
// only the middle of it, but the rest takes the clicks. With a maximised window below it, its close button would do nothing while the
// bar is there. So the window is cut to what is seen of it.
//
// The bar says itself where that is: it writes it into the title of its window, "YasbBar <left> <width>" in pixels (BarConfig.LayoutQml),
// and Windows tells the helper of each new title. No timer; nothing at all while the bar has its full width.
//
// A bar that hides by itself (Settings > Bar > Hide by itself) goes when Windows tells it that the mouse has left it. If the mouse never
// was on it, it stays for good: it came out as the mouse touched the edge, and then the mouse jumped away (to another window, with
// "Mouse follows focus") or went down beside a short bar. So while such a bar is out, and only then, there is a look now and then where
// the mouse is, and the bar gets the message it is waiting for.
//
// What the mouse touches at the edge is a window of YASB, one pixel high. It is there in a game, too ("hide_on_fullscreen" does not
// change that), so on the monitor of a program in fullscreen it is cut to nothing for as long. And it is as wide as the screen, so above
// a short bar it is cut as the bar is: only there the mouse brings it out, not at the close button of a window beside it.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

static class BarCut
{
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr region, bool redraw);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint message, IntPtr w, IntPtr l);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

    const uint EVENT_OBJECT_NAMECHANGE = 0x800C;
    static readonly WinEventProc proc = delegate(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time) { if (obj == 0 && child == 0) Cut(h); };
    static Action<string> log = delegate { };
    static uint followed;                                        // the bar's process
    static IntPtr hooked;

    // On the UI thread, as OnShow: Windows sends the events to the thread that asked for them
    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        EnumWindows(delegate(IntPtr h, IntPtr l) { OnShow(h); return true; }, IntPtr.Zero);
        Fullscreen.Changed += delegate(bool game)
        {
            try
            {
                var back = edges.ToArray();
                edges.Clear();
                foreach (var h in back) { SetWindowRgn(h, IntPtr.Zero, true); Trim(h); }
                if (game) EnumWindows(delegate(IntPtr h, IntPtr l) { Edge(h); return true; }, IntPtr.Zero);
            }
            catch (Exception e) { log(ErrorLog.Add("bar in a game", e)); }
        };
    }

    static readonly List<IntPtr> edges = new List<IntPtr>();     // those cut to nothing now

    // a window of YASB at the edge that waits for the mouse
    static bool AtEdge(IntPtr h, out RECT r)
    {
        var s = new StringBuilder(64);
        return GetWindowRect(h, out r) && r.Bottom - r.Top <= 3 && r.Right - r.Left >= 200 && IsWindowVisible(h)
            && GetWindowText(h, s, s.Capacity) > 0 && s.ToString() == "yasb" && GetClassName(h, s, s.Capacity) > 0 && s.ToString().StartsWith("Qt", StringComparison.Ordinal);
    }

    // where the short bar of each monitor is, from left to right on the screen
    static readonly Dictionary<IntPtr, int[]> places = new Dictionary<IntPtr, int[]>();

    // only above the bar, where that is a short one
    static void Trim(IntPtr h)
    {
        RECT r;
        int[] bar;
        if (places.Count == 0 || edges.Contains(h) || !AtEdge(h, out r) || !places.TryGetValue(MonitorFromWindow(h, 2), out bar)) return;
        IntPtr region = CreateRectRgn(bar[0] - r.Left, 0, bar[1] - r.Left, r.Bottom - r.Top);
        if (SetWindowRgn(h, region, true) == 0) DeleteObject(region);
    }

    // on the monitor of the program in fullscreen: nowhere
    static void Edge(IntPtr h)
    {
        RECT r;
        if (!AtEdge(h, out r) || MonitorFromWindow(h, 2) != MonitorFromWindow(GetForegroundWindow(), 2)) return;
        IntPtr none = CreateRectRgn(0, 0, 0, 0);
        if (SetWindowRgn(h, none, true) == 0) DeleteObject(none); else if (!edges.Contains(h)) edges.Add(h);
    }

    static string Title(IntPtr h)
    {
        var s = new StringBuilder(64);
        if (GetWindowText(h, s, s.Capacity) == 0 || !s.ToString().StartsWith("YasbBar", StringComparison.Ordinal)) return null;
        string title = s.ToString();
        return GetClassName(h, s, s.Capacity) > 0 && s.ToString().StartsWith("Qt", StringComparison.Ordinal) ? title : null;
    }

    // for every window that appears
    public static void OnShow(IntPtr h)
    {
        try
        {
            if (Fullscreen.Now) Edge(h);                         // it came anew in the middle of a game
            Trim(h);
            if (Title(h) == null) return;
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            var layout = Json.ReadFile(HelperSettings.LayoutFile);
            bool fits = BarConfig.Fits(layout);
            if (BarConfig.Hides(layout)) Out(h, pid, BarConfig.Bottom(layout));
            if (hooked != IntPtr.Zero && (!fits || pid != followed)) { UnhookWinEvent(hooked); hooked = IntPtr.Zero; }
            if (!fits) { places.Clear(); return; }
            if (hooked == IntPtr.Zero) { followed = pid; hooked = SetWinEventHook(EVENT_OBJECT_NAMECHANGE, EVENT_OBJECT_NAMECHANGE, IntPtr.Zero, proc, pid, 0, 0); }
            Cut(h);
        }
        catch (Exception e) { log(ErrorLog.Add("bar width", e)); }
    }

    static void Cut(IntPtr h)
    {
        var m = Regex.Match(Title(h) ?? "", @"\AYasbBar (\d{1,5}) (\d{1,5})\z");
        RECT r;
        if (!m.Success || !GetWindowRect(h, out r)) return;
        int left = int.Parse(m.Groups[1].Value), width = int.Parse(m.Groups[2].Value);
        if (width < 1) return;
        IntPtr region = CreateRectRgn(left, 0, left + width, Math.Max(1, r.Bottom - r.Top));
        if (SetWindowRgn(h, region, true) == 0) DeleteObject(region);            // else it belongs to Windows now
        places[MonitorFromWindow(h, 2)] = new[] { r.Left + left, r.Left + left + width };
        EnumWindows(delegate(IntPtr e, IntPtr l) { Trim(e); return true; }, IntPtr.Zero);
    }

    // ---------------------------------------------------------------- back again
    sealed class Bar { public uint Pid; public bool Bottom; public int Away, Told; }
    static readonly Dictionary<IntPtr, Bar> bars = new Dictionary<IntPtr, Bar>();           // those that are out, one per monitor
    static System.Windows.Forms.Timer look;

    static void Out(IntPtr h, uint pid, bool bottom)
    {
        bars[h] = new Bar { Pid = pid, Bottom = bottom };
        if (look == null)
        {
            look = new System.Windows.Forms.Timer { Interval = 400 };
            look.Tick += delegate { try { Look(); } catch (Exception e) { log(ErrorLog.Add("bar hides", e)); } };
        }
        look.Start();
    }

    static void Look()
    {
        uint front;
        GetWindowThreadProcessId(GetForegroundWindow(), out front);
        var mouse = System.Windows.Forms.Cursor.Position;
        foreach (var h in new List<IntPtr>(bars.Keys))
        {
            var b = bars[h];
            RECT r;
            if (!IsWindowVisible(h) || !GetWindowRect(h, out r)) { bars.Remove(h); continue; }
            int left = r.Left, right = r.Right;
            var m = Regex.Match(Title(h) ?? "", @"\AYasbBar (\d{1,5}) (\d{1,5})\z");
            if (m.Success) { left += int.Parse(m.Groups[1].Value); right = left + int.Parse(m.Groups[2].Value); }
            bool on = mouse.Y >= r.Top && mouse.Y < r.Bottom && mouse.X >= left && mouse.X < right;
            // one of its popups is in use
            if (on || front == b.Pid) { b.Away = b.Told = 0; continue; }
            if (++b.Away < 3 || b.Told >= 5) continue;                       // it had its time to go by itself
            b.Away = 0; b.Told++;
            IntPtr corner = new IntPtr((left - r.Left + 2) | 2 << 16);       // no widget is there
            PostMessage(h, 0x200, IntPtr.Zero, corner);                      // WM_MOUSEMOVE, WM_MOUSELEAVE: it was here, and left
            PostMessage(h, 0x2A3, IntPtr.Zero, IntPtr.Zero);
        }
        if (bars.Count == 0) look.Stop();
    }
}
