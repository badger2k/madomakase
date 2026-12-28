// Extras: programs that are not part of madomakase, but that some of its features need: AI agents, LocalSend, AnyDesk ... Which
// are here, what each is good for, and a button that installs it. Used by the quick start guide (Welcome.cs), Settings > Software and Tools
// and Settings > Health. Their names stay as they are in every language: none of them may stand in lang-de.txt (Test-Project looks).
//
// Installing goes through winget, with the ID of exactly that program and only when its button is pressed. An installer that
// needs admin rights asks for them itself. Where winget does not have it, the button opens the page with the instructions.
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

static class Extras
{
    public sealed class Extra
    {
        public string Id, Name, Group;
        public string For;                                       // what does not work without it
        public string Winget, Page;                              // one of the two: its ID, or where the instructions are
        public string Widget;                                    // of no use on the bar without it
        public Func<bool> There, Asked;                          // Asked: only of interest then
        public Action Then;                                      // after it was installed from here
    }

    public const string OtherAi = "More AI", Agents = "AI agents", Devices = "Other devices", Tools = "Tools";
    const string Answers = "answers in the AI popup, and Make your own";

    const string Chats = "new messages and chats in the Messages widget";

    static string Folder(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }
    static string Local { get { return Folder(Environment.SpecialFolder.LocalApplicationData); } }
    static bool InPrograms(string file)
    {
        return File.Exists(Path.Combine(Folder(Environment.SpecialFolder.ProgramFiles), file)) || File.Exists(Path.Combine(Folder(Environment.SpecialFolder.ProgramFilesX86), file));
    }
    static bool Command(string name) { return Ai.Tool(name) != null; }
    static bool Alias(string exe) { return File.Exists(Path.Combine(Local, "Microsoft", "WindowsApps", exe)); }        // from the Store or as a Store package

    static bool LocalSend { get { return InPrograms(@"LocalSend\localsend_app.exe") || File.Exists(Path.Combine(Local, @"Programs\LocalSend\localsend_app.exe")) || File.Exists(Path.Combine(Local, @"LocalSend\localsend_app.exe")); } }
    static bool Profile { get { return File.Exists(Path.Combine(Sys.HelperDir, "shell-profile.json")); } }

