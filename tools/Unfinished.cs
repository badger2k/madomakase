// Unfinished (class MadoServer): is what belongs to Madomakase Server there on this PC? That is a program of its own, in development and not public yet. So its
// parts are off and not to be seen, until somebody types "mado server on" ("server": true in settings.json; Ai.WithServer). Off:
// - the AI widget is answered by this PC (Ai.Server), and the row My server is gone. The connection stays in the settings (AiServer.cs).
// - there is no team (Team.cs): its calendars, tasks and contacts are only on the server then, and come back with it.
// - the working hours are those of Settings > Calendar, not the server's (Calendar.Work).
// One's own calendar, tasks and contacts go on as with any other CalDAV server. The switch: SyncPage.WithServer.
// Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public static class MadoServer
{
    public const string Row = "Madomakase Server (in development)";
    // page|label of what is only there with it
    static readonly string[] rows = { "ai|My server", "ai|Rules of the server", "ai|Files of the AI", "sync|Team", "system|" + Row };

    public static bool On { get { return Ai.HasServer(HelperSettings.Load()); } }
    public static bool HasRow(string page, string label) { return !rows.Contains(page + "|" + label) || On; }

    // A PC that was connected before there was this switch goes on as it was. Only as long as nobody has switched
    public static void Settle()
    {
        try
        {
            var s = HelperSettings.Load();
            if (s.ContainsKey(Ai.WithServer) || !Connected(s)) return;
            s[Ai.WithServer] = true;
            HelperSettings.Save(s);
        }
        catch (Exception e) { if (!(e is IOException) && !(e is UnauthorizedAccessException) && !(e is InvalidOperationException)) throw; }
    }
    // the AI, a team, or what only that server writes into a calendar: working hours, and what the colours mean
    static bool Connected(Dictionary<string, object> s) { return AiServer.Load(s) != null || File.Exists(Team.File_) || TaskSync.Load(s) != null && (Calendar.SaidWork != "" || Calendar.Meanings().Count > 0); }
}
