// Remind: the to-do list with reminders, for the bar's widget (MadoRemind.qml) and the command mado.
//
//   MadomakaseHelper.exe --remind do       what reminders-ask.json says; what somebody writes down is private and does not go
//                                          onto a command line. The file is deleted as soon as it is read: { "asks": [ ... ] }
//                                            { "do": "add", "text", "due", "repeat" }           due: ms since 1970, 0: without a time
//                                            { "do": "add", "text", "when" }                    in words, from mado: see When. Without
//                                                                                               "when" and with "words": it may be in the text, see Split
//                                            { "do": "change", "id", "text", "due", "repeat" }
//                                            { "do": "done" | "open" | "remove" | "seen", "id" }
//                                            { "do": "later", "id", "minutes" }                 from now on, or "to": ms since 1970
//                                            { "do": "undo", "items": [ { "item", "place", "answers" } ] }   as they were before: the widget keeps
//                                                                                               that for some minutes, so nothing that was taken out stays on the disk
//                                            { "do": "clear", "work" }                          the ones that are done; in a team only those of work, or only the others
//                                            { "do": "sound", "on" }
//                                            { "do": "events", "on" }                           the widget shows today's events of the calendars
//                                            { "do": "missed", "ask" }                          missed tasks for the AI wait for a click
//                                            { "do": "pause", "to": "never" | "games" | "always" }   tasks for the AI do not start then
//                                          "add" and "change" with "ai": true: a task for the AI, see below. For those also
//                                            { "do": "again", "id" }                            run it now
//                                            { "do": "read", "id" }                             its answer has been read
//                                            { "do": "show", "id", "at" }                       an answer in the AI widget, to go on there
//   MadomakaseHelper.exe --remind popup    opens or closes the widget's popup, for a shortcut (Ctrl+Shift+F13, see Launcher.cs)
//   MadomakaseHelper.exe --remind sync     takes the list to a server and back, if one is connected (RemindSync.cs); { "do": "sync" } asks the
//                                          running helper for it
//   MadomakaseHelper.exe --remind ask <id> gives the AI that task; the running helper starts it when it is time
//
// People see it as "Tasks" (up to 0.8.10: Reminders); the names of files, commands and the widget are from before, so that lists,
// layouts and shortcuts there are go on working.
//
// reminders.json next to settings.json is the list, on this PC only, unless somebody connected a server: {"items":[{"id","text","due","repeat","first","rang","seen",
// "done"}],"busy","sound","events","missed","pause"}. repeat: "", daily, weekdays, weekly, monthly; first: when it was meant for, in the PC's own time, so that
// "every day at 9" stays at 9 when the clocks change and after "10 minutes later". "rule": comes again in another way, which another device
// chose; "edited", "touched": the last change of a task, and of any. What the list says goes into no log.
//
// "who": in a team (Team.cs), whose work it is, by the name to sign in with; without it is one's own, private. "from": who wrote it down;
// "new": a colleague has just done so. "me": what oneself is called there. Only one's own tasks ring.
// A task for the AI ("ai") starts by itself at its time, with the tool that answers in the AI widget (AiLaunch.AskAlone), one after the
// other; it rings once the answer is there. "state": "" not started, asking, done, failed, missed; "answer", "by",
// "at": the last one; "tries", "again": it did not work, when to try the next time; "unread": answers nobody has read yet. One that
// comes again starts each time, read or not.
// The newest 30 answers of each task are in task-answers\<id>.json: {"answers":[{"at","by","text","task","talk"}]}, the newest
// first, until the task is taken out. talk: where it is in the AI widget's history, once somebody went on with it there.
//
// Missed, because the PC was off, asleep or without a network: it starts as soon as that is over, of one that comes again only the last
// time. With "missed": "ask" it only says so and waits for a click. "offline": it waits for the network; the helper tries again when
// Windows says that the network has changed, and now and then, as an address that is there does not mean that the internet is.
//
// Paused ("pause"): "always", or "games" (if nothing else was chosen): while a game or another program has all of the screen, and two
// minutes more, as somebody may only have switched away from it. What is due then is "held" and starts afterwards; of one that comes
// again only the last time. One that is at work already goes on: it may be changing files. "force": somebody pressed Run now, so it
// starts all the same.
//
// Tasks for the AI on other devices (RemindSync.cs): "far": what it says was written on another device, so for this one the AI only has the web, unless Settings > Sync Devices allows more;
// "away": another PC does it, here it is never started; "free": it was made without a time, "due" is only when it was; "extra": the notes
// somebody wrote to it there, which belong to the question. "starts": when the last ones of "far" were started, at most MostFar in an hour.
//
// "note": it says that an event of the calendar is near (EventNotice.cs). Those stay on this PC; "told": which ones were answered, until the
// event is over.
//
// The running helper has one timer, for the next one that is due. When it is time the widget shows it until it is answered; without
// the widget a short notice does. Not over a fullscreen game: after it. A PC that slept or was off shows it when it is back.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;
using System.Threading;

static partial class Remind
{

    sealed class Item
    {
        public string Id = "", Text = "", Repeat = "", First = "", Rule = ""; public long Due, Done, Edited; public bool Rang, Seen;
        public bool Ai, Offline, Go, Held, Force, Far, Away, Free, Note; public string State = "", Answer = "", By = "", Talk = "", Extra = ""; public long At, Again, Made; public int Tries, Unread, Count;
        // not started, as if it were new. The answers stay. Go: somebody wants it now, so it is not a missed one
        public void Fresh() { if (State == "failed") Answer = ""; Rang = Seen = Offline = Go = Held = Force = false; State = ""; Tries = 0; Again = 0; }
        public string Who = "", From = ""; public bool New;
        public bool Kept { get { return Ai && (Count > 0 || Answer != "" && State != "failed"); } }     // has answers: stays until it is taken out
    }
    sealed class Book { public string Me = ""; public bool Mine(Item i) { return i.Who == "" || i.Who == Me; } public List<Item> Items = new List<Item>(); public bool Busy, Sound = true, Events = true, AskMissed; public string Pause = "games"; public SyncState Sync = new SyncState(); public long Touched; public Dictionary<string, long> Told = new Dictionary<string, long>(); public List<long> Starts = new List<long>(); }

    static readonly string[] Repeats = { "", "daily", "weekdays", "weekly", "monthly" }, Pauses = { "never", "games", "always" };
    const string EventName = @"Local\MadomakaseHelper.Remind", Stamp = "yyyy-MM-ddTHH:mm";
    const int Most = 1000, Longest = 200, LongestQuestion = 1000, LongestAnswer = 6000, LongestKept = 60000, Tries = 3, MostAnswers = 30, MostFar = 10;
    const long Late = 5 * 60000;                                     // so much after its time it was missed
    const long Calm = 2 * 60000;                                     // so long after a game nothing starts yet
    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    static string BookFile { get { return Path.Combine(Folder, "reminders.json"); } }
    static string AskFile { get { return Path.Combine(Folder, "reminders-ask.json"); } }
    static bool IdOk(string id) { return Regex.IsMatch(id, @"\A[0-9a-f]{32}\z"); }
    static string AnswersFile(string id) { return Path.Combine(Folder, "task-answers", id + ".json"); }

