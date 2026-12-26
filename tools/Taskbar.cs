// Taskbar: Windows' own taskbar, on every monitor. settings.json "taskbar" (Settings > Windows):
//   "hidden"     not there at all; Explorer keeps running, so the tray, notifications and Ctrl+Esc still work (what the installer sets)
//   "autohide"   slides in when the mouse touches the edge
//   "shown"      always there, windows keep clear of it
// Win+Ctrl+T (MadomakaseHelper --toggle-taskbar) switches between hidden and shown. Without the setting nothing is touched.
// Explorer shows its taskbars again now and then (it restarted, a monitor came back): hidden means hidden again at once.
// They are shown again when MadomakaseHelper ends normally. Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

static class Taskbar
{
    [StructLayout(LayoutKind.Sequential)] struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint callback, edge; public int l, t, r, b; public IntPtr lParam; }
    [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    const uint ABM_GETSTATE = 4, ABM_SETSTATE = 10;
    const int ABS_AUTOHIDE = 1, ABS_ALWAYSONTOP = 2, SW_HIDE = 0, SW_SHOWNA = 8;
    public const string Key = "taskbar";
    static readonly string[] Classes = { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };

    static Action<string> log = delegate { };
    static bool hidden;
    static string mode;

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        Application.ApplicationExit += delegate { if (hidden) Show(true); };
        try { NewDefault(); } catch (Exception e) { log(ErrorLog.Add("taskbar", e)); }
        LoadSettings();
    }

    // Up to 0.8.11 the installer set auto-hide, for everybody. Where it still is that, it gets the new default, once: whoever chooses
    // auto-hide after that keeps it. The one that comes back when the dock is switched off, too
    const string Moved = "taskbar_default";
    static void NewDefault()
    {
        var s = HelperSettings.Load();
        if (s.Count == 0 || HelperSettings.Flag(s, Moved, false)) return;
        if (Json.Get(s, Key) as string == "autohide") s[Key] = "hidden";
        var dock = Json.Obj(Json.Get(s, DockConfig.Key));
        if (dock != null && Json.Get(dock, "taskbar_before") as string == "autohide") { dock.Remove("taskbar_before"); s[DockConfig.Key] = dock; }
        s[Moved] = true;
        HelperSettings.Save(s);
    }

    // settings.json changed, or at start
    public static void LoadSettings()
    {
        string wanted;
        try { wanted = Json.Get(HelperSettings.Load(), Key) as string; } catch { return; }
        if (wanted == mode || wanted == null) return;
        mode = wanted;
        hidden = wanted == "hidden";
        // hidden: auto-hide as well, so that it keeps no room
        int state = wanted == "shown" ? ABS_ALWAYSONTOP : ABS_AUTOHIDE;
        var d = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)) };
        if ((SHAppBarMessage(ABM_GETSTATE, ref d).ToInt64() & ABS_AUTOHIDE) != (state & ABS_AUTOHIDE))
        {
            d.lParam = new IntPtr(state);
            SHAppBarMessage(ABM_SETSTATE, ref d);
        }
        Show(!hidden);
        log("taskbar: " + wanted);
    }

    // how much of the bottom of this monitor it takes, where it is always shown (Dock.cs)
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    public static int Room(System.Drawing.Rectangle monitor)
    {
        if (mode != "shown") return 0;
        foreach (var h in Windows())
        {
            RECT r;
            if (GetWindowRect(h, out r) && r.Left >= monitor.Left && r.Right <= monitor.Right && r.Bottom == monitor.Bottom && r.Right - r.Left > monitor.Width / 2 && r.Top > monitor.Top) return r.Bottom - r.Top;
        }
        return 0;
    }

    static void Show(bool show) { foreach (var h in Windows()) if (IsWindowVisible(h) != show) ShowWindowAsync(h, show ? SW_SHOWNA : SW_HIDE); }

    // a window was shown (window event)
    public static void OnShow(IntPtr h)
    {
        if (!hidden) return;
        var c = new StringBuilder(64);
        GetClassName(h, c, c.Capacity);
        if (Array.IndexOf(Classes, c.ToString()) >= 0 && Explorers(h)) ShowWindowAsync(h, SW_HIDE);
    }

    // Explorer's taskbars; the bar (YASB) has a window of the same class for the tray
    static IEnumerable<IntPtr> Windows()
    {
        foreach (var cls in Classes)
            for (IntPtr h = IntPtr.Zero; (h = FindWindowEx(IntPtr.Zero, h, cls, null)) != IntPtr.Zero; )
                if (Explorers(h)) yield return h;
    }

    static bool Explorers(IntPtr h)
    {
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase); } catch { return false; }
    }

    // --toggle-taskbar (separate process); the running helper applies it
    public static int Toggle()
    {
        var s = HelperSettings.Load();
        s[Key] = Json.Get(s, Key) as string == "hidden" ? "shown" : "hidden";
        HelperSettings.Save(s);
        return 0;
    }
}
