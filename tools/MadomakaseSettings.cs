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
        Lang.More = Sheet.German;
        ErrorLog.Watch("MadomakaseSettings", true, delegate { using (Process.Start(new ProcessStartInfo(Path.Combine(Sys.HelperDir, "MadomakaseHelper.exe"), "--problem crashed") { UseShellExecute = false })) { } },
            delegate { Page.Status(ErrorLog.On ? "Something went wrong. It is written down: Settings > Feedback" : "Something went wrong", true); });
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        string page = null, panel = null;
        bool atBar = args.Contains("--at-bar"), welcome = args.Contains("--welcome"), keys = args.Contains("--keys");
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--page" && i + 1 < args.Length) page = args[++i].ToLowerInvariant();
            else if (args[i] == "--panel" && i + 1 < args.Length) panel = args[++i].ToLowerInvariant();
        }
        string message = panel != null ? "panel " + panel : "page " + (page ?? "");
        bool created;
        using (var mutex = new Mutex(true, keys ? "Local\\MadomakaseSettings.Keys" : welcome ? "Local\\MadomakaseSettings.Welcome" : panel == "power" ? "Local\\MadomakaseSettings.Power" : panel != null ? "Local\\MadomakaseSettings.Panel" : "Local\\MadomakaseSettings.Main", out created))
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
            else Application.Run(new MainForm(page, false));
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
        var c = (COPYDATASTRUCT)Marshal.PtrToStructure(m.LParam, typeof(COPYDATASTRUCT));
        return Marshal.PtrToStringUni(c.lpData).TrimEnd('\0');
    }
}

// ====================================================================== theme
static class Theme
{
    public static Color Bg, Panel, Line, Muted, Sub, Fg, Bright, Accent, AccentText, Red, Green;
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
        Red = get("base_08", "#c5564a"); Green = get("base_0b", "#c2a571");
        FontName = Fonts.Ui;
        using (var f = new Font(FontName, 10f)) if (f.Name != FontName) FontName = "Consolas";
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
    public static Font Font(float px) { return new Font(FontName, px * S, FontStyle.Regular, GraphicsUnit.Pixel); }
    public static Font Bold(float px) { return new Font(FontName, px * S, FontStyle.Bold, GraphicsUnit.Pixel); }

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

    public static bool GlazeRunning { get { return GlazeIpc.Running("glazewm"); } }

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

    public static int Percent(string name, int fallback)
    {
        var v = Get(name);
        int n;
        return v != null && int.TryParse(Regex.Replace(v, "%$", ""), out n) ? n : fallback;
    }

    public static bool Flag(string name, bool fallback)
    {
        var v = Get(name);
        return v == "true" ? true : v == "false" ? false : fallback;
    }

    // The shortcut from before there was a choice of terminals ("shell-exec wt") opens the chosen one from now on. A shortcut
    // for Windows Terminal beside that one stays, and so do commands with more to them. false: nothing to change
    public static bool TerminalKey()
    {
        string path = HelperSettings.GlazeConfig, text = File.ReadAllText(path);
        if (Regex.IsMatch(text, @"MadomakaseHelper\.exe --terminal\b")) return false;
        string now = new Regex(@"(?m)^(\s*- commands: \[)""shell-exec wt(\.exe)?""\]").Replace(text, m => m.Groups[1].Value + "\"shell-exec %LOCALAPPDATA%\\\\MadomakaseHelper\\\\MadomakaseHelper.exe --terminal\"]", 1);
        if (now == text) return false;
        File.WriteAllText(path, now, new UTF8Encoding(false));
        Sys.Glaze("wm-reload-config");
        return true;
    }

    // sets every line marked with the name (YAML scalar text, e.g. "true" or "\"8px\"") and reloads GlazeWM
    public static bool Set(string name, string yamlValue)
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
        File.WriteAllText(path, string.Join("\n", lines) + "\n", new UTF8Encoding(false));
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
    protected void Focusable() { SetStyle(ControlStyles.Selectable, true); TabStop = true; }
    protected bool Hot;
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hot = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e); Invalidate();
        for (var p = Parent; p != null; p = p.Parent)                     // scroll the focused control into view
            if (p is Stack) { if (!(this is BarOrder || this is PictureGrid)) ((Stack)p).RevealDescendant(this); break; }      // it does so row by row
    }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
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
    protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); Flip(); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Flip(); e.Handled = true; } }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        int pad = Theme.Px(3);
        var track = new Rectangle(0, 0, Width - 1, Height - 1);
        Color fill = !Enabled ? Theme.Line : on ? Theme.Accent : Theme.Line;
        using (var b = new SolidBrush(fill)) g.FillRectangle(b, track);
        if (Focused || Hot) using (var p = new Pen(Theme.Sub)) g.DrawRectangle(p, track);
        int k = Height - pad * 2;
        var knob = new Rectangle(on ? Width - pad - k : pad, pad, k, k);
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
        if (KeyNav.ToMenu != null && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)) { Held = !Held; Invalidate(); e.Handled = true; return; }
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
            Theme.Text(g, Format != null ? Format(Value) : Value + Suffix, f, new Rectangle(Width - LabelW, 0, LabelW, Height), Enabled ? Theme.Fg : Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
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
    void Move(int d)
    {
        if (!Enabled || Options.Length == 0) return;
        index = (index + d + Options.Length) % Options.Length; Invalidate();
        if (Changed != null) Changed(index);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); Focus();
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
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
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
    public bool Primary;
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
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        Color fill = Primary ? (Hot || Focused ? Theme.Bright : Theme.Accent) : (Hot || Focused ? Theme.Line : Theme.Panel);
        if (!Enabled) fill = Theme.Panel;
        using (var b = new SolidBrush(fill)) g.FillRectangle(b, r);
        if (!Primary) using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, r);
        using (var f = Theme.Font(13))
            Theme.Text(g, Text, f, r, !Enabled ? Theme.Muted : Primary ? Theme.AccentText : Theme.Fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (Focused) using (var p = new Pen(Primary ? Theme.AccentText : Theme.Accent, Theme.Px(2))) { p.Alignment = System.Drawing.Drawing2D.PenAlignment.Inset; g.DrawRectangle(p, 0, 0, Width, Height); }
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
    }
    public override string Text { get { return Box.Text; } set { Box.Text = value; } }
}

// grey words in an empty text box
static class Cue
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string text);
    public static void Set(TextBox box, string text) { box.HandleCreated += delegate { SendMessage(box.Handle, 0x1501, (IntPtr)1, Lang.X(text)); }; }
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
    public ItemList() { Focusable(); }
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
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int h = HitRow(e.Y); if (h != hot) { hot = h; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { hot = -1; base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); Focus();
        int i = HitRow(e.Y);
        if (i < 0) return;
        sel = i; Invalidate();
        if (SelectionChanged != null) SelectionChanged(i);
        if (ItemClicked != null) ItemClicked(i, e);
    }
    protected override void OnDoubleClick(EventArgs e) { base.OnDoubleClick(e); if (sel >= 0 && Activated != null) Activated(sel); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); top -= Math.Sign(e.Delta) * 3; ClampTop(); Invalidate(); }
    protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || k == Keys.Enter || base.IsInputKey(k); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int old = sel;
        if (LeaveAtEdges && ((e.KeyCode == Keys.Down && (Count == 0 || sel == Count - 1)) || (e.KeyCode == Keys.Up && sel <= 0)))
        {
            var form = FindForm();
            if (form != null) { var stops = KeyNav.Stops(form); int i = stops.IndexOf(this); int j = i + (e.KeyCode == Keys.Down ? 1 : -1); if (i >= 0 && j >= 0 && j < stops.Count) stops[j].Focus(); }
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
        for (int i = top; i < Count && (i - top) * RowHeight < Height; i++)
        {
            var r = new Rectangle(0, (i - top) * RowHeight, Width - Theme.Px(8), RowHeight);
            bool selected = i == sel;
            if (selected) using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, r);
            else if (i == hot) using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, r);
            if (selected) using (var b = new SolidBrush(Focused ? Theme.Accent : Theme.Sub)) g.FillRectangle(b, r.Left, r.Top, Theme.Px(3), r.Height);
            if (DrawItem != null) DrawItem(g, i, r, selected);
        }
        if (Count > Visible)
        {
            int th = Math.Max(Theme.Px(20), Height * Visible / Count);
            int ty = (Height - th) * top / Math.Max(1, Count - Visible);
            using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, Width - Theme.Px(4), ty, Theme.Px(3), th);
        }
        if (Frame) FocusRing(g, ClientRectangle);
    }
}

