// MadomakaseSettings: one place to set up the desktop, in the spirit of the Omarchy menu (madomakase).
//
//   MadomakaseSettings.exe                      main window (Win+Alt+Space)
//   MadomakaseSettings.exe --page keybindings   open on a page (bar, windows, keybindings, sound, network, themes, system)
//   MadomakaseSettings.exe --panel audio        small panel under the bar, top right (Win+Ctrl+A)
//   MadomakaseSettings.exe --panel network      (Win+Ctrl+W)
//   MadomakaseSettings.exe --panel power        power menu in the middle of the screen (Win+Esc); with --at-bar in the
//                                            corner under the bar (the bar's power icon)
//   MadomakaseSettings.exe --welcome            the quick start guide (Welcome.cs); --page news: what is new
//   MadomakaseSettings.exe --keys               all shortcuts on one screen (Win+?, Cheatsheet.cs)
//
// Every change is applied immediately: GlazeWM's config.yaml (only the lines marked "# madomakase:<name>" and the
// keybindings; GlazeWM is told to reload), the bar's madomakase.json (BarConfig turns it into YASB's files), and the
// settings of MadomakaseHelper. Colours follow the current theme (%LOCALAPPDATA%\MadomakaseTheme\palette.json).
//
// Build: csc /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll
//        /r:System.Core.dll /r:Microsoft.CSharp.dll MadomakaseSettings.cs BarConfig.cs GlazeIpc.cs Json.cs SystemApis.cs PowerActions.cs LayoutNames.cs
//        SeeThrough.cs GitHubRelease.cs Updates.cs Welcome.cs Cheatsheet.cs Ai.cs
// C# 5 / .NET Framework 4.5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

// ====================================================================== entry point
static class Program
{
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref COPYDATASTRUCT c);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] public struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }
    public const int WM_COPYDATA = 0x4A;
    public const string MainTitle = "Madomakase Settings", PanelTitle = "Madomakase Panel", PowerTitle = "Madomakase Power", WelcomeTitle = "Madomakase Welcome", KeysTitle = "Madomakase Keys";

    public static ProcessStartInfo Next;                          // started when this one has ended (another language)

    [STAThread]
    static void Main(string[] args)
    {
        BarConfig.Forget();
        Lang.More = Sheet.German;
        ErrorLog.Watch("MadomakaseSettings", true, delegate { using (Process.Start(new ProcessStartInfo(Path.Combine(Sys.HelperDir, "MadomakaseHelper.exe"), "--problem crashed") { UseShellExecute = false })) { } },
            delegate { Page.Status(ErrorLog.On ? "Something went wrong. It is written down: Settings > Feedback" : "Something went wrong", true); });
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        // whatever is started from here gets this folder, too: not the one of the program that opened Settings
        int file = Array.IndexOf(args, "--check-keys") + 1;
        Trusted.Home();
        if (file > 0 && file < args.Length) args[file] = Trusted.Full(args[file]);
        string page = null, panel = null;
        bool atBar = args.Contains("--at-bar"), welcome = args.Contains("--welcome"), keys = args.Contains("--keys");
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--page" && i + 1 < args.Length) { page = args[++i].ToLowerInvariant(); if (page == "aifiles") { page = "ai"; AiPage.Files = true; } if (page == "sandbox") page = "ai"; if (page == "tasksync") page = "sync"; }   // a page of its own up to 0.8.9
            else if (args[i] == "--panel" && i + 1 < args.Length) panel = args[++i].ToLowerInvariant();
        }
        string message = panel != null ? "panel " + panel : "page " + (AiPage.Files ? "aifiles" : page ?? "");
        bool created;
        using (var mutex = new Mutex(true, args.Contains("--check-keys") ? "Local\\MadomakaseSettings.Check" + page : keys ? "Local\\MadomakaseSettings.Keys" : welcome ? "Local\\MadomakaseSettings.Welcome" : panel == "power" ? "Local\\MadomakaseSettings.Power" : panel != null ? "Local\\MadomakaseSettings.Panel" : "Local\\MadomakaseSettings.Main", out created))
        {
            if (!created)
            {
                IntPtr other = FindWindow(null, keys ? KeysTitle : welcome ? WelcomeTitle : panel == "power" ? PowerTitle : panel != null ? PanelTitle : MainTitle);
                if (other != IntPtr.Zero) Send(other, message);
                return;
            }
            Application.EnableVisualStyles();
            Theme.Load();
            if (keys) Application.Run(new CheatForm());
            else if (welcome) Application.Run(new MainForm(page, true));
            else if (panel == "power") Application.Run(new PowerForm(atBar));
            else if (panel != null) Application.Run(new PanelForm(panel));
            else
            {
                var main = new MainForm(page, false);
                int check = Array.IndexOf(args, "--check-keys");             // for work on Settings: see Navigation.cs
                if (check >= 0 && check + 1 < args.Length) main.Shown += delegate { main.BeginInvoke((Action)delegate { File.WriteAllLines(args[check + 1], main.CheckKeys(page)); main.Close(); }); };
                Application.Run(main);
            }
        }
        if (Next != null) Process.Start(Next).Dispose();
    }

    static void Send(IntPtr h, string text)
    {
        byte[] b = Encoding.Unicode.GetBytes(text + "\0");
        IntPtr mem = Marshal.AllocHGlobal(b.Length);
        try
        {
            Marshal.Copy(b, 0, mem, b.Length);
            var c = new COPYDATASTRUCT { dwData = IntPtr.Zero, cbData = b.Length, lpData = mem };
            SetForegroundWindow(h);
            SendMessage(h, WM_COPYDATA, IntPtr.Zero, ref c);
        }
        finally { Marshal.FreeHGlobal(mem); }
    }

    public static string ReadCopyData(ref Message m)
    {
        // any program can send one: only as much as it says, and never much
        var c = (COPYDATASTRUCT)Marshal.PtrToStructure(m.LParam, typeof(COPYDATASTRUCT));
        return c.lpData == IntPtr.Zero || c.cbData < 2 || c.cbData > 400 ? "" : Marshal.PtrToStringUni(c.lpData, c.cbData / 2).TrimEnd('\0');
    }
}

// ====================================================================== theme
static class Theme
{
    public static Color Bg, Panel, Line, Muted, Sub, Fg, Bright, Accent, AccentText, Red;
    public static float S = 1f;
    public static string FontName = "JetBrainsMono NF";
    public static event Action Changed;
    static FileSystemWatcher watcher;

    public static void Load()
    {
        string text = "";
        try { text = File.ReadAllText(HelperSettings.Palette); } catch { }
        Func<string, string, Color> get = (key, fb) =>
        {
            var m = Regex.Match(text, "\"" + key + "\"\\s*:\\s*\"(#[0-9a-fA-F]{6})\"");
            return ColorTranslator.FromHtml(m.Success ? m.Groups[1].Value : fb);
        };
        Bg = get("base_00", "#1c1b19"); Panel = get("base_01", "#232220"); Line = get("base_02", "#45413a");
        Muted = get("base_03", "#6b655c"); Sub = get("base_04", "#a89984"); Fg = get("base_05", "#f0e4c5");
        Bright = get("base_07", "#fff8e8"); Accent = get("base_0d", "#d4bd99"); AccentText = Bg;
        Red = get("base_08", "#c5564a");
        FontName = Fonts.Ui;
        using (var f = Fonts.Get(FontName, 10f, FontStyle.Regular)) if (f.Name != FontName) FontName = "Consolas";
        if (watcher == null)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(HelperSettings.Palette));
                watcher = new FileSystemWatcher(Path.GetDirectoryName(HelperSettings.Palette), Path.GetFileName(HelperSettings.Palette));
                watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size;
                watcher.Changed += delegate
                {
                    Thread.Sleep(200);
                    var forms = Application.OpenForms;
                    if (forms.Count == 0) return;
                    try { forms[0].BeginInvoke((Action)delegate
                    {
                        var before = new[] { Bg, Panel, Line, Accent, Fg };
                        Load();
                        var now = new[] { Bg, Panel, Line, Accent, Fg };
                        foreach (Form f in Application.OpenForms) Recolour(f, before, now);
                        var c = Changed; if (c != null) c();
                    }); } catch (InvalidOperationException) { }         // closed meanwhile
                };
                watcher.EnableRaisingEvents = true;
            }
            catch { }
        }
    }

    // controls keep the colour they were made with: the one of the old theme becomes the same one of the new theme
    static void Recolour(Control c, Color[] before, Color[] now)
    {
        int back = Array.IndexOf(before, c.BackColor), fore = Array.IndexOf(before, c.ForeColor);
        if (back >= 0) c.BackColor = now[back];
        if (fore >= 0) c.ForeColor = now[fore];
        c.Invalidate();
        foreach (Control k in c.Controls) Recolour(k, before, now);
    }

    public static int Px(float v) { return (int)Math.Round(v * S); }
    public static Font Font(float px) { return Fonts.Get(FontName, px * S, FontStyle.Regular); }
    public static Font Bold(float px) { return Fonts.Get(FontName, px * S, FontStyle.Bold); }

    // in the language that was chosen (Lang.cs); Own: words that are not madomakase's, such as the title of a window
    public static void Text(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags extra) { Own(g, Lang.X(s), f, r, c, extra); }
    public static void Own(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags extra)
    {
        TextRenderer.DrawText(g, s, f, r, c, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | extra);
    }

    public static Size Measure(string s, Font f)
    {
        return TextRenderer.MeasureText(s, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
    }
}

// ====================================================================== system access
static class Sys
{
    public static string Run(string exe, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            using (var p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                p.WaitForExit(15000);
                return o;
            }
        }
        catch (Exception e) { return "error: " + e.Message; }
    }

    // with only the bar there may be a GlazeWM of the user's own: it is none of our business
    public static bool GlazeRunning { get { return !JustBar.On && GlazeIpc.Running("glazewm"); } }

    // GlazeWM commands (e.g. "wm-reload-config"), in the background, in order
    public static void Glaze(params string[] commands)
    {
        if (!GlazeRunning) return;
        ThreadPool.QueueUserWorkItem(delegate { GlazeIpc.Command(commands); });
    }

    public static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch { }
    }

    public static string HelperDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MadomakaseHelper"); } }
    public static string ThemeDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MadomakaseTheme"); } }

    // the bar; yasbc (its command line tool, next to yasb.exe) reloads a running one
    // Ends the bar and starts it afresh. A reload hands the old one's environment on to the new one, so a setting that YASB
    // reads from .env would stay after it was taken out there.
    static readonly object anew = new object();
    public static void StartBarAnew()
    {
        lock (anew)
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "YASB", "yasb.exe");
            var running = GlazeIpc.Mine("yasb");
            foreach (var p in running) try { exe = p.MainModule.FileName; } catch { }
            if (running.Count > 0) try { using (Process.Start(new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(exe), "yasbc.exe"), "stop") { UseShellExecute = false, CreateNoWindow = true })) { } } catch { }
            foreach (var p in running) using (p) try { if (!p.WaitForExit(4000)) { p.Kill(); p.WaitForExit(2000); } } catch { }
            // GlazeWM starts it with normal rights, as it does when you sign in
            if (GlazeRunning && GlazeIpc.Command("shell-exec " + exe)) return;
            try { using (Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false })) { } } catch { }
        }
    }

    public static void RestartBar()
    {
        string exe = null;
        foreach (var p in GlazeIpc.Mine("yasb")) { try { exe = p.MainModule.FileName; } catch { } p.Dispose(); }
        string dir = exe != null ? Path.GetDirectoryName(exe) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "YASB");
        try { BarConfig.Write(); } catch { }
        try { Process.Start(new ProcessStartInfo(Path.Combine(dir, "yasbc.exe"), exe != null ? "reload" : "start") { UseShellExecute = false, CreateNoWindow = true }); } catch { }
    }
}
// ---------------------------------------------------------------------- GlazeWM config.yaml
// Madomakase owns the lines that end in "# madomakase:<name>"; everything else in the file is the user's.
static class GlazeConfig
{
    static readonly Regex Marked = new Regex(@"^(\s*[\w]+:\s*)(.*?)(\s*#\s*madomakase:(\w+)\s*)$");

    public static string Get(string name)
    {
        try
        {
            foreach (var line in File.ReadAllLines(HelperSettings.GlazeConfig))
            {
                var m = Marked.Match(line);
                if (m.Success && m.Groups[4].Value == name) return m.Groups[2].Value.Trim().Trim('"');
            }
        }
        catch { }
        return null;
    }

    public static int Px(string name, int fallback)
    {
        var v = Get(name);
        int n;
        return v != null && int.TryParse(Regex.Replace(v, "px$", ""), out n) ? n : fallback;
    }

    public static bool Flag(string name, bool fallback)
    {
        var v = Get(name);
        return v == "true" ? true : v == "false" ? false : fallback;
    }

    // The shortcut from before there was a choice of terminals ("shell-exec wt") opens the chosen one from now on. A shortcut
    // for Windows Terminal beside that one stays, and so do commands with more to them. false: nothing to change
    public static bool TerminalKey() { using (new InTurn("Config")) return WriteTerminalKey(); }
    static bool WriteTerminalKey()
    {
        string path = HelperSettings.GlazeConfig, text = File.ReadAllText(path);
        if (Regex.IsMatch(text, @"MadomakaseHelper\.exe --terminal\b")) return false;
        string now = new Regex(@"(?m)^(\s*- commands: \[)""shell-exec wt(\.exe)?""\]").Replace(text, m => m.Groups[1].Value + "\"shell-exec %LOCALAPPDATA%\\\\MadomakaseHelper\\\\MadomakaseHelper.exe --terminal\"]", 1);
        if (now == text) return false;
        Json.WriteText(path, now);
        Sys.Glaze("wm-reload-config");
        return true;
    }

    // sets every line marked with the name (YAML scalar text, e.g. "true" or "\"8px\"") and reloads GlazeWM
    public static bool Set(string name, string yamlValue) { using (new InTurn("Config")) return Write(name, yamlValue); }
    static bool Write(string name, string yamlValue)
    {
        string path = HelperSettings.GlazeConfig;
        var lines = File.ReadAllLines(path);
        int hits = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            var m = Marked.Match(lines[i]);
            if (!m.Success || m.Groups[4].Value != name) continue;
            lines[i] = m.Groups[1].Value + yamlValue + " # madomakase:" + name;
            hits++;
        }
        if (hits == 0) return false;
        Json.WriteText(path, string.Join("\n", lines) + "\n");
        Sys.Glaze("wm-reload-config");
        return true;
    }
}

// ====================================================================== controls
class Ctl : Control
{
    public Ctl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        // labels, headings, rows and notes are not keyboard stops; the controls you operate call Focusable()
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        BackColor = Theme.Bg;
    }
    internal bool Command(ref Message m, Keys key) { return !(this is ItemList) && ProcessOwn(ref m, key); }
    // keys of its own, before the window's; false: not one of them
    protected virtual bool ProcessOwn(ref Message m, Keys key) { return false; }
    protected void Focusable() { SetStyle(ControlStyles.Selectable, true); TabStop = true; }
    protected bool Hot;
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hot = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e); Invalidate();
        // scrolled into view; not under a mouse button, or it would move away under the mouse. The two do so row by row
        var s = KeyNav.StackOf(this);
        if (s != null && MouseButtons == MouseButtons.None && !(this is BarOrder || this is PictureGrid || this is DockList)) s.RevealDescendant(this);
    }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); if (!Enabled) KeyNav.Waiting = this; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); KeyNav.Waiting = null; KeyNav.Touched++; }
    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e); Invalidate();
        if (Enabled && KeyNav.Waiting == this) { KeyNav.Waiting = null; Focus(); }                                  // back from where Windows put it meanwhile
    }
    // the keyboard focus: a 2 px accent frame
    protected void FocusRing(Graphics g, Rectangle r)
    {
        if (!Focused) return;
        using (var p = new Pen(Theme.Accent, Theme.Px(2))) { p.Alignment = System.Drawing.Drawing2D.PenAlignment.Inset; g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height); }
    }
}

class Toggle : Ctl
{
    bool on;
    public event Action<bool> Changed;
    public Toggle() { Size = new Size(Theme.Px(44), Theme.Px(24)); Focusable(); Cursor = Cursors.Hand; }
    public bool Checked { get { return on; } set { if (on != value) { on = value; Invalidate(); } } }
    void Flip() { if (!Enabled) return; on = !on; Invalidate(); if (Changed != null) Changed(on); }
    internal void Take(bool v) { if (on != v) Flip(); }            // as with the mouse (the command mado)
    protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); Flip(); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Flip(); e.Handled = true; } }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        // with the keyboard on it: a frame with some air, or it could not be told from one that is on
        int pad = Theme.Px(3), air = Focused ? Theme.Px(4) : 0;
        var track = new Rectangle(air, air, Width - 1 - 2 * air, Height - 1 - 2 * air);
        Color fill = !Enabled ? Theme.Line : on ? Theme.Accent : Theme.Line;
        using (var b = new SolidBrush(fill)) g.FillRectangle(b, track);
        if (Hot && !Focused) using (var p = new Pen(Theme.Sub)) g.DrawRectangle(p, track);
        if (Focused) pad = Theme.Px(2);
        int k = Height - 2 * (pad + air);
        var knob = new Rectangle(on ? Width - air - pad - k : air + pad, air + pad, k, k);
        using (var b = new SolidBrush(on ? Theme.AccentText : (Enabled ? Theme.Sub : Theme.Muted))) g.FillRectangle(b, knob);
        FocusRing(g, ClientRectangle);
    }
}

class Slider : Ctl
{
    public int Min, Max = 100, Step = 1, Value;
    public string Suffix = "";
    public Func<int, string> Format;           // label text (default: value + suffix)
    public event Action<int> ValueChanged;     // while dragging
    public event Action<int> Committed;        // mouse released / key pressed
    bool drag;
    // In the settings Left and Right go to the menu and the page. Space takes hold of a slider: then they move it, until
    // Space, Enter or Esc let go again (see KeyNav).
    public bool Held;
    protected override void OnLostFocus(EventArgs e) { Held = false; base.OnLostFocus(e); }
    public Slider() { Size = new Size(Theme.Px(300), Theme.Px(24)); Focusable(); Cursor = Cursors.Hand; }
    int LabelW { get { return Theme.Px(64); } }
    Rectangle Track { get { return new Rectangle(Theme.Px(2), Height / 2 - Theme.Px(3), Width - LabelW - Theme.Px(12), Theme.Px(6)); } }
    void SetFromX(int x)
    {
        var t = Track;
        double f = Math.Max(0, Math.Min(1, (x - t.Left) / (double)Math.Max(1, t.Width)));
        int v = Min + (int)Math.Round(f * (Max - Min) / Step) * Step;
        Set(v, false);
    }
    public void Set(int v, bool commit)
    {
        v = Math.Max(Min, Math.Min(Max, v));
        if (v != Value) { Value = v; Invalidate(); if (ValueChanged != null) ValueChanged(v); }
        if (commit && Committed != null) Committed(Value);
    }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button != MouseButtons.Left || !Enabled) return; Focus(); drag = true; SetFromX(e.X); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (drag) SetFromX(e.X); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (!drag) return; drag = false; Set(Value, true); }
    public bool Dragging { get { return drag; } }
    protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (KeyNav.HasMenu(this) && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)) { Held = !Held; Invalidate(); e.Handled = true; return; }
        int big = Math.Max(Step, (Max - Min) / 10);
        if (e.KeyCode == Keys.Left) Set(Value - Step, true);
        else if (e.KeyCode == Keys.Right) Set(Value + Step, true);
        else if (e.KeyCode == Keys.PageDown) Set(Value - big, true);
        else if (e.KeyCode == Keys.PageUp) Set(Value + big, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        var t = Track;
        using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, t);
        int x = t.Left + (int)Math.Round((Value - Min) / (double)Math.Max(1, Max - Min) * t.Width);
        using (var b = new SolidBrush(Enabled ? Theme.Accent : Theme.Muted)) g.FillRectangle(b, t.Left, t.Top, x - t.Left, t.Height);
        int k = Theme.Px(14);
        if (Held) k = Theme.Px(20);
        using (var b = new SolidBrush(Held ? Theme.Accent : Focused || Hot || drag ? Theme.Bright : Theme.Fg)) g.FillRectangle(b, x - k / 2, Height / 2 - k / 2, k, k);
        using (var f = Theme.Font(13))
            Theme.Text(g, Format != null ? Format(Value) : Value + Suffix, f, new Rectangle(Width - LabelW, 0, LabelW - Theme.Px(6), Height), Enabled ? Theme.Fg : Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        FocusRing(g, ClientRectangle);
    }
}

class Chooser : Ctl
{
    public string[] Options = new string[0];
    int index;
    public event Action<int> Changed;
    public Chooser() { Size = new Size(Theme.Px(220), Theme.Px(26)); Focusable(); Cursor = Cursors.Hand; }
    public int Index { get { return index; } set { index = Math.Max(0, Math.Min(Options.Length - 1, value)); Invalidate(); } }
    internal void Take(int i) { if (i == index || !Enabled) return; Index = i; if (Changed != null) Changed(index); }      // as with the mouse (the command mado)
    protected virtual void Move(int d)
    {
        if (!Enabled || Options.Length == 0) return;
        index = (index + d + Options.Length) % Options.Length; Invalidate();
        if (Changed != null) Changed(index);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); Focus();
        Clicked(e);
    }
    protected virtual void Clicked(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Move(e.X < Width / 3 ? -1 : 1);
        else if (e.Button == MouseButtons.Right) Move(-1);
    }
    protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Space && e.Shift) Move(-1);
        else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) Move(1);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, r);
        using (var p = new Pen(Focused || Hot ? Theme.Sub : Theme.Line)) g.DrawRectangle(p, r);
        Color c = Enabled ? Theme.Fg : Theme.Muted;
        using (var f = Theme.Font(13))
        {
            Theme.Text(g, "\u2039", f, new Rectangle(Theme.Px(8), 0, Theme.Px(16), Height), Enabled ? Theme.Sub : Theme.Line, TextFormatFlags.VerticalCenter);
            Theme.Text(g, "\u203A", f, new Rectangle(Width - Theme.Px(20), 0, Theme.Px(16), Height), Enabled ? Theme.Sub : Theme.Line, TextFormatFlags.VerticalCenter);
            Theme.Text(g, Options.Length > 0 ? Options[index] : "", f, new Rectangle(Theme.Px(22), 0, Width - Theme.Px(44), Height), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        FocusRing(g, ClientRectangle);
    }
}

