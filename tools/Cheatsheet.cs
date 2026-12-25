// Cheatsheet: all shortcuts on one screen (Win+?, MadomakaseSettings.exe --keys), and as a page to print (Sheet.Print).
// Read from GlazeWM's config.yaml as it is now. Workspaces 1-10 and the four directions are one line each. Typing filters,
// Ctrl+P prints, Esc, a click elsewhere or Win+? again closes it. Names are in the language chosen (Lang.cs).
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;


static class Sheet
{
    [DllImport("user32.dll")] static extern short VkKeyScan(char c);

    public sealed class Entry { public string Group, Name; public List<string> Keys; }

    static readonly string[] Order = { "Apps", "Madomakase", "Window", "Layout", "Focus", "Move", "Resize", "Workspace", "Monitor", "GlazeWM" };

    static readonly Dictionary<string, string> Groups = new Dictionary<string, string>
    {
        { "Apps", "Programme" }, { "Madomakase", "Madomakase" }, { "Window", "Fenster" }, { "Layout", "Layout" }, { "Focus", "Fokus" },
        { "Move", "Verschieben" }, { "Resize", "Gr\u00f6\u00dfe" }, { "Workspace", "Arbeitsfl\u00e4chen" }, { "Monitor", "Monitore" }, { "GlazeWM", "GlazeWM" },
        { "Yours", "Eigene" },
    };

    // the catalog's names in German
    static readonly Dictionary<string, string> Names = new Dictionary<string, string>
    {
        { "Launcher", "Starter" }, { "Terminal", "Terminal" }, { "Choose a terminal", "Terminal w\u00e4hlen" }, { "Web browser", "Webbrowser" }, { "Web browser (private window)", "Privates Fenster" },
        { "File explorer", "Explorer" }, { "Notepad", "Editor" }, { "Settings", "Einstellungen" }, { "Sound panel", "Sound" }, { "Network panel", "Netzwerk" },
        { "Keybindings", "K\u00fcrzel \u00e4ndern" }, { "Power menu", "Ein/Aus-Men\u00fc" }, { "Next layout", "N\u00e4chstes Layout" },
        { "Windows taskbar hidden / shown", "Taskleiste an / aus" }, { "One window large, inside the gaps", "Ein Fenster gro\u00df" },
        { "Theme picker", "Theme w\u00e4hlen" }, { "Next wallpaper", "N\u00e4chster Hintergrund" }, { "See-through on / off: this window", "Durchscheinend: Fenster" },
        { "See-through on / off: this workspace", "Durchscheinend: alle hier" }, { "Close window", "Fenster schlie\u00dfen" }, { "Minimize window", "Minimieren" },
        { "Toggle floating", "Schwebend an / aus" }, { "Tiling on / off for this workspace", "Kacheln hier an / aus" },
        { "Tiling on / off everywhere", "Kacheln \u00fcberall an / aus" }, { "Back into the tiling", "Zur\u00fcck in die Kacheln" }, { "Toggle maximize", "Maximieren" },
        { "Toggle fullscreen", "Vollbild" }, { "Toggle tiling direction", "Richtung neuer Fenster" }, { "Cycle tiled / floating focus", "Gekachelt / schwebend" },
        { "Resize mode (arrows, Enter to leave)", "Gr\u00f6\u00dfe mit Pfeilen" }, { "Focus", "Fenster daneben" }, { "Move window", "Fenster verschieben" },
        { "Move workspace to the monitor", "Arbeitsfl\u00e4che r\u00fcber" }, { "Wider", "Breiter" }, { "Narrower", "Schmaler" }, { "Taller", "H\u00f6her" },
        { "Shorter", "Niedriger" }, { "Go to workspace", "Zur Arbeitsfl\u00e4che" }, { "Move window to workspace", "Fenster mitnehmen" },
        { "Send window to workspace (stay)", "Fenster schicken" }, { "Next workspace", "N\u00e4chste belegte" },
        { "Previous workspace", "Vorige belegte" }, { "Next workspace (also empty)", "N\u00e4chste, auch leer" },
        { "Previous workspace (also empty)", "Vorige, auch leer" }, { "Last used workspace", "Zuletzt benutzte" }, { "Next monitor", "N\u00e4chster Monitor" },
        { "Previous monitor", "Voriger Monitor" }, { "Move window to next monitor", "Fenster zum n\u00e4chsten" },
        { "Move window to previous monitor", "Fenster zum vorigen" }, { "Reload configuration", "Neu laden" },
        { "Pause / resume tiling", "Pause / weiter" }, { "Redraw all windows", "Neu anordnen" }, { "Quit GlazeWM", "Beenden" },
        { "Shortcut sheet", "Alle Tastenk\u00fcrzel" }, { "Ask AI (the bar's AI popup)", "KI fragen" }, { "Your default AI", "Deine KI \u00f6ffnen" }, { "Remote PCs (the bar's popup)", "Andere PCs" }, { "Reminders (the bar's popup)", "Erinnerungen" }, { "Record the screen", "Bildschirm aufnehmen" }, { "Notifications (the bar's popup)", "Benachrichtigungen" }, { "Messages (the bar's popup)", "Nachrichten" },
    };

