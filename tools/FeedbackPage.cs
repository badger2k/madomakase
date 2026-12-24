// FeedbackPage: Settings > Feedback: a problem, an idea or a question for the developer. madomakase sends nothing itself and
// has no account anywhere: it opens GitHub's page for a new issue, filled in, and the user sends it there.
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

sealed class FeedbackPage : Page
{
    public FeedbackPage() : base("feedback", "Feedback", "Report a problem or suggest something, on madomakase's page on GitHub.") { }

    static readonly string[] Kinds = { "Problem", "Idea", "Question" };
    static readonly string[] Ask = { "What happened, what did you expect, and how can one make it happen again?", "What should madomakase do, and what for?", "What would you like to know?" };
    const int Fits = 2000;                                      // characters of an address that Windows hands on safely

    int kind;
    bool report = true;
    string title = "", text = "", about;

    protected override void Build() { Render(); }

    // the state of this PC, for a problem: the report of Settings > Health
    void Look()
    {
        if (about != null) return;
        about = "";
        ThreadPool.QueueUserWorkItem(delegate
        {
            string r;
            try { r = Health.Report(Health.Look()).Trim(); } catch (Exception e) { r = "madomakase " + Updates.Installed + "\r\n" + e.GetType().Name; }
            try { BeginInvoke((Action)delegate { about = r; Render(); }); } catch { }
        });
    }

    void Render()
    {
        if (kind == 0 && report) Look();
        int at = Body.Offset;
        Body.SuspendLayout();
        Body.Clear();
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
            if (report) Body.Add(Lines(string.IsNullOrEmpty(about) ? Lang.X("Looking...") : about, true, 120, null), 4);
        }
        var go = new Btn("Open on GitHub", true) { Width = Theme.Px(150) };
        go.Pressed += Send;
        var list = new Btn("What others wrote", false) { Width = Theme.Px(170) };
        list.Pressed += delegate { Sys.Open(Guide.Repository + "/issues"); };
        Body.Add(new ButtonBar(go, list), 12);
        Body.Add(new Note("Your browser opens with everything filled in. Nothing is sent before you press Create there. You need a GitHub account, and everyone can read it: leave out what is private.", 2), 6);
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
        Body.Offset = at;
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
        string body = text.Trim() + (kind == 0 && report && !string.IsNullOrEmpty(about) ? "\n\n```\n" + about.Replace("\r\n", "\n") + "\n```" : "");
        string start = Guide.Repository + "/issues/new?title=" + Uri.EscapeDataString((kind == 0 ? "" : Kinds[kind] + ": ") + title.Trim()) + "&body=";
        if ((start + Uri.EscapeDataString(body)).Length <= Fits) { Sys.Open(start + Uri.EscapeDataString(body)); Say("Go on in your browser"); return; }
        try { Clipboard.SetText(body); } catch (Exception e) { Fail(e.Message); return; }
        Sys.Open(start + Uri.EscapeDataString("(" + Lang.X("Paste the text here with Ctrl+V") + ")"));
        Say("The text is in the clipboard: paste it in your browser with Ctrl+V");
    }
}
