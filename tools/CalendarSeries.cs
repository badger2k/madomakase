// CalendarSeries: an event as the server has it, with all that belongs to it: the event, and the single ones of a series that were changed. One of
// a series can be changed or taken out alone, from one on, or all of them; so that other apps read the same, it is written the way RFC 5545
// says: EXDATE for one that is left out, RECURRENCE-ID for one that is different, UNTIL and a new series for "from here on".
// A series has its times in a time zone and not in UTC, or it would be an hour off for half of the year.
// Used by CalendarEdit.cs (what is changed) and Calendar.cs (what is shown). Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

// how a time is written: a day, in UTC, in a zone, or as the clock on the wall shows it wherever one is. Wall: the time there
sealed class IcsForm
{
    public bool Day; public TimeZoneInfo Zone; public string Id = "";
    public static readonly IcsForm Days = new IcsForm { Day = true }, Utc = new IcsForm { Zone = TimeZoneInfo.Utc };

    public static IcsForm Of(Ics.Line l)
    {
        var m = l == null ? null : Ics.Time(l, l.Value);
        if (m == null) return Utc;
        string id;
        return m.Day ? Days : new IcsForm { Zone = m.Zone, Id = l.With.TryGetValue("TZID", out id) && !l.Value.TrimEnd().EndsWith("Z", StringComparison.Ordinal) ? id : "" };
    }

    public DateTime Wall(DateTime local)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (Day || Zone == null) return local;
        if (TimeZoneInfo.Local.IsInvalidTime(local)) local = local.AddHours(1);
        return DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(local, TimeZoneInfo.Local, Zone), DateTimeKind.Unspecified);
    }
    public DateTime Local(DateTime wall) { return new Ics.Moment { Wall = wall, Zone = Zone, Day = Day }.Local(wall); }

    // what follows the name of the line
    public string Write(DateTime wall)
    {
        if (Day) return ";VALUE=DATE:" + wall.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        string t = wall.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);
        if (Id != "") return ";TZID=" + (Regex.IsMatch(Id, "[:;,]") ? "\"" + Id + "\"" : Id) + ":" + t;
        return ":" + t + (Zone == null ? "" : "Z");
    }

    // ---- the zone of this PC, and what it is like, for apps that do not know its name
    [DllImport("icu.dll", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
    static extern int ucal_getTimeZoneIDForWindowsID(string id, int length, [MarshalAs(UnmanagedType.LPStr)] string region, StringBuilder name, int room, ref int status);
    static string here;
    public static IcsForm Here
    {
        get
        {
            if (here == null)
            {
                string win = TimeZoneInfo.Local.Id, found = win;
                try
                {
                    var b = new StringBuilder(128);
                    int status = 0;
                    if (ucal_getTimeZoneIDForWindowsID(win, win.Length, RegionInfo.CurrentRegion.TwoLetterISORegionName, b, b.Capacity, ref status) > 0 && status <= 0) found = b.ToString();
                }
                catch (DllNotFoundException) { }                                       // an old Windows: its own name for it
                catch (EntryPointNotFoundException) { }
                here = found;
            }
            return new IcsForm { Zone = TimeZoneInfo.Local, Id = here };
        }
    }

    static string Offset(TimeSpan t) { return (t < TimeSpan.Zero ? "-" : "+") + t.ToString("hhmm", CultureInfo.InvariantCulture); }
    static IEnumerable<string> Part(string name, TimeSpan before, TimeSpan after, TimeZoneInfo.TransitionTime? at)
    {
        string rule = null;
        var start = new DateTime(1970, 1, 1);
        if (at != null)
        {
            var a = at.Value;
            if (a.IsFixedDateRule) { start = new DateTime(1970, a.Month, Math.Min(a.Day, 28)); rule = ";BYMONTHDAY=" + start.Day; }
            else
            {
                start = new DateTime(1970, a.Month, 1);
                start = start.AddDays(((int)a.DayOfWeek - (int)start.DayOfWeek + 7) % 7 + 7 * (a.Week - 1));
                while (start.Month != a.Month) start = start.AddDays(-7);
                rule = ";BYDAY=" + (a.Week == 5 ? "-1" : a.Week.ToString(CultureInfo.InvariantCulture)) + Ics.Names[(int)a.DayOfWeek];
            }
            rule = "RRULE:FREQ=YEARLY;BYMONTH=" + a.Month + rule;
            start += a.TimeOfDay.TimeOfDay;
        }
        yield return "BEGIN:" + name;
        yield return "DTSTART:" + start.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);
        yield return "TZOFFSETFROM:" + Offset(before);
        yield return "TZOFFSETTO:" + Offset(after);
        if (rule != null) yield return rule;
        yield return "END:" + name;
    }
    public static List<string> Zone_()
    {
        var z = TimeZoneInfo.Local;
        var rule = z.GetAdjustmentRules().FirstOrDefault(r => r.DateStart <= DateTime.Today && r.DateEnd >= DateTime.Today && r.DaylightDelta != TimeSpan.Zero);
        TimeSpan normal = z.BaseUtcOffset, summer = rule == null ? normal : normal + rule.DaylightDelta;
        var all = new List<string> { "BEGIN:VTIMEZONE", "TZID:" + Here.Id };
        all.AddRange(Part("STANDARD", summer, normal, rule == null ? (TimeZoneInfo.TransitionTime?)null : rule.DaylightTransitionEnd));
        if (rule != null) all.AddRange(Part("DAYLIGHT", normal, summer, rule.DaylightTransitionStart));
        all.Add("END:VTIMEZONE");
        return all;
    }
}

