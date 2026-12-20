// Welcome: the quick start guide for new users (OmarchySettings.exe --welcome), and its page in the settings.
//
// A new installation sets "welcome" in settings.json; OmarchyHelper then opens the guide once after every sign-in
// (WelcomeStart.cs) until "I am ready" is ticked. Settings > Quick start opens it and switches that on and off.
// The window itself is MainForm with these pages. The shortcuts are read from GlazeWM's config.yaml, so the guide shows
// the keys as they are now; one without a key is left out.
// Part of OmarchySettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

static class Guide
{
    public const string Key = "welcome";
    const string Repository = "https://github.com/badger2k/winomarchy";

    public static bool AtSignIn
    {
        get { return HelperSettings.Flag(HelperSettings.Load(), Key, false); }
        set { var s = HelperSettings.Load(); s[Key] = value; HelperSettings.Save(s); }
    }

    public static void Run(string exe, string arguments)
    {
        try { Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false }).Dispose(); } catch (Exception e) { Page.Status(Path.GetFileName(exe) + ": " + e.Message, true); }
    }
    public static void Helper(string arguments) { Run(Path.Combine(Sys.HelperDir, "OmarchyHelper.exe"), arguments); }
    public static void Settings(string arguments) { Run(Path.Combine(Sys.HelperDir, "OmarchySettings.exe"), arguments); }

    public static List<Page> Pages(int textWidth)
    {
        List<Binding> keys;
        try { keys = Keybinds.Load(); } catch { keys = new List<Binding>(); }
        var s = HelperSettings.Load();
        bool tiles = HelperSettings.Flag(s, "tiling", true), hover = (Json.Get(s, "focus_follows_mouse") as string ?? "windows") != "off";
        bool bottom = false;
        try { bottom = BarConfig.Bottom(Json.ReadFile(HelperSettings.LayoutFile)); } catch { }
        Func<string, string, string, Action<GuidePage>, Page> page = (key, title, subtitle, build) => new GuidePage(key, title, subtitle, keys, textWidth, build);
        return new List<Page>
        {
            page("hello", "Welcome", "Your desktop works a little differently now. This takes about three minutes.", p =>
            {
                p.Head("The idea");
                p.Text("Windows place themselves. Open a program and it gets its place beside the others: no dragging, nothing hidden behind something else.");
                p.Text("Workspaces instead of piles. Every monitor has ten of them. One for the browser, one for work, one for music: one key press away.");
                p.Text("The keyboard comes first. Nearly everything is the Windows key and one more key. The mouse still works everywhere" + (hover ? ", and the window you point at is the one you type in." : "."));
                p.Text("The bar at the " + (bottom ? "bottom" : "top") + " replaces the taskbar. Its icons open with a click: sound, network, calendar, power and more.");
                p.Head("If you only remember three");
                p.Keys("Launcher", "Start anything: type the first letters, then Enter");
                p.Keys("Keybindings", "All shortcuts, to look up and to change");
                p.Keys("Settings", "All settings of this desktop");
            }),
            page("windows", "Windows", "They arrange themselves; you say which one and how.", p =>
            {
                if (!tiles) p.Text("Windows do not arrange themselves on this PC at the moment: tiling is switched off. The shortcut at the end of this page turns it on.");
                p.Add(new LayoutPicture(), 6);
                p.Keys("Next layout", "Next layout for this workspace, as in the pictures", PowerActions.LockKeyFree);
                p.Keys("Focus left", "Go to the window on that side", true, "Arrows");
                p.Keys("Move left", "Move the window to that side", true, "Arrows");
                p.Keys("Single window (Scrolling: with the neighbours' edges)", "One window large, and back");
                p.Keys("Toggle fullscreen", "Fullscreen, over the bar");
                p.Keys("Close window", "Close the window");
                p.Keys("Toggle floating", "Let a window float, and back; drag it with the mouse");
                p.Keys("Wider", "Wider; the key with the minus makes it narrower");
                p.Keys("Tiling on / off everywhere", "Not for you? Windows behave as you know them, all else stays");
            }),
            page("workspaces", "Workspaces", "Ten on every monitor. The bar shows them, the mouse decides which monitor is meant.", p =>
            {
                p.Add(new MonitorPicture(), 6);
                p.Keys("Go to workspace 1", "Go to a workspace of the monitor with the mouse", true, "1 ... 0");
                p.Keys("Move window to workspace 1", "Take the window along to a workspace", true, "1 ... 0");
                p.Keys("Next workspace", "Next workspace that has windows");
                p.Keys("Last used workspace", "Back to the last one");
                p.Keys("Next workspace (also empty)", "Next one, also empty");
                p.Keys("Next monitor", "Next monitor");
                p.Head("Without the keyboard");
                p.Text("Click a number in the bar, or turn the mouse wheel over them. On a touchpad: four fingers to the left or right for workspaces, three fingers for the window beside.");
            }),
            page("apps", "Apps", "The launcher finds programs, files, settings and more.", p =>
            {
                p.Keys("Launcher", "Launcher");
                p.Keys("Terminal", "Terminal");
                p.Keys("Web browser", "Web browser");
                p.Keys("File explorer", "File Explorer");
                p.Keys("Power menu", "Lock, sign off, sleep, restart, shut down");
                p.Head("Flow Launcher");
                p.Text("It also calculates (type 12*7), opens web sites and searches the web. Plugins add more: type \"pm install\" and a space to see them.");
                p.Do("Try it", "Opens the launcher", "Open", delegate { Helper("--launcher"); });
                p.Do("Its settings", "Plugins, web searches, its own shortcuts", "Open", delegate { Helper("--launcher-settings"); });
                p.Link("Plugins", "What there is for it", "https://www.flowlauncher.com/plugins/");
            }),
            page("yours", "Make it yours", "Every change applies at once, and updates keep it.", p =>
            {
                p.Do("Theme", "Colours and wallpaper for everything", "Choose", delegate { Run(Path.Combine(Sys.ThemeDir, "OmarchyThemes.exe"), ""); });
                p.Do("Bar", "Which widgets, where, how high", "Open", delegate { Settings("--page bar"); });
                p.Do("Windows", "Gaps, borders, see-through windows, mouse, taskbar", "Open", delegate { Settings("--page windows"); });
                p.Do("Workspaces", "The layout new workspaces start with", "Open", delegate { Settings("--page workspaces"); });
                p.Do("Shortcuts", "Look up, change, add your own", "Open", delegate { Settings("--page keybindings"); });
                p.Do("Flow Launcher", "Its own settings", "Open", delegate { Helper("--launcher-settings"); });
                p.Do("Sound", "Devices and volume", "Open", delegate { Settings("--page sound"); });
                p.Do("Network", "Wi-Fi networks", "Open", delegate { Settings("--page network"); });
                p.Do("Updates", "Is there a newer version?", "Open", delegate { Settings("--page updates"); });
            }),
            page("help", "Help and links", "If something is in the way, and where to read more.", p =>
            {
                p.Keys("Pause / resume tiling", "Pause everything, also the shortcuts; again to go on");
                p.Keys("Redraw all windows", "A window is in the wrong place: arrange all again");
                p.Keys("Windows taskbar hidden / shown", "Windows' own taskbar");
                p.Text("Games: full screen ones are left alone by themselves.");
                p.Link("Manual", "Everything in detail", Repository + "#readme");
                p.Link("Report a problem", "Or suggest something", Repository + "/issues");
                p.Link("Flow Launcher", "Its documentation", "https://www.flowlauncher.com/docs/");
                p.Link("GlazeWM", "The window manager below all this", "https://github.com/glzr-io/glazewm");
                p.Link("YASB", "The bar", "https://github.com/amnweb/yasb");
                p.Link("Omarchy", "Where the look and the shortcuts come from", "https://omarchy.org");
                p.Text("This guide is in Settings > Quick start whenever you need it. To uninstall: Windows Settings > Apps > Installed apps > winomarchy.");
            }),
        };
    }
}

