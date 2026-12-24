// FlowPlugin: the plugin for Flow Launcher (MadomakasePages.exe): "mado" lists the pages of madomakase Settings, "mado bar" finds
// one, and Enter opens it. Only the pages: single settings are found by the search in Settings itself (Finder.cs).
//
// Flow Launcher starts it for each question, with the question as its argument, and reads the answer from its output; both are
// JSON ("Executable" plugins). So nothing runs in between, and it is only asked after its own words (plugin.json): as a plugin
// for every search it would be started with each letter that is typed.
//
// The pages stand here once more, as Settings itself would take too long to start. tools/Test-Project.ps1 compares the two.
// Built with Json.cs by Install-FlowPlugin (setup/Steps.ps1). C# 5 / .NET Framework 4, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

static class FlowPlugin
{
    sealed class Item
    {
        public readonly string Key, Title, Text; public readonly char Icon;
        public Item(string key, string title, string text, int icon) { Key = key; Title = title; Text = text; Icon = (char)icon; }
    }

    // as in the menu of Settings, in its order. The number is the sign in Windows' own icon font
    static readonly Item[] Pages =
    {
        new Item("themes", "Themes", "Colours for GlazeWM borders, the bar, Windows Terminal, Flow Launcher, browsers and the wallpaper.", 0xE790),
        new Item("wallpaper", "Wallpaper", "The picture on the desktop: choose one, add your own, or let it change by itself.", 0xE91B),
        new Item("bar", "Bar", "What the bar shows, where, and how it looks.", 0xE90E),
        new Item("tray", "Tray", "Which icons the system tray on the bar shows (on the Windows main display).", 0xE71D),
        new Item("windows", "Windows", "Gaps, borders and how focus follows the mouse. GlazeWM reloads its config by itself.", 0xE737),
        new Item("workspaces", "Workspaces", "Tiling layout per workspace. Turn tiling off to keep a workspace floating; it is remembered.", 0xF0E2),
        new Item("keybindings", "Keybindings", "Enter or double-click to change, Del to remove. GlazeWM reloads by itself.", 0xE765),
        new Item("terminal", "Terminal", "Which one opens, and how it looks. Colours and font: Themes page.", 0xE756),
        new Item("ai", "AI", "Which AI services the bar's popup (Win+A) offers, and which model answers there.", 0xE99A),
        new Item("sandbox", "Docker Sandbox", "Coding agents in a small virtual machine, with only what you allow.", 0xE7B8),
        new Item("sound", "Sound", "Output and input devices and their volume.", 0xE767),
        new Item("network", "Network", "Connection status and Wi-Fi networks.", 0xE968),
        new Item("notifications", "Notifications", "Who shows the notifications of Windows and your apps, and which ones.", 0xEA8F),
        new Item("calendar", "Calendar", "Your events, with a click on the time or the date on the bar. They are only read.", 0xE787),
        new Item("own", "Make your own", "Describe a theme, widget, tool, shortcut or window rule, and your coding agent makes it.", 0xE70F),
        new Item("system", "System", "Restart parts of the desktop and open the config files.", 0xE770),
        new Item("software", "Software and Tools", "Good to have: for your programs, for Windows and for games.", 0xE74C),
        new Item("winupdate", "Windows Update", "When Windows gets its updates. This changes Windows, not madomakase.", 0xE895),
        new Item("health", "Health", "Is everything of madomakase there and running? Looked up when you open this page.", 0xE95E),
        new Item("updates", "madomakase updates", "New versions of madomakase itself. For Windows see Windows Update in the menu.", 0xE896),
        new Item("feedback", "Feedback", "Report a problem or suggest something, on madomakase's page on GitHub.", 0xED15),
        new Item("welcome", "Quick start", "The guide for the first steps, the shortcut sheet, what is new.", 0xE82D),
    };

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);

    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }

    static int Main(string[] args)
    {
        try
        {
            var asked = Json.Parse(args.Length > 0 ? args[0] : "{}");
            string method = Json.Get(asked, "method") as string ?? "", word = Json.List(Json.Get(asked, "parameters")).Select(o => o as string).FirstOrDefault() ?? "";
            if (method == "open") Open(word);
            else Answer(method == "query" ? Find(word) : new List<object>());                 // "context_menu": there is none
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }

    // only a page from the list ever gets into the command
    static void Open(string key)
    {
        var page = Pages.FirstOrDefault(p => p.Key == key);
        if (page == null) return;
        AllowSetForegroundWindow(-1);                            // Settings that is open already comes to the front
        // through the shell: started directly, Settings would keep our output open, and Flow Launcher waits for its end
        using (Process.Start(new ProcessStartInfo(Path.Combine(Folder, "MadomakaseSettings.exe"), "--page " + page.Key) { UseShellExecute = true })) { }
    }

    static List<object> Find(string word)
    {
        var s = HelperSettings.Load();
        bool noAi = Json.Bool(Json.Get(Json.Get(s, "ai"), "disabled"), false);
        var german = Json.Get(s, "language") as string == "de" ? German() : new Dictionary<string, string>();
        Func<string, string> x = t => german.ContainsKey(t) ? german[t] : t;
        var words = word.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var found = new List<object>();
        for (int i = 0; i < Pages.Length; i++)
        {
            var p = Pages[i];
            if (noAi && (p.Key == "own" || p.Key == "sandbox")) continue;                     // Settings does not have them then
            // by its English name, too. Each word is the beginning of one of the words there
            string title = x(p.Title), names = " " + title + " " + p.Title, all = names + " " + x(p.Text) + " " + p.Text;
            if (!words.All(w => Begins(all, w))) continue;
            // the title first, then what is only in the line below it; else as in the menu
            int score = words.Length == 0 || !words.All(w => Begins(names, w)) ? 0 : title.StartsWith(words[0], StringComparison.OrdinalIgnoreCase) ? 20000 : 10000;
            found.Add(new Dictionary<string, object>
            {
                { "Title", title }, { "SubTitle", x(p.Text) }, { "IcoPath", "icon.png" }, { "AutoCompleteText", "mado " + title }, { "Score", score + (Pages.Length - i) * 100 },
                { "Glyph", new Dictionary<string, object> { { "Glyph", p.Icon.ToString() }, { "FontFamily", "/Resources/#Segoe Fluent Icons" } } },
                { "JsonRPCAction", new Dictionary<string, object> { { "method", "open" }, { "parameters", new object[] { p.Key } } } },
            });
        }
        return found;
    }

    static bool Begins(string text, string word)
    {
        for (int i = text.IndexOf(word, StringComparison.OrdinalIgnoreCase); i > 0; i = text.IndexOf(word, i + 1, StringComparison.OrdinalIgnoreCase))
            if (!char.IsLetterOrDigit(text[i - 1])) return true;
        return false;
    }

    // only the lines for the pages: Lang.cs reads all of them, and that is slower
    static Dictionary<string, string> German()
    {
        var want = new HashSet<string>(Pages.SelectMany(p => new[] { p.Title, p.Text }));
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

    static void Answer(List<object> found)
    {
        var b = new UTF8Encoding(false).GetBytes(Json.Write(new Dictionary<string, object> { { "result", found } }));
        using (var o = Console.OpenStandardOutput()) o.Write(b, 0, b.Length);
    }
}