// what is to be changed; null: as it was
public sealed class EventChange
{
    public string Title, Place, Colour, Notes, Kind;                                   // Kind: how it repeats, see EventRule
    public bool? Blocked;
    public List<string[]> People;                                                      // { name, file of the contact }
    public bool HasNotice; public int? Notice;
    public List<int> Days = new List<int>(); public DateTime? Until;
    public Func<DateTime, bool> Free;                                                  // days that a series on working days leaves out (WorkTime.cs); null: none
    public bool When, Day; public DateTime Start, End, Before;                          // times of this PC. Before: when the one that was changed began

    // like: only what is still the same as there. One of a series that has a title of its own keeps it
    internal void To(Appointment x, Appointment like)
    {
        if (Title != null && (like == null || x.Title == like.Title)) x.SetTitle(Title);
        if (Place != null && (like == null || x.Place == like.Place)) x.SetPlace(Place);
        if (Colour != null && (like == null || x.Colour == like.Colour)) x.SetColour(Colour);
        if (Notes != null && (like == null || x.Notes == like.Notes)) x.SetNotes(Notes);
        if (Blocked != null && (like == null || x.Blocked == like.Blocked)) x.SetBlocked(Blocked.Value);
        if (People != null && (like == null || Names(x) == Names(like))) x.SetPeople(People);
        if (HasNotice && (like == null || x.Notices.SequenceEqual(like.Notices))) x.SetNotice(Notice);
    }
    static string Names(Appointment x) { return string.Join("\n", x.People.Select(p => p[0])); }
}

// RRULE, and the words the widget has for it: "daily", "weekdays", "weekly", "biweekly", "monthly", "yearly", "" not at all, "other"
sealed class EventRule
{
    readonly List<KeyValuePair<string, string>> parts = new List<KeyValuePair<string, string>>();
    public EventRule(string rule) { foreach (string p in (rule ?? "").ToUpperInvariant().Split(';')) { int eq = p.IndexOf('='); if (eq > 0) parts.Add(new KeyValuePair<string, string>(p.Substring(0, eq).Trim(), p.Substring(eq + 1).Trim())); } }
    public string this[string key]
    {
        get { return parts.Where(p => p.Key == key).Select(p => p.Value).FirstOrDefault() ?? ""; }
        set
        {
            int at = parts.FindIndex(p => p.Key == key);
            if (value == "") { if (at >= 0) parts.RemoveAt(at); return; }
            var n = new KeyValuePair<string, string>(key, value);
            if (at >= 0) parts[at] = n; else parts.Add(n);
        }
    }
    // a kind as mado says it, still in English: Lang.X translates it
    public static string Words(string kind)
    {
        switch (kind)
        {
            case "daily": return "Every day";
            case "weekdays": return "Working days";
            case "weekly": return "Every week";
            case "biweekly": return "Every 2 weeks";
            case "monthly": return "Every month";
            case "yearly": return "Every year";
            default: return "Repeats";
        }
    }
    public override string ToString() { return string.Join(";", parts.Select(p => p.Key + "=" + p.Value)); }
    bool Only(params string[] keys) { return parts.All(p => p.Key == "FREQ" || p.Key == "WKST" || p.Key == "UNTIL" || p.Key == "COUNT" || p.Key == "INTERVAL" || keys.Contains(p.Key)); }
    int Every { get { int n; return this["INTERVAL"] == "" ? 1 : int.TryParse(this["INTERVAL"], NumberStyles.None, CultureInfo.InvariantCulture, out n) ? n : 0; } }

