# Files

[Back to the README](../README.md)

What each file of this repository is for.

```
install.ps1 / install.cmd        installer
uninstall.ps1 / uninstall.cmd    uninstaller (also in Windows' Installed apps)
setup/                          what both use: the window, the steps, the one step with admin rights (Admin.ps1), the way
                                back to a version from before (Rollback.ps1)
config/keys.yaml                 the shortcuts of "Just features and bar", where there is no GlazeWM ({{HELPKEY}} filled in by the installer)
config/glazewm.yaml              GlazeWM config ({{SPOTIFY}} and the YASB path filled in by the installer)
yasb/madomakase.json             the bar's default settings (widgets, order, sizes)
yasb/widgets/                    the bar's widgets: Madomakase's own, and YASB's with Madomakase's settings
LICENSE                          GNU General Public License v3.0
themes/themes.json               all themes: Omarchy colors.toml values + wallpaper URLs
flowlauncher/Madomakase.xaml.tpl    Flow Launcher theme template
flowlauncher/plugin/               its plugin for the pages of Settings: name, words, icon (the program: tools/FlowPlugin.cs)
firefox/madomakase-theme.css.tpl    Firefox / LibreWolf theme template
terminal/mechanoonna.json        Windows Terminal defaults (font, padding, opacity)
tools/Set-MadomakaseTheme.ps1    applies a theme
tools/MadomakaseThemes.cs        theme picker (Win+Ctrl+Shift+Space)
tools/Grant-BrowserPolicyAccess.ps1  opt-in admin step for theming Chromium-based browsers (-Revoke undoes it)
tools/ConfigMerge.cs             installer: updates configuration files without losing your changes
setup/Repair.ps1                 an update that was cut off: finds it at the next sign-in and does it again
setup/Before.ps1                 what was on the PC before the first installation: kept by the setup, put back by the uninstaller
setup/JustBar.ps1                "Just features and bar": what goes and what is kept for the way back, and the way back
setup/Packages.ps1, packages.json  where the setup gets the programs from, with a way out when an address is gone
tools/Setup.cs, Build-Release.ps1  madomakase-setup.exe for a release (number: VERSION)
tools/Build-Offline.ps1          madomakase-setup-offline.exe for a release: the same with all programs and wallpapers in it
tools/Update-ThemeList.ps1       regenerates themes.json from Omarchy
tools/MadomakaseHelper.cs        helper: square corners, windows open at the cursor, games, workspace and monitor keys
tools/GlazeIpc.cs                GlazeWM IPC client (WebSocket on 127.0.0.1:6123; shared)
tools/WinDrag.cs                 helper: Win + left button drags a window from anywhere in it, Win + right button changes its size
tools/DragFit.cs                 helper: a window dragged to a smaller monitor gets smaller, instead of GlazeWM taking it for fullscreen
tools/WinKeyMask.cs              helper: the Windows key doesn't open Start
tools/CursorHider.cs             helper: hides the mouse pointer while the mouse is idle (Settings > Windows)
tools/HoverFocus.cs              helper: which focus follows mouse; keeps Windows' own off
tools/FloatingWorkspaces.cs      helper: workspaces without tiling (Win+Shift+T, Settings > Workspaces)
tools/WorkArea.cs                helper: maximised windows stop below the bar, with tiling off Snap too
tools/DesktopIcons.cs            helper: moves new desktop icons out from behind the bar
tools/TilingKeys.cs              helper: with tiling off, Win+arrows go to Windows (Snap); with one workspace their shortcuts rest
tools/Fullscreen.cs              helper: is a fullscreen game in front (then the helper leaves the desktop alone)
tools/Layouts.cs                 helper: tiling layouts (Win+Shift+L); names in LayoutNames.cs
tools/Scroller.cs                helper: places the windows of the Scrolling layout
tools/ScrollingGlaze.cs          helper: GlazeWM's side of it
tools/Touchpad.cs                helper: three- and four-finger swipes on laptops (Settings > Windows)
tools/Taskbar.cs                 helper: Windows' taskbar auto-hide / hidden / shown (Win+Ctrl+T)
tools/Dock.cs                    helper: the dock at the bottom of the screen
tools/DockApps.cs                helper: the dock's app menu, all programs from A to Z
tools/DockConfig.cs              the dock's settings, what is in it, and the room it needs (shared)
tools/DockPage.cs                Settings > Dock
tools/LayoutToast.cs             helper: the layout's name on the screen after Win+Shift+L
tools/Cover.cs                   helper: keeps the old picture in front while windows are put in place (smooth changes)
tools/LockPower.cs               helper: saves energy while the PC is locked (a power plan of its own for that time)
tools/Caffeine.cs                helper: keeps the PC awake for a while (--caffeine)
tools/Wake.cs                    helper: after sleep or hibernation the bar draws itself anew
tools/Corners.cs                 the radius of window corners, and how thick the borders are (shared)
tools/Frames.cs                  helper: window borders thicker than Windows' one pixel, drawn around the window
tools/OnTop.cs                   helper: keeps floating windows above the tiled ones
tools/SeeThrough.cs, Fader.cs    which windows are see-through without the focus, and the helper's part that does it
tools/GitHubRelease.cs, Updates.cs  the newest release, the daily check, fetching it (shared)
tools/LocalSend.cs               helper: the bar's LocalSend widget (--localsend)
tools/Remote.cs                  helper: the bar's Remote widget: AnyDesk, TeamViewer, RustDesk, RDP, Moonlight, SSH (--remote)
tools/Remind.cs                  helper: the bar's Tasks widget and mado tasks: the list, the times, the AI's answers (--remind)
tools/Shells.cs                  helper: the bar's Terminal widget: WSL distributions, Windows Terminal's profiles (--shells), Win+Shift+Enter
tools/Shot.cs                    helper: screenshots (--screenshot)
tools/ShotShare.cs               helper: what a screenshot can be opened with, saved to and shared with
tools/Notices.cs                 who shows notifications: Windows, Madomakase or nobody (shared)
tools/WindowsPopup.cs            hides the window of Windows' own popups while Madomakase shows them (shared)
tools/OwnNotices.cs              Madomakase's own notifications for the bell in "Just features and bar" (shared)
tools/JustBar.cs                 "Just features and bar": what is not there, and light or dark as Windows (shared)
tools/BarKeys.cs                 helper: the shortcuts in that mode
tools/NoticesPage.cs             Settings > Notifications
tools/Keybinds.cs                the shortcuts in GlazeWM's config: read, written, and what they can do (shared)
tools/Shortcuts.cs               proposals for shortcuts: checked, applied, taken back (shared)
tools/WindowRules.cs             where a program's windows open, and whether they tile (shared)
tools/Own.cs                     what users make themselves: check, add, take out (--own; shared)
tools/OwnPage.cs                 Settings > Make your own
tools/own-guide.md               the guide for the coding agent, copied to madomakase-own as AGENTS.md
tools/Set-ShellProfile.ps1       PowerShell 7 with Chris Titus Tech's profile and zoxide (-Restore undoes it)
tools/Terminals.cs               Windows Terminal or Alacritty: which one opens, and how they look (--terminal, shared)
tools/TerminalSize.cs            helper: Alacritty opens as big as its last floating window was made (--terminal-size)
tools/TerminalPage.cs            Settings > Terminal
tools/AiSandbox.cs               the sandbox of the AI widget: the rules, how it is made, what is still missing (shared)
tools/AiServer.cs                the AI widget's questions to another PC, not finished: the code, the key, asking (shared)
tools/AiPage.cs                  Settings > AI: the AIs of Win+Shift+A, the AI widget, its sandbox
tools/AiFiles.cs                 Settings > AI: the files of the AI on another PC, not finished
tools/AiDoor.cs                  how the AI of this PC is asked from another device, not finished
tools/AiFolders.cs               its files for that device
tools/Phones.cs                  a part that is not finished and hidden: who may ask it
tools/PhoneDoor.cs               the same part: the answers, only while it is switched on
tools/PhoneVoice.cs              the same part: speech and tasks
tools/PhonePage.cs               the same part: its rows in Settings > AI
tools/Set-PhoneDoor.ps1          the same part: prepares its port or takes it away (admin rights)
tools/FileSearch.cs              Flow Launcher finds files with Everything: installed, set up, and back again
tools/SoftwarePage.cs            Settings > Software and Tools: UniGetUI, Everything, WinUtil loaded, checked and started, and the programs some features need
tools/WindowsUpdates.cs          Settings > Windows Update: the three profiles, and which one is in use
tools/Set-WindowsUpdate.ps1      admin step that sets one of them, after Chris Titus Tech's WinUtil (-Restore undoes it)
tools/Install-WindowsUpdates.ps1  admin step of mado update: installs the updates of Windows that were chosen, and never restarts
tools/Set-SandboxFeature.ps1     admin step that switches on Windows Hypervisor Platform, which Docker Sandbox needs (-Restore undoes it)
tools/Set-Hypervisor.ps1         admin step of VirtToggle: the boot setting, and BitLocker waits for one restart (-Restore undoes it)
tools/FeedbackPage.cs            Settings > Feedback
tools/ErrorLog.cs                errors.log: errors written down on this PC, without what is private (shared)
tools/Problem.cs                 a folder in which the user's coding agent looks for a problem, and its report for GitHub (--problem, shared)
tools/problem-guide.md           the guide for that agent, copied to the folder as AGENTS.md
tools/Timers.cs                  helper: the bar's Timer widget, mado alarm, timer and stopwatch: the times, and the sound when one is due (--timer)
tools/RemindSync.cs              helper: keeps the list of tasks here and on a server alike (--remind sync)
tools/EventNotice.cs             helper: "2 days before" for the events of the own calendar
tools/TaskSync.cs                the way to a list of tasks on a CalDAV server, and what a task looks like there (shared)
tools/Team.cs                    several people on one CalDAV server, not finished: whose calendars and tasks there are (shared)
tools/Drives.cs                  network folders of a server at home as drives, not finished (shared)
tools/Unfinished.cs              what is not finished stays off and hidden (shared)
tools/Calendar.cs                calendars from CalDAV servers and .ics addresses, and your own one (--calendar, shared)
tools/CalendarEdit.cs            events of your own calendar: "Dentist friday 14:00", add, change, remove, undo (shared)
tools/Contacts.cs                people with numbers, addresses and birthdays: the address book on your server (shared)
tools/CalendarSeries.cs          events that repeat: change one, one and those after it, or all (shared)
tools/WorkTime.cs                working hours, the holidays of the German states and days off (shared)
tools/HolidayFile.cs             the public holidays of any country, out of an .ics file (shared)
tools/CalendarFind.cs            search in the events of all years, and months further away (shared)
tools/CalendarExport.cs          tasks and calendar as .ics and .csv files for other apps
tools/IcsFile.cs                 the events and tasks of an .ics file or a .zip, and many as one text (shared)
tools/CalendarBackup.cs          the daily copy of tasks and calendar, and the import of .ics files (shared)
tools/Ics.cs                     reads events, also repeating ones, out of iCalendar texts (shared)
tools/CalendarPage.cs            Settings > Calendar: what the calendar on the bar shows
tools/SyncPage.cs                Settings > Sync Devices: what is connected, and the guides for server, other PC, phone and calendars of the internet
tools/QrCode.cs                  a text as a QR code, made on this PC, for the camera of a phone
tools/TaskServer.cs              the server for the lists of tasks on this PC: its files, password, addresses
tools/Set-TaskServer.ps1         puts that server there or takes it away (admin rights)
tools/TerminalFont.cs            gives Windows Terminal a new font once it can see it (shared)
tools/Fonts.cs                   the font of everything, and fetching another one (Settings > Themes; shared)
tools/NetTools.cs                helper: the bar's network tools (--nettools)
tools/AiHistory.cs               the AI popup's earlier conversations
tools/Plop.cs, sounds/           the sound of notifications, tasks and answers of the AI widget (shared), and the ones to choose from
tools/Make-Icon.ps1, madomakase.ico  draws the icon of Madomakase's programs, and that icon
tools/Ai.cs, AiModels.cs, AiLaunch.cs  the AI services and their models, and the part of the helper that asks and opens them (--ai)
tools/Antigravity.cs       how Google's Antigravity CLI is asked: what it may do, its question and its answer
tools/Welcome.cs, WelcomeStart.cs  the quick start guide (MadomakaseSettings --welcome), and the helper's part that opens it
tools/Cheatsheet.cs              all shortcuts on one screen (Win+?, MadomakaseSettings --keys) and to print
tools/PowerActions.cs            the power menu's actions (Win+Esc)
tools/Set-LockKey.ps1            admin step that gives Win+L back to Windows (0.8.7 and older had taken it)
tools/Dialogs.cs                 helper: Windows' dialogs in front, for LocalSend, Remote and the AIs
tools/BarState.cs                helper: tells the bar which workspaces do not tile
tools/Voice.cs                   helper: speak instead of typing: the keys, the recording, the sign at the bottom of the screen (--voice)
tools/VoiceBar.cs                helper: the same sign as a widget on the bar (MadoSpeak), and the bar that pulses (MadoPulse)
tools/VoiceDo.cs                 helper: what becomes of it: text, task, timer, event, question, command, and the way back
tools/VoiceWords.cs              helper: what was said: the first word decides; times in words; the list of commands
tools/VoiceText.cs               helper: the text before it is typed: fillers, names, spoken signs
tools/VoiceChange.cs             helper: a marked text written anew by the AI, in a window that shows it first
tools/VoiceRecord.cs             helper: the sound of the microphone
tools/VoiceEngine.cs             helper, Settings, mado: the speech recognition: its download, and the process it runs in
tools/VoiceSettings.cs           helper, Settings, mado: what is chosen for it
tools/VoiceOwn.cs                helper, Settings, mado: the user's own commands, and further words for those that are built in
tools/VoicePage.cs               Settings > Voice
tools/Mic.cs                     helper: all microphones off / on for the bar (--mic)
tools/NightLight.cs              helper: Windows' Night Light on / off and strength for the bar (--night-light)
tools/MouseRules.cs              helper: focus follows mouse and mouse follows focus, except where tiling is off
tools/Vpn.cs                     helper: WireGuard tunnels for the bar (--vpn)
tools/Extras.cs                  the programs some features need (AI agents, LocalSend ...), and installing them with winget
tools/Health.cs                  Settings > Health: is everything there and running, and the buttons that put it right
tools/Test-Project.ps1           checks the project before a commit or a release: builds, lists, translations, security rules
tests/Behaviour.cs               run by it: a test for each bug and hole that was found and closed, so that none comes back
tests/Pages.cs                   run by it, too: whether pages of Settings show what counts now, e.g. only the settings that have an effect
tools/Set-PortGuard.ps1          admin step that keeps web browsers away from GlazeWM's port (-Restore undoes it)
tools/Elevated.cs                runs a script of Madomakase with admin rights, checked first (shared)
tools/UserSwitch.cs              helper: hands the desktop over when users are switched (--start: the autostart)
tools/Set-VpnAccess.ps1          admin step that lets the bar switch them (-Restore undoes it)
tools/Finder.cs, Features.cs, Notes.cs  the search in Settings, the new features after an update, release notes
tools/Picker.cs                  a choice from a longer list, with a search
tools/Navigation.cs              Settings: arrow keys, wheel, scrollbar, and the rules for new pages and controls
tools/BarOrder.cs                the list in Settings > Bar that is rearranged by dragging
tools/SignIn.cs                  a picture for Windows' sign-in and lock screen, and the way back (--sign-in)
tools/WallpaperFade.cs           the transition from one wallpaper to the next
tools/Wallpaper.cs, WallpaperPage.cs  the pictures, changing them by itself (--wallpaper), Settings > Wallpaper
tools/Lang.cs, lang-de.txt       the language of Madomakase's texts (shared), and the German ones: "English = German"
tools/BarConfig.cs               writes the bar's YASB files from madomakase.json and the theme (shared)
tools/MonitorLayout.cs           helper: every monitor its own block of workspaces, also when monitors come and go
tools/AdminPrompt.cs             helper: Windows' question for admin rights comes to the front
tools/LauncherFocus.cs           helper: the launcher opened with Win+Space gets the keyboard focus
tools/Launcher.cs                helper: Win+Space and Win+S open the launcher chosen in Settings (--launcher)
tools/MadomakaseHelper.exe.config   helper: runtime settings (no background garbage collector thread)
tools/MadomakaseSettings.cs      settings menu and the sound / network panels (Win+Alt+Space)
tools/Mado.cs                    the command mado: its commands and the help
tools/MadoSettings.cs            its settings: reads and uses the pages of Settings without showing them
tools/AllUpdates.cs              mado update: what is newer of madomakase, the programs winget knows and Windows, and its installation
tools/FlowPlugin.cs              the plugin for Flow Launcher: finds and lists the pages of Settings
tools/FlowDock.cs                Flow Launcher's search box in the dock: part of that plugin
tools/VirtToggle.cs              hypervisor off for games / on for WSL2 and Docker (Settings > Software and Tools)
tools/SystemApis.cs              volume, audio devices, Wi-Fi and network status (shared)
tools/Json.cs                    JSON reading / writing, paths of the config files (shared)
tools/Trusted.cs                 which programs of Windows are started, the folder we work in, quoting for PowerShell, encryption (shared)
tools/Open-DefaultBrowser.ps1    browser hotkeys: starts the browser currently set as default in Windows
```
