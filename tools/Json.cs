// Json: read and pretty-print JSON files (2-space indent, "key": value),
// keeping key order. Shared by MadomakaseHelper and MadomakaseSettings. C# 5 / .NET Framework 4, ASCII only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

public static class Json
{
    public static object Parse(string text)
    {
        var s = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 512 };
        return s.DeserializeObject(text);
    }

    public static Dictionary<string, object> ReadFile(string path)
    {
        // others may replace the file meanwhile
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var r = new StreamReader(f, Encoding.UTF8))
            return Parse(r.ReadToEnd()) as Dictionary<string, object>;
    }

    public static void WriteFile(string path, object value)
    {
        string text = Write(value) + "\n";
        string tmp = path + "." + System.Diagnostics.Process.GetCurrentProcess().Id + ".tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        for (int i = 0; ; i++)
            try { if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path); return; }
            catch (IOException) { if (i == 20) { File.Delete(tmp); throw; } System.Threading.Thread.Sleep(25); }   // being read
    }

    public static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }

    public static object Get(object o, string key)
    {
        var d = o as Dictionary<string, object>;
        object v;
        return d != null && d.TryGetValue(key, out v) ? v : null;
    }

    public static List<object> List(object o)
    {
        var l = new List<object>();
        var e = o as IEnumerable;
        if (e != null && !(o is string) && !(o is IDictionary)) foreach (var x in e) l.Add(x);
        return l;
    }

    public static int Int(object o, int fallback)
    {
        if (o == null) return fallback;
        try { return Convert.ToInt32(o, CultureInfo.InvariantCulture); } catch { return fallback; }
    }

    public static double Num(object o, double fallback)
    {
        if (o == null) return fallback;
        try { return Convert.ToDouble(o, CultureInfo.InvariantCulture); } catch { return fallback; }
    }

    public static bool Bool(object o, bool fallback) { return o is bool ? (bool)o : fallback; }

    public static string Write(object value)
    {
        var sb = new StringBuilder();
        WriteValue(sb, value, 0);
        return sb.ToString();
    }

    static void Indent(StringBuilder sb, int n) { sb.Append(' ', n * 2); }

    static void WriteValue(StringBuilder sb, object v, int depth)
    {
        if (v == null) { sb.Append("null"); return; }
        if (v is string) { WriteString(sb, (string)v); return; }
        if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
        if (v is int || v is long || v is short || v is byte || v is uint || v is ulong) { sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture)); return; }
        if (v is decimal) { sb.Append(((decimal)v).ToString(CultureInfo.InvariantCulture)); return; }
        if (v is double || v is float)
        {
            double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
            sb.Append(d == Math.Floor(d) && Math.Abs(d) < 1e15 ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString("R", CultureInfo.InvariantCulture));
            return;
        }
        var dict = v as IDictionary<string, object>;
        if (dict != null)
        {
            if (dict.Count == 0) { sb.Append("{}"); return; }
            sb.Append("{\n");
            int i = 0;
            foreach (var kv in dict)
            {
                Indent(sb, depth + 1);
                WriteString(sb, kv.Key);
                sb.Append(": ");
                WriteValue(sb, kv.Value, depth + 1);
                if (++i < dict.Count) sb.Append(',');
                sb.Append('\n');
            }
            Indent(sb, depth);
            sb.Append('}');
            return;
        }
        var list = v as IEnumerable;
        if (list != null)
        {
            var items = new List<object>();
            foreach (var x in list) items.Add(x);
            if (items.Count == 0) { sb.Append("[]"); return; }
            sb.Append("[\n");
            for (int i = 0; i < items.Count; i++)
            {
                Indent(sb, depth + 1);
                WriteValue(sb, items[i], depth + 1);
                if (i < items.Count - 1) sb.Append(',');
                sb.Append('\n');
            }
            Indent(sb, depth);
            sb.Append(']');
            return;
        }
        WriteString(sb, v.ToString());
    }

    static void WriteString(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        sb.Append('"');
    }
}

