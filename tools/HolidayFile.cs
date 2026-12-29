// HolidayFile: the public holidays of any country, out of the .ics files that holiday websites and calendar programs give (Settings > Calendar,
// mado calendar import-holidays). For Germany madomakase works them out itself (WorkTime.cs). Kept in settings.json, on this PC only:
//   "holidays_from": { "name": of the calendar or its file, "days": [ "2027-01-01 New Year's Day", ... ], "off": [ names that are no day off ] }
// A file has some years only: a new one takes the place of the one before, several at once count together.
// Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public sealed class HolidayFile
{
    public const string Key = "holidays_from";
    const int Years = 10, MostInYear = 60;                                             // more whole days than that in a year: some other calendar
    const string Stamp = "yyyy-MM-dd";

    public string Name = "";
    public readonly List<KeyValuePair<DateTime, string>> Days = new List<KeyValuePair<DateTime, string>>();
    public readonly HashSet<string> Off = new HashSet<string>();
    public List<string> Names { get { return Days.Where(d => d.Key >= DateTime.Today).Concat(Days).Select(d => d.Value).Distinct().ToList(); } }
    public DateTime Last { get { return Days[Days.Count - 1].Key; } }
    // the days that count
    public IEnumerable<WorkTime.Off> Free { get { return Days.Where(d => !Off.Contains(d.Value)).Select(d => { string s = d.Key.ToString(Stamp, CultureInfo.InvariantCulture); return new WorkTime.Off { From = s, To = s, Name = d.Value }; }); } }

    // null: there are none
    public static HolidayFile Load()
    {
        var o = Json.Get(HelperSettings.Load(), Key);
        var h = new HolidayFile { Name = Json.Get(o, "name") as string ?? "" };
        foreach (string s in Json.List(Json.Get(o, "days")).OfType<string>())
        {
            DateTime d;
            if (s.Length > 11 && DateTime.TryParseExact(s.Substring(0, 10), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && WorkTime.NameOk(s.Substring(11))) h.Days.Add(new KeyValuePair<DateTime, string>(d, s.Substring(11)));
        }
        h.Off.UnionWith(Json.List(Json.Get(o, "off")).OfType<string>());
        h.Sort();
        return h.Days.Count == 0 ? null : h;
    }
    public void Save()
    {
        var s = HelperSettings.Load();
        s[Key] = new Dictionary<string, object> { { "name", Name }, { "days", Days.Select(d => (object)(d.Key.ToString(Stamp, CultureInfo.InvariantCulture) + " " + d.Value)).ToList() }, { "off", Off.Cast<object>().ToList() } };
        HelperSettings.Save(s);
        Calendar.KeepWork();
    }
    public static void Forget()
    {
        var s = HelperSettings.Load();
        s.Remove(Key);
        HelperSettings.Save(s);
        Calendar.KeepWork();
    }
    void Sort() { var all = Days.Distinct().OrderBy(d => d.Key).ThenBy(d => d.Value, StringComparer.Ordinal).ToList(); Days.Clear(); Days.AddRange(all); }

    public static HolidayFile Import(IEnumerable<string> files)
    {
        var h = new HolidayFile();
        foreach (string file in files)
        {
            foreach (string text in IcsFile.Texts(file)) h.Take(text, DateTime.Today);
            if (h.Name == "") h.Name = Tidy(Path.GetFileNameWithoutExtension(file));
        }
        h.Check(DateTime.Today);
        h.Save();
        return h;
    }

    // whole days, from last year on. What repeats is written out
    public void Take(string text, DateTime today)
    {
        var lines = IcsItem.Unfold(text);
        string called = Tidy(Ics.Plain(lines.Where(l => l.StartsWith("X-WR-CALNAME", StringComparison.OrdinalIgnoreCase) && l.Contains(":")).Select(l => l.Substring(l.IndexOf(':') + 1)).FirstOrDefault() ?? ""));
        if (Name == "") Name = called;
        // "Austria: Epiphany" in "Austria Holidays"
        Func<string, string> bare = s => { int i = s.IndexOf(": ", StringComparison.Ordinal); return Tidy(i > 1 && called.StartsWith(s.Substring(0, i), StringComparison.OrdinalIgnoreCase) ? s.Substring(i + 2) : s); };
        DateTime from = new DateTime(today.Year - 1, 1, 1), to = new DateTime(today.Year + Years, 1, 1);
        Ics.Events(text, from, to, (s, e, day, title, place, series, colour) =>
        {
            string name = bare(title);
            if (name == "" || !day && (s.TimeOfDay != TimeSpan.Zero || e.TimeOfDay != TimeSpan.Zero || e <= s) || (e - s).TotalDays > 14) return;
            for (var d = s.Date; d < e.Date || d == s.Date; d = d.AddDays(1)) if (d >= from && d < to) Days.Add(new KeyValuePair<DateTime, string>(d, name));
        });
        // Google's calendars, and those of officeholidays.com, also have days on which people work, or only some parts of the country do not: the description or the name says so
        string now = "";
        bool? works = null;
        var free = new HashSet<string>();
        foreach (string l in lines)
        {
            if (IcsItem.Is(l, "BEGIN:VEVENT")) { now = ""; works = null; }
            else if (Regex.IsMatch(l, @"\ASUMMARY[:;]", RegexOptions.IgnoreCase)) now = bare(Ics.Plain(Ics.Parse(l).Value));
            else if (Regex.IsMatch(l, @"\ADESCRIPTION[^:]*:", RegexOptions.IgnoreCase)) works = Regex.IsMatch(l, @"\A[^:]*:((Observance|Gedenktag)\b|(Public holiday|Gesetzlicher Feiertag) in )", RegexOptions.IgnoreCase);
            else if (IcsItem.Is(l, "END:VEVENT") && now != "") { if (works == true || now.EndsWith("(Regional Holiday)", StringComparison.OrdinalIgnoreCase)) Off.Add(now); else free.Add(now); }
        }
        Off.ExceptWith(free);
        Sort();
    }
    public void Check(DateTime today)
    {
        if (Days.Count == 0) throw new InvalidOperationException("There are no whole days in this file, from last year on");
        if (Days.GroupBy(d => d.Key.Year).Any(y => y.Select(d => d.Key).Distinct().Count() > MostInYear)) throw new InvalidOperationException("That is no list of holidays: it has too many days");
        if (Last < today) throw new InvalidOperationException("The holidays in this file are over. Take one for this year or the next");
    }

    // a name as WorkTime.NameOk wants it
    static string Tidy(string s)
    {
        s = Regex.Replace(Regex.Replace((s ?? "").Replace("&", "+"), "[\\x00-\\x1f\\x7f\"\\\\;=<>]", " "), @"\s+", " ").Trim();
        return s.Length <= 40 ? s : s.Substring(0, 39).TrimEnd() + "\u2026";
    }
}
