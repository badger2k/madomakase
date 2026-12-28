// Dock: a small dock at the bottom of the screen for programs, files, commands and madomakase's own shortcuts, with the open
// programs beside them. Settings > Dock; what is in it and how it behaves: DockConfig.cs. Off, nothing of this runs.
//
// It is a window of its own per monitor, always on top and never active. Three ways:
//   dodge       there until a window would lie under it. Where windows tile that is as good as always, so there it mostly comes with
//               the mouse; on an empty workspace and with floating windows it stays
//   always      windows leave room: tiled ones by GlazeWM's gap (DockConfig.KeepGap), the others by WorkArea.cs
//   autohide    only with the mouse
// The mouse at the bottom edge brings it: the lowest row of pixels is a window of ours, so nobody has to ask where the mouse is.
// A window in fullscreen on a monitor (a game, also a borderless one, a video) takes it away there, with that row.
//
// It looks again after events only: GlazeWM's, windows that come, go, are moved in front, and the once-a-second look of Fullscreen.cs
// every few seconds. Timers run while it moves and while the mouse holds it.
// Everything here runs on the UI thread, except Update. Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

static partial class Dock
{
    delegate bool EnumProc(IntPtr h, IntPtr l);
    delegate bool MonitorProc(IntPtr monitor, IntPtr dc, ref RECT rect, IntPtr data);
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetProp(IntPtr h, string name, IntPtr value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr h, string name);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TRACK t);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT at, ref SIZE size, IntPtr src, ref POINT from, uint key, ref BLEND blend, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, IntPtr bits, ref BITMAPINFO info, uint usage);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, uint flags, StringBuilder s, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder id);
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] struct TRACK { public int cbSize; public uint dwFlags; public IntPtr hwnd; public uint dwHoverTime; }
    [StructLayout(LayoutKind.Sequential)] struct BITMAPINFO { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPels, biYPels, biClrUsed, biClrImportant, colours; }
    [StructLayout(LayoutKind.Sequential)] struct PROPERTYKEY { public Guid Id; public int Pid; }
    [StructLayout(LayoutKind.Explicit, Size = 24)] struct PROPVARIANT { [FieldOffset(0)] public short Type; [FieldOffset(8)] public IntPtr Text; }
    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetAt(int i, out PROPERTYKEY key); [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT v); }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap); }
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { void BindToHandler(); void GetParent(); [PreserveSig] int GetDisplayName(int form, out IntPtr name); }

    const uint SWP_STAY = 1 | 2 | 0x10;                                          // no size, no move, no activation
    const int WS_EX_TOPMOST = 8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
    const uint EVENT_OBJECT_SHOW = 0x8002;

    static Action<string> log = delegate { };
    static SynchronizationContext ui;
    static bool on, running, all;
    static string mode = "dodge", width = "fit";
    static int size = 32, gap = 8, spacing = 10, radius, barBelow, taskbar, through;
    static bool left, search;
    static List<DockConfig.Item> pins = new List<DockConfig.Item>();
    static List<Strip> strips = new List<Strip>();
    static readonly List<IntPtr> hooks = new List<IntPtr>();
    static readonly WinEventProc proc = delegate(IntPtr hook, uint ev, IntPtr h, int o, int c, uint t, uint ms) { if (o == 0 && c == 0) Soon(60); };       // keep the delegate alive
    static FileWatch palette, layout;
    static Timer soon, moving, holding, dwell;
    static Color back, line, dim, text, accent;
    static Sheet tip;
    static DockMenu menu;
    static int seconds;
    static RECT place;                                                           // of the window in front
    static bool anew;                                                            // the monitors may have changed

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        ui = SynchronizationContext.Current;
        soon = new Timer();
        soon.Tick += delegate { soon.Stop(); Safe(Look); };
        moving = new Timer { Interval = 15 };
        moving.Tick += delegate { Safe(Move); };
        holding = new Timer { Interval = 150 };
        holding.Tick += delegate { Safe(Hold); };
        dwell = new Timer { Interval = 100 };
        dwell.Tick += delegate { dwell.Stop(); Safe(delegate { Reach((Strip)dwell.Tag); }); };
        Fullscreen.Changed += delegate { Soon(1); };
        Fullscreen.Second += delegate { if (on && mode != "autohide" && ++seconds % 4 == 0) Soon(1); };
        // it is said also for what moves inside of a window: only when the one in front has another place
        WorkArea.Moved += delegate { RECT r; if (on && GetWindowRect(GetForegroundWindow(), out r) && !r.Equals(place)) { place = r; Soon(60); } };
        Application.ApplicationExit += delegate { if (on) Clear(); };
        LoadSettings();
    }

    static void Safe(Action what) { try { what(); } catch (Exception e) { log(ErrorLog.Add("dock", e)); } }

    static string asBar;                                         // null: not looked yet

    // settings.json changed, or at start
    public static void LoadSettings()
    {
        if (ui == null) return;
        var s = HelperSettings.Load();
        WorkArea.DockRoom = DockConfig.Room(s) == 0 ? 0 : DockConfig.Room(s) + DockConfig.Gap(s);
        WorkArea.DockEverywhere = DockConfig.AllMonitors(s);
        ThreadPool.QueueUserWorkItem(delegate { try { lock (TilingKeys.Gate) if (DockConfig.KeepGap()) log("dock: GlazeWM's gap at the bottom changed"); } catch (Exception e) { log(ErrorLog.Add("dock, gap", e)); } });
        // Windows Mode: the Windows key opens the app menu, as it does Start on plain Windows
        bool windows = DockConfig.Windows(s);
        WinKeyMask.Alone = windows && DockConfig.Menu(s) != "off" ? WinAlone : null;
        // and the launcher's icon is not on the bar. At the bottom the bar does not hide while the dock is on
        string forBar = windows + " " + DockConfig.On(s);
        if (forBar != asBar)
        {
            asBar = forBar;
            ThreadPool.QueueUserWorkItem(delegate { try { BarConfig.Write(); } catch (Exception e) { log(ErrorLog.Add("dock, bar", e)); } });
        }
        bool was = on;
        on = DockConfig.On(s);
        if (!on) { if (was) { Clear(); log("dock: off"); } return; }
        string before = Shape();
        mode = DockConfig.Mode(s); size = DockConfig.Size(s); gap = DockConfig.Gap(s); spacing = DockConfig.Spacing(s); running = DockConfig.Running(s); all = DockConfig.AllMonitors(s);
        width = DockConfig.Width(s); left = DockConfig.Left(s); through = DockConfig.Transparency(s); search = DockConfig.Search(s); appMenu = DockConfig.Menu(s);
        radius = Corners.Radius(s);
        pins = DockConfig.Items(s);
        var pinned = DockConfig.Pins(s);
        bool other = !pinned.Select(x => x.Target).SequenceEqual(menuPins.Select(x => x.Target));
        menuPins = pinned;
        bool now = DockConfig.View(s) == "grid";
        if (now != grid) { grid = now; other = true; }
        if (other && apps != null) apps.Rows(true);
        taskbar = Json.Get(s, Taskbar.Key) as string == "shown" ? 1 : 0;
        if (!was)
        {
            // foreground; begin and end of moving a window; minimised and back; hidden and shown by GlazeWM
            foreach (var ev in new uint[] { 3, 3, 0xA, 0xB, 0x16, 0x17, 0x8017, 0x8018 }.Select((v, i) => new { v, i }).GroupBy(x => x.i / 2).Select(g => g.Select(x => x.v).ToArray()))
                hooks.Add(SetWinEventHook(ev[0], ev[1], IntPtr.Zero, proc, 0, 0, 2 /* not our own */));
            palette = new FileWatch(HelperSettings.Palette, ui, delegate { Safe(delegate { Colours(); Redraw(); }); });
            layout = new FileWatch(HelperSettings.LayoutFile, ui, delegate { Safe(delegate { ReadBar(); Redraw(); }); });
            Colours(); ReadBar();
            log("dock: on, " + mode);
        }
        if (apps != null && appMenu == "off") apps.Close();
        if (!was || before != Shape()) { anew = true; Redraw(); } else Redraw();
    }

    static string Shape() { return string.Join(" ", mode, all, width, left, search, appMenu, size, gap, spacing, taskbar); }
    static void ReadBar() { try { var l = Json.ReadFile(HelperSettings.LayoutFile); barBelow = BarConfig.Bottom(l) ? BarConfig.Room(l) : 0; } catch { } }
    static void Redraw() { foreach (var s in strips) s.Drawn = null; Soon(1); }

    static void Colours()
    {
        string p = "";
        try { p = File.ReadAllText(HelperSettings.Palette); } catch { }
        Func<string, string, Color> get = (key, other) =>
        {
            var m = Regex.Match(p, "\"" + key + "\"\\s*:\\s*\"(#[0-9a-fA-F]{6})\"");
            return ColorTranslator.FromHtml(m.Success ? m.Groups[1].Value : other);
        };
        back = get("base_00", "#1c1c1e"); line = get("base_02", "#3f3f41"); dim = get("base_04", "#b0b0b2"); text = get("base_05", "#f5f5f7"); accent = get("base_0d", "#ff9f0a");
    }

    static void Clear()
    {
        on = false;
        foreach (var h in hooks) UnhookWinEvent(h);
        hooks.Clear();
        soon.Stop(); moving.Stop(); holding.Stop(); dwell.Stop();
        if (menu != null) menu.Close();
        if (apps != null) apps.Close();
        if (palette != null) { palette.Dispose(); palette = null; }
        if (layout != null) { layout.Dispose(); layout = null; }
        foreach (var s in strips) s.Dispose();
        strips.Clear();
        if (tip != null) { tip.DestroyHandle(); tip = null; }
        lock (icons) { foreach (var b in icons.Values) if (b != null) b.Dispose(); icons.Clear(); wanted.Clear(); }
        known.Clear(); order.Clear(); groups = new List<Group>();
    }

    // ---------------------------------------------------------------- the launcher in it
    // Flow Launcher opened. Where the dock has its search field, our plugin in it (FlowPlugin.cs) has put it there: the dock comes, stays
    // as long as it is open, and lies below it.
    static IntPtr launcher;
    public static void OnLauncher(IntPtr h)
    {
        if (!on || !search) return;
        launcher = h;
        var s = strips.FirstOrDefault(x => x.Searching);
        if (s == null) return;
        Take(s);
        Safe(Look);
    }

    static bool LauncherUp { get { return launcher != IntPtr.Zero && IsWindowVisible(launcher); } }

    // several events come at once: one look a moment later
    static void Soon(int ms)
    {
        if (!on || soon.Enabled && soon.Interval <= ms) return;
        soon.Stop(); soon.Interval = Math.Max(1, ms); soon.Start();
    }

    // a window came or went (the helper's own hook, top-level windows of other programs)
    public static void OnWindow(uint ev, IntPtr h) { if (on && (ev == EVENT_OBJECT_SHOW ? (GetWindowLong(h, -20) & WS_EX_TOOLWINDOW) == 0 : known.ContainsKey(h))) Soon(80); }

    // after every change in GlazeWM, with what it answered to "query monitors" (any thread): windows on workspaces that are not shown
    // are hidden, but open
    static volatile Dictionary<IntPtr, string> managed = new Dictionary<IntPtr, string>();
    public static void Update(List<object> monitors)
    {
        if (!on) return;
        var now = new Dictionary<IntPtr, string>();
        foreach (var w in monitors.SelectMany(m => Json.List(Json.Get(m, "children"))).SelectMany(ws => Fader.Windows(ws))) now[new IntPtr(Convert.ToInt64(Json.Get(w, "handle") ?? 0L))] = Json.Get(w, "id") as string;
        managed = now;
        ui.Post(delegate { Soon(30); }, null);
    }

    // ---------------------------------------------------------------- the open windows
    sealed class Win { public IntPtr H; public string Exe = "", Id = "", Key = ""; public RECT At; public bool Seen; }
    sealed class Group { public string Key, Name; public DockConfig.Item Pin; public List<Win> Windows = new List<Win>(); }
    static readonly Dictionary<IntPtr, Win> known = new Dictionary<IntPtr, Win>();
    static readonly List<string> order = new List<string>();                     // of the programs that are not kept in it: as they were opened
    static List<Group> groups = new List<Group>();
    static IntPtr front;

    static bool Cloaked(IntPtr h) { int c; return DwmGetWindowAttribute(h, 14, out c, 4) == 0 && c != 0; }

    static string Class(IntPtr h) { var c = new StringBuilder(64); GetClassName(h, c, c.Capacity); return c.ToString(); }

    // one that would have a button on a taskbar
    static bool Ordinary(IntPtr h)
    {
        int ex = GetWindowLong(h, -20);
        if ((ex & WS_EX_TOOLWINDOW) != 0 || !IsWindowVisible(h)) return false;
        if ((ex & WS_EX_APPWINDOW) == 0 && ((ex & WS_EX_NOACTIVATE) != 0 || GetWindow(h, 4) != IntPtr.Zero)) return false;
        return GetWindowTextLength(h) > 0;
    }

    static Win Known(IntPtr h)
    {
        Win w;
        if (known.TryGetValue(h, out w)) return w;
        w = new Win { H = h };
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        IntPtr p = OpenProcess(0x1000, false, pid);
        if (p != IntPtr.Zero)
        {
            var s = new StringBuilder(1024);
            int n = s.Capacity;
            if (QueryFullProcessImageName(p, 0, s, ref n)) w.Exe = s.ToString();
            n = 256;
            s = new StringBuilder(256);
            if (GetApplicationUserModelId(p, ref n, s) == 0) w.Id = s.ToString();
            CloseHandle(p);
        }
        string own = WindowId(h);
        if (!string.IsNullOrEmpty(own)) w.Id = own;
        // "app.exe" may have several apps in it, and the frame of Store apps belongs to Windows: what they call themselves counts
        w.Key = (w.Id != "" ? w.Id : w.Exe).ToLowerInvariant();
        known[h] = w;
        return w;
    }

    static string WindowId(IntPtr h)
    {
        IPropertyStore store = null;
        try
        {
            var iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(h, ref iid, out store) != 0 || store == null) return null;
            var key = new PROPERTYKEY { Id = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Pid = 5 };
            PROPVARIANT v;
            if (store.GetValue(ref key, out v) != 0) return null;
            string id = v.Type == 31 ? Marshal.PtrToStringUni(v.Text) : null;
            PropVariantClear(ref v);
            return id;
        }
        catch { return null; }
        finally { if (store != null) Marshal.ReleaseComObject(store); }
    }

    static bool Is(DockConfig.Item pin, Win w)
    {
        // the gear and the folder: their windows are known
        if (pin.Kind == "shortcut") return Ours(w.Exe) ? pin.Target.EndsWith("\\MadomakaseSettings.exe", StringComparison.OrdinalIgnoreCase) : pin.Target == "shell-exec explorer" && Path.GetFileName(w.Exe).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase);
        if (pin.Kind != "app" && pin.Exe == "") return false;
        if (string.Equals(pin.Target, w.Id, StringComparison.OrdinalIgnoreCase)) return true;
        // a web page as an app is another program than its browser
        return w.Exe != "" && string.Equals(pin.Exe != "" ? pin.Exe : pin.Target, w.Exe, StringComparison.OrdinalIgnoreCase) && w.Id.IndexOf("_crx_", StringComparison.OrdinalIgnoreCase) < 0;
    }

    // Settings has no icon of its own: it gets the sign that its shortcut has
    static bool Ours(string exe) { return Path.GetFileName(exe).Equals("MadomakaseSettings.exe", StringComparison.OrdinalIgnoreCase); }
    static DockConfig.Item Settings { get { var a = Keybinds.Catalog.First(x => x.Command.EndsWith("\\MadomakaseSettings.exe", StringComparison.Ordinal)); return new DockConfig.Item { Kind = "shortcut", Name = a.Name, Target = a.Command }; } }

    static readonly HashSet<string> never = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "yasb", "MadomakaseHelper", "MadomakaseThemes", "TextInputHost", "glazewm" };

    // ---------------------------------------------------------------- the look at everything
    static void Look()
    {
        if (!on) return;
        if (anew || strips.Count == 0) { anew = false; Monitors(); }
        front = GetForegroundWindow();
        foreach (var s in strips) { s.Full = false; s.Over = false; }
        var here = managed;
        var wins = new List<Win>();
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            if (h != front && !here.ContainsKey(h) && !IsWindowVisible(h) || IsIconic(h) && !Ordinary(h)) return true;
            bool cloaked = Cloaked(h), ordinary = Ordinary(h);
            RECT r = new RECT();
            if (!cloaked && !IsIconic(h) && (ordinary || h == front) && (DwmGetWindowAttribute(h, 9, out r, 16) == 0 || GetWindowRect(h, out r)))
                foreach (var s in strips)
                {
                    if (r.Right <= s.M.Left || r.Left >= s.M.Right || r.Bottom <= s.M.Top || r.Top >= s.M.Bottom) continue;
                    if (r.Left <= s.M.Left && r.Top <= s.M.Top && r.Right >= s.M.Right && r.Bottom >= s.M.Bottom && Fills(h)) s.Full = true;
                    if (ordinary && r.Left < s.Box.Right && r.Right > s.Box.Left && r.Top < s.Box.Bottom && r.Bottom > s.Box.Top) s.Over = true;
                }
            if (!ordinary || cloaked && !here.ContainsKey(h)) return true;
            var w = Known(h);
            if (never.Contains(Path.GetFileNameWithoutExtension(w.Exe))) return true;
            w.At = r; w.Seen = !cloaked && !IsIconic(h);
            wins.Add(w);
            return true;
        }, IntPtr.Zero);
        foreach (var h in known.Keys.Where(k => !IsWindow(k)).ToList()) known.Remove(h);
        // a game that says so itself
        if (Fullscreen.Now) { IntPtr m = MonitorFromWindow(front, 2); foreach (var s in strips) if (s.Monitor == m) s.Full = true; }

        bool any = false;
        foreach (var s in strips) any |= Wanted(s);
        if (any) Sort(wins);
        foreach (var s in strips)
        {
            bool show = Wanted(s);
            if (show) s.Draw();
            s.Go(show);
            if (show) s.Raise(wins);
            s.TellPlace();
            s.Reach(mode != "always" && !s.Full);
        }
    }

    // It covers the whole monitor: in fullscreen? Not the desktop, and not one that is maximised, which GlazeWM stretches as far; but a
    // game says maximised, too, sometimes, and has no frame then.
    static bool Fills(IntPtr h)
    {
        string c = Class(h);
        if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd") return false;
        return !IsZoomed(h) || (GetWindowLong(h, -16) & 0x00C40000) == 0;
    }

    static bool Wanted(Strip s) { return !s.Full && (mode == "always" || s.Held || mode == "dodge" && !s.Over); }

    // the windows under their programs: those that are kept in the dock, then the others
    static void Sort(List<Win> wins)
    {
        var now = pins.Select((p, i) => new Group { Key = "pin " + i, Name = DockConfig.Title(p), Pin = p }).ToList();
        var others = new Dictionary<string, Group>();
        foreach (var w in wins)
        {
            var g = now.FirstOrDefault(x => string.Equals(x.Pin.Target, w.Id, StringComparison.OrdinalIgnoreCase)) ?? now.FirstOrDefault(x => Is(x.Pin, w));
            if (g == null && !running) continue;
            if (g == null && !others.TryGetValue(w.Key, out g)) others[w.Key] = g = new Group { Key = w.Key, Name = Called(w) };
            g.Windows.Add(w);
        }
        order.RemoveAll(k => !others.ContainsKey(k));
        order.AddRange(others.Keys.Where(k => !order.Contains(k)).ToList());
        now.AddRange(order.Select(k => others[k]));
        groups = now;
    }

    static readonly Dictionary<string, string> names = new Dictionary<string, string>();
    static string Called(Win w)
    {
        string n;
        if (names.TryGetValue(w.Key, out n)) return n;
        if (Ours(w.Exe)) return Lang.X("Settings");
        // a Store app: its window has its name, and the program would be Windows' frame
        if (w.Exe == "" || Path.GetFileName(w.Exe).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) n = Title(w.H);
        else
        {
            try { n = FileVersionInfo.GetVersionInfo(w.Exe).FileDescription; } catch { n = null; }
            if (string.IsNullOrWhiteSpace(n) || n.Length > 40) n = Path.GetFileNameWithoutExtension(w.Exe);
        }
        return names[w.Key] = n;
    }

    static string Title(IntPtr h) { var s = new StringBuilder(200); GetWindowText(h, s, s.Capacity); return s.ToString(); }

    // ---------------------------------------------------------------- the monitors
    static void Monitors()
    {
        var found = new List<Strip>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, ref RECT unused, IntPtr d)
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(m, ref mi) || !all && (mi.dwFlags & 1) == 0) return true;
            uint dpi, y;
            try { if (GetDpiForMonitor(m, 0, out dpi, out y) != 0) dpi = 96; } catch { dpi = 96; }
            var r = Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);
            var s = strips.FirstOrDefault(x => x.Monitor == m && x.M == r && x.Scale == dpi / 96f);
            found.Add(s ?? new Strip { Monitor = m, M = r, Scale = dpi / 96f });
            return true;
        }, IntPtr.Zero);
        foreach (var s in strips.Where(x => !found.Contains(x))) s.Dispose();
        strips = found;
        foreach (var s in strips) s.Lay();
    }

    // ---------------------------------------------------------------- the mouse
    // at the bottom edge for a moment: not while something is dragged there, and not on the way to a monitor below
    static void Edge(Strip s) { if (!s.Held && !dwell.Enabled) { dwell.Tag = s; dwell.Start(); } }

    static void Reach(Strip s)
    {
        POINT p;
        if (!on || !strips.Contains(s) || !GetCursorPos(out p) || p.Y < s.M.Bottom - 2 || p.Y >= s.M.Bottom || p.X < s.M.Left || p.X >= s.M.Right) return;
        if (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0) return;
        Take(s);
        Look();
    }

    static void Take(Strip s) { if (mode == "always") return; s.Held = true; s.Out = 0; if (!holding.Enabled) holding.Start(); }

    // the mouse has it: until it has been away for a moment
    static void Hold()
    {
        POINT p;
        GetCursorPos(out p);
        bool left = false;
        foreach (var s in strips.Where(x => x.Held))
        {
            var near = Rectangle.FromLTRB(s.Box.Left - s.Px(24), s.Box.Top - s.Px(16), s.Box.Right + s.Px(24), s.M.Bottom);
            if (menu != null || s.Searching || apps != null && apps.Of == s || near.Contains(p.X, p.Y) || p.Y >= s.M.Bottom - 2 && s.M.Contains(p.X, p.Y)) { s.Out = 0; continue; }
            if (++s.Out > 2) { s.Held = false; left = true; }
        }
        if (!strips.Any(x => x.Held)) holding.Stop();
        if (left) Look();
    }

    static void Move()
    {
        bool more = false;
        foreach (var s in strips) more |= s.Step();
        if (!more) moving.Stop();
    }

    // ---------------------------------------------------------------- what a click does
    static void Click(Group g, bool another)
    {
        HideTip();
        if (!another && g.Windows.Count > 0)
        {
            int at = g.Windows.FindIndex(w => w.H == front);
            // in front already: the next of its windows, the one that was used last of all
            if (at < 0) Front(g.Windows[0]); else if (g.Windows.Count > 1) Front(g.Windows[g.Windows.Count - 1]);
            return;
        }
        Open(g);
    }

    static void Front(Win w)
    {
        string id;
        managed.TryGetValue(w.H, out id);
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                if (IsIconic(w.H)) ShowWindowAsync(w.H, 9 /* SW_RESTORE */);
                if (id != null) GlazeIpc.Command("focus --container-id " + id);              // also goes to its workspace
                if (GetForegroundWindow() != w.H) SetForegroundWindow(w.H);
            }
            catch (Exception e) { log(ErrorLog.Add("dock, window", e)); }
        });
    }

    static void Open(Group g) { OpenItem(g.Pin ?? new DockConfig.Item { Name = g.Name, Target = Source(g), Exe = g.Windows[0].Exe }); }
    static void OpenItem(DockConfig.Item i)
    {
        log("dock: opens " + i.Kind);
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                if (i.Kind == "shortcut") { GlazeIpc.Command(Regex.Split(i.Target, @"\s;\s").Select(x => x.Trim()).Where(x => x != "").ToArray()); return; }
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (i.Kind == "app" && i.Target.IndexOf(":\\", StringComparison.Ordinal) != 1)
                {
                    if (i.Target.IndexOf('"') < 0) Process.Start(new ProcessStartInfo(Trusted.Explorer, "\"shell:AppsFolder\\" + i.Target + "\"") { UseShellExecute = false }).Dispose();
                    return;
                }
                string file = i.Target, rest = "";
                if (i.Kind == "command") { var parts = DockConfig.Split(i.Target); file = parts[0]; rest = parts[1]; }
                else if (i.Kind == "file" && DockConfig.Web(file)) home = "";
                else if (File.Exists(file)) home = Path.GetDirectoryName(file);
                using (Process.Start(new ProcessStartInfo(file, rest) { UseShellExecute = true, WorkingDirectory = home })) { }
            }
            catch (Exception e)
            {
                log("dock: " + e.GetType().Name);
                ui.Post(delegate { LayoutToast.Tell(i.Name, Lang.X("That could not be opened. Is it still there?")); }, null);
            }
        });
    }

    // what the Start menu calls it, else its program
    static string Source(Group g) { var w = g.Windows[0]; return w.Id.IndexOf('!') > 0 || w.Id.IndexOf("_crx_", StringComparison.OrdinalIgnoreCase) > 0 ? w.Id : w.Exe; }

    static void Change(Action<List<DockConfig.Item>> what)
    {
        var s = HelperSettings.Load();
        var items = DockConfig.Items(s);
        what(items);
        DockConfig.SetItems(s, items);
        HelperSettings.Save(s);
        LoadSettings();
    }

    static void Search()
    {
        HideTip();
        ThreadPool.QueueUserWorkItem(delegate { try { Launcher.Open(); } catch (Exception e) { log(ErrorLog.Add("dock, search", e)); } });
    }

    static void ShowMenu(Strip s, Cell c)
    {
        HideTip();
        var list = new List<DockMenu.Entry>();
        Action<string, Action> add = (t, what) => list.Add(new DockMenu.Entry { Text = t, Do = what });
        Action split = delegate { if (list.Count > 0) list.Add(new DockMenu.Entry()); };
        if (c != null)
        {
            var g = c.Group;
            list.Add(new DockMenu.Entry { Text = g.Name });
            foreach (var w in g.Windows.Take(10)) { var x = w; add(Title(w.H), () => Front(x)); }
            split();
            add(Lang.X(g.Windows.Count > 0 ? "New window" : "Open"), () => Open(g));
            if (g.Pin == null)
            {
                string source = Source(g);
                var keep = Ours(source) ? Settings : new DockConfig.Item { Name = g.Name, Target = source, Exe = g.Windows[0].Exe };
                if (source != "") add(Lang.X("Keep in the dock"), () => Change(items => items.Add(keep)));
            }
            else
            {
                var pin = g.Pin;
                int at = pins.FindIndex(p => DockConfig.Same(p, pin));
                Func<List<DockConfig.Item>, int> find = items => items.FindIndex(p => DockConfig.Same(p, pin));
                Action<int> by = d => Change(items => { int i = find(items), to = i + d; if (i < 0 || to < 0 || to >= items.Count) return; var it = items[i]; items.RemoveAt(i); items.Insert(to, it); });
                if (at > 0) add(Lang.X("Move left"), () => by(-1));
                if (at >= 0 && at < pins.Count - 1) add(Lang.X("Move right"), () => by(1));
                add(Lang.X("Take out of the dock"), () => Change(items => { int i = find(items); if (i >= 0) items.RemoveAt(i); }));
            }
            if (g.Windows.Count > 0) add(Lang.X(g.Windows.Count > 1 ? "Close all windows" : "Close window"), () => { foreach (var w in g.Windows) PostMessage(w.H, 0x10 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero); });
            split();
        }
        add(Lang.X("Dock settings"), () => { using (Process.Start(new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "MadomakaseSettings.exe"), "--page dock") { UseShellExecute = false })) { } });
        Take(s);
        if (menu != null) menu.Close();
        var was = GetForegroundWindow();
        var m = new DockMenu(list, s.Scale, back, line, dim, text, accent);
        POINT p0;
        GetCursorPos(out p0);
        int x0 = c == null ? (width == "fit" ? s.Box.Left + s.Box.Width / 2 : p0.X) : s.Box.Left + c.At.Left + c.At.Width / 2;
        m.Location = new Point(Math.Max(s.M.Left + s.Px(8), Math.Min(s.M.Right - s.Px(8) - m.Width, x0 - m.Width / 2)), Math.Max(s.M.Top, s.Box.Top - s.Px(8) - m.Height));
        m.FormClosed += delegate
        {
            if (menu == m) menu = null;
            // nothing chosen: back to where the keyboard was
            if (!m.Chosen && m.Asked && IsWindow(was)) SetForegroundWindow(was);
            Soon(200);
        };
        menu = m;
        m.Show();
        SetForegroundWindow(m.Handle);
    }

    static void ShowTip(Strip s, Cell c) { ShowTip(s, c.Group.Name, s.Box.Left + c.At.Left + c.At.Width / 2, s.Box.Top - s.Px(6)); }
    // over that point
    static void ShowTip(Strip s, string name, int middle, int above)
    {
        if (menu != null) return;
        if (tip == null) tip = new Sheet("madomakase dock name", WS_EX_TRANSPARENT);
        using (var f = new Font(Fonts.Ui, 12 * s.Scale, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            if (name.Length > 60) name = name.Substring(0, 60) + "...";
            var need = TextRenderer.MeasureText(name, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            int w = need.Width + s.Px(18), h = need.Height + s.Px(10);
            using (var b = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(b)) { Panel(g, new Rectangle(0, 0, w, h), Math.Min(s.Px(radius), h / 2), s.Px(1)); Write(g, name, f, text, new RectangleF(0, 0, w, h), StringAlignment.Center); }
                tip.Set(b);
            }
            tip.Place(Math.Max(s.M.Left, Math.Min(s.M.Right - w, middle - w / 2)), above - h, 255);
        }
    }

    static void HideTip() { if (tip != null) tip.Hide(); }

    // ---------------------------------------------------------------- one monitor
    sealed class Cell { public Group Group; public Rectangle At; }

    sealed class Strip : IDisposable
    {
        public IntPtr Monitor;
        public Rectangle M, Box;                                                 // the monitor, the dock on it
        public float Scale;
        public bool Full, Over, Held;                                            // a fullscreen window here; windows where the dock is; the mouse has it
        // while somebody types in the field: how much wider it is than at rest, how much it should be, and may be at most
        double more;
        int wish, most;
        bool open, typed;
        int since;
        public int Out;
        public string Drawn;
        List<Cell> cells = new List<Cell>();
        Cell hot;
        Rectangle field;                                                         // of the search, in the dock; empty: none
        Rectangle start;                                                         // of the app menu's button, as well
        int first;                                                               // where what is kept in it begins
        readonly Group begin = new Group { Key = StartKey };
        bool overField;
        Sheet dock, edge;
        Spot place;                                                              // never shown: tells the plugin where the field is
        Rectangle placed;
        string told = "";
        bool shown;
        double phase;                                                            // 0 away, 1 there

        public int Px(double v) { return (int)Math.Round(v * Scale); }

        public void Dispose() { if (dock != null) dock.DestroyHandle(); if (edge != null) edge.DestroyHandle(); dock = edge = null; shown = false; Tell(Rectangle.Empty); }

        // Flow Launcher is open, and in this dock
        public bool Searching
        {
            get
            {
                RECT r;
                return search && LauncherUp && GetWindowRect(launcher, out r) && r.Left < Box.Right && r.Right > Box.Left && r.Top < Box.Bottom && r.Bottom > Box.Top;
            }
        }

        // where the field is on the screen, for the plugin, and what it needs to look like a part of the dock (the names: FlowDock.cs).
        // Nothing while something is fullscreen: the launcher opens where it always did
        public void Tell(Rectangle at)
        {
            var facts = at.IsEmpty ? new int[0] : new[] { at.Width + most, at.Y - Box.Y + Px(8), HelperSettings.Moves ? 1 : 0, Math.Min(Px(radius), Px(16)) + 1, back.ToArgb(), line.ToArgb(), Face() };
            string now = string.Join(" ", facts);
            if (at == placed && now == told) return;
            placed = at;
            told = now;
            if (at.IsEmpty)
            {
                if (place != null) { foreach (var name in Facts) RemoveProp(place.Handle, name); place.DestroyHandle(); }
                place = null; open = typed = false; wish = 0; more = 0;
                return;
            }
            if (place == null) { place = new Spot { Of = this }; place.CreateHandle(new CreateParams { Caption = DockConfig.SearchPlace, X = at.X, Y = at.Y, Width = at.Width, Height = at.Height, Style = unchecked((int)0x80000000), ExStyle = WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE }); }
            else SetWindowPos(place.Handle, IntPtr.Zero, at.X, at.Y, at.Width, at.Height, 4 | 0x10);
            for (int i = 0; i < facts.Length; i++) SetProp(place.Handle, Facts[i], new IntPtr(facts[i]));
            // open already: it goes along
            if (LauncherUp) SetWindowPos(launcher, IntPtr.Zero, 0, 0, 0, 0, 1 | 4 | 0x10);
        }
        public void TellPlace() { if (open && !LauncherUp && Environment.TickCount - since > 1000) Wish(0, 2); Tell(!search || Full ? Rectangle.Empty : new Rectangle(Box.X + field.X, Box.Y + field.Y, Field, field.Height)); }

        // from the plugin: how wide the field has to be for what is typed. 0: nothing in it, 1: something, 2: the launcher closed
        public void Wish(int wide, int how)
        {
            if (how != 2 && !open) since = Environment.TickCount;
            open = how != 2;
            typed = how == 1;
            wish = open ? Math.Max(0, Math.Min(most, wide - Field)) : 0;
            if (dock == null || phase <= 0) { more = wish; return; }
            if (!HelperSettings.Moves) more = wish;
            Draw();
            if (more != wish && !moving.Enabled) moving.Start();
        }

        // where it is, or would be
        public void Lay()
        {
            int n = Math.Max(1, cells.Count > 0 ? cells.Count(c => c.Group != begin) : pins.Count);
            bool split = groups.Any(g => g.Pin == null) && groups.Any(g => g.Pin != null);
            Box = Place(n, split, Icon(n, split));
        }

        int Field { get { return search ? Px(220) : 0; } }
        // The app menu's button: in a row with the rest, or by itself at the side while the icons are in the middle
        bool Alone { get { return appMenu == "left" && width != "fit" && !left; } }
        bool InRow { get { return appMenu != "off" && !Alone; } }
        public bool StartAtSide { get { return appMenu == "left" || width == "fit" || left; } }
        public Rectangle StartAt { get { return start; } }
        public int Edge { get { return Full ? M.Bottom : Box.Top; } }            // what the menu stands on
        int Wide(int n, bool split, int icon) { return 2 * Px(DockConfig.Pad) + (InRow ? icon + Px(spacing) : 0) + (search ? Field + Px(spacing) : 0) + n * icon + (n - 1) * Px(spacing) + (split ? Px(spacing) + Px(1) : 0); }
        // smaller where it would be wider than the screen
        int Icon(int n, bool split) { int icon = Px(size); while (icon > Px(12) && Wide(n, split, icon) + (Alone ? 2 * (icon + 2 * Px(spacing)) : 0) > M.Width - 2 * Px(width == "fit" ? Math.Max(gap, 12) : gap)) icon--; return icon; }

        Rectangle Place(int n, bool split, int icon)
        {
            int w = width == "fit" ? Wide(n, split, icon) : M.Width - 2 * Px(gap), h = Px(size) + 2 * Px(DockConfig.Pad), low = M.Bottom - Px(gap) - Px(barBelow) - (taskbar == 1 ? Taskbar.Room(M) : 0);
            var box = new Rectangle(left ? M.Left + Px(gap) : M.Left + (M.Width - w) / 2, low - h, w, h);
            int from = First(n, split, icon, w), row = from;
            start = appMenu == "off" ? Rectangle.Empty : new Rectangle(Alone ? Px(DockConfig.Pad) : from, (h - icon) / 2, icon, icon);
            if (InRow) from += icon + Px(spacing);
            first = from;
            if (!search) { field = Rectangle.Empty; return box; }
            // it grows to the right, and pushes along what is there: its left side stays where it is
            int high = Math.Min(h - 2 * Px(5), Px(38));
            int free = width == "fit" ? M.Right - Px(Math.Max(gap, 8)) - box.Right : box.Width - row - (Wide(n, split, icon) - Px(DockConfig.Pad));
            most = Math.Max(0, Math.Min(Px(260), free));
            int now = (int)Math.Round(Math.Min(more, most));
            field = new Rectangle(from, (h - high) / 2, Field + now, high);
            if (width == "fit") box.Width += now;
            return box;
        }

        // where the first of it begins, in the dock
        int First(int n, bool split, int icon, int w) { return Px(DockConfig.Pad) + (width == "fit" || left ? 0 : Math.Max(0, (w - Wide(n, split, icon)) / 2)); }

        public void Draw()
        {
            bool split = groups.Any(g => g.Pin == null) && groups.Any(g => g.Pin != null);
            int n = groups.Count, icon = Icon(Math.Max(1, n), split);
            bool menuOpen = apps != null && apps.Of == this;
            string state = " " + overField + open + typed + menuOpen + (int)Math.Round(more) + " ";
            string now = icon + state + (hot == null ? "" : hot.Group.Key) + "|" + string.Join("|", groups.Select(g => g.Key + " " + (g.Pin == null ? "" : g.Pin.Kind + g.Pin.Target) + " " + Math.Min(2, g.Windows.Count) + g.Windows.Any(w => w.H == front)));
            if (now == Drawn && dock != null) return;
            Box = Place(Math.Max(1, n), split, icon);
            int pad = Px(DockConfig.Pad), x = search ? field.Right + Px(spacing) : first;
            string was = hot == null ? null : hot.Group.Key;
            cells = new List<Cell>();
            hot = null;
            if (dock == null) dock = new Sheet("madomakase dock", 0) { Got = OnMessage };
            using (var b = new Bitmap(Box.Width, Box.Height, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(b))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    var ground = new Rectangle(0, 0, Box.Width, Box.Height);
                    if (width != "edge") Panel(g, ground, Math.Min(Px(radius), Box.Height / 2), Px(1));
                    else { g.Clear(back); using (var p = new SolidBrush(line)) g.FillRectangle(p, 0, 0, Box.Width, Px(1)); }
                    if (through > 0) { g.Flush(); Fade(b, through); }
                    if (!start.IsEmpty)
                    {
                        begin.Name = Lang.X("App menu");
                        var c = new Cell { Group = begin, At = start };
                        cells.Add(c);
                        if (was == StartKey) hot = c;
                        if (was == StartKey || menuOpen) using (var p = new SolidBrush(line)) Fill(g, p, Rectangle.Inflate(start, Px(4), Px(4)), Math.Min(Px(radius), Px(6)));
                        // nine small squares: all that is there
                        int dot = Math.Max(2, (int)Math.Round(start.Width * 0.13)), step = (int)Math.Round(start.Width * 0.25), off = (start.Width - 2 * step - dot) / 2;
                        using (var p = new SolidBrush(text)) for (int i = 0; i < 9; i++) Fill(g, p, new Rectangle(start.X + off + i % 3 * step, start.Y + off + i / 3 * step, dot, dot), Math.Min(Px(radius), dot / 2));
                    }
                    if (search)
                    {
                        // coloured as MadoField: a little of the accent around it while the keys go there. Its corners are those of the
                        // dock and the windows
                        int round = Math.Min(Px(radius), field.Height / 2);
                        using (var p = new SolidBrush(open ? Mix(line, accent, 0.45) : line)) Fill(g, p, field, round);
                        using (var p = new SolidBrush(Mix(back, line, overField || open ? 0.75 : 0.5))) Fill(g, p, Rectangle.Inflate(field, -Px(1), -Px(1)), Math.Max(0, round - Px(1)));
                        using (var f = new Font(SignFont, 14 * Scale, FontStyle.Regular, GraphicsUnit.Pixel)) Write(g, "\uE721", f, dim, new RectangleF(field.X + Px(8), field.Y, Px(20), field.Height), StringAlignment.Center);
                        if (!typed) WriteFull(g, Lang.X("Search"), 13 * Scale, dim, new RectangleF(field.X + Px(36), field.Y, field.Width - Px(40), field.Height));
                    }
                    for (int i = 0; i < n; i++)
                    {
                        var each = groups[i];
                        if (split && i > 0 && each.Pin == null && groups[i - 1].Pin != null)
                        {
                            using (var p = new SolidBrush(line)) g.FillRectangle(p, x, pad + Px(2), Px(1), Box.Height - 2 * pad - Px(4));
                            x += Px(1) + Px(spacing);
                        }
                        var at = new Rectangle(x, (Box.Height - icon) / 2, icon, icon);
                        var c = new Cell { Group = each, At = at };
                        cells.Add(c);
                        x += icon + Px(spacing);
                        if (each.Key == was)
                        {
                            hot = c;
                            using (var p = new SolidBrush(line)) Fill(g, p, Rectangle.Inflate(at, Px(4), Px(4)), Math.Min(Px(radius), Px(6)));
                        }
                        Sign(g, each, at);
                        if (each.Windows.Count > 0)
                        {
                            bool active = each.Windows.Any(w => w.H == front);
                            int wide = Px(active ? 14 : each.Windows.Count > 1 ? 8 : 4);
                            using (var p = new SolidBrush(active ? accent : dim)) g.FillRectangle(p, at.Left + (at.Width - wide) / 2, Box.Height - Px(5), wide, Px(2));
                        }
                    }
                }
                dock.Set(b);
            }
            Drawn = icon + state + (hot == null ? "" : hot.Group.Key) + now.Substring(now.IndexOf('|'));
            if (shown) dock.Place(Box.X, Box.Y + Slide, Alpha);
        }

        void Sign(Graphics g, Group each, Rectangle at)
        {
            var pin = each.Pin ?? (Ours(each.Windows[0].Exe) ? Settings : null);
            string source = pin == null ? Source(each) : pin.Kind == "app" || pin.Kind == "file" && !DockConfig.Web(pin.Target) ? pin.Target : null;
            Bitmap b = source == null || source == "" ? null : Picture(source, at.Width);
            if (b != null) { g.DrawImage(b, at.Left + (at.Width - b.Width) / 2, at.Top + (at.Height - b.Height) / 2, b.Width, b.Height); return; }
            string sign = pin == null ? "\uECAA" : DockConfig.Sign(pin);
            bool letters = sign.Length > 1 || sign[0] < 0xE000;
            using (var f = new Font(letters ? Fonts.Ui : SignFont, at.Width * (letters ? 0.62f : 0.66f), letters ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel)) Write(g, sign, f, text, at, StringAlignment.Center);
        }

        double Eased { get { return 1 - (1 - phase) * (1 - phase); } }
        int Slide { get { return (int)Math.Round((1 - Eased) * Px(14)); } }
        byte Alpha { get { return (byte)Math.Round(255 * Eased); } }

        public void Go(bool show)
        {
            if (show == shown) return;
            shown = show;
            if (!show) { hot = null; overField = false; if (!strips.Any(s => s.shown)) HideTip(); }
            if (!HelperSettings.Moves || Full) { phase = show ? 1 : 0; Paint(); return; }
            if (!moving.Enabled) moving.Start();
        }

        void Paint() { if (dock == null) return; if (phase <= 0) { dock.Hide(); Drawn = null; } else dock.Place(Box.X, Box.Y + Slide, Alpha); }

        // returns whether it goes on
        public bool Step()
        {
            double to = shown ? 1 : 0;
            bool grows = more != wish;
            if (grows) { more = Math.Abs(wish - more) < 2 ? wish : more + (wish - more) * 0.35; if (phase > 0) Draw(); }
            if (phase == to) return grows;
            phase = shown ? Math.Min(1, phase + 0.13) : Math.Max(0, phase - 0.13);
            Paint();
            return true;
        }

        // other windows that are always on top may have got in front of it. Not menus and the like
        public void Raise(List<Win> wins)
        {
            if (dock == null || Searching) return;
            for (var h = GetWindow(dock.Handle, 3); h != IntPtr.Zero; h = GetWindow(h, 3))
            {
                var w = wins.FirstOrDefault(x => x.H == h && x.Seen);
                if (w == null || w.At.Left >= Box.Right || w.At.Right <= Box.Left || w.At.Top >= Box.Bottom || w.At.Bottom <= Box.Top) continue;
                SetWindowPos(dock.Handle, new IntPtr(-1), 0, 0, 0, 0, SWP_STAY);
                return;
            }
        }

        // the lowest row of the screen
        public void Reach(bool there)
        {
            if (!there) { if (edge != null) edge.Hide(); return; }
            if (edge == null)
            {
                edge = new Sheet("madomakase dock edge", 0) { Got = (ref Message m) => { if (m.Msg == 0x200) Edge(this); return false; } };
                using (var b = new Bitmap(M.Width, 1, PixelFormat.Format32bppPArgb))
                {
                    using (var g = Graphics.FromImage(b)) g.Clear(Color.FromArgb(1, 0, 0, 0));          // not seen, but there for the mouse
                    edge.Set(b);
                }
            }
            if (!edge.There) edge.Place(M.Left, M.Bottom - 1, 255);
        }

        bool OnMessage(ref Message m)
        {
            if (m.Msg == 0x7E || m.Msg == 0x2E0) { anew = true; Soon(600); return false; }               // the monitors, their scaling
            if (m.Msg == 0x2A3) { hot = null; overField = false; HideTip(); Soon(1); return false; }     // the mouse left
            if (m.Msg != 0x200 && m.Msg != 0x202 && m.Msg != 0x208 && m.Msg != 0x205) return false;
            int x = (short)(m.LParam.ToInt64() & 0xFFFF);
            bool searching = search && x >= field.Left && x < field.Right;
            // the room between two icons belongs to the nearer one
            var c = searching ? null : cells.FirstOrDefault(k => x >= k.At.Left - Px(spacing) / 2 && x < k.At.Right + (Px(spacing) + 1) / 2);
            // and the corner of the screen to the app menu, where its button is the first
            if (c == null && !searching && !start.IsEmpty && x >= 0 && x < start.Left && start.Left <= Px(DockConfig.Pad)) c = cells.FirstOrDefault(k => k.Group == begin);
            if (m.Msg == 0x200)
            {
                var t = new TRACK { cbSize = Marshal.SizeOf(typeof(TRACK)), dwFlags = 2, hwnd = m.HWnd };
                TrackMouseEvent(ref t);
                if (!Held) Take(this);
                if (c == hot && overField == searching) return false;
                hot = c;
                overField = searching;
                Draw();
                if (hot != null && hot.Group == begin) Programs();                                      // it is likely to be opened next
                if (hot == null || hot.Group == begin && apps != null) HideTip(); else ShowTip(this, hot);
            }
            else if (m.Msg == 0x205) ShowMenu(this, c != null && c.Group == begin ? null : c);
            else if (c != null && c.Group == begin) ToggleApps(this);
            else if (searching) Search();
            else if (c != null) Click(c.Group, m.Msg == 0x208 || (Control.ModifierKeys & Keys.Shift) != 0);
            return true;
        }
    }

    // Of the search field, never shown (Strip.Tell). The plugin answers to it; a number is all that it can say
    sealed class Spot : NativeWindow
    {
        public Strip Of;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg != DockConfig.SearchSays) { base.WndProc(ref m); return; }
            int wide = (int)(m.WParam.ToInt64() & 0xFFFF), how = (int)(m.LParam.ToInt64() & 0xFF);
            Safe(delegate { Of.Wish(wide, how); });
        }
    }
    static readonly string[] Facts = { "mado-most", "mado-above", "mado-moves", "mado-round", "mado-back", "mado-line", "mado-font" };

    // The name of the font for the plugin: a property of a window can only be a number, and Windows keeps texts under one ("atom")
    static string faceName;
    static ushort face;
    static int Face()
    {
        string now = Fonts.Ui;
        if (now == faceName) return face;
        if (face != 0) GlobalDeleteAtom(face);
        faceName = now;
        return face = GlobalAddAtom(now);
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern ushort GlobalAddAtom(string name);
    [DllImport("kernel32.dll")] static extern ushort GlobalDeleteAtom(ushort atom);

    // ---------------------------------------------------------------- drawing
    static Color Mix(Color a, Color b, double part) { return Color.FromArgb((int)(a.R + (b.R - a.R) * part), (int)(a.G + (b.G - a.G) * part), (int)(a.B + (b.B - a.B) * part)); }

    static string signFont;
    static string SignFont
    {
        get
        {
            if (signFont == null) using (var f = new Font("Segoe Fluent Icons", 12)) signFont = f.Name == "Segoe Fluent Icons" ? f.Name : "Segoe MDL2 Assets";       // Windows 10
            return signFont;
        }
    }

    // the ground see-through; not wholly, or clicks would go through it
    static void Fade(Bitmap b, int percent)
    {
        var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        var all = new byte[data.Stride * b.Height];
        Marshal.Copy(data.Scan0, all, 0, all.Length);
        for (int i = 0; i < all.Length; i += 4)
        {
            if (all[i + 3] == 0) continue;                                       // outside of a round corner
            for (int k = 0; k < 4; k++) all[i + k] = (byte)(all[i + k] * (100 - percent) / 100);
            if (all[i + 3] == 0) all[i + 3] = 1;
        }
        Marshal.Copy(all, 0, data.Scan0, all.Length);
        b.UnlockBits(data);
    }

    static void Write(Graphics g, string s, Font f, Color c, RectangleF at, StringAlignment side)
    {
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using (var b = new SolidBrush(c))
        using (var how = new StringFormat(StringFormat.GenericTypographic) { Alignment = side, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip })
            g.DrawString(s, f, b, at, how);
    }

    // In the font of the desktop, with strokes as full as those of the bar and of what is typed there: at this size Windows' own way
    // makes them so thin and narrow that it looks like another font
    static void WriteFull(Graphics g, string s, float size, Color c, RectangleF at, bool below = false)            // below: under an icon, in two lines at most
    {
        using (var f = new Font(Fonts.Ui, size, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var how = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip, Trimming = StringTrimming.EllipsisCharacter })
        using (var p = new GraphicsPath())
        using (var b = new SolidBrush(c))
        {
            if (below) { how.Alignment = StringAlignment.Center; how.LineAlignment = StringAlignment.Near; how.FormatFlags = StringFormatFlags.LineLimit; }
            p.AddString(s, f.FontFamily, 0, size, at, how);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
            g.FillPath(b, p); g.FillPath(b, p);                              // twice: fuller edges, and a pen is never thinner than a pixel
            g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.Default;
        }
    }

    static GraphicsPath Round(Rectangle r, int round)
    {
        var p = new GraphicsPath();
        int d = 2 * round;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void Fill(Graphics g, Brush b, Rectangle r, int round)
    {
        if (round < 1) { g.FillRectangle(b, r); return; }
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half;
        using (var p = Round(r, round)) g.FillPath(b, p);
        g.SmoothingMode = SmoothingMode.None; g.PixelOffsetMode = PixelOffsetMode.Default;
    }

    // the ground with a thin line around it; corners as the windows have them
    static void Panel(Graphics g, Rectangle r, int round, int thick)
    {
        using (var b = new SolidBrush(line)) Fill(g, b, r, round);
        using (var b = new SolidBrush(back)) Fill(g, b, Rectangle.Inflate(r, -thick, -thick), Math.Max(0, round - thick));
    }

    // ---------------------------------------------------------------- icons
    // As big as they are drawn, asked for once, on a thread of its own: Windows may have to look into a program first.
    static readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>();
    static readonly List<string> wanted = new List<string>();
    static bool fetching;

    static Bitmap Picture(string source, int px)
    {
        string key = px + "|" + source;
        lock (icons)
        {
            Bitmap b;
            if (icons.TryGetValue(key, out b)) return b;
            // of a size that is not used any more
            foreach (var old in icons.Keys.Where(k => k.EndsWith("|" + source, StringComparison.Ordinal) && strips.All(s => !k.StartsWith(s.Px(size) + "|", StringComparison.Ordinal) && !k.StartsWith(s.Px(ListIcon) + "|", StringComparison.Ordinal) && !k.StartsWith(s.Px(GridIcon) + "|" /* the app menu's */, StringComparison.Ordinal))).ToList()) { if (icons[old] != null) icons[old].Dispose(); icons.Remove(old); }
            if (wanted.Contains(key)) return null;
            wanted.Add(key);
            if (fetching) return null;
            fetching = true;
        }
        var t = new Thread(Fetch) { IsBackground = true, Name = "Dock icons" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return null;
    }

    static void Fetch()
    {
        int got = 0;
        while (true)
        {
            string key;
            lock (icons) { if (wanted.Count == 0) { fetching = false; break; } key = wanted[0]; }
            Bitmap b = null;
            try { int bar = key.IndexOf('|'); b = IconOf(key.Substring(bar + 1), int.Parse(key.Substring(0, bar))); } catch { }
            lock (icons) { if (wanted.Remove(key)) icons[key] = b; else if (b != null) b.Dispose(); }           // switched off meanwhile
            if (++got % 6 == 0) ui.Post(delegate { if (apps != null) apps.Again(); }, null);
        }
        ui.Post(delegate { if (on) Redraw(); if (apps != null) apps.Again(); }, null);
    }

    static Bitmap IconOf(string source, int px)
    {
        IShellItemImageFactory item;
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(source.IndexOf(":\\", StringComparison.Ordinal) == 1 ? source : "shell:AppsFolder\\" + source, IntPtr.Zero, ref iid, out item) != 0 || item == null) return null;
        IntPtr bits, said;
        // what the Start menu calls it: the program itself may only say "Host"
        var named = source.IndexOf(":\\", StringComparison.Ordinal) == 1 ? null : item as IShellItem;
        if (named != null && named.GetDisplayName(0, out said) == 0 && said != IntPtr.Zero)
        {
            string name = Marshal.PtrToStringUni(said);
            Marshal.FreeCoTaskMem(said);
            if (!string.IsNullOrEmpty(name)) ui.Post(delegate { names[source.ToLowerInvariant()] = name; }, null);
        }
        try { if (item.GetImage(new SIZE { W = px, H = px }, 4 /* the icon, not a preview of the file */, out bits) != 0 || bits == IntPtr.Zero) return null; }
        finally { Marshal.ReleaseComObject(item); }
        IntPtr screen = GetDC(IntPtr.Zero);
        try
        {
            var info = new BITMAPINFO { biSize = 40, biWidth = px, biHeight = -px, biPlanes = 1, biBitCount = 32 };
            var all = new int[px * px];
            var pin = GCHandle.Alloc(all, GCHandleType.Pinned);
            try { if (GetDIBits(screen, bits, 0, (uint)px, pin.AddrOfPinnedObject(), ref info, 0) == 0) return null; } finally { pin.Free(); }
            // Some come with their colours already multiplied by how solid they are, some not: brighter than solid is the sign for that.
            // And very old ones say nothing about it at all.
            bool plain = false, none = true;
            foreach (int c in all) { int a = (c >> 24) & 255; if (a != 0) none = false; if ((c & 255) > a || ((c >> 8) & 255) > a || ((c >> 16) & 255) > a) plain = true; }
            if (none) for (int i = 0; i < all.Length; i++) all[i] |= unchecked((int)0xFF000000);
            var form = plain && !none ? PixelFormat.Format32bppArgb : PixelFormat.Format32bppPArgb;
            var b = new Bitmap(px, px, form);
            var data = b.LockBits(new Rectangle(0, 0, px, px), ImageLockMode.WriteOnly, form);
            Marshal.Copy(all, 0, data.Scan0, all.Length);
            b.UnlockBits(data);
            return b;
        }
        finally { ReleaseDC(IntPtr.Zero, screen); DeleteObject(bits); }
    }

    // ---------------------------------------------------------------- a window that is a picture
    delegate bool Taker(ref Message m);

    sealed class Sheet : NativeWindow
    {
        public Taker Got;
        public bool There;
        IntPtr dc, bits, old;
        SIZE area;

        // popup; layered, always on top, never active, no taskbar button (GlazeWM leaves such windows alone)
        public Sheet(string title, int more) { CreateHandle(new CreateParams { Caption = title, Style = unchecked((int)0x80000000), ExStyle = WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | more }); }

        public void Set(Bitmap b)
        {
            IntPtr screen = GetDC(IntPtr.Zero);
            Free();
            dc = CreateCompatibleDC(screen); bits = b.GetHbitmap(Color.FromArgb(0)); old = SelectObject(dc, bits);
            area = new SIZE { W = b.Width, H = b.Height };
            ReleaseDC(IntPtr.Zero, screen);
        }

        void Free() { if (dc == IntPtr.Zero) return; SelectObject(dc, old); DeleteObject(bits); DeleteDC(dc); dc = bits = IntPtr.Zero; }

        public void Place(int x, int y, byte alpha)
        {
            POINT at = new POINT { X = x, Y = y }, from = new POINT();
            var blend = new BLEND { Alpha = alpha, Format = 1 };
            UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref area, dc, ref from, 0, ref blend, 2);
            if (There) return;
            There = true;
            // below the launcher, if that is open
            SetWindowPos(Handle, LauncherUp && (GetWindowLong(launcher, -20) & WS_EX_TOPMOST) != 0 ? launcher : new IntPtr(-1), 0, 0, 0, 0, SWP_STAY | 0x40 /* show */);
        }

        public void Hide() { if (!There) return; There = false; ShowWindow(Handle, 0); }

        public override void DestroyHandle() { Free(); base.DestroyHandle(); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }                          // a click does not make it active
            // the window has no pointer of its own: without this the helper's last one stays, which is the busy circle from its start
            if (m.Msg == 0x20) { Cursor.Current = Cursors.Default; m.Result = new IntPtr(1); return; }
            var g = Got;
            bool taken = false;
            if (g != null) try { taken = g(ref m); } catch (Exception e) { log(ErrorLog.Add("dock", e)); }
            if (!taken) base.WndProc(ref m);
        }
    }
}

