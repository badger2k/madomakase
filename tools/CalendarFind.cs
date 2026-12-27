// CalendarFind: events of all calendars that calendar.json does not have, as it only holds the months around today (Calendar.cs).
// The widget (MadoCalendar.qml) writes calendar-find.json and runs --calendar find:
//   { "id": 1, "words": "dentist", "from": "", "to": "" }              all years: a series gives one event, the next one or else the last one
//   { "id": 2, "words": "", "from": "2028-03-01", "to": "2028-04-01" } all events of a month or a year that somebody turned to
// and gets calendar-found.json: { "id", "error", "more": there were too many, "events": as in calendar.json }. The widget keeps them in its memory and
// empties the file. What is searched for is not sent anywhere: the server gives all events of the calendar, and they are compared here.
// Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

public static class CalendarFind
{
    public static string AskFile { get { return CalendarEdit.Beside("calendar-find.json"); } }
    public static string FoundFile { get { return CalendarEdit.Beside("calendar-found.json"); } }
    const string DayName = "yyyy-MM-dd";
    const int Most = 200, MostDays = 400;

    public sealed class Result { public List<object> Events = new List<object>(); public bool More; public string Error = ""; }

    public static int Command()
    {
        Dictionary<string, object> ask;
        try { ask = Json.ReadFile(AskFile); } catch { return 2; }
        finally { try { File.Delete(AskFile); } catch { } }
        Func<string, string> at = k => Json.Get(ask, k) as string ?? "";
        Result r;
        DateTime from, to;
        if (at("words").Trim() != "") r = All(at("words"));
        else if (Day(at("from"), out from) && Day(at("to"), out to) && to > from && (to - from).TotalDays <= MostDays) r = Between(from, to);
        else return 2;
        Json.WriteFile(FoundFile, new Dictionary<string, object> { { "id", Json.Get(ask, "id") }, { "error", r.Error }, { "more", r.More }, { "events", r.Events } });
        return r.Error == "" ? 0 : 1;
    }
    static bool Day(string s, out DateTime d) { return DateTime.TryParseExact(s, DayName, CultureInfo.InvariantCulture, DateTimeStyles.None, out d); }

    public static Result Between(DateTime from, DateTime to) { return Read(from, to, null); }

    // the next ones first, then those of before, the newest first
    public static Result All(string words)
    {
        var w = Fold(words).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var r = Read(new DateTime(1970, 1, 2), DateTime.Today.AddYears(10), (title, place) => { string t = Fold(title + " " + place); return w.All(x => t.Contains(x)); });
        string now = DateTime.Now.ToString(CalendarEdit.Stamp, CultureInfo.InvariantCulture);
        Func<object, string> start = e => (string)Json.Get(e, "s"), series = e => Json.Get(e, "r") as string ?? "";
        Func<object, bool> over = e => string.CompareOrdinal((string)Json.Get(e, "e"), now) < 0;
        var one = r.Events.Where(e => series(e) == "").Concat(r.Events.Where(e => series(e) != "").GroupBy(e => (string)Json.Get(e, "k") + "|" + series(e))
            .Select(g => g.Where(e => !over(e)).OrderBy(start, StringComparer.Ordinal).FirstOrDefault() ?? g.OrderByDescending(start, StringComparer.Ordinal).First())).ToList();
        var all = one.Where(e => !over(e)).OrderBy(start, StringComparer.Ordinal).Concat(one.Where(over).OrderByDescending(start, StringComparer.Ordinal)).ToList();
        r.More = all.Count > Most;
        r.Events = all.Take(Most).ToList();
        return r;
    }

    // small letters without accents: "Cafe" finds it with an accent, too. The widget does the same (fold)
    public static string Fold(string s)
    {
        var b = new StringBuilder();
        foreach (char c in (s ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD)) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c);
        return b.ToString();
    }

    static Result Read(DateTime from, DateTime to, Func<string, string, bool> want)
    {
        var r = new Result();
        var all = Calendar.All(HelperSettings.Load());
        string mine = all.Where(x => x.Mine).Select(x => x.Url).FirstOrDefault();
        foreach (var x in all)
            try { r.Events.AddRange(Json.List(Json.Get(Calendar.Read(x, from, to, mine, want), "events")).Select(e => { if (x.Mine) Json.Obj(e)["own"] = true; return e; })); }
            catch (Exception e)
            {
                if (!(e is WebException) && !(e is InvalidOperationException)) ErrorLog.Add("calendar, search", e);
                r.Error += (r.Error == "" ? "" : "\n") + x.Name + ": " + Lang.X(Calendar.Explain(e));
            }
        return r;
    }
}
