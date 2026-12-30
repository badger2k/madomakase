// Json: read and pretty-print JSON files (2-space indent, "key": value),
// keeping key order. Shared by MadomakaseHelper and MadomakaseSettings. C# 5 / .NET Framework 4, ASCII only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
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

    public static Dictionary<string, object> ReadFile(string path) { return Parse(ReadText(path)) as Dictionary<string, object>; }

    public static string ReadText(string path)
    {
        // others may replace the file meanwhile
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var r = new StreamReader(f, Encoding.UTF8))
            return r.ReadToEnd();
    }

    public static void WriteFile(string path, object value) { WriteText(path, Write(value) + "\n"); }

    // All of the text or none of it: written next to the file, then put in its place in one step. So nobody reads half of it, not even
    // after a power cut, and unlike with File.Replace the file is never gone. A link stays one: what it leads to is written
    public static void WriteText(string path, string text) { WriteBytes(path, new UTF8Encoding(false).GetBytes(text)); }
    public static void WriteBytes(string path, byte[] all)
    {
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) { File.WriteAllBytes(path, all); return; }
        string tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 12) + ".tmp";      // several threads may write the same file
        try
        {
            using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write)) { f.Write(all, 0, all.Length); f.Flush(true); }
            var since = Stopwatch.StartNew();
            while (!Into(tmp, path))
            {
                var e = new Win32Exception();
                if (since.ElapsedMilliseconds > 1000) throw new IOException(e.Message + ": " + path, e);
                Thread.Sleep(5);                                                // being read
            }
        }
        catch { try { File.Delete(tmp); } catch { } throw; }
    }
#if LINUX
    static bool Into(string from, string to) { File.Move(from, to, true); return true; }
#else
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool MoveFileEx(string from, string to, int how);
    static bool Into(string from, string to) { return MoveFileEx(from, to, 1 /* MOVEFILE_REPLACE_EXISTING */); }
#endif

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

// One at a time, across programs and threads: for a file that is read, changed and written back. With "using".
// "Settings": settings.json (below). "Config": GlazeWM's config.yaml, which the helper, Settings, mado and Set-MadomakaseTheme.ps1 change
public sealed class InTurn : IDisposable
{
    readonly Mutex one;

    public InTurn(string name)
    {
        bool mine = false;
        try { one = new Mutex(false, @"Local\MadomakaseHelper." + name); mine = one.WaitOne(5000); }
        catch (AbandonedMutexException) { mine = true; }                        // its program ended meanwhile
        catch (UnauthorizedAccessException) { }                                 // one with admin rights has it
        if (mine) return;
        if (one != null) one.Dispose();
        throw new IOException("Another program is writing to the file. Try again");
    }

    public void Dispose() { one.ReleaseMutex(); one.Dispose(); }
}

// Settings for MadomakaseHelper's own widgets (%LOCALAPPDATA%\MadomakaseHelper\settings.json), written by MadomakaseSettings.
// Several programs change them, each with Load, a change and Save. So Load remembers what the file said, and Save puts only what
// is different since then into the file as it is by now: what another program saved meanwhile stays.
public static class HelperSettings
{
    sealed class Loaded : Dictionary<string, object>
    {
        public string Text = "";                                                // what the file said; "": there was none
        public string Unread;                                                   // it is there, and could not be read: why not
        public Loaded() { }
        public Loaded(Dictionary<string, object> all) : base(all) { }
    }

    public static string FilePath
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MadomakaseHelper", "settings.json"); }
    }

    const string Damaged = "The settings cannot be read, so nothing was saved. Run the setup again: it brings back the last good ones", InUse = "Another program is writing to the file. Try again";

    // cannot be read: everything as if nothing was set, but Save refuses
    public static Dictionary<string, object> Load()
    {
        for (int i = 0; i < 10; i++)
            try
            {
                // while Save replaces it, it is gone for a moment
                if (!File.Exists(FilePath)) using (new InTurn("Settings")) if (!File.Exists(FilePath)) return new Loaded();
                string text = Json.ReadText(FilePath);
                return new Loaded(Read(text)) { Text = text };
            }
            catch (IOException) { Thread.Sleep(20); }                           // somebody has it open
            catch { return new Loaded { Unread = Damaged }; }
        return new Loaded { Unread = InUse };
    }

    static Dictionary<string, object> Read(string text)
    {
        var all = Json.Parse(text) as Dictionary<string, object>;
        if (all == null) throw new InvalidDataException("no settings");
        return all;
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

    // Throws an IOException when the file is there and cannot be read: written anew, all other settings would be gone
    public static void Save(Dictionary<string, object> s)
    {
        var mine = s as Loaded;
        if (mine != null && mine.Unread != null) throw new IOException(mine.Unread);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        using (new InTurn("Settings"))
        {
            var all = s;
            string text = mine == null || !File.Exists(FilePath) ? "" : Text();
            if (text != "" && text != mine.Text)
            {
                try { all = Read(text); } catch (Exception e) { throw new IOException(Damaged, e); }
                Changes(mine.Text == "" ? new Dictionary<string, object>() : Read(mine.Text), s, all);
            }
            Json.WriteFile(FilePath, all);
            if (mine != null) mine.Text = Json.Write(s) + "\n";                 // the next time only what is new since now
        }
    }

    static string Text()
    {
        for (int i = 0; ; i++) try { return Json.ReadText(FilePath); } catch (IOException) { if (i == 20) throw; Thread.Sleep(25); }
    }

    // what is different in s from what it was, into now
    static void Changes(Dictionary<string, object> was, Dictionary<string, object> s, Dictionary<string, object> now)
    {
        foreach (var key in was.Keys) if (!s.ContainsKey(key)) now.Remove(key);
        foreach (var p in s)
        {
            object old = Json.Get(was, p.Key), there = Json.Get(now, p.Key);
            if (was.ContainsKey(p.Key) && Json.Write(old) == Json.Write(p.Value)) continue;
            if (Json.Obj(old) != null && Json.Obj(p.Value) != null && Json.Obj(there) != null) Changes(Json.Obj(old), Json.Obj(p.Value), Json.Obj(there));
            else now[p.Key] = p.Value;
        }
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
