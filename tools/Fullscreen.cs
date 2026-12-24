// Fullscreen: is a fullscreen app (a game, a video in fullscreen, a presentation) in front?
//
// While one is, the helper leaves the desktop alone: nothing that moves the focus, windows or workspaces, no config
// changes, no mouse / window move events. A game in exclusive fullscreen changes the resolution when it starts and
// whenever it gets the focus back; reacting to that takes the focus from the game, which then minimises itself, and
// so on. What was put off is done once the game is gone.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Runtime.InteropServices;
using System.Text;

static class Fullscreen
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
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
                IntPtr fg = GetForegroundWindow();
                if (fg != IntPtr.Zero && fg == FindWindow(null, Shot.Title)) return false;      // madomakase's own screenshot
                int state;
                if (SHQueryUserNotificationState(out state) == 0 &&
                    (state == QUNS_BUSY || state == QUNS_RUNNING_D3D_FULL_SCREEN || state == QUNS_PRESENTATION_MODE)) return true;
                // borderless fullscreen: the window in front covers its whole monitor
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
    // Changed is raised on the helper's UI thread when a fullscreen app comes to the front or goes, so the helper can step
    // back while a game runs. Asking Windows (Active) goes to another process and back, which was more than half of all the
    // helper's wake-ups. So once a second there is only a look whether the window in front or its place is another one;
    // Windows is asked after such a change, a few times as it can be late, and else every ten seconds.
    static System.Windows.Forms.Timer watch;
    static IntPtr front;
    static RECT place;
    static bool zoomed;
    static int same, asking;
    static System.Threading.SynchronizationContext ui;
    static volatile bool now;
    public static bool Now { get { return now; } }                       // as of the last check
    public static event Action<bool> Changed;
    public static event Action Second;                                   // once a second, on the UI thread: others look then, too, instead of with a timer of their own

    public static void Start(Action<string> log)
    {
        ui = System.Threading.SynchronizationContext.Current;
        watch = new System.Windows.Forms.Timer { Interval = 1000 };
        watch.Tick += delegate
        {
            IntPtr f = GetForegroundWindow();
            RECT r;
            GetWindowRect(f, out r);
            bool z = IsZoomed(f);
            var also = Second;
            if (also != null) also();
            same = f == front && z == zoomed && r.Left == place.Left && r.Top == place.Top && r.Right == place.Right && r.Bottom == place.Bottom ? same + 1 : 0;
            front = f; place = r; zoomed = z;
            if (same > 3 && same % 10 != 0) return;
            // not on this thread: it must not wait for the other process
            if (System.Threading.Interlocked.Exchange(ref asking, 1) == 0) System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { Ask(log); } finally { asking = 0; } });
        };
        watch.Start();
    }

    static void Ask(Action<string> log)
    {
        bool a = Active;
        if (a == now) return;
        now = a;
        if (log != null) log(a ? "fullscreen app in front: the helper steps back" : "fullscreen app gone");
        if (ui != null) ui.Post(delegate { var h = Changed; if (h != null) h(a); }, null);
    }
}
