// Team: the others on the server of Settings > Sync Devices, if whoever runs it made it one for a team (Madomakase Server > People). Then
// there are, next to one's own lists, which nobody else can open, in one's own area there:
//   work-<login>-calendar, work-<login>-tasks   what each one has to do at work; all see it, and add, change and remove entries for each other
//   company-calendar, company-contacts          the same for all
// They are found by these names, only on that server and only there; nothing has to be set here. team.json next to settings.json is what the
// last look found, for the widgets: { "at", "me", "people": [ { "login", "name", "calendar", "tasks", "color", "me" } ],
// "company": { "calendar", "contacts", "color" }, "colors": { "tomato": "Customer visit" }, "work": the working time (WorkTime.cs) }: what the colours of events mean there, as whoever
// runs the server wrote it (in the description of the company's calendar). Without a team there is no such file.
// Whose a task or an event is ("who"): "" one's own, private; a login: that one's at work; "company".
// Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

public sealed class Colleague { public string Login = "", Name = "", Cal = "", Tasks = "", Colour = ""; public bool Me; }

public sealed class Team
{
    public const string Company = "company";
    public List<Colleague> People = new List<Colleague>();
    public string Cal = "", Book = "", Colour = "";                                    // the company's
    public Dictionary<string, string> Kinds = new Dictionary<string, string>();        // colour (Appointment.Colours): what it means
    public string Work = "";                                                           // working hours and days off, as text (WorkTime.cs)
    long at;

    public static string File_ { get { return CalendarEdit.Beside("team.json"); } }
    public static bool LoginOk(string s) { return Regex.IsMatch(s ?? "", @"\A[a-z][a-z0-9]{0,19}\z"); }

    // one that others see: never to be taken for one's own
    public static bool Shared(string address) { return Regex.IsMatch(address, @"/(work-[a-z][a-z0-9]*-(tasks|calendar)|company-(calendar|contacts))/?\z"); }

    // null: there is none
    public static Team Load()
    {
        object o;
        if (!MadoServer.On) return null;
        try { if (!File.Exists(File_)) return null; o = Json.ReadFile(File_); } catch (Exception e) { if (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is FormatException || e is InvalidOperationException) return null; throw; }
        Func<object, string, string> of = (x, k) => Json.Get(x, k) as string ?? "";
        object c = Json.Get(o, "company");
        var t = new Team { at = (long)Json.Num(Json.Get(o, "at"), 0), Cal = of(c, "calendar"), Book = of(c, "contacts"), Colour = of(c, "color"), Work = of(o, "work") };
        foreach (var p in Json.List(Json.Get(o, "people")))
            if (LoginOk(of(p, "login"))) t.People.Add(new Colleague { Login = of(p, "login"), Name = of(p, "name"), Cal = of(p, "calendar"), Tasks = of(p, "tasks"), Colour = of(p, "color"), Me = Json.Bool(Json.Get(p, "me"), false) });
        t.Kinds = KindsOf(Json.Obj(Json.Get(o, "colors")));
        return t.People.Count == 0 && t.Cal == "" ? null : t;
    }

    static Dictionary<string, string> KindsOf(IDictionary<string, object> o)
    {
        var k = new Dictionary<string, string>();
        if (o != null) foreach (string c in Appointment.Colours) { object name; if (o.TryGetValue(c, out name) && name is string && (string)name != "") k[c] = (string)name; }
        return k;
    }
    // "tomato = Customer visit; dodgerblue = Office", from the server
    public static Dictionary<string, string> KindsIn(string text)
    {
        var k = new Dictionary<string, object>();
        foreach (Match m in Regex.Matches(text ?? "", @"(?:\A|;)\s*([a-z]{3,20}) = ([^;=\x00-\x1f]{1,30})(?=;|\z)")) k[m.Groups[1].Value] = m.Groups[2].Value.Trim();
        return KindsOf(k);
    }

    // others.json: which side a widget opens on (MadoSides.qml), also what install.ps1 -WithOthers chose before there was a team
    public static bool WithOthers(string widget) { try { return File.Exists(CalendarEdit.Beside("others.json")) && Json.Bool(Json.Get(Json.ReadFile(CalendarEdit.Beside("others.json")), widget), false); } catch (Exception e) { if (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is FormatException || e is InvalidOperationException) return false; throw; } }

