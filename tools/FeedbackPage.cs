// FeedbackPage: Settings > Feedback: a problem, an idea or a question for the developer. madomakase sends nothing itself and
// has no account anywhere: it opens GitHub's page for a new issue, filled in, and the user sends it there. For a problem
// the errors that were written down (ErrorLog.cs) can go along, and a coding agent can look for the cause first (Problem.cs).
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

sealed class FeedbackPage : Page
{
    public FeedbackPage() : base("feedback", "Feedback", "Report a problem or suggest something, on madomakase's page on GitHub.") { }

    static readonly string[] Kinds = { "Problem", "Idea", "Question" };
    static readonly string[] Ask = { "What happened, what did you expect, and how can one make it happen again?", "What should madomakase do, and what for?", "What would you like to know?" };

    int kind;
    bool report = true, errors = true, looking;
    string title = "", text = "", about, noted, ready;
    Ai.Found found;

    protected override void Build() { ready = Ready(); Render(); }

    // the agent may have written something meanwhile, or an error was
    public override void Shown()
    {
        string now = Ready();
        if (Built && (now != ready || about != null && noted != null)) { ready = now; about = null; Render(); }
    }

    // the newest folder with an issue.md: its name, and when that was written
    static string Ready()
    {
        try { return Problem.All().Take(1).Where(n => Problem.Issue(n) != null).Select(n => n + "|" + File.GetLastWriteTimeUtc(Path.Combine(Problem.Place(n), "issue.md")).Ticks).FirstOrDefault(); } catch { return null; }
    }

