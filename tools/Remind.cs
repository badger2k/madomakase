// Remind: the to-do list with reminders, for the bar's widget (MadoRemind.qml) and the command mado.
//
//   MadomakaseHelper.exe --remind do       what reminders-ask.json says; what somebody writes down is private and does not go
//                                          onto a command line. The file is deleted as soon as it is read: { "asks": [ ... ] }
//                                            { "do": "add", "text", "due", "repeat" }           due: ms since 1970, 0: without a time
//                                            { "do": "add", "text", "when" }                    in words, from mado: see When
//                                            { "do": "change", "id", "text", "due", "repeat" }
//                                            { "do": "done" | "open" | "remove" | "seen", "id" }
//                                            { "do": "later", "id", "minutes" }
//                                            { "do": "clear" }                                  the ones that are done
//                                            { "do": "sound", "on" }
//                                          "add" and "change" with "ai": true: a question for the AI, see below. For those also
//                                            { "do": "again", "id" }                            ask once more, now
//                                            { "do": "show", "id" }                             its answer in the AI popup, to ask further
//   MadomakaseHelper.exe --remind popup    opens or closes the widget's popup, for a shortcut (Ctrl+Shift+F13, see Launcher.cs)
//   MadomakaseHelper.exe --remind ask <id> asks the AI that question; the running helper starts it when it is time
//
// reminders.json next to settings.json is the list, on this PC only: {"items":[{"id","text","due","repeat","first","rang","seen",
// "done"}],"busy","sound"}. repeat: "", daily, weekdays, weekly, monthly; first: when it was meant for, in the PC's own time, so that
// "every day at 9" stays at 9 when the clocks change and after "10 minutes later". What the list says goes into no log.
//
// A question for the AI ("ai") is asked at its time by the tool that answers in the AI popup (AiLaunch.AskAlone: it can only search
// the web), one after the other, and rings once the answer is there. "state": "" not asked yet, asking, done, failed; "answer", "by",
// "at": the last one; "talk": where it is in the popup's history; "tries", "again": it did not work, when to try the next time;
// "unread": answers in a row that nobody reacted to. After three of them it asks no more until somebody does: an answer costs
// something. One that nobody ticked off is asked anew at its next time: yesterday's weather helps nobody.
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
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

