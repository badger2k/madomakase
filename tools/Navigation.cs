// Navigation: how keyboard, wheel and scrollbar work in Settings, the quick start guide and the small panels. In one place, so
// that every page has it without doing anything for it.
//
// Keys     Up / Down     the row above / below. Past the last one the page scrolls to its end, past the first one to its top; text
//                        that is higher than the window is scrolled through before the next row gets the keyboard
//          Left / Right  the control beside it in the same row; Left on the first one: back to the menu
//          Space, Enter  change what the keyboard is on. A slider is taken hold of: then Left / Right move it
//          Page Up / Page Down, Home / End
// Wheel    scrolls what is under the mouse. A list inside a page takes it only while it can still move, and not when the page
//          was just being scrolled and the list came along under the mouse
//
// Rules for new pages and controls:
//  1. A page fills its Body with rows (Row, Heading, Note, ButtonBar, ItemList). To show something else it calls Body.Clear() and
//     adds the rows again: keyboard, chosen line and place in the page come back by themselves, by the row's label. So a row
//     keeps its label while it means the same. Never call Focus() for that.
//  2. A control derives from Ctl and calls Focusable() if it can be operated. It has to do everything with the keyboard that it
//     does with the mouse, to draw FocusRing, and to leave the arrow keys alone that it does not use.
//  3. No scrolling, wheel or arrow key code of its own, no Windows Forms buttons, lists or check boxes. Something high that moves a
//     mark of its own (BarOrder, PictureGrid) calls Stack.Show for the part that has to be seen.
//  4. What is switched off for a moment while it works (Enabled = false) gets the keyboard back when it is switched on again.
// tools/Test-Project.ps1 looks for 3; "MadomakaseSettings.exe --check-keys <file>" walks through all pages and writes what is wrong.
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// the bar at the right edge of all that scrolls: thin, wider under the mouse. Drag it, or click beside it for one page.
sealed class Scrollbar
{
    readonly Control owner;
    readonly Func<int> total, view, at;                          // in pixels or in rows
    readonly Action<int, bool> go;                               // to where, and whether it may glide there
    bool hot;
    int grab = -1;                                               // where on the thumb it is held

    public Scrollbar(Control owner, Func<int> total, Func<int> view, Func<int> at, Action<int, bool> go) { this.owner = owner; this.total = total; this.view = view; this.at = at; this.go = go; }

    public static int Zone { get { return Theme.Px(14); } }      // as wide it can be hit
    public bool Needed { get { return total() > view(); } }
    public bool Held { get { return grab >= 0; } }

    Rectangle Thumb
    {
        get
        {
            int h = owner.Height, high = Math.Max(Theme.Px(28), (int)((long)h * view() / Math.Max(1, total())));
            int w = hot || Held ? Theme.Px(8) : Theme.Px(3);
            return new Rectangle(owner.Width - w - Theme.Px(1), (int)((long)(h - high) * at() / Math.Max(1, total() - view())), w, high);
        }
    }

    public void Paint(Graphics g)
    {
        if (!Needed) return;
        var t = Thumb;
        if (hot || Held) using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, t.X, 0, t.Width, owner.Height);
        using (var b = new SolidBrush(Held ? Theme.Accent : hot ? Theme.Sub : Theme.Line)) g.FillRectangle(b, t);
    }

    void Redraw() { owner.Invalidate(new Rectangle(owner.Width - Zone, 0, Zone, owner.Height)); }

    // these return whether the mouse is the scrollbar's
    public bool Down(MouseEventArgs e)
    {
        if (!Needed || e.X < owner.Width - Zone) return false;
        if (e.Button != MouseButtons.Left) return true;
        var t = Thumb;
        if (e.Y < t.Top) go(at() - Math.Max(1, view() * 9 / 10), true);
        else if (e.Y >= t.Bottom) go(at() + Math.Max(1, view() * 9 / 10), true);
        else { grab = e.Y - t.Top; Redraw(); }
        return true;
    }
    public bool Move(MouseEventArgs e)
    {
        bool over = Needed && e.X >= owner.Width - Zone;
        if (over != hot) { hot = over; Redraw(); }
        if (!Held) return over;
        go((int)Math.Round((double)(e.Y - grab) * (total() - view()) / Math.Max(1, owner.Height - Thumb.Height)), false);
        return true;
    }
    public bool Up() { if (!Held) return false; grab = -1; Redraw(); return true; }
    public void Leave() { if (!hot && !Held) return; hot = false; grab = -1; Redraw(); }
}