// the shapes of the workspaces on the bar (MadoWorkspaces.qml), all in view: click one, or Left / Right
sealed class ShapeChooser : Chooser
{
    public ShapeChooser() { Options = BarConfig.Shapes.Select(s => char.ToUpperInvariant(s[0]) + s.Substring(1)).ToArray(); Size = new Size(Theme.Px(42) * Options.Length, Theme.Px(38)); }
    int Cell { get { return Width / Options.Length; } }
    protected override void Clicked(MouseEventArgs e) { if (e.Button == MouseButtons.Left) Take(Math.Max(0, Math.Min(Options.Length - 1, e.X / Cell))); }

    static GraphicsPath Outline(string shape, RectangleF r)
    {
        var p = new GraphicsPath();
        float d = shape == "rounded" ? r.Height / 2 : r.Height, x = r.X + r.Width / 2, y = r.Y + r.Height / 2, a = r.Width * 0.09f, b = r.Height * 0.09f;
        if (shape == "square") p.AddRectangle(r);
        else if (shape == "squircle")
        {
            p.AddBezier(r.X, y, r.X, r.Y + b, r.X + a, r.Y, x, r.Y); p.AddBezier(x, r.Y, r.Right - a, r.Y, r.Right, r.Y + b, r.Right, y);
            p.AddBezier(r.Right, y, r.Right, r.Bottom - b, r.Right - a, r.Bottom, x, r.Bottom); p.AddBezier(x, r.Bottom, r.X + a, r.Bottom, r.X, r.Bottom - b, r.X, y);
        }
        else { p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); }
        p.CloseFigure();
        return p;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var f = Theme.Font(12))
            for (int i = 0; i < Options.Length; i++)
            {
                string shape = BarConfig.Shapes[i];
                float h = Theme.Px(22), w = shape == "pill" ? Theme.Px(32) : h;
                var box = new Rectangle(i * Cell, 0, Cell, Height);
                using (var p = Outline(shape, new RectangleF(box.X + (Cell - w) / 2, (Height - h) / 2, w, h)))
                using (var b = new SolidBrush(i == Index ? Theme.Accent : Theme.Line)) g.FillPath(b, p);
                Theme.Text(g, (i + 1).ToString(), f, box, i == Index ? Theme.Bg : Theme.Fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        g.SmoothingMode = SmoothingMode.None;
        FocusRing(g, ClientRectangle);
    }
}

// Choices that are all in view: click one, or Left / Right. They go on in the next line where there is no more room. groups: a small
// headline over the first one of each. With "Marked" any number of them can be on: a click or the space bar switches one, the arrows only
// go from one to the next
sealed class Tiles : Chooser
{
    public HashSet<int> Marked;
    public event Action<int> Flipped;
    internal void Flip(int i) { if (!Enabled) return; Index = i; if (!Marked.Remove(i)) Marked.Add(i); Invalidate(); if (Flipped != null) Flipped(i); }
    protected override void Move(int d) { if (Marked == null) base.Move(d); else Index = (Index + d + Options.Length) % Options.Length; }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (Marked == null || e.KeyCode != Keys.Space && e.KeyCode != Keys.Enter) { base.OnKeyDown(e); return; }
        e.Handled = true;
        Flip(Index);
    }

    readonly Rectangle[] at;
    readonly List<KeyValuePair<string, int>> heads = new List<KeyValuePair<string, int>>();
    public Tiles(int width, string[] options, string[] groups = null)
    {
        Options = options;
        at = new Rectangle[options.Length];
        int x = 0, y = 0, high = Theme.Px(28), gap = Theme.Px(6), wide = 0;
        using (var f = Theme.Font(13))
            for (int i = 0; i < options.Length; i++)
            {
                int w = Theme.Measure(Lang.X(options[i]), f).Width + Theme.Px(24);
                bool head = groups != null && (i == 0 || groups[i] != groups[i - 1]);
                if (i > 0 && (head || x + w > width)) { x = 0; y += high + gap; }
                if (head) { if (i > 0) y += Theme.Px(6); heads.Add(new KeyValuePair<string, int>(groups[i], y)); y += Theme.Px(20); }
                at[i] = new Rectangle(x, y, w, high);
                x += w + gap;
                wide = Math.Max(wide, x - gap);
            }
        Size = new Size(wide + 1, y + high + 1);
    }

    protected override void Clicked(MouseEventArgs e) { int i = Array.FindIndex(at, r => r.Contains(e.Location)); if (e.Button != MouseButtons.Left || i < 0) return; if (Marked != null) Flip(i); else Take(i); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        using (var f = Theme.Font(12)) foreach (var h in heads) Theme.Text(g, h.Key, f, new Rectangle(0, h.Value, Width, Theme.Px(18)), Theme.Muted, TextFormatFlags.Left);
        using (var f = Theme.Font(13))
            for (int i = 0; i < at.Length; i++)
            {
                bool on = Marked == null ? i == Index : Marked.Contains(i);
                using (var b = new SolidBrush(!Enabled || !on ? Theme.Panel : Theme.Accent)) g.FillRectangle(b, at[i]);
                if (!on) using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, at[i]);
                Theme.Text(g, Options[i], f, at[i], !Enabled ? Theme.Muted : on ? Theme.AccentText : Theme.Fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                if (i == Index && Focused) using (var p = new Pen(on ? Theme.AccentText : Theme.Sub)) g.DrawRectangle(p, Rectangle.Inflate(at[i], -Theme.Px(3), -Theme.Px(3)));
            }
    }
}

// the x of a window: a button of its own, as the bar it sits in drags the window
class CloseCross : Ctl
{
    public CloseCross() { Width = Theme.Px(54); Dock = DockStyle.Right; Cursor = Cursors.Hand; }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var f = FindForm();
        if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location) && f != null) f.BeginInvoke((Action)f.Close);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Hot ? Theme.Line : BackColor);
        int c = Theme.Px(5), x = Width / 2, y = Height / 2;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var p = new Pen(Hot ? Theme.Bright : Theme.Sub, Math.Max(1f, 1.4f * Theme.S))) { g.DrawLine(p, x - c, y - c, x + c, y + c); g.DrawLine(p, x - c, y + c, x + c, y - c); }
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
        using (var p = new Pen(Theme.Panel)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
    }
}

class Btn : Ctl
{
    public bool Primary, Danger;                                 // Danger: one more press does something that is hard to undo
    public event Action Pressed;
    public Btn(string text, bool primary)
    {
        Text = text; Primary = primary; Focusable(); Cursor = Cursors.Hand;
        using (var f = Theme.Font(13)) Size = new Size(Theme.Measure(Lang.X(text), f).Width + Theme.Px(28), Theme.Px(30));
    }
    // a width that was set for the English word may be too small for the German one
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!Lang.De) return;
        using (var f = Theme.Font(13)) Width = Math.Max(Width, Theme.Measure(Lang.X(Text), f).Width + Theme.Px(20));
        if (Parent is Row) ((Row)Parent).Again();
    }
    void Fire() { if (Enabled && Pressed != null) Pressed(); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); Fire(); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) Fire(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        Color fill = Primary ? (Hot || Focused ? Theme.Bright : Theme.Accent) : (Hot || Focused ? Theme.Line : Theme.Panel);
        if (!Enabled) fill = Theme.Panel;
        using (var b = new SolidBrush(fill)) g.FillRectangle(b, r);
        if (!Primary) using (var p = new Pen(Danger ? Theme.Red : Theme.Line)) g.DrawRectangle(p, r);
        using (var f = Theme.Font(13))
            Theme.Text(g, Text, f, r, !Enabled ? Theme.Muted : Primary ? Theme.AccentText : Danger ? Theme.Red : Theme.Fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (Focused) using (var p = new Pen(Primary ? Theme.AccentText : Danger ? Theme.Red : Theme.Accent, Theme.Px(2))) { p.Alignment = System.Drawing.Drawing2D.PenAlignment.Inset; g.DrawRectangle(p, 0, 0, Width, Height); }
    }
}

// themed single-line text box
class Input : Panel
{
    public readonly TextBox Box;
    public Input(int width, bool password)
    {
        Size = new Size(width, Theme.Px(30));
        BackColor = Theme.Line;
        Padding = new Padding(1);
        Box = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Fg, Font = Theme.Font(13), UseSystemPasswordChar = password };
        var inner = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Panel, Padding = new Padding(Theme.Px(8), Theme.Px(7), Theme.Px(8), 0) };
        Box.Dock = DockStyle.Fill;
        inner.Controls.Add(Box);
        Controls.Add(inner);
        Box.GotFocus += delegate { var s = KeyNav.StackOf(this); if (s != null && MouseButtons == MouseButtons.None) s.RevealDescendant(this); };
        // several lines: the wheel is the page's once the text can not move any more
        Box.MouseWheel += (o, e) =>
        {
            var s = KeyNav.StackOf(this);
            if (!Box.Multiline || s == null || !s.Rolling && !KeyNav.Shown(Box, e.Delta < 0)) return;
            Wheel.Mine(e); s.Roll(e);
        };
    }
    public override string Text { get { return Box.Text; } set { Box.Text = value; } }
}

// grey words in an empty text box
static class Cue
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string text);
    public static void Set(TextBox box, string text) { Action put = () => SendMessage(box.Handle, 0x1501, (IntPtr)1, Lang.X(text)); box.HandleCreated += delegate { put(); }; if (box.IsHandleCreated) put(); }
}

// owner-drawn list with keyboard + wheel scrolling
class ItemList : Ctl
{
    public int RowHeight = Theme.Px(34);
    public int Count;
    public Action<Graphics, int, Rectangle, bool> DrawItem;
    public event Action<int> Activated;            // double click / Enter
    public event Action<int> SelectionChanged;
    public event Action<int, MouseEventArgs> ItemClicked;
    public string Empty = "";
    public bool Frame = true;                       // the frame that shows the keyboard is here
    public bool LeaveAtEdges = true;                // Up on the first row / Down on the last go to the neighbouring control
    int top, sel = -1, hot = -1;
    readonly Scrollbar bar;
    readonly Wheel wheel = new Wheel();
    public ItemList() { Focusable(); bar = new Scrollbar(this, () => Count, () => Visible, () => top, (to, smooth) => { top = to; ClampTop(); Invalidate(); }); }
    protected override void OnGotFocus(EventArgs e) { if (sel < 0 && Count > 0) { sel = 0; Reveal(); } base.OnGotFocus(e); }
    public int Selected { get { return sel; } set { sel = Count == 0 ? -1 : Math.Max(-1, Math.Min(Count - 1, value)); Reveal(); Invalidate(); } }
    int Visible { get { return Math.Max(1, Height / RowHeight); } }
    void Reveal()
    {
        if (sel < 0) return;
        if (sel < top) top = sel;
        if (sel >= top + Visible) top = sel - Visible + 1;
        ClampTop();
    }
    void ClampTop() { top = Math.Max(0, Math.Min(top, Count - Visible)); }
    public void Reset(int count) { Count = count; if (sel >= count) sel = count - 1; ClampTop(); Invalidate(); }
    int HitRow(int y) { int i = top + y / RowHeight; return i >= 0 && i < Count ? i : -1; }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = bar.Move(e) ? -1 : HitRow(e.Y); if (h != hot) { hot = h; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { hot = -1; bar.Leave(); base.OnMouseLeave(e); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); bar.Up(); }
    bool barClick;
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); Focus();
        if (barClick = bar.Down(e)) return;
        int i = HitRow(e.Y);
        if (i < 0) return;
        sel = i; Invalidate();
        if (SelectionChanged != null) SelectionChanged(i);
        if (ItemClicked != null) ItemClicked(i, e);
    }
    protected override void OnDoubleClick(EventArgs e) { base.OnDoubleClick(e); if (!barClick && sel >= 0 && Activated != null) Activated(sel); }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        var s = KeyNav.StackOf(this);
        if (s != null && s.Rolling || (e.Delta > 0 ? top == 0 : top >= Count - Visible)) return;                     // the page's
        top -= wheel.Take(e, 1, Visible); ClampTop(); Invalidate(); Wheel.Mine(e);
    }
    protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || k == Keys.Enter || base.IsInputKey(k); }
    internal void Press(Keys key) { OnKeyDown(new KeyEventArgs(key)); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int old = sel;
        if (LeaveAtEdges && ((e.KeyCode == Keys.Down && (Count == 0 || sel == Count - 1)) || (e.KeyCode == Keys.Up && sel <= 0)))
        {
            var form = FindForm();
            if (form != null) KeyNav.Move(form, this, e.KeyCode == Keys.Down);
            e.Handled = true; return;
        }
        if (e.KeyCode == Keys.Down) sel = Math.Min(Count - 1, sel + 1);
        else if (e.KeyCode == Keys.Up) sel = Math.Max(0, sel - 1);
        else if (e.KeyCode == Keys.PageDown) sel = Math.Min(Count - 1, sel + Visible);
        else if (e.KeyCode == Keys.PageUp) sel = Math.Max(0, sel - Visible);
        else if (e.KeyCode == Keys.Home) sel = 0;
        else if (e.KeyCode == Keys.End) sel = Count - 1;
        else if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && sel >= 0 && Activated != null) { Activated(sel); return; }
        if (sel != old) { Reveal(); Invalidate(); if (SelectionChanged != null) SelectionChanged(sel); }
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        if (Count == 0)
        {
            using (var f = Theme.Font(13)) Theme.Text(g, Empty, f, new Rectangle(Theme.Px(12), 0, Width, RowHeight), Theme.Muted, TextFormatFlags.VerticalCenter);
            FocusRing(g, ClientRectangle);
            return;
        }
        int wide = Count > Visible ? Width - Theme.Px(10) : Width;                       // room for the scrollbar only where there is one
        for (int i = top; i < Count && (i - top) * RowHeight < Height; i++)
        {
            var r = new Rectangle(0, (i - top) * RowHeight, wide, RowHeight);
            bool selected = i == sel;
            if (selected) using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, r);
            else if (i == hot) using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, r);
            if (selected) using (var b = new SolidBrush(Focused ? Theme.Accent : Theme.Sub)) g.FillRectangle(b, r.Left, r.Top, Theme.Px(3), r.Height);
            if (DrawItem != null) DrawItem(g, i, r, selected);
        }
        bar.Paint(g);
        if (Frame) FocusRing(g, ClientRectangle);
    }
}

class Heading : Ctl
{
    public string Hint;
    public Heading(string text, string hint) { Text = text; Hint = hint; Height = Theme.Px(hint == null ? 42 : 60); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        using (var f = Theme.Bold(13)) Theme.Own(g, Lang.X(Text).ToUpper(), f, new Rectangle(0, Theme.Px(14), Width, Theme.Px(20)), Theme.Accent, TextFormatFlags.Left);
        if (Hint != null) using (var f = Theme.Font(12)) Theme.Text(g, Hint, f, new Rectangle(0, Theme.Px(35), Width, Theme.Px(18)), Theme.Muted, TextFormatFlags.Left);
    }
}

// label (+ hint) on the left, controls on the right
class Row : Ctl
{
    public string Hint;
    public bool Found;                                           // by the search: marked
    int lines = 1;                                               // of the hint
    int High { get { return Math.Max(Theme.Px(Hint == null ? 50 : 66 + (lines - 1) * 16), right.Count == 0 ? 0 : right.Max(c => c.Height) + Theme.Px(16)); } }
    readonly List<Control> right = new List<Control>();
    public bool Plain;                                             // the name comes from outside: no word of ours, so it stays as it is
    public Row(string label, string hint, params Control[] controls)
    {
        Text = label; Hint = hint;
        foreach (var c in controls) { right.Add(c); Controls.Add(c); }
        Height = High;
        Enter += delegate { Invalidate(); }; Leave += delegate { Invalidate(); };
        Layout();
    }
    void Layout()
    {
        int x = Width - Theme.Px(4);
        for (int i = right.Count - 1; i >= 0; i--)
        {
            var c = right[i];
            x -= c.Width;
            c.Location = new Point(x, (Height - c.Height) / 2);
            x -= Theme.Px(8);
        }
    }
    const TextFormatFlags Wrapped = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

    public void Again() { Layout(); Measure(); Invalidate(); }
    // a long hint goes over up to three lines
    void Measure()
    {
        if (Hint == null || Width < Theme.Px(200)) return;
        int w = Math.Max(10, (right.Count > 0 ? right[0].Left : Width) - Theme.Px(12)), n;
        using (var f = Theme.Font(12)) n = (int)Math.Round(TextRenderer.MeasureText(Lang.X(Hint), f, new Size(w, 0), Wrapped).Height / (double)TextRenderer.MeasureText("X", f, Size.Empty, TextFormatFlags.NoPadding).Height);
        n = Math.Max(1, Math.Min(3, n));
        if (n == lines) return;
        lines = n;
        Height = High;
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Layout(); Measure(); }
    // a click on the words gives the keyboard to what belongs to them
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); var c = ContainsFocus ? null : KeyNav.Stops(this).FirstOrDefault(); if (c != null) c.Focus(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Found ? Theme.Panel : BackColor);
        if (Found) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, 0, Theme.Px(3), Height);
        int inset = Found ? Theme.Px(10) : 0, textW = Math.Max(10, (right.Count > 0 ? right[0].Left : Width) - Theme.Px(12));
        using (var f = Theme.Font(14))
            Theme.Own(g, Plain ? Text : Lang.X(Text), f, new Rectangle(inset, Hint == null ? 0 : Theme.Px(12), textW - inset, Hint == null ? Height : Theme.Px(22)), !Enabled ? Theme.Muted : ContainsFocus ? Theme.Bright : Theme.Fg, Hint == null ? TextFormatFlags.VerticalCenter : TextFormatFlags.Left);
        if (Hint != null) using (var f = Theme.Font(12)) TextRenderer.DrawText(g, Lang.X(Hint), f, new Rectangle(inset, Theme.Px(36), textW - inset, Height - Theme.Px(42)), Theme.Muted, Wrapped | TextFormatFlags.EndEllipsis);
        using (var p = new Pen(ContainsFocus ? Theme.Sub : Theme.Panel)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
    }
}

// a line of plain text (status messages, notes)
class Note : Ctl
{
    public Color Colour = Theme.Sub;
    readonly int least;
    public Note(string text, int lines) { Text = text; Height = least = Theme.Px(20 * lines + 4); }
    public void Set(string text, Color c) { Text = text; Colour = c; Invalidate(); }
    const TextFormatFlags Wrapped = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    // the lines are counted for the English text: a longer one, as in German, gets the room it needs
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Width < Theme.Px(200) || Text == "") return;
        int need; using (var f = Theme.Font(13)) need = TextRenderer.MeasureText(Lang.X(Text), f, new Size(Width, 0), Wrapped).Height + Theme.Px(4);
        if (Math.Max(least, need) != Height) Height = Math.Max(least, need);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        using (var f = Theme.Font(13))
            TextRenderer.DrawText(g, Lang.X(Text), f, new Rectangle(0, 0, Width, Height), Colour, Wrapped);
    }
}

// buttons in a line
class ButtonBar : Panel
{
    public ButtonBar(params Btn[] buttons)
    {
        BackColor = Theme.Bg; Height = Theme.Px(36);
        foreach (var b in buttons) Controls.Add(b);
        Relayout();
    }
    public void Relayout()
    {
        int x = 0;
        foreach (Control b in Controls) { if (!b.Visible && b.IsHandleCreated) continue; b.Location = new Point(x, Theme.Px(3)); x += b.Width + Theme.Px(8); }
        Width = Math.Max(10, x);
    }
}

// ====================================================================== pages
abstract class Page : Panel
{
    public string Title, Subtitle, Key;
    protected readonly Stack Body;
    public Stack Content { get { return Body; } }
    protected Page(string key, string title, string subtitle)
    {
        Key = key; Title = title; Subtitle = subtitle;
        BackColor = Theme.Bg; Dock = DockStyle.Fill;
        Body = new Stack { Dock = DockStyle.Fill };
        Controls.Add(Body);
    }
    public bool Built;
    public void EnsureBuilt() { if (Built) return; Built = true; Build(); }
    protected abstract void Build();
    public virtual void Shown() { }
    public Control Last;                                          // what had the keyboard when it went back to the menu
    // where the keyboard goes when you enter the page (Enter / Right in the menu); null: its first control
    public virtual Control FirstFocus { get { return null; } }
    public virtual void Hidden() { }
    public virtual void Finish() { }                              // what waits a moment before it is saved: now (the command mado)
    public static Action<string, bool> Status = delegate { };
    protected static void Say(string text) { Status(text, false); }
    protected static void Fail(string text) { Status(text, true); }
}

// ---------------------------------------------------------------------- bar
// Saved to madomakase.json; BarConfig writes YASB's files from it, and YASB applies them at once.
class BarPage : Page
{
    static readonly string[] Positions = BarOrder.Parts;

