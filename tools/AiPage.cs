// AiPage: Settings > AI, in three parts: the AIs that Win+Shift+A offers (Ai.cs), the AI widget of the bar that answers in itself
// (AiLaunch.cs), and the sandbox the widget works in (AiSandbox.cs): what is still missing for it, one button after the other, and what
// it may do. Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

partial class AiPage : Page
{
    Ai.Found found;
    Dictionary<string, List<AiModels.Model>> models;

    public AiPage() : base("ai", "AI", "The AIs that Win+Shift+A offers, and the AI widget that answers on the bar (Win+A).") { }

    protected override void Build()
    {
        if (Files && HasFiles) Look("", ""); else Body.Add(new Note("Looking for the apps, tools and models on this PC...", 1), 0);
        Search();
    }

    void Search()
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            var f = Ai.Look();
            // those in the sandbox need no program on this PC
            var m = Ai.All.Where(p => p.Kind == "cli" && (f.Has(p) || AiSandbox.Agent(p) != null)).ToDictionary(p => p.Id, p => AiModels.Of(p, f.Where(p)));
            try { BeginInvoke((Action)delegate { found = f; models = m; if (!Files) Render(); }); } catch { }
        });
    }

    void Change(Action<Dictionary<string, object>> change, string message)
    {
        try { var s = HelperSettings.Load(); change(s); HelperSettings.Save(s); Say(message); } catch (Exception e) { Fail(e.Message); }
    }

    void Again() { Render(); }
    bool withPhone, withServer;                                                                  // as it was drawn (Settings > System)
    public override void Shown() { if (found != null && (withServer != MadoServer.On || withPhone != MadoServer.HasRow("ai", "Phones"))) Render(); }

    // terminal: the model for the tool in a terminal, on its own from the one for answers in the widget
    Picker ModelPicker(Ai.Provider p, Dictionary<string, object> s, bool terminal)
    {
        List<AiModels.Model> list;
        if (models == null || !models.TryGetValue(p.Id, out list)) list = new List<AiModels.Model>();
        var pick = new Picker(Theme.Px(240)) { Other = true, Options = list.Select(m => new Option { Id = m.Id, Name = m.Name, Hint = m.Hint }).ToList(), Value = Ai.Model(s, p, terminal) };
        pick.Changed += id =>
        {
            if (!Ai.ModelOk(id)) { Fail("A model name has letters, digits and . _ : - / only"); Again(); return; }
            Change(x => Ai.SetModel(x, p.Id, id, terminal), p.Name + ": " + (id == "" ? "its own model" : id));
            Again();
        };
        return pick;
    }

    Tiles Thinking(Ai.Provider p, Dictionary<string, object> s, bool terminal)
    {
        var all = AiModels.Efforts(p);
        var c = new Tiles(Theme.Px(470), all.Select(e => e == "" ? "default" : e).ToArray()) { Index = Math.Max(0, Array.IndexOf(all, Ai.Effort(s, p, terminal))) };
        c.Changed += i => Change(x => Ai.SetEffort(x, p.Id, all[i], terminal), p.Name + ": thinking " + c.Options[i]);
        return c;
    }

    void Render()
    {
        withServer = MadoServer.On; withPhone = MadoServer.HasRow("ai", "Phones");
        if (Files && HasFiles) { RenderFiles(); if (listing == null) Look(where, at); return; }
        Files = false;
        Body.SuspendLayout();
        Body.Clear();
        var s = HelperSettings.Load();
        bool off = Ai.Off;
        var all = new Toggle { Checked = off };
        // the menu on the left changes with it: the window opens anew
        all.Changed += v =>
        {
            try { Ai.SetOff(v); BarConfig.Write(); } catch (Exception e) { Fail(e.Message); return; }
            var form = FindForm();
            form.FormClosed += delegate { Program.Next = new ProcessStartInfo(Application.ExecutablePath, "--page ai") { UseShellExecute = false }; };
            form.Close();
        };
        Body.Add(new Row("Disable all AI features", off ? "No AI on this desktop. Win+A opens Windows' quick settings" : "No AI widget, no Make your own, nothing about AI elsewhere", all), 0);
        if (!off)
        {
            Body.Space(8);
            Standard(s);
            Body.Space(8);
            Widget(s);
        }
        Body.Space(16);
        Body.ResumeLayout();
        Body.Restack();
    }

    // ---------------------------------------------------------------- what Win+Shift+A opens
    void Standard(Dictionary<string, object> s)
    {
        // Win+Shift+A may have been a shortcut of somebody's own before: an update leaves it to them (ConfigMerge.cs)
        var keys = new List<string>();
        try { keys = Keybinds.Load().Where(b => b.Command.EndsWith("MadomakaseHelper.exe --ai launch")).Select(b => b.Pretty.Replace(" ", "")).ToList(); } catch { }
        Body.Add(new Heading("Your AIs", keys.Count > 0 ? string.Format(Lang.X("{0} lets you choose one, and so does a right-click on the AI icon of the bar"), string.Join(", ", keys))
            : "A right-click on the AI icon of the bar lets you choose one"), 0);
        if (keys.Count == 0)
        {
            var other = new Btn("Keybindings", false) { Width = Theme.Px(110) };
            other.Pressed += delegate { var m = FindForm() as MainForm; if (m != null) m.Go("keybindings", null); };
            Body.Add(new Row("No shortcut opens it", "Win+Shift+A is a shortcut of your own on this PC. Add another one there: it is called \"Choose an AI\"", other), 0);
        }
        var picks = Ai.Picks(s, found);
        // those that can be installed from here stand at the end; the two others only once they are there, or while they are on
        Func<Ai.Provider, Extras.Extra> get = p => found.Has(p) ? null : Extras.All.FirstOrDefault(x => x.Id == p.Id);
        var list = Ai.All.Where(p => found.Has(p) || picks.Contains(p) && get(p) == null).Concat(Ai.All.Where(p => get(p) != null)).ToList();
        var some = new Tiles(Theme.Px(470), list.Select(p => p.Name).ToArray(), list.Select(p => get(p) != null ? "Not on this PC yet" : p.Local ? "Local" : p.Kind == "web" ? "On the web" : p.Kind == "app" ? "App" : "In a terminal").ToArray());
        some.Marked = new HashSet<int>(picks.Select(p => list.IndexOf(p)));
        some.Flipped += i =>
        {
            // from what is marked, not from the list above: mado switches several before the page is made anew
            var left = list.Where((p, n) => some.Marked.Contains(n)).ToList();
            Change(x => Ai.SetPicks(x, left), list[i].Name + ": " + (left.Contains(list[i]) ? "on" : "off"));
            Again();
        };
        Body.Add(new Row("To choose from", picks.Count == 0 ? "Nothing is chosen yet. Switch on the ones you use" : "All that are on stand in the list. With only one of them on, it opens at once", some), 0);
        if (picks.Count == 0) return;
        foreach (var p in picks.Where(p => get(p) != null)) Body.Add(Extras.Line(get(p), p.Id == "sbx" ? "Sign in to Docker when it starts for the first time" : p.Hint, Search), 0);

        var now = picks[0];
        var pick = new Tiles(Theme.Px(470), Ai.All.Where(picks.Contains).Select(p => p.Name).ToArray()) { Index = Ai.All.Where(picks.Contains).ToList().IndexOf(now) };
        pick.Changed += i => { var to = Ai.All.Where(picks.Contains).ToList()[i]; Change(x => Ai.SetDefault(x, to.Id), "Default AI: " + to.Name); Again(); };
        Body.Add(new Row("Default AI", found.Has(now) || get(now) != null ? "Stands first in the list, so Enter opens it" : now.Name + " is not on this PC any more: choose another one", pick), 0);

        if (picks.Any(p => p.Id == "local"))
        {
            var local = Ai.Find("local");
            var address = new Input(Theme.Px(420), false) { Text = Ai.Home(s, local) };
            address.Box.MaxLength = 300;
            address.Box.Leave += delegate
            {
                string to = Ai.Address(address.Text == "" ? Ai.LocalHome : address.Text);
                if (to == null) { Fail("That is no address of a page: " + address.Text); return; }
                address.Text = to;
                if (to != Ai.Home(HelperSettings.Load(), local)) Change(x => Ai.SetHome(x, to), "It opens " + to);
            };
            Body.Add(new Row("Address", "The page of your local AI, e.g. Open WebUI or llama.cpp. It opens in your browser", address), 0);
        }
        var tools = picks.Where(p => p.Kind == "cli" && found.Has(p)).ToList();
        if (tools.Count == 0) return;

        if (tools.Any(p => p.Id == "sbx"))
        {
            var agents = Ai.SandboxAgents;
            var who = new Tiles(Theme.Px(470), agents.Select(a => a == "" ? "Dashboard" : a).ToArray()) { Index = Array.IndexOf(agents, Ai.SandboxAgent(s)) };
            who.Changed += i => Change(x => Ai.SetModel(x, "sbx", agents[i], true), "Docker Sandbox opens: " + who.Options[i]);
            Body.Add(new Row("What opens", "Docker Sandbox: its list of sandboxes, or an agent in a sandbox for the folder. They are your own, apart from the one of the widget", who), 0);
        }
        // the default one as it always was; the others say whose it is
        foreach (var p in tools)
        {
            if (p.ModelFlag != null || p.Id == "ollama") Body.Add(new Row(p == now ? "Model in the terminal" : p.Name + ", model", p == now ? null : "In the terminal", ModelPicker(p, s, true)), 0);
            if (AiModels.Efforts(p).Length > 0) Body.Add(new Row(p == now ? "Thinking in the terminal" : p.Name + ", thinking", p == now ? null : "In the terminal", Thinking(p, s, true)), 0);
        }
        var ask = new Toggle { Checked = Ai.AskFolder(s) };
        ask.Changed += v => { Change(x => Ai.SetAskFolder(x, v), v ? "The folder is asked for each time" : "It starts in the folder below"); Again(); };
        Body.Add(new Row("Ask for the folder", "Each time one opens in a terminal. Otherwise it starts in the one below", ask), 0);
        var folder = new Input(Theme.Px(320), false) { Text = Ai.Folder(s) };
        var choose = new Btn("Choose", false) { Width = Theme.Px(90) };
        Action keep = delegate
        {
            string f = folder.Text.Trim();
            if (Directory.Exists(f)) Change(x => Ai.SetFolder(x, f), "It starts in " + f); else Fail("There is no folder " + f);
        };
        folder.Box.Leave += delegate { if (folder.Text.Trim() != Ai.Folder(HelperSettings.Load())) keep(); };
        choose.Pressed += delegate { string f = Folder(folder.Text, "Where does it start?"); if (f != null) { folder.Text = f; keep(); } };
        Body.Add(new Row("Folder", null, folder, choose), 0);
    }

    string Folder(string from, string question)
    {
        using (var d = new FolderBrowserDialog { SelectedPath = from, Description = Lang.X(question) }) return d.ShowDialog(FindForm()) == DialogResult.OK ? d.SelectedPath : null;
    }

    // ---------------------------------------------------------------- the widget
    void Widget(Dictionary<string, object> s)
    {
        var r = AiSandbox.Load(s);
        bool used = AiSandbox.Used(r), gone = Ai.Tool("sbx") == null;
        Body.Add(new Heading("The AI widget", "Win+A: type a question, and the answer appears right there, with your own account"), 0);
        string server = Ai.Server(s);
        if (Ai.HasServer(s)) MyServer(s);
        if (server != "")
        {
            // nothing of the sandbox of this PC, neither here (Ai.OnlyHere) nor in the background: the set-up starts afresh when it is back
            missing = null; wrong = "";
            Answering(Ai.ServerWho(s), s);
            if (Phones.On(s)) PhoneRows(s, used);
            return;
        }
        var on = new Toggle { Checked = r.On };
        on.Changed += v =>
        {
            r.On = v;
            Keep(r, v ? r.Made ? "The widget answers from the sandbox" : "Set it up below. Until then the widget answers without it" : "The widget answers without the sandbox");
        };
        Body.Add(new Row("Answer in the sandbox", used ? "Secure: the agent works in a small virtual machine and sees only the folders below"
            : !r.On ? "Insecure: the agent works on this PC itself. It runs no commands there and changes no files"
            : r.Made && gone ? "Docker Sandbox is no longer on this PC, so the widget answers without it" : "It is being set up. Until it is ready, the widget answers without it", on), 0);

        // with the sandbox the ones that can work in it; without it, also when Docker Sandbox was removed, what is installed
        bool inside = r.On && !(r.Made && gone);
        var can = inside ? AiSandbox.Able.ToList() : Ai.Answering(s, found);
        var who = inside ? Ai.Answerer(s) == Ai.None && !r.Made ? null : AiSandbox.Who(s) : Ai.Answers(s, found);
        if (who == null && can.Count > 0)
        {
            // nobody is chosen in advance: none is marked, and the first click chooses
            var first = new Tiles(Theme.Px(420), can.Select(p => p.Name).ToArray()) { Marked = new HashSet<int>() };
            first.Flipped += i => { Change(x => Ai.SetAnswerer(x, can[i].Id), "Answers in the widget: " + can[i].Name); missing = null; wrong = ""; Again(); };
            Body.Add(new Row("Agent", "Nobody is chosen yet. Who answers in the widget?", first), 0);
        }
        else if (who == null)
        {
            Body.Add(new Note("There is no agent on this PC yet. One of these is enough:", 1), 0);
            foreach (var x in Extras.All.Where(x => x.Group == Extras.Agents && x.Id != "sbx")) Body.Add(Extras.Line(x, null, Search), 0);
        }
        else
        {
            var agent = new Tiles(Theme.Px(420), can.Select(p => p.Name).ToArray()) { Index = can.IndexOf(who) };
            agent.Changed += i => { Change(x => Ai.SetAnswerer(x, can[i].Id), "Answers in the widget: " + can[i].Name); missing = null; wrong = ""; Again(); };
            Body.Add(new Row("Agent", inside ? "These can work in the sandbox" : can.Count > 1 ? "Who answers. In the widget Ctrl+Tab takes another one for a question" : "Who answers. Others are here once they are installed", agent), 0);
            Answering(who, s);
        }

        if (r.On && who == null) Body.Add(new Row("The sandbox", "Choose the agent first, then it is set up"), 0);
        else if (r.On) { Body.Space(8); TheSandbox(AiSandbox.Who(s), r); }
        else if (r.Made && !gone)
        {
            bool sure = false;
            var away = new Btn("Remove", false) { Width = Theme.Px(110) };
            away.Pressed += delegate
            {
                if (!sure) { sure = true; away.Text = "Really?"; away.Invalidate(); return; }
                r.Made = false;
                Keep(r, "The sandbox is removed");
                ThreadPool.QueueUserWorkItem(delegate { try { AiSandbox.RemoveAll(); } catch { } });
            };
            Body.Add(new Row("The sandbox is still there", "For when you switch it on again. Without it some GB are free; your folders stay as they are", away), 0);
        }
        PhoneRows(s, used);
    }

    // A Madomakase Server of the user's own (AiServer.cs): connected with one line that is pasted, which holds its address, a key and its
    // certificate
    string pasted = "";
    bool connecting;
    void MyServer(Dictionary<string, object> s)
    {
        const string title = "My server";
        if (connecting) { Body.Add(new Row(title, "Asking the server...", new Note("...", 1) { Width = Theme.Px(110) }), 0); return; }
        var c = AiServer.Load(s);
        if (c == null)
        {
            var code = new Input(Theme.Px(240), true) { Text = pasted };
            code.Box.MaxLength = 4100;
            code.Box.TextChanged += delegate { pasted = code.Text; };
            var go = new Btn("Connect", false) { Width = Theme.Px(110) };
            go.Pressed += delegate
            {
                var to = AiServer.FromCode(pasted);
                if (to == null) { Fail("That is not the code of a server. On the server: AI > Add a device"); return; }
                Server(() => AiServer.Connect(to), "Connected: your server answers from now on");
            };
            Body.Add(new Row(title, "Another PC of yours with Madomakase Server can answer: then this one needs no Docker and no AI account. Paste the code that it gives for this PC", code, go), 0);
            return;
        }
        bool on = Ai.Server(s) != "", sure = false;
        var use = new Toggle { Checked = on };
        use.Changed += v => { try { AiServer.Switch(v); Say(v ? "Your server answers in the widget" : "This PC answers itself"); } catch (Exception e) { Fail(e.Message); } Again(); };
        var test = new Btn("Test", false) { Width = Theme.Px(80) };
        test.Pressed += delegate { Server(delegate { string wrong = AiServer.Wrong(); if (wrong != null) throw new InvalidOperationException(wrong); }, "Your server is there"); };
        var away = new Btn("Disconnect", false) { Width = Theme.Px(110) };
        away.Pressed += delegate
        {
            if (!sure) { sure = true; away.Text = "Really?"; away.Invalidate(); return; }
            Server(AiServer.Disconnect, "Disconnected. Take this PC out on the server, too");
        };
        Body.Add(new Row(title, string.Format(Lang.X(on ? "{0} answers in the widget and does the tasks for the AI. What the AI may do is chosen there. The settings for this PC itself are back when you switch this off or disconnect" : "Connected with {0}, but this PC answers itself"), c.Name), test, away, use), 0);
        string there = on ? AiServer.Rules(s) : "";
        if (there != "") Body.Add(new Row("Rules of the server", there), 0);
        if (on) Body.Add(new Row("Files of the AI", "What it has made for you there, and what you give it", FileButton("Open", false, OpenFiles)), 0);
    }

    void Server(Action what, string said)
    {
        connecting = true; Again();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string wrong = null;
            try { what(); } catch (Exception e) { wrong = e.Message; }
            try { BeginInvoke((Action)delegate { connecting = false; if (wrong == null) pasted = ""; Again(); if (wrong != null) Fail(wrong); else Say(said); }); } catch { connecting = false; }
        });
    }

    // how the one that answers does it
    void Answering(Ai.Provider who, Dictionary<string, object> s)
    {
            Body.Add(new Row("Model", "Pick one or type its name. In the widget: Ctrl+M", ModelPicker(who, s, false)), 0);
            if (AiModels.Efforts(who).Length > 0) Body.Add(new Row("Thinking", "More takes longer and uses more of your plan", Thinking(who, s, false)), 0);
            var rules = new Input(Theme.Px(420), false) { Text = Ai.Instructions(s) };
            rules.Box.MaxLength = 1000;
            rules.Box.Leave += delegate { string t = rules.Text.Trim(); if (t != Ai.Instructions(HelperSettings.Load())) Change(x => Ai.SetInstructions(x, t), t == "" ? "No instructions" : "Instructions saved"); };
            Body.Add(new Row("Instructions", "For every answer, e.g. Keep it short", rules), 0);
            var moves = new Toggle { Checked = Ai.Moves(s) };
            moves.Changed += now => Change(x => Ai.SetMoves(x, now), now ? "The AI widget moves" : "The AI widget stays still");
            Body.Add(new Row("Animations", "Small movements while an answer comes in", moves), 0);
            var tells = new Toggle { Checked = Ai.Tells(s) };
            tells.Changed += now => Change(x => Ai.SetTells(x, now), now ? "You are told when an answer is ready" : "Only the icon on the bar shows that an answer is ready");
            Body.Add(new Row("Notice when the answer is ready", "When you closed the widget meanwhile. The icon on the bar turns green, too", tells), 0);
            var plops = new Toggle { Checked = Ai.Plops(s) };
            plops.Changed += now => Change(x => Ai.SetPlops(x, now), now ? "A sound when an answer is ready" : "No sound");
            var listen = new Btn("Listen", false) { Width = Theme.Px(90) };
            listen.Pressed += delegate { ThreadPool.QueueUserWorkItem(delegate { var now = HelperSettings.Load(); Plop.Play(Plop.Tone(now), Plop.Volume(now)); }); };
            Body.Add(new Row("Sound when the answer is ready", "Which one and how loud: Settings > Sound", listen, plops), 0);
            Body.Add(Kept(s), 0);
    }

    Row Kept(Dictionary<string, object> s)
    {
        var store = new Toggle { Checked = AiHistory.Keep(s) };
        store.Changed += now => Change(x => AiHistory.SetKeep(x, now), now ? "Conversations are kept" : "New conversations are not kept");
        bool sure = false;
        var wipe = new Btn("Delete all", false) { Width = Theme.Px(110), Enabled = AiHistory.Count > 0 };
        wipe.Pressed += delegate
        {
            if (!sure) { sure = true; wipe.Text = "Really?"; wipe.Invalidate(); return; }
            string current = null;
            try { current = Json.Get(Json.ReadFile(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "ai-answer.json")), "id") as string; } catch { }
            AiHistory.DeleteAll(current);
            wipe.Text = "Delete all"; wipe.Enabled = sure = false; wipe.Invalidate();
            Say("The earlier conversations are deleted");
        };
        return new Row("Keep conversations", "The newest 200, on this PC only. In the widget: Ctrl+H", wipe, store);
    }

    // ---------------------------------------------------------------- the sandbox: how far it is
    // what is missing, looked at on a thread of its own; null: not looked at yet
    sealed class Missing { public AiSandbox.Step Step; public string Said = "", Agent; }
    Missing missing;
    bool looking, making, switching;
    string wrong = "";                                           // why the sandbox was not made the last time

    const string NotThere = "It cannot write there: programs or their settings are in it. Choose a folder of its own, e.g. one in Documents";
    const string NotADrive = "Choose a folder on a drive of this PC, not a whole drive";
    static string UserFolder { get { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } }

    bool Seen { get { var f = FindForm(); return Visible && f != null && f.Visible; } }           // not in the command mado

    void LookFor(string agent)
    {
        if (looking) return;
        looking = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            var m = new Missing { Agent = agent };
            var r = AiSandbox.Load(HelperSettings.Load());
            try
            {
                m.Step = AiSandbox.Next(r, agent, out m.Said);
                if (m.Step == AiSandbox.Step.Done && !r.Made) AiSandbox.SetMade();
            }
            catch (Exception e) { m.Step = AiSandbox.Step.Program; m.Said = e.Message; }
            try
            {
                BeginInvoke((Action)delegate
                {
                    looking = false;
                    if (Ai.Server(HelperSettings.Load()) != "") return;          // connected meanwhile
                    missing = m;
                    // the last step of the set-up needs nobody
                    if (m.Step == AiSandbox.Step.Sandbox && !r.Made && wrong == "" && !making && Seen) Make(r, agent, false); else Again();
                });
            }
            catch { looking = false; }
        });
    }

    void Check() { missing = null; wrong = ""; Again(); }

    // back from the terminal or the browser: look again by itself, while something is missing
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var form = FindForm();
        if (form != null) form.Activated += delegate { if (Visible && !making && !switching && missing != null && missing.Step != AiSandbox.Step.Done && AiSandbox.Load(HelperSettings.Load()).On) LookFor(missing.Agent); };
    }

    void Keep(AiSandbox.Rules r, string said)
    {
        try { AiSandbox.Save(r); missing = null; wrong = ""; Say(said); } catch (Exception e) { Fail(e.Message); }
        Again();
    }

    void Make(AiSandbox.Rules r, string agent, bool anew)
    {
        making = true; wrong = ""; Again();
        string tool = Ai.Tool("sbx");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string said = null, name = null;
            try { if (anew) AiSandbox.RemoveAll(); name = AiSandbox.Ready(tool, r, agent, null, null, out said); if (name != null) AiSandbox.SetMade(); } catch (Exception e) { said = e.Message; }
            try { BeginInvoke((Action)delegate { making = false; missing = null; wrong = name == null ? said ?? "" : ""; Again(); if (Ai.Server(HelperSettings.Load()) != "") return; if (name == null) Fail(said); else Say("The sandbox is ready: the widget answers from there now"); }); } catch { }
        });
    }

    void SwitchOn()
    {
        switching = true; Again();
        ThreadPool.QueueUserWorkItem(delegate
        {
            int code;
            try { code = Elevated.Code(Path.Combine(Sys.HelperDir, "Set-SandboxFeature.ps1"), "", 600000); } catch (Exception e) { Trace.WriteLine(e.Message); code = 1; }
            try
            {
                BeginInvoke((Action)delegate
                {
                    switching = false; Check();
                    if (code == 0) Say("Restart Windows, then it works");
                    else Fail(code == Elevated.Declined ? "Admin rights were declined" : "Windows did not switch it on. By hand: search for \"Turn Windows features on or off\" in the Start menu, then Windows Hypervisor Platform");
                });
            }
            catch { }
        });
    }

    // one row: how far it is, and the button for the next step
    Row Status(AiSandbox.Rules r, string agent)
    {
        const string title = "Set up";
        string name = AiSandbox.Able.First(p => AiSandbox.Agent(p) == agent).Name, tool = Ai.Tool("sbx");
        if (making) return new Row(title, "Making the sandbox. The first time it loads some hundred MB", new Note("...", 1) { Width = Theme.Px(110) });
        if (switching) return new Row(title, "Windows is switching it on. That can take some minutes", new Note("...", 1) { Width = Theme.Px(110) });
        if (missing == null) return new Row(title, "Looking...", new Note("...", 1) { Width = Theme.Px(110) });
        Func<string, Action, Btn> button = (text, what) =>
        {
            var b = new Btn(text, true) { Width = Theme.Px(110) };
            b.Pressed += delegate { try { what(); } catch (Exception e) { Fail("That did not work: " + e.Message); } };
            return b;
        };
        var again = new Btn("Check again", false) { Width = Theme.Px(110) };
        again.Pressed += Check;
        string sbx = tool == null ? "" : "& " + Trusted.Quoted(tool) + " ";
        Action<string> terminal = command => Terminals.Open("Docker Sandbox", UserFolder, Trusted.PowerShell, "-NoLogo", "-NoExit", "-Command", command);
        switch (missing.Step)
        {
            case AiSandbox.Step.Program: return Extras.Line(Extras.All.First(x => x.Id == "sbx"), "Step 1 of 5: the program from Docker", Check);
            case AiSandbox.Step.Windows: return new Row(title, "Step 2 of 5: a part of Windows that runs virtual machines. Needs admin rights and a restart", again, button("Switch on", SwitchOn));
            case AiSandbox.Step.Restart: return new Row(title, missing.Said != "" ? missing.Said
                : "Restart Windows now, then go on here. If this is still here afterwards, the hypervisor of Windows is switched off, e.g. with VirtToggle", again);
            // no guess at what it may be: what sbx says itself, and its own report
            case AiSandbox.Step.Trouble: return new Row(title, Lang.X("Docker Sandbox does not work on this PC yet. It says: ") + missing.Said, again, button("Look closer", () => terminal(sbx + "diagnose")));
            case AiSandbox.Step.Docker: return new Row(title, "Step 3 of 5: sign in with your Docker account, in the browser. It is free", again, button("Sign in", () => terminal(sbx + "login")));
            case AiSandbox.Step.Internet: return new Row(title, "Step 4 of 5: Docker wants a general rule for the internet first. This sets its usual one (Balanced), which counts for your own sandboxes, too", again, button("Set", delegate
            {
                var set = AiSandbox.Run(tool, new[] { "policy", "init", "balanced" }, 30);
                Check();
                if (!set.Good) Fail(set.Said);
            }));
            // Google's own sign-in would lie in the sandbox, where the agent can read it. The key stays outside: Docker puts it in on the way
            case AiSandbox.Step.Account: if (agent == "antigravity") return new Row(title, "Step 5 of 5: a key from Google AI Studio. Your browser opens there; paste the key into the terminal. Docker keeps it, the AI never sees it. Google may charge for its use", again, button("Enter key", () => terminal(AiSandbox.SignInScript(tool, agent))));
                return new Row(title, string.Format(Lang.X("Step 5 of 5: sign in to {0} for the sandbox, in the browser"), name), again, button("Sign in", () => terminal(AiSandbox.SignInScript(tool, agent))));
            case AiSandbox.Step.Sandbox: return new Row(title, wrong != "" ? wrong : "All there. With these settings the sandbox is made with your next question, or now", button("Make it", () => Make(r, agent, false)));
        }
        var anew = new Btn("Make anew", false) { Width = Theme.Px(110) };
        anew.Pressed += delegate { Make(r, agent, true); };
        return new Row(title, string.Format(Lang.X("Ready: {0} answers in the sandbox. Make anew brings its newest version"), name), anew, new Note(Lang.X("Ready"), 1) { Width = Theme.Px(80), Tag = "fixed" });
    }

    // ---------------------------------------------------------------- the sandbox: what it may do
    void TheSandbox(Ai.Provider who, AiSandbox.Rules r)
    {
        Body.Add(new Heading("The sandbox", "Only for the AI widget, made with Docker Sandbox. Sandboxes for other work are yours to make"), 0);
        string agent = AiSandbox.Agent(who);
        if (missing == null || missing.Agent != agent) { missing = null; if (!making) LookFor(agent); }
        Body.Add(Status(r, agent), 0);

        // ---- files
        var open = new Btn("Open", false) { Width = Theme.Px(80) };
        open.Pressed += delegate
        {
            try { if (r.Folder == AiSandbox.Standard) Directory.CreateDirectory(r.Folder); } catch (Exception e) { Fail(e.Message); return; }
            if (Directory.Exists(r.Folder)) Sys.Open(r.Folder); else Fail("There is no folder " + r.Folder);
        };
        var choose = new Btn("Choose", false) { Width = Theme.Px(90) };
        choose.Pressed += delegate
        {
            string f = Folder(r.Folder, "Which folder does it work with?");
            if (f == null) return;
            if (!AiSandbox.FolderFits(f)) { Fail(NotADrive); return; }
            var twice = r.More.FirstOrDefault(m => AiSandbox.Overlaps(new AiSandbox.Rules { Folder = m.Folder }, f) != null);
            if (twice != null) { Fail(Lang.X("It has this folder already, or a part of it:") + " " + twice.Folder); return; }
            r.Folder = f.TrimEnd('\\');
            bool fits = r.Use == "read" || AiSandbox.WriteOk(r.Folder);
            if (!fits) r.Use = "read";
            Keep(r, "Saved");
            if (!fits) Fail(NotThere);
        };
        var back = new Btn("Standard", false) { Width = Theme.Px(90), Enabled = !r.Folder.Equals(AiSandbox.Standard, StringComparison.OrdinalIgnoreCase) };
        back.Pressed += delegate { r.Folder = AiSandbox.Standard; Keep(r, "Saved"); };
        Body.Add(new Row("Sandbox folder", r.Folder, open, choose, back), 0);
        var use = new Tiles(Theme.Px(420), new[] { "Change files", "Save copies", "Only read" }) { Index = Array.IndexOf(AiSandbox.Uses, r.Use) };
        use.Changed += i =>
        {
            string before = r.Use;
            r.Use = AiSandbox.Uses[i];
            if (r.Use != "read" && !AiSandbox.WriteOk(r.Folder)) { r.Use = before; Again(); Fail(NotThere); return; }
            Keep(r, "Saved");
        };
        Body.Add(new Row("What it may do there", r.Use == "copies" ? "Corrected and new files go to the folder Corrected inside it. Yours stay as they are"
            : r.Use == "change" ? "It changes the files themselves. There is no way back, so put copies there" : "It saves nothing", use), 0);

        foreach (var m in r.More)
        {
            var place = m;
            var may = new Tiles(Theme.Px(240), new[] { "Change files", "Only read" }) { Index = m.Write ? 0 : 1 };
            may.Changed += i =>
            {
                if (i == 0 && !AiSandbox.WriteOk(place.Folder)) { Again(); Fail(NotThere); return; }
                place.Write = i == 0;
                Keep(r, "Saved");
            };
            var away = new Btn("Take out", false) { Width = Theme.Px(100) };
            away.Pressed += delegate { r.More.Remove(place); Keep(r, "Taken out. The folder itself stays as it is"); };
            Body.Add(new Row(Path.GetFileName(m.Folder), m.Folder, may, away), 0);
        }
        var add = new Btn("Add", false) { Width = Theme.Px(90) };
        add.Pressed += delegate
        {
            string f = Folder(UserFolder, "Which folder may it see, too?");
            if (f == null) return;
            if (!AiSandbox.FolderFits(f)) { Fail(NotADrive); return; }
            string twice = AiSandbox.Overlaps(r, f);
            if (twice != null) { Fail(Lang.X("It has this folder already, or a part of it:") + " " + twice); return; }
            r.Add(f, false);
            Keep(r, "Added, only to read. The row says whether it may change files there");
        };
        Body.Add(new Row("More folders", r.More.Count == 0 ? "None: it sees nothing else of this PC" : "It sees these and the sandbox folder, nothing else of this PC", add), 0);

        // ---- internet
        var net = new Tiles(Theme.Px(420), new[] { "Only the AI", "Only these", "Usual", "All addresses" }) { Index = Array.IndexOf(AiSandbox.Nets, r.Net) };
        net.Changed += i => { r.Net = AiSandbox.Nets[i]; Keep(r, "Saved"); };
        Body.Add(new Row("Internet in the sandbox", r.Net == "ai" ? "Only the service that answers. It can still search the web there, but opens no page itself"
            : r.Net == "only" ? "The service that answers, and the addresses below. Everything else is blocked"
            : r.Net == "" ? "What Docker Sandbox allows for all: AI services, code and packages (sbx policy)" : "Every address. What it reads could be sent anywhere", net), 0);
        if (r.Net == "" || r.Net == "only") Typed(r.Net == "" ? "Also allowed" : "Allowed addresses", r.Net == "" ? "e.g. example.com, *.example.org" : "e.g. example.com, *.example.org: whole sites, not single pages", string.Join(", ", r.Allow), t => Hosts(t, h => r.Allow = h, r));
        if (r.Net != "ai")
        {
            if (r.Net != "only") Typed("Blocked", "Wins over everything that is allowed", string.Join(", ", r.Deny), t => Hosts(t, h => r.Deny = h, r));
            var lan = new Toggle { Checked = r.NoLan };
            lan.Changed += v => { r.NoLan = v; Keep(r, "Saved"); };
            Body.Add(new Row("Keep it off the home network", "Router, other PCs, NAS and printers", lan), 0);
        }

        // ---- the rest
        var commands = new Toggle { Checked = r.Commands };
        commands.Changed += v => { r.Commands = v; Keep(r, v ? "It may run commands in the sandbox" : "It runs no commands"); };
        Body.Add(new Row("Let it run commands", r.Commands ? "In the sandbox only, without internet and admin rights: for Word, Excel and PDF files, and in general" : "Needed for Word, Excel and PDF files. Without it, it handles text files", commands), 0);
        var memory = new Slider { Min = 1, Max = 16, Step = 1, Value = Math.Max(1, Math.Min(16, r.Memory)), Format = v => v + " GB" };
        memory.Committed += v => { r.Memory = v; Keep(r, "Saved"); };
        Body.Add(new Row("Memory for the sandbox", "At most, and only while it runs: it stops about a minute after an answer", memory), 0);
        var cpus = new Slider { Min = 1, Max = Environment.ProcessorCount, Value = Math.Max(1, Math.Min(Environment.ProcessorCount, r.Cpus)), Format = v => v.ToString() };
        cpus.Committed += v => { r.Cpus = v; Keep(r, "Saved"); };
        Body.Add(new Row("Cores for the sandbox", "At most", cpus), 0);
    }

    void Typed(string label, string hint, string value, Action<string> changed)
    {
        var box = new Input(Theme.Px(320), false) { Text = value };
        box.Box.MaxLength = 1000;
        box.Box.Leave += delegate { if (box.Text.Trim() != value) { value = box.Text.Trim(); changed(value); } };
        Body.Add(new Row(label, hint, box), 0);
    }

    void Hosts(string text, Action<List<string>> set, AiSandbox.Rules r)
    {
        string bad;
        var hosts = AiSandbox.Hosts(text, out bad);
        if (bad != null) { Fail("Not an address: " + bad); return; }
        if (r.Net == "only" && hosts.Any(AiSandbox.Everything)) { Fail("That would be every address"); return; }
        set(hosts); Keep(r, "Saved");
    }
}
