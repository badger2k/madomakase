// OwnPage: Settings > Make your own: say what you want, and a coding agent makes it in your folder; below, what is there, to
// add to the desktop or to take out (Own.cs does the work). Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// one of several things to choose, as wide as the page, all of them in view: the chosen one has the accent. Focus and place come back by its place in the page
sealed class Choice : Ctl, Wide
{
    readonly string hint;
    public bool Chosen;
    public event Action Pressed;
    public Choice(string name, string hint) { Text = name; this.hint = hint; Height = Theme.Px(52); Focusable(); Cursor = Cursors.Hand; }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); if (Pressed != null) Pressed(); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && Pressed != null) Pressed(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        var r = new Rectangle(0, 0, Width - 1, Height - Theme.Px(6));
        using (var b = new SolidBrush(Chosen || Hot ? Theme.Panel : Theme.Bg)) g.FillRectangle(b, r);
        using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, r);
        if (Chosen) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, 0, Theme.Px(4), r.Height + 1);
        int x = Theme.Px(18), w = Width - x - Theme.Px(10);
        using (var f = Theme.Font(14)) Theme.Text(g, Text, f, new Rectangle(x, Theme.Px(5), w, Theme.Px(20)), Chosen ? Theme.Accent : Theme.Fg, TextFormatFlags.Left);
        using (var f = Theme.Font(12)) Theme.Text(g, hint, f, new Rectangle(x, Theme.Px(25), w, Theme.Px(18)), Theme.Sub, TextFormatFlags.Left);
        if (Focused) FocusRing(g, new Rectangle(0, 0, Width, r.Height + 1));
    }
}

sealed class OwnPage : Page
{
    public OwnPage() : base("own", "Make your own", JustBar.On ? "Describe a widget, tool or shortcut, and your coding agent makes it." : "Describe a theme, widget, tool, shortcut or window rule, and your coding agent makes it.") { while (!JustBar.HasKind(Own.Kinds[kind])) kind++; }

    static readonly string[] Names = { "Theme", "Widget", "Tool", "Shortcut", "Window rule" };
    static readonly string[] Examples = { "e.g. dark green like a forest, with a warm orange", "e.g. a timer for 25 minutes; a click starts and stops it", "e.g. empty the Downloads folder of files older than a month, after asking", "e.g. Win+G opens Steam; or: which keys are free?", "e.g. Spotify always opens on workspace 5" };
    internal static readonly string[] What = { "Colours for everything: windows, bar, terminal, launcher, browser", "Something on the bar, with a popup if it needs one", "A script that does something, for a shortcut", "New or other keys. You see what changes and what is taken before it counts", "Where a program's windows open, and whether they tile. For windows opened after that" };

    Ai.Found found;
    int kind;
    string wish = "", seen = "";

    protected override void Build()
    {
        Render();
        ThreadPool.QueueUserWorkItem(delegate
        {
            var f = Ai.Look();
            try { BeginInvoke((Action)delegate { found = f; Render(); }); } catch { }
        });
    }

    // the agent may have made something meanwhile
    public override void Shown() { if (State() != seen) Render(); }

    static string State()
    {
        try { return string.Join("|", Own.All().Select(i => i.Kind + i.Id + i.Title + i.Added + i.Changed + string.Join(",", i.Wrong.Concat(i.Changes).Concat(i.Care)))); } catch (Exception e) { return e.Message; }
    }

