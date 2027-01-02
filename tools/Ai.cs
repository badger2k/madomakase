// Ai: the AI services madomakase knows, and where the apps and command line tools of this PC are. Two things, kept apart:
//   - the AI widget of the bar (MadoAI.qml, Win+A) asks a command line tool, and the answer appears in it: only those with "Answers"
//   - the others (Win+Shift+A) are only opened: a web page, an app, or a command line tool in a terminal. Those that are switched on
//     ("picks") stand in a list, the default one first; with one only it opens at once
// Nothing is sent by madomakase itself.
//
// settings.json "ai": { "default": "<id>": the first of what Win+Shift+A offers, "picks": ["<id>", ...]: all of them, "answer": "<id>": who answers in the widget, "models": { "<id>": "<model>" }, "efforts": { "<id>": "high" },
//   "terminal_models", "terminal_efforts": the same for a terminal, "instructions": "<text>", "moves": false, "history": false, "folder": "<path>", "ask_folder": false, "disabled": true }
// A new installation starts with nobody chosen: "picks" is there and empty, and "answer" is "none" (Steps.ps1, Set-NoAi). Without these
// two, on a PC from before, what is installed counts as chosen.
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
        public string Home;                      // web: its address
        public string App;                       // app: its name in the Start menu
        public string Cli;                       // cli: the command
        public string ModelFlag, PromptFlag;     // cli: "--model", "-i" ... before the model and the question
        public bool Answers;                     // cli: can answer in the widget itself (AiLaunch.Answer)
        public bool Sees;                        // ... also about a picture
        public string Hint;
        public bool Local;                       // its models run on this PC, or on one at home
    }

    public static readonly Provider[] All =
    {
        new Provider { Id = "claude", Name = "Claude", Kind = "web", Home = "https://claude.ai/new", Hint = "claude.ai" },
        new Provider { Id = "chatgpt", Name = "ChatGPT", Kind = "web", Home = "https://chatgpt.com/", Hint = "chatgpt.com" },
        new Provider { Id = "gemini", Name = "Gemini", Kind = "web", Home = "https://gemini.google.com/app", Hint = "gemini.google.com" },
        new Provider { Id = "copilot", Name = "Copilot", Kind = "web", Home = "https://copilot.microsoft.com/", Hint = "copilot.microsoft.com" },
        new Provider { Id = "perplexity", Name = "Perplexity", Kind = "web", Home = "https://www.perplexity.ai/", Hint = "perplexity.ai" },
        new Provider { Id = "brave", Name = "Ask Brave", Kind = "web", Home = "https://search.brave.com/ask", Hint = "search.brave.com" },
        new Provider { Id = "google-ai", Name = "Google AI Mode", Kind = "web", Home = "https://www.google.com/search?udm=50", Hint = "google.com" },
        new Provider { Id = "le-chat", Name = "Le Chat", Kind = "web", Home = "https://chat.mistral.ai/chat", Hint = "Mistral, chat.mistral.ai" },
        new Provider { Id = "grok", Name = "Grok", Kind = "web", Home = "https://grok.com/", Hint = "grok.com" },
        new Provider { Id = "deepseek", Name = "DeepSeek", Kind = "web", Home = "https://chat.deepseek.com/", Hint = "chat.deepseek.com" },
        new Provider { Id = "claude-app", Name = "Claude app", Kind = "app", App = "Claude", Hint = "Claude for Windows" },
        new Provider { Id = "chatgpt-app", Name = "ChatGPT app", Kind = "app", App = "ChatGPT", Hint = "ChatGPT for Windows" },
        new Provider { Id = "opencode-app", Name = "OpenCode app", Kind = "app", App = "OpenCode", Hint = "OpenCode for Windows" },
        new Provider { Id = "claude-code", Name = "Claude Code", Kind = "cli", Cli = "claude", ModelFlag = "--model", Answers = true, Sees = true, Hint = "Anthropic" },
        new Provider { Id = "codex", Name = "Codex", Kind = "cli", Cli = "codex", ModelFlag = "-m", Answers = true, Sees = true, Hint = "OpenAI" },
        new Provider { Id = "gemini-cli", Name = "Gemini CLI", Kind = "cli", Cli = "gemini", ModelFlag = "-m", PromptFlag = "-i", Answers = true, Sees = true, Hint = "Google" },
        // The follower of Gemini CLI: Google ended that one for private accounts in June 2026, so it needs a paid key now
        new Provider { Id = "antigravity", Name = "Antigravity CLI", Kind = "cli", Cli = "agy", ModelFlag = "--model", PromptFlag = "-i", Answers = true, Sees = true, Hint = "Google" },
        // The one of the OpenCode app counts, too (Look). A model is chosen in it, its start takes none.
        new Provider { Id = "opencode", Name = "OpenCode", Kind = "cli", Cli = "opencode", PromptFlag = "--prompt", Hint = "OpenCode" },
        new Provider { Id = "opencode-wsl", Name = "OpenCode in WSL", Kind = "cli", Cli = "wsl:opencode", Hint = "In your default Linux" },
        new Provider { Id = "herdr", Name = "herdr", Kind = "cli", Cli = "herdr", Hint = "Several agents in one terminal, herdr.dev" },
        // The dashboard of Docker Sandbox, or an agent in the folder ("model": SandboxAgents). These sandboxes are the user's own; the
        // widget's one is in AiSandbox.cs.
        new Provider { Id = "sbx", Name = "Docker Sandbox", Kind = "cli", Cli = "sbx", Hint = "sbx" },
        new Provider { Id = "ollama", Name = "Ollama", Kind = "cli", Cli = "ollama", PromptFlag = "run", Answers = true, Local = true, Hint = "Models on this PC" },
        new Provider { Id = "lm-studio", Name = "LM Studio", Kind = "app", App = "LM Studio", Local = true, Hint = "Models on this PC" },
        new Provider { Id = "jan", Name = "Jan", Kind = "app", App = "Jan", Local = true, Hint = "Models on this PC" },
        new Provider { Id = "local", Name = "Local address", Kind = "web", Local = true, Hint = "Your own server" },
    };
    public static readonly string[] SandboxAgents = { "", "claude", "codex", "copilot", "cursor", "opencode", "docker-agent", "droid", "kiro", "devin", "shell" };
    // "": the dashboard. Up to 0.8.9 there were profiles of ours, too: they are gone
    public static string SandboxAgent(Dictionary<string, object> s) { string m = Model(s, Find("sbx"), true); return SandboxAgents.Contains(m) ? m : ""; }

    // the page of a local AI: Open WebUI, llama.cpp ...
    public const string LocalHome = "http://localhost:3000/";
    public static string Home(Dictionary<string, object> s, Provider p) { return p.Id == "local" ? Address(Json.Get(Config(s), "address") as string) ?? LocalHome : p.Home; }
    public static void SetHome(Dictionary<string, object> s, string address) { var c = Config(s); c["address"] = address; s[Key] = c; }
    // An address of the web and nothing else: Windows would open a program or a file, too. null: it is none
    public static string Address(string text)
    {
        text = (text ?? "").Trim();
        if (text == "" || text.Length > 300) return null;
        if (!text.Contains("://")) text = "http://" + text;
        Uri u;
        return Uri.TryCreate(text, UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https") && u.Host != "" && u.UserInfo == "" ? u.AbsoluteUri : null;
    }

    // "disabled": no AI at all (quick start guide, Settings > AI): no widget, no page Make your own, nothing about it elsewhere
    public static bool Off { get { return Json.Bool(Json.Get(Config(HelperSettings.Load()), "disabled"), false); } }
    public static void SetOff(bool off)
    {
        var s = HelperSettings.Load();
        var c = Config(s);
        if (off) c["disabled"] = true; else c.Remove("disabled");
        s[Key] = c;
        HelperSettings.Save(s);
        TellOff();
        // tasks for the AI wait while it is off: the running helper looks at them again (Remind.cs)
        EventWaitHandle asked;
        if (EventWaitHandle.TryOpenExisting(@"Local\MadomakaseHelper.Remind", out asked)) using (asked) asked.Set();
    }
    // ai.json says who can answer; the Tasks widget looks there, too, whether anything about AI is to be shown (AiLaunch.State)
    public static string StateFile { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "ai.json"); } }
    public static void TellOff()
    {
        try { if (Off) Json.WriteFile(StateFile, new Dictionary<string, object> { { "off", true } }); else File.Delete(StateFile); } catch { }
    }

    // ask for the folder each time a command line tool starts (else the last one)
    public static bool AskFolder(Dictionary<string, object> s) { return Json.Bool(Json.Get(Config(s), "ask_folder"), true); }
    public static void SetAskFolder(Dictionary<string, object> s, bool on) { var c = Config(s); c["ask_folder"] = on; s[Key] = c; }

    // the popup's small movements: on, until somebody switches them off
    public static bool Moves(Dictionary<string, object> s) { return Json.Bool(Json.Get(Config(s), "moves"), true); }
    public static void SetMoves(Dictionary<string, object> s, bool on) { var c = Config(s); c["moves"] = on; s[Key] = c; }

    // an answer that came while the widget was closed: a notice, and a sound
    public static bool Tells(Dictionary<string, object> s) { return Json.Bool(Json.Get(Config(s), "tell"), true); }
    public static void SetTells(Dictionary<string, object> s, bool on) { var c = Config(s); c["tell"] = on; s[Key] = c; }
    public static bool Plops(Dictionary<string, object> s) { return Json.Bool(Json.Get(Config(s), "plop"), true); }
    public static void SetPlops(Dictionary<string, object> s, bool on) { var c = Config(s); c["plop"] = on; s[Key] = c; }

    // which tool answers in the widget (Enter). "": never chosen, the first one that is there; "none": nobody until somebody chooses
    public const string None = "none";
    public static string Answerer(Dictionary<string, object> s) { return Json.Get(Config(s), "answer") as string ?? ""; }
    public static void SetAnswerer(Dictionary<string, object> s, string id) { var c = Config(s); c["answer"] = id; s[Key] = c; }

    public static Provider Find(string id) { return All.FirstOrDefault(p => p.Id == id); }

    static Dictionary<string, object> Config(Dictionary<string, object> s) { return Json.Obj(Json.Get(s, Key)) ?? new Dictionary<string, object>(); }

    // A Madomakase Server of the user's own answers in the widget (AiServer.cs): its name; "": none, or switched off. And who answers there.
    // WithServer: whether the parts for that server are there at all (Unfinished.cs)
    public const string ServerKey = "ai_server", WithServer = "server";
    public static bool HasServer(Dictionary<string, object> s) { return Json.Bool(Json.Get(s, WithServer), false); }
    public static string Server(Dictionary<string, object> s) { var c = Json.Get(s, ServerKey); return HasServer(s) && Json.Bool(Json.Get(c, "on"), false) ? Json.Get(c, "name") as string ?? "" : ""; }
    public static Provider ServerWho(Dictionary<string, object> s) { return Find(Json.Get(Json.Get(s, ServerKey), "who") as string == "codex" ? "codex" : "claude-code"); }

    // The rows of Settings > AI that count only when this PC answers itself. While the server does they are neither there nor found by the
    // search, and mado says why; what was chosen in them stays, and is back when the server is switched off or disconnected
    public static readonly string[] OnlyHere = { "Phones", "Add a phone", "Answer in the sandbox", "Agent", "The sandbox", "The sandbox is still there", "Set up", "Sandbox folder", "What it may do there", "More folders", "Internet in the sandbox",
        "Also allowed", "Allowed addresses", "Blocked", "Keep it off the home network", "Let it run commands", "Memory for the sandbox", "Cores for the sandbox" };
    public static bool Counts(string page, string label) { return page != "ai" || !OnlyHere.Contains(label) || Server(HelperSettings.Load()) == ""; }

    // Who can be asked in the widget. The one on the server; in the sandbox (AiSandbox.cs) only the one it is made for, which needs no
    // program on this PC; else the tools that are installed here. here: as if there were no server
    public static List<Provider> Answering(Dictionary<string, object> s, Found found, bool here = false)
    {
        if (!here && Server(s) != "") return new List<Provider> { ServerWho(s) };
        if (AiSandbox.Used(AiSandbox.Load(s))) return new List<Provider> { AiSandbox.Who(s) };
        return All.Where(p => p.Answers && found.Has(p)).ToList();
    }

    // the one that answers when nobody chose another; null: none
    public static Provider Answers(Dictionary<string, object> s, Found found, bool here = false)
    {
        if (!here && Server(s) != "") return ServerWho(s);
        if (Answerer(s) == None && !AiSandbox.Used(AiSandbox.Load(s))) return null;
        var can = Answering(s, found, here);
        return can.FirstOrDefault(p => p.Id == Answerer(s)) ?? can.FirstOrDefault();
    }

    // what Win+Shift+A opens. "": nothing is chosen. One that is not known any more: the first one
    public static string Default(Dictionary<string, object> s)
    {
        var p = Find(Json.Get(Config(s), "default") as string);
        return p != null ? p.Id : Picked(s) && Json.List(Json.Get(Config(s), "picks")).Count == 0 ? "" : All[0].Id;
    }
    public static void SetDefault(Dictionary<string, object> s, string id) { var c = Config(s); c["default"] = id; s[Key] = c; }
    // What Win+Shift+A offers, the default one first. Until somebody chooses: that one and the apps and tools on this PC
    public static bool Picked(Dictionary<string, object> s) { return Json.Get(Config(s), "picks") != null; }
    public static List<Provider> Picks(Dictionary<string, object> s, Found found)
    {
        string first = Default(s);
        var ids = Json.List(Json.Get(Config(s), "picks")).OfType<string>().ToList();
        return All.Where(p => p.Id == first || (Picked(s) ? ids.Contains(p.Id) : p.Kind != "web" && found != null && found.Has(p))).OrderBy(p => p.Id != first).ToList();
    }
    // without the one that was the default, the next one is it
    public static void SetPicks(Dictionary<string, object> s, List<Provider> picks)
    {
        if (picks.Count > 0 && !picks.Any(p => p.Id == Default(s))) SetDefault(s, picks[0].Id);
        var c = Config(s);
        if (picks.Count == 0) c.Remove("default");
        c["picks"] = picks.Select(p => (object)p.Id).ToList(); s[Key] = c;
    }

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
    public static bool ModelOk(string m) { return m == "" || Regex.IsMatch(m, @"\A[A-Za-z0-9._:/\-]{1,80}\z"); }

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
        else Process.Start(new ProcessStartInfo(Trusted.Explorer, "\"shell:AppsFolder\\" + where + "\"") { UseShellExecute = false }).Dispose();
    }

    // apps: the Start menu, too, which takes longer than the tools
    public static Found Look(bool apps = true)
    {
        var f = new Found();
        if (apps) foreach (var a in StartMenu(All.Where(p => p.App != null).Select(p => p.App))) f.Apps[a.Key] = a.Value;
        foreach (var p in All.Where(x => x.Cli != null && !x.Cli.StartsWith("wsl:"))) { string w = Tool(p.Cli); if (w != null) f.Tools[p.Cli] = w; }
        string own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "ai.opencode.desktop", "opencode-cli.exe");
        if (!f.Tools.ContainsKey("opencode") && File.Exists(own)) f.Tools["opencode"] = own;
        // whether the tool is in the Linux is not looked at: that would start it
        string wsl = Path.Combine(Environment.SystemDirectory, "wsl.exe");
        if (File.Exists(wsl) && Linux) foreach (var p in All.Where(x => x.Cli != null && x.Cli.StartsWith("wsl:"))) f.Tools[p.Cli] = wsl;
        return f;
    }
    // a distribution, not only WSL itself
    public static bool Linux { get { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss")) return k != null && k.SubKeyCount > 0; } }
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
    public static string Tool(string name)
    {
        var dirs = Trusted.PathFolders().ToList();
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        dirs.AddRange(new[] { Path.Combine(home, ".local", "bin"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm"), Path.Combine(local, "Programs", "Ollama"), Path.Combine(home, ".bun", "bin"),
            Path.Combine(local, "agy", "bin"), Path.Combine(local, "DockerSandboxes", "bin"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "DockerSandboxes", "bin") });
        foreach (string ext in new[] { ".exe", ".ps1", ".cmd" })
            foreach (string d in dirs)
                try { string f = Path.Combine(d, name + ext); if (File.Exists(f) && !Empty(f)) return f; } catch { }
        return null;
    }
}
