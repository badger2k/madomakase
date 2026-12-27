// TaskSync: the bar's tasks on other devices, too: a list of tasks on a CalDAV server (Nextcloud, Fastmail, mailbox.org, Radicale on a PC
// of one's own ...), which other PCs with madomakase and apps on a phone (Tasks.org, DAVx5) read as well. Off until somebody connects one in
// Settings > Calendar. This file is the way to the server and what a task looks like there; what goes where is in RemindSync.cs.
//
// settings.json "tasks_sync": { "name", "url", "user", "list": address of the list, "called": its name }
// The password is only in Windows Credential Manager, like those of calendars (Calendar.cs), whose way to the server this takes: https
// only, and never on to a stranger. If a calendar's account is used, its password is kept a second time, so that either can go alone.
//
// A task there belongs to others, too: its notes, subtasks, priority and whatever else an app writes. So only what changed here is
// changed there, in the text the server has; everything else stays as it is.
// Shared by MadomakaseHelper and MadomakaseSettings (CalendarPage.cs). C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

public static class TaskSync
{
    public const string Key = "tasks_sync", Id = "tasks";                             // Id: for the password. Those of calendars have 10 letters
    public sealed class Connection { public string Name = "", Url = "", User = "", List = "", Called = ""; }

    public static string MapFile { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "tasks-sync.json"); } }

    // null: not connected
    public static Connection Load(Dictionary<string, object> s)
    {
        var o = Json.Get(s, Key);
        Func<string, string> at = k => Json.Get(o, k) as string ?? "";
        return at("list") == "" ? null : new Connection { Name = at("name"), Url = at("url"), User = at("user"), List = at("list"), Called = at("called") };
    }

    // the lists of tasks an account has; none: a first one is made, if the server says where
    public static List<Calendar.Cal> Lists(string url, string user, string password)
    {
        string pass = Calendar.Basic(user, password);
        Uri home;
        var all = Calendar.Discover(url, pass, "VTODO", out home);
        if (all.Count > 0) return all;
        if (home == null) throw new InvalidOperationException("This account has no list for tasks");
        var u = new Uri(home.AbsoluteUri.TrimEnd('/') + "/madomakase-tasks/");
        try
        {
            Calendar.Send("MKCALENDAR", u, "<?xml version=\"1.0\" encoding=\"utf-8\"?><c:mkcalendar xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:set><d:prop><d:displayname>" + SecurityElement.Escape(Lang.X("Tasks")) +
                "</d:displayname><c:supported-calendar-component-set><c:comp name=\"VTODO\"/></c:supported-calendar-component-set></d:prop></d:set></c:mkcalendar>", "application/xml", null, pass, null);
        }
        catch (WebException) { throw new InvalidOperationException("This account has no list for tasks, and the server does not let madomakase make one. Make one there first"); }
        return Calendar.Discover(url, pass, "VTODO", out home);
    }

    public static void Connect(Connection c, string password)
    {
        Calendar.Keep(Id, c.User, password);
        var s = HelperSettings.Load();
        s[Key] = new Dictionary<string, object> { { "name", c.Name }, { "url", c.Url }, { "user", c.User }, { "list", c.List }, { "called", c.Called } };
        try { HelperSettings.Save(s); } catch { Calendar.Forget(Id); throw; }
    }

    // the tasks stay, here and there
    public static void Disconnect()
    {
        var s = HelperSettings.Load();
        if (s.Remove(Key)) HelperSettings.Save(s);
        Calendar.Forget(Id);
        try { File.Delete(MapFile); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    public static string Explain(Exception e)
    {
        var w = e as WebException;
        var r = w == null ? null : w.Response as HttpWebResponse;
        int code = r == null ? 0 : (int)r.StatusCode;
        if (code == 404 || code == 410) return "The list of tasks is no longer on the server";
        if (code == 507) return "The server has no room left";
        // refused, though it let us in: for others it is only there to be read
        if (code == 403 && r.Method != "PROPFIND" && r.Method != "REPORT" || code == 405) return "This list of tasks can only be read";
        return Calendar.Explain(e);
    }

    // ---------------------------------------------------------------- the list on the server
    // where it is said, as it is said there, and its mark: another one, another content
    public sealed class Found { public string Href = "", Mark = "", Text; }

    // the same address may be written in several ways
    public static string Same(Uri list, string href) { return Uri.UnescapeDataString(new Uri(list, href).AbsolutePath); }

    // changes with everything that changes in the list; "": the server has no such thing
    public static string Tag(Uri list, string pass)
    {
        var x = Calendar.Xml(Calendar.Send("PROPFIND", list, "<?xml version=\"1.0\" encoding=\"utf-8\"?><d:propfind xmlns:d=\"DAV:\" xmlns:s=\"http://calendarserver.org/ns/\"><d:prop><s:getctag/></d:prop></d:propfind>", "application/xml", Depth("0"), pass, null));
        return Calendar.One(x, "getctag");
    }

    static Dictionary<string, string> Depth(string d) { return new Dictionary<string, string> { { "Depth", d } }; }

    public static List<Found> All(Uri list, string pass)
    {
        return Read(list, Calendar.Send("REPORT", list, "<?xml version=\"1.0\" encoding=\"utf-8\"?><c:calendar-query xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:prop><d:getetag/></d:prop><c:filter><c:comp-filter name=\"VCALENDAR\">" +
            "<c:comp-filter name=\"VTODO\"/></c:comp-filter></c:filter></c:calendar-query>", "application/xml", Depth("1"), pass, null));
    }

    // with their texts
    public static List<Found> Texts(Uri list, string pass, List<string> hrefs)
    {
        var all = new List<Found>();
        for (int i = 0; i < hrefs.Count; i += 50)
            all.AddRange(Read(list, Calendar.Send("REPORT", list, "<?xml version=\"1.0\" encoding=\"utf-8\"?><c:calendar-multiget xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:prop><d:getetag/><c:calendar-data/></d:prop>" +
                string.Concat(hrefs.Skip(i).Take(50).Select(h => "<d:href>" + SecurityElement.Escape(h) + "</d:href>")) + "</c:calendar-multiget>", "application/xml", Depth("1"), pass, null)));
        return all.Where(f => f.Text != null).ToList();
    }

    static List<Found> Read(Uri list, string answer)
    {
        var all = new List<Found>();
        foreach (XmlNode r in Calendar.Xml(answer).SelectNodes("//*[local-name()='response']"))
        {
            var href = r.SelectSingleNode("./*[local-name()='href']");
            if (href == null) continue;
            string h = href.InnerText.Trim();
            // only what is in this list: a server cannot send us to another address
            if (!Same(list, h).StartsWith(Same(list, ""), StringComparison.Ordinal) || Same(list, h) == Same(list, "") || new Uri(list, h).Host != list.Host) continue;
            var text = r.SelectSingleNode(".//*[local-name()='calendar-data']");
            all.Add(new Found { Href = h, Mark = Calendar.One(r, "getetag"), Text = text == null || text.InnerText.Trim() == "" ? null : text.InnerText });
        }
        return all;
    }

    public static Found Get(Uri list, string pass, string href)
    {
        var f = new Found { Href = href };
        f.Text = Calendar.Send("GET", Calendar.Near(list, href), null, null, null, pass, (at, r) => f.Mark = r.Headers["ETag"] ?? "");
        return f;
    }

    // mark: only if it is still that one; null: only if there is nothing yet. Gives the new mark, "" if the server does not say it
    public static string Put(Uri list, string pass, string href, string text, string mark)
    {
        string now = "";
        var only = mark == null ? new Dictionary<string, string> { { "If-None-Match", "*" } } : mark == "" ? null : new Dictionary<string, string> { { "If-Match", mark } };
        Calendar.Send("PUT", Calendar.Near(list, href), text, "text/calendar", only, pass, (at, r) => now = r.Headers["ETag"] ?? "");
        return now;
    }

    public static void Delete(Uri list, string pass, string href, string mark)
    {
        Calendar.Send("DELETE", Calendar.Near(list, href), null, null, mark == "" ? null : new Dictionary<string, string> { { "If-Match", mark } }, pass, null);
    }

    // 0: no answer
    public static int Code(WebException e) { var r = e.Response as HttpWebResponse; return r == null ? 0 : (int)r.StatusCode; }

    // ---------------------------------------------------------------- times
    static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public static long Ms(DateTime local)
    {
        if (TimeZoneInfo.Local.IsInvalidTime(local)) local = local.AddHours(1);             // the hour that is left out in spring
        return (long)(DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime() - Epoch).TotalMilliseconds;
    }
    public static DateTime Local(long ms) { return Epoch.AddMilliseconds(ms).ToLocalTime(); }
    internal static string Utc(long ms) { return Epoch.AddMilliseconds(ms).ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture); }
}

