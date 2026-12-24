// AdminPrompt: Windows' question for admin rights (UAC) comes to the front. Windows leaves it in the background, as a button that
// blinks on the taskbar, when the program that asks has no window in front: installers that winget starts, tools of the bar. With
// a hidden taskbar nobody sees it, and the program seems to hang.
//
// It only does what a click on that button does. Yes or No is still up to the user, and Windows' own rules for the question stay.
// Not while somebody types, as the next key could answer it, and not over a game. Once: whoever then goes to another window stays
// there. Our own programs name their window when they ask (Elevated.cs), so that Windows does it right by itself.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class AdminPrompt
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern void SwitchToThisWindow(IntPtr h, bool alt);

    public const string Key = "admin_prompt_front";
    const int Quiet = 700;                                          // ms without a key
    static Action<string> log = delegate { };
    static int busy;

    public static void Start(Action<string> logger) { log = logger ?? delegate { }; }

    // every new window comes by here, on the UI thread: the name of its class first, which costs nothing
    public static void OnShow(IntPtr h)
    {
        var s = new StringBuilder(80);
        GetClassName(h, s, 80);
        string name = s.ToString();
        if (!name.StartsWith("$$$Secure UAP", StringComparison.Ordinal) && name != "Credential Dialog Xaml Host") return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            try { Front(h, name); } catch (Exception e) { log(ErrorLog.Add("admin prompt", e)); } finally { busy = 0; }
        });
    }

    // Windows' own program for the question; it runs as the system, so it can only be asked for its name
    static bool Asks(IntPtr h)
    {
        uint pid;
        if (h == IntPtr.Zero || GetWindowThreadProcessId(h, out pid) == 0) return false;
        try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName.Equals("consent", StringComparison.OrdinalIgnoreCase); } catch (ArgumentException) { return false; } catch (InvalidOperationException) { return false; }
    }

    static void Front(IntPtr h, string name)
    {
        if (!Asks(h) || !HelperSettings.Flag(HelperSettings.Load(), Key, true)) return;
        log("admin prompt: " + name);
        int tried = 0;
        for (int i = 0; i < 600 && tried < 4; i++)                  // it goes away by itself after two minutes
        {
            Thread.Sleep(200);
            if (!IsWindowVisible(h) || Asks(GetForegroundWindow())) return;
            if (Fullscreen.Now || WinKeyMask.SinceKey < Quiet) continue;
            WinKeyMask.TapMaskKey();                                // Windows lets only the program with the last input do this
            SwitchToThisWindow(h, true);
            tried++;
            log("admin prompt: to the front, " + tried);
        }
    }
}
