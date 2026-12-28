// BarState: bar-state.json next to settings.json, what the bar's workspace widget needs from the helper: the
// workspaces without tiling (FloatingWorkspaces), which it marks with dots. Written only when the list changes.
// Part of MadomakaseHelper.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

static class BarState
{
    static readonly object gate = new object();
    static string written;

    static string FilePath { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "bar-state.json"); } }

    // A small file that a widget of the bar reads now and then (also Caffeine, Mic, NightLight), only if it changed. False: the bar was
    // reading it all the time
    public static bool Write(string path, string json)
    {
        for (int i = 0; i < 5; i++)
            try { if (!File.Exists(path) || File.ReadAllText(path) != json) File.WriteAllText(path, json, new UTF8Encoding(false)); return true; }
            catch (IOException) { Thread.Sleep(20); }
        return false;
    }

    public static void SetFloating(IEnumerable<string> names)
    {
        string json = "{\"floating\":[" + string.Join(",", names.OrderBy(n => n.Length).ThenBy(n => n, StringComparer.Ordinal).Select(n => "\"" + n.Replace("\\", "").Replace("\"", "") + "\"")) + "]}";
        lock (gate)
        {
            if (json == written) return;
            try { if (Write(FilePath, json)) written = json; } catch { }
        }
    }
}