    // shorter English names for the sheet, where the catalog says more
    static readonly Dictionary<string, string> Short = new Dictionary<string, string>
    {
        { "Web browser (private window)", "Private window" }, { "Windows taskbar hidden / shown", "Taskbar on / off" },
        { "One window large, inside the gaps", "One window large" }, { "See-through on / off: this window", "See-through: window" },
        { "See-through on / off: this workspace", "See-through: workspace" }, { "Tiling on / off for this workspace", "Tiling here on / off" },
        { "Cycle tiled / floating focus", "Tiled / floating focus" }, { "Resize mode (arrows, Enter to leave)", "Resize with arrows" },
        { "Move workspace to the monitor", "Workspace to monitor" }, { "Send window to workspace (stay)", "Send window, stay" },
        { "Next workspace (also empty)", "Next, also empty" }, { "Previous workspace (also empty)", "Previous, also empty" },
        { "Move window to next monitor", "Window to next monitor" }, { "Move window to previous monitor", "Window to previous monitor" },
        { "Keybindings", "Change shortcuts" }, { "Toggle tiling direction", "Direction of new windows" },
    };

    // for Lang.X: the names of actions are kept here, not in lang-de.txt
    public static string German(string english) { string de; return Names.TryGetValue(english, out de) ? de : null; }

    public static string Name(string english)
    {
        string de;
        if (!Lang.De) return Short.TryGetValue(english, out de) ? de : english;
        if (Names.TryGetValue(english, out de)) return de;
        return english.StartsWith("Open ") ? english.Substring(5) + " \u00f6ffnen" : english;      // a program of your own
    }

    // the keys as written on a keyboard: Win + Shift + oem_question is "?" on its own
    public static List<string> Caps(Binding b)
    {
        var caps = new List<string>();
        int q = VkKeyScan('?');
        if (b.Shift && !b.Ctrl && !b.Alt && q != -1 && (q & 0xFF) == Keybinds.Vk(b.Key) && (q >> 8) == 1)
        {
            if (b.Win) caps.Add("Win");
            caps.Add("?");
            return caps;
        }
        if (b.Win) caps.Add("Win"); if (b.Ctrl) caps.Add(Lang.T("Ctrl", "Strg")); if (b.Alt) caps.Add("Alt"); if (b.Shift) caps.Add(Lang.T("Shift", "Umschalt"));
        caps.Add(KeyName(b.Key));
        return caps;
    }