// one page of the guide
class GuidePage : Page
{
    readonly List<Binding> keys;
    readonly int width;
    readonly Action<GuidePage> build;
    public GuidePage(string key, string title, string subtitle, List<Binding> keys, int width, Action<GuidePage> build) : base(key, title, subtitle) { this.keys = keys; this.width = width; this.build = build; }
    protected override void Build() { build(this); }

    bool afterRows;                                                  // text right below shortcuts or buttons gets some room
    public void Add(Control c, int gap) { afterRows = c is KeyRow; c.Width = width; Body.Add(c, Theme.Px(gap)); }
    public void Head(string text) { afterRows = false; Body.Add(new Heading(text, null), Theme.Px(2)); }

    public void Text(string text)
    {
        if (afterRows) Body.Space(6);
        afterRows = false;
        int height;
        using (var f = Theme.Font(13)) height = TextRenderer.MeasureText(text, f, new Size(width, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
        Body.Add(new Note(text, 1) { Height = height + Theme.Px(4), Colour = Theme.Fg }, Theme.Px(8));
    }

    // a shortcut, by the name of its action in the keybindings' catalog; last: what stands for its last key
    public void Keys(string action, string text, bool shown = true, string last = null)
    {
        var b = shown ? keys.FirstOrDefault(x => Keybinds.Describe(x.Command) == action) : null;
        if (b == null) return;
        var caps = new List<string>();
        if (b.Win) caps.Add("Win"); if (b.Ctrl) caps.Add("Ctrl"); if (b.Alt) caps.Add("Alt"); if (b.Shift) caps.Add("Shift");
        bool usual = b.Key == "1" || b.Key == "left";                  // else the keys were changed, and perhaps not in a row
        caps.Add(last != null && usual ? last : Keybinds.KeyName(b.Key));
        Add(new KeyRow(caps, text), 0);
    }

    public void Do(string label, string hint, string button, Action what)
    {
        var b = new Btn(button, false) { Width = Theme.Px(100) };
        b.Pressed += what;
        Body.Add(new Row(label, hint, b), 0);
        afterRows = true;
    }

    public void Link(string label, string hint, string url) { Do(label, hint, "Open", delegate { Sys.Open(url); }); }
}

// keys as on a keyboard, and what they do
class KeyRow : Ctl
{
    readonly List<string> caps;
    public KeyRow(List<string> caps, string text) { this.caps = caps; Text = text; Height = Theme.Px(34); AccessibleName = string.Join("+", caps) + ": " + text; }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        int x = 0, h = Theme.Px(24), y = (Height - h) / 2;
        using (var f = Theme.Font(12))
            foreach (var c in caps)
            {
                var r = new Rectangle(x, y, Math.Max(h, Theme.Measure(c, f).Width + Theme.Px(14)), h);
                using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, r);
                using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
                Theme.Text(g, c, f, r, Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x = r.Right + Theme.Px(5);
            }
        int left = Math.Max(x + Theme.Px(12), Theme.Px(250));
        using (var f = Theme.Font(13)) Theme.Text(g, Text, f, new Rectangle(left, 0, Width - left, Height), Theme.Fg, TextFormatFlags.VerticalCenter);
    }
}

// small monitors with windows on them
abstract class Pictures : Ctl
{
    protected Pictures() { Height = Theme.Px(118); }

