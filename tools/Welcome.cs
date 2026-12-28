// Welcome: the quick start guide for new users (MadomakaseSettings.exe --welcome), and its page in the settings.
//
// A new installation sets "welcome" in settings.json; MadomakaseHelper then opens the guide once after every sign-in
// (WelcomeStart.cs) until "I am ready" is ticked, and after an update once on its "What's new" page (--page news).
// Settings > Quick start opens it and switches that on and off.
// The window itself is MainForm with these pages. The shortcuts are read from GlazeWM's config.yaml, so the guide shows
// the keys as they are now; one without a key is left out. "Try it" lines tick themselves off when it was done
// (GlazeWM's events, the foreground window, settings.json); what was tried is kept in settings.json "welcome_tried".
// English or German, as Windows is set (Lang in Cheatsheet.cs).
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class Guide
{
    public const string Key = "welcome", TriedKey = "welcome_tried";
    public const string Repository = Problem.Repository;
    static string T(string en, string de) { return Lang.T(en, de); }

    public static bool AtSignIn
    {
        get { return HelperSettings.Flag(HelperSettings.Load(), Key, false); }
        set { var s = HelperSettings.Load(); s[Key] = value; HelperSettings.Save(s); }
    }

    public static void Run(string exe, string arguments)
    {
        try { Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false }).Dispose(); } catch (Exception e) { Page.Status(Path.GetFileName(exe) + ": " + e.Message, true); }
    }
    public static void Helper(string arguments) { Run(Path.Combine(Sys.HelperDir, "MadomakaseHelper.exe"), arguments); }
    public static void Settings(string arguments) { Run(Path.Combine(Sys.HelperDir, "MadomakaseSettings.exe"), arguments); }

    public static List<Page> Pages(int textWidth)
    {
        List<Binding> keys;
        try { keys = Keybinds.Load(); } catch { keys = new List<Binding>(); }
        bool hover = WindowsPage.FocusMode() != "off";
        bool bottom = false;
        try { bottom = BarConfig.Bottom(Json.ReadFile(HelperSettings.LayoutFile)); } catch { }
        Func<string, string, string, Action<GuidePage>, Page> page = (key, title, subtitle, build) => new GuidePage(key, title, subtitle, keys, textWidth, build);
        var small = JustBar.On ? Small(page) : new List<Page>();         // those that say something else with only the bar
        return new List<Page>
        {
            page("hello", T("Welcome", "Willkommen"), T("Your desktop works a little differently now. This takes about five minutes.", "Dein Desktop funktioniert jetzt etwas anders. Das hier dauert etwa f\u00fcnf Minuten."), p =>
            {
                p.Head(T("The idea", "Die Idee"));
                bool tiles = Tiles;
                if (tiles) p.Text(T("Windows place themselves. Open a program and it gets its place beside the others: no dragging, nothing hidden behind something else.",
                         "Fenster ordnen sich selbst an. Ein neues Programm bekommt seinen Platz neben den anderen: kein Herumschieben, nichts verschwindet dahinter."));
                else p.Text(T("Windows float as you know them, and the bar, the shortcuts and the workspaces come on top. The next page has a mode in which windows place themselves.",
                              "Fenster schweben, wie du es kennst. Dazu kommen die Leiste, die Tastenk\u00fcrzel und die Arbeitsfl\u00e4chen. Auf der n\u00e4chsten Seite gibt es einen Modus, in dem sich Fenster selbst anordnen."));
                if (tiles) p.Text(T("Too different? On the next page one click gives you windows as you know them, with a taskbar.", "Zu ungewohnt? Auf der n\u00e4chsten Seite gibt dir ein Klick Fenster, wie du sie kennst, mit einer Taskleiste."));
                p.Text(T("Workspaces instead of piles. Every monitor has ten of them. One for the browser, one for work, one for music: one key press away.",
                         "Arbeitsfl\u00e4chen statt Stapeln. Jeder Monitor hat zehn davon. Eine f\u00fcr den Browser, eine f\u00fcr die Arbeit, eine f\u00fcr Musik: einen Tastendruck entfernt."));
                p.Text(T("The keyboard comes first. Nearly everything is the Windows key and one more key. The mouse still works everywhere" + (hover ? ", and the window you point at is the one you type in." : "."),
                         "Die Tastatur zuerst. Fast alles ist die Windows-Taste und eine weitere Taste. Die Maus geht trotzdem \u00fcberall" + (hover ? ", und das Fenster unter der Maus bekommt die Eingaben." : ".")));
                p.Text(bottom ? T("The bar at the bottom replaces the taskbar. Its icons open with a click: sound, network, calendar, power and more.", "Die Leiste unten ersetzt die Taskleiste. Ihre Symbole \u00f6ffnen sich per Klick: Sound, Netzwerk, Kalender, Ein/Aus und mehr.")
                              : T("The bar at the top replaces the taskbar. Its icons open with a click: sound, network, calendar, power and more.", "Die Leiste oben ersetzt die Taskleiste. Ihre Symbole \u00f6ffnen sich per Klick: Sound, Netzwerk, Kalender, Ein/Aus und mehr."));
                p.Head(T("If you only remember three", "Wenn du dir nur drei merkst"));
                p.Keys("Launcher", T("Start anything: type the first letters, then Enter", "Alles starten: die ersten Buchstaben tippen, dann Enter"));
                p.Keys("Shortcut sheet", T("All shortcuts on one screen; to print, too", "Alle Tastenk\u00fcrzel auf einen Blick, auch zum Ausdrucken"));
                p.Keys("Settings", T("All settings of this desktop", "Alle Einstellungen dieses Desktops"));
                p.Head(T("Try it", "Probier es aus"));
                p.Task("launcher", "Launcher", T("Open the launcher, then Esc", "\u00d6ffne den Starter, dann Esc"));
                p.Task("sheet", "Shortcut sheet", T("Open the shortcut sheet, then Esc", "\u00d6ffne die Tastenk\u00fcrzel, dann Esc"));
                p.Command();
            }),
            page("modes", T("Modes", "Modi"), T("Three ways to work with windows. A click switches, as often as you like.", "Drei Arten, mit Fenstern zu arbeiten. Ein Klick wechselt, so oft du willst."), p =>
            {
                p.Text(T("New to tiling window managers? Begin with Windows Mode: it works like the Windows you know. Learn the shortcuts at your own pace and try Tiling when you are curious.",
                         "Kacheln ist neu f\u00fcr dich? Fang mit dem Windows-Modus an: Er funktioniert wie das Windows, das du kennst. Lerne die Tastenk\u00fcrzel in Ruhe und probiere Kacheln, wenn du neugierig bist."));
                p.Add(new ModeCards(), 6);
                p.Head(T("The same in every mode", "In jedem Modus gleich"));
                p.Text(T("The bar, the workspaces, the launcher, the shortcuts and the themes. Your windows stay open when you switch, and nothing you set gets lost.",
                         "Die Leiste, die Arbeitsfl\u00e4chen, der Starter, die Tastenk\u00fcrzel und die Themes. Beim Wechseln bleiben deine Fenster offen, und nichts Eingestelltes geht verloren."));
                p.Keys("Tiling on / off everywhere", T("Tiling on or off, from anywhere", "Kacheln an oder aus, von \u00fcberall"));
                p.Do(T("Later", "Sp\u00e4ter"), T("The modes are in Settings > Modes, how the dock looks and what is in it in Settings > Dock", "Die Modi stehen unter Einstellungen > Modi, Aussehen und Inhalt des Docks unter Einstellungen > Dock"), T("Open", "\u00d6ffnen"), delegate { Settings("--page modes"); });
            }),
            page("start", T("First steps", "Erste Schritte"), T("A few choices. Each one applies at once, and Settings can change it later.", "Ein paar Entscheidungen. Jede gilt sofort, und in den Einstellungen l\u00e4sst sie sich sp\u00e4ter \u00e4ndern."), p =>
            {
                var s = HelperSettings.Load();
                p.Choice(T("Layout", "Layout"), T("How Tiling arranges windows; Win+Shift+L changes it per workspace", "Wie Kacheln die Fenster anordnet; Win+Umschalt+L \u00e4ndert es je Arbeitsfl\u00e4che"),
                    new[] { T("GlazeWM's own", "GlazeWM selbst") }.Concat(LayoutNames.Titles).ToArray(), Array.IndexOf(LayoutNames.Ids, LayoutNames.Default(s)) + 1, i =>
                    {
                        var x = HelperSettings.Load();
                        if (i == 0) x.Remove(LayoutNames.DefaultKey); else x[LayoutNames.DefaultKey] = LayoutNames.Ids[i - 1];
                        x.Remove(LayoutNames.OwnKey);
                        HelperSettings.Save(x);
                    });
                p.Choice(T("Focus follows mouse", "Fokus folgt der Maus"), T("The window under the mouse gets what you type", "Das Fenster unter der Maus bekommt die Eingaben"),
                    new[] { T("Off", "Aus"), T("On", "An") }, WindowsPage.FocusMode() == "off" ? 0 : 1, i => WindowsPage.SetFocusMode(i == 0 ? "off" : "windows"));
                p.Choice(T("Mouse follows focus", "Maus folgt dem Fokus"), T("The mouse goes along to the window you pick with a key", "Die Maus springt mit zum Fenster, das du per Taste w\u00e4hlst"),
                    new[] { T("Off", "Aus"), T("On", "An") }, HelperSettings.Flag(s, "mouse_follows_focus", true) ? 1 : 0, i => Set("mouse_follows_focus", i == 1));
                string bar = Json.Get(s, "taskbar") as string;
                p.Choice(T("Windows taskbar", "Windows-Taskleiste"), T("The bar replaces it; Win+Ctrl+T shows it when needed", "Die Leiste ersetzt sie; Win+Strg+T zeigt sie bei Bedarf"),
                    new[] { T("Auto-hide", "Automatisch ausblenden"), T("Hidden", "Ausgeblendet"), T("Shown", "Angezeigt") }, bar == "hidden" ? 1 : bar == "shown" ? 2 : 0,
                    i => Set("taskbar", new[] { "autohide", "hidden", "shown" }[i]));
                p.Choice(T("See-through windows", "Durchscheinende Fenster"), T("Windows without the focus let the wallpaper show through", "Fenster ohne Fokus lassen das Hintergrundbild durchscheinen"),
                    new[] { T("Off", "Aus"), T("On", "An") }, SeeThrough.General(s) ? 1 : 0, i => Set(SeeThrough.Key, i == 1));
                p.Choice(T("Disable all AI features", "Alle KI-Funktionen abschalten"), T("No AI popup, no AI agents, nothing about them in the settings. Settings > AI brings them back", "Kein KI-Popup, keine KI-Agenten, nichts davon in den Einstellungen. Einstellungen > KI holt sie zur\u00fcck"),
                    new[] { T("Off", "Aus"), T("On", "An") }, Ai.Off ? 1 : 0, i => { Ai.SetOff(i == 1); BarConfig.Write(); });
                p.Choice(T("Logging", "Protokoll"), T("Only errors, only on this PC, without names, files or addresses. It is shared only if you choose to", "Nur Fehler, nur auf diesem PC, ohne Namen, Dateien oder Adressen. Geteilt wird es nur, wenn du es willst"),
                    new[] { T("Off", "Aus"), T("On", "An") }, ErrorLog.On ? 1 : 0, i => ErrorLog.Choose(i == 1));
                p.Do(T("Theme", "Theme"), T("Colours and wallpaper for everything", "Farben und Hintergrundbild f\u00fcr alles"), T("Choose", "W\u00e4hlen"), delegate { Run(Path.Combine(Sys.ThemeDir, "MadomakaseThemes.exe"), ""); });
            }),
            page("windows", T("Windows", "Fenster"), T("They arrange themselves; you say which one and how.", "Sie ordnen sich selbst an; du sagst, welches und wie."), p =>
            {
                if (!Tiles) p.Text(T("Windows do not arrange themselves on this PC at the moment: tiling is switched off. The page Modes turns it on.",
                                     "Auf diesem PC ordnen sich Fenster gerade nicht an: Kacheln ist ausgeschaltet. Die Seite Modi schaltet es ein."));
                p.Add(new LayoutPicture(), 6);
                p.Keys("Next layout", T("Next layout for this workspace, as in the pictures", "N\u00e4chstes Layout dieser Arbeitsfl\u00e4che, wie in den Bildern"));
                p.Keys("Focus left", T("Go to the window on that side", "Zum Fenster auf dieser Seite"), true, T("Arrows", "Pfeile"));
                p.Keys("Move window left", T("Move the window to that side", "Das Fenster auf diese Seite schieben"), true, T("Arrows", "Pfeile"));
                p.Keys("One window large, inside the gaps", T("One window large, and back", "Ein Fenster gro\u00df, und zur\u00fcck"));
                p.Keys("Toggle fullscreen", T("Fullscreen, over the bar", "Vollbild, \u00fcber der Leiste"));
                p.Keys("Close window", T("Close the window", "Das Fenster schlie\u00dfen"));
                p.Keys("Toggle floating", T("Let it float, and back; drag it with the mouse", "Schweben lassen und zur\u00fcck; mit der Maus ziehen"));
                p.Text(T("With the mouse: hold the Windows key and drag anywhere in a window. The left button moves it, the right one changes its size.", "Mit der Maus: Windows-Taste halten und irgendwo im Fenster ziehen. Die linke Taste verschiebt es, die rechte \u00e4ndert seine Gr\u00f6\u00dfe."));
                p.Keys("Wider", T("Wider; the key with the minus makes it narrower", "Breiter; die Taste mit dem Minus macht es schmaler"));
                p.Keys("Tiling on / off everywhere", T("Not for you? Windows as you know them, the rest stays", "Nichts f\u00fcr dich? Fenster wie gewohnt, der Rest bleibt"));
                p.Head(T("Try it", "Probier es aus"));
                p.Task("terminal", "Terminal", T("Open a terminal: it takes the free space", "\u00d6ffne ein Terminal: es nimmt sich den freien Platz"));
                p.Task("focus", "Focus left", T("Go to the window beside", "Wechsle zum Fenster daneben"), T("Arrows", "Pfeile"));
                p.Task("layout", "Next layout", T("Switch to the next layout", "Wechsle zum n\u00e4chsten Layout"));
            }),
            page("workspaces", T("Workspaces", "Arbeitsfl\u00e4chen"), T("Ten on every monitor. The bar shows them, the mouse decides which monitor is meant.", "Zehn auf jedem Monitor. Die Leiste zeigt sie, die Maus bestimmt den Monitor."), p =>
            {
                p.Choice(T("Several workspaces", "Mehrere Arbeitsfl\u00e4chen"), T("Off: only one per monitor, and no numbers in the bar", "Aus: nur eine je Monitor, und keine Zahlen in der Leiste"),
                    new[] { T("Off", "Aus"), T("On", "An") }, HelperSettings.Workspaces(HelperSettings.Load()) ? 1 : 0, i => Set(HelperSettings.WorkspacesKey, i == 1));
                p.Add(new MonitorPicture(), 6);
                p.Keys("Go to workspace 1", T("Go to a workspace of the monitor with the mouse", "Zu einer Arbeitsfl\u00e4che des Monitors mit der Maus"), true, "1 ... 0");
                p.Keys("Move window to workspace 1", T("Take the window along to a workspace", "Das Fenster mitnehmen"), true, "1 ... 0");
                p.Keys("Next workspace", T("Next workspace that has windows", "N\u00e4chste Arbeitsfl\u00e4che mit Fenstern"));
                p.Keys("Last used workspace", T("Back to the last one", "Zur\u00fcck zur letzten"));
                p.Keys("Next workspace (also empty)", T("Next one, also empty", "N\u00e4chste, auch leere"));
                p.Keys("Next monitor", T("Next monitor", "N\u00e4chster Monitor"));
                p.Head(T("Without the keyboard", "Ohne Tastatur"));
                p.Text(T("Click a number in the bar, or turn the mouse wheel over them. On a touchpad: four fingers to the left or right for workspaces, three fingers for the window beside.",
                         "Klicke auf eine Zahl in der Leiste oder drehe dort das Mausrad. Auf dem Touchpad: vier Finger nach links oder rechts f\u00fcr Arbeitsfl\u00e4chen, drei Finger f\u00fcr das Fenster daneben."));
                p.Head(T("Try it", "Probier es aus"));
                p.Task("workspace", "Go to workspace 2", T("Go to workspace 2, and back to 1", "Wechsle zu Arbeitsfl\u00e4che 2 und zur\u00fcck zu 1"));
            }),
            page("apps", T("Apps", "Programme"), T("The launcher finds programs, files, settings and more.", "Der Starter findet Programme, Dateien, Einstellungen und mehr."), p =>
            {
                p.Keys("Launcher", T("Launcher", "Starter"));
                p.Keys("Terminal", "Terminal");
                p.Keys("Choose a terminal", T("Choose one: PowerShell, Linux ... also as administrator", "Eines w\u00e4hlen: PowerShell, Linux ... auch als Administrator"));
                p.Keys("Web browser", T("Web browser", "Webbrowser"));
                p.Keys("File explorer", "Explorer");
                p.Keys("Power menu", T("Lock, sign off, sleep, restart, shut down", "Sperren, abmelden, Energie sparen, neu starten, herunterfahren"));
                p.Head("Flow Launcher");
                p.Text(T("It also calculates (type 12*7), opens web sites and searches the web. Plugins add more: type \"pm install\" and a space to see them.",
                         "Er rechnet auch (tippe 12*7), \u00f6ffnet Webseiten und sucht im Web. Plugins k\u00f6nnen mehr: tippe \"pm install\" und ein Leerzeichen."));
                p.Text(T("Type \"mado\" to see only the pages of Madomakase Settings, and go on typing to find one: \"mado bar\".",
                         "Tippe \"mado\", um nur die Seiten der Einstellungen von Madomakase zu sehen, und tippe weiter, um eine zu finden: \"mado leiste\"."));
                if (FileSearch.Exe == null && FileSearch.Flow) p.Do(T("Look for files a lot?", "Du suchst oft Dateien?"), T("Then we recommend Everything: Flow Launcher finds every file on all drives with it, at once", "Dann empfehlen wir Everything: Damit findet Flow Launcher jede Datei auf allen Laufwerken, sofort"), T("Look", "Ansehen"), delegate { Settings("--page software"); });
                p.Do(T("Try it", "Ausprobieren"), T("Opens the launcher", "\u00d6ffnet den Starter"), T("Open", "\u00d6ffnen"), delegate { Helper("--launcher"); });
                p.Do(T("Its settings", "Seine Einstellungen"), T("Plugins, web searches, its own shortcuts", "Plugins, Websuchen, eigene Tastenk\u00fcrzel"), T("Open", "\u00d6ffnen"), delegate { Helper("--launcher-settings"); });
                p.Link(T("Plugins", "Plugins"), T("What there is for it", "Was es daf\u00fcr gibt"), "https://www.flowlauncher.com/plugins/");
            }),
            page("features", T("More features", "Mehr Funktionen"), T("What else is there. Widgets switched on here appear on the bar at once.", "Was es noch gibt. Hier eingeschaltete Widgets sind sofort auf der Leiste."), p =>
            {
                p.Head(T("One key press away", "Einen Tastendruck entfernt"));
                if (!Ai.Off) p.Keys("Ask AI (the bar's AI popup)", T("Ask an AI from anywhere; the answer appears right there", "Von \u00fcberall eine KI fragen; die Antwort erscheint gleich dort"));
                if (!Ai.Off) p.Keys("Choose an AI", T("Opens the AI you choose: a page, an app or an agent (Settings > AI)", "\u00d6ffnet die KI, die du ausw\u00e4hlst: Seite, App oder Agent (Einstellungen > KI)"));
                p.Keys("Screenshot", T("A screenshot, to copy, save, open or share", "Ein Bildschirmfoto: kopieren, speichern, \u00f6ffnen, teilen"));
                p.Keys("Record the screen", T("A video of the screen, with Windows' own recorder", "Ein Video vom Bildschirm, mit dem Rekorder von Windows"));
                p.Keys("Notifications (the bar's popup)", T("Your notifications: arrows, Enter opens, Del clears", "Deine Benachrichtigungen: Pfeile, Enter \u00f6ffnet, Entf l\u00f6scht"));
                p.Keys("Remote PCs (the bar's popup)", T("Other PCs: AnyDesk, TeamViewer, RustDesk, Remote Desktop, Moonlight, SSH", "Andere PCs: AnyDesk, TeamViewer, RustDesk, Remotedesktop, Moonlight, SSH"));
                p.Keys("Tasks (the bar's popup)", T("To-dos and reminders: type \"Tea in 20 min\"", "Aufgaben und Erinnerungen: \"Tee in 20 min\" eintippen"));
                p.Keys("Calendar (the bar's popup)", T("The calendar: events, tasks, search; F11 for all of the screen", "Der Kalender: Termine, Aufgaben, Suche; F11 f\u00fcr den ganzen Bildschirm"));
                p.Head(T("Widgets of the bar", "Widgets der Leiste"));
                if (!Ai.Off) p.Widget("ai", T("AI", "KI"), T("Ask Claude Code, Codex, Gemini CLI or Ollama, also from a sandbox", "Claude Code, Codex, Gemini CLI oder Ollama fragen, auch aus einer Sandbox"));
                p.Widget("notifications", T("Notifications", "Benachrichtigungen"), JustBar.On ? T("What madomakase tells you, in a list; silent mode", "Was madomakase dir sagt, als Liste; lautlos schalten")
                                                                                             : T("A list of them, silent mode, apps you can block", "Eine Liste davon, lautlos schalten, Apps blockieren"));
                p.Widget("localsend", "LocalSend", T("Files and text to phones and PCs nearby", "Dateien und Text an Handys und PCs in der N\u00e4he"));
                p.Widget("remote", T("Remote PCs", "Andere PCs"), T("Your connections in one list, with favourites", "Deine Verbindungen in einer Liste, mit Favoriten"));
                p.Widget("messages", T("Messages", "Nachrichten"), T("New ones from WhatsApp, Signal and Telegram, and your contacts", "Neue von WhatsApp, Signal und Telegram und deine Kontakte"));
                p.Widget("remind", T("Tasks", "Aufgaben"), T("To-dos, \"remind me in 20 minutes\", and tasks for the AI, every day at 9", "Was zu tun ist, \"erinnere mich in 20 Minuten\" und Aufgaben f\u00fcr die KI, jeden Tag um 9"));
                p.Widget("terminal", "Terminal", T("PowerShell and your Linux distributions", "PowerShell und deine Linux-Distributionen"));
                p.Widget("nettools", T("Network tools", "Netzwerk-Werkzeuge"), T("Ping, DNS, ports, devices, speed test", "Ping, DNS, Ports, Ger\u00e4te, Geschwindigkeitstest"));
                p.Widget("traffic", T("Network traffic", "Netzwerkverkehr"), T("Download and upload now, and the use per day", "Down- und Upload jetzt und der Verbrauch je Tag"));
                p.Widget("cpu", T("Processor", "Prozessor"), T("How busy it is", "Wie ausgelastet er ist"));
                p.Widget("memory", T("Memory", "Arbeitsspeicher"), T("How much is in use", "Wie viel belegt ist"));
                p.Widget("mic", T("Microphone", "Mikrofon"), T("One click switches all microphones off, or on again", "Ein Klick schaltet alle Mikrofone aus oder wieder an"));
                p.Widget("nightlight", T("Night light", "Nachtmodus"), T("Warmer colours in the evening", "W\u00e4rmere Farben am Abend"));
                p.Widget("caffeine", T("Caffeine", "Koffein"), T("Keeps the PC and the display awake for a while", "H\u00e4lt PC und Bildschirm eine Weile wach"));
                p.Widget("keyboard", T("Keyboard layout", "Tastaturlayout"), T("For more than one language", "F\u00fcr mehr als eine Sprache"));
                p.Head(T("In the settings", "In den Einstellungen"));
                string open = T("Open", "\u00d6ffnen");
                p.Do(T("Calendar", "Kalender"), T("Your events, with a click on the time or the date", "Deine Termine, mit einem Klick auf Uhrzeit oder Datum"), T("Open", "\u00d6ffnen"), delegate { Settings("--page calendar"); });
                p.Do(T("Sync Devices", "Ger\u00e4te synchronisieren"), T("Your tasks and your calendar on all your PCs and on your phone", "Deine Aufgaben und dein Kalender auf allen PCs und dem Handy"), open, delegate { Settings("--page sync"); });
                if (!Ai.Off) p.Do(T("Make your own", "Selbst gemacht"), JustBar.On ? T("Describe a widget or a tool; your AI agent makes it", "Beschreibe ein Widget oder ein Werkzeug; dein KI-Agent baut es") : T("Describe a theme, a widget or a tool; your AI agent makes it", "Beschreibe ein Theme, ein Widget oder ein Werkzeug; dein KI-Agent baut es"), open, delegate { Settings("--page own"); });
                if (!JustBar.On) p.Do(T("Notifications", "Benachrichtigungen"), T("Popups in the look of the desktop instead of Windows' own", "Popups im Stil des Desktops statt der von Windows"), open, delegate { Settings("--page notifications"); });
                p.Do(T("PowerShell profile", "PowerShell-Profil"), T("A nicer prompt, icons and short commands", "Sch\u00f6nere Eingabezeile, Symbole und kurze Befehle"), open, delegate { Settings("--page system"); });
                p.Do(T("Health", "Zustand"), T("Is everything running, and what is missing for what?", "L\u00e4uft alles, und was fehlt wof\u00fcr?"), open, delegate { Settings("--page health"); });
                p.Head(T("Try it", "Probier es aus"));
                if (!Ai.Off) p.Task("ai", "Ask AI (the bar's AI popup)", T("Open the AI popup, then Esc", "\u00d6ffne das KI-Popup, dann Esc"));
                p.Task("shot", "Screenshot", T("Start a screenshot, then Esc", "Starte ein Bildschirmfoto, dann Esc"));
            }),
            page("programs", T("Programs", "Programme dazu"), T("Some features need a program that is not part of madomakase. Take what you want.", "Manche Funktionen brauchen ein Programm, das nicht dabei ist. Nimm, was du willst."), p => p.Programs()),
            page("yours", T("Make it yours", "Anpassen"), T("Every change applies at once, and updates keep it.", "Jede \u00c4nderung gilt sofort, und Updates behalten sie."), p =>
            {
                string open = T("Open", "\u00d6ffnen");
                p.Do(T("Theme", "Theme"), T("Colours and wallpaper for everything", "Farben und Hintergrundbild f\u00fcr alles"), T("Choose", "W\u00e4hlen"), delegate { Run(Path.Combine(Sys.ThemeDir, "MadomakaseThemes.exe"), ""); });
                p.Do(T("Bar", "Leiste"), T("Which widgets, where, how high", "Welche Widgets, wo, wie hoch"), open, delegate { Settings("--page bar"); });
                p.Do(T("Windows", "Fenster"), T("Gaps, borders, see-through windows, mouse, taskbar", "Abst\u00e4nde, Rahmen, durchscheinende Fenster, Maus, Taskleiste"), open, delegate { Settings("--page windows"); });
                p.Do(T("Workspaces", "Arbeitsfl\u00e4chen"), T("The layout of each workspace", "Das Layout jeder Arbeitsfl\u00e4che"), open, delegate { Settings("--page workspaces"); });
                p.Do(T("Shortcuts", "Tastenk\u00fcrzel"), T("Change them, add your own", "\u00c4ndern, eigene hinzuf\u00fcgen"), open, delegate { Settings("--page keybindings"); });
                p.Command();
                p.Do("Flow Launcher", T("Its own settings", "Seine eigenen Einstellungen"), open, delegate { Helper("--launcher-settings"); });
                p.Do(T("Sound", "Sound"), T("Devices and volume", "Ger\u00e4te und Lautst\u00e4rke"), open, delegate { Settings("--page sound"); });
                p.Do(T("Network", "Netzwerk"), T("Wi-Fi networks", "WLAN-Netze"), open, delegate { Settings("--page network"); });
                p.Do(T("Updates", "Updates"), T("Is there a newer version?", "Gibt es eine neuere Version?"), open, delegate { Settings("--page updates"); });
            }),
            page("help", T("Help and links", "Hilfe und Links"), T("If something is in the way, and where to read more.", "Wenn etwas st\u00f6rt, und wo es mehr zu lesen gibt."), p =>
            {
                string open = T("Open", "\u00d6ffnen");
                p.Keys("Pause / resume tiling", T("Pause everything, also the shortcuts; again to go on", "Alles pausieren, auch die K\u00fcrzel; nochmal: weiter"));
                p.Keys("Redraw all windows", T("A window is in the wrong place: arrange all again", "Ein Fenster ist falsch: alle neu anordnen"));
                p.Keys("Windows taskbar hidden / shown", T("Windows' own taskbar", "Die Taskleiste von Windows"));
                p.Text(T("Games: full screen ones are left alone by themselves.", "Spiele im Vollbild werden von selbst in Ruhe gelassen."));
                p.Do(T("Shortcuts to print", "Tastenk\u00fcrzel zum Ausdrucken"), T("A page for the browser: print it or save it as PDF", "Eine Seite im Browser: drucken oder als PDF speichern"), open, Sheet.Print);
                p.Link(T("Manual", "Anleitung"), T("Everything in detail (English)", "Alles im Detail (Englisch)"), Repository + "#readme");
                p.Do(T("Report a problem", "Problem melden"), T("Or suggest something", "Oder etwas vorschlagen"), open, delegate { Settings("--page feedback"); });
                p.Link("Flow Launcher", T("Its documentation", "Seine Dokumentation"), "https://www.flowlauncher.com/docs/");
                p.Link("GlazeWM", T("The window manager below all this", "Der Fenstermanager darunter"), "https://github.com/glzr-io/glazewm");
                p.Link("YASB", T("The bar", "Die Leiste"), "https://github.com/amnweb/yasb");
                p.Link("Omarchy", T("Where the look and the shortcuts come from", "Woher Aussehen und K\u00fcrzel stammen"), "https://omarchy.org");
                p.Text(T("This guide is in Settings > Quick start whenever you need it. To uninstall: Windows Settings > Apps > Installed apps > madomakase.",
                         "Diese Anleitung findest du jederzeit unter Einstellungen > Quick start. Deinstallieren: Windows-Einstellungen > Apps > Installierte Apps > madomakase."));
            }),
            new NewsPage(textWidth),
        }.Where(p => JustBar.HasGuide(p.Key)).Select(p => small.FirstOrDefault(x => x.Key == p.Key) ?? p).ToList();
    }

    // "Just features and bar": Windows is as always, so there is less to learn
    static List<Page> Small(Func<string, string, string, Action<GuidePage>, Page> page)
    {
        string open = T("Open", "\u00d6ffnen");
        return new List<Page>
        {
            page("hello", T("Welcome", "Willkommen"), T("Windows as you know it, and a bar with a few useful things.", "Windows, wie du es kennst, und eine Leiste mit ein paar n\u00fctzlichen Dingen."), p =>
            {
                p.Head(T("The idea", "Die Idee"));
                p.Text(T("Your windows, the taskbar and its icons work as always. New is the bar at the top: click something on it, and it opens.",
                         "Deine Fenster, die Taskleiste und ihre Symbole funktionieren wie immer. Neu ist die Leiste oben: Klicke etwas darauf an, und es \u00f6ffnet sich."));
                p.Text(T("The bar is light or dark, as your taskbar is: Windows Settings > Personalisation > Colours.", "Die Leiste ist hell oder dunkel, so wie deine Taskleiste: Windows-Einstellungen > Personalisierung > Farben."));
                p.Head(T("On the bar", "Auf der Leiste"));
                p.Keys("Tasks (the bar's popup)", T("To-dos and reminders: type \"Tea in 20 min\"", "Aufgaben und Erinnerungen: \"Tee in 20 min\" eintippen"));
                p.Keys("Calendar (the bar's popup)", T("The calendar: a click on the time or the date does the same", "Der Kalender: Ein Klick auf Uhrzeit oder Datum macht dasselbe"));
                if (!Ai.Off) p.Keys("Ask AI (the bar's AI popup)", T("Ask an AI from anywhere; the answer appears right there", "Von \u00fcberall eine KI fragen; die Antwort erscheint gleich dort"));
                p.Text(T("The bell keeps what madomakase tells you: tasks that are due, events, answers of the AI. All other notifications come from Windows, as before.",
                         "Die Glocke sammelt, was madomakase dir sagt: f\u00e4llige Aufgaben, Termine, Antworten der KI. Alle anderen Benachrichtigungen kommen wie bisher von Windows."));
                p.Head(T("If you only remember two", "Wenn du dir nur zwei merkst"));
                p.Keys("Settings", T("All settings of madomakase", "Alle Einstellungen von madomakase"));
                p.Keys("Shortcut sheet", T("All shortcuts on one screen; to print, too", "Alle Tastenk\u00fcrzel auf einen Blick, auch zum Ausdrucken"));
                p.Head(T("Try it", "Probier es aus"));
                if (!Ai.Off) p.Task("ai", "Ask AI (the bar's AI popup)", T("Open the AI popup, then Esc", "\u00d6ffne das KI-Popup, dann Esc"));
                p.Task("sheet", "Shortcut sheet", T("Open the shortcut sheet, then Esc", "\u00d6ffne die Tastenk\u00fcrzel, dann Esc"));
            }),
            page("start", T("First steps", "Erste Schritte"), T("A few choices. Each one applies at once, and Settings can change it later.", "Ein paar Entscheidungen. Jede gilt sofort, und in den Einstellungen l\u00e4sst sie sich sp\u00e4ter \u00e4ndern."), p =>
            {
                var layout = new Dictionary<string, object>();
                try { layout = Json.ReadFile(HelperSettings.LayoutFile); } catch { }
                Action<string, object> bar = (key, value) =>
                {
                    var l = Json.ReadFile(HelperSettings.LayoutFile);
                    if (value == null) l.Remove(key); else l[key] = value;
                    Json.WriteFile(HelperSettings.LayoutFile, l);
                    BarConfig.Write();
                };
                p.Choice(T("Width of the bar", "Breite der Leiste"), T("All of the screen, or only as wide as what is on it", "Der ganze Bildschirm oder nur so breit wie das, was darauf ist"),
                    new[] { T("Full width", "Ganze Breite"), T("As its widgets", "Wie ihre Widgets") }, BarConfig.Fits(layout) ? 1 : 0, i => bar("width", i == 1 ? "fit" : null));
                p.Choice(T("Hide the bar by itself", "Leiste automatisch ausblenden"), T("It comes when the mouse touches the top of the screen", "Sie kommt, wenn die Maus den oberen Rand ber\u00fchrt"),
                    new[] { T("Off", "Aus"), T("On", "An") }, Json.Get(layout, "auto_hide") as bool? == true ? 1 : 0, i => bar("auto_hide", i == 1 ? (object)true : null));
                p.Choice(T("Disable all AI features", "Alle KI-Funktionen abschalten"), T("No AI popup, no AI agents, nothing about them in the settings. Settings > AI brings them back", "Kein KI-Popup, keine KI-Agenten, nichts davon in den Einstellungen. Einstellungen > KI holt sie zur\u00fcck"),
                    new[] { T("Off", "Aus"), T("On", "An") }, Ai.Off ? 1 : 0, i => { Ai.SetOff(i == 1); BarConfig.Write(); });
                p.Choice(T("Logging", "Protokoll"), T("Only errors, only on this PC, without names, files or addresses. It is shared only if you choose to", "Nur Fehler, nur auf diesem PC, ohne Namen, Dateien oder Adressen. Geteilt wird es nur, wenn du es willst"),
                    new[] { T("Off", "Aus"), T("On", "An") }, ErrorLog.On ? 1 : 0, i => ErrorLog.Choose(i == 1));
                p.Command();
            }),
            page("yours", T("Make it yours", "Anpassen"), T("Every change applies at once, and updates keep it.", "Jede \u00c4nderung gilt sofort, und Updates behalten sie."), p =>
            {
                p.Do(T("Bar", "Leiste"), T("Which widgets, where, how high", "Welche Widgets, wo, wie hoch"), open, delegate { Settings("--page bar"); });
                p.Do(T("Shortcuts", "Tastenk\u00fcrzel"), T("Change them, add your own", "\u00c4ndern, eigene hinzuf\u00fcgen"), open, delegate { Settings("--page keybindings"); });
                p.Do(T("Notifications", "Benachrichtigungen"), T("Those of madomakase: how long, silent, the sound", "Die von madomakase: wie lange, lautlos, der Klang"), open, delegate { Settings("--page notifications"); });
                p.Do(T("Updates", "Updates"), T("Is there a newer version?", "Gibt es eine neuere Version?"), open, delegate { Settings("--page updates"); });
            }),
            page("help", T("Help and links", "Hilfe und Links"), T("If something is in the way, and where to read more.", "Wenn etwas st\u00f6rt, und wo es mehr zu lesen gibt."), p =>
            {
                p.Text(T("Want windows that arrange themselves, workspaces, a launcher and themes, too? Run the setup of madomakase again and choose one of the other ways. Your settings, tasks and the calendar stay.",
                         "Du willst auch Fenster, die sich selbst anordnen, Arbeitsfl\u00e4chen, einen Starter und Themes? Starte das Setup von madomakase noch einmal und w\u00e4hle eine der anderen Arten. Einstellungen, Aufgaben und der Kalender bleiben."));
                p.Link(T("Setup", "Setup"), T("Of the newest version", "Der neuesten Version"), Repository + "/releases/latest");
                p.Do(T("Shortcuts to print", "Tastenk\u00fcrzel zum Ausdrucken"), T("A page for the browser: print it or save it as PDF", "Eine Seite im Browser: drucken oder als PDF speichern"), open, Sheet.Print);
                p.Link(T("Manual", "Anleitung"), T("Everything in detail (English)", "Alles im Detail (Englisch)"), Repository + "#readme");
                p.Do(T("Report a problem", "Problem melden"), T("Or suggest something", "Oder etwas vorschlagen"), open, delegate { Settings("--page feedback"); });
                p.Link("YASB", T("The bar", "Die Leiste"), "https://github.com/amnweb/yasb");
                p.Text(T("This guide is in Settings > Quick start whenever you need it. To uninstall: Windows Settings > Apps > Installed apps > madomakase.",
                         "Diese Anleitung findest du jederzeit unter Einstellungen > Quick start. Deinstallieren: Windows-Einstellungen > Apps > Installierte Apps > madomakase."));
            }),
        };
    }

    static bool Tiles { get { return HelperSettings.Flag(HelperSettings.Load(), "tiling", true); } }
    static void Set(string key, object value) { var s = HelperSettings.Load(); s[key] = value; HelperSettings.Save(s); }
}

