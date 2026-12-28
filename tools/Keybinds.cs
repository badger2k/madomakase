// Keybinds: the shortcuts in GlazeWM's config.yaml, read and written, and what they can do (the catalog). Settings > Keybindings,
// the sheet of all shortcuts, and proposals of a coding agent (Shortcuts.cs). Shared by MadomakaseHelper and MadomakaseSettings.
// C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

public class Binding
{
    public bool Win, Ctrl, Alt, Shift;
    public string Key = "";
    public string Command = "";     // GlazeWM commands, joined with " ; "
    public int Entry = -1;          // index of its "- commands: / bindings:" entry in config.yaml, -1 = new

    // as GlazeWM writes it: lwin+control+alt+shift+key
    public string Combo
    {
        get
        {
            var p = new List<string>();
            if (Win) p.Add("lwin"); if (Ctrl) p.Add("control"); if (Alt) p.Add("alt"); if (Shift) p.Add("shift");
            p.Add(Key);
            return string.Join("+", p);
        }
    }

    public string Pretty
    {
        get
        {
            var p = new List<string>();
            if (Win) p.Add("Win"); if (Ctrl) p.Add("Ctrl"); if (Alt) p.Add("Alt"); if (Shift) p.Add("Shift");
            p.Add(Keybinds.KeyName(Key));
            return string.Join(" + ", p);
        }
    }

    public static Binding Parse(string combo, string command)
    {
        var b = new Binding { Command = command.Trim() };
        foreach (var part in combo.Split('+').Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length > 0))
        {
            if (part == "win" || part == "lwin" || part == "rwin") b.Win = true;
            else if (part == "ctrl" || part == "control" || part == "lctrl" || part == "rctrl") b.Ctrl = true;
            else if (part == "alt" || part == "lalt" || part == "ralt" || part == "menu") b.Alt = true;
            else if (part == "shift" || part == "lshift" || part == "rshift") b.Shift = true;
            else b.Key = part;
        }
        return b;
    }
}

