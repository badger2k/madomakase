// Voice: hold two keys (AltGr + right Ctrl), speak, let go: what was said stands where the cursor is. "Task, buy milk tomorrow at nine", "timer ten
// minutes", "ask, ..." or "computer, night light on" are done instead (VoiceWords.cs sorts, VoiceDo.cs does), and can be taken back for some seconds.
// A short press of both keys starts it hands-free, the next one ends it (can be switched off). Esc forgets what was said. Settings > Voice, off by default.
//
//   MadomakaseHelper.exe --voice toggle | here | cancel       what the keys do; here: only text, for a field of one of our popups
//   MadomakaseHelper.exe --voice undo | text                  the buttons of the popup, for the widget on the bar (VoiceBar.cs)
//   MadomakaseHelper.exe --voice own <id>                     one of the user's own commands (VoiceOwn.cs), without speaking
//
// The microphone is only open while the keys are held, or until the next press: at most five minutes. Sound goes to the engine (VoiceEngine.cs) in the
// memory of this PC and nowhere else. Neither sound nor text is kept, in no file and in no log.
// At rest there is nothing but two comparisons for each key press: the thread sleeps, and the engine with its 1 GB ends some minutes after it was last used.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

static partial class Voice
{
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    const string Title = "madomakase voice";
    const uint Message = 0x8000 + 31;
    enum Do { Begin = 1, End, Cancel, Toggle, Here, Settings, Undo, Quit, Own, Text }
    static Action<string> log = delegate { };

    // ---------------------------------------------------------------- settings

    static volatile int first, second;                                                         // the keys; second 0: only one
    static Thread thread;
    static Dock.Sheet pill;
    static readonly object gate = new object();

    public static void Start(Action<string> logger) { log = logger ?? delegate { }; LoadSettings(); }

    public static void LoadSettings()
    {
        var s = HelperSettings.Load();
        bool now = VoiceSettings.On(s) && VoiceEngine.Ready;
        var keys = VoiceSettings.KeysOf(s);
        first = keys.First; second = keys.Second; taps = VoiceSettings.Tap(s);
        lock (gate)
        {
            if (now && thread == null)
            {
                var ready = new ManualResetEvent(false);
                thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Voice" };
                thread.SetApartmentState(ApartmentState.STA);                                  // for the clipboard
                thread.Start();
                ready.WaitOne(5000);
                ready.Dispose();
            }
            else if (!now && thread != null)
            {
                WinKeyMask.Talk = null;
                Post(Do.Quit);
                thread.Join(3000);
                thread = null;
            }
            else if (now) Post(Do.Settings);
            Tell(now);
            WinKeyMask.Talk = now ? (Func<uint, bool, bool>)Key : null;
        }
    }

