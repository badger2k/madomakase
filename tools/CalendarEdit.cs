// CalendarEdit: makes, changes and removes events in the calendar on the server of Settings > Tasks Sync, from the calendar on the bar and
// from mado. All other calendars are only read (Calendar.cs). Events that repeat and those with guests are not changed here: that needs
// an app that asks "this one or all?" and writes to the guests, such as the one on the phone.
//
// The widget (MadoCalendar.qml) writes calendar-ask.json and runs --calendar do:
//   { "id", "do": "add" | "change" | "remove" | "undo", "title", "s", "e": from and to, "d": whole days, "h", "m": where it is and its mark, "undo" }
// and gets calendar-said.json: { "id", "error", "undo": what brings back how it was }. The widget keeps that in its memory and empties the file.
// Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

public static class CalendarEdit
{
    public static string AskFile { get { return Beside("calendar-ask.json"); } }
    public static string SaidFile { get { return Beside("calendar-said.json"); } }
    internal static string Beside(string name) { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), name); }

    public const string Stamp = "yyyy-MM-dd'T'HH:mm";

    public static int Command()
    {
        Dictionary<string, object> ask;
        try { ask = Json.ReadFile(AskFile); } catch { return 2; }
        finally { try { File.Delete(AskFile); } catch { } }
        Dictionary<string, object> undo = null;
        string error = "";
        try { undo = Do(ask); } catch (Exception e) { error = Explain(e); if (!(e is WebException) && !(e is InvalidOperationException)) ErrorLog.Add("calendar", e); }
        Json.WriteFile(SaidFile, new Dictionary<string, object> { { "id", Json.Get(ask, "id") }, { "error", error }, { "undo", undo } });
        return error == "" ? 0 : 1;
    }

    // gives what takes it back; an exception says what was wrong
    public static Dictionary<string, object> Do(Dictionary<string, object> ask)
    {
        Dictionary<string, object> undo = null;
        Calendar.Alone(() =>
        {
            bool reached = true;
            try { undo = Change(ask); }
            catch (WebException e) { reached = e.Response != null; throw; }
            finally { if (reached) Calendar.ReadMine(); }                              // also after "changed meanwhile": then it shows how it is
        });
        return undo;
    }

    static Dictionary<string, object> Change(Dictionary<string, object> ask)
    {
        Func<string, string> at = k => Json.Get(ask, k) as string ?? "";
        var c = TaskSync.Load(HelperSettings.Load());
        if (c == null || c.Cal == "") throw new InvalidOperationException("There is no calendar of your own yet. Settings > Tasks Sync");
        string pass = TaskSync.Pass(c), what = at("do");
        Uri list = TaskSync.Folder(c.Cal);

        if (what == "undo")
        {
            object u = Json.Get(ask, "undo");
            Func<string, string> of = k => Json.Get(u, k) as string ?? "";
            string where = of("href"), text = of("text");
            if (where == "" || !TaskSync.Inside(list, where)) throw new InvalidOperationException("There is nothing to undo");
            if (text == "") TaskSync.Delete(list, pass, where, of("mark"));
            else
            {
                var was = Appointment.Read(text);
                if (was == null) throw new InvalidOperationException("There is nothing to undo");
                TaskSync.Put(list, pass, where, was.Write(TaskSync.Ms(DateTime.Now)), of("mark") == "gone" ? null : of("mark"));
            }
            return null;
        }

        string title = Appointment.Tidy(at("title"));
        DateTime start = DateTime.MinValue, end = DateTime.MinValue;
        bool day = Json.Bool(Json.Get(ask, "d"), false);
        if (what == "add" || what == "change")
        {
            if (!DateTime.TryParseExact(at("s"), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out start) || !DateTime.TryParseExact(at("e"), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out end))
                throw new InvalidOperationException("When is it?");
            if (day) { start = start.Date; end = end.Date; }
            if (end < start || day && end == start || end - start > TimeSpan.FromDays(400) || start.Year < 1971 || start.Year > 2200) throw new InvalidOperationException("It ends before it begins, or lasts too long");
        }
        if (what == "add")
        {
            if (title == "") throw new InvalidOperationException("What is it?");
            string id = Guid.NewGuid().ToString(), where = list.AbsolutePath + id + ".ics";
            var x = Appointment.New(id);
            x.SetTitle(title);
            x.SetWhen(start, end, day);
            string mark = TaskSync.Put(list, pass, where, x.Write(TaskSync.Ms(DateTime.Now)), null);
            return Undo(where, "", mark);
        }
        if (what != "change" && what != "remove") throw new InvalidOperationException("That did not work");

        string href = at("h");
        if (href == "" || !TaskSync.Inside(list, href)) throw new InvalidOperationException("That did not work");
        var now = TaskSync.Get(list, pass, href);
        if (at("m") != "" && now.Mark != at("m")) throw new InvalidOperationException(Meanwhile);
        var one = Appointment.Read(now.Text);
        if (one == null || one.Why != "") throw new InvalidOperationException("Events that repeat and those with guests are changed on the phone or in another app");
        if (what == "remove")
        {
            TaskSync.Delete(list, pass, href, now.Mark);
            return Undo(href, now.Text, "gone");
        }
        // the widget has a long title only in part: it sends one only if somebody changed it
        if (title != "") one.SetTitle(title);
        one.SetWhen(start, end, day);
        return Undo(href, now.Text, TaskSync.Put(list, pass, href, one.Write(TaskSync.Ms(DateTime.Now)), now.Mark));
    }

    const string Meanwhile = "It was changed on another device meanwhile. Look again";

    static Dictionary<string, object> Undo(string href, string text, string mark) { return new Dictionary<string, object> { { "href", href }, { "text", text }, { "mark", mark } }; }

    public static string Explain(Exception e)
    {
        var w = e as WebException;
        int code = w == null ? 0 : TaskSync.Code(w);
        if (code == 412 || code == 409 || code == 404 && ((HttpWebResponse)w.Response).Method != "PROPFIND") return Meanwhile;
        if (code == 507) return "The server has no room left";
        if (code == 403 && ((HttpWebResponse)w.Response).Method != "PROPFIND" || code == 405) return "This calendar can only be read";
        return Calendar.Explain(e);
    }

    // ---------------------------------------------------------------- "Dentist friday 14:00-15:00"
    // The time at the end of a text or at its start, and the text without it. A day: friday, tomorrow, 24.12., 2026-12-24, 24 December; days: 24.12. - 26.12.;
    // a time: 14:00, 2 pm, 14:00-15:00, 14:00 for 90 min (without an end: an hour). chosen: the day that is open in the calendar; without a time
    // it is that whole day. MadoCalendar.qml has the same (when, read): change both, then compare them.
    public sealed class Words { public string Title = ""; public DateTime Start, End; public bool Day, Said; }

    struct When_ { public bool HasDay, HasTime, Week; public DateTime Day, Last; public int From, To; public bool Exact; public DateTime Start, End; }

    static readonly string Minus = "[-\u2013]", Clock = @"(\d{1,2})(?::(\d{2}))? ?(am|pm|uhr)?";
    static readonly string[] Between = { " - ", " \u2013 ", "-", "\u2013", " to ", " until ", " till ", " bis " };

    public static Words Read(string text, DateTime now, DateTime? chosen)
    {
        var word = Regex.Replace(text ?? "", @"\s+", " ").Trim().Split(' ');
        DateTime today = now.Date;
        When_ w = new When_(), more;
        string[] rest = word;
        bool found = false, end = false;
        for (int n = Math.Min(8, word.Length); n > 0 && !found; n--)
            if (When(string.Join(" ", word.Skip(word.Length - n)), today, out w)) { found = end = true; rest = word.Take(word.Length - n).ToArray(); }
        for (int n = Math.Min(8, word.Length - 1); n > 0 && !found; n--)
            if (When(string.Join(" ", word.Take(n)), today, out w)) { found = true; rest = word.Skip(n).ToArray(); }
        // the other half at the start: "friday dentist 14:00"
        if (end && !w.Exact && w.HasDay != w.HasTime)
            for (int n = Math.Min(5, rest.Length - 1); n > 0; n--)
            {
                if (!When(string.Join(" ", rest.Take(n)), today, out more) || more.Exact || more.HasDay == w.HasDay || more.HasDay == more.HasTime || more.Last != more.Day) continue;
                if (more.HasDay) { w.HasDay = true; w.Day = w.Last = more.Day; w.Week = more.Week; } else if (w.Last == w.Day) { w.HasTime = true; w.From = more.From; w.To = more.To; } else break;
                rest = rest.Skip(n).ToArray();
                break;
            }
        var r = new Words { Title = string.Join(" ", rest).Trim(' ', ',', ';', ':', '-'), Said = found };
        if (w.Exact) { r.Start = w.Start; r.End = w.End; return r; }
        DateTime day = w.HasDay ? w.Day : chosen ?? today;
        if (!w.HasTime) { r.Day = true; r.Start = day; r.End = (w.HasDay ? w.Last : day).AddDays(1); return r; }
        if (day.AddMinutes(w.From) < now) { if (w.Week && day == today) day = day.AddDays(7); else if (!w.HasDay && chosen == null) day = day.AddDays(1); }
        r.Start = day.AddMinutes(w.From); r.End = day.AddMinutes(w.To);
        return r;
    }

    static bool When(string said, DateTime today, out When_ w)
    {
        w = new When_();
        string s = Regex.Replace(said.ToLowerInvariant().Replace(",", " "), " +", " ").Trim(), whole = Regex.Replace(s, " (all[ -]day|ganzt\u00e4gig)$", "");
        int kind, from, to;
        DateTime day, last;
        if (Day(whole, today, false, out day, out kind)) { w.HasDay = true; w.Day = w.Last = day; w.Week = kind == 2; return true; }
        if (Time(s, out from, out to)) { w.HasTime = true; w.From = from; w.To = to; return true; }
        for (int i = s.IndexOf(' '); i > 0; i = s.IndexOf(' ', i + 1))
        {
            string a = s.Substring(0, i), b = s.Substring(i + 1);
            if (Day(a, today, true, out day, out kind) && Time(b, out from, out to) || Time(a, out from, out to) && Day(b, today, true, out day, out kind))
            { w.HasDay = w.HasTime = true; w.Day = w.Last = day; w.Week = kind == 2; w.From = from; w.To = to; return true; }
        }
        foreach (string sep in Between)
            for (int i = whole.IndexOf(sep, StringComparison.Ordinal); i > 0; i = whole.IndexOf(sep, i + 1, StringComparison.Ordinal))
            {
                string a = whole.Substring(0, i).Trim(), b = whole.Substring(i + sep.Length).Trim();
                int kind2;
                kind = 0;
                if (Day(b, today, false, out last, out kind2))
                {
                    var only = Regex.Match(a, @"\A(\d{1,2})\.?\z");                       // 24.-26.12.
                    if (only.Success && kind2 < 2)
                    {
                        int d = int.Parse(only.Groups[1].Value);
                        if (d < 1 || d >= last.Day) continue;
                        day = new DateTime(last.Year, last.Month, d);
                    }
                    else if (!Day(a, today, false, out day, out kind)) continue;
                    if (last < day) if (kind == 1) day = day.AddYears(-1); else last = kind2 == 1 ? last.AddYears(1) : kind2 == 2 ? last.AddDays(7) : last;      // 24.12.-2.1., said on the 27th: since then
                    if (last < day) continue;
                    w.HasDay = true; w.Day = day; w.Last = last; return true;
                }
                // 2026-12-31 22:00 - 2027-01-02 9:00
                When_ x, y;
                if (sep.Length > 1 && a.IndexOf(sep, StringComparison.Ordinal) < 0 && b.IndexOf(sep, StringComparison.Ordinal) < 0 && When(a, today, out x) && When(b, today, out y) && x.HasDay && x.HasTime && y.HasDay && y.HasTime && !x.Exact && !y.Exact)
                {
                    w.Start = x.Day.AddMinutes(x.From); w.End = y.Day.AddMinutes(y.From);
                    if (w.End <= w.Start) continue;
                    w.Exact = w.HasDay = w.HasTime = true; return true;
                }
            }
        return false;
    }

    // minutes of the day; to may be on the next one
    static bool Time(string s, out int from, out int to)
    {
        from = to = 0;
        var m = Regex.Match(s, @"\A(?:(at|from|um|von|ab) )?" + Clock + " ?(?:" + Minus + "|to|until|till|bis) ?" + Clock + @"\z");
        if (m.Success)
        {
            string half = m.Groups[4].Value, half2 = m.Groups[7].Value;
            if (!m.Groups[1].Success && !m.Groups[3].Success && !m.Groups[6].Success && half == "" && half2 == "") return false;           // "chapter 3-4"
            bool one = half == "am" || half == "pm", two = half2 == "am" || half2 == "pm";
            string other = one != two ? one ? half : half2 : "";
            if (!Minute(m, 2, one ? half : two && int.Parse(m.Groups[2].Value) <= 12 ? half2 : "", out from) || !Minute(m, 5, two ? half2 : one && int.Parse(m.Groups[5].Value) <= 12 ? half : "", out to)) return false;
            // 11-1 pm, 11 am-1: over noon
            if (other != "" && to <= from) { if (two && from >= 720) from -= 720; else if (one && to < 720) to += 720; }
            if (from >= 1440) return false;
            if (to == from) to += 60; else if (to < from) to += 1440;
            return true;
        }
        m = Regex.Match(s, @"\A(?:(at|from|um|von|ab) )?" + Clock + @"(?: (?:for |f\u00fcr )?(\d{1,3}) ?(m|min|mins|minutes?|minuten|h|hours?|std|stunden?))?\z");
        if (!m.Success || !m.Groups[1].Success && !m.Groups[3].Success && m.Groups[4].Value == "" || !Minute(m, 2, m.Groups[4].Value, out from) || from >= 1440) return false;
        int length = m.Groups[5].Success ? int.Parse(m.Groups[5].Value) * ("hs".IndexOf(m.Groups[6].Value[0]) >= 0 ? 60 : 1) : 60;
        to = from + length;
        return length > 0;
    }

    static bool Minute(Match m, int at, string half, out int minute)
    {
        int h = int.Parse(m.Groups[at].Value), min = m.Groups[at + 1].Success ? int.Parse(m.Groups[at + 1].Value) : 0;
        minute = 0;
        if (half == "am" || half == "pm") { if (h < 1 || h > 12) return false; h = h % 12 + (half == "pm" ? 12 : 0); }
        if (h > 24 || min > 59 || h == 24 && min > 0) return false;
        minute = h * 60 + min;
        return true;
    }

    // kind: 0 a date with its year (or today), 1 without: the next one, 2 a day of the week. shorts: also "fri", which alone could be anything
    static bool Day(string s, DateTime today, bool shorts, out DateTime day, out int kind)
    {
        s = Regex.Replace(s, @"\A(?:on|am) ", "");
        day = today; kind = 0;
        if (s == "today" || s == "heute") return true;
        if (s == "tomorrow" || s == "morgen") { day = today.AddDays(1); return true; }
        if (s == "day after tomorrow" || s == "\u00fcbermorgen") { day = today.AddDays(2); return true; }
        var m = Regex.Match(s, @"\A(\d{4})-(\d{1,2})-(\d{1,2})\z");
        if (m.Success) return Date(m.Groups[1].Value, int.Parse(m.Groups[2].Value), m.Groups[3].Value, today, out day, out kind);
        m = Regex.Match(s, @"\A(\d{1,2})\. ?(\d{1,2})\. ?(\d{4})?\z");
        if (m.Success) return Date(m.Groups[3].Value, int.Parse(m.Groups[2].Value), m.Groups[1].Value, today, out day, out kind);
        m = Regex.Match(s, @"\A(\d{1,2})(?:\.|st|nd|rd|th)? (?:of )?([^\d\s.]{3,})\.?(?: (\d{4}))?\z");
        if (m.Success) return Date(m.Groups[3].Value, Month(m.Groups[2].Value), m.Groups[1].Value, today, out day, out kind);
        m = Regex.Match(s, @"\A([^\d\s.]{3,})\.? (\d{1,2})(?:st|nd|rd|th)?(?: (\d{4}))?\z");
        if (m.Success) return Date(m.Groups[3].Value, Month(m.Groups[1].Value), m.Groups[2].Value, today, out day, out kind);
        string name = s.TrimEnd('.');
        for (int i = 0; i < 7; i++)
            foreach (var c in Cultures)
            {
                string full = c.DateTimeFormat.GetDayName(today.AddDays(i).DayOfWeek).ToLowerInvariant();
                if (name != full && !(shorts && name.Length >= 2 && full.StartsWith(name, StringComparison.Ordinal))) continue;
                day = today.AddDays(i); kind = 2;
                return true;
            }
        return false;
    }

    static CultureInfo[] Cultures { get { return new[] { CultureInfo.InvariantCulture, CultureInfo.CurrentCulture }; } }

    static int Month(string s)
    {
        for (int i = 1; i <= 12; i++) foreach (var c in Cultures) if (new[] { c.DateTimeFormat.GetMonthName(i), c.DateTimeFormat.MonthGenitiveNames[i - 1] }.Any(n => n.ToLowerInvariant().StartsWith(s, StringComparison.Ordinal))) return i;
        return 0;
    }

    static bool Date(string year, int month, string day, DateTime today, out DateTime date, out int kind)
    {
        int y = year == "" ? today.Year : int.Parse(year), d = int.Parse(day);
        kind = year == "" ? 1 : 0;
        date = today;
        if (y < 1971 || y > 2200 || month < 1 || month > 12 || d < 1) return false;
        if (year == "" && (month < today.Month || month == today.Month && d < today.Day)) y++;
        if (d > DateTime.DaysInMonth(y, month)) return false;
        date = new DateTime(y, month, d);
        return true;
    }
}