// One task as the server has it (VTODO, RFC 5545): what madomakase knows of it, and all its lines
public sealed class Todo
{
    const string Ours = "X-MADOMAKASE-FIRST", Stamp = "yyyy-MM-dd'T'HH:mm";
    static readonly string[] Week = { "SU", "MO", "TU", "WE", "TH", "FR", "SA" };

    readonly List<string> lines;
    int from, to;                                                                     // BEGIN:VTODO and its END

    public string Uid = "", Text = "", Repeat = "", Rule = "", First = "";             // Rule: comes again in a way madomakase has no word for
    public long Due, Done, Changed;                                                   // ms; 0: none
    public bool WholeDay, Strange;                                                    // Strange: comes again in a way that cannot be worked out here

    Todo(List<string> all, int begin, int end) { lines = all; from = begin; to = end; Look(); }

    // null: there is no task in it
    public static Todo Read(string text)
    {
        var all = Regex.Replace(text, "\r?\n[ \t]", "").Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim() != "").ToList();
        Todo first = null;
        for (int i = 0; i < all.Count; i++)
        {
            if (!Is(all[i], "BEGIN:VTODO")) continue;
            int end = all.FindIndex(i, l => Is(l, "END:VTODO"));
            if (end < 0) return first;
            var t = new Todo(all, i, end);
            if (t.Get("RECURRENCE-ID") == null) return t;                                 // not a single time of one that repeats
            first = first ?? t;
            i = end;
        }
        return first;
    }

    public static Todo New(string uid)
    {
        var all = new List<string> { "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//madomakase//Tasks//EN", "BEGIN:VTODO", "UID:" + uid, "CREATED:" + TaskSync.Utc(Now), "STATUS:NEEDS-ACTION", "END:VTODO", "END:VCALENDAR" };
        return new Todo(all, 3, 7);
    }

    static long Now { get { return TaskSync.Ms(DateTime.Now); } }
    static bool Is(string line, string what) { return line.Trim().Equals(what, StringComparison.OrdinalIgnoreCase); }

    // ---------------------------------------------------------------- its lines, without those of the alarms in it
    IEnumerable<int> Own()
    {
        int deep = 0;
        for (int i = from + 1; i < to; i++)
        {
            if (lines[i].StartsWith("BEGIN:", StringComparison.OrdinalIgnoreCase)) { deep++; continue; }
            if (lines[i].StartsWith("END:", StringComparison.OrdinalIgnoreCase)) { deep--; continue; }
            if (deep == 0) yield return i;
        }
    }

    static string Name(string line) { return Regex.Match(line, @"\A[A-Za-z0-9-]+").Value.ToUpperInvariant(); }
    Ics.Line Get(string name) { foreach (int i in Own()) if (Name(lines[i]) == name) return Ics.Parse(lines[i]); return null; }
    string Value(string name) { var l = Get(name); return l == null ? "" : l.Value; }

    void Set(string name, string line)
    {
        int at = Own().Where(i => Name(lines[i]) == name).DefaultIfEmpty(-1).First();
        if (at >= 0) { lines[at] = line; return; }
        lines.Insert(from + 1, line);
        to++;
    }

    void Drop(params string[] names)
    {
        foreach (int i in Own().Where(i => names.Contains(Name(lines[i]))).OrderByDescending(i => i).ToList()) { lines.RemoveAt(i); to--; }
    }

    // ---------------------------------------------------------------- what it says
    void Look()
    {
        Uid = Value("UID");
        Text = Clean(Ics.Plain(Value("SUMMARY")));
        string state = Value("STATUS").ToUpperInvariant();
        Changed = At("LAST-MODIFIED") ?? At("DTSTAMP") ?? 0;
        Done = state == "COMPLETED" || state == "CANCELLED" || state == "" && Get("COMPLETED") != null ? At("COMPLETED") ?? Math.Max(1, Changed) : 0;
        Due = Time("DUE", out WholeDay);
        string rule = Value("RRULE").ToUpperInvariant();
        Repeat = Rule = First = "";
        Strange = false;
        if (rule == "") return;
        if (Due == 0) { Strange = true; return; }
        Repeat = Simple(rule, TaskSync.Local(Due));
        if (Repeat == null) { Repeat = ""; Rule = rule; Strange = !Known(rule); }
        // when it was meant for, if it was only put off; no longer true once another program moved it
        var m = Regex.Match(Value(Ours), @"\A(\d{4}-\d\d-\d\dT\d\d:\d\d)/(\d{1,12})\z");
        if (m.Success) First = m.Groups[1].Value;
        Moved = !m.Success || m.Groups[2].Value != (Due / 1000).ToString(CultureInfo.InvariantCulture);
    }
    public bool Moved { get; private set; }

    static string Clean(string s) { return Regex.Replace(new string(s.Select(c => char.IsControl(c) ? ' ' : c).ToArray()), @"\s+", " ").Trim(); }

    long? At(string name) { bool day; long t = Time(name, out day); return t == 0 ? (long?)null : t; }

    // a day without a time: 9 o'clock, as everywhere in Tasks
    long Time(string name, out bool day)
    {
        day = false;
        var l = Get(name);
        var m = l == null ? null : Ics.Time(l, l.Value);
        if (m == null || m.Wall.Year < 1971 || m.Wall.Year > 2200) return 0;
        day = m.Day;
        return TaskSync.Ms(m.Local(m.Day ? m.Wall.AddHours(9) : m.Wall));
    }

    static Dictionary<string, string> Parts(string rule)
    {
        var d = new Dictionary<string, string>();
        foreach (string p in rule.Split(';')) { int eq = p.IndexOf('='); if (eq > 0) d[p.Substring(0, eq)] = p.Substring(eq + 1); }
        return d;
    }

    // one of the ways Tasks has a button for; null: none of them
    static string Simple(string rule, DateTime due)
    {
        var p = Parts(rule);
        string freq = "", v;
        if (!p.TryGetValue("FREQ", out freq)) return null;
        if (p.TryGetValue("INTERVAL", out v) && v != "1" || p.Keys.Any(k => k != "FREQ" && k != "INTERVAL" && k != "WKST" && k != "BYDAY" && k != "BYMONTHDAY")) return null;
        string days = p.TryGetValue("BYDAY", out v) ? v : "", on = p.TryGetValue("BYMONTHDAY", out v) ? v : "";
        if ((freq == "DAILY" || freq == "WEEKLY") && on == "" && string.Join(",", days.Split(',').OrderBy(x => x, StringComparer.Ordinal)) == "FR,MO,TH,TU,WE") return "weekdays";
        if (freq == "DAILY" && days == "" && on == "") return "daily";
        if (freq == "WEEKLY" && on == "" && (days == "" || days == Week[(int)due.DayOfWeek])) return "weekly";
        if (freq == "MONTHLY" && days == "" && (on == "" || on == due.Day.ToString(CultureInfo.InvariantCulture))) return "monthly";
        return null;
    }

    static bool Known(string rule)
    {
        var p = Parts(rule);
        var words = new[] { "FREQ", "INTERVAL", "COUNT", "UNTIL", "WKST", "BYDAY", "BYMONTHDAY", "BYMONTH", "BYSETPOS" };
        return rule.Length < 300 && p.ContainsKey("FREQ") && new[] { "DAILY", "WEEKLY", "MONTHLY", "YEARLY" }.Contains(p["FREQ"]) && p.Keys.All(k => words.Contains(k));
    }

    // The next time by such a rule after that one, and the rule from then on ("COUNT" counts down); false: that was the last
    public static bool Next(string rule, DateTime first, DateTime after, out DateTime next, out string left)
    {
        next = first; left = rule;
        int passed = 0;
        foreach (var t in Ics.Repeat(new Ics.Moment { Wall = first }, rule, after.AddYears(12)).Take(20000))
        {
            if (t > after) { next = t; left = Regex.Replace(rule, @"(?<=(^|;)COUNT=)\d+", m => Math.Max(1, int.Parse(m.Value, CultureInfo.InvariantCulture) - passed).ToString(CultureInfo.InvariantCulture)); return true; }
            passed++;
        }
        return false;
    }

    // ---------------------------------------------------------------- what changes
    public void SetText(string text) { Set("SUMMARY", "SUMMARY:" + Regex.Replace(text, @"([\\;,])", @"\$1")); }

    public void SetDone(long done)
    {
        if (done > 0) { Set("STATUS", "STATUS:COMPLETED"); Set("COMPLETED", "COMPLETED:" + TaskSync.Utc(done)); Set("PERCENT-COMPLETE", "PERCENT-COMPLETE:100"); }
        else { Set("STATUS", "STATUS:NEEDS-ACTION"); Drop("COMPLETED", "PERCENT-COMPLETE"); }
    }

    public void SetWhen(long due, string repeat, string rule, string first)
    {
        long was = Due;
        if (due == 0)
        {
            Drop("DUE", "DURATION", "RRULE", Ours);
            Alarms();                                                                 // they counted from that time
        }
        else
        {
            var at = TaskSync.Local(due);
            bool day = WholeDay && at.TimeOfDay == TimeSpan.FromHours(9);               // still only a day
            Set("DUE", day ? "DUE;VALUE=DATE:" + at.ToString("yyyyMMdd", CultureInfo.InvariantCulture) : "DUE:" + TaskSync.Utc(due));
            Drop("DURATION");
            Start(due, was, day);
            if (Strange) { }                                                          // how it comes again stays as it is there
            else if (repeat == "" && rule == "") Drop("RRULE", Ours);
            else
            {
                if (repeat != Repeat || rule != Rule) Set("RRULE", "RRULE:" + (rule != "" ? rule : repeat == "daily" ? "FREQ=DAILY" : repeat == "weekdays" ? "FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR" : repeat == "weekly" ? "FREQ=WEEKLY" : "FREQ=MONTHLY"));
                if (first != "") Set(Ours, Ours + ":" + first + "/" + (due / 1000).ToString(CultureInfo.InvariantCulture));
            }
            if (!lines.Skip(from).Take(to - from).Any(l => Is(l, "BEGIN:VALARM")))      // a phone rings by this
            {
                lines.InsertRange(to, new[] { "BEGIN:VALARM", "ACTION:DISPLAY", "DESCRIPTION:Task", "TRIGGER;RELATED=END:PT0S", "END:VALARM" });
                to += 5;
            }
        }
        Look();
    }

    // when somebody may begin with it: moves along, and never comes after the end
    void Start(long due, long was, bool day)
    {
        bool startDay;
        long start = Time("DTSTART", out startDay);
        if (start == 0) { Drop("DTSTART"); return; }
        if (was > 0) start += due - was;
        if (startDay) start = TaskSync.Ms(TaskSync.Local(start).Date.AddHours(9));
        if (start > due || was == 0 && start >= due) { Drop("DTSTART"); return; }
        Set("DTSTART", day ? "DTSTART;VALUE=DATE:" + TaskSync.Local(start).ToString("yyyyMMdd", CultureInfo.InvariantCulture) : "DTSTART:" + TaskSync.Utc(start));
    }

    // takes the alarms out that count from the start or the end
    void Alarms()
    {
        for (int i = to - 1; i > from; i--)
        {
            if (!Is(lines[i], "BEGIN:VALARM")) continue;
            int end = lines.FindIndex(i, l => Is(l, "END:VALARM"));
            if (end < 0 || end > to || lines.Skip(i).Take(end - i).Any(l => Name(l) == "TRIGGER" && l.ToUpperInvariant().Contains("VALUE=DATE-TIME"))) continue;
            lines.RemoveRange(i, end - i + 1);
            to -= end - i + 1;
        }
    }

    // To be sent: no line longer than 75 bytes. changed: when somebody changed it, which may be long before it is sent; the later change counts
    public string Write(long changed)
    {
        Set("DTSTAMP", "DTSTAMP:" + TaskSync.Utc(Now));
        Set("LAST-MODIFIED", "LAST-MODIFIED:" + TaskSync.Utc(Math.Max(changed, Changed)));
        int n;
        if (int.TryParse(Value("SEQUENCE"), NumberStyles.None, CultureInfo.InvariantCulture, out n) && n < int.MaxValue) Set("SEQUENCE", "SEQUENCE:" + (n + 1).ToString(CultureInfo.InvariantCulture));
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
