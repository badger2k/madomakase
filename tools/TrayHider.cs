// TrayHider: which tray icons the bar puts behind its arrow. Zebar names an icon either "<owner window>:<uid>" or,
// for icons registered with a GUID (Windows' own ones such as sound or Bluetooth, and some apps), by that GUID.
// Two lists in layout.json:
//   "tray_hidden"        exe names: every icon of these apps (Settings > Tray)
//   "tray_hidden_icons"  single icons, [{ "id": "<guid>" or "<exe>:<uid>", "name": "<tooltip when hidden>" }],
//                        toggled with Ctrl+click on the bar (OmarchyHelper --tray-toggle) or in Settings > Tray
// Every few seconds the windows (top-level and message-only) of those apps are listed for the bar (BarState) as
// "<window>" (whole app) or "<window>:<uid>" (one icon); GUIDs go to the bar as they are. Nothing is enumerated
// while no app-based entry exists; process names are cached per process id. Part of OmarchyHelper.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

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

    public const string AppsKey = "tray_hidden", IconsKey = "tray_hidden_icons";

    static Action<string> log = delegate { };
    static System.Windows.Forms.Timer timer;
    static HashSet<string> apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);              // exe names without .exe
    static Dictionary<string, List<string>> appIcons = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);   // exe -> uids
    static List<string> guids = new List<string>();
    static readonly Dictionary<uint, string> names = new Dictionary<uint, string>();                  // pid -> exe name (cache)
    static readonly List<string> found = new List<string>();
    static int updates;
    static readonly EnumProc collect = (h, l) => { Add(h); return true; };                            // kept alive

    static string LayoutFile { get { return Path.Combine(HelperSettings.ZebarPack, "layout.json"); } }

    public static void Start(Action<string> logger)
    {
        log = logger;
        timer = new System.Windows.Forms.Timer { Interval = 3000 };
        timer.Tick += delegate { if (!Fullscreen.Now) Update(); };       // a game in front: nothing to scan for
        LoadSettings();
    }

    // layout.json changed (BarState watches it) or at start
    public static void LoadSettings()
    {
        try
        {
            var layout = File.Exists(LayoutFile) ? Json.ReadFile(LayoutFile) : null;
            apps = new HashSet<string>(Json.List(Json.Get(layout, AppsKey)).OfType<string>()
                .Select(e => Path.GetFileNameWithoutExtension(e.Trim())).Where(e => e.Length > 0), StringComparer.OrdinalIgnoreCase);
            appIcons = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            guids = new List<string>();
            foreach (var entry in Json.List(Json.Get(layout, IconsKey)))
            {
                string id = (Json.Get(entry, "id") as string ?? "").Trim();
                int colon = id.LastIndexOf(':');
                if (colon > 0)
                {
                    string exe = Path.GetFileNameWithoutExtension(id.Substring(0, colon));
                    List<string> uids;
                    if (!appIcons.TryGetValue(exe, out uids)) appIcons[exe] = uids = new List<string>();
                    uids.Add(id.Substring(colon + 1));
                }
                else if (id.Length > 0) guids.Add(id.ToLowerInvariant());
            }
        }
        catch (Exception e) { log("tray: " + e.Message); }
        if (timer != null) timer.Enabled = apps.Count > 0 || appIcons.Count > 0;
        Update();
    }

    static void Update()
    {
        found.Clear();
        found.AddRange(guids);
        if (apps.Count > 0 || appIcons.Count > 0)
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
        if (name.Length == 0) return;
        string handle = h.ToInt64().ToString();
        if (apps.Contains(name)) found.Add(handle);
        List<string> uids;
        if (appIcons.TryGetValue(name, out uids)) foreach (var uid in uids) found.Add(handle + ":" + uid);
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

    // --tray-toggle <zebar icon id> [tooltip words] (separate process, from Ctrl+click on the bar): hide or show
    // one icon. "<window>:<uid>" is stored as "<exe>:<uid>" (window handles change with every start of the app).
    public static int Toggle(string iconId, string name)
    {
        string id = iconId.Trim();
        var m = Regex.Match(id, @"^(\d+):(\d+)$");
        if (m.Success)
        {
            uint pid;
            GetWindowThreadProcessId(new IntPtr(long.Parse(m.Groups[1].Value)), out pid);
            string exe = pid == 0 ? "" : ExeName(pid);
            if (exe.Length == 0) return 1;
            id = exe + ".exe:" + m.Groups[2].Value;
        }
        else id = id.ToLowerInvariant();
        if (!File.Exists(LayoutFile)) return 1;
        var layout = Json.ReadFile(LayoutFile);
        var list = Json.List(Json.Get(layout, IconsKey));
        int before = list.Count;
        list = list.Where(e => !string.Equals(Json.Get(e, "id") as string, id, StringComparison.OrdinalIgnoreCase)).ToList();
        if (list.Count == before)
            list.Add(new Dictionary<string, object> { { "id", id }, { "name", string.IsNullOrWhiteSpace(name) ? id : name.Trim() } });
        layout[IconsKey] = list;
        Json.WriteFile(LayoutFile, layout);
        return 0;
    }
}