// one page of the guide
class GuidePage : Page
{
    readonly List<Binding> keys;
    protected readonly int width;
    readonly Action<GuidePage> build;
    bool afterRows;                                                  // text right below shortcuts or buttons gets some room
    public GuidePage(string key, string title, string subtitle, List<Binding> keys, int width, Action<GuidePage> build) : base(key, title, subtitle) { this.keys = keys; this.width = width; this.build = build; }
    protected override void Build() { mode = Mode; build(this); }

    // the page speaks of tiling or the taskbar, and that was switched meanwhile on another one
    string mode;
    static string Mode { get { var s = HelperSettings.Load(); return HelperSettings.Flag(s, "tiling", true) + " " + Json.Get(s, "taskbar"); } }
    public override void Shown() { if (build != null && mode != Mode) Again(); }

    public void Add(Control c, int gap) { afterRows = c is KeyRow; c.Width = width; Body.Add(c, Theme.Px(gap)); }
    public void Head(string text) { afterRows = false; Body.Add(new Heading(text, null), Theme.Px(2)); }

    public void Text(string text)
    {
        if (afterRows) Body.Space(6);
        afterRows = false;
        int height;
        using (var f = Theme.Font(13)) height = TextRenderer.MeasureText(text, f, new Size(width, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
        Body.Add(new Note(text, 1) { Height = height + Theme.Px(4), Colour = Theme.Fg }, Theme.Px(8));
    }

    Binding Find(string action) { return keys.FirstOrDefault(x => Keybinds.Describe(x.Command) == action); }

    // the keys of a binding; last: what stands for its last key ("1 ... 0", arrows) when they follow the usual ones
    static List<string> Caps(Binding b, string last)
    {
        var caps = Sheet.Caps(b);
        if (last != null && (b.Key == "1" || b.Key == "left")) caps[caps.Count - 1] = last;
        return caps;
    }

    // a shortcut, by the name of its action in the keybindings' catalog
    public void Keys(string action, string text, bool shown = true, string last = null)
    {
        var b = shown ? Find(action) : null;
        if (b != null) Add(new KeyRow(Caps(b, last), text), 0);
    }

    // for those who would rather type: the same settings as a command
    public void Command()
    {
        Do(Lang.T("At home in the terminal?", "Im Terminal zu Hause?"), Lang.T("The command mado does all of this, too: mado help lists its commands", "Der Befehl mado kann das alles auch: mado help zeigt seine Befehle"),
            Lang.T("Show", "Zeigen"), SystemPage.ShowCommand);
    }

    // something to try, which ticks itself off when done
    public void Task(string id, string action, string text, string last = null)
    {
        var b = Find(action);
        if (b != null) Add(new TaskRow(id, Caps(b, last), text), 0);
    }

    public void Do(string label, string hint, string button, Action what)
    {
        var b = new Btn(button, false) { Width = Theme.Px(110) };
        b.Pressed += what;
        Body.Add(new Row(label, hint, b), 0);
        afterRows = true;
    }

    // a widget of the bar, on or off
    public void Widget(string id, string label, string hint)
    {
        var f = new Features.Feature { Widget = id };
        var t = new Toggle { Checked = Features.IsOn(f) };
        var row = new Row(label, hint, t);
        t.Changed += on =>
        {
            try
            {
                Features.Set(f, on);
                var x = on ? Extras.Missing().FirstOrDefault(e => e.Widget == id) : null;
                row.Hint = x == null ? hint : string.Format(Lang.T("{0} is not installed yet: see the page Programs", "{0} ist noch nicht installiert: siehe Seite Programme dazu"), x.Name);
            }
            catch (Exception e) { row.Hint = e.Message; }
            row.Again();
        };
        Body.Add(row, 0);
        afterRows = true;
    }

    // what other programs some features need, each with a button that installs it
    public void Programs()
    {
        Text(Lang.T("Install takes a program from winget, Microsoft's package manager, and accepts its terms for you. Settings > Software and Tools has them later, too.",
                    "Installieren holt ein Programm \u00fcber winget, die Paketverwaltung von Microsoft, und stimmt dabei seinen Bedingungen zu. Sp\u00e4ter findest du sie auch unter Einstellungen > Software und Tools."));
        Extras.Offer(Body, Again);
    }
    void Again() { Body.SuspendLayout(); Body.Clear(); Build(); Body.ResumeLayout(); Body.Restack(); }

    public void Link(string label, string hint, string url) { Do(label, hint, Lang.T("Open", "\u00d6ffnen"), delegate { Sys.Open(url); }); }

    public Chooser Choice(string label, string hint, string[] options, int index, Action<int> changed)
    {
        var c = new Chooser { Options = options, Width = Theme.Px(230) };
        c.Index = Math.Max(0, index);
        c.Changed += i => { try { changed(i); Say(label + ": " + options[i]); } catch (Exception e) { Fail(e.Message); } };
        Body.Add(new Row(label, hint, c), 0);
        afterRows = true;
        return c;
    }
}

// what is new in the installed version: the notes of its release
class NewsPage : GuidePage
{
    public NewsPage(int width) : base("news", Lang.T("What's new", "Neu"), "madomakase " + Updates.Installed, new List<Binding>(), width, null) { }

    protected override void Build() { Render(); }

    void Render()
    {
        Body.Clear();
        string version = Updates.Installed;
        Body.Add(new Heading("New features", "Switch them on here, or see where they are"), 0);
        Features.AddTo(Body, (page, row) => Guide.Settings("--page " + page));
        Head("All changes");
        if (Updates.Preview(version))
        {
            Text(Lang.T("A version from the dev branch. Its newest changes:", "Eine Version aus dem dev-Zweig. Die neuesten \u00c4nderungen:"));
            var changes = Updates.DevChanges;
            if (changes.Count > 0) Body.Add(new Notes("- " + string.Join("\n- ", changes)), Theme.Px(8));
            Link(Lang.T("All changes", "Alle \u00c4nderungen"), "dev", "https://github.com/badger2k/madomakase/commits/dev");
            return;
        }
        var st = Updates.State();
        string notes = Json.Get(st, "latest") as string == version ? UpdatesPage.Cut(Json.Get(st, "notes") as string ?? "") : "";
        if (notes != "") { Body.Add(new Notes(notes), 0); return; }
        bool ask = HelperSettings.Flag(HelperSettings.Load(), Updates.Key, true);
        Text(ask ? Lang.T("Asking GitHub...", "Frage GitHub...") : Lang.T("The notes of this version are on GitHub.", "Was neu ist, steht auf GitHub."));
        Link(Lang.T("Release notes", "Versionshinweise"), "madomakase " + version, "https://github.com/badger2k/madomakase/releases/tag/v" + version);
        if (!ask) return;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { Updates.Check(); } catch { return; }
            try { BeginInvoke((Action)delegate { if (Json.Get(Updates.State(), "latest") as string == version) { Render(); Body.Restack(); } }); } catch { }
        });
    }
}

