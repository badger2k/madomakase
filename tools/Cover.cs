// Cover: keeps the old picture of a monitor in front while windows are put in their places, then fades to the result.
// A new window, a closed one or another layout takes several steps: GlazeWM places the windows, the helper arranges them,
// Scrolling puts them where they belong, programs draw themselves again. Without this every step is on the screen.
//   Prepare   something may change soon (a shortcut was pressed, a program starts, a window is created): take the picture
//             now. That takes some 30 ms for a wide monitor, too long once things move
//   Forget    the screen looks different now
//   Show      from now on the picture is in front, until everything has been still for a moment (0.9 s at most)
// The bar stays free, clicks and the mouse go through, games are left alone. Settings > Windows > "Smooth changes"
// (settings.json "smooth_changes"). Has a thread of its own. Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class Cover
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr l);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int size);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int DwmGetInt(IntPtr h, int a, out int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, uint rop);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, ref POINT at, ref Size size, IntPtr source, ref POINT from, int key, ref BLEND blend, int flags);
    [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")] static extern bool UpdateAlpha(IntPtr h, IntPtr screen, IntPtr at, IntPtr size, IntPtr source, IntPtr from, int key, ref BLEND blend, int flags);

    public const string Key = "smooth_changes";
    const int Still = 60, Longest = 900, Unmanaged = 350;     // ms

    static Action<string> log = delegate { };
    static Func<bool> busy = delegate { return false; };      // somebody is still arranging
    static SynchronizationContext own;
    static volatile bool on = true;
    static readonly Dictionary<IntPtr, Sheet> sheets = new Dictionary<IntPtr, Sheet>();      // per monitor (own thread)

    public static void Start(Action<string> logger, Func<bool> arranging)
    {
        log = logger ?? delegate { };
        busy = arranging;
        LoadSettings();
        using (var ready = new ManualResetEvent(false))
        {
            var t = new Thread(delegate()
            {
                SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
                own = SynchronizationContext.Current;
                ready.Set();
                Application.Run();
            }) { IsBackground = true, Name = "cover" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            ready.WaitOne(3000);
        }
    }

    public static void LoadSettings() { on = HelperSettings.Flag(HelperSettings.Load(), Key, true); }

    public static bool Ready { get { return !Off; } }

    static bool Off { get { return !on || own == null || Fullscreen.Now; } }

    // any thread
    public static void Prepare(IntPtr monitor)
    {
        if (Off || monitor == IntPtr.Zero) return;
        own.Post(delegate { try { Get(monitor).Prepare(); } catch (Exception e) { log(ErrorLog.Add("cover", e)); } }, null);
    }

    public static void PrepareAtMouse()
    {
        POINT p;
        if (!Off && GetCursorPos(out p)) Prepare(MonitorFromPoint(p, 2));
    }

    public static void Forget() { if (!Off) own.Post(delegate { foreach (var s in sheets.Values) s.Forget(); }, null); }

    // window: a new one to wait for, or zero. wait: only return once the picture is in front
    public static void Show(IntPtr monitor, IntPtr window, bool wait)
    {
        if (Off || monitor == IntPtr.Zero) return;
        SendOrPostCallback show = delegate { try { Get(monitor).Put(window); } catch (Exception e) { log(ErrorLog.Add("cover", e)); } };
        if (wait) own.Send(show, null); else own.Post(show, null);
    }

    // GlazeWM has the window, and the helper has moved it
    public static void Managed(IntPtr window) { if (own != null) own.Post(delegate { foreach (var s in sheets.Values) s.Waiting.Remove(window); }, null); }

    static Sheet Get(IntPtr monitor)
    {
        Sheet s;
        if (!sheets.TryGetValue(monitor, out s)) sheets[monitor] = s = new Sheet(monitor);
        return s;
    }

    sealed class Sheet : Form
    {
        readonly IntPtr monitor;
        public readonly HashSet<IntPtr> Waiting = new HashSet<IntPtr>();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 15 };
        readonly System.Windows.Forms.Timer rest = new System.Windows.Forms.Timer { Interval = 60000 };      // the picture is let go when not used for a while
        readonly Stopwatch clock = Stopwatch.StartNew();
        Rectangle area;
        IntPtr memory, bitmap, old;
        long taken = -10000, since, still;
        string before;
        bool up;
        int alpha;

        public Sheet(IntPtr m)
        {
            monitor = m;
            Text = "madomakase cover"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
            timer.Tick += delegate { try { Tick(); } catch (Exception e) { log(ErrorLog.Add("cover", e)); Down(); } };
            rest.Tick += delegate { if (up) return; rest.Stop(); Free(); taken = -10000; };
            IntPtr h = Handle;
        }

        // layered, clicks go through, no activation, no taskbar button
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x8 | 0x20 | 0x80 | 0x80000 | 0x08000000; return c; } }
        protected override bool ShowWithoutActivation { get { return true; } }

        // the monitor without the bar
        Rectangle Area()
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetMonitorInfo(monitor, ref mi)) return Rectangle.Empty;
            var r = Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);
            int bar = 30;
            bool bottom = false;
            uint dpi = 96, y;
            try { var l = Json.ReadFile(HelperSettings.LayoutFile); bar = BarConfig.Height(l); bottom = BarConfig.Bottom(l); } catch { }
            try { if (GetDpiForMonitor(monitor, 0, out dpi, out y) != 0) dpi = 96; } catch { }
            bar = (int)Math.Round(bar * dpi / 96.0);
            return new Rectangle(r.X, r.Y + (bottom ? 0 : bar), r.Width, r.Height - bar);
        }

        public void Prepare() { if (!up && clock.ElapsedMilliseconds - taken > 250) Take(); }

        public void Forget() { if (!up) taken = -10000; }

        void Take()
        {
            var a = Area();
            if (a.Width <= 0 || a.Height <= 0) return;
            rest.Stop(); rest.Start();
            IntPtr screen = GetDC(IntPtr.Zero);
            try
            {
                if (memory == IntPtr.Zero || a.Size != area.Size)
                {
                    Free();
                    memory = CreateCompatibleDC(screen);
                    bitmap = CreateCompatibleBitmap(screen, a.Width, a.Height);
                    old = SelectObject(memory, bitmap);
                }
                area = a;
                BitBlt(memory, 0, 0, a.Width, a.Height, screen, a.X, a.Y, 0x00CC0020);
                taken = clock.ElapsedMilliseconds;
                // handed over already, hidden: showing it is only a moment then
                var at = new POINT { X = area.X, Y = area.Y };
                var from = new POINT();
                var size = area.Size;
                var blend = new BLEND { Alpha = 255 };
                UpdateLayeredWindow(Handle, screen, ref at, ref size, memory, ref from, 0, ref blend, 2);
                alpha = 255;
            }
            finally { ReleaseDC(IntPtr.Zero, screen); }
        }

        void Free()
        {
            if (memory == IntPtr.Zero) return;
            SelectObject(memory, old); DeleteObject(bitmap); DeleteDC(memory);
            memory = IntPtr.Zero;
        }

        public void Put(IntPtr window)
        {
            if (window != IntPtr.Zero) Waiting.Add(window);
            before = null;
            still = clock.ElapsedMilliseconds;
            log("cover: " + (up ? "kept" : "shown") + (window == IntPtr.Zero ? "" : " for " + window) + ", picture " + (taken < 0 ? "new" : (clock.ElapsedMilliseconds - taken) + " ms old"));
            if (up && alpha == 255) return;                          // the first picture stays
            if (up || clock.ElapsedMilliseconds - taken > 1500) Take();          // fading, or too old
            if (memory == IntPtr.Zero) return;
            // above all windows, below the notice of Win+Shift+L
            IntPtr toast = LayoutToast.Window;
            SetWindowPos(Handle, toast != IntPtr.Zero && IsWindowVisible(toast) ? toast : new IntPtr(-1), 0, 0, 0, 0, 1 | 2 | 0x10 | 0x40);
            since = clock.ElapsedMilliseconds;
            up = true;
            taken = -10000;
            timer.Start();
            DwmFlush();
        }

        void Tick()
        {
            long now = clock.ElapsedMilliseconds;
            if (alpha < 255) { Fade(); return; }
            string places = Places();
            if (places != before || busy()) { before = places; still = now; }
            if (now - since > Unmanaged || Waiting.RemoveWhere(h => !IsWindow(h)) > 0 && Waiting.Count == 0) Waiting.Clear();
            bool done = now - still >= Still && Waiting.Count == 0;
            if (!done && now - since < Longest) return;
            log("cover: " + (done ? "done" : "gave up waiting") + " after " + (now - since) + " ms");
            if (SystemInformation.TerminalServerSession) Down(); else Fade();
        }

        void Fade()
        {
            alpha -= 45;
            if (alpha <= 0) { Down(); return; }
            var blend = new BLEND { Alpha = (byte)alpha };
            UpdateAlpha(Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref blend, 2);
        }

        void Down()
        {
            timer.Stop();
            ShowWindow(Handle, 0);
            up = false; alpha = 0;
            Waiting.Clear();
        }

        // where the windows on this monitor are
        string Places()
        {
            var s = new System.Text.StringBuilder();
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h) || (GetWindowLong(h, -20) & 0x20) != 0) return true;
                int cloaked;
                RECT r;
                if (DwmGetInt(h, 14, out cloaked, 4) == 0 && cloaked != 0 || DwmGetWindowAttribute(h, 9, out r, 16) != 0) return true;
                if (Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom).IntersectsWith(area)) s.Append(h).Append(' ').Append(r.Left).Append(',').Append(r.Top).Append(',').Append(r.Right).Append(',').Append(r.Bottom).Append(';');
                return true;
            }, IntPtr.Zero);
            return s.ToString();
        }
    }
}
