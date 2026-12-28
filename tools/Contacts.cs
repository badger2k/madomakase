// Contacts: people with their numbers, addresses and birthdays, in an address book on the server of Settings > Sync Devices (CardDAV, the
// same server and password as the tasks), so they are on every PC and, with DAVx5, on the phone. The widget is MadoContacts.qml; the
// calendar on the bar shows their birthdays, and events and tasks with somebody's name in them lead to that contact.
//
//   MadomakaseHelper.exe --contacts sync [now]   contacts.json next to settings.json; without "now" not if it is newer than a minute
//   MadomakaseHelper.exe --contacts do           what the widget wants changed, from contacts-ask.json. Private: not on a command line
//       { "id", "do": "add" | "change" | "remove" | "undo", "h", "m": where it is and its mark, "undo",
//         "name", "org", "phones", "mails", "address", "birthday", "note": as text; what is left out stays as it was }
//     and gets contacts-said.json: { "id", "error", "undo", "new": where a new one is }. The widget empties the file.
//   MadomakaseHelper.exe --contacts popup        opens or closes the widget's popup (Ctrl+Alt+Shift+F13, see Launcher.cs)
//
// Other apps write into the same cards: only the lines that have to change are changed, so pictures and what we do not know stay.
// Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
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

// One contact as the server has it: all its lines (vCard 3 and 4)
public sealed class Card
{
    readonly List<string> lines;
    public string Uid = "", Name = "", Org = "", Address = "", Birthday = "", Note = "";       // Birthday: 1984-12-29, or --12-29 without a year
    public List<string[]> Phones = new List<string[]>(), Mails = new List<string[]>();         // { what kind, the number }

    Card(List<string> all) { lines = all; Look(); }

    public static Card New(string uid) { return new Card(new List<string> { "BEGIN:VCARD", "VERSION:3.0", "PRODID:-//madomakase//Contacts//EN", "UID:" + uid, "END:VCARD" }); }

    // null: there is none in it
    public static Card Read(string text) { return All(text).FirstOrDefault(); }
    public static List<Card> All(string text)
    {
        var list = new List<Card>();
        List<string> one = null;
        foreach (string l in IcsItem.Unfold(text ?? ""))
        {
            if (IcsItem.Is(l, "BEGIN:VCARD")) one = new List<string>();
            if (one == null) continue;
            one.Add(l);
            if (!IcsItem.Is(l, "END:VCARD")) continue;
            list.Add(new Card(one)); one = null;
        }
        return list;
    }

    // "item1.TEL;TYPE=CELL:..." -> TEL
    static string Of(string line) { var m = Regex.Match(line, @"\A(?:[A-Za-z0-9-]+\.)?([A-Za-z0-9-]+)[;:]"); return m.Success ? m.Groups[1].Value.ToUpperInvariant() : ""; }
    IEnumerable<string> With(string name) { return lines.Where(l => Of(l) == name); }
    static string Value(string line) { var l = line == null ? null : Ics.Parse(line); return l == null ? "" : l.Value; }
    static string Clean(string v) { return Regex.Replace(new string(Ics.Plain(v).Select(c => char.IsControl(c) ? ' ' : c).ToArray()), @"\s+", " ").Trim(); }
    static string Escape(string text) { return Regex.Replace(text, @"([\\;,])", @"\$1"); }
    // the parts between ; that are not escaped
    static string[] Parts(string v) { return Regex.Split(v, @"(?<=(?:\A|[^\\])(?:\\\\)*);").Select(Clean).ToArray(); }

    void Look()
    {
        Uid = Clean(Value(With("UID").FirstOrDefault()));
        Name = Clean(Value(With("FN").FirstOrDefault()));
        Org = string.Join(", ", Parts(Value(With("ORG").FirstOrDefault())).Where(p => p != ""));
        if (Name == "") { var n = Parts(Value(With("N").FirstOrDefault())); Name = string.Join(" ", new[] { 3, 1, 2, 0, 4 }.Where(i => i < n.Length && n[i] != "").Select(i => n[i])); }
        if (Name == "") Name = Org;
        Phones = With("TEL").Select(l => new[] { Kind(l), Number(Value(l)) }).Where(p => p[1] != "").ToList();
        Mails = With("EMAIL").Select(l => new[] { Kind(l), Clean(Value(l)) }).Where(p => p[1] != "").ToList();
        Address = Place(With("ADR").FirstOrDefault());
        Birthday = Born(With("BDAY").FirstOrDefault());
        // the line breaks first; \\ stays as it is until Clean, or the \\n in C:\\new would be one, too
        Note = Regex.Replace(Value(With("NOTE").FirstOrDefault()), @"\\(.)", m => m.Groups[1].Value == "n" || m.Groups[1].Value == "N" ? "\n" : m.Value);
        Note = string.Join("\n", Note.Split('\n').Select(Clean)).Trim();
    }

