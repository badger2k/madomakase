// Launcher: "MadomakaseHelper.exe --launcher" (Win+Space, Win+S) opens the launcher chosen in Settings > Bar.
//
// Flow Launcher: a second start makes the running copy show its search box, but starting that large program took 0.3 of the 0.4 s
// from the keys to the box. All it does is to open a named pipe of the running one, so that is done here, and Flow Launcher
// is started only where nobody listens there (it does not run, or a later version does it in another way). YASB's Quick Launch: has no command, only
// a hotkey, and Windows gives no program Win+Space, so a key no keyboard has (Ctrl+Shift+F20) is pressed for it. Shift
// is needed: while Win is held, Windows does not deliver Win+F20 or Win+Ctrl+F20. The program that gets a hotkey may
// take the foreground, so its search box has the focus. Without a running YASB: Flow Launcher.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

static class Launcher
{
    const uint VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_F20 = 0x83;

    public static int Open()
    {
        bool quick = false;
        // the word first: reading JSON loads a large part of .NET, which can be felt here
        try { quick = File.ReadAllText(HelperSettings.LayoutFile).Contains("quicklaunch") && BarConfig.QuickLaunch(Json.ReadFile(HelperSettings.LayoutFile)); } catch { }
        if (quick && Running("yasb")) { WinKeyMask.Press(VK_CONTROL, VK_SHIFT, VK_F20); return 0; }
        try { Show(); return 0; }
        catch { return 1; }
    }

    // Windows keeps F21, F22 and F24 for itself while Win is held (touchpads), so with those a shortcut held a little longer would do nothing.
    // Free with and without Win: F13 to F20, F23, Pause.
    // A widget's popup: opens or closes it with keys that only the widget listens to (Ctrl+Shift and one of those). False: it is not on the bar
    public static bool Popup(string widget, uint key)
    {
        if (!BarConfig.OnBar(widget)) return false;
        WinKeyMask.Press(VK_CONTROL, VK_SHIFT, key);
        return true;
    }

