// Ai: the AI services the bar's AI widget (MadoAI.qml) offers, which of them are switched on, the default, and where the
// apps and command line tools of this PC are. madomakase only opens them: a web page (with the question already in it where
// the site takes one in its address), an app, or a command line tool in a terminal. Nothing is sent by madomakase itself.
//
// settings.json "ai": { "default": "<id>", "on": [ids], "off": [ids], "models": { "<id>": "<model>" }, "efforts": { "<id>": "high" }, "terminal_models", "terminal_efforts": the same for a terminal, "instructions": "<text>", "history": false, "folder": "<path>", "disabled": true }
// "on" / "off" are what was switched in Settings > AI; the others follow Provider.On (and whether it is installed).
// Shared by MadomakaseHelper (AiLaunch.cs) and MadomakaseSettings (AiPage). C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

public static class Ai
{
    public const string Key = "ai";

    public sealed class Provider
    {
        public string Id, Name, Kind;            // Kind: web, app, cli
        public string Url, Home;                 // web: Url with {q} for the question, or null; Home without one
        public string App;                       // app: its name in the Start menu
        public string Cli;                       // cli: the command
        public string ModelFlag, PromptFlag;     // cli: "--model", "-i" ... before the model and the question
        public string[] Models;                  // cli: suggestions, the first one is the tool's own default (empty)
        public bool On;                          // switched on by default (apps and tools: when installed)
        public bool Answers;                     // cli: can answer in the widget itself (AiLaunch.Answer)
        public bool Sees;                        // ... also about a picture
        public string Hint;
    }

    public static readonly Provider[] All =
    {
        new Provider { Id = "claude", Name = "Claude", Kind = "web", Url = "https://claude.ai/new?q={q}", Home = "https://claude.ai/new", On = true, Hint = "claude.ai" },
        new Provider { Id = "claude-app", Name = "Claude app", Kind = "app", App = "Claude", On = true, Hint = "Claude for Windows" },
        new Provider { Id = "claude-code", Name = "Claude Code", Kind = "cli", Cli = "claude", ModelFlag = "--model", Models = new[] { "", "opus", "sonnet", "haiku" }, On = true, Answers = true, Sees = true, Hint = "In a terminal" },
        new Provider { Id = "chatgpt", Name = "ChatGPT", Kind = "web", Url = "https://chatgpt.com/?q={q}", Home = "https://chatgpt.com/", On = true, Hint = "chatgpt.com" },
        new Provider { Id = "chatgpt-app", Name = "ChatGPT app", Kind = "app", App = "ChatGPT", On = true, Hint = "ChatGPT for Windows" },
        new Provider { Id = "codex", Name = "Codex", Kind = "cli", Cli = "codex", ModelFlag = "-m", Models = new[] { "" }, On = true, Answers = true, Sees = true, Hint = "OpenAI's Codex CLI, in a terminal" },
        new Provider { Id = "gemini", Name = "Gemini", Kind = "web", Home = "https://gemini.google.com/app", On = true, Hint = "gemini.google.com; the question goes to the clipboard" },
        new Provider { Id = "gemini-cli", Name = "Gemini CLI", Kind = "cli", Cli = "gemini", ModelFlag = "-m", PromptFlag = "-i", Models = new[] { "" }, On = true, Answers = true, Sees = true, Hint = "In a terminal" },
        new Provider { Id = "brave", Name = "Ask Brave", Kind = "web", Url = "https://search.brave.com/ask?q={q}", Home = "https://search.brave.com/ask", On = true, Hint = "search.brave.com" },
        new Provider { Id = "perplexity", Name = "Perplexity", Kind = "web", Url = "https://www.perplexity.ai/search?q={q}", Home = "https://www.perplexity.ai/", Hint = "perplexity.ai" },
        new Provider { Id = "copilot", Name = "Copilot", Kind = "web", Url = "https://copilot.microsoft.com/?q={q}", Home = "https://copilot.microsoft.com/", Hint = "copilot.microsoft.com" },
        new Provider { Id = "google-ai", Name = "Google AI Mode", Kind = "web", Url = "https://www.google.com/search?udm=50&q={q}", Home = "https://www.google.com/search?udm=50", Hint = "google.com" },
        new Provider { Id = "le-chat", Name = "Le Chat", Kind = "web", Url = "https://chat.mistral.ai/chat?q={q}", Home = "https://chat.mistral.ai/chat", Hint = "Mistral, chat.mistral.ai" },
        new Provider { Id = "grok", Name = "Grok", Kind = "web", Url = "https://grok.com/?q={q}", Home = "https://grok.com/", Hint = "grok.com" },
        new Provider { Id = "deepseek", Name = "DeepSeek", Kind = "web", Home = "https://chat.deepseek.com/", Hint = "chat.deepseek.com; the question goes to the clipboard" },
        new Provider { Id = "ollama", Name = "Ollama", Kind = "cli", Cli = "ollama", PromptFlag = "run", Models = new string[0], On = true, Answers = true, Hint = "Models on this PC, in a terminal" },
        // Docker Sandboxes: a coding agent in an isolated sandbox with the folder; "model" is the agent there
        new Provider { Id = "sbx", Name = "Docker Sandbox", Kind = "cli", Cli = "sbx", Models = new[] { "", "claude", "codex", "copilot", "cursor", "opencode", "kiro", "droid", "devin", "shell" }, On = true,
            Hint = "A coding agent in a Docker sandbox (sbx run); sbx login once. The question goes to the clipboard" },
    };

