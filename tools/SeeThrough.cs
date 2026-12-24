// SeeThrough: which windows let the wallpaper show through while they do not have the focus. settings.json:
//   "see_through": true                       in general (Settings > Windows)
//   "see_through_opacity": 90                 how solid they are then, in percent
//   "see_through_workspaces": {"12": false}   other than in general (Win+Alt+O, Settings > Workspaces)
//   "see_through_windows": {"131234-5678": true}   single windows, as long as they are open (Win+O, Settings > Windows);
//                                             the window's handle and its process
// What is set for a window counts before its workspace, and that before the general setting. Fader.cs does it.
// Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

public static class SeeThrough
{
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);

    public const string Key = "see_through", OpacityKey = "see_through_opacity", WorkspacesKey = "see_through_workspaces", WindowsKey = "see_through_windows";

    public static bool General(Dictionary<string, object> s) { return HelperSettings.Flag(s, Key, false); }
    public static int Opacity(Dictionary<string, object> s) { return Math.Max(20, Math.Min(100, Json.Int(Json.Get(s, OpacityKey), 90))); }

    public static string WindowName(IntPtr h) { uint pid; GetWindowThreadProcessId(h, out pid); return h.ToInt64() + "-" + pid; }

    static bool? Own(Dictionary<string, object> s, string list, string name) { return name == null ? null : Json.Get(Json.Get(s, list), name) as bool?; }

    public static bool Workspace(Dictionary<string, object> s, string workspace) { return Own(s, WorkspacesKey, workspace) ?? General(s); }
    public static bool? Window(Dictionary<string, object> s, IntPtr h) { return Own(s, WindowsKey, WindowName(h)); }

    // a game without a frame, or the whole screen
    public static bool Bare(IntPtr h)
    {
        if ((GetWindowLong(h, -16) & 0x00C40000) == 0) return true;
        RECT r;
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
        return !IsZoomed(h) && GetWindowRect(h, out r) && GetMonitorInfo(MonitorFromWindow(h, 2), ref mi)
            && r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom;
    }

    static void Set(Dictionary<string, object> s, string list, string name, bool on, bool otherwise)
    {
        var d = Json.Obj(Json.Get(s, list)) ?? new Dictionary<string, object>();
        if (on == otherwise) d.Remove(name); else d[name] = on;
        if (d.Count > 0) s[list] = d; else s.Remove(list);
    }

    public static void SetWorkspace(Dictionary<string, object> s, string workspace, bool on) { Set(s, WorkspacesKey, workspace, on, General(s)); }
    // otherwise: what it is without a setting of its own
    public static void SetWindow(Dictionary<string, object> s, IntPtr h, bool on, bool otherwise) { Set(s, WindowsKey, WindowName(h), on, otherwise); }

    // ---------------------------------------------------------------- GlazeWM's own
    // GlazeWM has one switch for all windows (window_effects.other_windows.transparency in config.yaml) and would fade a
    // window again that is to stay solid: it is off, and what it was set to is taken over.
    static readonly Regex Marked = new Regex(@"^(\s*(?:enabled|opacity):\s*)(.*?)(\s*#\s*madomakase:(fade|fade_opacity)\s*)$");

    // Returns whether config.yaml changed (GlazeWM has to read it again then).
    public static bool TakeOver()
    {
        string path = HelperSettings.GlazeConfig;
        if (!File.Exists(path)) return false;
        string text = File.ReadAllText(path);
        var lines = text.Split('\n').ToList();
        Mark(lines);
        bool was = false;
        int opacity = 90;
        for (int i = 0; i < lines.Count; i++)
        {
            string cr = lines[i].EndsWith("\r", StringComparison.Ordinal) ? "\r" : "";
            var m = Marked.Match(lines[i].Substring(0, lines[i].Length - cr.Length));
            if (!m.Success) continue;
            if (m.Groups[4].Value == "fade_opacity") { int n; if (int.TryParse(m.Groups[2].Value.Trim('"', '%', ' '), out n)) opacity = n; continue; }
            if (m.Groups[2].Value != "true") continue;
            was = true;
            lines[i] = m.Groups[1].Value + "false" + m.Groups[3].Value + cr;
        }
        var s = HelperSettings.Load();
        if (was || Json.Get(s, Key) == null)
        {
            s[Key] = was;
            if (Json.Get(s, OpacityKey) == null) s[OpacityKey] = opacity;
            HelperSettings.Save(s);
        }
        string now = string.Join("\n", lines);
        if (now == text) return false;
        File.WriteAllText(path, now, new UTF8Encoding(false));
        return true;
    }

    // configs from before the Opacity setting: mark the two lines
    static void Mark(List<string> lines)
    {
        if (lines.Any(l => Regex.IsMatch(l, @"#\s*madomakase:fade\s*$"))) return;
        Func<string, int> indent = s => s.Length - s.TrimStart(' ').Length;
        Func<int, string, int> find = (from, name) =>
        {
            for (int i = from + 1; i < lines.Count && (lines[i].Trim().Length == 0 || from < 0 || indent(lines[i]) > indent(lines[from])); i++) if (lines[i].Trim() == name) return i;
            return -1;
        };
        int other = find(-1, "other_windows:"), at = other < 0 ? -1 : find(other, "transparency:");
        if (at < 0) return;
        for (int i = at + 1; i < lines.Count && (lines[i].Trim().Length == 0 || indent(lines[i]) > indent(lines[at])); i++)
        {
            string t = lines[i].Trim(), cr = lines[i].EndsWith("\r", StringComparison.Ordinal) ? "\r" : "";
            if (t.Contains("#")) continue;
            if (t.StartsWith("enabled:")) lines[i] = lines[i].TrimEnd() + " # madomakase:fade" + cr;
            else if (t.StartsWith("opacity:")) lines[i] = lines[i].TrimEnd() + " # madomakase:fade_opacity" + cr;
        }
    }
}