    internal static readonly string[][] Catalog =
    {
        new[] { "launcher", "Launcher", "Magnifying glass; click to open the launcher. Not in Windows Mode: the dock has the app menu and the search", "left" },
        new[] { "workspaces", "Workspaces", "This monitor's 1-5 always, 6-10 when used; click to switch, scroll to cycle", "left" },
        new[] { "time", "Clock", "Click for the calendar", "center" },
        new[] { "date", "Date", "Weekday and date in the Windows regional format", "center" },
        new[] { "media", "Now playing", "Title and artist; click for cover, timeline and controls", "center" },
        new[] { "tray", "System tray", "On the bar of the Windows main display", "right" },
        new[] { "memory", "Memory usage", "Click for a graph and details", "right" },
        new[] { "battery", "Battery", "Hidden on PCs without one", "right" },
        new[] { "keyboard", "Keyboard layout", "Click for the installed layouts", "right" },
        new[] { "cpu", "CPU gauge", "Needle gauge; click for a graph and details", "right" },
        new[] { "traffic", "Network traffic", "Download and upload now; click for the use per day, right-click for the total since the start", "right" },
        new[] { "network", "Network", "Wi-Fi / Ethernet icon; click for the Wi-Fi networks", "right" },
        new[] { "bluetooth", "Bluetooth", "Off / on / connected; click for the switch and the paired devices", "right" },
        new[] { "localsend", "LocalSend", "Send files and the clipboard to devices nearby. Hidden where LocalSend is not installed", "right" },
        new[] { "sound", "Sound", "Volume; click for devices, apps and the microphone, scroll to change, right-click to mute", "right" },
        new[] { "mic", "Microphone", "Click: all microphones off, or on again. Red and crossed out while they are off", "center" },
        new[] { "voice", "Voice", "Shows that it listens, and what was done, in place of the small popup; click: speak. Settings > Voice switches speaking on", "left" },
        new[] { "nightlight", "Night light", "Click for the switch and the strength, right-click for on / off, scroll for the strength", "center" },
        new[] { "caffeine", "Caffeine", "Keeps the PC and the display awake; click for how long, right-click for on / off", "right" },
        new[] { "nettools", "Network tools", "Ping, traceroute, DNS, whois, ports, devices, speed test, connections, public IP", "right" },
        new[] { "ai", "AI", "Ask an AI and read the answer right there; Settings > AI chooses which one", "right" },
        new[] { "remote", "Remote", "Other PCs by AnyDesk, TeamViewer, RustDesk, RDP, Moonlight and SSH: search and favorites", "right" },
        new[] { "contacts", "Contacts", "People with their numbers, addresses and birthdays. Switched on in Settings > Sync Devices", "right" },
        new[] { "terminal", "Terminal", "Your WSL distributions and the profiles of Windows Terminal, PowerShell first of all", "right" },
        new[] { "remind", "Tasks", "To-dos, reminders (in 20 minutes, every day at 9), and tasks that the AI does at their time", "center" },
        new[] { "timer", "Timer", "Alarms, timers and a stopwatch. What runs is shown beside the icon", "center" },
        new[] { "notifications", "Notifications", "The notifications of Windows and your apps in a list; right-click: silent. Popups: Settings > Notifications", "right" },
        new[] { "power", "Power", "Opens the power menu, as Win+Esc does", "right" },
    };

    List<BarItem> widgets = new List<BarItem>();
    BarOrder order;
    Panel pending;
    Dictionary<string, object> layout;
    System.Windows.Forms.Timer saveTimer;
    Slider height, font, spacing;
    int startHeight;

    public BarPage() : base("bar", "Bar", "What the bar shows, where, and how it looks.") { }

    static string LayoutFile { get { return HelperSettings.LayoutFile; } }

    void Load()
    {
        widgets.Clear();
        layout = File.Exists(LayoutFile) ? Json.ReadFile(LayoutFile) : new Dictionary<string, object>();
        var hidden = new HashSet<string>(Json.List(Json.Get(layout, "hidden")).OfType<string>());
        var known = Catalog.Concat(BarConfig.OwnWidgets()).Where(c => JustBar.HasWidget(c[0]))
            .Select(c => JustBar.On && c[0] == "notifications" ? new[] { c[0], c[1], "Tasks that are due, events and answers of the AI, in a list; right-click: silent", c[3] } : c).ToList();
        foreach (var pos in Positions)
            foreach (var id in Json.List(Json.Get(layout, pos)).OfType<string>())
            {
                if (Regex.IsMatch(id, @"^spacer\d+$") && !widgets.Any(w => w.Id == id))
                {
                    widgets.Add(new BarItem { Id = id, Label = "Spacer", Pos = pos, On = true, Size = Json.Int(Json.Get(Json.Get(layout, "spacers"), id), 24) });
                    continue;
                }
                var c = known.FirstOrDefault(x => x[0] == id);
                if (c == null || widgets.Any(w => w.Id == id)) continue;
                widgets.Add(new BarItem { Id = id, Label = c[1], Hint = c[2], Pos = pos, On = !hidden.Contains(id) });
            }
        foreach (var c in known)
            if (!widgets.Any(w => w.Id == c[0]))
                widgets.Add(new BarItem { Id = c[0], Label = c[1], Hint = c[2], Pos = c[3], On = false });
        widgets = widgets.OrderBy(w => Array.IndexOf(Positions, w.Pos)).ThenBy(w => widgets.IndexOf(w)).ToList();
    }

    protected override void Build()
    {
        Load();
        saveTimer = new System.Windows.Forms.Timer { Interval = 300 };
        saveTimer.Tick += delegate { saveTimer.Stop(); Save(false); };
        PendingBar();
        Render();
    }

    void Render()
    {
        Body.SuspendLayout();
        Body.Clear();
        if (!File.Exists(LayoutFile))
            Body.Add(new Note("The bar is not set up (" + LayoutFile + " is missing). Run the installer again.", 1), 0);
        Body.Add(new Heading("Widgets", "Drag to move, or Ctrl+Up / Down. Space switches on and off. Nothing changes on the bar until you apply it"), 0);
        order = Body.Add(new BarOrder(), 0);
        order.Items = widgets;
        order.Changed += delegate { Pending(true); };
        var addSpacer = new Btn("Add spacer", false) { Width = Theme.Px(130) };
        addSpacer.Pressed += delegate { order.AddSpacer(); };
        Body.Add(new Row("Spacer", "Room between two widgets, below the one chosen above. Click its number to type the width", addSpacer), 0);
        if (JustBar.HasRow("bar", "Launcher"))
        {
            Body.Add(new Heading("Launcher", null), 0);
            var launcher = new Chooser { Options = new[] { "Flow Launcher", "Quick Launch" }, Width = Theme.Px(190) };
            launcher.Index = BarConfig.QuickLaunch(layout) ? 1 : 0;
            launcher.Changed += i => SetLauncher(i == 1);
            Body.Add(new Row("Launcher", "What Win+Space, Win+S and the launcher icon open. Quick Launch is YASB's own", launcher), 0);
        }

        Body.Add(new Heading("Look", null), 0);
        height = new Slider { Min = 20, Max = 48, Value = BarHeight(), Suffix = " px" };
        font = new Slider { Min = 18, Max = 40, Value = (int)Math.Round(Json.Num(Json.Get(layout, "font_size"), 12.5) * 2) };
        font.Format = v => (v / 2.0).ToString() + " px";
        spacing = new Slider { Min = 4, Max = 32, Value = Json.Int(Json.Get(layout, "widget_spacing"), 14), Suffix = " px" };
        startHeight = height.Value;
        font.Committed += delegate { Queue(); };
        spacing.Committed += delegate { Queue(); };
        height.Committed += v => SetHeight(v);
        var edge = new Chooser { Options = new[] { "Top", "Bottom" }, Width = Theme.Px(150) };
        edge.Index = BarConfig.Bottom(layout) ? 1 : 0;
        edge.Changed += i => SetEdge(i == 1);
        if (JustBar.HasRow("bar", "Position")) Body.Add(new Row("Position", "Of the bar, on every monitor. Bottom: best with Windows' taskbar hidden (Windows page)", edge), 0);
        Body.Add(new Row("Bar height", "Windows keep this much room", height), 0);
        Body.Add(new Row("Font size", null, font), 0);
        var strong = new Toggle { Checked = BarConfig.Stronger(layout) };
        strong.Changed += on => SetStronger(on);
        Body.Add(new Row("Stronger text", "The text on the bar a little bolder: for fonts with thin lines, and small screens. The popups stay as they are", strong), 0);
        Body.Add(new Row("Space between widgets", null, spacing), 0);
        var through = new Slider { Min = 0, Max = 100, Step = 5, Value = BarConfig.Transparency(layout), Suffix = " %" };
        through.Committed += v => SetTransparency(v);
        Body.Add(new Row("Transparency", "How much of the wallpaper shows through the bar and its workspaces. Its popups stay solid", through), 0);
        var shape = new ShapeChooser { Index = Array.IndexOf(BarConfig.Shapes, BarConfig.Shape(layout)) };
        shape.Changed += i => SetShape(BarConfig.Shapes[i]);
        if (JustBar.HasRow("bar", "Shape of the workspaces")) Body.Add(new Row("Shape of the workspaces", "Square, rounded, squircle, circle or pill", shape), 0);
        var card = new Toggle { Checked = BarConfig.NoCard(layout) };
        card.Changed += on => { if (!SetNoCard(on)) card.Checked = !on; };
        Body.Add(new Row(NoCardRow, "Less memory, and better for the battery. The bar starts again", card), 0);
        Body.Space(20);
        Body.ResumeLayout();
    }

    // the line at the bottom while there is something to apply
    void PendingBar()
    {
        pending = new Panel { Dock = DockStyle.Bottom, Height = Theme.Px(54), BackColor = Theme.Panel, Visible = false };
        var text = new Ctl { Dock = DockStyle.Fill, BackColor = Theme.Panel };
        text.Paint += (s, e) => { using (var f = Theme.Font(13)) Theme.Text(e.Graphics, "Not on the bar yet", f, new Rectangle(Theme.Px(14), 0, text.Width, text.Height), Theme.Fg, TextFormatFlags.VerticalCenter); };
        var apply = new Btn("Apply", true) { Width = Theme.Px(110) };
        var discard = new Btn("Discard", false) { Width = Theme.Px(110) };
        apply.Pressed += delegate { Apply(); };
        discard.Pressed += delegate { Load(); order.Items = widgets; Pending(false); Say("Changes discarded"); };
        var right = new Panel { Dock = DockStyle.Right, Width = Theme.Px(250), BackColor = Theme.Panel };
        discard.Location = new Point(Theme.Px(10), Theme.Px(12));
        apply.Location = new Point(Theme.Px(128), Theme.Px(12));
        right.Controls.Add(discard); right.Controls.Add(apply);
        pending.Controls.Add(text); pending.Controls.Add(right);
        Controls.Add(pending);
    }

    void Pending(bool on) { pending.Visible = on; }
    public bool Unsaved { get { return pending != null && pending.Visible; } }

    void Apply()
    {
        widgets = order.Items;
        Save(true);
        Pending(false);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (key == (Keys.Control | Keys.S) && Unsaved) { order.Focus(); Apply(); return true; }
        return base.ProcessCmdKey(ref msg, key);
    }
    void Queue() { saveTimer.Stop(); saveTimer.Start(); }
    public override void Finish() { if (saveTimer != null && saveTimer.Enabled) { saveTimer.Stop(); Save(false); } }

    // widgetsToo: also what the list holds; else only the look, and the list waits for Apply
    void Save(bool widgetsToo)
    {
        try
        {
            var l = File.Exists(LayoutFile) ? Json.ReadFile(LayoutFile) : new Dictionary<string, object>();
            if (widgetsToo)
            {
                foreach (var pos in Positions) l[pos] = widgets.Where(w => w.Pos == pos).Select(w => (object)w.Id).ToList();
                l["hidden"] = widgets.Where(w => !w.On).Select(w => (object)w.Id).ToList();
                var sizes = new Dictionary<string, object>();
                foreach (var w in widgets.Where(x => x.Spacer)) sizes[w.Id] = w.Size;
                if (sizes.Count > 0) l["spacers"] = sizes; else l.Remove("spacers");
            }
            l["font_size"] = font.Value / 2.0;
            l["widget_spacing"] = spacing.Value;
            Json.WriteFile(LayoutFile, l);
            layout = l;
            BarConfig.Write();
            Say("Bar updated");
        }
        catch (Exception e) { Fail("Could not save the bar: " + e.Message); }
    }

    void SetShape(string shape)
    {
        try
        {
            var l = Json.ReadFile(LayoutFile);
            if (shape == BarConfig.Shapes[0]) l.Remove("workspace_shape"); else l["workspace_shape"] = shape;
            Json.WriteFile(LayoutFile, l);
            layout = l;
            BarConfig.Write();
            Say("Bar updated");
        }
        catch (Exception e) { Fail("Could not save the bar: " + e.Message); }
    }

    void SetStronger(bool on)
    {
        try
        {
            var l = Json.ReadFile(LayoutFile);
            if (on) l["stronger_text"] = true; else l.Remove("stronger_text");
            Json.WriteFile(LayoutFile, l);
            layout = l;
            BarConfig.Write();
            Say("Bar updated");
        }
        catch (Exception e) { Fail("Could not save the bar: " + e.Message); }
    }

    void SetTransparency(int percent)
    {
        try
        {
            var l = Json.ReadFile(LayoutFile);
            if (percent == 0) l.Remove("transparency"); else l["transparency"] = percent;
            Json.WriteFile(LayoutFile, l);
            layout = l;
            BarConfig.Write();
            Say(percent == 0 ? "The bar is solid" : "The bar is " + percent + " % transparent");
        }
        catch (Exception e) { Fail("Could not save the bar: " + e.Message); }
    }

    void SetLauncher(bool quick)
    {
        try
        {
            var l = Json.ReadFile(LayoutFile);
            l["launcher_app"] = quick ? "quicklaunch" : "flow";
            Json.WriteFile(LayoutFile, l);
            layout = l;
            BarConfig.Write();
            Say("Win+Space opens " + (quick ? "YASB's Quick Launch" : "Flow Launcher"));
        }
        catch (Exception e) { Fail("Could not change the launcher: " + e.Message); }
    }

    // GlazeWM's gap at the bar's edge: bar height + edge gap; at the other one just the edge gap
    public static bool SetGaps(int gap)
    {
        if (JustBar.On) return true;                                    // the helper keeps the room free (WorkArea.cs)
        bool bottom = false;
        try { bottom = BarConfig.Bottom(Json.ReadFile(HelperSettings.LayoutFile)); } catch { }
        int bar = BarHeight();
        GlazeConfig.Set("outer_gap_top", "\"" + (gap + (bottom ? 0 : bar)) + "px\"");
        return GlazeConfig.Set("outer_gap_bottom", "\"" + DockConfig.BottomGap(HelperSettings.Load(), gap) + "px\"");
    }

    const string NoCardRow = "Draw without the graphics card";
    bool SetNoCard(bool on)
    {
        try
        {
            BarConfig.WriteNoCard(on);
            var l = File.Exists(LayoutFile) ? Json.ReadFile(LayoutFile) : new Dictionary<string, object>();
            l["no_graphics_card"] = on;
            Json.WriteFile(LayoutFile, l);
            layout = l;
        }
        catch (Exception e) { Fail("Could not save the bar: " + e.Message); return false; }
        ThreadPool.QueueUserWorkItem(delegate { Sys.StartBarAnew(); });
        Say(on ? "The bar draws without the graphics card" : "The bar draws with the graphics card");
        return true;
    }

    void SetEdge(bool bottom)
    {
        try
        {
            var l = Json.ReadFile(LayoutFile);
            l["edge"] = bottom ? "bottom" : "top";
            Json.WriteFile(LayoutFile, l);
            layout = l;
            SetGaps(GlazeConfig.Px("outer_gap", 8));
            BarConfig.Write();
            Say("Bar at the " + (bottom ? "bottom" : "top"));
        }
        catch (Exception e) { Fail("Could not move the bar: " + e.Message); }
    }

    public static int BarHeight()
    {
        try { return BarConfig.Height(Json.ReadFile(HelperSettings.LayoutFile)); } catch { return 30; }
    }

    void SetHeight(int v)
    {
        if (v == startHeight) return;
        try
        {
            var l = Json.ReadFile(LayoutFile);
            l["height"] = v;
            Json.WriteFile(LayoutFile, l);
            layout = l;
            BarConfig.Write();
            // GlazeWM keeps the bar free with its top gap (bar height + edge gap)
            SetGaps(GlazeConfig.Px("outer_gap", 8));
            startHeight = v;
            Say("Bar height " + v + " px");
        }
        catch (Exception e) { Fail("Could not change the height: " + e.Message); }
    }
}
// Which apps the bar's system tray shows at all. Windows lists every app that ever put an icon in the tray under
// HKCU\Control Panel\NotifyIconSettings; apps switched off go to madomakase.json "tray_hidden" (exe names), which
// becomes the tray widget's "hideIcons". Which of the others sit on the bar and which behind the arrow is YASB's own
// job: Ctrl+click an icon to pin it.
class TrayPage : Page
{
    public TrayPage() : base("tray", "Tray", "Which icons the system tray on the bar shows (on the Windows main display).") { }

    static string LayoutFile { get { return HelperSettings.LayoutFile; } }

    class App { public string Exe, Name; public bool Running; }

    static readonly Dictionary<string, Environment.SpecialFolder> KnownFolders = new Dictionary<string, Environment.SpecialFolder>(StringComparer.OrdinalIgnoreCase)
    {
        { "{6D809377-6AF0-444B-8957-A3773F02200E}", Environment.SpecialFolder.ProgramFiles },
        { "{7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E}", Environment.SpecialFolder.ProgramFilesX86 },
        { "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}", Environment.SpecialFolder.System },
        { "{D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27}", Environment.SpecialFolder.SystemX86 },
        { "{F38BF404-1D43-42F2-9305-67DE0B28FC23}", Environment.SpecialFolder.Windows },
    };

    protected override void Build()
    {
        Body.SuspendLayout();
        Body.Clear();
        var layout = File.Exists(LayoutFile) ? Json.ReadFile(LayoutFile) : new Dictionary<string, object>();
        bool used = new[] { "left", "center", "right" }.Any(p => Json.List(Json.Get(layout, p)).OfType<string>().Contains("tray"))
                    && !Json.List(Json.Get(layout, "hidden")).OfType<string>().Contains("tray");
        if (!used)
        {
            Body.Add(new Note("The system tray widget is turned off. Turn it on on the Bar page.", 1), 0);
            Body.ResumeLayout();
            return;
        }
        var hidden = Hidden(layout);
        Body.Add(new Heading("Apps", "Off hides the app's icons. The others wait behind the bar's arrow; Ctrl+click pins one"), 0);
        foreach (var a in Apps(hidden))
        {
            var t = new Toggle { Checked = !hidden.Contains(a.Exe) };
            string exe = a.Exe, name = a.Name;
            t.Changed += on => SetHidden(exe, name, !on);
            Body.Add(new Row(a.Name, a.Exe + (a.Running ? "" : "   (not running)"), t), 0);
        }
        Body.Space(20);
        Body.ResumeLayout();
    }

    static HashSet<string> Hidden(Dictionary<string, object> layout)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in Json.List(Json.Get(layout, "tray_hidden")).OfType<string>()) set.Add(e);
        return set;
    }

    static List<App> Apps(HashSet<string> hidden)
    {
        var apps = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using (var root = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                if (root != null)
                    foreach (var id in root.GetSubKeyNames())
                        using (var k = root.OpenSubKey(id))
                        {
                            var path = k == null ? null : k.GetValue("ExecutablePath") as string;
                            if (string.IsNullOrEmpty(path)) continue;
                            var m = Regex.Match(path, @"^(\{[0-9A-Fa-f-]+\})(.*)$");
                            Environment.SpecialFolder f;
                            if (m.Success && KnownFolders.TryGetValue(m.Groups[1].Value, out f))
                                path = Environment.GetFolderPath(f) + m.Groups[2].Value;
                            string exe = Path.GetFileName(path);
                            if (string.IsNullOrEmpty(exe) || apps.ContainsKey(exe)) continue;
                            apps[exe] = new App { Exe = exe, Name = FriendlyName(exe, path) };
                        }
        }
        catch { }
        foreach (var h in hidden) if (!apps.ContainsKey(h)) apps[h] = new App { Exe = h, Name = Path.GetFileNameWithoutExtension(h) };
        foreach (var a in apps.Values) a.Running = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(a.Exe)).Length > 0;
        return apps.Values.OrderByDescending(a => a.Running).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    static string FriendlyName(string exe, string path)
    {
        if (exe.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) return "Windows (sound, network, Bluetooth, ...)";
        try
        {
            if (File.Exists(path))
            {
                var d = FileVersionInfo.GetVersionInfo(path).FileDescription;
                if (!string.IsNullOrWhiteSpace(d)) return d.Trim();
            }
        }
        catch { }
        return Path.GetFileNameWithoutExtension(exe);
    }

    void SetHidden(string exe, string name, bool hide)
    {
        try
        {
            var l = File.Exists(LayoutFile) ? Json.ReadFile(LayoutFile) : new Dictionary<string, object>();
            var list = Json.List(Json.Get(l, "tray_hidden")).Where(r => !(r is string && string.Equals((string)r, exe, StringComparison.OrdinalIgnoreCase))).ToList();
            if (hide) list.Add(exe);
            l["tray_hidden"] = list;
            Json.WriteFile(LayoutFile, l);
            BarConfig.Write();
            Say(name + (hide ? " hidden" : " shown"));
        }
        catch (Exception e) { Fail(e.Message); }
    }
}

// ---------------------------------------------------------------------- windows
// Windows Settings > Accessibility > Visual effects > Animation effects, and "Animate windows when minimizing and maximizing". The setup switches
// both off (Set-WindowsBehaviour in setup\Steps.ps1) and leaves them alone at an update when they are on; the uninstaller puts back what was there.
static class WindowsAnimations
{
    [StructLayout(LayoutKind.Sequential)] struct INFO { public uint Size; public int Min; }
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint ui, ref INFO info, uint winIni);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint ui, out int on, uint winIni);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint ui, IntPtr on, uint winIni);
    static INFO New(int min) { return new INFO { Size = (uint)Marshal.SizeOf(typeof(INFO)), Min = min }; }
    public static bool On
    {
        get
        {
            var i = New(0); int client;
            return SystemParametersInfo(0x48, i.Size, ref i, 0) && i.Min != 0 || SystemParametersInfo(0x1042, 0, out client, 0) && client != 0;
        }
    }
    public static void Set(bool on)
    {
        var i = New(on ? 1 : 0);
        SystemParametersInfo(0x49, i.Size, ref i, 3);                          // 3: keep it, and tell the programs
        SystemParametersInfo(0x1043, 0, new IntPtr(on ? 1 : 0), 3);
    }
}

// Windows' built-in focus follows mouse (Ease of Access: "Activate a window by hovering over it with the mouse")
static class NativeTracking
{
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint ui, IntPtr pv, uint winIni);
    const uint SET = 0x1001, SET_ZORDER = 0x100D, SET_TIMEOUT = 0x2003, SAVE = 0x1 | 0x2;
    public static void Set(bool on, int delayMs)
    {
        SystemParametersInfo(SET, 0, new IntPtr(on ? 1 : 0), SAVE);
        if (!on) return;
        SystemParametersInfo(SET_ZORDER, 0, IntPtr.Zero, SAVE);              // focus only, never bring to front
        SystemParametersInfo(SET_TIMEOUT, 0, new IntPtr(delayMs), SAVE);
    }
}