    const string Working = "MO,TU,WE,TH,FR";
    static string DayList(IEnumerable<int> days) { return string.Join(",", days.Distinct().OrderBy(d => (d + 6) % 7).Select(d => Ics.Names[d])); }
    // the days of a week it is on; empty: some rule that is more than that
    public List<int> Days { get { var d = this["BYDAY"].Split(',').Select(x => Array.IndexOf(Ics.Names, x)).ToList(); return d.Contains(-1) ? new List<int>() : d; } }

    // the 31st is not in each month: then the last day before it
    static void MonthDay(EventRule r, DateTime start)
    {
        r["BYSETPOS"] = "";
        if (start.Day <= 28) { r["BYMONTHDAY"] = ""; return; }
        r["BYMONTHDAY"] = start.Day == 31 ? "-1" : string.Join(",", Enumerable.Range(28, start.Day - 27));
        if (start.Day < 31) r["BYSETPOS"] = "-1";
    }
    static void YearDay(EventRule r, DateTime start, bool day)
    {
        bool leap = day && start.Month == 2 && start.Day == 29;
        r["BYMONTH"] = leap ? "2" : ""; r["BYMONTHDAY"] = leap ? "-1" : "";
    }

    public static EventRule Make(string kind, List<int> days, DateTime start, bool day)
    {
        var r = new EventRule("");
        if (kind == "daily") r["FREQ"] = "DAILY";
        else if (kind == "weekdays") { r["FREQ"] = "WEEKLY"; r["BYDAY"] = Working; }
        else if (kind == "weekly" || kind == "biweekly")
        {
            r["FREQ"] = "WEEKLY";
            if (kind == "biweekly") r["INTERVAL"] = "2";
            if (days.Count > 1) r["BYDAY"] = DayList(days);
        }
        else if (kind == "monthly") { r["FREQ"] = "MONTHLY"; MonthDay(r, start); }
        else if (kind == "yearly") { r["FREQ"] = "YEARLY"; YearDay(r, start, day); }
        else throw new InvalidOperationException("That did not work");
        return r;
    }

    public string Kind(DateTime start, bool day)
    {
        string f = this["FREQ"], by = this["BYMONTHDAY"], one = start.Day.ToString(CultureInfo.InvariantCulture);
        if (f == "DAILY" && Every == 1 && Only()) return "daily";
        if ((f == "DAILY" || f == "WEEKLY") && Every == 1 && Only("BYDAY") && DayList(Days.DefaultIfEmpty(0)) == Working) return "weekdays";
        if (f == "WEEKLY" && (Every == 1 || Every == 2) && Only("BYDAY") && (this["BYDAY"] == "" || Days.Contains((int)start.DayOfWeek))) return Every == 1 ? "weekly" : "biweekly";
        if (f == "MONTHLY" && Every == 1 && Only("BYMONTHDAY", "BYSETPOS"))
        {
            var like = Make("monthly", new List<int>(), start, day);
            if (like["BYMONTHDAY"] == by && like["BYSETPOS"] == this["BYSETPOS"] || this["BYSETPOS"] == "" && (by == "" || by == one)) return "monthly";
        }
        if (f == "YEARLY" && Every == 1 && Only("BYMONTH", "BYMONTHDAY") && (this["BYMONTH"] == "" || this["BYMONTH"] == start.Month.ToString(CultureInfo.InvariantCulture))
            && (by == "" || by == one || by == "-1" && day && start.Month == 2 && start.Day == 29)) return "yearly";
        return "other";
    }

