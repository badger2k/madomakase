// JustBar: "Just features and bar", the small installation (settings.json "just_bar", chosen in the setup). No GlazeWM, no Flow Launcher,
// no themes and wallpapers, no arranging of windows: Windows looks and works as always, with its own taskbar, and has our bar at the top
// with its widgets.
//   Colours      two sets, light and dark, as Windows' taskbar is (Settings > Personalisation > Colours). Watch hears of a change
//   Shortcuts    in keys.yaml, the helper takes them itself (BarKeys.cs)
//   Notices      Windows shows its own; ours are in the list on the bar (OwnNotices.cs)
//   Bar          at the top, no launcher and no workspaces; the helper keeps its strip free (WorkArea.cs)
// Only the setup switches between the two, as it installs and removes the programs. Whether it is on: HelperSettings.JustBar.
// Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

public static class JustBar
{
    public static bool On { get { return HelperSettings.JustBar; } }

    // what starts it all at the sign-in, in the Startup folder
    public static string Link { get { return On ? "madomakase.lnk" : "GlazeWM.lnk"; } }

    // what is not in it: pages of Settings (Page.Key), their commands in mado, widgets, groups and single shortcuts of the catalog, rows of a page
    static readonly string[] pages = { "themes", "modes", "wallpaper", "dock", "windows", "workspaces" };
    static readonly string[] commands = { "theme", "font", "wallpaper", "windows", "workspaces", "modes", "mac-mode", "windows-mode", "dock" };
    static readonly string[] widgets = { "launcher", "workspaces" };
    static readonly string[] groups = { "Layout", "Window", "Focus", "Move", "Monitor", "Resize", "Workspace", "GlazeWM" };
    static readonly string[] actions = { "Launcher", "Theme picker", "Next wallpaper", "Windows taskbar hidden / shown", "Dock on / off", "App menu", "Mac Mode on / off", "Windows Mode on / off" };
    static readonly string[] rows = { "bar|Launcher", "bar|Position", "bar|Shape of the workspaces", "notifications|Shown by" };
    public static bool HasRow(string page, string label) { return HasPage(page) && (!On || !rows.Contains(page + "|" + label)); }
    // what an agent makes under Make your own: a theme and a rule for windows need the parts that are not there
    public static bool HasKind(string kind) { return !On || kind != "theme" && kind != "rule"; }
    public static bool HasGuide(string key) { return !On || key != "modes" && key != "windows" && key != "workspaces" && key != "apps"; }        // pages of the quick start guide
    public static bool HasPage(string key) { return !On || !pages.Contains(key); }
    public static bool HasCommand(string name) { return !On || !commands.Contains(name); }
    public static bool HasWidget(string id) { return !On || !widgets.Contains(id); }
    public static bool HasAction(string group, string name) { return !On || !groups.Contains(group) && !actions.Contains(name); }

    // ---------------------------------------------------------------- light and dark
    // base_00 .. base_0f, as in themes.json
    static readonly string[] Dark = { "#1a1a1a", "#202020", "#383838", "#858585", "#ababab", "#f0f0f0", "#f7f7f7", "#ffffff", "#ff6b6b", "#ffa94d", "#ffd166", "#6ccb5f", "#56d4dd", "#60cdff", "#c79bff", "#c98a6b" };
    static readonly string[] Light = { "#ffffff", "#f3f3f3", "#d9d9d9", "#6e6e6e", "#575757", "#1b1b1b", "#111111", "#000000", "#c42b1c", "#b85c00", "#8a5a00", "#0f7b0f", "#007a85", "#005fb8", "#7a3db8", "#8e562e" };

    const string Colours = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    // "Windows mode", the one of the taskbar; an older Windows has only the one for apps
    static bool IsLight
    {
        get
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Colours))
            {
                object v = k == null ? null : k.GetValue("SystemUsesLightTheme") ?? k.GetValue("AppsUseLightTheme");
                return !(v is int) || (int)v != 0;
            }
        }
    }

    public static void WritePalette()
    {
        var set = IsLight ? Light : Dark;
        var now = new Dictionary<string, object>();
        for (int i = 0; i < 16; i++) now["base_" + i.ToString("x2")] = set[i];
        string file = HelperSettings.Palette;
        try { if (Json.Get(Json.ReadFile(file), "base_00") as string == set[0] && Json.Get(Json.ReadFile(file), "base_0f") as string == set[15]) return; } catch { }
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        Json.WriteFile(file, now);
    }

    // in the helper: sleeps until Windows changes its colours
    [DllImport("advapi32.dll")] static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool subtree, uint filter, SafeWaitHandle done, bool asynchronous);
    public static void Watch(Action<string> log)
    {
        new Thread(delegate()
        {
            bool light = IsLight;
            while (true)
            {
                try
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(Colours))
                    using (var changed = new AutoResetEvent(false))
                        while (RegNotifyChangeKeyValue(k.Handle, false, 4 /* a value was set */, changed.SafeWaitHandle, true) == 0)
                        {
                            // after asking: no change is missed
                            if (light != IsLight) { light = !light; BarConfig.Write(); log("colours: " + (light ? "light" : "dark") + ", as in Windows"); }
                            changed.WaitOne();
                            Thread.Sleep(200);                           // Windows sets several at once
                        }
                }
                catch (Exception e) { log(ErrorLog.Add("light and dark", e)); }
                Thread.Sleep(600000);
            }
        }) { IsBackground = true, Name = "light and dark", Priority = ThreadPriority.BelowNormal }.Start();
    }

    // ---------------------------------------------------------------- the bar
    // At the sign-in GlazeWM starts it otherwise
    public static void StartBar()
    {
        string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "YASB", "yasb.exe");
        if (GlazeIpc.Running("yasb") || !File.Exists(exe)) return;
        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false }).Dispose();
    }
}
