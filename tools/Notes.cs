// Notes: release notes as they are meant to look: headings, points with their indent, bold words. It knows what GitHub's
// text of a release uses: "## heading", "- point" (also indented), "**bold**", "`code`", "[text](address)" (the text only).
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

sealed class Notes : Ctl
{
    sealed class Word { public string Text; public bool Bold, Head; public int X, Y; }

    readonly string source;
    readonly List<Word> words = new List<Word>();
    readonly List<Point> dots = new List<Point>();
    int laid = -1;

    public Notes(string text)
    {
        source = Regex.Replace((text ?? "").Replace("\r", ""), @"\[([^\]]+)\]\([^)]*\)", "$1");
        source = Regex.Replace(source, @"(?<![*\w])\*(?![*\s])([^*\n]+)\*(?!\*)", "$1");               // *slanted*: just the words
    }
    static int Wide(string s, Font f) { return TextRenderer.MeasureText(s, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width; }
    protected override void OnResize(EventArgs e) { base.OnResize(e); if (Width != laid && Width > 50) Lay(); }

    void Lay()
    {
        laid = Width;
        words.Clear(); dots.Clear();
        int y = 0, line = Theme.Px(21), max = Math.Min(Width - Theme.Px(10), Theme.Px(720));
        using (var normal = Theme.Font(13)) using (var bold = Theme.Bold(13)) using (var head = Theme.Bold(15))
        {
            int space = Wide("aaa aaa", normal) - Wide("aaaaaa", normal);
            bool first = true, gap = false;
            foreach (string raw in source.Split('\n'))
            {
                string t = raw.Trim();
                if (t == "") { gap = true; continue; }
                var h = Regex.Match(t, @"^#+\s*(.+)$");
                var p = Regex.Match(raw, @"^(\s*)[-*]\s+(.+)$");
                int left = 0;
                if (h.Success) { if (!first) y += Theme.Px(18); t = h.Groups[1].Value; }
                else if (p.Success)
                {
                    left = Theme.Px(18) + (p.Groups[1].Value.Length >= 2 ? Theme.Px(18) : 0);
                    t = p.Groups[2].Value;
                    if (!first) y += Theme.Px(5);
                    dots.Add(new Point(left - Theme.Px(13), y + line / 2 - Theme.Px(3)));
                }
                else if (gap && !first) y += Theme.Px(10);
                first = gap = false;
                int x = left;
                bool strong = false;
                foreach (string part in Regex.Split(t, @"(\*\*)"))
                {
                    if (part == "**") { strong = !strong; continue; }
                    foreach (Match m in Regex.Matches(part.Replace("`", ""), @"\s+|\S+"))
                    {
                        if (m.Value.Trim() == "") { x += space; continue; }
                        var face = h.Success ? head : strong ? bold : normal;
                        int w = Wide(m.Value + "aa", face) - Wide("aa", face);                         // without the room at the end
                        if (x + w > max && x > left) { x = left; y += line; }
                        words.Add(new Word { Text = m.Value, Bold = strong, Head = h.Success, X = x, Y = y });
                        x += w;
                    }
                }
                y += line + (h.Success ? Theme.Px(3) : 0);
            }
        }
        Height = Math.Max(Theme.Px(20), y + Theme.Px(6));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        using (var normal = Theme.Font(13)) using (var bold = Theme.Bold(13)) using (var head = Theme.Bold(15)) using (var b = new SolidBrush(Theme.Accent))
        {
            foreach (var d in dots) g.FillRectangle(b, d.X, d.Y, Theme.Px(4), Theme.Px(4));
            foreach (var w in words)
                if (w.Y + Theme.Px(24) >= e.ClipRectangle.Top && w.Y <= e.ClipRectangle.Bottom)
                    TextRenderer.DrawText(g, w.Text, w.Head ? head : w.Bold ? bold : normal, new Point(w.X, w.Y), w.Head ? Theme.Accent : w.Bold ? Theme.Bright : Theme.Fg, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }
}
