// TrayHider: lets the bar put the tray icons of apps switched off in Settings > Tray behind its arrow.
// Zebar only tells the bar an icon's owner window ("<window handle>:<uid>"), not its app, so every few seconds
// this lists the windows (top-level and message-only) of the hidden apps (layout.json "tray_hidden": exe names)
// in tray-hidden.json of the widget pack, which the bar reads. The file is only rewritten when it changes.
// Part of OmarchyHelper.
using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    static readonly IntPtr HWND_MESSAGE = new IntPtr(-3);

    static Action<string> log = delegate { };
    static System.Windows.Forms.Timer timer;
    static List<string> apps = new List<string>();
    static string written;

    static string LayoutFile { get { return Path.Combine(HelperSettings.ZebarPack, "layout.json"); } }
    static string OutFile { get { return Path.Combine(HelperSettings.ZebarPack, "tray-hidden.json"); } }

    public static void Start(Action<string> logger)
    {
        log = logger;
        timer = new System.Windows.Forms.Timer { Interval = 3000 };
        timer.Tick += delegate { Update(); };
        timer.Start();
        LoadSettings();
    }

    // layout.json changed (OmarchyHelper watches it) or at start
    public static void LoadSettings()
    {
        try
        {
            var layout = File.Exists(LayoutFile) ? Json.ReadFile(LayoutFile) : null;
            apps = Json.List(Json.Get(layout, "tray_hidden")).OfType<string>()
                .Select(e => Path.GetFileNameWithoutExtension(e.Trim())).Where(e => e.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception e) { log("tray: " + e.Message); }
        Update();
    }

    static void Update()
    {
        if (!Directory.Exists(HelperSettings.ZebarPack)) return;
        var handles = new List<long>();
        if (apps.Count > 0)
        {
            var pids = new HashSet<uint>();
            foreach (var name in apps)
                foreach (var p in Process.GetProcessesByName(name)) { pids.Add((uint)p.Id); p.Dispose(); }
            if (pids.Count > 0)
            {
                EnumWindows((h, l) => { Add(h, pids, handles); return true; }, IntPtr.Zero);
                for (IntPtr h = FindWindowEx(HWND_MESSAGE, IntPtr.Zero, null, null); h != IntPtr.Zero; h = FindWindowEx(HWND_MESSAGE, h, null, null))
                    Add(h, pids, handles);
            }
        }
        handles.Sort();
        string json = "{\"handles\":[" + string.Join(",", handles) + "]}";
        if (json == written) return;
        try
        {
            File.WriteAllText(OutFile, json, new UTF8Encoding(false));
            written = json;
        }
        catch (Exception e) { log("tray: " + e.Message); }
    }

    static void Add(IntPtr h, HashSet<uint> pids, List<long> handles)
    {
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        if (pids.Contains(pid)) handles.Add(h.ToInt64());
    }
}
