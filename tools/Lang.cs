// Lang: the language of winomarchy's own texts, settings.json "language": "en" (default) or "de". Not Windows' language:
// English everywhere unless German was chosen (setup window, Settings > System). How dates, times and numbers are written
// follows Windows' region in both.
//
// The code has the English texts. X() turns one into German where it is drawn (Theme.Text, notices), from lang-de.txt next
// to the program; what is not in there stays English. The bar's popups get the same words as words.json (BarConfig.Write).
// Shared by OmarchyHelper and OmarchySettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class Lang
{
    public const string Key = "language";
    static bool? de;

    public static bool De { get { if (de == null) de = Json.Get(HelperSettings.Load(), Key) as string == "de"; return de.Value; } }
    public static void Again() { lock (known) { de = null; words = null; known.Clear(); } }      // after it was changed
    public static string T(string en, string german) { return De ? german : en; }

    // The locale for names of days and months, and the first day of the week. region: the one of Windows, e.g. "fr-FR": its
    // formats are used, but the names are in winomarchy's language.
    public static string Names(string region)
    {
        string own = De ? "de" : "en";
        if ((region ?? "").StartsWith(own + "-", StringComparison.OrdinalIgnoreCase)) return region;
        if (De) return "de-DE";
        try { return new CultureInfo(region).DateTimeFormat.FirstDayOfWeek == DayOfWeek.Monday ? "en-GB" : "en-US"; } catch { return "en-US"; }
    }

    // ---------------------------------------------------------------- the words
    static Dictionary<string, string> words;
    static List<KeyValuePair<Regex, string>> patterns;                       // those with {0}
    static readonly Dictionary<string, string> known = new Dictionary<string, string>();

    public static Dictionary<string, string> Words
    {
        get
        {
            if (words != null) return words;
            var w = new Dictionary<string, string>();
            var p = new List<KeyValuePair<Regex, string>>();
            try
            {
                string file = Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "lang-de.txt");
                foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    int i = line.StartsWith("#", StringComparison.Ordinal) ? -1 : line.LastIndexOf(" = ", StringComparison.Ordinal);
                    // "left = next = ...": the texts have the sign themselves, once in each of the two
                    if (i > 0 && Regex.Matches(line, " = ").Count == 3) i = line.IndexOf(" = ", line.IndexOf(" = ", StringComparison.Ordinal) + 3, StringComparison.Ordinal);
                    if (i <= 0) continue;
                    string en = line.Substring(0, i), german = line.Substring(i + 3);
                    if (en.Contains("{0}")) p.Add(new KeyValuePair<Regex, string>(new Regex("^" + Regex.Replace(Regex.Escape(en), @"\\\{(\d)}", "(?<n$1>.+?)") + "$", RegexOptions.Singleline), german));
                    else w[en] = german;
                }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            // the longest first: "Bar height {0} px" before "{0} px"
            patterns = p.OrderByDescending(x => x.Key.ToString().Length).ToList();
            return words = w;
        }
    }

    public static string X(string s)
    {
        if (string.IsNullOrEmpty(s) || !De) return s;
        lock (known)
        {
            string r;
            if (known.TryGetValue(s, out r)) return r;
            r = Find(s, 0);
            if (known.Count > 3000) known.Clear();                           // titles of windows and the like come by here too
            return known[s] = r;
        }
    }

    public static Func<string, string> More;                                 // other names (Sheet.German)

    static string Find(string s, int depth)
    {
        string r;
        if (Words.TryGetValue(s, out r)) return r;
        if (More != null && (r = More(s)) != null) return r;
        string bare = s.Trim();
        if (bare.Length == 0) return s;
        if (bare.Length < s.Length && Words.TryGetValue(bare, out r)) return s.Substring(0, s.IndexOf(bare[0])) + r + s.Substring(s.IndexOf(bare[0]) + bare.Length);
        if (depth > 2 || s.Length > 300) return s;
        foreach (var p in patterns)
        {
            var m = p.Key.Match(s);
            if (m.Success) return Regex.Replace(p.Value, @"\{(\d)}", x => Find(m.Groups["n" + x.Groups[1].Value].Value, depth + 1));
        }
        return s;
    }
}
