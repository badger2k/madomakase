// CalendarBackup: a copy of what is on the server of Settings > Sync Devices (the calendar, the tasks and those for the AI) as .ics files, once a
// day into a folder the user chose, and the way back: events and tasks out of an .ics file, or a .zip with some, as Google gives them.
//
// settings.json "sync_backup": { "folder" }; without it there are no copies. calendar-backup.json: { "day": of the last good one, "tried", "error" }.
// It has no timer: the look at the server that goes on anyway (--remind sync) does it when a new day has begun. The files are named by the day,
// the newest 14 stay. A list that came back empty is not written, and nothing old goes then: it may be the server that lost it.
// Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

public static class CalendarBackup
{
    const string Key = "sync_backup";
    const int Days = 14;
    const long MostBytes = 60000000;

    public static string StateFile { get { return CalendarEdit.Beside("calendar-backup.json"); } }
    // not in Documents: that is often in OneDrive, and so on the internet
    public static string Usual { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "madomakase-backup"); } }

    // "": no copies
    public static string Folder
    {
        get { try { return Json.Get(Json.Get(HelperSettings.Load(), Key), "folder") as string ?? ""; } catch { return ""; } }
    }

    public static void SetFolder(string folder)
    {
        var s = HelperSettings.Load();
        folder = (folder ?? "").Trim().Trim('"');
        if (folder == "") s.Remove(Key);
        else
        {
            if (!Regex.IsMatch(folder, @"\A([A-Za-z]:[\\/]|\\\\[^\\?.])")) throw new InvalidOperationException("The whole path of a folder, please, with its drive");
            folder = Trusted.Full(folder);
            Directory.CreateDirectory(folder);
            s[Key] = new Dictionary<string, object> { { "folder", folder } };
        }
        HelperSettings.Save(s);
    }

    // when it worked the last time, and what is wrong since
    public static void State(out string day, out string error)
    {
        object o = null;
        try { o = Json.ReadFile(StateFile); } catch { }
        day = Json.Get(o, "day") as string ?? ""; error = Json.Get(o, "error") as string ?? "";
    }

    const string DayName = "yyyy-MM-dd";
    static string Today { get { return DateTime.Now.ToString(DayName, CultureInfo.InvariantCulture); } }

    // after the look at the server: once a day; if it did not work, again after an hour
    public static void IfDue()
    {
        string folder = Folder, day, error;
        if (folder == "" || TaskSync.Load(HelperSettings.Load()) == null) return;
        State(out day, out error);
        if (day == Today) return;
        object o = null;
        try { o = Json.ReadFile(StateFile); } catch { }
        if (error != "" && Math.Abs(TaskSync.Ms(DateTime.Now) - Json.Num(Json.Get(o, "tried"), 0)) < 3600000) return;
        try { Now(folder); } catch (Exception e) { if (!(e is WebException) && !(e is IOException) && !(e is UnauthorizedAccessException) && !(e is InvalidOperationException)) ErrorLog.Add("calendar, backup", e); }
    }

    // gives how many events and tasks are in it
    public static int Now(string folder)
    {
        string day, error;
        State(out day, out error);
        try
        {
            int n = Copy(folder);
            Keep(Today, "");
            return n;
        }
        catch (Exception e) { Keep(day, e is IOException || e is UnauthorizedAccessException ? "The folder for the copies cannot be written to" : CalendarEdit.Explain(e)); throw; }
    }
    static void Keep(string day, string error) { try { Json.WriteFile(StateFile, new Dictionary<string, object> { { "day", day }, { "tried", TaskSync.Ms(DateTime.Now) }, { "error", error } }); } catch (IOException) { } }

    static int Copy(string folder)
    {
        var c = TaskSync.Load(HelperSettings.Load());
        if (c == null) throw new InvalidOperationException("No server is connected. Settings > Sync Devices");
        string pass = TaskSync.Pass(c);
        var parts = new List<string[]> { new[] { "tasks", c.List, "VTODO" } };
        if (c.Cal != "") parts.Add(new[] { "calendar", c.Cal, "VEVENT" });
        if (c.AiList != "") parts.Add(new[] { "ai", c.AiList, "VTODO" });
        int all = 0;
        var write = new List<KeyValuePair<string, string>>();
        foreach (var p in parts)                                                      // all of them first: half a copy would look like a whole one
        {
            List<TaskSync.Found> found;
            try { found = TaskSync.Full(TaskSync.Folder(p[1]), pass, p[2], "", 300); }
            catch (WebException e) { if (p[0] == "ai" && TaskSync.Code(e) == 404) continue; throw; }
            if (found.Count == 0) continue;
            all += found.Count;
            write.Add(new KeyValuePair<string, string>(p[0], Together(found.Select(f => f.Text))));
        }
        if (c.Book != "") { int n; string cards = Contacts.AllText(c, out n); all += n; if (n > 0) write.Add(new KeyValuePair<string, string>("contacts", cards)); }
        Directory.CreateDirectory(folder);
        foreach (var w in write)
        {
            string end = w.Key == "contacts" ? ".vcf" : ".ics", to = Path.Combine(folder, "madomakase-" + w.Key + "-" + Today + end), half = to + ".new";
            File.WriteAllText(half, w.Value, new UTF8Encoding(false));
            if (File.Exists(to)) File.Delete(to);
            File.Move(half, to);
            var name = new Regex(@"\Amadomakase-" + w.Key + @"-\d{4}-\d\d-\d\d\" + end + @"\z");
            foreach (string old in Directory.GetFiles(folder, "madomakase-" + w.Key + "-*" + end).Where(f => name.IsMatch(Path.GetFileName(f))).OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).Skip(Days)) File.Delete(old);
        }
        return all;
    }

    // before the server on this PC goes with all its lists. False: there is something, but it could not be saved
    public static bool Keep()
    {
        var c = TaskSync.Load(HelperSettings.Load());
        if (c == null || !new Uri(c.Url).IsLoopback) return true;
        try { Now(Folder != "" ? Folder : Usual); return true; }
        catch (Exception e) { ErrorLog.Add("calendar, last copy", new InvalidOperationException(e.GetType().Name)); return false; }
    }

    // ---------------------------------------------------------------- one text out of many, and back
    // name: what an app may call the calendar it makes of it
    internal static string Together(IEnumerable<string> texts, string name = "")
    {
        var zones = new Dictionary<string, List<string>>();
        var body = new List<string>();
        foreach (string t in texts)
            foreach (var part in Parts(IcsItem.Unfold(t)))
                if (IcsItem.Is(part[0], "BEGIN:VTIMEZONE")) zones[Zone(part)] = part; else body.AddRange(part);
        return IcsItem.Folded(new[] { "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//madomakase//Backup//EN" }.Concat(name == "" ? new string[0] : new[] { "X-WR-CALNAME:" + name }).Concat(zones.Values.SelectMany(z => z)).Concat(body).Concat(new[] { "END:VCALENDAR" }));
    }

    // the time zones, events and tasks in it, each with all its lines
    static IEnumerable<List<string>> Parts(List<string> lines)
    {
        List<string> part = null;
        string end = "";
        foreach (string l in lines)
        {
            if (part == null)
            {
                var m = Regex.Match(l.Trim(), @"\ABEGIN:(VTIMEZONE|VEVENT|VTODO)\z", RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                part = new List<string>(); end = "END:" + m.Groups[1].Value;
            }
            part.Add(l);
            if (IcsItem.Is(l, end)) { yield return part; part = null; }
        }
    }

    static string Value(List<string> part, string name) { return part.Where(l => l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase) || l.StartsWith(name + ";", StringComparison.OrdinalIgnoreCase)).Select(l => { var x = Ics.Parse(l); return x == null ? "" : x.Value; }).FirstOrDefault() ?? ""; }
    static string Zone(List<string> part) { return Value(part, "TZID"); }

    public sealed class Result { public int Added, There, Failed; }

    // Events go into the calendar, tasks into the list of tasks. What is there already stays as it is. No guests: a server could write to all
    // of them otherwise, and an event of last year would be an invitation anew.
    public static Result Import(string file, Action<int, int> far)
    {
        var c = TaskSync.Load(HelperSettings.Load());
        if (c == null) throw new InvalidOperationException("No server is connected. Settings > Sync Devices");
        string pass = TaskSync.Pass(c);
        var zones = new Dictionary<string, List<string>>();
        var items = new Dictionary<string, List<List<string>>>();                       // by kind and UID: the moved ones of a series belong to it
        foreach (string text in Texts(file))
            foreach (var part in Parts(IcsItem.Unfold(text)))
            {
                if (IcsItem.Is(part[0], "BEGIN:VTIMEZONE")) { zones[Zone(part)] = part; continue; }
                string kind = part[0].Trim().Substring(6).ToUpperInvariant(), uid = Value(part, "UID");
                var tidy = Tidy(part);
                if (uid == "") { uid = Hash(string.Join("\n", tidy)); tidy.Insert(1, "UID:" + uid); }
                if (Value(tidy, "DTSTAMP") == "") tidy.Insert(1, "DTSTAMP:" + TaskSync.Utc(TaskSync.Ms(DateTime.Now)));
                List<List<string>> one;
                if (!items.TryGetValue(kind + " " + uid, out one)) items[kind + " " + uid] = one = new List<List<string>>();
                one.Add(tidy);
            }
        if (items.Count == 0) throw new InvalidOperationException("There are no events or tasks in this file");
        if (c.Cal == "" && items.Keys.All(k => k.StartsWith("VEVENT", StringComparison.Ordinal))) throw new InvalidOperationException("Switch the calendar on first");
        var r = new Result();
        int done = 0;
        if (c.Cal != "" && items.Keys.Count(k => k.StartsWith("VEVENT", StringComparison.Ordinal)) >= Many)
        {
            var events = items.Where(i => i.Key.StartsWith("VEVENT", StringComparison.Ordinal)).ToList();
            if (far != null) far(0, items.Count);
            if (AtOnce(TaskSync.Folder(c.Cal), pass, IcsItem.Folded(new[] { "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//madomakase//Import//EN" }.Concat(zones.Values.SelectMany(z => z)).Concat(events.SelectMany(i => i.Value).SelectMany(p => p)).Concat(new[] { "END:VCALENDAR" }))))
            { r.Added = events.Count; foreach (var i in events) items.Remove(i.Key); }
            else
            {
                // the same file once more: what is there need not be sent
                var known = new HashSet<string>(TaskSync.Full(TaskSync.Folder(c.Cal), pass, "VEVENT", "", 300).SelectMany(f => Parts(IcsItem.Unfold(f.Text))).Select(p => Value(p, "UID")));
                foreach (var i in events.Where(i => known.Contains(i.Key.Substring(7)))) { items.Remove(i.Key); r.There++; }
            }
        }
        foreach (var i in items)
        {
            if (far != null && done % 20 == 0) far(done, items.Count);
            done++;
            bool ev = i.Key.StartsWith("VEVENT", StringComparison.Ordinal);
            if (ev && c.Cal == "") { r.Failed++; continue; }
            Uri list = TaskSync.Folder(ev ? c.Cal : c.List);
            var used = i.Value.SelectMany(p => p).SelectMany(l => Regex.Matches(l, @"(?<=;TZID=""?)[^"":;]+").Cast<Match>().Select(m => m.Value)).Distinct().Where(z => zones.ContainsKey(z)).SelectMany(z => zones[z]);
            string text = IcsItem.Folded(new[] { "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//madomakase//Import//EN" }.Concat(used).Concat(i.Value.SelectMany(p => p)).Concat(new[] { "END:VCALENDAR" }));
            try { TaskSync.Put(list, pass, list.AbsolutePath + Hash(i.Key).Substring(0, 40) + ".ics", text, null); r.Added++; }
            catch (WebException e)
            {
                int code = TaskSync.Code(e);
                if (code == 412 || code == 409) r.There++;                                  // the same one, maybe under another name
                else if (code == 400 || code == 403 && r.Added > 0 || code == 415 || code == 422) r.Failed++;
                else throw;
            }
        }
        return r;
    }

    const int Many = 40;

    // Years of events into a calendar that is still empty, as a whole: Radicale reads all others for each single one, so one by one it would take
    // many minutes. That way it forgets name, colour and what it is for; they are said again. False: not empty, or a server that does not do this
    static bool AtOnce(Uri list, string pass, string text)
    {
        const string head = "<?xml version=\"1.0\" encoding=\"utf-8\"?>", spaces = " xmlns:d=\"DAV:\" xmlns:c=\"urn:ietf:params:xml:ns:caldav\" xmlns:a=\"http://apple.com/ns/ical/\"";
        var x = Calendar.Xml(Calendar.Send("PROPFIND", list, head + "<d:propfind" + spaces + "><d:prop><d:getetag/><d:displayname/><a:calendar-color/></d:prop></d:propfind>", "application/xml", new Dictionary<string, string> { { "Depth", "1" } }, pass, null));
        string mark = Calendar.One(x, "getetag");
        if (x.SelectNodes("//*[local-name()='response']").Count != 1 || mark == "") return false;
        try { TaskSync.Put(list, pass, list.AbsolutePath, text, mark, 300); }
        catch (WebException e) { if (TaskSync.Code(e) == 0) throw; return false; }
        Func<string, string> of = n => System.Security.SecurityElement.Escape(Calendar.One(x, n));
        Calendar.Send("PROPPATCH", list, head + "<d:propertyupdate" + spaces + "><d:set><d:prop><d:displayname>" + of("displayname") + "</d:displayname>" + (of("calendar-color") == "" ? "" : "<a:calendar-color>" + of("calendar-color") + "</a:calendar-color>") +
            "<c:supported-calendar-component-set><c:comp name=\"VEVENT\"/></c:supported-calendar-component-set></d:prop></d:set></d:propertyupdate>", "application/xml", null, pass, null);
        return true;
    }

    static List<string> Tidy(List<string> part)
    {
        var tidy = new List<string>();
        for (int i = 0; i < part.Count; i++)
        {
            if (IcsItem.Is(part[i], "BEGIN:VALARM"))
            {
                int end = part.FindIndex(i, l => IcsItem.Is(l, "END:VALARM"));
                if (end < 0) end = part.Count - 2;
                var alarm = part.Skip(i).Take(end - i + 1).ToList();
                // one that sends e-mails or starts a program is none of ours
                if (Regex.IsMatch(Value(alarm, "ACTION"), @"\A(DISPLAY|AUDIO)\z", RegexOptions.IgnoreCase) && Value(alarm, "TRIGGER") != "") tidy.AddRange(alarm.Where(l => !Regex.IsMatch(l, @"\A(ATTENDEE|ATTACH)[:;]", RegexOptions.IgnoreCase)));
                i = end;
                continue;
            }
            if (!Regex.IsMatch(part[i], @"\A(ATTENDEE|ORGANIZER)[:;]", RegexOptions.IgnoreCase)) tidy.Add(part[i]);
        }
        return tidy;
    }

    static string Hash(string text) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant(); }

    // An .ics file, or the ones in a .zip: read in memory, nothing is unpacked
    static List<string> Texts(string file)
    {
        file = Trusted.Full((file ?? "").Trim().Trim('"'));
        if (!File.Exists(file)) throw new InvalidOperationException("There is no such file");
        if (new FileInfo(file).Length > MostBytes) throw new InvalidOperationException("The file is too large");
        var all = new List<string>();
        using (var s = File.OpenRead(file))
        {
            bool zip = s.ReadByte() == 'P' && s.ReadByte() == 'K';
            s.Position = 0;
            if (!zip) all.Add(Read(s));
            else
                try
                {
                    using (var z = new ZipArchive(s, ZipArchiveMode.Read))
                        foreach (var e in z.Entries.Where(e => e.FullName.EndsWith(".ics", StringComparison.OrdinalIgnoreCase)).Take(200)) {
                            using (var x = e.Open()) all.Add(Read(x));
                            if (all.Sum(t => (long)t.Length) > MostBytes) throw new InvalidOperationException("The file is too large");
                        }
                }
                catch (InvalidDataException) { throw new InvalidOperationException("There are no events or tasks in this file"); }
        }
        return all;
    }

    // the size a zip names for a file may be a lie: counted while reading
    static string Read(Stream s)
    {
        var all = new MemoryStream();
        var part = new byte[65536];
        for (int n; (n = s.Read(part, 0, part.Length)) > 0; ) { all.Write(part, 0, n); if (all.Length > MostBytes) throw new InvalidOperationException("The file is too large"); }
        return Encoding.UTF8.GetString(all.ToArray()).TrimStart('\uFEFF');
    }
}
