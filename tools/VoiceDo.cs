// VoiceDo: what becomes of something that was said (Voice.cs): a text where the cursor is, or a task, a timer, an alarm, an event, a question to the AI,
// a command from a fixed list (VoiceWords.cs). Everything but a text can be taken back while the pill is there.
// Never an Enter, and never a program or a command line from what was said: only what stands here. Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static partial class Voice
{
    static Action undo;                                                                        // takes back what was done last
    static string asText;                                                                      // what was said, where it may have been meant as a text

    static void Said(string said)
    {
        var s = HelperSettings.Load();
        said = VoiceText.Clean(said, s);
        if (said == "") { Say("Nothing was understood", "", 2.5); return; }
        var w = plain ? new VoiceWords.Said { Text = said } : VoiceWords.Sort(said, DateTime.Now, VoiceSettings.Sorts(s), VoiceSettings.Commands(s), VoiceSettings.Changes(s) && !Ai.Off, VoiceOwn.Of(s));
        asText = VoiceSettings.Signs(s) ? VoiceText.Signs(said) : said;
        if (w.Kind == "change")
        {
            string marked = VoiceKeys.Ready() && !VoiceKeys.Higher(front) && GetForegroundWindow() == front ? VoiceClip.Marked() : null;
            if (marked != null) { Hide(); VoiceChange.Open(marked, w.Text, front); return; }
            if (!w.Maybe) { Say("No text is marked", "Mark the text first, then say what should change", 4, Text()); return; }
            w = new VoiceWords.Said { Text = said };
        }
        if (w.Kind == "text") w.Text = asText;
        switch (w.Kind)
        {
            case "text": Type(w.Text); return;
            case "task": Task(w, false); return;
            case "aitask": Task(w, true); return;
            case "own": { var c = VoiceOwn.Load(s).FirstOrDefault(x => x.Id == w.Command); if (c != null) { Own(c, true); return; } break; }
            case "timer": case "alarm": Ring(w); return;
            case "event": Event(w); return;
            case "ask": Ask(w.Text); return;
            case "command": if (Run(w.Command, w.With)) return; break;
        }
        Say("This command is not known", w.Text == "" ? said : w.Text, 5, Text());
    }

    static Button Text() { return new Button { Name = Lang.X("As text"), What = AsText }; }
    static Button Back() { return new Button { Name = Lang.X("Undo"), What = TakeBack }; }

    // done: the pill says it, with the way back
    static void Done(string what, string text, Action back, bool words)
    {
        undo = back;
        var b = new List<Button>();
        if (back != null) b.Add(Back());
        if (words) b.Add(Text());
        Say(what, text, back == null ? 2.5 : 6, b.ToArray());
    }

    static void TakeBack()
    {
        var u = undo;
        undo = null; asText = null;
        if (u == null) { Hide(); return; }
        u();
        Say("Taken back", "", 1.5);
    }
    static void AsText()
    {
        string t = asText;
        var u = undo;
        undo = null;
        if (u != null) u();
        if (t != null) Type(t);
    }

    // ---------------------------------------------------------------- a text
    static IntPtr last; static int lastAt;

    static void Type(string text)
    {
        // in one of our fields a time as its reader knows it: "half past eight" is 8:30
        bool clicked = (GetAsyncKeyState(1) & 1) != 0;                                         // since it was asked the last time
        if (plain) text = VoiceWords.Times(text.Replace('\n', ' '), DateTime.Now).Trim();
        // an Enter could send it off: with several lines it goes in as a whole, as from the clipboard. A terminal would run each line
        else if (text.Contains("\n") && VoiceChange.IsTerminal(front)) text = System.Text.RegularExpressions.Regex.Replace(text, "\\s*\\n\\s*", " ");
        IntPtr now = GetForegroundWindow();
        // right after the last one, with no key and no click since: a space between them
        bool on_ = now == last && !others && !clicked && unchecked(Environment.TickCount - lastAt) < 120000;
        string why = now != front ? "Another window is in front now" : VoiceKeys.Higher(now) ? "This window runs with admin rights" : !VoiceKeys.Ready() ? "A key was still held" : "";
        bool lines = text.Contains("\n");
        if (why == "" && lines) VoiceClip.Paste((on_ && text[0] != '\n' ? " " : "") + text.Replace("\n", "\r\n"));
        if (why == "" && (lines || VoiceKeys.Type((on_ ? " " : "") + text)))
        {
            last = now; lastAt = Environment.TickCount; others = false; GetAsyncKeyState(1);
            Hide();
            return;
        }
        last = IntPtr.Zero;
        VoiceClip.Set(text);
        Say("In the clipboard: paste it with Ctrl+V", why == "" ? "The window did not take it" : why, 5);
    }

    // ---------------------------------------------------------------- tasks, timers, events
    static void Task(VoiceWords.Said w, bool ai)
    {
        if (ai && Ai.Off) { Say("AI is switched off", "On: Settings > AI", 4, Text()); return; }
        string id = Guid.NewGuid().ToString("N");
        var ask = new Dictionary<string, object> { { "do", "add" }, { "as", id }, { "text", w.Text }, { "when", w.When }, { "ai", ai } };
        if (!Remind.Asks(ask)) { ask["when"] = ""; if (!Remind.Asks(ask)) { Say("The task was not saved", w.Text, 5, Text()); return; } w.When = ""; }
        string due = Remind.DueText(id);
        Done(ai ? "New task for the AI" : "New task", w.Text + (due == "" ? "" : "  \u00b7  " + due), () => Remind.Asks(new Dictionary<string, object> { { "do", "remove" }, { "id", id } }), true);
    }

    static void Ring(VoiceWords.Said w)
    {
        string id = Guid.NewGuid().ToString("N");
        bool timer = w.Kind == "timer";
        var ask = timer ? new Dictionary<string, object> { { "do", "timer" }, { "as", id }, { "words", (w.When + " " + w.Text).Trim() } }
            : new Dictionary<string, object> { { "do", "alarm" }, { "as", id }, { "time", w.When }, { "days", w.With }, { "text", w.Text } };
        if (!Timers.Asks(ask)) { Say(timer ? "The timer was not started" : "The alarm was not set", w.Text, 5, Text()); return; }
        Done(timer ? "Timer" : "Alarm", string.Join("  \u00b7  ", new[] { w.When, timer ? "" : Timers.DaysText(w.With), w.Text }.Where(x => x != "")), () => Timers.Asks(new Dictionary<string, object> { { "do", "remove" }, { "id", id } }), true);
    }

    static void Event(VoiceWords.Said w)
    {
        var e = CalendarEdit.Read(w.Text, DateTime.Now, null);
        string title = e.Title;
        // without a calendar of one's own it is a task, which is better than nothing
        if (!TaskSync.HasCalendar(TaskSync.Load(HelperSettings.Load()))) { Task(new VoiceWords.Said { Text = title, When = e.Start.ToString(e.Day ? "d.M." : "d.M. 'um' H:mm", System.Globalization.CultureInfo.InvariantCulture) }, false); return; }
        state = 2; Draw();                                                                     // the server may take a moment
        ThreadPool.QueueUserWorkItem(delegate
        {
            Dictionary<string, object> back = null;
            string wrong = "";
            try { back = CalendarEdit.Do(CalendarEdit.Asked(e)); } catch (Exception x) { wrong = CalendarEdit.Explain(x); }
            OnUi(delegate
            {
                if (state != 2) return;
                if (wrong != "") { Say("The event was not saved", wrong, 6, Text()); return; }
                Done("New event", title + "  \u00b7  " + e.Start.ToString(e.Day ? "ddd d MMM" : "ddd d MMM, HH:mm"), () => ThreadPool.QueueUserWorkItem(delegate
                {
                    try { CalendarEdit.Do(new Dictionary<string, object> { { "do", "undo" }, { "undo", back } }); } catch (Exception x) { string t = CalendarEdit.Explain(x); OnUi(() => Say("The event is still there", t, 6)); }
                }), true);
            });
        });
    }

    // ---------------------------------------------------------------- a question
    static void Ask(string question)
    {
        if (Ai.Off) { Say("AI is switched off", "On: Settings > AI", 4, Text()); return; }
        if (!AiLaunch.OnBar || !Launcher.BarRuns) { Say("The AI widget is off", "On: Settings > Bar", 4, Text()); return; }
        if (!AiLaunch.AskFromHere(question)) { Say("No AI is chosen that answers here", "Settings > AI", 4, Text()); return; }
        Done("Asked the AI", question, () => Helper("--ai stop"), true);
    }

    // ---------------------------------------------------------------- the user's own commands (VoiceOwn.cs): only what was fixed there, never a word of what was said
    static void Own(VoiceOwn.Command c, bool spoken)
    {
        string title = VoiceOwn.Ways(c.Say).First(), with = c.With.Trim(), wrong = VoiceOwn.Check(c, new List<VoiceOwn.Command>());
        var words = spoken ? new[] { Text() } : new Button[0];
        if (wrong != null) { Say(title, wrong, 6, words); return; }
        switch (c.Do)
        {
            case "text": asText = null; Type(c.With.Replace("\r", "")); return;
            case "ask": Ask(with); return;
            case "task":
            {
                string when, text = Remind.Understood(with, true, DateTime.Now, out when);
                Task(new VoiceWords.Said { Text = text, When = when }, true);
                return;
            }
            case "keys":
            {
                var b = VoiceOwn.Keys(with);
                uint key = BarKeys.Vk(b.Key);
                if (key == 0) { Say(title, "No keys that can be pressed. For example Ctrl+Shift+M", 5, words); return; }
                if (!VoiceKeys.Ready()) return;
                if (GetForegroundWindow() != front) { Say("Another window is in front now", title, 4); return; }
                if (VoiceKeys.Higher(front)) { Say("This window runs with admin rights", title, 4); return; }
                WinKeyMask.Press(new[] { b.Win ? 0x5Bu : 0, b.Ctrl ? 0x11u : 0, b.Alt ? 0x12u : 0, b.Shift ? 0x10u : 0, key }.Where(k => k != 0).ToArray());
                Done(title, b.Pretty, null, false);
                return;
            }
            case "open":
            {
                string what = VoiceOwn.IsAddress(with) ? with : Environment.ExpandEnvironmentVariables(with);
                try { using (Process.Start(new ProcessStartInfo(what) { UseShellExecute = true, WorkingDirectory = VoiceOwn.IsAddress(with) || !File.Exists(what) ? "" : Path.GetDirectoryName(what) })) { } }
                catch (System.ComponentModel.Win32Exception e) { Say(title, e.Message, 6); return; }
                Done(title, "", null, spoken);
                return;
            }
            case "tool":
            {
                // looked at anew each time: it may have been changed since it was chosen
                var tool = Own_(with);
                if (tool == null) { Say(title, "There is no such tool", 5); return; }
                if (tool.Wrong.Count > 0) { Say(title, global::Own.Said(tool.Wrong[0]), 7); return; }
                Work(title, Trusted.Pwsh, "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(tool.Place, "run.ps1") + "\"", spoken);
                return;
            }
            case "mado": Work(title, Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), @"bin\mado.exe"), System.Text.RegularExpressions.Regex.Replace(with, @"\A(?i:mado)\s+", ""), spoken); return;
        }
    }
    static global::Own.Item Own_(string id) { return global::Own.All("tool").FirstOrDefault(t => t.Id == id); }

    // without a window; what it says at the end is on the sign, and a fault, too. Nobody is there to answer a question, so it gets none
    static void Work(string title, string program, string args, bool spoken)
    {
        Done(title, "...", null, spoken);
        ThreadPool.QueueUserWorkItem(delegate
        {
            string said = "", bad = ""; int code = 0; bool over = true;
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(program, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) }))
                {
                    p.StandardInput.Close();
                    p.OutputDataReceived += (o, e) => { if (!string.IsNullOrWhiteSpace(e.Data) && said.Length < 300) said = e.Data.Trim(); };
                    p.ErrorDataReceived += (o, e) => { if (!string.IsNullOrWhiteSpace(e.Data) && bad == "") bad = e.Data.Trim(); };
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    over = p.WaitForExit(60000);                                               // what takes longer goes on by itself
                    if (over) { p.WaitForExit(); code = p.ExitCode; }
                }
            }
            catch (System.ComponentModel.Win32Exception e) { code = 1; bad = e.Message; }
            OnUi(delegate
            {
                if (state == 1 || state == 2 || !over) return;                                 // somebody speaks again
                string t = code == 0 ? said : bad != "" ? bad : said;
                Say(code == 0 ? title : title + ": " + Lang.X("did not work"), t.Length > 160 ? t.Substring(0, 160) + "..." : t, code == 0 ? 3 : 7);
            });
        });
    }

    // ---------------------------------------------------------------- commands: none that loses something
    static void Helper(string args) { Start("MadomakaseHelper.exe", args); }
    static void Start(string program, string args)
    {
        string dir = Path.GetDirectoryName(HelperSettings.FilePath);
        using (Process.Start(new ProcessStartInfo(Path.Combine(dir, program), args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir })) { }
    }
    [DllImport("user32.dll")] static extern bool LockWorkStation();

    static bool Run(string what, string with)
    {
        bool up = with == "on";
        string other = up ? "off" : "on";
        switch (what)
        {
            case "night": Helper("--night-light " + with); Done(up ? "Night light on" : "Night light off", "", () => Helper("--night-light " + other), false); return true;
            case "silent": Helper("--notifications silent " + with); Done(up ? "Notifications are silent" : "Notifications are not silent any more", "", () => Helper("--notifications silent " + other), false); return true;
            case "awake": Helper("--caffeine " + with); Done(up ? "The PC stays awake" : "The PC may sleep again", "", () => Helper("--caffeine " + other), false); return true;
            case "mic": Helper("--mic mute"); Done("Microphones off", "On: the microphone on the bar, or mado mic on", () => Helper("--mic unmute"), false); return true;
            case "volume": case "mute":
            {
                int was; bool muted;
                if (!Mic.Speaker(null, null, out was, out muted)) { Say("No speaker", "", 3); return true; }
                int to = with.StartsWith("+") || with.StartsWith("-") ? was + int.Parse(with) : what == "volume" ? int.Parse(with) : was, a; bool b;
                to = Math.Max(0, Math.Min(100, to));
                bool mute = what == "mute" && up;
                Mic.Speaker(to, mute, out a, out b);
                Done(what == "mute" ? (up ? "Sound off" : "Sound on") : Lang.X("Volume") + " " + to + " %", "", () => { int x; bool y; Mic.Speaker(was, muted, out x, out y); }, false);
                return true;
            }
            case "wallpaper": Helper("--wallpaper next"); Done("The next wallpaper", "", null, false); return true;
            case "layout": Helper("--next-layout"); Hide(); return true;
            case "screenshot": Hide(); Helper("--screenshot"); return true;
            case "lock": Hide(); LockWorkStation(); return true;
            case "quiet": Timers.Asks(new Dictionary<string, object> { { "do", "stop" } }); Done("Quiet", "", null, false); return true;
            case "theme": return Theme(with);
            case "settings": Start("MadomakaseSettings.exe", with == "" ? "" : "--page " + with); Hide(); return true;
            case "open":
            {
                string args = with == "ai" ? "--ai popup" : with == "tasks" ? "--remind popup" : with == "calendar" ? "--calendar popup" : with == "timer" ? "--timer popup" : with == "contacts" ? "--contacts popup" : with == "notifications" ? "--notifications popup" : with == "launcher" ? "--launcher" : null;
                if (args == null) return false;
                if (!VoiceKeys.Ready()) return true;
                Hide();
                if (with == "ai") AiLaunch.OpenWidget(); else Helper(args);
                return true;
            }
        }
        return false;
    }

    // "dark", "light": the last one of that kind, else the first; or a name, also one that was heard a little wrong
    static bool Theme(string name)
    {
        if (HelperSettings.JustBar) return false;
        string dir = Path.GetDirectoryName(HelperSettings.Palette), now = "";
        Dictionary<string, object> all;
        try { var root = Json.ReadFile(Path.Combine(dir, "themes.json")); all = Json.Obj(Json.Get(root, "themes")) ?? root; now = Json.Get(Json.ReadFile(Path.Combine(dir, "current.json")), "theme") as string ?? ""; }
        catch (IOException) { return false; }
        string to = null;
        if (name == "dark" || name == "light")
        {
            bool light = name == "light";
            Func<string, bool> kind = id => all.ContainsKey(id) && Json.Bool(Json.Get(all[id], "light"), false) == light;
            string before = Json.Get(Json.Get(HelperSettings.Load(), VoiceSettings.Key), "last_" + name) as string ?? "";
            to = kind(now) ? now : kind(before) ? before : new[] { "tokyo-night", "catppuccin-latte" }.Where(kind).Concat(all.Keys.Where(k => k.Length > 0 && char.IsLetterOrDigit(k[0]) && kind(k))).FirstOrDefault();
        }
        else to = VoiceWords.Nearest(name, all.Where(t => t.Value is Dictionary<string, object>).ToDictionary(t => t.Key, t => Json.Get(t.Value, "title") as string ?? t.Key));
        if (to == null) { Say("There is no theme with this name", name, 4, Text()); return true; }
        string title = Json.Get(all[to], "title") as string ?? to;
        if (to == now) { Done(title, "This theme is already on", null, false); return true; }
        if (now != "" && all.ContainsKey(now)) VoiceSettings.Set("last_" + (Json.Bool(Json.Get(all[now], "light"), false) ? "light" : "dark"), now);
        Start(@"bin\mado.exe", "theme " + to);
        Done(title, "", now == "" ? (Action)null : () => Start(@"bin\mado.exe", "theme " + now), false);
        return true;
    }
}

