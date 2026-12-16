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

    static bool Running(string name)
    {
        var found = Process.GetProcessesByName(name);
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    }
}