    void Render()
    {
        Body.SuspendLayout();
        Body.Clear();
        seen = State();
        var s = HelperSettings.Load();

        Body.Add(new Heading("What do you want to make?", null), 0);
        var choices = new List<Choice>();
        var text = new Input(Theme.Px(460), false) { Text = wish };
        text.Box.MaxLength = 1500;
        Cue.Set(text.Box, Examples[kind]);
        for (int i = 0; i < Names.Length; i++)
        {
            int n = i;
            if (!JustBar.HasKind(Own.Kinds[i])) continue;
            var c = new Choice(Names[i], What[i]) { Chosen = i == kind };
            c.Pressed += delegate { kind = n; foreach (var o in choices) { o.Chosen = o == c; o.Invalidate(); } Cue.Set(text.Box, Examples[n]); text.Box.Focus(); };
            choices.Add(c);
            Body.Add(c, 0);
        }
        text.Box.TextChanged += delegate { wish = text.Text; };
        text.Box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Start(); } };
        Body.Add(new Row("Describe it", "Empty: the agent asks", text), 0);
        var read = new Btn("Read", false) { Width = Theme.Px(90) };
        read.Pressed += delegate { try { Process.Start(new ProcessStartInfo(Trusted.Notepad, "\"" + Path.Combine(Sys.HelperDir, "own-guide.md") + "\"") { UseShellExecute = false }).Dispose(); } catch (Exception e) { Fail(e.Message); } };
        Body.Add(new Row("The rules go along by themselves", "madomakase adds its guide to your request: how such a thing is built, the design, safety rules and a check at the end. So the agent can start at once, and you only say what you want", read), 0);
        var agents = found == null ? new List<Ai.Provider>() : Own.Agents(found);
        if (found == null) Body.Add(new Row("Agent", "Looking for the agents on this PC..."), 0);
        else if (agents.Count == 0) Body.Add(new Row("No coding agent on this PC", "Install Claude Code, Codex or Gemini CLI. By hand it works too: the guide is in the folder below"), 0);
        else
        {
            var who = new Picker(Theme.Px(220)) { Options = agents.Select(p => new Option { Id = p.Id, Name = p.Name, Hint = p.Hint }).ToList(), Value = Own.Agent(s, agents) };
            who.Changed += id => { try { var now = HelperSettings.Load(); now["own_agent"] = id; HelperSettings.Save(now); } catch (Exception e) { Fail(e.Message); } };
            var go = new Btn("Start", true) { Width = Theme.Px(90) };
            go.Pressed += Start;
            Body.Add(new Row("Agent", "Opens in a terminal, with your own account. It asks before it changes something", who, go), 0);
        }

        Body.Space(8);
        Body.Add(new Heading("What you made", "What is made there is checked before it is added. It is code that runs on this PC: add only what you trust"), 0);
        List<Own.Item> all;
        try { all = Own.All(); } catch (Exception e) { all = new List<Own.Item>(); Fail(e.Message); }
        foreach (var i in all)
        {
            Body.Add(Line(i), 0);
            // what one should know before it is added
            foreach (var c in i.Care) { var lines = Whole(Lang.X("Note") + ": " + Own.Said(c)); Body.Add(new Note(string.Join("\n", lines), lines.Count), 4); }
            if (Own.ByUser(i.Kind)) foreach (var c in i.Changes.Concat(i.Hints.Select(h => Lang.X("Note") + ": " + Lang.X(h)))) { var lines = Whole(c); Body.Add(new Note(string.Join("\n", lines), lines.Count), 4); }
        }
        if (all.Count == 0) Body.Add(new Row("Nothing yet", null), 0);
        var open = new Btn("Open", false) { Width = Theme.Px(90) };
        open.Pressed += delegate { try { Own.Prepare(); Sys.Open(Own.Root); } catch (Exception e) { Fail(e.Message); } };
        var again = new Btn("Look again", false) { Width = Theme.Px(120) };
        again.Pressed += delegate { BeginInvoke((Action)Render); };
        Body.Add(new Row("Folder", "madomakase-own in your user folder. Updates and the uninstaller leave it alone", again, open), 0);
        Body.Space(16);
        Body.ResumeLayout();
        Body.Restack();
    }

    // all of it, however long: what is applied has to be seen
    static List<string> Whole(string s)
    {
        const int width = 84;
        var lines = new List<string>();
        while (s.Length > width) { int at = s.LastIndexOf(' ', width - 1, width / 2); at = at < 0 ? width : at + 1; lines.Add(s.Substring(0, at)); s = "    " + s.Substring(at); }
        lines.Add(s);
        return lines;
    }

    Row Line(Own.Item i)
    {
        string name = i.Title + "  (" + Lang.X(Names[Array.IndexOf(Own.Kinds, i.Kind)]) + ")";
        if (i.Wrong.Count > 0 && (i.Kind == "tool" || !i.Added)) return new Row(name, Lang.X("Not ready") + ": " + Own.Said(i.Wrong[0]));
        if (i.Kind == "tool")
        {
            var keys = new Btn("Shortcut", false) { Width = Theme.Px(110) };
            keys.Pressed += delegate { Keybinds.Again(); var m = FindForm() as MainForm; if (m != null) m.Go("keybindings", null); Say("Add a shortcut: the tool is under My tools"); };
            var run = new Btn("Run", false) { Width = Theme.Px(80) };
            run.Pressed += delegate { Do(null, delegate { Process.Start(new ProcessStartInfo(Trusted.Pwsh, "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(i.Place, "run.ps1") + "\"") { UseShellExecute = false, CreateNoWindow = true }).Dispose(); }); };
            return new Row(name, i.Hint, run, keys);
        }
        var right = new List<Control>();
        if (i.Added)
        {
            var off = new Btn("Take out", false) { Width = Theme.Px(100) };
            off.Pressed += delegate { Do(i.Title + ": " + Lang.X(Own.ByUser(i.Kind) ? "taken back, as it was before" : "taken out, the files are still there"), delegate { Own.Remove(i.Kind, i.Id); }); };
            right.Add(off);
        }
        if ((!i.Added || i.Changed) && i.Wrong.Count == 0)
        {
            var on = new Btn(i.Added ? "Update" : Own.ByUser(i.Kind) ? "Apply" : "Add", true) { Width = Theme.Px(100) };
            on.Pressed += delegate { Do(i.Title + ": " + Lang.X(i.Kind == "theme" ? "added, choose it under Themes" : Own.ByUser(i.Kind) ? "applied" : "on the bar"), delegate { Own.Add(i.Kind, i.Id); }); };
            right.Add(on);
        }
        return new Row(name, i.Wrong.Count > 0 ? Lang.X("Not ready") + ": " + Own.Said(i.Wrong[0]) : i.Hint ?? (i.Added ? "Added" : "Ready"), right.ToArray());
    }

    void Do(string done, Action what)
    {
        try { what(); if (done != null) { Say(done); BeginInvoke((Action)Render); } } catch (Exception e) { Fail(e.Message); }
    }

    void Start()
    {
        if (found == null) return;
        var agents = Own.Agents(found);
        if (agents.Count == 0) { Fail("No coding agent on this PC"); return; }
        try
        {
            // in a file: a command line can be read by other programs
            File.WriteAllText(Own.RequestFile, Own.Request(Own.Kinds[kind], wish), new UTF8Encoding(false));
            string id = Own.Agent(HelperSettings.Load(), agents);
            Process.Start(new ProcessStartInfo(Path.Combine(Sys.HelperDir, "MadomakaseHelper.exe"), "--own make " + Own.Kinds[kind] + " " + id) { UseShellExecute = false }).Dispose();
            Say(Ai.Find(id).Name + " " + Lang.X("opens in a terminal. When it is done: Look again"));
        }
        catch (Exception e) { Fail(e.Message); }
    }
}