class WindowsPage : Page
{
    public WindowsPage() : base("windows", "Windows", "Gaps, borders and how focus follows the mouse. GlazeWM reloads its config by itself.") { }

    protected override void Build()
    {
        if (!File.Exists(HelperSettings.GlazeConfig))
            Body.Add(new Note("GlazeWM's config was not found at " + HelperSettings.GlazeConfig + ".", 1), 0);

        Body.Add(new Heading("Gaps", null), 0);
        var inner = new Slider { Min = 0, Max = 60, Value = GlazeConfig.Px("inner_gap", 8), Suffix = " px" };
        var outer = new Slider { Min = 0, Max = 60, Value = GlazeConfig.Px("outer_gap", 8), Suffix = " px" };
        inner.Committed += v => Set("inner_gap", "\"" + v + "px\"", "Gap between windows " + v + " px");
        outer.Committed += v => { BarPage.SetGaps(v); Set("outer_gap", "\"" + v + "px\"", "Gap at screen edges " + v + " px"); };
        Body.Add(new Row("Between windows", "Space between tiled windows", inner), 0);
        Body.Add(new Row("Screen edges", "Space between windows and the edge of the screen (below the bar)", outer), 0);

        Body.Add(new Heading("Borders", null), 0);
        var border = new Toggle { Checked = GlazeConfig.Flag("border", true) };
        border.Changed += on => Set("border", on ? "true" : "false", "Borders " + (on ? "on" : "off"));
        Body.Add(new Row("Window border", "Focused window in the theme's accent, the others dimmed (Windows 11)", border), 0);
        // the helper does both (Frames.cs, Corners.cs)
        var look = HelperSettings.Load();
        var thick = new Slider { Min = 1, Max = Borders.Max, Value = Borders.Width(look), Suffix = " px" };
        var round = new Slider { Min = 0, Suffix = " px" };
        Action corners = delegate
        {
            var s = HelperSettings.Load();
            round.Max = Corners.Most(Borders.Width(s)); round.Step = Borders.Width(s) == 1 ? 4 : 1; round.Value = Corners.Radius(s);
            round.Invalidate();
        };
        thick.Committed += v => { SetHelper(Borders.Key, v == 1 ? null : (object)v); corners(); Say("Border thickness " + v + " px"); };
        Body.Add(new Row("Border thickness", "More than 1 px grows into the gap around the window", thick), 0);
        corners();
        round.Committed += v => { try { var s = HelperSettings.Load(); Corners.Choose(s, v); HelperSettings.Save(s); Say("Corner radius " + v + " px"); } catch (Exception e) { Fail(e.Message); } };
        Body.Add(new Row("Corner radius", "0 is square. Windows itself knows 4 and 8 px; with a thicker border there is every step, and rounder ones. The bar and its popups stay square", round), 0);

        // the helper does it (Fader.cs); GlazeWM's own transparency is off
        Body.Add(new Heading("Opacity", null), 0);
        var see = HelperSettings.Load();
        var fade = new Toggle { Checked = SeeThrough.General(see) };
        var opacity = new Slider { Min = 20, Max = 100, Value = SeeThrough.Opacity(see), Suffix = " %" };
        fade.Changed += on => { SetHelper(SeeThrough.Key, on); Say("See-through windows " + (on ? "on" : "off")); };
        opacity.Committed += v => { SetHelper(SeeThrough.OpacityKey, v); Say("Windows without focus: " + v + " % opaque"); };
        Body.Add(new Row("See-through windows", "Windows without the focus let the wallpaper show through; borderless games do not", fade), 0);
        Body.Add(new Row("Opacity", "How solid the windows without focus are", opacity), 0);
        Body.Add(new Note("Open windows. Click one to switch it, the same as Win+O on it. Whole workspaces: Win+Alt+O or the Workspaces page.", 2), 0);
        open = new ItemList { RowHeight = Theme.Px(32), Height = Theme.Px(170), Width = Theme.Px(640), Empty = "No windows" };
        open.DrawItem = DrawOpen;
        open.Activated += SwitchOpen;
        open.ItemClicked += (i, e) => { if (e.Clicks == 1 && e.Button == MouseButtons.Left) SwitchOpen(i); };
        Body.Add(open, Theme.Px(6));
        poll = new System.Windows.Forms.Timer { Interval = 2000 };
        poll.Tick += delegate { LookOpen(); };

        Body.Add(new Heading("Mouse and focus", null), 0);
        // "windows" (default): every window, the helper does it (MouseRules.cs);
        // "glazewm": GlazeWM's focus_follows_cursor; "off". Stored in settings.json "focus_follows_mouse".
        var ffm = new Chooser { Options = new[] { "Off", "All windows", "GlazeWM" }, Width = Theme.Px(150) };
        string mode = FocusMode();
        ffm.Index = mode == "off" ? 0 : mode == "glazewm" ? 2 : 1;
        ffm.Changed += i => SetFocusMode(new[] { "off", "windows", "glazewm" }[i]);
        Body.Add(new Row("Focus follows mouse", "All windows, or GlazeWM's own for those it manages. Off where tiling is off", ffm), 0);
        // the helper does it (MouseRules.cs); GlazeWM's own is off
        var mff = new Toggle { Checked = HelperSettings.Flag(HelperSettings.Load(), "mouse_follows_focus", true) };
        mff.Changed += on => { SetHelper("mouse_follows_focus", on); Say("Mouse follows focus " + (on ? "on" : "off")); };
        Body.Add(new Row("Mouse follows focus", "The mouse goes to what you focus with a shortcut or a swipe. Off where tiling is off", mff), 0);

        var helper = HelperSettings.Load();
        var grab = new Toggle { Checked = HelperSettings.Flag(helper, "win_drag", true) };
        grab.Changed += on => { SetHelper("win_drag", on); Say("Win + mouse moves and sizes windows " + (on ? "on" : "off")); };
        Body.Add(new Row("Win + mouse moves and sizes windows", "Hold the Windows key and drag anywhere in a window: the left button moves it, the right one changes its size", grab), 0);
        // the helper does it (AdminPrompt.cs)
        var ask = new Toggle { Checked = HelperSettings.Flag(helper, "admin_prompt_front", true) };
        ask.Changed += on => { SetHelper("admin_prompt_front", on); Say("Questions for admin rights to the front " + (on ? "on" : "off")); };
        Body.Add(new Row("Questions for admin rights to the front", "Windows sometimes leaves them behind other windows, blinking on the taskbar. Not while you type, and not over a game", ask), 0);
        var bars = new Chooser { Options = new[] { "Auto-hide", "Hidden", "Shown" }, Width = Theme.Px(150) };
        var barMode = Json.Get(helper, "taskbar") as string;
        bars.Index = barMode == "hidden" ? 1 : barMode == "shown" ? 2 : 0;
        bars.Changed += i => { SetHelper("taskbar", new[] { "autohide", "hidden", "shown" }[i]); Say("Windows taskbar: " + bars.Options[i].ToLowerInvariant()); };
        Body.Add(new Heading("Windows taskbar", null), 0);
        Body.Add(new Row("Taskbar", "Hidden: not there at all. Win+Ctrl+T switches between hidden and shown", bars), 0);
        Body.Add(new Heading("New windows and cursor", null), 0);
        var jump = new Toggle { Checked = HelperSettings.Flag(helper, "focus_new_windows", true) };
        jump.Changed += on => { SetHelper("focus_new_windows", on); Say("Jump to new windows " + (on ? "on" : "off")); };
        Body.Add(new Row("Jump to new windows", "A newly opened window gets the focus and the cursor moves onto it", jump), 0);
        var smooth = new Toggle { Checked = HelperSettings.Flag(helper, "smooth_changes", true) };
        smooth.Changed += on => { SetHelper("smooth_changes", on); Say("Smooth changes " + (on ? "on" : "off")); };
        Body.Add(new Row("Smooth changes", "Windows opening, closing and changing layout fade in finished, instead of moving about", smooth), 0);
        var moves = new Toggle { Checked = WindowsAnimations.On };
        moves.Changed += on => { WindowsAnimations.Set(on); Say("Windows' own animations " + (on ? "on" : "off")); };
        Body.Add(new Row("Windows' own animations", "Windows and menus that grow, slide and fade. Off is calmer with tiling: the setup switches them off", moves), 0);
        var swipes = new Toggle { Checked = HelperSettings.Flag(helper, "touchpad_swipes", true) };
        swipes.Changed += on => { SetHelper("touchpad_swipes", on); Say("Touchpad swipes " + (on ? "on" : "off: Windows' own are back, maybe only after signing in again")); };
        Body.Add(new Row("Touchpad swipes", "Laptops: three fingers focus a window, four switch workspaces (1-10, empty ones too); left = next", swipes), 0);
        var hide = new Toggle { Checked = HelperSettings.Flag(helper, "hide_cursor", false) };
        var after = new Slider { Min = 1, Max = 30, Value = Math.Max(1, Math.Min(30, Json.Int(Json.Get(helper, "hide_cursor_seconds"), 5))), Suffix = " s" };
        hide.Changed += on => { SetHelper("hide_cursor", on); Say("Hide idle cursor " + (on ? "on" : "off")); };
        after.Committed += v => { SetHelper("hide_cursor_seconds", v); Say("Cursor hides after " + v + " s"); };
        Body.Add(new Row("Hide the cursor when idle", "The pointer disappears while the mouse is not moved and comes back on the next move", hide), 0);
        Body.Add(new Row("Hide after", null, after), 0);
    }

    // ---------------------------------------------------------------- see-through, single windows
    sealed class OpenWindow { public IntPtr Handle; public string Title, Program, Workspace; }
    ItemList open;
    List<OpenWindow> windows = new List<OpenWindow>();
    Dictionary<string, object> openSettings = new Dictionary<string, object>();
    System.Windows.Forms.Timer poll;

    public override void Shown() { if (poll != null) { LookOpen(); poll.Start(); } }
    public override void Hidden() { if (poll != null) poll.Stop(); }

    static bool Sees(Dictionary<string, object> s, OpenWindow w) { return SeeThrough.Window(s, w.Handle) ?? Otherwise(s, w); }
    static bool Otherwise(Dictionary<string, object> s, OpenWindow w) { return SeeThrough.Workspace(s, w.Workspace) && !SeeThrough.Bare(w.Handle); }

    void LookOpen()
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            var found = new List<OpenWindow>();
            try { foreach (var ws in GlazeIpc.Monitors().SelectMany(m => Json.List(Json.Get(m, "children")))) Collect(ws, Json.Get(ws, "name") as string, found); } catch { }
            var s = HelperSettings.Load();
            try { BeginInvoke((Action)delegate { windows = found.OrderBy(w => w.Program, StringComparer.OrdinalIgnoreCase).ThenBy(w => w.Handle.ToInt64()).ToList(); openSettings = s; open.Reset(windows.Count); }); } catch { }
        });
    }

    static void Collect(object container, string workspace, List<OpenWindow> found)
    {
        foreach (var c in Json.List(Json.Get(container, "children")))
            if (Json.Get(c, "type") as string != "window") Collect(c, workspace, found);
            else found.Add(new OpenWindow { Handle = new IntPtr(Convert.ToInt64(Json.Get(c, "handle") ?? 0L)), Title = Json.Get(c, "title") as string ?? "", Program = Json.Get(c, "processName") as string ?? "", Workspace = workspace });
    }

    void DrawOpen(Graphics g, int i, Rectangle r, bool sel)
    {
        var w = windows[i];
        bool on = Sees(openSettings, w);
        using (var f = Theme.Font(13))
        {
            Theme.Own(g, w.Title == "" ? w.Program : w.Program + "  " + w.Title, f, new Rectangle(r.Left + Theme.Px(12), r.Top, r.Width - Theme.Px(170), r.Height), Theme.Fg, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            Theme.Text(g, on ? "see-through" : "solid", f, new Rectangle(r.Right - Theme.Px(150), r.Top, Theme.Px(140), r.Height), on ? Theme.Accent : Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        }
    }

    void SwitchOpen(int i)
    {
        var w = windows[i];
        var s = HelperSettings.Load();
        bool on = !Sees(s, w);
        SeeThrough.SetWindow(s, w.Handle, on, Otherwise(s, w));
        try { HelperSettings.Save(s); } catch (Exception e) { Fail(e.Message); return; }
        openSettings = s;
        open.Invalidate();
        Say((w.Program == "" ? "Window" : w.Program) + ": " + (on ? "see-through without focus" : "always solid"));
    }

    static void Set(string name, string value, string message)
    {
        try
        {
            if (GlazeConfig.Set(name, value)) Say(message);
            else Fail("config.yaml has no line marked \"# madomakase:" + name + "\" any more");
        }
        catch (Exception e) { Fail("Could not save config.yaml: " + e.Message); }
    }

    static bool SomeOff()
    {
        var s = HelperSettings.Load();
        return !HelperSettings.Flag(s, "tiling", true) || Json.List(Json.Get(s, "floating_workspaces")).Count > 0;
    }

    public static string FocusMode()
    {
        var m = Json.Get(HelperSettings.Load(), "focus_follows_mouse") as string;
        return m == "off" || m == "glazewm" ? m : "windows";
    }

    public static void SetFocusMode(string mode)
    {
        SetHelper("focus_follows_mouse", mode);
        NativeTracking.Set(false, 150);                             // Windows' own also moves the mouse, see HoverFocus.cs
        try { GlazeConfig.Set("focus_follows_cursor", mode == "glazewm" && !SomeOff() ? "true" : "false"); }
        catch (Exception e) { Fail("Could not save config.yaml: " + e.Message); return; }
        Say("Focus follows mouse: " + (mode == "off" ? "off" : mode == "glazewm" ? "GlazeWM" : "all windows"));
    }

    static void SetHelper(string key, object value)
    {
        try { var s = HelperSettings.Load(); s[key] = value; HelperSettings.Save(s); } catch (Exception e) { Fail(e.Message); }
    }
}

// ---------------------------------------------------------------------- keybindings
// How windows are arranged: tiled, or floating with the dock. Mac Mode and Windows Mode are no settings of their own (DockConfig.cs),
// so all three are read anew whenever one of them, or something else (Win+Alt+T, the dock's page), changed what they stand for.
class ModesPage : Page
{
    Toggle tiling, mac, windows;
    FileWatch watch;
    public ModesPage() : base("modes", "Modes", "Tiled windows, or floating ones with a dock: as on a Mac, or as on plain Windows.") { }

    protected override void Build()
    {
        var s = HelperSettings.Load();
        Body.SuspendLayout();
        // off: MadomakaseHelper floats every window and keeps Windows' maximise and Snap below the bar
        tiling = new Toggle();
        tiling.Changed += v => Change(x => x["tiling"] = v, v ? "Tiling on" : "Tiling off: windows float, maximise and Snap stop below the bar");
        Body.Add(new Row("Tile windows", "Off: every window floats like on plain Windows, Win+arrows snap. Also Win+Alt+T", tiling), 0);
        mac = new Toggle();
        mac.Changed += v => Change(x => DockConfig.SetMac(x, v), v ? "Mac Mode on: windows float, and the dock is there" : "Mac Mode off: everything as it was before");
        Body.Add(new Row("Mac Mode", "Two switches in one: windows float, and the dock takes the place of Windows' taskbar. How it looks and behaves: Dock page", mac), 0);
        windows = new Toggle();
        windows.Changed += v => Change(x => DockConfig.SetWindows(x, v), v ? "Windows Mode on: windows float, and the dock is a taskbar" : "Windows Mode off: everything as it was before");
        Body.Add(new Row("Windows Mode", "The easiest start if tiling is new to you: windows float, and the dock is a taskbar, always visible, edge to edge, with the search field and the app menu, which the Windows key opens. Only one of the two modes is on", windows), 0);
        Body.Space(20);
        Refresh(s);
        Body.ResumeLayout();
        Body.Restack();
        watch = new FileWatch(HelperSettings.FilePath, SynchronizationContext.Current, delegate { if (!IsDisposed) Refresh(HelperSettings.Load()); });
        Disposed += delegate { watch.Dispose(); };
    }

    void Refresh(Dictionary<string, object> s)
    {
        tiling.Checked = HelperSettings.Flag(s, "tiling", true); mac.Checked = DockConfig.Mac(s); windows.Checked = DockConfig.Windows(s);
        foreach (var t in new[] { tiling, mac, windows }) t.Invalidate();
    }

    void Change(Action<Dictionary<string, object>> change, string message)
    {
        try { var s = HelperSettings.Load(); change(s); HelperSettings.Save(s); Refresh(s); Say(message); } catch (Exception e) { Fail(e.Message); }
    }
}

// Layouts and tiling per workspace. Stored in settings.json, MadomakaseHelper applies it: "default_layout", "layouts"
// { "<workspace>": "<layout>" }, "floating_workspaces", and "tiling" for all of it. "workspaces": false leaves one per monitor.
// Workspaces are GlazeWM's names:
// workspace 3 of the monitor with the block 11-20 is "13" (see MonitorLayout.cs).
class WorkspacesPage : Page
{
    sealed class Line { public string Name; public Chooser Layout; public Toggle Tile; }
    sealed class See { public string Name; public Toggle On; }
    readonly List<See> sees = new List<See>();
    List<object> monitors = new List<object>();
    int monitor;
    Chooser standard;
    Toggle several;
    string shape;                                                // tiling and the number of workspaces, as it is shown
    FileWatch watch;
    readonly List<Line> lines = new List<Line>();                // of the monitor shown

    public WorkspacesPage() : base("workspaces", "Workspaces", "Tiling layout per workspace. Turn tiling off to keep a workspace floating; it is remembered.") { }

    protected override void Build()
    {
        try { monitors = GlazeIpc.Monitors(); } catch { }
        monitor = Math.Max(0, monitors.FindIndex(IsMain));
        Render();
        // Win+Shift+L, Win+Shift+T and Win+Alt+T while this page is open
        watch = new FileWatch(HelperSettings.FilePath, SynchronizationContext.Current, delegate { if (!IsDisposed) Refresh(HelperSettings.Load()); });
        Disposed += delegate { watch.Dispose(); };
    }

    static bool IsMain(object m) { return Json.Int(Json.Get(m, "x"), -1) == 0 && Json.Int(Json.Get(m, "y"), -1) == 0; }

    // the block of workspaces a monitor has: the one of the workspace it shows
    int Block()
    {
        var shown = Json.List(Json.Get(monitors[monitor], "children")).FirstOrDefault(ws => Json.Bool(Json.Get(ws, "isDisplayed"), false));
        int n;
        return shown != null && int.TryParse(Json.Get(shown, "name") as string, out n) && n >= 1 && n <= 60 ? (n - 1) / 10 : monitor;
    }

    // of one workspace, by GlazeWM's name for it; i: 0 the default, else the place in LayoutNames plus 1
    internal static void SetLayout(Dictionary<string, object> s, string name, int i)
    {
        var own = Json.Obj(Json.Get(s, LayoutNames.OwnKey)) ?? new Dictionary<string, object>();
        if (i == 0) own.Remove(name); else own[name] = LayoutNames.Ids[i - 1];
        s[LayoutNames.OwnKey] = own;
        LayoutNames.Small(s, name);
    }

    internal static void SetTiling(Dictionary<string, object> s, string name, bool on)
    {
        var set = Floating(s);
        if (on) set.Remove(name); else set.Add(name);
        s["floating_workspaces"] = set.OrderBy(y => y.Length).ThenBy(y => y).Cast<object>().ToList();
    }

    internal static HashSet<string> Floating(Dictionary<string, object> s)
    {
        return new HashSet<string>(Json.List(Json.Get(s, "floating_workspaces")).Select(x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture)));
    }

    // 0: the default
    internal static int OwnLayout(Dictionary<string, object> s, string name) { return Array.IndexOf(LayoutNames.Ids, Json.Get(Json.Get(s, LayoutNames.OwnKey), name) as string) + 1; }

    static int DefaultLayout(Dictionary<string, object> s) { return Array.IndexOf(LayoutNames.Ids, LayoutNames.Default(s)) + 1; }

    void Refresh(Dictionary<string, object> s)
    {
        if (shape != Shape(s)) { Render(); return; }
        var off = Floating(s);
        standard.Index = DefaultLayout(s); standard.Invalidate();
        foreach (var x in sees) { x.On.Checked = SeeThrough.Workspace(s, x.Name); x.On.Invalidate(); }
        foreach (var l in lines)
        {
            l.Layout.Index = OwnLayout(s, l.Name);
            l.Tile.Checked = !off.Contains(l.Name);
            l.Layout.Enabled = l.Tile.Checked;
            l.Layout.Invalidate(); l.Tile.Invalidate();
        }
    }

    static string Shape(Dictionary<string, object> s) { return HelperSettings.Flag(s, "tiling", true) + " " + HelperSettings.Workspaces(s); }

    void Render()
    {
        var s = HelperSettings.Load();
        shape = Shape(s);
        Body.SuspendLayout();
        Body.Clear();
        lines.Clear();
        sees.Clear();
        standard = new Chooser { Options = new[] { "GlazeWM's own" }.Concat(LayoutNames.Titles).ToArray(), Width = Theme.Px(320) };
        standard.Index = DefaultLayout(s);
        standard.Changed += SetDefault;
        Body.Add(new Row("Default layout", "For every workspace; Win+Shift+L changes the one you are on", standard), 0);
        // off: MadomakaseHelper gathers the windows, takes the numbers off the bar and lets go of the shortcuts
        bool many = HelperSettings.Workspaces(s);
        several = new Toggle { Checked = many };
        several.Changed += v =>
        {
            Change(x => { if (v) x.Remove(HelperSettings.WorkspacesKey); else x[HelperSettings.WorkspacesKey] = false; }, v ? "Ten workspaces on every monitor, and their numbers in the bar" : "One workspace per monitor, with all its windows");
            BeginInvoke((Action)Render);
        };
        Body.Add(new Row("Several workspaces", "Ten on every monitor. Off: only one, with all its windows; their numbers leave the bar, and Windows gets their shortcuts", several), 0);
        bool on = HelperSettings.Flag(s, "tiling", true);
        if (!on) Body.Add(new Note("Tiling is off, so windows float on all of them: Settings > Modes.", 1), Theme.Px(6));
        if (!many) { }
        else if (monitors.Count == 0) { Body.Add(new Heading("Single workspaces", null), 0); Body.Add(new Note("GlazeWM is not running.", 1), 0); }
        else
        {
            Pick();
            if (on) Single(s);
            Seeing(s);
        }
        Body.ResumeLayout();
        Body.Restack();
    }

    // the monitor whose workspaces are shown below
    void Pick()
    {
        Body.Add(new Heading("Single workspaces", null), 0);
        var pick = new Chooser { Width = Theme.Px(320), Options = monitors.Select((m, i) => "Monitor " + (i + 1) + "  " + Json.Int(Json.Get(m, "width"), 0) + "x" + Json.Int(Json.Get(m, "height"), 0) + (IsMain(m) ? "  (main)" : "")).ToArray() };
        pick.Index = monitor;
        pick.Changed += i => { monitor = i; Render(); };
        Body.Add(new Row("Monitor", "From left to right", pick), 0);
        Body.Space(6);
    }

    // see-through windows per workspace (SeeThrough.cs)
    void Seeing(Dictionary<string, object> s)
    {
        Body.Add(new Heading("See-through windows", null), 0);
        Body.Add(new Note("Windows without the focus let the wallpaper show through, the same as Win+Alt+O. Win+O switches a single window.", 2), 0);
        int block = Block();
        for (int n = 1; n <= 10; n++)
        {
            string name = (block * 10 + n).ToString(), label = "Workspace " + n;
            var t = new Toggle { Checked = SeeThrough.Workspace(s, name) };
            t.Changed += v => Change(x => SeeThrough.SetWorkspace(x, name, v), label + ": see-through " + (v ? "on" : "off"));
            sees.Add(new See { Name = name, On = t });
            Body.Add(new Row(label, null, t), 0);
        }
    }

    void Single(Dictionary<string, object> s)
    {
        var off = Floating(s);
        int block = Block();
        for (int n = 1; n <= 10; n++)
        {
            string name = (block * 10 + n).ToString(), label = "Workspace " + n;
            var layout = new Chooser { Options = new[] { "Default" }.Concat(LayoutNames.Titles).ToArray(), Width = Theme.Px(220), Index = OwnLayout(s, name) };
            var tile = new Toggle { Checked = !off.Contains(name) };
            layout.Enabled = tile.Checked;
            layout.Changed += i => Change(x => SetLayout(x, name, i), label + ": " + layout.Options[i]);
            tile.Changed += v =>
            {
                layout.Enabled = v; layout.Invalidate();
                Change(x => SetTiling(x, name, v), label + ": tiling " + (v ? "on" : "off"));
            };
            lines.Add(new Line { Name = name, Layout = layout, Tile = tile });
            Body.Add(new Row(label, null, layout, tile), 0);
        }
        Body.Add(new Note("Right: tiling on / off, the same as Win+Shift+T. With tiling off, windows on that workspace float where you put them.", 2), 0);
    }

    // a new default also takes back the layouts of single workspaces
    void SetDefault(int i)
    {
        Change(s =>
        {
            if (i == 0) s.Remove(LayoutNames.DefaultKey); else s[LayoutNames.DefaultKey] = LayoutNames.Ids[i - 1];
            s.Remove(LayoutNames.OwnKey);
        }, "Default layout: " + standard.Options[i]);
        foreach (var l in lines) { l.Layout.Index = 0; l.Layout.Invalidate(); }
    }

    static void Change(Action<Dictionary<string, object>> change, string message)
    {
        try { var s = HelperSettings.Load(); change(s); HelperSettings.Save(s); Say(message); } catch (Exception e) { Fail(e.Message); }
    }
}

