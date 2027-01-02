// Timers: alarms, timers and the stopwatch, for the bar's widget (MadoTimer.qml) and the commands mado alarm, timer and stopwatch.
//
//   MadomakaseHelper.exe --timer do        what timers-ask.json says; names are private and do not go onto a command line. The file is deleted
//                                          as soon as it is read: { "asks": [ ... ] }
//                                            { "do": "alarm", "words" } or { "time": "06:45", "days": "12345", "text" }, with "id": changes that one
//                                            { "do": "on" | "off", "id" }                an alarm
//                                            { "do": "later", "id", "minutes" }          an alarm that rings: again then
//                                            { "do": "timer", "words" } or { "length": ms, "text" }, and "at": when it was pressed
//                                            { "do": "pause" | "resume" | "again", "id" } a timer; again: from its start
//                                            { "do": "more", "id", "ms" }                so much longer; one that rings goes on for that time
//                                            { "do": "stop", "id" }                      what rings is answered; without "id": all of it
//                                            { "do": "remove", "id" }
//                                            { "do": "undo", "alarm" | "timer": { ... } } as it was: the widget keeps it for some minutes
//                                            { "do": "watch", "to": "start" | "stop" | "lap" | "reset", "at" }
//   MadomakaseHelper.exe --timer popup     opens or closes the widget's popup, for a shortcut (Ctrl+Alt+Shift+F14, see Launcher.cs)
//
// timers.json next to settings.json: {"alarms":[{"id","time","days","text","on","due","snoozed","rang"}],"timers":[{"id","text","length","end","left","rang"}],
// "watch":{"start","sum","laps"},"recent":[{"length","text"}]}. days: "" once, else the days of the week, 1 is Monday. due, end: ms since 1970;
// end 0: paused, "left" is what is left. rang: since when it rings, 0: it does not. watch: running since "start" (0: stopped), "sum" from before that;
// laps: the time of each since the beginning. Nothing counts here: what a clock shows is worked out from these times.
//
// The running helper has one timer, for the next one that is due, and makes the sound: again and again until somebody answers, but not
// for ever. Who sets an alarm wants to hear it, so it also rings while notifications are silent and over a game; its own volume is in
// Settings > Sound. The PC has to be awake: what was due while it slept or was off is only shown afterwards.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

static class Timers
{
    public sealed class Alarm { public string Id = "", Time = "", Days = "", Text = ""; public bool On, Snoozed; public long Due, Rang; }
    public sealed class Count { public string Id = "", Text = ""; public long Length, End, Left, Rang; }
    sealed class Book
    {
        public List<Alarm> Alarms = new List<Alarm>(); public List<Count> Counts = new List<Count>(), Recent = new List<Count>();
        public long Start, Sum; public List<long> Laps = new List<long>();
    }

    const string EventName = @"Local\MadomakaseHelper.Timers";
    const int Most = 50, MostLaps = 500, MostRecent = 4, LongestText = 100;
    const long Longest = 100 * 3600000L - 1000;                      // 99:59:59
    const long Late = 5 * 60000;                                     // so much after its time it was missed
    const long Rings = 5 * 60000, Alone = 20000;      // at most. Alone: without the widget nobody has a button to stop it
    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    static string BookFile { get { return Path.Combine(Folder, "timers.json"); } }
    static string AskFile { get { return Path.Combine(Folder, "timers-ask.json"); } }
    static long Now { get { return TaskSync.Ms(DateTime.Now); } }