// One event as the server has it (VEVENT, RFC 5545)
public sealed class Appointment : IcsItem
{
    public string Title = "", Why = "";                                               // Why: "repeats", "guests": it is only shown here
    public DateTime Start, End;                                                       // times of this PC; of whole days the end is the day after
    public bool Day;

    Appointment(List<string> all, int begin, int end) : base(all, begin, end) { Look(); }

    // null: there is no event in it that madomakase understands
    public static Appointment Read(string text)
    {
        var all = Unfold(text);
        int begin = all.FindIndex(l => Is(l, "BEGIN:VEVENT")), end = begin < 0 ? -1 : all.FindIndex(begin, l => Is(l, "END:VEVENT"));
        if (end < 0) return null;
        var x = new Appointment(all, begin, end);
        if (x.Start == DateTime.MinValue) return null;
        if (all.Count(l => Is(l, "BEGIN:VEVENT")) > 1 || x.Get("RRULE") != null || x.Get("RDATE") != null || x.Get("RECURRENCE-ID") != null) x.Why = "repeats";
        else if (x.Get("ATTENDEE") != null) x.Why = "guests";
        return x;
    }

    public static string WhyNot(string text) { try { var x = Read(text); return x == null ? "repeats" : x.Why; } catch (ArgumentException) { return "repeats"; } }
    public static string Tidy(string title) { title = Clean(title); return title.Length > 300 ? title.Substring(0, 300) : title; }

