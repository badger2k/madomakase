// Ics: reads events out of an iCalendar text (RFC 5545), with the ones that repeat, as times of this PC. For Calendar.cs, and for the tasks of TaskSync.cs. At the end
// what tasks and events have in common when they are changed.
// Repeating: daily, weekly, monthly, yearly with INTERVAL, COUNT, UNTIL, BYDAY, BYMONTHDAY, BYMONTH, BYSETPOS, WKST; single
// ones left out (EXDATE), added (RDATE) or moved (RECURRENCE-ID). Of other rules only the first event is shown.
// Part of MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

public static class Ics
{
    public delegate void Found(DateTime start, DateTime end, bool day, string title, string place, string series, string colour);     // series: "" or the name that all of one share; colour: "" or "#rrggbb"

    // the same, with when it would be by the rule of its series, also if that one is somewhere else now
    public delegate void FoundAt(DateTime slot, DateTime start, DateTime end, bool day, string title, string place, string series, string colour);

    // one line: NAME;PARAM=x:value
    internal sealed class Line { public string Name, Value; public Dictionary<string, string> With = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }

    sealed class Event
    {
        public string Uid = "", Title = "", Place = "", Colour = "", Rule, Status = "";
        public Moment Start, End, Moved;
        public TimeSpan? Length;
        public List<Moment> Out = new List<Moment>(), More = new List<Moment>();
    }

