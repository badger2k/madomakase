// BarOrder: the list in Settings > Bar with the widgets of the bar, left to right, under Left / Center / Right, and below them
// those that are switched off. One that is switched on again goes back to where it was, and is held there: Up / Down move it,
// Enter puts it down. One control
// that draws all rows itself, so moving something is instant; what changes only counts once the page applies it (BarPage).
//
// Mouse: drag a row, also into another part, or out of the switched off ones and into them; click the switch; click a spacer's
// width to type it. Keys: Up / Down choose,
// Ctrl+Up / Down move, Space switches on or off, digits or Enter edit a spacer's width, Del removes a spacer.
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

sealed class BarItem
{
    public string Id, Label, Hint, Pos;
    public string After;                                    // switched off: the widget before it when it was on; "" none, null unknown
    public bool On;
    public int Size;
    public bool Spacer { get { return Id.StartsWith("spacer", StringComparison.Ordinal); } }
}

sealed class BarOrder : Ctl
{
    public static readonly string[] Parts = { "left", "center", "right" };
    static readonly string[] PartNames = { "Left", "Center", "Right", "Switched off" };
    const int OffPart = 3;
    public const int MaxSpacer = 2000;

    sealed class Line { public int Part = -1; public BarItem Item; }        // the heading of a part, or a widget

    readonly List<Line> lines = new List<Line>();
    int sel = 1, hot = -1, grab = -1, drop = -1;
    bool dragging;
    BarItem held;                                            // switched on with the keyboard: the arrows move it
    Point down;
    TextBox edit;
    public event System.Action Changed;

    public BarOrder() { Focusable(); }

    int RowH { get { return Theme.Px(56); } }
    int HeadH { get { return Theme.Px(34); } }

    public List<BarItem> Items
    {
        get
        {
            var result = new List<BarItem>();
            var off = new List<BarItem>();
            int part = 0;
            foreach (var l in lines) if (l.Item == null) part = l.Part; else if (part == OffPart) off.Add(l.Item); else { l.Item.Pos = Parts[part]; result.Add(l.Item); }
            // those switched off keep their place, also in the file: behind the one that was before them
            for (bool more = true; more && off.Count > 0; )
            {
                more = false;
                foreach (var w in off.ToList())
                {
                    int at = w.After == "" ? -1 : result.FindIndex(x => x.Id == w.After && x.Pos == w.Pos);
                    if (at < 0 && w.After != "") continue;
                    if (at < 0) { int first = result.FindIndex(x => x.Pos == w.Pos); at = (first < 0 ? result.Count : first) - 1; }
                    result.Insert(at + 1, w); off.Remove(w); more = true;
                }
            }
            result.AddRange(off);
            return result;
        }
        set
        {
            EndEdit(false);
            held = null;
            lines.Clear();
            for (int i = 0; i < Parts.Length; i++)
            {
                lines.Add(new Line { Part = i });
                foreach (var w in value.Where(x => x.On && x.Pos == Parts[i])) lines.Add(new Line { Item = w });
            }
            lines.Add(new Line { Part = OffPart });
            foreach (var w in value.Where(x => !x.On)) if (w.After == null) w.After = Before(value, w);
            foreach (var w in value.Where(x => !x.On).OrderBy(x => Lang.X(x.Label), StringComparer.CurrentCultureIgnoreCase)) lines.Add(new Line { Item = w });
            Resized();
        }
    }

    static string Before(List<BarItem> all, BarItem w)
    {
        string id = "";
        foreach (var x in all) if (x == w) return id; else if (x.Pos == w.Pos) id = x.Id;
        return null;
    }

    int OffAt { get { return lines.FindIndex(l => l.Item == null && l.Part == OffPart); } }                 // the heading of the switched off ones

    // after the chosen widget, else at the end
    public void AddSpacer()
    {
        int n = 1;
        while (lines.Any(l => l.Item != null && l.Item.Id == "spacer" + n)) n++;
        int at = Math.Min(sel >= 0 && sel < lines.Count ? sel + 1 : lines.Count, OffAt);
        lines.Insert(at, new Line { Item = new BarItem { Id = "spacer" + n, Label = "Spacer", On = true, Size = 24 } });
        sel = at;
        Resized(); Tell(); Focus(); Reveal(sel);
    }

    void Resized() { Height = TopOf(lines.Count) + 1; sel = Math.Max(1, Math.Min(sel, lines.Count - 1)); var s = Parent == null ? null : Parent.Parent as Stack; if (s != null) s.Restack(); Invalidate(); }
    void Tell() { if (Changed != null) Changed(); }

    int TopOf(int index)
    {
        int y = 0;
        for (int i = 0; i < index && i < lines.Count; i++) y += lines[i].Item == null ? HeadH : RowH;
        return y;
    }

