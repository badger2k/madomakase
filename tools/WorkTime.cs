// WorkTime: the working hours, the holidays and the days off that the page Working time of Madomakase Server sets. They travel as text
// in the description of one's own calendar there, or of the company's in a team, next to what the colours mean (Team.cs), so every device has
// them without a file of its own, and a version that does not know them leaves them alone:
//   hours: 1-4 08:00-12:00 13:00-17:00, 5 08:00-14:00     1 is Monday, 7 Sunday; a day that is not there is off
//   hours ada: 1-3 09:00-13:00                            of one in a team, instead of those of all; "none": off on all days
//   holidays: DE-BY assumption                            the state, and what counts only in a part of it
//   closed: 2027-08-02 2027-08-13 Company holiday         days off of one's own; *-12-24 is each year
//   skip: holidays                                        what repeats on working days leaves these days out
//   phones: yes                                           they stand in a calendar of their own as well, for phones
// each after a ";". The holidays are worked out here, for any year and without the internet. Source of the table: the laws of the states, as
// the DGB lists them (dgb.de/service/ratgeber/feiertage, December 2026); that of Berlin in 2028 is a single one.
// Shared by MadomakaseHelper, MadomakaseSettings, mado and Madomakase Server. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

public sealed class WorkTime
{
    // From, To: "2027-08-02", both included; each year: "*-12-24"
    public sealed class Off { public string From = "", To = "", Name = ""; public bool Yearly { get { return From.StartsWith("*", StringComparison.Ordinal); } } }

    // by login, "" for all: from and to in minutes for each day of the week, 0 is Sunday. Without "": no hours are set
    public readonly Dictionary<string, List<int[]>[]> Hours = new Dictionary<string, List<int[]>[]>();
    public string Land = "";                                                           // "DE-BY"; "": no holidays
    public readonly HashSet<string> Parts = new HashSet<string>();                     // what counts only in a part of it, and counts here
    public readonly List<Off> Closed = new List<Off>();
    public readonly List<Off> Taken = new List<Off>();                                 // holidays of another country, from a file on this PC (HolidayFile.cs): not in the text
    public bool Skip, Phones;
    public const int MostClosed = 40, MostText = 4000;

    // ---------------------------------------------------------------- as text
    const string Ours = @"(?:\A|;)\s*(hours|holidays|closed|skip|phones)(?: ([a-z][a-z0-9]{0,19}))?: ([^;\x00-\x1f]{1,1000})(?=;|\z)";
    // only what is ours of a description, and what is left of it without
    public static string In(string says) { return string.Join("; ", Regex.Matches(says ?? "", Ours).Cast<Match>().Select(m => m.Value.Trim(' ', ';'))); }
    public static string Without(string says) { return Regex.Replace(says ?? "", Ours, "").Trim(' ', ';'); }