    // "disabled": no AI at all (quick start guide, Settings > AI): no widget, no page Make your own, nothing about it elsewhere
    public static bool Off { get { return Json.Bool(Json.Get(Config(HelperSettings.Load()), "disabled"), false); } }
    public static void SetOff(bool off) { var s = HelperSettings.Load(); var c = Config(s); if (off) c["disabled"] = true; else c.Remove("disabled"); s[Key] = c; HelperSettings.Save(s); }

    // the agent Docker Sandbox starts, or a profile (Sandbox.cs)
    public static string SandboxAgent(Dictionary<string, object> s) { string m = Model(s, Find("sbx"), true); return m == "" ? "claude" : m; }

    // ask for the folder each time a command line tool starts (else the last one)
    public static bool AskFolder(Dictionary<string, object> s) { return Json.Bool(Json.Get(Config(s), "ask_folder"), true); }
    public static void SetAskFolder(Dictionary<string, object> s, bool on) { var c = Config(s); c["ask_folder"] = on; s[Key] = c; }

    // the popup's small movements
    public static bool Moves(Dictionary<string, object> s) { return Json.Bool(Json.Get(Config(s), "moves"), HelperSettings.Moves); }
    public static void SetMoves(Dictionary<string, object> s, bool on) { var c = Config(s); c["moves"] = on; s[Key] = c; }

    // which tool answers in the widget (Enter); "" none
    public static string Answerer(Dictionary<string, object> s) { return Json.Get(Config(s), "answer") as string ?? ""; }
    public static void SetAnswerer(Dictionary<string, object> s, string id) { var c = Config(s); c["answer"] = id; s[Key] = c; }

    public static Provider Find(string id) { return All.FirstOrDefault(p => p.Id == id); }

    static Dictionary<string, object> Config(Dictionary<string, object> s) { return Json.Obj(Json.Get(s, Key)) ?? new Dictionary<string, object>(); }
    static List<string> Ids(Dictionary<string, object> c, string key) { return Json.List(Json.Get(c, key)).OfType<string>().ToList(); }

    // switched on: as set in Settings > AI, else on by default where it can be opened
    public static bool Enabled(Dictionary<string, object> s, Provider p, Found found)
    {
        var c = Config(s);
        if (Ids(c, "off").Contains(p.Id)) return false;
        if (Ids(c, "on").Contains(p.Id)) return true;
        return p.On && (p.Kind == "web" || found.Has(p));
    }

