// BarState: the one small file the bar polls (state.json in the widget pack), so each bar makes a single request
// every two seconds instead of re-reading every file. It holds the write stamps of layout.json and theme.css
// (the bar fetches a file only when its stamp changed), the owner windows of hidden tray icons (TrayHider) and
// the workspaces without tiling (FloatingWorkspaces) and the Bluetooth state (Bluetooth). It is rewritten only when
// something in it changes.
// Part of OmarchyHelper.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

static class BarState
{
    static readonly object gate = new object();
    static string tray = "", floating = "", bluetooth = "null", written;
    static FileWatch layoutWatch, themeWatch;
    static Action<string> log = delegate { };
    static Action layoutChanged = delegate { };

    static string Pack { get { return HelperSettings.ZebarPack; } }

    // onLayout: layout.json changed (TrayHider re-reads its list of hidden apps)
    public static void Start(Action<string> logger, Action onLayout)
    {
        log = logger;
        layoutChanged = onLayout ?? delegate { };
        if (!Directory.Exists(Pack)) return;
        // obsolete per-feature files of earlier versions
        foreach (var old in new[] { "tray-hidden.json", "floating-workspaces.json" })
            try { File.Delete(Path.Combine(Pack, old)); } catch { }
        var ui = SynchronizationContext.Current;
        layoutWatch = new FileWatch(Path.Combine(Pack, "layout.json"), ui, () => { layoutChanged(); Write(); });
        themeWatch = new FileWatch(Path.Combine(Pack, "theme.css"), ui, Write);
        Write();
    }

    // "<window>", "<window>:<uid>" or a GUID per hidden icon (TrayHider)
    public static void SetTray(IEnumerable<string> keys)
    {
        string s = string.Join(",", keys.Distinct().OrderBy(k => k, StringComparer.Ordinal).Select(Quote));
        lock (gate) { if (s == tray) return; tray = s; }
        Write();
    }

    public static void SetFloating(IEnumerable<string> names)
    {
        string s = string.Join(",", names.OrderBy(n => n.Length).ThenBy(n => n).Select(Quote));
        lock (gate) { if (s == floating) return; floating = s; }
        Write();
    }

    // radio: "on", "off" or null (no Bluetooth radio); the names of the connected devices
    public static void SetBluetooth(string radio, IEnumerable<string> connected)
    {
        string s = radio == null ? "null" : "{\"radio\":" + Quote(radio) + ",\"connected\":[" + string.Join(",", connected.OrderBy(n => n, StringComparer.CurrentCulture).Select(Quote)) + "]}";
        lock (gate) { if (s == bluetooth) return; bluetooth = s; }
        Write();
    }

    static string Quote(string s) { return "\"" + new string(s.Where(c => c >= 32 && c != '\\' && c != '"').ToArray()) + "\""; }

    static long Stamp(string file)
    {
        try { var f = new FileInfo(Path.Combine(Pack, file)); return f.Exists ? (f.LastWriteTimeUtc.Ticks / 10000 % 100000000000L) * 1000 + f.Length % 1000 : 0; }   // exact in a JS number
        catch { return 0; }
    }

    static void Write()
    {
        if (!Directory.Exists(Pack)) return;
        lock (gate)
        {
            string json = "{\"layout\":" + Stamp("layout.json") + ",\"theme\":" + Stamp("theme.css") +
                          ",\"tray\":[" + tray + "],\"floating\":[" + floating + "],\"bluetooth\":" + bluetooth + "}";
            if (json == written) return;
            try
            {
                // write-then-rename, so the bar never reads half a file
                string path = Path.Combine(Pack, "state.json"), tmp = path + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                written = json;
            }
            catch (Exception e) { log("bar state: " + e.Message); }
        }
    }
}
