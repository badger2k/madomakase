// WallpaperFade: the old wallpaper fades into the new one. Windows' own fade is gone in new versions of Windows 11.
//
// A picture of the desktop as it is now, icons included, is laid just above it, below all windows and out of the mouse's
// way: nothing is to be seen of that. Then the wallpaper changes. Explorer takes a second or two until it shows it, on each
// monitor at its own time; when it does, the picture above that monitor fades away. After that everything is gone again,
// and between changes nothing runs. If anything of this fails, the wallpaper simply changes as before.
//
// settings.json "wallpaper": "fade" false switches it off.
//   MadomakaseHelper.exe --wallpaper cover     the same for Set-MadomakaseTheme.ps1, which changes the wallpaper itself when told
// Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

public static class WallpaperFade
{
    const int Length = 700, Patience = 4000, Others = 500;           // ms: the fade; for Explorer; for the other monitors after the first
    public const string Covered = @"Local\MadomakaseHelper.WallpaperCovered";

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    delegate bool MonitorProc(IntPtr m, IntPtr dc, ref RECT r, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorProc f, IntPtr p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int height, uint flags);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();

    static Thread last;
    [ThreadStatic] static bool within;

    public static bool On(Dictionary<string, object> s) { return Json.Bool(Json.Get(Wallpaper.Config(s), "fade"), true); }

    // change: sets the wallpaper, on this thread. Returns when that is done; the fade goes on by itself (Finish waits for it).
    public static void Run(Action change)
    {
        if (within || SystemInformation.TerminalServerSession || !On(HelperSettings.Load())) { change(); return; }
        var ready = new ManualResetEvent(false);
        var changed = new ManualResetEvent(false);
        var t = new Thread(delegate() { try { Fade(ready, changed); } catch { } finally { ready.Set(); } }) { IsBackground = true, Name = "wallpaper fade" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        last = t;
        ready.WaitOne(1500);
        within = true;
        try { change(); } finally { within = false; changed.Set(); }
    }

    // before a process ends
    public static void Finish() { var t = last; if (t != null) t.Join(Patience + 3000); }

    // the wallpaper is changed by the one who waits for the event
    public static void Cover()
    {
        bool made;
        using (var covered = new EventWaitHandle(false, EventResetMode.ManualReset, Covered, out made)) Run(delegate { covered.Set(); });
        Finish();
    }

    static void Fade(ManualResetEvent ready, ManualResetEvent changed)
    {
        SetThreadDpiAwarenessContext(new IntPtr(-4));                 // the real pixels of each monitor
        IntPtr desktop = FindWindow("Progman", null);
        RECT all;
        if (desktop == IntPtr.Zero || !GetWindowRect(desktop, out all) || all.Right <= all.Left || all.Bottom <= all.Top) return;
        var monitors = new List<Rectangle>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, ref RECT r, IntPtr p) { monitors.Add(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)); return true; }, IntPtr.Zero);
        var covers = new List<Sheet>();
        using (var before = new Bitmap(all.Right - all.Left, all.Bottom - all.Top, PixelFormat.Format32bppRgb))
        using (var now = new Bitmap(before.Width, before.Height, PixelFormat.Format32bppRgb))
            try
            {
                if (!Take(desktop, before)) return;
                foreach (var m in monitors) covers.Add(new Sheet(before, new Rectangle(m.X - all.Left, m.Y - all.Top, m.Width, m.Height), m));
                DwmFlush();
                foreach (var c in covers) c.Alpha(255);
                DwmFlush();
                ready.Set();
                changed.WaitOne(10000);

                var time = Stopwatch.StartNew();
                long first = -1, looked = -1000;
                while (covers.Any(c => !c.Gone))
                {
                    long t = time.ElapsedMilliseconds;
                    if (covers.Any(c => c.Since < 0) && t - looked >= 120)
                    {
                        looked = t;
                        bool taken = Take(desktop, now);
                        t = time.ElapsedMilliseconds;
                        foreach (var c in covers.Where(c => c.Since < 0))
                            if (taken && Differ(before, now, c.Part) || t > Patience || first >= 0 && t - first > Others) { c.Since = t; if (first < 0) first = t; }
                    }
                    foreach (var c in covers.Where(c => c.Since >= 0 && !c.Gone))
                    {
                        double x = Math.Min(1, (t - c.Since) / (double)Length);
                        if (x >= 1) { c.Gone = true; c.Hide(); } else c.Alpha((byte)(255 * (1 - x * x * (3 - 2 * x))));
                    }
                    Application.DoEvents();
                    if (covers.Any(c => c.Since >= 0 && !c.Gone)) DwmFlush(); else Thread.Sleep(20);        // once per picture of the screen
                }
            }
            finally { foreach (var c in covers) c.Dispose(); }
    }

    static bool Take(IntPtr desktop, Bitmap into)
    {
        using (var g = Graphics.FromImage(into))
        {
            IntPtr dc = g.GetHdc();
            try { return PrintWindow(desktop, dc, 2 /* what is really shown */); } finally { g.ReleaseHdc(dc); }
        }
    }

    // more than an icon that changed: some hundred points all over the monitor
    static bool Differ(Bitmap a, Bitmap b, Rectangle part)
    {
        int other = 0, count = 0;
        part.Intersect(new Rectangle(0, 0, a.Width, a.Height));
        for (int y = part.Top + 5; y < part.Bottom; y += Math.Max(1, part.Height / 16))
            for (int x = part.Left + 5; x < part.Right; x += Math.Max(1, part.Width / 24))
            {
                Color p = a.GetPixel(x, y), q = b.GetPixel(x, y);
                count++;
                if (Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) > 12) other++;
            }
        return other * 10 > count;
    }

    // the old picture of one monitor, just above the desktop
    sealed class Sheet : Form
    {
        readonly Bitmap picture;
        public readonly Rectangle Part;
        public long Since = -1;
        public bool Gone;
        public Sheet(Bitmap all, Rectangle part, Rectangle at)
        {
            picture = all; Part = part;
            Text = "madomakase wallpaper"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.Manual;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            CreateHandle();
            Alpha(0);
            SetWindowPos(Handle, new IntPtr(1) /* bottom */, at.X, at.Y, at.Width, at.Height, 0x10 | 0x40 /* no focus, show */);
            Refresh();
        }
        public void Alpha(byte a) { SetLayeredWindowAttributes(Handle, 0, a, 2); }
        protected override bool ShowWithoutActivation { get { return true; } }
        // see-through for the mouse, no taskbar button, never in front; GlazeWM leaves such a window alone
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000; return c; } }
        protected override void OnPaint(PaintEventArgs e) { e.Graphics.DrawImage(picture, new Rectangle(0, 0, Part.Width, Part.Height), Part, GraphicsUnit.Pixel); }
    }
}