    // the ones to choose from. Secure answers need no tool on this PC: it is in the sandbox (AiSandbox.cs)
    public static List<Provider> Usable(Dictionary<string, object> s, Found found)
    {
        var on = All.Where(p => Enabled(s, p, found) && found.Has(p)).ToList();
        var rules = AiSandbox.Load(s);
        if (rules.On && !on.Any(p => AiSandbox.Guards(p, rules))) on.Insert(0, Find("claude-code"));
        return on;
    }

    public static void SetEnabled(Dictionary<string, object> s, string id, bool on)
    {
        var c = Config(s);
        var yes = Ids(c, "on"); var no = Ids(c, "off");
        yes.Remove(id); no.Remove(id);
        (on ? yes : no).Add(id);
        c["on"] = yes.Cast<object>().ToList(); c["off"] = no.Cast<object>().ToList();
        s[Key] = c;
    }

    public static string Default(Dictionary<string, object> s) { return Json.Get(Config(s), "default") as string ?? "claude"; }
    public static void SetDefault(Dictionary<string, object> s, string id) { var c = Config(s); c["default"] = id; s[Key] = c; }

    // Two of each, on their own: for answers in the popup ("models", "efforts"), and for the tool in a terminal
    // ("terminal_models", "terminal_efforts"). Up to 0.7.2 there was one for both, which counts until something is set.
    static object Chosen(Dictionary<string, object> c, string what, bool terminal) { return Json.Get(c, terminal && c.ContainsKey("terminal_" + what) ? "terminal_" + what : what); }
    static void Choose(Dictionary<string, object> s, string what, bool terminal, string id, string value)
    {
        var c = Config(s);
        if (!c.ContainsKey("terminal_" + what)) c["terminal_" + what] = new Dictionary<string, object>(Json.Obj(Json.Get(c, what)) ?? new Dictionary<string, object>());
        string key = terminal ? "terminal_" + what : what;
        var m = Json.Obj(Json.Get(c, key)) ?? new Dictionary<string, object>();
        if (string.IsNullOrWhiteSpace(value)) m.Remove(id); else m[id] = value.Trim();
        c[key] = m; s[Key] = c;
    }

    public static string Model(Dictionary<string, object> s, Provider p, bool terminal) { return Json.Get(Chosen(Config(s), "models", terminal), p.Id) as string ?? ""; }
    public static void SetModel(Dictionary<string, object> s, string id, string model, bool terminal) { Choose(s, "models", terminal, id, model); }
    // how long it thinks (AiModels.Efforts), "" the tool's own
    public static string Effort(Dictionary<string, object> s, Provider p, bool terminal)
    {
        string e = Json.Get(Chosen(Config(s), "efforts", terminal), p.Id) as string ?? "";
        return AiModels.Efforts(p).Contains(e) ? e : "";
    }
    public static void SetEffort(Dictionary<string, object> s, string id, string effort, bool terminal) { Choose(s, "efforts", terminal, id, effort); }

    // what goes before each question that is answered in the widget, e.g. "Short answers."
    public static string Instructions(Dictionary<string, object> s) { return (Json.Get(Config(s), "instructions") as string ?? "").Trim(); }
    public static void SetInstructions(Dictionary<string, object> s, string text) { var c = Config(s); if (string.IsNullOrWhiteSpace(text)) c.Remove("instructions"); else c["instructions"] = text.Trim(); s[Key] = c; }

    // a model name goes onto a command line: letters, digits and . _ : - / only
    public static bool ModelOk(string m) { return m == "" || Regex.IsMatch(m, @"^[A-Za-z0-9._:/\-]{1,80}$"); }

    public static string Folder(Dictionary<string, object> s)
    {
        string f = Json.Get(Config(s), "folder") as string;
        return !string.IsNullOrEmpty(f) && Directory.Exists(f) ? f : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }
    public static void SetFolder(Dictionary<string, object> s, string folder) { var c = Config(s); c["folder"] = folder; s[Key] = c; }