    int At(int y)
    {
        for (int i = 0, t = 0; i < lines.Count; i++) { int h = lines[i].Item == null ? HeadH : RowH; if (y >= t && y < t + h) return i; t += h; }
        return -1;
    }

    Rectangle Bounds(int i) { return new Rectangle(0, TopOf(i), Width, lines[i].Item == null ? HeadH : RowH); }
    Rectangle SwitchOf(int i) { var r = Bounds(i); return new Rectangle(r.Right - Theme.Px(48), r.Top + (r.Height - Theme.Px(22)) / 2, Theme.Px(40), Theme.Px(22)); }     // a spacer: its x
    Rectangle WidthOf(int i) { var r = Bounds(i); return new Rectangle(r.Right - Theme.Px(150), r.Top + (r.Height - Theme.Px(28)) / 2, Theme.Px(86), Theme.Px(28)); }

    void Reveal(int i)
    {
        var s = Parent == null ? null : Parent.Parent as Stack;
        if (s == null || i < 0 || i >= lines.Count) return;
        var r = Bounds(i);
        s.Show(this.Top + r.Top - (i == 1 ? HeadH : 0), this.Top + r.Bottom);
    }

    // ---------------------------------------------------------------- moving
    void Move(int from, int to)                                              // to: before which line, counted with it still there
    {
        if (from < 0 || lines[from].Item == null) return;
        to = Math.Max(1, to);                                                // below the first heading
        int off = OffAt;
        if (to > off) { if (from < off) Switch(from); return; }              // dropped among the switched off ones, which are in order of their names
        if (to == from || to == from + 1) return;
        var l = lines[from];
        lines.RemoveAt(from);
        if (to > from) to--;
        lines.Insert(to, l);
        l.Item.On = true;
        sel = to;
        Invalidate(); Tell();
    }

    // off: down to the switched off ones, and the row that follows is chosen. On: back to where it was, and that is where to look
    void Switch(int i)
    {
        var l = lines[i];
        var w = l.Item;
        if (w == null) return;
        held = null;
        if (w.Spacer) { lines.RemoveAt(i); Resized(); Tell(); return; }
        if (w.On)
        {
            int head = i;
            while (lines[head].Item != null) head--;
            w.Pos = Parts[lines[head].Part];
            w.After = head == i - 1 ? "" : lines[i - 1].Item.Id;
            w.On = false;
            lines.RemoveAt(i);
            string name = Lang.X(w.Label);
            int to = OffAt + 1;
            while (to < lines.Count && StringComparer.CurrentCultureIgnoreCase.Compare(Lang.X(lines[to].Item.Label), name) < 0) to++;
            lines.Insert(to, l);
            sel = i;
            if (lines[sel].Item == null) sel = sel > 1 && lines[sel - 1].Item != null ? sel - 1 : lines.FindIndex(sel, x => x.Item != null);
        }
        else
        {
            var order = Items;                                               // with it in its old place
            int at = order.IndexOf(w);
            w.On = true;
            lines.RemoveAt(i);
            var before = order.Take(at).LastOrDefault(x => x.On && x.Pos == w.Pos);
            int to = (before == null ? lines.FindIndex(x => x.Item == null && x.Part == Array.IndexOf(Parts, w.Pos)) : lines.FindIndex(x => x.Item == before)) + 1;
            lines.Insert(to, l);
            sel = to;
        }
        Invalidate(); Tell(); Reveal(sel);
    }

