// Calendar: the events shown when the time or the date on the bar is clicked, from calendars on the internet: CalDAV
// (Nextcloud, iCloud, Fastmail, mailbox.org ...) or an .ics address (Google, Outlook, Proton). They are only read. The one on the
// server of Settings > Sync Devices (TaskSync.cs, "calendar") is one of them by itself; that one is changed here, too (CalendarEdit.cs).
//
//   MadomakaseHelper.exe --calendar sync [now]   calendar.json next to settings.json; without "now" not if it is newer than 15 minutes
//   MadomakaseHelper.exe --calendar do           what the widget wants changed, from calendar-ask.json
//   MadomakaseHelper.exe --calendar find         events of other years, from calendar-find.json (CalendarFind.cs)
//   MadomakaseHelper.exe --calendar keep         a last copy of what is on the server of this PC (uninstaller, CalendarBackup.cs)
//   MadomakaseHelper.exe --calendar forget       deletes the passwords and what was read (uninstaller)
//
// settings.json "calendars": [ { "id", "kind": "caldav" | "ics", "name", "url", "user", "off": [calendars not shown] } ]
// The password, and a secret .ics address, which is as good as one, are only in Windows Credential Manager, never in a file.
// The same account can also hold the list of tasks (TaskSync.cs): that one is written to.
// "calendar_tasks": false: without the tasks of the Tasks widget (MadoCalendar.qml).
// It goes online when that popup or the one of the Tasks widget is opened, not in the background. https only, except for a server on this PC (e.g. DavMail).
// Texts of events come from others (invitations): they are cut to length and shown as plain text.
// Shared by MadomakaseHelper and MadomakaseSettings (CalendarPage.cs). C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

public static class Calendar
{
    public const string Key = "calendars";
    const int Fresh = 15, FreshOwn = 1, MostEvents = 3000, MostNotes = 2000, MostBytes = 30000000;

    public sealed class Account
    {
        public string Id = "", Kind = "caldav", Name = "", Url = "", User = "";
        public List<string> Off = new List<string>();
        public bool Mine { get { return Id == Hosted; } }                                // the one on the server of Tasks Sync
    }
    const string Hosted = "hosted";
    public sealed class Cal { public string Id, Name, Color, Says; }