    public static readonly Extra[] All =
    {
        new Extra { Id = "claude-code", Name = "Claude Code", Group = Agents, For = Answers, Winget = "Anthropic.ClaudeCode", There = () => Command("claude") },
        new Extra { Id = "codex", Name = "Codex", Group = Agents, For = Answers, Winget = "OpenAI.Codex", There = () => Command("codex") },
        new Extra { Id = "gemini-cli", Name = "Gemini CLI", Group = Agents, For = Answers, Page = "https://github.com/google-gemini/gemini-cli#-installation", There = () => Command("gemini") },
        new Extra { Id = "ollama", Name = "Ollama", Group = Agents, For = "answers in the AI popup from this PC, without an account", Winget = "Ollama.Ollama", There = () => Command("ollama") },
        new Extra { Id = "sbx", Name = "Docker Sandbox", Group = Agents, For = "the sandbox the AI widget can answer from", Winget = "Docker.sbx", There = () => Command("sbx") },
        // only as an AI to choose from, offered in Settings > AI and never as missing
        new Extra { Id = "opencode", Name = "OpenCode", Group = OtherAi, For = "your default AI", Winget = "Anomaly.OpenCode", There = () => Command("opencode"), Asked = () => false },
        new Extra { Id = "opencode-app", Name = "OpenCode app", Group = OtherAi, For = "your default AI", Winget = "Anomaly.OpenCode.Desktop", There = () => File.Exists(Path.Combine(Local, @"Programs\ai.opencode.desktop\opencode-desktop.exe")), Asked = () => false },
        new Extra { Id = "herdr", Name = "herdr", Group = OtherAi, For = "your default AI", Winget = "Herdr.Herdr", There = () => Command("herdr"), Asked = () => false },
        new Extra { Id = "lm-studio", Name = "LM Studio", Group = OtherAi, For = "your default AI", Winget = "ElementLabs.LMStudio", There = () => Ai.StartMenu(new[] { "LM Studio" }).Count > 0, Asked = () => false },
        new Extra { Id = "jan", Name = "Jan", Group = OtherAi, For = "your default AI", Winget = "Jan.Jan", There = () => Ai.StartMenu(new[] { "Jan" }).Count > 0, Asked = () => false },

        new Extra { Id = "localsend", Name = "LocalSend", Group = Devices, For = "the LocalSend widget: files and screenshots to devices nearby", Winget = "LocalSend.LocalSend", Widget = "localsend", There = () => LocalSend },
        new Extra { Id = "anydesk", Name = "AnyDesk", Group = Devices, For = "AnyDesk connections in Remote PCs", Winget = "AnyDesk.AnyDesk", There = () => InPrograms(@"AnyDesk\AnyDesk.exe") },
        new Extra { Id = "teamviewer", Name = "TeamViewer", Group = Devices, For = "TeamViewer connections in Remote PCs", Winget = "TeamViewer.TeamViewer", There = () => InPrograms(@"TeamViewer\TeamViewer.exe") },
        new Extra { Id = "rustdesk", Name = "RustDesk", Group = Devices, For = "RustDesk connections in Remote PCs (not in winget: opens its page)", Page = "https://rustdesk.com/", There = () => InPrograms(@"RustDesk\rustdesk.exe") },
        new Extra { Id = "moonlight", Name = "Moonlight", Group = Devices, For = "game streaming in Remote PCs", Winget = "MoonlightGameStreamingProject.Moonlight", There = () => InPrograms(@"Moonlight Game Streaming\Moonlight.exe") },
        new Extra { Id = "ssh", Name = "OpenSSH", Group = Devices, For = "SSH connections in Remote PCs (an optional feature of Windows)", Page = "ms-settings:optionalfeatures",
            There = () => File.Exists(Path.Combine(Environment.SystemDirectory, @"OpenSSH\ssh.exe")) || InPrograms(@"PuTTY\putty.exe") },
        new Extra { Id = "wireguard", Name = "WireGuard", Group = Devices, For = "VPN tunnels in the network popup", Winget = "WireGuard.WireGuard", There = () => InPrograms(@"WireGuard\wireguard.exe") },
        // winget has WhatsApp only from the Store. Signal and Telegram tell Windows about their links when they start for the first time: until then their file counts
        new Extra { Id = "whatsapp", Name = "WhatsApp", Group = Devices, For = Chats, Page = "ms-windows-store://pdp/?ProductId=9NKSQGP7F2NH", There = () => Messengers.Here("whatsapp"), Asked = () => Shown("messages") },
        new Extra { Id = "signal", Name = "Signal", Group = Devices, For = Chats, Winget = "OpenWhisperSystems.Signal", There = () => Messengers.Here("signal") || File.Exists(Path.Combine(Local, @"Programs\signal-desktop\Signal.exe")), Asked = () => Shown("messages") },
        new Extra { Id = "telegram", Name = "Telegram", Group = Devices, For = Chats, Winget = "Telegram.TelegramDesktop", There = () => Messengers.Here("telegram") || File.Exists(Path.Combine(Folder(Environment.SpecialFolder.ApplicationData), @"Telegram Desktop\Telegram.exe")), Asked = () => Shown("messages") },

        new Extra { Id = "terminal", Name = "Windows Terminal", Group = Tools, For = "the Terminal widget, and agents in a terminal", Winget = "Microsoft.WindowsTerminal", Widget = "terminal", There = () => Alias("wt.exe") || Command("wt") },
        new Extra { Id = "alacritty", Name = "Alacritty", Group = Tools, For = "Alacritty as the terminal", Winget = "Alacritty.Alacritty", There = () => Terminals.Alacritty != null, Asked = () => Terminals.Chosen },
        new Extra { Id = "pwsh", Name = "PowerShell 7", Group = Tools, For = "the PowerShell profile, and tools you make yourself", Winget = "Microsoft.PowerShell", There = () => InPrograms(@"PowerShell\7\pwsh.exe") || Alias("pwsh.exe") || Command("pwsh") },
        new Extra { Id = "wsl", Name = "WSL", Group = Tools, For = "Linux in the Terminal widget", Page = "https://learn.microsoft.com/windows/wsl/install", There = () => Ai.Linux },
        new Extra { Id = "nmap", Name = "Nmap", Group = Tools, For = "thorough port scans in Network tools (a simple one works without)", Winget = "Insecure.Nmap", There = () => InPrograms(@"Nmap\nmap.exe") },
        // nothing here needs it: only offered in Settings > Software and Tools, never as missing
        new Extra { Id = "unigetui", Name = "UniGetUI", Group = Tools, For = "installing and updating programs in one window", Winget = "Devolutions.UniGetUI", There = () => UniGetUI != null, Asked = () => false },
        new Extra { Id = "everything", Name = "Everything", Group = Tools, For = "fast and exact file search on all drives in Flow Launcher", Winget = "voidtools.Everything", There = () => FileSearch.Exe != null, Asked = () => FileSearch.Flow,
            Then = () => { if (FileSearch.Flow) FileSearch.Use(true); } },
        new Extra { Id = "zoxide", Name = "zoxide", Group = Tools, For = "\"z name\" in the PowerShell profile", Winget = "ajeetdsouza.zoxide", There = () => Command("zoxide"), Asked = () => Profile },
        new Extra { Id = "oh-my-posh", Name = "oh-my-posh", Group = Tools, For = "the prompt of the PowerShell profile", Winget = "JanDeDobbeleer.OhMyPosh", There = () => Command("oh-my-posh") || Alias("oh-my-posh.exe"), Asked = () => Profile },
    };