    void Hold(BarItem w) { held = w; Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { held = null; base.OnLostFocus(e); }

    // ---------------------------------------------------------------- a spacer's width
    void Edit(int i, string start)
    {
        EndEdit(true);
        if (i < 0 || lines[i].Item == null || !lines[i].Item.Spacer) return;
        sel = i;
        var w = lines[i].Item;
        var r = WidthOf(i);
        edit = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Fg, Font = Theme.Font(13), Text = start ?? w.Size.ToString(), MaxLength = 4, TextAlign = HorizontalAlignment.Right, Tag = w };
        edit.Bounds = new Rectangle(r.Left + Theme.Px(6), r.Top + Theme.Px(6), r.Width - Theme.Px(38), r.Height - Theme.Px(10));
        edit.KeyPress += (s, e) => { if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar)) e.Handled = true; };
        edit.LostFocus += delegate { EndEdit(true); };
        Controls.Add(edit);
        edit.Focus();
        if (start == null) edit.SelectAll(); else edit.SelectionStart = edit.Text.Length;
        Invalidate();
    }

    void EndEdit(bool keep)
    {
        if (edit == null) return;
        var box = edit; edit = null;                                         // first: removing it takes the focus from it
        var w = (BarItem)box.Tag;
        int v;
        if (keep && int.TryParse(box.Text, out v) && (v = Math.Min(MaxSpacer, v)) != w.Size) { w.Size = v; Tell(); }
        Controls.Remove(box);
        BeginInvoke((Action)box.Dispose);
        Invalidate();
    }

    // ---------------------------------------------------------------- mouse
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        EndEdit(true);
        Focus();
        held = null;
        int i = At(e.Y);
        if (e.Button != MouseButtons.Left || i < 0 || lines[i].Item == null) return;
        sel = i; Invalidate();
        if (SwitchOf(i).Contains(e.Location)) { Switch(i); return; }
        if (lines[i].Item.Spacer && WidthOf(i).Contains(e.Location)) { Edit(i, null); return; }
        grab = i; down = e.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int i = At(e.Y);
        if (grab < 0)
        {
            if (i != hot) { hot = i; Invalidate(); }
            bool button = i >= 0 && lines[i].Item != null && (SwitchOf(i).Contains(e.Location) || lines[i].Item.Spacer && WidthOf(i).Contains(e.Location));
            Cursor = i < 0 || lines[i].Item == null ? Cursors.Default : button ? Cursors.Hand : Cursors.SizeNS;
            return;
        }
        if (!dragging && Math.Abs(e.Y - down.Y) < Theme.Px(5)) return;
        dragging = true;
        int y = Math.Max(0, Math.Min(Height - 1, e.Y));
        i = At(y);
        int to = i < 0 ? lines.Count : y > Bounds(i).Top + Bounds(i).Height / 2 ? i + 1 : i;
        drop = Math.Max(1, to);
        if (drop > OffAt || i == OffAt) drop = grab > OffAt ? -1 : OffAt + 1;       // the whole section takes it, with its heading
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
        if (moved && to >= 0) Move(from, to);
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (dragging && !Capture) { grab = drop = -1; dragging = false; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { hot = -1; base.OnMouseLeave(e); }

    // ---------------------------------------------------------------- keys: before the window's own (KeyNav)
    protected override bool ProcessCmdKey(ref Message msg, Keys key) { return ProcessOwn(ref msg, key) || base.ProcessCmdKey(ref msg, key); }
    protected override bool ProcessOwn(ref Message msg, Keys key)
    {
        if (edit != null)
        {
            if (key == Keys.Enter || key == Keys.Escape) { EndEdit(key == Keys.Enter); Focus(); return true; }
            return false;
        }
        if (dragging && key == Keys.Escape) { grab = drop = -1; dragging = false; Invalidate(); return true; }
        bool item = sel >= 0 && sel < lines.Count && lines[sel].Item != null;
        if (held != null && item)
        {
            if (key == Keys.Up) { if (sel > 1) Move(sel, sel - 1); Reveal(sel); return true; }
            if (key == Keys.Down) { if (sel < OffAt - 1) Move(sel, sel + 2); Reveal(sel); return true; }
            if (key == Keys.Enter || key == Keys.Space) { Hold(null); return true; }
            if (key == Keys.Escape) { Switch(sel); return true; }
            Hold(null);
        }
        if (key == Keys.Up || key == Keys.Down)
        {
            int d = key == Keys.Up ? -1 : 1, i = sel + d;
            while (i >= 0 && i < lines.Count && lines[i].Item == null) i += d;
            if (i < 0 || i >= lines.Count) return false;    // to the control above or below
            sel = i; Reveal(i); Invalidate(); return true;
        }
        if (key == Keys.PageUp || key == Keys.PageDown || key == Keys.Home || key == Keys.End)
        {
            var s = KeyNav.StackOf(this);
            int rows = s == null ? 8 : Math.Max(1, s.Height / RowH - 1), i = Math.Max(1, Math.Min(lines.Count - 1, key == Keys.Home ? 1 : key == Keys.End ? lines.Count - 1 : key == Keys.PageUp ? sel - rows : sel + rows));
            if (i == sel) return false;
            int d = i < sel ? -1 : 1;
            while (i > 0 && i < lines.Count && lines[i].Item == null) i += d;            // not on a heading
            if (i < 1 || i >= lines.Count) return true;
            sel = i; Reveal(i); Invalidate(); return true;
        }
        if (key == (Keys.Control | Keys.Up) && item) { if (sel > 1 && sel < OffAt) Move(sel, sel - 1); Reveal(sel); return true; }
        if (key == (Keys.Control | Keys.Down) && item) { if (sel < OffAt - 1) Move(sel, sel + 2); Reveal(sel); return true; }
        if ((key == Keys.Space || key == Keys.Enter) && item && !lines[sel].Item.Spacer)
        {
            var w = lines[sel].Item;
            Switch(sel);
            if (w.On) Hold(w);
            return true;
        }
        if (key == Keys.Enter && item) { Edit(sel, null); return true; }
        if (key == Keys.Delete && item && lines[sel].Item.Spacer) { Switch(sel); return true; }
        return false;
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (char.IsDigit(e.KeyChar) && sel >= 0 && lines[sel].Item != null && lines[sel].Item.Spacer) { Edit(sel, e.KeyChar.ToString()); e.Handled = true; }
    }

    // ---------------------------------------------------------------- drawing
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        using (var bold = Theme.Bold(13)) using (var name = Theme.Font(14)) using (var small = Theme.Font(12))
        {
            for (int i = 0; i < lines.Count; i++)
            {
                var r = Bounds(i);
                if (!e.ClipRectangle.IntersectsWith(r)) continue;
                var w = lines[i].Item;
                if (w == null)
                {
                    Theme.Text(g, PartNames[lines[i].Part], bold, new Rectangle(Theme.Px(4), r.Top + Theme.Px(10), r.Width, Theme.Px(20)), Theme.Sub, TextFormatFlags.Left);
                    if (i + 1 >= lines.Count || lines[i + 1].Item == null) Theme.Text(g, "nothing here", small, new Rectangle(Theme.Px(24) + TextRenderer.MeasureText(Lang.X(PartNames[lines[i].Part]), bold).Width, r.Top + Theme.Px(11), r.Width, Theme.Px(20)), Theme.Muted, TextFormatFlags.Left);
                    continue;
                }
                bool chosen = i == sel && Focused, moving = dragging && i == grab, inHand = w == held;
                if (chosen || moving || i == hot) using (var b = new SolidBrush(chosen || moving ? Theme.Line : Theme.Panel)) g.FillRectangle(b, r);
                Color text = moving ? Theme.Muted : w.On ? Theme.Fg : Theme.Muted;
                using (var b = new SolidBrush(i == hot || chosen ? Theme.Sub : Theme.Line))                                      // the grip
                    for (int gy = 0; gy < 3; gy++) for (int gx = 0; gx < 2; gx++) g.FillRectangle(b, Theme.Px(8) + gx * Theme.Px(5), r.Top + r.Height / 2 - Theme.Px(6) + gy * Theme.Px(5), Theme.Px(2), Theme.Px(2));
                int left = Theme.Px(30), room = (w.Spacer ? WidthOf(i).Left : SwitchOf(i).Left) - left - Theme.Px(12);
                if (w.Hint == null) Theme.Text(g, w.Label, name, new Rectangle(left, r.Top, room, r.Height), text, TextFormatFlags.VerticalCenter);
                else
                {
                    Theme.Text(g, w.Label, name, new Rectangle(left, r.Top + Theme.Px(9), room, Theme.Px(20)), text, TextFormatFlags.Left);
                    Theme.Text(g, inHand ? "Up / Down moves it, Enter puts it down, Esc switches it off again" : w.Hint, small, new Rectangle(left, r.Top + Theme.Px(30), room, Theme.Px(16)), inHand ? Theme.Accent : Theme.Muted, TextFormatFlags.Left);
                }
                var s = SwitchOf(i);
                if (w.Spacer)
                {
                    var box = WidthOf(i);
                    using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, box);
                    using (var p = new Pen(edit != null && edit.Tag == w ? Theme.Accent : Theme.Line)) g.DrawRectangle(p, box.X, box.Y, box.Width - 1, box.Height - 1);
                    if (edit == null || edit.Tag != w) Theme.Text(g, w.Size.ToString(), small, new Rectangle(box.X, box.Y, box.Width - Theme.Px(30), box.Height), Theme.Fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
                    Theme.Text(g, "px", small, new Rectangle(box.Right - Theme.Px(26), box.Y, Theme.Px(22), box.Height), Theme.Muted, TextFormatFlags.VerticalCenter);
                    Theme.Text(g, "\u2715", small, s, Theme.Sub, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                }
                else
                {
                    using (var b = new SolidBrush(w.On ? Theme.Accent : Theme.Line)) g.FillRectangle(b, s);
                    int pad = Theme.Px(3), k = s.Height - pad * 2;
                    using (var b = new SolidBrush(w.On ? Theme.AccentText : Theme.Sub)) g.FillRectangle(b, w.On ? s.Right - pad - k : s.Left + pad, s.Top + pad, k, k);
                }
                if (chosen) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, r.Left, r.Top, Theme.Px(3), r.Height);
                if (inHand) using (var p = new Pen(Theme.Accent)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 2);
                using (var p = new Pen(Theme.Panel)) g.DrawLine(p, 0, r.Bottom - 1, r.Right, r.Bottom - 1);
            }
            if (dragging && drop >= 0) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, Math.Min(Height - Theme.Px(3), TopOf(drop) - Theme.Px(1)), Width, Theme.Px(3));
        }
    }
}