// the menu of the dock's right-click: the colours of the theme, the mouse or the arrows, Esc
sealed class DockMenu : Form
{
    // without Do: its heading; without a text: a line
    public sealed class Entry { public string Text; public Action Do; }

    readonly List<Entry> entries;
    readonly Color line, dim, text, accent;
    readonly float scale;
    int hot = -1;
    public bool Chosen, Asked;                                                   // something was chosen; closed with Esc

    public DockMenu(List<Entry> entries, float scale, Color back, Color line, Color dim, Color text, Color accent)
    {
        this.entries = entries; this.scale = scale; this.line = line; this.dim = dim; this.text = text; this.accent = accent;
        Text = "madomakase dock menu"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true; BackColor = back; KeyPreview = true;
        using (var f = Face()) Size = new Size(Math.Max(Px(180), Math.Min(Px(420), entries.Where(e => e.Text != null).Max(e => TextRenderer.MeasureText(e.Text, f, new Size(int.MaxValue, int.MaxValue), How & ~TextFormatFlags.EndEllipsis).Width) + Px(44))), Top(entries.Count) + Px(6));
    }

    const TextFormatFlags How = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
    int Px(double v) { return (int)Math.Round(v * scale); }
    Font Face() { return new Font(Fonts.Ui, 13 * scale, FontStyle.Regular, GraphicsUnit.Pixel); }
    int High(Entry e) { return Px(e.Text == null ? 9 : 28); }
    new int Top(int index) { return Px(6) + entries.Take(index).Sum(e => High(e)); }
    int At(int y) { for (int i = 0; i < entries.Count; i++) if (y >= Top(i) && y < Top(i) + High(entries[i])) return entries[i].Do == null ? -1 : i; return -1; }

    protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x8 | 0x80; return c; } }       // always on top, no taskbar button

    void Take(int i) { if (i < 0 || i >= entries.Count || entries[i].Do == null || Chosen) return; Chosen = true; var what = entries[i].Do; Close(); what(); }

    protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!IsDisposed && !Disposing) BeginInvoke((Action)Close); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int i = At(e.Y); if (i != hot) { hot = i; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Take(At(e.Y)); }
    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (key == Keys.Escape) { Asked = true; Close(); return true; }
        if (key == Keys.Enter || key == Keys.Space) { Take(hot); return true; }
        if (key != Keys.Up && key != Keys.Down) return base.ProcessCmdKey(ref msg, key);
        int n = entries.Count, i = hot < 0 && key == Keys.Up ? n : hot;
        for (int k = 0; k < n; k++) { i = (i + (key == Keys.Down ? 1 : n - 1)) % n; if (entries[i].Do != null) break; }
        hot = i; Invalidate();
        return true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        using (var f = Face())
            for (int i = 0; i < entries.Count; i++)
            {
                var r = new Rectangle(Px(6), Top(i), Width - Px(12), High(entries[i]));
                if (entries[i].Text == null) { using (var p = new Pen(line)) g.DrawLine(p, r.Left + Px(8), r.Top + r.Height / 2, r.Right - Px(8), r.Top + r.Height / 2); continue; }
                if (i == hot) using (var b = new SolidBrush(line)) g.FillRectangle(b, r);
                TextRenderer.DrawText(g, entries[i].Text, f, Rectangle.Inflate(r, -Px(10), 0), entries[i].Do == null ? dim : text, How);
            }
        using (var p = new Pen(line)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}