    static long Ms(DateTime local) { return TaskSync.Ms(local); }
    static DateTime Local(long ms) { return TaskSync.Local(ms); }
    static long Now { get { return Ms(DateTime.Now); } }

    // ---------------------------------------------------------------- the list
    static Book Read()
    {
        var b = new Book();
        if (!File.Exists(BookFile)) return b;
        var o = Json.ReadFile(BookFile);
        b.Busy = Json.Bool(Json.Get(o, "busy"), false);
        b.Sound = Json.Bool(Json.Get(o, "sound"), true);
        b.Events = Json.Bool(Json.Get(o, "events"), true);
        b.AskMissed = Json.Get(o, "missed") as string == "ask";
        string pause = Json.Get(o, "pause") as string;
        if (Pauses.Contains(pause)) b.Pause = pause;
        b.Sync = SyncFrom(Json.Get(o, "sync"));
        b.Me = Json.Get(o, "me") as string ?? "";
        b.Touched = (long)Json.Num(Json.Get(o, "touched"), 0);
        b.Starts = Json.List(Json.Get(o, "starts")).Select(x => (long)Json.Num(x, 0)).ToList();
        foreach (var t in Json.Obj(Json.Get(o, "told")) ?? new Dictionary<string, object>()) b.Told[t.Key] = (long)Json.Num(t.Value, 0);
        foreach (var i in Json.List(Json.Get(o, "items"))) { var x = From(i); if (x != null) b.Items.Add(x); }
        return b;
    }

    static Item From(object i)
    {
            var x = new Item { Id = Json.Get(i, "id") as string ?? "", Text = Json.Get(i, "text") as string ?? "", Repeat = Json.Get(i, "repeat") as string ?? "", First = Json.Get(i, "first") as string ?? "",
                Due = (long)Json.Num(Json.Get(i, "due"), 0), Done = (long)Json.Num(Json.Get(i, "done"), 0), Rang = Json.Bool(Json.Get(i, "rang"), false), Seen = Json.Bool(Json.Get(i, "seen"), false),
                Edited = (long)Json.Num(Json.Get(i, "edited"), 0), Rule = Json.Get(i, "rule") as string ?? "", Note = Json.Bool(Json.Get(i, "note"), false), Who = Json.Get(i, "who") as string ?? "", From = Json.Get(i, "from") as string ?? "", New = Json.Bool(Json.Get(i, "new"), false) };
            if (x.Who != "" && !Team.LoginOk(x.Who)) return null;
            if (Json.Bool(Json.Get(i, "ai"), false))
            {
                x.Ai = true; x.State = Json.Get(i, "state") as string ?? ""; x.Answer = Json.Get(i, "answer") as string ?? ""; x.By = Json.Get(i, "by") as string ?? ""; x.Talk = Json.Get(i, "talk") as string ?? "";
                x.At = (long)Json.Num(Json.Get(i, "at"), 0); x.Again = (long)Json.Num(Json.Get(i, "again"), 0); x.Made = (long)Json.Num(Json.Get(i, "made"), 0);
                x.Tries = Json.Int(Json.Get(i, "tries"), 0); x.Unread = Json.Int(Json.Get(i, "unread"), 0); x.Count = Json.Int(Json.Get(i, "count"), 0);
                x.Offline = Json.Bool(Json.Get(i, "offline"), false); x.Go = Json.Bool(Json.Get(i, "go"), false);
                x.Held = Json.Bool(Json.Get(i, "held"), false); x.Force = Json.Bool(Json.Get(i, "force"), false);
                x.Far = Json.Bool(Json.Get(i, "far"), false); x.Away = Json.Bool(Json.Get(i, "away"), false); x.Free = Json.Bool(Json.Get(i, "free"), false); x.Extra = Json.Get(i, "extra") as string ?? "";
            }
            return Repeats.Contains(x.Repeat) && x.Id != "" ? x : null;
    }

    static void Save(Book b) { Json.WriteFile(BookFile, Whole(b)); }

    static object Whole(Book b)
    {
        var all = new Dictionary<string, object> { { "items", b.Items.Select(i =>
        {
            var o = new Dictionary<string, object> { { "id", i.Id }, { "text", i.Text }, { "due", i.Due }, { "repeat", i.Repeat }, { "first", i.First }, { "rang", i.Rang }, { "seen", i.Seen }, { "done", i.Done }, { "edited", i.Edited } };
            if (i.Rule != "") o["rule"] = i.Rule;
            if (i.Note) o["note"] = true;
            if (i.Who != "") o["who"] = i.Who;
            if (i.From != "") o["from"] = i.From;
            if (i.New) o["new"] = true;
            if (i.Ai) foreach (var x in new Dictionary<string, object> { { "ai", true }, { "state", i.State }, { "answer", i.Answer }, { "by", i.By }, { "talk", i.Talk }, { "at", i.At }, { "again", i.Again }, { "made", i.Made }, { "tries", i.Tries }, { "unread", i.Unread }, { "count", i.Count }, { "offline", i.Offline }, { "go", i.Go }, { "held", i.Held }, { "force", i.Force }, { "far", i.Far }, { "away", i.Away }, { "free", i.Free }, { "extra", i.Extra } }) o[x.Key] = x.Value;
            return (object)o;
        }).ToList() }, { "busy", b.Busy }, { "sound", b.Sound }, { "events", b.Events }, { "missed", b.AskMissed ? "ask" : "auto" }, { "pause", b.Pause }, { "touched", b.Touched } };
        if (b.Sync.On || b.Sync.Pair != "") all["sync"] = SyncTo(b.Sync);
        if (b.Me != "") all["me"] = b.Me;
        if (b.Told.Count > 0) all["told"] = b.Told.ToDictionary(x => x.Key, x => (object)x.Value);
        if (b.Starts.Count > 0) all["starts"] = b.Starts.Cast<object>().ToList();
        return all;
    }

    // ---------------------------------------------------------------- the answers there were
    static List<object> Answers(Item i)
    {
        List<object> list = null;
        try { if (IdOk(i.Id) && File.Exists(AnswersFile(i.Id))) list = Json.List(Json.Get(Json.ReadFile(AnswersFile(i.Id)), "answers")).ToList(); } catch (Exception e) { log(ErrorLog.Add("tasks, answers", e)); }
        // from before 0.8.11: only the last one, in the list
        if (list == null) { list = new List<object>(); if (i.Answer != "" && i.State != "failed") list.Add(Entry(i.At, i.By, i.Answer, i.Text, i.Talk)); }
        return list;
    }

    static Dictionary<string, object> Entry(long at, string by, string text, string task, string talk) { return new Dictionary<string, object> { { "at", at }, { "by", by }, { "text", text }, { "task", task }, { "talk", talk } }; }

