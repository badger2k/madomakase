// TaskSync: the bar's tasks on other devices, too: a list of tasks on a CalDAV server (Nextcloud, Fastmail, mailbox.org, Radicale on a PC
// of one's own ...), which other PCs with madomakase and apps on a phone (Tasks.org, DAVx5) read as well. Off until somebody connects one in
// Settings > Sync Devices. This file is the way to the server and what a task looks like there; what goes where is in RemindSync.cs.
//
// settings.json "tasks_sync": { "name", "url", "user", "list": address of the list, "called": its name }, and for the tasks for the AI, which
// have a list of their own there: "ai": "" they stay on this PC, "here" this PC does those of that list, "there" another PC does them;
// "ai_list": its address, "pc": a random name for this PC, "since": from when on it does them,
// "calendar": address of the calendar there, for appointments (CalendarEdit.cs; below: SetCalendar); "": none is wanted,
// "ai_files": true: tasks from other devices may do what the sandbox allows, not only search the web. "cert": the SHA-256 of a certificate that
// only this server has, see Calendar.cs.
// The password is only in Windows Credential Manager, like those of calendars (Calendar.cs), whose way to the server this takes: https
// only, and never on to a stranger. If a calendar's account is used, its password is kept a second time, so that either can go alone.
//
// A task there belongs to others, too: its notes, subtasks, priority and whatever else an app writes. So only what changed here is
// changed there, in the text the server has; everything else stays as it is.
// Shared by MadomakaseHelper and MadomakaseSettings (SyncPage.cs). C# 5, ASCII only.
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
    // who: the tasks of somebody at work (Team.cs)
    public static string WorkMap(string who) { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "tasks-sync-work-" + who + ".json"); }
    public sealed class Connection { public string Name = "", Url = "", User = "", List = "", Called = "", Ai = "", AiList = "", Pc = "", Cert = "", Cal = "", Book = ""; public long Since; public bool Files, WithCal, AiThere; }

    public static string MapFile(bool ai) { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), ai ? "tasks-sync-ai.json" : "tasks-sync.json"); }

    // null: not connected
    public static Connection Load(Dictionary<string, object> s)
    {
        var o = Json.Get(s, Key);
        Func<string, string> at = k => Json.Get(o, k) as string ?? "";
        if (at("list") == "") return null;
        string cert = CertOk(at("cert")) ? at("cert") : "";
        Calendar.Trust(at("url"), cert);
        bool ai = at("ai_list") != "" && (at("ai") == "here" || at("ai") == "there");
        return new Connection { Name = at("name"), Url = at("url"), User = at("user"), List = at("list"), Called = at("called"), Cal = at("calendar"), Book = at("contacts"), Ai = ai ? at("ai") : "", AiList = at("ai_list"), Pc = at("pc"), Cert = cert, Files = Json.Bool(Json.Get(o, "ai_files"), false), Since = (long)Json.Num(Json.Get(o, "since"), 0) };
    }

    // After it answered: a certificate that came with a code, but that Windows knows, too, is a new one in a few months. Then it is Windows'
    // word that counts there. That of a server at home, which made it itself, stays the only one
    public static void Loosen(Connection c)
    {
        if (c.Cert == "" || !Calendar.Vouched(c.Url) || Calendar.Seen(c.Url) != c.Cert) return;
        var s = HelperSettings.Load();
        var o = Json.Obj(Json.Get(s, Key));
        if (o == null || Json.Get(o, "url") as string != c.Url || Json.Get(o, "cert") as string != c.Cert) return;
        o.Remove("cert");
        HelperSettings.Save(s);
        Calendar.Trust(c.Url, "");
    }

    public static bool CertOk(string hash) { return Regex.IsMatch(hash ?? "", @"\A[0-9a-f]{64}\z"); }

    // ---------------------------------------------------------------- one line that brings another PC to the same server
    // address, name, password and certificate. Whoever has it can read and change the lists
    const string CodeMark = "mado1.";
    public static string Code(Connection c, string url, string password)
    {
        string t = Json.Write(new Dictionary<string, object> { { "a", url }, { "u", c.User }, { "p", password }, { "c", c.Cert }, { "k", c.Cal != "" } });
        return CodeMark + Convert.ToBase64String(Encoding.UTF8.GetBytes(t)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
    // null: that is none
    public static Connection FromCode(string code, out string password)
    {
        password = null;
        code = Regex.Replace(code ?? "", @"\s+", "");
        if (!Regex.IsMatch(code, @"\Amado1\.[A-Za-z0-9_-]{20,4000}\z")) return null;
        try
        {
            string b = code.Substring(CodeMark.Length).Replace('-', '+').Replace('_', '/');
            var o = Json.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(b + new string('=', (4 - b.Length % 4) % 4))));
            Func<string, string> at = k => Json.Get(o, k) as string ?? "";
            var u = Calendar.Address(at("a"));
            password = at("p");
            if (password == "" || at("u") == "" || at("u").Length > 200 || at("u").Contains(":") || Regex.IsMatch(at("u") + password, @"[\x00-\x1f]") || at("c") != "" && !CertOk(at("c"))) return null;
            return new Connection { Name = u.Host, Url = u.AbsoluteUri, User = at("u"), Cert = at("c"), WithCal = Json.Bool(Json.Get(o, "k"), false), AiThere = Json.Bool(Json.Get(o, "s"), false) };
        }
        catch (Exception e) { if (e is FormatException || e is ArgumentException || e is InvalidOperationException) return null; throw; }
    }

    // the lists of tasks an account has; none: a first one is made, if the server says where
    public static List<Calendar.Cal> Lists(string url, string user, string password)
    {
        string pass = Calendar.Basic(user, password);
        Uri home;
        var all = Calendar.Discover(url, pass, "VTODO", out home);
        // the one for the AI is not the one for people, if there is another
        if (all.Any(l => !l.Name.Equals(AiName, StringComparison.OrdinalIgnoreCase))) all.RemoveAll(l => l.Name.Equals(AiName, StringComparison.OrdinalIgnoreCase));
        // those of a team come by themselves (Team.cs): here it is about the own one
        all.RemoveAll(l => Team.Shared(l.Id));
        if (all.Count > 0) return all;
        if (home == null) throw new InvalidOperationException("This account has no list for tasks");
        try { Make(home, "madomakase-tasks", Lang.X("Tasks"), "VTODO", pass); }
        catch (WebException) { throw new InvalidOperationException("This account has no list for tasks, and the server does not let madomakase make one. Make one there first"); }
        return Calendar.Discover(url, pass, "VTODO", out home);
    }

    static Uri Make(Uri home, string folder, string name, string kind, string pass)
    {
        var u = new Uri(home.AbsoluteUri.TrimEnd('/') + "/" + folder + "/");
        Calendar.Send("MKCALENDAR", u, "<?xml version=\"1.0\" encoding=\"utf-8\"?><c:mkcalendar xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:set><d:prop><d:displayname>" + SecurityElement.Escape(name) +
            "</d:displayname>" + (kind == "VEVENT" ? "<a:calendar-color xmlns:a=\"http://apple.com/ns/ical/\">#7AA2F7FF</a:calendar-color>" : "") + "<c:supported-calendar-component-set><c:comp name=\"" + kind + "\"/></c:supported-calendar-component-set></d:prop></d:set></c:mkcalendar>", "application/xml", null, pass, null);
        return u;
    }

    // ---------------------------------------------------------------- the list for the AI
    public const string AiName = "AI";
    public static readonly string[] Modes = { "", "here", "there" };

    // Who does the tasks for the AI. The list for them is looked for on the server, or made there
    public static void SetAi(string mode)
    {
        if (!Modes.Contains(mode)) throw new ArgumentException("no such way");
        var c = Load(HelperSettings.Load());
        if (c == null) throw new InvalidOperationException("No server is connected. Settings > Sync Devices");
        string list = mode == "" ? c.AiList : FindAi(c);
        var s = HelperSettings.Load();
        var o = Json.Obj(Json.Get(s, Key));
        if (o == null) throw new InvalidOperationException("No server is connected. Settings > Sync Devices");
        o["ai"] = mode; o["ai_list"] = list;
        if (c.Pc == "") o["pc"] = Guid.NewGuid().ToString("N").Substring(0, 8);
        if (mode != c.Ai) o["since"] = Ms(DateTime.Now);
        s[Key] = o;
        HelperSettings.Save(s);
    }

    // may tasks from other devices do what the sandbox allows? Without the sandbox it stays with the web, whatever this says (AiLaunch.cs)
    public static void SetFiles(bool on)
    {
        var s = HelperSettings.Load();
        var o = Json.Obj(Json.Get(s, Key));
        if (o == null) throw new InvalidOperationException("No server is connected. Settings > Sync Devices");
        if (on) o["ai_files"] = true; else o.Remove("ai_files");
        s[Key] = o;
        HelperSettings.Save(s);
    }

    // ---------------------------------------------------------------- the calendar
    const string CalFolder = "madomakase-calendar";

    // A calendar on the same server, with the same password: looked for there, or made. Off: it stays on the server
    public static void SetCalendar(bool on)
    {
        var c = Load(HelperSettings.Load());
        if (c == null) throw new InvalidOperationException("No server is connected. Settings > Sync Devices");
        string cal = on ? FindCalendar(c) : "";
        var s = HelperSettings.Load();
        var o = Json.Obj(Json.Get(s, Key));
        if (o == null) throw new InvalidOperationException("No server is connected. Settings > Sync Devices");
        if (on) o["calendar"] = cal; else o.Remove("calendar");
        s[Key] = o;
        HelperSettings.Save(s);
    }

    // did madomakase make one there before?
    public static bool HasCalendar(Connection c)
    {
        Uri home;
        try { return Calendar.Discover(c.Url, Pass(c), "VEVENT", out home).Any(l => l.Id.TrimEnd('/').EndsWith("/" + CalFolder, StringComparison.Ordinal)); }
        catch (Exception) { return false; }
    }

    // the one madomakase made, else one that is called like that, else the only one there is
    static string FindCalendar(Connection c)
    {
        string pass = Pass(c);
        Uri home;
        List<Calendar.Cal> all;
        try { all = Calendar.Discover(c.Url, pass, "VEVENT", out home); } catch (WebException e) { if (Code(e) == 0 || Code(e) == 401) throw; all = new List<Calendar.Cal>(); home = null; }
        all.RemoveAll(l => Team.Shared(l.Id));
        var one = all.FirstOrDefault(l => l.Id.TrimEnd('/').EndsWith("/" + CalFolder, StringComparison.Ordinal)) ?? all.FirstOrDefault(l => l.Name.Equals("Calendar", StringComparison.OrdinalIgnoreCase) || l.Name.Equals("Kalender", StringComparison.OrdinalIgnoreCase)) ??
            (all.Count == 1 ? all[0] : null);
        if (one != null) return one.Id;
        try { return Make(home ?? new Uri(new Uri(c.List.TrimEnd('/')), "."), CalFolder, Lang.X("Calendar"), "VEVENT", pass).AbsoluteUri; }
        catch (WebException) { throw new InvalidOperationException("The server does not let madomakase make a calendar. Make one there first"); }
    }

    // what the server wants to see each time
    public static string Pass(Connection c)
    {
        string secret = Calendar.Secret(Id);
        if (secret == null) throw new InvalidOperationException("The password is missing: connect it again");
        return Calendar.Basic(c.User, secret);
    }
    public static Uri Folder(string address) { return new Uri(Calendar.Address(address).AbsoluteUri.TrimEnd('/') + "/"); }

    static string FindAi(Connection c)
    {
        string pass = Pass(c);
        Uri home;
        var all = Calendar.Discover(c.Url, pass, "VTODO", out home);
        all.RemoveAll(l => Team.Shared(l.Id));
        Func<string, string> tidy = a => Uri.UnescapeDataString(a).TrimEnd('/');
        var one = all.FirstOrDefault(l => c.AiList != "" && tidy(l.Id) == tidy(c.AiList)) ?? all.FirstOrDefault(l => string.Equals(l.Name, AiName, StringComparison.OrdinalIgnoreCase) && tidy(l.Id) != tidy(c.List));
        if (one != null) return one.Id;
        // beside the other list, if the server does not say where new ones go
        try { return Make(home ?? new Uri(new Uri(c.List.TrimEnd('/')), "."), "madomakase-ai", AiName, "VTODO", pass).AbsoluteUri; }
        catch (WebException) { throw new InvalidOperationException("The server does not let madomakase make a list. Make one with the name AI there first"); }
    }

    public static void Connect(Connection c, string password)
    {
        Calendar.Keep(Id, c.User, password);
        var s = HelperSettings.Load();
        var o = new Dictionary<string, object> { { "name", c.Name }, { "url", c.Url }, { "user", c.User }, { "list", c.List }, { "called", c.Called } };
        if (c.Cert != "") o["cert"] = c.Cert;
        s[Key] = o;
        try { HelperSettings.Save(s); } catch { Calendar.Forget(Id); throw; }
    }

    // the tasks stay, here and there
    public static void Disconnect()
    {
        try { Drives.Look(true, true); } catch (InvalidOperationException) { }         // a file there is open: gone when Windows signs out
        var s = HelperSettings.Load();
        if (s.Remove(Key)) HelperSettings.Save(s);
        Calendar.Forget(Id);
        Contacts.Forget();
        Team.Forget();
        foreach (string f in new[] { MapFile(false), MapFile(true) }.Concat(Directory.GetFiles(Path.GetDirectoryName(MapFile(false)), "tasks-sync-work-*.json"))) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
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

    // all of a kind (VTODO, VEVENT) with their texts; range: only what is on in that time. seconds: a server at home needs a while for thousands
    public static List<Found> Full(Uri list, string pass, string kind, string range = "", int seconds = 20)
    {
        return Read(list, Calendar.Send("REPORT", list, "<?xml version=\"1.0\" encoding=\"utf-8\"?><c:calendar-query xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:prop><d:getetag/><c:calendar-data/></d:prop><c:filter><c:comp-filter name=\"VCALENDAR\">" +
            "<c:comp-filter name=\"" + kind + "\">" + range + "</c:comp-filter></c:comp-filter></c:filter></c:calendar-query>", "application/xml", Depth("1"), pass, null, seconds)).Where(f => f.Text != null).ToList();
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

    // only what is in this list: a server, or a file, cannot send us to another address
    public static bool Inside(Uri list, string href) { return Same(list, href).StartsWith(Same(list, ""), StringComparison.Ordinal) && Same(list, href) != Same(list, "") && !Same(list, href).Contains("/../") && new Uri(list, href).Host == list.Host; }

    internal static List<Found> Read(Uri list, string answer)
    {
        var all = new List<Found>();
        foreach (XmlNode r in Calendar.Xml(answer).SelectNodes("//*[local-name()='response']"))
        {
            var href = r.SelectSingleNode("./*[local-name()='href']");
            if (href == null) continue;
            string h = href.InnerText.Trim();
            if (!Inside(list, h)) continue;
            var text = r.SelectSingleNode(".//*[local-name()='calendar-data' or local-name()='address-data']");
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
    public static string Put(Uri list, string pass, string href, string text, string mark, int seconds = 20, string type = "text/calendar")
    {
        string now = "";
        var only = mark == null ? new Dictionary<string, string> { { "If-None-Match", "*" } } : mark == "" ? null : new Dictionary<string, string> { { "If-Match", mark } };
        Calendar.Send("PUT", Calendar.Near(list, href), text, type, only, pass, (at, r) => now = r.Headers["ETag"] ?? "", seconds);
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
public sealed class Todo : IcsItem
{
    const string Ours = "X-MADOMAKASE-FIRST", OfAi = "X-MADOMAKASE-AI", From_ = "X-MADOMAKASE-FROM", Stamp = "yyyy-MM-dd'T'HH:mm";
    // The answer of the AI stands in the notes, where every app shows it, below this line and what somebody wrote there himself
    static readonly Regex Line = new Regex(@"(?m)^\u2500\u2500 .+ \u2500\u2500[ \t]*$");
    static readonly string[] Week = { "SU", "MO", "TU", "WE", "TH", "FR", "SA" };

    public string Text = "", Repeat = "", Rule = "", First = "";             // Rule: comes again in a way madomakase has no word for
    public long Due, Done;                                                            // ms; 0: none
    public bool WholeDay, Strange;                                                    // Strange: comes again in a way that cannot be worked out here
    public string Extra = "", State = "", Answer = "", By = "", Pc = ""; public long AnsweredAt;  // the notes somebody wrote; what the AI said, when, and on which PC

    Todo(List<string> all, int begin, int end) : base(all, begin, end) { Look(); }

    // null: there is no task in it
    public static Todo Read(string text)
    {
        var all = Unfold(text);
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

    // ---------------------------------------------------------------- what it says
    void Look()
    {
        Uid = Value("UID");
        Text = Clean(Ics.Plain(Value("SUMMARY")));
        string state = Value("STATUS").ToUpperInvariant();
        Changed = At("LAST-MODIFIED") ?? At("DTSTAMP") ?? 0;
        Notes();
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

    static string Long(string v) { return Regex.Replace(v, @"\\(.)", m => m.Groups[1].Value == "n" || m.Groups[1].Value == "N" ? "\n" : m.Groups[1].Value); }
    static string Escaped(string text) { return Regex.Replace(text.Replace("\r", ""), @"([\\;,])", @"\$1").Replace("\n", "\\n"); }

    void Notes()
    {
        string all = new string(Long(Value("DESCRIPTION")).Select(c => char.IsControl(c) && c != '\n' ? ' ' : c).ToArray());
        var line = Line.Match(all);
        Extra = (line.Success ? all.Substring(0, line.Index) : all).Trim();
        Answer = line.Success ? all.Substring(line.Index + line.Length).Trim() : "";
        State = By = Pc = ""; AnsweredAt = 0;
        if (Answer == "") return;
        var m = Regex.Match(Long(Value(OfAi)), @"\A(done|failed)/(\d{1,14})/([0-9a-f]{8})/([^\n]{0,80})\z");
        // an app that does not keep it: the answer is there all the same
        if (!m.Success) { State = "done"; AnsweredAt = Changed; return; }
        State = m.Groups[1].Value; AnsweredAt = long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture); Pc = m.Groups[3].Value; By = m.Groups[4].Value;
    }

    // What the AI said, and an alarm: a phone rings then, or once it hears of it, and shows the notes. Tasks.org takes everything up to the end
    // of the minute in which it last rang for this task as told already, and it may just have rung for the time of the question. So the alarm
    // is one to two minutes later, and the time of the question no longer rings: of one that comes again only the answer is worth it
    public void SetAnswer(string state, long at, string by, string pc, string head, string answer)
    {
        by = Clean(by); if (by.Length > 80) by = by.Substring(0, 80);
        string text = (Extra == "" ? "" : Extra + "\n\n") + "\u2500\u2500 " + Clean(head) + " \u2500\u2500\n" + answer.Trim();
        Set("DESCRIPTION", "DESCRIPTION:" + Escaped(text));
        Set(OfAi, OfAi + ":" + Escaped(state + "/" + at.ToString(CultureInfo.InvariantCulture) + "/" + pc + "/" + by));
        long ring = (Math.Max(at, Now) / 60000 + 2) * 60000;
        Alarms(ring);
        Alarms();
        lines.InsertRange(to, new[] { "BEGIN:VALARM", "ACTION:DISPLAY", "DESCRIPTION:Task", "TRIGGER;VALUE=DATE-TIME:" + TaskSync.Utc(ring), "END:VALARM" });
        to += 5;
        Look();
    }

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

    // rings: false for the AI, as its answer comes later than that. Without any alarm Tasks.org would add its usual one for that time, so there is
    // one that counts from a start the task does not have: that never rings
    public void SetWhen(long due, string repeat, string rule, string first, bool rings = true)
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
                lines.InsertRange(to, new[] { "BEGIN:VALARM", "ACTION:DISPLAY", "DESCRIPTION:Task", rings ? "TRIGGER;RELATED=END:PT0S" : "TRIGGER;RELATED=START:PT0S", "END:VALARM" });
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

    // which colleague wrote it down for somebody (Team.cs)
    public string From { get { string v = Value(From_); return Team.LoginOk(v) ? v : ""; } set { if (Team.LoginOk(value)) Set(From_, From_ + ":" + value); } }

    public void SetNotes(string text) { if (text == "") Drop("DESCRIPTION"); else Set("DESCRIPTION", "DESCRIPTION:" + Escaped(text)); Look(); }

    public string Priority { get { return Value("PRIORITY"); } }

    // when it comes again by its rule, also if this one time was put off
    public DateTime Meant
    {
        get
        {
            DateTime at;
            return First != "" && !Moved && DateTime.TryParseExact(First, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out at) ? at : TaskSync.Local(Due);
        }
    }

    // For an app that is not ours (CalendarExport.cs): without our own lines. One that comes again gets the time of the clock instead of UTC,
    // or "every day at 9" would be at 10 after the clocks change; and a start, which the standard wants with a rule and some apps insist on
    public string ForOthers()
    {
        const string utc = @"\A(DUE|DTSTART)[^:]*:\d{8}T\d{6}Z\z", clock = "yyyyMMdd'T'HHmmss";
        var at = Meant;
        if (Get("RRULE") != null && Due != 0)
        {
            foreach (int i in Own().ToList())
            {
                if (Regex.IsMatch(lines[i], utc, RegexOptions.IgnoreCase))
                    lines[i] = Name(lines[i]) == "DUE" ? "DUE:" + at.ToString(clock, CultureInfo.InvariantCulture) : "DTSTART:" + TaskSync.Local(At("DTSTART") ?? Due).ToString(clock, CultureInfo.InvariantCulture);
                // the last day has to be said in the same way
                else if (Name(lines[i]) == "RRULE")
                    lines[i] = Regex.Replace(lines[i], @"(?<=UNTIL=)\d{8}T\d{6}Z", m =>
                    {
                        DateTime end;
                        return DateTime.TryParseExact(m.Value, clock + "'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out end) ? end.ToString(WholeDay ? "yyyyMMdd" : clock, CultureInfo.InvariantCulture) : m.Value;
                    });
            }
            if (Get("DTSTART") == null) { int due = Own().Where(i => Name(lines[i]) == "DUE").DefaultIfEmpty(-1).First(); if (due >= 0) Set("DTSTART", "DTSTART" + lines[due].Substring(3)); }
        }
        Drop(Ours, OfAi, From_);
        if (Get("DTSTAMP") == null) Set("DTSTAMP", "DTSTAMP:" + TaskSync.Utc(Now));
        return Folded(lines);
    }

    // takes the alarms out that count from the start or the end; with a time: instead those that were meant for a moment before it
    void Alarms(long before = 0)
    {
        for (int i = to - 1; i > from; i--)
        {
            if (!Is(lines[i], "BEGIN:VALARM")) continue;
            int end = lines.FindIndex(i, l => Is(l, "END:VALARM"));
            if (end < 0 || end > to) continue;
            string moment = lines.Skip(i).Take(end - i).FirstOrDefault(l => Name(l) == "TRIGGER" && l.ToUpperInvariant().Contains("VALUE=DATE-TIME"));
            if ((moment != null) != (before > 0)) continue;
            if (moment != null) { var l = Ics.Parse(moment); var m = l == null ? null : Ics.Time(l, l.Value); if (m == null || m.Wall.Year < 1971 || m.Wall.Year > 2200 || TaskSync.Ms(m.Local(m.Wall)) > before) continue; }
            lines.RemoveRange(i, end - i + 1);
            to -= end - i + 1;
        }
    }

}
