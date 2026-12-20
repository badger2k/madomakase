// Launcher: "OmarchyHelper.exe --launcher" (Win+Space) opens the launcher chosen in Settings > Bar.
//
// Flow Launcher: started, which makes the running copy show its search box. YASB's Quick Launch: has no command, only
// a hotkey, and Windows gives no program Win+Space, so a key no keyboard has (Ctrl+Shift+F20) is pressed for it. Shift
// is needed: while Win is held, Windows does not deliver Win+F20 or Win+Ctrl+F20. The program that gets a hotkey may
// take the foreground, so its search box has the focus. Without a running YASB: Flow Launcher.
// Part of OmarchyHelper. C# 5, ASCII only.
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
        try { quick = BarConfig.QuickLaunch(Json.ReadFile(HelperSettings.LayoutFile)); } catch { }
        if (quick && Running("yasb")) { WinKeyMask.Press(VK_CONTROL, VK_SHIFT, VK_F20); return 0; }
        try
        {
            string flow = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlowLauncher", "Flow.Launcher.exe");
            Process.Start(new ProcessStartInfo(flow) { UseShellExecute = false }).Dispose();
            return 0;
        }
        catch { return 1; }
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
        Process.Start(new ProcessStartInfo(flow) { UseShellExecute = false }).Dispose();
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
        var found = Process.GetProcessesByName(name);
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    }
}