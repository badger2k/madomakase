// Features: what came with which version, for the list after an update (Quick start > What's new, Settings > Madomakase Updates): what it
// is, where it is, and a switch where there is something to switch on. New entries go on top.
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;

static class Features
{
    public sealed class Feature { public string Since, Title, Text, Page, Row, Widget; public bool Server; public Func<bool> On; public Action<bool> Switch; }

    public static readonly List<Feature> All = new List<Feature>
    {
        new Feature { Since = "0.9.5", Title = "Speak instead of typing", Text = "Hold AltGr + right Ctrl and speak: the text stands where the cursor is. Also tasks, timers, questions to the AI and commands. The speech recognition runs on this PC; off by default", Page = "voice", Row = "Speak instead of typing" },
        new Feature { Since = "0.9.5", Title = "The bar pulses while the microphone is on", Text = "So that you see it from everywhere: a line at the edge of the bar, or all of it. And a short press of the keys can be switched off, so that only holding them records. Settings > Voice", Page = "voice", Row = "Pulsing bar" },
        new Feature { Since = "0.9.5", Title = "Voice on the bar", Text = "For everybody who does not like the small popup: bars on the bar move with your voice, then what was done stands there for some seconds, and a click takes it back. Settings > Voice > Where it shows", Page = "voice", Row = "Where it shows" },
        new Feature { Since = "0.9.5", Title = "Sharper text and even icons on the bar", Text = "Text on the bar and in its popups is drawn as Windows draws it, and every icon has the same size and the same gap to its number, also at 125 % and 150 %. Settings > Bar > Stronger text makes thin fonts bolder", Page = "bar", Row = "Stronger text" },
        new Feature { Since = "0.9.5", Title = "Your own commands by voice, and a choice of models", Text = "Settings > Voice: \"Computer, good night\" does what you chose: open something, write a text, press keys, run a tool, ask the AI. Further words for the built-in ones, tasks for the AI by voice, names, spoken signs, and four more models: smaller, more accurate, or Whisper on the graphics card", Page = "voice", Row = "New command" },
        new Feature { Since = "0.9.5", Title = "Alarms, timers and a stopwatch", Text = "A new widget on the bar: type \"10 min tea\" or \"every weekday 6:45 work\". It rings until you answer, also with the popup closed. In a terminal: mado timer 10 min", Page = "bar", Widget = "timer" },
        new Feature { Since = "0.9.5", Title = "Your phone asks the AI", Text = "With the app MadoAI for Android the AI of this PC answers on your phone, at home and over your VPN. Off by default: Settings > AI > Phones", Page = "ai", Row = "Phones" },
        new Feature { Since = "0.9.5", Title = "Antigravity CLI from Google", Text = "Google's follower of Gemini CLI answers in the AI widget, with your Google account, or in the sandbox with a key from Google AI Studio. Gemini CLI itself needs a paid key since June 2026", Page = "ai", Row = "Agent" },
        new Feature { Since = "0.9.5", Title = "No usage data from the AI tools", Text = "Claude Code, Codex and Gemini CLI send none when madomakase starts them, and Docker Sandbox and PowerShell 7 are switched to that, too", Page = "ai" },
        new Feature { Since = "0.9.5", Title = "The files of your AI", Text = "What the AI makes on your Madomakase Server can be saved on this PC, and you give it files of yours. Also from the AI widget: Files", Page = "ai", Row = "Files of the AI", Server = true },
        new Feature { Since = "0.9.4", Title = "Holidays of any country", Text = "Settings > Calendar takes them from an .ics file, as websites with holidays and other calendars give one. The calendar shows them with their name, as days off", Page = "calendar", Row = "Holidays of another country" },
        new Feature { Since = "0.9.3", Title = "The font of Windows", Text = "Settings > Themes > Font: Segoe UI makes the bar and madomakase's windows look like Windows, with Cascadia Code in the terminal. Noto Sans and Arimo are new, too", Page = "themes", Row = "Font" },
        new Feature { Since = "0.9.3", Title = "Working hours and holidays", Text = "Settings > Calendar: when you work, the holidays of your German state, and days off of your own. The calendar shades the rest, shows the holidays with their name, and says so when an event is outside of the hours", Page = "calendar", Row = "Working hours" },
        new Feature { Since = "0.9.3", Title = "Move and draw in the calendar", Text = "Drag an event to another time, day or person, or pull at its ends. Draw on the empty hours for a new one, and with the right button for blocked time. A right-click shows all that is possible, and Ctrl+Z takes it back", Page = "calendar" },
        new Feature { Since = "0.9.3", Title = "Events that repeat, with people and notes", Text = "Every day, on working days, every week, every 2 weeks, every month or every year, with an end if you like. A change asks if it is for one or for all. Contacts can be added to an event, and the contact shows the next events with them", Page = "calendar" },
        new Feature { Since = "0.9.3", Title = "Calendar and tasks for a team", Text = "If your Madomakase Server is set to a team, everybody has a private calendar and tasks, and a work calendar and work tasks that the others see. The widgets have two sides: \"Just for me\" and \"With others\" (Ctrl+Tab). There the calendar opens with the day, a column for each person, and the colour says what kind of event it is", Page = "sync", Server = true },
        new Feature { Since = "0.9.3", Title = "Contacts", Text = "People with their numbers, addresses and birthdays, on your own server and so on all your devices. Birthdays stand in the calendar, and a task or event with a name in it leads to the contact. Switch it on in Settings > Sync Devices", Page = "sync" },
        new Feature { Since = "0.9.3", Title = "Events have colours", Text = "Choose one of nine when you write an event. Your phone and other apps show it, too, if they know colours", Page = "calendar" },
        new Feature { Since = "0.9.3", Title = "The calendar shows its keys", Text = "At the bottom stand the ones that count now, and ? lists all of them", Page = "calendar" },
        new Feature { Since = "0.9.3", Title = "Your own server answers", Text = "A PC at home with Madomakase Server can answer in the AI widget of your other PCs. They need no Docker and no AI account: paste the code that the server gives", Page = "ai", Row = "My server", Server = true },
        new Feature { Since = "0.9.3", Title = "Only the addresses you list", Text = "The sandbox of the AI widget can be kept to the AI and the websites you name, everything else is blocked", Page = "ai", Row = "Internet in the sandbox" },
        new Feature { Since = "0.9.3", Title = "You choose your AIs", Text = "A new installation starts with none switched on. The AI widget asks once who answers, and Win+Shift+A opens the list to choose from. What you had chosen stays", Page = "ai", Row = "To choose from" },
        new Feature { Since = "0.9.3", Title = "The sandbox says what is missing", Text = "Setting it up now tells a restart, virtualization that is off and a problem of Docker Sandbox apart, and shows what Docker Sandbox says", Page = "ai", Row = "Answer in the sandbox" },
        new Feature { Since = "0.9.3", Title = "Just features and bar", Text = "A new choice in the setup: the bar with tasks, calendar, AI and notifications, and Windows as you know it, with its taskbar, its look and its own notifications. No tiling, launcher or themes. Run the setup again to switch, there and back", Page = "bar" },
        new Feature { Since = "0.9.3", Title = "All updates with one command", Text = "Type mado update in a terminal: it looks for new versions of madomakase, your programs and Windows, and asks which of them you want. mado update check only looks", Page = "updates" },
        new Feature { Since = "0.9.2", Title = "Connect a phone with QR codes", Text = "The guide shows the pages of the apps, the address, the name and the password as codes for the camera of the phone, and one that signs in DAVx5 at once", Page = "sync", Row = "Connect a phone" },
        new Feature { Since = "0.9.2", Title = "All programs to install in one place", Text = "AI agents, LocalSend, AnyDesk and the other programs some features need moved from Health to Software and Tools, and show there when they are installed", Page = "software" },
        new Feature { Since = "0.9.2", Title = "A calendar of your own", Text = "One of your PCs keeps it, without any service on the internet, and it is the same on your other PCs and on your phone. Click the time or the date, press Event and type Dentist friday 14:00-15:00. A click on an event changes it, and events of another calendar can be imported. Off until you switch it on", Page = "sync", Row = "A calendar of your own" },
        new Feature { Since = "0.9.2", Title = "Birthdays and notices in the calendar", Text = "An event in your own calendar can come every year, and say so before: 10 minutes, 2 days, a week. Press the buttons, or write \"Mike 29.12. every year 2 days before\". The notice rings here and stays until you answer it, and your phone gets it, too", Page = "calendar" },
        new Feature { Since = "0.9.2", Title = "The calendar on all of the screen, day and year, and a search", Text = "Win+Shift+C opens the calendar. F11 gives it all of the screen: the events and tasks are written into the days, and there is a view of the year. Tab goes from the days into the list, where Enter changes an event and Space ticks off a task. Just type, or press Ctrl+F, to search, also in all years", Page = "calendar" },
        new Feature { Since = "0.9.2", Title = "Save energy while locked", Text = "When you lock the PC, it changes to a power saver plan, and back to yours when you unlock it. Programs, servers and the network go on. Off until you switch it on", Page = "system", Row = "Save energy while locked" },
        new Feature { Since = "0.9.2", Title = "Export for other apps", Text = "The calendar and the tasks as files that Google Calendar, Outlook, Apple, Proton, Nextcloud, Thunderbird or Todoist can import. The tasks also without a server", Page = "sync", Row = "Export" },
        new Feature { Since = "0.9.2", Title = "A daily copy of tasks and calendar", Text = "As files in a folder you choose, the last 14 days. Off until you switch it on", Page = "sync", Row = "Daily copy" },
        new Feature { Since = "0.9.2", Title = "Calendar and tasks together", Text = "Click the time or the date: your tasks are on their days, to tick off there, and a button makes a new one for the day you chose. The Tasks widget shows today's events between your tasks, and Enter on one reminds you 15 minutes before", Page = "calendar", Row = "Tasks in the calendar" },
        new Feature { Since = "0.9.2", Title = "Your tasks on all your devices", Text = "The list of the Tasks widget can be the same on your other PCs and on a phone, with a server on one of your PCs, or over Nextcloud and other CalDAV servers. Settings > Sync Devices has a guide for each device. Off until you connect one", Page = "sync", Row = "Connect a phone" },
        new Feature { Since = "0.9.2", Title = "Ask your AI from your phone", Text = "One PC does the tasks for the AI, your phone and other PCs write them into a list called AI and get the answer back in the notes. From other devices the AI only gets the web, unless you allow files and commands in the sandbox. Off until you choose it", Page = "sync", Row = "Tasks for the AI" },
        new Feature { Since = "0.9.1", Title = "Make your own is checked for safety", Text = "Tools and widgets are checked for the safety rules madomakase keeps itself, and you see what they do, such as going on the internet, before you add them", Page = "own" },
        new Feature { Since = "0.9.1", Title = "The search is in the dock in Windows Mode", Text = "Win+Space, or a click on the field, and you type right in the dock. On by itself in Windows Mode, unless you switched it off", Page = "dock", Row = "Search field" },
        new Feature { Since = "0.9", Title = "Tasks with fewer clicks", Text = "Type \"Tea in 20 min\" or \"Stand-up every weekday 9:30\" in one line, or press Tab, go to a time with the arrows and press Enter. In the list Space ticks off, Enter changes, 1, 2 and 3 move a task by 10 minutes, an hour or to tomorrow, and Ctrl+Z takes the last step back. F11: the list at the left, the task or the AI's answer at the right", Page = "bar", Widget = "remind" },
        new Feature { Since = "0.9", Title = "Windows' own popups are gone", Text = "Notifications come from madomakase, with one sound, and Windows' own popups are never seen. Silent on the bell and Do not disturb in Windows are one switch now. Alarms and reminders stay until you answer them", Page = "notifications", Row = "Shown by" },
        new Feature { Since = "0.9", Title = "A sound for notifications and tasks", Text = "The soft plop of the AI widget, or one of seven others. Choose it, set how loud it is, or mute it. Windows' own notification sounds are off while madomakase shows the notifications", Page = "sound", Row = "Notification sound" },
        new Feature { Since = "0.9", Title = "Uninstall from Settings", Text = "At the bottom of Settings > System. It asks twice, and you choose what goes and what stays", Page = "system", Row = "Uninstall madomakase" },
        new Feature { Since = "0.9", Title = "The modes in the quick start guide", Text = "Three cards with a picture and what each mode is like: Windows Mode as the easiest start, Mac Mode and Tiling. A click switches. mado guide opens it", Page = "welcome" },
        new Feature { Since = "0.9", Title = "Windows' taskbar is hidden now", Text = "Everywhere, as the bar and the dock do its work. It used to slide in at the edge of the screen: that is the choice Auto-hide, and Win+Ctrl+T shows it at any time", Page = "windows", Row = "Taskbar" },
        new Feature { Since = "0.9", Title = "Find every file with Everything", Text = "Flow Launcher can look for files with Everything: all drives, any part of the name, at once. One button installs it and sets it up", Page = "software" },
        new Feature { Since = "0.9", Title = "Win+Shift+A lets you choose an AI", Text = "Your web pages, apps and agents in a list: Enter opens the first one, a number any other. With only one switched on it opens at once, as before", Page = "ai", Row = "To choose from" },
        new Feature { Since = "0.9", Title = "One workspace is enough?", Text = "Switch the others off: all windows come to one per monitor, the numbers leave the bar, and Windows gets their shortcuts back. Switched on again, all of that returns", Page = "workspaces", Row = "Several workspaces" },
        new Feature { Since = "0.9", Title = "Windows Mode", Text = "Windows float, and the dock is your taskbar: always there, edge to edge, with the app menu, which the Windows key opens. One switch, and switched off everything is as it was before", Page = "modes", Row = "Windows Mode", On = () => DockConfig.Windows(HelperSettings.Load()), Switch = on => { var s = HelperSettings.Load(); DockConfig.SetWindows(s, on); HelperSettings.Save(s); } },
        new Feature { Since = "0.9", Title = "Win+S opens the launcher", Text = "As Win+Space does: Flow Launcher instead of the search of Windows", Page = "bar", Row = "Launcher" },
        new Feature { Since = "0.9", Title = "A page for the modes", Text = "Tiling on and off, Mac Mode and Windows Mode are together on one page, right below Themes", Page = "modes" },
        new Feature { Since = "0.9", Title = "An app menu in the dock", Text = "Its button opens all your programs from A to Z, as a list or as a grid of icons. Type to find one, or right-click it to pin it at the top or to keep it in the dock. Settings, files and the power menu are beside the field", Page = "dock", Row = "App menu" },
        new Feature { Since = "0.9", Title = "Mac Mode", Text = "Windows float, and the dock takes the place of the taskbar: one switch for both. Switched off, everything is as it was before. Also in the setup, the quick start guide and as mado mac-mode", Page = "modes", Row = "Mac Mode", On = () => DockConfig.Mac(HelperSettings.Load()), Switch = on => { var s = HelperSettings.Load(); DockConfig.SetMac(s, on); HelperSettings.Save(s); } },
        new Feature { Since = "0.9", Title = "More for the dock", Text = "Across the screen or edge to edge, icons at the left, see-through, and a search field: type right in the dock, it grows with your words, and what Flow Launcher finds stands centred above it", Page = "dock", Row = "Width" },
        new Feature { Since = "0.9", Title = "Alacritty remembers its size", Text = "Where windows float, a new one is as big as the last one was made. Before that it starts with 120 columns and 30 rows", Page = "terminal" },
        new Feature { Since = "0.8.11", Title = "Reminders are Tasks now", Text = "With \"Send to AI\" the AI starts on a task by itself at its time. In its sandbox it may also work with your files, as set in Settings > AI. The answers are kept in the widget, the last 30 of each task. Win+Shift+D opens it, and F11 gives it all of the screen", Page = "bar", Widget = "remind" },
        new Feature { Since = "0.8.11", Title = "A missed AI task is made up for", Text = "Was the PC off, asleep or without a network? The task starts as soon as that is over, or waits for your click: behind the gear of the Tasks widget, or mado tasks missed", Page = "bar", Widget = "remind" },
        new Feature { Since = "0.8.11", Title = "The AI waits while you play", Text = "Its tasks do not start during a game or another program in fullscreen, but afterwards. Or pause them all until you say so: behind the gear of the Tasks widget, or mado tasks pause", Page = "bar", Widget = "remind" },
        new Feature { Since = "0.8.10", Title = "A dock", Text = "Programs, commands and shortcuts at the bottom of the screen, with the open ones beside them. It dodges windows, stays, or hides until the mouse comes. Off until you switch it on", Page = "dock", Row = "Show the dock" },
        new Feature { Since = "0.8.10", Title = "More to choose for your default AI", Text = "OpenCode as an app, in a terminal or in WSL, herdr, Docker Sandbox, and local ones: Ollama, LM Studio, Jan or the address of your own server", Page = "ai", Row = "Default AI" },
        new Feature { Since = "0.8.10", Title = "Your default AI on Win+Shift+A", Text = "A web page, an app or a coding agent in a terminal: choose one, and these keys open it from anywhere", Page = "ai", Row = "Default AI" },
        new Feature { Since = "0.8.10", Title = "A sandbox for the AI widget", Text = "Set it up once, and every answer in the widget comes from a small virtual machine. It works with the folder mado-sandbox in your user folder, and you choose what else it may see and reach", Page = "ai", Row = "Answer in the sandbox" },
        new Feature { Since = "0.8.10", Title = "The AI widget calls you", Text = "Close it while it thinks: a notice, a soft plop and a green icon tell you when the answer is ready", Page = "ai", Row = "Notice when the answer is ready" },
        new Feature { Since = "0.8.10", Title = "The AI widget on all of the screen", Text = "F11 in it, for a long conversation; F11 again makes it small", Page = "ai", Widget = "ai" },
        new Feature { Since = "0.8.10", Title = "The AI widget only answers", Text = "It has the agents that answer right there, and nothing else. All its settings are on one page", Page = "ai", Row = "Agent" },
        new Feature { Since = "0.8.9", Title = "The word mado in Flow Launcher", Text = "Type mado to see only the pages of Settings, and go on typing to find one: mado bar", Page = "bar", Row = "Launcher" },
        new Feature { Since = "0.8.9", Title = "To-dos and reminders", Text = "Write something down and say when: in 20 minutes, tomorrow at 9, every weekday. It stays on the screen until you answer: done, or later. Win+Shift+D opens the list; in the terminal: mado tasks", Page = "bar", Widget = "remind" },
        new Feature { Since = "0.8.9", Title = "Ask the AI later, or every day", Text = "A reminder can be a question: how did the match end, in an hour, or the weather, every morning at 7. The AI looks it up at that time and the answer stays on the screen until you have read it. In the AI popup: Ctrl+D", Page = "bar", Widget = "remind" },
        new Feature { Since = "0.8.9", Title = "The shape of the workspaces", Text = "Square, rounded, squircle, circle or pill. With a see-through bar they are see-through, too", Page = "bar", Row = "Shape of the workspaces" },
        new Feature { Since = "0.8.9", Title = "Choose a terminal with Win+Shift+Enter", Text = "PowerShell, your Linux distributions and the other profiles in a list. Ctrl+Shift+Enter opens one as administrator. The browser stays on Win+Shift+B", Page = "bar", Widget = "terminal" },
        new Feature { Since = "0.8.9", Title = "A picture for the sign-in screen", Text = "One of your wallpapers, there and on the lock screen. The one from before is kept", Page = "wallpaper", Row = "Sign-in screen" },
        new Feature { Since = "0.8.9", Title = "A see-through bar", Text = "Let the wallpaper show through, as much as you like. A right-click on the bar opens its settings now", Page = "bar", Row = "Transparency" },
        new Feature { Since = "0.8.9", Title = "RustDesk in the list of other PCs", Text = "Your favorites and the PCs you connected to, next to AnyDesk, TeamViewer, Remote Desktop, Moonlight and SSH", Page = "bar", Widget = "remote" },
        new Feature { Since = "0.8.9", Title = "Windows' own animations", Text = "Switch them on or off here, not deep in Windows' settings", Page = "windows", Row = "Windows' own animations" },
        new Feature { Since = "0.8.9", Title = "A setup that needs no internet", Text = "One file with all programs and wallpapers in it, for the day one of them is gone from the internet. Keep one", Page = "updates", Row = "Offline setup" },
        new Feature { Since = "0.8.9", Title = "New terminals open faster", Text = "The PowerShell profile needs half the time: 0.9 instead of 1.6 seconds. The file icons come with the first ls", Page = "system", Row = "PowerShell profile" },
        new Feature { Since = "0.8.8", Title = "Win+N opens the notifications", Text = "The list on the bar instead of Windows' own. The arrows choose, Enter opens, Del clears", Page = "bar", Widget = "notifications" },
        new Feature { Since = "0.8.8", Title = "Win+Shift+L switches the layouts", Text = "Win+L locks the PC again, as Windows has it: also when the lid is closed and by the screen saver", Page = "workspaces", Row = "Default layout" },
        new Feature { Since = "0.8.7", Title = "Settings in the terminal", Text = "The command mado changes themes, windows, the bar and nearly every other setting, updates madomakase and starts Make your own. mado help lists all of it", Page = "system", Row = "mado in the terminal" },
        new Feature { Since = "0.8.7", Title = "Questions for admin rights come to the front", Text = "Windows sometimes left them behind other windows, where nobody saw them", Page = "windows", Row = "Questions for admin rights to the front" },
        new Feature { Since = "0.8.7", Title = "Windows Update", Text = "Choose when updates of Windows come: as Microsoft has it, or a few days later. With a list of what each choice changes", Page = "winupdate", Row = "Recommended" },
        new Feature { Since = "0.8.7", Title = "Drivers through Windows Update", Text = "A switch of its own: with Windows' updates, or only from the makers of your PC and its parts", Page = "winupdate", Row = "Drivers through Windows Update" },
        new Feature { Since = "0.8.7", Title = "Updates for your other programs", Text = "UniGetUI finds, installs and updates programs in one window. Install it from here if you like", Page = "software", Row = "UniGetUI" },
        new Feature { Since = "0.8.7", Title = "Chris Titus Tech's WinUtil", Text = "Tweaks, clean-up and repairs for Windows. One button gets the newest version, checks it and starts it", Page = "software", Row = "Chris Titus Tech's WinUtil" },
        new Feature { Since = "0.8.7", Title = "All popups look calmer", Text = "Softer shades, round buttons and fields, less that stands out", Page = "bar" },
        new Feature { Since = "0.8.7", Title = "The AI popup looks calmer", Text = "One round box for the question and all choices, softer colours, small movements while an answer comes in", Page = "ai", Row = "Animations" },
        new Feature { Since = "0.8.7", Title = "Settings from the launcher", Text = "Flow Launcher finds the pages of Settings: type \"update\" or \"bar\". \"mado\" lists all of them", Page = "bar", Row = "Launcher" },
        new Feature { Since = "0.8.7", Title = "The launcher opens faster", Text = "Win+Space shows Flow Launcher in about 0.1 seconds instead of 0.4", Page = "bar", Row = "Launcher" },
        new Feature { Since = "0.8.7", Title = "The bar without the graphics card", Text = "It needs 40 to 90 MB less memory, wakes the processor less often and looks the same. You can switch it off", Page = "bar", Row = "Draw without the graphics card" },
        new Feature { Since = "0.8.6", Title = "How round the corners are", Text = "The radius of window corners in pixels. The thicker the border, the rounder they can be", Page = "windows", Row = "Corner radius" },
        new Feature { Since = "0.8.6", Title = "Easier to move about in Settings", Text = "The scrollbar can be dragged, the wheel glides, Page Up / Page Down work, and letters in the menu search", Page = "windows" },
        new Feature { Since = "0.8.6", Title = "Shortcuts and window rules by asking", Text = "Say \"Win+G opens Steam\" or \"Spotify on workspace 5\". You see what changes and what is taken, and can take it back", Page = "own" },
        new Feature { Since = "0.8.6", Title = "Find out why something does not work", Text = "Errors are written down on this PC. Your coding agent looks for the cause and prepares a report with a possible fix", Page = "feedback" },
        new Feature { Since = "0.8.6", Title = "Thicker borders and rounded corners", Text = "Window borders from 1 to 10 px, and square or rounded corners", Page = "windows", Row = "Border thickness" },
        new Feature { Since = "0.8.3", Title = "Move and size windows from anywhere", Text = "Hold the Windows key and drag: the left button moves the window, the right one changes its size", Page = "windows", Row = "Win + mouse moves and sizes windows" },
        new Feature { Since = "0.8.2", Title = "Install again", Text = "After a crash or a power failure during an update, or when something is broken", Page = "updates", Row = "Install this version again" },
        new Feature { Since = "0.8.1", Title = "Your calendar on the bar", Text = "Events from Nextcloud, iCloud, Google, Outlook and others: click the time or the date", Page = "calendar" },
        new Feature { Since = "0.8.1", Title = "Disable all AI features", Text = "One switch, and there is no AI on this desktop", Page = "ai", Row = "Disable all AI features" },
        new Feature { Since = "0.8.1", Title = "Terminal settings and Alacritty", Text = "Font size, tabs, cursor and see-through windows; Alacritty as another terminal, in the theme's colours", Page = "terminal" },
        new Feature { Since = "0.8.1", Title = "Microphones off with one click", Text = "On the bar, for all of them at once: red and crossed out while they are off", Page = "bar", Widget = "mic" },
        new Feature { Since = "0.8.1", Title = "Caffeine", Text = "Keeps the PC awake, and the display on where you want: until you switch it off, or for a while", Page = "bar", Widget = "caffeine" },
        new Feature { Since = "0.8.1", Title = "Go back to an earlier version", Text = "The last three are kept, with their settings", Page = "updates" },
        new Feature { Since = "0.8.1", Title = "Testing versions", Text = "Try the next version early: Versions > Testing", Page = "updates", Row = "Versions" },
        new Feature { Since = "0.8.1", Title = "Feedback", Text = "Report a problem or suggest something, filled in for you on GitHub", Page = "feedback" },
        new Feature { Since = "0.8", Title = "Programs for the features", Text = "AI agents, LocalSend, AnyDesk and more: what is missing for what, with a button that installs it", Page = "software" },
        new Feature { Since = "0.8", Title = "Make your own", Text = "Themes, bar widgets and tools: describe what you want, your coding agent makes it", Page = "own" },
        new Feature { Since = "0.8", Title = "Screenshots", Text = "Print or Win+Shift+S: a window, an area or the monitor; copy it, save it, open it with a program or share it", Page = "keybindings" },
        new Feature { Since = "0.8", Title = "Notifications in madomakase's look", Text = "Popups below the bar and a list on it, silent mode, and apps you can block", Page = "notifications", Widget = "notifications" },
        new Feature { Since = "0.8", Title = "PowerShell profile", Text = "Chris Titus Tech's, with zoxide and oh-my-posh, set up with one click", Page = "system", Row = "PowerShell profile" },
        new Feature { Since = "0.8", Title = "Web pages cannot control GlazeWM", Text = "Windows keeps web browsers away from its port. A browser you install later: Settings > Health", Page = "health" },
        new Feature { Since = "0.8", Title = "Terminals on the bar", Text = "Your WSL distributions and PowerShell profiles, one click away", Page = "bar", Widget = "terminal" },
        new Feature { Since = "0.8", Title = "Choose the font", Text = "Cascadia Code, Fira Code, Hack and more, for the bar, the windows, the terminal and the launcher", Page = "themes" },
        new Feature { Since = "0.8", Title = "Network traffic on the bar", Text = "Download and upload as they are now, and the use per day", Page = "bar", Widget = "traffic" },
        new Feature { Since = "0.8", Title = "Microphone in the sound popup", Text = "Choose it and set its level: click the volume on the bar", Page = "bar" },
        new Feature { Since = "0.8", Title = "Health check", Text = "Is everything running? What is not gets a button that puts it right", Page = "health" },
        new Feature { Since = "0.8", Title = "Other PCs on the bar", Text = "AnyDesk, TeamViewer, Remote Desktop, Moonlight and SSH in one list: Win+Ctrl+C", Page = "bar", Widget = "remote" },
        new Feature { Since = "0.8", Title = "Wallpaper that changes by itself", Text = "Previews, your own pictures, and a new one every few minutes or once a day", Page = "wallpaper", Row = "Change by itself",
            On = () => Wallpaper.Cycles(HelperSettings.Load()), Switch = on => Wallpaper.Set("cycle", on) },
        new Feature { Since = "0.8", Title = "Another wallpaper on each monitor", Text = "With two monitors or more", Page = "wallpaper", Row = "Different on each monitor",
            On = () => Wallpaper.Each(HelperSettings.Load()), Switch = on => { Wallpaper.Set("each", on ? (object)true : null); if (on) Wallpaper.Next(); else Wallpaper.Show(Wallpaper.Current, true); } },
        new Feature { Since = "0.8", Title = "Choose the AI model", Text = "In the widget with Ctrl+M", Page = "ai", Row = "Model" },
        new Feature { Since = "0.8", Title = "Arrange the bar by dragging", Text = "Move widgets with the mouse, type the width of a spacer, then Apply", Page = "bar" },
        new Feature { Since = "0.8", Title = "madomakase in German", Text = "Settings > System > Language", Page = "system", Row = "Language" },
        new Feature { Since = "0.8", Title = "Search the settings", Text = "Type what you look for above the menu, or press Ctrl+F", Page = "bar" },
        new Feature { Since = "0.7.1", Title = "AI popup", Text = "Ask from anywhere: Win+A", Page = "ai", Widget = "ai" },
        new Feature { Since = "0.7", Title = "Network tools", Text = "Ping, DNS, ports, devices, speed test and more on the bar", Page = "bar", Widget = "nettools" },
    };

