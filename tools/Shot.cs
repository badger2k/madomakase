// Shot: screenshots, as in Omarchy: Print or Win+Shift+S freezes the screens; a click takes the window under the mouse, dragging
// takes an area, F or Enter the whole monitor. Then: copy, save (Pictures\Screenshots) or share with LocalSend.
//
//   OmarchyHelper.exe --screenshot
//
// A process of its own that ends when it is done, so it costs nothing in between. Nothing is written or copied before one of
// the buttons is used, and nothing goes on the internet. Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class Shot
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    public const string Title = "winomarchy screenshot";

    public static int Command()
    {
        bool first;
        using (new Mutex(true, @"Local\winomarchy.Screenshot", out first))
        {
            if (!first) return 0;                                              // it is open already
            SetProcessDpiAwarenessContext(new IntPtr(-4));                     // real pixels
            int result = 0;
            var t = new Thread(delegate() { try { result = Take(); } catch (Exception e) { LayoutToast.Tell(Lang.X("Screenshot failed"), e.Message); result = 1; } });
            t.SetApartmentState(ApartmentState.STA);                           // the clipboard needs it
            t.Start(); t.Join();
            return result;
        }
    }

    static int Take()
    {
        var all = SystemInformation.VirtualScreen;
        var windows = Windows(all);
        using (var picture = new Bitmap(all.Width, all.Height, PixelFormat.Format32bppPArgb))
        {
            using (var g = Graphics.FromImage(picture)) g.CopyFromScreen(all.Location, Point.Empty, all.Size);
            Rectangle area; char what;
            using (var f = new Sheet(picture, all, windows)) { Application.Run(f); area = f.Chosen; what = f.What; }
            if (what == '\0' || area.Width < 1 || area.Height < 1) return 0;
            using (var cut = picture.Clone(area, PixelFormat.Format24bppRgb)) return Use(cut, what);
        }
    }

    static int Use(Bitmap cut, char what)
    {
        if (what == 'C')
        {
            using (var png = new MemoryStream())
            {
                cut.Save(png, ImageFormat.Png);
                var d = new DataObject();
                d.SetData(DataFormats.Bitmap, true, cut);
                d.SetData("PNG", false, png);
                Clipboard.SetDataObject(d, true, 10, 50);
            }
            LayoutToast.Tell(Lang.X("Screenshot copied"), cut.Width + " x " + cut.Height);
            return 0;
        }
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
        Directory.CreateDirectory(dir);
        string name = "Screenshot " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture), file = Path.Combine(dir, name + ".png");
        for (int i = 2; File.Exists(file); i++) file = Path.Combine(dir, name + " " + i + ".png");
        cut.Save(file, ImageFormat.Png);
        if (what == 'S') { LayoutToast.Tell(Lang.X("Screenshot saved"), Path.GetFileName(file)); return 0; }
        return LocalSend.Share(file);
    }

    // the windows that can be seen, the front one first, in the picture's coordinates
    static List<Rectangle> Windows(Rectangle all)
    {
        var list = new List<Rectangle>();
        EnumWindows((h, l) =>
        {
            int cloaked; RECT r;
            if (!IsWindowVisible(h) || IsIconic(h) || (GetWindowLong(h, -20) & 0x20) != 0) return true;                 // clicks go through it
            if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            var c = new StringBuilder(64);
            GetClassName(h, c, 64);
            string cls = c.ToString();
            if (cls == "Progman" || cls == "WorkerW" || DwmGetWindowAttribute(h, 9, out r, 16) != 0) return true;       // the desktop: the whole monitor instead
            var b = Rectangle.Intersect(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), all);
            if (b.Width < 24 || b.Height < 16) return true;
            b.Offset(-all.X, -all.Y);
            list.Add(b);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    // over all monitors: the frozen picture, darker outside of what is chosen
    sealed class Sheet : Form
    {
        sealed class Button { public char Key; public string Text, Hint; public Rectangle At; }

        readonly Bitmap picture, dark;
        readonly Rectangle all;
        readonly List<Rectangle> windows;
        readonly List<Button> buttons = new List<Button>();
        readonly Color back, line, text, dim, accent;
        Font big, small;
        float scale = 1;
        Rectangle now, bar;                                    // what is marked; the buttons, once it is chosen
        Point from, mouse;
        bool down, drag, done;
        int over = -1;

        public Rectangle Chosen { get { return now; } }
        public char What;                                      // C, S or L; 0: cancelled

        public Sheet(Bitmap picture, Rectangle all, List<Rectangle> windows)
        {
            this.picture = picture; this.all = all; this.windows = windows;
            Text = Title; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; Bounds = all; Cursor = Cursors.Cross; KeyPreview = true; TopMost = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
            dark = new Bitmap(all.Width, all.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(dark))
            using (var b = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) { g.DrawImageUnscaled(picture, 0, 0); g.FillRectangle(b, 0, 0, all.Width, all.Height); }
            object p = null;
            try { p = Json.ReadFile(HelperSettings.Palette); } catch { }
            Func<string, string, Color> get = (key, other) => { var s = Json.Get(p, key) as string; try { return ColorTranslator.FromHtml(s ?? other); } catch { return ColorTranslator.FromHtml(other); } };
            back = get("base_00", "#1c1c1e"); line = get("base_02", "#3f3f41"); dim = get("base_04", "#b0b0b2"); text = get("base_05", "#f5f5f7"); accent = get("base_0d", "#ff9f0a");
            mouse = new Point(Cursor.Position.X - all.X, Cursor.Position.Y - all.Y);
            Scale(mouse);
            now = Under(mouse);
        }

        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80; return c; } }       // no taskbar button, GlazeWM leaves it alone
        protected override void WndProc(ref Message m) { if (m.Msg == 0x2E0) return; base.WndProc(ref m); }                      // WM_DPICHANGED: it lies over several monitors

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            uint front = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero), me = GetCurrentThreadId();
            bool attached = front != 0 && front != me && AttachThreadInput(front, me, true);       // or Windows would not give it the keyboard
            SetForegroundWindow(Handle); Activate(); Focus();
            if (attached) AttachThreadInput(front, me, false);
        }

        protected override void Dispose(bool all) { if (all) { dark.Dispose(); if (big != null) { big.Dispose(); small.Dispose(); } } base.Dispose(all); }

        int Px(double v) { return (int)Math.Round(v * scale); }
        void Scale(Point p)
        {
            uint x = 96, y;
            try { if (GetDpiForMonitor(MonitorFromPoint(new POINT { X = p.X + all.X, Y = p.Y + all.Y }, 2), 0, out x, out y) != 0) x = 96; } catch { }
            if (big != null && scale == x / 96f) return;
            scale = x / 96f;
            if (big != null) { big.Dispose(); small.Dispose(); }
            big = new Font(Fonts.Ui, 14 * scale, FontStyle.Regular, GraphicsUnit.Pixel); small = new Font(Fonts.Ui, 11 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        Rectangle MonitorAt(Point p) { var r = Screen.FromPoint(new Point(p.X + all.X, p.Y + all.Y)).Bounds; r.Offset(-all.X, -all.Y); return r; }
        Rectangle Under(Point p) { foreach (var w in windows) if (w.Contains(p)) return Rectangle.Intersect(w, new Rectangle(Point.Empty, all.Size)); return MonitorAt(p); }

        void Mark(Rectangle r)
        {
            if (r == now) return;
            var old = now; now = r;
            foreach (var x in new[] { old, r }) Invalidate(Rectangle.Inflate(x, Px(4), Px(30)));
        }

        // ---- mouse and keys
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { if (done) Again(e.Location); else Close(); return; }
            if (e.Button != MouseButtons.Left) return;
            if (done && bar.Contains(e.Location)) { int i = At(e.Location); if (i >= 0) Do(buttons[i].Key); return; }
            if (done) Again(e.Location);
            down = true; drag = false; from = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            mouse = e.Location;
            if (done)
            {
                int i = At(e.Location);
                Cursor = bar.Contains(e.Location) ? Cursors.Hand : Cursors.Cross;
                if (i != over) { over = i; Invalidate(bar); }
                return;
            }
            if (down && !drag && Math.Abs(e.X - from.X) + Math.Abs(e.Y - from.Y) > Px(5)) drag = true;
            if (!drag) { Scale(e.Location); if (!down) Mark(Under(e.Location)); return; }
            Mark(Rectangle.Intersect(Rectangle.FromLTRB(Math.Min(from.X, e.X), Math.Min(from.Y, e.Y), Math.Max(from.X, e.X), Math.Max(from.Y, e.Y)), new Rectangle(Point.Empty, all.Size)));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!down || e.Button != MouseButtons.Left) return;
            down = false;
            if (now.Width > 2 && now.Height > 2) Choose(); else Again(e.Location);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            e.Handled = true;
            if (e.KeyCode == Keys.Escape) { if (done) Again(mouse); else Close(); return; }
            if (!done)
            {
                if (e.KeyCode == Keys.F || e.KeyCode == Keys.Enter || e.KeyCode == Keys.PrintScreen) { down = drag = false; Mark(MonitorAt(mouse)); Choose(); }
                return;
            }
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.C) Do('C');
            else if (e.KeyCode == Keys.S) Do('S');
            else if (e.KeyCode == Keys.L && LocalSend.Installed) Do('L');
        }

        void Again(Point p) { done = false; down = drag = false; over = -1; Invalidate(Rectangle.Inflate(bar, 2, 2)); bar = Rectangle.Empty; Cursor = Cursors.Cross; Mark(Under(p)); }
        void Do(char what) { What = what; Close(); }

        int At(Point p) { return buttons.FindIndex(b => b.At.Contains(p)); }

        void Choose()
        {
            done = true; drag = false;
            var m = MonitorAt(new Point(Math.Min(now.Right - 1, Math.Max(now.Left, mouse.X)), Math.Min(now.Bottom - 1, Math.Max(now.Top, mouse.Y))));
            Scale(new Point(m.X + 1, m.Y + 1));
            buttons.Clear();
            buttons.Add(new Button { Key = 'C', Text = Lang.X("Copy"), Hint = "Enter" });
            buttons.Add(new Button { Key = 'S', Text = Lang.X("Save"), Hint = "S" });
            if (LocalSend.Installed) buttons.Add(new Button { Key = 'L', Text = Lang.X("Share"), Hint = "L" });
            buttons.Add(new Button { Key = '\0', Text = Lang.X("Cancel"), Hint = "Esc" });
            int x = 0, h = Px(38);
            foreach (var b in buttons)
            {
                int w = Px(14) + Wide(b.Text, big) + Px(8) + Wide(b.Hint, small) + Px(14);
                b.At = new Rectangle(x, 0, w, h);
                x += w;
            }
            // below what is chosen, else above, else inside at the bottom; always on the monitor
            int left = Math.Max(m.Left + Px(8), Math.Min(now.Left + (now.Width - x) / 2, m.Right - x - Px(8)));
            int top = now.Bottom + Px(10) + h <= m.Bottom - Px(4) ? now.Bottom + Px(10) : now.Top - Px(10) - h >= m.Top + Px(4) ? now.Top - Px(10) - h : Math.Min(now.Bottom, m.Bottom) - h - Px(16);
            foreach (var b in buttons) b.At = new Rectangle(b.At.X + left, top, b.At.Width, h);
            bar = new Rectangle(left, top, x, h);
            Invalidate();
        }

        static int Wide(string s, Font f) { return TextRenderer.MeasureText(s, f, Size.Empty, TextFormatFlags.NoPadding).Width; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(dark, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
            var bright = Rectangle.Intersect(now, e.ClipRectangle);
            if (bright.Width > 0 && bright.Height > 0) g.DrawImage(picture, bright, bright, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
            using (var p = new Pen(accent, Px(2)) { Alignment = PenAlignment.Inset }) g.DrawRectangle(p, now.X, now.Y, now.Width - 1, now.Height - 1);

            string size = now.Width + " x " + now.Height;
            var label = new Rectangle(now.X, now.Y - Px(24), Wide(size, small) + Px(14), Px(20));
            if (label.Y < 0) label.Y = now.Y + Px(6);
            if (label.Y > now.Y) label.X += Px(6);
            using (var b = new SolidBrush(back)) g.FillRectangle(b, label);
            TextRenderer.DrawText(g, size, small, label, text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            if (!done) return;
            using (var b = new SolidBrush(back)) g.FillRectangle(b, bar);
            for (int i = 0; i < buttons.Count; i++)
            {
                var b = buttons[i];
                if (i == over) using (var h = new SolidBrush(line)) g.FillRectangle(h, b.At);
                int w = Wide(b.Text, big);
                TextRenderer.DrawText(g, b.Text, big, new Rectangle(b.At.X + Px(14), b.At.Y, w + 2, b.At.Height), i == over ? accent : text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, b.Hint, small, new Rectangle(b.At.X + Px(22) + w, b.At.Y, b.At.Width, b.At.Height), dim, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            using (var p = new Pen(accent)) g.DrawRectangle(p, bar.X, bar.Y, bar.Width - 1, bar.Height - 1);
        }
    }
}
