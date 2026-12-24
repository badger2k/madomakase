// DesktopIcons: no desktop icon behind the bar.
//
// Windows does not know about the bar while windows tile (GlazeWM's gap keeps its room free; space reserved through Windows
// is not reliable after a fullscreen game). So a new icon lands in the first row of the desktop's grid, where the bar covers
// it. It is moved to the first free place of the grid, through Explorer's own interface (IFolderView), as if dragged there.
//
// Looks after something new is on the desktop, at the start, and when the monitors or the bar's height or edge change: a few
// times within eight seconds, as Explorer shows a new file only after a moment, then no more. Not while a name is being typed on the desktop, moving the icon would end that. With "Auto arrange icons" on,
// Windows decides where icons are: nothing is moved then.
// Runs on a thread of its own, as Explorer may take its time to answer. Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

static class DesktopIcons
{
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider { void QueryService(ref Guid service, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object found); }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser
    {
        void GetWindow(out IntPtr h);
        void Unused1(); void Unused2(); void Unused3(); void Unused4(); void Unused5(); void Unused6(); void Unused7(); void Unused8(); void Unused9(); void Unused10(); void Unused11();
        void QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object view);
    }

    [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFolderView
    {
        void GetCurrentViewMode(out uint mode);
        void SetCurrentViewMode(uint mode);
        void GetFolder(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object folder);
        void Item(int index, out IntPtr pidl);
        void ItemCount(uint flags, out int count);
        void Items(uint flags, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object items);
        void GetSelectionMarkedItem(out int index);
        void GetFocusedItem(out int index);
        void GetItemPosition(IntPtr pidl, out POINT place);
        void GetSpacing(out POINT size);
        void GetDefaultSpacing(out POINT size);
        [PreserveSig] int GetAutoArrange();
        void SelectItem(int index, uint flags);
        void SelectAndPositionItems(uint count, [In, MarshalAs(UnmanagedType.LPArray)] IntPtr[] pidls, [In, MarshalAs(UnmanagedType.LPArray)] POINT[] places, uint flags);
    }

    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);

    const uint SVGIO_ALLVIEW = 2, SVSI_NOSTATECHANGE = 0x80000000, SVSI_POSITIONITEM = 0x80;
    const int Icon = 48;                                                                // of a cell this much, from its top, is the picture

    static Action<string> log = delegate { };
    static readonly List<IDisposable> watches = new List<IDisposable>();
    static Timer soon;
    static int busy, tries, looks;
    static readonly int[] Pauses = { 500, 900, 2000, 4500 };                            // ms before each look

    // Call on the UI thread.
    public static void Start(Action<string> logger)
    {
        log = logger;
        soon = new Timer(delegate { Begin(); }, null, 5000, Timeout.Infinite);          // Explorer may just be starting, too
        foreach (var f in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
            try
            {
                var w = new FileSystemWatcher(Environment.GetFolderPath(f)) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName };
                w.Created += delegate { Soon(); };
                w.Renamed += delegate { Soon(); };
                w.EnableRaisingEvents = true;
                watches.Add(w);
            }
            catch (Exception e) { log(ErrorLog.Add("desktop icons", e)); }
        try { watches.Add(new FileWatch(HelperSettings.LayoutFile, null, Soon)); } catch (Exception e) { log(ErrorLog.Add("desktop icons", e)); }
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate { Soon(); };
    }

    static void Soon() { tries = looks = 0; soon.Change(Pauses[0], Timeout.Infinite); }

    // The setup installed Flow Launcher just now: without the icon that its own setup adds. Not one that somebody makes later.
    static void NoFlowIcon()
    {
        string icon = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Flow Launcher.lnk");
        if (!File.Exists(icon) || DateTime.UtcNow.ToFileTimeUtc() > Json.Num(Json.Get(HelperSettings.Load(), "no_flow_icon_until"), 0)) return;
        File.Delete(icon);
        log("desktop icons: Flow Launcher's taken away");
    }

    static void Begin()
    {
        if (Interlocked.Exchange(ref busy, 1) == 1) { soon.Change(2000, Timeout.Infinite); return; }
        var t = new Thread(delegate()
        {
            bool again = false;
            try { NoFlowIcon(); } catch (Exception e) { log(ErrorLog.Add("desktop icons", e)); }
            try { SetThreadDpiAwarenessContext(new IntPtr(-4)); again = !Look(); }      // real pixels on every monitor
            catch (Exception e) { log(ErrorLog.Add("desktop icons", e)); again = true; }
            busy = 0;
            // no desktop yet, or a name is being typed: ten times, further and further apart (about two minutes)
            if (again) { if (++tries <= 10) soon.Change(2000 * tries, Timeout.Infinite); }
            else if (++looks < Pauses.Length) soon.Change(Pauses[looks], Timeout.Infinite);
        });
        t.IsBackground = true;
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    static IFolderView View(out IntPtr list)
    {
        list = IntPtr.Zero;
        var type = Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"));    // ShellWindows
        object windows = Activator.CreateInstance(type), browser, view;
        var args = new object[] { 0, null, 8 /* the desktop */, 0, 1 /* its object */ };
        var byRef = new ParameterModifier(5);
        byRef[0] = byRef[1] = byRef[3] = true;
        var desktop = type.InvokeMember("FindWindowSW", BindingFlags.InvokeMethod, null, windows, args, new[] { byRef }, null, null) as IServiceProvider;
        if (desktop == null) return null;
        Guid service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"), id = typeof(IShellBrowser).GUID;
        desktop.QueryService(ref service, ref id, out browser);
        IntPtr h;
        ((IShellBrowser)browser).GetWindow(out h);
        ((IShellBrowser)browser).QueryActiveShellView(out view);
        IntPtr holder = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (holder == IntPtr.Zero)                                                      // it can hang below a WorkerW instead
            for (IntPtr w = IntPtr.Zero; holder == IntPtr.Zero && (w = FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero; )
                holder = FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null);
        list = FindWindowEx(holder, IntPtr.Zero, "SysListView32", null);
        return view as IFolderView;
    }

    // false: try again later
    static bool Look()
    {
        IntPtr list;
        var view = View(out list);
        if (view == null || list == IntPtr.Zero) return false;
        IntPtr edit = FindWindowEx(list, IntPtr.Zero, "Edit", null);
        if (edit != IntPtr.Zero && IsWindowVisible(edit)) return false;
        if (view.GetAutoArrange() == 0) return true;

        int count;
        POINT size, origin = new POINT();
        view.ItemCount(SVGIO_ALLVIEW, out count);
        if (count == 0) return true;
        view.GetSpacing(out size);
        if (size.X < 16 || size.Y < 16 || !ClientToScreen(list, ref origin)) return true;
        var ids = new IntPtr[count];
        var at = new POINT[count];
        try
        {
            for (int i = 0; i < count; i++)
            {
                view.Item(i, out ids[i]);
                view.GetItemPosition(ids[i], out at[i]);
                at[i].X += origin.X; at[i].Y += origin.Y;
            }
            int moved = 0;
            foreach (var m in WorkArea.Monitors())
                for (int i = 0; i < count; i++)
                {
                    if (at[i].X < m.Left || at[i].X >= m.Right || at[i].Y + Icon <= m.Top || at[i].Y >= m.Bottom) continue;
                    if (!Behind(at[i].Y, size.Y, m)) continue;
                    POINT to;
                    if (!Free(at, i, size, m, out to)) continue;                        // the desktop is full
                    view.SelectAndPositionItems(1, new[] { ids[i] }, new[] { new POINT { X = to.X - origin.X, Y = to.Y - origin.Y } }, SVSI_NOSTATECHANGE | SVSI_POSITIONITEM);
                    at[i] = to;
                    moved++;
                }
            if (moved > 0) log("desktop icons moved clear of the bar: " + moved);
        }
        finally { foreach (var id in ids) if (id != IntPtr.Zero) Marshal.FreeCoTaskMem(id); }
        return true;
    }

    static bool Behind(int y, int height, WorkArea.Monitor m) { return m.BarBelow ? y + height > m.FreeBottom : y < m.FreeTop; }

    // The first free place of the grid the icon is in: down its column, then the columns to the right, then those to the left.
    static bool Free(POINT[] at, int me, POINT size, WorkArea.Monitor m, out POINT to)
    {
        int column = (at[me].X - m.Left) / size.X, columns = (m.Right - m.Left) / size.X, x0 = at[me].X - column * size.X;
        int y0 = m.Top + Mod(at[me].Y - m.Top, size.Y);
        foreach (int c in Enumerable.Range(column, Math.Max(1, columns - column)).Concat(Enumerable.Range(0, column)))
            for (int y = y0; y + size.Y <= m.FreeBottom; y += size.Y)
            {
                to = new POINT { X = x0 + c * size.X, Y = y };
                if (y < m.FreeTop) continue;
                bool taken = false;
                for (int i = 0; i < at.Length && !taken; i++)
                    taken = i != me && Math.Abs(at[i].X - to.X) < size.X / 2 && Math.Abs(at[i].Y - to.Y) < size.Y / 2;
                if (!taken) return true;
            }
        to = at[me];
        return false;
    }

    static int Mod(int a, int b) { return (a % b + b) % b; }
}