    public static Appointment New(string uid)
    {
        return new Appointment(new List<string> { "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//madomakase//Calendar//EN", "BEGIN:VEVENT", "UID:" + uid, "CREATED:" + TaskSync.Utc(Now), "END:VEVENT", "END:VCALENDAR" }, 3, 6);
    }

    void Look()
    {
        Uid = Value("UID");
        Title = Clean(Ics.Plain(Value("SUMMARY")));
        var l = Get("LAST-MODIFIED") ?? Get("DTSTAMP");
        var m = l == null ? null : Ics.Time(l, l.Value);
        Changed = m == null || m.Wall.Year < 1971 || m.Wall.Year > 2200 ? 0 : TaskSync.Ms(m.Local(m.Wall));
        Start = End = DateTime.MinValue;
        // as the bar shows it, so that both mean the same
        Ics.Events(string.Join("\n", new[] { "BEGIN:VEVENT" }.Concat(lines.Skip(from + 1).Take(to - from - 1).Where(x => !Regex.IsMatch(x, @"\A(RRULE|RDATE|EXDATE|RECURRENCE-ID|STATUS)[:;]", RegexOptions.IgnoreCase))).Concat(new[] { "END:VEVENT" })),
            new DateTime(1971, 1, 1), new DateTime(2201, 1, 1), (s, e, day, t, p) => { Start = s; End = e; Day = day; });
    }