    // the same rule for a series that begins on another day
    public void Move(DateTime from, DateTime to, bool day)
    {
        int by = (to.Date - from.Date).Days;
        if (by == 0) return;
        string kind = Kind(from, day);
        if (kind == "weekdays") throw new InvalidOperationException("It is on each working day: only its time can be changed for all");
        if (kind == "monthly") { MonthDay(this, to); return; }
        if (kind == "yearly") { YearDay(this, to, day); return; }
        if (this["FREQ"] == "WEEKLY" && Only("BYDAY"))
        {
            if (this["BYDAY"] == "") return;
            if (Days.Count > 0)
            {
                Func<int, int> next = d => ((d + by) % 7 + 7) % 7;
                this["BYDAY"] = DayList(Days.Select(next));
                // with every other week it counts where a week begins
                if (Every != 1) this["WKST"] = Ics.Names[next(this["WKST"] == "" ? 1 : Math.Max(0, Array.IndexOf(Ics.Names, this["WKST"])))];
                return;
            }
        }
        if (this["FREQ"] == "DAILY" && Only()) return;
        // the second Tuesday, the last Friday
        var m = Regex.Match(this["BYDAY"], @"\A([+-]?\d)([A-Z]{2})\z");
        if (this["FREQ"] == "MONTHLY" && Only("BYDAY") && m.Success)
        {
            bool last = m.Groups[1].Value.StartsWith("-", StringComparison.Ordinal);
            int left = DateTime.DaysInMonth(to.Year, to.Month) - to.Day;
            this["BYDAY"] = (last ? -(left / 7 + 1) : (to.Day - 1) / 7 + 1).ToString(CultureInfo.InvariantCulture) + Ics.Names[(int)to.DayOfWeek];
            return;
        }
        if (this["FREQ"] == "MONTHLY" && Only("BYMONTHDAY") && this["BYMONTHDAY"] == from.Day.ToString(CultureInfo.InvariantCulture)) { MonthDay(this, to); return; }
        throw new InvalidOperationException("This series cannot be moved to another day as a whole. Move only this one");
    }
}

public sealed class Series
{
    readonly List<string> head = new List<string>();                                   // what is around the events
    public Appointment Main;                                                           // null: only single ones of a series, as somebody invited to one of them has it
    public readonly List<Appointment> Single = new List<Appointment>();
    readonly HashSet<Appointment> touched = new HashSet<Appointment>();
    const string Meanwhile = CalendarEdit.Meanwhile;

    Series() { }
    public static Series New(string uid) { return new Series { Main = Appointment.New(uid) }.With("BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//madomakase//Calendar//EN"); }
    Series With(params string[] lines) { head.AddRange(lines); return this; }

    // null: no event in it that madomakase understands
    public static Series Read(string text)
    {
        var s = new Series();
        List<string> one = null;
        int inside = 0;
        foreach (string l in IcsItem.Unfold(text))
        {
            if (one == null)
            {
                if (IcsItem.Is(l, "BEGIN:VEVENT")) { one = new List<string> { l }; inside = 0; }
                else if (!IcsItem.Is(l, "END:VCALENDAR")) s.head.Add(l);
                continue;
            }
            one.Add(l);
            if (Regex.IsMatch(l, @"\ABEGIN:", RegexOptions.IgnoreCase)) inside++;
            else if (IcsItem.Is(l, "END:VEVENT") && inside == 0)
            {
                var x = Appointment.Of(one);
                one = null;
                if (x.Start == DateTime.MinValue) return null;
                if (x.Get("RECURRENCE-ID") != null) s.Single.Add(x); else if (s.Main == null) s.Main = x; else return null;
            }
            else if (Regex.IsMatch(l, @"\AEND:", RegexOptions.IgnoreCase)) inside--;
        }
        return s.Main == null && s.Single.Count == 0 ? null : s;
    }
    public static Series Try(string text) { try { return Read(text); } catch (ArgumentException) { return null; } }