static class Remind
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern bool PlaySound(string name, IntPtr module, uint flags);

    sealed class Item
    {
        public string Id = "", Text = "", Repeat = "", First = ""; public long Due, Done; public bool Rang, Seen;
        public bool Ai; public string State = "", Answer = "", By = "", Talk = ""; public long At, Again, Made; public int Tries, Unread;
        // not asked, as if it were new. What it was answered the last time stays
        public void Fresh() { Rang = Seen = false; State = ""; Tries = 0; Again = 0; Unread = 0; }
    }
    sealed class Book { public List<Item> Items = new List<Item>(); public bool Busy, Sound = true; }

    static readonly string[] Repeats = { "", "daily", "weekdays", "weekly", "monthly" };
    const string EventName = @"Local\MadomakaseHelper.Remind", Stamp = "yyyy-MM-ddTHH:mm";
    const int Most = 500, Longest = 200, LongestQuestion = 1000, LongestAnswer = 6000, Tries = 3, MostUnread = 3;
    static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    static string BookFile { get { return Path.Combine(Folder, "reminders.json"); } }
    static string AskFile { get { return Path.Combine(Folder, "reminders-ask.json"); } }

    static long Ms(DateTime local)
    {
        if (TimeZoneInfo.Local.IsInvalidTime(local)) local = local.AddHours(1);             // the hour that is left out in spring
        return (long)(DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime() - Epoch).TotalMilliseconds;
    }
    static DateTime Local(long ms) { return Epoch.AddMilliseconds(ms).ToLocalTime(); }
    static long Now { get { return Ms(DateTime.Now); } }

    // ---------------------------------------------------------------- the list
    static Book Read()
    {
        var b = new Book();
        if (!File.Exists(BookFile)) return b;
        var o = Json.ReadFile(BookFile);
        b.Busy = Json.Bool(Json.Get(o, "busy"), false);
        b.Sound = Json.Bool(Json.Get(o, "sound"), true);
        foreach (var i in Json.List(Json.Get(o, "items")))
        {
            var x = new Item { Id = Json.Get(i, "id") as string ?? "", Text = Json.Get(i, "text") as string ?? "", Repeat = Json.Get(i, "repeat") as string ?? "", First = Json.Get(i, "first") as string ?? "",
                Due = (long)Json.Num(Json.Get(i, "due"), 0), Done = (long)Json.Num(Json.Get(i, "done"), 0), Rang = Json.Bool(Json.Get(i, "rang"), false), Seen = Json.Bool(Json.Get(i, "seen"), false) };
            if (Json.Bool(Json.Get(i, "ai"), false))
            {
                x.Ai = true; x.State = Json.Get(i, "state") as string ?? ""; x.Answer = Json.Get(i, "answer") as string ?? ""; x.By = Json.Get(i, "by") as string ?? ""; x.Talk = Json.Get(i, "talk") as string ?? "";
                x.At = (long)Json.Num(Json.Get(i, "at"), 0); x.Again = (long)Json.Num(Json.Get(i, "again"), 0); x.Made = (long)Json.Num(Json.Get(i, "made"), 0);
                x.Tries = Json.Int(Json.Get(i, "tries"), 0); x.Unread = Json.Int(Json.Get(i, "unread"), 0);
            }
            if (Repeats.Contains(x.Repeat) && x.Id != "") b.Items.Add(x);
        }
        return b;
    }

    static void Save(Book b)
    {
        Json.WriteFile(BookFile, new Dictionary<string, object> { { "items", b.Items.Select(i =>
        {
            var o = new Dictionary<string, object> { { "id", i.Id }, { "text", i.Text }, { "due", i.Due }, { "repeat", i.Repeat }, { "first", i.First }, { "rang", i.Rang }, { "seen", i.Seen }, { "done", i.Done } };
            if (i.Ai) foreach (var x in new Dictionary<string, object> { { "ai", true }, { "state", i.State }, { "answer", i.Answer }, { "by", i.By }, { "talk", i.Talk }, { "at", i.At }, { "again", i.Again }, { "made", i.Made }, { "tries", i.Tries }, { "unread", i.Unread } }) o[x.Key] = x.Value;
            return (object)o;
        }).ToList() }, { "busy", b.Busy }, { "sound", b.Sound } });
    }

    // one at a time: each click is a process of its own, and the running helper writes, too. what: says whether something changed. A
    // list that cannot be read is left alone, not written anew.
    static void Change(Func<Book, bool> what)
    {
        using (var one = new Mutex(false, @"Local\MadomakaseHelper.RemindList"))
        {
            bool mine = false;
            try
            {
                try { mine = one.WaitOne(5000); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) throw new IOException("the list is in use");
                var b = Read();
                if (what(b)) Save(b);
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
        if (text == "" || !Repeats.Contains(repeat) || due == null && (repeat != "" || ai)) return false;
        var now = DateTime.Now;
        if (due != null && (due < now.AddMinutes(-2) || due > now.AddYears(10))) return false;
        if (text != i.Text || !ai) { i.Answer = i.By = i.Talk = ""; i.At = 0; }              // the answer to another question
        i.Text = text; i.Repeat = repeat; i.First = ""; i.Due = 0; i.Done = 0; i.Ai = ai; i.Made = Now;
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
    // MadoRemind.qml reads the same (but has buttons for "every"), so that it can show the time while it is typed: change both.
    static DateTime? When(string words, DateTime now, out string repeat)
    {
        repeat = "";
        string s = " " + Regex.Replace(words.ToLowerInvariant(), @"[\s,]+", " ").Trim() + " ";
        foreach (var r in new[] { new[] { "daily", "every day|daily|jeden tag|t\u00e4glich" }, new[] { "weekdays", "every weekday|on weekdays|weekdays|werktags" }, new[] { "weekly", "every week|weekly|jede woche" }, new[] { "monthly", "every month|monthly|jeden monat" } })
            if (repeat == "" && Regex.IsMatch(s, " (" + r[1] + ") ")) { repeat = r[0]; s = Regex.Replace(s, " (" + r[1] + ") ", " "); }
        bool each = repeat == "" && Regex.IsMatch(s, "^ (every|jeden) ");                 // every friday
        if (each) { repeat = "weekly"; s = Regex.Replace(s, "^ (every|jeden) ", " "); }
        s = Regex.Replace(s, @" (at|in|on|um|am(?= [^\d ])) ", " ");
        s = Regex.Replace(s, @" (at|um) ", " ").Trim();                                    // friday at 9:00
        if (s == "" && repeat != "") s = "9:00";

        Match m;
        if (!each)
        {
            if ((m = Regex.Match(s, @"^(\d{1,4}) ?(m|min|mins|minutes?|minuten)?$")).Success) return Part(m, 1) > 0 ? now.AddMinutes(Part(m, 1)) : (DateTime?)null;
            if ((m = Regex.Match(s, @"^(\d{1,3}) ?(h|hours?|std|stunden?)( ?(\d{1,2}) ?(m|min|minutes?|minuten)?)?$")).Success) return Part(m, 1) + Part(m, 4) > 0 ? now.AddHours(Part(m, 1)).AddMinutes(Part(m, 4)) : (DateTime?)null;
            if ((m = Regex.Match(s, @"^(\d{1,3}) ?(d|days?|tagen?|w|weeks?|wochen?)$")).Success) return Part(m, 1) > 0 ? now.AddDays(Part(m, 1) * (m.Groups[2].Value[0] == 'w' ? 7 : 1)) : (DateTime?)null;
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

    static int FirstOrDefault(this IEnumerable<int> list, Func<int, bool> fits, int none) { foreach (int i in list) if (fits(i)) return i; return none; }
    static int Part(Match m, int group) { return m.Groups[group].Success ? int.Parse(m.Groups[group].Value) : 0; }

    // ---------------------------------------------------------------- commands
    public static int Command(string[] a)
    {
        if (a.Length == 2 && a[0] == "ask") return Ask(a[1]);
        if (a.Length != 1) return 2;
        if (a[0] == "do") return Do();
        if (a[0] != "popup") return 2;
        if (Launcher.Popup("remind", 0x7C)) return 0;
        try { File.Delete(Path.Combine(Folder, "reminders-draft.txt")); } catch { }          // a question from the AI popup, which nobody takes now
        LayoutToast.Tell("The Reminders widget is off", "On: Settings > Bar");
        return 1;
    }

    static int Do()
    {
        Dictionary<string, object> ask;
        try { ask = Json.ReadFile(AskFile); } catch { return 2; }
        finally { try { File.Delete(AskFile); } catch { } }
        bool ok = true;
        try { Change(b => { foreach (var o in Json.List(Json.Get(ask, "asks")).Take(100)) ok &= One(b, o); return true; }); }
        // not the message: a file that cannot be read may be quoted in it
        catch (Exception e) { LayoutToast.Tell("Reminders: not saved", e.GetType().Name); return 1; }
        foreach (string id in ended) Signal(StopName(id));
        Signal(EventName);                                                                    // the timer of the running helper
        if (shown != null && !AiLaunch.Show(shown.Talk, shown.By, shown.Text, shown.Answer)) return 1;
        return ok ? 0 : 2;
    }

    static bool Signal(string name)
    {
        EventWaitHandle e;
        if (!EventWaitHandle.TryOpenExisting(name, out e)) return false;
        using (e) e.Set();
        return true;
    }

    // ---------------------------------------------------------------- questions for the AI
    static readonly List<string> ended = new List<string>();       // questions that nobody waits for any more
    static Item shown;
    static string StopName(string id) { return @"Local\MadomakaseHelper.Remind.Ask." + id; }        // there while that question is being asked

    static int Ask(string id)
    {
        if (!Regex.IsMatch(id, @"\A[0-9a-f]{32}\z")) return 2;
        bool created;
        using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, StopName(id), out created))
        {
            if (!created) return 1;                                  // somebody is asking already
            Item i = null;
            Change(b => { i = b.Items.FirstOrDefault(x => x.Id == id && x.Ai && x.Done == 0 && x.State == "asking"); return false; });
            if (i == null) return 2;
            AiLaunch.Reply r;
            // not the message: it may quote what was asked
            try { r = AiLaunch.AskAlone(i.Text, Local(i.Made > 0 ? i.Made : Now), StopName(id)); }
            catch (Exception e) { r = new AiLaunch.Reply { State = "failed", Text = e.GetType().Name }; }
            string said = r.Text.Trim(), talk = "";
            bool good = r.State == "done" && said != "";
            if (good && AiHistory.Keep(HelperSettings.Load())) talk = AiHistory.NewId();
            string last = "";
            Change(b =>
            {
                var x = b.Items.FirstOrDefault(y => y.Id == id);
                if (x == null || x.State != "asking" || x.Text != i.Text) { talk = ""; return false; }      // taken out, ticked off or changed meanwhile
                if (good)
                {
                    last = x.Talk;
                    x.State = "done"; x.At = Now; x.By = r.By; x.Talk = talk; x.Tries = 0;
                    x.Answer = said.Length > LongestAnswer ? said.Substring(0, LongestAnswer) + " ..." : said;
                }
                else if (++x.Tries < Tries && r.Step != "off") { x.State = ""; x.Again = Now + (x.Tries == 1 ? 1 : 5) * 60000L; }     // the Wi-Fi is not back yet, for one
                else
                {
                    x.State = "failed"; x.At = Now; x.By = r.By; x.Talk = "";
                    x.Answer = said != "" ? (said.Length > 500 ? said.Substring(0, 500) + " ..." : said) : Lang.X("There was no answer.");
                }
                return true;
            });
            if (talk != "")
            {
                AiHistory.Save(new Dictionary<string, object> { { "id", talk }, { "by", r.By }, { "question", i.Text }, { "picture", "" }, { "state", "done" }, { "text", said }, { "step", "" }, { "at", DateTime.UtcNow.ToString("o") }, { "before", new List<object>() }, { "from", 0 } });
                Forget(last);
            }
        }
        Signal(EventName);
        return 0;
    }

    // The history keeps only the last answer of each question that comes again, or they would push out the user's conversations. Not when
    // somebody went on with it, or has it in the popup.
    static void Forget(string talk)
    {
        var o = AiHistory.Load(talk);
        if (o != null && Json.List(Json.Get(o, "before")).Count == 0 && !AiLaunch.Current(talk)) AiHistory.Delete(talk);
    }

    // the time after this one, for a question that nobody ticked off; 0: none
    static long Following(Item i)
    {
        DateTime first;
        if (!i.Ai || !i.Rang || i.Done > 0 || i.Repeat == "" || i.Unread >= MostUnread || !DateTime.TryParseExact(i.First, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out first)) return 0;
        return Ms(Next(first, i.Repeat, Local(i.Due)));
    }

    static bool One(Book b, object o)
    {
        Func<string, string> at = k => Json.Get(o, k) as string ?? "";
        string what = at("do"), id = at("id");
        if (what == "sound") { b.Sound = Json.Bool(Json.Get(o, "on"), true); return true; }
        if (what == "clear") { b.Items.RemoveAll(x => x.Done > 0); return true; }
        if (what == "add" || what == "change")
        {
            var item = what == "add" ? new Item { Id = Guid.NewGuid().ToString("N") } : b.Items.FirstOrDefault(x => x.Id == id);
            if (item == null || what == "add" && b.Items.Count >= Most) return false;
            string repeat = at("repeat");
            double ms = Json.Num(Json.Get(o, "due"), 0);
            DateTime? due = ms > 0 && ms < 4e12 ? Local((long)ms) : (DateTime?)null;
            if (at("when") != "") { due = When(at("when"), DateTime.Now, out repeat); if (due == null) return false; }
            if (item.State == "asking") ended.Add(item.Id);
            if (!Set(item, at("text"), due, repeat, Json.Bool(Json.Get(o, "ai"), false))) return false;
            if (what == "add") b.Items.Add(item);
            return true;
        }
        var i = b.Items.FirstOrDefault(x => x.Id == id);
        if (i == null) return true;                                                          // gone already: another monitor's popup was faster
        if (i.State == "asking" && (what == "remove" || what == "done" || what == "later")) ended.Add(i.Id);
        switch (what)
        {
            case "remove": b.Items.Remove(i); return true;
            case "seen": i.Seen = true; i.Unread = 0; return true;
            case "open": i.Done = 0; return true;
            case "again":
                if (!i.Ai || i.State == "asking") return true;
                i.Due = Math.Min(i.Due, Now); i.Done = 0;
                i.Fresh();
                return true;
            case "show":
                if (i.Answer == "" || i.State == "failed") return false;
                shown = i;
                i.Seen = i.Rang; i.Unread = 0;                                                // read: the notice goes, it stays in the list
                return true;
            case "later":
                i.Due = Now + Math.Max(1, Math.Min(7 * 24 * 60, Json.Int(Json.Get(o, "minutes"), 10))) * 60000L;
                i.Fresh(); i.Done = 0;
                return true;
            case "done":
                DateTime first;
                if (i.Repeat != "" && DateTime.TryParseExact(i.First, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out first))
                {
                    // on to the next one: after the one that is ticked off, also when that is early
                    var last = Local(Math.Max(i.Due, Now));
                    i.Due = Ms(Next(first, i.Repeat, last));
                    i.Fresh();
                }
                else { i.Done = Now; if (i.State == "asking") i.State = ""; }
                return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- the running helper
    static Action<string> log = delegate { };
    static EventWaitHandle asked;
    static Timer next;

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        asked = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        next = new Timer(delegate { Look(); });
        ThreadPool.RegisterWaitForSingleObject(asked, delegate { Look(); }, null, Timeout.Infinite, false);
        Fullscreen.Changed += delegate { ThreadPool.QueueUserWorkItem(delegate { Look(); }); };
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

    // something may have changed: the list, the time, the clock of the PC, it woke up, a game came or went
    public static void Look()
    {
        if (next == null) return;
        try
        {
            if (!File.Exists(BookFile)) return;
            Item rings = null, asks = null;
            bool sound = false;
            long wait = -1;
            Change(b =>
            {
                long now = Now;
                bool game = Fullscreen.Now, changed = b.Items.RemoveAll(i => i.Done > 0 && i.Done < now - 7 * 24 * 3600000L) > 0;      // done a week ago
                foreach (var i in b.Items.Where(i => i.State == "asking" && i.Again < now && !Asking(i.Id)))
                {
                    // ended without a word, with the PC or by somebody
                    i.State = ++i.Tries < Tries ? "" : "failed"; i.At = now; changed = true;
                    if (i.State == "failed") i.Answer = Lang.X("There was no answer.");
                }
                if (!game)
                {
                    foreach (var i in b.Items)
                    {
                        // the next time of a question that nobody ticked off: the last one there was
                        long at = Following(i), last = 0;
                        for (; at > 0 && at <= now; at = Following(i)) i.Due = last = at;
                        if (last > 0) { int unread = i.Seen ? 0 : i.Unread; i.Fresh(); i.Unread = unread; changed = true; }
                    }
                    foreach (var i in b.Items.Where(i => i.Due > 0 && i.Done == 0 && !i.Rang && i.Due <= now && (!i.Ai || i.State == "done" || i.State == "failed"))) { i.Rang = changed = true; if (i.Ai) i.Unread++; rings = i; }
                    // one at a time: each is a program of its own. Again: for so long its process may need to start
                    if (!b.Items.Any(i => i.State == "asking")) asks = b.Items.Where(i => i.Ai && i.Due > 0 && i.Done == 0 && !i.Rang && i.State == "" && i.Due <= now && i.Again <= now).OrderBy(i => i.Due).FirstOrDefault();
                    if (asks != null) { asks.State = "asking"; asks.Again = now + 20000; changed = true; }
                }
                bool busy = game && b.Items.Any(i => i.Rang && i.Done == 0 && !i.Seen);      // what is still shown goes away meanwhile
                if (busy != b.Busy) { b.Busy = busy; changed = true; }
                sound = b.Sound;
                var due = b.Items.Where(i => i.Done == 0).SelectMany(i => new[] { i.Due, i.State == "" ? i.Again : 0, i.State == "asking" ? now + 30000 : 0, Following(i) }).Where(t => t > now).ToList();
                if (due.Count > 0) wait = due.Min() - now;
                return changed;
            });
            if (asks != null) Process.Start(new ProcessStartInfo(typeof(Remind).Assembly.Location, "--remind ask " + asks.Id) { UseShellExecute = false, CreateNoWindow = true }).Dispose();
            next.Change(wait < 0 ? Timeout.Infinite : (int)Math.Min(24 * 3600000, wait + 50), Timeout.Infinite);
            if (rings == null) return;
            log("a reminder is due");
            if (sound && !Notices.Silent(HelperSettings.Load())) PlaySound("Notification.Reminder", IntPtr.Zero, 0x210003);   // Windows' own sound for it: SYSTEM | ALIAS | NODEFAULT | ASYNC
            if (!Launcher.OnBar("remind")) LayoutToast.Tell(rings.Text, rings.Ai && rings.Answer != "" ? Short(rings.Answer) : "Reminder");
        }
        catch (Exception e) { log(ErrorLog.Add("reminders", e)); next.Change(60000, Timeout.Infinite); }
    }
}
