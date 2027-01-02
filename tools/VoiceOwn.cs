// VoiceOwn: the user's own commands for speaking ("Computer, good night"), and what is changed about those that are built in: further words for them, and
// which are off. "own" and "built" under "voice" in settings.json. VoiceWords.cs looks for them in what was said, VoiceDo.cs does them.
// What one does is fixed here, by hand, in Settings > Voice or with mado voice command: nothing of what was said ever goes into it.
// Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class VoiceOwn
{
    // Say: one way or several, with a comma between. Alone: also without "Computer" before it, if nothing else was said
    public sealed class Command { public string Id = "", Say = "", Do = "open", With = ""; public bool Alone; }
    public sealed class Kind { public string Id, Name, Hint; }
    public static readonly Kind[] Kinds = {
        new Kind { Id = "open", Name = "Open something", Hint = "A program, a folder, a file or a web page (https://...)" },
        new Kind { Id = "text", Name = "Write a text", Hint = "It is typed where the cursor is: an address, a greeting, a prompt" },
        new Kind { Id = "keys", Name = "Press keys", Hint = "Goes to the window in front, for example Ctrl+Shift+M. Press them here, or write them" },
        new Kind { Id = "mado", Name = "A command of mado", Hint = "What comes after mado in a terminal, for example: wallpaper next. All of them: mado help" },
        new Kind { Id = "tool", Name = "One of my tools", Hint = "From Make your own" },
        new Kind { Id = "ask", Name = "Ask the AI", Hint = "The question or order is always the same. The AI widget opens with the answer" },
        new Kind { Id = "task", Name = "Task for the AI", Hint = "It works in the background, and the answer is in the Tasks widget. Also with a time: every day at 8:00 the weather in Rome" } };
    public const int Most = 100, MostText = 4000;

    public static List<Command> Load(Dictionary<string, object> s)
    {
        return Json.List(VoiceSettings.Of(s, "own")).Select(o => new Command { Id = Json.Get(o, "id") as string ?? "", Say = VoiceSettings.One(Json.Get(o, "say"), 300), Do = Json.Get(o, "do") as string ?? "", With = Json.Get(o, "with") as string ?? "", Alone = Json.Bool(Json.Get(o, "alone"), false) })
            .Where(c => IdOk(c.Id) && Ways(c.Say).Length > 0 && Kinds.Any(k => k.Id == c.Do)).Take(Most).ToList();
    }
    static bool IdOk(string id) { return Regex.IsMatch(id, @"\A[0-9a-f]{8}\z"); }
    public static void Save(IEnumerable<Command> all)
    {
        VoiceSettings.Set("own", all.Select(c => (object)new Dictionary<string, object> { { "id", c.Id }, { "say", VoiceSettings.One(c.Say, 300) }, { "do", c.Do }, { "with", c.With }, { "alone", c.Alone } }).ToList());
    }
    // a new one, or the same one changed. A text: why not
    public static string Put(Command c)
    {
        var all = Load(HelperSettings.Load());
        string wrong = Check(c, all);
        if (wrong != null) return wrong;
        if (c.Id == "") c.Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        int at = all.FindIndex(x => x.Id == c.Id);
        if (at >= 0) all[at] = c; else { if (all.Count >= Most) return "There are too many"; all.Add(c); }
        Save(all);
        return null;
    }
    public static void Remove(string id) { Save(Load(HelperSettings.Load()).Where(c => c.Id != id)); }

    public static string[] Ways(string say) { return (say ?? "").Split(',', ';').Select(w => w.Trim()).Where(w => Bare(w).Length > 1).ToArray(); }
    // letters and digits alone: the recognition puts its own signs and capitals
    public static string Bare(string t) { return new string((t ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }

    public static string Check(Command c, List<Command> all)
    {
        var ways = Ways(c.Say);
        if (ways.Length == 0) return "Write what you want to say";
        if (ways.Any(w => w.Length > 60)) return "Too long: a few words";
        foreach (string w in ways) if (all.Any(o => o.Id != c.Id && Ways(o.Say).Any(x => Bare(x) == Bare(w)))) return "Another command of yours has these words";
        // "yes" alone would be missing in every text
        if (c.Alone && ways.Any(w => Bare(w).Length < 6)) return "Too short to be said without \"Computer\": at least six letters";
        string with = (c.With ?? "").Trim();
        if (with == "") return "Something is missing: what should happen?";
        if (with.Length > MostText) return "This text is too long";
        switch (c.Do)
        {
            case "open": return Openable(with) ? null : "There is no such file or folder, and it is no https address";
            case "keys": return Keys(with) == null ? "No keys that can be pressed. For example Ctrl+Shift+M" : null;
            case "mado": return Regex.IsMatch(with, @"[\p{C}]") || Regex.IsMatch(with, @"\A(?:mado\s+)?(?:uninstall|make)\b", RegexOptions.IgnoreCase) ? "This one is only for the keyboard" : null;
            case "tool": return Regex.IsMatch(with, @"\A[a-z0-9][a-z0-9-]{1,40}\z") ? null : "There is no such tool";
            case "text": case "ask": case "task": return null;
        }
        return "There is no such kind";
    }

    public static bool IsAddress(string with) { Uri u; return Uri.TryCreate(with, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http" || u.Scheme == "mailto") && !with.Any(char.IsWhiteSpace) && !with.Contains("\""); }
    // with its whole path: what only has a name could be another file in another folder
    public static bool Openable(string with)
    {
        if (IsAddress(with)) return true;
        try { string f = Environment.ExpandEnvironmentVariables(with); return Regex.IsMatch(f, @"\A(?:[A-Za-z]:\\|\\\\\w)") && f.IndexOfAny(Path.GetInvalidPathChars()) < 0 && (File.Exists(f) || Directory.Exists(f)); }
        catch (ArgumentException) { return false; } catch (NotSupportedException) { return false; }
    }

    // "Ctrl+Shift+M", in German also "Strg+Umschalt+M"; null: nothing that can be pressed. Windows keeps some for itself and for the keyboard
    public static Binding Keys(string with)
    {
        string t = Regex.Replace((with ?? "").ToLowerInvariant(), @"\s*\+\s*(?=\S)", "+").Trim();
        foreach (var w in new[] { "strg=ctrl", "steuerung=ctrl", "umschalt=shift", "windows=win", "entf=delete", "einfg=insert", "pos1=home", "ende=end", "bild auf=page_up", "bild ab=page_down", "pgup=page_up", "pgdn=page_down", "esc=escape", "eingabe=enter", "return=enter", "leertaste=space",
            "r\u00fcck=back", "backspace=back", "druck=print_screen", "print=print_screen", "del=delete", "ins=insert", "links=left", "rechts=right", "oben=up", "unten=down" })
            t = Regex.Replace(t, "(?<=^|\\+)" + w.Split('=')[0] + "(?=\\+|$)", w.Split('=')[1]);
        var parts = t.EndsWith("++", StringComparison.Ordinal) ? t.Substring(0, t.Length - 2).Split('+').Concat(new[] { "+" }).ToArray() : t.Split('+');
        string key = parts.Last();
        if (!Keybinds.Keys.Contains(key)) key = Keybinds.Keys.FirstOrDefault(k => k.StartsWith("oem_", StringComparison.Ordinal) && Keybinds.KeyName(k).ToLowerInvariant() == key);
        if (key == null || parts.Take(parts.Length - 1).Any(p => !new[] { "win", "ctrl", "alt", "shift" }.Contains(p))) return null;
        var b = Binding.Parse(string.Join("+", parts.Take(parts.Length - 1).Concat(new[] { key })), "");
        return b.Win && !b.Ctrl && !b.Alt && !b.Shift && b.Key == "l" || b.Ctrl && b.Alt && b.Key == "delete" ? null : b;
    }

    // ---------------------------------------------------------------- those that are built in
    // Canon: how VoiceWords.cs knows it: a word of the user's own is taken for this. Example: how one says it
    public sealed class BuiltIn { public string Id, Name, Example, Canon; public bool Word; }
    static BuiltIn W(string id, string name, string canon, string example) { return new BuiltIn { Id = id, Name = name, Canon = canon, Example = example, Word = true }; }
    static BuiltIn C(string id, string name, string canon, string example) { return new BuiltIn { Id = id, Name = name, Canon = canon, Example = example }; }
    public static readonly BuiltIn[] All = {
        W("task", "Task", "Task, ", "Task, buy milk tomorrow at nine"), W("aitask", "Task for the AI", "AI task, ", "AI task, every day at eight the weather in Rome"), W("timer", "Timer", "Timer ", "Timer ten minutes"),
        W("alarm", "Alarm", "Alarm ", "Wake me up at half past six"), W("event", "Appointment", "Event, ", "Appointment, dentist on Friday at three"), W("ask", "Question to the AI", "Ask, ", "Ask, how warm is it in Rome?"),
        W("computer", "The word before a command", "Computer, ", "Computer, night light on"),
        C("night", "Night light", "night light", "night light on"), C("silent", "Silent notifications", "silent mode", "silent on"), C("awake", "Stay awake", "stay awake", "stay awake on"), C("mic", "Microphones off", "microphone off", "microphone off"),
        C("volume", "Volume", "volume", "volume 30, louder, quieter, mute"), C("wallpaper", "Next wallpaper", "next wallpaper", "next wallpaper"), C("theme", "Theme", "theme", "dark theme, light theme, theme Nord"), C("layout", "Next layout", "next layout", "next layout"),
        C("screenshot", "Screenshot", "screenshot", "screenshot"), C("lock", "Lock the PC", "lock", "lock"), C("quiet", "Stop the timer", "stop timer", "stop the timer"), C("open", "Open widgets and settings", "open", "open my tasks, open the sound settings") };

    // for VoiceWords.Sort: all of it that was changed
    public sealed class Mine
    {
        public List<Command> Own = new List<Command>();
        public HashSet<string> Off = new HashSet<string>();
        public Dictionary<string, string[]> More = new Dictionary<string, string[]>();
    }
    public static Mine Of(Dictionary<string, object> s)
    {
        var m = new Mine { Own = Load(s) };
        foreach (var b in All)
        {
            object o = Json.Get(VoiceSettings.Of(s, "built"), b.Id);
            if (Json.Bool(Json.Get(o, "off"), false) && b.Id != "computer") m.Off.Add(b.Id);
            var more = Ways(VoiceSettings.One(Json.Get(o, "more"), 300));
            if (more.Length > 0) m.More[b.Id] = more.OrderByDescending(w => w.Length).ToArray();
        }
        return m;
    }
    public static string MoreOf(Dictionary<string, object> s, string id) { return VoiceSettings.One(Json.Get(Json.Get(VoiceSettings.Of(s, "built"), id), "more"), 300); }
    public static void Change(string id, string what, object value)
    {
        var all = Json.Obj(VoiceSettings.Of(HelperSettings.Load(), "built")) ?? new Dictionary<string, object>();
        var one = Json.Obj(Json.Get(all, id)) ?? new Dictionary<string, object>();
        one[what] = value;
        all[id] = one;
        VoiceSettings.Set("built", all);
    }
}