// what goes into another window by keys
static class VoiceKeys
{
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct INPUT { [FieldOffset(0)] public uint type; [FieldOffset(8)] public KEYBDINPUT ki; }
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr token, int what, out int value, int size, out int needed);

    // until all modifiers are let go: a letter with Ctrl would be a shortcut
    public static bool Ready()
    {
        for (int i = 0; i < 150; i++)
        {
            if (!new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => GetAsyncKeyState(k) < 0)) return true;
            Thread.Sleep(20);
        }
        return false;
    }

    // Windows drops the keys of a program with normal rights for a window of an administrator, and says nothing
    public static bool Higher(IntPtr h)
    {
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        return Raised(pid) != 0 && Raised((uint)Process.GetCurrentProcess().Id) == 0;
    }
    static int Raised(uint pid)
    {
        IntPtr p = OpenProcess(0x1000, false, pid), token = IntPtr.Zero;
        if (p == IntPtr.Zero) return 1;
        try { int up, n; return OpenProcessToken(p, 8, out token) ? GetTokenInformation(token, 20 /* TokenElevation */, out up, 4, out n) ? up : 1 : 1; }
        finally { if (token != IntPtr.Zero) CloseHandle(token); CloseHandle(p); }
    }

    // letters, not keys: the same with every keyboard. No Enter: nothing is sent off by itself
    public static bool Type(string text)
    {
        text = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        for (int at = 0; at < text.Length; )
        {
            int n = Math.Min(40, text.Length - at);
            if (at + n < text.Length && char.IsHighSurrogate(text[at + n - 1])) n--;
            var all = new INPUT[n * 2];
            for (int i = 0; i < n; i++)
                for (int up = 0; up < 2; up++)
                {
                    all[i * 2 + up].type = 1;
                    all[i * 2 + up].ki = new KEYBDINPUT { wScan = text[at + i], dwFlags = 4u | (up == 1 ? 2u : 0) };
                }
            if (SendInput((uint)all.Length, all, 40) != all.Length) return false;
            at += n;
            if (at < text.Length) Thread.Sleep(8);
        }
        return true;
    }
}