class KeybindingsPage : Page
{
    List<Binding> all = new List<Binding>(), shown = new List<Binding>(), was = new List<Binding>();      // was: as they are in the file
    ItemList list;
    Input search;
    public KeybindingsPage() : base("keybindings", "Keybindings", JustBar.On ? "Enter or double-click to change, Del to remove. A change counts at once." : "Enter or double-click to change, Del to remove. GlazeWM reloads by itself.") { }

    protected override void Build()
    {
        search = new Input(Theme.Px(260), false);
        var add = new Btn("Add shortcut", true);
        var undo = new Btn("Restore original", false);
        add.Pressed += delegate { Edit(null); };
        undo.Pressed += delegate { RestoreOriginal(); };
        var bar = new Panel { BackColor = Theme.Bg, Height = Theme.Px(40), Dock = DockStyle.Top };
        search.Location = new Point(0, Theme.Px(4));
        add.Location = new Point(search.Right + Theme.Px(10), Theme.Px(4));
        undo.Location = new Point(add.Right + Theme.Px(8), Theme.Px(4));
        bar.Controls.AddRange(new Control[] { search, add, undo });
        search.Box.TextChanged += delegate { Filter(); };
        search.Box.KeyDown += (s, e) => { if (e.KeyCode == System.Windows.Forms.Keys.Down) { list.Focus(); if (list.Selected < 0) list.Selected = 0; e.Handled = true; } };

        list = new ItemList { Dock = DockStyle.Fill, RowHeight = Theme.Px(30), Empty = "No shortcuts match." };
        list.DrawItem = (g, i, r, sel) =>
        {
            var b = shown[i];
            using (var f = Theme.Font(13))
            {
                Theme.Text(g, b.Pretty, f, new Rectangle(r.Left + Theme.Px(12), r.Top, Theme.Px(250), r.Height), Theme.Accent, TextFormatFlags.VerticalCenter);
                Theme.Text(g, Keybinds.Shown(b.Command), f, new Rectangle(r.Left + Theme.Px(270), r.Top, r.Width - Theme.Px(280), r.Height), sel ? Theme.Bright : Theme.Fg, TextFormatFlags.VerticalCenter);
            }
        };
        list.Activated += i => Edit(shown[i]);
        list.KeyDown += (s, e) => { if (e.KeyCode == System.Windows.Forms.Keys.Delete && list.Selected >= 0) Delete(shown[list.Selected]); };

        Controls.Remove(Body);
        var holder = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
        holder.Controls.Add(list);
        holder.Controls.Add(bar);
        bar.TabIndex = 0; list.TabIndex = 1;                        // keyboard: search, buttons, then the list
        Controls.Add(holder);
        Reload();
    }

    // Make your own may have changed them meanwhile: saving an old list would undo that
    public override void Shown() { if (search != null) Reload(); }

    public override Control FirstFocus { get { return search == null ? null : search.Box; } }

    void Reload()
    {
        try { all = Keybinds.Load(); } catch (Exception e) { Fail("Could not read " + Path.GetFileName(HelperSettings.GlazeConfig) + ": " + e.Message); all = new List<Binding>(); }
        was = all.ToList();
        Filter();
    }

    void Filter()
    {
        string q = search.Text.Trim().ToLowerInvariant();
        shown = all.Where(b => q.Length == 0 || b.Pretty.ToLowerInvariant().Contains(q) || (Keybinds.Describe(b.Command) + " " + Keybinds.Shown(b.Command)).ToLowerInvariant().Contains(q) || b.Command.ToLowerInvariant().Contains(q)).ToList();
        list.Reset(shown.Count);
    }

    void Commit(string message)
    {
        try
        {
            Keybinds.Save(all, was);
            Sys.Glaze("wm-reload-config");
            Reload();
            Say(message);
        }
        catch (Exception e) { Fail("Could not save " + Path.GetFileName(HelperSettings.GlazeConfig) + ": " + e.Message); }
    }

    void Edit(Binding b)
    {
        using (var dlg = new BindingDialog(b, all))
        {
            if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
            var nb = dlg.Result;
            var clash = all.FirstOrDefault(x => x != b && x.Combo == nb.Combo);
            if (clash != null) all.Remove(clash);
            if (b == null) all.Add(nb);
            else { nb.Entry = b.Entry; all[all.IndexOf(b)] = nb; }
            Commit(nb.Pretty + " = " + Keybinds.Describe(nb.Command) + (clash != null ? " (replaced the old one)" : ""));
        }
    }

    void Delete(Binding b)
    {
        all.Remove(b);
        Commit("Removed " + b.Pretty);
    }

    void RestoreOriginal()
    {
        string bak = HelperSettings.GlazeConfig + ".bak";
        if (!File.Exists(bak)) { Say("Nothing changed yet"); return; }
        try { using (new InTurn("Config")) File.Copy(bak, HelperSettings.GlazeConfig, true); Sys.Glaze("wm-reload-config"); Reload(); Say("Shortcuts restored to how they were before the first change"); }
        catch (Exception e) { Fail(e.Message); }
    }
}

class BindingDialog : Form
{
    public Binding Result;
    readonly Toggle win, ctrl, alt, shift;
    readonly Chooser key, group, action;
    readonly Input custom;
    readonly Note warning;
    readonly List<Binding> existing;
    readonly Binding original;
    List<Keybinds.Action> groupActions = new List<Keybinds.Action>();
    static readonly string Custom = "Run a command";
    static readonly string Program = "Open a program";

    public BindingDialog(Binding b, List<Binding> all)
    {
        existing = all; original = b;
        Text = "Shortcut"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Bg; ShowInTaskbar = false; KeyPreview = true;
        Size = new Size(Theme.Px(640), Theme.Px(320));
        Padding = new Padding(Theme.Px(22));

        var stack = new Stack { Dock = DockStyle.Fill };
        Controls.Add(stack);
        stack.Add(new Heading(b == null ? "Add shortcut" : "Change shortcut", null), 0);

        win = new Toggle(); ctrl = new Toggle(); alt = new Toggle(); shift = new Toggle();
        key = new Chooser { Options = Keybinds.Keys.Select(Keybinds.KeyName).ToArray(), Width = Theme.Px(120) };
        var mods = new Panel { BackColor = Theme.Bg, Height = Theme.Px(26) };
        int x = 0;
        foreach (var pair in new[] { Tuple.Create("Win", win), Tuple.Create("Ctrl", ctrl), Tuple.Create("Alt", alt), Tuple.Create("Shift", shift) })
        {
            var lbl = new Note(pair.Item1, 1) { Width = Theme.Px(44), Location = new Point(x, Theme.Px(4)) };
            pair.Item2.Location = new Point(x + Theme.Px(44), 0);
            mods.Controls.Add(lbl); mods.Controls.Add(pair.Item2);
            x += Theme.Px(100);
            pair.Item2.Changed += delegate { Check(); };
        }
        mods.Width = x;
        stack.Add(new Row("Keys", null, mods, key), 0);

        var groups = Keybinds.Catalog.Select(a => a.Group).Distinct().ToList();
        groups.Add(Program); if (!JustBar.On) groups.Add(Custom);        // the others are commands of GlazeWM
        group = new Chooser { Options = groups.ToArray(), Width = Theme.Px(200) };
        action = new Chooser { Width = Theme.Px(300) };
        stack.Add(new Row("Action", null, group, action), 0);
        custom = new Input(Theme.Px(560), false);
        stack.Add(custom, Theme.Px(6));
        warning = new Note("", 2) { Width = Theme.Px(560) };
        warning.Colour = Theme.Red;
        stack.Add(warning, Theme.Px(4));

        var ok = new Btn("Save", true);
        var cancel = new Btn("Cancel", false);
        var browse = new Btn("Browse...", false);
        ok.Pressed += Save; cancel.Pressed += delegate { DialogResult = DialogResult.Cancel; };
        browse.Pressed += delegate
        {
            using (var d = new OpenFileDialog { Filter = "Programs|*.exe;*.lnk;*.bat;*.cmd;*.ps1|All files|*.*" })
                if (d.ShowDialog(this) == DialogResult.OK) { SelectGroup(Program); custom.Text = "shell-exec \"" + d.FileName + "\""; }
        };
        stack.Add(new ButtonBar(ok, cancel, browse), 0);

        key.Changed += delegate { Check(); };
        group.Changed += delegate { FillActions(); Check(); };
        action.Changed += delegate { custom.Text = groupActions.Count > 0 ? groupActions[action.Index].Command : custom.Text; Check(); };
        custom.Box.TextChanged += delegate { Check(); };

        // load the binding being edited
        var start = b ?? new Binding { Win = true, Key = "a", Command = "" };
        win.Checked = start.Win; ctrl.Checked = start.Ctrl; alt.Checked = start.Alt; shift.Checked = start.Shift;
        key.Index = Math.Max(0, Array.IndexOf(Keybinds.Keys, start.Key));
        var known = Keybinds.Catalog.FirstOrDefault(a => Regex.Replace(a.Command, @"\s+", " ") == Regex.Replace(start.Command, @"\s+", " "));
        if (known != null) { SelectGroup(known.Group); action.Index = groupActions.IndexOf(known); }
        else if (start.Command.StartsWith("shell-exec")) { SelectGroup(Program); }
        else if (start.Command.Length > 0) { SelectGroup(Custom); }
        else SelectGroup(groups[0]);
        custom.Text = start.Command.Length > 0 ? start.Command : (groupActions.Count > 0 ? groupActions[0].Command : "");
        Check();
    }

    void SelectGroup(string g) { group.Index = Math.Max(0, Array.IndexOf(group.Options, g)); FillActions(); }

    void FillActions()
    {
        string g = group.Options[group.Index];
        groupActions = Keybinds.Catalog.Where(a => a.Group == g).ToList();
        action.Options = groupActions.Count > 0 ? groupActions.Select(a => a.Name).ToArray() : new[] { g == Program ? "use Browse... or type below" : "GlazeWM commands below, several with \" ; \"" };
        action.Index = 0;
        action.Enabled = groupActions.Count > 0;
        if (groupActions.Count > 0) custom.Text = groupActions[0].Command;
    }

    Binding Current()
    {
        return new Binding { Win = win.Checked, Ctrl = ctrl.Checked, Alt = alt.Checked, Shift = shift.Checked, Key = Keybinds.Keys[key.Index], Command = custom.Text.Trim() };
    }

    bool Check()
    {
        var b = Current();
        string msg = "";
        if (!b.Win && !b.Ctrl && !b.Alt) msg = "Use at least one of Win, Ctrl or Alt, or the key stops working for typing.";
        else
        {
            var clash = existing.FirstOrDefault(x => x != original && x.Combo == b.Combo);
            var asleep = Keybinds.Sleeping.FirstOrDefault(x => x.Combo == b.Combo);
            string no = Shortcuts.Reserved(b);
            if (no != null) msg = b.Pretty + ": " + no + ".";
            if (asleep != null) msg = b.Pretty + " belongs to \"" + Keybinds.Describe(asleep.Command) + "\", which is switched off right now.";
            if (clash != null) msg = b.Pretty + " is already used for \"" + Keybinds.Describe(clash.Command) + "\". Saving replaces it.";
        }
        if (b.Command.Length == 0) msg = "Choose an action or type a command.";
        bool odd = JustBar.On && b.Command.Length > 0 && !b.Command.StartsWith("shell-exec ");
        if (odd) msg = "A command begins with shell-exec and a space.";
        warning.Set(msg, msg.Contains("replaces") ? Theme.Accent : Theme.Red);
        return b.Command.Length > 0 && !odd && (b.Win || b.Ctrl || b.Alt);
    }

    void Save()
    {
        if (!Check()) return;
        Result = Current();
        DialogResult = DialogResult.OK;
    }

    // Esc cancels, Ctrl+Enter (or Enter in the command box) saves, the arrows move between rows (see KeyNav)
    protected override bool ProcessCmdKey(ref Message msg, System.Windows.Forms.Keys keyData)
    {
        if (keyData == System.Windows.Forms.Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
        if (keyData == (System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Enter) ||
            (keyData == System.Windows.Forms.Keys.Enter && KeyNav.Active(this) == custom.Box)) { Save(); return true; }
        if (KeyNav.Handle(this, keyData)) return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); win.Focus(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var p = new Pen(Theme.Accent)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}

// ---------------------------------------------------------------------- sound
class AudioPage : Page
{
    Slider outVol, inVol;
    Toggle outMute, inMute;
    ItemList outList, inList;
    List<AudioDevice> outs = new List<AudioDevice>(), ins = new List<AudioDevice>();
    System.Windows.Forms.Timer poll;
    readonly bool compact;
    int tick;

    public AudioPage(bool compact) : base("sound", "Sound", "Output and input devices and their volume.") { this.compact = compact; }

    protected override void Build()
    {
        outVol = new Slider { Width = Theme.Px(compact ? 220 : 300), Suffix = "%" };
        inVol = new Slider { Width = Theme.Px(compact ? 220 : 300), Suffix = "%" };
        outMute = new Toggle(); inMute = new Toggle();
        outVol.ValueChanged += v => Safe(() => Audio.SetVolume(Audio.Output, v));
        inVol.ValueChanged += v => Safe(() => Audio.SetVolume(Audio.Input, v));
        outMute.Changed += on => Safe(() => Audio.SetMute(Audio.Output, on));
        inMute.Changed += on => Safe(() => Audio.SetMute(Audio.Input, on));
        outList = DeviceList(Audio.Output);
        inList = DeviceList(Audio.Input);

        Body.Add(new Heading("Output", null), 0);
        Body.Add(new Row(compact ? "Volume" : "Volume", null, outVol), 0);
        Body.Add(new Row("Mute", null, outMute), 0);
        Body.Add(outList, Theme.Px(4));
        Body.Add(new Heading("Input", null), 0);
        Body.Add(new Row("Volume", null, inVol), 0);
        Body.Add(new Row("Mute", null, inMute), 0);
        Body.Add(inList, Theme.Px(8));
        if (!compact) Notifying();
        var mixer = new Btn("Volume mixer", false); mixer.Pressed += delegate { Sys.Open("ms-settings:apps-volume"); };
        var sound = new Btn("Sound settings", false); sound.Pressed += delegate { Sys.Open("ms-settings:sound"); };
        Body.Add(new ButtonBar(mixer, sound), 0);

        poll = new System.Windows.Forms.Timer { Interval = 400 };
        poll.Tick += delegate { Refresh(false); };
        Refresh(true);
    }

    // the sound of madomakase itself: popups of notifications, tasks, answers of the AI (Plop.cs)
    void Notifying()
    {
        var s = HelperSettings.Load();
        Body.Add(new Heading("Notifications", Ai.Off ? "Popups of madomakase and tasks. Popups of Windows keep their own sounds" : "Popups of madomakase, tasks and answers of the AI. Popups of Windows keep their own sounds"), 0);
        var mute = new Toggle { Checked = Plop.Mute(s) };
        var volume = new Slider { Width = Theme.Px(300), Min = 0, Max = 100, Value = Plop.Volume(s), Suffix = "%" };
        var tone = new Tiles(Theme.Px(430), Plop.Names) { Index = Array.IndexOf(Plop.Ids, Plop.Tone(s)) };
        var listen = new Btn("Listen", false) { Width = Theme.Px(90) };
        mute.Changed += on => Safe(() => { Plop.Set("mute", on); Notices.Publish(null); Say(on ? "No sound for notifications" : "Notifications have a sound"); });
        volume.Committed += v => { Safe(() => Plop.Set("volume", v)); Hear(); };
        bool another = false;
        tone.Changed += i => { another = true; Safe(() => Plop.Set("tone", Plop.Ids[i])); Hear(); };
        tone.MouseUp += delegate { if (!another) Hear(); another = false; };           // the one in use can be heard again, too
        listen.Pressed += delegate { Hear(); };
        Body.Add(new Row("Mute notifications", "Popups still show, but nothing is heard", mute), 0);
        Body.Add(new Row("Notification volume", "Of these sounds only", listen, volume), 0);
        Body.Add(new Row("Notification sound", "A click plays it", tone), Theme.Px(8));

        // the bar's Timer widget (Timers.cs)
        var alarmVolume = new Slider { Width = Theme.Px(300), Min = 10, Max = 100, Value = Plop.AlarmVolume(s), Suffix = "%" };
        var alarmTone = new Tiles(Theme.Px(430), Plop.Names) { Index = Array.IndexOf(Plop.Ids, Plop.AlarmTone(s)) };
        alarmVolume.Committed += v => { Safe(() => Plop.Set("alarm_volume", v)); Hear(true); };
        bool other = false;
        alarmTone.Changed += i => { other = true; Safe(() => Plop.Set("alarm_tone", Plop.Ids[i])); Hear(true); };
        alarmTone.MouseUp += delegate { if (!other) Hear(true); other = false; };
        Body.Add(new Heading("Alarms and timers", "They ring until you answer, for 5 minutes at most, also while notifications are muted or silent"), 0);
        Body.Add(new Row("Alarm volume", "Windows' own volume counts, too", alarmVolume), 0);
        Body.Add(new Row("Alarm sound", "A click plays it", alarmTone), Theme.Px(8));
    }

    // Also with "Mute" on: who chooses one wants to hear it. Not in the command mado, which only reads and sets. One after the other,
    // and only the last one of those that were chosen meanwhile
    int heard;
    void Hear(bool alarm = false)
    {
        if (!Visible || FindForm() == null || !FindForm().Visible) return;
        int mine = System.Threading.Interlocked.Increment(ref heard);
        ThreadPool.QueueUserWorkItem(delegate
        {
            lock (this) { if (mine == heard) { var s = HelperSettings.Load(); Plop.Play(alarm ? Plop.AlarmTone(s) : Plop.Tone(s), alarm ? Plop.AlarmVolume(s) : Plop.Volume(s)); } }
        });
    }

    ItemList DeviceList(int flow)
    {
        var l = new ItemList { RowHeight = Theme.Px(30), Height = Theme.Px(30) };
        l.DrawItem = (g, i, r, sel) =>
        {
            var d = (flow == Audio.Output ? outs : ins)[i];
            int dot = Theme.Px(10);
            var c = new Rectangle(r.Left + Theme.Px(12), r.Top + (r.Height - dot) / 2, dot, dot);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(Theme.Sub, 1.5f)) g.DrawEllipse(p, c);
            if (d.IsDefault) using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, Rectangle.Inflate(c, -Theme.Px(2), -Theme.Px(2)));
            g.SmoothingMode = SmoothingMode.None;
            using (var f = Theme.Font(13))
                Theme.Text(g, d.Name, f, new Rectangle(r.Left + Theme.Px(32), r.Top, r.Width - Theme.Px(40), r.Height), d.IsDefault ? Theme.Bright : Theme.Fg, TextFormatFlags.VerticalCenter);
        };
        l.ItemClicked += (i, e) => SetDefault(flow, i);
        l.Activated += i => SetDefault(flow, i);
        return l;
    }

