// AiSecure: Settings > AI > Secure answers: the switch, what is still missing for it (one button after the other), and what
// the sandbox may do (AiSandbox.cs). Part of AiPage in MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

partial class AiPage
{
    // what is missing, looked at on a thread of its own; null: not looked at yet
    sealed class Missing { public AiSandbox.Step Step; public string Said = "", Agent; }
    Missing missing;
    bool looking, making;
    string wrong = "";                                           // why the sandbox was not made the last time

    const string NotThere = "It cannot write there: programs or their settings are in it. Choose a folder of its own, e.g. one in Documents";
    static string UserFolder { get { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } }

    void LookFor(string agent)
    {
        if (looking) return;
        looking = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            var m = new Missing { Agent = agent };
            try { m.Step = AiSandbox.Next(AiSandbox.Load(HelperSettings.Load()), agent, out m.Said); } catch (Exception e) { m.Step = AiSandbox.Step.Program; m.Said = e.Message; }
            try { BeginInvoke((Action)delegate { looking = false; missing = m; Again(); }); } catch { looking = false; }
        });
    }

    void Check() { missing = null; wrong = ""; Again(); }

    // back from the terminal or the browser: look again by itself, while something is missing
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var form = FindForm();
        if (form != null) form.Activated += delegate { if (Visible && !making && missing != null && missing.Step != AiSandbox.Step.Done && AiSandbox.Load(HelperSettings.Load()).On) LookFor(missing.Agent); };
    }

    void Keep(AiSandbox.Rules r, string said)
    {
        try { AiSandbox.Save(r); missing = null; wrong = ""; Say(said); } catch (Exception e) { Fail(e.Message); }
        Again();
    }

    void Secure(Ai.Provider who, AiSandbox.Rules r)
    {
        Body.Space(8);
        Body.Add(new Heading("Secure answers", "Who answers works in a small virtual machine from Docker, away from your files and programs"), 0);
        var on = new Toggle { Checked = r.On };
        on.Changed += v =>
        {
            r.On = v;
            Keep(r, v ? "Answers in the popup come from a sandbox" : "Answers come from the tools on this PC again");
            if (!v) ThreadPool.QueueUserWorkItem(delegate { try { AiSandbox.RemoveAll(); } catch { } });
        };
        Body.Add(new Row("Answer in a sandbox", r.On ? "Claude Code and Codex. Ollama and tools in a terminal work as before" : "For Claude Code and Codex. Setting it up takes a few clicks and a free Docker account", on), 0);
        if (!r.On) return;

        string agent = AiSandbox.Agent(who) ?? "claude";
        if (missing == null || missing.Agent != agent) { missing = null; LookFor(agent); }
        Body.Add(StatusRow(r, agent), 0);

        var net = new Chooser { Options = new[] { "Only the AI", "Usual", "Everything" }, Width = Theme.Px(300), Index = Array.IndexOf(AiSandbox.Nets, r.Net) };
        net.Changed += i => { r.Net = AiSandbox.Nets[i]; Keep(r, "Saved"); };
        Body.Add(new Row("Internet in the sandbox", r.Net == "ai" ? "Only the service that answers. It can still search the web there, but opens no page itself"
            : r.Net == "" ? "What Docker Sandbox allows for all: AI services, code and packages (sbx policy)" : "Every address. What it reads could be sent anywhere", net), 0);
        if (r.Net == "") Typed("Also allowed", "e.g. example.com, *.example.org", string.Join(", ", r.Allow), t => Hosts(t, h => r.Allow = h, r));
        if (r.Net != "ai")
        {
            Typed("Blocked", "Wins over everything that is allowed", string.Join(", ", r.Deny), t => Hosts(t, h => r.Deny = h, r));
            var lan = new Toggle { Checked = r.NoLan };
            lan.Changed += v => { r.NoLan = v; Keep(r, "Saved"); };
            Body.Add(new Row("Keep it off the home network", "Router, other PCs, NAS and printers", lan), 0);
        }

        var choose = new Btn("Choose", false) { Width = Theme.Px(90) };
        choose.Pressed += delegate
        {
            using (var d = new FolderBrowserDialog { SelectedPath = r.Folder, Description = Lang.X("Which folder may it use?") })
            {
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                if (!Sandbox.FolderFits(d.SelectedPath)) { Fail("Choose a folder on a drive of this PC, not a whole drive"); return; }
                r.Folder = d.SelectedPath;
                bool fits = r.Writes == "" || AiSandbox.WriteOk(r.Writes);
                if (!fits) r.Use = "read";
                Keep(r, "Saved");
                if (!fits) Fail(NotThere);
            }
        };
        var none = new Btn("None", false) { Width = Theme.Px(80), Enabled = r.Folder != "" };
        none.Pressed += delegate { r.Folder = ""; Keep(r, "Saved"); };
        var open = new Btn("Open", false) { Width = Theme.Px(80), Enabled = r.Folder != "" };
        open.Pressed += delegate { if (Directory.Exists(r.Folder)) Sys.Open(r.Folder); else Fail("There is no folder " + r.Folder); };
        Body.Add(new Row("Folder for the sandbox", r.Folder == "" ? "None: it sees nothing of this PC but your question" : r.Folder, open, choose, none), 0);
        if (r.Folder != "")
        {
            var use = new Chooser { Options = new[] { "Only read", "Save copies", "Change files" }, Width = Theme.Px(300), Index = Array.IndexOf(AiSandbox.Uses, r.Use) };
            use.Changed += i =>
            {
                string before = r.Use;
                r.Use = AiSandbox.Uses[i];
                if (r.Writes != "" && !AiSandbox.WriteOk(r.Writes)) { r.Use = before; Again(); Fail(NotThere); return; }
                Keep(r, "Saved");
            };
            Body.Add(new Row("What it may do there", r.Use == "copies" ? "Corrected and new files go to the folder Corrected inside it. Yours stay as they are"
                : r.Use == "change" ? "It changes your files themselves. There is no way back, so keep a copy" : "It saves nothing", use), 0);
        }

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

    // one row: how far it is, and the button for the next step
    Row StatusRow(AiSandbox.Rules r, string agent)
    {
        const string title = "Set up";
        string name = agent == "codex" ? "Codex" : "Claude Code", tool = Ai.Tool("sbx");
        if (making) return new Row(title, "Making the sandbox. The first time it loads some hundred MB", new Note("...", 1) { Width = Theme.Px(110) });
        if (missing == null) return new Row(title, "Looking...", new Note("...", 1) { Width = Theme.Px(110) });
        Func<string, Action, Btn> button = (text, what) =>
        {
            var b = new Btn(text, true) { Width = Theme.Px(110) };
            b.Pressed += delegate { try { what(); } catch (Exception e) { Fail("That did not work: " + e.Message); } };
            return b;
        };
        var again = new Btn("Check again", false) { Width = Theme.Px(110) };
        again.Pressed += Check;
        string sbx = tool == null ? "" : "& '" + tool.Replace("'", "''") + "' ";
        Action<string> terminal = command => Terminals.Open("Docker Sandbox", UserFolder, Elevated.PowerShell, "-NoLogo", "-NoExit", "-Command", command);
        switch (missing.Step)
        {
            case AiSandbox.Step.Program: return Extras.Line(Extras.All.First(x => x.Id == "sbx"), "Step 1 of 5: the program from Docker", Check);
            case AiSandbox.Step.Windows: return new Row(title, "Step 2 of 5: a part of Windows that runs virtual machines. Needs admin rights and a restart", again, button("Switch on", delegate
            {
                if (Elevated.Run(Path.Combine(Sys.HelperDir, "Set-SandboxFeature.ps1"), "")) Say("Restart Windows, then it works"); else Fail("Admin rights were declined");
            }));
            case AiSandbox.Step.Docker: return new Row(title, "Step 3 of 5: sign in with your Docker account, in the browser", again, button("Sign in", () => terminal(sbx + "login")));
            case AiSandbox.Step.Internet: return new Row(title, "Step 4 of 5: Docker's usual rule for the internet, for all sandboxes (Balanced)", again, button("Set", delegate
            {
                var set = AiSandbox.Run(tool, new[] { "policy", "init", "balanced" }, 30);
                Check();
                if (!set.Good) Fail(set.Said);
            }));
            case AiSandbox.Step.Account: return new Row(title, string.Format(Lang.X("Step 5 of 5: sign in to {0} for the sandbox, in the browser"), name), again, button("Sign in", () => terminal(AiSandbox.SignInScript(tool, agent))));
            case AiSandbox.Step.Sandbox: return new Row(title, wrong != "" ? wrong : "All there. The sandbox is made now, or with the next question", button("Make it", () => Make(r, agent, tool)));
        }
        var anew = new Btn("Make anew", false) { Width = Theme.Px(110) };
        anew.Pressed += delegate { Make(r, agent, tool, true); };
        return new Row(title, string.Format(Lang.X("Ready: {0} answers in the sandbox. Make anew brings its newest version"), name), anew, new Note(Lang.X("Ready"), 1) { Width = Theme.Px(80), Tag = "fixed" });
    }

    void Make(AiSandbox.Rules r, string agent, string tool, bool anew = false)
    {
        making = true; wrong = ""; Again();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string said = null, name = null;
            try { if (anew) AiSandbox.RemoveAll(); name = AiSandbox.Ready(tool, r, agent, null, null, out said); } catch (Exception e) { said = e.Message; }
            try { BeginInvoke((Action)delegate { making = false; missing = null; wrong = name == null ? said ?? "" : ""; Again(); if (name == null) Fail(said); else Say("The sandbox is ready"); }); } catch { }
        });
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
        var hosts = Sandbox.Hosts(text, out bad);
        if (bad != null) { Fail("Not an address: " + bad); return; }
        set(hosts); Keep(r, "Saved");
    }
}