    protected static Rectangle Monitor(Graphics g, int x, string name)
    {
        var r = new Rectangle(x, Theme.Px(4), Theme.Px(150), Theme.Px(84));
        using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, r);
        using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, r.X, r.Y, r.Width, Theme.Px(7));
        using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, r);
        using (var f = Theme.Font(12)) Theme.Text(g, name, f, new Rectangle(r.X, r.Bottom + Theme.Px(6), r.Width, Theme.Px(18)), Theme.Sub, TextFormatFlags.HorizontalCenter);
        return new Rectangle(r.X + Theme.Px(4), r.Y + Theme.Px(11), r.Width - Theme.Px(8), r.Height - Theme.Px(15));
    }

    // places in hundredths of the space: x, y, width, height; the first one has the focus
    protected static void Windows(Graphics g, Rectangle space, params int[] places)
    {
        for (int i = 0; i + 3 < places.Length; i += 4)
        {
            int gap = Theme.Px(2);
            var r = Rectangle.FromLTRB(space.X + space.Width * places[i] / 100 + gap, space.Y + space.Height * places[i + 1] / 100 + gap,
                space.X + space.Width * (places[i] + places[i + 2]) / 100 - gap, space.Y + space.Height * (places[i + 1] + places[i + 3]) / 100 - gap);
            using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, r);
            using (var p = new Pen(i == 0 ? Theme.Accent : Theme.Muted)) g.DrawRectangle(p, r);
        }
    }
}

