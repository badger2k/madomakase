// FileSearch: Flow Launcher looks for files with Everything (voidtools.com) instead of Windows' index: every file on every drive, by any
// part of its name, at once. Flow Launcher knows Everything itself (its plugin "Explorer"); here only its two settings are changed, and
// Everything is started. Settings > Software and Tools, the quick start guide, Health and "mado software everything".
//
// The settings are Flow Launcher's own file, which it writes when it ends: so it is ended first and started again after. What was chosen
// before is kept in settings.json ("everything_before"), for switching it off and for the uninstaller (Restore-Launcher).
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

static class FileSearch
{
    const string Before = "everything_before";
    static string Folder(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }
    static string FlowExe { get { return Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "FlowLauncher", "Flow.Launcher.exe"); } }
    static string Explorer { get { return Path.Combine(Folder(Environment.SpecialFolder.ApplicationData), "FlowLauncher", "Settings", "Plugins", "Flow.Launcher.Plugin.Explorer", "Settings.json"); } }
    // which way it looks for names, and which way it lists a folder. 0: Windows' index, 1: Everything
    static readonly string[] Ways = { "IndexSearchEngine", "PathEnumerationEngine" };

    public static bool Flow { get { return !JustBar.On && File.Exists(FlowExe); } }      // one that is there in Just features and bar is not ours to set up

    // null: not on this PC
    public static string Exe
    {
        get
        {
            return new[] { Folder(Environment.SpecialFolder.ProgramFiles), Folder(Environment.SpecialFolder.ProgramFilesX86), Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "Programs") }
                .Select(f => Path.Combine(f, "Everything", "Everything.exe"))
                .Concat(new[] { Path.Combine(Folder(Environment.SpecialFolder.UserProfile), "scoop", "apps", "everything", "current", "Everything.exe") }).FirstOrDefault(File.Exists);
        }
    }

    public static bool On { get { try { return File.Exists(Explorer) && Json.Int(Json.Get(Json.ReadFile(Explorer), Ways[0]), 0) == 1; } catch { return false; } } }

    // Takes a moment; throws where it did not work.
    public static void Use(bool on)
    {
        string exe = Exe;
        if (!Flow) throw new InvalidOperationException("Flow Launcher is not installed");
        if (on && exe == null) throw new InvalidOperationException("Everything is not on this PC yet");
        // it has to run, or Flow Launcher finds nothing. "-startup": without its window
        if (on && !GlazeIpc.Running("Everything")) using (Process.Start(new ProcessStartInfo(exe, "-startup") { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) })) { }
        if (on == On) return;

        var running = GlazeIpc.Mine("Flow.Launcher");
        foreach (var p in running) using (p) try { p.Kill(); p.WaitForExit(5000); } catch { }
        try
        {
            var flow = File.Exists(Explorer) ? Json.ReadFile(Explorer) : new Dictionary<string, object>();
            var s = HelperSettings.Load();
            var was = Json.Get(s, Before);
            if (on) s[Before] = Ways.ToDictionary(w => w, w => (object)Json.Int(Json.Get(flow, w), 0));
            else s.Remove(Before);
            foreach (string w in Ways) flow[w] = on ? 1 : Json.Int(Json.Get(was, w), 0);
            if (on) flow["EverythingInstalledPath"] = exe;
            Directory.CreateDirectory(Path.GetDirectoryName(Explorer));
            HelperSettings.Save(s);
            Json.WriteFile(Explorer, flow);
        }
        finally
        {
            // GlazeWM starts it with normal rights, as it does when you sign in
            if (running.Count > 0 && !(GlazeIpc.Running("glazewm") && GlazeIpc.Command("shell-exec " + FlowExe)))
                try { using (Process.Start(new ProcessStartInfo(FlowExe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(FlowExe) })) { } } catch { }
        }
    }
}
