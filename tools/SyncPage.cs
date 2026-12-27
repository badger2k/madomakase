// SyncPage: Settings > Tasks Sync: the list of tasks of the bar's widget on other devices, too (TaskSync.cs). At the top the connection, who does
// the tasks for the AI, a calendar of your own there (CalendarEdit.cs) and the daily copy (CalendarBackup.cs), below a guide for each kind of device: this PC as the server (TaskServer.cs), another PC, or a phone. All three in
// view, and each of them says only what is still to do. Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

sealed class SyncPage : Page
{
    public SyncPage() : base("tasksync", "Tasks Sync", "The same tasks, and a calendar of your own, on all your PCs and on your phone.") { }

    // Url: null: the user types it
    sealed class Service { public string Id, Name, Url, Hint, Help; }
    static readonly Service[] Services =
    {
        new Service { Id = "nextcloud", Name = "Nextcloud", Hint = "e.g. cloud.example.com/remote.php/dav", Help = "Make an app password: Nextcloud > Settings > Security" },
        new Service { Id = "fastmail", Name = "Fastmail", Url = "https://caldav.fastmail.com", Help = "An app password: Fastmail > Settings > Privacy & Security" },
        new Service { Id = "mailbox", Name = "mailbox.org", Url = "https://dav.mailbox.org", Help = "Your mailbox.org address and password" },
        new Service { Id = "caldav", Name = "Another server (CalDAV)", Hint = "e.g. 192.168.1.10:5232", Help = "Radicale, Baikal, Zimbra ... over https" },
    };

    const string Connection = "Connection", Done = "Connected: the tasks are the same on both sides now";
    Service service = Services[0];
    string url = "", user = "", secret = "", code = "", sure, strange;
    TaskSync.Connection found;                                                         // on its way: which list, or is it the right server?
    List<Calendar.Cal> lists;
    bool busy, shown;
    string doing = "";
    int way = -1, address;                                                             // which guide; which of this PC's addresses

    // what this PC is like; looked up beside the page, as the network can take its time
    sealed class Net { public List<string> Addresses = new List<string>(); public bool Public, Answers; public string Server = "", Newest = ""; }
    Net net;

    protected override void Build() { Render(); Look(); }
    public override void Shown() { if (net != null) Look(); }
    public override void Hidden() { if (shown || sure != null) { shown = false; sure = null; Render(); } }

