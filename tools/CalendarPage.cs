// CalendarPage: Settings > Calendar: the calendars whose events are shown when the time or date on the bar is clicked
// (Calendar.cs). Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

sealed class CalendarPage : Page
{
    public CalendarPage() : base("calendar", "Calendar", "Your events and tasks, with a click on the time or the date on the bar.") { }

    // Url: null: the user types it; Ics: an address without a password
    sealed class Service { public string Id, Name, Url, Hint, Help; public bool Ics; }
    static readonly Service[] Services =
    {
        new Service { Id = "nextcloud", Name = "Nextcloud", Hint = "e.g. cloud.example.com/remote.php/dav", Help = "Make an app password: Nextcloud > Settings > Security" },
        new Service { Id = "icloud", Name = "iCloud", Url = "https://caldav.icloud.com", Help = "Your Apple account's address, and an app-specific password from account.apple.com" },
        new Service { Id = "fastmail", Name = "Fastmail", Url = "https://caldav.fastmail.com", Help = "An app password: Fastmail > Settings > Privacy & Security" },
        new Service { Id = "mailbox", Name = "mailbox.org", Url = "https://dav.mailbox.org", Help = "Your address and password, or an app password" },
        new Service { Id = "caldav", Name = "Another CalDAV server", Hint = "e.g. caldav.example.com", Help = "The address your provider names for CalDAV. Use an app password where there is one" },
        new Service { Id = "google", Name = "Google", Ics = true, Hint = "https://calendar.google.com/calendar/ical/...", Help = "Google Calendar > Settings > your calendar > Secret address in iCal format" },
        new Service { Id = "outlook", Name = "Outlook", Ics = true, Hint = "https://outlook.live.com/owa/calendar/...", Help = "Outlook on the web > Settings > Calendar > Shared calendars > Publish a calendar: the ICS link" },
        new Service { Id = "ics", Name = "An .ics address", Ics = true, Hint = "https://", Help = "Any calendar with an address of its own, e.g. Proton (Share with anyone) or holidays" },
    };

    Service service = Services[0];
    string name = "", url = "", user = "", secret = "";
    string sure;
    bool busy;

    protected override void Build() { Render(); }

    void Render()
    {
        Body.SuspendLayout();
        Body.Clear();
        var all = Calendar.All(HelperSettings.Load());
        Dictionary<string, object> read = null;
        try { read = Json.ReadFile(Calendar.File_); } catch { }
        foreach (var each in all) Show(each, all, Json.List(Json.Get(read, "accounts")).FirstOrDefault(o => Json.Get(o, "id") as string == each.Id));
        if (!all.Any(a => a.Mine)) Own("Without any service on the internet: one of your PCs keeps it for the others and for your phone. Settings > Tasks Sync shows how");
        Body.Space(8);
        New();
        Body.Add(new Heading("Tasks", null), 0);
        var tasks = new Toggle { Checked = Calendar.TasksToo };
        tasks.Changed += on =>
        {
            try { Calendar.TasksToo = on; BarConfig.Write(); Say("Saved"); } catch (Exception e) { Fail(e.Message); }
        };
        Body.Add(new Row("Tasks in the calendar", "The tasks with a time on their days, to tick off there. Only while the Tasks widget is on the bar", tasks), 0);
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
    }

    void Show(Calendar.Account x, List<Calendar.Account> all, object read)
    {
        string error = Json.Get(read, "error") as string ?? "";
        if (x.Mine) { Own(error != "" ? error : read == null ? "Not read yet" : "On your server, for all your devices. Click the time or the date on the bar to write events"); return; }
        Body.Add(new Heading(x.Name, x.Kind == "ics" ? null : x.User + ", " + x.Url), 0);
        var remove = new Btn(sure == x.Id ? "Really?" : "Remove", false) { Width = Theme.Px(110) };
        remove.Pressed += delegate
        {
            if (sure != x.Id) { sure = x.Id; Render(); return; }
            sure = null;
            all.Remove(x);
            Work(() => { Calendar.Save(all); Calendar.Forget(x.Id); Calendar.Sync(true); BarConfig.Write(); }, "Removed, with its password. Nothing changes on the server");
        };
        int count = Json.List(Json.Get(read, "events")).Count;
        Body.Add(new Row("Connection", error != "" ? error : read == null ? "Not read yet" : string.Format(Lang.X("{0} events, last month up to in half a year"), count), remove), 0);
        if (x.Kind == "ics") return;
        foreach (var o in Json.List(Json.Get(read, "calendars")))
        {
            string id = Json.Get(o, "id") as string;
            if (id == null) continue;
            var t = new Toggle { Checked = !x.Off.Contains(id) };
            t.Changed += on =>
            {
                if (on) x.Off.Remove(id); else if (!x.Off.Contains(id)) x.Off.Add(id);
                try { Calendar.Save(all); } catch (Exception e) { Fail(e.Message); return; }
                Work(() => Calendar.Sync(true), "Saved");
            };
            Body.Add(new Row(Json.Get(o, "name") as string ?? id, null, t), 0);
        }
    }