    // as the key is labelled; German keyboards say Leertaste and draw arrows
    static string KeyName(string key)
    {
        if (!Lang.De) return Keybinds.KeyName(key);
        switch (key)
        {
            case "space": return "Leertaste";
            case "left": return "Links";
            case "right": return "Rechts";
            case "up": return "Hoch";
            case "down": return "Runter";
            case "back": return "R\u00fccktaste";
            case "delete": return "Entf";
            case "insert": return "Einfg";
            case "home": return "Pos1";
            case "end": return "Ende";
            case "page_up": return "Bild hoch";
            case "page_down": return "Bild runter";
            case "print_screen": return "Druck";
        }
        return Keybinds.KeyName(key);
    }

    public static List<Entry> Entries()
    {
        List<Binding> all;
        try { all = Keybinds.Load(); } catch { all = new List<Binding>(); }
        var list = new List<Entry>();
        var merged = new HashSet<string>();
        foreach (var b in all)
        {
            string name = Keybinds.Describe(b.Command), group = "Yours";
            var action = Keybinds.Catalog.FirstOrDefault(a => a.Name == name);
            if (action != null) group = action.Group;
            var caps = Caps(b);
            // one line for workspaces 1-10 and for the four directions, when the keys follow them
            var n = Regex.Match(name, @"^(Go to workspace|Move window to workspace|Send window to workspace) (\d+)( \(stay\))?$");
            var d = Regex.Match(name, @"^(Focus|Move window|Move workspace to the monitor) (left|right|up|down)$");
            string stem = null, last = null;
            if (n.Success && b.Key == (int.Parse(n.Groups[2].Value) % 10).ToString()) { stem = n.Groups[1].Value + n.Groups[3].Value; last = "1 ... 0"; }
            else if (d.Success && b.Key == d.Groups[2].Value) { stem = d.Groups[1].Value; last = Lang.T("Arrows", "Pfeile"); }
            if (stem != null)
            {
                caps[caps.Count - 1] = last;
                if (!merged.Add(stem + "|" + string.Join("+", caps))) continue;
                name = stem;
            }
            list.Add(new Entry { Group = group, Name = Name(name), Keys = caps });
        }
        return list.OrderBy(e => { int i = Array.IndexOf(Order, e.Group); return i < 0 ? Order.Length : i; }).ToList();
    }

    public static string GroupName(string g) { string de; return Lang.De && Groups.TryGetValue(g, out de) ? de : g == "Yours" ? "Your own" : g; }

    // a page for the browser, which prints it or saves it as PDF
    public static void Print()
    {
        string file = Path.Combine(Path.GetTempPath(), "madomakase-shortcuts.html");
        File.WriteAllText(file, Html(), new UTF8Encoding(false));
        Sys.Open(file);
    }

    public static string Html()
    {
        var h = new StringBuilder();
        h.Append("<!DOCTYPE html><html lang=\"").Append(Lang.T("en", "de")).Append("\"><head><meta charset=\"utf-8\"><title>madomakase - ").Append(Lang.T("Shortcuts", "Tastenk\u00fcrzel")).Append("</title><style>");
        h.Append("@page{size:A4 landscape;margin:12mm}body{font:12px/1.35 'JetBrains Mono',Consolas,monospace;color:#111;margin:20px}h1{font-size:18px;margin:0 0 12px}");
        h.Append(".cols{column-count:3;column-gap:28px}section{break-inside:avoid;margin-bottom:12px}h2{font-size:12px;text-transform:uppercase;letter-spacing:1px;border-bottom:1px solid #999;margin:0 0 5px;padding-bottom:2px}");
        h.Append("div.k{display:flex;gap:8px;padding:2px 0}span.c{white-space:nowrap;min-width:150px}kbd{border:1px solid #888;border-radius:3px;padding:0 4px;margin-right:2px;font:inherit;background:#f4f4f4}");
        h.Append("button{font:inherit;padding:6px 14px;margin-bottom:14px}@media print{button{display:none}}</style></head><body>");
        h.Append("<button onclick=\"print()\">").Append(Lang.T("Print or save as PDF", "Drucken oder als PDF speichern")).Append("</button>");
        h.Append("<h1>madomakase &mdash; ").Append(Lang.T("Shortcuts", "Tastenk\u00fcrzel")).Append("</h1><div class=\"cols\">");
        foreach (var g in Entries().GroupBy(e => e.Group))
        {
            h.Append("<section><h2>").Append(WebUtility.HtmlEncode(GroupName(g.Key))).Append("</h2>");
            foreach (var e in g)
                h.Append("<div class=\"k\"><span class=\"c\">").Append(string.Join("", e.Keys.Select(k => "<kbd>" + WebUtility.HtmlEncode(k) + "</kbd>"))).Append("</span><span>").Append(WebUtility.HtmlEncode(e.Name)).Append("</span></div>");
            h.Append("</section>");
        }
        h.Append("</div></body></html>");
        return h.ToString();
    }
}