    // ---------------------------------------------------------------- what is on this PC
    public sealed class Found
    {
        public readonly Dictionary<string, string> Apps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);    // Start menu name -> app ID
        public readonly Dictionary<string, string> Tools = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // command -> program
        public bool Has(Provider p) { return Where(p) != null; }
        public string Where(Provider p)
        {
            string w;
            if (p.Kind == "app") return p.App != null && Apps.TryGetValue(p.App, out w) ? w : null;
            if (p.Kind == "cli") return p.Cli != null && Tools.TryGetValue(p.Cli, out w) ? w : null;
            return "web";
        }
    }

    // which of these the Start menu has (also those from the Store), as the shell lists them: name -> path or app ID; on a
    // thread of its own for COM
    public static Dictionary<string, string> StartMenu(IEnumerable<string> names)
    {
        var wanted = names.ToList();
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var t = new Thread(delegate()
        {
            try
            {
                var shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                var folder = Call(shell, "NameSpace", "shell:AppsFolder");
                var items = Call(folder, "Items");
                int n = (int)Get(items, "Count");
                for (int i = 0; i < n; i++)
                {
                    var item = Call(items, "Item", i);
                    string name = Get(item, "Name") as string, id = Get(item, "Path") as string;
                    if (name != null && id != null && wanted.Contains(name, StringComparer.OrdinalIgnoreCase) && !found.ContainsKey(name)) found[name] = id;
                }
            }
            catch { }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join(5000);
        return found;
    }

    // an app from the Store has an app ID, a classic program its path
    public static void OpenApp(string where)
    {
        if (where.Contains(":\\") && File.Exists(where)) Process.Start(new ProcessStartInfo(where) { UseShellExecute = true }).Dispose();
        else Process.Start(new ProcessStartInfo("explorer.exe", "\"shell:AppsFolder\\" + where + "\"") { UseShellExecute = false }).Dispose();
    }

    public static Found Look()
    {
        var f = new Found();
        foreach (var a in StartMenu(All.Where(p => p.App != null).Select(p => p.App))) f.Apps[a.Key] = a.Value;
        foreach (var p in All.Where(x => x.Cli != null)) { string w = Tool(p.Cli); if (w != null) f.Tools[p.Cli] = w; }
        return f;
    }

    static object Call(object o, string method, params object[] args) { return o.GetType().InvokeMember(method, System.Reflection.BindingFlags.InvokeMethod, null, o, args); }
    static object Get(object o, string property) { return o.GetType().InvokeMember(property, System.Reflection.BindingFlags.GetProperty, null, o, null); }

    // A placeholder of the Store has no content. A link has none either, but what it leads to has (winget makes links where Windows
    // is in developer mode).
    static bool Empty(string f)
    {
        if (new FileInfo(f).Length > 0) return false;
        try { using (var s = File.Open(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return s.Length == 0; } catch { return true; }
    }

    // A command line tool: its program, preferably one that takes the question as it is (.exe, then npm's .ps1, then .cmd).
    // PATH as it is now in the registry: the helper was started before the tool may have been installed.
    public static string Tool(string name)
    {
        var dirs = new List<string>();
        foreach (var scope in new[] { Registry.CurrentUser.OpenSubKey("Environment"), Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment") })
            using (scope) if (scope != null) dirs.AddRange((Convert.ToString(scope.GetValue("Path", "", RegistryValueOptions.None)) ?? "").Split(';'));
        dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'));
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        dirs.AddRange(new[] { Path.Combine(home, ".local", "bin"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm"), Path.Combine(local, "Programs", "Ollama"), Path.Combine(home, ".bun", "bin"),
            Path.Combine(local, "DockerSandboxes", "bin"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "DockerSandboxes", "bin") });
        foreach (string ext in new[] { ".exe", ".ps1", ".cmd" })
            foreach (string d in dirs.Select(x => Environment.ExpandEnvironmentVariables(x.Trim().Trim('"'))).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
                try { string f = Path.Combine(d, name + ext); if (File.Exists(f) && !Empty(f)) return f; } catch { }
        return null;
    }
}
