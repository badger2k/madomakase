// LayoutToast: Win+Shift+L shows the layout it switched to for a moment, in the top right corner of the monitor the workspace
// is on (below the bar): a small drawing of the layout, its name and the workspace. Takes no focus and no clicks, and
// stays away while a fullscreen game is in front. The process that handles the key
// calls it through Tell.
// Win+O and Win+Alt+O (see-through windows) are shown the same way, and short messages: a new version, LocalSend.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

static class LayoutToast
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref RECT r, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    const string Title = "madomakase layout";
    const uint Message = 0x8000 + 21;                         // WM_APP + 21: the layout's number, the monitor

    // id, name, the windows in a 12 x 8 field (x, y, width, height)
    sealed class Layout { public string Id, Name; public int[] Boxes; }
    static readonly Layout[] All = {
        // as in LayoutNames.cs
        L("columns", "Columns", 0,0,4,8, 4,0,4,8, 8,0,4,8), L("rows", "Rows", 0,0,12,3, 0,3,12,3, 0,6,12,2),
        L("main-left", "Main + stack right", 0,0,7,8, 7,0,5,4, 7,4,5,4), L("main-top", "Main + row below", 0,0,12,5, 0,5,6,3, 6,5,6,3),
        L("spiral", "Spiral", 0,0,6,8, 6,0,6,4, 6,4,3,4, 9,4,3,4), L("scrolling", "Scrolling", 0,0,1,8, 1,0,5,8, 6,0,5,8, 11,0,1,8) };

    // two windows, one over the other
    static Layout See(bool on) { return L("", on ? "See-through on" : "See-through off", 4,2,8,6, 0,0,8,6); }
    const uint SeeMessage = Message + 1;                      // 1: on, the workspace (0: the window); the monitor

    // from another process, as Tell. workspace: 0 for the window with the focus
    public static void TellSeeThrough(bool on, int workspace, long monitor)
    {
        IntPtr h = FindWindow(null, Title);
        if (h != IntPtr.Zero) PostMessage(h, SeeMessage, new IntPtr((on ? 1 : 0) | workspace << 8), new IntPtr(monitor));
    }

    // ---- messages
    [StructLayout(LayoutKind.Sequential)] struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, ref COPYDATASTRUCT c, uint flags, uint ms, out IntPtr result);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
    static readonly IntPtr Words = new IntPtr(0x574E4F);

    // from any process: on the monitor with the mouse. Returns false while a game is in front, or without a helper.
    public static bool Tell(string title, string text)
    {
        IntPtr h = FindWindow(null, Title), result;
        if (h == IntPtr.Zero) return false;
        IntPtr s = Marshal.StringToHGlobalUni(title.Replace('\n', ' ') + "\n" + text.Replace('\n', ' '));
        try
        {
            var c = new COPYDATASTRUCT { dwData = Words, cbData = (title.Length + text.Length + 2) * 2, lpData = s };
            return SendMessageTimeout(h, 0x4A /* WM_COPYDATA */, IntPtr.Zero, ref c, 2, 2000, out result) != IntPtr.Zero && result == new IntPtr(1);
        }
        finally { Marshal.FreeHGlobal(s); }
    }

    // The same for something one may want to come back to: an answer, a task, a file that came. In Just features and bar it is a popup
    // of the bar and stays in its list (OwnNotices.cs); a notice as above where that is not there.
    public static bool Notify(string kind, string title, string text) { return OwnNotices.Add(kind, Lang.X(title), Lang.X(text), false) || Tell(title, text); }

    // From any process, before a screenshot: the message about the last one would be in the next one. Not with WDA_EXCLUDEFROMCAPTURE,
    // which hides the window from everything that films the screen: with Moonlight (Sunshine) nobody saw a notice then.
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] static extern IntPtr SendPlain(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr result);
    // --apps: the dock's app menu in the running helper
    const uint AppsMessage = Message + 3;
    static void OpenApps() { Dock.Apps(); }                   // a Form has a "Dock" of its own
    public static int TellApps() { IntPtr h = FindWindow(null, Title); return h != IntPtr.Zero && PostMessage(h, AppsMessage, IntPtr.Zero, IntPtr.Zero) ? 0 : 1; }

    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    const uint AsideMessage = Message + 2;
    public static void StepAside()
    {
        IntPtr h = FindWindow(null, Title), result;
        if (h == IntPtr.Zero || !IsWindowVisible(h)) return;
        SendPlain(h, AsideMessage, IntPtr.Zero, IntPtr.Zero, 2, 300, out result);
        DwmFlush(); DwmFlush();                               // until the screen is drawn without it
    }

    // an arrow down into a tray
    static Layout Words2(string title) { return L("words", title, 5,0,2,4, 3,3,6,1, 4,4,4,1, 1,6,10,1); }

    static Layout L(string id, string name, params int[] boxes) { return new Layout { Id = id, Name = name, Boxes = boxes }; }

    static Action<string> log = delegate { };
    static Toast toast;
    public static IntPtr Window { get; private set; }         // for Cover, which stays below it
    public static Action Told = delegate { };                 // another process changed the layout and says so (UI thread)

    // on the UI thread
    public static void Start(Action<string> logger) { log = logger ?? delegate { }; toast = new Toast(); Window = toast.Handle; }

    // from another process: the running helper shows it (workspace: 0 when it does not tile)
    public static void Tell(string layout, int workspace, long monitor)
    {
        IntPtr h = FindWindow(null, Title);
        int i = Array.FindIndex(All, l => l.Id == layout);
        if (h == IntPtr.Zero || i < 0) return;
        PostMessage(h, Message, new IntPtr(i | workspace << 8), new IntPtr(monitor));
    }

    // on the UI thread; workspace: 0 when it does not tile
    public static void Show(string layout, int workspace, Rectangle monitor)
    {
        if (toast == null || Fullscreen.Now) return;
        Show(Array.Find(All, x => x.Id == layout) ?? L("", layout ?? "Custom layout"), workspace > 0 ? "Workspace " + workspace : "Tiling is off here", monitor);
    }

    static void Show(Layout l, string note, Rectangle monitor)
    {
        if (toast == null || Fullscreen.Now) return;
        var r = new RECT { Left = monitor.Left, Top = monitor.Top, Right = monitor.Right, Bottom = monitor.Bottom };
        uint dpi = 96, y;
        try { if (GetDpiForMonitor(MonitorFromRect(ref r, 2), 0, out dpi, out y) != 0) dpi = 96; } catch { }
        toast.Pop(l, note, monitor, dpi / 96f);
    }

    sealed class Toast : Form
    {
        Layout layout;
        string note = "";
        float scale = 1;
        Color back, line, text, dim, accent;
        readonly Timer timer = new Timer();

        public Toast()
        {
            Text = Title; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; DoubleBuffered = true; Opacity = 0;
            timer.Tick += delegate
            {
                timer.Interval = 15;
                if (Opacity > 0.1) Opacity -= 0.1; else { timer.Stop(); Hide(); }
            };
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        // topmost, clicks go through, no activation, no taskbar button
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x8 | 0x20 | 0x80 | 0x80000 | 0x08000000; return c; } }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x4A)
            {
                var c = (COPYDATASTRUCT)Marshal.PtrToStructure(m.LParam, typeof(COPYDATASTRUCT));
                POINT at;
                var where = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (c.dwData != Words || c.cbData < 4 || c.cbData > 4000 || Fullscreen.Now || !GetCursorPos(out at) || !GetMonitorInfo(MonitorFromPoint(at, 2), ref where)) return;
                var t = Marshal.PtrToStringUni(c.lpData, c.cbData / 2).TrimEnd('\0').Split('\n');
                LayoutToast.Show(Words2(t[0]), t.Length > 1 ? t[1] : "", Rectangle.FromLTRB(where.rcMonitor.Left, where.rcMonitor.Top, where.rcMonitor.Right, where.rcMonitor.Bottom));
                timer.Interval = 5000;                        // more to read than the name of a layout
                m.Result = new IntPtr(1);
                return;
            }
            if (m.Msg == (int)LayoutToast.Message || m.Msg == (int)SeeMessage)
            {
                Told();
                int w = (int)m.WParam.ToInt64(), i = w & 255;
                var info = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (!GetMonitorInfo(m.LParam, ref info)) return;
                var monitor = Rectangle.FromLTRB(info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Right, info.rcMonitor.Bottom);
                if (m.Msg == (int)SeeMessage) LayoutToast.Show(See(i == 1), w >> 8 > 0 ? "Workspace " + (w >> 8) : i == 1 ? "This window, without focus" : "This window", monitor);
                else if (i < All.Length) LayoutToast.Show(All[i].Id, w >> 8, monitor);
                return;
            }
            if (m.Msg == (int)AsideMessage) { timer.Stop(); Hide(); return; }
            if (m.Msg == (int)AppsMessage) { OpenApps(); return; }
            base.WndProc(ref m);
        }

        int Px(double v) { return (int)Math.Round(v * scale); }
        Font Face(double px, FontStyle style) { return new Font(Fonts.Ui, (float)(px * scale), style, GraphicsUnit.Pixel); }

        // the current theme's colours
        void Colours()
        {
            string p = "";
            try { p = File.ReadAllText(HelperSettings.Palette); } catch { }
            Func<string, string, Color> get = (key, other) =>
            {
                var m = Regex.Match(p, "\"" + key + "\"\\s*:\\s*\"(#[0-9a-fA-F]{6})\"");
                return ColorTranslator.FromHtml(m.Success ? m.Groups[1].Value : other);
            };
            back = get("base_00", "#1c1c1e"); line = get("base_02", "#3f3f41"); dim = get("base_04", "#b0b0b2"); text = get("base_05", "#f5f5f7"); accent = get("base_0d", "#ff9f0a");
        }

        public void Pop(Layout l, string n, Rectangle monitor, float s)
        {
            layout = l; note = n; scale = s;
            Colours();
            int width;
            using (var big = Face(16, FontStyle.Bold))
            using (var small = Face(12, FontStyle.Regular))
                width = Math.Max(TextRenderer.MeasureText(l.Name, big, Size.Empty, TextFormatFlags.NoPadding).Width, TextRenderer.MeasureText(n, small, Size.Empty, TextFormatFlags.NoPadding).Width);
            var size = new Size(Px(14 + 60 + 14) + width + Px(16), Px(64));
            // not narrower than the one it takes the place of: that one is in the picture Cover.cs has just taken, and would stick out
            if (Visible && Bounds.Right == monitor.Right - Px(16)) size.Width = Math.Max(size.Width, Width);
            int top = Px(16);
            try { var bar = Json.ReadFile(HelperSettings.LayoutFile); if (!BarConfig.Bottom(bar)) top += Px(BarConfig.Height(bar)); } catch { top += Px(30); }
            timer.Stop();
            Bounds = new Rectangle(monitor.Right - Px(16) - size.Width, monitor.Top + top, size.Width, size.Height);
            Invalidate();
            if (!Visible) Show();
            Opacity = 0.97;                                   // not 1: Windows Forms would then leave the window without any opacity set
            SetWindowPos(Handle, new IntPtr(-1), Left, Top, Width, Height, 0x10 | 0x40);      // above all, without activating
            Update();
            timer.Interval = 1500;
            timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(back);
            if (layout == null) return;
            using (var pen = new Pen(accent, Px(2)) { Alignment = System.Drawing.Drawing2D.PenAlignment.Inset }) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            // the layout, its first window in the accent colour (Scrolling: the first one in full view)
            int unit = Px(5), left = Px(14), top = (Height - 8 * unit) / 2;
            int first = layout.Name == "Scrolling" ? 4 : 0;
            for (int i = 0; i + 3 < layout.Boxes.Length; i += 4)
            {
                var b = layout.Boxes;
                var r = new Rectangle(left + b[i] * unit, top + b[i + 1] * unit, b[i + 2] * unit - Px(2), b[i + 3] * unit - Px(2));
                using (var brush = new SolidBrush(i == first || layout.Id == "words" ? accent : line)) g.FillRectangle(brush, r);
            }
            int x = left + 12 * unit + Px(14);
            using (var big = Face(16, FontStyle.Bold)) TextRenderer.DrawText(g, Lang.X(layout.Name), big, new Point(x, Px(13)), text, TextFormatFlags.NoPadding);
            using (var small = Face(12, FontStyle.Regular)) TextRenderer.DrawText(g, Lang.X(note), small, new Point(x, Px(36)), dim, TextFormatFlags.NoPadding);
        }
    }
}