// Win+?: all shortcuts in columns, in front of everything
class CheatForm : Shell
{
    List<Sheet.Entry> all = Sheet.Entries();
    string filter = "";
    const int Columns = 3;

    public CheatForm()
    {
        Text = Program.KeysTitle;
        TopMost = true; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        var area = CursorScreen();
        Theme.S = ScaleFor(Cursor.Position);
        Size = new Size(Math.Min(Theme.Px(1400), area.Width - 60), Math.Min(Theme.Px(820), area.Height - 60));
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        Fit();
        Deactivate += delegate { Close(); };
        MouseUp += (s, e) => { if (PrintArea.Contains(e.Location)) Sheet.Print(); else if (CloseArea.Contains(e.Location)) Close(); };
    }

    // as high as needed, up to the screen
    void Fit()
    {
        int rows = 0;
        foreach (var col in Split(Shown())) rows = Math.Max(rows, col.Sum(x => x.Item1 != null ? 34 : 24));
        var area = CursorScreen();
        int h = Math.Min(area.Height - 60, Theme.Px(84 + rows + 40));
        Top = area.Top + (area.Height - h) / 2;
        Height = h;
    }

    Rectangle PrintArea { get { return new Rectangle(Width - Theme.Px(250), Theme.Px(16), Theme.Px(150), Theme.Px(30)); } }
    Rectangle CloseArea { get { return new Rectangle(Width - Theme.Px(70), Theme.Px(16), Theme.Px(50), Theme.Px(30)); } }

    List<Sheet.Entry> Shown()
    {
        if (filter == "") return all;
        string f = filter.ToLowerInvariant();
        return all.Where(e => e.Name.ToLowerInvariant().Contains(f) || Sheet.GroupName(e.Group).ToLowerInvariant().Contains(f) || string.Join(" ", e.Keys).ToLowerInvariant().Contains(f)).ToList();
    }