// keys as on a keyboard, and what they do
class KeyRow : Ctl
{
    protected readonly List<string> caps;
    protected int Indent;
    public KeyRow(List<string> caps, string text) { this.caps = caps; Text = text; Height = Theme.Px(34); AccessibleName = string.Join("+", caps) + ": " + text; }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        int x = Indent, h = Theme.Px(24), y = (Height - h) / 2;
        using (var f = Theme.Font(12))
            foreach (var c in caps)
            {
                var r = new Rectangle(x, y, Math.Max(h, Theme.Measure(c, f).Width + Theme.Px(14)), h);
                using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, r);
                using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
                Theme.Text(g, c, f, r, Theme.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x = r.Right + Theme.Px(5);
            }
        int left = Math.Max(x + Theme.Px(12), Theme.Px(250));
        using (var f = Theme.Font(13)) Theme.Text(g, Text, f, new Rectangle(left, 0, Width - left, Height), Done ? Theme.Sub : Theme.Fg, TextFormatFlags.VerticalCenter);
    }
    protected virtual bool Done { get { return false; } }
}

// "try it": a box that ticks itself
class TaskRow : KeyRow
{
    readonly string id;
    public TaskRow(string id, List<string> caps, string text) : base(caps, text)
    {
        this.id = id; Indent = Theme.Px(30);
        Tried.Changed += Changed;
        Disposed += delegate { Tried.Changed -= Changed; };
        HandleCreated += delegate { Tried.Watch(FindForm()); };
    }
    void Changed() { try { if (IsHandleCreated) BeginInvoke((Action)Invalidate); } catch { } }
    protected override bool Done { get { return Tried.Has(id); } }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        int size = Theme.Px(16), x = Theme.Px(2), y = (Height - size) / 2;
        using (var b = new SolidBrush(Done ? Theme.Accent : Theme.Panel)) g.FillRectangle(b, x, y, size, size);
        using (var p = new Pen(Done ? Theme.Accent : Theme.Muted)) g.DrawRectangle(p, x, y, size, size);
        if (Done)
            using (var p = new Pen(Theme.AccentText, Theme.Px(2)))
                g.DrawLines(p, new[] { new Point(x + size * 3 / 16, y + size / 2), new Point(x + size * 7 / 16, y + size * 12 / 16), new Point(x + size * 13 / 16, y + size * 4 / 16) });
    }
}

