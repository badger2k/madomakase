// DockPage: Settings > Dock. The dock itself is the helper's (Dock.cs); this writes its settings (DockConfig.cs), and the helper
// applies them at once.
// Part of MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

class DockPage : Page
{
    public DockPage() : base("dock", "Dock", "Beta: a small dock at the bottom of the screen for programs, commands and shortcuts.") { }

    static readonly string[] Behaviours = { "Dodge windows", "Always visible", "Auto-hide" };          // as DockConfig.Modes
    static readonly string[] Broad = { "As its icons", "Across the screen", "Edge to edge" }, BroadText =        // as DockConfig.Widths
    {
        "It grows with what is in it. Where that would be wider than the screen, the icons get smaller",
        "From side to side, with the gap below on all sides",
        "Right up to the edges of the screen, as a taskbar",
    };
    static readonly string[] Explained =
    {
        "It goes when a window would lie under it. Best where windows float. The mouse at the bottom edge brings it back",
        "It stays, and windows keep clear of it, tiled ones and floating ones",
        "It only comes when the mouse is at the bottom edge of the screen",
    };

    const string Program = "Choose a program", Action = "Choose an action";
    static List<DockConfig.Item> programs;                       // of the Start menu, looked up once
    DockList list, pinned;
    Picker program, pin;

    protected override void Build() { Render(); }
    public override void Shown() { Render(); Lookup(); }

    static void Save(Action<Dictionary<string, object>> what) { var s = HelperSettings.Load(); what(s); HelperSettings.Save(s); }