    void Look()
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            var n = Read();
            try { BeginInvoke((Action)delegate { net = n; if (!busy) Render(); }); } catch (InvalidOperationException) { }
        });
    }
    static Net Read()
    {
        var n = new Net();
        try { n.Addresses = TaskServer.Addresses(); n.Public = TaskServer.Public(); n.Answers = TaskServer.Answers; n.Server = TaskServer.Installed; n.Newest = TaskServer.Version; }
        catch (Exception e) { ErrorLog.Add("tasks sync", e); }
        return n;
    }

    void Render()
    {
        Body.SuspendLayout();
        Body.Clear();
        Body.Add(new Heading("Only at home or over a VPN", null), 0);
        Body.Add(new Note("Use a server of your own only in your home network or over a VPN, such as WireGuard or Tailscale. Never open its port to the internet in your router: then anybody could try to get in.", 2) { Colour = Theme.Bright }, 0);
        var c = TaskSync.Load(HelperSettings.Load());
        if (strange != null) Compare();
        else if (lists != null) Choose();
        else
        {
            if (c != null) Connected(c);
            Body.Add(new Heading("Setup guide", c == null ? "One device keeps the list, the others connect to it. What do you want to set up?" : "Set up one more device"), 0);
            string[] names = { "This PC as the server (host)", "Another PC (client)", "A phone (mobile)" };
            string[] what =
            {
                "It keeps the list for your other devices, without any service on the internet. Best on a PC that is always on",
                c == null ? "This PC connects to the one that is the server, or to a service such as Nextcloud" : "It gets a code from this PC, and is connected",
                "Android, with the free app Tasks.org",
            };
            for (int i = 0; i < 3; i++)
            {
                int n = i;
                var one = new Choice(names[i], what[i]) { Chosen = way == i };
                one.Pressed += delegate { way = way == n ? -1 : n; shown = false; sure = null; Render(); };
                Body.Add(one, i == 2 ? 6 : 0);
            }
            if (way == 0) Host(c); else if (way == 1) Client(c); else if (way == 2) Phone(c);
        }
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
    }

    Btn Button(string text, bool main, Action pressed) { var b = new Btn(text, main) { Enabled = !busy }; b.Pressed += pressed; return b; }
    // pressed twice for what is hard to undo
    Btn Twice(string text, string id, Action pressed)
    {
        var b = new Btn(sure == id ? "Really?" : text, false) { Enabled = !busy, Danger = sure == id };
        b.Pressed += delegate { if (sure != id) { sure = id; Render(); return; } sure = null; pressed(); };
        return b;
    }

    void Field(string label, string hint, string value, int width, bool hidden, string cue, Action<string> changed)
    {
        var box = new Input(Theme.Px(width), hidden) { Text = value };
        box.Box.MaxLength = 4000;
        if (cue != null) Cue.Set(box.Box, cue);
        box.Box.TextChanged += delegate { changed(box.Text); };
        Body.Add(new Row(label, hint, box), 0);
    }

    // ---------------------------------------------------------------- what is connected
    // the server is on this PC: ours, or one that the user put there
    bool Here(TaskSync.Connection c) { string h = new Uri(c.Url).Host; return h == "localhost" || h == "127.0.0.1" || net != null && net.Addresses.Contains(h); }
    bool Ours(TaskSync.Connection c) { return net != null && net.Server != "" && c.Url == TaskServer.Here; }

    void Connected(TaskSync.Connection c)
    {
        object state = State();
        string error = Json.Get(state, "error") as string ?? "";
        double at = Json.Num(Json.Get(state, "at"), 0);
        Body.Add(new Heading(Connection, null), 0);
        var sync = Button(busy ? "At work..." : "Sync now", false, () => Work("", SyncNow, "The tasks are the same on both sides now"));
        var leave = Twice("Disconnect", "leave", () => Work("", () => { Leave(); }, "Disconnected. The tasks stay, here and on the server"));
        Body.Add(new Row("Tasks on other devices", error != "" ? error : at > 0 ? string.Format(Lang.X("The same since {0}"), TaskSync.Local((long)at).ToString("g")) : "Not read yet", sync, leave), 0);
        Body.Add(new Row(c.Called == "" ? "List of tasks" : c.Called, (Here(c) ? Lang.X("This PC") : c.Name) + ", " + c.User), 0);
        if (!Ai.Off) ForAi(c);
        Body.Add(new Note("It happens a few seconds after a change, when you open the widget, and every 15 minutes. If two devices change the same thing, the later change counts", 2), 0);
        ForCalendar(c);
    }

    // Who does the tasks for the AI on the list "AI" there: nobody (they stay on each PC), this PC, or another one
    void ForAi(TaskSync.Connection c)
    {
        var who = new Tiles(Theme.Px(540), new[] { "Stay on this PC", "This PC does them", "Another PC does them" }) { Index = Array.IndexOf(TaskSync.Modes, c.Ai), Enabled = !busy };
        who.Changed += i => Work("", () => { TaskSync.SetAi(TaskSync.Modes[i]); Tell(); SyncNow(); }, i == 0 ? "Saved. What is on the server stays there" : "Saved. On your other devices the list is called AI");
        Body.Add(new Row("Tasks for the AI", c.Ai == "" ? "With a list of their own you can write one on your phone, too, and read the answer everywhere" : c.Ai == "here" ? "What you write into the list AI on another device starts here, within about a minute" : "What you send to the AI here is done by the other PC", who), 0);
        if (c.Ai == "there") Body.Add(new Note("The other PC decides what the AI may do for them: only search the web, unless files and commands are allowed there. The answer comes back into the Tasks widget", 2), 0);
        if (c.Ai != "here") return;

        bool safe = AiSandbox.Used(AiSandbox.Load(HelperSettings.Load()));
        var files = new Toggle { Checked = c.Files, Enabled = !busy && (safe || c.Files) };
        files.Changed += on =>
        {
            if (on) { sure = "files"; Render(); return; }
            sure = null;
            Work("", () => { TaskSync.SetFiles(false); Tell(); }, "Saved. Tasks from other devices only get the web");
        };
        Body.Add(new Row("Files and commands for tasks from other devices", !safe ? "Only in the sandbox of the AI, and that is off: Settings > AI. Until then they only get the web" :
            c.Files ? "They may do what Settings > AI allows in the sandbox: its folders, and commands if they are on there" : "Off: for them the AI can only search the web", files), 0);
        if (sure == "files")
        {
            Body.Add(new Note("Whoever gets into your list of tasks, for example with a lost phone, can then let your AI read, change and delete files in the folders of the sandbox, and run commands in it. The rest of this PC stays closed.", 2) { Colour = Theme.Red }, 0);
            Body.Add(new ButtonBar(Button("Allow it", false, () => { sure = null; Work("", () => { TaskSync.SetFiles(true); Tell(); }, "Saved. Tasks from other devices may do what Settings > AI allows"); }), Button("Cancel", false, () => { sure = null; Render(); })), 6);
        }
        Body.Add(new Note("Only one PC should do them: one that is always on. The answer stands in the notes of the task. Whoever can write to this list can ask your AI something, so it starts at most 10 of them in an hour", 2), 0);
    }

    // ---------------------------------------------------------------- the calendar there, and the copies
    void ForCalendar(TaskSync.Connection c)
    {
        var cal = new Toggle { Checked = c.Cal != "", Enabled = !busy };
        cal.Changed += on => Work("", () => { TaskSync.SetCalendar(on); Calendar.Sync(true); BarConfig.Write(); }, on ? "The calendar is ready: click the time or the date on the bar" : "Off on this PC. The calendar stays on the server");
        Body.Add(new Row("Calendar on this server", c.Cal == "" ? "Your own appointments on all your devices, without a service on the internet" : "Click the time or the date on the bar to see and write events. It sends no invitations", cal), 0);
        if (c.Cal != "")
        {
            Body.Add(new Row("Events from another calendar", "An .ics file, or the .zip that Google Calendar gives in its settings under Export. Guests are left out, so nobody gets an invitation", Button("Import...", false, Import)), 0);
            if (busy && doing != "" && taking) Body.Add(new Note(doing, 1) { Colour = Theme.Accent }, 0);
        }

        string folder = CalendarBackup.Folder, day, error;
        CalendarBackup.State(out day, out error);
        var copy = new Toggle { Checked = folder != "", Enabled = !busy };
        copy.Changed += on => { if (on) Copies(CalendarBackup.Usual); else Work("", () => CalendarBackup.SetFolder(""), "Off. The copies that are there stay"); };
        Body.Add(new Row("Daily copy", folder == "" ? "The tasks and the calendar as files in a folder of this PC, the last 14 days" : error != "" ? error : day == "" ? "None yet" : string.Format(Lang.X("The last one is of {0}"), Day(day)), copy), 0);
        if (folder == "") return;
        var box = new Input(Theme.Px(320), false) { Text = folder, Enabled = !busy };
        Action keep = () => { if (box.Text.Trim() != CalendarBackup.Folder && box.Text.Trim() != "") Copies(box.Text); };
        box.Box.Leave += delegate { keep(); };
        Body.Add(new Row("Folder for the copies", null, box, Button("Choose", false, () =>
        {
            using (var d = new FolderBrowserDialog { SelectedPath = folder, Description = Lang.X("Where do the copies go?") }) if (d.ShowDialog(FindForm()) == DialogResult.OK) { box.Text = d.SelectedPath; keep(); }
        })), 0);
        Body.Add(new Note("Whoever can open this folder can read them. To bring events or tasks back, import such a file: what is still there is not changed", 2), 0);
    }

    static string Day(string day) { DateTime d; return DateTime.TryParseExact(day, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out d) ? d.ToString("d") : day; }

    void Copies(string folder)
    {
        Work("", () => { CalendarBackup.SetFolder(folder); CalendarBackup.Now(CalendarBackup.Folder); }, "The first copy is made. From now on once a day");
    }

    bool taking;
    void Import()
    {
        string file;
        using (var d = new OpenFileDialog { Filter = Lang.X("Calendars") + "|*.ics;*.zip" }) { if (d.ShowDialog(FindForm()) != DialogResult.OK) return; file = d.FileName; }
        taking = true;
        Work(Lang.X("Reading the file..."), () =>
        {
            try
            {
                var r = CalendarBackup.Import(file, (n, all) => Tell(string.Format(Lang.X("{0} of {1}"), n, all)));
                Calendar.Sync(true);
                report = Told(r);
            }
            finally { taking = false; }
        }, null);
    }
    public static string Told(CalendarBackup.Result r)
    {
        return string.Format(Lang.X("{0} added"), r.Added) + (r.There > 0 ? ", " + string.Format(Lang.X("{0} were there already"), r.There) : "") + (r.Failed > 0 ? ", " + string.Format(Lang.X("{0} not taken by the server"), r.Failed) : "");
    }
    string report;

    // ---------------------------------------------------------------- guide: this PC is the server
    void Host(TaskSync.Connection c)
    {
        if (net == null) { Body.Add(new Note("Looking...", 1), 6); return; }
        if (net.Server != "") { Server(c); return; }
        if (c != null)
        {
            Body.Add(new Note(Here(c) ? "The server runs on this PC already. You put it there yourself, so madomakase leaves it as it is. Go on with another PC or a phone." :
                "This PC is connected to a server already. To make it the server itself, disconnect it above first; the tasks stay.", 2), 6);
            return;
        }
        Body.Add(new Row("1. A PC that is on", "Your other devices only reach the list while this PC runs. They keep their own copy and catch up later"), 0);
        Network("2. The network");
        if (net.Answers) Body.Add(new Row("3. The server", "Another program uses port 5232 on this PC, so a server may be here already", Button("Connect to it", false, () => { way = 1; service = Services.Last(); url = "127.0.0.1:" + TaskServer.Port; Render(); })), 0);
        else Body.Add(new Row("3. The server", string.Format(Lang.X("Radicale, free and open source, about {0} MB from python.org and pypi.org. Windows asks for admin rights once"), 15), Button(busy ? "At work..." : "Install", true, Install)), 0);
        if (busy && doing != "") Body.Add(new Note(doing, 1) { Colour = Theme.Accent }, 0);
        Body.Add(new Note("It starts with Windows, in an account with few rights that does not see your files. The firewall lets in only your home network and a VPN, on port 5232, encrypted and with a password. Remove takes all of it away again, and so does the uninstaller.", 3), 0);
    }

    void Network(string label)
    {
        if (net.Public) Body.Add(new Row(label, "Windows calls this network public, so its firewall keeps your other devices out. At home choose Private network there", Button("Open", false, () => Process.Start("ms-settings:network-status"))), 0);
        else Body.Add(new Row(label, net.Addresses.Count == 0 ? "This PC is in no network" : string.Format(Lang.X("Your other devices find this PC at {0}. Let your router always give it the same address"), string.Join(" " + Lang.X("or") + " ", net.Addresses)), new Control[0]), 0);
    }

    void Install()
    {
        Work("", () =>
        {
            string word = TaskServer.Install(true, Tell);
            Join(word);
        }, "The server is ready, and this PC is connected. Go on with your other devices", true);
    }

    // this PC to the server on it
    void Join(string word)
    {
        string cert = TaskServer.Certificate;
        if (cert == "") throw new InvalidOperationException("The server could not be set up");
        secret = word;
        Find(new Uri(TaskServer.Here).Host, TaskServer.Here, TaskServer.User, cert);
    }

    void Server(TaskSync.Connection c)
    {
        var buttons = new List<Control>();
        if (!net.Answers) buttons.Add(Button("Start again", true, () => Work("", TaskServer.Restart, "The server runs again")));
        if (net.Newest != "" && net.Newest != net.Server) buttons.Add(Button("Update", true, () => Work("", () => TaskServer.Install(false, Tell), "The server is up to date", true)));
        buttons.Add(Twice("Remove", "remove", () => Work("", () =>
        {
            // events are only there: once more a copy, or nothing goes
            if (c != null && Ours(c) && c.Cal != "" && !CalendarBackup.Keep()) throw new InvalidOperationException("The calendar could not be copied first, so nothing was removed. Start the server again, or switch the calendar off");
            TaskServer.Remove();
            if (c != null && Ours(c)) Leave();
        }, c != null && Ours(c) && c.Cal != "" ? string.Format(Lang.X("The server is gone. A last copy of the calendar is in {0}"), CalendarBackup.Folder != "" ? CalendarBackup.Folder : CalendarBackup.Usual) : "The server is gone, with its lists. Every device keeps its tasks", true)));
        Body.Add(new Row("The server", net.Answers ? "Runs on this PC and starts with Windows. Its lists and the calendar go when you remove it" : "It does not answer", buttons.ToArray()), 0);
        if (busy && doing != "") Body.Add(new Note(doing, 1) { Colour = Theme.Accent }, 0);
        Network("The network");
        if (c == null) Body.Add(new Row("This PC", "Not connected to its own server. It gets a new password for that, which your other devices need, too", Button("Connect", true, () => Work("", () => Join(TaskServer.ChangePassword()), Done, true))), 0);
        else if (Ours(c)) Body.Add(new Row("Password", "A new one, if somebody knows it who should not, or a phone was lost. Your other devices need it, too", Twice("New password", "password", () => Work("", () =>
        {
            Calendar.Keep(TaskSync.Id, c.User, TaskServer.ChangePassword());
            SyncNow();
        }, "The password is new. Connect your other devices with it"))), 0);
    }

    static void Leave()
    {
        bool cal = Calendar.All(HelperSettings.Load()).Any(a => a.Mine);
        TaskSync.Disconnect();
        Tell();
        if (cal) { Calendar.Sync(true); BarConfig.Write(); }
    }

    // ---------------------------------------------------------------- guide: another PC
    void Client(TaskSync.Connection c)
    {
        if (c != null)
        {
            Body.Add(new Row("1. On the other PC", "Install madomakase there and open Settings > Tasks Sync > Another PC (client)"), 0);
            if (Private(c)) Body.Add(new Row("2. The way to this server", "At home it works right away. On the road only while the VPN is on, on the PC that you take along"), 0);
            Address(c);
            Body.Add(new Row("The code", "Paste it there. It has the password in it: whoever has it can read and change your tasks and the calendar", Button("Copy the code", true, () => Work("", () => ready = TaskSync.Code(With(c), Reach(c), Word()), null))), 0);
            Body.Add(new Note("Then choose who does the tasks for the AI, on both PCs: one of them does, the other does not.", 1), 0);
            return;
        }
        Field("1. The code", "From the other PC: Settings > Tasks Sync > Another PC (client) > Copy the code", code, 380, true, null, t => code = t);
        Body.Add(new ButtonBar(Button(busy ? "Connecting..." : "Connect", true, () =>
        {
            string word;
            var x = TaskSync.FromCode(code, out word);
            if (x == null) { Fail("That is no code from madomakase"); return; }
            secret = word;
            withCal = x.WithCal;
            Work("", () => Find(x.Name, x.Url, x.User, x.Cert), null);
        })), 6);

        Body.Add(new Heading("Or without a code", "A service such as Nextcloud, or another server that knows CalDAV"), 0);
        // iCloud, Google and Outlook do not give their tasks to others
        foreach (var each in Calendar.All(HelperSettings.Load()).Where(a => a.Kind != "ics" && !a.Url.Contains("icloud.com")))
        {
            var x = each;
            Body.Add(new Row(x.Name, "The account of your calendar, for the tasks, too", Button("Use it", false, () => Work("", () => { string word = Calendar.Secret(x.Id); if (word == null) throw new InvalidOperationException("The password is missing: connect it again"); secret = word; Find(x.Name, x.Url, x.User, ""); }, null))), 0);
        }
        var which = new Picker(Theme.Px(260)) { Options = Services.Select(s => new Option { Id = s.Id, Name = Lang.X(s.Name), Hint = "" }).ToList(), Value = service.Id };
        which.Changed += id => { service = Services.First(s => s.Id == id); url = ""; Render(); };
        Body.Add(new Row("Server", service.Help, which), 0);
        if (service.Url == null) Field("Address", null, url, 460, false, service.Hint, t => url = t);
        Field("User name", null, user, 260, false, null, t => user = t);
        Field("Password", "Kept in Windows Credential Manager, not in a file", secret, 260, true, null, t => secret = t);
        Body.Add(new ButtonBar(Button(busy ? "Connecting..." : "Connect", true, () =>
        {
            if (user.Trim() == "" || secret == "" || service.Url == null && url.Trim() == "") { Fail("Fill in all fields"); return; }
            string to;
            try { to = Calendar.Address(service.Url ?? url).AbsoluteUri; } catch (Exception e) { Fail(e.Message); return; }
            Work("", () => Find(service.Id == "caldav" ? new Uri(to).Host : service.Name, to, user.Trim(), ""), null);
        })), 12);
    }

    // ---------------------------------------------------------------- guide: a phone
    void Phone(TaskSync.Connection c)
    {
        if (c == null)
        {
            Body.Add(new Note("First connect this PC: as the server, or as a client. Then this page has the address, name and password for the phone.", 2), 6);
            return;
        }
        int n = 1;
        if (Private(c)) Body.Add(new Row(n++ + ". " + Lang.X("The VPN"), "At home it works right away. On the road the phone needs your VPN, for example WireGuard or Tailscale"), 0);
        Body.Add(new Row(n++ + ". " + Lang.X(c.Cal == "" ? "The app" : "The app for the tasks"), "Tasks.org, open source. From F-Droid all of it is free; from Google Play it may want a subscription for this", Button("Open its page", false, () => Process.Start("https://tasks.org"))), 0);
        if (c.Cal != "") Body.Add(new Row(n++ + ". " + Lang.X("The app for the calendar"), "DAVx5, open source: free from F-Droid, a small price on Google Play. It puts the events into the calendar app that the phone has", Button("Open its page", false, () => Process.Start("https://www.davx5.com"))), 0);
        Body.Add(new Row(n++ + ". " + Lang.X("The account"), c.Cal == "" ? "In the app: Settings > Add account > CalDAV, with what is written below" : "In Tasks.org: Settings > Add account > CalDAV. In DAVx5: Add account, with base URL and user name. Both take what is written below"), 0);
        Address(c);
        string to = Reach(c);
        Body.Add(new Row("Address", to, Button("Copy", false, () => Copy(to, "Copied"))), 0);
        Body.Add(new Row("User name", c.User), 0);
        string word = shown ? Calendar.Secret(TaskSync.Id) : null;
        Body.Add(new Row("Password", shown ? word ?? "The password is missing: connect it again" : "Whoever has it can read and change your tasks and the calendar", Button(shown ? "Hide" : "Show", false, () => { shown = !shown; Render(); })), 0);
        if (Private(c))
        {
            string hash = c.Cert != "" ? c.Cert : seen;
            if (hash == "" && !busy && !asked) { asked = true; ThreadPool.QueueUserWorkItem(delegate { string h = Calendar.Look(c.Url); try { BeginInvoke((Action)delegate { seen = h; if (!busy) Render(); }); } catch (InvalidOperationException) { } }); }
            if (hash != "")
            {
                Body.Add(new Row(n++ + ". " + Lang.X("The certificate"), "The app asks whether it can trust the server. Say yes only if it shows this fingerprint (SHA-256):"), 0);
                Body.Add(new Note(Pairs(hash), 2), 0);
            }
        }
        Body.Add(new Row(n + ". " + Lang.X("The lists"), c.Ai == "" ? string.Format(Lang.X("Your tasks are in the list {0}"), c.Called == "" ? "Tasks" : c.Called) : "Write into the list AI what your AI should do. The answer comes into the notes of the task"), 0);
        if (c.Cal != "") Body.Add(new Row(++n + ". " + Lang.X("The calendar"), string.Format(Lang.X("In DAVx5 open the account, then CalDAV, and tick {0}. A reminder before each event is an option there, too: Default reminder"), CalName())), 0);
        Body.Add(new Note("The app looks for news about once an hour. Pull the list down to have it at once.", 1), 0);
    }

    // as it is called on the server
    static string CalName()
    {
        try { foreach (var a in Json.List(Json.Get(Json.ReadFile(Calendar.File_), "accounts"))) if (Json.Bool(Json.Get(a, "own"), false)) foreach (var x in Json.List(Json.Get(a, "calendars"))) return Json.Get(x, "name") as string ?? Lang.X("Calendar"); } catch { }
        return Lang.X("Calendar");
    }

    bool withCal;                                                                      // the code said that there is a calendar, too
    string seen = "", ready;
    bool asked;

    // ---------------------------------------------------------------- what other devices need
    static string Word() { string w = Calendar.Secret(TaskSync.Id); if (w == null) throw new InvalidOperationException("The password is missing: connect it again"); return w; }
    static string Pairs(string hash) { return Regex.Replace(hash.ToUpperInvariant(), "(..)(?=.)", "$1:"); }
    static bool Private(TaskSync.Connection c) { return TaskServer.AtHome(new Uri(c.Url).Host); }

    // this PC has several: which one do the other devices use? The one of the VPN is only there with Tailscale
    void Address(TaskSync.Connection c)
    {
        if (net == null || !Here(c) || net.Addresses.Count < 2) return;
        string now = new Uri(c.Url).Host;
        if (address < 0 || address >= net.Addresses.Count) address = 0;
        var which = new Tiles(Theme.Px(420), net.Addresses.ToArray()) { Index = address };
        which.Changed += i => { address = i; Render(); };
        Body.Add(new Row("This PC's address", "The one that your other devices reach, also over the VPN", which), 0);
    }

    // as others reach it: 127.0.0.1 is only for this PC
    string Reach(TaskSync.Connection c)
    {
        var u = new Uri(c.Url);
        if (net == null || !Here(c) || net.Addresses.Count == 0) return c.Url;
        return new UriBuilder(u) { Host = net.Addresses[Math.Max(0, Math.Min(address, net.Addresses.Count - 1))] }.Uri.AbsoluteUri;
    }

    // the certificate of a server at home goes along; that of a service is known to Windows, and changes
    static TaskSync.Connection With(TaskSync.Connection c) { return new TaskSync.Connection { User = c.User, Cert = c.Cert != "" ? c.Cert : Private(c) ? Calendar.Look(c.Url) : "" }; }

    // not into the history of the clipboard, nor to other PCs
    static void Copy(string text, string said)
    {
        var d = new DataObject();
        d.SetData(DataFormats.UnicodeText, text);
        foreach (string no in new[] { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory", "CanUploadToCloudClipboard" }) d.SetData(no, new MemoryStream(new byte[4]));
        try { Clipboard.SetDataObject(d, true); Say(said); } catch (System.Runtime.InteropServices.ExternalException) { Fail("The clipboard is in use. Try again"); }
    }

    // ---------------------------------------------------------------- connecting
    void Compare()
    {
        Body.Add(new Heading("Is this your server?", null), 0);
        Body.Add(new Note("Windows does not know its certificate, as usual for a server at home. Compare this fingerprint (SHA-256) with the one on the server; on a PC with madomakase it is in Settings > Tasks Sync > A phone. If it is another one, somebody may be in between: cancel.", 3), 6);
        Body.Add(new Note(Pairs(strange), 2) { Colour = Theme.Accent }, 6);
        string hash = strange;
        Body.Add(new ButtonBar(Button("It is the same", true, () => { strange = null; Work("", () => Find(found.Name, found.Url, found.User, hash), null); }), Button("Cancel", false, () => { strange = null; secret = ""; Render(); })), 6);
    }

    void Choose()
    {
        Body.Add(new Heading("This account has several lists. Which one?", null), 0);
        foreach (var each in lists)
        {
            var one = each;
            Body.Add(new Row(one.Name, null, Button("Use this one", false, () => Work("", () => Take(found, one), Done))), 0);
        }
        Body.Add(new ButtonBar(Button("Cancel", false, () => { lists = null; secret = ""; Render(); })), 12);
    }

    // several lists, or a server that Windows does not know: the page asks. cert: the only one to trust there, "": those Windows trusts
    void Find(string name, string to, string who, string cert)
    {
        found = new TaskSync.Connection { Name = name, Url = to, User = who, Cert = cert };
        Calendar.Trust(to, cert);
        List<Calendar.Cal> all;
        try { all = TaskSync.Lists(to, who, secret); }
        catch (WebException e)
        {
            if (e.Status != WebExceptionStatus.TrustFailure || !TaskServer.AtHome(new Uri(to).Host) || Calendar.Seen(to) == "") throw;
            if (cert != "") throw new InvalidOperationException("The server has another certificate than the one in the code. Nothing was sent to it");
            strange = Calendar.Seen(to);
            return;
        }
        if (all.Count == 0) throw new InvalidOperationException("This account has no list for tasks");
        if (all.Count == 1) Take(found, all[0]); else lists = all;
    }

    void Take(TaskSync.Connection c, Calendar.Cal list)
    {
        c.List = list.Id; c.Called = list.Name;
        TaskSync.Connect(c, secret);
        lists = null; secret = url = user = code = "";
        Tell();
        SyncNow();
        if (withCal) { withCal = false; TaskSync.SetCalendar(true); Calendar.Sync(true); BarConfig.Write(); }
    }

    // how it went the last time
    static object State() { try { return Json.Get(Json.ReadFile(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "reminders.json")), "sync"); } catch { return null; } }

    static int Run(string args)
    {
        using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Sys.HelperDir, "MadomakaseHelper.exe"), args) { UseShellExecute = false, CreateNoWindow = true })) return p.WaitForExit(120000) ? p.ExitCode : 1;
    }
    static void SyncNow() { if (Run("--remind sync") != 0) { string e = Json.Get(State(), "error") as string ?? ""; if (e != "") throw new InvalidOperationException(e); } }

    // the running helper and the widget have to know that there is a server, or none any more
    static void Tell()
    {
        Json.WriteFile(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "reminders-ask.json"), new Dictionary<string, object> { { "asks", new List<object> { new Dictionary<string, object> { { "do", "sync" } } } } });
        Run("--remind do");
    }
    // how far the server is
    void Tell(string text) { try { BeginInvoke((Action)delegate { doing = text; Render(); }); } catch (InvalidOperationException) { } }

    // on a thread of its own: a server can take its time. done: null: nothing to say, or a list was connected. look: the server is another one now
    void Work(string start, Action what, string done, bool look = false)
    {
        if (busy) return;
        busy = true; doing = start; ready = report = null;
        Render();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = null;
            try { what(); } catch (Exception e) { error = Calendar.Explain(e); }
            var n = look || error != null ? Read() : null;
            try
            {
                BeginInvoke((Action)delegate
                {
                    busy = false; doing = "";
                    if (n != null) net = n;
                    Render();
                    if (error != null) Fail(error);
                    else if (ready != null) { string r = ready; ready = null; Copy(r, "Copied. Paste it on the other PC"); }
                    else if (report != null) { Say(report); report = null; }
                    else if (done != null) Say(done);
                    else if (lists == null && strange == null) Say(Done);
                });
            }
            catch (InvalidOperationException) { }
        });
    }
}
