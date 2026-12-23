// Terminals: Windows Terminal or Alacritty. Which one opens (Win+Enter, the bar's Terminal widget, SSH, AI agents) is
// settings.json "terminal": "alacritty"; without it, or where Alacritty is not installed, Windows Terminal.
//
//   OmarchyHelper.exe --terminal                   a new window of it, in the home folder (Win+Enter)
//   OmarchyHelper.exe --terminal <program> [...]   with that program in it, for shortcuts of the user's own
//
// How they look is set in Settings > Terminal. Windows Terminal: in its own settings.json. Alacritty: settings.json
// "alacritty" of winomarchy, written as TOML next to it; the colours come from the theme (Set-OmarchyTheme.ps1, in the
// theme's folder). The user's own alacritty.toml only gets a line that imports the two, so what else is in there stays and wins.
// Shared by OmarchyHelper and OmarchySettings. C# 5, ASCII only.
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
        if (alacritty != null)
            Run(alacritty, "--title " + Quote(title) + " --working-directory " + Quote(folder ?? Home) + " -e " + Part(program) + string.Concat(args.Select(a => " " + Part(a))));
        else
            // Windows Terminal reads ; as the start of another command
            Run("wt.exe", ("-w new new-tab --title " + Quote(title) + (folder == null ? "" : " -d " + Quote(folder)) + " " + Quote(program) + string.Concat(args.Select(a => " " + Quote(a)))).Replace(";", "\\;"));
    }

    static void Run(string exe, string arguments) { using (Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = true, WorkingDirectory = Home })) { } }

    // --terminal
    public static int Command(string[] with)
    {
        if (with.Length > 0) { try { Open(Path.GetFileNameWithoutExtension(with[0]), null, with[0], with.Skip(1).ToArray()); return 0; } catch (System.ComponentModel.Win32Exception) { return 1; } }
        string alacritty = Chosen ? Alacritty : null;
        foreach (string exe in new[] { alacritty, "wt.exe", "powershell.exe" })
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
    static string Colours { get { return Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "OmarchyTheme", "alacritty.toml"); } }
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

    // Percent. With NVIDIA's driver Alacritty gets no window that can be see-through and would only turn darker, so Fader.cs does
    // it for its windows, and Alacritty itself draws them solid.
    public static int Opacity(Dictionary<string, object> s) { return Range(Json.Get(Json.Get(s, LookKey), "opacity"), 90, 20, 100); }

    // winomarchy's options and the import. Nothing where Alacritty is not installed.
    public static void Write()
    {
        if (Alacritty == null) return;
        var s = HelperSettings.Load();
        var a = Json.Get(s, LookKey);
        int padding = Range(Json.Get(a, "padding"), 14, 0, 60);
        string shape = Json.Get(a, "cursor") as string, name = Json.Get(a, "shell") as string;
        var programs = Programs();
        var shell = programs.Any(p => p.Key == name) ? programs.First(p => p.Key == name).Value : programs[0].Value;
        File.WriteAllText(Own, string.Join("\n", new[]
        {
            "# Written by winomarchy (Settings > Terminal), changes here are lost. Your own options go into",
            "# %APPDATA%\\alacritty\\alacritty.toml: what is there wins.",
            "[window]",
            "padding = { x = " + padding + ", y = " + padding + " }",
            "dynamic_padding = true",
            "opacity = 1.0",
            "decorations = " + Text(Json.Bool(Json.Get(a, "bar"), true) ? "Full" : "None"),
            "",
            "[font]",
            "size = " + Range(Json.Get(a, "size"), 11, 6, 40),
            "normal = { family = " + Text(Fonts.Chosen(s)) + " }",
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
            "[terminal]",
            "shell = { program = " + Text(shell[0]) + ", args = [" + string.Join(", ", shell.Skip(1).Select(Text)) + "] }",
            ""
        }), new UTF8Encoding(false));
        Import();
    }

    static int Range(object v, int standard, int min, int max) { return Math.Max(min, Math.Min(max, Json.Int(v, standard))); }

    static void Import()
    {
        string both = Text(Colours) + ", " + Text(Own), line = "import = [" + both + "]";
        if (!File.Exists(Users))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Users));
            File.WriteAllText(Users, "# Your own options for Alacritty: https://alacritty.org/config-alacritty.html\n# They win over those of the two files here, the colours of the theme and Settings > Terminal.\n[general]\n" + line + "\n", new UTF8Encoding(false));
            return;
        }
        string text = File.ReadAllText(Users, Encoding.UTF8);
        if (text.Contains(Text(Own))) return;
        string kept = Users + ".before-winomarchy";
        if (!File.Exists(kept)) File.Copy(Users, kept);
        var list = new Regex(@"(?m)^(\s*(?:general\s*\.\s*)?import\s*=\s*\[)");
        var general = new Regex(@"(?m)^(\s*\[general\][^\n]*\n)");
        text = list.IsMatch(text) ? list.Replace(text, m => m.Value + both + ", ", 1)                  // before theirs, so that theirs win
            : general.IsMatch(text) ? general.Replace(text, m => m.Value + line + "\n", 1)
            : text.TrimEnd() + "\n\n[general]\n" + line + "\n";
        File.WriteAllText(Users, text, new UTF8Encoding(false));
    }
}
