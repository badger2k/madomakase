// Shot: screenshots, as in Omarchy: Print or Win+Shift+S freezes the screens; a click takes the window under the mouse, dragging
// takes an area, F or Enter the whole monitor. Then: copy, save (Pictures\Screenshots), save to, open with, share (ShotShare.cs), or a question about it in the bar's AI popup.
//
//   MadomakaseHelper.exe --screenshot
//
// A process of its own that ends when it is done, so it costs nothing in between. Nothing is written or copied before one of
// the buttons is used, and nothing goes on the internet. Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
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

    public const string Title = "madomakase screenshot";

    public static int Command()
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));                         // real pixels
        int result = 0;
        var t = new Thread(delegate()
        {
            try
            {
                Action later;
                bool first;
                using (new Mutex(true, @"Local\madomakase.Screenshot", out first)) later = first ? Take() : null;       // not first: it is open already
                if (later != null) later();                                    // a dialog of Windows must not keep the next one from opening
            }
            catch (Exception e) { LayoutToast.Tell(Lang.X("Screenshot failed"), (e.InnerException ?? e).Message); result = 1; }
        });
        t.SetApartmentState(ApartmentState.STA);                               // the clipboard needs it
        t.Start(); t.Join();
        return result;
    }

    static Action Take()
    {
        Watcher.Start();                                                       // from now on Esc counts, also while the picture is taken
        try
        {
            LayoutToast.StepAside();
            var all = SystemInformation.VirtualScreen;
            var windows = Windows(all);
            using (var picture = new Bitmap(all.Width, all.Height, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(picture)) g.CopyFromScreen(all.Location, Point.Empty, all.Size);
                if (Watcher.Cancelled) return null;
                Rectangle area, monitor; Action<Bitmap, Rectangle> use;
                using (var f = new Sheet(picture, all, windows)) { Application.Run(f); area = f.Chosen; monitor = f.Monitor; use = f.Use; }
                if (use == null || area.Width < 1 || area.Height < 1) return null;
                var cut = picture.Clone(area, PixelFormat.Format24bppRgb);
                return delegate { using (cut) use(cut, monitor); };
            }
        }
        finally { Watcher.Stop(); }
    }

    // ---------------------------------------------------------------- what can be done with it
    public static void Copy(Bitmap cut)
    {
        using (var png = new MemoryStream())
        {
            cut.Save(png, ImageFormat.Png);
            var d = new DataObject();
            d.SetData(DataFormats.Bitmap, true, cut);
            d.SetData("PNG", false, png);
            Clipboard.SetDataObject(d, true, 10, 50);
        }
    }

    public static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots"); } }
    public static string NewName() { return "Screenshot " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture); }

    // into Pictures\Screenshots; returns the file
    public static string Store(Bitmap cut)
    {
        Directory.CreateDirectory(Folder);
        string name = NewName(), file = Path.Combine(Folder, name + ".png");
        for (int i = 2; File.Exists(file); i++) file = Path.Combine(Folder, name + " " + i + ".png");
        cut.Save(file, ImageFormat.Png);
        return file;
    }

    // Windows only gives the keyboard to a program that got the last input, and this one was started by a shortcut of GlazeWM
    public static bool TakeKeyboard(IntPtr h)
    {
        if (GetForegroundWindow() == h) return true;
        WinKeyMask.TapMaskKey();
        if (!SetForegroundWindow(h) || GetForegroundWindow() != h)
        {
            uint front = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero), me = GetCurrentThreadId();
            bool attached = front != 0 && front != me && AttachThreadInput(front, me, true);
            SetForegroundWindow(h);
            if (attached) AttachThreadInput(front, me, false);
        }
        return GetForegroundWindow() == h;
    }

    // ---------------------------------------------------------------- the keys
    // The keys work from the first moment on and also where another window kept the keyboard: they are taken before they get to
    // any window. Only while a screenshot is being chosen, only the keys it uses, and none is stored.
    static class Watcher
    {
        [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr extraInfo; }
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
        delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        static readonly Proc proc = Hook;                                      // keep the delegate alive
        static readonly HashSet<uint> taken = new HashSet<uint>();             // pressed and taken: letting go is taken as well
        static uint thread;
        static int prints;                                                     // Print pressed again and again without letting go
        static bool printUp;                                                   // the press that started all this is over
        static volatile Sheet sheet;
        static IntPtr window;
        public static volatile bool Cancelled;

        public static void Start()
        {
            using (var ready = new ManualResetEvent(false))
            {
                // a thread of its own: every key waits for a hook, and the other thread is busy with the picture
                new Thread(delegate()
                {
                    thread = GetCurrentThreadId();
                    IntPtr h = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0);
                    if (GetAsyncKeyState(0x1B) < 0) Cancelled = true;          // pressed while the program started
                    MSG m;
                    ready.Set();
                    while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0) { }
                    UnhookWindowsHookEx(h);
                }) { IsBackground = true, Priority = ThreadPriority.Highest }.Start();
                ready.WaitOne(2000);
            }
        }

        public static void Stop() { sheet = null; PostThreadMessage(thread, 0x12 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero); }
        public static void Watch(Sheet s) { window = s.Handle; sheet = s; }

        static IntPtr Hook(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0 && Mine((KBDLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(KBDLLHOOKSTRUCT)))) return new IntPtr(1);
            return CallNextHookEx(IntPtr.Zero, code, w, l);
        }

        static bool Mine(KBDLLHOOKSTRUCT k)
        {
            uint vk = k.vkCode;
            if ((k.flags & 0x80) != 0)
            {
                if (vk == 0x2C && !printUp) { printUp = true; if (prints == 1) Tell(vk); }
                return taken.Remove(vk);
            }
            if (GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0 || GetAsyncKeyState(0x11) < 0 || GetAsyncKeyState(0x12) < 0) return false;       // another shortcut
            var s = sheet;
            if (vk == 0x1B) Cancelled = true;
            else if (s == null || !Sheet.Uses((Keys)vk)) return false;
            else if (vk == 0x2C)
            {
                if (printUp && taken.Contains(vk)) return true;                // held down
                taken.Add(vk);
                // The first press repeats while it is held down, and its end may have been before this program listened. So the
                // first one seen counts when it is let go, and only if it did not repeat.
                if (printUp) Tell(vk); else prints++;
                return true;
            }
            else if (GetForegroundWindow() == window) return false;            // it gets there anyway
            taken.Add(vk);
            Tell(vk);
            return true;
        }

        static void Tell(uint vk)
        {
            var s = sheet;
            if (s != null) try { s.BeginInvoke(new Action(delegate { s.Press((Keys)vk); })); } catch (InvalidOperationException) { }
        }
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
        sealed class Button { public Keys Key; public string Text, Hint; public Rectangle At; }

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
        List<ShotShare.Choice> menu, programs, targets;        // the open list; what is in the two of them, once that is known
        Rectangle list;                                        // where it is
        Keys menuOf;
        int row;
        Thread look;
        readonly System.Windows.Forms.Timer front = new System.Windows.Forms.Timer { Interval = 100 };
        int tries;

        public Rectangle Chosen { get { return now; } }
        public Rectangle Monitor;                              // where the buttons were, in the screen's coordinates
        public Action<Bitmap, Rectangle> Use;                  // null: cancelled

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
            Watcher.Watch(this);
            if (Watcher.Cancelled) { Close(); return; }
            Follow();                                              // the mouse may have moved since
            // another window can take the keyboard back while this one opens
            front.Tick += delegate { if (++tries > 20) front.Stop(); else TakeKeyboard(Handle); };
            front.Start();
            TakeKeyboard(Handle);
            Activate(); Focus();
        }

        protected override void Dispose(bool all) { if (all) { front.Dispose(); dark.Dispose(); if (big != null) { big.Dispose(); small.Dispose(); } } base.Dispose(all); }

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
            foreach (var x in new[] { old, r }) { Invalidate(Rectangle.Inflate(x, Px(4), Px(4))); Invalidate(Rectangle.Inflate(Label(x), 2, 2)); }
        }

        // the size: above what is marked, or inside where the monitor ends
        Rectangle Label(Rectangle r)
        {
            var m = MonitorAt(r.Location);
            var l = new Rectangle(r.X, r.Y - Px(24), Wide(r.Width + " x " + r.Height, small) + Px(14), Px(20));
            if (l.Y < m.Y) { l.Y = Math.Max(r.Y, m.Y) + Px(6); l.X += Px(6); }
            l.X = Math.Max(m.X, Math.Min(l.X, m.Right - l.Width));
            return l;
        }

        // where the mouse is now, whatever messages came
        void Follow()
        {
            mouse = new Point(Cursor.Position.X - all.X, Cursor.Position.Y - all.Y);
            if (done || down) return;
            Scale(mouse);
            Mark(Under(mouse));
        }

        // ---- mouse and keys
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { if (menu != null) Fold(); else if (done) Again(e.Location); else Close(); return; }
            if (e.Button != MouseButtons.Left) return;
            if (menu != null && list.Contains(e.Location)) { Pick(RowAt(e.Location)); return; }
            if (done && bar.Contains(e.Location)) { int i = At(e.Location); if (i >= 0) Press(buttons[i].Key); return; }
            if (menu != null) { Fold(); return; }
            if (done) Again(e.Location);
            down = true; drag = false; from = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            mouse = e.Location;
            if (done)
            {
                int i = At(e.Location);
                Cursor = bar.Contains(e.Location) || menu != null && list.Contains(e.Location) ? Cursors.Hand : Cursors.Cross;
                if (menu != null && list.Contains(e.Location) && RowAt(e.Location) != row) { row = RowAt(e.Location); Invalidate(list); }
                if (i != over) { over = i; Invalidate(bar); }
                return;
            }
            if (down && (MouseButtons & MouseButtons.Left) == 0) down = drag = false;       // let go where this window did not hear of it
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
            Press(e.KeyCode);
        }
        protected override bool IsInputKey(Keys k) { return true; }

        public static bool Uses(Keys k)
        {
            return k == Keys.A || k == Keys.Escape || k == Keys.PrintScreen || k == Keys.Enter || k == Keys.Back || k == Keys.F || k == Keys.C || k == Keys.S || k == Keys.T || k == Keys.O || k == Keys.L
                || k >= Keys.Left && k <= Keys.Down || k >= Keys.D1 && k <= Keys.D9 || k >= Keys.NumPad1 && k <= Keys.NumPad9;
        }

        // a key or a button; Esc ends it from everywhere
        public void Press(Keys k)
        {
            if (k == Keys.Escape) { Use = null; Close(); return; }
            if (Use != null) return;                               // it is closing
            if (k == Keys.F || k == Keys.PrintScreen || k == Keys.Enter && !done)
            {
                Follow();
                if (menu != null) Fold();
                Invalidate(Rectangle.Inflate(bar, 2, 2));
                down = drag = false;
                Scale(mouse); Mark(MonitorAt(mouse)); Choose();
                return;
            }
            if (!done) return;
            if (menu != null)
            {
                if (k == Keys.Up || k == Keys.Down) { row = (row + (k == Keys.Up ? menu.Count - 1 : 1)) % menu.Count; Invalidate(list); return; }
                if (k == Keys.Enter || k == Keys.Right) { Pick(row); return; }
                if (k == Keys.Back || k == Keys.Left || k == menuOf) { Fold(); return; }
                int n = k >= Keys.D1 && k <= Keys.D9 ? k - Keys.D1 : k >= Keys.NumPad1 && k <= Keys.NumPad9 ? k - Keys.NumPad1 : -1;
                if (n >= 0) { if (n < menu.Count) Pick(n); return; }
            }
            if (k == Keys.Enter || k == Keys.C) Do((p, m) => { Copy(p); LayoutToast.Tell(Lang.X("Screenshot copied"), p.Width + " x " + p.Height); });
            else if (k == Keys.S) Do((p, m) => LayoutToast.Tell(Lang.X("Screenshot saved"), Path.GetFileName(Store(p))));
            else if (k == Keys.T) Do(ShotShare.SaveTo);
            else if (k == Keys.O || k == Keys.L) Unfold(k);
            else if (k == Keys.A && buttons.Exists(b => b.Key == k)) Do((p, m) => AiLaunch.AskAbout(p));
            else if (k == Keys.Back) Again(mouse);
        }

        // ---- the lists of "Open with" and "Share"
        void Unfold(Keys k)
        {
            if (menu != null) Fold();
            look.Join(3000);
            menu = k == Keys.O ? programs : targets;
            if (menu == null) return;
            menuOf = k; row = 0;
            var m = MonitorAt(bar.Location);
            int w = Px(160), h = menu.Count * Px(30) + Px(8);
            foreach (var c in menu) w = Math.Max(w, Px(70) + Wide(c.Text, big) + Wide(c.Note, small));
            int x = buttons.Find(b => b.Key == k).At.X, y = bar.Bottom + Px(6);
            if (y + h > m.Bottom - Px(4)) y = bar.Y - Px(6) - h;
            list = new Rectangle(Math.Max(m.X + Px(8), Math.Min(x, m.Right - w - Px(8))), Math.Max(m.Y + Px(4), Math.Min(y, m.Bottom - h - Px(4))), w, h);
            Invalidate(Rectangle.Inflate(list, 2, 2));
        }
        void Fold() { menu = null; Invalidate(Rectangle.Inflate(list, 2, 2)); Invalidate(bar); list = Rectangle.Empty; }
        int RowAt(Point p) { return Math.Max(0, Math.Min(menu.Count - 1, (p.Y - list.Y - Px(4)) / Px(30))); }
        void Pick(int i) { Do(menu[i].Run); }

        void Again(Point p) { if (menu != null) Fold(); done = false; down = drag = false; over = -1; Invalidate(Rectangle.Inflate(bar, 2, 2)); bar = Rectangle.Empty; Cursor = Cursors.Cross; Mark(Under(p)); }
        void Do(Action<Bitmap, Rectangle> use) { Use = use; Close(); }

        int At(Point p) { return buttons.FindIndex(b => b.At.Contains(p)); }

        void Choose()
        {
            done = true; drag = false;
            var m = MonitorAt(new Point(Math.Min(now.Right - 1, Math.Max(now.Left, mouse.X)), Math.Min(now.Bottom - 1, Math.Max(now.Top, mouse.Y))));
            Scale(new Point(m.X + 1, m.Y + 1));
            buttons.Clear();
            buttons.Add(new Button { Key = Keys.C, Text = Lang.X("Copy"), Hint = "Enter" });
            buttons.Add(new Button { Key = Keys.S, Text = Lang.X("Save"), Hint = "S" });
            buttons.Add(new Button { Key = Keys.T, Text = Lang.X("Save to"), Hint = "T" });
            buttons.Add(new Button { Key = Keys.O, Text = Lang.X("Open with"), Hint = "O" });
            buttons.Add(new Button { Key = Keys.L, Text = Lang.X("Share"), Hint = "L" });
            if (!Ai.Off && AiLaunch.OnBar) buttons.Add(new Button { Key = Keys.A, Text = Lang.X("Ask AI"), Hint = "A" });
            buttons.Add(new Button { Key = Keys.Escape, Text = Lang.X("Cancel"), Hint = "Esc" });
            Monitor = new Rectangle(m.X + all.X, m.Y + all.Y, m.Width, m.Height);
            if (look == null)
            {
                look = new Thread(delegate() { programs = ShotShare.Programs(); targets = ShotShare.Targets(); }) { IsBackground = true };
                look.SetApartmentState(ApartmentState.STA);
                look.Start();
            }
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
            var label = Label(now);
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

            if (menu == null) return;
            using (var b = new SolidBrush(back)) g.FillRectangle(b, list);
            for (int i = 0; i < menu.Count; i++)
            {
                var at = new Rectangle(list.X + Px(4), list.Y + Px(4) + i * Px(30), list.Width - Px(8), Px(30));
                if (i == row) using (var h = new SolidBrush(line)) g.FillRectangle(h, at);
                const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
                if (i < 9) TextRenderer.DrawText(g, (i + 1).ToString(), small, new Rectangle(at.X + Px(8), at.Y, Px(16), at.Height), dim, flags);
                TextRenderer.DrawText(g, menu[i].Text, big, new Rectangle(at.X + Px(26), at.Y, at.Width - Px(26), at.Height), i == row ? accent : text, flags);
                TextRenderer.DrawText(g, menu[i].Note, small, new Rectangle(at.X, at.Y, at.Width - Px(10), at.Height), dim, flags | TextFormatFlags.Right);
            }
            using (var p = new Pen(accent)) g.DrawRectangle(p, list.X, list.Y, list.Width - 1, list.Height - 1);
        }
    }
}
