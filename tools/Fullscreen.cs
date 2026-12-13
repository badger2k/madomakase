// Fullscreen: is a fullscreen app (a game, a video in fullscreen, a presentation) in front?
//
// While one is, the helper leaves the desktop alone: no bar restart, no workspace switching, no change to the bar's
// reserved space. A game in exclusive fullscreen changes the resolution when it starts and whenever it gets the
// focus back; reacting to that (restarting the bar, focus changes, a work area broadcast) takes the focus from the
// game, which then minimises itself, and so on. MonitorLayout and WorkArea check again once it is gone.
// Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Runtime.InteropServices;
using System.Text;

static class Fullscreen
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);

    const int QUNS_BUSY = 2, QUNS_RUNNING_D3D_FULL_SCREEN = 3, QUNS_PRESENTATION_MODE = 4;

    public static bool Active
    {
        get
        {
            try
            {
                int state;
                if (SHQueryUserNotificationState(out state) == 0 &&
                    (state == QUNS_BUSY || state == QUNS_RUNNING_D3D_FULL_SCREEN || state == QUNS_PRESENTATION_MODE)) return true;
                // borderless fullscreen: the window in front covers its whole monitor
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || IsIconic(fg) || IsZoomed(fg)) return false;   // maximised (GlazeWM stretches those over the monitor too)
                var c = new StringBuilder(64);
                GetClassName(fg, c, c.Capacity);
                string cls = c.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd") return false;
                RECT r;
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
                if (!GetWindowRect(fg, out r) || !GetMonitorInfo(MonitorFromWindow(fg, 2), ref mi)) return false;
                return r.Left <= mi.rcMonitor.Left && r.Top <= mi.rcMonitor.Top && r.Right >= mi.rcMonitor.Right && r.Bottom >= mi.rcMonitor.Bottom;
            }
            catch { return false; }
        }
    }

    // ---------------------------------------------------------------- watcher
    // Checked once a second (a few microseconds); Changed is raised on the helper's UI thread when a fullscreen app
    // comes to the front or goes, so the helper can step back while a game runs (see HoverFocus, TrayHider,
    // CursorHider, WorkArea).
    static System.Threading.Timer watch;
    static System.Threading.SynchronizationContext ui;
    static volatile bool now;
    public static bool Now { get { return now; } }                       // as of the last check
    public static event Action<bool> Changed;

    public static void Start(Action<string> log)
    {
        ui = System.Threading.SynchronizationContext.Current;
        watch = new System.Threading.Timer(delegate
        {
            bool a = Active;
            if (a == now) return;
            now = a;
            if (log != null) log(a ? "fullscreen app in front: the helper steps back" : "fullscreen app gone");
            if (ui != null) ui.Post(delegate { var h = Changed; if (h != null) h(a); }, null);
        }, null, 1000, 1000);
    }
}