    // ---------------------------------------------------------------- what somebody types. MadoTimer.qml has the same patterns: change both
    const string Span = "(?=\\d)(?:(\\d{1,2}) ?(?:h|hours?|std|stunden?))? ?(?:(\\d{1,4}) ?(?:m|min|mins|minutes?|minuten?))? ?(?:(\\d{1,4}) ?(?:s|secs?|seconds?|sek|sekunden?))?";
    const string Clock = "(?:(\\d{1,2}):(?=\\d\\d:))?(\\d{1,3}):(\\d\\d)";
    const string Bare = "()(\\d{1,4})()";
    const string In = "(?:(?:in|for|f\u00fcr) )?";
    const string Day = "(?:mo(?:n(?:day|tag)?)?|tu(?:e(?:sday)?)?|di(?:enstag)?|we(?:d(?:nesday)?)?|mi(?:ttwoch)?|th(?:u(?:rsday)?)?|do(?:nnerstag)?|fr(?:i(?:day)?|eitag)?|sa(?:t(?:urday)?|mstag)?|su(?:n(?:day)?)?|so(?:nntag)?)";
    const string Every = "(?:(every day|daily|jeden tag|t\u00e4glich)|((?:every |on )?weekdays?|(?:jeden )?werktags?)|((?:every |on |at )?weekends?|(?:am |jedes )?wochenende)|(?:every|jeden) (" + Day + "(?:(?:, ?| and | und )" + Day + ")*))";
    const string At = "(?:(?:at|um) )?(\\d{1,2})(?:[:.](\\d\\d))?(?: ?(am|pm|uhr))?";

    static string Plain(string s) { return Regex.Replace(s ?? "", @"\s+", " ").Trim(); }
    static long Part(string s) { return s == "" ? 0 : long.Parse(s); }