    public static WorkTime Read(string says)
    {
        var w = new WorkTime();
        foreach (Match m in Regex.Matches(says ?? "", Ours))
        {
            string what = m.Groups[1].Value, who = m.Groups[2].Value, text = m.Groups[3].Value.Trim();
            if (what == "hours") { var d = Week(text); if (d != null) w.Hours[who] = d; continue; }
            if (who != "") continue;
            if (what == "skip") w.Skip = text == "holidays";
            else if (what == "phones") w.Phones = text == "yes";
            else if (what == "holidays")
            {
                var all = text.Split(' ');
                if (!Lands.Any(l => l[0] == all[0])) continue;
                w.Land = all[0];
                w.Parts.UnionWith(all.Skip(1).Where(p => PartsOf(w.Land).Contains(p)));
            }
            else if (w.Closed.Count < MostClosed)
            {
                var c = Regex.Match(text, @"\A(\*-\d\d-\d\d|\d{4}-\d\d-\d\d)(?: (\d{4}-\d\d-\d\d))? (.{1,40})\z");
                var o = new Off { From = c.Groups[1].Value, To = c.Groups[2].Success ? c.Groups[2].Value : c.Groups[1].Value, Name = c.Groups[3].Value };
                if (c.Success && Right(o)) w.Closed.Add(o);
            }
        }
        return w;
    }
    static List<int[]>[] Empty() { return Enumerable.Range(0, 7).Select(i => new List<int[]>()).ToArray(); }
    static List<int[]>[] Week(string text)
    {
        var d = Empty();
        if (text == "none") return d;
        foreach (string one in text.Split(','))
        {
            var m = Regex.Match(one.Trim(), @"\A([1-7])(?:-([1-7]))? (.+)\z");
            var spans = m.Success ? Spans(m.Groups[3].Value) : null;
            if (spans == null || spans.Count == 0) return null;
            for (int i = m.Groups[1].Value[0] - '0', last = m.Groups[2].Success ? m.Groups[2].Value[0] - '0' : i; i <= last; i++) d[i % 7] = spans;
        }
        return d;
    }
    public string Write()
    {
        var all = new List<string>();
        foreach (var h in Hours.OrderBy(h => h.Key, StringComparer.Ordinal))
        {
            var days = new List<string>();
            for (int i = 1; i <= 7; )
            {
                string now = Said(h.Value[i % 7]);
                int last = i;
                while (last < 7 && Said(h.Value[(last + 1) % 7]) == now) last++;
                if (now != "") days.Add(i + (last > i ? "-" + last : "") + " " + now);
                i = last + 1;
            }
            all.Add("hours" + (h.Key == "" ? "" : " " + h.Key) + ": " + (days.Count == 0 ? "none" : string.Join(", ", days)));
        }
        if (Land != "") all.Add("holidays: " + string.Join(" ", new[] { Land }.Concat(Parts.OrderBy(p => p, StringComparer.Ordinal))));
        all.AddRange(Closed.OrderBy(o => o.From, StringComparer.Ordinal).Select(o => "closed: " + o.From + (o.To == o.From ? "" : " " + o.To) + " " + o.Name));
        if (Skip) all.Add("skip: holidays");
        if (Phones) all.Add("phones: yes");
        return string.Join("; ", all);
    }
    public bool Any { get { return Hours.Count > 0 || Land != "" || Closed.Count > 0 || Taken.Count > 0; } }

    // ---------------------------------------------------------------- the hours of a day, as somebody types them: "8-12, 13-17", "9:30 - 18"
    static string Clock(int m) { return (m / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (m % 60).ToString("00", CultureInfo.InvariantCulture); }
    static string Said(List<int[]> spans) { return string.Join(" ", spans.Select(s => Clock(s[0]) + "-" + Clock(s[1]))); }
    public static string Shown(List<int[]> spans) { return string.Join(", ", spans.Select(s => Clock(s[0]) + "-" + Clock(s[1]))); }
    // null: that are no hours. Nothing: the day is off
    public static List<int[]> Spans(string text)
    {
        const string time = @"(\d{1,2})(?:[:.](\d\d))?";
        var one = new Regex(@"\G[\s,]*" + time + @"\s*(?:-|\u2013|to|bis)\s*" + time + @"(?:\s*(?:Uhr|h))?(?=[\s,]|\z)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var all = new List<int[]>();
        int at = 0;
        text = (text ?? "").Trim();
        for (var m = one.Match(text); m.Success; m = one.Match(text, at))
        {
            Func<int, int> of = g => int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture) * 60 + (m.Groups[g + 1].Success ? int.Parse(m.Groups[g + 1].Value, CultureInfo.InvariantCulture) : 0);
            if (m.Groups[2].Value.CompareTo("59") > 0 || m.Groups[4].Value.CompareTo("59") > 0) return null;
            all.Add(new[] { of(1), of(3) });
            at = m.Index + m.Length;
        }
        if (at < text.Length || all.Count > 4) return null;
        all = all.OrderBy(s => s[0]).ToList();
        for (int i = 0; i < all.Count; i++) if (all[i][0] >= all[i][1] || all[i][1] > 1440 || i > 0 && all[i][0] < all[i - 1][1]) return null;
        return all;
    }

    // ---------------------------------------------------------------- the holidays
    // the states of Germany: how they are written in ISO 3166-2, in English and in German
    public static readonly string[][] Lands = {
        new[] { "DE-BW", "Baden-W\u00fcrttemberg", "Baden-W\u00fcrttemberg" }, new[] { "DE-BY", "Bavaria", "Bayern" }, new[] { "DE-BE", "Berlin", "Berlin" }, new[] { "DE-BB", "Brandenburg", "Brandenburg" },
        new[] { "DE-HB", "Bremen", "Bremen" }, new[] { "DE-HH", "Hamburg", "Hamburg" }, new[] { "DE-HE", "Hesse", "Hessen" }, new[] { "DE-MV", "Mecklenburg-Western Pomerania", "Mecklenburg-Vorpommern" },
        new[] { "DE-NI", "Lower Saxony", "Niedersachsen" }, new[] { "DE-NW", "North Rhine-Westphalia", "Nordrhein-Westfalen" }, new[] { "DE-RP", "Rhineland-Palatinate", "Rheinland-Pfalz" }, new[] { "DE-SL", "Saarland", "Saarland" },
        new[] { "DE-SN", "Saxony", "Sachsen" }, new[] { "DE-ST", "Saxony-Anhalt", "Sachsen-Anhalt" }, new[] { "DE-SH", "Schleswig-Holstein", "Schleswig-Holstein" }, new[] { "DE-TH", "Thuringia", "Th\u00fcringen" } };
    public static string LandName(string land) { var l = Lands.FirstOrDefault(x => x[0] == land); return l == null ? "" : Lang.T(l[1], l[2]); }

    // what counts only in some towns of a state
    public static string[] PartsOf(string land) { return land == "DE-BY" ? new[] { "assumption", "peace" } : land == "DE-SN" || land == "DE-TH" ? new[] { "corpus" } : new string[0]; }

    static DateTime Easter(int year)
    {
        int a = year % 19, b = year / 100, c = year % 100, d = b / 4, e = b % 4, g = (8 * b + 13) / 25, h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 19 * l) / 433;
        int month = (h + l - 7 * m + 90) / 25;
        return new DateTime(year, month, (h + l - 7 * m + 33 * month + 19) % 32);
    }

