// DockApps: the app menu of the dock (Settings > Dock > App menu): all programs of the Start menu from A to Z, above its button,
// as a list or as a grid of icons (the button beside the field, Ctrl+G). One types right away, and only what fits is left;
// madomakase's settings, the files and the power menu are beside the field. Programs can
// be pinned: they stand above all others.
//
// It looks as what the search field finds (FlowDock.cs): the colours and the font of the desktop, the corners of the windows, the field
// at the bottom next to the dock. It draws all of itself, as the dock does, so that any corner is clean. Always on top.
// The programs are asked for when the mouse comes to the button, or when it opens; nothing runs while it is closed.
// Part of Dock, on the UI thread. Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

static partial class Dock
{
    public const string AppsTitle = "Madomakase Apps";                            // LauncherFocus.cs knows it
    const string StartKey = "start";                                                // the key of its button among the cells
    const int ListIcon = 22, GridIcon = 36;
    static string appMenu = "icons";
    static bool grid;                                                            // or a list
    static List<DockConfig.Item> menuPins = new List<DockConfig.Item>();
    static AppMenu apps;                                                         // the open one
    static List<DockConfig.Item> programs;
    static int programsAt;
    static bool looking;

    // the Windows key alone, in Windows Mode. Called by the keyboard hook: nothing but a message
    static readonly Action WinAlone = delegate { var u = ui; if (u != null) u.Post(delegate { Safe(Apps); }, null); };

    // --apps, a shortcut (LayoutToast.cs hands it on): on the monitor with the mouse, or the only one that has a dock
    public static void Apps()
    {
        if (!on || appMenu == "off") { LayoutToast.Tell(Lang.X("App menu"), Lang.X(on ? "It is switched off: Settings > Dock" : "It is a part of the dock, and that is off: Settings > Dock")); return; }
        if (strips.Count == 0) Safe(Look);
        POINT p;
        GetCursorPos(out p);
        var s = strips.FirstOrDefault(x => x.M.Contains(p.X, p.Y)) ?? strips.FirstOrDefault();
        if (s != null) Safe(delegate { ToggleApps(s); });
    }

    static void ToggleApps(Strip s)
    {
        HideTip();
        var was = apps;
        if (was != null) was.Close();
        if (was != null && was.Of == s) return;
        Take(s);
        Look();
        Programs();
        apps = new AppMenu(s);
        apps.Open();
        s.Draw();
    }