    // "10 min tea", "eggs 7:30" (minutes and seconds), "1 h 30 min", "25" (minutes). 0: no time in it
    public static long Length(string words, out string text)
    {
        words = Plain(words);
        foreach (string how in new[] { Clock, Span, Bare })
            for (int end = 0; end < 2; end++)
            {
                var m = Regex.Match(words, end == 0 ? "^" + In + how + "(?:,? (.+))?$" : "^(.+?),? " + In + how + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (!m.Success) continue;
                long ms = (Part(m.Groups[1 + end].Value) * 3600 + Part(m.Groups[2 + end].Value) * 60 + Part(m.Groups[3 + end].Value)) * 1000;
                if (ms <= 0 || ms > Longest) continue;
                text = m.Groups[end == 0 ? 4 : 1].Value;
                return ms;
            }
        text = words;
        return 0;
    }

    // "6:45 work", "every weekday 7:00", "gym every mon, thu 18:30". The time as 06:45, "": none in it. days: "" once
    public static string AlarmTime(string words, out string days, out string text)
    {
        words = Plain(words);
        // where in each the days, the time and the name are
        var ways = new[]
        {
            Tuple.Create("^" + At + " " + Every + "(?: (.+))?$", 4, 1, 8), Tuple.Create("^(?:" + Every + " )?" + At + "(?: (.+))?$", 1, 5, 8), Tuple.Create("^(.+?) " + At + " " + Every + "$", 5, 2, 1),
            Tuple.Create("^" + Every + " (.+) " + At + "$", 1, 6, 5), Tuple.Create("^(.+?)(?: " + Every + ")? " + At + "$", 2, 6, 1),
        };
        foreach (var w in ways)
        {
            var m = Regex.Match(words, w.Item1, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!m.Success) continue;
            long hour = Part(m.Groups[w.Item3].Value), minute = Part(m.Groups[w.Item3 + 1].Value);
            string half = m.Groups[w.Item3 + 2].Value.ToLowerInvariant();
            if (half == "am" || half == "pm") { if (hour < 1 || hour > 12) continue; hour = hour % 12 + (half == "pm" ? 12 : 0); }
            if (hour > 23 || minute > 59) continue;
            days = m.Groups[w.Item2].Success ? "1234567" : m.Groups[w.Item2 + 1].Success ? "12345" : m.Groups[w.Item2 + 2].Success ? "67" : "";
            string named = m.Groups[w.Item2 + 3].Value.ToLowerInvariant();
            foreach (Match d in Regex.Matches(named, "[a-z]{2,}")) days += d.Value == "and" || d.Value == "und" ? "" : (Array.IndexOf(Starts, d.Value.Substring(0, 2)) / 2 + 1).ToString();
            days = DaysOk(days);
            text = m.Groups[w.Item4].Value;
            return hour.ToString("00") + ":" + minute.ToString("00");
        }
        days = "";
        text = words;
        return "";
    }
    static readonly string[] Starts = { "mo", "mo", "tu", "di", "we", "mi", "th", "do", "fr", "fr", "sa", "sa", "su", "so" };
    static string DaysOk(string days) { return new string((days ?? "").Where(c => c >= '1' && c <= '7').Distinct().OrderBy(c => c).ToArray()); }

    // the next time after that moment, in the PC's own time: 7:00 stays 7:00 when the clocks change
    public static string DaysText(string days)
    {
        if (string.IsNullOrEmpty(days)) return "";
        if (days == "1234567" || days == "0123456") return Lang.X("every day");
        // 0 and 7: Sunday
        return string.Join(" ", days.Select(d => System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames[(d - '0') % 7]));
    }

    public static DateTime Next(string time, string days, DateTime after)
    {
        for (int d = 0; ; d++)
        {
            var t = after.Date.AddDays(d).AddHours(int.Parse(time.Substring(0, 2))).AddMinutes(int.Parse(time.Substring(3, 2)));
            if (t > after && (days == "" || days.Contains((char)('1' + ((int)t.DayOfWeek + 6) % 7)))) return t;
        }
    }
    static long NextMs(Alarm a, long after) { return TaskSync.Ms(Next(a.Time, a.Days, TaskSync.Local(after))); }

    // ---------------------------------------------------------------- the file
    static long Num(object o, string key) { double d = Json.Num(Json.Get(o, key), 0); return d > 0 && d < 1e15 ? (long)d : 0; }
    static string Text(object o) { string s = Plain(Regex.Replace(Json.Get(o, "text") as string ?? "", @"\p{C}", " ")); return s.Length > LongestText ? s.Substring(0, LongestText) : s; }
    static string Id(object o) { string s = Json.Get(o, "id") as string ?? ""; return Regex.IsMatch(s, @"\A[0-9a-f]{32}\z") ? s : Guid.NewGuid().ToString("N"); }

    static Alarm AlarmFrom(object o)
    {
        string time = Json.Get(o, "time") as string ?? "";
        if (!Regex.IsMatch(time, @"\A([01]\d|2[0-3]):[0-5]\d\z")) return null;
        return new Alarm { Id = Id(o), Time = time, Days = DaysOk(Json.Get(o, "days") as string), Text = Text(o), On = Json.Bool(Json.Get(o, "on"), false), Snoozed = Json.Bool(Json.Get(o, "snoozed"), false), Due = Num(o, "due"), Rang = Num(o, "rang") };
    }

    static Count CountFrom(object o)
    {
        long length = Num(o, "length");
        return length < 1000 || length > Longest ? null : new Count { Id = Id(o), Text = Text(o), Length = length, End = Num(o, "end"), Left = Math.Min(Num(o, "left"), Longest), Rang = Num(o, "rang") };
    }

    static Book Read()
    {
        var b = new Book();
        if (!File.Exists(BookFile)) return b;
        var o = Json.ReadFile(BookFile);
        b.Alarms = Json.List(Json.Get(o, "alarms")).Select(AlarmFrom).Where(a => a != null).ToList();
        b.Counts = Json.List(Json.Get(o, "timers")).Select(CountFrom).Where(c => c != null).ToList();
        b.Recent = Json.List(Json.Get(o, "recent")).Select(CountFrom).Where(c => c != null).ToList();
        var w = Json.Get(o, "watch");
        b.Start = Num(w, "start"); b.Sum = Num(w, "sum");
        b.Laps = Json.List(Json.Get(w, "laps")).Select(l => (long)Json.Num(l, 0)).ToList();
        return b;
    }

    static void Save(Book b)
    {
        Json.WriteFile(BookFile, new Dictionary<string, object>
        {
            { "alarms", b.Alarms.OrderBy(a => a.Time, StringComparer.Ordinal).Select(a => (object)new Dictionary<string, object> { { "id", a.Id }, { "time", a.Time }, { "days", a.Days }, { "text", a.Text }, { "on", a.On }, { "due", a.Due }, { "snoozed", a.Snoozed }, { "rang", a.Rang } }).ToList() },
            { "timers", b.Counts.Select(c => (object)new Dictionary<string, object> { { "id", c.Id }, { "text", c.Text }, { "length", c.Length }, { "end", c.End }, { "left", c.Left }, { "rang", c.Rang } }).ToList() },
            { "watch", new Dictionary<string, object> { { "start", b.Start }, { "sum", b.Sum }, { "laps", b.Laps.Select(l => (object)l).ToList() } } },
            { "recent", b.Recent.Select(c => (object)new Dictionary<string, object> { { "length", c.Length }, { "text", c.Text } }).ToList() },
        });
    }

    // one at a time: each click is a process of its own, and the running helper writes, too. A file that cannot be read is left alone
    static void Change(Func<Book, bool> what)
    {
        using (var one = new Mutex(false, @"Local\MadomakaseHelper.TimersList"))
        {
            bool mine = false;
            try
            {
                try { mine = one.WaitOne(5000); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) throw new IOException("the timers are in use");
                var b = Read();
                if (what(b)) Save(b);
            }
            finally { if (mine) one.ReleaseMutex(); }
        }
    }

    // ---------------------------------------------------------------- commands
    public static int Command(string[] a)
    {
        if (a.Length != 1) return 2;
        if (a[0] == "popup") return Launcher.TimerPopup();
        if (a[0] != "do") return 2;
        Dictionary<string, object> ask;
        try { ask = Json.ReadFile(AskFile); } catch { return 2; }
        finally { try { File.Delete(AskFile); } catch { } }
        bool ok = true;
        try { Change(b => { foreach (var o in Json.List(Json.Get(ask, "asks")).Take(100)) ok &= One(b, o, Now); return true; }); }
        catch (Exception e) { LayoutToast.Tell("Timer: not saved", e.GetType().Name); return 1; }      // not the message: it may quote the file
        EventWaitHandle running;
        if (EventWaitHandle.TryOpenExisting(EventName, out running)) using (running) running.Set();
        return ok ? 0 : 2;
    }

    // in the running helper: what somebody said (VoiceDo.cs). "as": the id a new one gets, to take it back
    public static bool Asks(Dictionary<string, object> ask)
    {
        bool ok = false;
        try { Change(b => ok = One(b, ask, Now)); } catch (Exception e) { log(ErrorLog.Add("timers", e)); return false; }
        EventWaitHandle running;
        if (EventWaitHandle.TryOpenExisting(EventName, out running)) using (running) running.Set();
        return ok;
    }
    static string Named(object o) { string id = Json.Get(o, "as") as string ?? ""; return Regex.IsMatch(id, @"\A[0-9a-f]{32}\z") ? id : ""; }

    // for the tests: what the file says after these
    public static string Try(string ask, long now) { Book b = null; Change(x => { b = x; if (!One(x, Json.Parse(ask), now)) throw new InvalidOperationException(ask); return true; }); return File.ReadAllText(BookFile); }

    static bool One(Book b, object o, long now)
    {
        string what = Json.Get(o, "do") as string ?? "", id = Json.Get(o, "id") as string ?? "", words = Json.Get(o, "words") as string;
        var alarm = b.Alarms.FirstOrDefault(a => a.Id == id);
        var count = b.Counts.FirstOrDefault(c => c.Id == id);
        // the moment of the click; this process came a little later
        long at = Num(o, "at");
        if (at > now || at < now - 60000) at = now;
        switch (what)
        {
            case "alarm":
            {
                string days = Json.Get(o, "days") as string, text = Text(o), time = words == null ? Json.Get(o, "time") as string ?? "" : AlarmTime(words, out days, out text);
                var fresh = AlarmFrom(new Dictionary<string, object> { { "id", alarm == null ? Named(o) : id }, { "time", time }, { "days", days }, { "text", text }, { "on", true } });
                if (fresh == null || id != "" && alarm == null || alarm == null && b.Alarms.Count >= Most) return false;
                fresh.Due = NextMs(fresh, now);
                b.Alarms.Remove(alarm);
                b.Alarms.RemoveAll(a => a.Time == fresh.Time && a.Days == fresh.Days && a.Text == fresh.Text);      // the same once more: that one is on again
                b.Alarms.Add(fresh);
                return true;
            }
            case "on": case "off":
                if (alarm == null) return false;
                alarm.On = what == "on"; alarm.Snoozed = false; alarm.Rang = 0; alarm.Due = alarm.On ? NextMs(alarm, now) : 0;
                return true;
            case "later":
            {
                int minutes = Json.Int(Json.Get(o, "minutes"), 10);
                if (alarm == null || alarm.Rang == 0 || minutes < 1 || minutes > 720) return false;
                alarm.Snoozed = true; alarm.Rang = 0; alarm.Due = now + minutes * 60000L;
                return true;
            }
            case "timer":
            {
                string text = Text(o);
                long length = words == null ? Num(o, "length") : Length(words, out text);
                var fresh = CountFrom(new Dictionary<string, object> { { "id", Named(o) }, { "length", length }, { "text", text } });
                if (fresh == null || b.Counts.Count >= Most) return false;
                fresh.End = at + length;
                b.Counts.Add(fresh);
                b.Recent.RemoveAll(r => r.Length == length && r.Text == fresh.Text);
                b.Recent.Insert(0, fresh);
                b.Recent = b.Recent.Take(MostRecent).ToList();
                return true;
            }
            case "pause":
                if (count == null || count.End == 0 || count.End <= at) return false;
                count.Left = count.End - at; count.End = 0;
                return true;
            case "resume":
                if (count == null || count.End > 0) return false;
                count.End = at + count.Left; count.Left = 0;
                return true;
            case "again":
                if (count == null) return false;
                count.End = at + count.Length; count.Left = count.Rang = 0;
                return true;
            case "more":
            {
                long more = Num(o, "ms");
                if (count == null || more < 1000 || more > Longest) return false;
                if (count.Rang > 0) { count.End = at + more; count.Length = more; count.Rang = 0; }
                else if (count.End > 0) { count.End = Math.Min(at + Longest, count.End + more); count.Length = Math.Max(count.Length, count.End - at); }
                else { count.Left = Math.Min(Longest, count.Left + more); count.Length = Math.Max(count.Length, count.Left); }
                return true;
            }
            case "stop":
                if (id != "" && !(alarm != null && alarm.Rang > 0) && !(count != null && count.Rang > 0)) return false;
                foreach (var a in b.Alarms.Where(a => a.Rang > 0 && (id == "" || a.Id == id))) { a.Rang = 0; a.Snoozed = false; a.On = a.Days != ""; a.Due = a.On ? NextMs(a, now) : 0; }
                b.Counts.RemoveAll(c => c.Rang > 0 && (id == "" || c.Id == id));
                return true;
            case "remove":
                return b.Alarms.Remove(alarm) | b.Counts.Remove(count);
            case "undo":
            {
                var a = AlarmFrom(Json.Get(o, "alarm"));
                var c = CountFrom(Json.Get(o, "timer"));
                if (a != null && b.Alarms.Count < Most && !b.Alarms.Any(x => x.Id == a.Id)) { a.Rang = 0; a.Snoozed = false; a.Due = a.On ? NextMs(a, now) : 0; b.Alarms.Add(a); }
                else if (c != null && b.Counts.Count < Most && !b.Counts.Any(x => x.Id == c.Id) && (c.End > now || c.End == 0 && c.Left > 0)) { c.Rang = 0; b.Counts.Add(c); }
                else return false;
                return true;
            }
            case "watch":
            {
                string to = Json.Get(o, "to") as string;
                long all = b.Sum + (b.Start > 0 ? Math.Max(0, at - b.Start) : 0);
                if (to == "start") { if (b.Start == 0) b.Start = at; }
                else if (to == "stop") { b.Sum = all; b.Start = 0; }
                else if (to == "lap") { if (b.Start == 0 || b.Laps.Count >= MostLaps) return false; b.Laps.Add(all); }
                else if (to == "reset") { b.Start = b.Sum = 0; b.Laps.Clear(); }
                else return false;
                return true;
            }
        }
        return false;
    }

    // ---------------------------------------------------------------- in the running helper
    static Action<string> log = delegate { };
    static Timer next;
    static EventWaitHandle asked;
    static readonly object looking = new object(), sounding = new object();
    static readonly ManualResetEvent quiet = new ManualResetEvent(true);
    static long until;                                               // it is loud until then, 0: nothing rings
    static bool loud;                                                // the thread that makes the sound is there

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        asked = new EventWaitHandle(false, EventResetMode.AutoReset, EventName);
        next = new Timer(delegate { Look(false); });
        ThreadPool.RegisterWaitForSingleObject(asked, delegate { Look(false); }, null, Timeout.Infinite, false);
        next.Change(4000, Timeout.Infinite);                         // the bar first
    }