// the wheel: as many lines as Windows is set to; touchpads send small steps, which add up
sealed class Wheel
{
    double rest;
    public static bool Coarse(MouseEventArgs e) { return e.Delta % 120 == 0; }            // a wheel with notches
    // pixels or rows, by the size of a line and of a page; up is positive
    public int Take(MouseEventArgs e, double line, double page)
    {
        int lines = SystemInformation.MouseWheelScrollLines;
        if (rest * e.Delta < 0) rest = 0;                        // the other direction
        rest += e.Delta / 120.0 * (lines < 0 ? page : lines * line);
        int whole = (int)rest;
        rest -= whole;
        return whole;
    }
    public static void Mine(MouseEventArgs e) { var h = e as HandledMouseEventArgs; if (h != null) h.Handled = true; }      // else the parent gets it, too
}

// where the arrow keys go
static class KeyNav
{
    public static Control Active(ContainerControl f)
    {
        Control c = f.ActiveControl;
        while (c is ContainerControl && ((ContainerControl)c).ActiveControl != null) c = ((ContainerControl)c).ActiveControl;
        return c;
    }

    // keyboard stops of the window in Tab order
    public static List<Control> Stops(Control root)
    {
        var list = new List<Control>();
        Control c = root.GetNextControl(null, true);
        int guard = 0;
        while (c != null && guard++ < 5000)
        {
            if (c.CanSelect && c.TabStop && IsShown(c, root)) list.Add(c);
            c = root.GetNextControl(c, true);
        }
        return list;
    }

    static bool IsShown(Control c, Control root)
    {
        for (var p = c; p != null && p != root; p = p.Parent) if (!p.Visible) return false;
        return true;
    }

    public static Stack StackOf(Control c)
    {
        for (var p = c == null ? null : c.Parent; p != null; p = p.Parent) if (p is Stack) return (Stack)p;
        return null;
    }

