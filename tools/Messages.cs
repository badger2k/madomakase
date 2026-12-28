// Messages: what the bar's Messages widget (MadoMessages.qml) needs done: the contacts, and opening a chat in WhatsApp, Signal or
// Telegram. New messages do not come through here: the widget reads them from Windows' notifications and keeps them nowhere.
//
//   MadomakaseHelper.exe --messages state     messages.json next to settings.json: which programs are here, and the contacts
//   MadomakaseHelper.exe --messages do        what messages-ask.json says; names, numbers and texts are private and
//                                             do not go onto a command line. The file is deleted as soon as it is read:
//                                             { "do": "open", "app", "to", "text" }   the chat, with the text waiting in it
//                                             { "do": "open", "app" }                 the program
//                                             { "do": "save", "app", "to", "name" }   a contact, or another name for it
//                                             { "do": "remove", "app", "to" }
//   MadomakaseHelper.exe --messages popup     opens or closes the widget's popup, for a shortcut (Ctrl+Shift+F16, see Launcher.cs)
//
// The contacts are messages-book.json, on this PC only. Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

static class Messages
{
    sealed class Contact { public string App = "", To = "", Name = ""; }

    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    static string StateFile { get { return Path.Combine(Folder, "messages.json"); } }
    static string BookFile { get { return Path.Combine(Folder, "messages-book.json"); } }
    static string AskFile { get { return Path.Combine(Folder, "messages-ask.json"); } }

    public static int Command(string[] a)
    {
        if (a.Length != 1) return 2;
        if (a[0] == "state") { State(); return 0; }
        if (a[0] == "popup") return Popup();
        return a[0] == "do" ? Do() : 2;
    }

    static int Do()
    {
        Dictionary<string, object> ask;
        try { ask = Json.ReadFile(AskFile); } catch { return 2; }
        finally { try { File.Delete(AskFile); } catch { } }
        Func<string, string> at = k => Json.Get(ask, k) as string ?? "";
        var app = Messengers.Find(at("app"));
        if (app == null) return 2;
        if (at("do") == "open" && at("to") == "") return Open(app, app.Id == "whatsapp" ? "whatsapp://" : app.Id == "signal" ? "sgnl://" : "tg://");
        string to = Messengers.Clean(app.Id, at("to"));
        if (to == null) { LayoutToast.Tell("Not a number", "With the country code, such as +49; for Telegram also @name"); return 2; }
        switch (at("do"))
        {
            case "open": return Open(app, Messengers.Link(app, to, at("text")));
            case "save":
                string name = new string(at("name").Where(c => !char.IsControl(c)).Take(80).ToArray()).Trim();
                if (name == "") return 2;
                return Change(b => { var c = b.FirstOrDefault(x => x.App == app.Id && x.To == to); if (c == null) b.Add(c = new Contact { App = app.Id, To = to }); c.Name = name; });
            case "remove": return Change(b => b.RemoveAll(x => x.App == app.Id && x.To == to));
        }
        return 2;
    }

    static int Open(Messengers.App app, string link)
    {
        if (!Messengers.Here(app)) { LayoutToast.Tell(app.Name + " is not installed", "Settings > Software and Tools"); return 1; }
        if (link.Length > Messengers.Longest) { LayoutToast.Tell("The text is too long for a link", app.Name); return 1; }
        try { using (Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })) return 0; }
        // not the message of the exception: it can hold the link
        catch (Exception e) { LayoutToast.Tell(app.Name + " did not start", e.GetType().Name); return 1; }
    }

    static int Popup()
    {
        bool there = false;
        try
        {
            var l = Json.ReadFile(HelperSettings.LayoutFile);
            there = new[] { "left", "center", "right" }.Any(s => Json.List(Json.Get(l, s)).Contains("messages")) && !Json.List(Json.Get(l, "hidden")).Contains("messages");
        }
        catch { }
        if (!there) { LayoutToast.Tell("The Messages widget is off", "On: Settings > Bar"); return 1; }
        WinKeyMask.Press(0x11, 0x10, 0x7F);
        return 0;
    }

    // ---------------------------------------------------------------- the contacts
    static List<Contact> Book()
    {
        if (!File.Exists(BookFile)) return new List<Contact>();
        return Json.List(Json.Get(Json.ReadFile(BookFile), "contacts"))
            .Select(o => new Contact { App = Json.Get(o, "app") as string ?? "", To = Json.Get(o, "to") as string ?? "", Name = Json.Get(o, "name") as string ?? "" })
            .Where(c => Messengers.Find(c.App) != null && Messengers.Clean(c.App, c.To) == c.To).ToList();
    }

    // one at a time: each click is a process of its own. A book that cannot be read is left alone, not written anew.
    static int Change(Action<List<Contact>> what)
    {
        using (var one = new Mutex(false, @"Local\MadomakaseHelper.Messages"))
        {
            bool mine = false;
            try
            {
                try { mine = one.WaitOne(5000); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) return 1;
                var book = Book();
                what(book);
                Json.WriteFile(BookFile, new Dictionary<string, object> { { "contacts", Rows(book) } });
            }
            catch (Exception e) { LayoutToast.Tell("Contacts: not saved", e.Message); return 1; }
            finally { if (mine) one.ReleaseMutex(); }
        }
        State();
        return 0;
    }

    static List<object> Rows(IEnumerable<Contact> list)
    {
        return list.Select(c => (object)new Dictionary<string, object> { { "app", c.App }, { "to", c.To }, { "name", c.Name } }).ToList();
    }

    static void State()
    {
        var book = new List<Contact>();
        try { book = Book(); } catch { }
        var here = Messengers.All.Where(a => Messengers.Here(a)).ToList();
        Json.WriteFile(StateFile, new Dictionary<string, object>
        {
            { "apps", here.Select(a => (object)a.Id).ToList() },
            { "quiet", here.Where(a => Messengers.Quiet(a) != "").ToDictionary(a => a.Id, a => (object)Messengers.Quiet(a)) },
            { "nobody", Notices.Mode(HelperSettings.Load()) == "off" },
            { "contacts", Rows(book.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)) },
        });
    }
}