    // columns of (group heading, null) and (null, entry), filled one after another to about the same height
    List<List<Tuple<string, Sheet.Entry>>> Split(List<Sheet.Entry> entries)
    {
        var lines = new List<Tuple<string, Sheet.Entry>>();
        foreach (var g in entries.GroupBy(e => e.Group))
        {
            lines.Add(Tuple.Create(Sheet.GroupName(g.Key), (Sheet.Entry)null));
            foreach (var e in g) lines.Add(Tuple.Create((string)null, e));
        }
        Func<Tuple<string, Sheet.Entry>, int> height = x => x.Item1 != null ? 34 : 24;
        int total = lines.Sum(height), per = total / Columns + 24;
        var cols = new List<List<Tuple<string, Sheet.Entry>>> { new List<Tuple<string, Sheet.Entry>>() };
        int used = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            // a new column at a heading, never one with its group heading alone at the bottom
            bool heading = lines[i].Item1 != null;
            if (used > 0 && cols.Count < Columns && (used + height(lines[i]) > per || heading && used + 34 + 24 * 2 > per)) { cols.Add(new List<Tuple<string, Sheet.Entry>>()); used = 0; }
            cols[cols.Count - 1].Add(lines[i]);
            used += height(lines[i]);
        }
        return cols;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        using (var f = Theme.Bold(18)) Theme.Text(g, Lang.T("Shortcuts", "Tastenk\u00fcrzel"), f, new Rectangle(Theme.Px(28), Theme.Px(18), Theme.Px(300), Theme.Px(28)), Theme.Bright, TextFormatFlags.Left);
        using (var f = Theme.Font(13))
        {
            string hint = filter == "" ? Lang.T("Type to filter   Esc closes", "Tippen filtert   Esc schlie\u00dft") : Lang.T("Filter: ", "Filter: ") + filter + "_";
            Theme.Text(g, hint, f, new Rectangle(Theme.Px(250), Theme.Px(22), Width - Theme.Px(520), Theme.Px(22)), filter == "" ? Theme.Muted : Theme.Accent, TextFormatFlags.Left);
            Theme.Text(g, Lang.T("Print  Ctrl+P", "Drucken  Strg+P"), f, PrintArea, Theme.Accent, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            Theme.Text(g, "x", f, CloseArea, Theme.Sub, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
        using (var p = new Pen(Theme.Panel)) g.DrawLine(p, Theme.Px(20), Theme.Px(62), Width - Theme.Px(20), Theme.Px(62));
        var shown = Shown();
        if (shown.Count == 0) { using (var f = Theme.Font(14)) Theme.Text(g, Lang.T("Nothing found", "Nichts gefunden"), f, new Rectangle(Theme.Px(28), Theme.Px(84), Width, Theme.Px(24)), Theme.Muted, TextFormatFlags.Left); return; }
        int colWidth = (Width - Theme.Px(56)) / Columns, x = Theme.Px(28);
        Func<Sheet.Entry, Font, int> keysWidth = (en, f) => en.Keys.Sum(k => Math.Max(Theme.Px(20), Theme.Measure(k, f).Width + Theme.Px(8)) + Theme.Px(3));
        using (var head = Theme.Bold(12)) using (var cap = Theme.Font(12)) using (var text = Theme.Font(13))
            foreach (var col in Split(shown))
            {
                int y = Theme.Px(74);
                foreach (var line in col)
                {
                    if (line.Item1 != null)
                    {
                        Theme.Text(g, line.Item1.ToUpperInvariant(), head, new Rectangle(x, y + Theme.Px(10), colWidth, Theme.Px(20)), Theme.Accent, TextFormatFlags.Left);
                        y += Theme.Px(34);
                        continue;
                    }
                    int right = x + colWidth - Theme.Px(24), cx = right - keysWidth(line.Item2, cap);
                    Theme.Text(g, line.Item2.Name, text, new Rectangle(x, y, Math.Max(10, cx - x - Theme.Px(10)), Theme.Px(23)), Theme.Sub, TextFormatFlags.VerticalCenter);
                    foreach (var c in line.Item2.Keys)
                    {
                        var r = new Rectangle(cx, y + Theme.Px(2), Math.Max(Theme.Px(20), Theme.Measure(c, cap).Width + Theme.Px(8)), Theme.Px(19));
                        using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, r);
                        Theme.Text(g, c, cap, r, Theme.Fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        cx = r.Right + Theme.Px(3);
                    }
                    y += Theme.Px(24);
                }
                x += colWidth;
            }
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { if (filter != "") { filter = ""; Invalidate(); } else Close(); return true; }
        if (keyData == (Keys.Control | Keys.P)) { Sheet.Print(); return true; }
        if (keyData == Keys.Back) { if (filter.Length > 0) filter = filter.Substring(0, filter.Length - 1); Invalidate(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        base.OnKeyPress(e);
        if (char.IsControl(e.KeyChar) || filter.Length > 30) return;
        if (e.KeyChar == '?' && filter == "") return;                 // the key that opened it, still held with Win
        filter += e.KeyChar;
        Invalidate();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Program.WM_COPYDATA) { Close(); return; }     // Win+? again
        base.WndProc(ref m);
    }
}
