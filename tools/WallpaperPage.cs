// WallpaperPage: Settings > Wallpaper. Previews of the pictures (Wallpaper.cs); a click or Enter puts one on the desktop, Del
// removes it. Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

// Previews are made once and kept as small files; making them happens on a thread of its own, the newest wish first.
static class Previews
{
    static readonly Dictionary<string, Image> made = new Dictionary<string, Image>();
    static readonly List<string> wanted = new List<string>();
    static bool working;
    public static event Action<string> Ready;
    static string Folder { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "previews"); } }

    public static Image Get(string file)
    {
        lock (made)
        {
            Image i;
            if (made.TryGetValue(file, out i)) return i;
            wanted.Remove(file); wanted.Add(file);
            if (!working) { working = true; ThreadPool.QueueUserWorkItem(delegate { Work(); }); }
            return null;
        }
    }

    static void Work()
    {
        while (true)
        {
            string file;
            lock (made) { if (wanted.Count == 0) { working = false; return; } file = wanted[wanted.Count - 1]; wanted.RemoveAt(wanted.Count - 1); }
            Image i = null;
            try { i = Make(file); } catch { }
            lock (made) made[file] = i;                                   // null: Windows cannot read it, its name is shown
            var r = Ready;
            if (r != null) r(file);
        }
    }

    static Image Make(string file)
    {
        var info = new FileInfo(file);
        string key;
        using (var sha = System.Security.Cryptography.SHA256.Create()) key = BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(file.ToLowerInvariant() + info.Length + info.LastWriteTimeUtc.Ticks))).Replace("-", "").Substring(0, 24);
        string small = Path.Combine(Folder, key + ".jpg");
        if (File.Exists(small)) return new Bitmap(new MemoryStream(File.ReadAllBytes(small)));
        const int w = 384, h = 216;
        var t = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (var s = File.OpenRead(file)) using (var full = Image.FromStream(s, false, false)) using (var g = Graphics.FromImage(t))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            float k = Math.Max(w / (float)full.Width, h / (float)full.Height);
            g.DrawImage(full, (w - full.Width * k) / 2, (h - full.Height * k) / 2, full.Width * k, full.Height * k);
        }
        Directory.CreateDirectory(Folder);
        t.Save(small, ImageFormat.Jpeg);
        return t;
    }
}