    public static List<KeyValuePair<DateTime, string>> Holidays(string land, ICollection<string> parts, int year)
    {
        var all = new List<KeyValuePair<DateTime, string>>();
        if (land == "") return all;
        string of = " " + land.Substring(3) + " ";
        Action<DateTime, string, string, string> add = (day, states, en, de) => { if (states == "" || (" " + states + " ").Contains(of)) all.Add(new KeyValuePair<DateTime, string>(day, Lang.T(en, de))); };
        Func<int, int, DateTime> on = (month, day) => new DateTime(year, month, day);
        var easter = Easter(year);
        add(on(1, 1), "", "New Year's Day", "Neujahr");
        add(on(1, 6), "BW BY ST", "Epiphany", "Heilige Drei K\u00f6nige");
        if (year >= 2019) add(on(3, 8), year >= 2023 ? "BE MV" : "BE", "International Women's Day", "Internationaler Frauentag");
        add(easter.AddDays(-2), "", "Good Friday", "Karfreitag");
        add(easter, "BB", "Easter Sunday", "Ostersonntag");
        add(easter.AddDays(1), "", "Easter Monday", "Ostermontag");
        add(on(5, 1), "", "Labour Day", "Tag der Arbeit");
        if (year == 2020 || year == 2025) add(on(5, 8), "BE", "Liberation Day", "Tag der Befreiung");
        add(easter.AddDays(39), "", "Ascension Day", "Christi Himmelfahrt");
        add(easter.AddDays(49), "BB", "Whit Sunday", "Pfingstsonntag");
        add(easter.AddDays(50), "", "Whit Monday", "Pfingstmontag");
        add(easter.AddDays(60), "BW BY HE NW RP SL" + (parts.Contains("corpus") ? " SN TH" : ""), "Corpus Christi", "Fronleichnam");
        if (year == 2028) add(on(6, 17), "BE", "75 years of the uprising of 1953", "75. Jahrestag des Volksaufstands");
        if (parts.Contains("peace")) add(on(8, 8), "BY", "Peace Festival", "Augsburger Friedensfest");
        add(on(8, 15), "SL" + (parts.Contains("assumption") ? " BY" : ""), "Assumption Day", "Mari\u00e4 Himmelfahrt");
        if (year >= 2019) add(on(9, 20), "TH", "Children's Day", "Weltkindertag");
        add(on(10, 3), "", "German Unity Day", "Tag der Deutschen Einheit");
        add(on(10, 31), year == 2017 ? "" : "BB MV SN ST TH" + (year >= 2018 ? " HB HH NI SH" : ""), "Reformation Day", "Reformationstag");
        add(on(11, 1), "BW BY NW RP SL", "All Saints' Day", "Allerheiligen");
        // the Wednesday before 23 November
        var bus = on(11, 22);
        while (bus.DayOfWeek != DayOfWeek.Wednesday) bus = bus.AddDays(-1);
        add(bus, "SN", "Day of Repentance and Prayer", "Bu\u00df- und Bettag");
        add(on(12, 25), "", "Christmas Day", "1. Weihnachtstag");
        add(on(12, 26), "", "Boxing Day", "2. Weihnachtstag");
        return all.OrderBy(h => h.Key).ToList();
    }

