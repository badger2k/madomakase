// VoiceChange: a marked text, and what should become of it was said ("make this shorter"): the AI writes it anew, a window shows it, Enter puts it in place of the
// marked one, Esc leaves everything as it was. Voice.cs starts it as a process of its own (--voice change) and hands the text over in its standard input.
//
// What is marked may come from anybody, a web page or a mail, so it must not give orders: this AI has no tools at all, no files, no commands and no web (AiLaunch.Rewrite).
// Nothing of it is kept: not in the history of the AI widget, in no file. Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class VoiceChange
{
    public const int Most = 20000;                                                             // letters
    public const string Title = "Madomakase Change";

    public static void Open(string text, string wish, IntPtr window)
    {
        using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "MadomakaseHelper.exe"), "--voice change") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true }))
        {
            var b = new UTF8Encoding(false).GetBytes(Json.Write(new Dictionary<string, object> { { "text", text }, { "wish", wish }, { "window", window.ToInt64() } }));
            p.StandardInput.BaseStream.Write(b, 0, b.Length);
            p.StandardInput.Close();
        }
    }

    public static int Command()
    {
        string all;
        using (var r = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false))) all = r.ReadToEnd();
        var ask = Json.Parse(all);
        string text = Json.Get(ask, "text") as string ?? "", wish = Json.Get(ask, "wish") as string ?? "";
        if (text == "" || text.Length > Most || wish == "") return 2;
        Dialogs.OnSta(delegate { Application.EnableVisualStyles(); Application.Run(new Sheet(text, wish, new IntPtr((long)Json.Num(Json.Get(ask, "window"), 0)))); });
        return 0;
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    // a terminal: a new line that is pasted there runs what is before it, and what is marked cannot be replaced
    public static bool IsTerminal(IntPtr h)
    {
        var c = new StringBuilder(64);
        GetClassName(h, c, c.Capacity);
        if (c.ToString() == "CASCADIA_HOSTING_WINDOW_CLASS" || c.ToString() == "ConsoleWindowClass" || c.ToString() == "mintty") return true;
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        try { using (var p = Process.GetProcessById((int)pid)) return new[] { "alacritty", "wezterm-gui", "kitty", "putty", "hyper", "rio" }.Contains(p.ProcessName.ToLowerInvariant()); }
        catch (ArgumentException) { return false; } catch (InvalidOperationException) { return false; }
    }

    sealed class Sheet : Form
    {
        readonly IntPtr window;
        readonly Label head = new Label(), hint = new Label();
        readonly TextBox box = new TextBox();
        readonly bool copies;
        readonly Color line, accent;
        readonly string stop = @"Local\MadomakaseHelper.VoiceChange." + Process.GetCurrentProcess().Id;
        readonly EventWaitHandle end;
        readonly string lead = "";
        bool ready;

        public Sheet(string text, string wish, IntPtr window)
        {
            this.window = window;
            copies = !IsWindow(window) || IsTerminal(window);
            end = new EventWaitHandle(false, EventResetMode.ManualReset, stop);
            // the spaces and lines around it stay as they are
            lead = text.Substring(0, text.Length - text.TrimStart().Length);
            string tail = text.Substring(text.TrimEnd().Length);
            Color back, fore, dim, red;
            VoiceSettings.Colours(out back, out line, out fore, out dim, out accent, out red);
            Text = Title; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; TopMost = true; KeyPreview = true; BackColor = back;
            RECT r;
            var screen = IsWindow(window) && GetWindowRect(window, out r) ? Screen.FromRectangle(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)) : Screen.PrimaryScreen;
            float s = ScaleOf(screen);
            Func<double, int> px = v => (int)Math.Round(v * s);
            int width = Math.Min(px(680), screen.WorkingArea.Width - px(40)), rows = Math.Min(16, Math.Max(4, text.Length / 70 + text.Count(c => c == '\n') + 2)), height = px(96) + rows * px(20);
            Bounds = new Rectangle(screen.WorkingArea.Left + (screen.WorkingArea.Width - width) / 2, screen.WorkingArea.Top + (screen.WorkingArea.Height - height) / 2, width, height);
            Func<double, FontStyle, Font> face = (size, style) => new Font(Fonts.Ui, px(size), style, GraphicsUnit.Pixel);
            head.SetBounds(px(18), px(14), width - px(36), px(22)); head.Font = face(14, FontStyle.Bold); head.ForeColor = fore; head.AutoEllipsis = true; head.UseMnemonic = false; head.Text = wish;
            hint.SetBounds(px(18), height - px(32), width - px(36), px(20)); hint.Font = face(12, FontStyle.Regular); hint.ForeColor = dim; hint.UseMnemonic = false; hint.AutoEllipsis = true; hint.Text = Lang.X("The AI writes...") + "   " + Lang.X("Esc: leave it as it is");
            box.SetBounds(px(18), px(46), width - px(36), height - px(90)); box.Multiline = true; box.BorderStyle = BorderStyle.None; box.ScrollBars = ScrollBars.None; box.Font = face(13.5, FontStyle.Regular); box.BackColor = back; box.ForeColor = dim; box.ReadOnly = true; box.TabStop = false;
            box.Text = text.Trim().Replace("\r\n", "\n").Replace("\n", "\r\n");
            Controls.AddRange(new Control[] { head, box, hint });
            ThreadPool.QueueUserWorkItem(delegate
            {
                AiLaunch.Reply a = null;
                string wrong = "";
                try { a = AiLaunch.Rewrite(text.Trim(), wish, stop); } catch (Exception e) { wrong = e.GetType().Name; ErrorLog.Add("voice change", e); }
                if (end.WaitOne(0)) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (a == null || a.State != "done" || a.Text.Trim() == "") { head.Text = Lang.X("It did not work"); box.Text = a == null ? wrong : a.Text; hint.Text = Lang.X("Esc: leave it as it is"); return; }
                        string t = Bare(a.Text, text).Replace("\r\n", "\n");
                        box.Text = t.Replace("\n", "\r\n"); box.ForeColor = fore; box.ReadOnly = false; box.TabStop = true; box.Focus(); box.Select(box.TextLength, 0);
                        end_ = tail; ready = true;
                        if (TextRenderer.MeasureText(box.Text, box.Font, new Size(box.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height > box.Height) box.ScrollBars = ScrollBars.Vertical;
                        hint.Text = Lang.X(copies ? "Enter: copy it" : "Enter: put it in its place") + "   " + Lang.X("Esc: leave it as it is") + "   " + Lang.X("You can change it here, too");
                    });
                }
                catch (InvalidOperationException) { }
            });
        }
        string end_ = "";

        static float ScaleOf(Screen s) { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f; }

        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x8 | 0x80; return c; } }          // topmost, no taskbar button
        protected override void OnShown(EventArgs e) { base.OnShown(e); SetForegroundWindow(Handle); Activate(); }
        protected override void OnPaint(PaintEventArgs e) { using (var p = new Pen(accent, 2) { Alignment = System.Drawing.Drawing2D.PenAlignment.Inset }) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1); }
        protected override void OnFormClosed(FormClosedEventArgs e) { end.Set(); base.OnFormClosed(e); }

        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            if (k == Keys.Escape) { Close(); return true; }
            if (k == Keys.Enter && ready) { Use(); return true; }
            return base.ProcessCmdKey(ref m, k);
        }

        void Use()
        {
            string t = lead + box.Text.TrimEnd() + end_;
            Hide();
            if (copies) VoiceClip.Set(t);
            else
            {
                SetForegroundWindow(window);
                for (int i = 0; i < 40 && GetForegroundWindow() != window; i++) Thread.Sleep(25);
                if (GetForegroundWindow() == window && VoiceKeys.Ready() && !VoiceKeys.Higher(window)) { Thread.Sleep(60); VoiceClip.Paste(t.Replace("\r\n", "\n").Replace("\n", "\r\n")); }
                else { VoiceClip.Set(t); LayoutToast.Tell("In the clipboard: paste it with Ctrl+V", "The window is no longer in front"); }
            }
            Close();
        }
    }

    // only the text: some put it into quotation marks or a code block, whatever they were told
    public static string Bare(string answer, string before)
    {
        string t = answer.Replace("\r\n", "\n").Trim(), b = before.Trim();
        if (t.StartsWith("```", StringComparison.Ordinal) && t.EndsWith("```", StringComparison.Ordinal) && !b.StartsWith("```", StringComparison.Ordinal) && t.IndexOf('\n') > 0) t = t.Substring(t.IndexOf('\n') + 1, Math.Max(0, t.LastIndexOf("```", StringComparison.Ordinal) - t.IndexOf('\n') - 1)).Trim();
        if (t.Length > 2 && (t[0] == '"' && t[t.Length - 1] == '"' || t[0] == '\u201e' && (t[t.Length - 1] == '\u201c' || t[t.Length - 1] == '\u201d') || t[0] == '\u201c' && t[t.Length - 1] == '\u201d') && b.Length > 0 && b[0] != t[0] && t.IndexOf(t[0], 1) == (t[0] == '"' ? t.Length - 1 : -1)) t = t.Substring(1, t.Length - 2).Trim();
        return t;
    }
}
