// FlowPlugin: the plugin for Flow Launcher (Madomakase.Pages.dll): the pages of madomakase Settings among its results, by their
// names: "update" finds Madomakase Updates and Windows Update. "mado" in front shows nothing but them: "mado" lists all, "mado gaps"
// also looks at the lines below the names. Only the pages: single settings are found by the search in Settings itself (Finder.cs).
//
// It runs inside Flow Launcher, so a search starts no program: nothing is read but the time of settings.json, and that file only
// when it has changed. How well a name fits, Flow Launcher says itself, as for its own results.
//
// The pages stand here once more, as Settings itself would take too long to start. tools/Test-Project.ps1 compares the two.
// Built by Install-FlowPlugin (setup/Steps.ps1) with the files of the Flow Launcher that is installed: .NET 9, but with Windows' own
// compiler, so C# 5, ASCII only, and IAsyncPlugin (that compiler does not know the kind of interface that IPlugin is).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Flow.Launcher.Plugin;

// Windows' own libraries come from Windows' own folder, never from the one this file is in
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

public class FlowPlugin : IAsyncPlugin
{
    sealed class Item
    {
        public readonly string Key, Title, Text; public readonly char Icon;
        public string Name, Line;                                // as they are shown: in the language of madomakase
        public Item(string key, string title, string text, int icon) { Key = key; Title = Name = title; Text = Line = text; Icon = (char)icon; }
    }

    // as in the menu of Settings, in its order. The number is the sign in Windows' own icon font
    static readonly Item[] Pages =
    {
        new Item("themes", "Themes", "Colours for GlazeWM borders, the bar, Windows Terminal, Flow Launcher, browsers and the wallpaper.", 0xE790),
        new Item("modes", "Modes", "Tiled windows, or floating ones with a dock: as on a Mac, or as on plain Windows.", 0xE7C4),
        new Item("wallpaper", "Wallpaper", "The picture on the desktop: choose one, add your own, or let it change by itself.", 0xE91B),
        new Item("bar", "Bar", "What the bar shows, where, and how it looks.", 0xE90E),
        new Item("tray", "Tray", "Which icons the system tray on the bar shows (on the Windows main display).", 0xE71D),
        new Item("dock", "Dock", "A small dock at the bottom of the screen for programs, commands and shortcuts.", 0xE75B),
        new Item("windows", "Windows", "Gaps, borders and how focus follows the mouse. GlazeWM reloads its config by itself.", 0xE737),
        new Item("workspaces", "Workspaces", "Tiling layout per workspace. Turn tiling off to keep a workspace floating; it is remembered.", 0xF0E2),
        new Item("keybindings", "Keybindings", "Enter or double-click to change, Del to remove. GlazeWM reloads by itself.", 0xE765),
        new Item("terminal", "Terminal", "Which one opens, and how it looks. Colours and font: Themes page.", 0xE756),
        new Item("ai", "AI", "The AIs that Win+Shift+A offers, and the AI widget that answers on the bar (Win+A).", 0xE99A),
        new Item("voice", "Voice", "Speak instead of typing. What you say stays on this PC.", 0xE720),
        new Item("sound", "Sound", "Output and input devices and their volume.", 0xE767),
        new Item("network", "Network", "Connection status and Wi-Fi networks.", 0xE968),
        new Item("notifications", "Notifications", "Who shows the notifications of Windows and your apps, and which ones.", 0xEA8F),
        new Item("calendar", "Calendar", "What you see with a click on the time or the date on the bar.", 0xE787),
        new Item("sync", "Sync Devices", "Your tasks and your calendar on all your PCs and on your phone.", 0xE895),
        new Item("own", "Make your own", "Describe a theme, widget, tool, shortcut or window rule, and your coding agent makes it.", 0xE70F),
        new Item("system", "System", "Restart parts of the desktop and open the config files.", 0xE770),
        new Item("software", "Software and Tools", "Good to have, and what some features need. Install it from here.", 0xE74C),
        new Item("winupdate", "Windows Update", "When Windows gets its updates. This changes Windows, not madomakase.", 0xE895),
        new Item("health", "Health", "Is everything of madomakase there and running? Looked up when you open this page.", 0xE95E),
        new Item("updates", "Madomakase Updates", "New versions of Madomakase itself. For Windows see Windows Update in the menu.", 0xE896),
        new Item("feedback", "Feedback", "Report a problem or suggest something, on madomakase's page on GitHub.", 0xED15),
        new Item("welcome", "Quick start", "The guide for the first steps, the shortcut sheet, what is new.", 0xE82D),
    };

