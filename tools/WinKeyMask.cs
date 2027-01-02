// WinKeyMask: pressing and releasing the Windows key on its own no longer opens the Start menu.
//
// Windows opens Start when the Win key goes up with no other key pressed in between. A low-level
// keyboard hook holds back that lone Win-up and replays it right after an unassigned "mask" key
// (VK 0xE8), so the shell sees a key combination and does nothing (the same trick AutoHotkey uses).
// All Win+... shortcuts (GlazeWM's, Windows' own) work as before; Start still opens with Ctrl+Esc or a
// click on the Start button.
//
// GlazeWM swallows the key of its own Win+... shortcuts, so to the shell such a shortcut looks like a lone
// Win press and Start would open after every one of them. The Win-up of a shortcut is therefore masked too,
// also with --keep-start-menu-key (KeepStartKey), which only lets a really lone Win press open Start. In Windows Mode (Settings > Modes)
// it opens the app menu of the dock (Alone).
//
// It also notes where the mouse was when a Win+... shortcut was pressed: that is where a window it opens belongs, even
// if the program needs a few seconds and the cursor is elsewhere by then.
// Part of MadomakaseHelper.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

static class WinKeyMask
{
    delegate IntPtr LowLevelKeyboardProc(int code, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr extraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Explicit, Size = 40)]           // sizeof(INPUT) on x64
    struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public KEYBDINPUT ki; }

    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, LowLevelKeyboardProc proc, IntPtr mod, uint thread);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);

    const int WH_KEYBOARD_LL = 13;
    const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
    const uint VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_MASK = 0xE8;  // 0xE8: unassigned virtual key
    const uint KEYEVENTF_KEYUP = 2, LLKHF_INJECTED = 0x10;
    static readonly IntPtr Mark = new IntPtr(0x4F4D4B);          // tags our own injected keys

    static readonly LowLevelKeyboardProc proc = Hook;            // keep the delegate alive
    static IntPtr hook;
    static bool winDown, comboUsed;
    public static bool KeepStartKey;                             // a lone Win press still opens Start
    public static volatile Action Alone;                         // Windows Mode: a lone Win press opens the dock's app menu instead (Dock.cs)
    // Just features and bar: shortcuts that Windows does not give away (BarKeys.cs). Gets the key and whether Win is held; true: nobody else gets it
    public static volatile Func<uint, bool, bool> Take;
    public static volatile Func<uint, bool, bool> Talk;          // Voice.cs: gets each key and whether it goes down; true: nobody else gets it
    static uint taken;                                           // the key of such a shortcut, until it is let go
    static int takenAt;                                          // when it came last: a key that is held repeats several times a second
    public static void Used() { comboUsed = true; }              // with the mouse (WinDrag): not a lone press

    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
    [DllImport("user32.dll")] static extern int GetMessage(out MSG msg, IntPtr h, uint min, uint max);

    // Windows makes every key press of every program (games too) wait until a low-level keyboard hook returns. So
    // the hook gets a thread of its own, at high priority, that does nothing else: the helper's other work (window
    // scans, file writes, timers) can never delay a key.
    public static bool Start()
    {
        bool ok = false;
        using (var ready = new System.Threading.ManualResetEvent(false))
        {
            var t = new System.Threading.Thread(delegate()
            {
                using (var p = Process.GetCurrentProcess())
                    hook = SetWindowsHookEx(WH_KEYBOARD_LL, proc, GetModuleHandle(p.MainModule.ModuleName), 0);
                ok = hook != IntPtr.Zero;
                ready.Set();
                if (!ok) return;
                MSG m;
                while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0) { }       // hooks are called from this message loop
            }) { IsBackground = true, Name = "Win key hook", Priority = System.Threading.ThreadPriority.Highest };
            t.Start();
            ready.WaitOne(5000);
        }
        return ok;
    }

    // Presses and releases the mask key: harmless, but this process then got the last input, which Windows
    // requires for handing the foreground to another window (see LauncherFocus.cs).
    public static void TapMaskKey()
    {
        var inputs = new INPUT[2];
        inputs[0] = Key(VK_MASK, 0);
        inputs[1] = Key(VK_MASK, KEYEVENTF_KEYUP);
        SendInput(2, inputs, Marshal.SizeOf(typeof(INPUT)));
    }

    // Presses the keys in order and releases them in reverse (see Launcher.cs)
    public static void Press(params uint[] keys)
    {
        var inputs = new INPUT[keys.Length * 2];
        for (int i = 0; i < keys.Length; i++)
        {
            inputs[i] = Key(keys[i], 0);
            inputs[inputs.Length - 1 - i] = Key(keys[i], KEYEVENTF_KEYUP);
        }
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
    }

    // ---------------------------------------------------------------- where the last shortcut was pressed
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    class Place { public int X, Y, At; }
    static volatile Place pressed;

    static void Note()
    {
        POINT p;
        Cover.PrepareAtMouse();                               // only a message to its thread
        if (GetCursorPos(out p)) pressed = new Place { X = p.X, Y = p.Y, At = Environment.TickCount };
    }

    static void NoteKey(uint vk)
    {
        if (vk >= 0x10 && vk <= 0x12 || vk >= 0xA0 && vk <= 0xA5) return;                // Shift, Ctrl, Alt
        if (vk == 0x09 && GetAsyncKeyState(0x11) < 0 && GetAsyncKeyState(0x12) < 0) shortcut = Environment.TickCount | 1;      // Ctrl+Alt+Tab: the other monitor
        if (winDown)
        {
            // arrows, digits, Tab, Esc change the focus or the workspace and open nothing
            if (vk >= 0x25 && vk <= 0x28 || vk >= 0x30 && vk <= 0x39 || vk == 0x09 || vk == 0x1B) { pressed = null; Cover.Forget(); } else Note();
        }
        else
        {
            if (!(GetAsyncKeyState(0x11) < 0 && GetAsyncKeyState(0x12) < 0)) shortcut = 0;       // typing: the last shortcut is over
            if (vk == 0x0D) Enter();
        }
    }

    static volatile int pressedAt = Environment.TickCount;
    public static int SinceKey { get { return unchecked(Environment.TickCount - pressedAt) & int.MaxValue; } }        // ms since the last key, for AdminPrompt.cs

    static volatile int entered;

    // In the launcher it starts a program, which belongs where the mouse is now, like with a shortcut. Elsewhere Enter says
    // nothing about that.
    static void Enter()
    {
        POINT p;
        Cover.PrepareAtMouse();
        pressed = null;
        entered = Environment.TickCount | 1;
        IntPtr front = GetForegroundWindow();
        if (!GetCursorPos(out p)) return;
        var here = new Place { X = p.X, Y = p.Y, At = Environment.TickCount };
        System.Threading.ThreadPool.QueueUserWorkItem(delegate { if (LauncherFocus.IsLauncher(front) && pressed == null) pressed = here; });      // not in the keyboard hook
    }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    static volatile int shortcut;                                // when Windows or Ctrl+Alt was last pressed or let go

    // a Win+... or Ctrl+Alt+... shortcut right now, or just before
    public static bool ShortcutNow { get { int t = shortcut; return winDown || GetAsyncKeyState(0x11) < 0 && GetAsyncKeyState(0x12) < 0 || t != 0 && unchecked(Environment.TickCount - t) < 1000; } }

    // a shortcut or Enter in the last seconds: a window that opens now was probably asked for
    public static bool Launching { get { int x, y, e = entered; return Pressed(out x, out y) || e != 0 && unchecked(Environment.TickCount - e) < 6000; } }

    // the mouse position at a shortcut of the last seconds; false: none
    public static bool Pressed(out int x, out int y)
    {
        var p = pressed;
        bool recent = p != null && unchecked(Environment.TickCount - p.At) < 6000;
        x = recent ? p.X : 0; y = recent ? p.Y : 0;
        return recent;
    }

    static IntPtr Hook(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
            if ((k.flags & LLKHF_INJECTED) != 0 && k.extraInfo == Mark) return CallNextHookEx(hook, code, wParam, lParam);
            bool down = (int)wParam == WM_KEYDOWN || (int)wParam == WM_SYSKEYDOWN;

            var talk = Talk;
            if (talk != null && talk(k.vkCode, down)) return (IntPtr)1;
            if (down) pressedAt = Environment.TickCount;
            if (k.vkCode == VK_LWIN || k.vkCode == VK_RWIN)
            {
                shortcut = Environment.TickCount | 1;
                if (down)
                {
                    // noted here already: another program's hook may keep the shortcut's own key from this one
                    if (!winDown) { winDown = true; comboUsed = false; Note(); WinDrag.Win(true); }
                    else if (!WinDrag.Ready) WinDrag.Win(true);          // the key repeats: something had made it stop listening
                }
                else
                {
                    bool lone = winDown && !comboUsed;
                    winDown = false;
                    WinDrag.Win(false);
                    var alone = lone ? Alone : null;
                    if (!lone || !KeepStartKey || alone != null)
                    {
                        // swallow this Win-up and replay it after the mask key
                        var inputs = new INPUT[3];
                        inputs[0] = Key(VK_MASK, 0);
                        inputs[1] = Key(VK_MASK, KEYEVENTF_KEYUP);
                        inputs[2] = Key((ushort)k.vkCode, KEYEVENTF_KEYUP);
                        SendInput(3, inputs, Marshal.SizeOf(typeof(INPUT)));
                        if (alone != null) alone();                  // only a message to another thread
                        return (IntPtr)1;
                    }
                }
            }
            else if (down)
            {
                // Win+L: the lock screen got its "up", and this one never heard of it
                if (winDown && k.vkCode != VK_MASK && GetAsyncKeyState((int)VK_LWIN) >= 0 && GetAsyncKeyState((int)VK_RWIN) >= 0) { winDown = false; WinDrag.Win(false); }
                if (winDown) comboUsed = true;
                NoteKey(k.vkCode);
                var take = Take;
                if (take != null)
                {
                    int now = Environment.TickCount;
                    if (k.vkCode == taken && unchecked(now - takenAt) < 1500) { takenAt = now; return (IntPtr)1; }
                    taken = 0;
                    if (take(k.vkCode, winDown)) { taken = k.vkCode; takenAt = now; return (IntPtr)1; }
                }
            }
            else if (taken != 0 && k.vkCode == taken) { taken = 0; return (IntPtr)1; }
        }
        return CallNextHookEx(hook, code, wParam, lParam);
    }

    static INPUT Key(uint vk, uint flags)
    {
        var i = new INPUT { type = 1 };
        i.ki.wVk = (ushort)vk;
        i.ki.dwFlags = flags | (vk == VK_LWIN || vk == VK_RWIN ? 1u : 0u);   // Win keys are extended keys
        i.ki.dwExtraInfo = Mark;
        return i;
    }
}