    void SetDefault(int flow, int i)
    {
        var list = flow == Audio.Output ? outs : ins;
        if (i < 0 || i >= list.Count || list[i].IsDefault) return;
        Safe(() => Audio.SetDefault(list[i].Id));
        Say((flow == Audio.Output ? "Output: " : "Input: ") + list[i].Name);
        Refresh(true);
    }

    void Safe(System.Action a) { try { a(); } catch (Exception e) { Fail(e.Message); } }

    void Refresh(bool devices)
    {
        try
        {
            if (devices || ++tick % 5 == 0)
            {
                outs = Audio.Devices(Audio.Output); ins = Audio.Devices(Audio.Input);
                foreach (var pair in new[] { Tuple.Create(outList, outs.Count), Tuple.Create(inList, ins.Count) })
                {
                    int h = Math.Max(1, pair.Item2) * pair.Item1.RowHeight;
                    if (pair.Item1.Height != h) { pair.Item1.Height = h; Body.Restack(); }
                    pair.Item1.Empty = "No device";
                    pair.Item1.Reset(pair.Item2);
                }
            }
            int ov = Audio.GetVolume(Audio.Output), iv = Audio.GetVolume(Audio.Input);
            if (!outVol.Dragging && ov >= 0) { outVol.Value = ov; outVol.Invalidate(); }
            if (!inVol.Dragging && iv >= 0) { inVol.Value = iv; inVol.Invalidate(); }
            outVol.Enabled = ov >= 0; inVol.Enabled = iv >= 0;
            outMute.Checked = Audio.GetMute(Audio.Output); inMute.Checked = Audio.GetMute(Audio.Input);
        }
        catch { }
    }

    public override void Shown() { if (poll != null) { Refresh(true); poll.Start(); } }
    public override void Hidden() { if (poll != null) poll.Stop(); }
}

// ---------------------------------------------------------------------- network
class NetworkPage : Page
{
    Note status, wifiNote;
    ItemList list;
    List<WifiNetwork> nets = new List<WifiNetwork>();
    Panel connectBox;
    Input password;
    WifiNetwork pending;
    System.Windows.Forms.Timer poll;
    readonly bool compact;
    bool busy;
    Btn scan, disc;

    public NetworkPage(bool compact) : base("network", "Network", "Connection status and Wi-Fi networks.") { this.compact = compact; }

    protected override void Build()
    {
        status = new Note("", 2) { Width = Theme.Px(compact ? 330 : 640) };
        Body.Add(new Heading("Connection", null), 0);
        Body.Add(status, Theme.Px(4));
        Body.Add(new Heading("Wi-Fi", null), 0);
        wifiNote = new Note("", 2) { Width = Theme.Px(compact ? 330 : 640) };
        Body.Add(wifiNote, 0);
        list = new ItemList { RowHeight = Theme.Px(32), Height = Theme.Px(compact ? 230 : 300), Width = Theme.Px(compact ? 330 : 640), Empty = "" };
        list.DrawItem = DrawNetwork;
        list.Activated += i => Choose(nets[i]);
        list.ItemClicked += (i, e) => { if (e.Clicks == 1 && e.Button == MouseButtons.Left) Choose(nets[i]); };
        Body.Add(list, Theme.Px(6));

        connectBox = new Panel { BackColor = Theme.Bg, Height = Theme.Px(40), Width = Theme.Px(compact ? 330 : 640), Visible = false };
        password = new Input(Theme.Px(compact ? 200 : 300), true);
        var go = new Btn("Connect", true);
        password.Location = new Point(0, Theme.Px(4));
        go.Location = new Point(password.Right + Theme.Px(8), Theme.Px(4));
        go.Pressed += delegate { Connect(pending, password.Text); };
        password.Box.KeyDown += (s, e) => { if (e.KeyCode == System.Windows.Forms.Keys.Enter) { e.SuppressKeyPress = true; Connect(pending, password.Text); } };
        connectBox.Controls.Add(password); connectBox.Controls.Add(go);
        Body.Add(connectBox, Theme.Px(6));

        scan = new Btn("Scan", false); scan.Pressed += delegate { ThreadPool.QueueUserWorkItem(delegate { Wifi.Scan(); Thread.Sleep(3000); }); Say("Scanning..."); };
        disc = new Btn("Disconnect", false); disc.Pressed += delegate { ThreadPool.QueueUserWorkItem(delegate { Wifi.Disconnect(); }); Say("Disconnected"); };
        var settings = new Btn(compact ? "Settings" : "Network settings", false); settings.Pressed += delegate { Sys.Open("ms-settings:network"); };
        Body.Add(new ButtonBar(scan, disc, settings), 0);                // Bluetooth has its own widget on the bar

        poll = new System.Windows.Forms.Timer { Interval = 4000 };
        poll.Tick += delegate { Refresh(); };
    }

    void DrawNetwork(Graphics g, int i, Rectangle r, bool sel)
    {
        var n = nets[i];
        int bars = n.Signal >= 75 ? 4 : n.Signal >= 50 ? 3 : n.Signal >= 25 ? 2 : 1;
        for (int b = 0; b < 4; b++)
        {
            int h = Theme.Px(4 + b * 3), w = Theme.Px(3);
            using (var br = new SolidBrush(b < bars ? Theme.Fg : Theme.Line))
                g.FillRectangle(br, r.Left + Theme.Px(12) + b * Theme.Px(5), r.Bottom - Theme.Px(9) - h, w, h);
        }
        using (var f = Theme.Font(13))
        {
            Theme.Text(g, n.Ssid, f, new Rectangle(r.Left + Theme.Px(42), r.Top, r.Width - Theme.Px(170), r.Height), n.Connected ? Theme.Accent : Theme.Fg, TextFormatFlags.VerticalCenter);
            string tag = n.Connected ? "connected" : n.HasProfile ? "saved" : n.Secured ? "secured" : "open";
            Theme.Text(g, tag, f, new Rectangle(r.Right - Theme.Px(120), r.Top, Theme.Px(110), r.Height), n.Connected ? Theme.Accent : Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        }
    }

    void Refresh()
    {
        if (busy) return;
        busy = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            NetStatus st = null; List<WifiNetwork> found = null; bool adapter = false; int err = 0;
            try { st = Net.Status(); adapter = Wifi.HasAdapter(); if (adapter) { found = Wifi.Networks(); err = Wifi.LastError; } else err = Wifi.LastError; }
            catch { }
            try
            {
                BeginInvoke((System.Action)delegate
                {
                    busy = false;
                    if (st != null)
                    {
                        string s = st.Kind == "none" ? "Not connected"
                                 : st.Kind == "wifi" ? "Wi-Fi: " + st.Name + "  (" + st.Signal + "%)"
                                 : "Ethernet: " + st.Name;
                        if (st.Address.Length > 0) s += "\nIP address " + st.Address;
                        status.Set(s, st.Kind == "none" ? Theme.Red : Theme.Fg);
                    }
                    if (list.Visible != adapter) { list.Visible = adapter; scan.Visible = disc.Visible = adapter; ((ButtonBar)scan.Parent).Relayout(); Body.Restack(); }
                    if (!adapter) { wifiNote.Set("No Wi-Fi adapter on this PC (or the WLAN service is off).", Theme.Muted); nets = new List<WifiNetwork>(); }
                    else if (err == Wifi.ERROR_ACCESS_DENIED) { wifiNote.Set("Windows only lists Wi-Fi networks to apps with location access. Turn on Settings > Privacy > Location > \"Let desktop apps access your location\".", Theme.Red); nets = new List<WifiNetwork>(); }
                    else { wifiNote.Set(found == null || found.Count == 0 ? "No networks found yet. Press Scan." : "Click a network to connect.", Theme.Muted); nets = found ?? new List<WifiNetwork>(); }
                    list.Reset(nets.Count);
                });
            }
            catch { busy = false; }
        });
    }

    void Choose(WifiNetwork n)
    {
        if (n.Connected) { Say("Already connected to " + n.Ssid); return; }
        if (n.HasProfile || !n.Secured) { Connect(n, null); return; }
        if (Wifi.IsEnterprise(n)) { Fail(n.Ssid + " needs a company login: connect once in the Windows Wi-Fi settings."); Sys.Open("ms-settings:network-wifi"); return; }
        pending = n;
        connectBox.Visible = true;
        password.Text = "";
        password.Box.Focus();
        Say("Password for " + n.Ssid);
    }

    void Connect(WifiNetwork n, string pw)
    {
        if (n == null) return;
        Say("Connecting to " + n.Ssid + "...");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string err = Wifi.Connect(n, pw);
            try { BeginInvoke((System.Action)delegate
            {
                if (err != null) Fail(err);
                else { Say("Connecting to " + n.Ssid); connectBox.Visible = false; pending = null; }
                Refresh();
            }); } catch (InvalidOperationException) { }
        });
    }

    public override void Shown() { if (poll != null) { Refresh(); poll.Start(); } }
    public override void Hidden() { if (poll != null) poll.Stop(); }
}

// ---------------------------------------------------------------------- themes
class ThemesPage : Page
{
    class ThemeItem { public string Slug, Title; public List<Color> Colors = new List<Color>(); }
    List<ThemeItem> themes = new List<ThemeItem>();
    string current;
    ItemList list;

    public ThemesPage() : base("themes", "Themes", "Colours for GlazeWM borders, the bar, Windows Terminal, Flow Launcher, browsers and the wallpaper.") { }

    protected override void Build()
    {
        try
        {
            var root = Json.ReadFile(Path.Combine(Sys.ThemeDir, "themes.json"));
            var all = Json.Obj(Json.Get(root, "themes")) ?? root;
            foreach (var kv in all)
            {
                if (kv.Key.StartsWith("$") || kv.Key.StartsWith("_")) continue;
                var t = new ThemeItem { Slug = kv.Key, Title = (Json.Get(kv.Value, "title") as string) ?? kv.Key };
                var cols = Json.Get(kv.Value, "colors");
                foreach (var k in new[] { "background", "foreground", "accent", "color1", "color2", "color3", "color4", "color5" })
                {
                    var c = Json.Get(cols, k) as string;
                    if (c != null) try { t.Colors.Add(ColorTranslator.FromHtml(c)); } catch { }
                }
                themes.Add(t);
            }
            var state = Json.ReadFile(Path.Combine(Sys.ThemeDir, "current.json"));
            current = Json.Get(state, "theme") as string;
        }
        catch (Exception e) { Fail("Could not read the themes: " + e.Message); }

        var next = new Btn("Next wallpaper", false);
        next.Pressed += delegate { RunTheme("-NextBackground"); Say("Next wallpaper"); };
        var picker = new Btn("Theme picker", false);
        picker.Pressed += delegate { Sys.Open(Path.Combine(Sys.ThemeDir, "MadomakaseThemes.exe")); };
        var bar = new ButtonBar(next, picker) { Dock = DockStyle.Top };
        // web browsers follow the theme too (settings.json "browser_theme", default off; Set-MadomakaseTheme.ps1 reads it)
        var browsers = new Toggle { Checked = HelperSettings.Flag(HelperSettings.Load(), "browser_theme", false) };
        browsers.Changed += on => SetBrowserTheme(on);
        var browserRow = new Row("Theme web browsers", "Chrome, Brave, Chromium, Helium (asks for admin rights once) and Firefox, LibreWolf, Zen, Floorp, Waterfox", browsers) { Dock = DockStyle.Top };
        font = new Picker(Theme.Px(220)) { Value = Fonts.Ui, Options = Fonts.All().Select(f => new Option { Id = f.Family, Name = f.Name,
            Hint = FontHint(f) }).ToList() };
        font.Changed += SetFont;
        var fontRow = new Row("Font", "Of the bar, madomakase's windows, Windows Terminal and Flow Launcher", font) { Dock = DockStyle.Top };
        list = new ItemList { Dock = DockStyle.Fill, RowHeight = Theme.Px(36) };
        list.DrawItem = (g, i, r, sel) =>
        {
            var t = themes[i];
            using (var f = Theme.Font(14))
                Theme.Text(g, t.Title + (t.Slug == current ? "   (current)" : ""), f, new Rectangle(r.Left + Theme.Px(14), r.Top, Theme.Px(320), r.Height), t.Slug == current ? Theme.Accent : (sel ? Theme.Bright : Theme.Fg), TextFormatFlags.VerticalCenter);
            int sw = Theme.Px(18), x = r.Right - Theme.Px(12) - t.Colors.Count * (sw + Theme.Px(3));
            foreach (var c in t.Colors) { using (var b = new SolidBrush(c)) g.FillRectangle(b, x, r.Top + (r.Height - sw) / 2, sw, sw); x += sw + Theme.Px(3); }
        };
        list.Reset(themes.Count);
        list.Selected = themes.FindIndex(t => t.Slug == current);
        list.Activated += i => Apply(themes[i]);
        list.ItemClicked += (i, e) => { if (e.Clicks >= 1) Apply(themes[i]); };
        Controls.Remove(Body);
        var holder = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
        holder.Controls.Add(list);
        holder.Controls.Add(new Panel { Dock = DockStyle.Top, Height = Theme.Px(8), BackColor = Theme.Bg });
        holder.Controls.Add(browserRow);
        holder.Controls.Add(fontRow);
        holder.Controls.Add(bar);
        bar.TabIndex = 0; fontRow.TabIndex = 1; browserRow.TabIndex = 2; list.TabIndex = 3;   // keyboard: the buttons, the switch, the list
        Controls.Add(holder);
    }

    Picker font;

    static string FontHint(Fonts.Font f)
    {
        int mb = Fonts.Missing(f.Family).Sum(x => x.Mb);
        return (mb > 0 ? string.Format(Lang.X("Is fetched from GitHub, {0} MB"), mb) : Lang.X(f.File == null && f.Zip == null && !f.Even ? "Part of Windows" : "Installed")) + (f.Even ? "" : ". " + Lang.X("Terminal: Cascadia Code"));
    }

    // Fetches the font where it is missing, then gives it to everything. This window is started again: a program that runs
    // does not see a new font.
    void SetFont(string family)
    {
        font.Enabled = false;
        var form = FindForm();
        Action<string> say = s => { try { BeginInvoke((Action)delegate { Say(s); }); } catch { } };
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                var missing = Fonts.Missing(family);
                bool wait = TerminalFont.MustWait;                     // asked before: one that starts now knows it
                foreach (var f in missing) { string name = f.Name; Fonts.Fetch(f, p => { if (p % 5 == 0 || name == "Noto Sans") say(string.Format(Lang.X("Fetching {0}: {1} %"), name, p)); }); }
                string terminal = Fonts.Terminal(family);
                bool later = wait && missing.Any(f => f.Family == terminal);
                say("Setting the font...");
                var s = HelperSettings.Load();
                if (family == Fonts.Standard) s.Remove(Fonts.Key); else s[Fonts.Key] = family;
                s.Remove(TerminalFont.Key);
                if (later) TerminalFont.Later(s, terminal, true);       // a Terminal that runs does not know it yet
                HelperSettings.Save(s);
                Terminals.Write();
                Sys.RestartBar();
                Sys.Run(Trusted.Pwsh, "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(Sys.ThemeDir, "Set-MadomakaseTheme.ps1") + "\" -Reapply -NoWallpaper -Font \"" + family + "\" -TerminalFont \"" + terminal + "\"" + (later ? " -NoTerminalFont" : ""));
                BeginInvoke((Action)delegate
                {
                    form.FormClosed += delegate { Program.Next = new ProcessStartInfo(Application.ExecutablePath, "--page themes") { UseShellExecute = false }; };
                    form.Close();
                });
            }
            catch (Exception e) { try { BeginInvoke((Action)delegate { font.Enabled = true; font.Value = Fonts.Ui; Fail(e.Message); }); } catch { } }
        });
    }

    // Chromium-based browsers take the colour from a policy key that only admins can open up: the first time it is
    // needed, Grant-BrowserPolicyAccess.ps1 runs elevated (one UAC prompt). Then the current theme is applied again
    // (without changing the wallpaper), which colours the browsers or, when switched off, removes the colour again.
    void SetBrowserTheme(bool on)
    {
        try { var s = HelperSettings.Load(); s["browser_theme"] = on; HelperSettings.Save(s); }
        catch (Exception e) { Fail(e.Message); return; }
        Say(on ? "Theming web browsers..." : "Removing the theme from web browsers...");
        ThreadPool.QueueUserWorkItem(delegate
        {
            if (on && !ChromiumKeysWritable() && !Elevated.Run(Path.Combine(Sys.ThemeDir, "Grant-BrowserPolicyAccess.ps1"), ""))
                try { BeginInvoke((Action)delegate { Fail("Admin rights declined: Chromium-based browsers stay as they are, Firefox follows the theme"); }); } catch (InvalidOperationException) { }
            RunTheme("-Reapply -NoWallpaper");
        });
    }

    static bool ChromiumKeysWritable()
    {
        try
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Policies\Google\Chrome",
                       Microsoft.Win32.RegistryKeyPermissionCheck.ReadWriteSubTree, System.Security.AccessControl.RegistryRights.SetValue))
                return k != null;
        }
        catch { return false; }
    }

    void Apply(ThemeItem t)
    {
        if (t.Slug == current) return;
        current = t.Slug;
        list.Invalidate();
        Say("Applying " + t.Title + "...");
        RunTheme("-Theme " + t.Slug);
    }

    internal static void RunTheme(string args)
    {
        string script = Path.Combine(Sys.ThemeDir, "Set-MadomakaseTheme.ps1");
        ThreadPool.QueueUserWorkItem(delegate { Sys.Run(Trusted.Pwsh, "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\" " + args); });
    }
}

// ---------------------------------------------------------------------- system
class SystemPage : Page
{
    public SystemPage() : base("system", "System", "Restart parts of the desktop and open the config files.") { }

    protected override void Build()
    {
        var language = new Picker(Theme.Px(200)) { Options = new List<Option> { new Option { Id = "en", Name = "English" }, new Option { Id = "de", Name = "Deutsch" } }, Value = Lang.De ? "de" : "en" };
        language.Changed += SetLanguage;
        Body.Add(new Row("Language", "Of madomakase: menus, popups, notices. Dates, names of days and numbers follow Windows' region", language), 0);

        var lockPower = new Toggle { Checked = Json.Bool(Json.Get(HelperSettings.Load(), "lock_power"), false) };       // LockPower.cs
        lockPower.Changed += delegate { var s = HelperSettings.Load(); if (lockPower.Checked) s["lock_power"] = true; else s.Remove("lock_power"); HelperSettings.Save(s); };
        Body.Add(new Row("Save energy while locked", "The PC changes to a power saver plan when it is locked, and back to yours when you unlock it. Programs, servers and the network go on: it does not sleep earlier than now", lockPower), 0);

        if (MadoServer.On) WithServer();

        Body.Add(new Heading("PowerShell", null), 0);
        AddAction("mado in the terminal", "Every setting from PowerShell, and in scripts. mado help lists all commands, mado bar /? explains one", "Show", ShowCommand);
        AddAction("PowerShell profile", "Chris Titus Tech's, with zoxide and oh-my-posh; PowerShell 7 becomes the Terminal's default. Yours is kept as a copy", "Set up", delegate { ShellProfile(false); });
        if (File.Exists(Path.Combine(Sys.HelperDir, "shell-profile.json"))) AddAction("The profile from before", "Takes the setup above back", "Restore", delegate { ShellProfile(true); });

        if (!JustBar.On)
        {
            Body.Add(new Heading("GlazeWM", null), 0);
            AddAction("Reload configuration", "Re-read config.yaml (Win+Ctrl+Shift+R)", "Reload", delegate { Sys.Glaze("wm-reload-config"); Say("GlazeWM configuration reloaded"); });
            AddAction("Pause / resume tiling", "Stop or start arranging windows and the shortcuts (Win+Ctrl+Shift+P)", "Toggle", delegate { Sys.Glaze("wm-toggle-pause"); Say("Tiling paused / resumed"); });
            AddAction("Redraw", "Put every window back into place (Win+Ctrl+Shift+O)", "Redraw", delegate { Sys.Glaze("wm-redraw"); Say("Redrawn"); });
        }

        Body.Add(new Heading("Restart", null), 0);
        AddAction("Bar (YASB)", "On every monitor", "Restart", delegate { ThreadPool.QueueUserWorkItem(delegate { Sys.RestartBar(); }); Say("Bar restarted"); });
        AddAction("MadomakaseHelper", JustBar.On ? "Shortcuts, tasks, answers of the AI, room for the bar" : "Square corners, windows open at the cursor, games, Windows key", "Restart", RestartHelper);

        Body.Add(new Heading("Files", null), 0);
        AddAction(Path.GetFileName(HelperSettings.GlazeConfig), JustBar.On ? "The shortcuts" : "GlazeWM: keys, gaps, window rules", "Edit", delegate { Process.Start(Trusted.Notepad, "\"" + HelperSettings.GlazeConfig + "\""); });
        AddAction("Bar folder", HelperSettings.BarDir, "Open", delegate { Sys.Open(HelperSettings.BarDir); });
        if (File.Exists(ErrorLog.DetailsPath)) AddAction("Helper log", "What MadomakaseHelper does, written when it is started with --log. It holds titles of windows", "Open", delegate { Sys.Open(ErrorLog.DetailsPath); });

        Body.Add(new Heading("Uninstall", null), 0);
        Leaving();
    }