// what was tried; looks for it while the guide is open
static class Tried
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);

    public static event Action Changed = delegate { };
    static HashSet<string> done;
    static bool watching;
    static readonly string[] Terminals = { "WindowsTerminal", "OpenConsole", "pwsh", "powershell", "cmd", "wezterm-gui", "alacritty" };

    public static bool Has(string id)
    {
        if (done == null) done = new HashSet<string>(Json.List(Json.Get(HelperSettings.Load(), Guide.TriedKey)).OfType<string>());
        return done.Contains(id);
    }

    static void Mark(string id)
    {
        if (Has(id)) return;
        done.Add(id);
        try { var s = HelperSettings.Load(); s[Guide.TriedKey] = done.Cast<object>().ToList(); HelperSettings.Save(s); } catch { }
        Changed();
    }

    public static void Watch(Form form)
    {
        if (watching || form == null) return;
        watching = true;
        started = DateTime.UtcNow;
        var sub = JustBar.On ? null : new GlazeIpc.Subscription("focus_changed workspace_activated window_managed", e =>
        {
            string type = Json.Get(e, "eventType") as string;
            if (type == "workspace_activated" && Ready) Mark("workspace");
            else if (type == "focus_changed" && Ready) Mark("focus");
            else if (type == "window_managed")
            {
                var w = Json.Obj(Json.Get(e, "managedWindow")) ?? e;
                if (Terminals.Contains(Json.Get(w, "processName") as string ?? "", StringComparer.OrdinalIgnoreCase)) Mark("terminal");
            }
        }, null);
        string layouts = Layouts();
        var timer = new System.Windows.Forms.Timer { Interval = 300 };
        timer.Tick += delegate
        {
            if (FindWindow(null, Program.KeysTitle) != IntPtr.Zero) Mark("sheet");
            if (FindWindow(null, "Quick Launch") != IntPtr.Zero || InFront("Flow.Launcher")) Mark("launcher");
            if (Visible("AI")) Mark("ai");
            if (FindWindow(null, "madomakase screenshot") != IntPtr.Zero) Mark("shot");
            string now = Layouts();
            if (now != layouts) { layouts = now; Mark("layout"); }
        };
        timer.Start();
        form.FormClosed += delegate { if (sub != null) sub.Stop(); timer.Dispose(); };
    }

    // the bar keeps a popup that was open before as a hidden window
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    static bool Visible(string title) { IntPtr h = FindWindow(null, title); return h != IntPtr.Zero && IsWindowVisible(h); }

    // the events of the first moments are the guide's own opening
    static DateTime started;
    static bool Ready { get { return DateTime.UtcNow - started > TimeSpan.FromSeconds(2); } }

    static string Layouts() { return Json.Write(Json.Get(HelperSettings.Load(), LayoutNames.OwnKey) ?? ""); }

    static bool InFront(string program)
    {
        uint pid;
        GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName == program; } catch { return false; }
    }
}