public static class Keybinds
{
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);

    // GlazeWM's key names
    public static readonly string[] Keys =
    {
        "a","b","c","d","e","f","g","h","i","j","k","l","m","n","o","p","q","r","s","t","u","v","w","x","y","z",
        "1","2","3","4","5","6","7","8","9","0",
        "enter","space","tab","escape","back","delete","insert","home","end","page_up","page_down",
        "left","right","up","down",
        "f1","f2","f3","f4","f5","f6","f7","f8","f9","f10","f11","f12",
        "oem_minus","oem_plus","oem_comma","oem_period","oem_semicolon","oem_question","oem_tilde","oem_open_brackets",
        "oem_pipe","oem_close_brackets","oem_quotes","oem_102",
        "print_screen","volume_up","volume_down","volume_mute","media_play_pause","media_next_track","media_prev_track",
        "numpad0","numpad1","numpad2","numpad3","numpad4","numpad5","numpad6","numpad7","numpad8","numpad9"
    };

    static readonly Dictionary<string, uint> OemVk = new Dictionary<string, uint>
    {
        { "oem_semicolon", 0xBA }, { "oem_plus", 0xBB }, { "oem_comma", 0xBC }, { "oem_minus", 0xBD }, { "oem_period", 0xBE },
        { "oem_question", 0xBF }, { "oem_tilde", 0xC0 }, { "oem_open_brackets", 0xDB }, { "oem_pipe", 0xDC },
        { "oem_close_brackets", 0xDD }, { "oem_quotes", 0xDE }, { "oem_102", 0xE2 }
    };

    // the virtual key code of a GlazeWM key name (letters, digits, the OEM keys); 0 for the others
    public static int Vk(string k)
    {
        uint vk;
        if (OemVk.TryGetValue(k, out vk)) return (int)vk;
        if (k.Length == 1 && char.IsLetterOrDigit(k[0])) return char.ToUpperInvariant(k[0]);
        return 0;
    }

    // the key's label on this keyboard (German layout: oem_plus is "+", oem_tilde is "Oe", ...)
    public static string KeyName(string k)
    {
        uint vk;
        if (OemVk.TryGetValue(k, out vk))
        {
            uint ch = MapVirtualKey(vk, 2 /* MAPVK_VK_TO_CHAR */) & 0xFFFF;
            if (ch >= 32) return ((char)ch).ToString();
        }
        switch (k)
        {
            case "enter": return "Enter";
            case "back": return "Backspace";
            case "page_up": return "PgUp";
            case "page_down": return "PgDn";
            case "escape": return "Esc";
            case "print_screen": return "Print";
            case "left": return "Left";
            case "right": return "Right";
            case "up": return "Up";
            case "down": return "Down";
        }
        if (k.Length == 0) return "?";
        if (k.Length == 1) return k.ToUpperInvariant();
        return char.ToUpperInvariant(k[0]) + k.Substring(1).Replace('_', ' ');
    }

    // the catalog's names in German; the longer ones without their number or direction (Title)
    public static readonly Dictionary<string, string> German = new Dictionary<string, string>
    {
        { "Launcher", "Starter" }, { "Terminal", "Terminal" }, { "Choose a terminal", "Terminal w\u00e4hlen" }, { "Web browser", "Webbrowser" }, { "Web browser (private window)", "Privates Fenster" },
        { "File explorer", "Explorer" }, { "Notepad", "Editor" }, { "Settings", "Einstellungen" }, { "Sound panel", "Sound" }, { "Network panel", "Netzwerk" },
        { "Keybindings", "K\u00fcrzel \u00e4ndern" }, { "Power menu", "Ein/Aus-Men\u00fc" }, { "Next layout", "N\u00e4chstes Layout" },
        { "Dock on / off", "Dock an / aus" }, { "Mac Mode on / off", "Mac-Modus an / aus" }, { "Windows Mode on / off", "Windows-Modus an / aus" }, { "App menu", "App-Men\u00fc" }, { "Windows taskbar hidden / shown", "Taskleiste an / aus" }, { "One window large, inside the gaps", "Ein Fenster gro\u00df" },
        { "Theme picker", "Theme w\u00e4hlen" }, { "Next wallpaper", "N\u00e4chster Hintergrund" }, { "See-through on / off: this window", "Durchscheinend: Fenster" },
        { "See-through on / off: this workspace", "Durchscheinend: alle hier" }, { "Close window", "Fenster schlie\u00dfen" }, { "Minimize window", "Minimieren" },
        { "Toggle floating", "Schwebend an / aus" }, { "One workspace / several", "Eine Arbeitsfl\u00e4che / mehrere" }, { "Tiling on / off for this workspace", "Kacheln hier an / aus" },
        { "Tiling on / off everywhere", "Kacheln \u00fcberall an / aus" }, { "Back into the tiling", "Zur\u00fcck in die Kacheln" }, { "Toggle maximize", "Maximieren" },
        { "Toggle fullscreen", "Vollbild" }, { "Toggle tiling direction", "Richtung neuer Fenster" }, { "Cycle tiled / floating focus", "Gekachelt / schwebend" },
        { "Resize mode (arrows, Enter to leave)", "Gr\u00f6\u00dfe mit Pfeilen" }, { "Focus", "Fenster daneben" }, { "Move window", "Fenster verschieben" },
        { "Move workspace to the monitor", "Arbeitsfl\u00e4che r\u00fcber" }, { "Wider", "Breiter" }, { "Narrower", "Schmaler" }, { "Taller", "H\u00f6her" },
        { "Shorter", "Niedriger" }, { "Go to workspace", "Zur Arbeitsfl\u00e4che" }, { "Move window to workspace", "Fenster mitnehmen" },
        { "Send window to workspace (stay)", "Fenster schicken" }, { "Next workspace", "N\u00e4chste belegte" },
        { "Previous workspace", "Vorige belegte" }, { "Next workspace (also empty)", "N\u00e4chste, auch leer" },
        { "Previous workspace (also empty)", "Vorige, auch leer" }, { "Last used workspace", "Zuletzt benutzte" }, { "Next monitor", "N\u00e4chster Monitor" },
        { "Previous monitor", "Voriger Monitor" }, { "Move window to next monitor", "Fenster zum n\u00e4chsten" },
        { "Move window to previous monitor", "Fenster zum vorigen" }, { "Reload configuration", "Neu laden" },
        { "Pause / resume tiling", "Pause / weiter" }, { "Redraw all windows", "Neu anordnen" }, { "Quit GlazeWM", "Beenden" },
        { "Shortcut sheet", "Alle Tastenk\u00fcrzel" }, { "Ask AI (the bar's AI popup)", "KI fragen" }, { "Choose an AI", "KI ausw\u00e4hlen" }, { "Your default AI", "Deine KI \u00f6ffnen" }, { "Remote PCs (the bar's popup)", "Andere PCs" }, { "Tasks (the bar's popup)", "Aufgaben" }, { "Calendar (the bar's popup)", "Kalender" }, { "Record the screen", "Bildschirm aufnehmen" }, { "Notifications (the bar's popup)", "Benachrichtigungen" }, { "Messages (the bar's popup)", "Nachrichten" },
    };

    // a name as it is shown
    public static string Title(string name)
    {
        string de;
        if (!Lang.De || German.TryGetValue(name, out de)) return Lang.X(name);
        var m = Regex.Match(name, @"^(.*?) (\d+|left|right|up|down)( \(stay\))?$");
        if (!m.Success || !German.TryGetValue(m.Groups[1].Value + m.Groups[3].Value, out de)) return Lang.X(name);
        string end = m.Groups[2].Value;
        return de + " " + (end == "left" ? "links" : end == "right" ? "rechts" : end == "up" ? "oben" : end == "down" ? "unten" : end);
    }

    // what a command does, for a list: some names have a longer German text with the other texts, the rest is above
    public static string Shown(string command)
    {
        string name = Describe(command), said = Lang.X(name), de;
        return said != name || !Lang.De ? said : German.TryGetValue(name, out de) ? de : Title(name);
    }

    // action catalog: group, name, command
    public class Action { public string Group, Name, Command; }
    static List<Action> catalog;

    const string Settings = "shell-exec %LOCALAPPDATA%\\MadomakaseHelper\\MadomakaseSettings.exe";
    const string Helper = "shell-exec %LOCALAPPDATA%\\MadomakaseHelper\\MadomakaseHelper.exe";
    const string Browser = "shell-exec --hide-window pwsh -NoProfile -ExecutionPolicy Bypass -File \"%LOCALAPPDATA%\\MadomakaseHelper\\Open-DefaultBrowser.ps1\"";

    public static List<Action> Catalog
    {
        get
        {
            if (catalog != null) return catalog;
            var c = new List<Action>();
            Action<string, string, string> add = (g, n, cmd) => { if (JustBar.HasAction(g, n)) c.Add(new Action { Group = g, Name = n, Command = cmd }); };
            add("Apps", "Launcher", Helper + " --launcher");
            add("Apps", "Terminal", Helper + " --terminal");
            add("Apps", "Choose a terminal", Helper + " --shells popup");
            add("Apps", "Windows Terminal", "shell-exec wt");
            add("Apps", "Web browser", Browser);
            add("Apps", "Web browser (private window)", Browser + " -Private");
            add("Apps", "File explorer", "shell-exec explorer");
            add("Apps", "Notepad", "shell-exec explorer %WINDIR%\\notepad.exe");
            add("Madomakase", "Settings", Settings);
            add("Madomakase", "Sound panel", Settings + " --panel audio");
            add("Madomakase", "Network panel", Settings + " --panel network");
            add("Madomakase", "Keybindings", Settings + " --page keybindings");
            add("Madomakase", "Power menu", Settings + " --panel power");
            add("Madomakase", "Shortcut sheet", Settings + " --keys");
            add("Madomakase", "Ask AI (the bar's AI popup)", Helper + " --ai popup");
            add("Madomakase", "Choose an AI", Helper + " --ai launch");
            add("Madomakase", "Your default AI", Helper + " --ai open");
            add("Madomakase", "Remote PCs (the bar's popup)", Helper + " --remote popup");
            add("Madomakase", "Messages (the bar's popup)", Helper + " --messages popup");
            add("Madomakase", "Notifications (the bar's popup)", Helper + " --notifications popup");
            add("Madomakase", "Tasks (the bar's popup)", Helper + " --remind popup");
            add("Madomakase", "Calendar (the bar's popup)", Helper + " --calendar popup");
            add("Madomakase", "Contacts (the bar's popup)", Helper + " --contacts popup");
            add("Madomakase", "Screenshot", Helper + " --screenshot");
            add("Madomakase", "Record the screen", Helper + " --record");
            add("Madomakase", "Caffeine on / off (the PC stays awake)", Helper + " --caffeine toggle");
            add("Madomakase", "All microphones off / on", Helper + " --mic toggle");
            add("Layout", "Next layout", Helper + " --next-layout");
            add("Madomakase", "Windows taskbar hidden / shown", Helper + " --toggle-taskbar");
            add("Madomakase", "Dock on / off", Helper + " --dock toggle");
            add("Madomakase", "App menu", Helper + " --apps");
            add("Madomakase", "Mac Mode on / off", Helper + " --mac-mode toggle");
            add("Madomakase", "Windows Mode on / off", Helper + " --windows-mode toggle");
            add("Window", "One window large, inside the gaps", Helper + " --single");
            add("Madomakase", "Theme picker", "shell-exec %LOCALAPPDATA%\\MadomakaseTheme\\MadomakaseThemes.exe");
            add("Madomakase", "Next wallpaper", "shell-exec --hide-window pwsh -NoProfile -ExecutionPolicy Bypass -File \"%LOCALAPPDATA%\\MadomakaseTheme\\Set-MadomakaseTheme.ps1\" -NextBackground");
            add("Window", "See-through on / off: this window", Helper + " --toggle-see-through window");
            add("Window", "See-through on / off: this workspace", Helper + " --toggle-see-through workspace");
            add("Window", "Close window", "close");
            add("Window", "Minimize window", "toggle-minimized");
            add("Window", "Toggle floating", "toggle-floating --centered");
            add("Workspace", "Tiling on / off for this workspace", Helper + " --toggle-workspace-tiling");
            add("Workspace", "Tiling on / off everywhere", Helper + " --toggle-tiling");
            add("Workspace", "One workspace / several", Helper + " --toggle-workspaces");
            add("Window", "Back into the tiling", "set-tiling");
            add("Window", "Toggle maximize", "toggle-fullscreen --maximized");
            add("Window", "Toggle fullscreen", "toggle-fullscreen --maximized=false");
            add("Window", "Toggle tiling direction", "toggle-tiling-direction");
            add("Window", "Cycle tiled / floating focus", "wm-cycle-focus");
            add("Window", "Resize mode (arrows, Enter to leave)", "wm-enable-binding-mode --name resize");
            foreach (var d in new[] { "left", "right", "up", "down" })
            {
                add("Focus", "Focus " + d, "focus --direction " + d);
                add("Move", "Move window " + d, "move --direction " + d);
                add("Monitor", "Move workspace to the monitor " + d, "move-workspace --direction " + d);
            }
            add("Resize", "Wider", "resize --width +3%");
            add("Resize", "Narrower", "resize --width -3%");
            add("Resize", "Taller", "resize --height +3%");
            add("Resize", "Shorter", "resize --height -3%");
            for (int i = 1; i <= 10; i++)
            {
                add("Workspace", "Go to workspace " + i, Helper + " --workspace " + i);
                add("Workspace", "Move window to workspace " + i, Helper + " --follow-to-workspace " + i);
                add("Workspace", "Send window to workspace " + i + " (stay)", Helper + " --move-to-workspace " + i);
            }
            add("Workspace", "Next workspace", Helper + " --workspace next-active");
            add("Workspace", "Previous workspace", Helper + " --workspace previous-active");
            add("Workspace", "Next workspace (also empty)", Helper + " --workspace next");
            add("Workspace", "Previous workspace (also empty)", Helper + " --workspace previous");
            add("Workspace", "Last used workspace", "focus --recent-workspace");
            add("Monitor", "Next monitor", Helper + " --monitor next");
            add("Monitor", "Previous monitor", Helper + " --monitor previous");
            add("Monitor", "Move window to next monitor", Helper + " --move-monitor next");
            add("Monitor", "Move window to previous monitor", Helper + " --move-monitor previous");
            add("GlazeWM", "Reload configuration", "wm-reload-config");
            add("GlazeWM", "Pause / resume tiling", "wm-toggle-pause");
            add("GlazeWM", "Redraw all windows", "wm-redraw");
            add("GlazeWM", "Quit GlazeWM", "wm-exit");
            foreach (var t in Own.All("tool").Where(x => x.Wrong.Count == 0)) add("My tools", t.Title, Own.ToolCommand(t.Id));
            catalog = c;
            return c;
        }
    }
    public static void Again() { catalog = null; }                           // tools of the user's own were made meanwhile

    static string Norm(string s) { return Regex.Replace(s.Trim(), @"\s+", " "); }

    public static string Describe(string command)
    {
        var a = Catalog.FirstOrDefault(x => Norm(x.Command) == Norm(command));
        if (a != null) return a.Name;
        var m = Regex.Match(command, "^shell-exec\\s+(?:--hide-window\\s+)?\"?([^\"]+?)\"?(\\s+-.*)?$");
        if (m.Success) return "Open " + Path.GetFileNameWithoutExtension(m.Groups[1].Value.Trim());
        return command;
    }

    // ---- config.yaml: the top-level "keybindings:" list
    //   - commands: ["focus --workspace 1"]
    //     bindings: ["lwin+1"]
    // The lists are JSON-compatible YAML flow sequences of double-quoted strings.
    class Entry { public int CommandsLine, BindingsLine; public List<string> Commands, Combos; }
    static List<string> lines = new List<string>();
    static List<Entry> entries = new List<Entry>();
    // those MadomakaseHelper switched off while tiling is off ("#~ ", TilingKeys.cs): they come back, so their keys are not free
    public static List<Binding> Sleeping = new List<Binding>();
    static int sectionEnd;          // first line after the keybindings section
    static readonly Regex commandsLine = new Regex(@"^(\s*)-\s*commands:\s*(\[.*\])\s*$");
    static readonly Regex bindingsLine = new Regex(@"^(\s*)bindings:\s*(\[.*\])\s*$");

    // the entry that has this command already, for one more shortcut; -1: none
    public static int EntryOf(string command) { return entries.FindIndex(e => string.Join(" ; ", e.Commands) == command); }

    static List<string> ParseList(string flow)
    {
        try { return Json.List(Json.Parse(flow)).Select(o => o as string).Where(s => s != null).ToList(); }
        catch { return null; }
    }

    static string FlowList(IEnumerable<string> items)
    {
        return "[" + string.Join(", ", items.Select(s => Json.Write(s))) + "]";
    }

    public static List<Binding> Load()
    {
        string path = HelperSettings.GlazeConfig;
        lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
        entries = new List<Entry>();
        var result = new List<Binding>();
        int start = lines.FindIndex(l => Regex.IsMatch(l, @"^keybindings:\s*(#.*)?$"));
        if (start < 0) { sectionEnd = lines.Count; return result; }
        int i = start + 1;
        while (i < lines.Count && (lines[i].Length == 0 || char.IsWhiteSpace(lines[i][0]) || lines[i].StartsWith("#"))) i++;
        sectionEnd = i;
        Sleeping = new List<Binding>();
        for (int k = start + 1; k + 1 < sectionEnd; k++)
        {
            var c = commandsLine.Match(lines[k].Replace("#~ ", "")); var g = bindingsLine.Match(lines[k + 1].Replace("#~ ", ""));
            if (!lines[k].TrimStart().StartsWith("#~ ") || !c.Success || !g.Success) continue;
            foreach (var combo in ParseList(g.Groups[2].Value) ?? new List<string>()) Sleeping.Add(Binding.Parse(combo, string.Join(" ; ", ParseList(c.Groups[2].Value) ?? new List<string>())));
        }
        for (int k = start + 1; k < sectionEnd; k++)
        {
            var cm = commandsLine.Match(lines[k]);
            if (!cm.Success) continue;
            int b = k + 1;
            while (b < sectionEnd && lines[b].Trim().Length == 0) b++;
            var bm = b < sectionEnd ? bindingsLine.Match(lines[b]) : Match.Empty;
            if (!bm.Success) continue;
            var commands = ParseList(cm.Groups[2].Value);
            var combos = ParseList(bm.Groups[2].Value);
            if (commands == null || combos == null) continue;
            var e = new Entry { CommandsLine = k, BindingsLine = b, Commands = commands, Combos = combos };
            entries.Add(e);
            foreach (var combo in combos)
            {
                var binding = Binding.Parse(combo, string.Join(" ; ", commands));
                binding.Entry = entries.Count - 1;
                result.Add(binding);
            }
        }
        return result;
    }

    static List<string> SplitCommands(string command)
    {
        return command.Split(new[] { " ; " }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
    }

    // was: what Load gave, before anything was changed in it. Only the difference goes into the file, as it is by now: the helper
    // (tiling off), a new theme or an editor may have changed other lines since then.
    public static void Save(List<Binding> bindings, List<Binding> was)
    {
        using (new InTurn("Config"))
        {
            var now = Load();
            // the entry that was number e is found by the shortcuts it had
            Func<int, int> entry = e => { var x = e < 0 ? null : was.Where(w => w.Entry == e).Select(w => now.Find(n => Same(n, w))).FirstOrDefault(n => n != null); return x == null ? -1 : x.Entry; };
            var added = bindings.Except(was).Select(b => { var x = Binding.Parse(b.Combo, b.Command); x.Entry = entry(b.Entry); return x; }).ToList();
            foreach (var b in was.Except(bindings)) { int i = now.FindIndex(n => Same(n, b)); if (i >= 0) now.RemoveAt(i); }
            // somebody else took the same keys meanwhile: these here count
            now.RemoveAll(n => added.Any(b => b.Combo == n.Combo) && !was.Any(w => Same(w, n)));
            now.AddRange(added);
            Write(now);
        }
    }
    static bool Same(Binding a, Binding b) { return a.Combo == b.Combo && a.Command == b.Command; }

    // Each entry keeps the combos still bound to its commands (an entry left without any is removed), new and changed ones are
    // added at the end of the keybindings section.
    static void Write(List<Binding> bindings)
    {
        string path = HelperSettings.GlazeConfig;
        string bak = path + ".bak";
        if (File.Exists(path) && !File.Exists(bak)) File.Copy(path, bak);
        var output = new List<string>(lines);
        var drop = new HashSet<int>();
        var added = new List<Binding>();
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            string commands = string.Join(" ; ", e.Commands);
            var mine = bindings.Where(b => b.Entry == i && b.Command == commands).Select(b => b.Combo).Distinct().ToList();
            if (mine.Count == 0) { drop.Add(e.CommandsLine); drop.Add(e.BindingsLine); continue; }
            var indent = bindingsLine.Match(lines[e.BindingsLine]).Groups[1].Value;
            output[e.BindingsLine] = indent + "bindings: " + FlowList(mine);
        }
        added.AddRange(bindings.Where(b => b.Entry < 0 || b.Entry >= entries.Count || b.Command != string.Join(" ; ", entries[b.Entry].Commands)));
        var block = new List<string>();
        if (added.Count > 0)
        {
            const string header = "  # --- Added in Madomakase Settings ------------------------------------------------------";
            if (!lines.Any(l => l.Trim() == header.Trim())) { block.Add(""); block.Add(header); }
            foreach (var b in added)
            {
                block.Add("  - commands: " + FlowList(SplitCommands(b.Command)));
                block.Add("    bindings: " + FlowList(new[] { b.Combo }));
            }
        }
        int end = sectionEnd;
        while (end > 0 && end <= output.Count && output[end - 1].Trim().Length == 0) end--;      // before trailing blank lines
        if (lines.FindIndex(l => Regex.IsMatch(l, @"^keybindings:")) < 0) { block.Insert(0, "keybindings:"); end = output.Count; }
        output.InsertRange(end, block);
        var final = new List<string>();
        for (int i = 0; i < output.Count; i++)
        {
            // indexes before the insertion point are unchanged; drop the removed entries
            if (i < end && drop.Contains(i)) continue;
            final.Add(output[i]);
        }
        File.WriteAllText(path, string.Join("\n", final) + "\n", new UTF8Encoding(false));
    }
}
