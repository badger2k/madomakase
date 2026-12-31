// Unfinished (class MadoServer): is what belongs to Madomakase Server there on this PC? That is a program of its own, in development and not public yet. So its
// parts are off and not to be seen, until somebody types "mado server on" ("server": true in settings.json; Ai.WithServer). Off:
// - the AI widget is answered by this PC (Ai.Server), and the row My server is gone. The connection stays in the settings (AiServer.cs).
// - there is no team (Team.cs): its calendars, tasks and contacts are only on the server then, and come back with it.
// - the working hours are those of Settings > Calendar, not the server's (Calendar.Work).
// Its window, to manage the server, is a program of its own: Settings > System and "mado server open" start it.
// - its network folders are no drives here (Drives.cs).
// - the user's phones cannot be let in anew (Phones.cs), as the app for them is not public either.
// One's own calendar, tasks and contacts go on as with any other CalDAV server. The switch: SyncPage.WithServer.
// Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

public static class MadoServer
{
    public const string Row = "Madomakase Server (in development)", Manage = "Manage the server", Missing = "Madomakase Server is not installed on this PC";
    // page|label of what is only there with it
    static readonly string[] rows = { "ai|My server", "ai|Rules of the server", "ai|Files of the AI", "ai|Phones", "ai|Add a phone", "ai|Without the camera", "sync|Team", "sync|Drives of the server", "system|" + Row, "system|" + Manage };

    public static bool On { get { return Ai.HasServer(HelperSettings.Load()); } }
    public static bool HasRow(string page, string label) { return !rows.Contains(page + "|" + label) || On; }

    // only from there: nobody without administrator rights can put another program into that folder
    static string Window { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Madomakase Server", "MadomakaseServer.exe"); } }
    public static bool Installed { get { return File.Exists(Window); } }
    public static void Open()
    {
        if (!Installed) throw new InvalidOperationException(Missing);
        try { using (Process.Start(new ProcessStartInfo(Window) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Window) })) { } }
        catch (System.ComponentModel.Win32Exception e) { throw new InvalidOperationException(e.Message, e); }
    }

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