    public string Write() { return Write(true); }
    string Write(bool send)
    {
        long now = TaskSync.Ms(DateTime.Now);
        var all = new List<string>(head);
        foreach (var x in (Main == null ? new Appointment[0] : new[] { Main }).Concat(Single)) { if (send && (x == Main || touched.Contains(x))) x.Stamp(now); all.AddRange(x.Block()); }
        // the zone this PC is in, if a time names it
        string id = IcsForm.Here.Id;
        if (all.Any(l => l.Contains(";TZID=" + id + ":")) && !all.Any(l => IcsItem.Is(l, "TZID:" + id))) all.InsertRange(Math.Max(1, all.FindIndex(l => IcsItem.Is(l, "BEGIN:VEVENT"))), IcsForm.Zone_());
        all.Add("END:VCALENDAR");
        return IcsItem.Folded(all);
    }

    // ---------------------------------------------------------------- the ones of a series, by when each would be: "slot"
    IcsForm Form { get { return IcsForm.Of(Main.Get("DTSTART")); } }
    static DateTime Minute(DateTime t) { return t.AddTicks(-(t.Ticks % TimeSpan.TicksPerMinute)); }
    static bool Same(DateTime a, DateTime b) { return Minute(a) == Minute(b); }
    static DateTime Slot(Appointment single) { var l = single.Get("RECURRENCE-ID"); var m = Ics.Time(l, l.Value); return m == null ? DateTime.MinValue : m.Local(m.Wall); }
    public Appointment At(DateTime slot) { return Single.FirstOrDefault(x => Same(Slot(x), slot)) ?? Main; }
    public bool Repeats { get { return Main == null || Main.Rule != "" || Main.Get("RDATE") != null || Single.Count > 0; } }

    // as the clock there shows them, also those that were left out
    static IEnumerable<DateTime> Walls(Appointment main, DateTime last)
    {
        var l = main.Get("DTSTART");
        var m = Ics.Time(l, l.Value);
        return main.Rule == "" ? new[] { m.Wall } : Ics.Repeat(m, main.Rule, last);
    }
    // how it repeats, in the words of EventRule; "" : it does not
    public string Kind { get { return Main == null ? "other" : Main.Rule == "" ? Repeats ? "other" : "" : new EventRule(Main.Rule).Kind(Form.Wall(Main.Start), Main.Day); } }
    public List<int> Days { get { return Main == null || Main.Rule == "" ? new List<int>() : new EventRule(Main.Rule).Days; } }
    // the day of the last one; null: it goes on and on
    public DateTime? Last
    {
        get
        {
            if (Main == null || Main.Rule == "") return null;
            var r = new EventRule(Main.Rule);
            if (r["COUNT"] == "" && r["UNTIL"] == "") return null;
            var f = Form;
            var all = Walls(Main, new DateTime(2201, 1, 1)).Take(20000).ToList();
            return all.Count == 0 ? (DateTime?)null : f.Local(all[all.Count - 1]).Date;
        }
    }

    // lines of times: EXDATE and RDATE may have several in one, and there may be several of them
    static List<Ics.Moment> Moments(Appointment x, string name) { return x.All(name).SelectMany(l => l.Value.Split(',').Select(v => Ics.Time(l, v.Split('/')[0]))).Where(m => m != null).ToList(); }
    static void SetMoments(Appointment x, string name, IcsForm f, IEnumerable<DateTime> walls)
    {
        x.Remove(name);
        foreach (var w in walls.Distinct().OrderBy(w => w)) x.Add(name + f.Write(w));
    }

    void LeaveOut(DateTime slot)
    {
        var f = Form;
        // as it is written there, so that it is the same one to every app
        var wall = Walls(Main, slot.AddDays(3)).Concat(Moments(Main, "RDATE").Select(m => f.Wall(m.Local(m.Wall)))).Where(w => Same(f.Local(w), slot)).Take(1).ToList();
        if (wall.Count == 0) throw new InvalidOperationException(Meanwhile);
        SetMoments(Main, "EXDATE", f, Moments(Main, "EXDATE").Select(m => m.Day ? m.Wall : f.Wall(m.Local(m.Wall))).Concat(wall));
    }

