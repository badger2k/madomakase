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
using System.Linq;
using System.Net;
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
            try { found = (p[2] == "VEVENT" ? Calendar.Own(p[1], pass).Select(o => o.Id) : new[] { p[1] }).SelectMany(o => TaskSync.Full(TaskSync.Folder(o), pass, p[2], "", 300)).ToList(); }
            catch (WebException e) { if (p[0] == "ai" && TaskSync.Code(e) == 404) continue; throw; }
            if (found.Count == 0) continue;
            all += found.Count;
            write.Add(new KeyValuePair<string, string>(p[0], IcsFile.Together(found.Select(f => f.Text))));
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

    public sealed class Result { public int Added, There, Failed; }

    // Events go into the calendar, tasks into the list of tasks. What is there already stays as it is. No guests: a server could write to all
    // of them otherwise, and an event of last year would be an invitation anew.
    public static Result Import(string file, Action<int, int> far)
    {
        var c = TaskSync.Load(HelperSettings.Load());
        if (c == null) throw new InvalidOperationException("No server is connected. Settings > Sync Devices");
        string pass = TaskSync.Pass(c);
        var file_ = IcsFile.Of(IcsFile.Texts(file));
        var items = file_.Items;
        if (items.Count == 0) throw new InvalidOperationException("There are no events or tasks in this file");
        if (c.Cal == "" && items.Keys.All(k => k.StartsWith("VEVENT", StringComparison.Ordinal))) throw new InvalidOperationException("Switch the calendar on first");
        var r = new Result();
        int done = 0;
        if (c.Cal != "" && items.Keys.Count(k => k.StartsWith("VEVENT", StringComparison.Ordinal)) >= Many)
        {
            var events = items.Where(i => i.Key.StartsWith("VEVENT", StringComparison.Ordinal)).ToList();
            if (far != null) far(0, items.Count);
            if (AtOnce(TaskSync.Folder(c.Cal), pass, file_.Text(events.Select(i => i.Key))))
            { r.Added = events.Count; foreach (var i in events) items.Remove(i.Key); }
            else
            {
                // the same file once more: what is there need not be sent
                var known = new HashSet<string>(TaskSync.Full(TaskSync.Folder(c.Cal), pass, "VEVENT", "", 300).SelectMany(f => IcsFile.Parts(IcsItem.Unfold(f.Text))).Select(p => IcsFile.Value(p, "UID")));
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
            try { TaskSync.Put(list, pass, list.AbsolutePath + IcsFile.NameOf(i.Key), file_.Text(new[] { i.Key }), null); r.Added++; }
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
        var x = Calendar.Xml(Calendar.Send("PROPFIND", list, head + "<d:propfind" + spaces + "><d:prop><d:getetag/><d:displayname/><a:calendar-color/><c:calendar-description/></d:prop></d:propfind>", "application/xml", new Dictionary<string, string> { { "Depth", "1" } }, pass, null));
        string mark = Calendar.One(x, "getetag");
        if (x.SelectNodes("//*[local-name()='response']").Count != 1 || mark == "") return false;
        try { TaskSync.Put(list, pass, list.AbsolutePath, text, mark, 300); }
        catch (WebException e) { if (TaskSync.Code(e) == 0) throw; return false; }
        Func<string, string> of = n => System.Security.SecurityElement.Escape(Calendar.One(x, n));
        Calendar.Send("PROPPATCH", list, head + "<d:propertyupdate" + spaces + "><d:set><d:prop><d:displayname>" + of("displayname") + "</d:displayname>" + (of("calendar-color") == "" ? "" : "<a:calendar-color>" + of("calendar-color") + "</a:calendar-color>") +
            (of("calendar-description") == "" ? "" : "<c:calendar-description>" + of("calendar-description") + "</c:calendar-description>") + "<c:supported-calendar-component-set><c:comp name=\"VEVENT\"/></c:supported-calendar-component-set></d:prop></d:set></d:propertyupdate>", "application/xml", null, pass, null);
        return true;
    }
}
