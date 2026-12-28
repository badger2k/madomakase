// TerminalSize: Alacritty opens as big as its last floating window was made. It has no memory of its own for that, and starts with
// 800 x 600, which is small where windows float.
//
// The size goes into its options as columns and rows (Terminals.Write), so a new window has it from the start, GlazeWM knows it, too,
// and it does not matter who opened it. How many columns and rows a window has, only the console in it knows: a second copy of
// the helper asks there (--terminal-size), as a program that belongs to a console ends with it.
//
// Looked at after moves that WorkArea.cs hears of anyway, once the window keeps still. Only sizes made while it floats count: not
// the one it gets when it stops being a tile, not maximised, not fullscreen.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class TerminalSize
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct PROCESSENTRY { public int Size, Usage, Id; public IntPtr Heap; public int Module, Threads, Parent, Priority, Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Exe; }
    [StructLayout(LayoutKind.Sequential)] struct SCREEN { public short Wide, High, X, Y; public ushort Attributes; public short Left, Top, Right, Bottom, MaxX, MaxY; }
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint what, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr snapshot, ref PROCESSENTRY e);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr snapshot, ref PROCESSENTRY e);
    [DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);
    [DllImport("kernel32.dll")] static extern bool FreeConsole();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
    [DllImport("kernel32.dll")] static extern bool GetConsoleScreenBufferInfo(IntPtr screen, out SCREEN info);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    static Action<string> log = delegate { };
    static System.Windows.Forms.Timer still;
    static readonly Dictionary<IntPtr, bool> ours = new Dictionary<IntPtr, bool>();              // is it one of Alacritty? UI thread
    static readonly Dictionary<IntPtr, long> floats = new Dictionary<IntPtr, long>();            // those that float, and how big they are; under itself
    static readonly HashSet<IntPtr> moved = new HashSet<IntPtr>();                               // UI thread

    // on the UI thread
    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        still = new System.Windows.Forms.Timer { Interval = 700 };
        still.Tick += delegate { try { Still(); } catch (Exception e) { log(ErrorLog.Add("terminal size", e)); } };
    }

    static long Size(IntPtr h) { RECT r; return GetClientRect(h, out r) ? ((long)r.Right << 32) | (uint)r.Bottom : 0; }

    // a window moved, was sized, or something inside of one (UI thread)
    public static void Moved(IntPtr h)
    {
        bool one;
        if (still == null) return;
        if (!ours.TryGetValue(h, out one))
        {
            if (ours.Count > 500) ours.Clear();
            ours[h] = one = Alacritty(h);
        }
        if (!one) return;
        lock (floats) { long was; if (floats.TryGetValue(h, out was) && was == Size(h)) return; }
        moved.Add(h);
        still.Stop(); still.Start();
    }

    static bool Alacritty(IntPtr h)
    {
        var c = new StringBuilder(64);
        GetClassName(h, c, c.Capacity);
        if (c.ToString() != "Window Class") return false;                    // what programs made with winit are called
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName.Equals("alacritty", StringComparison.OrdinalIgnoreCase); } catch (ArgumentException) { return false; }
    }

    static void Still()
    {
        if (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || WinDrag.Now) return;           // still in somebody's hand
        still.Stop();
        var all = moved.Where(h => IsWindow(h) && IsWindowVisible(h) && !IsZoomed(h) && !IsIconic(h)).ToList();
        moved.Clear();
        if (all.Count == 0) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                var open = Floating(GlazeIpc.Monitors());
                foreach (var h in all)
                {
                    long now = Size(h), was = 0;
                    bool known;
                    lock (floats)
                    {
                        known = floats.TryGetValue(h, out was);
                        if (!open.Contains(h)) { floats.Remove(h); continue; }
                        floats[h] = now;
                    }
                    // only just let go: GlazeWM chose that size
                    if (!known || was == now) continue;
                    using (var p = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--terminal-size " + h.ToInt64()) { UseShellExecute = false }))
                        if (p.WaitForExit(5000) && p.ExitCode == 0) log("terminal size: kept for the next window");
                }
            }
            catch (Exception e) { log(ErrorLog.Add("terminal size", e)); }
        });
    }

    static HashSet<IntPtr> Floating(List<object> monitors)
    {
        return new HashSet<IntPtr>(monitors.SelectMany(m => Json.List(Json.Get(m, "children"))).SelectMany(ws => GlazeIpc.Windows(ws))
            .Where(w => string.Equals(Json.Get(w, "processName") as string, "alacritty", StringComparison.OrdinalIgnoreCase) && Json.Get(Json.Get(w, "state"), "type") as string == "floating")
            .Select(w => new IntPtr(Convert.ToInt64(Json.Get(w, "handle") ?? 0L))));
    }

    // after every change in GlazeWM (any thread): one that has just opened has its size from Alacritty, and what is made of it counts
    public static void Update(List<object> monitors)
    {
        var now = Floating(monitors);
        lock (floats)
        {
            foreach (var h in floats.Keys.Where(k => !now.Contains(k)).ToList()) floats.Remove(h);
            foreach (var h in now) if (!floats.ContainsKey(h)) floats[h] = Size(h);
        }
    }

    // ---------------------------------------------------------------- --terminal-size <window> (separate process)
    public static int Command(string window)
    {
        long n;
        uint pid;
        RECT r;
        if (!long.TryParse(window, out n)) return 1;
        SetProcessDpiAwarenessContext(new IntPtr(-4));                       // real pixels
        var h = new IntPtr(n);
        if (!Alacritty(h) || !GetClientRect(h, out r)) return 1;
        GetWindowThreadProcessId(h, out pid);
        foreach (int child in Children((int)pid))
        {
            FreeConsole();
            if (!AttachConsole(child)) continue;                             // one of its console itself, or with admin rights
            SCREEN s;
            var screen = CreateFileW("CONOUT$", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            bool ok = GetConsoleScreenBufferInfo(screen, out s);
            CloseHandle(screen);
            FreeConsole();
            if (!ok) continue;
            Terminals.KeepSize(s.Right - s.Left + 1, s.Bottom - s.Top + 1, r.Right, r.Bottom, GetDpiForWindow(h) / 96.0);
            return 0;
        }
        return 1;
    }

    static List<int> Children(int parent)
    {
        var found = new List<int>();
        var all = CreateToolhelp32Snapshot(2, 0);
        var e = new PROCESSENTRY { Size = Marshal.SizeOf(typeof(PROCESSENTRY)) };
        for (bool more = Process32FirstW(all, ref e); more; more = Process32NextW(all, ref e)) if (e.Parent == parent) found.Add(e.Id);
        CloseHandle(all);
        return found;
    }
}