    // null: not installed. For one user or for all of the PC
    public static string UniGetUI
    {
        get { return new[] { Path.Combine(Local, "Programs"), Folder(Environment.SpecialFolder.ProgramFiles) }.Select(f => Path.Combine(f, "UniGetUI", "UniGetUI.exe")).FirstOrDefault(File.Exists); }
    }

    public static List<Extra> Missing()
    {
        bool noAi = Ai.Off;
        var gone = All.Where(x => (x.Asked == null || x.Asked()) && !(noAi && x.Group == Agents) && !Here(x)).ToList();
        // one agent is enough
        if (All.Any(x => x.For == Answers && !gone.Contains(x))) gone.RemoveAll(x => x.Group == Agents);
        if (All.Any(x => x.For == Chats && !gone.Contains(x))) gone.RemoveAll(x => x.For == Chats);
        return gone;
    }

    // a widget that is on the bar now and can do nothing without it
    public static bool Needed(Extra x) { return x.Widget != null && Shown(x.Widget); }
    static bool Shown(string widget)
    {
        try
        {
            var l = Json.ReadFile(HelperSettings.LayoutFile);
            return BarOrder.Parts.Any(p => Json.List(Json.Get(l, p)).Contains(widget)) && !Json.List(Json.Get(l, "hidden")).Contains(widget);
        }
        catch { return false; }
    }

    public static string Why(Extra x)
    {
        return string.Format(Lang.X(x.For == Answers || x.For == Chats ? "You need one of these for: {0}" : "You need this for: {0}"), Lang.X(x.For));
    }

    // ---------------------------------------------------------------- installing
    static readonly HashSet<string> busy = new HashSet<string>();
    static readonly Dictionary<string, string> failed = new Dictionary<string, string>();       // what went wrong the last time
    static readonly HashSet<string> fresh = new HashSet<string>();                              // winget said that it is there now
    static readonly object one = new object();                   // winget does one at a time

    // Is it on this PC? One that was put into another folder than usual is not found, but winget knows
    public static bool Here(Extra x) { if (x.There()) return true; lock (busy) return fresh.Contains(x.Id); }