    static void SaveAnswers(Item i, List<object> list)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(AnswersFile(i.Id)));
        Json.WriteFile(AnswersFile(i.Id), new Dictionary<string, object> { { "answers", list } });
        i.Count = list.Count;
    }

    // taken out of the list: its answers go, too
    static void Drop(Book b, Predicate<Item> which)
    {
        foreach (var i in b.Items.Where(i => which(i) && IdOk(i.Id))) try { File.Delete(AnswersFile(i.Id)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        b.Items.RemoveAll(which);
    }

    // one at a time: each click is a process of its own, and the running helper writes, too. what: says whether something changed. A
    // list that cannot be read is left alone, not written anew. fromServer: it is not to be sent back there, and only written if it differs
    static void Change(Func<Book, bool> what, bool fromServer = false)
    {
        using (var one = new Mutex(false, @"Local\MadomakaseHelper.RemindList"))
        {
            bool mine = false;
            try
            {
                try { mine = one.WaitOne(5000); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) throw new IOException("the list is in use");
                var b = Read();
                if (fromServer) { string was = Json.Write(Whole(b)); if (what(b) && Json.Write(Whole(b)) != was) Save(b); return; }
                // when each task was changed, and whether there is something the server has to know (RemindSync.cs)
                var marks = b.Items.ToDictionary(i => i, i => Mark(i, b.Sync.Ai != ""));
                if (!what(b)) return;
                string mark;
                foreach (var i in b.Items) if (!marks.TryGetValue(i, out mark) || mark != Mark(i, b.Sync.Ai != "")) i.Edited = b.Touched = Now;
                if (marks.Keys.Any(i => !i.Note && (!i.Ai || b.Sync.Ai != "") && !b.Items.Contains(i))) b.Touched = Now;
                Save(b);
            }
            finally { if (mine) one.ReleaseMutex(); }
        }
    }

    // ---------------------------------------------------------------- times
    static bool Fits(DateTime day, DateTime first, string repeat)
    {
        switch (repeat)
        {
            case "daily": return true;
            case "weekdays": return day.DayOfWeek != DayOfWeek.Saturday && day.DayOfWeek != DayOfWeek.Sunday;
            case "weekly": return day.DayOfWeek == first.DayOfWeek;
            case "monthly": return day.Day == Math.Min(first.Day, DateTime.DaysInMonth(day.Year, day.Month));
        }
        return false;
    }

    // the first time after that one, and not before "first"
    static DateTime Next(DateTime first, string repeat, DateTime after)
    {
        for (var d = first.Date > after.Date ? first.Date : after.Date; ; d = d.AddDays(1))
            if (Fits(d, first, repeat) && d + first.TimeOfDay > after) return d + first.TimeOfDay;
    }

    static bool Set(Item i, string text, DateTime? due, string repeat, bool ai)
    {
        text = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        int most = ai ? LongestQuestion : Longest;
        if (text.Length > most) text = text.Substring(0, most).Trim();
        var now = DateTime.Now;
        bool free = ai && due == null && repeat == "";                                       // a task for the AI without a time: at once
        if (free) due = now;
        if (text == "" || !Repeats.Contains(repeat) || due == null && repeat != "") return false;
        if (due != null && (due < now.AddMinutes(-2) || due > now.AddYears(10))) return false;
        // the answers stay: each knows what it was asked
        bool same = i.Text == text;
        i.Note = false;                                                                      // a notice that somebody wrote anew is a task like any other
        i.Text = text; i.Repeat = repeat; i.First = i.Rule = ""; i.Due = 0; i.Done = 0; i.Ai = ai; i.Made = Now;
        i.Free = free; if (!ai) i.Extra = "";
        i.Far = i.Extra != "" || i.Far && same;                                              // the words are from here now, but the notes to it are not
        i.Fresh();
        if (due == null) return true;
        if (repeat != "")
        {
            var first = new DateTime(due.Value.Year, due.Value.Month, due.Value.Day, due.Value.Hour, due.Value.Minute, 0);
            i.First = first.ToString(Stamp, CultureInfo.InvariantCulture);
            if (!Fits(first, first, repeat)) due = Next(first, repeat, first);                // every weekday, said on a Saturday
        }
        i.Due = Ms(due.Value);
        return true;
    }

    // In words, from mado: "20 min", "in 2 h", "1 h 30", "14:30", "9 pm", "tomorrow", "friday 9:00", "24.12. 18:00", "2027-01-31 9:00",
    // each also with "every day", "every weekday", "every week", "every month" or "every friday". Null: not understood, or over already.
    // "at 9" is a time, "9" alone are minutes.
    // MadoRemind.qml reads the same (but has buttons for "every"), so that it can show the time while it is typed: change both.
    static DateTime? When(string words, DateTime now, out string repeat)
    {
        repeat = "";
        string s = " " + Regex.Replace(words.ToLowerInvariant(), @"[\s,]+", " ").Trim() + " ";
        foreach (var r in new[] { new[] { "daily", "every day|daily|jeden tag|t\u00e4glich" }, new[] { "weekdays", "every weekday|on weekdays|weekdays|werktags" }, new[] { "weekly", "every week|weekly|jede woche" }, new[] { "monthly", "every month|monthly|jeden monat" } })
            if (repeat == "" && Regex.IsMatch(s, " (" + r[1] + ") ")) { repeat = r[0]; s = Regex.Replace(s, " (" + r[1] + ") ", " "); }
        bool each = repeat == "" && Regex.IsMatch(s, "^ (every|jeden) ");                 // every friday
        if (each) { repeat = "weekly"; s = Regex.Replace(s, "^ (every|jeden) ", " "); }
        s = Regex.Replace(s, @" (at|um) (\d{1,2}) $", " $2:00 ");
        s = Regex.Replace(s, " (half an hour|einer halben stunde) ", " 30 min ");
        s = Regex.Replace(s, " (an?|one|einer|einem) (hour|stunde|day|tag|week|woche) ", " 1 $2 ");
        s = Regex.Replace(s, @" (at|in|on|um|am(?= [^\d ])) ", " ");
        s = Regex.Replace(s, @" (at|um) ", " ").Trim();                                    // friday at 9:00
        if (s == "" && repeat != "") s = "9:00";

        Match m;
        if (!each)
        {
            if ((m = Regex.Match(s, @"^(\d{1,4}) ?(m|min|mins|minutes?|minuten)?$")).Success) return Part(m, 1) > 0 ? now.AddMinutes(Part(m, 1)) : (DateTime?)null;
            if ((m = Regex.Match(s, @"^(\d{1,3}) ?(h|hours?|std|stunden?)( ?(\d{1,2}) ?(m|min|minutes?|minuten)?)?$")).Success) return Part(m, 1) + Part(m, 4) > 0 ? now.AddHours(Part(m, 1)).AddMinutes(Part(m, 4)) : (DateTime?)null;
            if ((m = Regex.Match(s, @"^(\d{1,3}) ?(d|days?|tag(?:en?)?|w|weeks?|wochen?)$")).Success) return Part(m, 1) > 0 ? now.AddDays(Part(m, 1) * (m.Groups[2].Value[0] == 'w' ? 7 : 1)) : (DateTime?)null;
        }

        // a day first?
        DateTime day = now.Date;
        bool named = false, weekday = false;
        if ((m = Regex.Match(s, @"^((?<y>\d{4})-(?<m>\d{1,2})-(?<d>\d{1,2})|(?<d>\d{1,2})\.(?<m>\d{1,2})\.(?<y>\d{4})?)( |$)")).Success)
        {
            int d = int.Parse(m.Groups["d"].Value), mo = int.Parse(m.Groups["m"].Value), y = m.Groups["y"].Success ? int.Parse(m.Groups["y"].Value) : now.Year;
            if (!m.Groups["y"].Success && (mo < now.Month || mo == now.Month && d < now.Day)) y++;
            if (y < 2000 || mo < 1 || mo > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo)) return null;
            day = new DateTime(y, mo, d);
            named = true;
        }
        else if ((m = Regex.Match(s, @"^([^\d ]{2,})\.?( |$)")).Success)
        {
            string word = m.Groups[1].Value.TrimEnd('.');
            if (word == "tomorrow" || word == "morgen") day = day.AddDays(1);
            else if (word != "today" && word != "heute")
            {
                int n = Enumerable.Range(0, 7).FirstOrDefault(i => new[] { CultureInfo.InvariantCulture, CultureInfo.CurrentCulture }.Any(c => c.DateTimeFormat.GetDayName(now.AddDays(i).DayOfWeek).ToLowerInvariant().StartsWith(word, StringComparison.Ordinal)), -1);
                if (n < 0) return null;
                day = day.AddDays(n);
                weekday = true;
            }
            named = true;
        }
        if (each && !weekday) return null;
        if (named) s = s.Substring(m.Length).Trim();
        if (s == "") s = "9:00";
        m = Regex.Match(s, @"^(\d{1,2})(:(\d{2}))? ?(am|pm|uhr)?$");
        if (!m.Success) return null;
        int hour = Part(m, 1), minute = Part(m, 3);
        string half = m.Groups[4].Value;
        if (half == "am" || half == "pm") { if (hour < 1 || hour > 12) return null; hour = hour % 12 + (half == "pm" ? 12 : 0); }
        if (hour > 23 || minute > 59) return null;
        var t = day.AddHours(hour).AddMinutes(minute);
        if (t > now) return t;
        return weekday ? t.AddDays(7) : !named ? t.AddDays(1) : (DateTime?)null;
    }

    // "Tea in 20 min", "Stand-up every weekday 9:30", "tomorrow 9:00 dentist": the time at the end of a text or at its start, in words for
    // When, and the text without it. Only what can hardly mean anything else: "in" before a duration ("Run 20 min" stays), a day with its
    // whole name or with a time, and nothing after "by", "for", "next" ... For the AI a day needs a time: "the weather tomorrow" is
    // its question. MadoRemind.qml has the same (split): change both.
    // for what somebody says (VoiceWords.cs): the same, but only a time that When can read, too
    public static string Understood(string text, bool ai, DateTime now, out string when)
    {
        string left = Split(text, ai, now, out when), repeat;
        if (when != "" && When(when, now, out repeat) == null) { when = ""; return text; }
        return left;
    }

    static string Split(string text, bool ai, DateTime now, out string when)
    {
        when = "";
        text = Regex.Replace(text, @"\s+", " ").Trim();
        var word = text.Split(' ');
        var cultures = new[] { CultureInfo.InvariantCulture, CultureInfo.CurrentCulture };
        string names = string.Join("|", cultures.SelectMany(c => c.DateTimeFormat.DayNames).Select(n => Regex.Escape(n.ToLowerInvariant())).Distinct());
        string clock = @"(?:(?:at|um) )?(?:\d{1,2}:\d{2}(?: ?(?:am|pm|uhr))?|\d{1,2} ?(?:am|pm|uhr))|(?:at|um) \d{1,2}", day = @"today|tomorrow|heute|morgen|" + names + @"|\d{4}-\d{1,2}-\d{1,2}|\d{1,2}\.\d{1,2}\.(?:\d{4})?";
        string span = @"in (?:\d{1,4} ?(?:m|min|mins|minutes?|minuten)|\d{1,3} ?(?:h|hours?|std|stunden?)(?: ?\d{1,2} ?(?:m|min|minutes?|minuten)?)?|\d{1,3} ?(?:d|days?|tag(?:en?)?|w|weeks?|wochen?)|(?:an?|one|einer|einem) (?:hour|stunde|day|tag|week|woche)|half an hour|einer halben stunde)";
        string often = "every day|every weekday|every week|every month|on weekdays|jeden tag|jede woche|jeden monat|t\u00e4glich|werktags|(?:every|jeden) (?:" + names + ")", alone = "daily|weekdays|weekly|monthly";
        for (int side = 0; side < 2; side++)
            for (int n = Math.Min(6, word.Length - 1); n > 0; n--)
            {
                bool end = side == 0;
                string said = string.Join(" ", end ? word.Skip(word.Length - n) : word.Take(n)), rest = string.Join(" ", end ? word.Take(word.Length - n) : word.Skip(n));
                foreach (var c in cultures)                                                  // "Mon 9:00", "Mo. 9 Uhr", with a capital letter as in names
                    for (int d = 0; d < 7; d++) said = Regex.Replace(said, "(^| )" + Regex.Escape(c.DateTimeFormat.AbbreviatedDayNames[d].TrimEnd('.')) + @"\.?(?= (?:at |um )?\d)", "$1" + c.DateTimeFormat.DayNames[d]);
                said = Regex.Replace(said.ToLowerInvariant().TrimEnd(','), "(^| )(?:on|am) (?=" + day + ")", "$1");
                string found = "";
                Match m;
                if (Regex.IsMatch(said, "^(?:" + span + ")$")) found = said;
                else if ((m = Regex.Match(said, "^(?<d>" + day + ") (?<c>" + clock + ")$")).Success || (m = Regex.Match(said, "^(?<c>" + clock + ") (?<d>" + day + ")$")).Success) found = m.Groups["d"].Value + " " + m.Groups["c"].Value;
                else if ((m = Regex.Match(said, "^(?<r>" + often + "|" + alone + ") (?<c>" + clock + ")$")).Success || (m = Regex.Match(said, "^(?<c>" + clock + ") (?<r>" + often + "|" + alone + ")$")).Success) found = m.Groups["r"].Value + " " + m.Groups["c"].Value;
                else if (Regex.IsMatch(said, "^(?:" + often + "|" + clock + ")$")) found = said;
                else if (!ai && Regex.IsMatch(said, end ? "^(?:" + day + ")$" : "^(?:tomorrow|morgen)$")) found = said;
                if (found == "") continue;
                rest = rest.Trim(' ', ',', ';', ':', '-');
                string repeat;
                if (rest == "" || end && Regex.IsMatch(rest.ToLowerInvariant(), "(?:^| )(?:for|until|till|by|from|since|before|after|the|this|next|last|of|and|or|to|every|f\u00fcr|bis|von|seit|vor|nach|ab|der|den|dem|die|zum|zur|zu|und|oder|n\u00e4chsten?|letzten?|diesen?|jeden)$") || When(found, now, out repeat) == null) return text;
                when = found;
                return rest;
            }
        return text;
    }

    static int FirstOrDefault(this IEnumerable<int> list, Func<int, bool> fits, int none) { foreach (int i in list) if (fits(i)) return i; return none; }
    static int Part(Match m, int group) { return m.Groups[group].Success ? int.Parse(m.Groups[group].Value) : 0; }

    // ---------------------------------------------------------------- commands
    public static int Command(string[] a)
    {
        if (a.Length == 2 && a[0] == "ask") return Ask(a[1]);
        if (a.Length != 1) return 2;
        if (a[0] == "sync") { int well = Sync(); if (well == 0) { Calendar.Watch(); CalendarBackup.IfDue(); } return well; }          // and once a day a copy, if one is wanted
        if (a[0] == "do") return Do();
        if (a[0] != "popup") return 2;
        if (Launcher.Popup("remind", 0x7C)) return 0;
        try { File.Delete(Path.Combine(Folder, "reminders-draft.txt")); } catch { }          // a question from the AI popup, or a day from the calendar, which nobody takes now
        LayoutToast.Tell("The Tasks widget is off", "On: Settings > Bar");
        return 1;
    }

    // in the running helper: what somebody said (VoiceDo.cs). "as": the id a new one gets, to take it back
    public static bool Asks(Dictionary<string, object> ask)
    {
        bool ok = false;
        try { Change(b => ok = One(b, ask)); } catch (Exception e) { log(ErrorLog.Add("tasks", e)); return false; }
        foreach (string id in ended) Signal(StopName(id));
        ended.Clear();
        Signal(EventName);
        return ok;
    }
    // when it is due, as one reads it; "": without a time
    public static string DueText(string id)
    {
        long due = 0; string repeat = "";
        try { Change(b => { var i = b.Items.FirstOrDefault(x => x.Id == id); if (i != null) { due = i.Due; repeat = i.Repeat; } return false; }); } catch (Exception) { return ""; }
        if (due == 0) return "";
        DateTime t = Local(due);
        string day = t.Date == DateTime.Today ? Lang.X("today") : t.Date == DateTime.Today.AddDays(1) ? Lang.X("tomorrow") : t.ToString("ddd") + " " + t.ToString("d");
        return day + " " + t.ToString("t") + (repeat == "" ? "" : ", " + Lang.X("repeats"));
    }

    static int Do()
    {
        Dictionary<string, object> ask;
        try { ask = Json.ReadFile(AskFile); } catch { return 2; }
        finally { try { File.Delete(AskFile); } catch { } }
        bool ok = true;
        try { Change(b => { foreach (var o in Json.List(Json.Get(ask, "asks")).Take(100)) ok &= One(b, o); return true; }); }
        // not the message: a file that cannot be read may be quoted in it
        catch (Exception e) { LayoutToast.Tell("Tasks: not saved", e.GetType().Name); return 1; }
        foreach (string id in ended) Signal(StopName(id));
        Signal(EventName);                                                                    // the timer of the running helper
        if (shown != null)
        {
            Func<string, string> of = k => Json.Get(shown, k) as string ?? "";
            if (!AiLaunch.Show(of("talk"), of("by"), of("task"), of("text"))) return 1;
        }
        return ok ? 0 : 2;
    }

    static bool Signal(string name)
    {
        EventWaitHandle e;
        if (!EventWaitHandle.TryOpenExisting(name, out e)) return false;
        using (e) e.Set();
        return true;
    }

    // ---------------------------------------------------------------- tasks for the AI
    static readonly List<string> ended = new List<string>();       // tasks that nobody waits for any more
    static object shown;                                             // the answer to go on with
    // what the tools say when they do not reach their service
    static readonly Regex NoNetwork = new Regex(@"ENOTFOUND|EAI_AGAIN|ECONN|ENETUNREACH|EHOSTUNREACH|ETIMEDOUT|getaddrinfo|fetch failed|connection (error|refused|reset|timed out)|(unable|failed) to connect|could not connect|network (error|is unreachable)|error sending request|stream disconnected|no such host", RegexOptions.IgnoreCase);
    static bool Online { get { try { return NetworkInterface.GetIsNetworkAvailable(); } catch (NetworkInformationException) { return true; } } }
    static string StopName(string id) { return @"Local\MadomakaseHelper.Remind.Ask." + id; }        // there while that question is being asked

    static int Ask(string id)
    {
        if (!IdOk(id)) return 2;
        bool created;
        using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopName(id), out created))
        {
            if (!created) return 1;                                  // somebody is asking already
            Item i = null;
            Change(b => { i = b.Items.FirstOrDefault(x => x.Id == id && x.Ai && x.Done == 0 && x.State == "asking"); return false; });
            if (i == null) return 2;
            AiLaunch.Reply r;
            // not the message: it may quote what was asked
            try { r = AiLaunch.AskAlone(i.Extra == "" ? i.Text : i.Text + "\n\n" + i.Extra, Local(i.Made > 0 ? i.Made : Now), StopName(id), i.Far); }
            catch (Exception e) { r = new AiLaunch.Reply { State = "failed", Text = e.GetType().Name }; }
            string said = r.Text.Trim();
            bool good = r.State == "done" && said != "", offline = !good && r.Step != "off" && (r.Step == "away" || !Online || NoNetwork.IsMatch(said));
            Change(b =>
            {
                var x = b.Items.FirstOrDefault(y => y.Id == id);
                if (x == null || x.State != "asking" || x.Text != i.Text || x.Extra != i.Extra) return false;      // taken out, ticked off or changed meanwhile
                if (good)
                {
                    var all = Answers(x);
                    x.State = "done"; x.At = Now; x.By = r.By; x.Talk = ""; x.Tries = 0; x.Offline = false; x.Unread++;
                    x.Answer = said.Length > LongestAnswer ? said.Substring(0, LongestAnswer) + " ..." : said;
                    all.Insert(0, Entry(x.At, r.By, said.Length > LongestKept ? said.Substring(0, LongestKept) + " ..." : said, Whole(x), ""));
                    SaveAnswers(x, all.Take(MostAnswers).ToList());
                }
                // without a network nothing has been done yet: again, until it is there (see Changed)
                else if (offline) { x.State = ""; x.Tries++; x.Offline = true; x.Again = Now + (x.Tries == 1 ? 1 : x.Tries == 2 ? 5 : 15) * 60000L; }
                else if (++x.Tries < Tries && r.Step != "off") { x.State = ""; x.Offline = false; x.Again = Now + (x.Tries == 1 ? 1 : 5) * 60000L; }
                else
                {
                    if (x.Count == 0 && Answers(x).Count > 0) SaveAnswers(x, Answers(x));       // an answer from before 0.8.11: its place is needed now
                    x.State = "failed"; x.At = Now; x.By = r.By; x.Talk = ""; x.Offline = false;
                    x.Answer = said != "" ? (said.Length > 500 ? said.Substring(0, 500) + " ..." : said) : Lang.X("There was no answer.");
                }
                return true;
            });
        }
        Signal(EventName);
        return 0;
    }

    // An answer in the AI widget, to go on there: a conversation of its own in the widget's history, made when somebody wants it. Where
    // no history is kept, AiLaunch.Show puts it below the conversation there is.
    static bool GoOn(Item i, long at)
    {
        var all = Answers(i);
        var one = all.FirstOrDefault(x => at == 0 || (long)Json.Num(Json.Get(x, "at"), 0) == at) as Dictionary<string, object>;
        if (one == null) return false;
        string talk = Json.Get(one, "talk") as string ?? "";
        if (AiHistory.Keep(HelperSettings.Load()) && (!AiHistory.IdOk(talk) || AiHistory.Load(talk) == null))
        {
            one["talk"] = talk = AiHistory.NewId();
            AiHistory.Save(new Dictionary<string, object> { { "id", talk }, { "by", one["by"] }, { "question", one["task"] }, { "picture", "" }, { "state", "done" }, { "text", one["text"] }, { "step", "" }, { "at", DateTime.UtcNow.ToString("o") }, { "before", new List<object>() }, { "from", 0 } });
            SaveAnswers(i, all);
        }
        shown = one;
        return true;
    }

    // the time after this one, for a task that has run and that nobody ticked off; 0: none
    static long Following(Item i) { return i.Ai && i.Rang && i.Done == 0 ? After(i) : 0; }
    static long After(Item i)
    {
        DateTime first;
        if (i.Repeat == "" && i.Rule == "" || !DateTime.TryParseExact(i.First, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out first)) return 0;
        if (i.Repeat != "") return Ms(Next(first, i.Repeat, Local(i.Due)));
        DateTime next_;
        string left;
        return Todo.Next(i.Rule, first, Local(i.Due), out next_, out left) ? Ms(next_) : 0;
    }

    // on to that time (After). A rule of another device counts from there on
    static void Onward(Item i, long at)
    {
        DateTime first, next_;
        string left;
        if (i.Repeat == "" && DateTime.TryParseExact(i.First, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out first) && Todo.Next(i.Rule, first, Local(i.Due), out next_, out left)) { i.First = next_.ToString(Stamp, CultureInfo.InvariantCulture); i.Rule = left; }
        i.Due = at;
    }

    static string NewId(string wanted, Book b) { return Regex.IsMatch(wanted, @"\A[0-9a-f]{32}\z") && !b.Items.Any(x => x.Id == wanted) ? wanted : Guid.NewGuid().ToString("N"); }

    static bool One(Book b, object o)
    {
        Func<string, string> at = k => Json.Get(o, k) as string ?? "";
        string what = at("do"), id = at("id");
        if (what == "sound") { b.Sound = Json.Bool(Json.Get(o, "on"), true); return true; }
        if (what == "events") { b.Events = Json.Bool(Json.Get(o, "on"), true); return true; }
        if (what == "missed") { b.AskMissed = Json.Bool(Json.Get(o, "ask"), false); return true; }
        if (what == "pause") { if (!Pauses.Contains(at("to"))) return false; b.Pause = at("to"); return true; }
        if (what == "sync")                                                                   // the running helper does it; also when one was connected, or taken away
        {
            if (TaskSync.Load(HelperSettings.Load()) == null) { b.Sync = new SyncState(); Alone(b, null); } else { if (!MadoServer.On) Alone(b, null); b.Sync.On = true; var c = TaskSync.Load(HelperSettings.Load()); b.Sync.Ai = c.Ai; b.Sync.Files = AiLaunch.FilesFor(c); b.Sync.Tried = 0; b.Sync.Fails = 0; }
            return true;
        }
        if (what == "clear") { object side = Json.Get(o, "work"); Drop(b, x => x.Done > 0 && !x.Kept && b.Mine(x) && (side == null || Json.Bool(side, false) == (x.Who != ""))); return true; }            // what the AI answered stays
        // for several people: one for each, so that each one ticks off their own
        var for_ = Json.List(Json.Get(o, "for")).OfType<string>().Distinct().ToList();
        if (for_.Count > 0 && Json.Bool(Json.Get(o, "ai"), false)) for_.Clear();                // the AI works for whoever asks it
        var there = for_.Any(w => w != "") ? Team.Load() : null;
        if (for_.Any(w => w != "" && (there == null || there.With(w) == null))) return false;
        if (what == "add" && for_.Count > 1)
        {
            bool all = true;
            foreach (string w in for_) all &= One(b, new Dictionary<string, object>(Json.Obj(o).Where(x => x.Key != "for").ToDictionary(x => x.Key, x => x.Value)) { { "whose", w } });
            return all;
        }
        if (what == "add" || what == "change")
        {
            string whose = Json.Get(o, "whose") as string ?? (for_.Count > 0 ? for_[0] : null);
            var item = what == "add" ? new Item { Id = NewId(at("as"), b) } : b.Items.FirstOrDefault(x => x.Id == id);
            if (what == "add" && at("as") != "" && item.Id != at("as") && b.Items.Any(x => x.Id == at("as"))) return true;       // sent a second time: it is there
            if (item == null || what == "add" && b.Items.Count >= Most) return false;
            string repeat = at("repeat");
            double ms = Json.Num(Json.Get(o, "due"), 0);
            DateTime? due = ms > 0 && ms < 4e12 ? Local((long)ms) : (DateTime?)null;
            string text = at("text"), when = at("when");
            if (when == "" && Json.Bool(Json.Get(o, "words"), false)) text = Split(text, Json.Bool(Json.Get(o, "ai"), false), DateTime.Now, out when);
            // said: it waited since then on a phone (PhoneVoice.cs)
            DateTime since;
            bool waited = DateTime.TryParseExact(at("said"), "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out since);
            if (when != "")
            {
                due = When(when, waited ? since : DateTime.Now, out repeat);
                if (waited && repeat != "") due = When(when, DateTime.Now, out repeat);
                if (due == null) return false;
            }
            DateTime? over = waited && due != null && due < DateTime.Now ? due : null;        // its time went by on the way: it rings now, and says when it was due
            if (over != null) due = null;
            if (item.State == "asking") ended.Add(item.Id);
            // comes again in a way another device chose, and the widget has no button for: that stays, unless one of ours is chosen now
            string rule = item.Rule, first = item.First;
            bool same = due != null && Math.Abs(Ms(due.Value) - item.Due) < 60000;
            if (!Set(item, text, due, repeat, Json.Bool(Json.Get(o, "ai"), false))) return false;
            if (over != null) item.Due = Ms(over.Value);
            if (item.Ai) whose = "";
            if (whose != null && whose != item.Who) { item.Who = whose; item.From = whose == "" ? "" : b.Me; item.Fresh(); item.New = false; }
            item.Away = item.Ai && b.Sync.Ai == "there";
            if (rule != "" && item.Repeat == "" && item.Due > 0 && !item.Free) { item.Rule = rule; item.First = same ? first : Local(item.Due).ToString(Stamp, CultureInfo.InvariantCulture); }
            if (what == "add") b.Items.Add(item);
            return true;
        }
        if (what == "undo")
        {
            foreach (var u in Json.List(Json.Get(o, "items")).Take(Most))
            {
                var was = From(Json.Get(u, "item"));
                if (was == null || !IdOk(was.Id)) return false;
                int now = b.Items.FindIndex(x => x.Id == was.Id);
                if (now < 0 && b.Items.Count >= Most) return false;
                if (now >= 0 && b.Items[now].State == "asking") ended.Add(was.Id);
                if (was.State == "asking") was.Fresh();                                      // it was stopped: once more
                if (now >= 0) b.Items[now] = was;
                else b.Items.Insert(Math.Max(0, Math.Min(b.Items.Count, Json.Int(Json.Get(u, "place"), b.Items.Count))), was);
                if (!was.Ai) continue;
                var kept = Json.List(Json.Get(u, "answers")).Take(MostAnswers).Select(x => (object)Entry((long)Json.Num(Json.Get(x, "at"), 0), Json.Get(x, "by") as string ?? "", Json.Get(x, "text") as string ?? "", Json.Get(x, "task") as string ?? "", Json.Get(x, "talk") as string ?? "")).ToList();
                if (kept.Count > 0 && !File.Exists(AnswersFile(was.Id))) SaveAnswers(was, kept);
                else if (File.Exists(AnswersFile(was.Id))) was.Count = Answers(was).Count;
            }
            return true;
        }
        var i = b.Items.FirstOrDefault(x => x.Id == id);
        if (i == null) return true;                                                          // gone already: another monitor's popup was faster
        if (i.State == "asking" && (what == "remove" || what == "done" || what == "later")) ended.Add(i.Id);
        if (i.Note && (what == "remove" || what == "done")) { b.Items.Remove(i); return true; }
        switch (what)
        {
            case "remove": Drop(b, x => x == i); return true;
            case "seen": i.Seen = true; return true;                                          // put away, to be read later
            case "read":
                i.Unread = 0;
                if (i.Ai && i.Rang && i.State == "done" && i.Done == 0) Tick(i);              // nothing else is to be done with it
                return true;
            case "open": i.Done = 0; return true;
            case "again":
                if (!i.Ai || i.State == "asking") return true;
                // the PC that does it starts when it hears of the new time; nobody does it any more: this one
                if (i.Away && b.Sync.Ai == "there") { i.Free = false; i.Due = Now; i.Done = 0; i.Fresh(); return true; }
                i.Away = false;
                i.Due = i.Due > 0 ? Math.Min(i.Due, Now) : Now; i.Done = 0;
                i.Fresh(); i.Go = i.Force = true;
                return true;
            case "show":
                if (!i.Ai || !GoOn(i, (long)Json.Num(Json.Get(o, "at"), 0))) return false;
                i.Unread = 0;
                if (i.Rang && i.State == "done" && i.Done == 0) Tick(i);
                return true;
            case "later":
                double to = Json.Num(Json.Get(o, "to"), 0);
                if (to > 0 && (to < Now || to > Ms(DateTime.Now.AddYears(10)))) return false;
                i.Due = to > 0 ? (long)to : Now + Math.Max(1, Math.Min(7 * 24 * 60, Json.Int(Json.Get(o, "minutes"), 10))) * 60000L;
                i.Fresh(); i.Done = 0; i.Free = false;
                return true;
            case "done": Tick(i); return true;
        }
        return false;
    }

    static void Tick(Item i)
    {
        DateTime first, next_;
        string left;
        if (i.State == "done") i.Unread = 0;
        if (i.Repeat != "" && DateTime.TryParseExact(i.First, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out first))
        {
            // on to the next one: after the one that is ticked off, also when that is early
            var last = Local(Math.Max(i.Due, Now));
            i.Due = Ms(Next(first, i.Repeat, last));
            i.Fresh();
        }
        else if (i.Rule != "" && DateTime.TryParseExact(i.First, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out first) && Todo.Next(i.Rule, first, Local(Math.Max(i.Due, Now)), out next_, out left))
        {
            i.Due = Ms(next_); i.First = next_.ToString(Stamp, CultureInfo.InvariantCulture); i.Rule = left;
            i.Fresh();
        }
        else { i.Done = Now; i.Offline = i.Held = false; if (i.State == "asking") i.State = ""; }
    }

    // ---------------------------------------------------------------- the running helper
    static Action<string> log = delegate { };
    static EventWaitHandle asked;
    static Timer next, net;
    static volatile bool back;                                       // the network has changed since the last look
    static long calm;                                                // when it is quiet enough again after a game
    static NetworkAddressChangedEventHandler hears;                 // only while a task waits for it

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        asked = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        next = new Timer(delegate { Look(); });
        net = new Timer(delegate { back = true; Look(); });
        ThreadPool.RegisterWaitForSingleObject(asked, delegate { Look(); }, null, Timeout.Infinite, false);
        Fullscreen.Changed += on => { if (!on) Interlocked.Exchange(ref calm, Now + Calm); ThreadPool.QueueUserWorkItem(delegate { Look(); }); };
        // connected, but the list here does not know of it: it was taken away or put back
        try { if (TaskSync.Load(HelperSettings.Load()) != null) Change(b => { b.Sync.On = true; return true; }, true); } catch (Exception e) { log(ErrorLog.Add("tasks, sync", e)); }
        next.Change(4000, Timeout.Infinite);                         // the bar first
    }

    static bool Asking(string id)
    {
        EventWaitHandle e;
        if (!EventWaitHandle.TryOpenExisting(StopName(id), out e)) return false;
        e.Dispose();
        return true;
    }

    static string Short(string s) { s = Regex.Replace(s, @"\s+", " "); return s.Length > 160 ? s.Substring(0, 160) + " ..." : s; }

    // Events that are near become a line of the list; next_: when the next one is. True: something changed
    static bool Notices(Book b, long now, out long next_)
    {
        HashSet<string> late;
        next_ = 0;
        var all = EventNotice.All(now, out late);
        if (all == null) return false;
        bool changed = false;
        var there = all.Where(n => n.Over > now).ByName();
        foreach (string gone in b.Told.Where(t => t.Value < now).Select(t => t.Key).ToList()) { b.Told.Remove(gone); changed = true; }
        // the event is over, moved or taken out
        if (b.Items.RemoveAll(i => i.Note && !there.ContainsKey(i.Id)) > 0) changed = true;
        foreach (var n in there.Values)
        {
            if (n.At > now) { if (next_ == 0 || n.At < next_) next_ = n.At; continue; }
            if (b.Told.ContainsKey(n.Id)) continue;
            b.Told[n.Id] = n.Over;
            changed = true;
            if (!late.Contains(n.Id) && b.Items.Count < Most && !b.Items.Any(i => i.Id == n.Id)) b.Items.Add(new Item { Id = n.Id, Text = n.Text.Length > Longest ? n.Text.Substring(0, Longest) : n.Text, Due = n.At, Note = true, Made = now });
        }
        return changed;
    }
    static Dictionary<string, EventNotice> ByName(this IEnumerable<EventNotice> all) { var d = new Dictionary<string, EventNotice>(); foreach (var n in all) d[n.Id] = n; return d; }

    // something may have changed: the list, the time, the clock of the PC, it woke up, a game came or went
    // One after the other: of two at once the one that began earlier could set the timer last, by what it had read before
    public static void Look() { lock (looking) LookNow(); }
    static readonly object looking = new object();

    static void LookNow()
    {
        if (next == null) return;
        try
        {
            if (!File.Exists(BookFile) && !File.Exists(Calendar.File_)) return;
            Item rings = null, asks = null, fresh = null;
            bool more = false;
            bool sound = false, offline = false, came = back, sync = false, peek = false;
            back = false;
            long wait = -1;
            Change(b =>
            {
                long now = Now;
                bool game = Fullscreen.Now, changed = false;
                Predicate<Item> old = i => i.Done > 0 && i.Done < now - 7 * 24 * 3600000L && !i.Kept;      // done a week ago
                if (b.Items.Exists(old)) { Drop(b, old); changed = true; }
                foreach (var i in b.Items.Where(i => i.State == "asking" && i.Again < now && !Asking(i.Id)))
                {
                    // ended without a word, with the PC or by somebody
                    i.State = ++i.Tries < Tries ? "" : "failed"; i.At = now; changed = true;
                    if (i.State == "failed") i.Answer = Lang.X("There was no answer.");
                }
                foreach (var i in b.Items.Where(i => i.Ai && !i.Away && i.Done == 0 && i.Due > 0 && i.Due <= now && (i.Rang || i.State == "" && !i.Go)))
                {
                    // the next time of one that has run, or did not come to it: only the last one there was
                    long last = 0;
                    for (long at = After(i); at > 0 && at <= now; at = After(i)) Onward(i, last = at);
                    if (last > 0) { bool waits = i.Offline, held = i.Held; long again = i.Again; i.Fresh(); if (waits) { i.Offline = true; i.Again = again; } i.Held = held; changed = true; }
                }
                if (came) foreach (var i in b.Items.Where(i => i.Offline && i.State == "" && i.Again > now)) { i.Again = 0; changed = true; }
                // a clock that was set back must not hold them for longer
                long quiet = Interlocked.Read(ref calm);
                // switched off altogether (Settings > AI): as if they were paused, also those that somebody started by hand
                bool off = b.Items.Any(i => i.Ai && !i.Away && i.Done == 0) && Ai.Off;
                bool paused = off || b.Pause == "always" || b.Pause == "games" && (game || quiet > now && quiet <= now + Calm);
                if (!paused) foreach (var i in b.Items.Where(i => i.Held)) { i.Held = false; i.Go = changed = true; }
                // on time, but another one is still at work: not a missed one
                if (b.Items.Any(i => i.State == "asking")) foreach (var i in b.Items.Where(i => i.Ai && !i.Away && !i.Go && !i.Rang && !i.Offline && i.State == "" && i.Done == 0 && i.Due <= now && i.Due >= now - Late)) { i.Go = true; changed = true; }
                if (b.AskMissed) foreach (var i in b.Items.Where(i => i.Ai && !i.Away && i.Due > 0 && i.Done == 0 && !i.Rang && i.State == "" && !i.Go && !i.Held && i.Due < now - Late && (i.Tries == 0 || i.Offline))) { i.State = "missed"; i.Offline = false; changed = true; }
                // what other devices ask for: only so many in an hour
                if (b.Starts.RemoveAll(t => t < now - 3600000L || t > now) > 0) changed = true;
                bool full = b.Starts.Count >= MostFar;
                Func<Item, bool> ready = i => i.Ai && !i.Away && i.Due > 0 && i.Done == 0 && !i.Rang && i.State == "" && i.Due <= now && i.Again <= now;
                if (paused) foreach (var i in b.Items.Where(i => ready(i) && (off || !i.Force) && !i.Held)) i.Held = changed = true;
                // One at a time: each is a program of its own. Again: for so long its process may need to start
                if (!b.Items.Any(i => i.State == "asking")) asks = b.Items.Where(i => ready(i) && !i.Held && !(full && i.Far && !i.Force)).OrderBy(i => i.Due).FirstOrDefault();
                if (asks != null) { asks.State = "asking"; asks.Again = now + 20000; changed = true; if (asks.Far) b.Starts.Add(now); }
                long near;
                changed |= Notices(b, now, out near);
                foreach (var i in b.Items.Where(i => i.New && (i.Done > 0 || !b.Mine(i)))) { i.New = false; changed = true; }
                if (!game && (fresh = b.Items.FirstOrDefault(i => i.New)) != null) { fresh.New = false; changed = true; more = b.Items.Any(i => i.New); }
                if (!game) foreach (var i in b.Items.Where(i => b.Mine(i) && i.Due > 0 && i.Done == 0 && !i.Rang && i.Due <= now && (!i.Ai || i.State == "done" || i.State == "failed" || i.State == "missed"))) { i.Rang = changed = true; rings = i; }
                offline = b.Items.Any(i => i.Offline && i.Done == 0) || b.Sync.On && b.Sync.Fails > 0;
                if (came && b.Sync.Fails > 0) { b.Sync.Tried = 0; changed = true; }
                long at_ = b.Sync.On ? b.Sync.Tried > now ? now : SyncDue(b) : 0;                // with a clock that was set back: now
                if (b.Sync.On && !game && at_ <= now) { b.Sync.Tried = now; sync = changed = true; at_ = SyncDue(b); }
                long peekAt = game || sync ? 0 : PeekDue(b, now);
                if (peekAt > 0 && peekAt <= now) { Interlocked.Exchange(ref peeked, now); peek = true; peekAt = PeekDue(b, now); }
                bool busy = game && b.Items.Any(i => i.Rang && i.Done == 0 && !i.Seen);      // what is still shown goes away meanwhile
                if (busy != b.Busy) { b.Busy = busy; changed = true; }
                sound = b.Sound;
                var due = b.Items.Where(i => i.Done == 0 && b.Mine(i)).SelectMany(i => new[] { i.Due, i.State == "" ? i.Again : 0, i.State == "asking" ? now + 30000 : 0, Following(i), i.Held && b.Pause == "games" && !game ? quiet : 0 }).Concat(new[] { game ? 0 : at_, peekAt, near, full && b.Items.Any(i => ready(i) && i.Far) ? b.Starts.Min() + 3600001L : 0 }).Where(t => t > now).ToList();
                if (due.Count > 0) wait = due.Min() - now;
                return changed;
            });
            if (asks != null) Process.Start(new ProcessStartInfo(typeof(Remind).Assembly.Location, "--remind ask " + asks.Id) { UseShellExecute = false, CreateNoWindow = true }).Dispose();
            if (sync) Process.Start(new ProcessStartInfo(typeof(Remind).Assembly.Location, "--remind sync") { UseShellExecute = false, CreateNoWindow = true }).Dispose();
            if (peek) ThreadPool.QueueUserWorkItem(delegate { Peek(); });
            next.Change(wait < 0 ? Timeout.Infinite : (int)Math.Min(24 * 3600000, wait + 50), Timeout.Infinite);
            Hear(offline);
            if (fresh != null)
            {
                if (sound && rings == null) ThreadPool.QueueUserWorkItem(delegate { try { Plop.Ring(); } catch { } });
                var team = Team.Load();
                var by = team == null ? null : team.With(fresh.From);
                LayoutToast.Notify("tasks", by == null ? Lang.X("New task") : string.Format(Lang.X("New task from {0}"), by.Name), fresh.Text);
                if (more) next.Change(6000, Timeout.Infinite);                                // one after the other
            }
            if (rings == null) return;
            log("a task is due");
            if (sound) ThreadPool.QueueUserWorkItem(delegate { try { Plop.Ring(); } catch { } });          // it waits until the sound is over
            string says = rings.State == "missed" ? "Missed: the PC was off, asleep or had no network" : rings.Ai && rings.Answer != "" ? Short(rings.Answer) : rings.Note ? "Event" : "Task", kind = rings.Note ? "calendar" : "tasks";
            // the widget has a popup of its own, with buttons; in the list of Just features and bar it stands all the same
            if (BarConfig.OnBar("remind")) OwnNotices.Add(kind, rings.Text, Lang.X(says), true); else LayoutToast.Notify(kind, rings.Text, says);
        }
        catch (Exception e) { log(ErrorLog.Add("tasks", e)); next.Change(60000, Timeout.Infinite); }
    }

    // Windows says when an address comes or goes; a few seconds later the network can be used
    static void Hear(bool on)
    {
        lock (net)
        {
            if (on == (hears != null)) return;
            if (on) { hears = delegate { net.Change(6000, Timeout.Infinite); }; NetworkChange.NetworkAddressChanged += hears; }
            else { NetworkChange.NetworkAddressChanged -= hears; hears = null; }
        }
    }
}
