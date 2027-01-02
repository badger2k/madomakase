// mado: madomakase from PowerShell, or any other terminal. "mado help" lists the commands, "mado <command> /?" explains one with
// all it takes. Built from the same files as MadomakaseSettings, as a program of its own for the console, and found by its folder
// in the user's Path (Install-Command in setup/Steps.ps1).
//
//   mado windows                 the settings of that page and how they are now
//   mado windows gap             only the value, for scripts
//   mado windows gap 12          changes it, the way Settings does (MadoSettings.cs)
//   mado update                  what is no setting is written down here
//
// Ends with 0: done, 1: that did not work, 2: not understood. It asks only in a terminal with somebody in front of it; in a script
// --yes answers for them. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

static class Mado
{
    // not understood: ends with 2, and the text says what fits
    sealed class Misuse : Exception { public Misuse(string text) : base(text) { } }

    sealed class Cmd
    {
        public string Name, Page, Text;
        public string[] Also = new string[0], Use = new string[0];           // Use: what to type, what it does, ...
        public Func<string[], bool> Run;                                     // what comes after the name; false: look for a setting
    }

    static readonly string[] Yes = { "--yes", "-y" };
    static readonly string[] Ask = { "/?", "-?", "-h", "--help", "/h", "/help" };
    static bool sure, failed, counting;

    static readonly List<Cmd> All = new List<Cmd>
    {
        new Cmd { Name = "theme", Also = new[] { "themes" }, Page = "themes", Text = "The colours of everything: list and change them", Run = Theme_, Use = new[] {
            "theme", "All themes. In a terminal it also asks which one you want", "theme <name>", "Use this one, e.g. mado theme tokyo-night" } },
        new Cmd { Name = "font", Also = new[] { "fonts" }, Text = "The font of the bar, the windows, the terminal and the launcher", Run = Font_, Use = new[] {
            "font", "All fonts. In a terminal it also asks which one you want", "font <name>", "Use this one. It is fetched first where it is missing" } },
        new Cmd { Name = "wallpaper", Also = new[] { "wallpapers" }, Page = "wallpaper", Text = "The picture on the desktop", Run = Wallpaper_, Use = new[] {
            "wallpaper next", "The next picture", "wallpaper list", "The pictures it takes the next one from", "wallpaper set <picture>", "One from the list, or the path of a file",
            "wallpaper add <file> ...", "Copy files to your own pictures", "wallpaper fetch", "Get the pictures of this theme that are not on this PC yet",
            "wallpaper sign-in <desktop | restore | picture>", "The picture of the sign-in and lock screen: the one on the desktop, the one from before, or another" } },
        new Cmd { Name = "bar", Page = "bar", Text = "The bar: its widgets, height, edge and font size", Run = Bar_, Use = new[] {
            "bar widgets", "All widgets, and which are on the bar", "bar show <widget>", "Put it on the bar", "bar hide <widget>", "Take it off the bar; its place is kept",
            "bar move <widget> <left | center | right> [place]", "To that part of the bar. The place counts from 1; without it: at the end" } },
        new Cmd { Name = "tray", Page = "tray", Text = "Which icons the system tray on the bar shows" },
        new Cmd { Name = "windows", Also = new[] { "window" }, Page = "windows", Text = "Gaps, borders, corners, opacity, mouse and focus" },
        new Cmd { Name = "workspaces", Also = new[] { "workspace", "ws" }, Page = "workspaces", Text = "Layouts and tiling, for all or for one workspace", Run = Workspaces_, Use = new[] {
            "workspaces <number | this>", "How one workspace is set. 1 - 10 on the first monitor, 11 - 20 on the second; this: the one you are on",
            "workspaces <number | this> layout <default | columns | rows | main-left | main-top | spiral | scrolling>", "Its layout",
            "workspaces <number | this> tiling <on | off>", "Off: windows float there", "workspaces <number | this> see-through <on | off>", "Windows without the focus let the wallpaper show through" } },
        new Cmd { Name = "keys", Also = new[] { "key", "keybindings", "shortcuts" }, Text = "Keyboard shortcuts: find, add and remove them", Run = Keys_, Use = new[] {
            "keys [word]", "All shortcuts, or those with that word", "keys actions [word]", "What a shortcut can do",
            "keys add <keys> <action>", "e.g. mado keys add win+shift+g \"Close window\". The action is one from the list, or a command of GlazeWM", "keys remove <keys>", "e.g. mado keys remove win+shift+g",
            "keys restore", "As they were before the first change in Settings" } },
        new Cmd { Name = "modes", Also = new[] { "mode" }, Page = "modes", Text = "Tiled windows, or floating ones with a dock" },
        new Cmd { Name = "mac-mode", Also = new[] { "mac" }, Page = "modes", Text = "Windows float, and the dock is there: two switches in one", Run = a => { Settings_(Named("modes"), new[] { "mac-mode" }.Concat(a).ToArray()); return true; }, Use = new[] {
            "mac-mode <on | off>", "Off brings back how it was before" } },
        new Cmd { Name = "windows-mode", Page = "modes", Text = "Windows float, and the dock is a taskbar with an app menu", Run = a => { Settings_(Named("modes"), new[] { "windows-mode" }.Concat(a).ToArray()); return true; }, Use = new[] {
            "windows-mode <on | off>", "Off brings back how it was before" } },
        new Cmd { Name = "voice", Also = new[] { "speech", "dictate" }, Page = "voice", Text = "Speak instead of typing: the speech recognition on this PC", Run = Voice_, Use = new[] {
            "voice <on | off>", "The keys listen, or not", "voice models", "The models for the speech recognition", "voice install [model]", "Fetch one, about 690 MB, and use it", "voice use <model>", "Use another one that is there", "voice remove [model]", "Take one off the disk, or all", "voice listen", "As a short press of the keys: starts, or ends it",
            "voice commands", "Your own commands", "voice command add \"good night\" mado \"caffeine off\"", "A new one: open, text, keys, mado, tool, ask or task, and with what", "voice command run | remove \"good night\"", "Try one, or take it out",
            "voice words", "Names and how they are heard", "voice word add \"Madomakase\" \"mado makase\"", "How it is written, and what the recognition makes of it", "voice word remove \"Madomakase\"", "Take one out",
            "voice also <word> \"note, memo\"", "Further words for one that is built in: task, timer, night ...", "voice built-in <word> <on | off>", "Switch one that is built in off" } },
        new Cmd { Name = "dock", Page = "dock", Text = "The dock at the bottom of the screen", Run = Dock_, Use = new[] {
            "dock <on | off | toggle>", "Show it, and hide Windows' taskbar", "dock list", "What is in it", "dock add program <name>", "One of the Start menu. A part of its name is enough", "dock add shortcut <action>", "e.g. mado dock add shortcut Screenshot. All of them: mado keys actions",
            "dock add file <file | folder | https://...>", "It opens with its usual program", "dock add command <name> \"<command>\"", "e.g. mado dock add command Code \"wt -d C:\\code\"", "dock remove <number>", "By its number in the list", "dock move <number> <to>", "To that place",
            "dock pins", "What is pinned in the app menu", "dock pin <name>", "Pin a program there. A part of its name is enough", "dock unpin <name>", "Not pinned any more" } },
        new Cmd { Name = "terminal", Page = "terminal", Text = "Which terminal opens, and how it looks" },
        new Cmd { Name = "ai", Also = new[] { "sandbox" }, Page = "ai", Text = "The default AI, the AI widget, and the sandbox it answers from", Run = Ai_, Use = new[] {
            "ai open [name]", "Opens your default AI, or this one", "ai choices <name,name,... | +name | -name>", "What Win+Shift+A offers", "ai forget", "Delete the conversations that were kept", "ai secure-folder <folder | standard>", "The folder the sandbox works with",
            "ai files [folder]", "The files of the AI on your server", "ai get <file> [folder]", "Saves one of them in Downloads, or in this folder", "ai put <file> [folder there] [replace]", "Gives the AI a file of this PC",
            "ai secure-more", "Further folders it sees", "ai secure-more add <folder> [change]", "Only to read, or with change: it may change files there", "ai secure-more remove <folder>", "Not to be seen any more. The folder itself stays as it is" } },
        new Cmd { Name = "sound", Also = new[] { "audio", "volume" }, Page = "sound", Text = "Volume, mute, devices, and the sound of notifications", Run = Sound_, Use = new[] {
            "sound", "How it is now, and the devices", "sound volume <0 - 100 | +5 | -5>", "Of the output", "sound mute <on | off | toggle>", "The output", "sound output <device>", "Use this device. The beginning of its name is enough",
            "sound input-volume <0 - 100 | +5 | -5>", "Of the microphone", "sound input-mute <on | off | toggle>", "This microphone. All of them: mado mic", "sound input <device>", "Use this microphone" } },
        new Cmd { Name = "mic", Also = new[] { "microphone" }, Text = "All microphones off, or on again", Run = Mic_, Use = new[] { "mic", "Can programs hear you now?", "mic <on | off | toggle>", "All microphones at once" } },
        new Cmd { Name = "night", Also = new[] { "night-light", "nightlight" }, Text = "Night light: warmer colours in the evening", Run = Night_, Use = new[] { "night", "Is it on?", "night <on | off | toggle>", "Switch it", "night <0 - 100>", "Its strength, and on" } },
        new Cmd { Name = "awake", Also = new[] { "caffeine" }, Text = "Keep the PC awake", Run = Awake_, Use = new[] { "awake <on | off | toggle>", "On: until you switch it off", "awake <minutes>", "For that long, up to 1440", "awake display <on | off>", "The display, too, or only the PC" } },
        new Cmd { Name = "tasks", Also = new[] { "task", "todo", "remind", "reminder", "reminders" }, Text = "To-dos, reminders and tasks for the AI", Run = Remind_, Use = new[] {
            "tasks", "The list", "tasks \"what\"", "A to-do. With a time in it, as in \"Tea in 5 min\", it rings then", "tasks \"what\" <when>", "e.g. mado tasks \"Tea\" in 5 min. Or: 2 h, 14:30, tomorrow 9:00, friday 18:00, every day 9:00, every weekday 8:30, every friday 16:00",
            "tasks ai \"what\" [when]", "Send it to the AI: it starts by itself at that time, without one right away, e.g. mado tasks ai \"The weather in Berlin today\" every day 7:00", "tasks answer <number>", "What the AI answered the last time", "tasks answers <number>", "All its answers that are kept, the newest first", "tasks run <number>", "Start the AI on it now",
            "tasks \"what\" [when] --for <names>", "In a team: for others, e.g. mado tasks \"Call the supplier\" friday 9:00 --for bob,ada. work: for you, but all see it. Who is there: mado team",
            "tasks missed <automatic | ask>", "Tasks for the AI whose time passed while the PC was off, asleep or had no network: start by themselves, or wait for you",
            "tasks pause <on | off | games>", "Tasks for the AI do not start: none of them, or only while a game or another program has all of the screen. They start afterwards; run starts one all the same",
            "tasks done <number>", "Tick it off, by its number in the list. One that comes again waits for its next time", "tasks later <number> [minutes]", "Again in 10 minutes, or in that many", "tasks remove <number>", "Take it out of the list, with its answers",
            "tasks sync", "Now the same as on your other devices. Connect a server first: mado open sync", "tasks clear", "Take out the ones that are done. Those with answers of the AI stay", "tasks sound <on | off>", "The sound when something is due", "tasks events <on | off>", "Today's events of your calendars in the Tasks widget" } },
        new Cmd { Name = "alarm", Also = new[] { "alarms" }, Text = "Alarms: at a time, once or on some days", Run = Alarm_, Use = new[] {
            "alarm", "The list", "alarm <when> [name]", "e.g. mado alarm 6:45 work. Or: every weekday 7:00, every mon,thu 18:30 gym, weekends 9:00", "alarm <on | off> <number>", "By its number in the list",
            "alarm stop", "What rings now, also a timer", "alarm later [minutes]", "The one that rings: again in 10 minutes, or in that many", "alarm remove <number>", "Take it out of the list" } },
        new Cmd { Name = "timer", Also = new[] { "timers" }, Text = "Timers: how long, and what for", Run = Timer_, Use = new[] {
            "timer", "The list", "timer <how long> [name]", "e.g. mado timer 10 min tea. Or: 1 h 30 min, 7:30 (minutes and seconds), 25 (minutes)", "timer <pause | resume> [number]", "Without a number: the first one",
            "timer stop", "What rings now, also an alarm", "timer remove <number>", "Take it out of the list" } },
        new Cmd { Name = "stopwatch", Also = new[] { "watch" }, Text = "The stopwatch", Run = Watch_, Use = new[] {
            "stopwatch", "What it shows", "stopwatch <start | stop | lap | reset>", "It goes on without a terminal, too; the bar shows it" } },
        new Cmd { Name = "network", Also = new[] { "wifi", "net" }, Text = "The connection and Wi-Fi", Run = Network_, Use = new[] {
            "network", "How this PC is connected", "network list", "Wi-Fi networks nearby", "network connect <name>", "It asks for the password where it needs one", "network disconnect", "From the Wi-Fi" } },
        new Cmd { Name = "vpn", Also = new[] { "wireguard" }, Text = "WireGuard tunnels", Run = Vpn_, Use = new[] { "vpn", "The tunnels, and which are on", "vpn on <name>", "Connect", "vpn off <name>", "Disconnect" } },
        new Cmd { Name = "notifications", Also = new[] { "notification" }, Page = "notifications", Text = "Who shows the notifications, and of which apps" },
        new Cmd { Name = "calendar", Also = new[] { "events" }, Page = "calendar", Text = "Your events, and new ones. Calendars are connected in Settings: mado open sync", Run = Calendar_, Use = new[] {
            "calendar next [days]", "What is on in the next 7 days, or in that many", "calendar add \"what and when\"", "Into the calendar on your server, e.g. mado calendar add \"Dentist friday 14:00-15:00\" or \"Holiday 3.8. - 14.8.\". Without a time it is a whole day. Switch it on first: mado sync calendar on",
            "calendar add \"what and when\" --for <names>", "In a team: into the calendars of others, e.g. --for bob,ada or --for company. work: yours that all see",
            "calendar add \"what and when\" --where <place> --kind <name>", "Where it is, and its colour, such as tomato, gold or dodgerblue, or the name that the colour has",
            "calendar find <words>", "Search all calendars, in all years. A series is shown once", "calendar import <file>", "Events from an .ics file, or from the .zip that Google Calendar gives", "calendar import-holidays <file>", "The public holidays of any country, from an .ics file: days off in the calendar of this PC. Another file takes their place", "calendar export [folder]", "The calendar and the tasks as files for other apps, the same as mado sync export" } },
        new Cmd { Name = "team", Also = new[] { "colleagues" }, Page = "sync", Text = "Who is in the team of your server, and what they have to do", Run = Team_, Use = new[] { "team", "The names, for --for", "team <name>", "The work tasks and events of one of them" } },
        new Cmd { Name = "drives", Also = new[] { "drive", "shares" }, Page = "sync", Text = "The folders that your server has for this PC, as drives", Run = Drives_, Use = new[] {
            "drives", "Which there are, and whether they are connected", "drives <on | off>", "Connect them when you sign in, or not", "drives <private | ai | team> <letter>", "Another letter, e.g. mado drives team T" } },
        // not in the list while it is off (Here)
        new Cmd { Name = "server", Text = "The parts for Madomakase Server, which is in development and not public yet", Run = Server_, Use = new[] {
            "server", "Are they there?", "server <on | off>", "My server in Settings > AI, the team in calendar, tasks and contacts, and the server's working hours. Off hides them and keeps the connection", "server open", "Its window, to manage the server on this PC or on Linux" } },
        // not in the list while it is off, either
        new Cmd { Name = "phone", Text = "The parts for your phone, which are in development and not public yet", Run = Phone_, Use = new[] {
            "phone", "Are they there?", "phone <on | off>", "Phones in Settings > AI, for the app that asks the AI of this PC. Off hides them, and no phone gets an answer" } },
        new Cmd { Name = "contacts", Also = new[] { "contact", "people" }, Page = "sync", Text = "People with their numbers, addresses and birthdays. Switch it on first: mado sync contacts on", Run = Contacts_, Use = new[] {
            "contacts", "All of them", "contacts find <words>", "By name, company, number, address or note", "contacts add \"name\" [number] [mail] [birthday]", "e.g. mado contacts add \"Ada Lovelace\" +441234567 ada@example.com 10.12.", "contacts import <file>", "From a .vcf file of another app. Those that are here already stay as they are" } },
        new Cmd { Name = "sync", Also = new[] { "sync-devices", "tasks-sync" }, Page = "sync", Text = "The calendar on your server, the daily copy, and who does the tasks for the AI. To connect devices: mado open sync", Run = Sync_, Use = new[] {
            "sync copy", "Make a copy of the tasks and the calendar now", "sync export [folder]", "Tasks and calendar as files for other apps: .ics, and .csv for Todoist. Without a folder into yours" } },
        new Cmd { Name = "make", Also = new[] { "own" }, Text = "Make your own: theme, widget, tool, shortcut or window rule", Run = Make_, Use = new[] {
            "make", "What can be made, and what you made. In a terminal it also asks what you want", "make <theme | widget | tool | shortcut | rule> [\"what you want\"]", "Your coding agent makes it, in a terminal of its own. Without a text it asks you",
            "make add <name>", "Put something you made on the desktop. Shortcuts and rules are shown first", "make remove <name>", "Take it out again; the files stay", "make run <name>", "Start a tool",
            "make agent [name]", "Which coding agent does it", "make guide", "The rules every agent gets", "make folder", "Open the folder with your own things" } },
        new Cmd { Name = "system", Page = "system", Text = "Language, restarts and the PowerShell profile", Run = System_, Use = new[] {
            "system reload", "Read GlazeWM's configuration again", "system redraw", "Put every window back into place", "system pause", "Stop or go on arranging windows and the shortcuts", "system restart-bar", "Start the bar again", "system restart-helper", "Start MadomakaseHelper again",
            "system profile <install | restore>", "Chris Titus Tech's PowerShell profile, or the one from before" } },
        new Cmd { Name = "software", Also = new[] { "tools" }, Text = "UniGetUI, Everything, WinUtil and the switch for virtualization", Run = Software_, Use = new[] {
            "software everything [on | off]", "Flow Launcher finds files with Everything: every file on all drives, at once. Installs it first where it is missing",
            "software list", "What some features need, and whether it is on this PC", "software install <name>", "Installs one of them with winget",
            "software unigetui", "Updates and installs programs. Installs UniGetUI first where it is missing", "software winutil", "Chris Titus Tech's tweaks for Windows. Asks for admin rights", "software virtualization", "Hypervisor off for games, on for WSL2 and Docker" } },
        new Cmd { Name = "winupdate", Also = new[] { "windows-update" }, Page = "winupdate", Text = "Updates of Windows itself. Those of madomakase: mado update", Run = WinUpdate_, Use = new[] {
            "winupdate profile", "Which one is in use", "winupdate profile <default | recommended>", "When Windows gets its updates. Asks for admin rights" } },
        new Cmd { Name = "update", Also = new[] { "updates", "upgrade" }, Page = "updates", Text = "Updates for madomakase, your programs and Windows: shows them, and asks which you want", Run = Update_, Use = new[] {
            "update", "Look for all updates and choose: all of them, some, or none. With --yes: all, but no drivers, optional updates or new versions of Windows", "update check", "Only look",
            "update programs", "Only your programs, with winget", "update windows", "Only Windows. Asks for admin rights", "update madomakase", "Only madomakase, from the branch you follow, without a question", "update again", "Install this version once more, if something is broken", "update back [version]", "Versions from before an update, and the way back to one", "update offline", "Save the newest release with all programs in it, about 650 MB. It installs without the internet" } },
        new Cmd { Name = "uninstall", Text = "Remove madomakase from this PC", Run = Uninstall_, Use = new[] { "uninstall", "Asks once more, then a window lets you choose what goes and what stays" } },
        new Cmd { Name = "health", Also = new[] { "doctor" }, Text = "Is everything there and running?", Run = Health_, Use = new[] { "health", "Check everything", "health fix", "Check, and put right what can be put right", "health report", "A report for a question on GitHub, without personal data" } },
        new Cmd { Name = "feedback", Page = "feedback", Text = "Logging. Problems and ideas: mado open feedback" },
        new Cmd { Name = "open", Also = new[] { "settings" }, Text = "Open the window with all settings", Run = Open_, Use = new[] { "open [page]", "e.g. mado open bar", "open guide", "The quick start guide", "open keys", "All shortcuts on one screen" } },
        new Cmd { Name = "list", Also = new[] { "find", "search" }, Text = "Every setting there is, and how it is now", Run = List_, Use = new[] { "list", "All of them. This takes some seconds", "list <word>", "Only those with that word, e.g. mado list opacity" } },
        new Cmd { Name = "completion", Text = "Commands and settings with the Tab key in PowerShell", Run = Completion_, Use = new[] {
            "completion", "Prints a script. To have it always, put this line into your profile (notepad $PROFILE): mado completion | Out-String | Invoke-Expression" } },
        new Cmd { Name = "help", Text = "This page, or one command: mado help bar", Run = Help_, Use = new[] { "help", "All commands", "help <command>", "One of them with all it takes, the same as mado <command> /?", "help all", "Everything on one page. This takes some seconds" } },
    };

