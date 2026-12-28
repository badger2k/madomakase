// CalendarExport: the tasks and the calendar as files for other apps, when somebody wants them (Settings > Sync Devices, mado sync export).
// The daily copy (CalendarBackup.cs) is for coming back to madomakase and keeps all; this one is for going elsewhere:
//
//   madomakase-calendar.ics    the events. More than one file if they are many: Google takes no more than 1 MB at once
//   madomakase-tasks.ics       the tasks. Not together with the events: some apps take nothing out of a file with both
//   madomakase-ai-tasks.ics    those for the AI, with the last answer in their notes
//   madomakase-contacts.vcf    the contacts, for any address book
//   madomakase-tasks.csv       the open tasks for Todoist, and for a spreadsheet: many to-do apps cannot read .ics. 300 in one file at most
//
// With a server they come from there, with all that other apps wrote to them. Without one, or if it does not answer, the tasks come from the
// list of this PC; the calendar is only on the server. Each time a folder of its own, so nothing is ever overwritten.
// Part of MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

public static class CalendarExport
{
    const int MostBytes = 900000, MostRows = 300;
    internal static string Profile { get { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } }

    public sealed class Result { public string Folder = ""; public int Events, Tasks, People; public bool Missing; public List<string> Files = new List<string>(); }     // Missing: the server did not answer

    // where: the folder in which a new one is made; "": the user's
    public static Result Run(string where)
    {
        where = (where ?? "").Trim().Trim('"');
        where = where == "" ? Profile : Trusted.Full(where);
        if (!Directory.Exists(where)) throw new InvalidOperationException("There is no such folder");

        var r = new Result();
        List<string> events = new List<string>(), tasks = null, ai = null;
        Exception why = null;
        string cards = "";
        var c = TaskSync.Load(HelperSettings.Load());
        if (c != null)
            try
            {
                string pass = TaskSync.Pass(c);
                tasks = Texts(c.List, pass, "VTODO");
                if (c.Cal != "") events = Calendar.Own(c.Cal, pass).SelectMany(o => Texts(o.Id, pass, "VEVENT")).ToList();
                if (c.Book != "") cards = Contacts.AllText(c, out r.People);
                try { ai = c.AiList == "" ? null : Texts(c.AiList, pass, "VTODO"); } catch (WebException e) { if (TaskSync.Code(e) != 404) throw; }
            }
            catch (Exception e)
            {
                if (!(e is WebException) && !(e is InvalidOperationException)) throw;
                why = e; r.Missing = true; tasks = ai = null; events.Clear(); cards = ""; r.People = 0;
            }
        string list = Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "reminders.json");
        var here = File.Exists(list) ? Json.List(Json.Get(Json.ReadFile(list), "items")).ToList() : new List<object>();
        tasks = tasks ?? Local(here, false);
        ai = ai ?? Local(here, true);

        var todos = tasks.Select(Todo.Read).Where(t => t != null).ToList();
        var write = new List<KeyValuePair<string, string>>();
        Add(write, "calendar", ".ics", Split(events).Select(p => IcsFile.Together(p, "madomakase")));
        // the table first: afterwards the times are written for others
        var rows = todos.Where(t => t.Done == 0 && t.Text != "").Select(Row).ToList();
        Add(write, "tasks", ".csv", Enumerable.Range(0, (rows.Count + MostRows - 1) / MostRows).Select(i => Header + "\r\n" + string.Concat(rows.Skip(i * MostRows).Take(MostRows).Select(x => x + "\r\n"))));
        Add(write, "tasks", ".ics", Split(todos.Select(t => t.ForOthers())).Select(p => IcsFile.Together(p, "Tasks")));
        Add(write, "ai-tasks", ".ics", Split(ai.Select(Todo.Read).Where(t => t != null).Select(t => t.ForOthers())).Select(p => IcsFile.Together(p, "AI")));
        if (cards != "") Add(write, "contacts", ".vcf", new[] { cards });
        if (write.Count == 0) { if (why != null) throw why; throw new InvalidOperationException("There is nothing to export yet"); }