    // the line a control sits in: its Row / ButtonBar, else its parent; one that lies in the page by itself is a line of its own
    public static Control Line(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent) if (p is Row || p is ButtonBar) return p;
        return c.Parent != null && c.Parent.Parent is Stack ? c : c.Parent;
    }

    // Settings and the guide have a menu: Left goes back to it, and Space takes hold of sliders. Windows without one (the small
    // panels, dialogs) let Left and Right change sliders and choices.
    public static Control Menu;                                  // the panel with it
    public static Action ToMenu;
    public static bool HasMenu(Control c) { return Menu != null && !Menu.IsDisposed && c.FindForm() == Menu.FindForm(); }

    // a control that was switched off while it had the keyboard, until a key or a click says where it should be now
    public static Control Waiting;

    public static int Touched;                                   // counts keys and clicks: has the user moved on since?

    // text of several lines: Up / Down are its own until its first or last line. One that is only for reading scrolls
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    public static bool AtEdge(TextBoxBase t, bool down)
    {
        int end = t.GetLineFromCharIndex(t.TextLength);
        if (!t.ReadOnly) return t.GetLineFromCharIndex(t.SelectionStart + (down ? t.SelectionLength : 0)) == (down ? end : 0);
        return Shown(t, down);
    }
    public static bool Shown(TextBoxBase t, bool down)            // its last / first line is seen
    {
        int first = (int)SendMessage(t.Handle, 0xCE /* EM_GETFIRSTVISIBLELINE */, IntPtr.Zero, IntPtr.Zero);
        return down ? first + t.ClientSize.Height / Math.Max(1, t.Font.Height) > t.GetLineFromCharIndex(t.TextLength) : first == 0;
    }

    static readonly Keys[] Paging = { Keys.PageUp, Keys.PageDown, Keys.Home, Keys.End };

    public static bool Handle(ContainerControl form, Keys key)
    {
        Waiting = null; Touched++;
        var c = Active(form);
        if (c == null) return false;
        bool menu = HasMenu(c), inMenu = menu && Menu.Contains(c);
        var slider = c as Slider;
        if (slider != null && slider.Held && menu)
        {
            if (key == Keys.Escape) { slider.Held = false; slider.Invalidate(); return true; }
            if (key == Keys.Left || key == Keys.Right || Paging.Contains(key)) return false;
        }
        if (inMenu) return false;                                 // the list there knows its keys
        if (menu && key == Keys.Left)
        {
            var text = c as TextBoxBase;
            if (c is ItemList && ((ItemList)c).LeaveAtEdges || text != null && text.SelectionStart == 0 && text.SelectionLength == 0) { ToMenu(); return true; }
        }
        bool page = key == Keys.PageUp || key == Keys.PageDown;
        var box = c as TextBoxBase;
        if (box != null && box.Multiline && (key == Keys.Up || key == Keys.Down))
        {
            if (AtEdge(box, key == Keys.Down)) Move(form, c, key == Keys.Down);
            else if (box.ReadOnly) SendMessage(box.Handle, 0xB6 /* EM_LINESCROLL */, IntPtr.Zero, (IntPtr)(key == Keys.Down ? 3 : -3));
            else return false;
            return true;
        }
        if (box != null && (!page && key != Keys.Up && key != Keys.Down || box.Multiline) || c is ItemList) return false;
        if (Paging.Contains(key)) return (menu || slider == null) && Page(form, c, key);
        if (key == Keys.Up || key == Keys.Down) { Move(form, c, key == Keys.Down); return true; }
        if (key != Keys.Left && key != Keys.Right || !menu && (c is Slider || c is Chooser)) return false;

        var stops = Stops(form);
        int i = stops.IndexOf(c), j = i + (key == Keys.Right ? 1 : -1);
        if (i < 0) return false;
        if (j >= 0 && j < stops.Count && Line(stops[j]) == Line(c)) stops[j].Focus();
        else if (key == Keys.Left && menu) ToMenu();
        return true;
    }

    // to the line below or above
    public static void Move(Control form, Control c, bool down)
    {
        var stops = Stops(form);
        int i = stops.IndexOf(c), j = i;
        if (i < 0) return;
        var line = Line(c);
        var here = StackOf(c);
        do j += down ? 1 : -1; while (j >= 0 && j < stops.Count && (Line(stops[j]) == line || HasMenu(c) && Menu.Contains(stops[j])));
        if (j < 0 || j >= stops.Count) { if (here != null) here.ScrollTo(down ? int.MaxValue : 0, true); return; }
        // the same place in a line of the same kind (the second button in a list of rows with two), else the first
        var there = stops.Where(s => Line(s) == Line(stops[j])).ToList();
        var mine = stops.Where(s => Line(s) == line).ToList();
        var to = there[there.Count == mine.Count ? mine.IndexOf(c) : 0];
        // text in between that does not fit: first that
        if (here != null && here == StackOf(to) && here.Away(to, down) > here.Height * 8 / 10) { here.ScrollTo(here.Goal + (down ? 1 : -1) * here.Height * 7 / 10, true); return; }
        to.Focus();
    }

    // a page further, to its first or last row
    static bool Page(Control form, Control c, Keys key)
    {
        var s = StackOf(c);
        if (s == null) return false;
        var stops = Stops(s);
        if (stops.Count == 0) return false;
        if (key == Keys.Home || key == Keys.End)
        {
            stops[key == Keys.Home ? 0 : stops.FindIndex(x => Line(x) == Line(stops[stops.Count - 1]))].Focus();
            s.ScrollTo(key == Keys.Home ? 0 : int.MaxValue, true);
            return true;
        }
        bool down = key == Keys.PageDown;
        int before = s.Goal;
        s.ScrollTo(before + (down ? 1 : -1) * (s.Height - Theme.Px(60)), true);
        bool end = Math.Abs(s.Goal - before) < s.Height / 2;       // it was the last one: to the very end
        var seen = stops.Where(s.Sees).ToList();
        if (seen.Count == 0) return true;
        var to = !end ? seen[0] : down ? seen.First(x => Line(x) == Line(seen[seen.Count - 1])) : seen[0];
        s.Still = true;
        try { to.Focus(); } finally { s.Still = false; }
        return true;
    }
}

// vertical stack of rows that scrolls
class Stack : Panel
{
    readonly Panel inner;
    readonly List<Tuple<Control, int>> items = new List<Tuple<Control, int>>();
    readonly Scrollbar bar;
    readonly Wheel wheel = new Wheel();
    int offset, goal, y;                                         // goal: where it glides to
    Timer glide;
    Control last;                                                // the lowest one that is shown
    // text right below the line of a row needs some air
    int Air(Control c) { int air = c is Note && last is Row ? Theme.Px(10) : 0; last = c; return air; }
    public Stack()
    {
        DoubleBuffered = true; BackColor = Theme.Bg;
        inner = new Panel { BackColor = Theme.Bg, Location = Point.Empty };
        Controls.Add(inner);
        bar = new Scrollbar(this, () => inner.Height, () => Height, () => offset, ScrollTo);
        Disposed += delegate { if (glide != null) glide.Dispose(); };
    }
    public int ContentWidth { get { return Width - Theme.Px(14); } }
    protected override void OnResize(EventArgs e) { base.OnResize(e); inner.Width = ContentWidth; foreach (Control c in inner.Controls) if (Stretch(c)) c.Width = inner.Width; if (items.Count > 0) Restack(); else Clamp(); }
    static bool Stretch(Control c) { return c is Row || c is Heading || c is ItemList || c is BarOrder || c is PictureGrid || c is Notes || (c is Note && c.Tag == null); }
    public void Clear()
    {
        Remember();
        foreach (Control c in inner.Controls.Cast<Control>().ToList()) c.Dispose();
        inner.Controls.Clear(); items.Clear(); y = 0; last = null; inner.Height = 0;
        ScrollTo(0, false);
    }