    // only where it was switched on with "mado server on". The row stays until the window is closed, so that a wrong click can be taken back
    void WithServer()
    {
        var t = new Toggle { Checked = true };
        t.Changed += on =>
        {
            t.Enabled = false;
            Say("One moment...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string wrong = null;
                try { SyncPage.WithServer(on); } catch (Exception e) { wrong = Calendar.Explain(e); }
                try { BeginInvoke((Action)delegate { t.Enabled = true; if (wrong != null) { t.Checked = MadoServer.On; Fail(wrong); } else Say(on ? "The parts for Madomakase Server are there" : "The parts for Madomakase Server are hidden. On again: mado server on"); }); } catch (InvalidOperationException) { }
            });
        };
        Body.Add(new Row(MadoServer.Row, "My server in Settings > AI, the team in calendar, tasks and contacts, and the server's working hours. Off hides them and keeps the connection. On again: mado server on", t), 0);
        var open = new Btn("Open", false) { Width = Theme.Px(110) };
        open.Click += delegate { try { MadoServer.Open(); Say("One moment..."); } catch (InvalidOperationException e) { Fail(e.Message); } };
        Body.Add(new Row(MadoServer.Manage, MadoServer.Installed ? "In its own window: people, devices, lists, backups and the AI, on this PC or on a server on Linux" : MadoServer.Missing, open), 0);
    }

    // Asked twice: here, and by the uninstaller's own window, where one chooses what goes. A double click is no second answer
    void Leaving()
    {
        var b = new Btn("Uninstall", false) { Width = Theme.Px(110) };
        var row = new Row("Uninstall madomakase", "Asks here once more, then a window lets you choose what goes and what stays", b);
        var asked = DateTime.MinValue;
        var wait = new System.Windows.Forms.Timer { Interval = 8000 };
        System.Action calm = delegate { wait.Stop(); asked = DateTime.MinValue; b.Text = "Uninstall"; b.Danger = false; b.Invalidate(); };
        wait.Tick += delegate { calm(); };
        b.Leave += delegate { calm(); };
        b.Disposed += delegate { wait.Dispose(); };
        b.Pressed += delegate
        {
            if (asked == DateTime.MinValue)
            {
                asked = DateTime.UtcNow; b.Text = "Really?"; b.Danger = true; b.Invalidate(); wait.Start();
                Say("Press once more to uninstall madomakase");
                return;
            }
            if (DateTime.UtcNow - asked < TimeSpan.FromMilliseconds(900)) return;
            calm();
            try { Uninstall(); } catch (Exception e) { Fail(e.Message); return; }
            FindForm().Close();                                          // it would be in the way: its files go, too
        };
        Body.Add(row, 0);
    }

    // the same as Windows Settings > Apps > Installed apps > madomakase (Register-Uninstaller in setup\Common.ps1)
    internal static void Uninstall()
    {
        string script = Path.Combine(Sys.HelperDir, "setup", "uninstall.ps1");
        if (!File.Exists(script)) throw new FileNotFoundException("The uninstaller is missing. Install this version again first: Settings > Madomakase Updates");
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\" -Pause")
            { UseShellExecute = true, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) }).Dispose();
    }

    // a terminal that was started before the command was there does not find it by its name
    internal static void ShowCommand()
    {
        string dir = Path.Combine(Sys.HelperDir, "bin");
        if (!File.Exists(Path.Combine(dir, "mado.exe"))) { Fail("Run the setup again: your settings are kept"); return; }
        try { Terminals.Open("mado", null, Trusted.Pwsh, "-NoLogo", "-NoExit", "-Command", "$env:Path += " + Trusted.Quoted(";" + dir) + "; mado help"); }
        catch (Exception e) { Fail(e.Message); }
    }

    bool busy;

    void ShellProfile(bool restore)
    {
        if (busy) return;
        busy = true;
        Say(restore ? "One moment..." : "Setting up PowerShell, this can take a few minutes...");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = SetProfile(restore);
            busy = false;
            try { BeginInvoke((System.Action)delegate { if (error != null) Fail(error); else Say(restore ? "The profile from before is back" : "PowerShell is set up: open a new terminal"); }); } catch { }
        });
    }

    // null: done
    internal static string SetProfile(bool restore)
    {
        string error = null;
        try
        {
            var start = new ProcessStartInfo(Trusted.Pwsh, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + Path.Combine(Sys.HelperDir, "Set-ShellProfile.ps1") + "\"" + (restore ? " -Restore" : ""))
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            using (var p = Process.Start(start))
            {
                string said = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0) error = Regex.Replace(said, @"\x1b\[[0-9;]*m", "").Trim().Split('\n').Select(l => l.Trim(' ', '|', '\r')).LastOrDefault(l => l != "") ?? "PowerShell: " + p.ExitCode;
            }
        }
        catch (Exception e) { error = e.Message; }
        return error;
    }

    // the bar reads its words when it starts; this window is built anew by starting it again
    void SetLanguage(string id)
    {
        try
        {
            var s = HelperSettings.Load();
            if (id == "de") s[Lang.Key] = id; else s.Remove(Lang.Key);
            HelperSettings.Save(s);
            Sys.RestartBar();
            var again = new ProcessStartInfo(Application.ExecutablePath, "--page system") { UseShellExecute = false };
            FindForm().FormClosed += delegate { Program.Next = again; };
            FindForm().Close();
        }
        catch (Exception e) { Fail(e.Message); }
    }

    void AddAction(string label, string hint, string button, System.Action a)
    {
        var b = new Btn(button, false) { Width = Theme.Px(110) };
        b.Pressed += a;
        Body.Add(new Row(label, hint, b), 0);
    }

    void RestartHelper()
    {
        foreach (var p in GlazeIpc.Mine("MadomakaseHelper")) { try { p.Kill(); p.WaitForExit(3000); } catch { } p.Dispose(); }
        try { StartHelper(); Say("MadomakaseHelper restarted"); } catch (Exception e) { Fail(e.Message); }
    }

    public static void StartHelper()
    {
        Process.Start(new ProcessStartInfo(Path.Combine(Sys.HelperDir, "MadomakaseHelper.exe"), HelperArgs()) { UseShellExecute = false });
    }

    // the arguments GlazeWM starts the helper with (startup_commands in config.yaml)
    internal static string HelperArgs()
    {
        if (JustBar.On) return "";
        try
        {
            var m = Regex.Match(File.ReadAllText(HelperSettings.GlazeConfig), @"MadomakaseHelper\.exe([^""\r\n]*)""");
            if (m.Success) return m.Groups[1].Value.Trim();
        }
        catch { }
        return "";
    }
}

// ---------------------------------------------------------------------- AI
// ---------------------------------------------------------------------- updates
// Updates.cs asks GitHub and fetches; the setup program of the new version does the rest, without questions.
class UpdatesPage : Page
{
    public UpdatesPage() : base("updates", "Madomakase Updates", "New versions of Madomakase itself. For Windows see Windows Update in the menu.") { }

    public static bool News { get { try { return Updates.Available; } catch { return false; } } }

    bool busy;
    readonly System.Windows.Forms.Timer settle = new System.Windows.Forms.Timer { Interval = 1200 };

    protected override void Build() { settle.Tick += delegate { if (busy) return; settle.Stop(); CheckNow(); }; Render(); }
    public override void Shown() { if (!busy) Render(); }

    void Render()
    {
        bool news = News;
        bool brave = Updates.Brave;
        string installed = Updates.Installed, latest = brave ? (Updates.DevCommit.Length == 40 ? Updates.Branch + " " + Updates.DevCommit.Substring(0, 7) + Day(Updates.DevDate) : "") : Updates.Latest;
        var when = Updates.Checked;
        Body.SuspendLayout();
        Body.Clear();
        var check = new Btn("Check now", !news) { Width = Theme.Px(120) };
        check.Pressed += CheckNow;
        Body.Add(new Row("Installed: " + (installed == "" ? "unknown" : installed),
            (latest == "" ? "Not checked yet" : news ? "Newest: " + latest : "This is the newest version") + (when == null ? "" : ". Checked " + when.Value.ToLocalTime().ToString("g")), check), 0);
        bool cut = Updates.Unfinished, certain = cut;
        var redo = new Btn("Install again", cut) { Width = Theme.Px(150) };
        redo.Pressed += delegate
        {
            if (!certain) { certain = true; redo.Text = "Really?"; redo.Invalidate(); Say("The bar and the window manager start again, your programs stay open. Press again to do it"); return; }
            InstallAgain();
        };
        Body.Add(new Row(cut ? "The last update was not finished" : "Install this version again",
            cut ? "It was cut off, by a crash or a power failure. Once more, and everything is whole; your settings are kept" : "If something is broken, or an update was cut off. Your settings are kept", redo), 0);
        var auto = new Toggle { Checked = HelperSettings.Flag(HelperSettings.Load(), Updates.Key, true) };
        auto.Changed += on =>
        {
            try { var s = HelperSettings.Load(); s[Updates.Key] = on; HelperSettings.Save(s); Say("Checking once a day " + (on ? "on" : "off")); } catch (Exception e) { Fail(e.Message); }
        };
        Body.Add(new Row("Check once a day", "Asks GitHub for the newest version, nothing else is sent. A notice says when there is one", auto), 0);
        var from = new Chooser { Options = new[] { "Releases", "Testing", "I'm feeling brave" }, Index = Array.IndexOf(Updates.Branches, Updates.Branch) + 1 };
        from.Changed += i =>
        {
            try { var s = HelperSettings.Load(); if (i > 0) s[Updates.ChannelKey] = Updates.Branches[i - 1]; else s.Remove(Updates.ChannelKey); HelperSettings.Save(s); } catch (Exception e) { Fail(e.Message); return; }
            // it goes past Testing on the way to the third: ask when it stands still
            settle.Stop(); settle.Start();
        };
        Body.Add(new Row("Versions", "Testing: the next release, nearly finished. I'm feeling brave: every change at once, may break. Back on Releases, the newest one is offered", from), 0);
        var whole = new Btn("Download", false) { Width = Theme.Px(120) };
        whole.Pressed += KeepOffline;
        Body.Add(new Row("Offline setup", "The newest release as one file with all programs and wallpapers in it, about 650 MB. It installs without the internet, also when a program is no longer to be found there", whole), 0);
        if (news)
        {
            Body.Add(new Heading(brave ? "madomakase " + latest : Updates.OnDev ? "Back to madomakase " + latest : "madomakase " + latest, null), 0);
            var go = new Btn("Update now", true);
            go.Pressed += UpdateNow;
            var page = new Btn("Open on GitHub", false);
            page.Pressed += delegate { string p = Updates.Brave ? Guide.Repository + "/commits/" + Updates.Branch : Updates.Page; if (p.StartsWith("https://github.com/")) Sys.Open(p); };
            Body.Add(new ButtonBar(go, page), Theme.Px(6));
            Body.Add(new Note("Your settings are kept and backed up first. The bar and the window manager start again, your programs stay open.", 2), Theme.Px(6));
        }
        var kept = Updates.Kept();
        if (kept.Count > 0)
        {
            Body.Space(8);
            Body.Add(new Heading("Go back", "To a version from before an update, with its settings. The one of now is kept, too"), 0);
            foreach (var k in kept)
            {
                var old = k;
                var back = new Btn("Go back", false) { Width = Theme.Px(120) };
                bool sure = false;
                back.Pressed += delegate
                {
                    if (!sure) { sure = true; back.Text = "Really?"; back.Invalidate(); Say("Settings changed since then go back as well. Press again to do it"); return; }
                    try { Updates.GoBack(old); Say("Going back to " + old.Version); } catch (Exception e) { Fail(e.Message); }
                };
                Body.Add(new Row("madomakase " + old.Version, "Until " + old.Saved.ToString("g"), back), 0);
            }
        }
        if (!news)
        {
            Body.Space(8);
            Body.Add(new Heading("New features", "Switch them on here, or see where they are"), 0);
            Features.AddTo(Body, (to, row) => { var m = FindForm() as MainForm; if (m != null) m.Go(to, row); });
        }
        string notes = brave ? (Updates.DevChanges.Count > 0 ? "- " + string.Join("\n- ", Updates.DevChanges) : "") : Cut(Updates.Notes);
        if (notes != "")
        {
            Body.Space(8);
            if (!news || brave) Body.Add(new Heading(brave ? (Updates.OnDev ? "Changes since yours" : "Changes since " + installed) : "What is new in " + latest, null), 0);
            Body.Space(4);
            Body.Add(new Notes(notes), 0);
            Body.Space(20);
        }
        Body.ResumeLayout();
        Body.Restack();
    }

    // the release's text without how to install it, which is what the button does
    public static string Cut(string s)
    {
        s = s.Replace("\r", "");
        int install = s.IndexOf("**Install or update:**", StringComparison.Ordinal), first = s.IndexOf("\n## ", StringComparison.Ordinal);
        if (install == 0 && first > 0) s = s.Substring(first + 1);
        return s.Trim();
    }

    void Work(string doing, Action what, Action then)
    {
        if (busy) return;
        busy = true;
        Say(doing);
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = null;
            try { what(); } catch (Exception e) { error = e.Message; }
            try { BeginInvoke((Action)delegate { busy = false; if (error != null) Fail("That did not work: " + error); else then(); }); } catch { }
        });
    }

    void CheckNow()
    {
        Work("Asking GitHub...", Updates.Check, delegate
        {
            Render();
            Say(!News ? "This is the newest version" : Updates.Brave ? "New changes on " + Updates.Branch : "madomakase " + Updates.Latest + " is available");
            FindForm().Invalidate(true);
        });
    }

    static string Day(string iso)
    {
        DateTime t;
        return DateTime.TryParse(iso, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out t) ? ", " + t.ToLocalTime().ToString("g") : "";
    }

    // a branch: GitHub's archive of exactly that commit, installed by the normal installer in a window of its own
    void UpdateFromDev()
    {
        string script = null;
        Work("Fetching " + Updates.Branch + "...", delegate
        {
            script = Updates.FetchDev(n => { if (n % (1 << 20) < 81920) try { BeginInvoke((Action)delegate { Say("Fetching " + Updates.Branch + ": " + (n >> 20) + " MB"); }); } catch { } });
        }, delegate
        {
            try { Process.Start(new ProcessStartInfo(Trusted.PowerShell, "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\"") { UseShellExecute = true, WorkingDirectory = Updates.Home }); Say("The installer is running"); } catch (Exception e) { Fail(e.Message); }
        });
    }

    void KeepOffline()
    {
        string file = null;
        Work("Fetching the offline setup...", delegate
        {
            file = Updates.FetchOffline(p => { try { BeginInvoke((Action)delegate { Say("Fetching the offline setup: " + p + " %"); }); } catch { } });
        }, delegate
        {
            Say("It is in your downloads: " + Path.GetFileName(file));
            try { Process.Start(Trusted.Explorer, "/select,\"" + file + "\"").Dispose(); } catch { }
        });
    }

    void InstallAgain()
    {
        string file = null, version = Updates.Wanted;
        Work("Fetching madomakase " + version + "...", delegate
        {
            file = Updates.FetchAgain(p => { try { BeginInvoke((Action)delegate { Say("Fetching madomakase " + version + ": " + p); }); } catch { } });
        }, delegate { try { Updates.RunSetup(file); Say("The setup program is running"); } catch (Exception e) { Fail(e.Message); } });
    }

    void UpdateNow()
    {
        if (Updates.Brave) { UpdateFromDev(); return; }
        string program = null;
        Work("Fetching madomakase " + Updates.Latest + "...", delegate
        {
            program = Updates.Fetch(p => { if (p % 10 == 0) try { BeginInvoke((Action)delegate { Say("Fetching madomakase " + Updates.Latest + ": " + p + " %"); }); } catch { } });
        }, delegate
        {
            // checked by its checksum; this window closes when the installer gets to it
            try { Process.Start(new ProcessStartInfo(program, "-Quiet") { UseShellExecute = true }); Say("The setup program is running"); } catch (Exception e) { Fail(e.Message); }
        });
    }
}

// ====================================================================== windows
class Shell : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    protected Shell()
    {
        FormBorderStyle = FormBorderStyle.None; BackColor = Theme.Bg; KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None; DoubleBuffered = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { Icon = SystemIcons.Application; }
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int v = HelperSettings.JustBar ? 0 : 1; DwmSetWindowAttribute(Handle, 33, ref v, 4);    // square corners, or as Windows has them
    }

    // above all others from the start: Windows ignores TopMost of a program that a shortcut started, as it has no right to the
    // front yet, and it would open behind the tiled windows
    protected override CreateParams CreateParams { get { var c = base.CreateParams; if (TopMost) c.ExStyle |= 8; return c; } }

    protected void DragWith(Control c)
    {
        c.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); } };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var p = new Pen(Theme.Accent)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }

    protected static Rectangle CursorScreen()
    {
        return Screen.FromPoint(Cursor.Position).WorkingArea;
    }

    protected static float ScaleFor(Point p)
    {
        try
        {
            IntPtr mon = MonitorFromPoint(p, 2);
            uint dx, dy;
            if (GetDpiForMonitor(mon, 0, out dx, out dy) == 0) return dx / 96f;
        }
        catch { }
        return 1f;
    }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr mon, int type, out uint x, out uint y);
}

// the settings, or the quick start guide with the same menu and keys (guide)
class MainForm : Shell
{
    readonly List<Page> pages;
    readonly ItemList nav;
    ItemList hits;                                              // what the search found, in place of the menu
    List<Finder.Hit> found = new List<Finder.Hit>();
    Input search;
    readonly Panel side, content;
    readonly Ctl header, footer;
    string statusText = ""; bool statusError;
    System.Windows.Forms.Timer statusTimer;
    Page current;
    Btn back, next;                                             // in the guide

    // in the order of the menu
    internal static List<Page> All() { return AllPages().Where(p => JustBar.HasPage(p.Key)).ToList(); }
    static List<Page> AllPages() { return new List<Page> { new ThemesPage(), new ModesPage(), new WallpaperPage(), new BarPage(), new TrayPage(), new DockPage(), new WindowsPage(), new WorkspacesPage(), new KeybindingsPage(), new TerminalPage(), new AiPage(), new VoicePage(), new AudioPage(false), new NetworkPage(false), new NoticesPage(), new CalendarPage(), new SyncPage(), new OwnPage(), new SystemPage(), new SoftwarePage(), new WindowsUpdatePage(), new HealthPage(), new UpdatesPage(), new FeedbackPage(), new WelcomePage() }; }

