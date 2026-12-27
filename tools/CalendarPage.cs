// CalendarPage: Settings > Calendar: the calendars whose events are shown when the time or date on the bar is clicked
// (Calendar.cs), and at the bottom the list of tasks that is the same on other devices (TaskSync.cs). Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

sealed class CalendarPage : Page
{
    public CalendarPage() : base("calendar", "Calendar", "Your events, with a click on the time or the date on the bar. They are only read.") { }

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
        if (all.Count > 0) Body.Space(8);
        New();
        Body.Space(8);
        Tasks(all);
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
    }

    void Show(Calendar.Account x, List<Calendar.Account> all, object read)
    {
        string error = Json.Get(read, "error") as string ?? "";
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

    // ---------------------------------------------------------------- a new one
    void New()
    {
        Body.Add(new Heading("Add a calendar", "madomakase asks the server only when you open the calendar on the bar"), 0);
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

    // ---------------------------------------------------------------- the tasks
    Service taskService = Services[0];
    string taskUrl = "", taskUser = "", taskSecret = "";
    TaskSync.Connection found;                                                         // an account with several lists: which one?
    List<Calendar.Cal> lists;
    const string TasksRow = "Tasks on other devices";

    void Tasks(List<Calendar.Account> calendars)
    {
        Body.Add(new Heading("Your tasks on other devices", "The same list on all your PCs and a phone, over a CalDAV server"), 0);
        var c = TaskSync.Load(HelperSettings.Load());
        if (c != null) { Connected(c); return; }
        if (lists != null)
        {
            Body.Add(new Row(TasksRow, "This account has several lists. Which one?"), 0);
            foreach (var each in lists)
            {
                var one = each;
                var take = new Btn("Use this one", false) { Enabled = !busy };
                take.Pressed += delegate { Work(() => Take(found, one, taskSecret), TasksDone); };
                Body.Add(new Row(one.Name, null, take), 0);
            }
            var back = new Btn("Cancel", false);
            back.Pressed += delegate { lists = null; Render(); };
            Body.Add(new ButtonBar(back), 12);
            return;
        }
        foreach (var each in calendars.Where(a => a.Kind != "ics" && !a.Url.Contains("icloud.com")))
        {
            var x = each;
            var use = new Btn("Use it", false) { Enabled = !busy };
            use.Pressed += delegate { Work(() => { string word = Calendar.Secret(x.Id); if (word == null) throw new InvalidOperationException("The password is missing: connect it again"); taskSecret = word; Find(x.Name, x.Url, x.User); }, null); };
            Body.Add(new Row(x.Name, "The account of your calendar, for the tasks, too", use), 0);
        }
        // iCloud, Google and Outlook do not give their tasks to others
        var which = new Picker(Theme.Px(260)) { Options = Services.Where(s => !s.Ics && s.Id != "icloud").Select(s => new Option { Id = s.Id, Name = Lang.X(s.Name), Hint = "" }).ToList(), Value = taskService.Id };
        which.Changed += id => { taskService = Services.First(s => s.Id == id); taskUrl = ""; Render(); };
        Body.Add(new Row(TasksRow, taskService.Help, which), 0);
        if (taskService.Url == null) Field("Address", null, taskUrl, 460, false, taskService.Hint, t => taskUrl = t);
        Field("User name", null, taskUser, 260, false, null, t => taskUser = t);
        Field("Password", "Kept in Windows Credential Manager, not in a file", taskSecret, 260, true, null, t => taskSecret = t);
        var go = new Btn(busy ? "Connecting..." : "Connect", true) { Width = Theme.Px(150), Enabled = !busy };
        go.Pressed += delegate
        {
            if (busy) return;
            if (taskUser.Trim() == "" || taskSecret == "" || taskService.Url == null && taskUrl.Trim() == "") { Fail("Fill in all fields"); return; }
            string url;
            try { url = Calendar.Address(taskService.Url ?? taskUrl).AbsoluteUri; } catch (Exception e) { Fail(e.Message); return; }
            Work(() => Find(taskService.Id == "caldav" ? new Uri(url).Host : taskService.Name, url, taskUser.Trim()), null);
        };
        Body.Add(new ButtonBar(go), 12);
        Body.Add(new Note("On an Android phone the free app Tasks.org shows and changes the same list: add the same account there", 1), 0);
    }

    const string TasksDone = "Connected: the tasks are the same on both sides now";

    // several lists: the page asks which one
    void Find(string name, string url, string user)
    {
        found = new TaskSync.Connection { Name = name, Url = url, User = user };
        var all = TaskSync.Lists(url, user, taskSecret);
        if (all.Count == 0) throw new InvalidOperationException("This account has no list for tasks");
        if (all.Count == 1) Take(found, all[0], taskSecret); else lists = all;
    }

    void Take(TaskSync.Connection c, Calendar.Cal list, string word)
    {
        c.List = list.Id; c.Called = list.Name;
        TaskSync.Connect(c, word);
        lists = null; taskSecret = taskUrl = taskUser = "";
        Tell();
        string error = Run("--remind sync") == 0 ? "" : Json.Get(State(), "error") as string ?? "";
        if (error != "") throw new InvalidOperationException(error);
    }

    // how it went the last time
    static object State() { try { return Json.Get(Json.ReadFile(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "reminders.json")), "sync"); } catch { return null; } }

    static int Run(string args)
    {
        using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Sys.HelperDir, "MadomakaseHelper.exe"), args) { UseShellExecute = false, CreateNoWindow = true })) return p.WaitForExit(120000) ? p.ExitCode : 1;
    }

    // the running helper and the widget have to know that there is a server, or none any more
    static void Tell()
    {
        Json.WriteFile(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "reminders-ask.json"), new Dictionary<string, object> { { "asks", new List<object> { new Dictionary<string, object> { { "do", "sync" } } } } });
        Run("--remind do");
    }

    void Connected(TaskSync.Connection c)
    {
        object state = State();
        string error = Json.Get(state, "error") as string ?? "";
        double at = Json.Num(Json.Get(state, "at"), 0);
        var sync = new Btn(busy ? "At work..." : "Sync now", false) { Enabled = !busy };
        sync.Pressed += delegate { Work(() => { if (Run("--remind sync") != 0) throw new InvalidOperationException(Json.Get(State(), "error") as string ?? ""); }, "The tasks are the same on both sides now"); };
        var leave = new Btn(sure == TaskSync.Id ? "Really?" : "Disconnect", false) { Enabled = !busy, Danger = sure == TaskSync.Id };
        leave.Pressed += delegate
        {
            if (sure != TaskSync.Id) { sure = TaskSync.Id; Render(); return; }
            sure = null;
            Work(() => { TaskSync.Disconnect(); Tell(); }, "Disconnected. The tasks stay, here and on the server");
        };
        Body.Add(new Row(TasksRow, error != "" ? error : at > 0 ? string.Format(Lang.X("The same since {0}"), TaskSync.Local((long)at).ToString("g")) : "Not read yet", sync, leave), 0);
        Body.Add(new Row(c.Called == "" ? "List of tasks" : c.Called, c.Name + ", " + c.User), 0);
        if (!Ai.Off) ForAi(c);
        Body.Add(new Note("It happens a few seconds after a change, when you open the widget, and every 15 minutes. If two devices change the same thing, the later change counts", 2), 0);
    }

    // Who does the tasks for the AI on the list "AI" there: nobody (they stay on each PC), this PC, or another one
    void ForAi(TaskSync.Connection c)
    {
        var who = new Tiles(Theme.Px(540), new[] { "Stay on this PC", "This PC does them", "Another PC does them" }) { Index = Array.IndexOf(TaskSync.Modes, c.Ai), Enabled = !busy };
        who.Changed += i => Work(() =>
        {
            TaskSync.SetAi(TaskSync.Modes[i]);
            Tell();
            if (Run("--remind sync") != 0) throw new InvalidOperationException(Json.Get(State(), "error") as string ?? "");
        }, i == 0 ? "Saved. What is on the server stays there" : "Saved. On your other devices the list is called AI");
        Body.Add(new Row("Tasks for the AI", c.Ai == "" ? "With a list of their own you can write one on your phone, too, and read the answer everywhere" : c.Ai == "here" ? "What you write into the list AI on another device starts here, within about a minute" : "What you send to the AI here is done by the other PC", who), 0);
        if (c.Ai == "here") Body.Add(new Note("Only one PC should do them: one that is always on. The answer stands in the notes of the task. Whoever can write to this list can ask your AI something, so for tasks from other devices it can only search the web: no files, no commands, and at most 10 of them in an hour", 3), 0);
        if (c.Ai == "there") Body.Add(new Note("There the AI can only search the web for them: no files, no commands. The answer comes back into the Tasks widget", 1), 0);
    }

    // on a thread of its own: a server can take its time. done: null: nothing to say, or a list was connected
    void Work(Action what, string done)
    {
        busy = true;
        Render();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = null;
            try { what(); } catch (Exception e) { error = Calendar.Explain(e); }
            if (done == null && lists == null) done = TasksDone;
            try { BeginInvoke((Action)delegate { busy = false; Render(); if (error != null) Fail(error); else if (done != null) Say(done); }); } catch { }
        });
    }
}