    // Win+Shift+C: the calendar of the clock on the bar (Ctrl+Shift+F23; Windows' Copilot key is Win+Shift+F23, without Ctrl). Without one of ours there, its page in Settings
    public static int CalendarPopup()
    {
        if (Running("yasb") && BarConfig.CalendarKey != "") { WinKeyMask.Press(VK_CONTROL, VK_SHIFT, 0x86); return 0; }
        try { using (Process.Start(new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "MadomakaseSettings.exe"), "--page calendar") { UseShellExecute = false })) { } return 0; } catch { return 1; }
    }

    // The contacts (Ctrl+Alt+Shift+F13: no other widget has Alt). Without the widget: where they are switched on
    public static int ContactsPopup()
    {
        if (Running("yasb") && BarConfig.OnBar("contacts")) { WinKeyMask.Press(VK_CONTROL, VK_SHIFT, 0x12, 0x7C); return 0; }
        try { using (Process.Start(new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "MadomakaseSettings.exe"), "--page sync") { UseShellExecute = false })) { } return 0; } catch { return 1; }
    }

    // Alarms, timers and the stopwatch (Ctrl+Alt+Shift+F14). Without the widget: where it is switched on
    public static int TimerPopup()
    {
        if (BarRuns && BarConfig.OnBar("timer")) { WinKeyMask.Press(VK_CONTROL, VK_SHIFT, 0x12, 0x7D); return 0; }
        LayoutToast.Tell("The Timer widget is off", "On: Settings > Bar");
        return 1;
    }
    public static bool BarRuns { get { return Running("yasb"); } }

    // Win+N: the bar's list of notifications (Ctrl+Shift+F15); without it Windows' own, as its Win+N is switched off (setup\Steps.ps1)
    public static int Notifications()
    {
        if (Running("yasb") && Popup("notifications", 0x7E)) return 0;
        try { using (Process.Start(new ProcessStartInfo("ms-actioncenter:") { UseShellExecute = true })) { } return 0; } catch { return 1; }
    }

    // Win+Ctrl+R: Windows' screen recorder, as its own Win+Shift+R opens it. Nothing is recorded before
    // somebody chooses an area and presses Start. The newer address (ms-screenclip://capture/video) is for programs that want the
    // video back: without that it only opens the Snipping Tool's window.
    public static int Record()
    {
        try { using (Process.Start(new ProcessStartInfo("ms-screenclip:?type=recording") { UseShellExecute = true })) { } return 0; }
        catch { LayoutToast.Tell("Windows' recorder did not open", "It is part of the Snipping Tool, in the Microsoft Store"); return 1; }
    }

    static void Show()
    {
        if (Knock()) return;
        string flow = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlowLauncher", "Flow.Launcher.exe");
        Process.Start(new ProcessStartInfo(flow) { UseShellExecute = false }).Dispose();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint pid);

    // Opens and closes Flow Launcher's pipe (SingleInstance.cs there), as its own second start does. Nothing is sent, and whoever
    // is at the other end learns nothing about us (anonymous). The colon in the name is why .NET's own class cannot do it.
    static bool Knock()
    {
        IntPtr box = IntPtr.Zero;
        do box = FindWindowEx(IntPtr.Zero, box, null, "Flow.Launcher"); while (box != IntPtr.Zero && !LauncherFocus.IsLauncher(box));
        if (box == IntPtr.Zero) return false;
        uint pid;
        GetWindowThreadProcessId(box, out pid);
        // Only a program that got the last key may hand the foreground on, and that was GlazeWM: so a key that does nothing first.
        // Without it LauncherFocus does the same, but only once the box is there, 0.1 s later.
        WinKeyMask.TapMaskKey();
        AllowSetForegroundWindow(pid);
        IntPtr pipe = CreateFile(@"\\.\pipe\Flow.Launcher_Unique_Application_Mutex" + Environment.UserName + ":SingeInstanceIPCChannel",
            0x40000000 /* write */, 0, IntPtr.Zero, 3 /* existing */, 0x00100000 /* anonymous */, IntPtr.Zero);
        if (pipe == new IntPtr(-1)) return Marshal.GetLastWin32Error() == 231;      // busy: it is just being shown
        CloseHandle(pipe);
        return true;
    }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    // Flow Launcher's settings window. There is no command for it, only a key in its search box (Ctrl+I, or what is set
    // in its settings): the box is opened and, once it has the keyboard, that key pressed.
    public static int OpenSettings()
    {
        string flow = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlowLauncher", "Flow.Launcher.exe");
        if (!File.Exists(flow)) return 1;
        uint key = 0x49, modifier = VK_CONTROL;
        try
        {
            var s = Json.ReadFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FlowLauncher", "Settings", "Settings.json"));
            var m = Regex.Match(Json.Get(s, "SettingWindowHotkey") as string ?? "", @"^\s*(Ctrl|Alt|Shift)\s*\+\s*([A-Z0-9])\s*$");
            if (m.Success) { key = m.Groups[2].Value[0]; modifier = m.Groups[1].Value == "Alt" ? 0x12u : m.Groups[1].Value == "Shift" ? VK_SHIFT : VK_CONTROL; }
        }
        catch { }
        Show();
        for (int i = 0; i < 100; i++)
        {
            Thread.Sleep(100);
            if (!InFront("Flow.Launcher")) continue;
            Thread.Sleep(250);                                         // the box is there, but not listening yet
            if (!InFront("Flow.Launcher")) continue;
            WinKeyMask.Press(modifier, key);
            return 0;
        }
        return 1;
    }

    static bool InFront(string program)
    {
        uint pid;
        GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName == program; } catch { return false; }
    }

    static bool Running(string name)
    {
        return GlazeIpc.Running(name);
    }
}