    // for the widgets: there is somebody who listens (MadoVoice.qml)
    static string Mark { get { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(HelperSettings.FilePath), "voice.txt"); } }
    static void Tell(bool now) { try { if (now) System.IO.File.WriteAllText(Mark, "1"); else System.IO.File.Delete(Mark); } catch (System.IO.IOException) { } catch (UnauthorizedAccessException) { } }

    static void Post(Do what) { var p = pill; if (p != null) PostMessage(p.Handle, Message, new IntPtr((int)what), IntPtr.Zero); }

    // --voice ...
    public static int Command(string what, string with)
    {
        // one of the user's own, as if it had been said: Settings and mado try it that way
        if (what == "own")
        {
            int at = VoiceOwn.Load(HelperSettings.Load()).FindIndex(c => c.Id == with);
            IntPtr to = FindWindow(null, Title);
            return at >= 0 && to != IntPtr.Zero && PostMessage(to, Message, new IntPtr((int)Do.Own), new IntPtr(at)) ? 0 : 1;
        }
        if (what == "engine") return VoiceEngine.Serve();
        if (what == "change") return VoiceChange.Command();
        var d = what == "toggle" ? Do.Toggle : what == "here" ? Do.Here : what == "cancel" ? Do.Cancel : what == "undo" ? Do.Undo : what == "text" ? Do.Text : 0;
        if (d == 0) return 2;
        IntPtr h = FindWindow(null, Title);
        if (h != IntPtr.Zero && PostMessage(h, Message, new IntPtr((int)d), IntPtr.Zero)) return 0;
        LayoutToast.Tell("Voice is off", "On: Settings > Voice");
        return 1;
    }

    // ---------------------------------------------------------------- the keys: on the thread of the keyboard hook, so nothing but comparisons
    static volatile int state;                                                                 // 0 nothing, 1 listens, 2 thinks, 3 says what it did and can take it back
    static volatile bool held;                                                                 // the keys are down since it began
    static bool swallow;                                                                       // the one key, until it is let go
    static volatile bool others;                                                               // another key since the last text
    static int downAt;
    const int Tap = 350;
    static volatile bool taps = true;                                                          // a short press starts it, too (VoiceSettings.Tap)
    static Do LetGo(int after, bool taps) { return after >= Tap ? Do.End : taps ? 0 : Do.Cancel; }      // 0: it goes on until the next press

    static bool Down(int vk) { return GetAsyncKeyState(vk) < 0; }                              // as it was before this key

    static bool Key(uint vk, bool down)
    {
        int a = first, b = second;
        bool mine = vk == a || b != 0 && vk == b;
        if (!mine)
        {
            if (!down || vk == 0xE8 || vk == 0xE7) return false;                                   // the mask key; letters that we type
            if (vk < 0xA0 || vk > 0xA5) others = true;                                          // not Shift, Ctrl, Alt: AltGr comes with a left Ctrl
            if (vk == 0x1B)
            {
                if (state == 1) { held = false; Post(Do.Cancel); return true; }
                if (state == 3) { Post(Do.Undo); return true; }
                return false;
            }
            // another key with them: that was a shortcut, or an @. AltGr comes with a left Ctrl of Windows' own
            if (held && vk != 0xA2 && vk != 0xA0 && vk != 0xA1) { held = false; Post(Do.Cancel); }
            return false;
        }
        if (!down)
        {
            bool mineToo = swallow;
            if (b == 0) swallow = false;
            if (!held) return mineToo;
            held = false;
            Do then = LetGo(unchecked(Environment.TickCount - downAt), taps);
            if (then != 0) Post(then);
            return mineToo;
        }
        if (b == 0)
        {
            if (swallow) return true;                                                          // it repeats
            if (Down(0x11) || Down(0x12) || Down(0x10) || Down(0x5B) || Down(0x5C)) return false;
            swallow = true;
        }
        else if (Down((int)vk) || !Down(vk == a ? b : a)) return false;
        if (state == 1) { Post(Do.End); return b == 0; }
        downAt = Environment.TickCount;
        held = true;
        Post(Do.Begin);
        return b == 0;
    }

    // ---------------------------------------------------------------- its thread
    static void Run(ManualResetEvent ready)
    {
        pill = new Dock.Sheet(Title, 0) { Got = On };
        tick = new Timer(); tick.Tick += delegate { Tick(); };
        idle = new Timer(); idle.Tick += delegate { idle.Stop(); Engine(delegate { client.Stop(); }); };
        LeaveBar();
        ready.Set();
        Application.Run();
        tick.Dispose(); idle.Dispose();
        Drop();
        Engine(delegate { client.Stop(); });
        work.Add(null);
        pill.DestroyHandle();
        pill = null; work = new BlockingCollection<Action>(); worker = null; state = 0;
    }

    static bool On(ref Message m)
    {
        if (m.Msg == (int)Message)
        {
            switch ((Do)m.WParam.ToInt32())
            {
                case Do.Begin: Begin(false); break;
                case Do.End: End(); break;
                case Do.Cancel: if (state == 1) { Drop(); Hide(); } break;
                case Do.Toggle: case Do.Here: if (state == 1) End(); else Begin((Do)m.WParam.ToInt32() == Do.Here); break;
                case Do.Undo: if (state == 3) TakeBack(); break;
                case Do.Text: if (state != 1 && state != 2 && asText != null) AsText(); break;
                case Do.Settings: Later(); { var s = HelperSettings.Load(); Engine(delegate { if (client.Old(s)) client.Stop(); }); } break;
                case Do.Own: { var all = VoiceOwn.Load(HelperSettings.Load()); int i = m.LParam.ToInt32(); if (state != 1 && state != 2 && i >= 0 && i < all.Count) { front = GetForegroundWindow(); plain = false; asText = null; Own(all[i], false); } break; }
                case Do.Quit: Application.ExitThread(); break;
            }
            Action w;
            while (waiting.TryDequeue(out w)) w();
            return true;
        }
        if (m.Msg == 0x202 || m.Msg == 0x200)
        {
            var at = new Point((short)(m.LParam.ToInt64() & 0xFFFF), (short)(m.LParam.ToInt64() >> 16 & 0xFFFF));
            int over = state == 1 || state == 2 ? -1 : Array.FindIndex(buttons, b => b.Where.Contains(at));
            if (m.Msg == 0x200) { Cursor.Current = over >= 0 ? Cursors.Hand : Cursors.Default; if (over != hover) { hover = over; Draw(); } return true; }
            if (state == 1) End();
            else if (over >= 0) { var what = buttons[over].What; what(); }
            return true;
        }
        if (m.Msg == 0x20) return true;                                                        // the pointer is set above
        return false;
    }

    // ---- listening
    static VoiceRecord record;
    static IntPtr front;
    static bool plain;
    static volatile int level, loudest;
    static int bytes;
    static long since;
    const int MostBytes = 5 * 60 * VoiceEngine.Rate * 2;
    static Timer tick, idle;

    static void Begin(bool here)
    {
        if (state == 1 || state == 2) return;
        undo = null; asText = null;
        front = GetForegroundWindow();
        plain = here || IsOurs(front);
        if (!VoiceRecord.Any) { Say("No microphone", "Windows knows none that is plugged in", 4); return; }
        if (Mic.Off) { Say("The microphones are off", "On: the microphone on the bar, or mado mic on", 4); return; }
        level = loudest = bytes = 0;
        bool full = false;
        try
        {
            Engine(delegate { client.Start(); });
            record = new VoiceRecord(b =>
            {
                level = VoiceEngine.Loudest(b, b.Length);
                if (level > loudest) loudest = level;
                if (bytes >= MostBytes) { if (!full) { full = true; Post(Do.End); } return; }
                bytes += b.Length;
                Engine(delegate { client.Sound(b); });
            });
        }
        catch (InvalidOperationException e) { log(ErrorLog.Add("voice", e)); Say("The microphone cannot be used", "Another program has it, or Windows does not allow it", 5); return; }
        state = 1; since = Environment.TickCount; idle.Stop();
        bars = new float[11];
        Place();
        tick.Interval = 66; tick.Start();
        Draw();
    }

    // without the text
    static void Drop()
    {
        if (record != null) { record.Dispose(); record = null; Engine(delegate { client.Forget(); }); }
        Later();
    }

    static void End()
    {
        if (state != 1 || record == null) return;
        Thread.Sleep(180);                                                                     // the end of the last word: one lets go a little early
        record.Dispose(); record = null;
        bool heard = loudest > VoiceEngine.Quiet;
        if (bytes < VoiceEngine.Rate * 2 * 3 / 10) { Engine(delegate { client.Forget(); }); Hide(); Later(); return; }
        if (!heard)
        {
            Engine(delegate { client.Forget(); });
            Say("The microphone is silent", "Is it the right one, and may programs use it? Windows' settings: Privacy, Microphone", 6);
            Later();
            return;
        }
        state = 2; Draw();
        Engine(delegate
        {
            string text = null, wrong = "";
            try { text = client.End(); } catch (Exception e) { wrong = e.Message; log(ErrorLog.Add("voice engine", e)); }
            OnUi(delegate
            {
                if (state != 2) return;
                Later();
                if (text == null) { Say("Voice did not work", wrong, 6); return; }
                if (text.Trim() == "") { Say("Nothing was understood", "", 2.5); return; }
                try { Said(text.Trim()); } catch (Exception e) { log(ErrorLog.Add("voice", e)); Say("Voice did not work", e.GetType().Name, 6); }
            });
        });
    }

    // the engine ends when it was not used for a while
    static void Later()
    {
        idle.Stop();
        int minutes = VoiceSettings.Minutes(HelperSettings.Load());
        if (minutes > 0) { idle.Interval = minutes * 60000; idle.Start(); }
    }

    // ---- the engine: on a thread of its own, as its pipe is slow while it loads
    static readonly VoiceEngine.Client client = new VoiceEngine.Client();
    static BlockingCollection<Action> work = new BlockingCollection<Action>();
    static Thread worker;
    static void Engine(Action what)
    {
        if (worker == null)
        {
            var mine = work;
            worker = new Thread(delegate() { foreach (var w in mine.GetConsumingEnumerable()) { if (w == null) return; try { w(); } catch (Exception e) { log(ErrorLog.Add("voice engine", e)); } } }) { IsBackground = true, Name = "Voice engine" };
            worker.Start();
        }
        work.Add(what);
    }

    static readonly ConcurrentQueue<Action> waiting = new ConcurrentQueue<Action>();
    static void OnUi(Action what) { waiting.Enqueue(what); var p = pill; if (p != null) PostMessage(p.Handle, Message, IntPtr.Zero, IntPtr.Zero); }

    // ---------------------------------------------------------------- what one sees
    sealed class Button { public string Name; public Action What; public Rectangle Where; }
    static Button[] buttons = new Button[0];
    static int hover = -1;
    static string head = "", note = "";
    static float[] bars = new float[11];
    static Rectangle screen;
    static float scale = 1;
    static int above;
    static long until;
    static string drawn = "";

    static void Say(string title, string text, double seconds, params Button[] what)
    {
        head = Lang.X(title); note = Lang.X(text); buttons = what.Where(b => b.What != AsText || asText != null).ToArray(); hover = -1;
        if (!Shown) { front = GetForegroundWindow(); Place(); }
        state = undo != null ? 3 : 0;
        until = Environment.TickCount + (long)(seconds * 1000);
        tick.Interval = 200; tick.Start();
        Draw();
    }

    static void Hide() { state = 0; undo = null; asText = null; buttons = new Button[0]; tick.Stop(); pill.Hide(); drawn = ""; LeaveBar(); }

    static void Tick()
    {
        if (state == 0 || state == 3)
        {
            if (Environment.TickCount - until < 0) return;
            Hide();
            return;
        }
        if (state == 1) { for (int i = 0; i + 1 < bars.Length; i++) bars[i] = bars[i + 1]; bars[bars.Length - 1] = (float)Math.Min(1, Math.Sqrt(Math.Max(0, level - 80) / 9000.0)); }
        Draw();
    }

    // on the monitor with the window in front, at the bottom; above the dock
    static void Place()
    {
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
        IntPtr m = MonitorFromWindow(front, 1);
        GetMonitorInfo(m, ref mi);
        screen = Rectangle.FromLTRB(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom);
        uint x, y;
        scale = GetDpiForMonitor(m, 0, out x, out y) == 0 ? x / 96f : 1;
        var s = HelperSettings.Load();
        Choose(s);
        above = Math.Max(Px(28), Math.Max(screen.Bottom - mi.rcWork.Bottom, DockConfig.On(s) ? Px(DockConfig.Gap(s) + DockConfig.Height(s)) : 0) + Px(14));
        try { var bar = Json.ReadFile(HelperSettings.LayoutFile); if (BarConfig.Bottom(bar)) above = Math.Max(above, Px(BarConfig.Height(bar)) + Px(14)); } catch { }
    }
    static int Px(double v) { return (int)Math.Round(v * scale); }

    static void Draw()
    {
        if (inBar || pulses) TellBar();
        if (!pillToo) return;
        string now = state == 1 || state == 2 ? null : head + "|" + note + "|" + hover;
        if (now != null && now == drawn) return;
        drawn = now ?? "";
        Color back, line, text, dim, accent, red;
        VoiceSettings.Colours(out back, out line, out text, out dim, out accent, out red);
        var s = HelperSettings.Load();
        bool talks = state == 1, thinks = state == 2;
        string title = talks ? Lang.X("Listening") : thinks ? Lang.X("Understanding") : head, hint = talks ? Lang.X(held ? "Let go: done. Esc: forget it" : "Press again: done. Esc: forget it") : thinks ? "" : note;
        using (var big = new Font(Fonts.Ui, Px(14), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var small = new Font(Fonts.Ui, Px(12), FontStyle.Regular, GraphicsUnit.Pixel))
        using (var form = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces, Trimming = StringTrimming.EllipsisCharacter })
        using (var probe = new Bitmap(1, 1))
        using (var measure = Graphics.FromImage(probe))
        {
            int pad = Px(16), left = pad + Px(talks || thinks ? 62 : 0), most = Math.Min(Px(720), screen.Width - Px(40));
            Func<string, Font, int> wide = (t, f) => t == "" ? 0 : (int)Math.Ceiling(measure.MeasureString(t, f, int.MaxValue, form).Width) + 1;
            int right = pad;
            foreach (var b in buttons) right += wide(b.Name, small) + Px(20) + Px(8);
            int words = Math.Min(most - left - right, Math.Max(wide(title, big), wide(hint, small)));
            int height = Px(hint == "" ? 40 : 54), width = Math.Max(left + words + right + (buttons.Length > 0 ? Px(6) : 0), Px(talks || thinks ? 250 : 120));
            using (var b = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                int radius = Math.Min(height / 2, Px(Corners.Radius(s)));
                using (var path = Round(new RectangleF(1, 1, width - 2, height - 2), radius))
                using (var fill = new SolidBrush(back)) using (var edge = new Pen(talks ? red : accent, Px(2)) { Alignment = PenAlignment.Inset }) { g.FillPath(fill, path); g.DrawPath(edge, path); }
                if (talks)
                    for (int i = 0; i < bars.Length; i++)
                    {
                        int h = Px(3 + 21 * bars[i]);
                        using (var c = new SolidBrush(i == bars.Length - 1 ? red : Mix(red, back, 0.35 + 0.05 * i))) g.FillRectangle(c, pad + Px(i * 4.4), (height - h) / 2, Px(3), h);
                    }
                else if (thinks)
                {
                    int step = (int)((Environment.TickCount - since) / 260 % 3);
                    for (int i = 0; i < 3; i++) using (var c = new SolidBrush(i == step ? accent : line)) g.FillEllipse(c, pad + Px(6 + i * 14), height / 2 - Px(4), Px(8), Px(8));
                }
                using (var c = new SolidBrush(text)) g.DrawString(title, big, c, new RectangleF(left, hint == "" ? (height - big.GetHeight(g)) / 2 : Px(9), words, big.GetHeight(g) + 2), form);
                if (hint != "") using (var c = new SolidBrush(dim)) g.DrawString(hint, small, c, new RectangleF(left, Px(30), words, small.GetHeight(g) + 2), form);
                int x = width - right + Px(8);
                for (int i = 0; i < buttons.Length; i++)
                {
                    int w = wide(buttons[i].Name, small) + Px(20), h = Px(26);
                    buttons[i].Where = new Rectangle(x, (height - h) / 2, w, h);
                    using (var path = Round(buttons[i].Where, Math.Min(radius, Px(6)))) using (var fill = new SolidBrush(i == hover ? line : Mix(line, back, 0.45))) g.FillPath(fill, path);
                    using (var c = new SolidBrush(text)) g.DrawString(buttons[i].Name, small, c, x + Px(10), buttons[i].Where.Top + (h - small.GetHeight(g)) / 2, form);
                    x += w + Px(8);
                }
                pill.Set(b);
            }
            pill.Place(screen.Left + (screen.Width - width) / 2, screen.Bottom - above - height, 250);
        }
    }

    static Color Mix(Color a, Color b, double part) { return Color.FromArgb((int)(a.R * part + b.R * (1 - part)), (int)(a.G * part + b.G * (1 - part)), (int)(a.B * part + b.B * (1 - part))); }
    static GraphicsPath Round(RectangleF r, int radius)
    {
        var p = new GraphicsPath();
        if (radius < 1) { p.AddRectangle(r); return p; }
        float d = radius * 2;
        p.AddArc(r.Left, r.Top, d, d, 180, 90); p.AddArc(r.Right - d, r.Top, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // one of the popups of our widgets: what is said there belongs into its field
    static bool IsOurs(IntPtr h)
    {
        var t = new StringBuilder(64);
        GetWindowText(h, t, t.Capacity);
        return Popups.Contains(t.ToString()) && LauncherFocus.IsLauncher(h);
    }
    static readonly string[] Popups = { "AI", "Mado Tasks", "Mado Timer", "Mado Calendar", "Mado Contacts", "Mado Terminal", "Remote PCs", "Quick Launch", "Flow.Launcher" };
}
