// FlowDock: Flow Launcher's search in the dock (Settings > Dock > Search field). Part of the plugin (FlowPlugin.cs), so it runs inside
// Flow Launcher: from outside its window could only be moved after it was shown, and again after each letter that changes how many
// results there are. Here Windows' question "may it go there?" is answered with the right place, so it is there at once.
//
// It has to look as if the dock itself were typed into. So the dock goes on drawing the field, with its sign and "Search" (Dock.cs), and
// Flow Launcher becomes see-through: of its box only the letters and the cursor are left, in the size of the dock's own, and what it finds
// stands in a panel of its own above the dock. How wide the field has to be for the letters is told to the dock, which then grows it.
//
// Where: a window of the helper's that is never shown lies where the field is, one per monitor. Its properties say the rest (colours,
// corners, room). Without it (the field is off, a game in fullscreen, no madomakase) everything that was changed is put back, and Flow
// Launcher is as it always was.
// What it finds has to stand above the box: its three rows are turned upside down as a whole, and each one back again.
//
// It looks for the parts by their names (MainWindow.xaml of Flow Launcher 2.1). If a later version has others, this does nothing.
// .NET 9, built with Windows' own compiler: C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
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

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetProp(IntPtr h, string name);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int message, IntPtr w, IntPtr l);

    const string Field = "madomakase dock search";               // DockConfig.SearchPlace
    const int Says = 0x8000 + 0x4D;                              // DockConfig.SearchSays
    const int Changing = 0x46, NoSize = 1, NoMove = 2, Hides = 0x80;

    static Window window;
    static Panel box;
    static StackPanel rows;
    static Border ground, found;                                 // around the text; around what it finds
    static TextBox text, ghost;                                  // what is typed; what Flow Launcher would make of it
    static HwndSource source;
    static System.Reflection.MethodInfo dialog;
    static IntPtr monitor;
    static IntPtr field;                                         // the helper's window
    static string look = "";                                     // how it was made to look; "": as it always was
    static double scale = 1;
    static int least, most, wide;                                // the field, in pixels of the screen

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
            var b = w.FindName("QueryBoxArea") as Panel;
            var p = b == null ? null : b.Parent as StackPanel;
            ground = b == null || b.Children.Count == 0 ? null : b.Children[0] as Border;
            text = w.FindName("QueryTextBox") as TextBox;
            found = w.FindName("ResultPreviewAreaBoarder") as Border;
            ghost = w.FindName("QueryTextSuggestionBox") as TextBox;
            if (p == null || p.Children.Count < 2 || p.Children[0] != b || !(p.Parent is Border) || ground == null || text == null || found == null) return true;   // another version
            var h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return false;
            window = w; box = b; rows = p;
            dialog = w.DataContext == null ? null : w.DataContext.GetType().GetMethod("IsDialogJumpWindowUnderDialog", Type.EmptyTypes);
            source = HwndSource.FromHwnd(h);
            source.AddHook(Hook);
            text.TextChanged += delegate { Tell(); };
            if (ghost != null) ghost.TextChanged += delegate { Tell(); };
            var inside = found.Child as FrameworkElement;
            if (inside != null) inside.SizeChanged += delegate { Edge(); };
            window.IsVisibleChanged += delegate { if (window.IsVisible) { wide = 0; Tell(); } else Say(0, 2); };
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
            if (!FieldOn(monitor, out f) || !GetMonitorInfo(monitor, ref mi) || !GetWindowRect(h, out now) || UnderDialog() || Fact("mado-most") == 0) { Back(); return IntPtr.Zero; }
            int across = (p.Flags & NoSize) != 0 ? now.Right - now.Left : p.Wide, high = (p.Flags & NoSize) != 0 ? now.Bottom - now.Top : p.High;
            // the panel begins where the dock does; near the edges of the screen it leaves a little room
            int room = 8;
            p.X = Math.Min(f.Left, Math.Max(mi.rcMonitor.Left + room, Math.Min(mi.rcMonitor.Right - room - across, f.Left - Fact("mado-pad"))));
            p.Y = f.Bottom - high;
            p.Flags &= ~NoMove;
            Marshal.StructureToPtr(p, l, false);
            Dress(f.Left - p.X, f);
        }
        catch (Exception) { }                                    // it opens where it always did
        return IntPtr.Zero;
    }

    static bool FieldOn(IntPtr on, out RECT r)
    {
        r = new RECT();
        for (var h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, null, Field); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, null, Field))
            if (MonitorFromWindow(h, 0) == on && GetWindowRect(h, out r)) { field = h; return true; }
        field = IntPtr.Zero;
        return false;
    }

    // Flow Launcher can stand below the "Open" dialog of another program: there it belongs to that
    static bool UnderDialog() { return dialog != null && window.DataContext != null && (bool)dialog.Invoke(window.DataContext, null); }

    static int Fact(string name) { return (int)GetProp(field, name).ToInt64(); }
    static Brush Colour(string name) { int c = Fact(name); return new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)); }

    // ---------------------------------------------------------------- how it looks
    // What was changed, to put it back: a value of its own, a binding, or neither (then its style says it again)
    sealed class Was { public DependencyObject On; public DependencyProperty What; public object Value; public BindingBase Bound; }
    static readonly List<Was> was = new List<Was>();

    static void Set(DependencyObject on, DependencyProperty what, object value)
    {
        if (on == null) return;
        if (!was.Exists(w => w.On == on && w.What == what))
        {
            var bound = BindingOperations.GetBindingBase(on, what);
            was.Add(new Was { On = on, What = what, Value = on.ReadLocalValue(what), Bound = bound });
            // first of all: some of them would write the value into Flow Launcher's settings
            if (bound != null) BindingOperations.ClearBinding(on, what);
        }
        on.SetValue(what, value);
    }

    static void Back()
    {
        if (look == "") return;
        look = "";
        foreach (var w in was)
        {
            if (w.Bound != null) BindingOperations.SetBinding(w.On, w.What, w.Bound);
            else if (w.Value == DependencyProperty.UnsetValue) w.On.ClearValue(w.What);
            else w.On.SetValue(w.What, w.Value);
        }
        was.Clear();
    }

    // left: where the field begins in the window
    static void Dress(int left, RECT f)
    {
        scale = source.CompositionTarget.TransformToDevice.M11;
        least = f.Right - f.Left;
        most = Fact("mado-most");
        string now = string.Join(" ", field, left, scale, least, f.Bottom - f.Top, most, Fact("mado-above"), Fact("mado-round"), Fact("mado-back"), Fact("mado-line"));
        if (now == look) return;
        bool first = look == "";
        look = now;
        var none = new Thickness(0);
        double high = (f.Bottom - f.Top) / scale;

        var frame = (Border)rows.Parent;
        Set(frame, Border.BackgroundProperty, Brushes.Transparent);
        Set(frame, Border.BorderThicknessProperty, none);
        Set(frame, Border.PaddingProperty, none);
        Set(frame, FrameworkElement.MarginProperty, none);
        Set(frame, UIElement.EffectProperty, null);

        var flip = new ScaleTransform(1, -1);
        Set(rows, FrameworkElement.LayoutTransformProperty, flip);
        foreach (UIElement each in rows.Children) Set(each, FrameworkElement.LayoutTransformProperty, flip);

        // the field: only the letters. Its ground is not wholly see-through, or a click would go through it to the dock
        Set(box, FrameworkElement.HeightProperty, high);
        Set(box, FrameworkElement.MarginProperty, new Thickness(left / scale, 0, 0, 0));
        Set(box, FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        Set(box, UIElement.ClipToBoundsProperty, true);
        Set(ground, Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)));
        Set(ground, Border.BorderThicknessProperty, none);
        Set(ground, Border.PaddingProperty, none);
        Set(ground, FrameworkElement.MarginProperty, none);
        var all = ground.Child as Panel;
        if (all != null)
            foreach (UIElement each in all.Children)
            {
                if (!(each is TextBox)) continue;
                Set(each, FrameworkElement.HeightProperty, high);
                Set(each, Control.FontSizeProperty, 13.0);
                Set(each, FrameworkElement.MarginProperty, new Thickness(34, 0, 10, 0));          // the text box itself leaves 2 more
                Set(each, Control.PaddingProperty, none);
                Set(each, Control.VerticalContentAlignmentProperty, VerticalAlignment.Center);
                if (((TextBox)each).Name == "QueryTextPlaceholderBox") Set(each, UIElement.OpacityProperty, 0.0);
            }
        // its signs and clock
        for (int i = 1; i < box.Children.Count; i++) if (!(box.Children[i] is System.Windows.Shapes.Line)) Set(box.Children[i], UIElement.VisibilityProperty, Visibility.Collapsed);

        for (int i = 1; i < rows.Children.Count; i++) if (rows.Children[i] != found) Set(rows.Children[i], UIElement.VisibilityProperty, Visibility.Collapsed);
        Set(found, Border.BackgroundProperty, Colour("mado-back"));
        Set(found, Border.BorderBrushProperty, Colour("mado-line"));
        Set(found, Border.BorderThicknessProperty, new Thickness(1));
        Set(found, Border.CornerRadiusProperty, new CornerRadius((Fact("mado-round") - 1) / scale));
        Set(found, Border.PaddingProperty, new Thickness(0, 8, 0, 0));                            // below, the list has as much itself
        Set(found, FrameworkElement.MarginProperty, new Thickness(0, Fact("mado-above") / scale, 0, 0));
        Edge();
        if (first) wide = 0;
        Tell();
    }

    // without results nothing is left of their panel
    static void Edge()
    {
        if (look == "") return;
        var inside = found.Child as FrameworkElement;
        Set(found, UIElement.OpacityProperty, inside != null && inside.ActualHeight > 0 ? 1.0 : 0.0);
    }

    // how wide the field has to be. Not narrower at once for a letter less: it would tremble while somebody types
    static void Tell()
    {
        try
        {
            if (look == "" || !window.IsVisible) return;
            double letters = Letters(text);
            if (ghost != null && ghost.Visibility == Visibility.Visible) letters = Math.Max(letters, Letters(ghost));
            int now = Math.Max(least, Math.Min(most, (int)Math.Ceiling((36 + letters + 20) * scale)));
            if (now < wide && wide - now < 40 * scale && text.Text != "") now = wide;
            wide = now;
            Set(box, FrameworkElement.WidthProperty, now / scale);
            Say(now, text.Text == "" ? 0 : 1);
        }
        catch (Exception) { }
    }

    static double Letters(TextBox of)
    {
        if (string.IsNullOrEmpty(of.Text)) return 0;
        var t = new TextBlock { Text = of.Text, FontFamily = of.FontFamily, FontStyle = of.FontStyle, FontWeight = of.FontWeight, FontStretch = of.FontStretch, FontSize = 13 };
        t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return t.DesiredSize.Width;
    }

    static void Say(int width, int what) { if (field != IntPtr.Zero) PostMessage(field, Says, new IntPtr(width), new IntPtr(what)); }
}
