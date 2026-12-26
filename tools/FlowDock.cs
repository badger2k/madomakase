// FlowDock: Flow Launcher's search box in the dock (Settings > Dock > Search field). Part of the plugin (FlowPlugin.cs), so it runs
// inside Flow Launcher: from outside its window could only be moved after it was shown, and again after each letter that changes how
// many results there are. Here Windows' question "may it go there?" is answered with the right place, so it is there at once.
//
// Where: a window of the helper's that is never shown lies where the dock's search field is, one per monitor (Dock.cs). Without it (the
// field is off, a game in fullscreen, no madomakase) Flow Launcher is as it always was.
// What it finds has to stand above the box then: its three rows are turned upside down as a whole, and each one back again.
//
// It looks for the rows by their names (MainWindow.xaml of Flow Launcher 2.1). If a later version has others, this does nothing.
// .NET 9, built with Windows' own compiler: C# 5, ASCII only.
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

static class FlowDock
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr Window, After; public int X, Y, Wide, High, Flags; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);

    const string Field = "madomakase dock search";               // DockConfig.SearchPlace
    const int Changing = 0x46, NoSize = 1, NoMove = 2, Hides = 0x80;

    static Window window;
    static FrameworkElement box;
    static Panel rows;
    static HwndSource source;
    static System.Reflection.MethodInfo dialog;
    static IntPtr monitor;
    static bool turned;

    // from any thread; the window may not be there yet
    public static void Start()
    {
        var app = Application.Current;
        if (app == null) return;
        app.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
        {
            if (Find()) return;
            int left = 30;
            var again = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            again.Tick += delegate { if (Find() || --left == 0) again.Stop(); };
            again.Start();
        }));
    }

    // true: nothing more to look for
    public static bool Find()
    {
        foreach (Window w in Application.Current.Windows)
        {
            if (w.GetType().Name != "MainWindow") continue;
            var b = w.FindName("QueryBoxArea") as FrameworkElement;
            var p = b == null ? null : b.Parent as StackPanel;
            if (p == null || p.Children.Count < 2 || p.Children[0] != b) return true;             // another version
            var h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return false;
            window = w; box = b; rows = p;
            dialog = w.DataContext == null ? null : w.DataContext.GetType().GetMethod("IsDialogJumpWindowUnderDialog", Type.EmptyTypes);
            source = HwndSource.FromHwnd(h);
            source.AddHook(Hook);
            return true;
        }
        return false;
    }

    static IntPtr Hook(IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled)
    {
        if (message != Changing) return IntPtr.Zero;
        try
        {
            var p = (WINDOWPOS)Marshal.PtrToStructure(l, typeof(WINDOWPOS));
            if ((p.Flags & Hides) != 0) return IntPtr.Zero;
            // where it opens, it stays, also when the mouse goes to another monitor
            if (monitor == IntPtr.Zero || !IsWindowVisible(h)) { POINT mouse; GetCursorPos(out mouse); monitor = MonitorFromPoint(mouse, 2); }
            RECT f, now;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            bool here = FieldOn(monitor, out f) && GetMonitorInfo(monitor, ref mi) && GetWindowRect(h, out now) && !UnderDialog();
            Turn(here);
            if (!here) return IntPtr.Zero;
            GetWindowRect(h, out now);
            int wide = (p.Flags & NoSize) != 0 ? now.Right - now.Left : p.Wide, high = (p.Flags & NoSize) != 0 ? now.Bottom - now.Top : p.High;
            // the box alone, with the border: its middle is the middle of the dock
            int alone = (int)Math.Round((Math.Max(30, box.ActualHeight) + 4) * source.CompositionTarget.TransformToDevice.M22);
            p.X = Math.Max(mi.rcMonitor.Left, Math.Min(mi.rcMonitor.Right - wide, f.Left));
            p.Y = Math.Min(mi.rcMonitor.Bottom, (f.Top + f.Bottom + alone) / 2) - high;
            p.Flags &= ~NoMove;
            Marshal.StructureToPtr(p, l, false);
        }
        catch (Exception) { }                                    // it opens where it always did
        return IntPtr.Zero;
    }

    static bool FieldOn(IntPtr on, out RECT r)
    {
        r = new RECT();
        for (var h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, null, Field); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, null, Field))
            if (MonitorFromWindow(h, 0) == on && GetWindowRect(h, out r)) return true;
        return false;
    }

    // Flow Launcher can stand below the "Open" dialog of another program: there it belongs to that
    static bool UnderDialog() { return dialog != null && window.DataContext != null && (bool)dialog.Invoke(window.DataContext, null); }

    static void Turn(bool over)
    {
        if (over == turned) return;
        turned = over;
        var flip = over ? new ScaleTransform(1, -1) : Transform.Identity;
        rows.LayoutTransform = flip;
        // the line between them looks the same both ways, and so its margin is on the right side of it
        foreach (UIElement each in rows.Children) { var e = each as FrameworkElement; if (e != null && e.Name != "MiddleSeparatorArea") e.LayoutTransform = flip; }
    }
}