    // since the version that was here before the update ("seen_before", WelcomeStart.cs); without one the newest ones
    public static List<Feature> New
    {
        get
        {
            string before = Json.Get(HelperSettings.Load(), "seen_before") as string ?? "";
            bool noAi = Ai.Off;
            var all = All.Where(f => (!noAi || f.Page != "ai" && f.Page != "own") && JustBar.HasRow(f.Page, f.Row) && (!f.Server || MadoServer.On) && (f.Row == null || MadoServer.HasRow(f.Page, f.Row)) && (f.Widget == null || JustBar.HasWidget(f.Widget))).ToList();
            var list = all.Where(f => before != "" && GitHubRelease.Newer(f.Since, before)).ToList();
            return list.Count > 0 ? list : all.Where(f => f.Since == all[0].Since).ToList();
        }
    }

    public static bool CanSwitch(Feature f) { return f.Widget != null || f.Switch != null; }

    public static bool IsOn(Feature f)
    {
        try
        {
            if (f.Widget == null) return f.On != null && f.On();
            var l = Json.ReadFile(HelperSettings.LayoutFile);
            return BarOrder.Parts.Any(p => Json.List(Json.Get(l, p)).Contains(f.Widget)) && !Json.List(Json.Get(l, "hidden")).Contains(f.Widget);
        }
        catch { return false; }
    }