// the clipboard, as a way into and out of other programs: what was in it comes back, and the list of Windows (Win+V) does not see what passes through
static class VoiceClip
{
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    static readonly string[] Hidden = { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" };
    static DataObject Quiet(IDataObject d)
    {
        var q = d as DataObject ?? new DataObject();
        foreach (string no in Hidden) q.SetData(no, new MemoryStream(new byte[4]));
        return q;
    }

    public static void Set(string text) { try { Clipboard.SetDataObject(text, true, 10, 50); } catch (ExternalException) { } }

    // all of it that can be kept: text, pictures, files
    static DataObject Keep()
    {
        var kept = new DataObject();
        try
        {
            var d = Clipboard.GetDataObject();
            if (d == null) return kept;
            foreach (string f in d.GetFormats(false)) try { object o = d.GetData(f, false); if (o != null) kept.SetData(f, false, o); } catch (ExternalException) { } catch (OutOfMemoryException) { } catch (System.Runtime.Serialization.SerializationException) { }
        }
        catch (ExternalException) { }
        return kept;
    }
    static void Restore(DataObject d) { try { if (d.GetFormats(false).Length == 0) Clipboard.Clear(); else Clipboard.SetDataObject(Quiet(d), true, 10, 50); } catch (ExternalException) { } }

    // The text that is marked in the window in front; null: none. Ctrl+Insert copies like Ctrl+C, which would stop a program in a terminal
    public static string Marked()
    {
        var before = Keep();
        uint n = GetClipboardSequenceNumber();
        WinKeyMask.Press(0x11, 0x2D);
        for (int i = 0; i < 40 && GetClipboardSequenceNumber() == n; i++) Thread.Sleep(15);
        if (GetClipboardSequenceNumber() == n) return null;
        Thread.Sleep(30);
        string t = null;
        try
        {
            var d = Clipboard.GetDataObject();
            t = d == null ? null : d.GetData(DataFormats.UnicodeText) as string;
            // Visual Studio Code copies the whole line where nothing is marked, and says so
            var more = d == null ? null : d.GetData("Chromium Web Custom MIME Data Format") as MemoryStream;
            if (more != null && Encoding.Unicode.GetString(more.ToArray(), 0, (int)more.Length & ~1).Contains("\"isFromEmptySelection\":true")) t = null;
        }
        catch (ExternalException) { }
        Restore(before);
        return string.IsNullOrWhiteSpace(t) || t.Length > VoiceChange.Most ? null : t;
    }

    // in place of what is marked
    public static void Paste(string text)
    {
        var before = Keep();
        var d = new DataObject();
        d.SetData(DataFormats.UnicodeText, text);
        try { Clipboard.SetDataObject(Quiet(d), true, 10, 50); } catch (ExternalException) { return; }
        WinKeyMask.Press(0x11, 0x56);
        Thread.Sleep(400);                                                                     // the other program fetches it in its own time
        Restore(before);
    }
}