    // the one on the server of Settings > Tasks Sync: everything about it is there
    void Own(string hint)
    {
        var open = new Btn("Open", false) { Width = Theme.Px(110) };
        open.Pressed += delegate { var m = FindForm() as MainForm; if (m != null) m.Go("tasksync", null); };
        Body.Add(new Heading("A calendar of your own", null), 0);
        Body.Add(new Row("Your calendar", hint, open), 0);
    }

    // ---------------------------------------------------------------- a new one
    void New()
    {
        Body.Add(new Heading("Add a calendar", "It is only read. madomakase asks the server only when you open the calendar or the tasks on the bar"), 0);
        var which = new Picker(Theme.Px(260)) { Options = Services.Select(s => new Option { Id = s.Id, Name = Lang.X(s.Name), Hint = "" }).ToList(), Value = service.Id };
        which.Changed += id => { service = Services.First(s => s.Id == id); url = ""; Render(); };
        Body.Add(new Row("From", service.Help, which), 0);
        if (service.Url == null) Field("Address", service.Ics ? "Whoever has it can read the calendar. It is kept like a password" : null, url, 460, service.Ics, service.Hint, t => url = t);
        if (service.Ics) Field("Name", null, name, 260, false, Lang.X("Calendar"), t => name = t);
        else
        {
            Field("User name", null, user, 260, false, null, t => user = t);
            Field("Password", "Kept in Windows Credential Manager, not in a file", secret, 260, true, null, t => secret = t);
        }
        var go = new Btn(busy ? "Connecting..." : "Connect", true) { Width = Theme.Px(150), Enabled = !busy };
        go.Pressed += Connect;
        Body.Add(new ButtonBar(go), 12);
    }

    void Field(string label, string hint, string value, int width, bool hidden, string cue, Action<string> changed)
    {
        var box = new Input(Theme.Px(width), hidden) { Text = value };
        box.Box.MaxLength = 1000;                                          // Credential Manager takes 2560 bytes
        if (cue != null) Cue.Set(box.Box, cue);
        box.Box.TextChanged += delegate { changed(box.Text); };
        Body.Add(new Row(label, hint, box), 0);
    }

    void Connect()
    {
        if (busy) return;
        var x = new Calendar.Account { Id = Guid.NewGuid().ToString("N").Substring(0, 10), Kind = service.Ics ? "ics" : "caldav", Name = service.Ics ? (name.Trim() == "" ? Lang.X("Calendar") : name.Trim()) : Lang.X(service.Name) };
        string word = service.Ics ? url.Trim() : secret;
        if (service.Ics ? word == "" : user.Trim() == "" || word == "" || service.Url == null && url.Trim() == "") { Fail("Fill in all fields"); return; }
        if (!service.Ics)
        {
            x.User = user.Trim();
            try { x.Url = Calendar.Address(service.Url ?? url).AbsoluteUri; if (service.Id == "caldav") x.Name = new Uri(x.Url).Host; } catch (Exception e) { Fail(e.Message); return; }
        }
        Work(() =>
        {
            if (Calendar.Try(x, word).Count == 0) throw new InvalidOperationException("This account has no calendars");
            Calendar.Keep(x.Id, x.User, word);
            var all = Calendar.All(HelperSettings.Load());
            all.Add(x);
            try { Calendar.Save(all); } catch { Calendar.Forget(x.Id); throw; }
            Calendar.Sync(true);
            BarConfig.Write();                                                         // the bar's clock with events
            secret = url = name = user = "";
        }, "Connected: click the time or the date on the bar");
    }

    // on a thread of its own: a server can take its time.
    void Work(Action what, string done)
    {
        busy = true;
        Render();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = null;
            try { what(); } catch (Exception e) { error = Calendar.Explain(e); }
            try { BeginInvoke((Action)delegate { busy = false; Render(); if (error != null) Fail(error); else if (done != null) Say(done); }); } catch { }
        });
    }
}
