// Finder: what the search above the menu of Settings finds, and on which page it is. A hit opens the page and shows the row
// with that label. Rows of pages that were opened are learned by themselves; the list below is for those not opened yet and
// for other words. Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;

static class Finder
{
    public sealed class Hit { public string Page, Row, More; }
    static Hit H(string page, string row, string more) { return new Hit { Page = page, Row = row, More = more }; }

    static readonly List<Hit> all = new List<Hit>
    {
        H("bar", "Spacer", "gap room distance pixel"), H("bar", "Launcher", "flow quick launch win space start"), H("bar", "Position", "top bottom edge"), H("bar", "Bar height", "size thickness"),
        H("bar", "Font size", "text bigger smaller"), H("bar", "Transparency", "see through transparent opacity glass alpha"), H("bar", "Tasks", "todo to-do list reminders remind me later alarm timer ask send to ai answers every day schedule weather missed undo snooze postpone"), H("bar", "Shape of the workspaces", "workspace indicators round circle squircle pill rounded corners square"), H("bar", "Space between widgets", "gap distance"), H("bar", "Draw without the graphics card", "gpu nvidia memory ram battery laptop performance software"),
        H("bar", "Messages", "whatsapp signal telegram chat messenger instant contacts"),
        H("workspaces", "Several workspaces", "one single workspace only disable remove numbers virtual desktops"), H("modes", "Tile windows", "tiling floating float disable off layout"), H("modes", "Mac Mode", "macos apple dock floating no tiling windows float"), H("dock", "View of the app menu", "grid list icons tiles start menu"), H("modes", "Windows Mode", "windows key taskbar start menu floating no tiling classic windows float dock"), H("dock", "Pin a program", "start menu app pinned favourites top"), H("dock", "App menu", "start menu all programs apps launcher button a-z"), H("dock", "Width", "full wide edge to edge screen expand stretch taskbar"), H("dock", "Icons", "align alignment left center middle side"),
        H("dock", "Transparency", "see through transparent opacity glass alpha"), H("dock", "Search field", "flow launcher search box bar win space"),
        H("dock", "Show the dock", "taskbar panel launcher bottom apps pinned favourites mac"), H("dock", "Behaviour", "auto hide autohide dodge static always visible intelligent"), H("dock", "Icon size", "width bigger smaller dynamic"),
        H("dock", "Gap to the edge of the screen", "distance margin floating"), H("dock", "Space between the icons", "gap distance spacing"), H("dock", "Where", "monitor screen display"), H("dock", "Open programs", "running windows tasks"),
        H("dock", "Program", "add app pin start menu"), H("dock", "Shortcut", "add action workspace screenshot launcher"), H("dock", "File, folder or web page", "add document website url link"), H("dock", "Command", "add run script terminal"),
        H("ai", "Notice when the answer is ready", "answer done finished notification closed green icon"), H("ai", "Sound when the answer is ready", "plop noise mute"),
        H("notifications", "Silent", "do not disturb quiet focus dnd windows popup"), H("sound", "Mute notifications", "silent quiet no sound noise off plop"), H("sound", "Notification volume", "loud quiet plop tasks popup ai answer"), H("sound", "Notification sound", "tone plop chime ring bell choose tasks popup ai answer"), H("notifications", "Sound", "noise tone plop mute"),
        H("system", "Uninstall madomakase", "remove delete deinstall get rid of"),
        H("ai", "Default AI", "first enter open"), H("ai", "To choose from", "list several default service open win shift a chatgpt claude gemini copilot web app terminal browser opencode herdr docker sbx sandbox ollama lm studio jan local own server open webui llama address"), H("ai", "Agent", "provider claude code codex gemini ollama answer widget popup"), H("ai", "Model", "opus sonnet haiku fable"), H("ai", "Thinking", "effort reasoning"), H("ai", "Instructions", "prompt system short"), H("ai", "Animations", "movement motion still dots"),
        H("ai", "Answer in the sandbox", "secure insecure safe docker sbx isolated virtual machine privacy security"), H("ai", "More folders", "secure sandbox policy see read change files"), H("ai", "Internet in the sandbox", "secure network policy hosts allow block docker sbx"), H("ai", "Sandbox folder", "secure read write save files docker correct mado-sandbox"), H("ai", "Let it run commands", "secure sandbox bash python word excel pdf docx xlsx pptx office documents"), H("ai", "What it may do there", "secure sandbox folder read write save change copies corrected files"),
        H("ai", "Ask for the folder", "terminal directory"), H("ai", "Folder", "terminal directory"),
        H("ai", "Disable all AI features", "off remove no ai switch"), H("sync", "Export", "ics csv file other app google outlook apple todoist thunderbird move out take save"), H("sync", "Show a calendar of the internet", "caldav ics nextcloud icloud google outlook events appointments search find full screen day month year view birthday yearly notice alarm"), H("calendar", "A calendar of your own", "own server host write events"), H("calendar", "Tasks in the calendar", "tasks todo month days due"), H("sync", "Connect a phone", "sync synchronize caldav android mobile todo reminders tasks.org davx5 share fingerprint"), H("sync", "A calendar of your own", "own calendar host hosted events appointments write new davx5 phone caldav radicale server"), H("sync", "Events from another calendar", "import ics zip google calendar export move"), H("sync", "Daily copy", "backup export copy ics folder restore save calendar tasks"), H("sync", "This PC is the server", "host radicale install vpn wireguard tailscale guide set up"), H("sync", "Connect this PC", "client code nextcloud laptop notebook second pc sync synchronize"), H("sync", "Connect another PC", "client code laptop notebook second pc copy"), H("sync", "Tasks for the AI", "phone android ask remote answer list other pc"), H("feedback", "What is it?", "bug issue github report idea"), H("feedback", "Logging", "log errors crash privacy delete opt out off telemetry"), H("feedback", "Your coding agent", "bug fix claude codex crash error"),
        H("themes", "Theme web browsers", "chrome brave helium firefox colour color"),
        H("wallpaper", "Change by itself", "background cycle timer slideshow"), H("wallpaper", "Use", "background own pictures"), H("wallpaper", "Different on each monitor", "background screen display"), H("wallpaper", "Sign-in screen", "lock screen login logon background anmelden sperrbildschirm"), H("wallpaper", "Pictures", "background image add remove photo"),
        H("windows", "Questions for admin rights to the front", "uac prompt administrator background behind blinking elevation"),
        H("windows", "Border thickness", "width size frame thick thin line"), H("windows", "Corner radius", "square round rounded window corners"), H("windows", "Windows' own animations", "animation effects motion minimize fade slide visual effects"), H("windows", "Window border", "frame line colour"),
        H("own", "Describe it", "theme widget tool script shortcut keys rule window workspace float keybinding agent make"), H("system", "Save energy while locked", "power plan saver lock locked battery energy sleep server"), H("system", "Language", "german deutsch sprache english"), H("system", "mado in the terminal", "command line console powershell cli script shell"), H("winupdate", "Recommended", "windows update security defer delay disable off pause titus winutil profile"), H("winupdate", "Drivers through Windows Update", "driver treiber device graphics nvidia amd intel exclude hardware"), H("software", "Everything", "file search find files fast precise exact voidtools flow launcher index explorer"), H("software", "Everything in Flow Launcher", "file search find files fast precise exact voidtools index explorer"), H("software", "Virtualization", "virttoggle virtswitch hypervisor hyper-v vbs memory integrity wsl docker games gaming latency bcdedit"), H("software", "UniGetUI", "winget programs apps software install update remove package manager store scoop chocolatey"), H("software", "Chris Titus Tech's WinUtil", "ctt christitus debloat tweaks clean repair windows programs install telemetry toolbox"), H("updates", "Check once a day", "version github"), H("updates", "Versions", "release testing dev beta preview branch brave channel"), H("windows", "Win + mouse moves and sizes windows", "drag move resize larger smaller width height grab hold super key right button"), H("updates", "Install this version again", "reinstall repair broken crash power cut unfinished"), H("updates", "Offline setup", "without internet installer download copy backup usb stick standalone"), H("updates", "Go back", "rollback undo downgrade previous old version"),
    };

    public static void Know(string page, IEnumerable<string> rows)
    {
        foreach (string r in rows) if (!string.IsNullOrEmpty(r) && !all.Any(h => h.Page == page && h.Row == r)) all.Add(H(page, r, ""));
    }

    public static List<Hit> Search(string text, List<Page> pages)
    {
        var words = text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        Func<string, bool> has = t => words.All(w => t.ToLowerInvariant().Contains(w));
        Func<string, string> both = t => t + " " + Lang.X(t);                      // found by its English name too
        var hits = pages.Where(p => has(both(p.Title))).Select(p => H(p.Key, null, "")).ToList();
        hits.AddRange(all.Where(h => pages.Any(p => p.Key == h.Page) && has(both(h.Row) + " " + h.More)).OrderBy(h => Lang.X(h.Row).StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : has(both(h.Row)) ? 1 : 2));
        hits.AddRange(pages.Where(p => !has(both(p.Title)) && has(both(p.Subtitle))).Select(p => H(p.Key, null, "")));
        return hits;
    }
}