// Keyboard moves shared by the windows: Up / Down go to the previous / next row, Left / Right to the previous / next
// control in the same row (a row of buttons, the modifier toggles). Controls that use the arrows themselves keep them:
// lists (Up / Down), sliders and choosers (Left / Right), text boxes (all).
static class KeyNav
{
    public static Control Active(ContainerControl f)
    {
        Control c = f.ActiveControl;
        while (c is ContainerControl && ((ContainerControl)c).ActiveControl != null) c = ((ContainerControl)c).ActiveControl;
        return c;
    }

    // keyboard stops of the window in Tab order
    public static List<Control> Stops(Control root)
    {
        var list = new List<Control>();
        Control c = root.GetNextControl(null, true);
        int guard = 0;
        while (c != null && guard++ < 5000)
        {
            if (c.CanSelect && c.TabStop && IsShown(c, root)) list.Add(c);
            c = root.GetNextControl(c, true);
        }
        return list;
    }

    static bool IsShown(Control c, Control root)
    {
        for (var p = c; p != null && p != root; p = p.Parent) if (!p.Visible) return false;
        return true;
    }

    // the line a control sits in: its Row / ButtonBar, else its parent
    static Control Line(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent) if (p is Row || p is ButtonBar) return p;
        return c.Parent;
    }

    // Settings and the guide: Left goes back to the menu once nothing is left of it in the row, and Space changes what the
    // keyboard is on. null: a small panel without a menu, where Left and Right change sliders and choices.
    public static Action ToMenu;

    public static bool Handle(ContainerControl form, Keys key)
    {
        var c = Active(form);
        if (c == null) return false;
        var held = c as Slider;
        if (held != null && held.Held && ToMenu != null)
        {
            if (key == Keys.Escape) { held.Held = false; held.Invalidate(); return true; }
            if (key == Keys.Left || key == Keys.Right) return false;
        }
        if (ToMenu != null && key == Keys.Left)
        {
            var text = c as TextBoxBase;
            if (c is ItemList && ((ItemList)c).LeaveAtEdges || text != null && text.SelectionStart == 0 && text.SelectionLength == 0) { ToMenu(); return true; }
        }
        if (c is TextBoxBase || c is ItemList) return false;
        bool vertical = key == Keys.Up || key == Keys.Down;
        bool horizontal = key == Keys.Left || key == Keys.Right;
        if (!vertical && !horizontal) return false;
        if (horizontal && ToMenu == null && (c is Slider || c is Chooser)) return false;
        var stops = Stops(form);
        int i = stops.IndexOf(c);
        if (i < 0) return false;
        var line = Line(c);
        if (horizontal)
        {
            int j = i + (key == Keys.Right ? 1 : -1);
            if (j >= 0 && j < stops.Count && Line(stops[j]) == line && (line is Row || line is ButtonBar)) stops[j].Focus();
            else if (key == Keys.Left && ToMenu != null) ToMenu();
            return true;
        }
        if (key == Keys.Down)
        {
            for (int j = i + 1; j < stops.Count; j++) if (Line(stops[j]) != line) { stops[j].Focus(); break; }
            return true;
        }
        // Up: the first control of the previous line
        for (int j = i - 1; j >= 0; j--)
        {
            if (Line(stops[j]) == line) continue;
            var prev = Line(stops[j]);
            while (j > 0 && Line(stops[j - 1]) == prev) j--;
            stops[j].Focus();
            break;
        }
        return true;
    }
}

// vertical stack of rows inside a wheel-scrollable area
class Stack : Panel
{
    readonly Panel inner;
    readonly List<Tuple<Control, int>> items = new List<Tuple<Control, int>>();
    int offset, y;
    Control last;                                                // the lowest one that is shown
    // text right below the line of a row needs some air
    int Air(Control c) { int air = c is Note && last is Row ? Theme.Px(10) : 0; last = c; return air; }
    public Stack()
    {
        DoubleBuffered = true; BackColor = Theme.Bg;
        inner = new Panel { BackColor = Theme.Bg, Location = Point.Empty };
        Controls.Add(inner);
    }
    public int ContentWidth { get { return Width - Theme.Px(14); } }
    protected override void OnResize(EventArgs e) { base.OnResize(e); inner.Width = ContentWidth; foreach (Control c in inner.Controls) if (Stretch(c)) c.Width = inner.Width; if (items.Count > 0) Restack(); else Clamp(); }
    static bool Stretch(Control c) { return c is Row || c is Heading || c is ItemList || c is BarOrder || c is PictureGrid || c is Notes || (c is Note && c.Tag == null); }
    public void Clear() { foreach (Control c in inner.Controls.Cast<Control>().ToList()) c.Dispose(); inner.Controls.Clear(); items.Clear(); y = 0; last = null; offset = 0; inner.Top = 0; inner.Height = 0; }

    // lay the rows out again (after a row changed height or was shown / hidden)
    public void Restack()
    {
        y = 0; last = null;
        foreach (var it in items)
        {
            if (!it.Item1.Visible) continue;
            y += Air(it.Item1);
            it.Item1.Top = y;
            y += it.Item1.Height + it.Item2;
        }
        inner.Height = y;
        Clamp();
        if (ContentChanged != null) ContentChanged();
    }
    public event System.Action ContentChanged;
    public int ContentHeight { get { return inner.Height; } }
    public T Add<T>(T c, int gapAfter) where T : Control
    {
        bool shown = c.Visible;                                     // not parented yet: its own setting
        if (shown) y += Air(c);
        c.Location = new Point(0, y);
        if (Stretch(c)) c.Width = ContentWidth;
        inner.Controls.Add(c);
        items.Add(Tuple.Create((Control)c, gapAfter));
        if (shown) y += c.Height + gapAfter;                         // hidden rows take no space until shown
        inner.Height = y;
        return c;
    }
    public void Space(int px) { Add(new Panel { Height = Theme.Px(px), Width = 1, BackColor = Theme.Bg }, 0); }
    void Clamp()
    {
        int max = Math.Max(0, inner.Height - Height);
        offset = Math.Max(0, Math.Min(offset, max));
        inner.Top = -offset;
        Invalidate();
    }
    public int Offset { get { return offset; } set { offset = value; Clamp(); } }
    public List<Row> Rows { get { return inner.Controls.OfType<Row>().Where(r => r.Visible).ToList(); } }
    public void ScrollBy(int delta) { offset -= delta; Clamp(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); ScrollBy(e.Delta / 120 * Theme.Px(60)); }
    // scroll so that a control somewhere inside one of the rows is visible
    // from y to y2 of the content
    public void Show(int y, int y2) { if (y < offset) offset = y; else if (y2 > offset + Height) offset = y2 - Height; Clamp(); }
    public void RevealDescendant(Control c)
    {
        while (c != null && c.Parent != inner) c = c.Parent;
        if (c != null) Reveal(c);
    }
    public void Reveal(Control c)
    {
        int top = c.Top + offset - inner.Top - offset;   // c.Top is relative to inner
        if (c.Top < offset) offset = c.Top; else if (c.Bottom > offset + Height) offset = c.Bottom - Height;
        Clamp();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (inner.Height <= Height) return;
        int th = Math.Max(Theme.Px(24), Height * Height / inner.Height);
        int ty = (Height - th) * offset / Math.Max(1, inner.Height - Height);
        using (var b = new SolidBrush(Theme.Line)) e.Graphics.FillRectangle(b, Width - Theme.Px(4), ty, Theme.Px(3), th);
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
    readonly List<Control> right = new List<Control>();
    public Row(string label, string hint, params Control[] controls)
    {
        Text = label; Hint = hint;
        Height = Theme.Px(hint == null ? 50 : 66);
        foreach (var c in controls) { right.Add(c); Controls.Add(c); }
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
        Height = Theme.Px(66 + (n - 1) * 16);
    }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Layout(); Measure(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Found ? Theme.Panel : BackColor);
        if (Found) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, 0, Theme.Px(3), Height);
        int inset = Found ? Theme.Px(10) : 0, textW = Math.Max(10, (right.Count > 0 ? right[0].Left : Width) - Theme.Px(12));
        using (var f = Theme.Font(14))
            Theme.Text(g, Text, f, new Rectangle(inset, Hint == null ? 0 : Theme.Px(12), textW - inset, Hint == null ? Height : Theme.Px(22)), Enabled ? Theme.Fg : Theme.Muted, Hint == null ? TextFormatFlags.VerticalCenter : TextFormatFlags.Left);
        if (Hint != null) using (var f = Theme.Font(12)) TextRenderer.DrawText(g, Lang.X(Hint), f, new Rectangle(inset, Theme.Px(36), textW - inset, Height - Theme.Px(42)), Theme.Muted, Wrapped | TextFormatFlags.EndEllipsis);
        using (var p = new Pen(Theme.Panel)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
    }
}