    public void SetTitle(string title) { if (title != Title) Set("SUMMARY", "SUMMARY:" + Escape(title)); Title = title; }

    public void SetWhen(DateTime start, DateTime end, bool day)
    {
        // seconds do not show on the bar: not a change
        if (day == Day && start == Minutes(Start) && end == Minutes(End)) return;
        const string date = "yyyyMMdd";
        Func<DateTime, string> of = t => day ? ";VALUE=DATE:" + t.ToString(date, CultureInfo.InvariantCulture) : ":" + TaskSync.Utc(TaskSync.Ms(t));
        Drop("DURATION");
        Set("DTSTART", "DTSTART" + of(start));
        Set("DTEND", "DTEND" + of(end));
        // alarms count from the start and move along, but not those that were set for a moment of their own
        for (int i = to - 1; i > from; i--)
        {
            if (!Is(lines[i], "BEGIN:VALARM")) continue;
            int stop = lines.FindIndex(i, l => Is(l, "END:VALARM"));
            if (stop < 0 || stop > to || !lines.Skip(i).Take(stop - i).Any(l => Name(l) == "TRIGGER" && l.ToUpperInvariant().Contains("DATE-TIME"))) continue;
            lines.RemoveRange(i, stop - i + 1);
            to -= stop - i + 1;
        }
        Start = start; End = end; Day = day;
    }
    static DateTime Minutes(DateTime t) { return t.AddTicks(-(t.Ticks % TimeSpan.TicksPerMinute)); }
}