    void Render()
    {
        var s = HelperSettings.Load();
        Body.SuspendLayout();
        Body.Clear();

        var on = new Toggle { Checked = DockConfig.On(s) };
        on.Changed += v =>
        {
            Save(x => DockConfig.Turn(x, v));
            Say(v ? "The dock is on. Windows' taskbar is hidden" : "The dock is off");
        };
        Body.Add(new Row("Show the dock", "Hides Windows' taskbar, too; switched off again, the taskbar is as it was before. This is a beta: tell us what does not work, on the Feedback page", on), 0);

        var mode = new Tiles(Theme.Px(400), Behaviours) { Index = Array.IndexOf(DockConfig.Modes, DockConfig.Mode(s)) };
        var how = new Row("Behaviour", Explained[mode.Index], mode);
        mode.Changed += i => { Save(x => DockConfig.Set(x, "mode", DockConfig.Modes[i])); how.Hint = Explained[i]; how.Again(); Say("Dock: " + Behaviours[i]); };
        Body.Add(how, 0);

        Body.Add(new Heading("Look", null), 0);
        Slider gap = null;
        var broad = new Tiles(Theme.Px(400), Broad) { Index = Array.IndexOf(DockConfig.Widths, DockConfig.Width(s)) };
        var far = new Row("Width", BroadText[broad.Index], broad);
        broad.Changed += i => { Save(x => DockConfig.Set(x, "width", DockConfig.Widths[i])); far.Hint = BroadText[i]; far.Again(); gap.Enabled = i != 2; gap.Invalidate(); Say("Dock: " + Broad[i]); };
        Body.Add(far, 0);
        var side = new Tiles(Theme.Px(400), new[] { "Middle", "Left" }) { Index = DockConfig.Left(s) ? 1 : 0 };
        side.Changed += i => { Save(x => DockConfig.Set(x, "align", DockConfig.Sides[i])); Say("Saved"); };
        Body.Add(new Row("Icons", "Where they are: in the middle of the screen or at its left side", side), 0);
        Slide("Icon size", null, "size", DockConfig.MinSize, DockConfig.MaxSize, DockConfig.Size(s), " px");
        gap = Slide("Gap to the edge of the screen", "0: it stands right on the edge. Without effect with \"Edge to edge\"", "gap", 0, DockConfig.MaxGap, DockConfig.GapSet(s), " px");
        gap.Enabled = broad.Index != 2;
        Slide("Space between the icons", null, "spacing", 2, DockConfig.MaxSpacing, DockConfig.Spacing(s), " px");
        Slide("Transparency", "How much of the wallpaper shows through the dock. Its icons stay solid", "transparency", 0, 100, DockConfig.Transparency(s), " %").Step = 5;
        var where = new Tiles(Theme.Px(400), new[] { "All monitors", "Main monitor" }) { Index = DockConfig.AllMonitors(s) ? 0 : 1 };
        where.Changed += i => { Save(x => DockConfig.Set(x, "monitors", i == 0 ? "all" : "main")); Say("Saved"); };
        Body.Add(new Row("Where", "With \"Always visible\" tiled windows leave room for it on every monitor", where), 0);

        Body.Add(new Heading("What is in it", null), 0);
        var apps = new Tiles(Theme.Px(400), new[] { "Beside the icons", "Left side", "Off" }) { Index = Array.IndexOf(DockConfig.Menus, DockConfig.Menu(s)) };
        apps.Changed += i => { Save(x => DockConfig.Set(x, "menu", DockConfig.Menus[i])); Say("Saved"); };
        Body.Add(new Row("App menu", "A button for all your programs from A to Z, as a start menu. Type to find one; a right-click pins it at the top or keeps it in the dock", apps), 0);
        var view = new Tiles(Theme.Px(400), new[] { "List", "Grid" }) { Index = Array.IndexOf(DockConfig.Views, DockConfig.View(s)) };
        view.Changed += i => { Save(x => DockConfig.Set(x, "menu_view", DockConfig.Views[i])); Say("Saved"); };
        Body.Add(new Row("View of the app menu", "Names in a list, or large icons beside each other. Ctrl+G and a button in the menu switch it, too", view), 0);
        var search = new Toggle { Checked = DockConfig.Search(s) };
        search.Changed += v =>
        {
            Save(x => DockConfig.Set(x, "search", v));
            list.Items = DockConfig.Items(HelperSettings.Load());
            Say("Search field in the dock " + (v ? "on" : "off"));
        };
        Body.Add(new Row("Search field", "Flow Launcher's search box is in the dock then: Win+Space or a click on it, and what it finds stands above", search), 0);
        var open = new Toggle { Checked = DockConfig.Running(s) };
        open.Changed += v => { Save(x => DockConfig.Set(x, "running", v)); Say("Open programs in the dock " + (v ? "on" : "off")); };
        Body.Add(new Row("Open programs", "Beside those below, every program with an open window. A right-click on it keeps it in the dock", open), 0);
        list = new DockList(DockConfig.Items(s));
        list.Changed += delegate { Save(x => DockConfig.SetItems(x, list.Items)); Say("Saved"); };
        Body.Add(list, 0);
        Body.Add(new Note("Drag a line, or Ctrl+Up / Ctrl+Down, to move it. Del takes it out.", 1), Theme.Px(4));

        Body.Add(new Heading("Add", null), 0);
        program = new Picker(Theme.Px(300)) { Value = Lang.X(Program) };
        program.Changed += id => { program.Value = Lang.X(Program); Add(programs.First(p => p.Target == id)); };
        Body.Add(new Row("Program", "From the Start menu", program), 0);
        Fill();

        var action = new Picker(Theme.Px(300)) { Value = Lang.X(Action), Options = Keybinds.Catalog.Where(a => a.Command != "").Select(a => new Option { Id = a.Command, Name = Keybinds.Title(a.Name), Hint = Lang.X(a.Group) }).ToList() };
        action.Changed += id => { action.Value = Lang.X(Action); Add(new DockConfig.Item { Kind = "shortcut", Name = Keybinds.Catalog.First(a => a.Command == id).Name, Target = id }); };
        Body.Add(new Row("Shortcut", "What a key can do: the launcher, a screenshot, a workspace, a tool of your own", action), 0);

        var file = new Input(Theme.Px(300), false);
        var browse = new Btn("Browse...", false);
        var put = new Btn("Add", false);
        System.Action take = delegate
        {
            var i = DockConfig.FileItem(file.Text);
            if (i == null) { Fail("There is no such file or folder, and it is no web address"); return; }
            if (Add(i)) file.Text = "";
        };
        put.Pressed += take;
        file.Box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; take(); } };
        browse.Pressed += delegate { using (var d = new OpenFileDialog { DereferenceLinks = false }) if (d.ShowDialog(FindForm()) == DialogResult.OK) { file.Text = d.FileName; take(); } };
        Cue.Set(file.Box, "C:\\... or https://...");
        Body.Add(new Row("File, folder or web page", null, file, browse, put), 0);

        var name = new Input(Theme.Px(130), false);
        var command = new Input(Theme.Px(250), false);
        var also = new Btn("Add", false);
        System.Action run = delegate
        {
            string c = command.Text.Trim(), n = name.Text.Trim();
            if (c == "") { Fail("Type a command first"); return; }
            if (Add(CommandItem(n, c))) { command.Text = ""; name.Text = ""; }
        };
        also.Pressed += run;
        command.Box.KeyDown += (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; run(); } };
        Cue.Set(name.Box, "Name");
        Cue.Set(command.Box, "wt -d C:\\code");
        Body.Add(new Row("Command", "A program with what you would type after it", name, command, also), 0);

        Body.Add(new Heading("Pinned in the app menu", null), 0);
        pinned = new DockList(DockConfig.Pins(s));
        pinned.Changed += delegate { Save(x => DockConfig.SetPins(x, pinned.Items)); Say("Saved"); };
        Body.Add(pinned, 0);
        pin = new Picker(Theme.Px(300)) { Value = Lang.X(Program) };
        pin.Changed += id =>
        {
            pin.Value = Lang.X(Program);
            var i = programs.First(p => p.Target == id);
            string wrong = DockConfig.Pin(i);
            if (wrong != null) { Fail(wrong); return; }
            pinned.Items = DockConfig.Pins(HelperSettings.Load());
            Say(string.Format(Lang.X("{0} is pinned"), i.Name));
        };
        Body.Add(new Row("Pin a program", "It stands above all others in the app menu. There, a right-click or Ctrl+P does it, too", pin), 0);
        Fill();
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
    }

    internal static DockConfig.Item CommandItem(string name, string command)
    {
        return new DockConfig.Item { Kind = "command", Name = name != "" ? name : Regex.Replace(System.IO.Path.GetFileName(DockConfig.Split(command)[0].TrimEnd('\\')), @"\.exe$", "", RegexOptions.IgnoreCase), Target = command };
    }

    Slider Slide(string label, string hint, string key, int min, int max, int now, string unit)
    {
        var c = new Slider { Min = min, Max = max, Value = now, Suffix = unit };
        c.Committed += v => { Save(x => DockConfig.Set(x, key, v)); Say(string.Format(Lang.X("{0}: {1}"), Lang.X(label), v + unit)); };
        Body.Add(new Row(label, hint, c), 0);
        return c;
    }

    bool Add(DockConfig.Item i)
    {
        string wrong = DockConfig.Add(i);
        if (wrong != null) { Fail(wrong); return false; }
        list.Items = DockConfig.Items(HelperSettings.Load());
        Say(string.Format(Lang.X("{0} is in the dock"), DockConfig.Title(i)));
        return true;
    }

    // the Start menu takes a moment
    void Lookup()
    {
        if (programs != null || !IsHandleCreated) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            var found = DockConfig.Programs();
            try { BeginInvoke((System.Action)delegate { programs = found; if (!IsDisposed) Fill(); }); } catch (InvalidOperationException) { }          // closed meanwhile
        });
    }

    void Fill()
    {
        if (programs == null) return;
        foreach (var each in new[] { program, pin }) if (each != null) each.Options = programs.Select(p => new Option { Id = p.Target, Name = p.Name }).ToList();
    }
}