// a line of plain text (status messages, notes)
class Note : Ctl
{
    public Color Colour = Theme.Sub;
    public Note(string text, int lines) { Text = text; Height = Theme.Px(20 * lines + 4); }
    public void Set(string text, Color c) { Text = text; Colour = c; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        using (var f = Theme.Font(13))
            TextRenderer.DrawText(g, Lang.X(Text), f, new Rectangle(0, 0, Width, Height), Colour, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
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
    // where the keyboard goes when you enter the page (Enter / Right in the menu); null: its first control
    public virtual Control FirstFocus { get { return null; } }
    public virtual void Hidden() { }
    public static Action<string, bool> Status = delegate { };
    protected static void Say(string text) { Status(text, false); }
    protected static void Fail(string text) { Status(text, true); }
}

// ---------------------------------------------------------------------- bar
// Saved to madomakase.json; BarConfig writes YASB's files from it, and YASB applies them at once.
class BarPage : Page
{
    static readonly string[] Positions = BarOrder.Parts;

    static readonly string[][] Catalog =
    {
        new[] { "launcher", "Launcher", "App grid; click to open the launcher", "left" },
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
        new[] { "nightlight", "Night light", "Click for the switch and the strength, right-click for on / off, scroll for the strength", "center" },
        new[] { "caffeine", "Caffeine", "Keeps the PC and the display awake; click for how long, right-click for on / off", "right" },
        new[] { "nettools", "Network tools", "Ping, traceroute, DNS, whois, ports, devices, speed test, connections, public IP", "right" },
        new[] { "ai", "AI", "Ask Claude, ChatGPT, Gemini and more; Settings > AI chooses which", "right" },
        new[] { "remote", "Remote", "Other PCs by AnyDesk, TeamViewer, Remote Desktop, Moonlight and SSH: search, favorites, an address book", "right" },
        new[] { "terminal", "Terminal", "Your WSL distributions and the profiles of Windows Terminal, PowerShell first of all", "right" },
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
        var known = Catalog.Concat(BarConfig.OwnWidgets()).ToList();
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
        Body.Add(new Heading("Launcher", null), 0);
        var launcher = new Chooser { Options = new[] { "Flow Launcher", "Quick Launch" }, Width = Theme.Px(190) };
        launcher.Index = BarConfig.QuickLaunch(layout) ? 1 : 0;
        launcher.Changed += i => SetLauncher(i == 1);
        Body.Add(new Row("Launcher", "What Win+Space and the launcher icon open. Quick Launch is YASB's own", launcher), 0);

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
        Body.Add(new Row("Position", "Of the bar, on every monitor. Bottom: best with Windows' taskbar hidden (Windows page)", edge), 0);
        Body.Add(new Row("Bar height", "Windows keep this much room", height), 0);
        Body.Add(new Row("Font size", null, font), 0);
        Body.Add(new Row("Space between widgets", null, spacing), 0);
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
        bool bottom = false;
        try { bottom = BarConfig.Bottom(Json.ReadFile(HelperSettings.LayoutFile)); } catch { }
        int bar = BarHeight();
        GlazeConfig.Set("outer_gap_top", "\"" + (gap + (bottom ? 0 : bar)) + "px\"");
        return GlazeConfig.Set("outer_gap_bottom", "\"" + (gap + (bottom ? bar : 0)) + "px\"");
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
// Win+L: the next layout, or Windows' lock. Only administrators may change that (see Set-LockKey.ps1): one UAC prompt.
static class LockKey
{
    // returns whether it is as wanted afterwards
    public static bool SetFree(bool free)
    {
        Elevated.Run(Path.Combine(Sys.HelperDir, "Set-LockKey.ps1"), free ? "" : "-Restore");
        return PowerActions.LockKeyFree == free;
    }

    // the row in Settings
    public static Row Row(Control owner, Action<string, bool> say)
    {
        var t = new Toggle { Checked = PowerActions.LockKeyFree };
        t.Changed += on => ThreadPool.QueueUserWorkItem(delegate
        {
            bool ok = SetFree(on);
            try { owner.BeginInvoke((Action)delegate
            {
                if (ok) { say(on ? "Win+L: next layout. Lock from the power menu (Win+Esc)" : "Win+L locks the PC", false); return; }
                t.Checked = !on; t.Invalidate();
                say("Not changed: admin rights are needed", true);
            }); } catch (InvalidOperationException) { }                 // the window was closed meanwhile
        });
        return new Row("Win+L switches layouts", "Off: Win+L locks the PC. Asks for admin rights", t);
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
        thick.Committed += v => { SetHelper(Borders.Key, v == 1 ? null : (object)v); Say("Border thickness " + v + " px"); };
        Body.Add(new Row("Border thickness", "More than 1 px grows into the gap around the window", thick), 0);
        var corners = new Chooser { Options = new[] { "Square", "Rounded" }, Width = Theme.Px(150) };
        corners.Index = Corners.Rounded(look) ? 1 : 0;
        corners.Changed += i => { SetHelper(Corners.Key, i == 1 ? "rounded" : "square"); Say("Window corners: " + corners.Options[i].ToLowerInvariant()); };
        Body.Add(new Row("Window corners", "All windows; the bar, its popups and these settings stay square", corners), 0);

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
        var away = new Toggle { Checked = MoonlightKeys.On(helper) };
        away.Changed += on => { try { MoonlightKeys.Choose(on); Say("Shortcuts to the other PC in Moonlight " + (on ? "on" : "off")); } catch (Exception e) { Fail(e.Message); } };
        Body.Add(new Row("Shortcuts to the other PC in Moonlight", "While its stream has the focus, Win+... works there, not here. Ctrl+Alt+Shift+Z lets go. From the next start of Moonlight on", away), 0);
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
// Layouts and tiling per workspace. Stored in settings.json, MadomakaseHelper applies it: "default_layout", "layouts"
// { "<workspace>": "<layout>" }, "floating_workspaces", and "tiling" for all of it. Workspaces are GlazeWM's names:
// workspace 3 of the monitor with the block 11-20 is "13" (see MonitorLayout.cs).
class WorkspacesPage : Page
{
    sealed class Line { public string Name; public Chooser Layout; public Toggle Tile; }
    sealed class See { public string Name; public Toggle On; }
    readonly List<See> sees = new List<See>();
    List<object> monitors = new List<object>();
    int monitor;
    Chooser standard;
    Toggle tiling;
    FileWatch watch;
    readonly List<Line> lines = new List<Line>();                // of the monitor shown

    public WorkspacesPage() : base("workspaces", "Workspaces", "Tiling layout per workspace. Turn tiling off to keep a workspace floating; it is remembered.") { }

    protected override void Build()
    {
        try { monitors = GlazeIpc.Monitors(); } catch { }
        monitor = Math.Max(0, monitors.FindIndex(IsMain));
        Render();
        // Win+L, Win+Shift+T and Win+Alt+T while this page is open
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

    static HashSet<string> Floating(Dictionary<string, object> s)
    {
        return new HashSet<string>(Json.List(Json.Get(s, "floating_workspaces")).Select(x => Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture)));
    }

    // 0: the default
    static int OwnLayout(Dictionary<string, object> s, string name) { return Array.IndexOf(LayoutNames.Ids, Json.Get(Json.Get(s, LayoutNames.OwnKey), name) as string) + 1; }

    static int DefaultLayout(Dictionary<string, object> s) { return Array.IndexOf(LayoutNames.Ids, LayoutNames.Default(s)) + 1; }

    void Refresh(Dictionary<string, object> s)
    {
        if (HelperSettings.Flag(s, "tiling", true) != (lines.Count > 0) && monitors.Count > 0) { Render(); return; }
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

    void Render()
    {
        var s = HelperSettings.Load();
        Body.SuspendLayout();
        Body.Clear();
        lines.Clear();
        sees.Clear();
        standard = new Chooser { Options = new[] { "GlazeWM's own" }.Concat(LayoutNames.Titles).ToArray(), Width = Theme.Px(320) };
        standard.Index = DefaultLayout(s);
        standard.Changed += SetDefault;
        Body.Add(new Row("Default layout", "For every workspace; Win+L changes the one you are on", standard), 0);
        Body.Add(LockKey.Row(this, (text, bad) => { if (bad) Fail(text); else Say(text); }), 0);
        // off: MadomakaseHelper floats every window and keeps Windows' maximise and Snap below the bar
        bool on = HelperSettings.Flag(s, "tiling", true);
        tiling = new Toggle { Checked = on };
        tiling.Changed += v =>
        {
            Change(x => x["tiling"] = v, v ? "Tiling on" : "Tiling off: windows float, maximise and Snap stop below the bar");
            BeginInvoke((Action)delegate { Render(); tiling.Focus(); });
        };
        Body.Add(new Row("Tile windows", "Off: every window floats like on plain Windows, Win+arrows snap. Also Win+Alt+T", tiling), 0);
        if (monitors.Count == 0) { Body.Add(new Heading("Single workspaces", null), 0); Body.Add(new Note("GlazeWM is not running.", 1), 0); }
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
            layout.Changed += i => Change(x =>
            {
                var own = Json.Obj(Json.Get(x, LayoutNames.OwnKey)) ?? new Dictionary<string, object>();
                if (i == 0) own.Remove(name); else own[name] = LayoutNames.Ids[i - 1];
                x[LayoutNames.OwnKey] = own;
                LayoutNames.Small(x, name);
            }, label + ": " + layout.Options[i]);
            tile.Changed += v =>
            {
                layout.Enabled = v; layout.Invalidate();
                Change(x =>
                {
                    var set = Floating(x);
                    if (v) set.Remove(name); else set.Add(name);
                    x["floating_workspaces"] = set.OrderBy(y => y.Length).ThenBy(y => y).Cast<object>().ToList();
                }, label + ": tiling " + (v ? "on" : "off"));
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

class Binding
{
    public bool Win, Ctrl, Alt, Shift;
    public string Key = "";
    public string Command = "";     // GlazeWM commands, joined with " ; "
    public int Entry = -1;          // index of its "- commands: / bindings:" entry in config.yaml, -1 = new

    // as GlazeWM writes it: lwin+control+alt+shift+key
    public string Combo
    {
        get
        {
            var p = new List<string>();
            if (Win) p.Add("lwin"); if (Ctrl) p.Add("control"); if (Alt) p.Add("alt"); if (Shift) p.Add("shift");
            p.Add(Key);
            return string.Join("+", p);
        }
    }

    public string Pretty
    {
        get
        {
            var p = new List<string>();
            if (Win) p.Add("Win"); if (Ctrl) p.Add("Ctrl"); if (Alt) p.Add("Alt"); if (Shift) p.Add("Shift");
            p.Add(Keybinds.KeyName(Key));
            return string.Join(" + ", p);
        }
    }

    public static Binding Parse(string combo, string command)
    {
        var b = new Binding { Command = command.Trim() };
        foreach (var part in combo.Split('+').Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length > 0))
        {
            if (part == "win" || part == "lwin" || part == "rwin") b.Win = true;
            else if (part == "ctrl" || part == "control" || part == "lctrl" || part == "rctrl") b.Ctrl = true;
            else if (part == "alt" || part == "lalt" || part == "ralt" || part == "menu") b.Alt = true;
            else if (part == "shift" || part == "lshift" || part == "rshift") b.Shift = true;
            else b.Key = part;
        }
        return b;
    }
}

static class Keybinds
{
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);

    // GlazeWM's key names
    public static readonly string[] Keys =
    {
        "a","b","c","d","e","f","g","h","i","j","k","l","m","n","o","p","q","r","s","t","u","v","w","x","y","z",
        "1","2","3","4","5","6","7","8","9","0",
        "enter","space","tab","escape","back","delete","insert","home","end","page_up","page_down",
        "left","right","up","down",
        "f1","f2","f3","f4","f5","f6","f7","f8","f9","f10","f11","f12",
        "oem_minus","oem_plus","oem_comma","oem_period","oem_semicolon","oem_question","oem_tilde","oem_open_brackets",
        "oem_pipe","oem_close_brackets","oem_quotes","oem_102",
        "print_screen","volume_up","volume_down","volume_mute","media_play_pause","media_next_track","media_prev_track",
        "numpad0","numpad1","numpad2","numpad3","numpad4","numpad5","numpad6","numpad7","numpad8","numpad9"
    };

    static readonly Dictionary<string, uint> OemVk = new Dictionary<string, uint>
    {
        { "oem_semicolon", 0xBA }, { "oem_plus", 0xBB }, { "oem_comma", 0xBC }, { "oem_minus", 0xBD }, { "oem_period", 0xBE },
        { "oem_question", 0xBF }, { "oem_tilde", 0xC0 }, { "oem_open_brackets", 0xDB }, { "oem_pipe", 0xDC },
        { "oem_close_brackets", 0xDD }, { "oem_quotes", 0xDE }, { "oem_102", 0xE2 }
    };

    // the virtual key code of a GlazeWM key name (letters, digits, the OEM keys); 0 for the others
    public static int Vk(string k)
    {
        uint vk;
        if (OemVk.TryGetValue(k, out vk)) return (int)vk;
        if (k.Length == 1 && char.IsLetterOrDigit(k[0])) return char.ToUpperInvariant(k[0]);
        return 0;
    }

    // the key's label on this keyboard (German layout: oem_plus is "+", oem_tilde is "Oe", ...)
    public static string KeyName(string k)
    {
        uint vk;
        if (OemVk.TryGetValue(k, out vk))
        {
            uint ch = MapVirtualKey(vk, 2 /* MAPVK_VK_TO_CHAR */) & 0xFFFF;
            if (ch >= 32) return ((char)ch).ToString();
        }
        switch (k)
        {
            case "enter": return "Enter";
            case "back": return "Backspace";
            case "page_up": return "PgUp";
            case "page_down": return "PgDn";
            case "escape": return "Esc";
            case "print_screen": return "Print";
            case "left": return "Left";
            case "right": return "Right";
            case "up": return "Up";
            case "down": return "Down";
        }
        if (k.Length == 0) return "?";
        if (k.Length == 1) return k.ToUpperInvariant();
        return char.ToUpperInvariant(k[0]) + k.Substring(1).Replace('_', ' ');
    }

    // action catalog: group, name, command
    public class Action { public string Group, Name, Command; }
    static List<Action> catalog;

    const string Settings = "shell-exec %LOCALAPPDATA%\\MadomakaseHelper\\MadomakaseSettings.exe";
    const string Helper = "shell-exec %LOCALAPPDATA%\\MadomakaseHelper\\MadomakaseHelper.exe";
    const string Browser = "shell-exec --hide-window pwsh -NoProfile -ExecutionPolicy Bypass -File \"%LOCALAPPDATA%\\MadomakaseHelper\\Open-DefaultBrowser.ps1\"";

    public static List<Action> Catalog
    {
        get
        {
            if (catalog != null) return catalog;
            var c = new List<Action>();
            Action<string, string, string> add = (g, n, cmd) => c.Add(new Action { Group = g, Name = n, Command = cmd });
            add("Apps", "Launcher", Helper + " --launcher");
            add("Apps", "Terminal", Helper + " --terminal");
            add("Apps", "Windows Terminal", "shell-exec wt");
            add("Apps", "Web browser", Browser);
            add("Apps", "Web browser (private window)", Browser + " -Private");
            add("Apps", "File explorer", "shell-exec explorer");
            add("Apps", "Notepad", "shell-exec explorer %WINDIR%\\notepad.exe");
            add("Madomakase", "Settings", Settings);
            add("Madomakase", "Sound panel", Settings + " --panel audio");
            add("Madomakase", "Network panel", Settings + " --panel network");
            add("Madomakase", "Keybindings", Settings + " --page keybindings");
            add("Madomakase", "Power menu", Settings + " --panel power");
            add("Madomakase", "Shortcut sheet", Settings + " --keys");
            add("Madomakase", "Ask AI (the bar's AI popup)", Helper + " --ai popup");
            add("Madomakase", "Remote PCs (the bar's popup)", Helper + " --remote popup");
            add("Madomakase", "Screenshot", Helper + " --screenshot");
            add("Madomakase", "Caffeine on / off (the PC stays awake)", Helper + " --caffeine toggle");
            add("Madomakase", "All microphones off / on", Helper + " --mic toggle");
            add("Layout", "Next layout", Helper + " --next-layout");
            add("Madomakase", "Windows taskbar hidden / shown", Helper + " --toggle-taskbar");
            add("Window", "One window large, inside the gaps", Helper + " --single");
            add("Madomakase", "Theme picker", "shell-exec %LOCALAPPDATA%\\MadomakaseTheme\\MadomakaseThemes.exe");
            add("Madomakase", "Next wallpaper", "shell-exec --hide-window pwsh -NoProfile -ExecutionPolicy Bypass -File \"%LOCALAPPDATA%\\MadomakaseTheme\\Set-MadomakaseTheme.ps1\" -NextBackground");
            add("Window", "See-through on / off: this window", Helper + " --toggle-see-through window");
            add("Window", "See-through on / off: this workspace", Helper + " --toggle-see-through workspace");
            add("Window", "Close window", "close");
            add("Window", "Minimize window", "toggle-minimized");
            add("Window", "Toggle floating", "toggle-floating --centered");
            add("Workspace", "Tiling on / off for this workspace", Helper + " --toggle-workspace-tiling");
            add("Workspace", "Tiling on / off everywhere", Helper + " --toggle-tiling");
            add("Window", "Back into the tiling", "set-tiling");
            add("Window", "Toggle maximize", "toggle-fullscreen --maximized");
            add("Window", "Toggle fullscreen", "toggle-fullscreen --maximized=false");
            add("Window", "Toggle tiling direction", "toggle-tiling-direction");
            add("Window", "Cycle tiled / floating focus", "wm-cycle-focus");
            add("Window", "Resize mode (arrows, Enter to leave)", "wm-enable-binding-mode --name resize");
            foreach (var d in new[] { "left", "right", "up", "down" })
            {
                add("Focus", "Focus " + d, "focus --direction " + d);
                add("Move", "Move window " + d, "move --direction " + d);
                add("Monitor", "Move workspace to the monitor " + d, "move-workspace --direction " + d);
            }
            add("Resize", "Wider", "resize --width +3%");
            add("Resize", "Narrower", "resize --width -3%");
            add("Resize", "Taller", "resize --height +3%");
            add("Resize", "Shorter", "resize --height -3%");
            for (int i = 1; i <= 10; i++)
            {
                add("Workspace", "Go to workspace " + i, Helper + " --workspace " + i);
                add("Workspace", "Move window to workspace " + i, Helper + " --follow-to-workspace " + i);
                add("Workspace", "Send window to workspace " + i + " (stay)", Helper + " --move-to-workspace " + i);
            }
            add("Workspace", "Next workspace", Helper + " --workspace next-active");
            add("Workspace", "Previous workspace", Helper + " --workspace previous-active");
            add("Workspace", "Next workspace (also empty)", Helper + " --workspace next");
            add("Workspace", "Previous workspace (also empty)", Helper + " --workspace previous");
            add("Workspace", "Last used workspace", "focus --recent-workspace");
            add("Monitor", "Next monitor", Helper + " --monitor next");
            add("Monitor", "Previous monitor", Helper + " --monitor previous");
            add("Monitor", "Move window to next monitor", Helper + " --move-monitor next");
            add("Monitor", "Move window to previous monitor", Helper + " --move-monitor previous");
            add("GlazeWM", "Reload configuration", "wm-reload-config");
            add("GlazeWM", "Pause / resume tiling", "wm-toggle-pause");
            add("GlazeWM", "Redraw all windows", "wm-redraw");
            add("GlazeWM", "Quit GlazeWM", "wm-exit");
            foreach (var t in Own.All().Where(x => x.Kind == "tool" && x.Wrong.Count == 0)) add("My tools", t.Title, Own.ToolCommand(t.Id));
            catalog = c;
            return c;
        }
    }
    public static void Again() { catalog = null; }                           // tools of the user's own were made meanwhile

    static string Norm(string s) { return Regex.Replace(s.Trim(), @"\s+", " "); }

    public static string Describe(string command)
    {
        var a = Catalog.FirstOrDefault(x => Norm(x.Command) == Norm(command));
        if (a != null) return a.Name;
        var m = Regex.Match(command, "^shell-exec\\s+(?:--hide-window\\s+)?\"?([^\"]+?)\"?(\\s+-.*)?$");
        if (m.Success) return "Open " + Path.GetFileNameWithoutExtension(m.Groups[1].Value.Trim());
        return command;
    }

    // ---- config.yaml: the top-level "keybindings:" list
    //   - commands: ["focus --workspace 1"]
    //     bindings: ["lwin+1"]
    // The lists are JSON-compatible YAML flow sequences of double-quoted strings.
    class Entry { public int CommandsLine, BindingsLine; public List<string> Commands, Combos; }
    static List<string> lines = new List<string>();
    static List<Entry> entries = new List<Entry>();
    static int sectionEnd;          // first line after the keybindings section
    static readonly Regex commandsLine = new Regex(@"^(\s*)-\s*commands:\s*(\[.*\])\s*$");
    static readonly Regex bindingsLine = new Regex(@"^(\s*)bindings:\s*(\[.*\])\s*$");

    static List<string> ParseList(string flow)
    {
        try { return Json.List(Json.Parse(flow)).Select(o => o as string).Where(s => s != null).ToList(); }
        catch { return null; }
    }

    static string FlowList(IEnumerable<string> items)
    {
        return "[" + string.Join(", ", items.Select(s => Json.Write(s))) + "]";
    }

    public static List<Binding> Load()
    {
        string path = HelperSettings.GlazeConfig;
        lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
        entries = new List<Entry>();
        var result = new List<Binding>();
        int start = lines.FindIndex(l => Regex.IsMatch(l, @"^keybindings:\s*(#.*)?$"));
        if (start < 0) { sectionEnd = lines.Count; return result; }
        int i = start + 1;
        while (i < lines.Count && (lines[i].Length == 0 || char.IsWhiteSpace(lines[i][0]) || lines[i].StartsWith("#"))) i++;
        sectionEnd = i;
        for (int k = start + 1; k < sectionEnd; k++)
        {
            var cm = commandsLine.Match(lines[k]);
            if (!cm.Success) continue;
            int b = k + 1;
            while (b < sectionEnd && lines[b].Trim().Length == 0) b++;
            var bm = b < sectionEnd ? bindingsLine.Match(lines[b]) : Match.Empty;
            if (!bm.Success) continue;
            var commands = ParseList(cm.Groups[2].Value);
            var combos = ParseList(bm.Groups[2].Value);
            if (commands == null || combos == null) continue;
            var e = new Entry { CommandsLine = k, BindingsLine = b, Commands = commands, Combos = combos };
            entries.Add(e);
            foreach (var combo in combos)
            {
                var binding = Binding.Parse(combo, string.Join(" ; ", commands));
                binding.Entry = entries.Count - 1;
                result.Add(binding);
            }
        }
        return result;
    }

    static List<string> SplitCommands(string command)
    {
        return command.Split(new[] { " ; " }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
    }

    // Writes all bindings back: each entry keeps the combos still bound to its commands (an entry left
    // without any is removed), new and changed ones are added at the end of the keybindings section.
    public static void Save(List<Binding> bindings)
    {
        string path = HelperSettings.GlazeConfig;
        string bak = path + ".bak";
        if (File.Exists(path) && !File.Exists(bak)) File.Copy(path, bak);
        var output = new List<string>(lines);
        var drop = new HashSet<int>();
        var added = new List<Binding>();
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            string commands = string.Join(" ; ", e.Commands);
            var mine = bindings.Where(b => b.Entry == i && b.Command == commands).Select(b => b.Combo).Distinct().ToList();
            if (mine.Count == 0) { drop.Add(e.CommandsLine); drop.Add(e.BindingsLine); continue; }
            var indent = bindingsLine.Match(lines[e.BindingsLine]).Groups[1].Value;
            output[e.BindingsLine] = indent + "bindings: " + FlowList(mine);
        }
        added.AddRange(bindings.Where(b => b.Entry < 0 || b.Entry >= entries.Count || b.Command != string.Join(" ; ", entries[b.Entry].Commands)));
        var block = new List<string>();
        if (added.Count > 0)
        {
            const string header = "  # --- Added in Madomakase Settings ------------------------------------------------------";
            if (!lines.Any(l => l.Trim() == header.Trim())) { block.Add(""); block.Add(header); }
            foreach (var b in added)
            {
                block.Add("  - commands: " + FlowList(SplitCommands(b.Command)));
                block.Add("    bindings: " + FlowList(new[] { b.Combo }));
            }
        }
        int end = sectionEnd;
        while (end > 0 && end <= output.Count && output[end - 1].Trim().Length == 0) end--;      // before trailing blank lines
        if (lines.FindIndex(l => Regex.IsMatch(l, @"^keybindings:")) < 0) { block.Insert(0, "keybindings:"); end = output.Count; }
        output.InsertRange(end, block);
        var final = new List<string>();
        for (int i = 0; i < output.Count; i++)
        {
            // indexes before the insertion point are unchanged; drop the removed entries
            if (i < end && drop.Contains(i)) continue;
            final.Add(output[i]);
        }
        File.WriteAllText(path, string.Join("\n", final) + "\n", new UTF8Encoding(false));
    }
}

class KeybindingsPage : Page
{
    List<Binding> all = new List<Binding>(), shown = new List<Binding>();
    ItemList list;
    Input search;
    public KeybindingsPage() : base("keybindings", "Keybindings", "Enter or double-click to change, Del to remove. GlazeWM reloads by itself.") { }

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
                Theme.Text(g, Keybinds.Describe(b.Command), f, new Rectangle(r.Left + Theme.Px(270), r.Top, r.Width - Theme.Px(280), r.Height), sel ? Theme.Bright : Theme.Fg, TextFormatFlags.VerticalCenter);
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

    public override Control FirstFocus { get { return search == null ? null : search.Box; } }

    void Reload()
    {
        try { all = Keybinds.Load(); } catch (Exception e) { Fail("Could not read config.yaml: " + e.Message); all = new List<Binding>(); }
        Filter();
    }

    void Filter()
    {
        string q = search.Text.Trim().ToLowerInvariant();
        shown = all.Where(b => q.Length == 0 || b.Pretty.ToLowerInvariant().Contains(q) || Keybinds.Describe(b.Command).ToLowerInvariant().Contains(q) || b.Command.ToLowerInvariant().Contains(q)).ToList();
        list.Reset(shown.Count);
    }

    void Commit(string message)
    {
        try
        {
            Keybinds.Save(all);
            Sys.Glaze("wm-reload-config");
            Reload();
            Say(message);
        }
        catch (Exception e) { Fail("Could not save config.yaml: " + e.Message); }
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
        try { File.Copy(bak, HelperSettings.GlazeConfig, true); Sys.Glaze("wm-reload-config"); Reload(); Say("Shortcuts restored to how they were before the first change"); }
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
        Size = new Size(Theme.Px(640), Theme.Px(300));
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
        groups.Add(Program); groups.Add(Custom);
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
            if (clash != null) msg = b.Pretty + " is already used for \"" + Keybinds.Describe(clash.Command) + "\". Saving replaces it.";
        }
        if (b.Command.Length == 0) msg = "Choose an action or type a command.";
        warning.Set(msg, msg.Contains("replaces") ? Theme.Accent : Theme.Red);
        return b.Command.Length > 0 && (b.Win || b.Ctrl || b.Alt);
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
        var mixer = new Btn("Volume mixer", false); mixer.Pressed += delegate { Sys.Open("ms-settings:apps-volume"); };
        var sound = new Btn("Sound settings", false); sound.Pressed += delegate { Sys.Open("ms-settings:sound"); };
        Body.Add(new ButtonBar(mixer, sound), 0);

        poll = new System.Windows.Forms.Timer { Interval = 400 };
        poll.Tick += delegate { Refresh(false); };
        Refresh(true);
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
    class ThemeItem { public string Slug, Title; public bool Light; public List<Color> Colors = new List<Color>(); }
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
                var t = new ThemeItem { Slug = kv.Key, Title = (Json.Get(kv.Value, "title") as string) ?? kv.Key, Light = Json.Bool(Json.Get(kv.Value, "light"), false) };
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
        // web browsers follow the theme too (settings.json "browser_theme", default on; Set-MadomakaseTheme.ps1 reads it)
        var browsers = new Toggle { Checked = HelperSettings.Flag(HelperSettings.Load(), "browser_theme", true) };
        browsers.Changed += on => SetBrowserTheme(on);
        var browserRow = new Row("Theme web browsers", "Chrome, Brave, Chromium, Helium (asks for admin rights once) and Firefox, LibreWolf, Zen, Floorp, Waterfox", browsers) { Dock = DockStyle.Top };
        font = new Picker(Theme.Px(220)) { Value = Fonts.Ui, Options = Fonts.All().Select(f => new Option { Id = f.Family, Name = f.Name,
            Hint = Fonts.Installed(f.Family) ? Lang.X("Installed") : string.Format(Lang.X("Is fetched from GitHub, {0} MB"), f.Mb) }).ToList() };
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
                var f = Fonts.Known.FirstOrDefault(x => x.Family == family);
                bool fresh = f != null && !Fonts.Installed(family), later = fresh && TerminalFont.MustWait;
                if (fresh) Fonts.Fetch(f, p => { if (p % 5 == 0) say(string.Format(Lang.X("Fetching {0}: {1} %"), f.Name, p)); });
                say("Setting the font...");
                var s = HelperSettings.Load();
                if (family == Fonts.Standard) s.Remove(Fonts.Key); else s[Fonts.Key] = family;
                s.Remove(TerminalFont.Key);
                if (later) TerminalFont.Later(s, family, true);       // a Terminal that runs does not know it yet
                HelperSettings.Save(s);
                Terminals.Write();
                Sys.RestartBar();
                Sys.Run("pwsh", "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(Sys.ThemeDir, "Set-MadomakaseTheme.ps1") + "\" -Reapply -NoWallpaper -Font \"" + family + "\"" + (later ? " -NoTerminalFont" : ""));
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

    static void RunTheme(string args)
    {
        string script = Path.Combine(Sys.ThemeDir, "Set-MadomakaseTheme.ps1");
        ThreadPool.QueueUserWorkItem(delegate { Sys.Run("pwsh", "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\" " + args); });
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

        Body.Add(new Heading("GlazeWM", null), 0);
        AddAction("Reload configuration", "Re-read config.yaml (Win+Ctrl+Shift+R)", "Reload", delegate { Sys.Glaze("wm-reload-config"); Say("GlazeWM configuration reloaded"); });
        AddAction("Pause / resume tiling", "Stop or start arranging windows and the shortcuts (Win+Ctrl+Shift+P)", "Toggle", delegate { Sys.Glaze("wm-toggle-pause"); Say("Tiling paused / resumed"); });
        AddAction("Redraw", "Put every window back into place (Win+Ctrl+Shift+O)", "Redraw", delegate { Sys.Glaze("wm-redraw"); Say("Redrawn"); });

        Body.Add(new Heading("Restart", null), 0);
        AddAction("Bar (YASB)", "On every monitor", "Restart", delegate { ThreadPool.QueueUserWorkItem(delegate { Sys.RestartBar(); }); Say("Bar restarted"); });
        AddAction("MadomakaseHelper", "Square corners, windows open at the cursor, games, Windows key", "Restart", RestartHelper);

        Body.Add(new Heading("PowerShell", null), 0);
        AddAction("PowerShell profile", "Chris Titus Tech's, with zoxide and oh-my-posh; PowerShell 7 becomes the Terminal's default. Yours is kept as a copy", "Set up", delegate { ShellProfile(false); });
        if (File.Exists(Path.Combine(Sys.HelperDir, "shell-profile.json"))) AddAction("The profile from before", "Takes the setup above back", "Restore", delegate { ShellProfile(true); });

        Body.Add(new Heading("Gaming", null), 0);
        AddAction("Virtualization", "Hypervisor off for games, on for WSL2 / Docker (admin, takes a reboot)", "Open", OpenVirtToggle);

        Body.Add(new Heading("Files", null), 0);
        AddAction("config.yaml", "GlazeWM: keys, gaps, window rules", "Edit", delegate { Process.Start("notepad.exe", "\"" + HelperSettings.GlazeConfig + "\""); });
        AddAction("Bar folder", HelperSettings.BarDir, "Open", delegate { Sys.Open(HelperSettings.BarDir); });
        if (File.Exists(ErrorLog.DetailsPath)) AddAction("Helper log", "What MadomakaseHelper does, written when it is started with --log. It holds titles of windows", "Open", delegate { Sys.Open(ErrorLog.DetailsPath); });
    }

    bool busy;

    void ShellProfile(bool restore)
    {
        if (busy) return;
        busy = true;
        Say(restore ? "One moment..." : "Setting up PowerShell, this can take a few minutes...");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = null;
            try
            {
                var start = new ProcessStartInfo("pwsh", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + Path.Combine(Sys.HelperDir, "Set-ShellProfile.ps1") + "\"" + (restore ? " -Restore" : ""))
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                using (var p = Process.Start(start))
                {
                    string said = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    if (p.ExitCode != 0) error = Regex.Replace(said, @"\x1b\[[0-9;]*m", "").Trim().Split('\n').Select(l => l.Trim(' ', '|', '\r')).LastOrDefault(l => l != "") ?? "PowerShell: " + p.ExitCode;
                }
            }
            catch (Exception e) { error = e.Message; }
            busy = false;
            try { BeginInvoke((System.Action)delegate { if (error != null) Fail(error); else Say(restore ? "The profile from before is back" : "PowerShell is set up: open a new terminal"); }); } catch { }
        });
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

    void OpenVirtToggle()
    {
        // VirtToggle asks for admin rights itself (UAC); a cancelled prompt just closes it
        try { Process.Start(new ProcessStartInfo(Path.Combine(Sys.HelperDir, "VirtToggle.exe")) { UseShellExecute = true }); }
        catch (Exception e) { Fail(e.Message); }
    }

    // the arguments GlazeWM starts the helper with (startup_commands in config.yaml)
    static string HelperArgs()
    {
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
// Which services the bar's AI widget offers (Ai.cs): switched on or off one by one, the default, models and the folder
// for the command line tools.
class AiPage : Page
{
    Ai.Found found;
    Dictionary<string, List<AiModels.Model>> models;

    public AiPage() : base("ai", "AI", "Which AI services the bar's popup (Win+A) offers, and which model answers there.") { }

    protected override void Build()
    {
        Body.Add(new Note("Looking for the apps, tools and models on this PC...", 1), 0);
        ThreadPool.QueueUserWorkItem(delegate
        {
            var f = Ai.Look();
            var m = Ai.All.Where(p => p.Kind == "cli" && f.Has(p)).ToDictionary(p => p.Id, p => AiModels.Of(p, f.Where(p)));
            try { BeginInvoke((Action)delegate { found = f; models = m; Render(); }); } catch { }
        });
    }

    void Change(Action<Dictionary<string, object>> change, string message)
    {
        try { var s = HelperSettings.Load(); change(s); HelperSettings.Save(s); Say(message); } catch (Exception e) { Fail(e.Message); }
    }

    // the controls stay usable while the page is built anew: the same place, not the top
    void Again() { int at = Body.Offset; Render(); Body.Offset = at; }

    static List<Option> Named(IEnumerable<Ai.Provider> list) { return list.Select(p => new Option { Id = p.Id, Name = p.Name, Hint = p.Hint }).ToList(); }

    // terminal: the model for the tool in a terminal, on its own from the one for answers in the popup
    Picker ModelPicker(Ai.Provider p, Dictionary<string, object> s, int width, bool terminal)
    {
        List<AiModels.Model> list;
        if (models == null || !models.TryGetValue(p.Id, out list)) list = new List<AiModels.Model>();
        var pick = new Picker(Theme.Px(width)) { Other = p.Id != "sbx", Options = list.Select(m => new Option { Id = m.Id, Name = m.Name, Hint = m.Hint }).ToList() };
        pick.Value = p.Id == "sbx" ? Ai.SandboxAgent(s) : Ai.Model(s, p, terminal);
        pick.Changed += id =>
        {
            if (!Ai.ModelOk(id)) { Fail("A model name has letters, digits and . _ : - / only"); Again(); return; }
            Change(x => Ai.SetModel(x, p.Id, id, terminal), p.Name + ": " + (id == "" ? "its own model" : id));
            Again();
        };
        return pick;
    }

    Chooser EffortChooser(Ai.Provider p, Dictionary<string, object> s, int width, bool terminal)
    {
        var all = AiModels.Efforts(p);
        var c = new Chooser { Options = all.Select(e => e == "" ? "default" : e).ToArray(), Width = Theme.Px(width) };
        c.Index = Math.Max(0, Array.IndexOf(all, Ai.Effort(s, p, terminal)));
        c.Changed += i => Change(x => Ai.SetEffort(x, p.Id, all[i], terminal), p.Name + ": thinking " + c.Options[i]);
        return c;
    }

    void Render()
    {
        Body.SuspendLayout();
        Body.Clear();
        var s = HelperSettings.Load();
        bool off = Ai.Off;
        var all = new Toggle { Checked = off };
        // the menu on the left changes with it: the window opens anew
        all.Changed += v =>
        {
            try { Ai.SetOff(v); BarConfig.Write(); } catch (Exception e) { Fail(e.Message); return; }
            var form = FindForm();
            form.FormClosed += delegate { Program.Next = new ProcessStartInfo(Application.ExecutablePath, "--page ai") { UseShellExecute = false }; };
            form.Close();
        };
        Body.Add(new Row("Disable all AI features", off ? "No AI on this desktop. Win+A opens Windows' quick settings" : "No AI popup, no Make your own, nothing about AI elsewhere", all), 0);
        if (off) { Body.ResumeLayout(); Body.Restack(); return; }
        Body.Space(8);
        var on = Ai.All.Where(p => Ai.Enabled(s, p, found) && found.Has(p)).ToList();

        // ---- answers in the popup itself: the tools that have a non-interactive mode
        Body.Add(new Heading("Answers in the popup", "Type a question, press Enter: the answer appears right there, with your own account"), 0);
        var answering = on.Where(p => p.Answers).ToList();
        var who = answering.FirstOrDefault(p => p.Id == Ai.Answerer(s)) ?? answering.FirstOrDefault();
        if (who == null) Body.Add(new Row("No tool for that yet", "Install Claude Code, Codex, Gemini CLI or Ollama, or switch one on below. Until then Enter opens the service under it"), 0);
        else
        {
            var tool = new Picker(Theme.Px(240)) { Options = Named(answering), Value = who.Id };
            tool.Changed += id => { Change(x => Ai.SetAnswerer(x, id), "Answers in the popup: " + Ai.Find(id).Name); Again(); };
            Body.Add(new Row("Provider", "Who answers. In the popup Ctrl+Tab switches for one question", tool), 0);
            Body.Add(new Row("Model", "Pick one or type its name. Ctrl+M changes it in the popup", ModelPicker(who, s, 240, false)), 0);
            if (AiModels.Efforts(who).Length > 0) Body.Add(new Row("Thinking", "More takes longer and uses more of your plan", EffortChooser(who, s, 240, false)), 0);
            var rules = new Input(Theme.Px(420), false) { Text = Ai.Instructions(s) };
            rules.Box.MaxLength = 1000;
            rules.Box.Leave += delegate { string t = rules.Text.Trim(); if (t != Ai.Instructions(HelperSettings.Load())) Change(x => Ai.SetInstructions(x, t), t == "" ? "No instructions" : "Instructions saved"); };
            Body.Add(new Row("Instructions", "For every answer, e.g. Keep it short", rules), 0);
            var store = new Toggle { Checked = AiHistory.Keep(s) };
            store.Changed += now => Change(x => AiHistory.SetKeep(x, now), now ? "Conversations are kept" : "New conversations are not kept");
            bool sure = false;
            var wipe = new Btn("Delete all", false) { Width = Theme.Px(110), Enabled = AiHistory.Count > 0 };
            wipe.Pressed += delegate
            {
                if (!sure) { sure = true; wipe.Text = "Really?"; wipe.Invalidate(); return; }
                string current = null;
                try { current = Json.Get(Json.ReadFile(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "ai-answer.json")), "id") as string; } catch { }
                AiHistory.DeleteAll(current);
                wipe.Text = "Delete all"; wipe.Enabled = sure = false; wipe.Invalidate();
                Say("The earlier conversations are deleted");
            };
            Body.Add(new Row("Keep conversations", "The newest 200, on this PC only. In the popup: Ctrl+H", wipe, store), 0);
        }

        // ---- opening a service
        Body.Space(8);
        Body.Add(new Heading("Opening a service", "Ctrl+Enter in the popup, or a right-click on the icon. Tools open in a terminal"), 0);
        var standard = new Picker(Theme.Px(240)) { Options = Named(on), Value = on.Any(p => p.Id == Ai.Default(s)) ? Ai.Default(s) : on.Count > 0 ? on[0].Id : "", Enabled = on.Count > 0 };
        standard.Changed += id => { Change(x => Ai.SetDefault(x, id), "Ctrl+Enter opens " + Ai.Find(id).Name); Again(); };
        Body.Add(new Row("Service", null, standard), 0);
        var opens = on.FirstOrDefault(p => p.Id == standard.Value);
        if (opens != null && opens.Kind == "cli")
        {
            Body.Add(new Row(opens.Id == "sbx" ? "Agent" : "Model in the terminal", "On its own: the one for answers in the popup is above", ModelPicker(opens, s, 240, true)), 0);
            if (AiModels.Efforts(opens).Length > 0) Body.Add(new Row("Thinking in the terminal", null, EffortChooser(opens, s, 240, true)), 0);
        }
        var ask = new Toggle { Checked = Ai.AskFolder(s) };
        ask.Changed += v => { Change(x => Ai.SetAskFolder(x, v), v ? "The folder is asked for each time" : "Command line tools start in the folder below"); };
        Body.Add(new Row("Ask for the folder", "Each time a command line tool starts in a terminal", ask), 0);
        var folder = new Input(Theme.Px(320), false) { Text = Ai.Folder(s) };
        var choose = new Btn("Choose", false) { Width = Theme.Px(90) };
        Action keep = delegate
        {
            string f = folder.Text.Trim();
            if (Directory.Exists(f)) Change(x => Ai.SetFolder(x, f), "Command line tools start in " + f); else Fail("There is no folder " + f);
        };
        folder.Box.Leave += delegate { if (folder.Text.Trim() != Ai.Folder(HelperSettings.Load())) keep(); };
        choose.Pressed += delegate
        {
            using (var d = new FolderBrowserDialog { SelectedPath = folder.Text, Description = "Where the command line tools start" })
                if (d.ShowDialog(FindForm()) == DialogResult.OK) { folder.Text = d.SelectedPath; keep(); }
        };
        Body.Add(new Row("Folder", "The last one, or where they start when nothing is asked", folder, choose), 0);

        foreach (var kind in new[] { new { K = "cli", T = "Command line tools" }, new { K = "web", T = "On the web" }, new { K = "app", T = "Apps" } })
        {
            Body.Space(8);
            Body.Add(new Heading(kind.T, kind.K == "web" ? "In the default browser, with the question in the page where the site takes it" : kind.K == "app" ? "The question goes to the clipboard"
                : "Thinking and model when they open in a terminal. For answers in the popup: at the top"), 0);
            foreach (var p in Ai.All.Where(x => x.Kind == kind.K).OrderBy(x => found.Has(x) ? 0 : 1))
            {
                var provider = p;
                bool there = found.Has(p);
                var t = new Toggle { Checked = Ai.Enabled(s, p, found) && there, Enabled = there };
                t.Changed += v => { Change(x => Ai.SetEnabled(x, provider.Id, v), provider.Name + (v ? " on" : " off")); Again(); };
                string hint = there ? p.Hint : p.Kind == "app" ? "Not installed" : "Not found on this PC";
                var right = new List<Control>();
                if (p.Kind == "cli" && there) { if (AiModels.Efforts(p).Length > 0) right.Add(EffortChooser(p, s, 120, true)); right.Add(ModelPicker(p, s, 180, true)); }
                right.Add(t);
                Body.Add(new Row(p.Name, hint, right.ToArray()) { Enabled = there }, 0);
            }
        }
        Body.Space(16);
        Body.ResumeLayout();
        Body.Restack();
    }
}
// ---------------------------------------------------------------------- updates
// Updates.cs asks GitHub and fetches; the setup program of the new version does the rest, without questions.
class UpdatesPage : Page
{
    public UpdatesPage() : base("updates", "Updates", "New versions of madomakase, from its releases on GitHub, or a preview of the next one.") { }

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
            try { Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\"") { UseShellExecute = true }); Say("The installer is running"); } catch (Exception e) { Fail(e.Message); }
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
        Icon = SystemIcons.Application;
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int v = 1; DwmSetWindowAttribute(Handle, 33, ref v, 4);    // square corners
    }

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
        pages = guide ? Guide.Pages(Width - Theme.Px((newsOnly ? 0 : 210) + 30 + 24 + 14) - 2).Where(p => !newsOnly || p.Key == "news").ToList() : new List<Page> { new ThemesPage(), new WallpaperPage(), new BarPage(), new TrayPage(), new WindowsPage(), new WorkspacesPage(), new KeybindingsPage(), new TerminalPage(), new AiPage(), new SandboxPage(), new AudioPage(false), new NetworkPage(false), new NoticesPage(), new CalendarPage(), new OwnPage(), new SystemPage(), new HealthPage(), new UpdatesPage(), new FeedbackPage(), new WelcomePage() };
        if (!guide && Ai.Off) pages.RemoveAll(p => p is OwnPage || p is SandboxPage);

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
        nav.DrawItem = (g, i, r, sel) =>
        {
            using (var f = Theme.Font(14))
            {
                Theme.Text(g, pages[i].Title, f, new Rectangle(r.Left + Theme.Px(22), r.Top, r.Width - Theme.Px(30), r.Height), sel ? Theme.Bright : Theme.Fg, TextFormatFlags.VerticalCenter);
                // a line where another kind of settings begins
                if (!guide && (pages[i].Key == "bar" || pages[i].Key == "ai" || pages[i].Key == "own" || pages[i].Key == "system")) using (var p = new Pen(Theme.Line)) g.DrawLine(p, r.Left + Theme.Px(22), r.Top, r.Right - Theme.Px(14), r.Top);
                if (pages[i] is UpdatesPage && UpdatesPage.News) Theme.Text(g, "new", f, new Rectangle(r.Right - Theme.Px(60), r.Top, Theme.Px(44), r.Height), Theme.Accent, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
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

        KeyNav.ToMenu = () => { if (side.Visible) nav.Focus(); };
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
        FocusPage();
        if (row == null) return;
        var t = new System.Windows.Forms.Timer { Interval = 60 };                // some pages fill themselves a moment later
        int tries = 0;
        t.Tick += delegate
        {
            var r = pages[i].Content.Rows.FirstOrDefault(x => x.Text == row);
            if (r == null && ++tries < 50) return;
            t.Dispose();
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
        Finder.Know(p.Key, p.Content.Rows.Select(r => r.Text));
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Program.WM_COPYDATA)
        {
            string msg = Program.ReadCopyData(ref m);
            string key = msg.StartsWith("page ") ? msg.Substring(5).Trim() : "";
            int i = pages.FindIndex(p => p.Key == key || (key == "audio" && p.Key == "sound"));
            if (i >= 0) nav.Selected = i;
            if (i >= 0) ShowPage(pages[i]);
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            if (i >= 0) FocusPage();
            return;
        }
        base.WndProc(ref m);
    }

    // the keyboard into the shown page: its FirstFocus, else its first control
    void FocusPage()
    {
        if (current == null) return;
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

    // Keys: Up / Down / Enter / Right in the menu; Tab, Shift+Tab and the arrows in a page (see KeyNav); Esc back to
    // the menu, Esc in the menu closes; Ctrl+Tab / Ctrl+Shift+Tab next / previous page; Ctrl+1..9 a page.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (SearchKey(keyData)) return true;
        if (keyData == Keys.Escape && KeyNav.Handle(this, keyData)) return true;                          // lets go of a slider
        if (keyData == Keys.Escape)
        {
            if (InPage) nav.Focus(); else Close();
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
    class Item { public string Name, Hint; public bool On; public Func<bool> Do; }
    readonly List<Item> items = new List<Item>();
    readonly ItemList list;

    public PowerForm(bool atBar)
    {
        Text = Program.PowerTitle;
        TopMost = true; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        var screen = CursorScreen();
        Theme.S = ScaleFor(Cursor.Position);
        Add("Lock", "Programs keep running", true, PowerActions.Lock);
        Add("Sign off", "Closes all programs", true, PowerActions.SignOff);
        Add("Sleep", PowerActions.CanSleep ? "Continues where you left off" : "Not available on this PC", PowerActions.CanSleep, PowerActions.Sleep);
        Add("Hibernate", PowerActions.CanHibernate ? "Saved to disk, uses no power" : "Switched off in Windows (powercfg /h on)", PowerActions.CanHibernate, PowerActions.Hibernate);
        Add("Restart", null, true, PowerActions.Restart);
        Add("Shut down", null, true, PowerActions.PowerOff);

        Padding = new Padding(Theme.Px(10));
        list = new ItemList { Dock = DockStyle.Fill, RowHeight = Theme.Px(48), LeaveAtEdges = false };
        Size = new Size(Theme.Px(380), list.RowHeight * items.Count + Padding.Vertical);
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

    void Add(string name, string hint, bool on, Func<bool> action) { items.Add(new Item { Name = name, Hint = hint, On = on, Do = action }); }

    void Draw(Graphics g, int i, Rectangle r, bool selected)
    {
        var item = items[i];
        var text = new Rectangle(r.Left + Theme.Px(16), r.Top, r.Width - Theme.Px(28), r.Height);
        using (var f = Theme.Font(15)) Theme.Text(g, item.Name, f, text, !item.On ? Theme.Muted : selected ? Theme.Accent : Theme.Fg, TextFormatFlags.VerticalCenter);
        if (item.Hint != null)
            using (var f = Theme.Font(11)) Theme.Text(g, item.Hint, f, text, Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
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
