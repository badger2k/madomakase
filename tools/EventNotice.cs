// EventNotice: "2 days before" for events of the calendar on the own server. calendar.json has them with each event ("n": minutes before it
// begins); this says when each one is, and when the next. The running helper asks from Remind.LookNow, with the one timer the tasks have:
// an event becomes a line in the list of tasks then ("note" in reminders.json), so it has "later" and "done", waits for the end of a game
// and is still there after the PC was off. That line never goes to the server, and leaves once the event is over, moved or taken out.
// Only events of the own calendar: those of others ring where they are kept.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

sealed class EventNotice
{
    public string Id = "", Text = "";
    public long At, Over;                                                            // Over: from then on it makes no sense any more

    static List<EventNotice> all = new List<EventNotice>();
    static DateTime read;
    static HashSet<string> known;                                                    // of the last time; null: the helper has just started

    // The ones of all events there are; null: cannot be told now. Reads the file only if it changed
    // late: new since the last time, and long over: somebody made an event for tomorrow with "a week before"
    public static List<EventNotice> All(long now, out HashSet<string> late)
    {
        late = new HashSet<string>();
        string file = Calendar.File_;
        if (!File.Exists(file)) { read = default(DateTime); return all = new List<EventNotice>(); }
        var changed = File.GetLastWriteTimeUtc(file);
        if (changed == read) return all;
        object o;
        try { o = Json.ReadFile(file); } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
        var list = new List<EventNotice>();
        var team = Team.Load();
        foreach (var a in Json.List(Json.Get(o, "accounts")).Where(a => Json.Bool(Json.Get(a, "own"), false)))
            foreach (var e in Json.List(Json.Get(a, "events")))
            {
                string who = Json.Get(e, "who") as string;                                // that of a colleague is not ours to be told of
                if (who != null && who != Team.Company && (team == null || team.Me == null || team.Me.Login != who)) continue;
                var before = Json.List(Json.Get(e, "n"));
                DateTime start, end;
                if (before == null || !Time(Json.Get(e, "s"), out start) || !Time(Json.Get(e, "e"), out end)) continue;
                bool day = Json.Bool(Json.Get(e, "d"), false);
                foreach (var b in before)
                {
                    var at = start.AddMinutes(-Json.Num(b, 0));
                    string title = Json.Get(e, "t") as string ?? "", when = (at.Date == start.Date ? "" : start.ToString("ddd") + " " + start.ToString("d")) + (day ? "" : " " + start.ToString("t"));
                    list.Add(new EventNotice { Id = Name(Json.Get(e, "h") + "|" + Json.Get(e, "s") + "|" + Json.Num(b, 0).ToString(CultureInfo.InvariantCulture)), At = TaskSync.Ms(at), Over = TaskSync.Ms(end > start ? end : start.AddMinutes(30)),
                        Text = (title == "" ? Lang.X("No title") : title) + (when.Trim() == "" ? "" : ": " + when.Trim()) });
                }
            }
        if (known != null) foreach (var n in list.Where(n => n.At < now - 20 * 60000 && !known.Contains(n.Id))) late.Add(n.Id);
        known = new HashSet<string>(list.Select(n => n.Id));
        read = changed;
        return all = list;
    }

    static bool Time(object s, out DateTime t) { return DateTime.TryParseExact(s as string ?? "", CalendarEdit.Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out t); }

    // the same one gets the same name each time
    static string Name(string s) { using (var h = SHA256.Create()) return string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes(s)).Take(16).Select(b => b.ToString("x2"))); }
}