    static string Number(string v) { return Clean(Regex.Replace(v, @"\A(?i:tel):", "").Split(';')[0]); }

    static string Kind(string line)
    {
        int end = line.IndexOf(':');
        string head = end < 0 ? "" : line.Substring(0, end).ToUpperInvariant();
        foreach (var k in new[] { new[] { "CELL", "mobile" }, new[] { "IPHONE", "mobile" }, new[] { "WORK", "work" }, new[] { "HOME", "home" } }) if (Regex.IsMatch(head, @"[;=,""]" + k[0] + @"(?![A-Z])")) return k[1];
        return "";
    }

    static string Place(string line)
    {
        var p = Parts(Value(line));
        Func<int, string> at = i => i < p.Length ? p[i] : "";
        return string.Join(", ", new[] { at(0), at(1), at(2), (at(5) + " " + at(3)).Trim(), at(4), at(6) }.Where(x => x != ""));
    }

    static string Born(string line)
    {
        if (line == null) return "";
        var m = Regex.Match(Value(line), @"\A(\d{4}|--)-?(\d\d)-?(\d\d)(?:T.*)?\z");
        if (!m.Success) return "";
        string year = m.Groups[1].Value;
        // Apple's way to leave out the year, which the others know, too
        if (year == "1604" || Regex.IsMatch(line, "(?i);X-APPLE-OMIT-YEAR=" + year + "[;:]")) year = "--";
        DateTime d;
        if (!DateTime.TryParseExact((year == "--" ? "2000" : year) + m.Groups[2].Value + m.Groups[3].Value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return "";
        return (year == "--" ? "--" : year + "-") + d.ToString("MM-dd", CultureInfo.InvariantCulture);
    }

    // ---- changes
    void Set(string name, string line)
    {
        int at = lines.FindIndex(l => Of(l) == name);
        if (at >= 0) lines[at] = line; else lines.Insert(lines.Count - 1, line);
    }
    void Drop(string name) { lines.RemoveAll(l => Of(l) == name); }

    public void SetName(string name)
    {
        if (name == Name && With("FN").Any()) return;
        int cut = name.LastIndexOf(' ');
        Set("FN", "FN:" + Escape(name));
        Set("N", "N:" + (cut < 0 ? ";" + Escape(name) : Escape(name.Substring(cut + 1)) + ";" + Escape(name.Substring(0, cut))) + ";;;");
        Name = name;
    }
    public void SetOrg(string org) { if (org == Org) return; if (org == "") Drop("ORG"); else Set("ORG", "ORG:" + Escape(org)); Org = org; }
    public void SetNote(string note) { if (note == Note) return; if (note == "") Drop("NOTE"); else Set("NOTE", "NOTE:" + Escape(note).Replace("\n", "\\n")); Note = note; }
    public void SetAddress(string address)
    {
        if (address == Address) return;
        if (address == "") { int at = lines.FindIndex(l => Of(l) == "ADR"); if (at >= 0) lines.RemoveAt(at); }
        else
        {
            // "Street 1, 12345 City, Country"
            var p = address.Split(',').Select(x => x.Trim()).Where(x => x != "").ToArray();
            int town = Array.FindIndex(p, x => Regex.IsMatch(x, @"\A[A-Z]{0,2}-?\d{4,6} \S"));
            if (town < 0 && p.Length > 1) town = 1;
            var m = town < 0 ? null : Regex.Match(p[town], @"\A((?:[A-Z]{1,2}-)?\d{4,6}) (.+)\z");
            string street = string.Join(", ", town < 0 ? p : p.Take(town)), code = m != null && m.Success ? m.Groups[1].Value : "", city = town < 0 ? "" : code != "" ? m.Groups[2].Value : p[town], land = town < 0 ? "" : string.Join(", ", p.Skip(town + 1));
            Set("ADR", "ADR;TYPE=HOME:;;" + Escape(street) + ";" + Escape(city) + ";;" + Escape(code) + ";" + Escape(land));
        }
        Address = address;
    }
    public void SetBirthday(string born)
    {
        if (born == Birthday) return;
        if (born == "") Drop("BDAY");
        else Set("BDAY", born.StartsWith("--", StringComparison.Ordinal) ? "BDAY;VALUE=date;X-APPLE-OMIT-YEAR=1604:1604-" + born.Substring(2) : "BDAY;VALUE=date:" + born);
        Birthday = born;
    }
    public void SetPhones(List<string[]> now) { Phones = Several("TEL", Phones, now, l => Number(Value(l)), k => k == "mobile" ? ";TYPE=CELL" : k == "" ? "" : ";TYPE=" + k.ToUpperInvariant()); }
    public void SetMails(List<string[]> now) { Mails = Several("EMAIL", Mails, now, l => Clean(Value(l)), k => ";TYPE=INTERNET" + (k == "" || k == "mobile" ? "" : "," + k.ToUpperInvariant())); }

    // those that stay keep their line as another app wrote it
    List<string[]> Several(string name, List<string[]> was, List<string[]> now, Func<string, string> value, Func<string, string> type)
    {
        if (was.Count == now.Count && !was.Where((w, i) => w[0] != now[i][0] || w[1] != now[i][1]).Any()) return was;
        var old = With(name).ToList();
        int at = lines.FindIndex(l => Of(l) == name);
        if (at < 0) at = lines.Count - 1;
        Drop(name);
        foreach (var n in now)
        {
            string line = old.FirstOrDefault(l => value(l) == n[1] && Kind(l) == n[0]);
            if (line != null) old.Remove(line);
            lines.Insert(at++, line ?? name + type(n[0]) + ":" + Escape(n[1]));
        }
        return now;
    }

    public string Write()
    {
        lines.RemoveAll(l => Of(l) == "REV");
        lines.Insert(lines.Count - 1, "REV:" + TaskSync.Utc(TaskSync.Ms(DateTime.Now)));
        return Text;
    }
    public string Text { get { return IcsItem.Folded(lines); } }

    // the same name, numbers and addresses: the same one, whatever its UID
    public string Like { get { return Name.ToLowerInvariant() + "|" + string.Join(",", Phones.Select(p => Regex.Replace(p[1], @"[^\d+]", "")).OrderBy(p => p, StringComparer.Ordinal)) + "|" + string.Join(",", Mails.Select(p => p[1].ToLowerInvariant()).OrderBy(p => p, StringComparer.Ordinal)); } }

    // ---- from a form: the widget's, and that of the console of madomakase-server. Only what is named in it changes
    public void Take(Dictionary<string, object> ask)
    {
        Func<string, int, string> said = (k, most) => { string s = Json.Get(ask, k) as string; return s == null ? null : Cut(Regex.Replace(new string(s.Select(c => char.IsControl(c) ? ' ' : c).ToArray()), @"\s+", " ").Trim(), most); };
        string t;
        if ((t = said("name", 200)) != null) SetName(t);
        if ((t = said("org", 200)) != null) SetOrg(t);
        if ((t = said("address", 400)) != null) SetAddress(t);
        if ((t = said("birthday", 40)) != null) SetBirthday(Day(t));
        if ((t = said("phones", 1000)) != null) SetPhones(Typed(t, p => Regex.IsMatch(p, @"\A[+0-9*#][0-9 ()/.*#+-]{1,39}\z"), "This is no phone number:"));
        if ((t = said("mails", 1000)) != null) SetMails(Typed(t, p => Regex.IsMatch(p, @"\A[^\s@<>""]{1,64}@[^\s@<>""/\\]{1,190}\z"), "This is no mail address:"));
        t = Json.Get(ask, "note") as string;
        if (t != null) SetNote(Cut(string.Join("\n", t.Replace("\r", "").Split('\n').Select(l => new string(l.Where(c => !char.IsControl(c)).ToArray()).TrimEnd())).Trim(), 4000));
    }

    // "mobile +49 171 1234, work 030 5678" -> what kind and the number. MadoContacts.qml writes it the same way
    static readonly Dictionary<string, string> KindWords = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "mobile", "mobile" }, { "cell", "mobile" }, { "mobil", "mobile" }, { "handy", "mobile" }, { "work", "work" }, { "office", "work" }, { "arbeit", "work" }, { "b\u00fcro", "work" }, { "home", "home" }, { "private", "home" }, { "privat", "home" } };
    static List<string[]> Typed(string text, Func<string, bool> good, string bad)
    {
        var list = new List<string[]>();
        foreach (string one in text.Split(',', ';').Select(p => p.Trim()).Where(p => p != "").Take(10))
        {
            var m = Regex.Match(one, @"\A(\p{L}+)[: ]\s*(.+)\z");
            string kind = "", value = one;
            if (m.Success && KindWords.TryGetValue(m.Groups[1].Value, out kind)) value = m.Groups[2].Value; else kind = "";
            if (!good(value)) throw new InvalidOperationException(Lang.X(bad) + " " + Cut(value, 40));
            list.Add(new[] { kind, value });
        }
        return list;
    }