    public static string File_ { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "calendar.json"); } }

    // ---------------------------------------------------------------- settings
    public static List<Account> All(Dictionary<string, object> s)
    {
        var own = TaskSync.Load(s);
        var mine = own == null || own.Cal == "" ? new Account[0] : new[] { new Account { Id = Hosted, Name = own.Name, Url = own.Cal, User = own.User } };
        return mine.Concat(Json.List(Json.Get(s, Key)).Where(o => Regex.IsMatch(Json.Get(o, "id") as string ?? "", @"\A[a-z0-9]{1,20}\z") && Json.Get(o, "id") as string != Hosted).Select(o => new Account
        {
            Id = (string)Json.Get(o, "id"), Kind = Json.Get(o, "kind") as string == "ics" ? "ics" : "caldav", Name = Json.Get(o, "name") as string ?? "", Url = Json.Get(o, "url") as string ?? "",
            User = Json.Get(o, "user") as string ?? "", Off = Json.List(Json.Get(o, "off")).OfType<string>().ToList(),
        })).ToList();
    }

    public static void Save(List<Account> all)
    {
        var s = HelperSettings.Load();
        all = all.Where(a => !a.Mine).ToList();                                       // that one is in "tasks_sync"
        if (all.Count == 0) s.Remove(Key);
        else s[Key] = all.Select(a => (object)new Dictionary<string, object> { { "id", a.Id }, { "kind", a.Kind }, { "name", a.Name }, { "url", a.Url }, { "user", a.User }, { "off", a.Off.Cast<object>().ToList() } }).ToList();
        HelperSettings.Save(s);
    }

    public static bool Used { get { try { return All(HelperSettings.Load()).Count > 0; } catch { return false; } } }

    // the tasks of the Tasks widget are on their days, too. On unless somebody switched it off
    const string TasksKey = "calendar_tasks";
    public static bool TasksToo
    {
        get { try { return Json.Bool(Json.Get(HelperSettings.Load(), TasksKey), true); } catch { return true; } }
        set { var s = HelperSettings.Load(); if (value) s.Remove(TasksKey); else s[TasksKey] = false; HelperSettings.Save(s); }
    }

    // ---------------------------------------------------------------- Windows Credential Manager
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct CREDENTIAL
    {
        public int Flags, Type; public string TargetName, Comment; public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public int BlobSize; public IntPtr Blob; public int Persist, AttributeCount; public IntPtr Attributes; public string TargetAlias, UserName;
    }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredWriteW(ref CREDENTIAL c, int flags);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredReadW(string target, int type, int flags, out IntPtr c);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredDeleteW(string target, int type, int flags);
    [DllImport("advapi32.dll")] static extern void CredFree(IntPtr c);
    static string Target(string id) { return "madomakase-calendar-" + id; }
    static string OldTarget(string id) { return "winomarchy-calendar-" + id; }          // old name

    public static void Keep(string id, string user, string secret)
    {
        byte[] b = Encoding.Unicode.GetBytes(secret);
        var c = new CREDENTIAL { Type = 1, TargetName = Target(id), UserName = user == "" ? "calendar" : user, Persist = 2, BlobSize = b.Length, Blob = Marshal.AllocHGlobal(b.Length) };
        try
        {
            Marshal.Copy(b, 0, c.Blob, b.Length);
            if (!CredWriteW(ref c, 0)) throw new InvalidOperationException("Windows did not keep the password (" + Marshal.GetLastWin32Error() + ")");
        }
        finally { Marshal.FreeHGlobal(c.Blob); }
        CredDeleteW(OldTarget(id), 1, 0);
    }

    internal static string Secret(string id)
    {
        IntPtr p;
        bool old = false;
        if (!CredReadW(Target(id), 1, 0, out p) && !(old = CredReadW(OldTarget(id), 1, 0, out p))) return null;
        string secret, user;
        try { var c = (CREDENTIAL)Marshal.PtrToStructure(p, typeof(CREDENTIAL)); user = c.UserName; secret = c.BlobSize == 0 ? "" : Marshal.PtrToStringUni(c.Blob, c.BlobSize / 2); }
        finally { CredFree(p); }
        if (old) try { Keep(id, user ?? "", secret); } catch (InvalidOperationException) { }           // from now on under the new name
        return secret;
    }

    public static void Forget(string id) { CredDeleteW(Target(id), 1, 0); CredDeleteW(OldTarget(id), 1, 0); }

    // ---------------------------------------------------------------- the network at home
    internal static bool Private(byte[] b) { return b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 192 && b[1] == 168; }
    internal static bool Tailscale(byte[] b) { return b[0] == 100 && b[1] >= 64 && b[1] < 128; }
    // a server in a home network, a VPN or on this PC, by its address or name
    internal static bool AtHome(string host)
    {
        IPAddress one;
        IPAddress[] all;
        try { all = IPAddress.TryParse(host.Trim('[', ']'), out one) ? new[] { one } : Dns.GetHostAddresses(host); } catch (System.Net.Sockets.SocketException) { return false; }
        return all.Length > 0 && all.All(a => IPAddress.IsLoopback(a) || a.IsIPv6LinkLocal || a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && (a.GetAddressBytes()[0] & 0xfe) == 0xfc || a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && (Private(a.GetAddressBytes()) || Tailscale(a.GetAddressBytes())));
    }

    // ---------------------------------------------------------------- the command
    public static int Command(string[] a)
    {
        if (a.Length > 0 && a[0] == "forget")
        {
            foreach (var x in All(HelperSettings.Load())) Forget(x.Id);
            Forget(TaskSync.Id); Forget(AiServer.Id); Team.Forget();
            Contacts.Forget();
            foreach (string f in new[] { File_, CalendarEdit.AskFile, CalendarEdit.SaidFile, CalendarFind.AskFile, CalendarFind.FoundFile, CalendarBackup.StateFile }) try { File.Delete(f); } catch { }
            return 0;
        }
        if (a.Length == 1 && a[0] == "do") return CalendarEdit.Command();
        if (a.Length == 1 && a[0] == "find") return CalendarFind.Command();
        if (a.Length == 1 && a[0] == "keep") return CalendarBackup.Keep() ? 0 : 1;
        if (a.Length == 0 || a[0] != "sync") return 2;
        return Sync(a.Length > 1 && a[1] == "now") ? 0 : 1;
    }

    const string Lock = @"Local\MadomakaseHelper.Calendar";

    // false: something did not work; what was read before stays, with the error next to it
    public static bool Sync(bool now)
    {
        bool mine;
        // a widget per monitor: one of them is enough
        using (var one = new Mutex(true, Lock, out mine))
        {
            if (!mine) return true;
            try { return Refresh(now, null); }
            finally { one.ReleaseMutex(); }
        }
    }

    // while nobody else reads or changes the calendars
    internal static void Alone(Action what)
    {
        using (var one = new Mutex(false, Lock))
        {
            bool mine;
            try { mine = one.WaitOne(60000); } catch (AbandonedMutexException) { mine = true; }
            if (!mine) throw new InvalidOperationException("The server does not answer");
            try { what(); } finally { one.ReleaseMutex(); }
        }
    }
    internal static bool ReadMine() { return Refresh(false, Hosted); }

    // With the tasks, every 15 minutes: what was written on the phone, for its notices (Remind.cs). One small question, and the calendar only if it changed
    internal static void Watch()
    {
        var c = TaskSync.Load(HelperSettings.Load());
        if (c == null || c.Cal == "") return;
        object was = null;
        try { was = Json.List(Json.Get(Json.ReadFile(File_), "accounts")).FirstOrDefault(o => Json.Get(o, "id") as string == Hosted); } catch { }
        try
        {
            string tag = Tags(c.Cal, TaskSync.Pass(c));
            if (tag != "" && was != null && Json.Get(was, "tag") as string == tag && New(was, 24 * 60)) return;
            Alone(() => ReadMine());
        }
        catch (WebException) { }                                                       // the calendar says so once somebody opens it
        catch (InvalidOperationException) { }
    }

    // One's own calendars there: that of madomakase, and those that were made beside it in the console of madomakase-server. They have a name of
    // their own, as other servers show calendars there that were never chosen
    const string Beside = @"madomakase-calendar-[0-9a-f]{8}";
    internal static List<Cal> Own(string main, string pass)
    {
        Uri list = TaskSync.Folder(main);
        try
        {
            var all = List(new Uri(list, ".."), pass, "1", "VEVENT");
            var first = all.FirstOrDefault(c => TaskSync.Folder(c.Id).AbsoluteUri == list.AbsoluteUri);
            if (first != null) return new[] { first }.Concat(all.Where(c => More(list, c.Id) != null)).ToList();
        }
        catch (WebException e) { if (TaskSync.Code(e) == 0 || TaskSync.Code(e) == 401) throw; }
        catch (XmlException) { }
        return Discover(main, pass);
    }
    // the one beside main that this is, or that it is in; null: none
    internal static Uri More(Uri main, string address)
    {
        Uri home = new Uri(main, "..");
        if (!TaskSync.Inside(home, address)) return null;
        var m = Regex.Match(TaskSync.Same(home, address).Substring(TaskSync.Same(home, "").Length), @"\A(" + Beside + @")(/|\z)");
        return m.Success ? new Uri(home, m.Groups[1].Value + "/") : null;
    }
    // "=madomakase-calendar-1a2b3c4d", as the widget says which one
    internal static Uri Named(Uri main, string name) { return Regex.IsMatch(name, @"\A=" + Beside + @"\z") ? new Uri(new Uri(main, ".."), name.Substring(1) + "/") : null; }

    static object Mine_()
    {
        try { return Json.List(Json.Get(Json.ReadFile(File_), "accounts")).FirstOrDefault(o => Json.Get(o, "id") as string == Hosted); }
        catch (Exception e) { if (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is FormatException || e is InvalidOperationException) return null; throw; }
    }
    // what the colours mean there, as the last look found it
    public static Dictionary<string, string> Meanings()
    {
        var o = Json.Obj(Json.Get(Mine_(), "colors"));
        return o == null ? new Dictionary<string, string>() : o.Where(k => k.Value is string).ToDictionary(k => k.Key, k => (string)k.Value);
    }

    // The working hours and the days off (WorkTime.cs): those of a Madomakase Server that says some, as the last look found them, else those of
    // Settings > Calendar ("work_time")
    public const string WorkKey = "work_time";
    public static string SaidWork { get { return Json.Get(Json.Get(Mine_(), "work"), "text") as string ?? ""; } }
    public static bool WorkThere { get { return MadoServer.On && SaidWork != ""; } }
    public static WorkTime MyWork()
    {
        var w = WorkTime.Read(Json.Get(HelperSettings.Load(), WorkKey) as string);
        var h = HolidayFile.Load();
        if (h != null) w.Taken.AddRange(h.Free);
        return w;
    }
    public static WorkTime Work() { return WorkThere ? WorkTime.Read(SaidWork) : MyWork(); }
    public static void SetWork(WorkTime w)
    {
        var s = HelperSettings.Load();
        string text = w.Write();
        if (text == "") s.Remove(WorkKey); else s[WorkKey] = text;
        HelperSettings.Save(s);
        KeepWork();
    }
    // work.json next to settings.json, for the calendar on the bar
    public static void KeepWork() { Json.WriteFile(CalendarEdit.Beside("work.json"), Work().ForWidget()); }

    // the calendars of a team as well (Team.cs). "": the server has no such mark
    static string Tags(string own, string pass)
    {
        Uri list = TaskSync.Folder(own);
        string all = TaskSync.Tag(list, pass);
        var t = Team.Load();
        if (all == "") return all;
        var more = Json.List(Json.Get(Mine_(), "calendars")).Select(c => Json.Get(c, "id") as string ?? "").Where(a => a != "" && More(list, a) != null);
        foreach (string one in more.Concat(t == null ? new string[0] : t.People.Select(p => p.Cal).Concat(new[] { t.Cal })).Where(a => a != ""))
            try { all += " " + TaskSync.Tag(TaskSync.Folder(one), pass); } catch (WebException e) { if (TaskSync.Code(e) == 0) throw; all += " -"; }
        return all;
    }

    // only: this one, however new it is, and no other
    static bool Refresh(bool now, string only)
    {
        Dictionary<string, object> old = null;
        try { old = Json.ReadFile(File_); } catch { }
        var before = Json.List(Json.Get(old, "accounts")).ToList();
        var all = All(HelperSettings.Load());
        var today = DateTime.Today;
        DateTime from = new DateTime(today.Year, today.Month, 1).AddMonths(-1);
        var list = new List<object>();
        bool good = true, any = before.Count != all.Count;
        string mine = all.Where(x => x.Mine).Select(x => x.Url).FirstOrDefault();
        foreach (var x in all)
        {
            var was = Json.Obj(before.FirstOrDefault(o => Json.Get(o, "id") as string == x.Id));
            // the own server may be asked more often: what was written on the phone is there at once
            if (was != null && (only != null ? x.Id != only : !now && New(was, x.Mine ? FreshOwn : Fresh))) { list.Add(was); continue; }
            Dictionary<string, object> result;
            any = true;
            DateTime first = x.Mine ? from.AddMonths(-2) : from, last = from.AddMonths(x.Mine ? 19 : 8);
            try
            {
                string tag = x.Mine ? Tags(x.Url, Basic(x.User, Secret(TaskSync.Id) ?? "")) : "";      // before it is read: a change in between shows the next time
                result = Read(x, first, last, mine, null);
                result["tag"] = tag;
                result["from"] = first.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); result["to"] = last.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);      // other months: --calendar find
            }
            catch (Exception e)
            {
                good = false;
                result = was ?? new Dictionary<string, object> { { "id", x.Id }, { "calendars", new List<object>() }, { "events", new List<object>() } };
                result["error"] = Explain(e);
            }
            result["at"] = DateTime.UtcNow.ToString("o");
            result["name"] = x.Name;
            if (x.Mine) result["own"] = true;
            list.Add(result);
        }
        if (any) Json.WriteFile(File_, new Dictionary<string, object> { { "at", DateTime.UtcNow.ToString("o") }, { "accounts", list } });
        if (any) KeepWork();
        // the running helper looks at the notices anew
        EventWaitHandle running;
        if (any && EventWaitHandle.TryOpenExisting(@"Local\MadomakaseHelper.Remind", out running)) using (running) running.Set();
        return good;
    }

    static bool New(object was, int minutes)
    {
        DateTime at;
        if (!DateTime.TryParse(Json.Get(was, "at") as string, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out at)) return false;
        return at.ToUniversalTime() <= DateTime.UtcNow && DateTime.UtcNow - at.ToUniversalTime() < TimeSpan.FromMinutes(minutes);
    }

    public static string Explain(Exception e)
    {
        var w = e as WebException;
        var r = w == null ? null : w.Response as HttpWebResponse;
        if (w != null && r == null) return w.Status == WebExceptionStatus.TrustFailure ? "The certificate of the server is not trusted" : "The server does not answer";
        if (r == null) return e.Message;
        int code = (int)r.StatusCode;
        return code == 401 || code == 403 ? "The server does not accept the name and password" : code == 404 ? "There is no calendar at this address" : "The server says " + code;
    }

    // want: only those, by title and place
    internal static Dictionary<string, object> Read(Account x, DateTime from, DateTime to, string mine, Func<string, string, bool> want)
    {
        string secret = Secret(x.Mine ? TaskSync.Id : x.Id);
        if (secret == null) throw new InvalidOperationException("The password is missing: connect it again");
        var events = new List<object>();
        List<Cal> cals;
        string work = "";                                                                    // the working time, as the server has it
        Dictionary<string, object> means = null;                                             // what the colours of one's own events mean, as in a team (Team.cs)
        if (x.Kind == "ics")
        {
            string text = Fetch("GET", Address(secret), null, null, null, null);
            cals = new List<Cal> { new Cal { Id = "ics", Name = x.Name, Color = "" } };
            Ics.Events(text, from, to, (s, e, day, t, p, r, own) => { if (want == null || want(t, p)) Add(events, s, e, day, t, p, own, "ics", r); });
        }
        else
        {
            string pass = Basic(x.User, secret);
            cals = x.Mine ? Own(x.Url, pass) : Discover(x.Url, pass);
            if (x.Mine) means = cals.Take(1).SelectMany(c => Team.KindsIn(c.Says)).ToDictionary(k => k.Key, k => (object)k.Value);
            if (x.Mine) work = cals.Take(1).Select(c => c.Says).FirstOrDefault() ?? "";
            var whose = new Dictionary<string, string>();                                     // calendars of a team: address, whose
            if (x.Mine)
            {
                var c0 = TaskSync.Load(HelperSettings.Load());
                var team = c0 == null ? null : Team.Fresh(c0, pass);
                if (team != null)
                {
                    if (team.Work != "") work = team.Work;                                    // in a team that of all
                    foreach (var p in team.People) { whose[p.Cal] = p.Login; cals.Add(new Cal { Id = p.Cal, Name = p.Name, Color = p.Colour }); }
                    if (team.Cal != "") { whose[team.Cal] = Team.Company; cals.Add(new Cal { Id = team.Cal, Name = Lang.X("Company"), Color = team.Colour }); }
                }
            }
            string time = "<c:time-range start=\"" + Utc(from) + "\" end=\"" + Utc(to) + "\"/>", range = "<c:calendar-query xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\"><d:prop><c:calendar-data/></d:prop><c:filter><c:comp-filter name=\"VCALENDAR\"><c:comp-filter name=\"VEVENT\">" +
                time + "</c:comp-filter></c:comp-filter></c:filter></c:calendar-query>";
            // with what it takes to change one: where it is, its mark, and why it is only shown
            if (x.Mine)
                foreach (var c in cals)
                {
                    string who;
                    List<TaskSync.Found> found;
                    bool shared = whose.TryGetValue(c.Id, out who);
                    try { found = TaskSync.Full(TaskSync.Folder(c.Id), pass, "VEVENT", time); }
                    catch (WebException e) { if (TaskSync.Code(e) == 0 || !shared && c == cals[0]) throw; if (shared) Team.Forget(); continue; }       // somebody left the team: the next look asks who is in it
                    foreach (var one in found)
                    {
                        var item = Series.Try(one.Text);
                        string kind = item == null ? "" : item.Kind;
                        DateTime? last = item == null ? null : item.Last;
                        Ics.Events(one.Text, from, to, (slot, s, e, day, t, p, r, own) =>
                        {
                            var x_ = item == null ? null : item.At(slot);
                            if (want != null && !want(t, p + (x_ == null ? "" : " " + x_.Notes + " " + string.Join(" ", x_.People.Concat(x_.Guests).Select(g => g[0]))))) return;
                            Add(events, s, e, day, t, p, own != "" ? own : c.Color, c.Id, r);
                            var o = (Dictionary<string, object>)events[events.Count - 1];
                            if (shared) o["who"] = who;
                            o["h"] = one.Href; o["m"] = one.Mark;
                            if (x_ == null) { o["w"] = "strange"; return; }
                            if (item.Repeats)
                            {
                                o["i"] = slot.ToString(CalendarEdit.Stamp, CultureInfo.InvariantCulture);
                                o["f"] = kind;
                                if (kind == "yearly") o["y"] = true;
                                if (item.Days.Count > 1) o["wd"] = item.Days.Cast<object>().ToList();
                                if (last != null) o["u"] = last.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                                if (x_ != item.Main) o["ex"] = true;
                            }
                            if (x_.Colour != "") o["q"] = x_.Colour;
                            if (x_.Blocked) o["b"] = true;
                            if (x_.Notes != "") { o["x"] = x_.Notes.Length > MostNotes ? x_.Notes.Substring(0, MostNotes) : x_.Notes; if (x_.Notes.Length > MostNotes) o["xl"] = true; }
                            if (x_.People.Count > 0) o["with"] = x_.People.Take(50).Select(g => (object)new Dictionary<string, object> { { "n", Cut(g[0], 100) }, { "c", g[1] } }).ToList();
                            if (x_.Guests.Count > 0) o["g"] = x_.Guests.Take(50).Select(g => (object)new Dictionary<string, object> { { "n", Cut(g[0], 100) }, { "m", g[1] } }).ToList();
                            if (x_.Notices.Count > 0) o["n"] = x_.Notices.Cast<object>().ToList();
                        });
                    }
                }
            // if the account of the own calendar is connected here as well, that one is not shown twice
            else foreach (var c in cals.Where(c => !x.Off.Contains(c.Id) && (mine == null || c.Id.TrimEnd('/') != mine.TrimEnd('/'))))
                foreach (string data in Texts(Xml(Fetch("REPORT", new Uri(c.Id), range, "1", pass, null)), "calendar-data"))
                    Ics.Events(data, from, to, (s, e, day, t, p, r, own) => { if (want == null || want(t, p)) Add(events, s, e, day, t, p, own != "" ? own : c.Color, c.Id, r); });
        }
        return new Dictionary<string, object>
        {
            { "id", x.Id }, { "error", "" },
            { "calendars", cals.Select(c => (object)new Dictionary<string, object> { { "id", c.Id }, { "name", c.Name }, { "color", c.Color } }).ToList() }, { "colors", means ?? new Dictionary<string, object>() }, { "work", x.Mine ? new Dictionary<string, object> { { "text", WorkTime.Read(work).Write() } } : null },
            { "events", events.OrderBy(o => (string)Json.Get(o, "s"), StringComparer.Ordinal).Take(want == null ? MostEvents : int.MaxValue).ToList() },
        };
    }

    static string Utc(DateTime local) { return local.ToUniversalTime().ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture); }
    static string Cut(string t, int most) { t = Regex.Replace(t ?? "", @"\s+", " ").Trim(); return t.Length > most ? t.Substring(0, most) + "..." : t; }

    static void Add(List<object> events, DateTime start, DateTime end, bool day, string title, string place, string color, string cal, string series)
    {
        const string f = "yyyy-MM-dd'T'HH:mm";
        var o = new Dictionary<string, object> { { "s", start.ToString(f, CultureInfo.InvariantCulture) }, { "e", end.ToString(f, CultureInfo.InvariantCulture) }, { "d", day }, { "t", Cut(title, 200) }, { "p", Cut(place, 120) }, { "c", color }, { "k", cal } };
        if (series != "") o["r"] = series.GetHashCode().ToString("x");                    // which ones belong together: a search shows one of them
        events.Add(o);
    }

    // ---------------------------------------------------------------- CalDAV
    // "cloud.example.com/remote.php/dav" -> an address that may be asked
    public static Uri Address(string text)
    {
        text = (text ?? "").Trim();
        if (text.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase)) text = "https://" + text.Substring(9);
        if (!text.Contains("://")) text = "https://" + text;
        Uri u;
        if (!Uri.TryCreate(text, UriKind.Absolute, out u) || u.Host == "") throw new InvalidOperationException("This is not an address");
        return Allowed(u, true);
    }

    // here: a calendar on this PC itself may be asked without encryption, but no server may send us to one
    static Uri Allowed(Uri u, bool here)
    {
        if (u.Scheme != "https" && !(u.Scheme == "http" && u.IsLoopback && here)) throw new InvalidOperationException("Only https addresses: the password would be readable on the way");
        return u;
    }

    internal static string Basic(string user, string password) { return "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + password)); }

    // The calendars of an account: from the address over the user to where the calendars are. The address may be the one of
    // the server, of the user or of one calendar.
    public static List<Cal> Discover(string url, string pass) { Uri home; return Discover(url, pass, "VEVENT", out home); }

    // kind: VEVENT, or VTODO for lists of tasks (TaskSync.cs). home: where a new one can be made; null: the address was the one of a calendar
    internal static List<Cal> Discover(string url, string pass, string kind, out Uri home)
    {
        home = null;
        var start = Address(url);
        string answer = null;
        Uri at = start;
        Exception first = null;
        foreach (var u in new[] { start, new Uri(start, "/.well-known/caldav") })
        {
            try { answer = Fetch("PROPFIND", u, Ask("<d:current-user-principal/><d:resourcetype/><c:calendar-home-set/>"), "0", pass, x => at = x); }
            catch (WebException e)
            {
                first = first ?? e;
                var r = e.Response as HttpWebResponse;
                if (r != null && r.StatusCode == HttpStatusCode.Unauthorized) throw;                  // asking elsewhere does not help
                continue;
            }
            var x1 = Xml(answer);
            if (IsCalendar(x1)) return List(at, pass, "0", kind);
            string where = Href(x1, "calendar-home-set");
            if (where == null)
            {
                string who = Href(x1, "current-user-principal");
                if (who == null) continue;
                Uri principal = Near(at, who);
                where = Href(Xml(Fetch("PROPFIND", principal, Ask("<c:calendar-home-set/>"), "0", pass, x => principal = x)), "calendar-home-set");
                if (where == null) continue;
                at = principal;
            }
            home = Near(at, where);
            return List(home, pass, "1", kind);
        }
        if (first != null) throw first;
        throw new InvalidOperationException("No calendars were found at this address");
    }

    public static List<Cal> Try(Account x, string secret)
    {
        if (x.Kind != "ics") return Discover(x.Url, Basic(x.User, secret));
        if (!Fetch("GET", Address(secret), null, null, null, null).Contains("BEGIN:VCALENDAR")) throw new InvalidOperationException("There is no calendar at this address");
        return new List<Cal> { new Cal { Id = "ics", Name = x.Name, Color = "" } };
    }

    static string Ask(string props) { return "<d:propfind xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\" xmlns:a=\"http://apple.com/ns/ical/\"><d:prop>" + props + "</d:prop></d:propfind>"; }

    static List<Cal> List(Uri home, string pass, string depth, string kind)
    {
        Uri at = home;
        var x = Xml(Fetch("PROPFIND", home, Ask("<d:displayname/><d:resourcetype/><a:calendar-color/><c:calendar-description/><c:supported-calendar-component-set/>"), depth, pass, u => at = u));
        var list = new List<Cal>();
        foreach (XmlNode r in x.SelectNodes("//*[local-name()='response']"))
        {
            if (!IsCalendar(r)) continue;
            var kinds = r.SelectNodes(".//*[local-name()='supported-calendar-component-set']/*[local-name()='comp']");
            if (kinds.Count > 0 && !kinds.Cast<XmlNode>().Any(k => k.Attributes["name"] != null && k.Attributes["name"].Value.ToUpperInvariant() == kind)) continue;       // a list of tasks, or one of events
            var href = r.SelectSingleNode("./*[local-name()='href']");
            if (href == null) continue;
            var c = Regex.Match(One(r, "calendar-color"), @"\A#[0-9A-Fa-f]{6}");
            string name = Cut(One(r, "displayname"), 60);
            Uri u = Near(at, href.InnerText);
            list.Add(new Cal { Id = u.AbsoluteUri, Name = name != "" ? name : Uri.UnescapeDataString(u.AbsolutePath.TrimEnd('/').Split('/').Last()), Color = c.Success ? c.Value : "", Says = One(r, "calendar-description") });
        }
        return list;
    }

    static bool IsCalendar(XmlNode n) { return n.SelectSingleNode(".//*[local-name()='resourcetype']/*[local-name()='calendar']") != null; }
    internal static string One(XmlNode n, string name) { var x = n.SelectSingleNode(".//*[local-name()='" + name + "']"); return x == null ? "" : x.InnerText.Trim(); }
    static string Href(XmlNode n, string name) { var x = n.SelectSingleNode(".//*[local-name()='" + name + "']/*[local-name()='href']"); return x == null || x.InnerText.Trim() == "" ? null : x.InnerText.Trim(); }
    static IEnumerable<string> Texts(XmlNode n, string name) { return n.SelectNodes("//*[local-name()='" + name + "']").Cast<XmlNode>().Select(x => x.InnerText).ToList(); }

    internal static XmlDocument Xml(string text)
    {
        var d = new XmlDocument { XmlResolver = null };
        using (var r = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null })) d.Load(r);
        return d;
    }

    // An address the server gave: only on the same server or one beside it (caldav.icloud.com -> p01-caldav.icloud.com), since
    // the password goes along.
    internal static Uri Near(Uri from, string href)
    {
        var u = Allowed(new Uri(from, href), from.IsLoopback);
        string parent = Parent(from);
        if (!u.Host.Equals(from.Host, StringComparison.OrdinalIgnoreCase) && (parent == null || !u.Host.EndsWith("." + parent, StringComparison.OrdinalIgnoreCase))) throw new InvalidOperationException("The server points to another one: " + u.Host);
        return u;
    }

    // What the neighbours have in common: caldav.icloud.com -> icloud.com. Not what strangers share: beside example.co.uk is everybody
    // under co.uk, and beside a name from a service for home servers all its other customers. null: only the server itself.
    static readonly HashSet<string> second = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ac", "asn", "asso", "co", "com", "csiro", "ed", "edu", "ernet", "fin", "firm", "gen", "go", "gob", "gouv", "gov", "govt", "gr", "gv", "id", "ind", "info",
        "iwi", "k12", "lg", "ltd", "maori", "me", "mil", "mod", "ne", "net", "nhs", "nic", "nom", "nsw", "or", "org", "plc", "police", "priv", "qld", "res", "sa", "sch", "school", "tas", "tm", "vic", "wa", "web" };
    static readonly HashSet<string> shared = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "eu.org", "uk.com", "de.com", "us.com", "eu.com", "co.com", "duckdns.org", "dyndns.org", "dedyn.io", "ddns.net", "no-ip.org", "no-ip.biz", "hopto.org", "zapto.org",
        "sytes.net", "synology.me", "diskstation.me", "dscloud.me", "myds.me", "i234.me", "myfritz.net", "dynv6.net", "selfhost.eu", "selfhost.de", "spdns.de", "spdns.org", "goip.de", "ddnss.de", "myqnapcloud.com", "ts.net", "github.io", "gitlab.io", "netlify.app",
        "vercel.app", "pages.dev", "workers.dev", "web.app", "firebaseapp.com", "herokuapp.com", "azurewebsites.net", "cloudfront.net", "ngrok.io", "ngrok.app", "ngrok-free.app", "onrender.com", "fly.dev", "trycloudflare.com", "nsupdate.info", "freeddns.org" };
    static string Parent(Uri u)
    {
        var part = u.Host.Split('.');
        if (u.HostNameType != UriHostNameType.Dns || part.Length < 2) return null;
        string two = string.Join(".", part.Skip(part.Length - 2));
        bool everybodys = part[part.Length - 1].Length == 2 && second.Contains(part[part.Length - 2]) && two != "web.de" || shared.Contains(two);
        if (part.Length == 2) return everybodys ? null : u.Host;                 // example.com -> caldav.example.com
        return part.Length == 3 && everybodys ? null : string.Join(".", part.Skip(1));
    }

    // ended: the address that answered, after redirections
    static string Fetch(string method, Uri u, string body, string depth, string pass, Action<Uri> ended)
    {
        return Send(method, u, body == null ? null : "<?xml version=\"1.0\" encoding=\"utf-8\"?>" + body, "application/xml", depth == null ? null : new Dictionary<string, string> { { "Depth", depth } }, pass, (at, r) => { if (ended != null) ended(at); });
    }

    // A server at home has a certificate that it made itself, and nobody to vouch for it. So one can be trusted for one address, by its
    // SHA-256, which somebody compared or a code from that server brought along (TaskSync.cs). Then it is the only one there: also one that
    // Windows trusts, from a company or a virus scanner that reads along, is a wrong one. Everywhere else it is what Windows says.
    // The certificate is looked at before anything is sent, so a wrong server never sees the password. Seen: the one that was shown last
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> trusted = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(), seen = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();
    internal static void Trust(string url, string hash) { Uri u; string was; if (!Uri.TryCreate(url, UriKind.Absolute, out u)) return; if (string.IsNullOrEmpty(hash)) trusted.TryRemove(u.Authority, out was); else trusted[u.Authority] = hash; }
    internal static string Seen(string url) { string h; Uri u; return Uri.TryCreate(url, UriKind.Absolute, out u) && seen.TryGetValue(u.Authority, out h) ? h : ""; }
    // the certificate that is shown there, without a name or password; "": nobody answers
    internal static string Look(string url) { try { Send("OPTIONS", new Uri(url), null, null, null, null, null); } catch (WebException) { } catch (InvalidOperationException) { } return Seen(url); }
    // Is it that server right now? Asked anew each time, and only one that has the key for this certificate gets to the end (Drives.cs)
    internal static bool IsThere(string url, string hash)
    {
        try
        {
            var u = new Uri(url); string shown = "";
            using (var t = new System.Net.Sockets.TcpClient())
            {
                if (!t.ConnectAsync(u.Host, u.Port).Wait(5000)) return false;
                t.ReceiveTimeout = t.SendTimeout = 5000;
                using (var s = new System.Net.Security.SslStream(t.GetStream(), false, (o, c, chain, wrong) => { using (var sha = System.Security.Cryptography.SHA256.Create()) shown = string.Concat(sha.ComputeHash(c.GetRawCertData()).Select(b => b.ToString("x2"))); return shown == hash; }))
                    s.AuthenticateAsClient(u.Host, null, System.Security.Authentication.SslProtocols.Tls12, false);
            }
            return hash != "" && shown == hash;
        }
        catch (Exception e) { if (e is AggregateException || e is IOException || e is System.Net.Sockets.SocketException || e is System.Security.Authentication.AuthenticationException) return false; throw; }
    }
    // Windows trusts the one that was shown last, and it is not the server's own: whoever gave it out makes a new one every few months
    internal static bool Vouched(string url) { bool yes; Uri u; return Uri.TryCreate(url, UriKind.Absolute, out u) && vouched.TryGetValue(u.Authority, out yes) && yes; }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> vouched = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
    static bool Known(string at, System.Security.Cryptography.X509Certificates.X509Certificate c, System.Net.Security.SslPolicyErrors wrong)
    {
        if (c == null) return false;
        string hash, now;
        using (var sha = System.Security.Cryptography.SHA256.Create()) now = BitConverter.ToString(sha.ComputeHash(c.GetRawCertData())).Replace("-", "").ToLowerInvariant();
        seen[at] = now;
        bool windows = wrong == System.Net.Security.SslPolicyErrors.None;
        vouched[at] = windows && c.Issuer != c.Subject;
        return trusted.TryGetValue(at, out hash) ? hash == now : windows;
    }

    // a request that looks at the certificate as above. AiServer.cs asks with it, too
    internal static HttpWebRequest Request(Uri u)
    {
        var q = (HttpWebRequest)WebRequest.Create(u);
        q.AllowAutoRedirect = false; q.UserAgent = "madomakase";
        string at = u.Authority, only;
        if (trusted.TryGetValue(at, out only)) q.ConnectionGroupName = only;              // no connection from before this one was the only one
        q.ServerCertificateValidationCallback = (o, c, chain, wrong) => Known(at, c, wrong);
        return q;
    }

    internal static string Send(string method, Uri u, string body, string type, Dictionary<string, string> say, string pass, Action<Uri, HttpWebResponse> ended, int seconds = 20)
    {
        Trusted.Encrypt();
        bool here = u.IsLoopback;
        for (int hop = 0; hop < 6; hop++)
        {
            var q = Request(u);
            q.Method = method; q.Timeout = q.ReadWriteTimeout = seconds * 1000; q.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            if (pass != null) q.Headers["Authorization"] = pass;
            if (say != null) foreach (var h in say) q.Headers[h.Key] = h.Value;
            q.ServicePoint.Expect100Continue = false;                                // some servers do not know it, others make us wait for it
            if (body != null)
            {
                byte[] b = Encoding.UTF8.GetBytes(body);
                q.ContentType = type + "; charset=utf-8"; q.ContentLength = b.Length;
                using (var s = q.GetRequestStream()) s.Write(b, 0, b.Length);
            }
            using (var r = (HttpWebResponse)q.GetResponse())
            {
                int code = (int)r.StatusCode;
                if (code >= 300 && code < 400 && r.Headers["Location"] != null) { u = pass != null ? Near(u, r.Headers["Location"]) : Allowed(new Uri(u, r.Headers["Location"]), here); continue; }
                if (ended != null) ended(u, r);
                using (var s = r.GetResponseStream())
                {
                    var all = new MemoryStream();
                    var part = new byte[65536];
                    for (int n; (n = s.Read(part, 0, part.Length)) > 0; ) { all.Write(part, 0, n); if (all.Length > MostBytes) throw new InvalidOperationException("The calendar is too large"); }
                    return Encoding.UTF8.GetString(all.ToArray()).TrimStart('\uFEFF');
                }
            }
        }
        throw new InvalidOperationException("The server sends from one address to the next");
    }
}
