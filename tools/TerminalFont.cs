// TerminalFont: gives Windows Terminal a font that was only just installed, without "font not found".
//
// Windows Terminal reads the list of fonts once, when it starts. Set right after its installation, the font is unknown to
// every Terminal that is already running (also the one the setup runs in), which then shows a warning. So whoever installs
// the font notes it in settings.json, and MadomakaseHelper sets it when the Terminals from before are closed. It waits on the
// processes themselves: no timer.
//   "terminal_font": { "face": "JetBrainsMono NF", "since": <UTC, file time>, "tell": true }
// Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

public static class TerminalFont
{
    public const string Key = "terminal_font";

    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr process, out long created, out long ended, out long kernel, out long user);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    sealed class Exit : WaitHandle { public Exit(IntPtr process) { SafeWaitHandle = new SafeWaitHandle(process, true); } }

    // the Terminals of this user's session that started before then; these rights are enough for one that runs as admin, too
    static List<WaitHandle> Before(long time)
    {
        var list = new List<WaitHandle>();
        int session;
        using (var me = Process.GetCurrentProcess()) session = me.SessionId;
        foreach (var p in Process.GetProcessesByName("WindowsTerminal"))
            using (p)
            {
                if (p.SessionId != session) continue;
                IntPtr h = OpenProcess(0x101000 /* wait, ask for times */, false, p.Id);
                if (h == IntPtr.Zero) continue;
                long created, a, b, c;
                if (GetProcessTimes(h, out created, out a, out b, out c) && created < time) list.Add(new Exit(h)); else CloseHandle(h);
            }
        return list;
    }

    // Does a Terminal run that does not know a font installed now?
    public static bool MustWait
    {
        get
        {
            var l = Before(DateTime.UtcNow.ToFileTimeUtc());
            foreach (var h in l) h.Dispose();
            return l.Count > 0;
        }
    }

    // for the helper; tell: says that it waits, when the user chose the font just now
    public static void Later(Dictionary<string, object> settings, string face, bool tell)
    {
        settings[Key] = new Dictionary<string, object> { { "face", face }, { "since", DateTime.UtcNow.ToFileTimeUtc() }, { "tell", tell } };
    }

    // ---- in the helper
    static Action<string> log = delegate { };
    static Action<string, string> say;
    static long waiting;

    public static void Start(Action<string> logger, Action<string, string> tell) { log = logger; say = tell; LoadSettings(); }

    public static void LoadSettings()
    {
        try
        {
            var note = Json.Get(HelperSettings.Load(), Key);
            string face = Json.Get(note, "face") as string;
            long since = (long)Json.Num(Json.Get(note, "since"), 0);
            if (face == null || since == 0) { waiting = 0; return; }
            if (Interlocked.Exchange(ref waiting, since) == since) return;
            bool tell = Json.Bool(Json.Get(note, "tell"), false);
            var t = new Thread(delegate() { Wait(face, since, tell); }, 128 * 1024);
            t.IsBackground = true;
            t.Start();
        }
        catch (Exception e) { log(ErrorLog.Add("terminal font", e)); }
    }

    static void Wait(string face, long since, bool tell)
    {
        try
        {
            var before = Before(since);
            if (before.Count > 0)
            {
                log("terminal font: waits for " + before.Count + " Windows Terminal to close");
                if (tell && say != null) say("Windows Terminal", Lang.X("Gets the new font once all its windows are closed"));
            }
            foreach (var h in before) { h.WaitOne(); h.Dispose(); }
            if (Interlocked.Read(ref waiting) != since) return;                         // another font was chosen meanwhile
            var s = HelperSettings.Load();
            if ((long)Json.Num(Json.Get(Json.Get(s, Key), "since"), 0) != since) return;
            Terminals.ChangeFont(f => f["face"] = face);
            s.Remove(Key);
            HelperSettings.Save(s);
            log("terminal font: " + face);
        }
        catch (Exception e) { log(ErrorLog.Add("terminal font", e)); }
    }

}
