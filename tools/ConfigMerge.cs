// ConfigMerge: updates a configuration file without losing what the user changed in it (the installer loads it).
//
// Three texts: what the last installation wrote (last), the file as it is now (mine), what this version would write
// (fresh). Changes between last and fresh are the update's, those between last and mine the user's: both go into the
// result, and where both changed the same line the user's stays. For config.yaml in addition:
//   - values of "# madomakase:<name>" lines (Settings, the theme) always stay as they are
//   - a new shortcut whose keys the user gave to something else does not get them, one the user has already comes once
//   - a result that does not look like a valid file is not used (null): the user's file then stays as it is
// C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public static class ConfigMerge
{
    static readonly Regex Marked = new Regex(@"^(\s*[\w]+:\s*)(.*?)(\s*#\s*madomakase:(\w+)\s*)$");
    static readonly Regex Command = new Regex(@"^\s*- commands:\s*(.*?)\s*$"), Keys = new Regex(@"^(\s*)bindings:\s*\[(.*)\]\s*$");

    static List<string> Lines(string text) { return text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n').ToList(); }
    static string Text(IEnumerable<string> lines) { return string.Join("\n", lines) + "\n"; }

    // ---------------------------------------------------------------- differences
    // a[From..To) became With
    sealed class Change { public int From, To; public List<string> With; }

    static int[,] Common(IList<string> a, IList<string> b)
    {
        var n = new int[a.Count + 1, b.Count + 1];
        for (int i = a.Count - 1; i >= 0; i--)
            for (int j = b.Count - 1; j >= 0; j--)
                n[i, j] = a[i] == b[j] ? n[i + 1, j + 1] + 1 : Math.Max(n[i + 1, j], n[i, j + 1]);
        return n;
    }

    static List<Change> Changes(IList<string> a, IList<string> b)
    {
        var n = Common(a, b);
        var result = new List<Change>();
        int i = 0, j = 0;
        while (i < a.Count || j < b.Count)
        {
            if (i < a.Count && j < b.Count && a[i] == b[j]) { i++; j++; continue; }
            int from = i;
            var with = new List<string>();
            while ((i < a.Count || j < b.Count) && !(i < a.Count && j < b.Count && a[i] == b[j]))
                if (j >= b.Count || i < a.Count && n[i + 1, j] >= n[i, j + 1]) i++; else with.Add(b[j++]);
            // as many lines as before: line by line, so that changes of neighbouring lines do not get in each other's way
            if (with.Count == i - from && with.Count > 1) for (int k = 0; k < with.Count; k++) result.Add(new Change { From = from + k, To = from + k + 1, With = new List<string> { with[k] } });
            else result.Add(new Change { From = from, To = i, With = with });
        }
        return result;
    }

    static bool Overlap(Change a, Change b) { return a.From < b.To && b.From < a.To; }

    // both put something in at the same place, or one right where the other changed something
    static bool Touch(Change a, Change b) { return (a.From == a.To || b.From == b.To) && a.From <= b.To && b.From <= a.To; }

    static List<string> Merge(List<string> last, List<string> mine, List<string> fresh, List<string> notes, bool apart = false)
    {
        var my = Changes(last, mine);
        var all = my.Select(c => new { Change = c, Order = 0 }).ToList();
        foreach (var c in Changes(last, fresh))
        {
            var same = my.FirstOrDefault(m => m.From == c.From && m.To == c.To && m.With.SequenceEqual(c.With));
            if (same != null) continue;                                              // the user has it already
            if (apart && my.Any(m => Touch(m, c))) { notes.Add("both changed line " + (c.From + 1)); continue; }
            if (my.Any(m => Overlap(m, c)))
            {
                foreach (var l in c.With.Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith("#"))) notes.Add("yours kept instead of: " + l.Trim());
                continue;
            }
            all.Add(new { Change = c, Order = 1 });
        }
        var result = new List<string>();
        int at = 0;
        // what is put in before a line comes before what replaces that line
        foreach (var c in all.OrderBy(x => x.Change.From).ThenBy(x => x.Change.To).ThenBy(x => x.Order).Select(x => x.Change))
        {
            while (at < c.From) result.Add(last[at++]);
            result.AddRange(c.With);
            at = Math.Max(at, c.To);
        }
        while (at < last.Count) result.Add(last[at++]);
        return result;
    }

    // A widget: null when the user and the update changed the same lines, or put something in at the same place.
    public static string Plain(string last, string mine, string fresh)
    {
        var notes = new List<string>();
        var r = Merge(Lines(last), Lines(mine), Lines(fresh), notes, true);
        return notes.Count > 0 || Twice(Text(r)) ? null : Text(r);
    }

    // Is a component, or a property or function of the widget itself, in it twice? The bar cannot show it then. Until 0.9.3 an update could
    // do that to a widget
    public static bool Twice(string qml)
    {
        var seen = new HashSet<string>();
        foreach (var l in Lines(qml))
        {
            var m = Regex.Match(l, @"^\s*(component) (\w+)\s*:|^ {4}(?:(?:default|required|readonly) )*(property) [\w.<>]+ (\w+)|^ {4}(function) (\w+)\(");
            if (m.Success && !seen.Add(string.Join(" ", m.Groups.Cast<Group>().Skip(1).Where(g => g.Success).Select(g => g.Value)))) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- config.yaml
    // the shortcuts MadomakaseHelper switches off while tiling is off or there is only one workspace (TilingKeys.cs), switched on: it
    // does that again itself
    static List<string> TilingKeysOn(List<string> lines)
    {
        return lines.Select(l =>
        {
            string t = l.TrimStart();
            return Regex.IsMatch(t, @"^#~ (- commands:|bindings:)") ? l.Substring(0, l.Length - t.Length) + t.Substring(3) : l;
        }).ToList();
    }

    static List<string> WithValuesOf(List<string> lines, List<string> mine)
    {
        var values = new Dictionary<string, Queue<string>>();
        foreach (var m in mine.Select(l => Marked.Match(l)).Where(m => m.Success))
        {
            if (!values.ContainsKey(m.Groups[4].Value)) values[m.Groups[4].Value] = new Queue<string>();
            values[m.Groups[4].Value].Enqueue(m.Groups[2].Value);
        }
        return lines.Select(l =>
        {
            var m = Marked.Match(l);
            Queue<string> q;
            if (!m.Success || !values.TryGetValue(m.Groups[4].Value, out q)) return l;
            return m.Groups[1].Value + (q.Count > 1 ? q.Dequeue() : q.Peek()) + m.Groups[3].Value;
        }).ToList();
    }

    sealed class Shortcut { public int Line; public string What; public List<string> Keys; }

    static List<Shortcut> Shortcuts(List<string> lines)
    {
        var result = new List<Shortcut>();
        int start = lines.FindIndex(l => Regex.IsMatch(l, @"^keybindings:"));
        for (int i = start + 1; start >= 0 && i < lines.Count; i++)
        {
            if (Regex.IsMatch(lines[i], @"^\w")) break;
            var k = Keys.Match(lines[i]);
            var c = i > 0 ? Command.Match(lines[i - 1]) : Match.Empty;
            if (k.Success && c.Success)
                result.Add(new Shortcut { Line = i, What = c.Groups[1].Value, Keys = k.Groups[2].Value.Split(',').Select(x => x.Trim().Trim('"', '\'')).Where(x => x.Length > 0).ToList() });
        }
        return result;
    }

    static string Name(string keys) { return string.Join("+", keys.ToLowerInvariant().Split('+').OrderBy(x => x, StringComparer.Ordinal)); }

    static List<string> KeepShortcuts(List<string> lines, List<string> mine, List<string> notes)
    {
        var had = new HashSet<string>(Shortcuts(mine).SelectMany(s => s.Keys.Select(k => Name(k) + " " + s.What)));
        var now = Shortcuts(lines);
        var result = new List<string>(lines);
        foreach (var s in Enumerable.Reverse(now))
        {
            var lost = s.Keys.Where(k => !had.Contains(Name(k) + " " + s.What)
                && now.Any(o => o != s && o.Keys.Any(x => Name(x) == Name(k) && had.Contains(Name(k) + " " + o.What)))).ToList();
            if (lost.Count == 0) continue;
            notes.Add("your shortcut " + string.Join(", ", lost) + " stays; new without it: " + s.What);
            var left = s.Keys.Except(lost).ToList();
            if (left.Count == 0) result.RemoveRange(s.Line - 1, 2);
            else result[s.Line] = Keys.Match(lines[s.Line]).Groups[1].Value + "bindings: [" + string.Join(", ", left.Select(k => "\"" + k + "\"")) + "]";
        }
        // the same keys for the same command twice would run it twice: the user's own entry goes, the new one stays
        var seen = new HashSet<string>();
        var twice = Shortcuts(result).Where(s => s.Keys.Count > 0 && !seen.Add(string.Join(" ", s.Keys.Select(Name).OrderBy(x => x, StringComparer.Ordinal)) + " " + s.What)).ToList();
        foreach (var s in Enumerable.Reverse(twice)) result.RemoveRange(s.Line - 1, 2);
        return result;
    }

    // No name twice in one block, no shortcut without keys or command: what a merge could get wrong.
    static string Problem(List<string> lines)
    {
        var open = new Stack<KeyValuePair<int, HashSet<string>>>();
        for (int i = 0; i < lines.Count; i++)
        {
            string t = lines[i].TrimStart();
            if (t.Length == 0 || t[0] == '#') continue;
            int indent = lines[i].Length - t.Length;
            while (open.Count > 0 && open.Peek().Key > indent) open.Pop();
            while (t.StartsWith("- "))                                              // an entry of a list: names start anew
            {
                string rest = t.Substring(2).TrimStart();
                indent += t.Length - rest.Length;
                t = rest;
                open.Push(new KeyValuePair<int, HashSet<string>>(indent, new HashSet<string>()));
            }
            var name = Regex.Match(t, @"^(\w+):(\s|$)");
            if (!name.Success) continue;
            if (open.Count == 0 || open.Peek().Key < indent) open.Push(new KeyValuePair<int, HashSet<string>>(indent, new HashSet<string>()));
            if (!open.Peek().Value.Add(name.Groups[1].Value)) return "line " + (i + 1) + ": " + name.Groups[1].Value + " twice";
            if (name.Groups[1].Value != "commands") continue;
            var next = lines.Skip(i + 1).Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && l[0] != '#');
            if (Regex.IsMatch(t, @"^commands:\s*\[") && (next == null || !Regex.IsMatch(next, @"^(bindings|match):"))) return "line " + (i + 1) + ": a command without keys";
        }
        return null;
    }

    public static string Yaml(string last, string mine, string fresh, List<string> notes)
    {
        var m = TilingKeysOn(Lines(mine));
        string before = Problem(m);
        var r = Merge(WithValuesOf(Lines(last), m), m, WithValuesOf(Lines(fresh), m), notes);
        r = KeepShortcuts(r, m, notes);
        string problem = Problem(r);
        if (problem != null && before == null) { notes.Add(problem); return null; }
        return Text(r);
    }
}
