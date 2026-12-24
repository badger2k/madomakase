// SandboxPage: Settings > Docker Sandbox: what it needs, step by step, the profiles (Sandbox.cs), and the sandboxes
// madomakase has made. Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

sealed class SandboxPage : Page
{
    public SandboxPage() : base("sandbox", "Docker Sandbox", "Coding agents in a small virtual machine, with only what you allow.") { }

    // what is there: looked at when the page is opened, on a thread of its own
    sealed class Seen { public string Tool; public bool Feature, Works; public string Error = ""; public List<string> Made = new List<string>(); }
    Seen seen;
    bool looking, asked;
    string chosen;                                               // the profile shown

    protected override void Build() { Render(); }
    public override void Shown() { Look(); }

    void Look()
    {
        if (looking) return;
        looking = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            var x = new Seen { Tool = Ai.Tool("sbx") };
            try
            {
                using (var q = new System.Management.ManagementObjectSearcher("SELECT InstallState FROM Win32_OptionalFeature WHERE Name='HypervisorPlatform'"))
                    foreach (System.Management.ManagementObject o in q.Get()) using (o) x.Feature = Convert.ToInt32(o["InstallState"]) == 1;
            }
            catch { }
            if (x.Tool != null)
            {
                string text;
                x.Works = Sbx(x.Tool, "--no-input ls -q", 15000, out text);
                if (x.Works) x.Made = text.Split('\n').Select(l => l.Trim()).Where(l => Regex.IsMatch(l, @"\A(" + Sandbox.Mark + "|" + Sandbox.OldMark + @")[a-z0-9-]{1,60}\z")).ToList(); else x.Error = text.Trim().Split('\n')[0].Trim();
            }
            try { BeginInvoke((Action)delegate { looking = false; seen = x; Again(); }); } catch { looking = false; }
        });
    }

    static bool Sbx(string tool, string arguments, int wait, out string text)
    {
        text = "";
        try
        {
            using (var p = Process.Start(new ProcessStartInfo(tool, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }))
            {
                var error = p.StandardError.ReadToEndAsync();
                var output = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(wait)) { try { p.Kill(); } catch { } text = "No answer"; return false; }
                text = p.ExitCode == 0 ? output.Result : error.Result;
                return p.ExitCode == 0;
            }
        }
        catch (Exception e) { text = e.Message; return false; }
    }

    void Again() { int at = Body.Offset; Render(); Body.Offset = at; }
    void Safe(Action a) { try { a(); } catch (Exception e) { Fail("That did not work: " + e.Message); } }

    static Btn Button(string text, Action what) { var b = new Btn(text, false) { Width = Theme.Px(110) }; b.Pressed += what; return b; }
    static Note Done(string text) { return new Note(Lang.X(text), 1) { Width = Theme.Px(110), Tag = "fixed" }; }

    void Render()
    {
        Body.SuspendLayout();
        Body.Clear();
        Steps();
        Body.Space(8);
        Profiles();
        if (seen != null && seen.Made.Count > 0) { Body.Space(8); Made(); }
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
    }

    // ---------------------------------------------------------------- set up
    void Steps()
    {
        Body.Add(new Heading("Set up", "Once, from top to bottom. A free Docker account is needed"), 0);
        if (seen == null) { Body.Add(new Note("Looking...", 1), 0); return; }
        Body.Add(Extras.Line(Extras.All.First(x => x.Id == "sbx"), "1. The program, from Docker", Look), 0);
        Body.Add(new Row("Windows Hypervisor Platform", "2. A part of Windows that runs the virtual machines. Needs admin rights and a restart", seen.Feature ? (Control)Done("On") : Button("Switch on", delegate
        {
            Safe(() =>
            {
                if (Elevated.Run(Path.Combine(Sys.HelperDir, "Set-SandboxFeature.ps1"), "")) Say("Restart Windows, then it works"); else Fail("Admin rights were declined");
            });
        })), 0);
        bool there = seen.Tool != null;
        Body.Add(new Row("Sign in", seen.Works || !there || seen.Error == "" ? "3. With your Docker account, in the browser" : "3. It says: " + seen.Error, seen.Works ? (Control)Done("Works") : new Btn("Sign in", false) { Width = Theme.Px(110), Enabled = there }), 0);
        if (!seen.Works && there) ((Btn)Body.Rows.Last().Controls.OfType<Btn>().First()).Pressed += delegate { Safe(() => Terminals.Open("Docker Sandbox", Home, Elevated.PowerShell, "-NoLogo", "-NoExit", "-Command", "& '" + seen.Tool.Replace("'", "''") + "' login")); };
        Body.Add(new Row("The usual internet", "4. Docker asks for it at the first start: Balanced allows what coding needs. This shows what is allowed now", new Btn("Show", false) { Width = Theme.Px(110), Enabled = there }), 0);
        Body.Rows.Last().Controls.OfType<Btn>().First().Pressed += delegate { Safe(() => Terminals.Open("Docker Sandbox", Home, Elevated.PowerShell, "-NoLogo", "-NoExit", "-Command", "& '" + seen.Tool.Replace("'", "''") + "' policy ls")); };
        Body.Add(new Row("Check again", null, Button("Check again", Look), Button("Manual", delegate { Sys.Open("https://docs.docker.com/ai/sandboxes/"); })), 0);
    }
    static string Home { get { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } }

    // ---------------------------------------------------------------- profiles
    void Profiles()
    {
        Body.Add(new Heading("Profiles", "What an agent may use. In the AI popup: choose Docker Sandbox, then the profile"), 0);
        var s = HelperSettings.Load();
        var all = Sandbox.All(s);
        var p = all.FirstOrDefault(x => x.Id == chosen) ?? Sandbox.Of(s, Ai.SandboxAgent(s)) ?? all.FirstOrDefault();
        chosen = p == null ? null : p.Id;
        var pick = new Picker(Theme.Px(200)) { Options = all.Select(x => new Option { Id = x.Id, Name = x.Name, Hint = x.About }).ToList(), Value = chosen ?? "", Enabled = p != null };
        pick.Changed += id => { chosen = id; asked = false; Again(); };
        var add = new Btn("New", false) { Width = Theme.Px(80) };
        add.Pressed += delegate
        {
            Safe(() =>
            {
                var n = new Sandbox.Profile { Id = Guid.NewGuid().ToString("N").Substring(0, 8), Name = "Profile " + (all.Count + 1) };
                all.Add(n); Sandbox.Save(all); chosen = n.Id; Again(); Say("A new profile: change it below");
            });
        };
        var remove = new Btn(asked ? "Really?" : "Delete", false) { Width = Theme.Px(90), Enabled = p != null };
        remove.Pressed += delegate
        {
            if (!asked) { asked = true; remove.Text = "Really?"; remove.Invalidate(); return; }
            Safe(() =>
            {
                asked = false;
                all.Remove(p); Sandbox.Save(all);
                var now = HelperSettings.Load();
                if (Ai.SandboxAgent(now) == Sandbox.Prefix + p.Id) { Ai.SetModel(now, "sbx", all.Count > 0 ? Sandbox.Prefix + all[0].Id : "", true); HelperSettings.Save(now); }
                chosen = null; Again(); Say("Deleted");
            });
        };
        Body.Add(new Row("Profile", p == null ? "None yet" : p.About, pick, add, remove), 0);
        if (p == null) return;

        // Each change is saved at once. A sandbox that is there already keeps the rights it was made with: the next start makes a new one.
        Action<string> keep = said => Safe(() => { Sandbox.Save(all); Say(said); });
        bool used = Ai.SandboxAgent(s) == Sandbox.Prefix + p.Id;
        Body.Add(new Row("In the AI popup", used ? "This one is chosen there" : "Another one is chosen there", used ? (Control)Done("Chosen") : Button("Choose", delegate
        {
            Safe(() => { var now = HelperSettings.Load(); Ai.SetModel(now, "sbx", Sandbox.Prefix + p.Id, true); HelperSettings.Save(now); Again(); Say("Chosen: " + p.Name); });
        })), 0);

        Text("Name", null, p.Name, 200, t => { p.Name = Sandbox.CleanName(t); keep("Saved"); Again(); });
        var agent = new Picker(Theme.Px(200)) { Options = Sandbox.Agents.Select(a => new Option { Id = a, Name = a, Hint = a == "shell" ? "No agent, just a shell" : "" }).ToList(), Value = p.Agent };
        agent.Changed += id => { p.Agent = id; keep("Saved"); Again(); };
        Body.Add(new Row("Agent", "Who works in the sandbox. You sign in there at the first start", agent), 0);

        var folder = new Picker(Theme.Px(240)) { Value = p.Folder, Options = new List<Option>
        {
            new Option { Id = "write", Name = Lang.X("Can change it"), Hint = Lang.X("Changes are on this PC at once") },
            new Option { Id = "clone", Name = Lang.X("Works on a copy"), Hint = Lang.X("Git only: you fetch its commits when they are good") },
            new Option { Id = "read", Name = Lang.X("Can only read it"), Hint = Lang.X("It writes in a folder of its own, in madomakase-sandboxes") },
            new Option { Id = "none", Name = Lang.X("Gets no folder"), Hint = Lang.X("Nothing of this PC") },
        } };
        folder.Changed += id => { p.Folder = id; keep("Saved"); Again(); };
        Body.Add(new Row("The folder you start in", null, folder), 0);
        Text("More folders", "Paths with ; between them. :ro at the end: only to read", string.Join("; ", p.More), 340, t =>
        {
            var given = t.Split(';').Select(f => f.Trim().Trim('"')).Where(f => f != "").Select(f => f.EndsWith(":ro", StringComparison.OrdinalIgnoreCase) ? f.Substring(0, f.Length - 3).TrimEnd('\\') + ":ro" : f.TrimEnd('\\')).ToList();
            string bad = given.FirstOrDefault(f => !Sandbox.MoreOk(f));
            if (bad != null) { Fail("There is no folder " + bad); return; }
            p.More = given; keep("Saved");
        });

        var net = new Chooser { Options = new[] { "Usual", "Everything", "Nothing" }, Width = Theme.Px(270), Index = Math.Max(0, Array.IndexOf(Sandbox.Nets, p.Net)) };
        net.Changed += i => { p.Net = Sandbox.Nets[i]; keep("Saved"); Again(); };
        Body.Add(new Row("Internet", p.Net == "none" ? "An agent cannot reach its AI service either: only of use with shell" : p.Net == "all" ? "Every address. What it reads in the folder could be sent anywhere" : "What Docker Sandbox allows for all, see step 4", net), 0);
        if (p.Net != "none")
        {
            if (p.Net == "") Text("Also allowed", "e.g. example.com, *.example.org", string.Join(", ", p.Allow), 340, t => Hosts(t, h => p.Allow = h, keep));
            Text("Blocked", "Wins over everything that is allowed", string.Join(", ", p.Deny), 340, t => Hosts(t, h => p.Deny = h, keep));
            var lan = new Toggle { Checked = p.NoLan };
            lan.Changed += on => { p.NoLan = on; keep("Saved"); Again(); };
            Body.Add(new Row("Keep it off the home network", "Router, other PCs, NAS and printers", lan), 0);
        }
        var memory = new Slider { Min = 0, Max = 32, Step = 2, Value = Math.Min(32, p.Memory), Format = v => v == 0 ? Lang.X("standard") : v + " GB" };
        memory.Committed += v => { p.Memory = v; keep("Saved"); };
        Body.Add(new Row("Memory", "At most", memory), 0);
        var cpus = new Slider { Min = 0, Max = Environment.ProcessorCount, Value = Math.Min(Environment.ProcessorCount, p.Cpus), Format = v => v == 0 ? Lang.X("standard") : v.ToString() };
        cpus.Committed += v => { p.Cpus = v; keep("Saved"); };
        Body.Add(new Row("Processor cores", "At most", cpus), 0);
        var once = new Toggle { Checked = p.Once };
        once.Changed += on => { p.Once = on; keep("Saved"); };
        Body.Add(new Row("Remove the sandbox afterwards", "With all that is in it, when the agent ends. Else it is there again next time", once), 0);
    }

    void Text(string label, string hint, string value, int width, Action<string> changed)
    {
        var box = new Input(Theme.Px(width), false) { Text = value };
        box.Box.MaxLength = 1000;
        box.Box.Leave += delegate { if (box.Text.Trim() != value) { value = box.Text.Trim(); changed(value); } };
        Body.Add(new Row(label, hint, box), 0);
    }

    void Hosts(string text, Action<List<string>> set, Action<string> keep)
    {
        string wrong;
        var hosts = Sandbox.Hosts(text, out wrong);
        if (wrong != null) { Fail("Not an address: " + wrong); return; }
        set(hosts); keep("Saved");
    }

    // ---------------------------------------------------------------- the sandboxes there are
    void Made()
    {
        Body.Add(new Heading("Sandboxes made with a profile", "One for each profile and folder. Removing deletes what is only in it, also commits you have not fetched"), 0);
        foreach (string each in seen.Made)
        {
            string name = each;
            bool sure = false;
            var b = new Btn("Remove", false) { Width = Theme.Px(110) };
            b.Pressed += delegate
            {
                if (!sure) { sure = true; b.Text = "Really?"; b.Invalidate(); return; }
                b.Enabled = false; b.Text = "...";
                string tool = seen.Tool;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string text;
                    bool ok = Sbx(tool, "rm --force " + name, 60000, out text);
                    try { BeginInvoke((Action)delegate { if (ok) Say("Removed: " + name); else Fail(text.Trim()); Look(); }); } catch { }
                });
            };
            Body.Add(new Row(name, null, b), 0);
        }
    }
}
