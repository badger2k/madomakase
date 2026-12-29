// Terminals: Windows Terminal or Alacritty. Which one opens (Win+Enter, the bar's Terminal widget, SSH, AI agents) is
// settings.json "terminal": "alacritty"; without it, or where Alacritty is not installed, Windows Terminal.
//
//   MadomakaseHelper.exe --terminal                   a new window of it, in the home folder (Win+Enter)
//   MadomakaseHelper.exe --terminal <program> [...]   with that program in it, for shortcuts of the user's own
//
// How they look is set in Settings > Terminal, for both at once: in Windows Terminal's own settings.json, and translated from
// there for Alacritty (Translate; also when it opens, so changes made in Windows Terminal itself count): settings.json "alacritty" of madomakase, written as TOML next to it; the colours come from the theme (Set-MadomakaseTheme.ps1, in the
// theme's folder). The user's own alacritty.toml only gets a line that imports the two, so what else is in there stays and wins.
// Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class Terminals
{
    public const string Key = "terminal", LookKey = "alacritty";

    static string Folder(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }
    static string Home { get { return Folder(Environment.SpecialFolder.UserProfile); } }

    // where Alacritty is; null: not installed
    public static string Alacritty
    {
        get
        {
            string f = Path.Combine(Folder(Environment.SpecialFolder.ProgramFiles), "Alacritty", "alacritty.exe");
            return File.Exists(f) ? f : Ai.Tool("alacritty");
        }
    }

    public static bool Chosen { get { return Json.Get(HelperSettings.Load(), Key) as string == "alacritty"; } }

    // ---------------------------------------------------------------- opening
    // one argument as Windows programs read their command line
    public static string Quote(string a)
    {
        var b = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in a)
        {
            if (c == '\\') { slashes++; continue; }
            b.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
            slashes = 0;
        }
        return b.Append('\\', slashes * 2).Append('"').ToString();
    }

    // Alacritty puts the parts of the command together again without quotes: they go along as text, where they are needed
    static string Part(string a) { return a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0 ? Quote(a) : Quote(Quote(a)); }

    // A program in a new window. Throws where there is no terminal.
    public static void Open(string title, string folder, string program, params string[] args)
    {
        string alacritty = Chosen ? Alacritty : null;
        if (alacritty != null) Fresh();
        if (alacritty != null)
            Run(alacritty, "--title " + Quote(title) + " --working-directory " + Quote(folder ?? Home) + " -e " + Part(program) + string.Concat(args.Select(a => " " + Part(a))));
        else
            // Windows Terminal reads ; as the start of another command
            Run("wt.exe", ("-w new new-tab --title " + Quote(title) + (folder == null ? "" : " -d " + Quote(folder)) + " " + Quote(program) + string.Concat(args.Select(a => " " + Quote(a)))).Replace(";", "\\;"));
    }

    // ssh and sftp. Alacritty closes as soon as its program ends, and why ssh gave up (wrong password, no answer, another key)
    // would be gone unread: then "press any key" comes first. 255 is an error of ssh itself; after "exit" the window closes.
    // Windows Terminal keeps such a window by itself. The arguments are checked in Remote.cs (Clean): nothing in them means anything to cmd.
    public static void OpenSsh(string title, string exe, string[] args)
    {
        if (!Chosen || Alacritty == null || args.Concat(new[] { exe }).Any(a => !Regex.IsMatch(a, @"\A[A-Za-z0-9_.:@\\-]+\z"))) { Open(title, null, exe, args); return; }
        Open(title, null, Path.Combine(Environment.SystemDirectory, "cmd.exe"), new[] { "/d", "/c", exe }.Concat(args).Concat(new[] { "&", "if", "errorlevel", "255", "pause" }).ToArray());
    }

    // the next one gets admin rights, after Windows' own question (Shells.cs). "No" to it: Win32Exception 1223
    public static bool AsAdmin;
    public static void Run(string exe, string arguments)
    {
        var start = new ProcessStartInfo(exe, arguments) { UseShellExecute = true, WorkingDirectory = Home };
        if (AsAdmin) Elevated.Chosen(start);
        using (Process.Start(start)) { }
    }

    // --terminal
    public static int Command(string[] with)
    {
        if (with.Length > 0) { try { Open(Path.GetFileNameWithoutExtension(with[0]), null, with[0], with.Skip(1).ToArray()); return 0; } catch (System.ComponentModel.Win32Exception) { return 1; } }
        string alacritty = Chosen ? Alacritty : null;
        if (alacritty != null) Fresh();
        foreach (string exe in new[] { alacritty, "wt.exe", Trusted.PowerShell })
            try { if (exe != null) { Run(exe, ""); return 0; } } catch (System.ComponentModel.Win32Exception) { }
        return 1;
    }

    // ---------------------------------------------------------------- Windows Terminal's settings
    public static IEnumerable<string> Files
    {
        get
        {
            string local = Folder(Environment.SpecialFolder.LocalApplicationData);
            return new[] { @"Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json", @"Packages\Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe\LocalState\settings.json", @"Microsoft\Windows Terminal\settings.json" }
                .Select(f => Path.Combine(local, f)).Where(File.Exists);
        }
    }

    static Dictionary<string, object> Read(string file)
    {
        // comments go, as with every change of the theme
        return Json.Obj(Json.Parse(string.Join("\n", File.ReadAllText(file, Encoding.UTF8).Split('\n').Where(l => !Regex.IsMatch(l, @"^\s*//")))));
    }

    static Dictionary<string, object> Child(Dictionary<string, object> of, string key)
    {
        var c = Json.Obj(Json.Get(of, key));
        if (c == null) of[key] = c = new Dictionary<string, object>();
        return c;
    }

    // all of it, and what counts for every profile; null: no Windows Terminal, or it has not been started yet
    public static Dictionary<string, object> Settings { get { string f = Files.FirstOrDefault(); try { return f == null ? null : Read(f); } catch { return null; } } }
    public static object Defaults(Dictionary<string, object> all) { return Json.Get(Json.Get(all, "profiles"), "defaults"); }

    public static void Change(Action<Dictionary<string, object>, Dictionary<string, object>> what)
    {
        foreach (string f in Files.ToList())
        {
            var all = Read(f);
            if (all == null || Json.Get(all, "profiles") != null && Json.Obj(Json.Get(all, "profiles")) == null) continue;       // very old: a plain list
            what(all, Child(Child(all, "profiles"), "defaults"));
            Json.WriteFile(f, all);
        }
    }

    public static void ChangeFont(Action<Dictionary<string, object>> what) { Change((all, d) => what(Child(d, "font"))); }

    // ---------------------------------------------------------------- Alacritty's
    static string Own { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "alacritty.toml"); } }
    static string Colours { get { return Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "MadomakaseTheme", "alacritty.toml"); } }
    public static string Users { get { return Path.Combine(Folder(Environment.SpecialFolder.ApplicationData), "alacritty", "alacritty.toml"); } }

    public static readonly string[] Shapes = { "Block", "Beam", "Underline" };

    // what it starts: PowerShell 7 where that is installed; an argument each
    public static List<KeyValuePair<string, string[]>> Programs()
    {
        var l = new List<KeyValuePair<string, string[]>>();
        bool seven = File.Exists(Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\pwsh.exe")) || Ai.Tool("pwsh") != null;
        if (seven) l.Add(new KeyValuePair<string, string[]>("PowerShell 7", new[] { "pwsh.exe", "-NoLogo" }));
        l.Add(new KeyValuePair<string, string[]>("Windows PowerShell", new[] { "powershell.exe", "-NoLogo" }));
        l.Add(new KeyValuePair<string, string[]>("cmd", new[] { "cmd.exe" }));
        using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss"))
            if (k != null && k.SubKeyCount > 0) l.Add(new KeyValuePair<string, string[]>("WSL", new[] { "wsl.exe", "--cd", "~" }));
        return l;
    }

    static string Text(string s) { return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }

    // ---------------------------------------------------------------- how big a new window of Alacritty is
    // as big as the last one that floated was made (TerminalSize.cs), else as Windows Terminal. Where windows tile it has no effect
    static string SizeFile { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "alacritty-size.json"); } }

    // columns and rows; the inside of the window in pixels, and how many of them are one at 100 %
    public static void KeepSize(int columns, int rows, int wide, int high, double scale)
    {
        if (columns < 20 || rows < 5 || columns > 1000 || rows > 500) return;
        double edges = 2 * Range(Json.Get(Json.Get(HelperSettings.Load(), LookKey), "padding"), 14, 0, 60);
        Json.WriteFile(SizeFile, new Dictionary<string, object> { { "columns", columns }, { "rows", rows }, { "wide", (int)Math.Round((wide / scale - edges) * 100 / columns) }, { "high", (int)Math.Round((high / scale - edges) * 100 / rows) } });
        Write();
    }

    delegate bool MonitorProc(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct MONITORINFO { public int cbSize, Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom, Flags; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc proc, IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [System.Runtime.InteropServices.DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);

    static string Size(int padding)
    {
        object kept = null;
        try { if (File.Exists(SizeFile)) kept = Json.ReadFile(SizeFile); } catch { }
        int columns = Range(Json.Get(kept, "columns"), 120, 20, 1000), rows = Range(Json.Get(kept, "rows"), 30, 5, 500);
        double wide = Json.Int(Json.Get(kept, "wide"), 0) / 100.0, high = Json.Int(Json.Get(kept, "high"), 0) / 100.0;
        // made on a big monitor that is not there now: no bigger than the biggest there is
        double w = 0, h = 0;
        MonitorProc each = delegate(IntPtr m, IntPtr dc, IntPtr r, IntPtr d)
        {
            var mi = new MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(MONITORINFO)) };
            uint dpi, y;
            if (!GetMonitorInfo(m, ref mi)) return true;
            if (GetDpiForMonitor(m, 0, out dpi, out y) != 0) dpi = 96;
            double x = (mi.WorkRight - mi.WorkLeft) * 96.0 / dpi;
            if (x > w) { w = x; h = (mi.WorkBottom - mi.WorkTop) * 96.0 / dpi; }
            return true;
        };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, each, IntPtr.Zero);
        if (wide > 0 && w > 0) columns = Math.Max(20, Math.Min(columns, (int)((w - 2 * padding) / wide)));
        if (high > 0 && h > 0) rows = Math.Max(5, Math.Min(rows, (int)((h - 2 * padding) / high)));
        return "dimensions = { columns = " + columns + ", lines = " + rows + " }";
    }

    // Percent. With NVIDIA's driver Alacritty gets no window that can be see-through and would only turn darker, so Fader.cs does
    // it for its windows, and Alacritty itself draws them solid.
    public static int Opacity(Dictionary<string, object> s) { return Range(Json.Get(Json.Get(s, LookKey), "opacity"), 90, 20, 100); }

    // ---------------------------------------------------------------- Windows Terminal's settings, for Alacritty
    public static List<object> Profiles(object all) { return Json.List(Json.Get(Json.Get(all, "profiles"), "list")); }
    // it opens without tabs and title bar
    public static bool Bare(object all) { return (Json.Get(all, "launchMode") as string ?? "").IndexOf("focus", StringComparison.OrdinalIgnoreCase) >= 0; }
    // "8, 4": the first number
    public static int First(object padding, int standard)
    {
        var m = Regex.Match(Convert.ToString(padding, CultureInfo.InvariantCulture) ?? "", @"\d+");
        int n;
        return m.Success && int.TryParse(m.Value, out n) ? n : standard;
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr CommandLineToArgvW(string line, out int count);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

    // what a profile of Windows Terminal starts, an argument each; null: only Windows Terminal can (Azure Cloud Shell ...)
    public static string[] Shell(object profile)
    {
        string source = Json.Get(profile, "source") as string ?? "", line = Json.Get(profile, "commandline") as string ?? "", name = Json.Get(profile, "name") as string ?? "", id = (Json.Get(profile, "guid") as string ?? "").ToLowerInvariant();
        if (line.Trim() != "")
        {
            int n;
            IntPtr p = CommandLineToArgvW(Environment.ExpandEnvironmentVariables(line.Trim()), out n);
            if (p == IntPtr.Zero) return null;
            try { return Enumerable.Range(0, n).Select(i => System.Runtime.InteropServices.Marshal.PtrToStringUni(System.Runtime.InteropServices.Marshal.ReadIntPtr(p, i * IntPtr.Size))).ToArray(); }
            finally { LocalFree(p); }
        }
        if (source == "Windows.Terminal.PowershellCore") return new[] { "pwsh.exe", "-NoLogo" };
        if (source == "Windows.Terminal.Wsl" || source == "Microsoft.WSL") return Regex.IsMatch(name, @"\A[A-Za-z0-9][\w.-]*\z") ? new[] { "wsl.exe", "-d", name, "--cd", "~" } : null;
        if (id == "{61c54bbd-c2c6-5271-96e7-009a87ff44bf}") return new[] { "powershell.exe", "-NoLogo" };
        if (id == "{0caa0dad-35be-5f56-a8ff-afceeeaa6101}") return new[] { "cmd.exe" };
        return null;
    }

    // Takes over what is set in Windows Terminal. Returns whether something was different.
    public static bool Translate()
    {
        var all = Settings;
        if (all == null || Alacritty == null) return false;
        var d = Defaults(all);
        var s = HelperSettings.Load();
        var a = Json.Obj(Json.Get(s, LookKey)) ?? new Dictionary<string, object>();
        string before = Json.Write(a), cursor = Json.Get(d, "cursorShape") as string ?? "bar";
        a["size"] = Json.Int(Json.Get(Json.Get(d, "font"), "size"), 12);
        a["padding"] = First(Json.Get(d, "padding"), 8);
        a["opacity"] = Json.Int(Json.Get(d, "opacity"), 100);
        a["bar"] = !Bare(all);
        a["cursor"] = cursor == "bar" ? "Beam" : cursor == "underscore" || cursor == "doubleUnderscore" ? "Underline" : "Block";
        a["history"] = Json.Int(Json.Get(d, "historySize"), 9001);
        a["copy"] = Json.Bool(Json.Get(all, "copyOnSelect"), false);
        string id = Json.Get(all, "defaultProfile") as string;
        var shell = Shell(Profiles(all).FirstOrDefault(p => id != null && Json.Get(p, "guid") as string == id));
        if (shell != null) a["shell"] = shell.Cast<object>().ToList();
        if (Json.Write(a) == before) return false;
        s[LookKey] = a;
        HelperSettings.Save(s);
        return true;
    }

    // before Alacritty opens; it opens in any case
    static void Fresh() { try { Translate(); Write(); } catch { } }

    // Once when the helper starts, so also after an update: Alacritty may be opened without us (Start menu). Only where
    // Settings > Terminal has written the options before.
    public static void AtStart() { if (File.Exists(Own)) Fresh(); }

    // madomakase's options and the import. Nothing where Alacritty is not installed.
    public static void Write()
    {
        if (Alacritty == null) return;
        var s = HelperSettings.Load();
        var a = Json.Get(s, LookKey);
        int padding = Range(Json.Get(a, "padding"), 14, 0, 60);
        string shape = Json.Get(a, "cursor") as string, name = Json.Get(a, "shell") as string;
        var programs = Programs();
        var set = Json.List(Json.Get(a, "shell")).OfType<string>().ToArray();                 // from a profile of Windows Terminal, else a name
        var shell = set.Length > 0 ? set : programs.Any(p => p.Key == name) ? programs.First(p => p.Key == name).Value : programs[0].Value;
        string text = string.Join("\n", new[]
        {
            "# Written by madomakase (Settings > Terminal), changes here are lost. Your own options go into",
            "# %APPDATA%\\alacritty\\alacritty.toml: what is there wins.",
            "[window]",
            "padding = { x = " + padding + ", y = " + padding + " }",
            "dynamic_padding = true",
            Size(padding),
            "opacity = 1.0",
            "decorations = " + Text(Json.Bool(Json.Get(a, "bar"), true) ? "Full" : "None"),
            "",
            "[font]",
            "size = " + Range(Json.Get(a, "size"), 11, 6, 40),
            "normal = { family = " + Text(Fonts.Terminal(Fonts.Chosen(s))) + " }",
            "",
            "[cursor]",
            "style = { shape = " + Text(Array.IndexOf(Shapes, shape) >= 0 ? shape : "Block") + ", blinking = " + Text(Json.Bool(Json.Get(a, "blink"), false) ? "On" : "Off") + " }",
            "",
            "[scrolling]",
            "history = " + Range(Json.Get(a, "history"), 10000, 0, 100000),
            "",
            "[selection]",
            "save_to_clipboard = " + (Json.Bool(Json.Get(a, "copy"), false) ? "true" : "false"),
            "",
            "# copy, paste, cut: a terminal cannot take text out of the line being typed, so cut copies what is marked with the mouse",
            "# and passes Ctrl+X on, with which PowerShell cuts what is marked with Shift+arrows",
            "[keyboard]",
            "bindings = [",
            "  { key = \"C\", mods = \"Control|Shift\", action = \"Copy\" },",
            "  { key = \"V\", mods = \"Control|Shift\", action = \"Paste\" },",
            "  { key = \"X\", mods = \"Control|Shift\", action = \"Copy\" },",
            "  { key = \"X\", mods = \"Control|Shift\", chars = \"\\u0018\" },",
            "  # Shift+Home and End mark up to there, as in Windows Terminal, and with Ctrl they scroll",
            "  { key = \"Home\", mods = \"Shift\", action = \"ReceiveChar\" },",
            "  { key = \"End\", mods = \"Shift\", action = \"ReceiveChar\" },",
            "  { key = \"Home\", mods = \"Control|Shift\", action = \"ScrollToTop\" },",
            "  { key = \"End\", mods = \"Control|Shift\", action = \"ScrollToBottom\" },",
            "  # Ctrl+Space: Alacritty sends a plain space for it on Windows. This is the key itself, down and up, as Windows' own",
            "  # console reads it: tmux and Emacs in WSL get their Ctrl+Space, and PowerShell its list of suggestions",
            "  { key = \"Space\", mods = \"Control\", chars = \"\\u001b[32;57;0;1;8;1_\\u001b[32;57;0;0;8;1_\" },",
            "]",
            "",
            "[terminal]",
            "shell = { program = " + Text(shell[0]) + ", args = [" + string.Join(", ", shell.Skip(1).Select(Text)) + "] }",
            ""
        });
        if (!File.Exists(Own) || File.ReadAllText(Own) != text) File.WriteAllText(Own, text, new UTF8Encoding(false));
        Import();
    }

    static int Range(object v, int standard, int min, int max) { return Math.Max(min, Math.Min(max, Json.Int(v, standard))); }

    static void Import()
    {
        // without themes: an empty file, or Alacritty complains each time
        if (HelperSettings.JustBar && !File.Exists(Colours)) File.WriteAllText(Colours, "# madomakase: the colours of the theme, none here\n", new UTF8Encoding(false));
        string both = Text(Colours) + ", " + Text(Own), line = "import = [" + both + "]";
        if (!File.Exists(Users))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Users));
            File.WriteAllText(Users, "# Your own options for Alacritty: https://alacritty.org/config-alacritty.html\n# They win over those of the two files here, the colours of the theme and Settings > Terminal.\n[general]\n" + line + "\n", new UTF8Encoding(false));
            return;
        }
        string text = File.ReadAllText(Users, Encoding.UTF8);
        if (text.Contains(Text(Own))) return;
        string kept = Users + ".before-madomakase";
        if (!File.Exists(kept)) File.Copy(Users, kept);
        var list = new Regex(@"(?m)^(\s*(?:general\s*\.\s*)?import\s*=\s*\[)");
        var general = new Regex(@"(?m)^(\s*\[general\][^\n]*\n)");
        text = list.IsMatch(text) ? list.Replace(text, m => m.Value + both + ", ", 1)                  // before theirs, so that theirs win
            : general.IsMatch(text) ? general.Replace(text, m => m.Value + line + "\n", 1)
            : text.TrimEnd() + "\n\n[general]\n" + line + "\n";
        File.WriteAllText(Users, text, new UTF8Encoding(false));
    }
}
