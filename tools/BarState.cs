// BarState: bar-state.json next to settings.json, what the bar's workspace widget needs from the helper: the
// workspaces without tiling (FloatingWorkspaces), which it marks with dots. Written only when the list changes.
// Part of MadomakaseHelper.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

static class BarState
{
    static readonly object gate = new object();
    static string written;

    static string FilePath { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "bar-state.json"); } }

    public static void SetFloating(IEnumerable<string> names)
    {
        string json = "{\"floating\":[" + string.Join(",", names.OrderBy(n => n.Length).ThenBy(n => n, StringComparer.Ordinal).Select(n => "\"" + n.Replace("\\", "").Replace("\"", "") + "\"")) + "]}";
        lock (gate)
        {
            if (json == written) return;
            try { File.WriteAllText(FilePath, json, new UTF8Encoding(false)); written = json; } catch { }
        }
    }
}