// What is kept in the dock, in its order. One control that draws all lines itself, as BarOrder does.
// Mouse: drag a line, click its x. Keys: Up / Down choose, Ctrl+Up / Ctrl+Down move, Del takes out.
sealed class DockList : Ctl, Wide
{
    List<DockConfig.Item> items;
    int sel, hot = -1, grab = -1, drop = -1;
    bool dragging, overX;
    Point down;
    public event System.Action Changed;

    public DockList(List<DockConfig.Item> list) { Focusable(); items = list; Fit(); }

    public List<DockConfig.Item> Items { get { return items; } set { items = value; Fit(); } }

    int RowH { get { return Theme.Px(50); } }
    void Fit()
    {
        Height = Math.Max(1, items.Count) * RowH + 1;
        sel = Math.Max(0, Math.Min(sel, items.Count - 1));
        var s = Parent == null ? null : Parent.Parent as Stack;
        if (s != null) s.Restack();
        Invalidate();
    }

    int At(int y) { int i = y / RowH; return y >= 0 && i < items.Count ? i : -1; }
    Rectangle Cross(int i) { return new Rectangle(Width - Theme.Px(48), i * RowH + (RowH - Theme.Px(22)) / 2, Theme.Px(40), Theme.Px(22)); }
    void Reveal() { var s = Parent == null ? null : Parent.Parent as Stack; if (s != null) s.Show(Top + sel * RowH, Top + (sel + 1) * RowH); }
    // from above to the first line, from below to the last one, and it has to be seen
    protected override void OnGotFocus(EventArgs e)
    {
        if (MouseButtons == MouseButtons.None)
        {
            if ((GetKeyState(0x28) & 0x8000) != 0) sel = 0; else if ((GetKeyState(0x26) & 0x8000) != 0) sel = Math.Max(0, items.Count - 1);
            var s = KeyNav.StackOf(this);
            if (s != null && Height < s.Height) s.RevealDescendant(this); else Reveal();
        }
        base.OnGotFocus(e);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetKeyState(int key);
    void Tell() { if (Changed != null) Changed(); }

    void Move(int from, int to)                                  // to: before which line, counted with it still there
    {
        if (from < 0 || from >= items.Count || to < 0 || to > items.Count || to == from || to == from + 1) return;
        var i = items[from];
        items.RemoveAt(from);
        if (to > from) to--;
        items.Insert(to, i);
        sel = to;
        Invalidate(); Tell(); Reveal();
    }

    void Remove(int i) { if (i < 0 || i >= items.Count) return; items.RemoveAt(i); Fit(); Tell(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); Focus();
        int i = At(e.Y);
        if (e.Button != MouseButtons.Left || i < 0) return;
        sel = i; Invalidate();
        if (Cross(i).Contains(e.Location)) { Remove(i); return; }
        grab = i; down = e.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (grab < 0)
        {
            int i = At(e.Y);
            bool x = i >= 0 && Cross(i).Contains(e.Location);
            if (i != hot || x != overX) { hot = i; overX = x; Invalidate(); }
            Cursor = i < 0 ? Cursors.Default : x ? Cursors.Hand : Cursors.SizeNS;
            return;
        }
        if (!dragging && Math.Abs(e.Y - down.Y) < Theme.Px(5)) return;
        dragging = true;
        drop = Math.Max(0, Math.Min(items.Count, (e.Y + RowH / 2) / RowH));
        var s = Parent == null ? null : Parent.Parent as Stack;              // near the edge: scroll
        if (s != null) { int here = s.PointToClient(PointToScreen(e.Location)).Y; if (here < Theme.Px(30)) s.ScrollBy(Theme.Px(14)); else if (here > s.Height - Theme.Px(30)) s.ScrollBy(-Theme.Px(14)); }
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        int from = grab, to = drop;
        bool moved = dragging;
        grab = drop = -1; dragging = false;
        if (moved) Move(from, to);
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (dragging && !Capture) { grab = drop = -1; dragging = false; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { hot = -1; base.OnMouseLeave(e); }

    protected override bool ProcessCmdKey(ref Message msg, Keys key) { return ProcessOwn(ref msg, key) || base.ProcessCmdKey(ref msg, key); }
    protected override bool ProcessOwn(ref Message msg, Keys key)
    {
        if (dragging && key == Keys.Escape) { grab = drop = -1; dragging = false; Invalidate(); return true; }
        if (items.Count == 0) return false;
        if (key == Keys.Up || key == Keys.Down)
        {
            int i = sel + (key == Keys.Up ? -1 : 1);
            if (i < 0 || i >= items.Count) return false;         // to the control above or below
            sel = i; Reveal(); Invalidate(); return true;
        }
        if (key == (Keys.Control | Keys.Up)) { Move(sel, sel - 1); return true; }
        if (key == (Keys.Control | Keys.Down)) { Move(sel, sel + 2); return true; }
        if (key == Keys.Delete) { Remove(sel); return true; }
        return false;
    }

    static string Kind(DockConfig.Item i)
    {
        return i.Kind == "app" ? Lang.X("Program") : i.Kind == "shortcut" ? Lang.X("Shortcut") : i.Target;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        using (var name = Theme.Font(14)) using (var small = Theme.Font(12))
        {
            if (items.Count == 0) Theme.Text(g, "Nothing yet: add something below", small, new Rectangle(Theme.Px(8), 0, Width, RowH), Theme.Muted, TextFormatFlags.VerticalCenter);
            for (int i = 0; i < items.Count; i++)
            {
                var r = new Rectangle(0, i * RowH, Width, RowH);
                if (!e.ClipRectangle.IntersectsWith(r)) continue;
                bool chosen = i == sel && Focused, moving = dragging && i == grab;
                if (chosen || moving || i == hot) using (var b = new SolidBrush(chosen || moving ? Theme.Line : Theme.Panel)) g.FillRectangle(b, r);
                using (var b = new SolidBrush(i == hot || chosen ? Theme.Sub : Theme.Line))                                      // the grip
                    for (int gy = 0; gy < 3; gy++) for (int gx = 0; gx < 2; gx++) g.FillRectangle(b, Theme.Px(8) + gx * Theme.Px(5), r.Top + r.Height / 2 - Theme.Px(6) + gy * Theme.Px(5), Theme.Px(2), Theme.Px(2));
                int left = Theme.Px(30), room = Cross(i).Left - left - Theme.Px(12);
                Theme.Own(g, DockConfig.Title(items[i]), name, new Rectangle(left, r.Top + Theme.Px(6), room, Theme.Px(20)), moving ? Theme.Muted : Theme.Fg, TextFormatFlags.Left);
                Theme.Own(g, Kind(items[i]), small, new Rectangle(left, r.Top + Theme.Px(27), room, Theme.Px(16)), Theme.Muted, TextFormatFlags.Left);
                Theme.Text(g, "\u2715", small, Cross(i), i == hot && overX ? Theme.Fg : Theme.Sub, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                if (chosen) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, r.Left, r.Top, Theme.Px(3), r.Height);
                using (var p = new Pen(Theme.Panel)) g.DrawLine(p, 0, r.Bottom - 1, r.Right, r.Bottom - 1);
            }
            if (dragging && drop >= 0) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, Math.Min(Height - Theme.Px(3), Math.Max(0, drop * RowH - Theme.Px(1))), Width, Theme.Px(3));
        }
        if (items.Count == 0) FocusRing(g, ClientRectangle);
    }
}