class LayoutPicture : Pictures
{
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        int step = Theme.Px(172);
        Windows(g, Monitor(g, 0, "Columns"), 0, 0, 33, 100, 33, 0, 34, 100, 67, 0, 33, 100);
        Windows(g, Monitor(g, step, "Main + stack"), 0, 0, 58, 100, 58, 0, 42, 50, 58, 50, 42, 50);
        Windows(g, Monitor(g, step * 2, "Spiral"), 0, 0, 50, 100, 50, 0, 50, 50, 50, 50, 25, 50, 75, 50, 25, 50);
        Windows(g, Monitor(g, step * 3, "Scrolling"), 8, 0, 42, 100, 50, 0, 42, 100, 0, 0, 7, 100, 93, 0, 7, 100);
    }
}

class MonitorPicture : Pictures
{
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        Draw(g, 0, "Left monitor: 2", 2, 0, 0, 50, 100, 50, 0, 50, 100);
        Draw(g, Theme.Px(172), "Right monitor: 1", 1, 0, 0, 100, 100);
        using (var f = Theme.Font(13))
            TextRenderer.DrawText(g, "Every monitor has its own 1 to 10. Switching one leaves the other as it is.", f,
                new Rectangle(Theme.Px(360), Theme.Px(20), Math.Max(10, Width - Theme.Px(360)), Theme.Px(80)), Theme.Fg, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
    }

    static void Draw(Graphics g, int x, string name, int current, params int[] places)
    {
        Windows(g, Monitor(g, x, name), places);
        int size = Theme.Px(3);
        for (int i = 1; i <= 5; i++)
            using (var b = new SolidBrush(i == current ? Theme.Accent : Theme.Sub)) g.FillRectangle(b, x + Theme.Px(6 * i), Theme.Px(6), size, size);
    }
}

// a box to tick, with its text
class Check : Ctl
{
    public bool Checked;
    public event Action<bool> Changed;
    public Check(string text)
    {
        Text = text; Focusable(); Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.CheckButton; AccessibleName = text;
        using (var f = Theme.Font(13)) Size = new Size(Theme.Measure(text, f).Width + Theme.Px(40), Theme.Px(30));
    }
    void Flip() { Checked = !Checked; Invalidate(); if (Changed != null) Changed(Checked); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); Flip(); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Flip(); e.Handled = true; } }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        int size = Theme.Px(16), x = Theme.Px(6), y = (Height - size) / 2;
        using (var b = new SolidBrush(Checked ? Theme.Accent : Theme.Panel)) g.FillRectangle(b, x, y, size, size);
        using (var p = new Pen(Checked || Hot ? Theme.Accent : Theme.Muted)) g.DrawRectangle(p, x, y, size, size);
        if (Checked)
            using (var p = new Pen(Theme.AccentText, Theme.Px(2)))
                g.DrawLines(p, new[] { new Point(x + size * 3 / 16, y + size / 2), new Point(x + size * 7 / 16, y + size * 12 / 16), new Point(x + size * 13 / 16, y + size * 4 / 16) });
        using (var f = Theme.Font(13)) Theme.Text(g, Text, f, new Rectangle(x + size + Theme.Px(10), 0, Width, Height), Theme.Fg, TextFormatFlags.VerticalCenter);
        FocusRing(g, ClientRectangle);
    }
}

// ---------------------------------------------------------------------- Settings > Quick start
class WelcomePage : Page
{
    readonly Toggle every = new Toggle();
    public WelcomePage() : base("welcome", "Quick start", "The guide for the first steps: the idea, the most important shortcuts, links.") { }

    protected override void Build()
    {
        var open = new Btn("Open", true) { Width = Theme.Px(110) };
        open.Pressed += delegate { Guide.Settings("--welcome"); };
        Body.Add(new Row("Guide", "Shows your shortcuts as they are set now", open), 0);
        every.Changed += on => { try { Guide.AtSignIn = on; Say(on ? "The guide opens at every sign-in" : "The guide no longer opens by itself"); } catch (Exception e) { Fail(e.Message); } };
        Body.Add(new Row("Show at every sign-in", "Until you tick \"I am ready\" in the guide, or switch it off here", every), 0);
        var flow = new Btn("Open", false) { Width = Theme.Px(110) };
        flow.Pressed += delegate { Guide.Helper("--launcher-settings"); };
        Body.Add(new Row("Flow Launcher's settings", "Plugins, web searches, its own shortcuts", flow), 0);
    }

    public override void Shown() { every.Checked = Guide.AtSignIn; }
}
