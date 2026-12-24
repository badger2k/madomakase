// Picker: a choice from a longer list, as a field that opens the list below it. Typing searches; with Other any text that is
// typed can be taken as it is. Keys: Enter or Space opens, Up / Down choose, Enter takes it, Esc closes.
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

sealed class Option { public string Id, Name, Hint; }

sealed class Picker : Ctl
{
    public List<Option> Options = new List<Option>();
    public bool Other;                                                       // text that is not in the list is fine too
    public string Hint = "Search";
    string value = "";
    DateTime closed;
    public event Action<string> Changed;

    public Picker(int width) { Size = new Size(width, Theme.Px(28)); Focusable(); Cursor = Cursors.Hand; }
    public string Value { get { return value; } set { this.value = value ?? ""; Invalidate(); } }
    string Shown { get { var o = Options.FirstOrDefault(x => x.Id == value); return o != null ? o.Name : value; } }

    protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); Open(); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { Open(); e.Handled = true; } }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    void Open()
    {
        if (!Enabled || Options.Count == 0 && !Other || (DateTime.UtcNow - closed).TotalMilliseconds < 200) return;      // the click that closed it
        var f = new PickList(this);
        f.FormClosed += delegate { closed = DateTime.UtcNow; if (!IsDisposed) BeginInvoke((Action)delegate { if (!IsDisposed) Focus(); }); };
        f.Show(FindForm());
    }

    internal void Take(string id) { if (id == value) return; Value = id; if (Changed != null) Changed(id); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, r);
        using (var p = new Pen(Focused || Hot ? Theme.Sub : Theme.Line)) g.DrawRectangle(p, r);
        using (var f = Theme.Font(13)) Theme.Text(g, Shown, f, new Rectangle(Theme.Px(10), 0, Width - Theme.Px(36), Height), Enabled ? Theme.Fg : Theme.Muted, TextFormatFlags.VerticalCenter);
        int x = Width - Theme.Px(16), y = Height / 2 - Theme.Px(1), c = Theme.Px(4);
        using (var p = new Pen(Enabled ? Theme.Sub : Theme.Line, Math.Max(1f, 1.3f * Theme.S))) { g.DrawLine(p, x - c, y - c / 2, x, y + c / 2); g.DrawLine(p, x, y + c / 2, x + c, y - c / 2); }
        FocusRing(g, ClientRectangle);
    }

    sealed class PickList : Form
    {
        readonly Picker owner;
        readonly ItemList list;
        readonly Input search;
        List<Option> shown;

        public PickList(Picker owner)
        {
            this.owner = owner;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = Theme.Accent; Padding = new Padding(1); AutoScaleMode = AutoScaleMode.None; Text = "Madomakase Picker";
            bool typing = owner.Other || owner.Options.Count > 8;
            int rows = Math.Max(1, Math.Min(9, owner.Options.Count));
            int row = Theme.Px(owner.Options.Any(o => !string.IsNullOrEmpty(o.Hint)) ? 40 : 30), top = typing ? Theme.Px(34) : 0;
            Size = new Size(Math.Max(owner.Width, Theme.Px(300)), top + rows * row + 2);
            var at = owner.PointToScreen(new Point(owner.Width - Width, owner.Height + Theme.Px(3)));
            var area = Screen.FromControl(owner).WorkingArea;
            if (at.Y + Height > area.Bottom) at.Y = owner.PointToScreen(Point.Empty).Y - Height - Theme.Px(3);
            Location = new Point(Math.Max(area.Left, at.X), Math.Max(area.Top, at.Y));
            list = new ItemList { Dock = DockStyle.Fill, RowHeight = row, BackColor = Theme.Panel, LeaveAtEdges = false, Empty = "Enter takes what you typed" };
            list.DrawItem = (g, i, r, sel) =>
            {
                var o = shown[i];
                bool two = !string.IsNullOrEmpty(o.Hint);
                using (var f = Theme.Font(13)) Theme.Text(g, o.Name, f, new Rectangle(r.Left + Theme.Px(12), r.Top + (two ? Theme.Px(3) : 0), r.Width - Theme.Px(20), two ? Theme.Px(19) : r.Height), o.Id == owner.value ? Theme.Accent : Theme.Fg, two ? TextFormatFlags.Left : TextFormatFlags.VerticalCenter);
                if (two) using (var f = Theme.Font(11)) Theme.Text(g, o.Hint, f, new Rectangle(r.Left + Theme.Px(12), r.Top + Theme.Px(21), r.Width - Theme.Px(20), Theme.Px(16)), Theme.Muted, TextFormatFlags.Left);
            };
            list.ItemClicked += (i, e) => Done(shown[i].Id);
            list.Activated += i => Done(shown[i].Id);
            Controls.Add(list);
            if (typing)
            {
                search = new Input(Width, false) { Dock = DockStyle.Top, Height = top };
                search.Box.TextChanged += delegate { Filter(); };
                Controls.Add(search);
            }
            Filter();
            list.Selected = Math.Max(0, shown.FindIndex(o => o.Id == owner.value));
            Deactivate += delegate { if (!Disposing && !IsDisposed) BeginInvoke((Action)Close); };
            Shown += delegate { if (search != null) search.Box.Focus(); else list.Focus(); };
        }

        void Filter()
        {
            string t = search == null ? "" : search.Text.Trim();
            shown = owner.Options.Where(o => t == "" || (o.Name + " " + o.Id).IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            list.Reset(shown.Count);
            list.Selected = shown.Count > 0 ? 0 : -1;
        }

        void Done(string id) { Close(); owner.Take(id); }

        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            if (key == Keys.Escape) { Close(); return true; }
            if (key == Keys.Enter)
            {
                string t = search == null ? "" : search.Text.Trim();
                if (list.Selected >= 0 && list.Selected < shown.Count) Done(shown[list.Selected].Id);
                else if (owner.Other && t != "") Done(t);
                return true;
            }
            if ((key == Keys.Up || key == Keys.Down) && !list.Focused) { list.Selected = Math.Max(0, Math.Min(shown.Count - 1, list.Selected + (key == Keys.Up ? -1 : 1))); return true; }
            return base.ProcessCmdKey(ref msg, key);
        }
    }
}