    // ================================================================ the start
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int which);
    [DllImport("kernel32.dll")] static extern bool SetStdHandle(int which, IntPtr h);
    [DllImport("kernel32.dll")] static extern bool SetHandleInformation(IntPtr h, int mask, int flags);

    [STAThread]
    static int Main(string[] args)
    {
        var colour = Console.ForegroundColor;
        Trusted.Home();
        Alone();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Console.CancelKeyPress += delegate { Console.ForegroundColor = colour; };
        try
        {
            BarConfig.Forget();
            Lang.More = Sheet.German;
            Page.Status = Tell;
            sure = args.Any(a => Yes.Contains(a.ToLowerInvariant()));
            args = args.Where(a => !Yes.Contains(a.ToLowerInvariant())).ToArray();
            if (args.Length > 0 && args[0] == "--complete") { foreach (var w in Complete(args.Skip(1).ToArray())) Console.WriteLine(w); return 0; }
            if (args.Length > 0 && (args[0] == "--version" || args[0] == "-v" || args[0] == "version")) { Console.WriteLine(Updates.Installed); return 0; }
            bool help = args.Any(a => Ask.Contains(a.ToLowerInvariant()));
            args = args.Where(a => !Ask.Contains(a.ToLowerInvariant())).ToArray();
            if (args.Length == 0) { Overview(); return 0; }
            var c = Named(args[0]);
            var rest = args.Skip(1).ToArray();
            // "--check" is as good as "check"
            if (rest.Length > 0 && Regex.IsMatch(rest[0], "^--?[A-Za-z][A-Za-z-]*$")) rest[0] = rest[0].TrimStart('-');
            if (help || c.Name != "help" && rest.Length == 1 && rest[0].ToLowerInvariant() == "help") { Explain(c, help ? rest.FirstOrDefault() : null); return 0; }
            if (c.Name == "make" && global::Ai.Off) throw new InvalidOperationException("AI is switched off. On again: mado ai disable-all off");
            if (c.Run == null || !c.Run(rest)) { if (c.Page == null && rest.Length == 0) Explain(c, null); else Settings_(c, rest); }
            ThreadPool.Wait(60);                                             // what still goes to GlazeWM or the bar
        }
        catch (Misuse e) { Bad(e.Message); return 2; }
        catch (Exception e)
        {
            if (e is AggregateException && e.InnerException != null) e = e.InnerException;
            Bad(e.Message);
            if (!(e is InvalidOperationException || e is InvalidDataException || e is IOException || e is System.Net.WebException || e is System.ComponentModel.Win32Exception)) ErrorLog.Add("mado", e);
            return 1;
        }
        finally { Console.ForegroundColor = colour; }
        return failed ? 1 : 0;
    }

    // Programs started from here must not keep the output open: a script that reads it would wait for them to end. They get no input
    // and output at all, as from the window of Settings. Only not passing ours on is not enough: a program they start in turn
    // then takes the number of a handle that is not there, and sometimes does not start. Console keeps what it has asked for once.
    static void Alone()
    {
        var all = new object[] { Console.IsInputRedirected, Console.IsOutputRedirected, Console.IsErrorRedirected, Console.Out, Console.Error, Console.In };
        try { all[0] = Console.WindowWidth; all[0] = Console.KeyAvailable; } catch (Exception) { }          // not a console
        GC.KeepAlive(all);
        foreach (int h in new[] { -10, -11, -12 }) { SetHandleInformation(GetStdHandle(h), 1, 0); SetStdHandle(h, IntPtr.Zero); }
    }

    // without those whose parts are not on this PC (JustBar.cs)
    static IEnumerable<Cmd> Here { get { return All.Where(c => JustBar.HasCommand(c.Name) && (MadoServer.On || c.Name != "server" && c.Name != "team" && c.Name != "drives") && (c.Name != "phone" || Phones.There(HelperSettings.Load()))); } }
    // what a command takes, without what needs a team while there can be none
    static string[] Uses(Cmd c) { bool on = MadoServer.On; return c.Use.Where((u, i) => on || !c.Use[i - i % 2].Contains("--for ") && !Regex.IsMatch(c.Use[i - i % 2], @"\Aai (files|get|put)\b")).ToArray(); }

    static Cmd Named(string word)
    {
        string w = word.ToLowerInvariant();
        var c = All.FirstOrDefault(x => x.Name == w || x.Also.Contains(w));
        if (c != null && !JustBar.HasCommand(c.Name)) throw new Misuse(string.Format(Lang.X("\"{0}\" is not in \"Just features and bar\". The setup changes to all of madomakase"), c.Name));
        if (c != null && (c.Name != "team" && c.Name != "drives" || MadoServer.On)) return c;
        var some = Here.Where(x => w.Length > 1 && x.Name.StartsWith(w)).ToList();
        if (some.Count == 1) return some[0];
        throw new Misuse(string.Format(Lang.X("There is no command \"{0}\". All commands: mado help"), word));
    }

    // ================================================================ on the screen
    static bool Talks { get { return !Console.IsInputRedirected && !Console.IsOutputRedirected; } }

    static int Wide
    {
        get { try { return Console.IsOutputRedirected ? 0 : Math.Max(30, Math.Min(160, Console.WindowWidth) - 1); } catch { return 0; } }
    }

    static void Write(string s, ConsoleColor? c)
    {
        if (counting) { counting = false; Console.WriteLine(); }
        if (c == null || Console.IsOutputRedirected) { Console.Write(s); return; }
        var was = Console.ForegroundColor;
        Console.ForegroundColor = c.Value;
        Console.Write(s);
        Console.ForegroundColor = was;
    }
    static void Line(string s = "") { Write(s + Environment.NewLine, null); }
    static void Head(string s) { Line(); Write(Lang.X(s) + Environment.NewLine, ConsoleColor.Yellow); }
    // not DarkGray: in many themes that can hardly be read
    static void Grey(string s) { int at = s.Length - s.TrimStart().Length; Write(s.Substring(0, at), null); Wrapped(s.Substring(at), at, ConsoleColor.Gray); }

    // asIs: there are names in it, and the dictionary would change words in them
    static void Bad(string s, bool asIs = false)
    {
        failed = true;
        if (counting) { counting = false; Console.WriteLine(); }
        var was = Console.ForegroundColor;
        if (!Console.IsErrorRedirected) Console.ForegroundColor = ConsoleColor.Red;
        Console.Error.WriteLine(asIs ? s : Lang.X(s));
        Console.ForegroundColor = was;
    }

    // what a page says at its bottom
    static void Tell(string s, bool bad)
    {
        if (string.IsNullOrEmpty(s)) return;
        s = Lang.X(s);
        if (bad) { Bad(s); return; }
        if (!Regex.IsMatch(s, @"\d+ ?(%|MB)$") || s.StartsWith("Border") || !s.Contains(":")) { Line(s); return; }
        if (Console.IsOutputRedirected) return;                              // how far a download is: one line that counts
        Console.Write("\r" + s + "   ");
        counting = true;
    }

    // a name, its value and what it is: in columns, long texts under themselves
    static void Table(IEnumerable<string[]> rows, params ConsoleColor?[] colours)
    {
        var all = rows.ToList();
        if (all.Count == 0) return;
        int columns = all.Max(r => r.Length);
        var width = new int[columns];
        for (int i = 0; i < columns - 1; i++) width[i] = Math.Min(44, all.Where(r => r.Length > i).Max(r => (r[i] ?? "").Length));
        foreach (var r in all)
        {
            int at = 2;
            Write("  ", null);
            for (int i = 0; i < r.Length; i++)
            {
                string s = r[i] ?? "";
                var c = i < colours.Length ? colours[i] : null;
                if (i == r.Length - 1) { Wrapped(s, at, c); continue; }
                if (s.Length > width[i]) { Write(s + Environment.NewLine, c); at += width[i] + 2; Write(new string(' ', at), null); continue; }
                Write(s.PadRight(width[i] + 2), c);
                at += width[i] + 2;
            }
        }
    }

    static void Wrapped(string s, int at, ConsoleColor? c)
    {
        int room = Wide - at;
        while (Wide > 0 && room > 10 && s.Length > room)
        {
            int cut = s.LastIndexOf(' ', room);
            if (cut <= 0) break;
            Write(s.Substring(0, cut) + Environment.NewLine + new string(' ', at), c);
            s = s.Substring(cut + 1);
        }
        Write(s + Environment.NewLine, c);
    }

    static bool Really(string question)
    {
        if (sure) return true;
        if (!Talks) throw new Misuse(Lang.X(question) + " " + Lang.X("Add --yes to do it"));
        Write(Lang.X(question) + " " + Lang.X("[y/N]") + " ", ConsoleColor.Yellow);
        string a = (Console.ReadLine() ?? "").Trim().ToLowerInvariant();
        if (a == "y" || a == "yes" || a == "j" || a == "ja") return true;
        Line(Lang.X("Nothing was changed"));
        return false;
    }

    // null: nothing typed, or nobody there
    static string Question(string text)
    {
        if (!Talks) return null;
        Line();
        Write(Lang.X(text) + " ", ConsoleColor.Yellow);
        string a = (Console.ReadLine() ?? "").Trim();
        return a == "" ? null : a;
    }

    static string Secret(string text)
    {
        if (!Talks) throw new Misuse("A password is only taken from the keyboard, so that it does not stand in the history of the shell");
        Write(text + " ", ConsoleColor.Yellow);
        var s = new StringBuilder();
        for (ConsoleKeyInfo k; (k = Console.ReadKey(true)).Key != ConsoleKey.Enter; )
            if (k.Key == ConsoleKey.Backspace) { if (s.Length > 0) s.Length--; } else if (k.Key == ConsoleKey.Escape) { Line(); return ""; } else if (k.KeyChar >= ' ') s.Append(k.KeyChar);
        Line();
        return s.ToString();
    }

    static string Joined(string[] a, int from) { return string.Join(" ", a.Skip(from)).Trim(); }
    static string Word(string[] a, int i) { return a.Length > i ? a[i].ToLowerInvariant() : ""; }
    static void Need(string[] a, int count, string use) { if (a.Length < count) throw new Misuse(Lang.X("Type") + ": mado " + use); }

    static bool OnOff(string s, bool now)
    {
        if (s == "toggle") return !now;
        if (s == "on" || s == "yes" || s == "true" || s == "1") return true;
        if (s == "off" || s == "no" || s == "false" || s == "0") return false;
        throw new Misuse(string.Format(Lang.X("\"{0}\" does not fit. Possible: {1}"), s, "on | off | toggle"));
    }

    // out of a list: the name, its number, or its beginning
    static T One<T>(List<T> all, Func<T, string> name, string typed)
    {
        string low = typed.Trim().ToLowerInvariant();
        int n;
        var same = all.Where(x => name(x).ToLowerInvariant() == low || MadoSettings.Slug(name(x)) == low).ToList();
        if (same.Count > 0) return same[0];
        if (int.TryParse(low, out n) && n >= 1 && n <= all.Count) return all[n - 1];
        var some = all.Where(x => name(x).ToLowerInvariant().StartsWith(low) || MadoSettings.Slug(name(x)).StartsWith(low)).ToList();
        if (low != "" && some.Count == 1) return some[0];
        if (all.Count == 0) throw new InvalidOperationException("There are none");
        throw new Misuse(string.Format(Lang.X("\"{0}\" does not fit. Possible: {1}"), typed, string.Join(", ", (some.Count > 1 ? some : all).Select(name))));
    }

    // ================================================================ help
    static void Overview()
    {
        Write("mado", ConsoleColor.Yellow);
        Line("  madomakase " + Updates.Installed + ", " + Lang.X("from the terminal"));
        Head("How it works");
        string on = JustBar.On ? "bar" : "windows", one = on + (JustBar.On ? " height" : " gap");
        Table(new[] {
            new[] { "mado <command> /?", Lang.X("Everything about one command, with all it takes") },
            new[] { "mado " + on, Lang.X("The settings of that command and how they are now") },
            new[] { "mado " + one, Lang.X("Only the value, for scripts") },
            new[] { "mado " + one + (JustBar.On ? " 34" : " 12"), Lang.X("Changes it at once, as in Settings") } }, ConsoleColor.Cyan);
        Head("Commands");
        Table(Here.Select(c => new[] { c.Name, Lang.X(c.Text) }), ConsoleColor.Cyan);
        Line();
        Grey(Lang.X("The beginning of a name is enough where only one fits. In scripts --yes answers questions."));
    }

    static bool Help_(string[] a)
    {
        if (a.Length == 0) { Overview(); return true; }
        if (Word(a, 0) != "all") { Explain(Named(a[0]), a.Length > 1 ? a[1] : null); return true; }
        Overview();
        foreach (var c in Here) { Line(); Line(new string('-', 60)); Explain(c, null); }
        return true;
    }

    static void Explain(Cmd c, string setting)
    {
        if (setting != null && c.Page != null)
        {
            var one = MadoSettings.Of(c.Page).FirstOrDefault(s => s.Name == setting.ToLowerInvariant());
            if (one != null) { ExplainOne(c, one); return; }
        }
        Write("mado " + c.Name, ConsoleColor.Yellow);
        Line("  " + Lang.X(c.Text));
        if (c.Also.Length > 0) Grey("  " + Lang.X("also") + ": " + string.Join(", ", c.Also));
        var use = Uses(c);
        if (use.Length > 0)
        {
            Line();
            for (int i = 0; i < use.Length; i += 2) { Write("  mado " + use[i] + Environment.NewLine, ConsoleColor.Cyan); Write("      ", null); Wrapped(Lang.X(use[i + 1]), 6, null); }
        }
        if (c.Page == null) return;
        var all = MadoSettings.Of(c.Page);
        if (all.Count == 0) { Line(); Line(Lang.X("There is nothing to set here now")); return; }
        Head("Settings");
        Grey("  mado " + c.Name + " <" + Lang.X("setting") + "> [" + Lang.X("value") + "]");
        Line();
        foreach (var s in all)
        {
            string can = s.Allowed;
            if (can.Length > 110 && s.Choices.Count > 4) can = string.Join(" | ", s.Choices.Take(4).Select(x => x.Name)) + " | ...  (" + Lang.X("all") + ": mado " + c.Name + " " + s.Name + " /?)";
            Write("  " + s.Name + " ", ConsoleColor.Cyan);
            Wrapped(can, 3 + s.Name.Length, null);
            Write("      ", null);
            Wrapped(About(s), 6, null);
            Grey("      " + Lang.X("now") + ": " + (s.Value == "" ? "-" : s.Value) + (s.Enabled ? "" : "  (" + Lang.X("cannot be changed at the moment") + ")"));
        }
    }

    static string About(Setting s) { return Lang.X(s.Label) + (string.IsNullOrEmpty(s.Hint) ? "" : ". " + Lang.X(s.Hint)); }

    static void ExplainOne(Cmd c, Setting s)
    {
        Write("mado " + c.Name + " " + s.Name, ConsoleColor.Yellow);
        Line(" " + (s.Choices.Count > 6 ? "<" + Lang.X("value") + ">" : s.Allowed));
        Write("  ", null);
        Wrapped(About(s), 2, null);
        Grey("  " + Lang.X("now") + ": " + (s.Value == "" ? "-" : s.Value));
        if (s.Control is Toggle || s.Choices.Count == 0) return;
        Line();
        Table(s.Choices.Select(x => new[] { (x.Name == s.Value ? "* " : "  ") + x.Name, Lang.X(x.Text ?? "") + (string.IsNullOrEmpty(x.Hint) ? "" : "  " + Lang.X(x.Hint)) }), ConsoleColor.Cyan);
    }

    // ================================================================ settings of a page
    static void Settings_(Cmd c, string[] a)
    {
        if (c.Page == null) throw new Misuse((a.Length > 0 ? string.Format(Lang.X("\"{0}\" is not known here."), a[0]) + " " : "") + Lang.X("What is possible") + ": mado " + c.Name + " /?");
        var all = MadoSettings.Of(c.Page);
        if (a.Length == 0)
        {
            Show(all);
            if (all.Count == 0) Line(Lang.X("There is nothing to set here now"));
            Line();
            Grey(string.Format(Lang.X("What each one does and takes: {0}"), "mado " + c.Name + " /?"));
            return;
        }
        string name = a[0].ToLowerInvariant();
        if (c.Name == "ai") name = name == "provider" ? "agent" : name == "service" ? "default" : name;          // as they were called up to 0.8.9
        var s = all.FirstOrDefault(x => x.Name == name);
        if (s == null && MadoSettings.Away(c.Page, name)) throw new InvalidOperationException(MadoSettings.Theirs);
        var some = all.Where(x => x.Name.StartsWith(name)).ToList();
        if (s == null && some.Count == 1) s = some[0];
        if (s == null) throw new Misuse(string.Format(Lang.X("There is no setting \"{0}\" here."), a[0]) + " " + (some.Count > 1 ? Lang.X("Do you mean") + ": " + string.Join(", ", some.Select(x => x.Name)) : Lang.X("What is possible") + ": mado " + c.Name + " /?"));
        if (a.Length == 1) { Line(s.Value); return; }
        Put(c.Page, s, Joined(a, 1));
    }

    static void Put(string page, Setting s, string to)
    {
        string was = s.Value, name = s.Name;
        // the page says "Gap between windows 9 px": the line below does, too. Longer ones have more to say
        var said = new List<string>();
        var tell = Page.Status;
        Page.Status = (t, bad) => { t = Lang.X(t ?? ""); if (bad) tell(t, true); else if (t.Length > 45 && !said.Contains(t)) said.Add(t); };
        string wrong;
        try { wrong = MadoSettings.Set(page, s, to); } finally { Page.Status = tell; }
        if (wrong != null) throw new Misuse(wrong);
        if (failed) return;
        // the page may have filled itself anew: it is asked again
        string now = s.Value;
        try { var again = MadoSettings.Of(page).FirstOrDefault(x => x.Name == name); if (again != null) now = again.Value; } catch (Exception) { }
        if (was == now) Line(name + ": " + (now == "" ? "-" : now) + "  (" + Lang.X("as before") + ")");
        else { Write(name + ": ", ConsoleColor.Cyan); Line((was == "" ? "-" : was) + " -> " + (now == "" ? "-" : now)); }
        foreach (string t in said) Grey(t);
    }

    static void Show(List<Setting> all) { Table(all.Select(s => new[] { s.Name, s.Value == "" ? "-" : s.Value, Lang.X(s.Label) }), ConsoleColor.Cyan, null, ConsoleColor.Gray); }

    static bool List_(string[] a)
    {
        string word = Joined(a, 0).ToLowerInvariant();
        bool any = false;
        foreach (var c in Here.Where(x => x.Page != null))
        {
            var some = MadoSettings.Of(c.Page).Where(s => word == "" || (c.Name + " " + s.Name + " " + s.Label + " " + About(s)).ToLowerInvariant().Contains(word)).ToList();
            if (some.Count == 0) continue;
            any = true;
            Head("mado " + c.Name);
            Show(some);
        }
        if (!any) Line(Lang.X("Nothing found"));
        return true;
    }

    // ================================================================ themes, font, wallpaper
    static List<KeyValuePair<string, string>> Themes()
    {
        var root = Json.ReadFile(Path.Combine(Sys.ThemeDir, "themes.json"));
        return (Json.Obj(Json.Get(root, "themes")) ?? root).Where(t => !t.Key.StartsWith("$") && !t.Key.StartsWith("_")).Select(t => new KeyValuePair<string, string>(t.Key, Json.Get(t.Value, "title") as string ?? t.Key)).ToList();
    }

    static string ThemeNow { get { try { return Json.Get(Json.ReadFile(Path.Combine(Sys.ThemeDir, "current.json")), "theme") as string ?? ""; } catch { return ""; } } }

    static bool Theme_(string[] a)
    {
        var all = Themes();
        string now = ThemeNow, want = Joined(a, 0);
        if (a.Length == 0)
        {
            Table(all.Select((t, i) => new[] { (t.Key == now ? "* " : "  ") + (i + 1).ToString().PadLeft(2), t.Key, t.Value }), ConsoleColor.Gray, ConsoleColor.Cyan);
            want = Question("Which one? Its name or number, Enter: leave it as it is");
            if (want == null) { if (!Talks) { Line(); Grey(Lang.X("Change it: mado theme <name>")); } return true; }
        }
        // "mado theme browsers off" is a setting
        else if (a.Length <= 2 && !all.Any(t => t.Key.StartsWith(want.ToLowerInvariant())) && "browsers font".Split(' ').Any(x => x == a[0].ToLowerInvariant())) return false;
        KeyValuePair<string, string> to;
        try { to = One(all, t => t.Key, want); }
        catch (Misuse) { to = all.FirstOrDefault(t => t.Value.ToLowerInvariant() == want.ToLowerInvariant()); if (to.Key == null) throw; }
        if (to.Key == now) { Line(string.Format(Lang.X("{0} is in use already"), to.Value)); return true; }
        Line(string.Format(Lang.X("Applying {0}..."), to.Value));
        string error = "";
        var missed = new List<string>();                                     // programs whose files could not be changed
        using (var p = new Process { StartInfo = new ProcessStartInfo(Trusted.Pwsh, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + Path.Combine(Sys.ThemeDir, "Set-MadomakaseTheme.ps1") + "\" -Theme " + to.Key) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } })
        {
            p.OutputDataReceived += (o, e) => { if ((e.Data ?? "").Contains(": not changed, ")) missed.Add(e.Data.Trim()); };       // all of it is read, or it would wait for us
            p.ErrorDataReceived += (o, e) => { string l = Regex.Replace(e.Data ?? "", @"\x1b\[[0-9;]*m", "").Trim(' ', '|'); if (l != "" && !l.StartsWith("~") && !l.StartsWith("+")) error = l; };
            p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine(); p.WaitForExit();
        }
        foreach (var l in missed) Line(l);
        if (ThemeNow != to.Key) throw new InvalidOperationException(Lang.X("That did not work") + (error == "" ? "" : ": " + error));
        Line(Lang.X("Theme") + ": " + to.Value);
        return true;
    }

    static bool Font_(string[] a)
    {
        var s = MadoSettings.Of("themes").First(x => x.Name == "font");
        string want = Joined(a, 0);
        if (a.Length == 0)
        {
            Table(s.Choices.Select((f, i) => new[] { (f.Name == s.Value ? "* " : "  ") + (i + 1).ToString().PadLeft(2), f.Name, Lang.X(f.Hint ?? "") }), ConsoleColor.Gray, ConsoleColor.Cyan);
            want = Question("Which one? Its name or number, Enter: leave it as it is");
            if (want == null) { if (!Talks) { Line(); Grey(Lang.X("Change it: mado font <name>")); } return true; }
        }
        Put("themes", s, One(s.Choices, f => f.Name, want).Name);
        return true;
    }

    static bool Wallpaper_(string[] a)
    {
        string what = Word(a, 0);
        var s = HelperSettings.Load();
        if (what == "next") { if (!Wallpaper.Next()) throw new InvalidOperationException("There is no other picture"); Line(Path.GetFileNameWithoutExtension(Wallpaper.Current)); return true; }
        if (what == "list")
        {
            string now = Wallpaper.Current;
            var all = Wallpaper.List(Wallpaper.From(s));
            if (all.Count == 0) Line(Lang.X("None on this PC yet"));
            Table(all.Select((f, i) => new[] { (string.Equals(f, now, StringComparison.OrdinalIgnoreCase) ? "* " : "  ") + (i + 1).ToString().PadLeft(2), Path.GetFileNameWithoutExtension(f) }), ConsoleColor.Gray, ConsoleColor.Cyan);
            return true;
        }
        if (what == "sign-in" || what == "signin")
        {
            Need(a, 2, "wallpaper sign-in <desktop | restore | picture>");
            if (Word(a, 1) == "restore") { Tell(SignIn.Restore(false) ? "The sign-in screen is as it was before" : "There is no picture from before", false); return true; }
        }
        if (what == "set" || what == "sign-in" || what == "signin")
        {
            Need(a, 2, "wallpaper set <picture>");
            string want = Joined(a, 1), file = null;
            if (what != "set" && Word(a, 1) == "desktop") want = Wallpaper.Current;
            try { file = Trusted.Full(want); } catch { }
            if (file == null || !File.Exists(file)) file = One(Wallpaper.List(Wallpaper.From(s)), Path.GetFileNameWithoutExtension, want);
            else if (!Regex.IsMatch(file, @"\.(jpe?g|png|bmp|webp)$", RegexOptions.IgnoreCase)) throw new Misuse("Only pictures: jpg, png, bmp or webp");
            if (what == "set") Wallpaper.Show(file, true); else SignIn.Set(file);
            Line(Path.GetFileNameWithoutExtension(file));
            return true;
        }
        if (what == "add")
        {
            Need(a, 2, "wallpaper add <file> ...");
            // PowerShell and cmd leave *.jpg as it is
            var files = a.Skip(1).SelectMany(f => f.IndexOfAny(new[] { '*', '?' }) < 0 ? new[] { Trusted.Full(f) } : Directory.GetFiles(Trusted.Full(Path.GetDirectoryName(f) == "" ? "." : Path.GetDirectoryName(f)), Path.GetFileName(f)).Where(x => Regex.IsMatch(x, @"\.(jpe?g|png|bmp|webp)$", RegexOptions.IgnoreCase)).ToArray()).ToList();
            foreach (var f in files) if (!File.Exists(f) || !Regex.IsMatch(f, @"\.(jpe?g|png|bmp|webp)$", RegexOptions.IgnoreCase)) throw new Misuse(string.Format(Lang.X("There is no picture {0}"), f));
            int n = Wallpaper.Add(files).Count;
            Line(n == 0 ? Lang.X("They are there already") : Lang.X(n + " added"));
            return true;
        }
        if (what == "fetch")
        {
            int missing = Wallpaper.Missing();
            if (missing == 0) { Line(Lang.X("All there")); return true; }
            Line(Lang.X("Fetching the theme's pictures..."));
            Sys.Run(Trusted.Pwsh, "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(Sys.ThemeDir, "Set-MadomakaseTheme.ps1") + "\" -FetchBackgrounds");
            Tell(Wallpaper.Missing() == 0 ? "All there" : "Some could not be fetched", Wallpaper.Missing() > 0);
            return true;
        }
        return false;
    }

    // ================================================================ the bar
    static bool Bar_(string[] a)
    {
        string what = Word(a, 0);
        if (!new[] { "widgets", "widget", "show", "hide", "move" }.Contains(what)) return false;
        var known = BarPage.Catalog.Concat(BarConfig.OwnWidgets()).ToList();
        var l = Json.ReadFile(HelperSettings.LayoutFile);
        Func<string, List<object>> part = p => Json.List(Json.Get(l, p)).ToList();
        var hidden = part("hidden");
        if (what.StartsWith("widget"))
        {
            foreach (string p in BarOrder.Parts)
            {
                Head(p);
                Table(part(p).OfType<string>().Where(id => known.Any(k => k[0] == id)).Select((id, i) => new[] { id, hidden.Contains(id) ? "off" : "on", Lang.X(known.First(k => k[0] == id)[1]) }), ConsoleColor.Cyan, null, ConsoleColor.Gray);
            }
            var others = known.Where(k => !BarOrder.Parts.Any(p => part(p).Contains(k[0]))).ToList();
            if (others.Count > 0) { Head("not on the bar"); Table(others.Select(k => new[] { k[0], "off", Lang.X(k[1]) }), ConsoleColor.Cyan, null, ConsoleColor.Gray); }
            return true;
        }
        Need(a, 2, "bar " + what + " <" + Lang.X("widget") + ">" + (what == "move" ? " <left | center | right> [" + Lang.X("place") + "]" : ""));
        // also by the name it has in Settings: "clock" is "time"
        string w = (known.FirstOrDefault(k => new[] { k[1], Lang.X(k[1]) }.Any(x => MadoSettings.Slug(x) == MadoSettings.Slug(a[1]))) ?? One(known, k => k[0], a[1]))[0];
        if (what != "move") { Features.Set(new Features.Feature { Widget = w }, what == "show"); Line(w + ": " + (what == "show" ? "on" : "off")); return true; }
        Need(a, 3, "bar move " + w + " <left | center | right> [" + Lang.X("place") + "]");
        string to = One(BarOrder.Parts.ToList(), p => p, a[2]);
        int place = int.MaxValue;
        if (a.Length > 3 && (!int.TryParse(a[3], out place) || place < 1)) throw new Misuse("The place is a number from 1 on");
        foreach (string p in BarOrder.Parts) l[p] = part(p).Where(x => x as string != w).ToList();
        var list = part(to);
        list.Insert(Math.Min(list.Count, place - 1), w);
        l[to] = list;
        l["hidden"] = hidden.Where(x => x as string != w).ToList();
        Json.WriteFile(HelperSettings.LayoutFile, l);
        BarConfig.Write();
        Line(w + ": " + to + " " + (list.IndexOf(w) + 1));
        return true;
    }

    // ================================================================ workspaces
    static bool Workspaces_(string[] a)
    {
        string name = Word(a, 0);
        if (name == "tiling") { Settings_(Named("modes"), a); return true; }                 // it was here up to 0.8.11
        if (name == "this")
        {
            var shown = GlazeIpc.Monitors().FirstOrDefault(m => Json.Bool(Json.Get(m, "hasFocus"), false));
            name = shown == null ? null : Json.Get(Json.List(Json.Get(shown, "children")).FirstOrDefault(w => Json.Bool(Json.Get(w, "isDisplayed"), false)), "name") as string;
            if (name == null) throw new InvalidOperationException("GlazeWM is not running.");
        }
        else if (!Regex.IsMatch(name, @"^\d+$")) return false;
        int n;
        if (!int.TryParse(name, out n) || n < 1 || n > 60) throw new Misuse("Workspaces have numbers from 1 to 60");
        name = n.ToString();
        var s = HelperSettings.Load();
        var layouts = new[] { "default" }.Concat(LayoutNames.Ids).ToList();
        string what = Word(a, 1);
        Func<string> layout = () => layouts[WorkspacesPage.OwnLayout(s, name)];
        Func<bool> tiles = () => !WorkspacesPage.Floating(s).Contains(name), sees = () => SeeThrough.Workspace(s, name);
        if (what == "") { Table(new[] { new[] { "layout", layout() }, new[] { "tiling", tiles() ? "on" : "off" }, new[] { "see-through", sees() ? "on" : "off" } }, ConsoleColor.Cyan); return true; }
        what = One(new List<string> { "layout", "tiling", "see-through" }, x => x, what);
        if (a.Length > 2)
        {
            if (what == "layout") WorkspacesPage.SetLayout(s, name, layouts.IndexOf(One(layouts, x => x, a[2])));
            else if (what == "tiling") WorkspacesPage.SetTiling(s, name, OnOff(Word(a, 2), tiles()));
            else SeeThrough.SetWorkspace(s, name, OnOff(Word(a, 2), sees()));
            HelperSettings.Save(s);
        }
        string now = what == "layout" ? layout() : (what == "tiling" ? tiles() : sees()) ? "on" : "off";
        Line(a.Length > 2 ? Lang.X("Workspace " + name) + ", " + what + ": " + now : now);
        return true;
    }

    // ================================================================ shortcuts
    static Binding Combo(string typed)
    {
        var b = Shortcuts.Parse(typed);
        if (b == null) throw new Misuse(string.Format(Lang.X("\"{0}\" are no keys. Type them like win+shift+g, ctrl+alt+f5 or win+left"), typed));
        return b;
    }

    static bool Keys_(string[] a)
    {
        string what = Word(a, 0);
        var all = Keybinds.Load();
        var was = all.ToList();
        if (what == "actions")
        {
            string word = Joined(a, 1).ToLowerInvariant();
            foreach (var g in Keybinds.Catalog.Where(x => (x.Group + " " + x.Name + " " + Lang.X(x.Name)).ToLowerInvariant().Contains(word)).GroupBy(x => x.Group)) { Head(g.Key); foreach (var x in g) Line("  " + Lang.X(x.Name)); }
            return true;
        }
        if (what == "restore")
        {
            string bak = HelperSettings.GlazeConfig + ".bak";
            if (!File.Exists(bak)) { Line(Lang.X("Nothing changed yet")); return true; }
            if (!Really("GlazeWM's whole configuration goes back to before the first change in Settings, also gaps and rules. Really?")) return true;
            using (new InTurn("Config")) File.Copy(bak, HelperSettings.GlazeConfig, true);
            Sys.Glaze("wm-reload-config");
            Line(Lang.X("Shortcuts restored to how they were before the first change"));
            return true;
        }
        if (what == "remove" || what == "add")
        {
            Need(a, what == "add" ? 3 : 2, what == "add" ? "keys add <" + Lang.X("keys") + "> <" + Lang.X("action") + ">" : "keys remove <" + Lang.X("keys") + ">");
            var b = Combo(a[1]);
            var there = all.FirstOrDefault(x => x.Combo == b.Combo);
            if (what == "remove")
            {
                if (there == null) throw new InvalidOperationException(string.Format(Lang.X("{0} is not in use"), b.Pretty));
                all.Remove(there);
            }
            else
            {
                string text = Joined(a, 2);
                var known = Keybinds.Catalog.FirstOrDefault(x => x.Name.ToLowerInvariant() == text.ToLowerInvariant() || Lang.X(x.Name).ToLowerInvariant() == text.ToLowerInvariant());
                if (known == null && !Regex.IsMatch(text, "^(shell-exec|close|focus|ignore|move|move-workspace|position|resize|size|set-[a-z-]+|toggle-[a-z-]+|adjust-borders|wm-[a-z-]+)( |$)")) throw new Misuse(string.Format(Lang.X("There is no action \"{0}\". All of them: mado keys actions"), text));
                b.Command = known != null ? known.Command : text;
                string no = Shortcuts.Reserved(b);
                if (no != null) throw new Misuse(b.Pretty + ": " + Lang.X(no));
                var asleep = Keybinds.Sleeping.FirstOrDefault(x => x.Combo == b.Combo);
                if (asleep != null) throw new InvalidOperationException(string.Format(Lang.X("{0} belongs to \"{1}\", which is switched off right now."), b.Pretty, Lang.X(Keybinds.Describe(asleep.Command))));
                if (there != null && there.Command == b.Command) { Line(b.Pretty + "  (" + Lang.X("as before") + ")"); return true; }
                if (there != null && !Really(string.Format(Lang.X("{0} is already used for \"{1}\". Replace it?"), b.Pretty, Lang.X(Keybinds.Describe(there.Command))))) return true;
                if (there != null) all.Remove(there);
                all.Add(b);
            }
            Keybinds.Save(all, was);
            Sys.Glaze("wm-reload-config");
            Line(what == "remove" ? string.Format(Lang.X("Removed {0}"), b.Pretty) : b.Pretty + " = " + Lang.X(Keybinds.Describe(b.Command)));
            return true;
        }
        string find = Joined(a, 0).ToLowerInvariant();
        var some = all.Where(b => find == "" || b.Pretty.ToLowerInvariant().Contains(find) || b.Combo.Contains(find) || (Keybinds.Describe(b.Command) + " " + Keybinds.Shown(b.Command)).ToLowerInvariant().Contains(find)).ToList();
        if (some.Count == 0) Line(Lang.X("No shortcuts match."));
        Table(some.Select(b => new[] { b.Pretty, Keybinds.Shown(b.Command) }), ConsoleColor.Cyan);
        return true;
    }

    // ================================================================ AI
    // mado ai files | get | put: a folder that was given stands beside the user's own files, by its name
    static bool AiFiles_(string what, string[] a)
    {
        if (what != "files" && a.Length < 2) throw new Misuse(what == "get" ? "ai get <file> [folder]" : "ai put <file> [folder there] [replace]");
        bool replace = what == "put" && a.Length > 2 && Word(a, a.Length - 1) == "replace";
        string way = (what == "put" ? a.Length > (replace ? 3 : 2) ? a[2] : "" : a.Length > 1 ? a[1] : "").Replace('\\', '/').Trim('/'), where = "";
        var top = AiServer.List("", "");
        string first = way.Split('/')[0];
        if (top.Folders.Any(f => f.Key == first) && !top.Items.Any(i => i.Name == first)) { where = first; way = way.Substring(first.Length).TrimStart('/'); }
        using (var never = new System.Threading.ManualResetEvent(false))
        {
            if (what == "files")
            {
                var l = way == "" && where == "" ? top : AiServer.List(where, way);
                var rows = l.Folders.Select(f => new[] { f.Key + "/", "", "", Lang.X(f.Value ? "a folder of the server" : "a folder of the server, only to read") }).Concat(l.Items.Select(i => i.Dir ? new[] { i.Name + "/", "", "", "" } : new[] { i.Name, i.Size.ToString("N0"), i.At.ToString("g"), "" })).ToList();
                if (rows.Count == 0) Line(Lang.X("There are none")); else Table(rows, ConsoleColor.Cyan, ConsoleColor.Gray, ConsoleColor.Gray, null);
            }
            else if (what == "get")
            {
                string to = a.Length > 2 ? Trusted.Full(Joined(a, 2).Trim('"')) : Updates.Downloads;
                if (!Directory.Exists(to)) throw new InvalidOperationException("There is no folder " + to);
                Line(AiServer.Get(where, way, to, null, never));
            }
            else
            {
                string file = Trusted.Full(a[1].Trim('"')), name = Path.GetFileName(file);
                if (!File.Exists(file)) throw new InvalidOperationException("There is no file " + file);
                try { AiServer.Put(where, way == "" ? name : way + "/" + name, file, replace, null, never); }
                catch (AiServer.Taken) { throw new InvalidOperationException(Lang.X("There is one with this name already. To replace it, add: replace")); }
                Line(Lang.X("Added. The AI can use it now"));
            }
        }
        return true;
    }

    static bool Ai_(string[] a)
    {
        string what = Word(a, 0);
        if (what == "forget")
        {
            int n = AiHistory.Count;
            if (n == 0) { Line(Lang.X("There are none")); return true; }
            if (!Really(string.Format(Lang.X("Delete {0} conversations?"), n))) return true;
            string current = null;
            try { current = Json.Get(Json.ReadFile(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "ai-answer.json")), "id") as string; } catch { }
            AiHistory.DeleteAll(current);
            Line(Lang.X("The earlier conversations are deleted"));
            return true;
        }
        if (what == "open" || what == "default" && a.Length > 1)
        {
            // also one that is not among those to choose from: as the default it is
            Ai.Provider p = null;
            if (a.Length > 1)
            {
                string who = Word(a, 1);
                p = Ai.All.FirstOrDefault(x => x.Id == who || MadoSettings.Slug(x.Name) == who);
                if (p == null) throw new Misuse(string.Format(Lang.X("\"{0}\" does not fit. Possible: {1}"), who, string.Join(" | ", Ai.All.Select(x => x.Id))));
            }
            if (what == "open") { Helper("--ai open" + (p == null ? "" : " " + p.Id)); return true; }
            var s = HelperSettings.Load();
            if (Ai.Picked(s)) Ai.SetPicks(s, Ai.All.Where(x => x == p || Ai.Picks(s, null).Contains(x)).ToList());
            Ai.SetDefault(s, p.Id);
            HelperSettings.Save(s);
            Line("default: " + p.Id);
            return true;
        }
        if ((what == "files" || what == "get" || what == "put") && MadoServer.On) return AiFiles_(what, a);
        if (what != "secure-folder" && what != "secure-more") return false;
        if (Ai.Server(HelperSettings.Load()) != "") throw new InvalidOperationException(MadoSettings.Theirs);
        var r = AiSandbox.Load(HelperSettings.Load());
        Func<int, string> folder = from =>
        {
            string f = Trusted.Full(Joined(a, from).Trim('"')).TrimEnd('\\');
            if (!Directory.Exists(f)) throw new InvalidOperationException("There is no folder " + f);
            if (!AiSandbox.FolderFits(f)) throw new InvalidOperationException("Choose a folder on a drive of this PC, not a whole drive");
            return f;
        };
        Action<string> twice = f => { if (f != null) throw new InvalidOperationException(Lang.X("It has this folder already, or a part of it:") + " " + f); };
        if (what == "secure-folder")
        {
            if (a.Length == 1) { Line(r.Folder); return true; }
            string to = Word(a, 1) == "standard" ? AiSandbox.Standard : folder(1);
            foreach (var m in r.More) if (AiSandbox.Overlaps(new AiSandbox.Rules { Folder = m.Folder }, to) != null) twice(m.Folder);
            r.Folder = to;
            // it may read there, but no more: programs start from that place
            if (r.Use != "read" && !AiSandbox.WriteOk(to)) { r.Use = "read"; Line(Lang.X("It may only read there")); }
            AiSandbox.Save(r);
            Line("secure-folder: " + to);
            return true;
        }
        string how = Word(a, 1);
        if (how == "add" && a.Length > 2)
        {
            bool change = a.Length > 3 && Word(a, a.Length - 1) == "change";
            if (change) a = a.Take(a.Length - 1).ToArray();
            string f = folder(2);
            twice(AiSandbox.Overlaps(r, f));
            if (change && !AiSandbox.WriteOk(f)) { change = false; Line(Lang.X("It may only read there")); }
            r.Add(f, change);
        }
        else if (how == "remove" && a.Length > 2)
        {
            string f = Joined(a, 2).Trim('"').TrimEnd('\\');
            if (r.More.RemoveAll(m => m.Folder.Equals(f, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(m.Folder).Equals(f, StringComparison.OrdinalIgnoreCase)) == 0) throw new InvalidOperationException("There is no folder " + f);
        }
        else if (how != "") throw new Misuse("mado ai secure-more add <folder> [change] | remove <folder>");
        if (how != "") AiSandbox.Save(r);
        if (r.More.Count == 0) Line(Lang.X("None: it sees nothing else of this PC"));
        else Table(r.More.Select(m => new[] { m.Folder, Lang.X(m.Write ? "Change files" : "Only read") }), ConsoleColor.Cyan);
        return true;
    }
    // ================================================================ sound, light, network
    static bool Sound_(string[] a)
    {
        string what = Word(a, 0);
        if (what == "")
        {
            for (int flow = 0; flow < 2; flow++)
            {
                Head(flow == Audio.Output ? "Output" : "Input");
                int v = -1;
                try { v = Audio.GetVolume(flow); } catch { }
                if (v < 0) { Line("  " + Lang.X("No device")); continue; }
                Line("  " + Lang.X("Volume") + " " + v + " %" + (Audio.GetMute(flow) ? ", " + Lang.X("muted") : ""));
                Table(Audio.Devices(flow).Select((d, i) => new[] { (d.IsDefault ? "* " : "  ") + (i + 1), d.Name }), ConsoleColor.Gray, ConsoleColor.Cyan);
            }
            Head("Notifications");
            Show(MadoSettings.Of("sound"));
            return true;
        }
        int side = what.StartsWith("input") || what.StartsWith("mic") ? Audio.Input : Audio.Output;
        string to = Joined(a, 1);
        // "mado sound 30"
        if (Regex.IsMatch(what, @"^[+-]?\d+$")) { to = what; what = "volume"; }
        if (what == "volume" || what == "input-volume")
        {
            int now = Audio.GetVolume(side);
            if (now < 0) throw new InvalidOperationException("No device");
            if (to != "")
            {
                var m = Regex.Match(to, @"^([+-]?)(\d{1,3}) ?%?$");
                if (!m.Success) throw new Misuse(string.Format(Lang.X("\"{0}\" does not fit. Possible: {1}"), to, "0 - 100 | +5 | -5"));
                int n = int.Parse(m.Groups[2].Value);
                Audio.SetVolume(side, Math.Max(0, Math.Min(100, m.Groups[1].Value == "+" ? now + n : m.Groups[1].Value == "-" ? now - n : n)));
            }
            Line(Audio.GetVolume(side).ToString());
            return true;
        }
        if (what == "mute" || what == "input-mute")
        {
            if (to != "") Audio.SetMute(side, OnOff(to.ToLowerInvariant(), Audio.GetMute(side)));
            Line(Audio.GetMute(side) ? "on" : "off");
            return true;
        }
        if (what != "output" && what != "input") return false;
        var all = Audio.Devices(side);
        if (to == "") { Table(all.Select((d, i) => new[] { (d.IsDefault ? "* " : "  ") + (i + 1), d.Name }), ConsoleColor.Gray, ConsoleColor.Cyan); return true; }
        var one = One(all, d => d.Name, to);
        if (!one.IsDefault) Audio.SetDefault(one.Id);
        Line(one.Name);
        return true;
    }

    // the helper has the commands of the widgets already. Its exit code
    static int Helper(string args)
    {
        using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Sys.HelperDir, "MadomakaseHelper.exe"), args) { UseShellExecute = false, CreateNoWindow = true }))
        {
            if (!p.WaitForExit(60000)) throw new InvalidOperationException("MadomakaseHelper does not answer");
            return p.ExitCode;
        }
    }
    static object State(string file) { try { return Json.ReadFile(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), file)); } catch { return null; } }

    static void Did(int code, string use)
    {
        if (code == 2) throw new Misuse(Lang.X("Type") + ": mado " + use);
        if (code != 0) throw new InvalidOperationException("That did not work");
    }

    // ---- alarms, timers and the stopwatch: Timers.cs in the helper has the times. What they are for goes there in a file
    static int AskTimer(params object[] what)
    {
        var ask = new Dictionary<string, object>();
        for (int i = 0; i < what.Length; i += 2) ask[(string)what[i]] = what[i + 1];
        Json.WriteFile(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "timers-ask.json"), new Dictionary<string, object> { { "asks", new List<object> { ask } } });
        return Helper("--timer do");
    }
    static List<object> TimerList(string kind) { return Json.List(Json.Get(State("timers.json"), kind)); }
    static double Since { get { return (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; } }
    static string Clock(double ms) { var t = TimeSpan.FromSeconds(Math.Ceiling(Math.Max(0, ms) / 1000)); return (t.TotalHours >= 1 ? (int)t.TotalHours + ":" + t.Minutes.ToString("00") : t.Minutes.ToString()) + ":" + t.Seconds.ToString("00"); }
    static bool Rings(object o) { return Json.Num(Json.Get(o, "rang"), 0) > 0; }
    static object Numbered(List<object> all, string[] a, string use)
    {
        int number;
        if (a.Length != 2 || !int.TryParse(a[1], out number) || number < 1 || number > all.Count) throw new Misuse(Lang.X("Type") + ": mado " + use);
        return Json.Get(all[number - 1], "id");
    }
    static bool StopRinging()
    {
        if (!TimerList("alarms").Concat(TimerList("timers")).Any(Rings)) Line(Lang.X("Nothing rings"));
        else { Did(AskTimer("do", "stop"), "timer stop"); Line(Lang.X("Done")); }
        return true;
    }

    static bool Alarm_(string[] a)
    {
        string what = Word(a, 0);
        var all = TimerList("alarms");
        if (what == "stop" && a.Length == 1) return StopRinging();
        if (what == "later" && a.Length <= 2)
        {
            int minutes = 10;
            var ringing = all.FirstOrDefault(Rings);
            if (a.Length == 2 && !(int.TryParse(a[1], out minutes) && minutes > 0)) throw new Misuse(Lang.X("Type") + ": mado alarm later [minutes]");
            if (ringing == null) { Line(Lang.X("Nothing rings")); return true; }
            Did(AskTimer("do", "later", "id", Json.Get(ringing, "id"), "minutes", minutes), "alarm later [minutes]");
        }
        else if (what == "on" || what == "off" || what == "remove") Did(AskTimer("do", what, "id", Numbered(all, a, "alarm " + (what == "remove" ? what : "<on | off>") + " <number>")), "alarm " + what + " <number>");
        else if (what != "" && what != "list") Did(AskTimer("do", "alarm", "words", string.Join(" ", a)), "alarm <when> [name]");
        all = TimerList("alarms");
        if (all.Count == 0) { Line(Lang.X("No alarms")); return true; }
        var names = CultureInfo.CurrentCulture.DateTimeFormat;
        Table(all.Select((o, n) =>
        {
            string days = Json.Get(o, "days") as string ?? "";
            return new[] { (n + 1).ToString(), DateTime.Today.Add(TimeSpan.Parse(Json.Get(o, "time") as string)).ToShortTimeString(), Rings(o) ? Lang.X("rings") : Lang.X(Json.Bool(Json.Get(o, "on"), false) ? "on" : "off"),
                days == "" ? Lang.X("Once") : days == "1234567" ? Lang.X("Every day") : days == "12345" ? Lang.X("Weekdays") : days == "67" ? Lang.X("Weekends") : string.Join(", ", days.Select(d => names.AbbreviatedDayNames[(d - '0') % 7].TrimEnd('.'))), Json.Get(o, "text") as string };
        }), ConsoleColor.Cyan, ConsoleColor.Gray, ConsoleColor.Gray, ConsoleColor.Gray, null);
        return true;
    }

    static bool Timer_(string[] a)
    {
        string what = Word(a, 0);
        var all = TimerList("timers");
        if (what == "stop" && a.Length == 1) return StopRinging();
        if (what == "pause" || what == "resume") Did(AskTimer("do", what, "id", a.Length == 1 && all.Count > 0 ? Json.Get(all[0], "id") : Numbered(all, a, "timer " + what + " [number]")), "timer " + what + " [number]");
        else if (what == "remove") Did(AskTimer("do", what, "id", Numbered(all, a, "timer remove <number>")), "timer remove <number>");
        else if (what != "" && what != "list") Did(AskTimer("do", "timer", "words", string.Join(" ", a)), "timer <how long> [name]");
        all = TimerList("timers");
        if (all.Count == 0) { Line(Lang.X("No timers")); return true; }
        Table(all.Select((o, n) =>
        {
            double end = Json.Num(Json.Get(o, "end"), 0);
            return new[] { (n + 1).ToString(), Clock(end > 0 ? end - Since : Json.Num(Json.Get(o, "left"), 0)), Rings(o) ? Lang.X("rings") : end > 0 ? Lang.X("until") + " " + new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(end).ToLocalTime().ToShortTimeString() : Lang.X("Paused"), Json.Get(o, "text") as string };
        }), ConsoleColor.Cyan, ConsoleColor.Gray, ConsoleColor.Gray, null);
        return true;
    }

    static bool Watch_(string[] a)
    {
        string what = Word(a, 0);
        if (what != "") Did(a.Length > 1 ? 2 : AskTimer("do", "watch", "to", what), "stopwatch <start | stop | lap | reset>");
        var w = Json.Get(State("timers.json"), "watch");
        double start = Json.Num(Json.Get(w, "start"), 0), before = 0;
        Func<double, string> exact = ms => Clock(Math.Floor(ms / 1000) * 1000) + CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator + (int)(ms / 100) % 10;
        Line(exact(Json.Num(Json.Get(w, "sum"), 0) + (start > 0 ? Math.Max(0, Since - start) : 0)) + "  " + Lang.X(start > 0 ? "runs" : "stands"));
        Table(Json.List(Json.Get(w, "laps")).Select((l, n) => { double all = Json.Num(l, 0), one = all - before; before = all; return new[] { (n + 1).ToString(), exact(one), exact(all) }; }).ToList(), ConsoleColor.Cyan, null, ConsoleColor.Gray);
        return true;
    }

    static bool Mic_(string[] a)
    {
        string what = Word(a, 0);
        if (what == "") { Line(Json.Bool(Json.Get(State("mic.json"), "muted"), false) ? "off" : "on"); return true; }
        // the messages on the screen are for the shortcut: here the answer stands in the terminal
        if (what == "toggle") what = Json.Bool(Json.Get(State("mic.json"), "muted"), false) ? "on" : "off";
        bool on = OnOff(what, false);
        Did(Helper("--mic " + (on ? "unmute" : "mute")), "mic <on | off | toggle>");
        Line(Lang.X(on ? "Microphones on" : "Microphones off"));
        return true;
    }

    static bool Night_(string[] a)
    {
        string what = Word(a, 0).TrimEnd('%').Trim();
        if (what != "")
        {
            if (!Regex.IsMatch(what, @"^(on|off|toggle|\d{1,3})$")) throw new Misuse(Lang.X("Type") + ": mado night <on | off | toggle | 0 - 100>");
            Did(Helper("--night-light " + what), "night <on | off | toggle | 0 - 100>");
        }
        var s = State("night-light.json");
        if (s == null || Json.Get(s, "error") != null) throw new InvalidOperationException("Windows does not say how the night light is set");
        Line((Json.Bool(Json.Get(s, "on"), false) ? "on" : "off") + ", " + Json.Int(Json.Get(s, "strength"), 0) + " %");
        return true;
    }

    static bool Awake_(string[] a)
    {
        if (a.Length == 0) return false;
        string what = Word(a, 0);
        const string use = "awake <on | off | toggle | minutes>";
        if (what == "display") { Need(a, 2, "awake display <on | off>"); Did(Helper("--caffeine " + (OnOff(Word(a, 1), false) ? "display" : "no-display")), "awake display <on | off>"); }
        else
        {
            if (!Regex.IsMatch(what, @"^(on|off|toggle|\d{1,4})$")) throw new Misuse(Lang.X("Type") + ": mado " + use);
            Did(Helper("--caffeine " + what), use);
        }
        Line(what == "display" ? Lang.X("Saved") : what == "off" ? Lang.X("The PC may sleep again") : what == "toggle" ? Lang.X("Done") : Lang.X("The PC stays awake") + (what == "on" ? "" : ", " + Lang.X(what + " minutes")));
        return true;
    }

    // ---- to-dos: the list and the times are Remind.cs's in the helper. What they say goes there in a file
    static List<object> Reminders()
    {
        Func<object, double> due = i => Json.Num(Json.Get(i, "due"), 0);
        return Json.List(Json.Get(State("reminders.json"), "items")).OrderBy(i => Json.Num(Json.Get(i, "done"), 0) > 0 ? 2 : due(i) > 0 ? 0 : 1).ThenBy(due).ToList();
    }

    static int AskRemind(Dictionary<string, object> what)
    {
        Json.WriteFile(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "reminders-ask.json"), new Dictionary<string, object> { { "asks", new List<object> { what } } });
        return Helper("--remind do");
    }

    static bool Remind_(string[] a)
    {
        var for_ = For(ref a, false);
        string what = Word(a, 0);
        var all = Reminders();
        if (what == "" || what == "list")
        {
            if (all.Count == 0) { Line(Lang.X("The list is empty")); return true; }
            Table(all.Select((i, n) =>
            {
                var due = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Json.Num(Json.Get(i, "due"), 0)).ToLocalTime();
                bool done = Json.Num(Json.Get(i, "done"), 0) > 0;
                string again = Json.Get(i, "repeat") as string ?? "", state = Json.Get(i, "state") as string ?? "";
                bool ai = Json.Bool(Json.Get(i, "ai"), false);
                return new[] { (n + 1).ToString(), done ? Lang.X("done") : Json.Num(Json.Get(i, "due"), 0) == 0 ? "-" : ai && state == "asking" ? Lang.X("at work...") : ai && Json.Bool(Json.Get(i, "held"), false) ? Lang.X("paused") : ai && Json.Bool(Json.Get(i, "offline"), false) ? Lang.X("waits for the network") : ai && state == "missed" ? Lang.X("missed") : ai && state == "" && Json.Bool(Json.Get(i, "away"), false) && due <= DateTime.Now ? Lang.X("with the other PC") : Json.Bool(Json.Get(i, "rang"), false) ? Lang.X("now") : due.Date == DateTime.Today ? due.ToString("t") : due.ToString("ddd ") + due.ToString("g"),
                    again == "" ? Json.Get(i, "rule") as string != null ? Lang.X("Repeats") : "" : Lang.X(again == "daily" ? "Every day" : again == "weekdays" ? "Weekdays" : again == "weekly" ? "Every week" : "Every month"), (ai ? "AI: " : "") + Whose(i) + (Json.Get(i, "text") as string ?? "") };
            }), ConsoleColor.Cyan, ConsoleColor.Gray, ConsoleColor.Gray, null);
            return true;
        }
        if (what == "sync" && a.Length == 1)
        {
            if (TaskSync.Load(HelperSettings.Load()) == null) throw new InvalidOperationException("No server is connected. Settings > Sync Devices");
            Helper("--remind sync");
            string error = Json.Get(Json.Get(State("reminders.json"), "sync"), "error") as string ?? "";
            if (error != "") throw new InvalidOperationException(error);
            Line(Lang.X("The tasks are the same on both sides now"));
            return true;
        }
        if (what == "clear" && a.Length == 1) { Did(AskRemind(new Dictionary<string, object> { { "do", "clear" } }), "tasks clear"); Line(Lang.X("Done")); return true; }
        if ((what == "sound" || what == "events") && a.Length == 2) { bool on = OnOff(Word(a, 1), Json.Bool(Json.Get(State("reminders.json"), what), true)); Did(AskRemind(new Dictionary<string, object> { { "do", what }, { "on", on } }), "tasks " + what + " <on | off>"); Line(Lang.X("Saved")); return true; }
        if (what == "pause" && a.Length <= 2)
        {
            string now = Json.Get(State("reminders.json"), "pause") as string, to = Word(a, 1);
            if (to == "") { Line(now == "always" ? "on" : now == "never" ? "off" : "games"); return true; }
            if (to != "on" && to != "off" && to != "games") throw new Misuse(Lang.X("Type") + ": mado tasks pause <on | off | games>");
            Did(AskRemind(new Dictionary<string, object> { { "do", "pause" }, { "to", to == "on" ? "always" : to == "off" ? "never" : "games" } }), "tasks pause <on | off | games>");
            Line(Lang.X("Saved"));
            return true;
        }
        if (what == "missed" && a.Length <= 2)
        {
            string now = Json.Get(State("reminders.json"), "missed") as string == "ask" ? "ask" : "automatic", to = Word(a, 1);
            if (to == "") { Line(now); return true; }
            if (to != "ask" && to != "automatic" && to != "auto") throw new Misuse(Lang.X("Type") + ": mado tasks missed <automatic | ask>");
            Did(AskRemind(new Dictionary<string, object> { { "do", "missed" }, { "ask", to == "ask" } }), "tasks missed <automatic | ask>");
            Line(Lang.X("Saved"));
            return true;
        }
        int number;
        if ((what == "done" || what == "remove" || what == "later" || what == "answer" || what == "answers" || what == "run" || what == "again") && a.Length > 1 && int.TryParse(a[1], out number))
        {
            if (number < 1 || number > all.Count) throw new InvalidOperationException("The list has no such number");
            if ((what.StartsWith("answer", StringComparison.Ordinal) || what == "again" || what == "run") && !Json.Bool(Json.Get(all[number - 1], "ai"), false)) throw new InvalidOperationException("That is no task for the AI");
            if (what == "run") what = "again";
            if (what.StartsWith("answer", StringComparison.Ordinal))
            {
                var i = all[number - 1];
                string id = Json.Get(i, "id") as string ?? "", said = Json.Get(i, "answer") as string ?? "";
                var kept = Regex.IsMatch(id, @"\A[0-9a-f]{32}\z") ? Json.List(Json.Get(State("task-answers\\" + id + ".json"), "answers")).ToList() : new List<object>();
                if (kept.Count == 0) Line(said == "" ? Lang.X("There is no answer yet") : said);
                foreach (var x in what == "answer" ? kept.Take(1) : kept)
                {
                    Grey(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(Json.Num(Json.Get(x, "at"), 0)).ToLocalTime().ToString("g") + "  " + (Json.Get(x, "by") as string ?? ""));
                    Line(Json.Get(x, "text") as string ?? "");
                    if (what == "answers") Line();
                }
                return true;
            }
            var ask = new Dictionary<string, object> { { "do", what }, { "id", Json.Get(all[number - 1], "id") } };
            int minutes = 10;
            if (what == "later" && a.Length > 2 && !(int.TryParse(a[2], out minutes) && minutes > 0)) throw new Misuse(Lang.X("Type") + ": mado tasks later <number> [minutes]");
            if (what == "later") ask["minutes"] = minutes;
            Did(AskRemind(ask), "tasks " + what + " <number>");
        }
        else if ((what == "ai" || what == "ask") && a.Length > 1)
        {
            if (Ai.Off) throw new InvalidOperationException("AI is switched off. Settings > AI");
            Did(AskRemind(new Dictionary<string, object> { { "do", "add" }, { "words", true }, { "ai", true }, { "text", a[1] }, { "when", string.Join(" ", a.Skip(2)) } }), "tasks ai \"what\" [in 1 h | 20:15 | every day 7:00]");
        }
        else Did(AskRemind(new Dictionary<string, object> { { "do", "add" }, { "for", for_ ?? new List<object>() }, { "words", true }, { "text", a[0] }, { "when", string.Join(" ", a.Skip(1)) } }), "tasks \"what\" [in 20 min | 14:30 | tomorrow 9:00 | every day 9:00]");
        return Remind_(new string[0]);
    }

    static DateTime At(object e, string key) { DateTime t; return DateTime.TryParseExact(Json.Get(e, key) as string, CalendarEdit.Stamp, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out t) ? t : DateTime.MinValue; }
    static void Events(IEnumerable<object> all)
    {
        Table(all.Select(e =>
        {
            DateTime s = At(e, "s"), to = At(e, "e");
            string place = Json.Get(e, "p") as string ?? "";
            return new[] { s.ToString("ddd") + " " + s.ToString("d"), Json.Bool(Json.Get(e, "d"), false) ? Lang.X("all day") : s.ToString("HH:mm") + (to > s ? " - " + (to.Date > s.Date ? to.ToString("ddd") + " " : "") + to.ToString("HH:mm") : ""), (Json.Get(e, "t") as string ?? "") + (place == "" ? "" : "  (" + place + ")") };
        }), ConsoleColor.Cyan, ConsoleColor.Gray, null);
    }

    // "--where Room 2" out of what was typed, up to the next "--"; null: it does not stand there
    static string Option(ref string[] a, string name)
    {
        int at = Array.FindIndex(a, x => x == name);
        if (at < 0) return null;
        var said = a.Skip(at + 1).TakeWhile(x => !x.StartsWith("--", StringComparison.Ordinal)).ToArray();
        if (said.Length == 0) throw new Misuse(string.Format(Lang.X("Something is missing after {0}"), name));
        a = a.Take(at).Concat(a.Skip(at + 1 + said.Length)).ToArray();
        return string.Join(" ", said).Trim();
    }
    // the colour with that meaning in one's own calendar or in the team, or by its name in CSS
    static string EventKind(string said)
    {
        var t = Team.Load();
        var kinds = Calendar.Meanings().Concat(t == null ? new Dictionary<string, string>() : t.Kinds).ToList();
        string c = kinds.Where(k => k.Value.Equals(said, StringComparison.CurrentCultureIgnoreCase)).Select(k => k.Key).FirstOrDefault() ?? Appointment.Colours.FirstOrDefault(x => x == said.ToLowerInvariant());
        if (c == null) throw new InvalidOperationException(string.Format(Lang.X("\"{0}\" is no kind of event. There are: {1}"), said, string.Join(", ", kinds.Count > 0 ? kinds.Select(k => k.Value).Distinct() : (IEnumerable<string>)Appointment.Colours)));
        return c;
    }

    // "--for bob,ada" out of what was typed; null: it does not stand there
    static List<object> For(ref string[] a, bool events)
    {
        int at = Array.FindIndex(a, x => x == "--for");
        if (at < 0) return null;
        if (at + 1 >= a.Length) throw new Misuse(Lang.X("For whom? For example") + ": --for bob,ada");
        var who = Team.Who(string.Join(",", a.Skip(at + 1)), events);
        a = a.Take(at).ToArray();
        return who.Cast<object>().ToList();
    }

    static string Whose(object i) { string who = Json.Get(i, "who") as string ?? ""; var t = who == "" ? null : Team.Load(); var p = t == null ? null : t.With(who); return p == null ? "" : "[" + (p.Me ? Lang.X("work") : p.Name) + "] "; }

    static bool Drives_(string[] a)
    {
        if (a.Length > 2) return false;
        if (!Drives.Can) throw new InvalidOperationException("This PC is not connected to a Madomakase Server: Settings > Sync Devices");
        string what = Word(a, 0);
        if (a.Length == 2) { if (!Drives.Kinds.Contains(what)) return false; Drives.Move(what, a[1]); }
        else if (a.Length == 1) Drives.Switch(OnOff(what, Drives.On));
        else if (Drives.On) Drives.Look(true);
        if (!Drives.On) { Line(Lang.X("The drives are gone. The files stay on the server")); return true; }
        if (Drives.Error != "") throw new InvalidOperationException(Drives.Error);
        var all = Drives.All;
        if (all.Count == 0) Line(Lang.X("The server has no folders for this PC. An administrator can switch them on"));
        else Table(all.Select(d => new[] { d.Letter + ":", d.Kind, Lang.X(d.On ? Drives.Label(d.Kind) : d.Why) }), ConsoleColor.Cyan, ConsoleColor.Gray, ConsoleColor.Gray, null);
        return true;
    }

    static bool Server_(string[] a)
    {
        if (a.Length > 1) return false;
        if (a.Length == 1 && Word(a, 0) == "open" && MadoServer.On) { MadoServer.Open(); return true; }
        if (a.Length == 1 && Word(a, 0) != "open")
        {
            bool to = OnOff(Word(a, 0), MadoServer.On);
            if (to != MadoServer.On) try { SyncPage.WithServer(to); } catch (System.Net.WebException e) { throw new InvalidOperationException(Calendar.Explain(e)); }
        }
        Line(Lang.X(MadoServer.On ? "The parts for Madomakase Server are there" : "The parts for Madomakase Server are hidden. On again: mado server on"));
        return true;
    }

    static bool Phone_(string[] a)
    {
        if (a.Length > 1) return false;
        if (a.Length == 1) Phones.Show(OnOff(Word(a, 0), Phones.There(HelperSettings.Load())));
        var s = HelperSettings.Load();
        Line(Lang.X(Phones.There(s) ? "The parts for your phone are there: Settings > AI > Phones" : "The parts for your phone are hidden, and no phone gets an answer. On again: mado phone on"));
        return true;
    }

    static bool Team_(string[] a)
    {
        var t = Team.Load();
        if (t == null) throw new InvalidOperationException("This server is only for you: there is no team");
        var items = Json.List(Json.Get(State("reminders.json"), "items")).Where(i => (Json.Get(i, "who") as string ?? "") != "" && Json.Num(Json.Get(i, "done"), 0) == 0).ToList();
        if (a.Length == 0)
        {
            Table(t.People.Select(p => new[] { p.Login, p.Name + (p.Me ? " (" + Lang.X("you, at work") + ")" : ""), string.Format(Lang.X("{0} open tasks"), items.Count(i => Json.Get(i, "who") as string == p.Login)) }), ConsoleColor.Cyan, ConsoleColor.Gray, ConsoleColor.Gray, null);
            return true;
        }
        var who = Team.Who(string.Join(" ", a), true);
        if (who.Count != 1 || who[0] == "") return false;
        foreach (var i in items.Where(i => Json.Get(i, "who") as string == who[0]).OrderBy(i => Json.Num(Json.Get(i, "due"), 0)))
        {
            double due = Json.Num(Json.Get(i, "due"), 0);
            Line((due > 0 ? TaskSync.Local((long)due).ToString("g") + "  " : "") + (Json.Get(i, "text") as string ?? ""));
        }
        var now = DateTime.Now;
        Events(Json.List(Json.Get(State("calendar.json"), "accounts")).SelectMany(x => Json.List(Json.Get(x, "events"))).Where(e => Json.Get(e, "who") as string == who[0] && At(e, "e") > now && At(e, "s") < now.AddDays(7)).OrderBy(e => At(e, "s")));
        return true;
    }

    static bool Calendar_(string[] a)
    {
        string where = Option(ref a, "--where"), kind = Option(ref a, "--kind");
        var for_ = For(ref a, true);
        string what = Word(a, 0);
        if (what == "next" && a.Length <= 2)
        {
            int days = 7;
            if (a.Length > 1 && !(int.TryParse(a[1], out days) && days > 0 && days < 400)) throw new Misuse(Lang.X("Type") + ": mado calendar next [days]");
            if (!Calendar.Used) throw new InvalidOperationException("No calendar is connected. Settings > Sync Devices");
            Calendar.Sync(false);
            var accounts = Json.List(Json.Get(State("calendar.json"), "accounts")).ToList();
            foreach (var x in accounts) { string error = Json.Get(x, "error") as string ?? ""; if (error != "") Grey((Json.Get(x, "name") as string ?? "") + ": " + Lang.X(error)); }
            DateTime now = DateTime.Now, end = DateTime.Today.AddDays(days);
            var next = accounts.SelectMany(x => Json.List(Json.Get(x, "events"))).Where(e => At(e, "s") < end && (At(e, "e") > now || At(e, "s") >= now)).OrderBy(e => At(e, "s")).ToList();
            if (next.Count == 0) { Line(Lang.X("Nothing")); return true; }
            Events(next);
            return true;
        }
        if (what == "find")
        {
            Need(a, 2, "calendar find <words>");
            if (!Calendar.Used) throw new InvalidOperationException("No calendar is connected. Settings > Sync Devices");
            var r = CalendarFind.All(Joined(a, 1));
            if (r.Error != "") Grey(r.Error);
            if (r.Events.Count == 0) { Line(Lang.X("Nothing found")); return r.Error == ""; }
            Events(r.Events);
            if (r.More) Grey(Lang.X("There are more. Another word makes it shorter"));
            return true;
        }
        if (what == "add")
        {
            Need(a, 2, "calendar add \"what and when\"");
            var w = CalendarEdit.Read(Joined(a, 1), DateTime.Now, null);
            if (w.Title == "" || !w.Said) throw new Misuse(Lang.X("What is it, and when? For example") + ": mado calendar add \"Dentist friday 14:00-15:00\"");
            var ask = CalendarEdit.Asked(w);
            ask["for"] = for_ ?? new List<object>(); ask["l"] = where ?? ""; ask["k"] = kind == null ? "" : EventKind(kind);
            try { CalendarEdit.Do(ask); }
            catch (Exception e) { if (e is System.Net.WebException) throw new InvalidOperationException(CalendarEdit.Explain(e)); throw; }
            DateTime last = w.Day ? w.End.AddDays(-1) : w.End;
            Line(w.Title + ": " + w.Start.ToString("ddd") + " " + w.Start.ToString("d") + (w.Day ? "" : " " + w.Start.ToString("HH:mm")) + (last.Date > w.Start.Date ? " - " + last.ToString("ddd") + " " + last.ToString("d") + (w.Day ? "" : " " + last.ToString("HH:mm")) : w.Day ? "" : " - " + last.ToString("HH:mm")) + (w.Kind == "" ? "" : ", " + Lang.X(EventRule.Words(w.Kind)).ToLower()));
            if (w.Notice != null) { var at = w.Start.AddMinutes(-w.Notice.Value); Line(Lang.X("Notice") + ": " + at.ToString("ddd") + " " + at.ToString("d") + " " + at.ToString("HH:mm")); }
            return true;
        }
        if (what == "export") return Export(a);
        if (what == "import-holidays")
        {
            Need(a, 2, "calendar import-holidays <file>");
            var h = HolidayFile.Import(new[] { Joined(a, 1) });
            BarConfig.Write();
            Line(h.Name + ": " + string.Format(Lang.X("Taken over: {0} days"), h.Free.Count()) + ". " + string.Format(Lang.X("Until {0}. A new file takes their place"), h.Last.ToString("d")));
            return true;
        }
        if (what == "import")
        {
            Need(a, 2, "calendar import <file>");
            try { Line(SyncPage.Told(CalendarBackup.Import(Joined(a, 1), (n, all) => { if (n % 200 == 0 && n > 0) Grey(string.Format(Lang.X("{0} of {1}"), n, all)); }))); }
            catch (System.Net.WebException e) { throw new InvalidOperationException(CalendarEdit.Explain(e)); }
            Calendar.Sync(true);
            return true;
        }
        return false;
    }

    static bool Contacts_(string[] a)
    {
        string what = Word(a, 0);
        if (a.Length > 0 && what != "find" && what != "add" && what != "import") return false;
        if (!Contacts.Used) throw new InvalidOperationException("The contacts are off. Settings > Sync Devices");
        if (what == "add")
        {
            Need(a, 2, "contacts add \"name\" [number] [mail] [birthday]");
            var ask = new Dictionary<string, object> { { "do", "add" }, { "name", a[1] } };
            foreach (string x in a.Skip(2)) { string k = x.Contains("@") ? "mails" : Regex.IsMatch(x, @"\A(\d{1,2}\. ?\d{1,2}\.( ?\d{4})?|(\d{4}-)?\d{1,2}-\d{1,2})\z") ? "birthday" : "phones"; ask[k] = ask.ContainsKey(k) ? ask[k] + ", " + x : x; }
            string made;
            try { Contacts.Do(ask, out made); } catch (System.Net.WebException e) { throw new InvalidOperationException(Contacts.Explain(e)); }
            Line(Lang.X("Saved") + ": " + a[1]);
            return true;
        }
        if (what == "import")
        {
            Need(a, 2, "contacts import <file>");
            int added, there, failed;
            try { Contacts.Import(Joined(a, 1), (n, all) => { if (n % 100 == 0 && n > 0) Grey(string.Format(Lang.X("{0} of {1}"), n, all)); }, out added, out there, out failed); }
            catch (System.Net.WebException e) { throw new InvalidOperationException(Contacts.Explain(e)); }
            Line(Contacts.Told(added, there, failed));
            return true;
        }
        if (what == "find") Need(a, 2, "contacts find <words>");
        Contacts.Sync(false);
        string error = Json.Get(State("contacts.json"), "error") as string ?? "";
        if (error != "") Grey(Lang.X(error));
        Func<object, string, string> at = (o, k) => Json.Get(o, k) as string ?? "";
        Func<object, string, string> several = (o, k) => string.Join(", ", Json.List(Json.Get(o, k)).Select(p => Json.List(p).ElementAtOrDefault(1) as string ?? ""));
        var words = what == "find" ? Joined(a, 1).Split(' ') : new string[0];
        var list = Contacts.List.Where(o => { string all = at(o, "name") + " " + at(o, "org") + " " + several(o, "phones") + " " + several(o, "mails") + " " + at(o, "address") + " " + at(o, "note"); return words.All(w => all.IndexOf(w, StringComparison.CurrentCultureIgnoreCase) >= 0); }).ToList();
        if (list.Count == 0) { Line(Lang.X(what == "find" ? "Nothing found" : "Nothing")); return true; }
        foreach (var o in list)
        {
            Line(at(o, "name") + (at(o, "org") != "" && at(o, "org") != at(o, "name") ? "  (" + at(o, "org") + ")" : ""));
            string more = string.Join("   ", new[] { several(o, "phones"), several(o, "mails"), at(o, "address"), Card.DayText(at(o, "birthday")) }.Where(x => x != ""));
            if (more != "") Grey("  " + more);
        }
        return true;
    }

    static bool Export(string[] a)
    {
        CalendarExport.Result r;
        try { r = CalendarExport.Run(a.Length > 1 ? Joined(a, 1) : ""); } catch (System.Net.WebException e) { throw new InvalidOperationException(CalendarEdit.Explain(e)); }
        Line(CalendarExport.Told(r));
        foreach (string f in r.Files) Line(System.IO.Path.Combine(r.Folder, f));
        return true;
    }

    static bool Sync_(string[] a)
    {
        if (Word(a, 0) == "export") return Export(a);
        if (Word(a, 0) != "copy" || a.Length != 1) return false;
        string folder = CalendarBackup.Folder == "" ? CalendarBackup.Usual : CalendarBackup.Folder;
        try { CalendarBackup.Now(folder); } catch (System.Net.WebException e) { throw new InvalidOperationException(CalendarEdit.Explain(e)); }
        Line(folder);
        return true;
    }

    static bool Network_(string[] a)
    {
        string what = Word(a, 0);
        if (what == "")
        {
            var s = Net.Status();
            Line(s.Kind == "none" ? Lang.X("Not connected") : s.Kind == "wifi" ? "Wi-Fi: " + s.Name + "  (" + s.Signal + " %)" : "Ethernet: " + s.Name);
            if (s.Address != "") Line(Lang.X("IP address " + s.Address));
            return true;
        }
        if (what != "list" && what != "connect" && what != "disconnect") return false;
        if (!Wifi.HasAdapter()) throw new InvalidOperationException("No Wi-Fi adapter on this PC (or the WLAN service is off).");
        if (what == "disconnect") { Wifi.Disconnect(); Line(Lang.X("Disconnected")); return true; }
        Wifi.Scan();
        Thread.Sleep(what == "list" ? 2500 : 500);
        var all = Wifi.Networks();
        if (Wifi.LastError == Wifi.ERROR_ACCESS_DENIED) throw new InvalidOperationException("Windows only lists Wi-Fi networks to apps with location access. Turn on Settings > Privacy > Location > \"Let desktop apps access your location\".");
        if (what == "list")
        {
            Table(all.Select(n => new[] { (n.Connected ? "* " : "  ") + n.Ssid, n.Signal + " %", Lang.X(n.Connected ? "connected" : n.HasProfile ? "saved" : n.Secured ? "secured" : "open") }), ConsoleColor.Cyan, null, ConsoleColor.Gray);
            return true;
        }
        Need(a, 2, "network connect <" + Lang.X("name") + ">");
        var to = One(all, n => n.Ssid, Joined(a, 1));
        if (to.Connected) { Line(Lang.X("Already connected to " + to.Ssid)); return true; }
        string word = null;
        if (!to.HasProfile && to.Secured)
        {
            if (Wifi.IsEnterprise(to)) throw new InvalidOperationException(to.Ssid + " needs a company login: connect once in the Windows Wi-Fi settings.");
            if ((word = Secret(Lang.X("Password for " + to.Ssid) + ":")) == "") return true;
        }
        string error = Wifi.Connect(to, word);
        if (error != null) throw new InvalidOperationException(error);
        Line(Lang.X("Connecting to " + to.Ssid));
        return true;
    }

    static bool Vpn_(string[] a)
    {
        string what = Word(a, 0);
        if (what != "" && what != "on" && what != "off") return false;
        Did(Helper("--vpn state"), "vpn");
        var s = State("vpn.json");
        if (!Json.Bool(Json.Get(s, "installed"), false)) throw new InvalidOperationException("WireGuard is not installed");
        if (!Json.Bool(Json.Get(s, "ready"), false)) throw new InvalidOperationException("Not set up yet: click the network icon on the bar once and choose the tunnels there");
        var all = Json.List(Json.Get(s, "tunnels")).ToList();
        if (what != "")
        {
            Need(a, 2, "vpn " + what + " <" + Lang.X("name") + ">");
            string name = Json.Get(One(all, t => Json.Get(t, "name") as string, Joined(a, 1)), "name") as string;
            if (!Regex.IsMatch(name, @"\A[A-Za-z0-9_=+.-]{1,32}\z")) throw new Misuse("That is no name of a tunnel");
            int code = Helper("--vpn " + what + ":" + name);
            s = State("vpn.json");
            string error = Json.Get(s, "error") as string ?? "";
            if (error != "") throw new InvalidOperationException(error);
            Did(code, "vpn " + what + " <" + Lang.X("name") + ">");
            all = Json.List(Json.Get(s, "tunnels")).ToList();
        }
        if (all.Count == 0) Line(Lang.X("There are none"));
        Table(all.Select(t => new[] { Json.Get(t, "name") as string, Json.Bool(Json.Get(t, "on"), false) ? "on" : "off" }), ConsoleColor.Cyan);
        return true;
    }

    // ================================================================ make your own
    static Own.Item Mine(string typed) { return One(Own.All(), i => i.Id, typed); }

    static bool Make_(string[] a)
    {
        string what = Word(a, 0);
        if (what == "guide") { Line(File.ReadAllText(Path.Combine(Sys.HelperDir, "own-guide.md"))); return true; }
        if (what == "folder") { Own.Prepare(); Sys.Open(Own.Root); Line(Own.Root); return true; }
        if (what == "add" || what == "remove" || what == "run")
        {
            Need(a, 2, "make " + what + " <" + Lang.X("name") + ">");
            var i = Mine(a[1]);
            if (what == "run")
            {
                if (i.Kind != "tool") throw new Misuse("Only tools can be started");
                if (i.Wrong.Count > 0) throw new InvalidOperationException(Lang.X("Not ready") + ": " + Own.Said(i.Wrong[0]));
                Sys.Run(Trusted.Pwsh, "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(i.Place, "run.ps1") + "\"").Split('\n').ToList().ForEach(x => Line(x.TrimEnd('\r')));
                return true;
            }
            if (i.Kind == "tool") throw new Misuse("A tool is not on the desktop: start it with mado make run, or give it keys with mado keys add");
            if (what == "add")
            {
                // an agent only proposes these. --yes does not count: somebody has to sit there
                if (Own.ByUser(i.Kind) && !Talks) throw new InvalidOperationException("Shortcuts and window rules are yours to apply: in a terminal, or in Settings > Make your own");
                if (Own.ByUser(i.Kind)) sure = false;
                if (i.Wrong.Count > 0) throw new InvalidOperationException(Lang.X("Not ready") + ": " + Own.Said(i.Wrong[0]));
                // code of an agent, or keys that something else has now: seen first
                foreach (string c in i.Changes) Line("  " + c);
                foreach (string h in i.Hints) Line("  " + Lang.X("Note") + ": " + Own.Said(h));
                if (!Really(Own.ByUser(i.Kind) ? "Apply this?" : "It is code or a file from your agent that is used on this PC. Add it?")) return true;
                Own.Add(i.Kind, i.Id);
                if (i.Kind == "shortcut" || i.Kind == "rule") Sys.Glaze("wm-reload-config");
                Line(i.Title + ": " + Lang.X(i.Kind == "theme" ? "added, choose it under Themes" : Own.ByUser(i.Kind) ? "applied" : "on the bar"));
                return true;
            }
            if (!i.Added) throw new InvalidOperationException("It is not on the desktop");
            Own.Remove(i.Kind, i.Id);
            Line(i.Title + ": " + Lang.X(Own.ByUser(i.Kind) ? "taken back, as it was before" : "taken out, the files are still there"));
            return true;
        }
        if (what == "agent")
        {
            var there = Own.Agents(global::Ai.Look());
            if (there.Count == 0) throw new InvalidOperationException("No coding agent on this PC");
            if (a.Length > 1) { var now = HelperSettings.Load(); now["own_agent"] = One(there, p => p.Id, a[1]).Id; HelperSettings.Save(now); }
            string used = Own.Agent(HelperSettings.Load(), there);
            Table(there.Select(p => new[] { (p.Id == used ? "* " : "  ") + p.Id, p.Name }), ConsoleColor.Cyan);
            return true;
        }
        string kind = null, wish = Joined(a, 1);
        if (what == "")
        {
            Head("What do you want to make?");
            Table(Own.Kinds.Where(JustBar.HasKind).Select((k, i) => new[] { (i + 1).ToString(), k, Lang.X(OwnPage.What[Array.IndexOf(Own.Kinds, k)]) }), ConsoleColor.Gray, ConsoleColor.Cyan);
            var all = Own.All();
            if (all.Count > 0) { Head("What you made"); Table(all.Select(i => new[] { i.Id, i.Kind, i.Wrong.Count > 0 ? Lang.X("Not ready") + ": " + Own.Said(i.Wrong[0]) : i.Kind == "tool" ? Lang.X("Ready") : Lang.X(i.Added ? "Added" : "Ready"), i.Title }), ConsoleColor.Cyan, null, ConsoleColor.Gray); }
            what = (Question("Which one? Its name or number, Enter: nothing") ?? "").ToLowerInvariant();
            if (what == "") { if (!Talks) { Line(); Grey(string.Format(Lang.X("What each one does and takes: {0}"), "mado make /?")); } return true; }
        }
        kind = One(Own.Kinds.Where(JustBar.HasKind).ToList(), k => k, what);
        if (wish == "") wish = Question("Describe it. Enter: the agent asks you") ?? "";
        if (wish.Length > 1500) throw new Misuse("That is too long: 1500 characters at most");
        var agents = Own.Agents(global::Ai.Look());
        if (agents.Count == 0) throw new InvalidOperationException("No coding agent on this PC");
        string id = Own.Agent(HelperSettings.Load(), agents);
        // in a file: a command line can be read by other programs
        File.WriteAllText(Own.RequestFile, Own.Request(kind, wish), new UTF8Encoding(false));
        Process.Start(new ProcessStartInfo(Path.Combine(Sys.HelperDir, "MadomakaseHelper.exe"), "--own make " + kind + " " + id) { UseShellExecute = false }).Dispose();
        Line(global::Ai.Find(id).Name + " " + Lang.X("opens in a terminal. The rules go along by themselves. When it is done: mado make"));
        return true;
    }

    // only for somebody at the keyboard, also with --yes: a script has uninstall.ps1 -Quiet for it
    static bool Uninstall_(string[] a)
    {
        if (a.Length > 0) return false;
        if (!Talks) throw new Misuse("Somebody at the keyboard has to say yes to this. In a script: uninstall.ps1 -Quiet");
        sure = false;
        if (!Really("Uninstall madomakase? A window then lets you choose what goes")) return true;
        SystemPage.Uninstall();
        Line(Lang.X("The uninstaller opens in a window of its own"));
        return true;
    }

    // ================================================================ system, programs, Windows Update
    static bool System_(string[] a)
    {
        string what = Word(a, 0);
        if (what == "reload" || what == "redraw" || what == "pause")
        {
            if (!Sys.GlazeRunning) throw new InvalidOperationException("GlazeWM is not running.");
            Sys.Glaze(what == "reload" ? "wm-reload-config" : what == "redraw" ? "wm-redraw" : "wm-toggle-pause");
            Line(Lang.X(what == "reload" ? "GlazeWM configuration reloaded" : what == "redraw" ? "Redrawn" : "Tiling paused / resumed"));
            return true;
        }
        if (what == "restart-bar") { Sys.RestartBar(); Line(Lang.X("Bar restarted")); return true; }
        if (what == "restart-helper")
        {
            foreach (var p in GlazeIpc.Mine("MadomakaseHelper")) using (p) try { p.Kill(); p.WaitForExit(3000); } catch { }
            // by GlazeWM: with normal rights also from a terminal that has more
            if (!Sys.GlazeRunning || !GlazeIpc.Command("shell-exec " + Path.Combine(Sys.HelperDir, "MadomakaseHelper.exe") + (SystemPage.HelperArgs() == "" ? "" : " " + SystemPage.HelperArgs()))) SystemPage.StartHelper();
            Line(Lang.X("MadomakaseHelper restarted"));
            return true;
        }
        if (what != "profile") return false;
        string to = Word(a, 1);
        if (to != "install" && to != "restore") throw new Misuse(Lang.X("Type") + ": mado system profile <install | restore>");
        if (to == "restore" && !File.Exists(Path.Combine(Sys.HelperDir, "shell-profile.json"))) throw new InvalidOperationException("It was not set up from here");
        Line(Lang.X(to == "restore" ? "One moment..." : "Setting up PowerShell, this can take a few minutes..."));
        string error = SystemPage.SetProfile(to == "restore");
        if (error != null) throw new InvalidOperationException(error);
        Line(Lang.X(to == "restore" ? "The profile from before is back" : "PowerShell is set up: open a new terminal"));
        return true;
    }

    // its name, the beginning of that, a part of it, or its file: Notepad has another name in each language
    static DockConfig.Item MenuProgram(List<DockConfig.Item> all, string word, string none)
    {
        var fits = new Func<DockConfig.Item, bool>[] { p => p.Name.Equals(word, StringComparison.CurrentCultureIgnoreCase), p => p.Name.StartsWith(word, StringComparison.CurrentCultureIgnoreCase),
            p => p.Name.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0, p => Path.GetFileNameWithoutExtension(p.Exe ?? "").Equals(word, StringComparison.OrdinalIgnoreCase), p => p.Target.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 };
        var i = fits.Select(f => all.FirstOrDefault(f)).FirstOrDefault(p => p != null);
        if (i == null) throw new InvalidOperationException(string.Format(Lang.X(none), word));
        return i;
    }

    // the programs at the top of the app menu
    static bool Pins_(Dictionary<string, object> s, string what, string name)
    {
        if (what != "pins" && name == "") throw new Misuse(Lang.X("Type") + ": mado dock " + what + " <name>");
        if (what == "pin")
        {
            string wrong = DockConfig.Pin(MenuProgram(DockConfig.Programs(), name, "The Start menu has no \"{0}\""));
            if (wrong != null) throw new InvalidOperationException(wrong);
        }
        if (what == "unpin")
        {
            var pins = DockConfig.Pins(s);
            pins.Remove(MenuProgram(pins, name, "That is not pinned"));
            DockConfig.SetPins(s, pins);
            HelperSettings.Save(s);
        }
        var now = DockConfig.Pins(HelperSettings.Load());
        if (now.Count == 0) Line(Lang.X("Nothing is pinned"));
        foreach (var p in now) Line("  " + p.Name);
        return true;
    }

    static bool Voice_(string[] a)
    {
        string what = Word(a, 0);
        Func<string, VoiceEngine.Model> model = name => { var m = VoiceEngine.Find(name.ToLowerInvariant()); if (m == null) throw new Misuse("There is no such model. All of them: mado voice models"); return m; };
        if (what == "models")
        {
            var now = VoiceEngine.Chosen(HelperSettings.Load());
            foreach (var m in VoiceEngine.Models) Line((m == now ? "* " : "  ") + m.Id.PadRight(15) + (m.Megabytes + " MB").PadLeft(8) + "  " + Lang.X(m.Ready ? "on this PC" : "not here").PadRight(12) + "  " + Lang.X(m.Hint));
            return true;
        }
        if (what == "use" && a.Length == 2)
        {
            var m = model(a[1]);
            if (!m.Ready) throw new InvalidOperationException(Lang.X("It is not here yet:") + " mado voice install " + m.Id);
            VoiceSettings.Set("model", m.Id);
            Line(Lang.X(m.Name) + ": " + Lang.X("listens from now on"));
            return true;
        }
        if (what == "commands" || what == "command" || what == "words" || what == "word" || what == "also" || what == "built-in") return VoiceWords_(what, a);
        if (what == "install" && a.Length < 3)
        {
            var m = a.Length == 2 ? model(a[1]) : VoiceEngine.Models[0];
            bool first = !VoiceEngine.Ready;
            if (a.Length == 1 && !first || m.Ready) { Line(Lang.X("The speech recognition is already there")); return true; }
            int last = -10;
            bool seen = !Console.IsOutputRedirected;
            using (var never = new System.Threading.ManualResetEvent(false)) VoiceEngine.Install(m, p => { if (seen) Console.Write("\r" + p + " %   "); else if (p >= last + 10) { last = p; Line(p + " %"); } }, never);
            if (seen) Line("");
            VoiceSettings.Set("model", m.Id);
            if (first) VoiceSettings.Set("on", true);
            Line(Lang.X("Ready: hold the keys and speak") + ": " + Lang.X(VoiceSettings.KeysOf(HelperSettings.Load()).Name));
            return true;
        }
        if (what == "remove" && a.Length == 1) { VoiceSettings.Set("on", false); VoiceEngine.Remove(); Line(Lang.X("Removed")); return true; }
        if (what == "remove" && a.Length == 2)
        {
            var m = model(a[1]);
            var other = VoiceEngine.Models.FirstOrDefault(x => x != m && x.Ready);
            if (!m.Ready) { Line(Lang.X("not here")); return true; }
            if (other == null) VoiceSettings.Set("on", false); else if (VoiceEngine.Chosen(HelperSettings.Load()) == m) VoiceSettings.Set("model", other.Id);
            VoiceEngine.Remove(m);
            Line(Lang.X("Removed"));
            return true;
        }
        if ((what == "on" || what == "off") && a.Length == 1)
        {
            if (what == "on" && !VoiceEngine.Ready) throw new InvalidOperationException("The speech recognition is not there yet: mado voice install");
            VoiceSettings.Set("on", what == "on");
            Line(Lang.X(what == "on" ? "Ready: hold the keys and speak" : "Voice is off"));
            return true;
        }
        if (what == "listen") { Did(Helper("--voice toggle"), "voice listen"); return true; }
        return false;
    }

    // the user's own commands for speaking, names, and further words for what is built in (VoiceOwn.cs, VoiceSettings.cs)
    static bool VoiceWords_(string what, string[] a)
    {
        var s = HelperSettings.Load();
        string act = Word(a, 1);
        Func<string, VoiceOwn.Command> mine = say => { var c = VoiceOwn.Load(s).FirstOrDefault(x => VoiceOwn.Ways(x.Say).Any(w => VoiceOwn.Bare(w) == VoiceOwn.Bare(say))); if (c == null) throw new Misuse("There is no such command. All of them: mado voice commands"); return c; };
        if (what == "commands" && a.Length == 1)
        {
            var all = VoiceOwn.Load(s);
            if (all.Count == 0) Line(Lang.X("There is none yet"));
            foreach (var c in all) Line("  " + ((c.Alone ? "" : "Computer, ") + c.Say).PadRight(34) + c.Do.PadRight(6) + VoiceSettings.One(c.With, 90));
            return true;
        }
        if (what == "command" && act == "add" && a.Length >= 5)
        {
            var c = new VoiceOwn.Command { Say = a[2], Do = a[3].ToLowerInvariant(), With = string.Join(" ", a.Skip(4)) };
            if (c.Do == "tool" && !Own.All("tool").Any(t => t.Id == c.With)) throw new InvalidOperationException("There is no such tool");
            string wrong = VoiceOwn.Put(c);
            if (wrong != null) throw new InvalidOperationException(wrong);
            Line("\"Computer, " + VoiceOwn.Ways(c.Say)[0] + "\": " + Lang.X(VoiceOwn.Kinds.First(k => k.Id == c.Do).Name));
            return true;
        }
        if (what == "command" && act == "remove" && a.Length == 3) { VoiceOwn.Remove(mine(a[2]).Id); Line(Lang.X("Removed")); return true; }
        if (what == "command" && act == "run" && a.Length == 3) { if (Helper("--voice own " + mine(a[2]).Id) != 0) throw new InvalidOperationException("Voice is off"); return true; }
        if (what == "words" && a.Length == 1)
        {
            var all = VoiceSettings.Names(s);
            if (all.Count == 0) Line(Lang.X("There is none yet"));
            foreach (var n in all) Line("  " + n.Write.PadRight(24) + n.Heard);
            return true;
        }
        if (what == "word" && (act == "add" && a.Length >= 3 || act == "remove" && a.Length == 3))
        {
            var all = VoiceSettings.Names(s);
            string w = VoiceSettings.One(a[2], 60);
            bool there = all.RemoveAll(n => string.Equals(n.Write, w, StringComparison.OrdinalIgnoreCase)) > 0;
            if (act == "remove" && !there) throw new InvalidOperationException("There is no such name");
            if (act == "add") { if (w == "" || all.Count >= VoiceSettings.MostNames) throw new InvalidOperationException("There are too many"); all.Insert(0, new VoiceSettings.Name { Write = w, Heard = string.Join(", ", a.Skip(3)) }); }
            VoiceSettings.SetNames(all);
            Line(Lang.X(act == "add" ? "Saved" : "Removed"));
            return true;
        }
        if (what == "also" || what == "built-in")
        {
            if (a.Length == 1)
            {
                var now = VoiceOwn.Of(s);
                foreach (var b in VoiceOwn.All) Line("  " + b.Id.PadRight(11) + (now.Off.Contains(b.Id) ? "off" : "on").PadRight(5) + "\"" + Lang.X(b.Example) + "\"" + (VoiceOwn.MoreOf(s, b.Id) == "" ? "" : "  + " + VoiceOwn.MoreOf(s, b.Id)));
                return true;
            }
            var one = VoiceOwn.All.FirstOrDefault(b => b.Id == act);
            if (one == null || a.Length < 3) throw new Misuse("There is no such word. All of them: mado voice built-in");
            if (what == "also") VoiceOwn.Change(one.Id, "more", VoiceSettings.One(string.Join(" ", a.Skip(2)), 300));
            else if (one.Id == "computer" || a[2] != "on" && a[2] != "off") throw new Misuse("Say on or off");
            else VoiceOwn.Change(one.Id, "off", a[2] == "off");
            Line(Lang.X("Saved"));
            return true;
        }
        return false;
    }

    static bool Dock_(string[] a)
    {
        string what = Word(a, 0);
        if (a.Length == 1 && (what == "on" || what == "off" || what == "toggle")) { Settings_(Named("dock"), new[] { "show", what }); return true; }
        var s = HelperSettings.Load();
        var items = DockConfig.Items(s);
        if (what == "pins" || what == "pin" || what == "unpin") return Pins_(s, what, string.Join(" ", a.Skip(1)));
        if (what == "add" && a.Length > 2)
        {
            string kind = Word(a, 1), rest = string.Join(" ", a.Skip(2));
            DockConfig.Item i;
            if (kind == "program" || kind == "app") i = MenuProgram(DockConfig.Programs(), rest, "The Start menu has no \"{0}\"");
            else if (kind == "shortcut") { string n = One(Keybinds.Catalog.Select(x => x.Name).Distinct().ToList(), x => x, rest); i = new DockConfig.Item { Kind = "shortcut", Name = n, Target = Keybinds.Catalog.First(x => x.Name == n).Command }; }
            else if (kind == "file" || kind == "folder" || kind == "page") { i = DockConfig.FileItem(rest); if (i == null) throw new InvalidOperationException("There is no such file or folder, and it is no web address"); }
            else if (kind == "command" && a.Length > 3) i = DockPage.CommandItem(a[2], string.Join(" ", a.Skip(3)));
            else throw new Misuse(Lang.X("Type") + ": mado dock add <program | shortcut | file | command> ...");
            string wrong = DockConfig.Add(i);
            if (wrong != null) throw new InvalidOperationException(wrong);
        }
        else if (what == "remove" || what == "move")
        {
            int n, to = 0;
            if (a.Length < (what == "move" ? 3 : 2) || !int.TryParse(a[1], out n) || what == "move" && !int.TryParse(a[2], out to)) throw new Misuse(Lang.X("Type") + ": mado dock " + (what == "move" ? "move <number> <to>" : "remove <number>"));
            if (n < 1 || n > items.Count || what == "move" && (to < 1 || to > items.Count)) throw new InvalidOperationException("The list has no such number");
            var i = items[n - 1];
            items.RemoveAt(n - 1);
            if (what == "move") items.Insert(to - 1, i);
            DockConfig.SetItems(s, items);
            HelperSettings.Save(s);
        }
        else if (what != "list") return false;
        Table(DockConfig.Items(HelperSettings.Load()).Select((i, n) => new[] { (n + 1).ToString(), DockConfig.Title(i), i.Kind == "app" ? Lang.X("Program") : i.Kind == "shortcut" ? Lang.X("Shortcut") : i.Target }), ConsoleColor.Cyan, null, ConsoleColor.Gray);
        return true;
    }

    static bool Software_(string[] a)
    {
        string what = Word(a, 0);
        if (what == "winutil") { WinUtil.Start(t => Line(Lang.X(t))); Line(Lang.X("WinUtil starts. Its window comes after a few seconds")); return true; }
        if (what.StartsWith("virt")) { Process.Start(new ProcessStartInfo(Path.Combine(Sys.HelperDir, "VirtToggle.exe")) { UseShellExecute = true }).Dispose(); return true; }
        if (what == "everything")
        {
            string to = Word(a, 1);
            if (to == "") { Line(FileSearch.Exe == null ? Lang.X("Everything is not on this PC yet") : FileSearch.On ? "on" : "off"); if (FileSearch.Exe == null) Line("mado software everything on"); return true; }
            if (to != "on" && to != "off") return false;
            if (to == "on" && FileSearch.Exe == null)
            {
                if (!Really("Everything is not on this PC. Install it from winget, and accept its terms?")) return true;
                Line(Lang.X("Installing. Windows may ask for admin rights"));
                Extras.Install(Extras.All.First(x => x.Id == "everything"));
            }
            FileSearch.Use(to == "on");
            Line(Lang.X(to == "on" ? "Flow Launcher finds files with Everything" : "Flow Launcher finds files as before"));
            return true;
        }
        if (what == "install" || what == "list")
        {
            var can = Extras.All.Where(x => (x.Asked == null || x.Asked()) && !(Ai.Off && x.Group == Extras.Agents)).ToList();
            if (a.Length == 1) { Table(can.Select(x => new[] { x.Id, Lang.X(Extras.Here(x) ? "installed" : "not installed"), Lang.X(x.For) }), ConsoleColor.Cyan, null, ConsoleColor.Gray); return true; }
            if (what == "list") return false;
            string id = One(can.Select(x => x.Id).ToList(), x => x, a[1]);
            var one = can.First(x => x.Id == id);
            if (Extras.Here(one)) { Line(one.Name + ": " + Lang.X("installed")); return true; }
            if (one.Winget != null && !Really(string.Format(Lang.X("Install {0} from winget, and accept its terms?"), one.Name))) return true;
            if (one.Winget != null) Line(Lang.X("Installing. Windows may ask for admin rights"));
            Extras.Install(one);
            if (one.Winget != null) Line(one.Name + ": " + Lang.X("installed"));
            return true;
        }
        if (what != "unigetui") return false;
        if (Extras.UniGetUI == null)
        {
            if (!Really("UniGetUI is not on this PC. Install it from winget, and accept its terms?")) return true;
            Line(Lang.X("Installing. Windows may ask for admin rights"));
            Extras.Install(Extras.All.First(x => x.Id == "unigetui"));
        }
        if (Extras.UniGetUI != null) Sys.Open(Extras.UniGetUI);
        return true;
    }

    static bool WinUpdate_(string[] a)
    {
        if (Word(a, 0) != "profile") return false;
        if (WindowsUpdates.Managed) throw new InvalidOperationException("Your organisation manages the updates of this PC");
        if (a.Length == 1) { Line(WindowsUpdates.Now); return true; }
        string to = One(new List<string> { "default", "recommended" }, x => x, a[1]);
        if (WindowsUpdates.Now == to) { Line(to + "  (" + Lang.X("as before") + ")"); return true; }
        if (!Really("This changes how Windows itself gets updates. Really?")) return true;
        Line(Lang.X("Windows asks for admin rights. This can take a minute..."));
        WindowsUpdates.Set(to);
        Line(Lang.X("Done. Restart Windows, so that all of it counts"));
        return true;
    }

    // ================================================================ updates, health
    static void Changes()
    {
        if (!Updates.Brave) return;
        var l = Updates.DevChanges.ToList();
        foreach (string c in l.Take(5)) Grey("       - " + c);
        if (l.Count > 5) Grey("       " + string.Format(Lang.X("and {0} more changes"), l.Count - 5));
    }

    static void InstallSelf()
    {
        string file = Updates.Brave ? Updates.FetchDev(n => { if (n % (1 << 20) < 81920) Tell(string.Format(Lang.X("Fetching {0}: {1}"), AllUpdates.Newest, (n >> 20) + " MB"), false); })
            : Updates.Fetch(p => { if (p % 5 == 0) Tell(string.Format(Lang.X("Fetching {0}: {1}"), AllUpdates.Newest, p + " %"), false); });
        Updates.RunSetup(file);
        Line(Lang.X("The setup runs in a window of its own. The bar and the window manager start again, your programs stay open"));
    }

    // All that is newer, with a number each, and the question which of it. only: no question
    static bool Choose(string[] kinds, bool only)
    {
        Line(Lang.X(kinds.Length > 1 ? "Looking for updates of madomakase, your programs and Windows. This can take a minute..." : kinds[0] == AllUpdates.Windows ? "Asking Windows Update. This can take a minute..." : "Asking winget..."));
        var wrong = new Dictionary<string, string>();
        var found = AllUpdates.Look(kinds, wrong);
        var all = found.Where(i => !i.Extra).Concat(found.Where(i => i.Extra)).ToList();              // the numbers in the order they are shown
        foreach (string k in kinds)
        {
            Kind(k);
            string why;
            if (wrong.TryGetValue(k, out why)) { Bad("  " + Lang.X(why), true); continue; }
            var some = all.Where(i => i.Kind == k && !i.Extra).ToList();
            if (some.Count == 0) { Grey("  " + Lang.X("Nothing new")); continue; }
            Offer(all, some);
            if (k == AllUpdates.Self) Changes();
        }
        var extra = all.Where(i => i.Extra).ToList();
        if (extra.Count > 0) { Head("Only if you type its number"); Offer(all, extra); }
        if (all.Count == 0) { Line(); if (wrong.Count == 0) Line(Lang.X("Everything is up to date")); return true; }
        Line();
        if (only) { Grey(Lang.X("Choose and install: mado update")); return true; }
        var take = Chosen(all);
        if (take.Count == 0) { Line(Lang.X("Nothing was changed")); return true; }
        Install(take);
        return true;
    }

    // not through Head: Windows and madomakase are names, and the dictionary has "Windows" for the ones on the screen
    static void Kind(string k)
    {
        Line();
        Write((k == AllUpdates.Self ? "madomakase" : k == AllUpdates.Programs ? Lang.X("Programs") : "Windows") + Environment.NewLine, ConsoleColor.Yellow);
    }

    static void Offer(List<AllUpdates.Item> all, List<AllUpdates.Item> some)
    {
        Table(some.Select(i => new[] { (all.IndexOf(i) + 1).ToString().PadLeft(3), i.Name,
            (i.To == "" ? "" : i.From + " -> " + i.To) + (i.Note == "" ? "" : (i.To == "" ? "" : ", ") + Lang.X(i.Note)) + (i.Terminal ? ", " + Lang.X("may close this terminal") : "") }), ConsoleColor.Cyan, null, ConsoleColor.Gray);
    }

    static List<AllUpdates.Item> Chosen(List<AllUpdates.Item> all)
    {
        var main = all.Where(i => !i.Extra).ToList();
        if (sure) return main;
        if (!Talks) throw new Misuse(Lang.X("Add --yes to install them"));
        Grey(Lang.X("The programs' and Windows' terms are accepted for you. Close programs you want to update. Windows is never restarted by itself."));
        for (int n = 0; n < 3; n++)
        {
            string a = Question(main.Count > 0 ? "Which ones? a: all, or numbers such as 1 3 5-7. Enter: none >" : "Which ones? Numbers such as 1 3 5-7. Enter: none >");
            if (a == null) return new List<AllUpdates.Item>();
            var take = AllUpdates.Pick(a, all);
            if (take != null) return take;
            Bad(string.Format(Lang.X("\"{0}\" does not fit"), a));
            failed = false;                                                                           // only a slip
        }
        return new List<AllUpdates.Item>();
    }

    // Programs, then Windows, then what may close this terminal, and madomakase last: its setup starts the bar and GlazeWM again
    static void Install(List<AllUpdates.Item> take)
    {
        bool restart = false;
        var bad = new List<string>();
        var programs = take.Where(i => i.Kind == AllUpdates.Programs).ToList();
        if (programs.Count > 0) Kind(AllUpdates.Programs);
        Action<AllUpdates.Item> one = i =>
        {
            Line("  " + string.Format(Lang.X("Updating {0}. Windows may ask for admin rights"), i.Name));
            string why;
            try { why = AllUpdates.InstallProgram(i, ref restart); } catch (Exception e) { why = e.Message; }
            if (why == null) Write("  ok  " + i.Name + " " + i.To + Environment.NewLine, ConsoleColor.Green); else { bad.Add(i.Name); Bad("  !!  " + i.Name + ": " + why, true); }
        };
        foreach (var i in programs.Where(i => !i.Terminal)) one(i);
        var windows = take.Where(i => i.Kind == AllUpdates.Windows).ToList();
        if (windows.Count > 0)
        {
            Kind(AllUpdates.Windows);
            Line("  " + Lang.X("Windows asks for admin rights. Big updates can take half an hour"));
            try
            {
                var wrong = AllUpdates.InstallWindows(windows, s => Line("  " + s), ref restart);
                foreach (var i in windows)
                    if (wrong.ContainsKey(i.Id)) { bad.Add(i.Name); Bad("  !!  " + i.Name + ": " + wrong[i.Id], true); } else Write("  ok  " + i.Name + Environment.NewLine, ConsoleColor.Green);
            }
            catch (Exception e) { bad.AddRange(windows.Select(i => i.Name)); Bad("  !!  " + e.Message); }
        }
        foreach (var i in programs.Where(i => i.Terminal)) one(i);
        if (take.Any(i => i.Kind == AllUpdates.Self))
        {
            Kind(AllUpdates.Self);
            try { InstallSelf(); } catch (Exception e) { bad.Add("madomakase"); Bad(e.Message); }
        }
        Line();
        if (bad.Count == 0) Line(Lang.X("Done")); else Bad(string.Format(Lang.X("Not updated: {0}"), string.Join(", ", bad)), true);
        if (restart) Write(Lang.X("Restart Windows to finish it") + Environment.NewLine, ConsoleColor.Yellow);
    }

    static bool Update_(string[] a)
    {
        string what = Word(a, 0);
        if (what == "now") what = "";
        if (what == "software" || what == "apps") what = AllUpdates.Programs;
        if (what == "" || what == "check") return Choose(new[] { AllUpdates.Self, AllUpdates.Programs, AllUpdates.Windows }, what == "check");
        if (what == AllUpdates.Programs || what == AllUpdates.Windows) return Choose(new[] { what }, Word(a, 1) == "check");
        if (what == AllUpdates.Self)
        {
            Line(Lang.X("Installed: " + Updates.Installed) + ", " + Lang.X("follows") + ": " + (Updates.Brave ? Updates.Branch : "releases"));
            Line(Lang.X("Asking GitHub..."));
            Updates.Check();
            if (!Updates.Available) { Line(Lang.X("This is the newest version")); return true; }
            Line(Lang.X("Newest: " + AllUpdates.Newest));
            Changes();
            InstallSelf();
            return true;
        }
        if (what == "again")
        {
            string v = Updates.Wanted;
            if (!Really("The bar and the window manager start again, your programs stay open. Install this version again?")) return true;
            string file = Updates.FetchAgain(p => Tell(string.Format(Lang.X("Fetching {0}: {1}"), v, p), false));
            Updates.RunSetup(file);
            Line(Lang.X("The setup program is running"));
            return true;
        }
        if (what == "offline")
        {
            string file = Updates.FetchOffline(p => Tell(string.Format(Lang.X("Fetching the offline setup: {0}"), p + " %"), false));
            Line(string.Format(Lang.X("It is in your downloads: {0}"), Path.GetFileName(file)));
            return true;
        }
        if (what != "back") return false;
        var kept = Updates.Kept();
        if (kept.Count == 0) { Line(Lang.X("No earlier version is kept on this PC")); return true; }
        if (a.Length == 1)
        {
            Table(kept.Select((k, i) => new[] { (i + 1).ToString(), k.Version, Lang.X("Until " + k.Saved.ToString("g")) }), ConsoleColor.Gray, ConsoleColor.Cyan);
            Line();
            Grey(Lang.X("Go back to one: mado update back <version>"));
            return true;
        }
        var old = One(kept, k => k.Version, a[1]);
        if (!Really(string.Format(Lang.X("Settings changed since then go back as well. Go back to {0}?"), old.Version))) return true;
        Updates.GoBack(old);
        Line(Lang.X("Going back to " + old.Version));
        return true;
    }

    static bool Health_(string[] a)
    {
        string what = Word(a, 0);
        if (what != "" && what != "fix" && what != "report") return false;
        var all = Health.Look();
        if (what == "report") { Line(Health.Report(all)); return true; }
        foreach (var r in all.OrderBy(r => r.Good))
        {
            Write(r.Good ? "  ok  " : "  !!  ", r.Good ? ConsoleColor.Green : ConsoleColor.Red);
            Write(Lang.X(r.Title), null);
            Wrapped("  " + Lang.X(r.Text), 6, ConsoleColor.Gray);
            if (r.Good || r.Fix == null) continue;
            if (what != "fix") { Grey("      " + Lang.X(r.Button) + ": mado health fix"); continue; }
            if (!Really(Lang.X(r.Button) + "?")) continue;
            try { r.Fix(); ThreadPool.Wait(60); Line("      " + Lang.X("Done")); } catch (Exception e) { Bad("      " + e.Message); }
        }
        int bad = all.Count(r => !r.Good);
        Line();
        Line(Lang.X(bad == 0 ? "Everything is fine" : bad == 1 ? "1 problem" : bad + " problems"));
        if (bad > 0 && what != "fix") failed = true;                         // for scripts
        return true;
    }

    // ================================================================ windows
    static bool Open_(string[] a)
    {
        string what = Word(a, 0), args = "";
        if (what == "guide") args = "--welcome";
        else if (what == "keys") args = "--keys";
        else if (what != "")
        {
            Page p;
            var pages = MadoPages();
            var c = Here.FirstOrDefault(x => x.Page != null && (x.Name == what || x.Also.Contains(what)));
            string key = c != null ? c.Page : what == "make" ? "own" : what;
            p = pages.FirstOrDefault(x => x.Key == key) ?? One(pages, x => x.Key, what);
            args = "--page " + p.Key;
        }
        Process.Start(new ProcessStartInfo(Path.Combine(Sys.HelperDir, "MadomakaseSettings.exe"), args) { UseShellExecute = true }).Dispose();
        return true;
    }
    static List<Page> MadoPages() { Theme.Load(); return MainForm.All(); }

    // ================================================================ Tab in PowerShell
    static bool Completion_(string[] a)
    {
        Console.WriteLine(@"Register-ArgumentCompleter -Native -CommandName mado -ScriptBlock {
    param($word, $ast, $cursor)
    $given = @($ast.CommandElements | Select-Object -Skip 1 | ForEach-Object { ""$_"".Trim('""', ""'"") })
    if ($word) { $given = @($given | Select-Object -SkipLast 1) }
    $start = $word.Trim('""', ""'"")
    & mado.exe --complete @given | Where-Object { $_ -like ""$start*"" } | ForEach-Object {
        $text = if ($_ -match '[^\w.:/+-]') { ""'"" + $_.Replace(""'"", ""''"") + ""'"" } else { $_ }
        [Management.Automation.CompletionResult]::new($text, $_, 'ParameterValue', $_)
    }
}");
        return true;
    }

    // what can come after these words
    static IEnumerable<string> Complete(string[] a)
    {
        if (a.Length == 0) return Here.Select(x => x.Name);
        Cmd c;
        try { c = Named(a[0]); } catch (Misuse) { return new string[0]; }
        string first = Word(a, 1);
        if (c.Name == "help") return a.Length == 1 ? Here.Select(x => x.Name).Concat(new[] { "all" }) : new string[0];
        if (a.Length == 1)
        {
            // words that are typed as they stand, and the ones out of <a | b>
            var words = new List<string>();
            for (int i = 0; i < c.Use.Length; i += 2)
            {
                var m = Regex.Match(c.Use[i], @"^\S+ (?:<([^>]+)>|([a-z-]+))");
                if (m.Groups[2].Success) words.Add(m.Groups[2].Value); else if (m.Groups[1].Value.Contains("|")) words.AddRange(m.Groups[1].Value.Split('|').Select(w => w.Trim()).Where(w => Regex.IsMatch(w, "^[a-z-]+$") && w != "number"));
            }
            if (c.Name == "theme") words.InsertRange(0, Themes().Select(t => t.Key));
            if (c.Name == "font") words.AddRange(MadoSettings.Of("themes").First(x => x.Name == "font").Choices.Select(x => x.Name));
            if (c.Name == "open") words.AddRange(MadoPages().Select(p => p.Key));
            if (c.Page != null) words.AddRange(MadoSettings.Of(c.Page).Select(s => s.Name));
            return words.Distinct();
        }
        if (c.Name == "bar" && (first == "show" || first == "hide" || first == "move")) return a.Length == 2 ? BarPage.Catalog.Concat(BarConfig.OwnWidgets()).Select(k => k[0]) : first == "move" && a.Length == 3 ? BarOrder.Parts : new string[0];
        if (c.Name == "make" && (first == "add" || first == "remove" || first == "run")) return Own.All().Select(i => i.Id);
        if (c.Name == "sound" && (first == "input" || first == "output")) return Audio.Devices(first == "input" ? Audio.Input : Audio.Output).Select(d => d.Name);
        if (c.Name == "workspaces" && Regex.IsMatch(first, @"^(\d+|this)$")) return a.Length == 2 ? new[] { "layout", "tiling", "see-through" } : a.Length > 3 ? new string[0] : a[2] == "layout" ? new[] { "default" }.Concat(LayoutNames.Ids) : new[] { "on", "off" };
        if (c.Name == "winupdate" && first == "profile") return new[] { "default", "recommended" };
        if (c.Page != null && a.Length == 2)
        {
            var s = MadoSettings.Of(c.Page).FirstOrDefault(x => x.Name == first);
            if (s != null) return s.Choices.Select(x => x.Name);
        }
        for (int i = 0; i < c.Use.Length && a.Length == 2; i += 2) { var m = Regex.Match(c.Use[i], "^\\S+ " + Regex.Escape(first) + " <([a-z -]+\\|[a-z |-]+)>"); if (m.Success) return m.Groups[1].Value.Split('|').Select(w => w.Trim()); }
        return new string[0];
    }
}