    // ---------------------------------------------------------------- all days off
    static bool Day(string s, out DateTime d) { return DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d.Year > 1970 && d.Year < 2201; }
    public static bool NameOk(string name) { return name.Length > 0 && name.Length <= 40 && !Regex.IsMatch(name, "[\\x00-\\x1f\\x7f\"\\\\;=<>&]"); }
    public static bool Right(Off o)
    {
        DateTime a, b;
        if (!NameOk(o.Name)) return false;
        // the 29th of February is there in some years only, and then it counts
        if (o.Yearly) return o.To == o.From && Day("2028" + o.From.Substring(1), out a);
        return Day(o.From, out a) && Day(o.To, out b) && b >= a && (b - a).TotalDays <= 92;
    }
    // the first and the last day, and the name
    public List<Tuple<DateTime, DateTime, string>> In(int year)
    {
        var all = Holidays(Land, Parts, year).Select(h => Tuple.Create(h.Key, h.Key, h.Value)).ToList();
        foreach (var o in Closed.Concat(Taken))
        {
            DateTime a, b;
            if (o.Yearly) { if (Day(year.ToString(CultureInfo.InvariantCulture) + o.From.Substring(1), out a)) all.Add(Tuple.Create(a, a, o.Name)); }
            else if (Day(o.From, out a) && Day(o.To, out b) && a.Year == year) all.Add(Tuple.Create(a, b, o.Name));
        }
        return all.OrderBy(x => x.Item1).ToList();
    }
    // each day with its name, from one year to another
    public Dictionary<DateTime, string> Days(int from, int to)
    {
        var all = new Dictionary<DateTime, string>();
        for (int y = from - 1; y <= to; y++)                                            // days off may begin in the year before
            foreach (var x in In(y))
                for (var d = x.Item1; d <= x.Item2; d = d.AddDays(1)) { string was; if (d.Year >= from && d.Year <= to) all[d] = all.TryGetValue(d, out was) && was != x.Item3 ? was + ", " + x.Item3 : x.Item3; }
        return all;
    }
    // for a series on working days (EventChange.Free); null: it stays on holidays, too
    public Func<DateTime, bool> Free()
    {
        if (!Skip) return null;
        var years = new Dictionary<int, Dictionary<DateTime, string>>();
        return d => { Dictionary<DateTime, string> y; if (!years.TryGetValue(d.Year, out y)) years[d.Year] = y = Days(d.Year, d.Year); return y.ContainsKey(d.Date); };
    }

    // for the widget, in calendar.json: { "text", "hours": { "": [ 7 x [ [ from, to ], ... ] ] }, "days": { "2026-12-25": "1. Weihnachtstag" } }
    public Dictionary<string, object> ForWidget()
    {
        int now = DateTime.Today.Year;
        return new Dictionary<string, object> { { "text", Write() },
            { "hours", Hours.ToDictionary(h => h.Key, h => (object)h.Value.Select(d => (object)d.Select(s => (object)new List<object> { s[0], s[1] }).ToList()).ToList()) },
            { "days", Days(now - 2, now + 10).ToDictionary(d => d.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), d => (object)d.Value) } };
    }
}