// small monitors with windows on them
abstract class Pictures : Ctl
{
    protected Pictures() { Height = Theme.Px(118); }

    protected static Rectangle Monitor(Graphics g, int x, string name)
    {
        var r = new Rectangle(x, Theme.Px(4), Theme.Px(150), Theme.Px(84));
        using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, r);
        using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, r.X, r.Y, r.Width, Theme.Px(7));
        using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, r);
        using (var f = Theme.Font(12)) Theme.Text(g, name, f, new Rectangle(r.X, r.Bottom + Theme.Px(6), r.Width, Theme.Px(18)), Theme.Sub, TextFormatFlags.HorizontalCenter);
        return new Rectangle(r.X + Theme.Px(4), r.Y + Theme.Px(11), r.Width - Theme.Px(8), r.Height - Theme.Px(15));
    }

    // places in hundredths of the space: x, y, width, height; the first one has the focus
    protected static void Windows(Graphics g, Rectangle space, params int[] places)
    {
        for (int i = 0; i + 3 < places.Length; i += 4)
        {
            int gap = Theme.Px(2);
            var r = Rectangle.FromLTRB(space.X + space.Width * places[i] / 100 + gap, space.Y + space.Height * places[i + 1] / 100 + gap,
                space.X + space.Width * (places[i] + places[i + 2]) / 100 - gap, space.Y + space.Height * (places[i + 1] + places[i + 3]) / 100 - gap);
            using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, r);
            using (var p = new Pen(i == 0 ? Theme.Accent : Theme.Muted)) g.DrawRectangle(p, r);
        }
    }
}