    public static void Set(Feature f, bool on)
    {
        if (f.Widget == null) { f.Switch(on); return; }
        var l = Json.ReadFile(HelperSettings.LayoutFile);
        var hidden = Json.List(Json.Get(l, "hidden")).Where(x => x as string != f.Widget).ToList();
        if (!on) hidden.Add(f.Widget);
        l["hidden"] = hidden;
        if (on && !BarOrder.Parts.Any(p => Json.List(Json.Get(l, p)).Contains(f.Widget)))
        {
            var right = Json.List(Json.Get(l, "right")).ToList();
            right.Insert(Math.Max(0, right.Count - 1), f.Widget);
            l["right"] = right;
        }
        Json.WriteFile(HelperSettings.LayoutFile, l);
        BarConfig.Write();
    }

    // the rows for a page; open: goes to a page of Settings and the row there
    public static void AddTo(Stack body, Action<string, string> open)
    {
        foreach (var f in New)
        {
            var it = f;
            var go = new Btn("Show", false) { Width = Theme.Px(80) };
            go.Pressed += delegate { open(it.Page, it.Row); };
            if (!CanSwitch(f)) { body.Add(new Row(f.Title, f.Text, go), 0); continue; }
            var t = new Toggle { Checked = IsOn(f) };
            t.Changed += on => { try { Set(it, on); } catch (Exception e) { Page.Status(e.Message, true); } };
            body.Add(new Row(f.Title, f.Text, t, go), 0);
        }
    }
}