    // "29.12.1984", "29.12.", "1984-12-29", "12-29", "29 December 1984", or as the Windows region writes it
    public static string Day(string text)
    {
        if (text == "") return "";
        var m = Regex.Match(text, @"\A(\d{4})-(\d{1,2})-(\d{1,2})\z");
        string y = "", mo = "", d = "";
        if (m.Success) { y = m.Groups[1].Value; mo = m.Groups[2].Value; d = m.Groups[3].Value; }
        else if ((m = Regex.Match(text, @"\A(\d{1,2})\. ?(\d{1,2})\.(?: ?(\d{4}))?\z")).Success) { d = m.Groups[1].Value; mo = m.Groups[2].Value; y = m.Groups[3].Value; }
        else if ((m = Regex.Match(text, @"\A(?:--)?(\d{1,2})-(\d{1,2})\z")).Success) { mo = m.Groups[1].Value; d = m.Groups[2].Value; }
        else
        {
            foreach (var c in new[] { CultureInfo.CurrentCulture, CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("de-DE") })
            {
                DateTime x;
                bool year = Regex.IsMatch(text, @"\d{4}");
                if (!DateTime.TryParse(year ? text : text + " 2000", c, DateTimeStyles.None, out x)) continue;
                y = year ? x.Year.ToString(CultureInfo.InvariantCulture) : ""; mo = x.Month.ToString(CultureInfo.InvariantCulture); d = x.Day.ToString(CultureInfo.InvariantCulture);
                break;
            }
        }
        DateTime day;
        if (!DateTime.TryParseExact((y == "" ? "2000" : y) + "-" + mo + "-" + d, "yyyy-M-d", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) || day.Year < 1850 || y != "" && day > DateTime.Today)
            throw new InvalidOperationException(Lang.X("This is no birthday:") + " " + Cut(text, 40));
        return (y == "" ? "--" : y + "-") + day.ToString("MM-dd", CultureInfo.InvariantCulture);
    }