    // the state of this PC, for a problem: the report of Settings > Health
    void Look()
    {
        if (about != null || looking) return;
        looking = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            string r, log;
            var agents = found ?? (Ai.Off ? null : Ai.Look());
            try { log = ErrorLog.On ? Health.Errors() : ""; } catch (Exception x) { log = x.GetType().Name; }
            try { r = Health.Report(Health.Look()).Trim(); } catch (Exception e) { r = "madomakase " + Updates.Installed + "\r\n" + e.GetType().Name; }
            try { BeginInvoke((Action)delegate { looking = false; about = r; noted = log; found = agents; Render(); }); } catch { looking = false; }
        });
    }

    void Render()
    {
        if (kind == 0) Look();
        int at = Body.Offset;
        Body.SuspendLayout();
        Body.Clear();
        if (ready != null)
        {
            string made = ready.Split('|')[0];
            var issue = Problem.Issue(made);
            if (issue != null)
            {
                var folder = new Btn("Folder", false) { Width = Theme.Px(100) };
                folder.Pressed += delegate { Sys.Open(Problem.Place(made)); };
                var show = new Btn("Open on GitHub", true) { Width = Theme.Px(175) };
                show.Pressed += delegate { Open(issue[0], issue[1]); };
                Body.Add(new Heading("Your agent's report is ready", null), 0);
                Body.Add(new Row(issue[0], "Read it in your browser before you press Create there", folder, show), 0);
                Body.Space(8);
            }
        }
        var what = new Chooser { Options = Kinds, Width = Theme.Px(300), Index = kind };
        what.Changed += i => { kind = i; Render(); };
        Body.Add(new Row("What is it?", null, what), 0);
        var name = new Input(Theme.Px(460), false) { Text = title };
        name.Box.MaxLength = 150;
        name.Box.TextChanged += delegate { title = name.Text; };
        Body.Add(new Row("In a few words", null, name), 0);
        Body.Add(new Note(Ask[kind], 1), 6);
        Body.Add(Lines(text, false, 150, t => text = t), 4);
        if (kind == 0)
        {
            var with = new Toggle { Checked = report };
            with.Changed += on => { report = on; Render(); };
            Body.Add(new Row("With a report about this PC", "The versions and what Settings > Health says: no names, no files", with), 6);
            if (report) Body.Add(Lines(about ?? Lang.X("Looking..."), true, 120, null), 4);
            bool logs = ErrorLog.On;
            if (!logs) noted = "";
            var log = new Toggle { Checked = errors };
            log.Changed += on => { errors = on; Render(); };
            if (logs) Body.Add(new Row("With the errors of the last 30 days", "Look through them: names, files and addresses are left out", log), 6);
            if (logs && errors) Body.Add(Lines(noted == null ? Lang.X("Looking...") : noted == "" ? Lang.X("None") : noted, true, 120, null), 4);
            if (!Ai.Off) Body.Add(Agent(), 6);
        }
        var go = new Btn("Open on GitHub", true) { Width = Theme.Px(175) };
        go.Pressed += Send;
        var list = new Btn("What others wrote", false) { Width = Theme.Px(195) };
        list.Pressed += delegate { Sys.Open(Guide.Repository + "/issues"); };
        Body.Add(new ButtonBar(go, list), 12);
        Body.Add(new Note("Your browser opens with everything filled in. Nothing is sent before you press Create there. You need a GitHub account, and everyone can read it: leave out what is private.", 2), 6);
        {
            var write = new Toggle { Checked = ErrorLog.On };
            write.Changed += on => { try { ErrorLog.Choose(on); Say(on ? "Logging is on" : "Logging is off, and what was written is deleted"); } catch (Exception e) { Fail(e.Message); } about = null; noted = null; Render(); };
            var gone = new Btn("Delete", false) { Width = Theme.Px(100) };
            gone.Pressed += delegate { try { ErrorLog.Delete(); about = null; noted = null; Render(); Say("madomakase's errors were deleted"); } catch (Exception e) { Fail(e.Message); } };
            Body.Space(8);
            Body.Add(new Heading("Privacy", null), 0);
            Body.Add(new Row("Logging", "Errors of madomakase, on this PC for 30 days. Off: nothing is written, and what is there is deleted", gone, write), 0);
            Body.Add(new Note("The logs respect your privacy and security: they stay on this PC, and names, files and addresses are taken out. They are only shared if you choose to.", 2), 6);
        }
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
        Body.Offset = at;
    }

    Row Agent()
    {
        const string Title = "Your coding agent";
        if (found == null) return new Row(Title, "Looking for the agents on this PC...");
        var agents = Own.Agents(found);
        if (agents.Count == 0) return new Row(Title, "With Claude Code, Codex or Gemini CLI on this PC it can look for the cause");
        var who = new Picker(Theme.Px(200)) { Options = agents.Select(p => new Option { Id = p.Id, Name = p.Name, Hint = p.Hint }).ToList(), Value = Own.Agent(HelperSettings.Load(), agents) };
        who.Changed += id => { try { var now = HelperSettings.Load(); now["own_agent"] = id; HelperSettings.Save(now); } catch (Exception e) { Fail(e.Message); } };
        var go = new Btn("Find the cause", true) { Width = Theme.Px(150) };
        go.Pressed += delegate { Start(who.Value); };
        return new Row(Title, "Looks for the cause in a copy of madomakase and prepares a report with a possible fix. What you see above goes to its AI service", who, go);
    }

    // what is shown on the page, and nothing else
    string Added()
    {
        return (report && !string.IsNullOrEmpty(about) ? "\n\n```\n" + about.Replace("\r\n", "\n") + "\n```" : "") + (errors && !string.IsNullOrEmpty(noted) ? "\n\nErrors:\n```\n" + noted.Replace("\r\n", "\n") + "\n```" : "");
    }

    void Start(string id)
    {
        if (looking) { Say("One moment..."); return; }
        if (title.Trim() == "" && text.Trim() == "" && (!errors || string.IsNullOrEmpty(noted))) { Fail("Say what does not work: there is no error it could look at"); return; }
        try
        {
            string name = Problem.Make("# " + (title.Trim() == "" ? "Look at the errors below" : title.Trim()) + "\n\n" + (text.Trim() == "" ? "The user wrote nothing more." : text.Trim()) + Added());
            Process.Start(new ProcessStartInfo(Path.Combine(Sys.HelperDir, "MadomakaseHelper.exe"), "--problem agent " + name + " " + id) { UseShellExecute = false }).Dispose();
            Say(Ai.Find(id).Name + " " + Lang.X("opens in a terminal. Its report will be here"));
        }
        catch (Exception e) { Fail(e.Message); }
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr window, string app, string ids);

    static Control Lines(string value, bool fixedText, int height, Action<string> changed)
    {
        var box = new Input(Theme.Px(740), false) { Height = Theme.Px(height) };
        box.Box.HandleCreated += delegate { SetWindowTheme(box.Box.Handle, "DarkMode_Explorer", null); };          // a dark scroll bar
        box.Box.Multiline = true; box.Box.AcceptsReturn = !fixedText; box.Box.ReadOnly = fixedText; box.Box.ScrollBars = ScrollBars.Vertical; box.Box.MaxLength = 20000;
        if (fixedText) box.Box.ForeColor = Theme.Sub;
        box.Text = value;
        if (changed != null) box.Box.TextChanged += delegate { changed(box.Text); };
        return box;
    }

    void Send()
    {
        if (title.Trim() == "") { Fail("Say in a few words what it is about"); return; }
        Open((kind == 0 ? "" : Kinds[kind] + ": ") + title.Trim(), text.Trim() + (kind == 0 ? Added() : ""));
    }

    void Open(string name, string body)
    {
        try { Say(Problem.Open(name, body) ? "The text is in the clipboard: paste it in your browser with Ctrl+V" : "Go on in your browser"); } catch (Exception e) { Fail(e.Message); }
    }
}