    // clock: somebody set the clock or the time zone, 7:00 is another moment now
    public static void Look(bool clock)
    {
        if (next == null) return;
        lock (looking) try
        {
            if (!File.Exists(BookFile)) return;
            if (clock) TimeZoneInfo.ClearCachedData();
            long wait = -1, ends = 0;
            bool missed = false, widget = BarConfig.OnBar("timer") && Launcher.BarRuns;
            var said = new List<string[]>();
            Change(b =>
            {
                long now = Now;
                bool changed = false;
                foreach (var a in b.Alarms.Where(a => a.On))
                {
                    if (clock && a.Rang == 0 && !a.Snoozed && a.Due > now) { a.Due = NextMs(a, now); changed = true; }
                    // nobody answered yesterday's
                    if (a.Rang > 0 && a.Days != "" && NextMs(a, a.Rang) <= now) { a.Due = NextMs(a, a.Rang); a.Rang = 0; a.Snoozed = false; changed = true; }
                    if (a.Rang == 0 && a.Due > 0 && a.Due <= now) { a.Rang = now; changed = true; if (now - a.Due > Late) missed = true; said.Add(new[] { "Alarm", a.Text != "" ? a.Text : TaskSync.Local(a.Due).ToShortTimeString() }); }
                    if (a.Rang > 0 && a.Rang - a.Due <= Late) ends = Math.Max(ends, a.Rang + (widget ? Rings : Alone));
                }
                foreach (var c in b.Counts.Where(c => c.End > 0))
                {
                    if (c.Rang == 0 && c.End <= now) { c.Rang = now; changed = true; if (now - c.End > Late) missed = true; said.Add(new[] { "Timer", c.Text != "" ? c.Text : Clock_(c.Length) }); }
                    if (c.Rang > 0 && c.Rang - c.End <= Late) ends = Math.Max(ends, c.Rang + (widget ? Rings : Alone));
                }
                var due = b.Alarms.Where(a => a.On && a.Due > 0).Select(a => a.Rang == 0 ? a.Due : a.Days == "" ? 0 : NextMs(a, a.Rang)).Concat(b.Counts.Where(c => c.End > 0 && c.Rang == 0).Select(c => c.End)).Where(t => t > 0).ToList();
                if (due.Count > 0) wait = Math.Max(0, due.Min() - now);
                return changed;
            });
            next.Change(wait < 0 ? Timeout.Infinite : (int)Math.Min(24 * 3600000, wait + 10), Timeout.Infinite);
            Ring(ends);
            // the widget has a popup of its own, with buttons; in the list of Just features and bar it stands all the same
            foreach (var s in said) if (widget) OwnNotices.Add("timer", s[1], Lang.X(s[0]), true); else LayoutToast.Notify("timer", Lang.X(s[0]), s[1]);
            if (missed && ends == 0) ThreadPool.QueueUserWorkItem(delegate { try { Plop.Ring(); } catch { } });
        }
        catch (Exception e) { log(ErrorLog.Add("timer", e)); next.Change(60000, Timeout.Infinite); }
    }

    public static string Clock_(long ms) { long s = (ms + 999) / 1000; return (s >= 3600 ? s / 3600 + ":" + (s / 60 % 60).ToString("00") : (s / 60).ToString()) + ":" + (s % 60).ToString("00"); }

    static void Ring(long ends)
    {
        lock (sounding)
        {
            until = ends;
            if (ends <= Now) { quiet.Set(); return; }
            quiet.Reset();
            if (loud) return;
            loud = true;
            new Thread(Sound) { IsBackground = true, Name = "alarm" }.Start();
        }
    }

    // softer at first. A sound that has begun plays to its end, a second or so
    static void Sound()
    {
        for (int n = 0; ; n++)
        {
            lock (sounding) if (until <= Now) { loud = false; return; }
            try { var s = HelperSettings.Load(); Plop.Play(Plop.AlarmTone(s), Plop.AlarmVolume(s) * Math.Min(10, 6 + n) / 10); }
            catch (Exception e) { log(ErrorLog.Add("alarm sound", e)); }
            quiet.WaitOne(900);
        }
    }
}