    // shown for "mad": the word that leaves everything else out
    const string Tag = "mado", TagText = "Only the pages of Madomakase Settings: all of them, or go on typing, e.g. mado bar";
    static string tagLine = TagText;

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);

    static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MadomakaseHelper"); } }

    PluginInitContext flow;
    public Task InitAsync(PluginInitContext context) { flow = context; try { FlowDock.Wrong = e => context.API.LogException("madomakase", "the search in the dock", e); FlowDock.Start(); } catch (Exception) { } return Task.CompletedTask; }

    public Task<List<Result>> QueryAsync(Query query, CancellationToken token)
    {
        string word = (query.Search ?? "").Trim();
        bool asked = !string.IsNullOrEmpty(query.get_ActionKeyword());                              // after "mado": all of them, and the lines below the names count
        var found = new List<Result>();
        if (!asked && word.Length < 2) return Task.FromResult(found);
        Look();
        if (!asked && word.Length > 2 && "madomakase".StartsWith(word, StringComparison.OrdinalIgnoreCase))
            found.Add(new Result { Title = Tag, SubTitle = tagLine, IcoPath = "icon.png", Score = 200, Action = c => { flow.API.ChangeQuery(Tag + " ", false); return false; } });
        for (int i = 0; i < Pages.Length && !token.IsCancellationRequested; i++)
        {
            var p = Pages[i];
            if (noAi && p.Key == "own") continue;                     // Settings does not have them then
            int score = 0;
            List<int> bold = null;
            if (word.Length > 0)
            {
                var name = flow.API.FuzzySearch(word, p.Name);
                // by its English name, too, and "updates" finds Windows Update
                var other = p.Name == p.Title ? name : flow.API.FuzzySearch(word, p.Title);
                if (!other.IsSearchPrecisionScoreMet() && word.Length > 3 && word.EndsWith("s", StringComparison.OrdinalIgnoreCase)) other = flow.API.FuzzySearch(word.Substring(0, word.Length - 1), p.Title);
                if (name.IsSearchPrecisionScoreMet()) { score = 1000 + name.Score; bold = name.MatchData; }
                else if (other.IsSearchPrecisionScoreMet()) score = 1000 + other.Score;
                else if (!asked || !flow.API.FuzzySearch(word, p.Line).IsSearchPrecisionScoreMet()) continue;
                // among other results as Flow Launcher counts there; the line says whose page it is
                if (!asked) score -= 1000;
            }
            found.Add(Show(p, asked ? score * 100 + Pages.Length - i : score, bold, asked ? p.Line : Tag + ": " + p.Line));
        }
        return Task.FromResult(found);
    }

    // C# 5 cannot set it: it may only be set while a result is made. Without it the results have our icon
    static readonly System.Reflection.PropertyInfo glyph = typeof(Result).GetProperty("Glyph");

    Result Show(Item p, int score, List<int> bold, string line)
    {
        var r = new Result
        {
            Title = p.Name, SubTitle = line, IcoPath = "icon.png",
            Score = score, TitleHighlightData = bold, Action = c => { Open(p); return true; }
        };
        if (glyph != null) glyph.SetValue(r, new GlyphInfo("/Resources/#Segoe Fluent Icons", p.Icon.ToString()), null);
        return r;
    }

    // through the shell, so that Settings does not hang on to anything of Flow Launcher
    void Open(Item p)
    {
        AllowSetForegroundWindow(-1);                            // Settings that is open already comes to the front
        try { using (Process.Start(new ProcessStartInfo(Path.Combine(Folder, "MadomakaseSettings.exe"), "--page " + p.Key) { UseShellExecute = true, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) })) { } }
        catch (Exception e) { flow.API.ShowMsg("madomakase", e.Message, ""); }
    }

    // ---------------------------------------------------------------- language, and whether AI is switched off
    readonly object one = new object();
    DateTime seen = DateTime.MinValue;
    bool noAi;

    void Look()
    {
        lock (one)
        {
            string file = Path.Combine(Folder, "settings.json");
            var now = File.GetLastWriteTimeUtc(file);            // a file that is not there has a time, too
            if (now == seen) return;
            bool de = false, off = false;
            try
            {
                using (var d = JsonDocument.Parse(File.ReadAllText(file)))
                {
                    JsonElement v;
                    de = d.RootElement.TryGetProperty("language", out v) && v.ValueKind == JsonValueKind.String && v.GetString() == "de";
                    off = d.RootElement.TryGetProperty("ai", out v) && v.ValueKind == JsonValueKind.Object && v.TryGetProperty("disabled", out v) && v.ValueKind == JsonValueKind.True;
                }
            }
            catch (FileNotFoundException) { }
            catch (Exception) { return; }                        // being written: with the next letter
            noAi = off;
            var german = de ? German() : new Dictionary<string, string>();
            foreach (var p in Pages) { p.Name = german.ContainsKey(p.Title) ? german[p.Title] : p.Title; p.Line = german.ContainsKey(p.Text) ? german[p.Text] : p.Text; }
            tagLine = german.ContainsKey(TagText) ? german[TagText] : TagText;
            seen = now;
        }
    }

    // only the lines for the pages
    static Dictionary<string, string> German()
    {
        var want = new HashSet<string>(Pages.SelectMany(p => new[] { p.Title, p.Text })) { TagText };
        var got = new Dictionary<string, string>();
        try
        {
            foreach (string line in File.ReadLines(Path.Combine(Folder, "lang-de.txt"), Encoding.UTF8))
            {
                int i = line.IndexOf(" = ", StringComparison.Ordinal);
                if (i > 0 && want.Contains(line.Substring(0, i))) got[line.Substring(0, i)] = line.Substring(i + 3);
            }
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
        return got;
    }
}
