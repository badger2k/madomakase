// BarKeys: the shortcuts of "Just features and bar" (JustBar.cs), where no GlazeWM takes them. They are in keys.yaml in the helper's folder,
// written as in GlazeWM's config.yaml, so that Settings > Keybindings, the sheet of shortcuts and the setup need nothing of their own.
//
// Each is a hotkey of Windows (RegisterHotKey): nothing runs until it is pressed. Windows keeps some combinations with the Win key for
// itself (Win+A, Win+K, Win+Shift+S ...) and refuses them; only if there are such, the keyboard hook of WinKeyMask.cs runs, too, and takes them before
// Windows sees them. A Win key pressed alone opens Start as always.
// Part of MadomakaseHelper, on its UI thread. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

static class BarKeys
{
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    const uint ALT = 1, CONTROL = 2, SHIFT = 4, WIN = 8, NOREPEAT = 0x4000;

    static Action<string> log = delegate { };
    static Ear ear;
    static FileWatch watch;
    static List<Binding> mine = new List<Binding>();             // the number in this list is the id of the hotkey
    static volatile Dictionary<uint, string> refused = new Dictionary<uint, string>();      // modifiers << 16 | key -> command, for the hook
    static bool hooked;

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        ear = new Ear();
        Load();
        watch = new FileWatch(HelperSettings.GlazeConfig, SynchronizationContext.Current, Load);
    }

    sealed class Ear : NativeWindow
    {
        public Ear() { CreateHandle(new CreateParams { Caption = "madomakase keys", Parent = new IntPtr(-3) /* only for messages */ }); }
        protected override void WndProc(ref Message m)
        {
            int id = m.WParam.ToInt32();
            if (m.Msg == 0x312 /* WM_HOTKEY */ && id >= 0 && id < mine.Count) Run(mine[id].Command);
            else base.WndProc(ref m);
        }
    }

    static void Load()
    {
        try
        {
            for (int i = 0; i < mine.Count; i++) UnregisterHotKey(ear.Handle, i);
            mine = Keybinds.Load();
            var rest = new Dictionary<uint, string>();
            for (int i = 0; i < mine.Count; i++)
            {
                var b = mine[i];
                uint vk = Vk(b.Key), with = (b.Alt ? ALT : 0) | (b.Ctrl ? CONTROL : 0) | (b.Shift ? SHIFT : 0) | (b.Win ? WIN : 0);
                if (vk == 0) { log("shortcut " + b.Combo + ": no such key"); continue; }
                if (!RegisterHotKey(ear.Handle, i, with | NOREPEAT, vk)) rest[with << 16 | vk] = b.Command;
            }
            refused = rest;
            log("shortcuts: " + mine.Count + ", " + rest.Count + " of them Windows keeps for itself, taken with the keyboard hook");
            if (rest.Count == 0 || hooked) return;
            WinKeyMask.KeepStartKey = true;
            WinKeyMask.Take = Take;
            hooked = WinKeyMask.Start();
            if (!hooked) log("shortcuts: the keyboard hook failed");
        }
        catch (Exception e) { log(ErrorLog.Add("shortcuts", e)); }
    }

    // GlazeWM's names of keys (Keybinds.Keys)
    static readonly Dictionary<string, uint> named = new Dictionary<string, uint>
    {
        { "enter", 0x0D }, { "space", 0x20 }, { "tab", 0x09 }, { "escape", 0x1B }, { "back", 0x08 }, { "delete", 0x2E }, { "insert", 0x2D }, { "home", 0x24 }, { "end", 0x23 },
        { "page_up", 0x21 }, { "page_down", 0x22 }, { "left", 0x25 }, { "up", 0x26 }, { "right", 0x27 }, { "down", 0x28 }, { "print_screen", 0x2C },
        { "volume_mute", 0xAD }, { "volume_down", 0xAE }, { "volume_up", 0xAF }, { "media_next_track", 0xB0 }, { "media_prev_track", 0xB1 }, { "media_play_pause", 0xB3 }
    };
    public static uint Vk(string name)
    {
        uint vk;
        if (named.TryGetValue(name, out vk)) return vk;
        var m = Regex.Match(name, @"\A(f|numpad)(\d{1,2})\z");
        if (m.Success) { uint n = uint.Parse(m.Groups[2].Value); return m.Groups[1].Value == "f" ? n >= 1 && n <= 24 ? 0x6F + n : 0 : n <= 9 ? 0x60 + n : 0; }
        return (uint)Keybinds.Vk(name);
    }

    // In the keyboard hook, which every key of every program waits for: only a look into a list. True: Windows and the others do not get it
    static bool Take(uint vk, bool win)
    {
        var all = refused;
        if (all.Count == 0) return false;
        uint with = (win ? WIN : 0) | (GetAsyncKeyState(0x12) < 0 ? ALT : 0) | (GetAsyncKeyState(0x11) < 0 ? CONTROL : 0) | (GetAsyncKeyState(0x10) < 0 ? SHIFT : 0);
        string command;
        if (!all.TryGetValue(with << 16 | vk, out command)) return false;
        Run(command);
        return true;
    }

    // What GlazeWM calls "shell-exec [--hide-window] <program> <arguments>"; its other commands are about windows and do nothing here
    static void Run(string command)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            // the program that got the last key may put a window in front: with a hook that is not us, but it can become us
            WinKeyMask.TapMaskKey();
            foreach (var one in command.Split(new[] { " ; " }, StringSplitOptions.RemoveEmptyEntries))
                try { Exec(one.Trim()); } catch (Exception e) { log(ErrorLog.Add("shortcut", e)); }
        });
    }

    static void Exec(string command)
    {
        var m = Regex.Match(command, "\\Ashell-exec\\s+(--hide-window\\s+)?(?:\"([^\"]+)\"|(\\S+))\\s*(.*)\\z");
        if (!m.Success) return;
        // split first, then the variables: the user's folder may have a blank in its name
        string program = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value, rest = m.Groups[4].Value;
        // C:\Program Files\x.exe without quotes: as far as it is a file
        for (var more = Regex.Match(rest, @"\A(\S+)\s*(.*)\z"); !m.Groups[2].Success && Path.IsPathRooted(Real(program)) && !File.Exists(Real(program)) && more.Success; more = Regex.Match(rest, @"\A(\S+)\s*(.*)\z"))
        {
            string longer = program + " " + more.Groups[1].Value;
            if (!Exists(longer, more.Groups[2].Value)) break;
            program = longer; rest = more.Groups[2].Value;
        }
        program = Real(program);
        switch (program.ToLowerInvariant())
        {
            case "explorer": case "explorer.exe": program = Trusted.Explorer; break;
            case "pwsh": case "pwsh.exe": program = Trusted.Pwsh; break;
            case "powershell": case "powershell.exe": program = Trusted.PowerShell; break;
        }
        Process p = Process.Start(new ProcessStartInfo(program, Environment.ExpandEnvironmentVariables(rest))
            { UseShellExecute = true, WindowStyle = m.Groups[1].Success ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal });
        if (p != null) p.Dispose();
    }
    static string Real(string s) { return Environment.ExpandEnvironmentVariables(s); }
    // does this, or more of the words after it, name a file?
    static bool Exists(string start, string rest)
    {
        if (File.Exists(Real(start))) return true;
        foreach (var word in rest.Split(' ')) { start += " " + word; if (File.Exists(Real(start))) return true; }
        return false;
    }
}
