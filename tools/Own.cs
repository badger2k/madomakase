// Own: what users make themselves, with a coding agent or by hand: themes, widgets for the bar, tools (scripts for a
// shortcut), and changes to the shortcuts and rules for windows. It is made in a folder of its own, %USERPROFILE%\madomakase-own, which no update and no uninstall touches:
//   themes\<id>.json                    one theme, as in themes.json
//   widgets\My<Name>\My<Name>.qml       a widget for the bar, with own.json next to it: { "title": "...", "hint": "..." }
//   tools\<id>\run.ps1                  a script, with own.json too; it gets a shortcut in Settings > Keybindings
//   shortcuts\<id>.json                 changes to the shortcuts (Shortcuts.cs)
//   rules\<id>.json                     what happens to a program's windows when they open (WindowRules.cs)
//   AGENTS.md                           what an agent has to know (own-guide.md); CLAUDE.md and GEMINI.md point to it
//
//   MadomakaseHelper.exe --own check [<kind> <id>]       what is wrong with it, one line each; nothing wrong: exit code 0
//   MadomakaseHelper.exe --own add|remove <kind> <id>    puts it into the desktop, or takes it out; the files stay
//                                                       shortcuts and rules: only the user does that, in Settings
//   MadomakaseHelper.exe --own keys | windows [<process>] what the agent needs to know for shortcuts and rules
//   MadomakaseHelper.exe --own make <kind> <agent>       opens the agent there; what is wished for is in own-request.txt (Settings)
//
// Something is only added when somebody asks for it and the check finds nothing. Shared by MadomakaseHelper and
// MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class Own
{
    public static readonly string[] Kinds = { "theme", "widget", "tool", "shortcut", "rule" };
    // they change what is there: the user sees what, and applies it
    public static bool ByUser(string kind) { return kind == "shortcut" || kind == "rule"; }
    static bool OneFile(string kind) { return kind == "theme" || ByUser(kind); }
    public static string Root { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "madomakase-own"); } }
    static string HelperDir { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    public static string RequestFile { get { return Path.Combine(HelperDir, "own-request.txt"); } }
    static string ThemesFile { get { return Path.Combine(Path.GetDirectoryName(HelperDir), "MadomakaseTheme", "themes.json"); } }
    const string ThemesKey = "own_themes";                               // settings.json: the ids of those added from here

    public sealed class Item
    {
        public string Kind, Id, Title, Hint, Place;                      // Place: its file (theme) or folder
        public List<string> Wrong = new List<string>(), Hints = new List<string>(), Changes = new List<string>();      // Changes: shortcuts and rules, a line for each
        public List<string> Care = new List<string>();                   // those of the hints that the user should see before it is added
        public bool Added, Changed;                                      // Changed: not as it was added any more
    }

    static bool IdOk(string kind, string id) { return id != null && (kind == "widget" ? BarConfig.IsOwn(id) : Regex.IsMatch(id, @"^[a-z0-9][a-z0-9-]{1,40}\z")); }
    static string PlaceOf(string kind, string id) { return OneFile(kind) ? Path.Combine(Root, kind + "s", id + ".json") : Path.Combine(Root, kind + "s", id); }
    static string LiveWidget(string id) { return Path.Combine(HelperSettings.BarDir, "widgets", id); }

    // kind: only these. The catalog of shortcuts asks for the tools, and the check of shortcuts asks the catalog
    public static List<Item> All(string only = null)
    {
        var list = new List<Item>();
        foreach (var kind in Kinds.Where(k => (only == null || k == only) && JustBar.HasKind(k)))
        {
            string dir = Path.Combine(Root, kind + "s");
            if (!Directory.Exists(dir)) continue;
            var names = OneFile(kind) ? Directory.GetFiles(dir, "*.json").Select(Path.GetFileNameWithoutExtension) : Directory.GetDirectories(dir).Select(Path.GetFileName);
            list.AddRange(names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).Select(n => Look(kind, n)));
        }
        return list;
    }

    // ---------------------------------------------------------------- the check
    public static Item Look(string kind, string id)
    {
        var it = new Item { Kind = kind, Id = id, Title = id };
        if (!IdOk(kind, id))
        {
            it.Wrong.Add(kind == "widget" ? "the name has to be My and then letters and digits, e.g. MyTimer" : "the name may only have small letters, digits and -, two or more");
            return it;
        }
        it.Place = PlaceOf(kind, id);
        try
        {
            if (kind == "theme") Theme(it); else if (ByUser(kind)) Change(it); else Folder(it);
        }
        catch (Exception e) { it.Wrong.Add(e.Message); }
        return it;
    }

    static void Words(Item it, object o)
    {
        string title = Json.Get(o, "title") as string;
        // it becomes the name of a folder for the wallpapers too
        if (title == null || !Regex.IsMatch(title, @"^[\p{L}\p{N}][\p{L}\p{N} '&()+-]{0,38}\z") || title.EndsWith(" ")) it.Wrong.Add("\"title\": 1 to 39 letters, digits, spaces and ' & ( ) + -");
        else it.Title = title;
        string hint = Json.Get(o, "hint") as string;
        if (hint != null && hint.Length <= 160 && !hint.Any(char.IsControl)) it.Hint = hint;
        else if (it.Kind != "theme") it.Wrong.Add("\"hint\": one line that says what it does, 160 characters at most");
    }

    static bool Colour(object o) { return o is string && Regex.IsMatch((string)o, @"^#[0-9a-fA-F]{6}\z"); }
    static double Light(string hex)
    {
        var c = ColorTranslator.FromHtml(hex);
        Func<int, double> f = v => { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); };
        return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B);
    }
    static double Contrast(string a, string b) { double x = Light(a), y = Light(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }

    static void Theme(Item it)
    {
        var o = Json.Parse(File.ReadAllText(it.Place)) as Dictionary<string, object>;
        if (o == null) { it.Wrong.Add("the file is not a JSON object"); return; }
        Words(it, o);
        var colors = Json.Get(o, "colors") as Dictionary<string, object>;
        var names = new[] { "accent", "cursor", "foreground", "background", "selection_foreground", "selection_background" }.Concat(Enumerable.Range(0, 16).Select(i => "color" + i)).ToList();
        var bad = names.Where(n => !Colour(Json.Get(colors, n))).ToList();
        if (bad.Count > 0) it.Wrong.Add("\"colors\": missing or not like #1a2b3c: " + string.Join(", ", bad));
        // these go into the files of other programs
        foreach (var k in new[] { "highlight", "border", "browser" }) if (o.ContainsKey(k) && !Colour(o[k])) it.Wrong.Add("\"" + k + "\" is not like #1a2b3c");
        if (o.ContainsKey("palette"))
        {
            var p = o["palette"] as Dictionary<string, object>;
            if (p == null || p.Any(c => !Regex.IsMatch(c.Key, @"^base_0[0-9a-f]\z") || !Colour(c.Value))) it.Wrong.Add("\"palette\": base_00 to base_0f with colours like #1a2b3c");
        }
        if (o.ContainsKey("light") && !(o["light"] is bool)) it.Wrong.Add("\"light\" is true or false");
        if (o.ContainsKey("backgrounds") && Json.List(o["backgrounds"]).Any(u => !(u is string) || !Regex.IsMatch((string)u, @"^https://[^\s""']+\.(jpe?g|png|webp)\z", RegexOptions.IgnoreCase)))
            it.Wrong.Add("\"backgrounds\": https addresses of .jpg, .png or .webp pictures (or leave it out)");
        if (bad.Count == 0)
        {
            string back = (string)colors["background"];
            if (Contrast((string)colors["foreground"], back) < 7) it.Hints.Add("text is hard to read: contrast of foreground and background is under 7");
            if (Contrast((string)colors["accent"], back) < 3) it.Hints.Add("the accent hardly shows: its contrast to the background is under 3");
            if (Light(back) > 0.4 != Json.Bool(Json.Get(o, "light"), false)) it.Hints.Add("\"light\" does not fit the background");
        }
        object there = Json.Get(Json.Get(Json.ReadFile(ThemesFile), "themes"), it.Id);
        bool mine = Json.List(Json.Get(HelperSettings.Load(), ThemesKey)).Contains(it.Id);
        if (there != null && !mine) it.Wrong.Add("madomakase has a theme with this name already");
        it.Added = there != null && mine;
        it.Changed = it.Added && Json.Write(there) != Json.Write(o);
    }

    static object Parsed(Item it)
    {
        if (new FileInfo(it.Place).Length > 100000) throw new InvalidOperationException("the file is too large");
        return Json.Parse(File.ReadAllText(it.Place));
    }

    static void Change(Item it)
    {
        if (!File.Exists(it.Place)) { it.Wrong.Add("the file is missing"); return; }
        var o = Parsed(it) as Dictionary<string, object>;
        if (o == null) { it.Wrong.Add("the file is not a JSON object"); return; }
        Words(it, o);
        if (it.Kind == "shortcut") Shortcuts.Look(it, o); else WindowRules.Look(it, o);
    }

    static void Folder(Item it)
    {
        string about = Path.Combine(it.Place, "own.json"), main = Path.Combine(it.Place, it.Kind == "widget" ? it.Id + ".qml" : "run.ps1");
        if (!File.Exists(about)) it.Wrong.Add("own.json is missing"); else Words(it, Json.Parse(File.ReadAllText(about)));
        if (!File.Exists(main)) { it.Wrong.Add(Path.GetFileName(main) + " is missing"); return; }
        Safe(it);
        if (it.Kind == "tool") { it.Added = true; return; }              // it runs from here

        foreach (var f in Files(it.Place).Where(f => f.EndsWith(".qml", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".js", StringComparison.OrdinalIgnoreCase)))
        {
            string name = Path.GetFileName(f), code = Regex.Replace(File.ReadAllText(f), @"(?m)(^|\s)//.*$", "");
            if (Regex.IsMatch(code, @"interval:\s*\d{1,3}\b")) it.Hints.Add(name + ": a timer faster than one second: only while a popup is open");
            if (Regex.IsMatch(code, @"\bbar\.iconFont\b") && !Regex.IsMatch(code, @"\bMadoIcon\s*\{")) it.Hints.Add(name + ": an icon on the bar belongs in MadoIcon (see AGENTS.md), so that it is as large as the others and in line with them");
            if (Regex.IsMatch(code, @"Component\.onCompleted[^\n]*\.run\(")) it.Hints.Add(name + ": it starts a program when the bar starts, once per monitor");
        }
        string live = LiveWidget(it.Id);
        it.Added = Directory.Exists(live);
        it.Changed = it.Added && !Files(it.Place).Select(f => f.Substring(it.Place.Length) + new FileInfo(f).Length + Hash(f)).SequenceEqual(Files(live).Select(f => f.Substring(live.Length) + new FileInfo(f).Length + Hash(f)));
    }

    // ---------------------------------------------------------------- what our rules forbid, as far as the text of a file shows it
    // For mistakes, not against somebody who hides something: it is code that runs with the user's rights, and Settings says so. Comments
    // do not count. Wrong: there is always a safer way. Care: may be right, but the user should know it before it is added.
    const string Program = @"\.(?:exe|msi|msix|msixbundle|appx|ps1|psm1|bat|cmd|vbs|scr|dll|jar)\b";
    static readonly string[][] Never =
    {
        new[] { @"\b(?:Invoke-Expression|iex)\b", "runs text as a command (Invoke-Expression): start programs with & and separate arguments" },
        new[] { @"\s-(?:enc|encodedcommand)\b", "hides a command (-EncodedCommand): write it so that everybody can read it" },
        new[] { @"\bVerb\s*=?\s*[""']?RunAs\b|(?m:^|[|;&{(])[ \t]*(?:sudo|gsudo|runas)(?:\.exe)?[ \t]", "wants admin rights: not in what is made here" },
        new[] { @"ServerCertificateValidationCallback|ServerCertificateCustomValidationCallback|DangerousAcceptAny|-SkipCertificateCheck\b|-AllowUnencryptedAuthentication\b|ignoreSslErrors|\bcurl(?:\.exe)?\b[^\r\n]*\s(?:-k|--insecure)\b", "switches off the check who answers (certificates)" },
        new[] { @"\bSsl[23]\b|(?:SecurityProtocol|SslProtocol)[^\r\n]*\bTls(?:1?1|10)?\b", "allows old encryption: leave it to Windows, or TLS 1.2 and 1.3 only" },
        new[] { @"\b(?:HttpListener|TcpListener|WebSocketServer|NamedPipeServerStream)\b|\bhttp\.server\b", "waits for connections: other programs or PCs could get in" },
        new[] { @"\b(?:Set-ExecutionPolicy|(?:Add|Set)-MpPreference|New-NetFirewallRule|Set-NetFirewall\w+|Disable-NetFirewallRule)\b|\badvfirewall\b", "changes what protects Windows" },
        new[] { @"https?://[^\s""'<>]+" + Program + @"|-OutFile\b[^\r\n|;]*" + Program, "gets a program from the internet: nothing that was downloaded may run" },
    };
    static readonly string[][] Known =
    {
        new[] { @"XMLHttpRequest|https://|wss://|\bWebSocket\b|\bInvoke-(?:WebRequest|RestMethod)\b|\b(?:iwr|irm)\b|\b(?:HttpClient|WebClient|curl|wget)\b", "goes on the internet, or opens a page there" },
        new[] { @"(?i)(?:password|passwort|passwd|api[_-]?key|access[_-]?token|secret)[""']?\s*[:=]\s*[""'][^""'\s$]{8,}[""']", "seems to have a password or key in it: it does not belong in a file" },
        new[] { @"\b(?:MediaCapture|MediaRecorder|CaptureSession|AudioInput|WaveInEvent|waveInOpen)\b|audio=|video=", "seems to use the microphone or a camera" },
        new[] { @"\b(?:Remove-Item|Clear-Content|Clear-RecycleBin)\b|\]::Delete\(", "deletes something" },
    };
    // only for the one who makes it
    static readonly string[][] Better =
    {
        new[] { @"\bStart-Process[ \t]+(?:-FilePath[ \t]+)?[""']?(?!wt\b)[\w.-]+[""']?(?=[ \t\r\n;|)]|\z)(?<![ \t]-\w+)", "starts a program without its folder: give the full path, or a file of that name in the current folder may run" },
        new[] { @"\bcommand\s*[:=]\s*\[\s*""[^""\\/:]+""", "starts a program without its folder: give the full path, or a file of that name in the current folder may run" },
        new[] { @"""(?:-c|-Command|/c|/k)""\s*,[^\]\r\n]*(?:\+|\$\{)", "puts text together to a command: hand it over as an argument of its own, or in a file" },
        new[] { @"\b(?:Text|TextEdit|Label)\.(?:RichText|StyledText|MarkdownText)\b", "shows text with markup: text from outside only as Text.PlainText" },
        new[] { @"(?s)\A(?!.*\bContextMenu\.menu\s*:\s*null).*?\bText(?:Field|Area)\s*\{", "a text field without ContextMenu.menu: null: the menu of a right-click closes the popup under it" },
    };

    static string Plain(string file)
    {
        string t = File.ReadAllText(file), blocks = null, line = null;
        switch (Path.GetExtension(file).ToLowerInvariant())
        {
            case ".qml": case ".js": blocks = @"/\*.*?\*/"; line = @"(?m)(?<=^|\s)//.*$"; break;
            case ".ps1": case ".psm1": blocks = @"<#.*?#>"; line = @"(?m)(?<=^|\s)#.*$"; break;
            case ".py": line = @"(?m)(?<=^|\s)#.*$"; break;
        }
        // the lines stay, for their numbers
        if (blocks != null) t = Regex.Replace(t, blocks, m => new string('\n', m.Value.Count(c => c == '\n')), RegexOptions.Singleline);
        return line == null ? t : Regex.Replace(t, line, "");
    }

    static void Safe(Item it)
    {
        var files = Files(it.Place);
        foreach (var f in files.Take(200))
        {
            string name = f.Substring(it.Place.Length + 1).Replace('\\', '/'), end = Path.GetExtension(f).ToLowerInvariant();
            if (Regex.IsMatch(end, @"\A\.(exe|dll|msi|scr|com|jar|pyd|node)\z")) { Tell(it, name + ": is a program: only from somebody you trust"); continue; }
            if (!Regex.IsMatch(end, @"\A\.(qml|js|mjs|ps1|psm1|py|cmd|bat|vbs|cs)\z")) continue;
            if (new FileInfo(f).Length > 1 << 20) { Tell(it, name + ": is too large to be checked"); continue; }
            string code = Plain(f);
            Func<Match, string> at = m => name + ", line " + (code.Take(m.Index + m.Value.Length - m.Value.TrimStart().Length).Count(c => c == '\n') + 1) + ": ";
            foreach (var r in Never) { var m = Regex.Match(code, r[0], RegexOptions.IgnoreCase); if (m.Success) it.Wrong.Add(at(m) + r[1]); }
            foreach (Match m in Regex.Matches(code, @"\b(?:http|ws)://([^\s/""'<>:)]*)", RegexOptions.IgnoreCase))
            {
                string host = m.Groups[1].Value.ToLowerInvariant();
                // names of formats, no addresses; and this PC itself
                if (Regex.IsMatch(host, @"\A(?:schemas\.\w+\.(?:com|org)|www\.w3\.org|purl\.org|localhost|127\.[\d.]+|\[)")) continue;
                if (Regex.IsMatch(host, @"\A(?:10\.|192\.168\.|172\.(?:1[6-9]|2\d|3[01])\.|169\.254\.)|\.(?:local|lan|home|internal|box)\z|\A[\w-]*\z|[$+]")) Tell(it, at(m) + "sends without encryption (http): only within your own network");
                else it.Wrong.Add(at(m) + "sends without encryption (http): https only");
                break;
            }
            foreach (var r in Known) { var m = Regex.Match(code, r[0]); if (m.Success) Tell(it, at(m) + r[1]); }
            foreach (var r in Better) { var m = Regex.Match(code, r[0]); if (m.Success) it.Hints.Add(at(m) + r[1]); }
            // a hint of the bar takes < as markup, and a picture in that is fetched
            foreach (Match m in Regex.Matches(code, @"\bToolTip\.text\s*:\s*([^\r\n]+)"))
            {
                string says = Regex.Replace(m.Groups[1].Value, @"""(?:[^""\\]|\\.)*""", "");
                if (!Regex.IsMatch(says, @"[A-Za-z]") || Regex.IsMatch(m.Groups[1].Value, @"replace\(/</")) continue;
                it.Hints.Add(at(m) + "is any of this text from outside? A ToolTip takes < as markup: .replace(/</g, \"\\u2039\")");
                break;
            }
        }
        if (files.Count > 200) Tell(it, "has more than 200 files: not all were checked");
    }
    static void Tell(Item it, string what) { it.Hints.Add(what); it.Care.Add(what); }

    // in the user's language: "run.ps1, line 3: ..."
    public static string Said(string what)
    {
        var m = Regex.Match(what, @"\A([^\s:]+\.\w+)(?:, line (\d+))?: (.+)\z");
        return !m.Success ? Lang.X(what) : m.Groups[1].Value + (m.Groups[2].Success ? ", " + Lang.X("line") + " " + m.Groups[2].Value : "") + ": " + Lang.X(m.Groups[3].Value);
    }

    static string Hash(string file) { using (var h = System.Security.Cryptography.SHA256.Create()) using (var s = File.OpenRead(file)) return Convert.ToBase64String(h.ComputeHash(s)); }

    // what belongs to a widget; no hidden folders, and nothing that leads somewhere else
    static List<string> Files(string dir)
    {
        var list = Directory.GetFiles(dir).ToList();
        foreach (var d in new DirectoryInfo(dir).GetDirectories()) if (!d.Name.StartsWith(".") && (d.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden)) == 0) list.AddRange(Files(d.FullName));
        return list.OrderBy(f => f, StringComparer.Ordinal).ToList();
    }

    // ---------------------------------------------------------------- into the desktop, and out
    public static void Add(string kind, string id)
    {
        var it = Look(kind, id);
        if (it.Wrong.Count > 0) throw new InvalidOperationException(it.Title + ": " + it.Wrong[0]);
        if (kind == "shortcut") Shortcuts.Apply(it, Parsed(it));
        else if (kind == "rule") WindowRules.Put(id, Parsed(it));
        else if (kind == "theme")
        {
            var root = Json.ReadFile(ThemesFile);
            ((Dictionary<string, object>)root["themes"])[id] = Json.Parse(File.ReadAllText(it.Place));
            // first the note that it is ours: a theme without it could not be taken out again
            Note(id, true);
            Json.WriteFile(ThemesFile, root);
        }
        else if (kind == "widget")
        {
            string live = LiveWidget(id);
            var files = Files(it.Place);
            if (files.Count > 200 || files.Sum(f => new FileInfo(f).Length) > 20 << 20) throw new InvalidOperationException(it.Title + ": more than 200 files or 20 MB");
            if (Directory.Exists(live)) foreach (var old in Files(live)) if (!File.Exists(it.Place + old.Substring(live.Length))) File.Delete(old);
            foreach (var f in files) { string to = live + f.Substring(it.Place.Length); Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(f, to, true); }
            var l = Json.ReadFile(HelperSettings.LayoutFile);
            if (!new[] { "left", "center", "right" }.Any(p => Json.List(Json.Get(l, p)).Contains(id)))
            {
                var right = Json.List(Json.Get(l, "right")).ToList();
                right.Insert(Math.Max(0, right.Count - 1), id);
                l["right"] = right;
                Json.WriteFile(HelperSettings.LayoutFile, l);
            }
            BarConfig.Write();
        }
    }

    public static void Remove(string kind, string id)
    {
        if (!IdOk(kind, id)) throw new InvalidOperationException("there is no " + kind + " " + id);
        if (kind == "shortcut") Shortcuts.TakeBack(id);
        else if (kind == "rule") WindowRules.Put(id, null);
        else if (kind == "theme")
        {
            if (!Json.List(Json.Get(HelperSettings.Load(), ThemesKey)).Contains(id)) throw new InvalidOperationException("this theme was not added from here");
            var now = Json.ReadFile(Path.Combine(Path.GetDirectoryName(ThemesFile), "current.json"));
            if (Json.Get(now, "theme") as string == id) throw new InvalidOperationException("it is the theme in use: choose another one first");
            var root = Json.ReadFile(ThemesFile);
            ((Dictionary<string, object>)root["themes"]).Remove(id);
            Json.WriteFile(ThemesFile, root);
            Note(id, false);
        }
        else if (kind == "widget")
        {
            // off the bar first, so that YASB does not look for it
            var l = Json.ReadFile(HelperSettings.LayoutFile);
            foreach (var p in new[] { "left", "center", "right", "hidden" }) l[p] = Json.List(Json.Get(l, p)).Where(x => x as string != id).ToList();
            Json.WriteFile(HelperSettings.LayoutFile, l);
            BarConfig.Write();
            if (Directory.Exists(LiveWidget(id))) Directory.Delete(LiveWidget(id), true);
        }
    }

    static void Note(string id, bool on)
    {
        var s = HelperSettings.Load();
        var list = Json.List(Json.Get(s, ThemesKey)).Where(x => x as string != id).ToList();
        if (on) list.Add(id);
        s[ThemesKey] = list;
        HelperSettings.Save(s);
    }

    // the shortcut's command for a tool
    public static string ToolCommand(string id) { return "shell-exec --hide-window pwsh -NoProfile -ExecutionPolicy Bypass -File \"%USERPROFILE%\\madomakase-own\\tools\\" + id + "\\run.ps1\""; }

    // ---------------------------------------------------------------- the folder and the agent
    // The guide is written anew each time, so that it fits the version installed; what is in CLAUDE.md and GEMINI.md stays.
    public static void Prepare()
    {
        foreach (var k in Kinds) Directory.CreateDirectory(Path.Combine(Root, k + "s"));
        File.Copy(Path.Combine(HelperDir, "own-guide.md"), Path.Combine(Root, "AGENTS.md"), true);
        foreach (var f in new[] { "CLAUDE.md", "GEMINI.md" }) { string p = Path.Combine(Root, f); if (!File.Exists(p)) File.WriteAllText(p, "@AGENTS.md\n"); }
    }

    // the ones that write code in a folder
    public static List<Ai.Provider> Agents(Ai.Found found) { return new[] { "claude-code", "codex", "antigravity", "gemini-cli" }.Select(Ai.Find).Where(p => p != null && found.Has(p)).ToList(); }

    // the one chosen here, else the one that is used in the AI popup
    public static string Agent(Dictionary<string, object> s, List<Ai.Provider> agents)
    {
        return new[] { Json.Get(s, "own_agent") as string, Ai.Default(s), Ai.Answerer(s) }.FirstOrDefault(id => agents.Any(p => p.Id == id)) ?? (agents.Count > 0 ? agents[0].Id : "");
    }

    public static string Request(string kind, string wish)
    {
        wish = Regex.Replace(wish ?? "", @"\s+", " ").Trim();
        return "Read AGENTS.md in this folder first: it has the methods, the design and the rules of madomakase, and they all count here. You need its parts How to work, Design, Rules and " +
            (kind == "rule" ? "Rule for windows" : char.ToUpperInvariant(kind[0]) + kind.Substring(1)) + (JustBar.On ? ". This PC has only the bar of madomakase: no GlazeWM, no Flow Launcher, no themes, and no workspaces. Its shortcuts are in " + HelperSettings.GlazeConfig + " and only take commands that begin with shell-exec" : "") + ". Write only in this folder, check the result as it says, and ask me before anything is added. Then " + (kind == "shortcut" ? "help me with the shortcuts" : kind == "rule" ? "make a rule for windows" : "make a " + kind) + " for madomakase. " +
            (wish == "" ? (ByUser(kind) ? "Ask me first what I want." : "Ask me first what it should be like.") : "This is what I want: " + wish);
    }
}