        string name = Path.Combine(where, "madomakase-export-" + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), to = name;
        for (int i = 2; Directory.Exists(to) || File.Exists(to); i++) to = name + "-" + i;
        Directory.CreateDirectory(to);
        foreach (var w in write)
        {
            // a spreadsheet only knows by the mark at the start that it is UTF-8; an .ics must begin with its first word
            File.WriteAllText(Path.Combine(to, w.Key), w.Value, new UTF8Encoding(w.Key.EndsWith(".csv", StringComparison.Ordinal)));
            r.Files.Add(w.Key);
        }
        r.Folder = to; r.Events = events.Count; r.Tasks = tasks.Count + ai.Count;
        return r;
    }

    public static string Told(Result r)
    {
        return string.Format(Lang.X("Exported: {0} events and {1} tasks"), r.Events, r.Tasks) + (r.People > 0 ? ", " + string.Format(Lang.X("contacts: {0}"), r.People) : "") + (r.Missing ? ". " + Lang.X("The server did not answer: the calendar is missing, the tasks are those of this PC") : "");
    }

    static List<string> Texts(string list, string pass, string kind) { return TaskSync.Full(TaskSync.Folder(list), pass, kind, "", 300).Select(f => f.Text).ToList(); }

    static void Add(List<KeyValuePair<string, string>> all, string name, string end, IEnumerable<string> texts)
    {
        int n = 0;
        foreach (string t in texts) { n++; all.Add(new KeyValuePair<string, string>("madomakase-" + name + (n > 1 ? "-" + n : "") + end, t)); }
    }

    // parts that are not too large; a series with its changed days stays together
    static IEnumerable<List<string>> Split(IEnumerable<string> texts)
    {
        var part = new List<string>();
        int size = 0;
        foreach (string t in texts)
        {
            int n = Encoding.UTF8.GetByteCount(t);
            if (part.Count > 0 && size + n > MostBytes) { yield return part; part = new List<string>(); size = 0; }
            part.Add(t); size += n;
        }
        if (part.Count > 0) yield return part;
    }

    // ---------------------------------------------------------------- the list of this PC (reminders.json, see Remind.cs)
    static List<string> Local(List<object> items, bool ai)
    {
        var all = new List<string>();
        foreach (var i in items)
        {
            Func<string, string> of = k => Json.Get(i, k) as string ?? "";
            Func<string, long> at = k => (long)Json.Num(Json.Get(i, k), 0);
            // the notice of an event is no task
            if (Json.Bool(Json.Get(i, "ai"), false) != ai || Json.Bool(Json.Get(i, "note"), false) || of("text") == "" || !Regex.IsMatch(of("id"), @"\A[0-9a-f]{32}\z")) continue;
            var t = Todo.New(of("id"));
            t.SetText(of("text"));
            t.SetWhen(Json.Bool(Json.Get(i, "free"), false) ? 0 : at("due"), of("repeat"), of("rule"), of("first"), !ai);
            if (at("done") > 0) t.SetDone(at("done"));
            t.SetNotes((of("extra") + (of("state") == "failed" || of("answer") == "" ? "" : "\n\n" + of("answer"))).Trim());
            all.Add(t.Write(at("edited")));
        }
        return all;
    }

    // ---------------------------------------------------------------- the table, as Todoist wants it
    const string Header = "TYPE,CONTENT,DESCRIPTION,PRIORITY,INDENT,AUTHOR,RESPONSIBLE,DATE,DATE_LANG,TIMEZONE";

    static string Row(Todo t)
    {
        int p;
        int.TryParse(t.Priority, NumberStyles.None, CultureInfo.InvariantCulture, out p);
        // left empty, Todoist makes it the most urgent
        string urgent = p == 0 || p > 9 ? "4" : p < 5 ? "1" : p == 5 ? "2" : "3", when = When(t);
        return "task," + Field(t.Text) + "," + Field(t.Extra) + "," + urgent + ",1,,," + Field(when) + "," + (when == "" ? "" : "en") + ",";
    }

    static string When(Todo t)
    {
        if (t.Due == 0) return "";
        var c = CultureInfo.InvariantCulture;
        DateTime at = t.Meant;
        string day = at.ToString("yyyy-MM-dd", c), time = t.WholeDay ? "" : at.ToString("HH:mm", c);
        string every = t.Repeat == "daily" ? "every day" : t.Repeat == "weekdays" ? "every weekday" : t.Repeat == "weekly" ? "every " + at.ToString("dddd", c).ToLowerInvariant()
            : t.Repeat == "monthly" ? "every " + at.Day + (at.Day % 10 == 1 && at.Day != 11 ? "st" : at.Day % 10 == 2 && at.Day != 12 ? "nd" : at.Day % 10 == 3 && at.Day != 13 ? "rd" : "th") : "";
        if (every == "") { at = TaskSync.Local(t.Due); return at.ToString("yyyy-MM-dd", c) + (t.WholeDay ? "" : " " + at.ToString("HH:mm", c)); }
        return every + (time == "" ? "" : " at " + time) + " starting " + day;
    }

    // What begins like a formula would be one in a spreadsheet, and the text may come from another device
    static string Field(string s)
    {
        s = (s ?? "").Replace("\r", "");
        if (Regex.IsMatch(s, @"\A\s*[=+\-@]")) s = "'" + s;
        return s.IndexOfAny(new[] { ',', '"', '\n', ';', '\'' }) < 0 ? s : "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