    // the parts for the server are switched off: each widget opens on one's own side
    public static void Leave() { Forget(); try { File.Delete(CalendarEdit.Beside("others.json")); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    // the next look asks the server who is there
    public static void Forget() { foreach (string f in new[] { File_, LookedFile }) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    // Looks at the server again, if the last time was a while ago. What cannot be reached stays as it was
    public static Team Fresh(TaskSync.Connection c, string pass, bool now = false)
    {
        if (!MadoServer.On) return null;                                               // other servers have no teams: they are not asked
        var was = Load();
        long here = TaskSync.Ms(DateTime.Now);
        if (!now && was != null && was.at <= here && here - was.at < 10 * 60000) return was;
        // somebody without a team is asked about it only now and then: with each start of a look that is one more question to the server
        if (!now && was == null && Looked > here - 60 * 60000 && Looked <= here) return null;
        Uri home, home2;
        List<Calendar.Cal> cals, lists;
        // the area of whoever signs in: only what lies there counts
        cals = Calendar.Discover(c.Url, pass, "VEVENT", out home);
        lists = Calendar.Discover(c.Url, pass, "VTODO", out home2);
        var t = new Team { at = here };
        if (home != null)
        {
            foreach (var l in lists)
            {
                var m = Regex.Match(Last(home, l.Id), @"\Awork-([a-z][a-z0-9]{0,19})-tasks\z");
                if (m.Success) t.Of(m.Groups[1].Value, c, l).Tasks = l.Id;
            }
            foreach (var l in cals)
            {
                string name = Last(home, l.Id);
                var m = Regex.Match(name, @"\Awork-([a-z][a-z0-9]{0,19})-calendar\z");
                if (m.Success) t.Of(m.Groups[1].Value, c, l).Cal = l.Id;
                if (name == "company-calendar") { t.Cal = l.Id; t.Colour = l.Color; t.Kinds = KindsIn(l.Says); t.Work = WorkTime.In(l.Says); t.Book = new Uri(TaskSync.Folder(home.AbsoluteUri), "company-contacts/").AbsoluteUri; }
            }
            t.People.RemoveAll(p => p.Tasks == "" || p.Cal == "");
        }
        if (t.People.Count == 0) { Forget(); Looked = here; return null; }
        if (!MadoServer.On) return null;                                               // switched off meanwhile
        t.People = t.People.OrderBy(p => p.Me ? 0 : 1).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        Json.WriteFile(File_, new Dictionary<string, object> { { "at", t.at }, { "me", c.User },
            { "people", t.People.Select(p => (object)new Dictionary<string, object> { { "login", p.Login }, { "name", p.Name }, { "calendar", p.Cal }, { "tasks", p.Tasks }, { "color", p.Colour }, { "me", p.Me } }).ToList() },
            { "company", new Dictionary<string, object> { { "calendar", t.Cal }, { "contacts", t.Book }, { "color", t.Colour } } }, { "colors", t.Kinds.ToDictionary(x => x.Key, x => (object)x.Value) }, { "work", t.Work } });
        return t;
    }

    static string LookedFile { get { return CalendarEdit.Beside("team-looked.txt"); } }
    static long Looked
    {
        get { try { return File.Exists(LookedFile) ? TaskSync.Ms(File.GetLastWriteTime(LookedFile)) : 0; } catch (IOException) { return 0; } }
        set { try { File.WriteAllText(LookedFile, ""); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    // the last part of an address directly in one's own area; "": it is somewhere else
    static string Last(Uri home, string address)
    {
        Uri list = TaskSync.Folder(home.AbsoluteUri);
        if (!TaskSync.Inside(list, address)) return "";
        string rest = TaskSync.Same(list, address).Substring(TaskSync.Same(list, "").Length).TrimEnd('/');
        return rest.Contains("/") ? "" : rest;
    }

    Colleague Of(string login, TaskSync.Connection c, Calendar.Cal l)
    {
        var p = People.FirstOrDefault(x => x.Login == login);
        if (p == null) People.Add(p = new Colleague { Login = login, Name = l.Name, Colour = l.Color, Me = login == c.User });
        return p;
    }

    public Colleague Me { get { return People.FirstOrDefault(p => p.Me); } }
    public Colleague With(string login) { return People.FirstOrDefault(p => p.Login == login); }

    // "bob, ada", "work", "company", "me": from somebody who types it; the names as they are shown, the first name, or what one signs in with
    public static List<string> Who(string said, bool events)
    {
        var t = Load();
        var all = new List<string>();
        foreach (string one in said.Split(',', ';').Select(x => x.Trim()).Where(x => x != ""))
        {
            Func<string, bool> same = x => x.Equals(one, StringComparison.CurrentCultureIgnoreCase);
            string who = null;
            if (same("me") || same("private") || same("ich") || same("privat")) who = "";
            else if (t != null)
            {
                var found = same("work") || same("arbeit") ? t.People.Where(p => p.Me).ToList() : t.People.Where(p => same(p.Login) || same(p.Name)).ToList();
                if (found.Count == 0) found = t.People.Where(p => same(p.Name.Split(' ')[0])).ToList();
                if (found.Count == 1) who = found[0].Login;
                else if (events && t.Cal != "" && (same(Company) || same("firma"))) who = Company;
            }
            if (who == null) throw new InvalidOperationException(t == null ? "This server is only for you: there is no team" : string.Format(Lang.X("Who is \"{0}\"? In the team are: {1}"), one, string.Join(", ", t.People.Select(p => p.Me ? Lang.X("work") : p.Name))));
            if (!all.Contains(who)) all.Add(who);
        }
        return all;
    }
}