    // Asked for anew when that is some minutes ago: something may have been installed
    static void Programs()
    {
        if (looking || programs != null && unchecked(Environment.TickCount - programsAt) < 180000) return;
        looking = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            var found = DockConfig.Programs();
            ui.Post(delegate
            {
                looking = false;
                programsAt = Environment.TickCount;
                bool same = programs != null && found.Select(x => x.Target + x.Name).SequenceEqual(programs.Select(x => x.Target + x.Name));
                programs = found;
                if (!same && apps != null) apps.Rows(true);
            }, null);
        });
    }

    static string Plain(string s)                                                // without accents: A with dots belongs to A
    {
        var b = new StringBuilder();
        foreach (char c in s.Normalize(NormalizationForm.FormD)) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c);
        return b.ToString().ToUpperInvariant();
    }

    // 0: it begins with that; 1: one of its words does; 2: the first letters of its words; 3: somewhere in it; -1: not in it
    static int Fits(string name, string typed)
    {
        string n = Plain(name), t = Plain(typed);
        if (n.StartsWith(t, StringComparison.Ordinal)) return 0;
        var words = n.Split(new[] { ' ', '-', '.', '(', '_', '+' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Any(w => w.StartsWith(t, StringComparison.Ordinal))) return 1;
        if (new string(words.Select(w => w[0]).ToArray()).StartsWith(t, StringComparison.Ordinal)) return 2;
        if (n.IndexOf(t, StringComparison.Ordinal) >= 0) return 3;
        var parts = t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 1 && parts.All(p => words.Any(w => w.StartsWith(p, StringComparison.Ordinal))) ? 1 : -1;
    }

    sealed class AppMenu : Form
    {
        sealed class Line { public string Letter; public DockConfig.Item App; public int X, Y, Wide, High; public bool Pin; }
        sealed class Tool { public string Sign, Name; public Action Do; public Rectangle At; public bool Stay; }           // Stay: the menu stays open

        public readonly Strip Of;
        readonly List<Tool> tools = new List<Tool>();
        readonly int most, foot, foot0;                                          // foot: with the field; foot0: the room around it
        int width;
        List<Line> lines = new List<Line>();
        string typed = "";
        int sel = -1, tool = -1, scroll, all, tall;                              // the marked line, or button; all: the height of all lines
        int drag = -1;                                                           // the scroll bar, where it was taken
        Point mouse = new Point(int.MinValue, 0), at;
        Rectangle field;
        bool asking, closed;
        double phase;
        Timer comes;

        public AppMenu(Strip s)
        {
            Of = s;
            Text = AppsTitle; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            foot0 = Px(8); foot = Px(38) + 2 * foot0;
            int bar = 0;
            try { var l = Json.ReadFile(HelperSettings.LayoutFile); if (!BarConfig.Bottom(l)) bar = Px(BarConfig.Height(l)); } catch { }
            most = Math.Max(Px(200), Math.Min(Px(600), s.Edge - Px(8) - s.M.Top - bar - Px(8)));
            string helper = Path.GetDirectoryName(HelperSettings.FilePath);
            Action<string, string, string, string> add = (sign, name, file, with) => tools.Add(new Tool { Sign = sign, Name = Keybinds.Title(name), Do = delegate { using (Process.Start(new ProcessStartInfo(file, with) { UseShellExecute = false })) { } } });
            tools.Add(new Tool { Stay = true, Do = Turn });
            add("\uEC50", "File explorer", Trusted.Explorer, "");
            add("\uE713", "Settings", Path.Combine(helper, "MadomakaseSettings.exe"), "");
            add("\uE7E8", "Power menu", Path.Combine(helper, "MadomakaseSettings.exe"), "--panel power");
            Rows();
        }

        int Px(double v) { return Of.Px(v); }
        int Corner { get { return Math.Min(Px(radius), Px(16)); } }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW; return c; } }

        public void Open()
        {
            phase = HelperSettings.Moves ? 0.15 : 1;
            var h = Handle;
            Paint2();
            Show();
            SetForegroundWindow(h);
            // by a shortcut: Windows gives the keyboard only to the program that got the last key
            if (GetForegroundWindow() != h) { WinKeyMask.TapMaskKey(); SetForegroundWindow(h); }
            if (phase >= 1) return;
            comes = new Timer { Interval = 15 };
            comes.Tick += delegate { phase = Math.Min(1, phase + 0.17); if (phase >= 1) comes.Stop(); Place(); };
            comes.Start();
        }

        // list or grid
        void Turn()
        {
            var s = HelperSettings.Load();
            DockConfig.Set(s, "menu_view", grid ? "list" : "grid");
            HelperSettings.Save(s);
            LoadSettings();
        }

        // ------------------------------------------------------------ the lines; in the grid, each program is a cell of one
        // stay: something else changed than what is typed; then the marked one stays marked, and the place, too
        public void Rows(bool stay = false)
        {
            var marked = stay && sel >= 0 ? lines[sel] : null;
            int place = stay ? scroll : 0;
            var now = new List<Line>();
            tools[0].Sign = grid ? "\uEA37" : "\uF0E2"; tools[0].Name = Lang.X(grid ? "Show as a list" : "Show as a grid");
            int cell = Px(108), side = Px(6) + Px(12);
            width = Math.Min(grid ? 5 * cell + side : Px(380), Of.M.Width - Px(16));
            int y = 0, across = Math.Max(1, (width - side) / cell), used = 0;
            Action full = () => { if (used > 0) { used = 0; y += Px(92); } };
            Action<string, DockConfig.Item> add = (letter, app) =>
            {
                if (app == null || !grid) { full(); var l = new Line { Letter = letter, App = app, Y = y, Wide = width, High = Px(app == null ? 26 : 36) }; now.Add(l); y += l.High; return; }
                now.Add(new Line { App = app, X = Px(6) + used * cell, Y = y, Wide = cell, High = Px(92) });
                if (++used == across) full();
            };
            var found = programs ?? new List<DockConfig.Item>();
            if (typed.Trim() != "")
                foreach (var x in found.Select(p => new { p, fit = Fits(p.Name, typed.Trim()) }).Where(x => x.fit >= 0).OrderBy(x => x.fit).ThenBy(x => Pinned(x.p) ? 0 : 1).Take(60)) add(null, x.p);
            else
            {
                // one that is not installed any more is not shown, but stays pinned: it may come back
                var up = menuPins.Where(p => programs == null || programs.Any(x => DockConfig.Same(x, p))).ToList();
                if (up.Count > 0) add(Lang.X("Pinned"), null);
                foreach (var p in up) { add(null, p); now[now.Count - 1].Pin = true; }
                string last = null;
                if (grid && found.Count > 0) add(Lang.X("All programs"), null);                      // a line for each letter would leave most of it empty
                foreach (var x in found.Select(p => { string n = Plain(p.Name.Trim()); return new { p, letter = n != "" && char.IsLetter(n[0]) ? n.Substring(0, 1) : "#" }; }).OrderBy(x => x.letter == "#" ? "" : x.letter, StringComparer.Ordinal))
                {
                    if (x.letter != last && !grid) add(last = x.letter, null);
                    add(null, x.p);
                }
            }
            if (now.Count == 0 || programs == null) add(Lang.X(programs == null ? "One moment..." : "Nothing found"), null);
            full();
            lines = now;
            all = y;
            sel = typed.Trim() == "" ? -1 : lines.FindIndex(l => l.App != null);
            if (marked != null)
            {
                sel = lines.FindIndex(l => l.App != null && l.Pin == marked.Pin && DockConfig.Same(l.App, marked.App));
                if (sel < 0) sel = lines.FindIndex(l => l.App != null && DockConfig.Same(l.App, marked.App));
            }
            tool = -1;
            // as high as what is in it, and it stands on the dock
            tall = Math.Min(most, all + 2 * Px(6) + foot);
            Scroll(place);
            if (IsHandleCreated) Paint2();
        }

        static bool Pinned(DockConfig.Item app) { return menuPins.Any(p => DockConfig.Same(p, app)); }

        void Pin(DockConfig.Item app)
        {
            bool was = Pinned(app);
            ChangePins(all => { all.RemoveAll(p => DockConfig.Same(p, app)); if (!was) all.Add(app); });
        }

        // among those that are seen
        void MovePin(int i, int by)
        {
            if (i < 0 || !lines[i].Pin || i + by < 0 || i + by >= lines.Count || !lines[i + by].Pin) return;
            DockConfig.Item app = lines[i].App, other = lines[i + by].App;
            ChangePins(all => { int a = all.FindIndex(p => DockConfig.Same(p, app)), b = all.FindIndex(p => DockConfig.Same(p, other)); if (a < 0 || b < 0) return; var x = all[a]; all[a] = all[b]; all[b] = x; });
            Reveal(); Paint2();
        }

        void ChangePins(Action<List<DockConfig.Item>> what)
        {
            var s = HelperSettings.Load();
            var all = DockConfig.Pins(s);
            what(all);
            DockConfig.SetPins(s, all);
            HelperSettings.Save(s);
            LoadSettings();
        }

        int Room { get { return tall - foot - 2 * Px(6); } }                     // of the lines
        new void Scroll(int to) { scroll = Math.Max(0, Math.Min(all - Room, to)); }
        void Reveal() { if (sel < 0) return; var l = lines[sel]; var head = lines.Take(sel).LastOrDefault(x => x.App == null); int from = head != null && head.Y + head.High == l.Y ? head.Y : l.Y; if (from < scroll) Scroll(from); else if (l.Y + l.High > scroll + Room) Scroll(l.Y + l.High - Room); }

        void Step(int by, bool page)
        {
            tool = -1;
            int n = lines.Count, i = sel;
            if (page) { int y = (sel < 0 ? scroll : lines[sel].Y) + by * Room; i = by > 0 ? lines.FindLastIndex(l => l.App != null && l.Y <= y) : lines.FindIndex(l => l.App != null && l.Y >= y); }
            else
            {
                if (i < 0 && by < 0) i = n;
                for (int k = 0; k < n; k++) { i = (i + by + n) % n; if (i >= 0 && lines[i].App != null) break; }
            }
            if (i >= 0 && i < n && lines[i].App != null) sel = i;
            Reveal(); Paint2();
        }

        // up and down in the grid: to the next row, as near as it gets
        void StepRow(int by)
        {
            if (!grid || sel < 0) { Step(by, false); return; }
            tool = -1;
            var from = lines[sel];
            var rows = lines.Where(l => l.App != null).GroupBy(l => l.Y).OrderBy(g => g.Key).ToList();
            var to = rows[(rows.FindIndex(g => g.Key == from.Y) + by + rows.Count) % rows.Count];
            sel = lines.IndexOf(to.OrderBy(l => Math.Abs(l.X - from.X)).First());
            Reveal(); Paint2();
        }

        // left and right: among the buttons, else in the grid
        void Side(int by)
        {
            if (tool >= 0) { tool = (tool + by + tools.Count) % tools.Count; Paint2(); }
            else if (grid) Step(by, false);
        }

        // ------------------------------------------------------------ keys
        protected override bool ProcessCmdKey(ref Message msg, Keys key)
        {
            switch (key)
            {
                case Keys.Escape: Close(); return true;
                case Keys.Down: StepRow(1); return true;
                case Keys.Up: StepRow(-1); return true;
                case Keys.PageDown: Step(1, true); return true;
                case Keys.PageUp: Step(-1, true); return true;
                case Keys.Home: sel = -1; Step(1, false); return true;
                case Keys.End: sel = -1; Step(-1, false); return true;
                case Keys.Tab: tool = tool + 1 < tools.Count ? tool + 1 : -1; Paint2(); return true;
                case Keys.Tab | Keys.Shift: tool = tool < 0 ? tools.Count - 1 : tool - 1; Paint2(); return true;
                case Keys.Left: Side(-1); return true;
                case Keys.Right: Side(1); return true;
                case Keys.G | Keys.Control: Turn(); return true;
                case Keys.Enter: if (tool >= 0) Use(tools[tool]); else if (sel >= 0) Run(lines[sel].App); return true;
                case Keys.P | Keys.Control: if (sel >= 0) Pin(lines[sel].App); return true;
                case Keys.Up | Keys.Control: case Keys.Left | Keys.Control: MovePin(sel, -1); return true;
                case Keys.Down | Keys.Control: case Keys.Right | Keys.Control: MovePin(sel, 1); return true;
                case Keys.Apps: case Keys.F10 | Keys.Shift: if (sel >= 0) Ask(sel, false); return true;
                case Keys.Back: if (typed != "") { typed = typed.Substring(0, typed.Length - 1); Rows(); } return true;
                case Keys.Back | Keys.Control: case Keys.Delete: if (typed != "") { typed = ""; Rows(); } return true;
                case Keys.V | Keys.Control: case Keys.Insert | Keys.Shift:
                    string t = "";
                    try { t = Clipboard.GetText(); } catch (System.Runtime.InteropServices.ExternalException) { }           // another program has it open
                    Type(t.Split('\r', '\n')[0]);
                    return true;
            }
            return base.ProcessCmdKey(ref msg, key);
        }

        protected override void OnKeyPress(KeyPressEventArgs e) { base.OnKeyPress(e); if (!char.IsControl(e.KeyChar)) Type(e.KeyChar.ToString()); e.Handled = true; }

        void Type(string t)
        {
            t = new string(t.Where(c => !char.IsControl(c)).ToArray());
            if (t == "" || typed.Length + t.Length > 60 || typed == "" && t.Trim() == "") return;
            typed += t;
            Rows();
        }

        // ------------------------------------------------------------ the mouse
        int LineAt(Point p) { int y = p.Y - Px(6); if (p.X < 0 || p.X >= width || y < 0 || y >= Room) return -1; int i = lines.FindIndex(l => y + scroll >= l.Y && y + scroll < l.Y + l.High && p.X >= l.X && p.X < l.X + l.Wide); return i >= 0 && lines[i].App != null ? i : -1; }
        int ToolAt(Point p) { return tools.FindIndex(t => t.At.Contains(p)); }
        Rectangle Bar { get { if (all <= Room) return Rectangle.Empty; int h = Math.Max(Px(24), Room * Room / all); return new Rectangle(width - Px(7), Px(6) + (int)((long)(Room - h) * scroll / (all - Room)), Px(3), h); } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            // Windows says so also when only the window came to lie under it: then the keys keep what they marked
            var here = PointToScreen(e.Location);
            if (mouse.X == int.MinValue) { mouse = here; return; }
            if (here == mouse) return;
            mouse = here;
            if (drag >= 0) { var b = Bar; Scroll((int)((long)(e.Y - drag - Px(6)) * (all - Room) / Math.Max(1, Room - b.Height))); Paint2(); return; }
            int i = LineAt(e.Location), t = ToolAt(e.Location);
            if (i == sel && t == tool || i < 0 && t < 0 && tool < 0) return;
            if (i >= 0) sel = i;
            tool = t;
            Paint2();
            Tip();
        }

        void Tip()
        {
            if (tool < 0) { HideTip(); return; }
            var r = tools[tool].At;
            ShowTip(Of, tools[tool].Name, at.X + r.Left + r.Width / 2, at.Y + tall - foot - Px(2));
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (tool >= 0 && !closed) { tool = -1; HideTip(); Paint2(); } }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Scroll(scroll - e.Delta * Px(108) / 120);
            int i = LineAt(PointToClient(Cursor.Position));
            if (i >= 0) sel = i;
            Paint2();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var b = Bar;
            if (e.Button == MouseButtons.Left && !b.IsEmpty && e.X >= width - Px(12) && e.Y < tall - foot) { drag = b.Contains(b.X, e.Y) ? e.Y - b.Y : b.Height / 2; mouse = Point.Empty; OnMouseMove(e); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (drag >= 0) { drag = -1; return; }
            int i = LineAt(e.Location), t = ToolAt(e.Location);
            if (e.Button == MouseButtons.Left && t >= 0) Use(tools[t]);
            else if (e.Button == MouseButtons.Left && i >= 0) Run(lines[i].App);
            else if (e.Button == MouseButtons.Right && i >= 0) { sel = i; tool = -1; Paint2(); Ask(i, true); }
        }

        // ------------------------------------------------------------ what it does
        void Run(DockConfig.Item app) { Close(); OpenItem(app); }
        void Use(Tool t) { if (t.Stay) HideTip(); else Close(); Safe(t.Do); }

        void Ask(int i, bool byMouse)
        {
            var app = lines[i].App;
            HideTip();
            var list = new List<DockMenu.Entry> { new DockMenu.Entry { Text = app.Name }, new DockMenu.Entry(), new DockMenu.Entry { Text = Lang.X("Open"), Do = () => Run(app) } };
            list.Add(new DockMenu.Entry { Text = Lang.X(Pinned(app) ? "Unpin" : "Pin to the app menu"), Do = () => Pin(app) });
            if (lines[i].Pin && i > 0 && lines[i - 1].Pin) list.Add(new DockMenu.Entry { Text = Lang.X(grid ? "Move left" : "Move up"), Do = () => MovePin(i, -1) });
            if (lines[i].Pin && i + 1 < lines.Count && lines[i + 1].Pin) list.Add(new DockMenu.Entry { Text = Lang.X(grid ? "Move right" : "Move down"), Do = () => MovePin(i, 1) });
            bool kept = pins.Any(p => DockConfig.Same(p, app));
            list.Add(new DockMenu.Entry { Text = Lang.X(kept ? "Take out of the dock" : "Keep in the dock"), Do = () => Change(items => { items.RemoveAll(p => DockConfig.Same(p, app)); if (!kept) items.Add(app); }) });
            var m = new DockMenu(list, Of.Scale, back, line, dim, text, accent);
            var p0 = byMouse ? Cursor.Position : new Point(at.X + lines[i].X + Px(46), at.Y + Px(6) + lines[i].Y - scroll + lines[i].High);
            m.Location = new Point(Math.Max(Of.M.Left, Math.Min(Of.M.Right - m.Width, p0.X)), Math.Max(Of.M.Top, Math.Min(Of.M.Bottom - m.Height, p0.Y)));
            asking = true;
            menu = m;
            m.FormClosed += delegate
            {
                asking = false;
                if (menu == m) menu = null;
                if (closed) return;
                if (m.Chosen || m.Asked) SetForegroundWindow(Handle);
                else if (GetForegroundWindow() != Handle) Close();
            };
            m.Show();
            SetForegroundWindow(m.Handle);
        }

        // something else was clicked, or Win+Space
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); if (!asking && !closed && !IsDisposed && !Disposing && Visible) BeginInvoke((Action)delegate { if (!closed && !asking && GetForegroundWindow() != Handle) Close(); }); }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closed = true;
            base.OnFormClosed(e);
            if (comes != null) comes.Dispose();
            HideTip();
            if (apps == this) apps = null;
            Soon(120);
            Dispose();
        }

        // ------------------------------------------------------------ drawing
        // as FlowDock's panel: over its button, or at the side where that is at the edge
        void Place()
        {
            int x = Of.StartAtSide ? Math.Max(Of.M.Left + Px(8), Of.Box.Left) : Of.Box.Left + Of.StartAt.Left + Of.StartAt.Width / 2 - width / 2;
            double done = 1 - (1 - phase) * (1 - phase);
            at = new Point(Math.Max(Of.M.Left + Px(8), Math.Min(Of.M.Right - Px(8) - width, x)), Of.Edge - Px(8) - tall);
            POINT to = new POINT { X = at.X, Y = at.Y + (int)Math.Round((1 - done) * Px(14)) };
            var blend = new BLEND { Alpha = (byte)Math.Round(255 * done), Format = 1 };
            var area = new SIZE { W = width, H = tall };
            var from = new POINT();
            if (picture == IntPtr.Zero) return;
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero), old = SelectObject(dc, picture);
            UpdateLayeredWindow(Handle, IntPtr.Zero, ref to, ref area, dc, ref from, 0, ref blend, 2);
            SelectObject(dc, old); DeleteDC(dc);
        }

        IntPtr picture;
        protected override void Dispose(bool disposing) { if (picture != IntPtr.Zero) { DeleteObject(picture); picture = IntPtr.Zero; } base.Dispose(disposing); }

        // icons came
        public void Again() { if (!closed) Paint2(); }

        void Paint2()
        {
            if (closed) return;
            using (var b = new Bitmap(width, tall, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(b)) Draw(g);
                if (picture != IntPtr.Zero) DeleteObject(picture);
                picture = b.GetHbitmap(Color.FromArgb(0));
            }
            Place();
        }

        void Draw(Graphics g)
        {
            Panel(g, new Rectangle(0, 0, width, tall), Corner, Px(1));
            int top = Px(6), icon = Px(grid ? GridIcon : ListIcon), bottom = tall - foot;
            g.SetClip(new Rectangle(Px(1), top, width - 2 * Px(1), Room));
            foreach (var l in lines)
            {
                int y = top + l.Y - scroll;
                if (y + l.High <= top || y >= top + Room) continue;
                if (l.App == null) { WriteFull(g, l.Letter, 11 * Of.Scale, dim, new RectangleF(Px(16), y, width - Px(32), l.High)); continue; }
                if (lines.IndexOf(l) == sel && tool < 0) using (var p = new SolidBrush(line)) Fill2(g, p, grid ? Rectangle.Inflate(new Rectangle(l.X, y, l.Wide, l.High), -Px(2), -Px(2)) : new Rectangle(Px(6), y, width - Px(18), l.High));
                var b = Picture(l.App.Target, icon);
                var spot = grid ? new Rectangle(l.X + (l.Wide - icon) / 2, y + Px(12), icon, icon) : new Rectangle(Px(14), y + (l.High - icon) / 2, icon, icon);
                if (b != null) g.DrawImage(b, spot.X + (icon - b.Width) / 2, spot.Y + (icon - b.Height) / 2, b.Width, b.Height);
                else using (var f = new Font(SignFont, icon * 0.66f, FontStyle.Regular, GraphicsUnit.Pixel)) Write(g, "\uECAA", f, dim, spot, StringAlignment.Center);
                if (grid) WriteFull(g, Fold(g, l.App.Name, 12 * Of.Scale, l.Wide - Px(6)), 12 * Of.Scale, text, new RectangleF(l.X + Px(3), spot.Bottom + Px(5), l.Wide - Px(6), l.High - Px(12) - icon - Px(5) - Px(3)), true);
                else WriteFull(g, l.App.Name, 13 * Of.Scale, text, new RectangleF(Px(46), y, width - Px(46) - Px(20), l.High));
            }
            g.ResetClip();
            var bar = Bar;
            if (!bar.IsEmpty) using (var p = new SolidBrush(Mix(line, dim, 0.35))) g.FillRectangle(p, bar);

            // the field, as the dock's
            using (var p = new SolidBrush(line)) g.FillRectangle(p, Px(1), bottom, width - 2 * Px(1), Px(1));
            int side = Px(38), x = width - foot0 - tools.Count * side;
            field = new Rectangle(foot0, bottom + foot0, x - foot0 - Px(6), side);
            int round = Math.Min(Px(radius), field.Height / 2);
            using (var p = new SolidBrush(Mix(line, accent, 0.45))) Fill(g, p, field, round);
            using (var p = new SolidBrush(Mix(back, line, 0.75))) Fill(g, p, Rectangle.Inflate(field, -Px(1), -Px(1)), Math.Max(0, round - Px(1)));
            using (var f = new Font(SignFont, 14 * Of.Scale, FontStyle.Regular, GraphicsUnit.Pixel)) Write(g, "\uE721", f, dim, new RectangleF(field.X + Px(8), field.Y, Px(20), field.Height), StringAlignment.Center);
            var words = new RectangleF(field.X + Px(36), field.Y, field.Width - Px(44), field.Height);
            float wide = 0;
            if (typed != "")
                using (var f = new Font(Fonts.Ui, 13 * Of.Scale, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var how = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces }) wide = g.MeasureString(typed, f, PointF.Empty, how).Width;
            float over = Math.Max(0, wide - words.Width + Px(2));                 // more than fits: its end is seen
            g.SetClip(RectangleF.Inflate(words, Px(1), 0));
            if (typed == "") WriteFull(g, Lang.X("Search programs"), 13 * Of.Scale, dim, words);
            else WriteFull(g, typed, 13 * Of.Scale, text, new RectangleF(words.X - over, words.Y, wide + Px(20), words.Height));
            using (var p = new SolidBrush(text)) g.FillRectangle(p, words.X - over + wide + (typed == "" ? -Px(1) : Px(1)), field.Y + (field.Height - Px(16)) / 2, Px(1), Px(16));
            g.ResetClip();
            for (int i = 0; i < tools.Count; i++)
            {
                tools[i].At = new Rectangle(x + i * side, field.Y, side, side);
                if (i == tool) using (var p = new SolidBrush(line)) Fill2(g, p, Rectangle.Inflate(tools[i].At, -Px(2), -Px(2)));
                using (var f = new Font(SignFont, 16 * Of.Scale, FontStyle.Regular, GraphicsUnit.Pixel)) Write(g, tools[i].Sign, f, i == tool ? text : dim, tools[i].At, StringAlignment.Center);
            }
        }

        // a word that is wider than a cell gets a hyphen; without it a single letter could stand alone in the second line
        static string Fold(Graphics g, string name, float size, int room)
        {
            using (var f = new Font(Fonts.Ui, size, FontStyle.Regular, GraphicsUnit.Pixel))
                return string.Join(" ", name.Split(' ').Select(w =>
                {
                    float wide = w.Length < 7 ? 0 : g.MeasureString(w, f, PointF.Empty, StringFormat.GenericTypographic).Width;
                    if (wide <= room) return w;
                    int keep = Math.Max(3, Math.Min((int)(w.Length * room / wide) - 1, w.Length - 3));
                    return w[keep - 1] == '-' ? w.Substring(0, keep) + " " + w.Substring(keep) : w.Substring(0, keep) + "- " + w.Substring(keep);
                }));
        }

        void Fill2(Graphics g, Brush b, Rectangle r) { Fill(g, b, r, Math.Min(Px(radius), Px(6))); }
    }
}
