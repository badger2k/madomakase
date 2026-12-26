// FlowDock: Flow Launcher's search in the dock (Settings > Dock > Search field). Part of the plugin (FlowPlugin.cs), so it runs inside
// Flow Launcher: from outside its window could only be moved after it was shown, and again after each letter that changes how many
// results there are. Here Windows' question "may it go there?" is answered with the right place, so it is there at once.
//
// It has to look as if the dock itself were typed into. So the dock goes on drawing the field, with its sign and "Search" (Dock.cs), and
// Flow Launcher becomes see-through: of its box only the letters and the cursor are left, in the size of the dock's own, and what it finds
// stands in a panel of its own above the dock, its middle over the middle of the field. How wide the field has to be for the letters is
// told to the dock, which then grows it. The panel goes along inside of the window, which is wide enough for that from the beginning:
// were the window moved, the letters would tremble.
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
using System.Windows.Media.Animation;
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
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GlobalGetAtomName(ushort atom, System.Text.StringBuilder name, int size);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int message, IntPtr w, IntPtr l);

    const string Field = "madomakase dock search";               // DockConfig.SearchPlace
    const int Says = 0x8000 + 0x4D;                              // DockConfig.SearchSays
    const int Changing = 0x46, NoSize = 1, NoMove = 2, NoOrder = 4, Hides = 0x80, Command = 0x112, Size = 0xF000;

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
    static double panel;                                         // how wide Flow Launcher is by its own settings: so is the panel
    static int from, low, high;                                  // where the field begins; the panel stays between these two. Pixels, too
    static int corner;                                           // where the window begins
    static bool broken;
    public static Action<Exception> Wrong;                       // for Flow Launcher's log
    static TranslateTransform slide;                             // made with the window: it belongs to the thread that makes it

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
            window = w; box = b; rows = p; slide = new TranslateTransform();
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
        // its edge cannot be drawn now: Flow Launcher would keep the width that is only for the dock
        if (message == Command && look != "" && (w.ToInt64() & 0xFFF0) == Size) { handled = true; return IntPtr.Zero; }
        if (message != Changing || broken) return IntPtr.Zero;
        try
        {
            var p = (WINDOWPOS)Marshal.PtrToStructure(l, typeof(WINDOWPOS));
            if ((p.Flags & Hides) != 0) return IntPtr.Zero;
            // where it opens, it stays, also when the mouse goes to another monitor
            if (monitor == IntPtr.Zero || !IsWindowVisible(h)) { POINT mouse; GetCursorPos(out mouse); monitor = MonitorFromPoint(mouse, 2); }
            RECT f, now;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!FieldOn(monitor, out f) || !GetMonitorInfo(monitor, ref mi) || !GetWindowRect(h, out now) || UnderDialog() || Fact("mado-most") == 0) { Back(); return IntPtr.Zero; }
            int tall = (p.Flags & NoSize) != 0 ? now.Bottom - now.Top : p.High;
            if (look == "") panel = double.IsNaN(window.Width) ? window.ActualWidth : window.Width;
            scale = source.CompositionTarget.TransformToDevice.M11;
            least = f.Right - f.Left;
            most = Math.Max(least, Fact("mado-most"));
            from = f.Left;
            low = mi.rcMonitor.Left + 8;                         // near the edges of the screen it leaves a little room
            high = mi.rcMonitor.Right - 8;
            corner = Math.Min(from, Middle(least));
            int across = Math.Max(from + most, Middle(most) + (int)Math.Round(panel * scale)) - corner;
            p.X = corner;
            p.Y = f.Bottom - tall;
            p.Flags &= ~NoMove;
            p.Wide = across;
            p.High = tall;
            p.Flags &= ~NoSize;
            // above all other windows, also where Flow Launcher's own setting for that is off, as it is at first
            p.After = new IntPtr(-1);
            p.Flags &= ~NoOrder;
            Marshal.StructureToPtr(p, l, false);
            Dress(across, f);
        }
        // something in it is not as expected: as it always was, and no second try
        catch (Exception e) { Give(e); }
        return IntPtr.Zero;
    }

    // where the panel begins when the field is so wide
    static int Middle(int field) { int p = (int)Math.Round(panel * scale); return Math.Max(low, Math.Min(high - p, from + (field - p) / 2)); }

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
    static string Font()
    {
        var name = new System.Text.StringBuilder(256);
        return GlobalGetAtomName((ushort)Fact("mado-font"), name, name.Capacity) > 0 ? name.ToString() : "";
    }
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

    static void Give(Exception e)
    {
        broken = true;
        try { if (Wrong != null) Wrong(e); } catch (Exception) { }
        try { Back(); } catch (Exception) { }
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
        found.Resources.Remove("ItemRadius");
        // it chose its place while it was wider
        var again = window.GetType().GetMethod("UpdatePosition", Type.EmptyTypes);
        if (again != null) window.Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(delegate { if (look == "") again.Invoke(window, null); }));
    }

    static void Dress(int across, RECT f)
    {
        int left = from - corner, round = Fact("mado-round") - 1;
        string face = Font(), now = string.Join(" ", face, field, left, across, scale, least, f.Bottom - f.Top, most, Fact("mado-above"), round, Fact("mado-back"), Fact("mado-line"));
        if (now == look) return;
        bool first = look == "";
        look = now;
        Set(window, FrameworkElement.WidthProperty, across / scale);
        Set(window, Window.TopmostProperty, true);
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
                if (face != "") Set(each, Control.FontFamilyProperty, new FontFamily(face));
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
        Set(found, Border.CornerRadiusProperty, new CornerRadius(round / scale));
        found.Resources["ItemRadius"] = new CornerRadius(Math.Min(round / scale, 6));                // the marked line (Madomakase.xaml)
        Set(found, FrameworkElement.WidthProperty, panel);
        Set(found, FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
        Set(found, UIElement.RenderTransformProperty, slide);
        Set(found, Border.PaddingProperty, new Thickness(0, 8, 0, 0));                            // below, the list has as much itself
        Set(found, FrameworkElement.MarginProperty, new Thickness(0, Fact("mado-above") / scale, 0, 0));
        Edge();
        if (first) wide = 0;
        Tell();
        Follow(false);
    }

    // without results nothing is left of their panel
    static void Edge()
    {
        if (look == "") return;
        var inside = found.Child as FrameworkElement;
        Set(found, UIElement.OpacityProperty, inside != null && inside.ActualHeight > 0 ? 1.0 : 0.0);
    }

    // the panel to where the middle of the field is, or will be in a moment
    static void Follow(bool moves)
    {
        double to = (Middle(Math.Max(least, wide)) - corner) / scale;
        if (moves && Fact("mado-moves") == 1) slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(130)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        else { slide.BeginAnimation(TranslateTransform.XProperty, null); slide.X = to; }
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
            bool opens = wide == 0;
            if (now != wide) { wide = now; Follow(!opens); }
            Set(box, FrameworkElement.WidthProperty, now / scale);
            Say(now, text.Text == "" ? 0 : 1);
        }
        catch (Exception e) { Give(e); }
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