    // a time as written, and where; Zone null: the time of this PC, wherever it is
    internal sealed class Moment
    {
        public DateTime Wall; public TimeZoneInfo Zone; public bool Day;
        public DateTime Local(DateTime wall)
        {
            if (Day || Zone == null) return DateTime.SpecifyKind(wall, DateTimeKind.Unspecified);
            wall = DateTime.SpecifyKind(wall, DateTimeKind.Unspecified);
            if (Zone.IsInvalidTime(wall)) wall = wall.AddHours(1);                         // the hour that is left out in spring
            return DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(wall, Zone, TimeZoneInfo.Local), DateTimeKind.Unspecified);
        }
    }

    public static void Events(string text, DateTime from, DateTime to, Found found) { Events(text, from, to, (slot, s, e, day, t, p, r, own) => found(s, e, day, t, p, r, own)); }
    public static void Events(string text, DateTime from, DateTime to, FoundAt found)
    {
        var all = Read(text).Where(e => e.Start != null).ToList();
        // the moved ones, by the event they belong to
        var moved = all.Where(e => e.Moved != null).GroupBy(e => e.Uid).ToDictionary(g => g.Key, g => new HashSet<DateTime>(g.Select(e => e.Moved.Local(e.Moved.Wall))));
        foreach (var e in all)
        {
            if (e.Status == "CANCELLED") continue;
            TimeSpan length = e.Length ?? (e.End != null ? e.End.Local(e.End.Wall) - e.Start.Local(e.Start.Wall) : e.Start.Day ? TimeSpan.FromDays(1) : TimeSpan.Zero);
            if (length < TimeSpan.Zero) length = TimeSpan.Zero;
            HashSet<DateTime> elsewhere = null;
            if (e.Moved == null) moved.TryGetValue(e.Uid, out elsewhere);
            var gone = new HashSet<DateTime>(e.Out.Select(m => m.Local(m.Wall)));
            var starts = (e.Rule == null || e.Moved != null ? new[] { e.Start.Wall } : Repeat(e.Start, e.Rule, to.AddDays(2))).Select(e.Start.Local).Concat(e.More.Select(m => m.Local(m.Wall))).Distinct();
            foreach (var s in starts)
            {
                if (gone.Contains(s) || e.Start.Day && gone.Contains(s.Date) || elsewhere != null && elsewhere.Contains(s)) continue;
                if (s < to && (s + length > from || length == TimeSpan.Zero && s >= from)) found(e.Moved == null ? s : e.Moved.Local(e.Moved.Wall), s, s + length, e.Start.Day, e.Title, e.Place, e.Rule != null || e.More.Count > 0 || e.Moved != null ? e.Uid ?? "" : "", e.Colour);
            }
        }
    }

    // ---------------------------------------------------------------- the text
    static List<Event> Read(string text)
    {
        var list = new List<Event>();
        Event e = null;
        int inside = 0;                                                          // in something within the event, e.g. an alarm
        foreach (string raw in Regex.Replace(text, "\r?\n[ \t]", "").Split('\n'))
        {
            var l = Parse(raw.TrimEnd('\r'));
            if (l == null) continue;
            if (l.Name == "BEGIN") { if (e != null) inside++; else if (l.Value.ToUpperInvariant() == "VEVENT") { e = new Event(); inside = 0; } continue; }
            if (e == null) continue;
            if (l.Name == "END") { if (inside > 0) inside--; else { list.Add(e); e = null; } continue; }
            if (inside > 0) continue;
            switch (l.Name)
            {
                case "UID": e.Uid = l.Value; break;
                case "SUMMARY": e.Title = Plain(l.Value); break;
                case "LOCATION": e.Place = Plain(l.Value); break;
                case "COLOR": e.Colour = Colour(l.Value); break;
                case "STATUS": e.Status = l.Value.ToUpperInvariant(); break;
                case "RRULE": e.Rule = l.Value.ToUpperInvariant(); break;
                case "DTSTART": e.Start = Time(l, l.Value); break;
                case "DTEND": e.End = Time(l, l.Value); break;
                case "DURATION": e.Length = Duration(l.Value); break;
                case "RECURRENCE-ID": e.Moved = Time(l, l.Value); break;
                case "EXDATE": e.Out.AddRange(l.Value.Split(',').Select(v => Time(l, v)).Where(m => m != null)); break;
                case "RDATE": e.More.AddRange(l.Value.Split(',').Select(v => Time(l, v.Split('/')[0])).Where(m => m != null)); break;
            }
        }
        return list;
    }

    internal static Line Parse(string s)
    {
        // the first : that is not within quotes ends the name and its parameters
        bool quoted = false;
        int colon = -1;
        for (int i = 0; i < s.Length && colon < 0; i++) if (s[i] == '"') quoted = !quoted; else if (s[i] == ':' && !quoted) colon = i;
        if (colon <= 0) return null;
        var parts = Regex.Split(s.Substring(0, colon), ";(?=(?:[^\"]*\"[^\"]*\")*[^\"]*$)");
        var l = new Line { Name = parts[0].ToUpperInvariant(), Value = s.Substring(colon + 1).Trim() };
        foreach (string p in parts.Skip(1)) { int eq = p.IndexOf('='); if (eq > 0) l.With[p.Substring(0, eq)] = p.Substring(eq + 1).Trim('"'); }
        return l;
    }

    // an event may have one of its own, by its name in CSS (RFC 7986)
    internal static string Colour(string name)
    {
        name = name.Trim().ToLowerInvariant().Replace("grey", "gray");
        if (Regex.IsMatch(name, @"\A#[0-9a-f]{6}\z")) return name;
        var c = Regex.IsMatch(name, @"\A[a-z]{3,20}\z") ? System.Drawing.Color.FromName(name) : System.Drawing.Color.Empty;
        return !c.IsKnownColor || c.IsSystemColor || c.A < 255 ? "" : "#" + (c.ToArgb() & 0xffffff).ToString("x6");
    }

    internal static string Plain(string v) { return Regex.Replace(v, @"\\(.)", m => m.Groups[1].Value == "n" || m.Groups[1].Value == "N" ? " " : m.Groups[1].Value); }

    internal static Moment Time(Line l, string v)
    {
        v = v.Trim();
        DateTime t;
        if (DateTime.TryParseExact(v, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return new Moment { Wall = t, Day = true };
        bool utc = v.EndsWith("Z", StringComparison.Ordinal);
        if (!DateTime.TryParseExact(v.TrimEnd('Z'), "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return null;
        string zone;
        return new Moment { Wall = t, Zone = utc ? TimeZoneInfo.Utc : l.With.TryGetValue("TZID", out zone) ? Zone(zone) : null };
    }

    internal static TimeSpan? Duration(string v)
    {
        var m = Regex.Match(v, @"\A\+?P(?:(\d{1,4})W)?(?:(\d{1,5})D)?(?:T(?:(\d{1,5})H)?(?:(\d{1,6})M)?(?:(\d{1,7})S)?)?\z");
        if (!m.Success) return null;
        Func<int, int> n = i => m.Groups[i].Success ? int.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture) : 0;
        return new TimeSpan(n(1) * 7 + n(2), n(3), n(4), n(5));
    }

    // "Europe/Berlin" -> Windows' name for it, which Windows' own ICU knows (since Windows 10 1903)
    [DllImport("icu.dll", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
    static extern int ucal_getWindowsTimeZoneID(string id, int length, StringBuilder name, int room, ref int status);
    static readonly Dictionary<string, TimeZoneInfo> zones = new Dictionary<string, TimeZoneInfo>();

    static TimeZoneInfo Zone(string id)
    {
        TimeZoneInfo z;
        lock (zones)
        {
            if (zones.TryGetValue(id, out z)) return z;
            // some write a path in front: /example.org/20260101_1/Europe/Berlin
            foreach (string name in new[] { id, Regex.Match(id, @"[A-Za-z_]+/[A-Za-z_+\-0-9]+\z").Value })
            {
                if (name == "") continue;
                try { z = TimeZoneInfo.FindSystemTimeZoneById(name); break; } catch { }
                try
                {
                    var b = new StringBuilder(128);
                    int status = 0;
                    if (ucal_getWindowsTimeZoneID(name, name.Length, b, b.Capacity, ref status) > 0 && status <= 0) { z = TimeZoneInfo.FindSystemTimeZoneById(b.ToString()); break; }
                }
                catch { }
            }
            return zones[id] = z;                                                    // null: unknown, taken as the time of this PC
        }
    }

    // ---------------------------------------------------------------- what repeats
    internal static readonly string[] Names = { "SU", "MO", "TU", "WE", "TH", "FR", "SA" };

    internal static IEnumerable<DateTime> Repeat(Moment start, string rule, DateTime last)
    {
        var r = new Dictionary<string, string>();
        foreach (string p in rule.Split(';')) { int eq = p.IndexOf('='); if (eq > 0) r[p.Substring(0, eq)] = p.Substring(eq + 1); }
        Func<string, List<int>> numbers = k => { string v; int n; return r.TryGetValue(k, out v) ? v.Split(',').Select(x => int.TryParse(x, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n) ? n : 0).Where(x => x != 0).ToList() : new List<int>(); };
        string freq = r.ContainsKey("FREQ") ? r["FREQ"] : "";
        int each = Math.Min(10000, Math.Max(1, numbers("INTERVAL").FirstOrDefault())), count = numbers("COUNT").FirstOrDefault();
        var months = numbers("BYMONTH"); var monthDays = numbers("BYMONTHDAY"); var places = numbers("BYSETPOS");
        var days = new List<KeyValuePair<int, int>>();                               // which one (0: each), day of the week
        if (r.ContainsKey("BYDAY"))
            foreach (Match m in Regex.Matches(r["BYDAY"], @"([+-]?\d{1,2})?(SU|MO|TU|WE|TH|FR|SA)")) days.Add(new KeyValuePair<int, int>(m.Groups[1].Success ? int.Parse(m.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : 0, Array.IndexOf(Names, m.Groups[2].Value)));
        if (r.Keys.Any(k => k == "BYYEARDAY" || k == "BYWEEKNO" || k == "BYHOUR" || k == "BYMINUTE" || k == "BYSECOND") || Array.IndexOf(new[] { "DAILY", "WEEKLY", "MONTHLY", "YEARLY" }, freq) < 0) { yield return start.Wall; yield break; }
        int first = r.ContainsKey("WKST") ? Math.Max(0, Array.IndexOf(Names, r["WKST"])) : 1;

        DateTime until = DateTime.MaxValue;
        bool inLocal = false;                                                        // UNTIL is in UTC, unless the event is on a day
        if (r.ContainsKey("UNTIL"))
        {
            var u = Time(new Line(), r["UNTIL"]);
            if (u != null) { until = u.Day ? u.Wall.AddDays(1).AddSeconds(-1) : u.Local(u.Wall); inLocal = !u.Day && u.Zone != null && !start.Day; }
        }

        DateTime day = start.Wall.Date;
        TimeSpan time = start.Wall.TimeOfDay;
        int given = 0;
        for (int n = 0; n < 40000; n++)
        {
            // the days of this day, week, month or year that fit the rule
            DateTime begin;
            IEnumerable<DateTime> fit;
            try
            {
                if (freq == "DAILY")
                {
                    begin = day.AddDays((long)n * each);
                    fit = new[] { begin }.Where(d => (monthDays.Count == 0 || OnDay(d, monthDays)) && (days.Count == 0 || days.Any(x => x.Value == (int)d.DayOfWeek)));
                }
                else if (freq == "WEEKLY")
                {
                    begin = day.AddDays(-(((int)day.DayOfWeek - first + 7) % 7)).AddDays((long)n * each * 7);
                    var week = begin;
                    fit = Enumerable.Range(0, 7).Select(i => week.AddDays(i)).Where(d => days.Count == 0 ? d.DayOfWeek == day.DayOfWeek : days.Any(x => x.Value == (int)d.DayOfWeek));
                }
                else if (freq == "MONTHLY")
                {
                    begin = new DateTime(day.Year, day.Month, 1).AddMonths(n * each);
                    fit = InMonth(begin, day.Day, monthDays, days);
                }
                else
                {
                    begin = new DateTime(day.Year, 1, 1).AddYears(n * each);
                    var year = begin;
                    if (months.Count == 0 && monthDays.Count == 0 && days.Count > 0) fit = Weekdays(year, year.AddYears(1), days);
                    else fit = (months.Count > 0 ? months.Where(m => m >= 1 && m <= 12) : monthDays.Count > 0 ? Enumerable.Range(1, 12) : new[] { day.Month }).OrderBy(m => m).SelectMany(m => InMonth(year.AddMonths(m - 1), day.Day, monthDays, days));
                }
            }
            catch (ArgumentOutOfRangeException) { yield break; }                         // after the year 9999
            if (begin > last) yield break;
            var list = fit.Where(d => months.Count == 0 || months.Contains(d.Month)).Distinct().OrderBy(d => d).ToList();
            if (places.Count > 0) list = places.Select(p => p > 0 ? p - 1 : list.Count + p).Where(i => i >= 0 && i < list.Count).Distinct().OrderBy(i => i).Select(i => list[i]).ToList();
            foreach (var d in list)
            {
                if (d < day) continue;
                var t = d + time;
                if ((inLocal ? start.Local(t) : t) > until) yield break;
                yield return t;
                if (++given == count) yield break;
            }
        }
    }

    static bool OnDay(DateTime d, List<int> monthDays) { return monthDays.Contains(d.Day) || monthDays.Contains(d.Day - DateTime.DaysInMonth(d.Year, d.Month) - 1); }

    static IEnumerable<DateTime> InMonth(DateTime month, int standard, List<int> monthDays, List<KeyValuePair<int, int>> days)
    {
        if (days.Count > 0) return Weekdays(month, month.AddMonths(1), days).Where(d => monthDays.Count == 0 || OnDay(d, monthDays));
        var all = Enumerable.Range(0, DateTime.DaysInMonth(month.Year, month.Month)).Select(i => month.AddDays(i));
        return all.Where(d => monthDays.Count > 0 ? OnDay(d, monthDays) : d.Day == standard);
    }

    // 2TU: the second Tuesday between the two, -1FR the last Friday, MO each Monday
    static IEnumerable<DateTime> Weekdays(DateTime from, DateTime to, List<KeyValuePair<int, int>> days)
    {
        foreach (var x in days)
        {
            var all = new List<DateTime>();
            for (var d = from.AddDays((x.Value - (int)from.DayOfWeek + 7) % 7); d < to; d = d.AddDays(7)) all.Add(d);
            if (x.Key == 0) foreach (var d in all) yield return d;
            else { int i = x.Key > 0 ? x.Key - 1 : all.Count + x.Key; if (i >= 0 && i < all.Count) yield return all[i]; }
        }
    }
}

// One entry of a calendar as the server has it, a task (TaskSync.cs) or an event (CalendarEdit.cs): all its lines. Other apps write into it, too, so
// only the lines that have to change are changed.
public abstract class IcsItem
{
    protected readonly List<string> lines;
    protected int from, to;                                                           // its BEGIN and its END
    public string Uid = "";
    public long Changed;                                                              // ms; 0: not known

    protected IcsItem(List<string> all, int begin, int end) { lines = all; from = begin; to = end; }

    internal static List<string> Unfold(string text) { return Regex.Replace(text, "\r?\n[ \t]", "").Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim() != "").ToList(); }
    protected static long Now { get { return TaskSync.Ms(DateTime.Now); } }
    internal static bool Is(string line, string what) { return line.Trim().Equals(what, StringComparison.OrdinalIgnoreCase); }
    protected static string Clean(string s) { return Regex.Replace(new string(s.Select(c => char.IsControl(c) ? ' ' : c).ToArray()), @"\s+", " ").Trim(); }
    protected static string Escape(string text) { return Regex.Replace(text, @"([\\;,])", @"\$1"); }

    // its lines, without those of the alarms in it
    protected IEnumerable<int> Own()
    {
        int deep = 0;
        for (int i = from + 1; i < to; i++)
        {
            if (lines[i].StartsWith("BEGIN:", StringComparison.OrdinalIgnoreCase)) { deep++; continue; }
            if (lines[i].StartsWith("END:", StringComparison.OrdinalIgnoreCase)) { deep--; continue; }
            if (deep == 0) yield return i;
        }
    }

    protected static string Name(string line) { return Regex.Match(line, @"\A[A-Za-z0-9-]+").Value.ToUpperInvariant(); }
    internal Ics.Line Get(string name) { foreach (int i in Own()) if (Name(lines[i]) == name) return Ics.Parse(lines[i]); return null; }
    protected string Value(string name) { var l = Get(name); return l == null ? "" : l.Value; }

    protected void Set(string name, string line)
    {
        int at = Own().Where(i => Name(lines[i]) == name).DefaultIfEmpty(-1).First();
        if (at >= 0) { lines[at] = line; return; }
        lines.Insert(from + 1, line);
        to++;
    }

    protected void Drop(params string[] names)
    {
        foreach (int i in Own().Where(i => names.Contains(Name(lines[i]))).OrderByDescending(i => i).ToList()) { lines.RemoveAt(i); to--; }
    }

    // To be sent: no line longer than 75 bytes. changed: when somebody changed it, which may be long before it is sent; the later change counts
    public string Write(long changed) { Stamp(changed); return Folded(lines); }
    internal void Stamp(long changed)
    {
        Set("DTSTAMP", "DTSTAMP:" + TaskSync.Utc(Now));
        Set("LAST-MODIFIED", "LAST-MODIFIED:" + TaskSync.Utc(Math.Max(changed, Changed)));
        int n;
        if (int.TryParse(Value("SEQUENCE"), NumberStyles.None, CultureInfo.InvariantCulture, out n) && n < int.MaxValue) Set("SEQUENCE", "SEQUENCE:" + (n + 1).ToString(CultureInfo.InvariantCulture));
    }

    internal static string Folded(IEnumerable<string> lines)
    {
        var b = new StringBuilder();
        foreach (string line in lines)
        {
            int room = 75;
            for (int i = 0; i < line.Length; )
            {
                int size = char.IsSurrogatePair(line, i) ? 2 : 1, bytes = size == 2 ? 4 : line[i] < 0x80 ? 1 : line[i] < 0x800 ? 2 : 3;
                if (bytes > room) { b.Append("\r\n "); room = 74; }
                b.Append(line, i, size);
                room -= bytes;
                i += size;
            }
            b.Append("\r\n");
        }
        return b.ToString();
    }
}