    public MainForm(string start, bool guide)
    {
        Theme.S = ScaleFor(Cursor.Position);
        Text = guide ? Program.WelcomeTitle : Program.MainTitle;
        var area = CursorScreen();
        Size = new Size(Math.Min(Theme.Px(1040), area.Width - 40), Math.Min(Theme.Px(720), area.Height - 40));
        StartPosition = FormStartPosition.Manual;
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        Padding = new Padding(1);

        bool newsOnly = guide && start == "news";
        pages = guide ? Guide.Pages(Width - Theme.Px((newsOnly ? 0 : 210) + 30 + 24 + 14) - 2).Where(p => !newsOnly || p.Key == "news").ToList() : All();
        if (!guide && Ai.Off) pages.RemoveAll(p => p is OwnPage);

        header = new Ctl { Dock = DockStyle.Top, Height = Theme.Px(54) };
        header.Paint += (s, e) =>
        {
            var g = e.Graphics;
            using (var f = Theme.Bold(16)) Theme.Text(g, "madomakase", f, new Rectangle(Theme.Px(22), 0, Theme.Px(200), header.Height), Theme.Accent, TextFormatFlags.VerticalCenter);
            using (var f = Theme.Font(14)) Theme.Text(g, guide ? Lang.T("quick start", "Schnellstart") : "settings", f, new Rectangle(Theme.Px(152), 0, Theme.Px(200), header.Height), Theme.Sub, TextFormatFlags.VerticalCenter);
            using (var f = Theme.Font(12)) Theme.Text(g, guide ? Lang.T("Enter open   Esc back   Ctrl+1-9 page", "Enter \u00f6ffnen   Esc zur\u00fcck   Strg+1-9 Seite") : "Left / Right menu, page   Space change   Ctrl+F search", f, new Rectangle(header.Width - Theme.Px(560), 0, Theme.Px(500), header.Height), Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            using (var p = new Pen(Theme.Panel)) g.DrawLine(p, 0, header.Height - 1, header.Width, header.Height - 1);
        };
        header.Controls.Add(new CloseCross());
        DragWith(header);

        footer = new Ctl { Dock = DockStyle.Bottom, Height = Theme.Px(guide ? 56 : 34) };
        footer.Paint += (s, e) =>
        {
            using (var p = new Pen(Theme.Panel)) e.Graphics.DrawLine(p, 0, 0, footer.Width, 0);
            if (guide) return;
            using (var f = Theme.Font(13)) Theme.Text(e.Graphics, statusText, f, new Rectangle(Theme.Px(22), 0, footer.Width - Theme.Px(44), footer.Height), statusError ? Theme.Red : Theme.Sub, TextFormatFlags.VerticalCenter);
        };
        statusTimer = new System.Windows.Forms.Timer { Interval = 6000 };
        statusTimer.Tick += delegate { statusTimer.Stop(); statusText = ""; footer.Invalidate(); };
        Page.Status = (t, err) => { statusText = t; statusError = err; footer.Invalidate(); statusTimer.Stop(); statusTimer.Start(); };

        if (guide) GuideFooter(newsOnly);

        nav = new ItemList { Dock = DockStyle.Fill, RowHeight = Theme.Px(38), BackColor = Theme.Panel, LeaveAtEdges = false, Frame = false };
        side = new Panel { Dock = DockStyle.Left, Width = Theme.Px(210), BackColor = Theme.Panel };
        // all pages at a glance, as far as they fit
        nav.Resize += delegate { nav.RowHeight = Math.Max(Theme.Px(24), Math.Min(Theme.Px(38), nav.Height / pages.Count)); nav.Reset(pages.Count); };
        nav.DrawItem = (g, i, r, sel) =>
        {
            using (var f = Theme.Font(14))
            {
                Theme.Text(g, pages[i].Title, f, new Rectangle(r.Left + Theme.Px(22), r.Top, r.Width - Theme.Px(30), r.Height), sel ? Theme.Bright : Theme.Fg, TextFormatFlags.VerticalCenter);
                // a line where another kind of settings begins
                if (!guide && i > 0 && (pages[i].Key == "bar" || pages[i].Key == "ai" || pages[i].Key == "own" || pages[i].Key == "system")) using (var p = new Pen(Theme.Line)) g.DrawLine(p, r.Left + Theme.Px(22), r.Top, r.Right - Theme.Px(14), r.Top);
                if (pages[i] is UpdatesPage && UpdatesPage.News) using (var small = Theme.Font(11)) Theme.Text(g, "new", small, new Rectangle(r.Right - Theme.Px(44), r.Top, Theme.Px(30), r.Height), Theme.Accent, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            }
        };
        nav.Reset(pages.Count);
        side.Controls.Add(nav);
        if (!guide) SearchBox();
        if (newsOnly) side.Visible = false;
        nav.SelectionChanged += i => ShowPage(pages[i]);
        nav.Activated += i => FocusPage();                          // Enter in the menu: into the page

        var titleBar = new Ctl { Dock = DockStyle.Top, Height = Theme.Px(74) };
        titleBar.Paint += (s, e) =>
        {
            if (current == null) return;
            using (var f = Theme.Bold(22)) Theme.Text(e.Graphics, current.Title, f, new Rectangle(0, Theme.Px(14), titleBar.Width, Theme.Px(30)), Theme.Bright, TextFormatFlags.Left);
            using (var f = Theme.Font(13)) Theme.Text(e.Graphics, current.Subtitle, f, new Rectangle(0, Theme.Px(46), titleBar.Width, Theme.Px(20)), Theme.Sub, TextFormatFlags.Left);
        };
        content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(Theme.Px(30), 0, Theme.Px(24), Theme.Px(10)) };
        var pageHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
        content.Controls.Add(pageHost);
        content.Controls.Add(titleBar);
        content.Tag = pageHost;

        Controls.Add(content);
        Controls.Add(side);
        Controls.Add(footer);
        Controls.Add(header);
        side.TabIndex = 0; content.TabIndex = 1; footer.TabIndex = 2;   // Tab: the menu, then the page

        KeyNav.Menu = newsOnly ? null : side;
        KeyNav.ToMenu = () => { if (current != null && InPage) current.Last = KeyNav.Active(this); if (nav.Visible) nav.Focus(); else search.Box.Focus(); };
        // typing in the menu searches
        if (!guide) nav.KeyPress += (s, e) => { if (!char.IsLetterOrDigit(e.KeyChar)) return; search.Text = e.KeyChar.ToString(); search.Box.Focus(); search.Box.Select(1, 0); e.Handled = true; };
        int idx = pages.FindIndex(p => p.Key == start || (start == "audio" && p.Key == "sound"));
        bool direct = idx >= 0;                                     // opened on a page (Win+K ...): start in it
        idx = Math.Max(0, idx);
        nav.Selected = idx;
        Load += delegate { ShowPage(pages[idx]); };
        Shown += delegate { if (guide) next.Focus(); else if (direct) FocusPage(); else nav.Focus(); };
        Theme.Changed += delegate { foreach (var p in pages) p.Invalidate(true); };
        bool warned = false;
        FormClosing += (s, e) =>
        {
            var bar = pages.OfType<BarPage>().FirstOrDefault();
            if (warned || e.CloseReason != CloseReason.UserClosing || bar == null || !bar.Unsaved) return;
            warned = e.Cancel = true;
            GoTo(pages.IndexOf(bar), false);
            Page.Status("The bar has changes that are not applied. Apply them, or close again to drop them", true);
        };
    }

    // above the menu: type what you look for, as in Omarchy's menu
    void SearchBox()
    {
        var top = new Panel { Dock = DockStyle.Top, Height = Theme.Px(50), BackColor = Theme.Panel, Padding = new Padding(Theme.Px(12), Theme.Px(10), Theme.Px(12), Theme.Px(10)) };
        search = new Input(Theme.Px(180), false) { Dock = DockStyle.Fill };
        Cue.Set(search.Box, "Search");
        top.Controls.Add(search);
        hits = new ItemList { Dock = DockStyle.Fill, RowHeight = Theme.Px(44), BackColor = Theme.Panel, LeaveAtEdges = false, Frame = false, Visible = false, Empty = "Nothing found" };
        hits.DrawItem = (g, i, r, sel) =>
        {
            var h = found[i];
            string page = pages.First(p => p.Key == h.Page).Title;
            using (var f = Theme.Font(13)) Theme.Text(g, h.Row ?? page, f, new Rectangle(r.Left + Theme.Px(14), r.Top + Theme.Px(5), r.Width - Theme.Px(18), Theme.Px(19)), sel ? Theme.Bright : Theme.Fg, TextFormatFlags.Left);
            using (var f = Theme.Font(11)) Theme.Text(g, h.Row == null ? "page" : page, f, new Rectangle(r.Left + Theme.Px(14), r.Top + Theme.Px(24), r.Width - Theme.Px(18), Theme.Px(16)), Theme.Muted, TextFormatFlags.Left);
        };
        hits.ItemClicked += (i, e) => Go(found[i].Page, found[i].Row);
        hits.Activated += i => Go(found[i].Page, found[i].Row);
        search.Box.TextChanged += delegate
        {
            string t = search.Text.Trim();
            found = t == "" ? new List<Finder.Hit>() : Finder.Search(t, pages);
            hits.Reset(found.Count);
            hits.Selected = found.Count > 0 ? 0 : -1;
            hits.Visible = t != ""; nav.Visible = t == "";
        };
        side.Controls.Add(hits);
        side.Controls.Add(top);
    }

    // to a page, and to the row with that label
    public void Go(string page, string row)
    {
        int i = pages.FindIndex(p => p.Key == page);
        if (i < 0) return;
        if (search != null) search.Text = "";
        nav.Selected = i;
        ShowPage(pages[i]);
        if (pages[i] is AiPage) ((AiPage)pages[i]).Turn(false);
        FocusPage();
        if (row == null) return;
        var t = new System.Windows.Forms.Timer { Interval = 60 };                // some pages fill themselves a moment later
        int tries = 0;
        t.Tick += delegate
        {
            var r = pages[i].Content.Rows.FirstOrDefault(x => x.Text == row);
            var card = r != null ? null : KeyNav.Stops(pages[i]).OfType<Choice>().FirstOrDefault(x => x.Text == row);          // a guide of Sync Devices
            if (r == null && card == null && ++tries < 50) return;
            t.Dispose();
            if (card != null) { card.Focus(); return; }
            if (r == null) return;
            foreach (var o in pages[i].Content.Rows) if (o.Found) { o.Found = false; o.Invalidate(); }
            r.Found = true; r.Invalidate();
            var c = KeyNav.Stops(r).FirstOrDefault();
            if (c != null) c.Focus();
            pages[i].Content.Reveal(r);
        };
        t.Start();
    }

    // Ctrl+F, and the keys while the search has the keyboard
    bool SearchKey(Keys key)
    {
        if (search == null) return false;
        if (key == (Keys.Control | Keys.F)) { search.Box.Focus(); search.Box.SelectAll(); return true; }
        if (!search.Box.Focused) return false;
        if (key == Keys.Escape && search.Text != "") { search.Text = ""; return true; }
        if (key == Keys.Up || key == Keys.Down)
        {
            if (hits.Visible) hits.Selected = Math.Max(0, Math.Min(found.Count - 1, hits.Selected + (key == Keys.Up ? -1 : 1)));
            else if (key == Keys.Down) nav.Focus();
            return true;
        }
        if (key == Keys.Enter) { if (hits.Visible && hits.Selected >= 0) Go(found[hits.Selected].Page, found[hits.Selected].Row); return true; }
        return false;
    }

    // the guide: the box to tick, and through the pages with Enter
    void GuideFooter(bool newsOnly)
    {
        var ready = new Check(Lang.T("I am ready. Don't show me this screen anymore", "Ich bin bereit. Diese Anleitung nicht mehr anzeigen")) { Checked = !Guide.AtSignIn };
        ready.Changed += on => { try { Guide.AtSignIn = !on; } catch { } };
        back = new Btn(Lang.T("Back", "Zur\u00fcck"), false) { Width = Theme.Px(90) };
        next = new Btn(Lang.T("Next", "Weiter"), true) { Width = Theme.Px(90) };
        back.Pressed += delegate { Step(-1); };
        next.Pressed += delegate { if (current == pages[pages.Count - 1]) Close(); else Step(1); };
        footer.Controls.AddRange(new Control[] { ready, back, next });
        ready.Visible = back.Visible = !newsOnly;                  // after an update: what is new, nothing else
        footer.Resize += delegate
        {
            ready.Location = new Point(Theme.Px(16), (footer.Height - ready.Height) / 2);
            next.Location = new Point(footer.Width - next.Width - Theme.Px(22), (footer.Height - next.Height) / 2);
            back.Location = new Point(next.Left - back.Width - Theme.Px(8), next.Top);
        };
    }

    void Step(int by)
    {
        int i = Math.Max(0, Math.Min(pages.Count - 1, pages.IndexOf(current) + by));
        nav.Selected = i;
        ShowPage(pages[i]);
        if (!back.Enabled) next.Focus();
    }

    void ShowPage(Page p)
    {
        if (current == p) return;
        if (next != null)
        {
            back.Enabled = p != pages[0];
            next.Text = p == pages[pages.Count - 1] ? Lang.T("Close", "Schlie\u00dfen") : Lang.T("Next", "Weiter");
            next.Invalidate();
        }
        var host = (Panel)content.Tag;
        if (current != null) { current.Hidden(); host.Controls.Remove(current); }
        current = p;
        Cursor = Cursors.WaitCursor;
        try { p.EnsureBuilt(); } catch (Exception e) { Page.Status("Could not open " + p.Title + ": " + e.Message, true); }
        Cursor = Cursors.Default;
        host.Controls.Add(p);
        content.Controls[1].Invalidate();
        p.Shown();
        Finder.Know(p.Key, p.Content.Rows.Where(r => !r.Plain).Select(r => r.Text));
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Program.WM_COPYDATA)
        {
            string msg = Program.ReadCopyData(ref m);
            string key = msg.StartsWith("page ") ? msg.Substring(5).Trim() : "";
            bool files = key == "aifiles";                                              // AiFiles.cs: in the place of the page AI
            if (files) key = "ai";
            int i = pages.FindIndex(p => p.Key == key || (key == "audio" && p.Key == "sound"));
            if (i >= 0) nav.Selected = i;
            if (i >= 0) ShowPage(pages[i]);
            if (key == "ai" && i >= 0) ((AiPage)pages[i]).Turn(files);
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            if (i >= 0) FocusPage();
            return;
        }
        base.WndProc(ref m);
    }

    // through every page as with the arrow keys: is each row reached, is it on the screen then, and does the keyboard stay where it
    // is when the page fills itself anew? Changes nothing. only: these pages
    internal List<string> CheckKeys(string only)
    {
        var wrong = new List<string>();
        Action settle = delegate { for (int i = 0; i < 3; i++) { Application.DoEvents(); Thread.Sleep(5); } };
        Func<Control, string> name = c => c == null ? "nothing" : (KeyNav.Line(c) is Row ? KeyNav.Line(c).Text : KeyNav.Line(c).GetType().Name) + " / " + c.GetType().Name;
        foreach (var p in pages.Where(x => only == null || only.Split(',').Contains(x.Key)).ToList())
        {
            GoTo(pages.IndexOf(p), false);
            for (int i = 0; i < 40; i++) settle();                    // some fill themselves a moment later
            if (KeyNav.Stops(p).Count == 0) { wrong.Add(p.Key + ": nothing for the keyboard"); continue; }
            foreach (var key in new[] { Keys.Down, Keys.Up })
            {
                var stops = KeyNav.Stops(p);
                (key == Keys.Down ? stops[0] : stops[stops.Count - 1]).Focus();
                var seen = new HashSet<Control>();
                int still = 0;
                Control before = KeyNav.Active(this);
                for (int i = 0; i < 600 && still < 4; i++)
                {
                    var c = KeyNav.Active(this);
                    if (c == null || !p.Contains(c)) { wrong.Add(p.Key + ": " + key + " leaves the page, to " + name(c)); break; }
                    int at = p.Content.Goal;
                    seen.Add(KeyNav.Line(c));
                    if (!p.Content.Sees(c) && KeyNav.StackOf(c) == p.Content && c.Height < p.Content.Height / 2 && c != before) wrong.Add(p.Key + ": " + key + ", not on the screen: " + name(c));
                    before = c;
                    if (c is ItemList) ((ItemList)c).Selected = key == Keys.Down ? int.MaxValue : 0;        // straight to its edge
                    if (c is BarOrder || c is PictureGrid || c is DockList) for (int n = 0; n < 300 && KeyNav.Active(this) == c; n++) ProcessKey(key);
                    else ProcessKey(key);
                    still = KeyNav.Active(this) == c && p.Content.Goal == at ? still + 1 : 0;
                }
                foreach (var l in stops.Select(KeyNav.Line).Distinct().Where(l => !seen.Contains(l) && l.Visible)) wrong.Add(p.Key + ": " + key + " never comes to " + (l is Row ? l.Text : l.GetType().Name));
            }
            var fill = p.GetType().GetMethod("Render", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            if (fill == null) continue;
            int count = KeyNav.Stops(p).Count;
            for (int i = 0; i < count; i += Math.Max(1, count / 12))
            {
                var stops = KeyNav.Stops(p);
                if (i >= stops.Count) break;
                stops[i].Focus(); settle();
                string was = name(KeyNav.Active(this));
                int at = p.Content.Goal;
                fill.Invoke(p, null); settle();
                string after = name(KeyNav.Active(this));
                if (after != was) wrong.Add(p.Key + ": filled anew, the keyboard goes from " + was + " to " + after);
                if (Math.Abs(p.Content.Goal - at) > 2) wrong.Add(p.Key + ": filled anew, the page jumps from " + at + " to " + p.Content.Goal + " at " + was);
            }
        }
        if (wrong.Count == 0) wrong.Add("fine");
        return wrong;
    }
    void ProcessKey(Keys key)
    {
        var none = new Message { HWnd = Handle, Msg = 0x100, WParam = (IntPtr)(int)key };
        var c = KeyNav.Active(this);
        // the way a key goes: the control and those around it first, then the control's own handling
        for (var x = c; x != null; x = x.Parent) if (x is Ctl && ((Ctl)x).Command(ref none, key)) return;
        if (ProcessCmdKey(ref none, key)) return;
        if (c is ItemList) ((ItemList)c).Press(key);
    }

    // the keyboard into the shown page: its FirstFocus, else its first control
    void FocusPage()
    {
        if (current == null) return;
        // back from the menu: to where it was
        if (current.Last != null && !current.Last.IsDisposed && current.Contains(current.Last) && current.Last.CanSelect) { current.Last.Focus(); return; }
        var first = current.FirstFocus;
        if (first != null && first.CanSelect) { first.Focus(); return; }
        var stops = KeyNav.Stops(current);
        if (stops.Count > 0) stops[0].Focus();
    }

    bool InPage { get { var c = KeyNav.Active(this); return c != null && current != null && current.Contains(c); } }

    void GoTo(int i, bool intoPage)
    {
        nav.Selected = i; ShowPage(pages[i]);
        if (intoPage) FocusPage(); else nav.Focus();
    }

    // Keys: Up / Down / Enter / Right in the menu, letters search; Tab, Shift+Tab and the arrows in a page (Navigation.cs); Esc
    // back to the menu, Esc in the menu closes; Ctrl+Tab / Ctrl+Shift+Tab next / previous page; Ctrl+1..9 a page.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (SearchKey(keyData)) return true;
        if (keyData == Keys.Escape && KeyNav.Handle(this, keyData)) return true;                          // lets go of a slider
        if (keyData == Keys.Escape)
        {
            if (InPage && KeyNav.HasMenu(this)) KeyNav.ToMenu(); else Close();
            return true;
        }
        if (keyData == Keys.Right && KeyNav.Active(this) == nav) { FocusPage(); return true; }
        if (keyData == (Keys.Control | Keys.Tab) || keyData == (Keys.Control | Keys.Shift | Keys.Tab))
        {
            int d = (keyData & Keys.Shift) != 0 ? -1 : 1;
            GoTo((pages.IndexOf(current) + d + pages.Count) % pages.Count, InPage);
            return true;
        }
        var k = keyData & Keys.KeyCode;
        if ((keyData & Keys.Modifiers) == Keys.Control && k >= Keys.D1 && k <= Keys.D9 && k - Keys.D1 < pages.Count)
        {
            GoTo(k - Keys.D1, InPage);
            return true;
        }
        if (KeyNav.Handle(this, keyData)) return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

// small panel under the bar: sound or network
class PanelForm : Shell
{
    Page page;
    string kind;
    readonly Ctl footer;
    string statusText = "";

    public PanelForm(string kind)
    {
        Text = Program.PanelTitle;
        TopMost = true; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        // hangs from the top right corner of the monitor with the mouse
        corner = new Point(CursorScreen().Right - 8, CursorScreen().Top + 8);
        Theme.S = ScaleFor(corner);
        Padding = new Padding(Theme.Px(16), Theme.Px(6), Theme.Px(10), 1);
        footer = new Ctl { Dock = DockStyle.Bottom, Height = Theme.Px(30) };
        footer.Paint += (s, e) =>
        {
            using (var f = Theme.Font(12))
            {
                Theme.Text(e.Graphics, statusText, f, new Rectangle(0, 0, footer.Width - Theme.Px(150), footer.Height), Theme.Sub, TextFormatFlags.VerticalCenter);
                Theme.Text(e.Graphics, "All settings  Ctrl+O", f, new Rectangle(footer.Width - Theme.Px(150), 0, Theme.Px(140), footer.Height), Theme.Accent, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            }
        };
        footer.MouseUp += (s, e) =>
        {
            if (e.X < footer.Width - Theme.Px(150)) return;
            OpenAllSettings();
        };
        footer.Cursor = Cursors.Hand;
        Controls.Add(footer);
        Page.Status = (t, err) => { statusText = t; footer.Invalidate(); };
        Switch(kind);
        Deactivate += delegate { Close(); };
    }

    void Switch(string k)
    {
        kind = k;
        if (page != null) { page.Hidden(); Controls.Remove(page); page.Dispose(); }
        page = k == "network" ? (Page)new NetworkPage(true) : new AudioPage(true);
        page.EnsureBuilt();
        Controls.Add(page);
        page.BringToFront();
        page.Content.ContentChanged += Fit;
        Fit();
        page.Shown();
    }

    readonly Point corner;
    void Fit()
    {
        var area = Screen.FromPoint(corner).WorkingArea;
        int h = Math.Min(area.Height - Theme.Px(20), page.Content.ContentHeight + footer.Height + Padding.Vertical + Theme.Px(10));
        Size = new Size(Theme.Px(380), Math.Max(Theme.Px(160), h));
        int x = Math.Max(area.Left + 4, Math.Min(corner.X - Width, area.Right - Width - 4));
        int y = Math.Max(area.Top + 4, Math.Min(corner.Y + 6, area.Bottom - Height - 4));
        Location = new Point(x, y);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Program.WM_COPYDATA)
        {
            var parts = Program.ReadCopyData(ref m).Split(' ');
            string k = parts.Length > 1 ? parts[1] : "audio";
            if (k == kind) { Close(); return; }          // same panel again = toggle off
            Switch(k);
            Activate();
            return;
        }
        base.WndProc(ref m);
    }

    void OpenAllSettings()
    {
        try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--page " + (kind == "audio" ? "sound" : kind)) { UseShellExecute = false }); } catch { }
        Close();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        var stops = KeyNav.Stops(this);
        if (stops.Count > 0) stops[0].Focus();
    }

    // Esc closes, Ctrl+O opens all settings, the arrows move between rows (see KeyNav)
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        if (keyData == (Keys.Control | Keys.O)) { OpenAllSettings(); return true; }
        if (KeyNav.Handle(this, keyData)) return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

// power menu (Win+Esc): arrows + Enter or a click; Esc, Win+Esc again or a click elsewhere closes it
class PowerForm : Shell
{
    class Item { public string Name; public bool On; public Func<bool> Do; }
    readonly List<Item> items = new List<Item>();
    readonly ItemList list;

    public PowerForm(bool atBar)
    {
        Text = Program.PowerTitle;
        TopMost = true; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        var screen = CursorScreen();
        Theme.S = ScaleFor(Cursor.Position);
        Add("Lock", true, PowerActions.Lock);
        Add("Sign off", true, PowerActions.SignOff);
        Add("Sleep", PowerActions.CanSleep, PowerActions.Sleep);
        Add("Hibernate", PowerActions.CanHibernate, PowerActions.Hibernate);
        Add("Restart", true, PowerActions.Restart);
        Add("Shut down", true, PowerActions.PowerOff);

        Padding = new Padding(Theme.Px(10));
        list = new ItemList { Dock = DockStyle.Fill, RowHeight = Theme.Px(48), LeaveAtEdges = false, Frame = false };
        Size = new Size(Theme.Px(240), list.RowHeight * items.Count + Padding.Vertical);
        Location = new Point(screen.Left + (screen.Width - Width) / 2, screen.Top + (screen.Height - Height) / 2);
        if (atBar)
        {
            // next to the bar, with the same gap as the bar's own popups
            var all = Screen.FromPoint(Cursor.Position).Bounds;
            int height = 30, gap = Theme.Px(8);
            bool bottom = false;
            try { var bar = Json.ReadFile(HelperSettings.LayoutFile); height = BarConfig.Height(bar); bottom = BarConfig.Bottom(bar); } catch { }
            height = Theme.Px(height) + gap;
            Location = new Point(all.Right - gap - Width, bottom ? all.Bottom - height - Height : all.Top + height);
        }
        list.DrawItem = Draw;
        list.Reset(items.Count);
        list.Selected = 0;
        list.Activated += Choose;
        list.ItemClicked += (i, e) => { if (e.Button == MouseButtons.Left) Choose(i); };
        Controls.Add(list);
        Deactivate += delegate { Close(); };
    }

    void Add(string name, bool on, Func<bool> action) { items.Add(new Item { Name = name, On = on, Do = action }); }

    void Draw(Graphics g, int i, Rectangle r, bool selected)
    {
        var item = items[i];
        var text = new Rectangle(r.Left + Theme.Px(16), r.Top, r.Width - Theme.Px(28), r.Height);
        using (var f = Theme.Font(15)) Theme.Text(g, item.Name, f, text, !item.On ? Theme.Muted : selected ? Theme.Accent : Theme.Fg, TextFormatFlags.VerticalCenter);
    }

    void Choose(int i)
    {
        if (!items[i].On) return;
        Hide();                                              // gone before the screen locks or the PC sleeps
        try { items[i].Do(); } catch { }
        Close();
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); list.Focus(); }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Program.WM_COPYDATA) { Close(); return; }     // Win+Esc again
        base.WndProc(ref m);
    }
}