class LayoutPicture : Pictures
{
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        int step = Theme.Px(172);
        Windows(g, Monitor(g, 0, Lang.T("Columns", "Spalten")), 0, 0, 33, 100, 33, 0, 34, 100, 67, 0, 33, 100);
        Windows(g, Monitor(g, step, Lang.T("Main + stack", "Haupt + Stapel")), 0, 0, 58, 100, 58, 0, 42, 50, 58, 50, 42, 50);
        Windows(g, Monitor(g, step * 2, Lang.T("Spiral", "Spirale")), 0, 0, 50, 100, 50, 0, 50, 50, 50, 50, 25, 50, 75, 50, 25, 50);
        Windows(g, Monitor(g, step * 3, "Scrolling"), 8, 0, 42, 100, 50, 0, 42, 100, 0, 0, 7, 100, 93, 0, 7, 100);
    }
}

class MonitorPicture : Pictures
{
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        Draw(g, 0, Lang.T("Left monitor: 2", "Linker Monitor: 2"), 2, 0, 0, 50, 100, 50, 0, 50, 100);
        Draw(g, Theme.Px(172), Lang.T("Right monitor: 1", "Rechter Monitor: 1"), 1, 0, 0, 100, 100);
        using (var f = Theme.Font(13))
            TextRenderer.DrawText(g, Lang.T("Every monitor has its own 1 to 10. Switching one leaves the other as it is.", "Jeder Monitor hat seine eigenen 1 bis 10. Wechselst du auf einem, bleibt der andere, wie er ist."), f,
                new Rectangle(Theme.Px(360), Theme.Px(20), Math.Max(10, Width - Theme.Px(360)), Theme.Px(80)), Theme.Fg, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
    }