    // ends before that one
    void EndBefore(DateTime slot)
    {
        var f = Form;
        var r = new EventRule(Main.Rule);
        r["COUNT"] = "";
        DateTime wall = f.Day ? slot.Date.AddDays(-1) : f.Wall(slot).AddSeconds(-1);
        r["UNTIL"] = f.Day ? wall.ToString("yyyyMMdd", CultureInfo.InvariantCulture) : f.Zone == null ? IcsForm_(wall) : TaskSync.Utc(TaskSync.Ms(slot.AddSeconds(-1)));
        Main.SetRule(r.ToString());
        Keep(t => t < slot);
    }
    static string IcsForm_(DateTime wall) { return wall.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture); }
    void Keep(Func<DateTime, bool> want)
    {
        var f = Form;
        foreach (string name in new[] { "EXDATE", "RDATE" })
            if (Main.Get(name) != null) SetMoments(Main, name, f, Moments(Main, name).Where(m => want(m.Local(m.Wall))).Select(m => m.Day ? m.Wall : f.Wall(m.Local(m.Wall))));
        Single.RemoveAll(x => !want(Slot(x)));
    }
    int Index(DateTime slot)
    {
        var f = Form;
        int n = 0;
        foreach (var w in Walls(Main, slot.AddDays(3))) { if (Same(f.Local(w), slot)) return n; n++; }
        throw new InvalidOperationException(Meanwhile);
    }
    bool Empty { get { if (Single.Count > 0) return false; bool any = false; Ics.Events(Write(false), new DateTime(1971, 1, 1), new DateTime(2201, 1, 1), (s, e, d, t, p, r, c) => any = true); return !any; } }

    // ---------------------------------------------------------------- changing
    // which: "one", "after" (this one and those after it), "" all. slot: which one it was. Gives the new series that goes on from here, or null
    public Series Change(string which, DateTime slot, EventChange e)
    {
        if (Main == null) { One(slot, e); return null; }
        if (!Repeats) { All(Main.Start, e); return null; }
        if (which == "one") { One(slot, e); return null; }
        if (which == "after" && Main.Rule != "" && Index(slot) > 0)
        {
            var rest = After(slot);
            rest.All(slot, e);
            EndBefore(slot);
            return rest;
        }
        All(slot, e);
        return null;
    }

    // true: nothing is left of it
    public bool Remove(string which, DateTime slot)
    {
        if (Main == null) { Single.RemoveAll(x => Same(Slot(x), slot)); return Single.Count == 0; }
        if (!Repeats || which != "one" && which != "after") return true;
        if (which == "after" && Main.Rule != "") { if (Index(slot) == 0) return true; EndBefore(slot); }
        else { LeaveOut(slot); Single.RemoveAll(x => Same(Slot(x), slot)); }
        return Empty;
    }

    // one of them as an event of its own, for another calendar or as a copy
    public Series Alone(DateTime slot, string uid)
    {
        var x = Repeats ? At(slot) : Main;
        var s = new Series { Main = Appointment.Of(x.Block()) };
        s.head.AddRange(head);
        if (x == Main && Repeats) s.Main.SetWhen(slot, slot + (Main.End - Main.Start), Main.Day);
        s.Main.Remove("RRULE", "RDATE", "EXDATE", "RECURRENCE-ID", "UID", "SEQUENCE", "CREATED");
        s.Main.Add("UID:" + uid);
        return s;
    }
    public Series Copy(string uid)
    {
        var s = Read(Write());
        foreach (var x in s.Single.Concat(new[] { s.Main }).Where(x => x != null)) { x.Remove("UID"); x.Add("UID:" + uid); }
        return s;
    }

    Series After(DateTime slot)
    {
        int before = Index(slot);
        var s = Copy(Guid.NewGuid().ToString());
        var r = new EventRule(s.Main.Rule);
        int count;
        if (int.TryParse(r["COUNT"], NumberStyles.None, CultureInfo.InvariantCulture, out count)) r["COUNT"] = Math.Max(1, count - before).ToString(CultureInfo.InvariantCulture);
        s.Keep(t => t >= slot);
        s.Main.SetWhen(slot, slot + (Main.End - Main.Start), Main.Day);
        s.Main.SetRule(r.ToString());
        return s;
    }

    void One(DateTime slot, EventChange e)
    {
        var x = Single.FirstOrDefault(s => Same(Slot(s), slot));
        if (x == null)
        {
            if (Main == null) throw new InvalidOperationException(Meanwhile);
            var f = Form;
            var wall = Walls(Main, slot.AddDays(3)).Concat(Moments(Main, "RDATE").Select(m => f.Wall(m.Local(m.Wall)))).Where(w => Same(f.Local(w), slot)).Take(1).ToList();
            if (wall.Count == 0) throw new InvalidOperationException(Meanwhile);
            x = Appointment.Of(Main.Block());
            x.Remove("RRULE", "RDATE", "EXDATE");
            x.SetWhen(slot, slot + (Main.End - Main.Start), Main.Day);
            x.Add("RECURRENCE-ID" + f.Write(wall[0]));
            Single.Add(x);
        }
        touched.Add(x);
        if (e.When) x.SetWhen(e.Start, e.End, e.Day);
        e.To(x, null);
    }

    void All(DateTime slot, EventChange e)
    {
        var was = Appointment.Of(Main.Block());
        var f = Form;
        bool worked = Kind == "weekdays";
        if (e.When) Move(slot, e);
        if (e.Kind != null && e.Kind != "other") Repeat(e);
        // left out and changed ones go along: the third one stays the third
        if (Main.Get("EXDATE") != null || Main.Get("RDATE") != null || Single.Count > 0)
        {
            var g = Form;
            bool counted = e.Kind == null || e.Kind == "other";
            var last = Moments(Main, "EXDATE").Select(m => m.Wall).Concat(Single.Select(Slot)).DefaultIfEmpty(was.Start).Max().AddDays(3);
            List<DateTime> old = Walls(was, last).ToList(), now = Walls(Main, last.AddDays(70)).Take(old.Count + 70).ToList();
            Func<DateTime, DateTime?> goes = local =>
            {
                int n = old.FindIndex(w => f.Day ? w.Date == local.Date : Same(f.Local(w), local));
                if (n < 0) return null;
                if (counted) return n < now.Count ? now[n] : (DateTime?)null;
                int day = now.FindIndex(w => w.Date == old[n].Date);
                return day < 0 ? (DateTime?)null : now[day];
            };
            SetMoments(Main, "EXDATE", g, Moments(Main, "EXDATE").Select(m => goes(m.Local(m.Wall))).Where(w => w != null).Select(w => w.Value));
            if (Main.Get("RDATE") != null)
            {
                TimeSpan by = Main.Start - was.Start;
                SetMoments(Main, "RDATE", g, Moments(Main, "RDATE").Select(m => m.Local(m.Wall)).Select(t => g.Day ? (t + by).Date : g.Wall(was.Day ? t.Date + Main.Start.TimeOfDay : t + by)));
            }
            foreach (var x in Single.ToList())
            {
                var to = goes(Slot(x));
                if (to == null) { Single.Remove(x); continue; }
                x.Remove("RECURRENCE-ID");
                x.Add("RECURRENCE-ID" + g.Write(to.Value));
                e.To(x, was);
                touched.Add(x);
            }
        }
        if (e.Free != null && e.Kind != null && e.Kind != "other" && (worked || e.Kind == "weekdays")) LeaveFree(e);
        e.To(Main, null);
    }

    // Working days without the holidays. A rule cannot say that, so they are left out one by one, for some years, as every app understands it.
    // What is past stays as it was
    public const int Ahead = 5;
    void LeaveFree(EventChange e)
    {
        var f = Form;
        DateTime today = DateTime.Today, last = (Main.Start > today ? Main.Start : today).AddYears(Ahead).Date;
        // those of before go: it may be on all days now
        var out_ = Moments(Main, "EXDATE").Select(m => m.Day ? m.Wall : f.Wall(m.Local(m.Wall))).Where(w => w.Date < today || !e.Free(w.Date)).ToList();
        if (Kind == "weekdays") out_.AddRange(Walls(Main, last.AddDays(1)).TakeWhile(w => w.Date <= last).Where(w => w.Date >= today && e.Free(w.Date)));
        SetMoments(Main, "EXDATE", f, out_);
    }

    void Move(DateTime slot, EventChange e)
    {
        var f = Form;
        bool day = Main.Day;
        // how far the one that was moved went, which may be a single one that was somewhere else already
        DateTime began = e.Before == DateTime.MinValue ? slot : e.Before, to = e.Day != day ? e.Start : slot + (e.Start - began);
        TimeSpan length = e.End - e.Start;
        if (!Repeats) { Main.SetWhen(e.Start, e.End, e.Day); return; }
        if (e.Day == day && to == slot && length == Main.End - Main.Start) return;
        var g = e.Day ? IcsForm.Days : day ? IcsForm.Here : f;
        DateTime a = f.Wall(slot), b = g.Wall(to), first = f.Wall(Main.Start), start;
        var r = new EventRule(Main.Rule);
        if (r["FREQ"] == "YEARLY" && b.Year != a.Year) start = b;                       // another year in the text: from then on
        else if (r["FREQ"] == "YEARLY" && r.Kind(first, day) == "yearly")
        {
            int year = first.Year;
            if (b.Month == 2 && b.Day == 29) while (!DateTime.IsLeapYear(year)) year++;
            start = new DateTime(year, b.Month, b.Day) + b.TimeOfDay;
        }
        else if (r["FREQ"] == "MONTHLY" && r.Kind(first, day) == "monthly" && b.Month == a.Month && b.Year == a.Year && b.Date != a.Date)
        {
            while (DateTime.DaysInMonth(first.Year, first.Month) < b.Day) first = first.AddDays(1 - first.Day).AddMonths(1);
            start = new DateTime(first.Year, first.Month, b.Day) + b.TimeOfDay;
        }
        else start = first.Date.AddDays((b.Date - a.Date).Days) + b.TimeOfDay;
        if (r["FREQ"] != "")
        {
            r.Move(f.Wall(Main.Start), start, day);
            string until = r["UNTIL"];
            if (until != "")
            {
                var u = Ics.Time(new Ics.Line(), until);
                var d = u == null ? DateTime.MaxValue.Date.AddDays(-9) : (u.Day ? u.Wall : u.Zone == null ? u.Wall : f.Day ? u.Wall : f.Wall(u.Local(u.Wall))).Date.AddDays((start.Date - f.Wall(Main.Start).Date).Days);
                if (u != null) r["UNTIL"] = Until(g, d);
            }
        }
        DateTime from = g.Local(start);
        Main.SetWhen(from, g.Day ? from + length : g.Local(start + (g.Wall(to + length) - b)), e.Day, g);
        if (Main.Rule != "") Main.SetRule(r.ToString());
    }

    // to the end of that day
    static string Until(IcsForm f, DateTime day)
    {
        if (f.Day) return day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var end = day.Date.AddDays(1).AddSeconds(-1);
        return f.Zone == null ? IcsForm_(end) : TaskSync.Utc(TaskSync.Ms(f.Local(end)));
    }

    void Repeat(EventChange e)
    {
        if (e.Kind == "") { Main.SetRule(""); return; }
        DateTime start = Main.Start;
        TimeSpan length = Main.End - start;
        var days = e.Days.Where(d => d >= 0 && d < 7).Distinct().ToList();
        if (e.Kind == "weekdays") days = new List<int> { 1, 2, 3, 4, 5 };
        // it begins on a day it is on
        if (days.Count > 0 && (e.Kind == "weekly" || e.Kind == "biweekly" || e.Kind == "weekdays")) while (!days.Contains((int)start.DayOfWeek) || e.Kind == "weekdays" && e.Free != null && start >= DateTime.Today && e.Free(start.Date)) start = start.AddDays(1);
        var f = Form;
        Main.SetWhen(start, start + length, Main.Day, Main.Day ? IcsForm.Days : f.Id == "" ? IcsForm.Here : f);
        f = Form;
        var r = EventRule.Make(e.Kind, days, f.Wall(start), Main.Day);
        if (e.Until != null)
        {
            if (e.Until.Value.Date < start.Date) throw new InvalidOperationException("It ends before it begins, or lasts too long");
            r["UNTIL"] = Until(f, e.Until.Value.Date);
        }
        Main.SetRule(r.ToString());
    }
}
