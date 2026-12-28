// Shortcuts: changes to the shortcuts that a coding agent proposes (Settings > Make your own). The agent only writes a file,
// madomakase-own\shortcuts\<id>.json; it is checked here, shown with what is there until now, and applied by the user:
//   { "title": "...", "hint": "...", "shortcuts": [
//       { "keys": "lwin+g", "command": "shell-exec ..." },      or "action": a name from the catalog (--own keys)
//       { "keys": "lwin+x", "remove": true } ] }
// Keys that are taken are an error, unless "replace": true says that the user gives the old one up. Also errors: keys that
// Windows, programs or typing need, and changes that would leave nothing to open Settings, the terminal and the like.
// The config from before comes back when GlazeWM does not take the new one, and what a proposal replaced is remembered
// (settings.json "own_shortcuts"), so that it can be taken back. Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

public static class Shortcuts
{
    const string Key = "own_shortcuts";
    sealed class Want { public Binding To; public bool Remove, Replace; }

    // without a key for these one could not help oneself any more
    static readonly string[] Needed = { "Launcher", "Terminal", "Settings", "Keybindings", "Power menu", "Close window", "Reload configuration" };

    // what Windows does with the Windows key and these, as long as nobody takes them
    static readonly Dictionary<string, string> Windows = new Dictionary<string, string>
    {
        { "lwin+v", "the clipboard's history" }, { "lwin+i", "Windows' settings" }, { "lwin+p", "the choice of the display" }, { "lwin+x", "the menu for administrators" }, { "lwin+r", "the Run window" },
        { "lwin+e", "File Explorer" }, { "lwin+d", "showing the desktop" }, { "lwin+m", "minimising all windows" }, { "lwin+h", "typing by voice" }, { "lwin+oem_period", "emojis" }, { "lwin+oem_semicolon", "emojis" },
        { "lwin+a", "the quick settings" }, { "lwin+n", "the notifications" }, { "lwin+g", "the Game Bar" }, { "lwin+k", "casting to a display" }, { "lwin+u", "the accessibility settings" }, { "lwin+tab", "the task view" },
        { "lwin+s", "the search" }, { "lwin+c", "Copilot" }, { "lwin+oem_plus", "the magnifier" }, { "lwin+oem_minus", "the magnifier" }, { "lwin+shift+s", "the Snipping Tool" }, { "lwin+shift+r", "the screen recorder" }, { "lwin+control+d", "a new virtual desktop" },
        { "lwin+control+enter", "Narrator" }, { "lwin+control+c", "the colour filters, where they are on" }, { "lwin+space", "the keyboard layout" }, { "lwin+control+shift+b", "restarting the graphics driver" }
    };

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, StringBuilder text, int size, uint flags, IntPtr layout);
    [DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int n, IntPtr[] list);

    // Ctrl+Alt is AltGr: @, the euro and brackets on many keyboards
    static string Types(Binding b)
    {
        int vk = Keybinds.Vk(b.Key);
        if (vk == 0) return null;
        var state = new byte[256];
        state[0x11] = state[0x12] = 0x80;
        if (b.Shift) state[0x10] = 0x80;
        var layouts = new IntPtr[16];
        foreach (var l in layouts.Take(GetKeyboardLayoutList(16, layouts)))
        {
            var s = new StringBuilder(8);
            if (ToUnicodeEx((uint)vk, 0, state, s, 8, 4 /* leaves the keyboard's state alone */, l) != 0 && s.Length > 0 && s[0] > ' ') return s[0].ToString();
        }
        return null;
    }

    // why these keys cannot be a shortcut; null: they can
    public static string Reserved(Binding b)
    {
        bool media = Regex.IsMatch(b.Key, "^(volume|media)_|^print_screen$"), function = Regex.IsMatch(b.Key, @"^f\d+$");
        if (!b.Win && !b.Ctrl && !b.Alt) return media ? null : function ? "programs use it themselves: add Win, Ctrl or Alt" : "the key would stop working for typing: add Win, Ctrl or Alt";
        string c = b.Combo;
        if (new[] { "control+alt+delete", "lwin+control+alt+delete", "control+alt+shift+delete" }.Contains(c)) return "Windows keeps it for itself";
        if (new[] { "alt+f4", "alt+tab", "alt+shift+tab", "control+alt+tab", "alt+escape", "alt+space", "control+escape", "control+shift+escape" }.Contains(c)) return "everybody needs it in Windows";
        if (c == "lwin+l") return "Windows locks the PC with it";
        if (b.Ctrl && !b.Win && !b.Alt && !function && !media) return "programs use Ctrl and a key themselves, for copying, saving and more";
        if (b.Ctrl && b.Alt && !b.Win) { string t = Types(b); if (t != null) return "it types " + t + " on this keyboard (AltGr)"; }
        return null;
    }

    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);

    // another program has asked Windows for these keys. Only seen while it runs, and only if it does it this way
    static bool Taken(Binding b)
    {
        int vk = Keybinds.Vk(b.Key);
        if (vk == 0) return false;
        if (RegisterHotKey(IntPtr.Zero, 0x4D4B, (b.Alt ? 1u : 0) | (b.Ctrl ? 2u : 0) | (b.Shift ? 4u : 0) | (b.Win ? 8u : 0) | 0x4000, (uint)vk)) { UnregisterHotKey(IntPtr.Zero, 0x4D4B); return false; }
        return Marshal.GetLastWin32Error() == 1409 /* already registered */;
    }

    static string Use(Binding b) { string s; return Windows.TryGetValue(b.Combo, out s) ? s : null; }

    // the same key with other modifiers that nobody uses
    public static List<Binding> Free(string key, List<Binding> all)
    {
        return new[] { "lwin", "lwin+shift", "lwin+alt", "lwin+control", "lwin+control+shift", "lwin+shift+alt", "lwin+control+alt" }.Select(m => Binding.Parse(m + "+" + key, ""))
            .Where(b => !all.Concat(Keybinds.Sleeping).Any(x => x.Combo == b.Combo) && Reserved(b) == null && Use(b) == null).ToList();
    }

    public static Binding Parse(string keys)
    {
        var parts = (keys ?? "").ToLowerInvariant().Split('+').Select(x => x.Trim()).ToList();
        var mods = new[] { "lwin", "win", "ctrl", "control", "alt", "shift" };
        if (parts.Count(p => !mods.Contains(p)) != 1 || parts.Distinct().Count() != parts.Count || !Keybinds.Keys.Contains(parts.First(p => !mods.Contains(p)))) return null;
        return Binding.Parse(keys, "");
    }

    // ---------------------------------------------------------------- the commands
    static readonly Regex Known = new Regex(@"^(close|focus|ignore|move|move-workspace|position|resize|size|set-(floating|fullscreen|minimized|tiling|transparency|title-bar-visibility)|adjust-borders|shell-exec|" +
        @"toggle-(floating|fullscreen|minimized|tiling|tiling-direction)|set-tiling-direction|wm-(cycle-focus|disable-binding-mode|enable-binding-mode|redraw|reload-config|toggle-pause))(\s|$)");
    static readonly Regex Hidden = new Regex(@"(?i)\s-e(nc\w*|c)?\s|invoke-expression|\biex\b|download(string|file|data)|invoke-(webrequest|restmethod)|\biwr\b|\birm\b|\bcurl\b|\bwget\b|frombase64|bitsadmin|certutil|mshta|-verb\s+runas|\brunas\b");

    static void Command(string c, List<string> wrong, List<string> hints)
    {
        if (c.Length > 500 || c.Any(x => char.IsControl(x) || char.GetUnicodeCategory(x) == System.Globalization.UnicodeCategory.Format)) { wrong.Add("a command is one line, 500 characters at most, without invisible ones"); return; }
        if (JustBar.On && !c.StartsWith("shell-exec ")) { wrong.Add("there is no GlazeWM on this PC: only shell-exec and a program"); return; }
        if (!Known.IsMatch(c)) { wrong.Add("not a command of GlazeWM: " + c.Split(' ')[0] + " (a program: shell-exec ...)"); return; }
        if (!c.StartsWith("shell-exec")) return;
        if (Hidden.IsMatch(c)) { wrong.Add("a command that fetches something, hides what it does or wants admin rights: make a tool, whose script can be read"); return; }
        var m = Regex.Match(c, "^shell-exec\\s+(?:--hide-window\\s+)?(?:\"([^\"]+)\"|(\\S+))");
        if (!m.Success) { wrong.Add("shell-exec: which program?"); return; }
        string exe = Environment.ExpandEnvironmentVariables(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
        if (Path.IsPathRooted(exe)) { if (!File.Exists(exe) && !Directory.Exists(exe)) wrong.Add("not on this PC: " + exe + (m.Groups[1].Success ? "" : " (a path with spaces goes in quotes)")); }
        else if (!OnPath(exe)) hints.Add(exe + " was not found on this PC: a full path is safer");
    }

    static bool OnPath(string exe)
    {
        var names = Path.HasExtension(exe) ? new[] { exe } : new[] { exe + ".exe", exe + ".cmd", exe + ".bat", exe + ".com" };
        try
        {
            if ((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';').Where(d => d.Trim() != "").Any(d => names.Any(n => File.Exists(Path.Combine(d.Trim().Trim('"'), n))))) return true;
            foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
                using (var k = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + names[0])) if (k != null) return true;
        }
        catch { }
        return false;
    }

    // ---------------------------------------------------------------- a proposal
    static List<Want> Read(object o, List<string> wrong, List<string> hints)
    {
        var list = new List<Want>();
        foreach (var x in Json.List(Json.Get(o, "shortcuts")))
        {
            string keys = Json.Get(x, "keys") as string;
            var b = Parse(keys);
            if (b == null) { wrong.Add("\"keys\": " + (keys ?? "missing") + " is not like lwin+shift+g (names: --own keys)"); continue; }
            var w = new Want { To = b, Remove = Json.Bool(Json.Get(x, "remove"), false), Replace = Json.Bool(Json.Get(x, "replace"), false) };
            if (list.Any(y => y.To.Combo == b.Combo)) { wrong.Add(b.Pretty + " is there twice"); continue; }
            object command = Json.Get(x, "command");
            string action = Json.Get(x, "action") as string;
            if ((w.Remove ? 1 : 0) + (command != null ? 1 : 0) + (action != null ? 1 : 0) != 1) { wrong.Add(b.Pretty + ": one of \"command\", \"action\" or \"remove\": true"); continue; }
            if (action != null)
            {
                var a = Keybinds.Catalog.FirstOrDefault(y => y.Name == action);
                if (a == null) { wrong.Add("no action \"" + action + "\" (names: --own keys)"); continue; }
                b.Command = a.Command;
            }
            else if (!w.Remove)
            {
                var all = (command is string ? new List<object> { command } : Json.List(command).ToList()).Select(c => (c as string ?? "").Trim()).ToList();
                if (all.Count == 0 || all.Any(c => c == "")) { wrong.Add(b.Pretty + ": the command is empty"); continue; }
                foreach (var c in all.SelectMany(c => c.Split(new[] { " ; " }, StringSplitOptions.RemoveEmptyEntries))) Command(c.Trim(), wrong, hints);
                b.Command = string.Join(" ; ", all);
            }
            if (!w.Remove) { string no = Reserved(b); if (no != null) wrong.Add(b.Pretty + ": " + no); }
            list.Add(w);
        }
        if (list.Count == 0 && wrong.Count == 0 || list.Count > 30) wrong.Add("\"shortcuts\": a list of 1 to 30");
        return list;
    }

    static string Norm(string s) { return Regex.Replace(s.Trim(), @"\s+", " "); }
    static bool Same(Binding a, Binding b) { return a.Combo == b.Combo && Norm(a.Command) == Norm(b.Command); }
    static bool Same(List<Binding> a, List<Binding> b) { return a.All(x => b.Any(y => Same(x, y))) && b.All(x => a.Any(y => Same(x, y))); }

    static object Note(Binding b) { return new Dictionary<string, object> { { "keys", b.Combo }, { "command", b.Command } }; }
    static List<Binding> Notes(object rec, string name) { return Json.List(Json.Get(rec, name)).Select(x => Binding.Parse(Json.Get(x, "keys") as string ?? "", Json.Get(x, "command") as string ?? "")).Where(b => b.Key != "").ToList(); }
    static object Record(string id) { return Json.Get(Json.Get(HelperSettings.Load(), Key), id); }

    // as if the proposal had never been applied; what the user changed since then stays
    static List<Binding> Back(List<Binding> all, object rec)
    {
        var list = new List<Binding>(all);
        foreach (var b in Notes(rec, "set")) list.RemoveAll(x => Same(x, b));
        foreach (var b in Notes(rec, "before")) if (!list.Any(x => x.Combo == b.Combo)) { b.Entry = Keybinds.EntryOf(b.Command); list.Add(b); }
        return list;
    }

    static List<Binding> With(List<Binding> all, List<Want> wants)
    {
        var list = new List<Binding>(all);
        foreach (var w in wants)
        {
            if (!w.Remove && list.Any(x => Same(x, w.To))) continue;
            list.RemoveAll(x => x.Combo == w.To.Combo);
            if (!w.Remove) { w.To.Entry = Keybinds.EntryOf(w.To.Command); list.Add(w.To); }
        }
        return list;
    }

    static string Say(Binding b)
    {
        if (b == null) return null;
        string s = Keybinds.Describe(b.Command);
        return Lang.X(s) + (s.StartsWith("Open ") && !Keybinds.Catalog.Any(a => a.Name == s) ? " (" + b.Command + ")" : "");
    }

    // what has a key now and none afterwards
    static List<string> Gone(List<Binding> from, List<Binding> to) { return from.Select(b => Keybinds.Describe(b.Command)).Distinct().Where(n => !to.Any(b => Keybinds.Describe(b.Command) == n)).ToList(); }

    public static void Look(Own.Item it, object o)
    {
        var now = Keybinds.Load();
        var rec = Record(it.Id);
        it.Added = rec != null;
        var from = rec == null ? now : Back(now, rec);
        var wants = Read(o, it.Wrong, it.Hints);
        var to = With(from, wants);
        foreach (var w in wants)
        {
            var old = from.FirstOrDefault(x => x.Combo == w.To.Combo);
            var asleep = Keybinds.Sleeping.FirstOrDefault(x => x.Combo == w.To.Combo);
            if (w.Remove && old == null) { it.Wrong.Add(w.To.Pretty + " is no shortcut, so it cannot be removed"); continue; }
            it.Changes.Add(w.To.Pretty + ":  " + (w.Remove ? Lang.X("nothing any more") : Say(w.To)) + (old == null || Same(old, w.To) ? "" : "   (" + Lang.X("until now") + ": " + Say(old) + ")"));
            if (w.Remove) continue;
            string other = string.Join(", ", Free(w.To.Key, to).Take(3).Select(b => b.Combo));
            other = other == "" ? "" : ". Free: " + other;
            if (asleep != null) it.Wrong.Add(w.To.Pretty + " belongs to \"" + Keybinds.Describe(asleep.Command) + "\", which is switched off right now" + other);
            else if (old != null && !Same(old, w.To) && !w.Replace) it.Wrong.Add(w.To.Pretty + " is used for \"" + Keybinds.Describe(old.Command) + "\"" + other + ". If the user gives the old one up: \"replace\": true");
            if (old == null && asleep == null && Use(w.To) == null && Taken(w.To)) it.Hints.Add(w.To.Pretty + " is used by Windows or another program, which does not get it any more then");
            if (old == null && Use(w.To) != null) it.Hints.Add(w.To.Pretty + " is Windows' own for " + Use(w.To) + ", which has no key then");
            if (w.To.Alt && !w.To.Win && !w.To.Ctrl) it.Hints.Add(w.To.Pretty + ": Alt and a key opens menus in some programs");
            var twin = from.FirstOrDefault(x => x.Combo != w.To.Combo && Norm(x.Command) == Norm(w.To.Command));
            if (twin != null && to.Any(x => Same(x, twin))) it.Hints.Add("\"" + Keybinds.Describe(w.To.Command) + "\" has a shortcut already: " + twin.Pretty);
        }
        foreach (var name in Gone(from, to))
            if (Needed.Contains(name)) it.Wrong.Add("no key would be left for \"" + name + "\": give it another one in the same proposal");
            else it.Hints.Add("no key is left for \"" + name + "\"");
        it.Changed = it.Added && !Same(now, to);
        if (!it.Added && it.Wrong.Count == 0 && Same(now, to)) it.Wrong.Add("everything in it is like that already");
    }

    // ---------------------------------------------------------------- applying
    // config.yaml with these shortcuts. GlazeWM does not take it: the file from before is put back, byte by byte
    static void Write(List<Binding> list, List<Binding> was) { using (new InTurn("Config")) WriteNow(list, was); }
    static void WriteNow(List<Binding> list, List<Binding> was)
    {
        string path = HelperSettings.GlazeConfig;
        byte[] before = File.ReadAllBytes(path);
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "config-before.yaml"), before);
        try
        {
            Keybinds.Save(list, was);
            if (!Same(Keybinds.Load(), list)) throw new InvalidOperationException("the shortcuts could not be written into " + Path.GetFileName(path));
            string error = null;
            if (!JustBar.On && GlazeIpc.Running("glazewm") && GlazeIpc.Request("command wm-reload-config", out error) == null) throw new InvalidOperationException("GlazeWM did not take it: " + error);
        }
        catch (Exception e)
        {
            File.WriteAllBytes(path, before);
            if (!JustBar.On && GlazeIpc.Running("glazewm")) GlazeIpc.Command("wm-reload-config");
            throw new InvalidOperationException(e.Message + ". Everything is as before");
        }
    }

    static void Keep(string id, object rec)
    {
        var s = HelperSettings.Load();
        var all = Json.Obj(Json.Get(s, Key)) ?? new Dictionary<string, object>();
        if (rec == null) all.Remove(id); else all[id] = rec;
        if (all.Count == 0) s.Remove(Key); else s[Key] = all;
        HelperSettings.Save(s);
    }

    public static void Apply(Own.Item it, object o)
    {
        var now = Keybinds.Load();
        var rec = Record(it.Id);
        var from = rec == null ? now : Back(now, rec);
        var wants = Read(o, new List<string>(), new List<string>());
        var to = With(from, wants);
        // first the note, so that it can be taken back whatever happens
        Keep(it.Id, new Dictionary<string, object> {
            { "set", to.Where(b => !from.Any(x => Same(x, b))).Select(Note).ToList() }, { "before", from.Where(b => !to.Any(x => Same(x, b))).Select(Note).ToList() } });
        try { Write(to, now); } catch { Keep(it.Id, rec); throw; }
    }

    public static void TakeBack(string id)
    {
        var rec = Record(id);
        if (rec == null) throw new InvalidOperationException("these shortcuts were not applied from here");
        var now = Keybinds.Load();
        var to = Back(now, rec);
        string last = Gone(now, to).FirstOrDefault(n => Needed.Contains(n));
        if (last != null) throw new InvalidOperationException("no key would be left for \"" + last + "\": give it another one first, under Keybindings");
        if (!Same(now, to)) Write(to, now);
        Keep(id, null);
    }

    // --own keys: for the agent
    public static string List()
    {
        var all = Keybinds.Load();
        var sb = new StringBuilder("in use:\n");
        foreach (var b in all) sb.Append("  " + b.Combo.PadRight(30) + Keybinds.Describe(b.Command) + "\n");
        foreach (var b in Keybinds.Sleeping) sb.Append("  " + b.Combo.PadRight(30) + Keybinds.Describe(b.Command) + " (switched off right now)\n");
        foreach (var m in new[] { "lwin", "lwin+shift", "lwin+alt", "lwin+control" })
            sb.Append("free with " + m + ": " + string.Join(" ", Keybinds.Keys.Where(k => k.Length == 1 || Regex.IsMatch(k, @"^f\d+$")).Where(k => { var b = Binding.Parse(m + "+" + k, ""); return !all.Concat(Keybinds.Sleeping).Any(x => x.Combo == b.Combo) && Reserved(b) == null; })
                .Select(k => k + (Use(Binding.Parse(m + "+" + k, "")) == null ? "" : "(Windows: " + Use(Binding.Parse(m + "+" + k, "")) + ")"))) + "\n");
        sb.Append("names of keys: " + string.Join(" ", Keybinds.Keys) + "\nactions:\n");
        foreach (var g in Keybinds.Catalog.GroupBy(a => a.Group)) sb.Append("  " + g.Key + ": " + string.Join(" | ", g.Select(a => a.Name)) + "\n");
        return sb.ToString();
    }
}