    // "1984-12-29" and "--12-29" as the region of Windows writes them
    public static string DayText(string s)
    {
        DateTime d;
        bool yearly = s.StartsWith("--");
        if (!DateTime.TryParseExact(yearly ? "2000" + s.Substring(1) : s, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out d)) return s;
        return d.ToString(yearly ? "M" : "d");
    }
    internal static string Cut(string s, int most) { return s.Length > most ? s.Substring(0, most) : s; }
}

public static class Contacts
{
    const string Folder = "madomakase-contacts", BirthdaysKey = "contact_birthdays";
    const int Most = 5000, MostFile = 30000000;
    public static string File_ { get { return CalendarEdit.Beside("contacts.json"); } }
    public static string AskFile { get { return CalendarEdit.Beside("contacts-ask.json"); } }
    public static string SaidFile { get { return CalendarEdit.Beside("contacts-said.json"); } }

    public static bool Used { get { var c = TaskSync.Load(HelperSettings.Load()); return c != null && c.Book != ""; } }
    public static bool Birthdays
    {
        get { return Json.Bool(Json.Get(HelperSettings.Load(), BirthdaysKey), true); }
        set { var s = HelperSettings.Load(); if (value) s.Remove(BirthdaysKey); else s[BirthdaysKey] = false; HelperSettings.Save(s); }
    }

    public static int Command(string[] a)
    {
        if (a.Length == 1 && a[0] == "do") return Asked();
        if (a.Length < 1 || a.Length > 2 || a[0] != "sync") return 2;
        return Sync(a.Length == 2 && a[1] == "now") ? 0 : 1;
    }

