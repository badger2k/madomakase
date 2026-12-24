// Wallpaper: the pictures there are, which one is on the desktop, and changing it by itself.
//
// Pictures\Wallpapers has a folder per theme (Set-MadomakaseTheme.ps1 fetches its pictures into it) and "My wallpapers" for the
// ones added in Settings > Wallpaper. settings.json "wallpaper":
//   "from"     which ones to go through: "theme" (default), "mine" or "all". With "mine" a new theme leaves the picture alone.
//   "cycle"    true: change by itself, every "minutes"; "shuffle": in any order
//   "file"     chosen by hand and not one of the theme's: stays until the next change, also over an update
//   "fade"     false: no transition (WallpaperFade.cs)
//   "each"     true: another one on each monitor. Windows keeps which; a new theme gives each one of its own
//   "removed"  names of the theme's pictures that were removed: not fetched or shown again
//
//   MadomakaseHelper.exe --wallpaper next      the next one of "from"
//   MadomakaseHelper.exe --wallpaper release   "file" no longer holds (a new theme was chosen)
// Shared by MadomakaseHelper and MadomakaseSettings (WallpaperPage.cs). C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

public static class Wallpaper
{
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string file);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out RECT rect);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
    }
    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] class DesktopWallpaper { }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    // the monitors that are on, from left to right: Windows' names for them
    public static List<string> Monitors()
    {
        var found = new List<KeyValuePair<RECT, string>>();
        try
        {
            var w = (IDesktopWallpaper)new DesktopWallpaper();
            for (uint i = 0; i < w.GetMonitorDevicePathCount(); i++)
                try
                {
                    string id = w.GetMonitorDevicePathAt(i);
                    RECT r;
                    w.GetMonitorRECT(id, out r);                          // fails for one that is not connected now
                    if (!string.IsNullOrEmpty(id) && r.Right > r.Left) found.Add(new KeyValuePair<RECT, string>(r, id));
                }
                catch (COMException) { }
        }
        catch { }
        return found.OrderBy(m => m.Key.Left).ThenBy(m => m.Key.Top).Select(m => m.Value).ToList();
    }
    public static string On(string monitor) { try { return ((IDesktopWallpaper)new DesktopWallpaper()).GetWallpaper(monitor) ?? ""; } catch { return ""; } }
    public static bool Each(Dictionary<string, object> s) { return Json.Bool(Json.Get(Config(s), "each"), false); }

    public const string Key = "wallpaper";
    static readonly string[] Types = { ".jpg", ".jpeg", ".png", ".bmp", ".webp" };

    public static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Wallpapers"); } }
    public static string Mine { get { return Path.Combine(Folder, "My wallpapers"); } }
    static string ThemeDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MadomakaseTheme"); } }
    static string StateFile { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "wallpaper.json"); } }

    // ---------------------------------------------------------------- what is chosen
    public static Dictionary<string, object> Config(Dictionary<string, object> s) { return Json.Obj(Json.Get(s, Key)) ?? new Dictionary<string, object>(); }
    public static string From(Dictionary<string, object> s) { string f = Json.Get(Config(s), "from") as string; return f == "mine" || f == "all" ? f : "theme"; }
    public static bool Cycles(Dictionary<string, object> s) { return Json.Bool(Json.Get(Config(s), "cycle"), false); }
    public static bool Shuffles(Dictionary<string, object> s) { return Json.Bool(Json.Get(Config(s), "shuffle"), false); }
    public static int Minutes(Dictionary<string, object> s) { return Math.Max(1, Json.Int(Json.Get(Config(s), "minutes"), 30)); }
    public static void Set(string key, object value)
    {
        var s = HelperSettings.Load();
        var c = Config(s);
        if (value == null) c.Remove(key); else c[key] = value;
        s[Key] = c;
        HelperSettings.Save(s);
    }

    // ---------------------------------------------------------------- the pictures
    static object Theme(out string slug)
    {
        slug = Json.Get(Json.ReadFile(Path.Combine(ThemeDir, "current.json")), "theme") as string ?? "";
        var all = Json.ReadFile(Path.Combine(ThemeDir, "themes.json"));
        return Json.Get(Json.Get(all, "themes") ?? all, slug);
    }
    public static string ThemeTitle { get { try { string s; return Json.Get(Theme(out s), "title") as string ?? s; } catch { return ""; } } }

    // the file name Set-MadomakaseTheme.ps1 gives a picture of the theme, without its type (a .webp becomes a .jpg)
    static string Leaf(string url)
    {
        string n = Path.GetFileName(Uri.UnescapeDataString(url.Split('/').Last()).Replace('/', '\\'));
        foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
        return Path.GetFileNameWithoutExtension(n);
    }
    static List<string> ThemeLeaves() { try { string s; return Json.List(Json.Get(Theme(out s), "backgrounds")).OfType<string>().Select(Leaf).ToList(); } catch { return new List<string>(); } }
    static HashSet<string> Removed(Dictionary<string, object> s) { return new HashSet<string>(Json.List(Json.Get(Config(s), "removed")).OfType<string>(), StringComparer.OrdinalIgnoreCase); }

    // pictures of the theme that are not on this PC yet
    public static int Missing()
    {
        var have = new HashSet<string>(In(Path.Combine(Folder, ThemeTitle)).Select(Path.GetFileNameWithoutExtension), StringComparer.OrdinalIgnoreCase);
        var gone = Removed(HelperSettings.Load());
        return ThemeLeaves().Count(l => !have.Contains(l) && !gone.Contains(l));
    }

    static List<string> In(string folder)
    {
        try { return Directory.Exists(folder) ? Directory.GetFiles(folder).Where(f => Types.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToList() : new List<string>(); }
        catch { return new List<string>(); }
    }

    public static List<string> List(string from)
    {
        if (from == "mine") return In(Mine);
        if (from == "theme") { string t = ThemeTitle; return t == "" ? new List<string>() : In(Path.Combine(Folder, t)); }
        var all = In(Mine);
        try { foreach (string d in Directory.GetDirectories(Folder).OrderBy(d => d, StringComparer.CurrentCultureIgnoreCase)) if (!string.Equals(d, Mine, StringComparison.OrdinalIgnoreCase)) all.AddRange(In(d)); } catch { }
        return all;
    }

    // GetWallpaper(null) is empty when the monitors have different ones
    public static string Current { get { string all = On(null); return all != "" ? all : Monitors().Select(On).FirstOrDefault() ?? ""; } }

    // ---------------------------------------------------------------- changing it
    // byHand: chosen in Settings. One of the theme's own is noted where the theme script looks (current.json), any other as "file".
    public static void Show(string file, bool byHand)
    {
        WallpaperFade.Run(delegate
        {
            var w = (IDesktopWallpaper)new DesktopWallpaper();
            w.SetPosition(4);                                             // fills the screen
            w.SetWallpaper(null, file);
        });
        Json.WriteFile(StateFile, new Dictionary<string, object> { { "file", file }, { "at", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) } });
        int own = -1;
        if (string.Equals(Path.GetDirectoryName(file), Path.Combine(Folder, ThemeTitle), StringComparison.OrdinalIgnoreCase))
            own = ThemeLeaves().FindIndex(l => string.Equals(l, Path.GetFileNameWithoutExtension(file), StringComparison.OrdinalIgnoreCase));
        if (own >= 0)
        {
            string state = Path.Combine(ThemeDir, "current.json");
            var c = Json.ReadFile(state);
            c["background"] = own;
            Json.WriteFile(state, c);
        }
        string keep = own >= 0 || !byHand && From(HelperSettings.Load()) == "theme" ? null : file;
        if (keep != (Json.Get(Config(HelperSettings.Load()), "file") as string)) Set("file", keep);
    }

    static void Note(string file) { Json.WriteFile(StateFile, new Dictionary<string, object> { { "file", file }, { "at", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) } }); }

    public static void ShowOn(string monitor, string file)
    {
        WallpaperFade.Run(delegate
        {
            var w = (IDesktopWallpaper)new DesktopWallpaper();
            w.SetPosition(4);
            w.SetWallpaper(monitor, file);
        });
        Note(file);
    }

    // every monitor the ones after those shown now, each another one as far as there are enough
    static bool NextEach(List<string> all, List<string> monitors, bool shuffle)
    {
        int at = monitors.Select(m => all.FindIndex(f => string.Equals(f, On(m), StringComparison.OrdinalIgnoreCase))).Max();
        var order = Enumerable.Range(1, all.Count).Select(i => all[(at + i) % all.Count]).ToList();
        if (shuffle)
        {
            var now = new HashSet<string>(monitors.Select(On), StringComparer.OrdinalIgnoreCase);
            order = order.OrderBy(f => now.Contains(f) ? 1 : 0).ThenBy(f => random.Next()).ToList();      // those shown now last
        }
        WallpaperFade.Run(delegate { for (int i = 0; i < monitors.Count; i++) ShowOn(monitors[i], order[i % order.Count]); });
        return true;
    }

    static readonly Random random = new Random();
    public static bool Next()
    {
        var s = HelperSettings.Load();
        var all = List(From(s));
        if (all.Count == 0) return false;
        if (Each(s)) { var monitors = Monitors(); if (monitors.Count > 1) return NextEach(all, monitors, Shuffles(s)); }
        string now = Current;
        int i = all.FindIndex(f => string.Equals(f, now, StringComparison.OrdinalIgnoreCase));
        if (all.Count == 1 && i == 0) return true;
        int next = (i + 1) % all.Count;
        if (Shuffles(s) && all.Count > 2) do next = random.Next(all.Count); while (next == i);
        Show(all[next], false);
        return true;
    }

    // since it was changed last, by whatever of madomakase did it
    static DateTime Changed
    {
        get
        {
            DateTime t;
            try { if (DateTime.TryParse(Json.Get(Json.ReadFile(StateFile), "at") as string, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) return t; } catch { }
            return DateTime.MinValue;
        }
    }

    static System.Threading.Timer timer;
    public static void Start(Action<string> log, Func<bool> busy)          // the running helper
    {
        timer = new System.Threading.Timer(delegate
        {
            try
            {
                var s = HelperSettings.Load();
                if (Cycles(s) && !busy() && DateTime.UtcNow - Changed >= TimeSpan.FromMinutes(Minutes(s)) - TimeSpan.FromSeconds(5)) Next();
            }
            catch (Exception e) { log(ErrorLog.Add("wallpaper", e)); }
        }, null, 20000, 30000);
    }

    public static int Command(string what)
    {
        if (what == "next") { bool there = Next(); WallpaperFade.Finish(); return there ? 0 : 1; }
        if (what == "cover") { WallpaperFade.Cover(); return 0; }
        if (what == "release") { if (Json.Get(Config(HelperSettings.Load()), "file") != null) Set("file", null); return 0; }
        return 2;
    }

    // ---------------------------------------------------------------- adding and removing
    public static List<string> Add(IEnumerable<string> files)
    {
        var added = new List<string>();
        Directory.CreateDirectory(Mine);
        foreach (string f in files)
        {
            if (!Types.Contains(Path.GetExtension(f).ToLowerInvariant())) continue;
            string name = Path.GetFileNameWithoutExtension(f), to = Path.Combine(Mine, Path.GetFileName(f));
            for (int n = 2; File.Exists(to); n++) { if (new FileInfo(to).Length == new FileInfo(f).Length) { to = null; break; } to = Path.Combine(Mine, name + " " + n + Path.GetExtension(f)); }
            if (to == null) continue;                                     // it is there already
            File.Copy(f, to);
            added.Add(to);
        }
        return added;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT { public IntPtr hwnd; public uint func; public string from, to; public ushort flags; public bool aborted; public IntPtr maps; public string title; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

    // into the Recycle Bin; one of a theme is not fetched again
    public static bool Remove(string file)
    {
        if (!Path.GetFullPath(file).StartsWith(Folder + "\\", StringComparison.OrdinalIgnoreCase)) return false;
        var op = new SHFILEOPSTRUCT { func = 3 /* delete */, from = file + "\0\0", flags = 0x40 | 0x10 | 0x4 | 0x400 /* undo, no questions */ };
        if (SHFileOperation(ref op) != 0 || File.Exists(file)) return false;
        if (!string.Equals(Path.GetDirectoryName(file), Mine, StringComparison.OrdinalIgnoreCase))
        {
            var gone = Removed(HelperSettings.Load());
            gone.Add(Path.GetFileNameWithoutExtension(file));
            Set("removed", gone.OrderBy(x => x).Cast<object>().ToList());
        }
        return true;
    }
}
