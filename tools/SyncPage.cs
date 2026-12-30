// SyncPage: Settings > Sync Devices: everything that is connected, and how to connect more; what the bar shows of it is on CalendarPage.cs.
// From top to bottom: what is the same on all devices (tasks, a calendar of your own; TaskSync.cs, CalendarEdit.cs), calendars of the
// internet that are only read (Calendar.cs), the guides, tasks for the AI, the server if this PC is one (TaskServer.cs), and copies (CalendarBackup.cs).
// A guide for each kind: this PC as the server, this or another PC, a phone, a calendar of the internet. All in view, and each says only what
// is still to do. Part of MadomakaseSettings. C# 5, ASCII only.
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
    public SyncPage() : base("sync", "Sync Devices", "Your tasks and your calendar on all your PCs and on your phone.") { }

    // Url: null: the user types it. Lists: it gives tasks, too. Ics: an address without a password, only to read
    sealed class Service { public string Id, Name, Url, Hint, Help; public bool Lists, Ics; }
    static readonly Service[] Services =
    {
        new Service { Id = "nextcloud", Name = "Nextcloud", Hint = "e.g. cloud.example.com/remote.php/dav", Help = "Make an app password: Nextcloud > Settings > Security", Lists = true },
        new Service { Id = "icloud", Name = "iCloud", Url = "https://caldav.icloud.com", Help = "Your Apple account's address, and an app-specific password from account.apple.com" },
        new Service { Id = "google", Name = "Google", Ics = true, Hint = "https://calendar.google.com/calendar/ical/...", Help = "Google Calendar > Settings > your calendar > Secret address in iCal format" },
        new Service { Id = "outlook", Name = "Outlook", Ics = true, Hint = "https://outlook.live.com/owa/calendar/...", Help = "Outlook on the web > Settings > Calendar > Shared calendars > Publish a calendar: the ICS link" },
        new Service { Id = "fastmail", Name = "Fastmail", Url = "https://caldav.fastmail.com", Help = "An app password: Fastmail > Settings > Privacy & Security", Lists = true },
        new Service { Id = "mailbox", Name = "mailbox.org", Url = "https://dav.mailbox.org", Help = "Your address and password, or an app password", Lists = true },
        new Service { Id = "caldav", Name = "Another server (CalDAV)", Hint = "e.g. 192.168.1.10:5232", Help = "Radicale, Baikal, Zimbra ... over https", Lists = true },
        new Service { Id = "ics", Name = "An .ics address", Ics = true, Hint = "https://", Help = "Any calendar with an address of its own, e.g. Proton (Share with anyone) or holidays" },
    };

    const string Done = "Connected: the tasks are the same on both sides now";
    Service service = Services[0];
    string url = "", user = "", secret = "", code = "", name = "", sure, strange;
    TaskSync.Connection found;                                                         // on its way: which list, or is it the right server?
    List<Calendar.Cal> lists;
    bool busy, shown, top;
    string doing = "";
    string way = "";                                                                   // which guide: host, client, phone, web
    int address;                                                                       // which of this PC's addresses
    bool withNew = true;                                                               // a new server gets a calendar, too
    public static string Start;                                                        // the guide that another page wants to be open

    // what this PC is like; looked up beside the page, as the network can take its time
    sealed class Net { public List<string> Addresses = new List<string>(); public bool Public, Answers; public string Server = "", Newest = ""; }
    Net net;

    protected override void Build() { Render(); Look(); }
    public override void Shown() { if (Start != null) { Open(Start); Start = null; } if (net != null) Look(); }
    public override void Hidden() { if (shown || sure != null || qr != "") { shown = false; sure = null; qr = ""; Render(); } }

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
        var s = HelperSettings.Load();
        var c = TaskSync.Load(s);
        if (strange != null) Compare();
        else if (lists != null) Choose();
        else
        {
            var web = Calendar.All(s).Where(a => !a.Mine).ToList();
            bool server = net != null && net.Server != "";
            if (c != null) Connected(c); else if (server) Server(c);                   // not connected to its own server: that first
            if (web.Count > 0) Internet(web);
            Guides(c);
            if (c != null && !Ai.Off) ForAi(c);
            if (c != null && server) Server(c);
            Copies(c);
        }
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
    }

    void Open(string which) { way = which; shown = false; sure = null; qr = ""; url = secret = code = name = ""; service = Offered().First(); Render(); }
    IEnumerable<Service> Offered() { return way == "web" ? Services : Services.Where(x => x.Lists); }

    Choice card;                                                                       // the guide that is open
    void Guides(TaskSync.Connection c)
    {
        card = null;
        Body.Add(new Heading("Set up a device or a calendar", c == null ? "One device is the server, the others connect to it. Start with the server. What do you want to set up?" : "One more device or calendar"), 0);
        Body.Add(new Note("Use a server of your own only in your home network or over a VPN, such as WireGuard or Tailscale. Never open its port to the internet in your router: then anybody could try to get in.", 2) { Colour = Theme.Bright }, 0);
        // once it is connected, or has a server, that is above
        if (c == null && (net == null || net.Server == "")) Guide("host", "This PC is the server", "It keeps tasks and calendar for your other devices. Best on a PC that is always on", () => Host());
        if (c == null) Guide("client", "Connect this PC", "To the PC that is the server, with a code from there, or to a service such as Nextcloud", () => Client());
        else Guide("client", "Connect another PC", "It gets a code from this PC, and is connected", () => Another(c));
        Guide("phone", "Connect a phone", "Android, with free apps for the tasks and the calendar", () => Phone(c));
        Guide("web", "Show a calendar of the internet", "Google, iCloud, Outlook, Nextcloud, holidays ... Its events are on the bar of this PC, only to read", Web);
    }
    void Guide(string id, string name, string what, Action show)
    {
        var one = new Choice(name, what) { Chosen = way == id };
        one.Pressed += delegate { Open(way == id ? "" : id); BeginInvoke((Action)(() => { if (card != null) Body.ScrollTo(card.Top - Theme.Px(8), true); })); };      // once the page has its place again
        Body.Add(one, way == id ? 6 : 0);
        if (way != id) return;
        card = one;
        show();
        Body.Space(14);
    }

    // the network folders of the server (Drives.cs): which there are, the server says
    void Shown_()
    {
        bool on = Drives.On;
        var all = on ? Drives.All : new List<Drives.Drive>();
        string wrong = on ? Drives.Error : "";
        var t = new Toggle { Checked = on, Enabled = !busy };
        t.Changed += yes => Work("", () => Drives.Switch(yes), yes ? "The folders that the server has for this PC are drives now" : "The drives are gone. The files stay on the server");
        Body.Add(new Row("Drives of the server", !on ? "The folders that the server has for this PC, in Explorer. Encrypted" : wrong != "" ? wrong : all.Count == 0 ? "The server has no folders for this PC. An administrator can switch them on" : "Connected when you sign in, and whenever the server can be reached",
            Button("Look again", false, () => Work("", () => Drives.Look(true), "")), t), 0);
        foreach (var one in all)
        {
            var d = one;
            var letter = new Picker(Theme.Px(80)) { Options = Drives.Free(d.Kind).Select(l => new Option { Id = l, Name = l + ":" }).ToList(), Value = d.Letter, Enabled = !busy };
            letter.Changed += l => Work("", () => Drives.Move(d.Kind, l), "The drive has another letter now");
            var open = Button("Open", false, () => Process.Start(Trusted.Explorer, d.Letter + ":\\").Dispose());
            open.Enabled = open.Enabled && d.On;
            Body.Add(new Row(Drives.Label(d.Kind), d.Why != "" ? d.Why : d.Kind == "private" ? "Only for you, the same on all your PCs" : d.Kind == "ai" ? "What the AI on the server makes and works with" : "For everybody in the team who may use it", open, letter), 0);
        }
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
        Body.Add(new Heading("The same on all your devices", null), 0);
        var sync = Button(busy ? "At work..." : "Sync now", false, () => Work("", SyncNow, "The tasks are the same on both sides now"));
        var leave = Twice("Disconnect", "leave", () => Work("", () => { Leave(); }, "Disconnected. The tasks stay, here and on the server"));
        Body.Add(new Row("Server", (Here(c) ? Lang.X("This PC") : c.Name) + ". " + (error != "" ? Lang.X(error) : at > 0 ? string.Format(Lang.X("The same since {0}"), TaskSync.Local((long)at).ToString("g")) : Lang.X("Not read yet")), sync, leave), 0);
        Body.Add(new Row("Tasks", string.Format(Lang.X("Those of the Tasks widget. On the server the list is called {0}"), c.Called == "" ? "Tasks" : c.Called)), 0);
        var team = Team.Load();
        if (team != null) Body.Add(new Row("Team", string.Format(Lang.X("With {0}. In the widgets that is \"With others\". What is under \"Just for me\" only you see"), string.Join(", ", team.People.Where(p => !p.Me).Select(p => p.Name).DefaultIfEmpty("-")))), 0);
        if (Drives.Can) Shown_();
        var cal = new Toggle { Checked = c.Cal != "", Enabled = !busy };
        cal.Changed += on => Work("", () => { TaskSync.SetCalendar(on); Calendar.Sync(true); BarConfig.Write(); }, on ? "The calendar is ready: click the time or the date on the bar" : "Off on this PC. The calendar stays on the server");
        Body.Add(new Row("A calendar of your own", c.Cal == "" ? "Your own appointments on all your devices, without a service on the internet" : "Click the time or the date on the bar to see and write events. It sends no invitations", cal), 0);
        var book = new Toggle { Checked = c.Book != "", Enabled = !busy };
        book.Changed += on => Work("", () => { Contacts.Switch(on); BarConfig.Write(); }, on ? "The contacts are ready: a new icon on the bar" : "Off on this PC. The contacts stay on the server");
        if (c.Book != "") Body.Add(new Row("Contacts", "Click the icon on the bar to see and write them. Birthdays are in the calendar", Button("Import...", false, People), book), 0);
        else Body.Add(new Row("Contacts", "People with their numbers, addresses and birthdays, on all your devices", book), 0);
        Body.Add(new Note("It happens a few seconds after a change, when you open the widget, and every 15 minutes. If two devices change the same thing, the later change counts", 2), 0);
    }

    // calendars of others: only read, only on this PC. Which of them are to be seen is on the page Calendar
    void Internet(List<Calendar.Account> web)
    {
        Dictionary<string, object> read = null;
        try { read = Json.ReadFile(Calendar.File_); } catch { }
        Body.Add(new Heading("Calendars of the internet", "Only to read, and only on this PC. What the bar shows of them: Settings > Calendar"), 0);
        foreach (var each in web)
        {
            var x = each;
            var now = Json.List(Json.Get(read, "accounts")).FirstOrDefault(o => Json.Get(o, "id") as string == x.Id);
            string error = Json.Get(now, "error") as string ?? "";
            Body.Add(new Row(x.Name, error != "" ? error : now == null ? "Not read yet" : string.Format(Lang.X("{0} events, last month up to in half a year"), Json.List(Json.Get(now, "events")).Count), Twice("Remove", "web " + x.Id, () => Work("", () =>
            {
                Calendar.Save(Calendar.All(HelperSettings.Load()).Where(a => a.Id != x.Id).ToList());
                Calendar.Forget(x.Id); Calendar.Sync(true); BarConfig.Write();
            }, "Removed, with its password. Nothing changes on the server"))), 0);
        }
    }

    // Who does the tasks for the AI on the list "AI" there: nobody (they stay on each PC), this PC, or another one
    void ForAi(TaskSync.Connection c)
    {
        Body.Add(new Heading("The AI on your other devices", null), 0);
        var who = new Tiles(Theme.Px(540), new[] { "Stay on this PC", "This PC does them", "Another PC does them" }) { Index = Array.IndexOf(TaskSync.Modes, c.Ai), Enabled = !busy };
        who.Changed += i => Work("", () => { TaskSync.SetAi(TaskSync.Modes[i]); Tell(); SyncNow(); }, i == 0 ? "Saved. What is on the server stays there" : "Saved. On your other devices the list is called AI");
        Body.Add(new Row("Tasks for the AI", c.Ai == "" ? "With a list of their own you can write one on your phone, too, and read the answer everywhere" : c.Ai == "here" ? "What you write into the list AI on another device starts here, within about a minute" : "What you send to the AI here is done by the other PC", who), 0);
        if (c.Ai == "there") Body.Add(new Note("The other PC decides what the AI may do for them: only search the web, unless files and commands are allowed there. The answer comes back into the Tasks widget", 2), 0);
        if (c.Ai != "here") return;

        // the server of the AI widget does them, as it is set there: the folders and commands of this PC do not count then
        string server = Ai.Server(HelperSettings.Load());
        if (server != "") { sure = null; Body.Add(new Note(string.Format(Lang.X("{0} answers them, and decides what the AI may do"), server), 2), 0); }
        else ForFiles(c);
        Body.Add(new Note("Only one PC should do them: one that is always on. The answer stands in the notes of the task. Whoever can write to this list can ask your AI something, so it starts at most 10 of them in an hour", 2), 0);
    }

    void ForFiles(TaskSync.Connection c)
    {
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
    }

    // ---------------------------------------------------------------- copies
    void Copies(TaskSync.Connection c)
    {
        Body.Add(new Heading("Export, import and copies", null), 0);
        Body.Add(new Row("Export", c != null && (c.Cal != "" || c.Book != "") ? "All that is connected here as files that other apps can import" : "The tasks as files that other apps can import", Button("Export...", false, Export)), 0);
        if (busy && giving) Body.Add(new Note(doing, 1) { Colour = Theme.Accent }, 0);
        if (exported != null)
        {
            Body.Add(new Note(string.Format(Lang.X("They are in {0}"), exported.Folder), 1) { Colour = Theme.Accent }, 0);
            if (exported.Files.Any(f => f.Contains("-calendar"))) Body.Add(new Note("madomakase-calendar.ics: for Google Calendar, Outlook, Apple, Proton, Nextcloud, Thunderbird and most others", 1), 0);
            if (exported.Files.Any(f => f.Contains("-tasks"))) Body.Add(new Note("madomakase-tasks.ics: for Nextcloud, Thunderbird and other apps that know tasks. madomakase-tasks.csv: the open ones for Todoist, or for a spreadsheet", 2), 0);
        }
        if (c == null) return;
        string folder = CalendarBackup.Folder, day, error;
        CalendarBackup.State(out day, out error);
        var copy = new Toggle { Checked = folder != "", Enabled = !busy };
        copy.Changed += on => { if (on) Copies(CalendarBackup.Usual); else Work("", () => CalendarBackup.SetFolder(""), "Off. The copies that are there stay"); };
        Body.Add(new Row("Daily copy", folder == "" ? "Tasks, calendar and contacts as files in a folder of this PC, the last 14 days" : error != "" ? error : day == "" ? "None yet" : string.Format(Lang.X("The last one is of {0}"), Day(day)), copy), 0);
        if (folder != "") CopyFolder(folder);
        if (c.Cal == "") return;
        Body.Add(new Row("Events from another calendar", "An .ics file, or the .zip that Google Calendar gives in its settings under Export. Guests are left out, so nobody gets an invitation", Button("Import...", false, Import)), 0);
        if (busy && doing != "" && taking) Body.Add(new Note(doing, 1) { Colour = Theme.Accent }, 0);
    }

    bool giving;
    CalendarExport.Result exported;                                                    // to be read below the button, until the page is opened anew
    void Export()
    {
        string to;
        using (var d = new FolderBrowserDialog { SelectedPath = CalendarExport.Profile, Description = Lang.X("Where do the files go? They get a folder of their own there. Whoever can open it can read them") }) { if (d.ShowDialog(FindForm()) != DialogResult.OK) return; to = d.SelectedPath; }
        exported = null; giving = true;
        Work(Lang.X("Writing the files. With years of events that can take a minute..."), () => { try { exported = CalendarExport.Run(to); report = CalendarExport.Told(exported); } finally { giving = false; } }, null);
    }

    void CopyFolder(string folder)
    {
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

    // contacts of another app
    void People()
    {
        string file;
        using (var d = new OpenFileDialog { Filter = Lang.X("Contacts") + "|*.vcf" }) { if (d.ShowDialog(FindForm()) != DialogResult.OK) return; file = d.FileName; }
        Work(Lang.X("Reading the file..."), () =>
        {
            int added, there, failed;
            Contacts.Import(file, (n, all) => { if (n % 10 == 0) Tell(string.Format(Lang.X("{0} of {1}"), n, all)); }, out added, out there, out failed);
            report = Contacts.Told(added, there, failed);
        }, null);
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
    void Host()
    {
        if (net == null) { Body.Add(new Note("Looking...", 1), 6); return; }
        Body.Add(new Row("1. A PC that is on", "Your other devices only reach it while this PC runs. They keep their own copy and catch up later"), 0);
        Network("2. The network");
        if (net.Answers) Body.Add(new Row("3. The server", "Another program uses port 5232 on this PC, so a server may be here already", Button("Connect to it", false, () => { Open("client"); service = Services.First(x => x.Id == "caldav"); url = "127.0.0.1:" + TaskServer.Port; Render(); })), 0);
        else
        {
            var cal = new Toggle { Checked = withNew, Enabled = !busy };
            cal.Changed += on => withNew = on;
            Body.Add(new Row("3. A calendar of your own", "The tasks are always there. With this your appointments are, too, and you write them on the bar", cal), 0);
            Body.Add(new Row("4. The server", string.Format(Lang.X("Radicale, free and open source, about {0} MB from python.org and pypi.org. Windows asks for admin rights once"), 15), Button(busy ? "At work..." : "Install", true, Install)), 0);
        }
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
            withCal = withNew;
            Join(word);
        }, "The server is ready, and this PC is connected. Go on with your other devices", true, () => way = "");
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
        Body.Add(new Heading("The server on this PC", null), 0);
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
        else if (Ours(c)) Body.Add(new Row("The server's password", "A new one, if somebody knows it who should not, or a phone was lost. Your other devices need it, too", Twice("New password", "password", () => Work("", () =>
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
    void Another(TaskSync.Connection c)
    {
        Body.Add(new Row("1. On the other PC", "Install madomakase there and open Settings > Sync Devices > Connect this PC"), 0);
        if (Private(c)) Body.Add(new Row("2. The way to this server", "At home it works right away. On the road only while the VPN is on, on the PC that you take along"), 0);
        Address(c);
        Body.Add(new Row("The code", "Paste it there. It has the password in it: whoever has it can read and change your tasks and the calendar", Button("Copy the code", true, () => Work("", () => ready = TaskSync.Code(With(c), Reach(c), Word()), null))), 0);
        if (!Ai.Off) Body.Add(new Note("Then choose who does the tasks for the AI, on both PCs: one of them does, the other does not.", 1), 0);
    }

    void Client()
    {
        Field("1. The code", "From the other PC: Settings > Sync Devices > Connect another PC > Copy the code", code, 380, true, null, t => code = t);
        Body.Add(new ButtonBar(Button(busy ? "Connecting..." : "Connect", true, () =>
        {
            string word;
            var x = TaskSync.FromCode(code, out word);
            if (x == null) { Fail("That is no code from madomakase"); return; }
            secret = word;
            withCal = x.WithCal;
            aiThere = x.AiThere;
            Work("", () => Find(x.Name, x.Url, x.User, x.Cert), null);
        })), 6);

        Body.Add(new Heading("Or without a code", "A service such as Nextcloud, or another server that knows CalDAV"), 0);
        // iCloud, Google and Outlook do not give their tasks to others
        foreach (var each in Calendar.All(HelperSettings.Load()).Where(a => a.Kind != "ics" && !a.Url.Contains("icloud.com")))
        {
            var x = each;
            Body.Add(new Row(x.Name, "The account of your calendar, for the tasks, too", Button("Use it", false, () => Work("", () => { string word = Calendar.Secret(x.Id); if (word == null) throw new InvalidOperationException("The password is missing: connect it again"); secret = word; Find(x.Name, x.Url, x.User, ""); }, null))), 0);
        }
        var which = new Picker(Theme.Px(260)) { Options = Offered().Select(s => new Option { Id = s.Id, Name = Lang.X(s.Name), Hint = "" }).ToList(), Value = service.Id };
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
    // One code at a time, below the row it belongs to: a camera that sees two takes the wrong one
    string qr = "";
    Btn Qr(string id) { return Button(qr == id ? "Hide code" : "QR code", false, () =>
    {
        qr = qr == id ? "" : id;
        Render();
        BeginInvoke((Action)(() => { if (shownCode != null && qr != "") Body.Reveal(shownCode); }));          // it may be below the edge of the window
    }); }
    QrPicture shownCode;
    void Picture(string id, string text, bool secret = false)
    {
        if (qr != id) return;
        if (secret) Body.Add(new Note("This code holds the password: show it only to your own phone. It goes away when you leave this page.", 1) { Colour = Theme.Red }, 6);
        Body.Space(8);
        Body.Add(shownCode = new QrPicture(text), 0);
        Body.Space(8);
    }

    // DAVx5 opens with such a link and has all of it. It takes the name and the password apart at the colon, so there may be none in them
    static string Link(string to, string who, string word)
    {
        if (word == null || (who + word).Contains(":")) return null;
        var u = new Uri(to);
        return (u.Scheme == "https" ? "caldavs" : "caldav") + "://" + Uri.EscapeDataString(who) + ":" + Uri.EscapeDataString(word) + "@" + u.Authority + u.PathAndQuery;
    }

    void Phone(TaskSync.Connection c)
    {
        if (c == null)
        {
            Body.Add(new Note("First make this PC the server, or connect it, with one of the two above. Then the address, name and password for the phone are here.", 2), 6);
            return;
        }
        int n = 1;
        if (Private(c)) Body.Add(new Row(n++ + ". " + Lang.X("The VPN"), "At home it works right away. On the road the phone needs your VPN, for example WireGuard or Tailscale"), 0);
        Body.Add(new Row(n++ + ". " + Lang.X(c.Cal == "" ? "The app" : "The app for the tasks"), "Tasks.org, open source. From F-Droid all of it is free; from Google Play it may want a subscription for this", Qr("tasks"), Button("Open its page", false, () => Process.Start(TasksApp))), 0);
        Picture("tasks", TasksApp);
        if (c.Cal != "" || c.Book != "")
        {
            Body.Add(new Row(n++ + ". " + Lang.X(c.Cal == "" ? "The app for the contacts" : c.Book == "" ? "The app for the calendar" : "The app for the calendar and the contacts"), c.Book == "" ? "DAVx5, open source: free from F-Droid, a small price on Google Play. It puts the events into the calendar app that the phone has" : "DAVx5, open source: free from F-Droid, a small price on Google Play. It puts them into the apps that the phone has", Qr("davx5"), Button("Open its page", false, () => Process.Start(CalendarApp))), 0);
            Picture("davx5", CalendarApp);
        }
        Body.Add(new Row(n++ + ". " + Lang.X("The account"), c.Cal == "" && c.Book == "" ? "In the app: Settings > Add account > CalDAV, with what is written below" : "In Tasks.org: Settings > Add account > CalDAV. In DAVx5: Add account, with base URL and user name. Both take what is written below"), 0);
        Body.Add(new Note("A QR code puts the text on the phone: read it with the camera, copy it there and paste it into the app.", 1), 0);
        Address(c);
        string to = Reach(c);
        Body.Add(new Row("Address", to, Qr("address"), Button("Copy", false, () => Copy(to, "Copied"))), 0);
        Picture("address", to);
        Body.Add(new Row("User name", c.User, Qr("user")), 0);
        Picture("user", c.User);
        string word = shown ? Calendar.Secret(TaskSync.Id) : null;
        Body.Add(new Row("Password", shown ? word ?? "The password is missing: connect it again" : "Whoever has it can read and change your tasks and the calendar", Qr("password"), Button(shown ? "Hide" : "Show", false, () => { shown = !shown; Render(); })), 0);
        string secretly = qr == "password" || qr == "all" ? Calendar.Secret(TaskSync.Id) : null;             // only read when it is shown
        if (secretly != null) Picture("password", secretly, true);
        if (c.Cal != "" || c.Book != "")
        {
            Body.Add(new Row("DAVx5 in one step", "Address, user name and password in one code: DAVx5 opens with them. If the camera only shows the text, use an app for QR codes", Qr("all")), 0);
            string link = secretly == null ? null : Link(to, c.User, secretly);
            if (link != null) Picture("all", link, true);
            else if (qr == "all") Body.Add(new Note(secretly == null ? "The password is missing: connect it again" : "This password does not fit into the code. Use the three above", 1), 0);
        }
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
        if (c.Book != "") Body.Add(new Row(++n + ". " + Lang.X("The contacts"), string.Format(Lang.X("In DAVx5 open the account, then CardDAV, and tick {0}. New ones on the phone go there if you choose DAVx5 as the place for them"), Lang.X("Contacts"))), 0);
        Body.Add(new Note("The app looks for news about once an hour. Pull the list down to have it at once.", 1), 0);
    }

    // ---------------------------------------------------------------- guide: a calendar of the internet, only to read
    void Web()
    {
        // the account of the tasks has calendars, too
        var c = TaskSync.Load(HelperSettings.Load());
        if (c != null && !Private(c) && !Calendar.All(HelperSettings.Load()).Any(a => a.Kind != "ics" && !a.Mine && a.Url == c.Url && a.User == c.User))
            Body.Add(new Row(c.Name, "The account of your tasks, for its calendars, too", Button("Use it", false, () => Show(c.Name, "caldav", c.Url, c.User, Word()))), 0);
        var which = new Picker(Theme.Px(260)) { Options = Offered().Select(s => new Option { Id = s.Id, Name = Lang.X(s.Name), Hint = "" }).ToList(), Value = service.Id };
        which.Changed += id => { service = Services.First(s => s.Id == id); url = ""; Render(); };
        Body.Add(new Row("From", service.Help, which), 0);
        if (service.Url == null) Field("Address", service.Ics ? "Whoever has it can read the calendar. It is kept like a password" : null, url, 460, service.Ics, service.Hint, t => url = t);
        if (service.Ics) Field("Name", null, name, 260, false, Lang.X("Calendar"), t => name = t);
        else
        {
            Field("User name", null, user, 260, false, null, t => user = t);
            Field("Password", "Kept in Windows Credential Manager, not in a file", secret, 260, true, null, t => secret = t);
        }
        Body.Add(new ButtonBar(Button(busy ? "Connecting..." : "Connect", true, () =>
        {
            string word = service.Ics ? url.Trim() : secret, to = "", called = service.Ics ? (name.Trim() == "" ? Lang.X("Calendar") : name.Trim()) : Lang.X(service.Name);
            if (service.Ics ? word == "" : user.Trim() == "" || word == "" || service.Url == null && url.Trim() == "") { Fail("Fill in all fields"); return; }
            if (!service.Ics)
            {
                try { to = Calendar.Address(service.Url ?? url).AbsoluteUri; } catch (Exception e) { Fail(e.Message); return; }
                if (service.Id == "caldav") called = new Uri(to).Host;
            }
            Show(called, service.Ics ? "ics" : "caldav", to, service.Ics ? "" : user.Trim(), word);
        })), 6);
        Body.Add(new Note("madomakase asks the server only when you open the calendar or the tasks on the bar.", 1), 0);
    }

    void Show(string called, string kind, string to, string who, string word)
    {
        var x = new Calendar.Account { Id = Guid.NewGuid().ToString("N").Substring(0, 10), Kind = kind, Name = called };
        if (kind != "ics") { x.Url = to; x.User = who; }
        Work("", () =>
        {
            if (Calendar.Try(x, word).Count == 0) throw new InvalidOperationException("This account has no calendars");
            Calendar.Keep(x.Id, x.User, word);
            var all = Calendar.All(HelperSettings.Load());
            all.Add(x);
            try { Calendar.Save(all); } catch { Calendar.Forget(x.Id); throw; }
            Calendar.Sync(true);
            BarConfig.Write();                                                         // the bar's clock with events
        }, "Connected: click the time or the date on the bar", false, () => { way = ""; top = true; secret = url = name = user = ""; });
    }

    // as it is called on the server
    static string CalName()
    {
        try { foreach (var a in Json.List(Json.Get(Json.ReadFile(Calendar.File_), "accounts"))) if (Json.Bool(Json.Get(a, "own"), false)) foreach (var x in Json.List(Json.Get(a, "calendars"))) return Json.Get(x, "name") as string ?? Lang.X("Calendar"); } catch { }
        return Lang.X("Calendar");
    }

    const string TasksApp = "https://tasks.org", CalendarApp = "https://www.davx5.com";
    bool withCal, aiThere;                                                                      // the code said that there is a calendar, too; that the server does the tasks for the AI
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
        Body.Add(new Note("Windows does not know its certificate, as usual for a server at home. Compare this fingerprint (SHA-256) with the one on the server; on a PC with madomakase it is in Settings > Sync Devices > Connect a phone. If it is another one, somebody may be in between: cancel.", 3), 6);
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
        way = ""; top = true;
        c.List = list.Id; c.Called = list.Name;
        TaskSync.Connect(c, secret);
        lists = null; secret = url = user = code = "";
        Tell();
        SyncNow();
        // a calendar that is there from before comes along
        if (aiThere) { aiThere = false; if (!Ai.Off) TaskSync.SetAi("there"); }
        if (withCal || TaskSync.HasCalendar(c)) { withCal = false; TaskSync.SetCalendar(true); Calendar.Sync(true); BarConfig.Write(); }
        if (Contacts.Has(c) || Team.WithOthers("contacts")) { Contacts.Switch(true); BarConfig.Write(); }
    }

    // The parts for Madomakase Server on or off (Unfinished.cs), from Settings > System and "mado server". What a server that is not there cannot
    // be asked now comes with the next sync
    internal static void WithServer(bool on)
    {
        var c = TaskSync.Load(HelperSettings.Load());
        if (!on && c != null && Team.Load() != null && Run("--remind sync") != 0)
        {
            object o = null;
            try { o = Json.ReadFile(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "reminders.json")); } catch { }
            if (Json.Num(Json.Get(o, "touched"), 0) > Json.Num(Json.Get(Json.Get(o, "sync"), "at"), 0)) throw new InvalidOperationException("The server does not answer, and the last changes to the tasks are not there yet. Try again when it is there");
        }
        var s = HelperSettings.Load(); s[Ai.WithServer] = on; HelperSettings.Save(s);
        if (!on) Team.Leave();
        if (c != null) { Tell(); Run("--remind sync"); }
        Calendar.Sync(true);
        if (c != null) Contacts.Sync(true);
        Calendar.KeepWork();
        Drives.Look();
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
    void Work(string start, Action what, string done, bool look = false, Action after = null)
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
                    if (error == null && after != null) after();
                    Render();
                    if (top && error == null) BeginInvoke((Action)(() => Body.ScrollTo(0, true)));            // there it stands now
                    top = false;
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
