// TrayHider: lets the bar put the tray icons of apps switched off in Settings > Tray behind its arrow.
// Zebar only tells the bar an icon's owner window ("<window handle>:<uid>"), not its app, so every few seconds
// this lists the windows (top-level and message-only) of the hidden apps (layout.json "tray_hidden": exe names)
// for the bar (BarState). Nothing runs while no app is hidden; process names are cached per process id.
// Part of OmarchyHelper.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

static class TrayHider
{
    delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    static readonly IntPtr HWND_MESSAGE = new IntPtr(-3);

    static Action<string> log = delegate { };
    static System.Windows.Forms.Timer timer;
    static HashSet<string> apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // exe names without .exe
    static readonly Dictionary<uint, string> names = new Dictionary<uint, string>();       // pid -> exe name (cache)
    static readonly List<long> found = new List<long>();
    static int updates;
    static readonly EnumProc collect = (h, l) => { Add(h); return true; };                 // kept alive

    public static void Start(Action<string> logger)
    {
        log = logger;
        timer = new System.Windows.Forms.Timer { Interval = 3000 };
        timer.Tick += delegate { Update(); };
        LoadSettings();
    }

    // layout.json changed (BarState watches it) or at start
    public static void LoadSettings()
    {
        try
        {
            string file = Path.Combine(HelperSettings.ZebarPack, "layout.json");
            var layout = File.Exists(file) ? Json.ReadFile(file) : null;
            apps = new HashSet<string>(Json.List(Json.Get(layout, "tray_hidden")).OfType<string>()
                .Select(e => Path.GetFileNameWithoutExtension(e.Trim())).Where(e => e.Length > 0), StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) { log("tray: " + e.Message); }
        if (timer != null) timer.Enabled = apps.Count > 0;
        Update();
    }

    static void Update()
    {
        found.Clear();
        if (apps.Count > 0)
        {
            if (++updates % 20 == 0) names.Clear();                         // once a minute: process ids get reused
            EnumWindows(collect, IntPtr.Zero);
            for (IntPtr h = FindWindowEx(HWND_MESSAGE, IntPtr.Zero, null, null); h != IntPtr.Zero; h = FindWindowEx(HWND_MESSAGE, h, null, null))
                Add(h);
        }
        BarState.SetTray(found);
    }

    static void Add(IntPtr h)
    {
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        string name;
        if (!names.TryGetValue(pid, out name)) names[pid] = name = ExeName(pid);
        if (apps.Contains(name)) found.Add(h.ToInt64());
    }

    static string ExeName(uint pid)
    {
        IntPtr hp = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (hp == IntPtr.Zero) return "";
        try
        {
            var sb = new StringBuilder(1024); int size = sb.Capacity;
            return QueryFullProcessImageName(hp, 0, sb, ref size) ? Path.GetFileNameWithoutExtension(sb.ToString()) : "";
        }
        finally { CloseHandle(hp); }
    }
}