    // ---------------------------------------------------------------- on and off
    // An address book on the same server, with the same password: looked for there, or made. Off: it stays on the server
    public static void Switch(bool on)
    {
        var c = TaskSync.Load(HelperSettings.Load());
        if (c == null) throw new InvalidOperationException("No server is connected. Settings > Sync Devices");
        string book = on ? Find(c) : "";
        var s = HelperSettings.Load();
        var o = Json.Obj(Json.Get(s, TaskSync.Key));
        if (o == null) throw new InvalidOperationException("No server is connected. Settings > Sync Devices");
        if (on) o["contacts"] = book; else o.Remove("contacts");
        s[TaskSync.Key] = o;
        HelperSettings.Save(s);
        if (on) Sync(true); else Forget();
        // the widget comes with it, and goes with it
        try
        {
            var layout = Json.ReadFile(HelperSettings.LayoutFile);
            var hidden = Json.List(Json.Get(layout, "hidden")).OfType<string>().Where(h => h != "contacts").Cast<object>().ToList();
            if (!on) hidden.Add("contacts");
            layout["hidden"] = hidden;
            if (!new[] { "left", "center", "right" }.Any(k => Json.List(Json.Get(layout, k)).Contains("contacts"))) { var right = Json.List(Json.Get(layout, "right")).ToList(); right.Insert(0, "contacts"); layout["right"] = right; }
            Json.WriteFile(HelperSettings.LayoutFile, layout);
        }
        catch (IOException) { }                                                        // no bar
        catch (UnauthorizedAccessException) { }
    }
    public static void Forget() { foreach (string f in new[] { File_, AskFile, SaidFile }) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    // did madomakase make one there before?
    public static bool Has(TaskSync.Connection c)
    {
        Uri home;
        try { return Books(c.Url, TaskSync.Pass(c), out home).Any(IsOurs); } catch (Exception) { return false; }
    }
    static bool IsOurs(Calendar.Cal b) { return b.Id.TrimEnd('/').EndsWith("/" + Folder, StringComparison.Ordinal); }

    // the one madomakase made, else the only one there is
    static string Find(TaskSync.Connection c)
    {
        string pass = TaskSync.Pass(c);
        Uri home;
        var all = Books(c.Url, pass, out home);
        all.RemoveAll(l => Team.Shared(l.Id));
        var one = all.FirstOrDefault(IsOurs) ?? (all.Count == 1 ? all[0] : null);
        if (one != null) return one.Id;
        if (home == null) throw new InvalidOperationException("This server has no contacts");
        var u = new Uri(home.AbsoluteUri.TrimEnd('/') + "/" + Folder + "/");
        try
        {
            Calendar.Send("MKCOL", u, "<?xml version=\"1.0\" encoding=\"utf-8\"?><d:mkcol xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:carddav\"><d:set><d:prop><d:resourcetype><d:collection/><c:addressbook/></d:resourcetype><d:displayname>" +
                SecurityElement.Escape(Lang.X("Contacts")) + "</d:displayname></d:prop></d:set></d:mkcol>", "application/xml", null, pass, null);
        }
        catch (WebException e) { if (TaskSync.Code(e) == 0) throw; throw new InvalidOperationException("The server does not let madomakase make an address book. Make one there first"); }
        return u.AbsoluteUri;
    }

    static XmlDocument Ask(Uri u, string pass, string props, string depth, out Uri at)
    {
        Uri ended = u;
        string answer = Calendar.Send("PROPFIND", u, "<?xml version=\"1.0\" encoding=\"utf-8\"?><d:propfind xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:carddav\"><d:prop>" + props + "</d:prop></d:propfind>", "application/xml", new Dictionary<string, string> { { "Depth", depth } }, pass, (x, r) => ended = x);
        at = ended;
        return Calendar.Xml(answer);
    }
    static string Href(XmlNode n, string name) { var x = n.SelectSingleNode(".//*[local-name()='" + name + "']/*[local-name()='href']"); return x == null ? "" : x.InnerText.Trim(); }

    // the address books of the account; home: where a new one can be made
    static List<Calendar.Cal> Books(string url, string pass, out Uri home)
    {
        home = null;
        var start = Calendar.Address(url);
        WebException first = null;
        foreach (var u in new[] { start, new Uri(start, "/.well-known/carddav") })
        {
            Uri at;
            XmlDocument x;
            try { x = Ask(u, pass, "<d:current-user-principal/><c:addressbook-home-set/>", "0", out at); }
            catch (WebException e) { first = first ?? e; if (TaskSync.Code(e) == 0 || TaskSync.Code(e) == 401) throw; continue; }
            string where = Href(x, "addressbook-home-set");
            if (where == "")
            {
                string who = Href(x, "current-user-principal");
                if (who == "") continue;
                where = Href(Ask(Calendar.Near(at, who), pass, "<c:addressbook-home-set/>", "0", out at), "addressbook-home-set");
                if (where == "") continue;
            }
            home = Calendar.Near(at, where);
            var list = new List<Calendar.Cal>();
            foreach (XmlNode r in Ask(home, pass, "<d:displayname/><d:resourcetype/>", "1", out at).SelectNodes("//*[local-name()='response']"))
            {
                if (r.SelectSingleNode(".//*[local-name()='resourcetype']/*[local-name()='addressbook']") == null) continue;
                var href = r.SelectSingleNode("./*[local-name()='href']");
                if (href != null) list.Add(new Calendar.Cal { Id = Calendar.Near(at, href.InnerText.Trim()).AbsoluteUri, Name = Calendar.One(r, "displayname"), Color = "" });
            }
            return list;
        }
        if (first != null) throw first;
        throw new InvalidOperationException("This server has no contacts");
    }

    // ---------------------------------------------------------------- reading
    public static List<TaskSync.Found> Full(TaskSync.Connection c, int seconds = 60) { return Full(c, c.Book, seconds); }
    static List<TaskSync.Found> Full(TaskSync.Connection c, string book, int seconds)
    {
        Uri list = TaskSync.Folder(book);
        return TaskSync.Read(list, Calendar.Send("REPORT", list, "<?xml version=\"1.0\" encoding=\"utf-8\"?><c:addressbook-query xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:carddav\"><d:prop><d:getetag/><c:address-data/></d:prop><c:filter><c:prop-filter name=\"FN\"/></c:filter></c:addressbook-query>",
            "application/xml", new Dictionary<string, string> { { "Depth", "1" } }, TaskSync.Pass(c), null, seconds)).Where(f => f.Text != null).ToList();
    }

    public static bool Sync(bool now)
    {
        var c = TaskSync.Load(HelperSettings.Load());
        if (c == null || c.Book == "") { Forget(); return true; }
        bool good = true;
        Calendar.Alone(() =>
        {
            object was = null;
            try { was = Json.ReadFile(File_); } catch { }
            double at = Json.Num(Json.Get(was, "at"), 0), here = TaskSync.Ms(DateTime.Now);
            bool same = Json.Get(was, "book") as string == c.Book;
            if (!now && same && Json.Get(was, "error") as string == "" && here >= at && here - at < 60000) return;
            var o = new Dictionary<string, object> { { "at", here }, { "book", c.Book }, { "error", "" }, { "events", c.Cal != "" && BarConfig.CalendarKey != "" }, { "tasks", BarConfig.OnBar("remind") } };
            try
            {
                // in a team the address book of the company as well (Team.cs)
                var team = Team.Fresh(c, TaskSync.Pass(c));
                string company = team == null ? "" : team.Book, tag = TaskSync.Tag(TaskSync.Folder(c.Book), TaskSync.Pass(c));
                if (company != "" && tag != "")
                    try { tag += " " + TaskSync.Tag(TaskSync.Folder(company), TaskSync.Pass(c)); }
                    catch (WebException e) { if (TaskSync.Code(e) == 0) throw; company = ""; Team.Forget(); }
                o["tag"] = tag; o["company"] = company != "";
                o["items"] = tag != "" && same && Json.Get(was, "tag") as string == tag && Json.Get(was, "items") != null ? Json.Get(was, "items") : Rows(Full(c), company == "" ? new List<TaskSync.Found>() : Full(c, company, 60));
            }
            catch (Exception e)
            {
                if (!(e is WebException) && !(e is InvalidOperationException) && !(e is XmlException)) throw;
                good = false;
                // what was read before stays to be seen
                o["error"] = Explain(e); o["tag"] = same ? Json.Get(was, "tag") as string ?? "" : ""; o["items"] = same ? (Json.Get(was, "items") ?? new List<object>()) : new List<object>();
            }
            Json.WriteFile(File_, o);
        });
        return good;
    }

    static List<object> Rows(List<TaskSync.Found> own, List<TaskSync.Found> company)
    {
        return own.Select(f => new { f, c = Card.Read(f.Text), who = "" }).Concat(company.Select(f => new { f, c = Card.Read(f.Text), who = Team.Company })).Where(x => x.c != null && x.c.Name != "").OrderBy(x => x.c.Name, StringComparer.CurrentCultureIgnoreCase).Take(Most).Select(x => (object)new Dictionary<string, object> {
            { "h", x.f.Href }, { "m", x.f.Mark }, { "who", x.who }, { "name", Card.Cut(x.c.Name, 200) }, { "org", Card.Cut(x.c.Org, 200) }, { "phones", Pairs(x.c.Phones) }, { "mails", Pairs(x.c.Mails) }, { "address", Card.Cut(x.c.Address, 400) }, { "birthday", x.c.Birthday }, { "note", Card.Cut(x.c.Note, 4000) } }).ToList();
    }
    static List<object> Pairs(List<string[]> all) { return all.Take(10).Select(p => (object)new List<object> { p[0], Card.Cut(p[1], 200) }).ToList(); }

    // what the last look found
    public static List<object> List { get { try { return Json.List(Json.Get(Json.ReadFile(File_), "items")).ToList(); } catch { return new List<object>(); } } }

    public static string Explain(Exception e)
    {
        var w = e as WebException;
        int code = w == null ? 0 : TaskSync.Code(w);
        if (code == 412 || code == 409) return Meanwhile;
        if (code == 404 || code == 410) return "The contacts are no longer on the server";
        if (code == 507) return "The server has no room left";
        return Calendar.Explain(e);
    }
    const string Meanwhile = "It was changed on another device meanwhile. Look again";

    // ---------------------------------------------------------------- changing
    static int Asked()
    {
        Dictionary<string, object> ask;
        try { ask = Json.ReadFile(AskFile); } catch { return 2; }
        finally { try { File.Delete(AskFile); } catch { } }
        Dictionary<string, object> undo = null;
        string error = "", made = "";
        try { undo = Do(ask, out made); } catch (Exception e) { error = Explain(e); if (!(e is WebException) && !(e is InvalidOperationException)) ErrorLog.Add("contacts", new InvalidOperationException(e.GetType().Name)); }
        Json.WriteFile(SaidFile, new Dictionary<string, object> { { "id", Json.Get(ask, "id") }, { "error", error }, { "undo", undo }, { "new", made } });
        return error == "" ? 0 : 1;
    }

    // gives what takes it back; an exception says what was wrong
    public static Dictionary<string, object> Do(Dictionary<string, object> ask, out string made)
    {
        made = "";
        bool reached = true;
        try { return Change(ask, out made); }
        catch (WebException e) { reached = e.Response != null; throw; }
        finally { if (reached) Sync(true); }                                           // also after "changed meanwhile": then it shows how it is
    }

    static Dictionary<string, object> Change(Dictionary<string, object> ask, out string made)
    {
        made = "";
        Func<string, string> at = k => Json.Get(ask, k) as string ?? "";
        var c = TaskSync.Load(HelperSettings.Load());
        if (c == null || c.Book == "") throw new InvalidOperationException("The contacts are off. Settings > Sync Devices");
        string pass = TaskSync.Pass(c), what = at("do");
        Uri list = TaskSync.Folder(c.Book);
        var team = Team.Load();
        Func<string, Uri> holds = h => h == "" ? null : new[] { c.Book, team == null ? "" : team.Book }.Where(a => a != "").Select(TaskSync.Folder).FirstOrDefault(u => TaskSync.Inside(u, h));
        if (what == "undo")
        {
            object u = Json.Get(ask, "undo");
            Func<string, string> of = k => Json.Get(u, k) as string ?? "";
            list = holds(of("href"));
            if (list == null) throw new InvalidOperationException("There is nothing to undo");
            if (of("text") == "") { TaskSync.Delete(list, pass, of("href"), of("mark")); return null; }
            if (Card.Read(of("text")) == null) throw new InvalidOperationException("There is nothing to undo");
            Put(list, pass, of("href"), of("text"), of("mark") == "gone" ? null : of("mark"));
            return null;
        }
        if (what == "add")
        {
            if (at("for") == Team.Company) { if (team == null || team.Book == "") throw new InvalidOperationException("There is no address book of the company. Look again"); list = TaskSync.Folder(team.Book); }
            string id = Guid.NewGuid().ToString(), where = list.AbsolutePath + id + ".vcf";
            var x = Card.New(id);
            x.Take(ask);
            if (x.Name == "") throw new InvalidOperationException("The name is missing");
            string mark = Put(list, pass, where, x.Write(), null);
            made = where;
            return Undo(where, "", mark);
        }
        if (what != "change" && what != "remove") throw new InvalidOperationException("That did not work");
        string href = at("h");
        list = holds(href);
        if (list == null) throw new InvalidOperationException("That did not work");
        var now = TaskSync.Get(list, pass, href);
        if (at("m") != "" && now.Mark != at("m")) throw new InvalidOperationException(Meanwhile);
        if (what == "remove") { TaskSync.Delete(list, pass, href, now.Mark); return Undo(href, now.Text, "gone"); }
        var one = Card.Read(now.Text);
        if (one == null) throw new InvalidOperationException("That did not work");
        one.Take(ask);
        if (one.Name == "") throw new InvalidOperationException("The name is missing");
        return Undo(href, now.Text, Put(list, pass, href, one.Write(), now.Mark));
    }
    static string Put(Uri list, string pass, string href, string text, string mark) { return TaskSync.Put(list, pass, href, text, mark, 20, "text/vcard"); }
    static Dictionary<string, object> Undo(string href, string text, string mark) { return new Dictionary<string, object> { { "href", href }, { "text", text }, { "mark", mark } }; }

    // ---------------------------------------------------------------- files
    // for the daily copy, the export and other apps; "": there are none
    public static string AllText(TaskSync.Connection c, out int count)
    {
        var all = Full(c, 300).SelectMany(f => Card.All(f.Text)).ToList();
        count = all.Count;
        return string.Concat(all.Select(x => x.Text));
    }

    // a .vcf file of another app. Those that are here already stay as they are
    public static void Import(string file, Action<int, int> far, out int added, out int there, out int failed)
    {
        added = there = failed = 0;
        file = Trusted.Full((file ?? "").Trim().Trim('"'));
        if (!File.Exists(file)) throw new InvalidOperationException("There is no such file");
        if (new FileInfo(file).Length > MostFile) throw new InvalidOperationException("The file is too large");
        var cards = Card.All(File.ReadAllText(file, Encoding.UTF8)).Where(x => x.Name != "").ToList();
        if (cards.Count == 0) throw new InvalidOperationException("There are no contacts in this file");
        if (cards.Count > Most) throw new InvalidOperationException("The file is too large");
        var c = TaskSync.Load(HelperSettings.Load());
        if (c == null || c.Book == "") throw new InvalidOperationException("The contacts are off. Settings > Sync Devices");
        Uri list = TaskSync.Folder(c.Book);
        string pass = TaskSync.Pass(c);
        var known = Full(c, 300).Select(f => Card.Read(f.Text)).Where(x => x != null).ToList();
        var ids = new HashSet<string>(known.Select(x => x.Uid).Where(u => u != ""));
        var same = new HashSet<string>(known.Select(x => x.Like));
        for (int i = 0; i < cards.Count; i++)
        {
            var x = cards[i];
            if (far != null) far(i, cards.Count);
            if (x.Uid != "" && ids.Contains(x.Uid) || !same.Add(x.Like)) { there++; continue; }
            string text = x.Text, id = Guid.NewGuid().ToString();
            if (x.Uid == "") text = Regex.Replace(text, @"\ABEGIN:VCARD\r\n", "BEGIN:VCARD\r\nUID:" + id + "\r\n", RegexOptions.IgnoreCase); else ids.Add(x.Uid);
            try { Put(list, pass, list.AbsolutePath + id + ".vcf", text, null); added++; }
            catch (WebException e) { int code = TaskSync.Code(e); if (code == 0 || code == 401 || code == 403 || code == 507) throw; failed++; }
        }
        Sync(true);
    }
    public static string Told(int added, int there, int failed) { return string.Format(Lang.X("Contacts taken over: {0}"), added) + (there > 0 ? ". " + string.Format(Lang.X("{0} were here already"), there) : "") + (failed > 0 ? ". " + string.Format(Lang.X("{0} did not work"), failed) : ""); }
}