sealed class PictureGrid : Ctl
{
    List<string> files = new List<string>();
    int sel = -1, hot = -1;
    public string Now = "";                                                  // the one on the desktop
    public Dictionary<string, string> Tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);      // what to write on which
    public string Empty = "";
    public event Action<string> Chosen, Removed, SignIn;
    public PictureGrid()
    {
        Focusable(); Cursor = Cursors.Hand;
        Previews.Ready += Came;
        Disposed += delegate { Previews.Ready -= Came; };
    }
    void Came(string file) { try { if (IsHandleCreated && files.Contains(file)) BeginInvoke((Action)Invalidate); } catch { } }
    public string Selected { get { return sel >= 0 && sel < files.Count ? files[sel] : null; } }
    public List<string> Files
    {
        get { return files; }
        set { files = value; sel = files.FindIndex(f => string.Equals(f, Now, StringComparison.OrdinalIgnoreCase)); if (sel < 0 && files.Count > 0) sel = 0; Fit(); Invalidate(); }
    }
    int Gap { get { return Theme.Px(10); } }
    int Columns { get { return Math.Max(2, (Width + Gap) / (Theme.Px(230) + Gap)); } }
    int CellW { get { return (Width - Gap * (Columns - 1)) / Columns; } }
    int CellH { get { return CellW * 9 / 16; } }
    void Fit() { int rows = (files.Count + Columns - 1) / Columns, h = rows == 0 ? Theme.Px(40) : rows * (CellH + Gap); if (h != Height) Height = h; }
    protected override void OnResize(EventArgs e) { base.OnResize(e); Fit(); }
    Rectangle Cell(int i) { return new Rectangle(i % Columns * (CellW + Gap), i / Columns * (CellH + Gap), CellW, CellH); }
    int At(Point p) { for (int i = 0; i < files.Count; i++) if (Cell(i).Contains(p)) return i; return -1; }
    Rectangle CrossOf(int i) { var c = Cell(i); return new Rectangle(c.Right - Theme.Px(28), c.Top + Theme.Px(4), Theme.Px(24), Theme.Px(24)); }

    // left of the cross: this one for the sign-in screen
    const string SignInWord = "Sign-in screen";
    Rectangle SignInOf(int i) { using (var f = Theme.Font(11)) { int w = Theme.Measure(Lang.X(SignInWord), f).Width + Theme.Px(14); var x = CrossOf(i); return new Rectangle(x.Left - w - Theme.Px(4), x.Top, w, x.Height); } }

    void Reveal() { var s = Parent == null ? null : Parent.Parent as Stack; if (s != null && sel >= 0) { var c = Cell(sel); s.Show(Top + c.Top, Top + c.Bottom + Gap); } }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); int i = At(e.Location); if (i != hot) { hot = i; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { hot = -1; base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); Focus();
        int i = At(e.Location);
        if (i < 0 || e.Button != MouseButtons.Left) return;
        sel = i; Invalidate();
        if (CrossOf(i).Contains(e.Location)) { if (Removed != null) Removed(files[i]); }
        else if (SignInOf(i).Contains(e.Location)) { if (SignIn != null) SignIn(files[i]); }
        else if (Chosen != null) Chosen(files[i]);
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys key) { return ProcessOwn(ref msg, key) || base.ProcessCmdKey(ref msg, key); }
    protected override bool ProcessOwn(ref Message msg, Keys key)
    {
        if (key == Keys.Left && sel % Columns == 0) return false;              // to the menu
        int d = key == Keys.Left ? -1 : key == Keys.Right ? 1 : key == Keys.Up ? -Columns : key == Keys.Down ? Columns : 0;
        if ((key == Keys.PageUp || key == Keys.PageDown) && files.Count > 0)
        {
            var s = KeyNav.StackOf(this);
            int rows = s == null ? 2 : Math.Max(1, s.Height / (CellH + Gap) - 1);
            while (rows > 0 && (key == Keys.PageUp ? sel - rows * Columns < 0 : sel + rows * Columns >= files.Count)) rows--;
            d = (key == Keys.PageUp ? -rows : rows) * Columns;
        }
        if (d != 0 && files.Count > 0 && sel + d >= 0 && sel + d < files.Count) { sel += d; Reveal(); Invalidate(); return true; }
        if ((key == Keys.Enter || key == Keys.Space) && Selected != null) { if (Chosen != null) Chosen(Selected); return true; }
        if (key == Keys.Delete && Selected != null) { if (Removed != null) Removed(Selected); return true; }
        if (key == Keys.S && Selected != null) { if (SignIn != null) SignIn(Selected); return true; }
        return false;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        if (files.Count == 0) { using (var f = Theme.Font(13)) Theme.Text(g, Empty, f, ClientRectangle, Theme.Muted, TextFormatFlags.VerticalCenter); FocusRing(g, ClientRectangle); return; }
        for (int i = 0; i < files.Count; i++)
        {
            var c = Cell(i);
            if (!e.ClipRectangle.IntersectsWith(c)) continue;
            var p = Previews.Get(files[i]);
            using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, c);
            if (p != null) lock (p) g.DrawImage(p, c);
            else using (var f = Theme.Font(11)) Theme.Text(g, Path.GetFileNameWithoutExtension(files[i]), f, new Rectangle(c.X + Theme.Px(8), c.Y, c.Width - Theme.Px(16), c.Height), Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            string word;
            bool now = Tags.TryGetValue(files[i], out word);
            if (now) using (var f = Theme.Font(11))
            {
                var tag = new Rectangle(c.X + Theme.Px(6), c.Bottom - Theme.Px(26), Theme.Measure(Lang.X(word), f).Width + Theme.Px(14), Theme.Px(20));
                using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, tag);
                Theme.Text(g, word, f, tag, Theme.AccentText, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            }
            if (i == hot || i == sel && Focused)
            {
                var x = CrossOf(i);
                using (var b = new SolidBrush(Color.FromArgb(190, Theme.Bg))) g.FillRectangle(b, x);
                using (var f = Theme.Font(12)) Theme.Text(g, "\u2715", f, x, Theme.Fg, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
                x = SignInOf(i);
                using (var b = new SolidBrush(Color.FromArgb(190, Theme.Bg))) g.FillRectangle(b, x);
                using (var f = Theme.Font(11)) Theme.Text(g, SignInWord, f, x, Theme.Fg, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            }
            if (i == sel && Focused || now || i == hot) using (var pen = new Pen(i == sel && Focused ? Theme.Accent : now ? Theme.Accent : Theme.Sub, Theme.Px(i == sel && Focused ? 3 : 1))) { pen.Alignment = PenAlignment.Inset; g.DrawRectangle(pen, c.X, c.Y, c.Width - 1, c.Height - 1); }
        }
    }
}

sealed class WallpaperPage : Page
{
    PictureGrid grid;
    string shown;                                                            // which pictures are looked at: theme, mine, all
    string monitor;                                                          // the one a click is for; null: all
    List<string> monitors = new List<string>();
    static readonly int[] Times = { 5, 10, 15, 30, 60, 180, 360, 1440 };

    public WallpaperPage() : base("wallpaper", "Wallpaper", "The picture on the desktop: choose one, add your own, or let it change by itself.") { }

    protected override void Build() { shown = Wallpaper.From(HelperSettings.Load()); Render(); }
    public override void Shown() { if (grid != null) Look(); }               // another theme meanwhile?
    public override Control FirstFocus { get { return grid; } }

    void Change(string key, object value, string said) { try { Wallpaper.Set(key, value); Say(said); } catch (Exception e) { Fail(e.Message); } }

    static List<Option> Sources()
    {
        string t = Wallpaper.ThemeTitle;
        return new List<Option> { new Option { Id = "theme", Name = "This theme's" + (t == "" ? "" : " (" + t + ")") }, new Option { Id = "mine", Name = "My pictures" }, new Option { Id = "all", Name = "All" } };
    }

    void Render()
    {
        Body.SuspendLayout();
        Body.Clear();
        var s = HelperSettings.Load();
        var cycle = new Toggle { Checked = Wallpaper.Cycles(s) };
        cycle.Changed += on => { Change("cycle", on, on ? "The wallpaper changes by itself" : "The wallpaper stays"); Render(); };
        Body.Add(new Row("Change by itself", "Not while a game or a film fills the screen", cycle), 0);
        if (Wallpaper.Cycles(s))
        {
            int now = Wallpaper.Minutes(s);
            var every = new Picker(Theme.Px(200)) { Options = Times.Union(new[] { now }).OrderBy(x => x).Select(m => new Option { Id = m.ToString(), Name = Span(m) }).ToList(), Value = now.ToString() };
            every.Changed += id => Change("minutes", int.Parse(id), "Every " + Span(int.Parse(id)));
            var shuffle = new Toggle { Checked = Wallpaper.Shuffles(s) };
            shuffle.Changed += on => Change("shuffle", on, on ? "In any order" : "One after the other");
            Body.Add(new Row("Every", null, every), 0);
            Body.Add(new Row("In any order", null, shuffle), 0);
        }
        var fade = new Toggle { Checked = WallpaperFade.On(s) };
        fade.Changed += on => Change("fade", on ? null : (object)false, on ? "The pictures fade into each other" : "The picture changes at once");
        Body.Add(new Row("Smooth change", "The old picture fades into the new one", fade), 0);
        var from = new Picker(Theme.Px(280)) { Options = Sources(), Value = Wallpaper.From(s) };
        from.Changed += id => { Change("from", id == "theme" ? null : id, id == "mine" ? "Only yours: a new theme leaves the picture alone" : "Saved"); shown = id; Render(); };
        Body.Add(new Row("Use", "For the next wallpaper (Win+Ctrl+Space) and the change by itself", from), 0);

        monitors = Wallpaper.Monitors();
        bool each = Wallpaper.Each(s) && monitors.Count > 1;
        if (monitors.Count > 1)
        {
            var many = new Toggle { Checked = each };
            many.Changed += on =>
            {
                Change("each", on ? (object)true : null, on ? "Each monitor has its own picture" : "The same picture everywhere");
                try { if (on) Wallpaper.Next(); else Wallpaper.Show(Wallpaper.On(monitors[0]), true); } catch (Exception e) { Fail(e.Message); }
                Render();
            };
            Body.Add(new Row("Different on each monitor", "Also when it changes, and with a new theme", many), 0);
        }
        if (!each || !monitors.Contains(monitor)) monitor = each ? monitors[0] : null;
        if (each)
        {
            var which = new Chooser { Options = monitors.Select((m, i) => "Monitor " + (i + 1)).ToArray(), Width = Theme.Px(280), Index = Math.Max(0, monitors.IndexOf(monitor)) };
            which.Changed += i => { monitor = monitors[i]; Look(); };
            Body.Add(new Row("Monitor", "The one a click below is for, from left to right", which), 0);
        }

        desk = new Btn("Use this wallpaper", false);
        desk.Pressed += delegate { ForSignIn(monitor == null ? Wallpaper.Current : Wallpaper.On(monitor)); };
        back = new Btn("The one from before", false);
        back.Pressed += delegate { SignInDo(() => SignIn.Restore(false), "The sign-in screen is as it was before"); };
        back.Visible = SignIn.CanRestore;
        signIn = Body.Add(new Row("Sign-in screen", "Windows shows the same picture on the lock screen and where you sign in", back, desk), 0);
        // which one it is takes Windows a moment; without a window (the command mado) nobody asks
        if (IsHandleCreated) LookSignIn(); else { HandleCreated -= Look; HandleCreated += Look; }

        Body.Space(10);
        var view = new Picker(Theme.Px(250)) { Options = Sources(), Value = shown };
        view.Changed += id => { shown = id; Look(); };
        var add = new Btn("Add pictures", true);
        add.Pressed += AddPictures;
        var next = new Btn("Next", false);
        next.Pressed += delegate { try { Wallpaper.Next(); } catch (Exception e) { Fail(e.Message); } Look(); };
        Body.Add(new Row("Pictures", "Click to set, Del to remove, S for the sign-in screen", view, next, add), Theme.Px(10));
        grid = Body.Add(new PictureGrid(), 0);
        more = new Btn("Fetch", false) { Width = Theme.Px(100) };
        more.Pressed += Fetch;
        moreRow = Body.Add(new Row("More from this theme", "Not on this PC yet", more), 0);
        grid.Chosen += f => { try { if (monitor == null) Wallpaper.Show(f, true); else Wallpaper.ShowOn(monitor, f); Mark(f); grid.Invalidate(); Say(Path.GetFileNameWithoutExtension(f)); } catch (Exception e) { Fail("Windows did not take the picture: " + e.Message); } };
        grid.Removed += RemovePicture;
        grid.SignIn += ForSignIn;
        Body.Space(16);
        Body.ResumeLayout();
        Look();
    }
    Btn more, desk, back; Row moreRow, signIn;

    // ---------------------------------------------------------------- the sign-in screen (SignIn.cs)
    void Look(object sender, EventArgs e) { LookSignIn(); }
    void LookSignIn()
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            string file = SignIn.Chosen, off = SignIn.Hidden;
            bool can = SignIn.CanRestore;
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (signIn == null || signIn.IsDisposed) return;
                    signIn.Hint = off ?? (file == null ? "Windows shows the same picture on the lock screen and where you sign in" : string.Format(Lang.X("Now: {0}. Also on the lock screen"), Path.GetFileNameWithoutExtension(file)));
                    back.Visible = can;
                    signIn.Again();
                });
            }
            catch { }
        });
    }

    void ForSignIn(string file)
    {
        if (string.IsNullOrEmpty(file) || !File.Exists(file)) { Fail("There is no picture on the desktop"); return; }
        SignInDo(() => { SignIn.Set(file); return true; }, "On the sign-in and lock screen: " + Path.GetFileNameWithoutExtension(file));
    }

    void SignInDo(Func<bool> what, string said)
    {
        Say("One moment...");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = null;
            try { if (!what()) error = "There is no picture from before"; } catch (Exception e) { error = e.Message; }
            try { BeginInvoke((Action)delegate { if (error != null) Fail(error); else Say(said); LookSignIn(); }); } catch { }
        });
    }

    // which picture is where; now: just set, Windows may still say the one before
    void Mark(string now)
    {
        grid.Tags.Clear();
        if (monitor == null) { grid.Now = now ?? Wallpaper.Current; grid.Tags[grid.Now] = "current"; return; }
        for (int i = 0; i < monitors.Count; i++)
        {
            string f = monitors[i] == monitor && now != null ? now : Wallpaper.On(monitors[i]), have;
            if (f == "") continue;
            grid.Tags[f] = grid.Tags.TryGetValue(f, out have) ? have + ", " + (i + 1) : "Monitor " + (i + 1);
            if (monitors[i] == monitor) grid.Now = f;
        }
    }

    void Look()
    {
        Mark(null);
        grid.Empty = shown == "mine" ? "None yet: Add pictures" : "None on this PC yet";
        grid.Files = Wallpaper.List(shown);
        int missing = shown == "theme" ? Wallpaper.Missing() : 0;
        moreRow.Visible = missing > 0;
        moreRow.Hint = missing + (missing == 1 ? " picture is" : " pictures are") + " not on this PC yet";
        moreRow.Invalidate();
        Body.Restack();
    }

    static string Span(int m) { return m < 60 ? m + " minutes" : m == 60 ? "hour" : m == 1440 ? "day" : m % 60 == 0 ? m / 60 + " hours" : m + " minutes"; }

    void AddPictures()
    {
        using (var d = new OpenFileDialog { Title = Lang.X("Pictures for the desktop"), Multiselect = true, Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.webp" })
        {
            if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
            try
            {
                var added = Wallpaper.Add(d.FileNames);
                shown = "mine"; Render();
                Say(added.Count == 0 ? "They are there already" : added.Count + " added");
            }
            catch (Exception e) { Fail(e.Message); }
        }
    }

    void RemovePicture(string file)
    {
        bool now = grid.Tags.ContainsKey(file);
        try
        {
            if (now && grid.Files.Count > 1) Wallpaper.Next();                 // not the one that goes
            if (Wallpaper.Remove(file)) Say(Path.GetFileNameWithoutExtension(file) + " is in the Recycle Bin"); else Fail("Could not remove it");
        }
        catch (Exception e) { Fail(e.Message); }
        Look();
    }

    void Fetch()
    {
        more.Enabled = false;
        Say("Fetching the theme's pictures...");
        ThreadPool.QueueUserWorkItem(delegate
        {
            Sys.Run(Trusted.Pwsh, "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(Sys.ThemeDir, "Set-MadomakaseTheme.ps1") + "\" -FetchBackgrounds");
            try { BeginInvoke((Action)delegate { more.Enabled = true; Look(); Say(Wallpaper.Missing() == 0 ? "All there" : "Some could not be fetched"); }); } catch { }
        });
    }
}