    // lay the rows out again (after a row changed height or was shown / hidden)
    public void Restack()
    {
        // in a window that is not shown yet every row says that it is hidden: then, and with the height that Add counted until then
        if (!Visible) { later = true; Clamp(); return; }
        later = false;
        y = 0; last = null;
        foreach (var it in items)
        {
            if (!it.Item1.Visible) continue;
            y += Air(it.Item1);
            it.Item1.Top = y;
            y += it.Item1.Height + it.Item2;
        }
        inner.Height = y;
        Clamp();
        if (ContentChanged != null) ContentChanged();
    }
    bool later;
    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (Visible && later) Restack(); }
    public event System.Action ContentChanged;
    public int ContentHeight { get { return inner.Height; } }
    public T Add<T>(T c, int gapAfter) where T : Control
    {
        bool shown = c.Visible;                                     // not parented yet: its own setting
        if (shown) y += Air(c);
        c.Location = new Point(0, y);
        if (Stretch(c)) c.Width = ContentWidth;
        inner.Controls.Add(c);
        items.Add(Tuple.Create((Control)c, gapAfter));
        if (shown) y += c.Height + gapAfter;                         // hidden rows take no space until shown
        inner.Height = y;
        return c;
    }
    public void Space(int px) { Add(new Panel { Height = Theme.Px(px), Width = 1, BackColor = Theme.Bg }, 0); }
    public List<Row> Rows { get { return inner.Controls.OfType<Row>().Where(r => r.Visible).ToList(); } }

    // ---------------------------------------------------------------- scrolling
    int Most { get { return Math.Max(0, inner.Height - Height); } }
    void Put(int to) { offset = to; if (inner.Top != -to) inner.Top = -to; Invalidate(); }
    void Clamp() { goal = Math.Max(0, Math.Min(goal, Most)); if (glide == null || !glide.Enabled || offset > Most) Put(Math.Min(offset, Most)); else Invalidate(); }

    public int Offset { get { return offset; } set { ScrollTo(value, false); } }
    public int Goal { get { return goal; } }

    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint a, out int v, uint b);
    // not when animations are switched off in Windows, and not over Remote Desktop
    static bool Glides { get { int on; return !SystemInformation.TerminalServerSession && (!SystemParametersInfo(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, out on, 0) || on != 0); } }

    public void ScrollTo(int to, bool smooth)
    {
        goal = Math.Max(0, Math.Min(to, Most));
        if (goal == offset || !smooth || !Visible || !IsHandleCreated || !Glides) { if (glide != null) glide.Stop(); Put(goal); return; }
        if (glide == null)
        {
            glide = new Timer { Interval = 15 };                     // only while it moves
            glide.Tick += delegate
            {
                int way = goal - offset;
                if (Math.Abs(way) < 3) { glide.Stop(); Put(goal); }
                else Put(offset + (int)(way * 0.34) + Math.Sign(way));
            };
        }
        glide.Start();
    }
    public void ScrollBy(int delta) { ScrollTo(offset - delta, false); }

    int rolled = Environment.TickCount - 100000;
    public bool Rolling { get { return unchecked(Environment.TickCount - rolled) < 350; } }          // the wheel is turning
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Roll(e); }
    public void Roll(MouseEventArgs e)
    {
        if (Most == 0) return;
        rolled = Environment.TickCount;
        ScrollTo(goal - wheel.Take(e, Theme.Px(28), Height * 0.9), Wheel.Coarse(e));
        Wheel.Mine(e);
    }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); bar.Down(e); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); bar.Move(e); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); bar.Up(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); bar.Leave(); }

    // ---------------------------------------------------------------- what has to be seen
    public bool Still;                                               // the page was just put in place: a new focus does not move it
    Control Item(Control c) { while (c != null && c.Parent != inner) c = c.Parent; return c; }

    // from y to y2 of the content
    public void Show(int y, int y2)
    {
        if (y < goal || y2 - y > Height) ScrollTo(y, true); else if (y2 > goal + Height) ScrollTo(y2 - Height, true);
    }
    public void RevealDescendant(Control c) { if (!Still && (c = Item(c)) != null) Reveal(c); }
    // with the heading right above it, and a bit of what comes next
    public void Reveal(Control c)
    {
        int i = items.FindIndex(x => x.Item1 == c), top = c.Top;
        for (int j = i - 1; j >= 0; j--)
        {
            var a = items[j].Item1;
            if (!a.Visible) continue;
            if (!(a is Heading || a is Note || a.Width == 1) || c.Bottom - a.Top > Height * 2 / 3) break;
            top = a.Top;
            if (a is Heading) break;
        }
        if (!items.Take(Math.Max(0, i)).Any(x => x.Item1.Visible && KeyNav.Stops(x.Item1).Count > 0 || x.Item1.CanSelect && x.Item1.TabStop) && c.Bottom <= Height) top = 0;       // the first one: all from the top
        Show(top, Math.Min(inner.Height, c.Bottom + (c.Bottom - top < Height * 2 / 3 ? Theme.Px(28) : 0)));
    }
    public bool Sees(Control c) { c = Item(c); return c != null && c.Top >= goal - 1 && Math.Min(c.Bottom, c.Top + Theme.Px(80)) <= goal + Height + 1; }
    // how far the page would have to scroll for the first bit of it
    public int Away(Control c, bool down)
    {
        c = Item(c);
        if (c == null) return 0;
        int bit = Math.Min(c.Height, Theme.Px(80));
        return down ? c.Top + bit - (goal + Height) : goal - (c.Bottom - bit);
    }

    // ---------------------------------------------------------------- the page is filled anew (rule 1)
    sealed class Place { public string Line; public int Nth, InLine, Stop, Offset, Chosen = -1, Caret, Touched; public bool Focus, Held; }
    Place place;
    bool returning;

    static string Name(Control line) { return line is Row ? "row " + line.Text : line is ButtonBar && line.Controls.Count > 0 ? "buttons " + line.Controls[0].Text : line.GetType().Name; }

    void Remember()
    {
        var form = FindForm();
        if (form == null || !IsHandleCreated || !Visible || items.Count == 0) return;
        if (!returning) { returning = true; BeginInvoke((System.Action)Return); }                        // when the page has its new rows, before the next key
        if (place != null) return;
        place = new Place { Offset = goal, Touched = KeyNav.Touched };
        var c = KeyNav.Active(form);
        if (c != null && inner.Contains(c))
        {
            var stops = KeyNav.Stops(this);
            var line = KeyNav.Line(c);
            place.Focus = true;
            place.Line = Name(line);
            place.Stop = Math.Max(0, stops.IndexOf(c));
            var lines = stops.Select(KeyNav.Line).Distinct().Where(l => Name(l) == place.Line).ToList();
            place.Nth = Math.Max(0, lines.IndexOf(line));
            place.InLine = Math.Max(0, stops.Where(s => KeyNav.Line(s) == line).ToList().IndexOf(c));
            if (c is ItemList) place.Chosen = ((ItemList)c).Selected;
            if (c is Slider) place.Held = ((Slider)c).Held;
            if (c is TextBoxBase) place.Caret = ((TextBoxBase)c).SelectionStart;
        }
    }

    void Return()
    {
        returning = false;
        var p = place;
        var form = IsDisposed ? null : FindForm();
        if (p == null) return;
        if (form != null && p.Touched == KeyNav.Touched && KeyNav.Stops(this).Count == 0) return;         // "Checking...": the rows come later
        place = null;
        if (form == null) return;
        if (goal == 0) ScrollTo(p.Offset, false);
        var now = KeyNav.Active(form);
        if (!p.Focus || p.Touched != KeyNav.Touched || now != null && inner.Contains(now)) return;       // the page chose something itself
        var stops = KeyNav.Stops(this);
        if (stops.Count == 0) return;
        var line = stops.Select(KeyNav.Line).Distinct().Where(l => Name(l) == p.Line).Skip(p.Nth).FirstOrDefault();
        Control to = stops[Math.Min(p.Stop, stops.Count - 1)];
        if (line != null) { var there = stops.Where(s => KeyNav.Line(s) == line).ToList(); to = there[Math.Min(p.InLine, there.Count - 1)]; }
        if (to is ItemList && p.Chosen >= 0) ((ItemList)to).Selected = p.Chosen;
        Still = Sees(to);
        try { to.Focus(); } finally { Still = false; }
        if (to is Slider && p.Held) { ((Slider)to).Held = true; to.Invalidate(); }
        if (to is TextBoxBase) ((TextBoxBase)to).Select(Math.Min(p.Caret, to.Text.Length), 0);
    }

    protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); bar.Paint(e.Graphics); }
}
