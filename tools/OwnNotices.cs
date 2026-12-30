// OwnNotices: madomakase's own notifications for the list on the bar, in "Just features and bar" (JustBar.cs). There Windows shows its
// notifications itself, and the bell on the bar has only ours: an answer of the AI, a task that is due, an event, a file that came, a new
// version. MadoNotifications.qml shows the popup and the list; it looks for "news" in notifications.json (Notices.Publish), and reads the
// list only when that has changed.
//
//   MadomakaseHelper.exe --notifications open <id>    what a click does: the popup or the page it is about; and it is gone from the list
//   MadomakaseHelper.exe --notifications drop <id>    away with it
//   MadomakaseHelper.exe --notifications clear [kind]
//
// own-notices.json in the helper's folder: the last 30, a week at most. They can say what a task is called: the file stays on this PC, is
// in no backup, and goes with the list. Written by several processes (an answer of the AI comes from one of its own), so with a mutex.
// Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

public static class OwnNotices
{
    const int Most = 30;
    const long Week = 7L * 24 * 3600 * 1000;
    // kind -> the name above it; what a click opens is in Open
    static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        { { "ai", "AI" }, { "tasks", "Tasks" }, { "timer", "Timer" }, { "calendar", "Calendar" }, { "localsend", "LocalSend" }, { "updates", "Madomakase Updates" }, { "feedback", "Feedback" } };

    static string FilePath { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "own-notices.json"); } }
    static long Now { get { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; } }

    static List<object> Read() { try { return Json.List(Json.Get(Json.ReadFile(FilePath), "items")); } catch { return new List<object>(); } }

    static void Change(Func<List<object>, List<object>> what)
    {
        using (var one = new Mutex(false, @"Local\MadomakaseHelper.OwnNotices"))
        {
            bool mine = false;
            try { try { mine = one.WaitOne(3000); } catch (AbandonedMutexException) { mine = true; }
                Json.WriteFile(FilePath, new Dictionary<string, object> { { "items", what(Read()) } }); }
            finally { if (mine) one.ReleaseMutex(); }
        }
        Notices.Publish(null);
    }

    // the widget reads the list again when this is another one
    public static string State { get { try { return File.GetLastWriteTimeUtc(FilePath).Ticks.ToString(); } catch { return ""; } } }

    // False: it has to be said in another way. shown: only for the list, as a popup of its own is there already (Tasks)
    public static bool Add(string kind, string title, string text, bool shown)
    {
        if (!HelperSettings.JustBar || !Notices.Bell() || !GlazeIpc.Running("yasb")) return false;
        try
        {
            Change(list =>
            {
                long now = Now;
                list.RemoveAll(o => now - Json.Num(Json.Get(o, "time"), 0) > Week);
                // the number has to be a new one, also for two in the same millisecond
                long id = Math.Max(now, list.Count == 0 ? 0 : (long)list.Max(o => Json.Num(Json.Get(o, "id"), 0)) + 1);
                list.Insert(0, new Dictionary<string, object> { { "id", id }, { "appId", kind }, { "appName", Names[kind] }, { "title", Cut(title, 120) }, { "body", Cut(text, 400) }, { "time", now }, { "shown", shown } });
                return list.Take(Most).ToList();
            });
            return true;
        }
        catch { return false; }
    }
    static string Cut(string s, int most) { s = (s ?? "").Trim(); return s.Length > most ? s.Substring(0, most - 3) + "..." : s; }

    public static int Command(string[] a)
    {
        if (a[0] == "clear" && a.Length <= 2) { Change(list => a.Length == 1 ? new List<object>() : list.Where(o => Json.Get(o, "appId") as string != a[1]).ToList()); return 0; }
        long id;
        if (a.Length != 2 || !long.TryParse(a[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out id)) return 2;
        string kind = null;
        Change(list =>
        {
            var o = list.FirstOrDefault(x => (long)Json.Num(Json.Get(x, "id"), 0) == id);
            kind = Json.Get(o, "appId") as string;
            list.Remove(o);
            return list;
        });
        if (a[0] == "open" && kind != null) Open(kind);
        return 0;
    }

    // Only one of these, never something that stands in the file
    static void Open(string kind)
    {
        string dir = Path.GetDirectoryName(HelperSettings.FilePath);
        bool page = kind == "updates" || kind == "feedback";
        string what = kind == "ai" ? "--ai popup" : kind == "tasks" ? "--remind popup" : kind == "timer" ? "--timer popup" : kind == "calendar" ? "--calendar popup" : kind == "localsend" ? "--localsend folder" : page ? "--page " + kind : null;
        if (what == null) return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(dir, page ? "MadomakaseSettings.exe" : "MadomakaseHelper.exe"), what) { UseShellExecute = false }).Dispose();
    }
}