    static void Draw(Graphics g, int x, string name, int current, params int[] places)
    {
        Windows(g, Monitor(g, x, name), places);
        int size = Theme.Px(3);
        for (int i = 1; i <= 5; i++)
            using (var b = new SolidBrush(i == current ? Theme.Accent : Theme.Sub)) g.FillRectangle(b, x + Theme.Px(6 * i), Theme.Px(6), size, size);
    }
}

// The modes side by side, each with a picture and what it does: click one, or Left / Right and Enter. The arrows alone switch nothing,
// as all windows move then. Switched from elsewhere (Win+Alt+T, Settings), the mark goes along.
class ModeCards : Ctl
{
    static readonly string[] Names = { "windows", "mac", "tiling" };                 // the easiest one first
    readonly ModeCard[] cards;
    FileWatch watch;

    public ModeCards()
    {
        cards = Names.Select(n => new ModeCard(n)).ToArray();
        foreach (var c in cards) { string to = c.Mode; c.Picked += delegate { Switch(to); }; }
        Controls.AddRange(cards);
        AccessibleName = Lang.T("Modes", "Modi");
        Mark();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (watch == null) watch = new FileWatch(HelperSettings.FilePath, SynchronizationContext.Current, delegate { if (!IsDisposed) Mark(); });
    }
    protected override void Dispose(bool disposing) { if (disposing && watch != null) watch.Dispose(); base.Dispose(disposing); }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (cards == null || Width < Theme.Px(300)) return;
        int gap = Theme.Px(12), wide = (Width - gap * (cards.Length - 1)) / cards.Length, high = cards.Max(c => c.Needs(wide));
        for (int i = 0; i < cards.Length; i++) cards[i].Bounds = new Rectangle(i * (wide + gap), 0, wide, high);
        Height = high;
    }

    // tiling off and no dock: none of the three
    static string Now(Dictionary<string, object> s) { return HelperSettings.Flag(s, "tiling", true) ? "tiling" : DockConfig.Windows(s) ? "windows" : DockConfig.Mac(s) ? "mac" : ""; }
    void Mark() { string now = Now(HelperSettings.Load()); foreach (var c in cards) if (c.On != (c.Mode == now)) { c.On = c.Mode == now; c.Invalidate(); } }

    void Switch(string to)
    {
        try
        {
            var s = HelperSettings.Load();
            if (Now(s) == to) return;
            if (to == "windows") DockConfig.SetWindows(s, true);
            else if (to == "mac") DockConfig.SetMac(s, true);
            else
            {
                // both go: under Windows Mode there may still be a Mac Mode
                DockConfig.SetWindows(s, false);
                DockConfig.SetMac(s, false);
                s["tiling"] = true;
            }
            HelperSettings.Save(s);
            Mark();
        }
        catch (Exception e) { Page.Status(e.Message, true); }
    }
}

class ModeCard : Pictures
{
    const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
    public readonly string Mode;
    public bool On;
    public event Action Picked;
    readonly string title, note, text;