    // What is worth offering, in groups, with a button or "Installed". For a page that calls done to fill itself anew
    public static void Offer(Stack body, Action done, string but = null)
    {
        foreach (string group in new[] { Agents, Devices, Tools }.Where(g => g != Agents || !Ai.Off))
        {
            body.Add(new Heading(group, group == Agents ? "One is enough. You sign in with your own account when it starts for the first time" : null), Theme.Px(2));
            foreach (var x in Offered(group).Where(e => e.Id != but)) body.Add(Line(x, char.ToUpper(Lang.X(x.For)[0]) + Lang.X(x.For).Substring(1), done), 0);
        }
    }
    static IEnumerable<Extra> Offered(string group) { return All.Where(e => e.Group == group && (e.Asked == null || e.Asked())); }

    // which of them are here: another text means that a page is out of date
    public static string State() { return string.Join(" ", All.Where(x => x.Group != OtherAi && Here(x)).Select(x => x.Id)); }

    // Waits for the end; throws where it did not work.
    public static void Install(Extra x)
    {
        if (x.Winget == null) { Sys.Open(x.Page); return; }
        Get(x);
        // some installers go on for a moment after winget is done
        for (int i = 0; i < 20 && !x.There(); i++) Thread.Sleep(500);
        lock (busy) fresh.Add(x.Id);
        if (x.Then != null && x.There()) x.Then();
    }
    // its full path; throws where it is not there
    public static string Winget
    {
        get
        {
            string winget = Path.Combine(Local, "Microsoft", "WindowsApps", "winget.exe");
            if (!File.Exists(winget)) throw new InvalidOperationException(Lang.X("winget is missing: install \"App Installer\" from the Microsoft Store"));
            return winget;
        }
    }
    static void Get(Extra x)
    {
        string winget = Winget;
        lock (one)
        {
            var start = new ProcessStartInfo(winget, "install --id " + x.Winget + " --exact --source winget --silent --accept-source-agreements --accept-package-agreements --disable-interactivity") { UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(start))
            {
                p.WaitForExit();
                // -1978335189: it is there and there is nothing newer. -1978335135: it is there
                if (p.ExitCode != 0 && p.ExitCode != -1978335189 && p.ExitCode != -1978335135 && !x.There()) throw new InvalidOperationException(string.Format(Lang.X("{0} could not be installed (winget: {1})"), x.Name, "0x" + p.ExitCode.ToString("X8")));
            }
        }
    }

    // A row with its button. done: on the UI thread, when that is over; the row says how it went, as the guide has no line for it.
    public static Row Line(Extra x, string text, Action done)
    {
        if (Here(x)) return new Row(x.Name, text, new Note(Lang.X("Installed"), 1) { Width = Theme.Px(110), Tag = "fixed" });
        var b = new Btn(x.Winget != null ? "Install" : "Open", false) { Width = Theme.Px(110) };
        string error, wait = "Installing. Windows may ask for admin rights";
        lock (busy)
        {
            if (failed.TryGetValue(x.Id, out error)) text = error;
            if (busy.Contains(x.Id)) { b.Text = "Installing..."; b.Enabled = false; text = wait; }
        }
        var row = new Row(x.Name, text, b);
        b.Pressed += delegate
        {
            if (x.Winget == null) { Sys.Open(x.Page); return; }
            lock (busy) if (!busy.Add(x.Id)) return;
            b.Text = "Installing..."; b.Enabled = false; b.Invalidate();
            row.Hint = wait; row.Again();
            var form = b.FindForm();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string wrong = null;
                try { Install(x); } catch (Exception e) { wrong = e.Message; }
                lock (busy) { busy.Remove(x.Id); if (wrong != null) failed[x.Id] = wrong; else failed.Remove(x.Id); }
                try { form.BeginInvoke(done); } catch { }       // the window was closed
            });
        };
        return row;
    }
}