// Settings for MadomakaseHelper's own widgets (%LOCALAPPDATA%\MadomakaseHelper\settings.json), written by MadomakaseSettings.
public static class HelperSettings
{
    public static string FilePath
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MadomakaseHelper", "settings.json"); }
    }

    public static Dictionary<string, object> Load()
    {
        for (int i = 0; i < 10; i++)
            try { if (File.Exists(FilePath)) return Json.ReadFile(FilePath) ?? new Dictionary<string, object>(); break; }
            catch (IOException) { System.Threading.Thread.Sleep(20); }        // an empty answer would be saved over it
            catch { break; }
        return new Dictionary<string, object>();
    }

    public static bool Flag(Dictionary<string, object> s, string key, bool fallback) { return Json.Bool(Json.Get(s, key), fallback); }

    // "workspaces": false: one per monitor instead of ten (MonitorLayout.cs, TilingKeys.cs, BarConfig.cs)
    public const string WorkspacesKey = "workspaces";
    public static bool Workspaces(Dictionary<string, object> s) { return Flag(s, WorkspacesKey, true); }

    // Animations, as the user wants them in Windows. Off there says nothing by itself: the setup switches them off for the windows, and
    // notes how it was (windows-before.json). Read once for each program.
    static bool? moves;
    public static bool Moves
    {
        get
        {
            if (moves == null)
                try { int on; moves = (SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, out on, 0) && on != 0) || Json.Bool(Json.Get(Json.ReadFile(Path.Combine(Path.GetDirectoryName(FilePath), "windows-before.json")), "animate_client"), true); }
                catch { moves = true; }
            return moves.Value;
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint a, out int v, uint b);

    public static void Save(Dictionary<string, object> s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        Json.WriteFile(FilePath, s);
    }

    // "just_bar": true: installed as "Just features and bar", without GlazeWM, Flow Launcher and themes (JustBar.cs). Only the setup
    // changes it, and it stops everything for that: read once for each program
    static bool? justBar;
    public static bool JustBar { get { if (justBar == null) justBar = Flag(Load(), "just_bar", false); return justBar.Value; } }

    // GlazeWM's config file (GLAZEWM_CONFIG_PATH overrides it, like GlazeWM itself). Without GlazeWM: the file with our shortcuts,
    // written in the same way (BarKeys.cs)
    public static string GlazeConfig
    {
        get
        {
            if (JustBar) return Path.Combine(Path.GetDirectoryName(FilePath), "keys.yaml");
            string p = Environment.GetEnvironmentVariable("GLAZEWM_CONFIG_PATH");
            if (!string.IsNullOrEmpty(p)) return p;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".glzr", "glazewm", "config.yaml");
        }
    }

    // YASB's config folder (the bar) and madomakase's bar settings in it; see BarConfig.cs
    public static string BarDir
    {
        get
        {
            string p = Environment.GetEnvironmentVariable("YASB_CONFIG_HOME");
            return !string.IsNullOrEmpty(p) ? p : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "yasb");
        }
    }
    public static string LayoutFile { get { return Path.Combine(BarDir, "madomakase.json"); } }
    // colours of the current theme (base_00 .. base_0f), written by Set-MadomakaseTheme.ps1
    public static string Palette
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MadomakaseTheme", "palette.json"); }
    }
}

// Calls back on the given context once a file has stopped changing for 200 ms (editors and our own writes
// often save in several steps). The folder must exist; it is created when missing.
public sealed class FileWatch : IDisposable
{
    readonly FileSystemWatcher watcher;
    readonly Timer debounce;

    public FileWatch(string path, SynchronizationContext context, Action changed)
    {
        string dir = Path.GetDirectoryName(path);
        Directory.CreateDirectory(dir);
        debounce = new Timer(delegate
        {
            if (context != null) context.Post(delegate { changed(); }, null); else changed();
        }, null, Timeout.Infinite, Timeout.Infinite);
        watcher = new FileSystemWatcher(dir, Path.GetFileName(path));
        watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size;
        FileSystemEventHandler h = delegate { debounce.Change(200, Timeout.Infinite); };
        watcher.Changed += h; watcher.Created += h; watcher.Deleted += h;
        watcher.Renamed += delegate { debounce.Change(200, Timeout.Infinite); };
        watcher.EnableRaisingEvents = true;
    }

    public void Dispose() { watcher.Dispose(); debounce.Dispose(); }
}