    public ModeCard(string mode)
    {
        Mode = mode;
        if (mode == "windows")
        {
            title = Lang.T("Windows Mode", "Windows-Modus"); note = Lang.T("The easiest start", "Der leichteste Einstieg");
            text = Lang.T("Windows float and overlap, as you know it. The dock at the bottom is your taskbar, and the Windows key opens a menu with all programs. Nothing new to learn.",
                          "Fenster schweben und \u00fcberlappen sich, wie gewohnt. Das Dock unten ist deine Taskleiste, und die Windows-Taste \u00f6ffnet ein Men\u00fc mit allen Programmen. Nichts Neues zu lernen.");
        }
        else if (mode == "mac")
        {
            title = Lang.T("Mac Mode", "Mac-Modus"); note = Lang.T("If you come from a Mac", "Wenn du vom Mac kommst");
            text = Lang.T("Windows float here, too. A small dock in the middle of the bottom edge has your favourite programs and what is open.",
                          "Auch hier schweben Fenster. Ein kleines Dock unten in der Mitte zeigt deine Lieblingsprogramme und was offen ist.");
        }
        else
        {
            title = Lang.T("Tiling", "Kacheln"); note = Lang.T("The fastest with the keyboard", "Mit der Tastatur am schnellsten");
            text = Lang.T("Windows arrange themselves side by side: nothing is hidden, nothing has to be dragged. You go from one to the other with shortcuts. Give it a day or two.",
                          "Fenster ordnen sich nebeneinander an: Nichts ist verdeckt, nichts muss geschoben werden. Du wechselst mit Tastenk\u00fcrzeln zwischen ihnen. Gib dir ein, zwei Tage daf\u00fcr.");
        }
        Focusable(); Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.RadioButton; AccessibleName = title + ": " + text;
    }

    static int Edge { get { return Theme.Px(12); } }
    int Screen(int width) { return (width - 2 * Edge) * 9 / 16; }
    public int Needs(int width)
    {
        using (var f = Theme.Font(13)) return Edge * 2 + Screen(width) + Theme.Px(62) + TextRenderer.MeasureText(text, f, new Size(width - 2 * Edge, 0), Wrap).Height;
    }

    void Pick() { if (Picked != null) Picked(); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); Pick(); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Pick(); e.Handled = true; } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        var all = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, all);
        using (var p = new Pen(On ? Theme.Accent : Hot ? Theme.Muted : Theme.Line)) g.DrawRectangle(p, all);
        int wide = Width - 2 * Edge, y = Edge;

        // a small screen: the bar at the top, the windows, the dock
        var r = new Rectangle(Edge, y, wide, Screen(Width));
        using (var b = new SolidBrush(Theme.Line)) g.FillRectangle(b, r);
        using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, r.X, r.Y, r.Width, Theme.Px(7));
        int dock = Mode == "tiling" ? 0 : Theme.Px(13);
        var space = new Rectangle(r.X + Theme.Px(3), r.Y + Theme.Px(10), r.Width - Theme.Px(6), r.Height - Theme.Px(13) - dock);
        if (Mode == "tiling") Windows(g, space, 0, 0, 58, 100, 58, 0, 42, 50, 58, 50, 42, 50);
        else
        {
            // the last one drawn lies on top and has the focus
            Windows(g, space, 200, 0, 1, 1, Mode == "mac" ? 40 : 6, 5, 54, 62);
            Windows(g, space, Mode == "mac" ? 10 : 34, 30, 52, 64);
            int items = Mode == "mac" ? 5 : 6, size = Theme.Px(6), step = Theme.Px(10);
            int w = Mode == "mac" ? items * step + Theme.Px(6) : r.Width, x = r.X + (r.Width - w) / 2, top = r.Bottom - Theme.Px(12);
            using (var b = new SolidBrush(Theme.Bg)) g.FillRectangle(b, x, top - (Mode == "mac" ? Theme.Px(2) : 0), w, Theme.Px(12));
            for (int i = 0; i < items; i++)
                using (var b = new SolidBrush(i == 0 ? Theme.Accent : Theme.Sub)) g.FillRectangle(b, r.X + (r.Width - items * step) / 2 + i * step + Theme.Px(2), top + (Mode == "mac" ? Theme.Px(1) : Theme.Px(3)), size, size);
        }
        y = r.Bottom + Theme.Px(12);

        using (var f = Theme.Bold(14)) Theme.Text(g, title, f, new Rectangle(Edge, y, wide, Theme.Px(20)), On ? Theme.Accent : Theme.Fg, TextFormatFlags.Left | TextFormatFlags.NoPadding);
        if (On) using (var f = Theme.Font(12)) Theme.Text(g, Lang.T("on", "an"), f, new Rectangle(Edge, y, wide, Theme.Px(20)), Theme.Accent, TextFormatFlags.Right | TextFormatFlags.NoPadding);
        using (var f = Theme.Font(12)) Theme.Text(g, note, f, new Rectangle(Edge, y + Theme.Px(22), wide, Theme.Px(18)), Theme.Sub, TextFormatFlags.Left | TextFormatFlags.NoPadding);
        using (var f = Theme.Font(13)) TextRenderer.DrawText(g, text, f, new Rectangle(Edge, y + Theme.Px(46), wide, Height - y - Theme.Px(46)), Theme.Fg, Wrap);
        FocusRing(g, ClientRectangle);
    }
}

// a box to tick, with its text
class Check : Ctl
{
    public bool Checked;
    public event Action<bool> Changed;
    public Check(string text)
    {
        Text = text; Focusable(); Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.CheckButton; AccessibleName = text;
        using (var f = Theme.Font(13)) Size = new Size(Theme.Measure(text, f).Width + Theme.Px(40), Theme.Px(30));
    }
    void Flip() { Checked = !Checked; Invalidate(); if (Changed != null) Changed(Checked); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); Flip(); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Flip(); e.Handled = true; } }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor);
        int size = Theme.Px(16), x = Theme.Px(6), y = (Height - size) / 2;
        using (var b = new SolidBrush(Checked ? Theme.Accent : Theme.Panel)) g.FillRectangle(b, x, y, size, size);
        using (var p = new Pen(Checked || Hot ? Theme.Accent : Theme.Muted)) g.DrawRectangle(p, x, y, size, size);
        if (Checked)
            using (var p = new Pen(Theme.AccentText, Theme.Px(2)))
                g.DrawLines(p, new[] { new Point(x + size * 3 / 16, y + size / 2), new Point(x + size * 7 / 16, y + size * 12 / 16), new Point(x + size * 13 / 16, y + size * 4 / 16) });
        using (var f = Theme.Font(13)) Theme.Text(g, Text, f, new Rectangle(x + size + Theme.Px(10), 0, Width, Height), Theme.Fg, TextFormatFlags.VerticalCenter);
        FocusRing(g, ClientRectangle);
    }
}

// ---------------------------------------------------------------------- Settings > Quick start
class WelcomePage : Page
{
    readonly Toggle every = new Toggle();
    public WelcomePage() : base("welcome", "Quick start", "The guide for the first steps, the shortcut sheet, what is new.") { }

    protected override void Build()
    {
        AddButton("Guide", "The idea, your shortcuts as they are set now, first choices", "Open", true, delegate { Guide.Settings("--welcome"); });
        every.Changed += on => { try { Guide.AtSignIn = on; Say(on ? "The guide opens at every sign-in" : "The guide no longer opens by itself"); } catch (Exception e) { Fail(e.Message); } };
        Body.Add(new Row("Show at every sign-in", "Until you tick \"I am ready\" in the guide, or switch it off here", every), 0);
        AddButton("What's new", "The notes of madomakase " + Updates.Installed + "; shown once after every update", "Open", false, delegate { Guide.Settings("--welcome --page news"); });
        AddButton("Shortcut sheet", "All shortcuts on one screen (Win+?)", "Open", false, delegate { Guide.Settings("--keys"); });
        AddButton("Shortcuts to print", "A page for the browser: print it or save it as PDF", "Open", false, Sheet.Print);
        if (!JustBar.On) AddButton("Flow Launcher's settings", "Plugins, web searches, its own shortcuts", "Open", false, delegate { Guide.Helper("--launcher-settings"); });
    }

    void AddButton(string label, string hint, string text, bool primary, Action what)
    {
        var b = new Btn(text, primary) { Width = Theme.Px(110) };
        b.Pressed += what;
        Body.Add(new Row(label, hint, b), 0);
    }

    public override void Shown() { every.Checked = Guide.AtSignIn; }
}
