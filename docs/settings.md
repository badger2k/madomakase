# Settings

[Back to the README](../README.md)

**On this page:** [Language](#language) · [Windows Update](#windows-update) · [Software and Tools](#software-and-tools) · [Health](#health) · [Notifications](#notifications) · [Feedback](#feedback) · [Screenshots](#screenshots) · [Terminal](#terminal) · [Sign-in screen](#sign-in-screen) · [PowerShell profile](#powershell-profile) · [Quick start guide](#quick-start-guide)

**Left / Right** go between the menu and the page, **Up / Down** through it, and **Space** changes what you are on. A slider is taken
hold of with Space, moved with Left / Right, and let go with Space. Type what you look for above the menu (or Ctrl+F): it finds pages
and single settings and goes there. After an update, *What's
new* and Settings > Madomakase Updates list the new features, with a switch where there is something to switch on.

**Win+Alt+Space** opens Madomakase Settings:

| Page | What |
|---|---|
| Modes | tiling on / off, [Mac Mode](windows.md#mac-mode), [Windows Mode](windows.md#windows-mode) |
| Bar | widgets on / off, left / center / right, order; spacers of any length; bar height, font size, spacing. What is off has a section of its own: Space brings a widget back and holds it, Up / Down moves it, Enter puts it down; or drag it |
| Tray | which apps' tray icons show at all (pinning to the bar: Ctrl+click on the icon) |
| Dock | [a dock](windows.md#the-dock) for programs, commands and shortcuts, with an app menu (off by default) |
| Windows | gaps, borders (on / off, 1 to 10 px thick), corner radius (0, square, is the default), see-through windows without focus (on by default, with how solid they are, and single windows), focus follows mouse (all windows / GlazeWM / off), mouse follows focus, Win + mouse moves and sizes windows, jump to new windows, smooth changes, hide the idle cursor |
| Workspaces | default layout for every workspace, several or [only one per monitor](windows.md#workspaces-per-monitor); layout and tiling per monitor and workspace (the same switch as Win+Shift+T, remembered) |
| Keybindings | every GlazeWM shortcut; change, add, remove (Enter / double-click, Del) |
| Sound | output / input device and volume (also as a panel: Win+Ctrl+A); [the sound of notifications](#notifications): which one, how loud, or none |
| Network | connection, Wi-Fi networks (also as a panel: Win+Ctrl+W) |
| Themes | all themes, next wallpaper, web browsers on / off |
| Wallpaper | previews: choose, add and remove pictures; another one on each monitor; change by itself every 5 minutes up to once a day; pictures fade into each other (*Smooth change*); one of them for the [sign-in screen](#sign-in-screen) |
| AI | [your AIs](ai.md#your-ais) on Win+Shift+A; [who answers](ai.md#the-ai-widget) in the AI widget, and [the sandbox](ai.md#the-sandbox) it works in |
| Terminal | [which one opens](#terminal), and how Windows Terminal and Alacritty look |
| Calendar | what [the calendar on the bar](bar.md#your-calendar-on-the-bar) shows: which calendars, and your tasks; your working hours, the holidays of your German state or, from a file, of any country, and days off |
| Sync Devices | everything you connect: [your tasks and a calendar of your own on all your devices](bar.md#your-tasks-on-other-devices), with a guide for a server on this PC, another PC or a phone; calendars from Google, iCloud, Outlook and others; export for other apps, import, and a daily copy |
| Make your own | [themes, widgets, tools, shortcuts and window rules](ai.md#make-your-own) made by your coding agent |
| Feedback | [report a problem or suggest something](#feedback) on GitHub |
| Notifications | [who shows them](#notifications): Windows, Madomakase or nobody |
| Windows Update | [when Windows gets its updates](#windows-update) |
| Health | [is everything there and running](#health) |
| Madomakase Updates | [installed and newest version](install.md#updates), what is new, update, go back |
| Quick start | the [guide for new users](#quick-start-guide), at every sign-in or not |
| System | language, [save energy while the PC is locked](#save-energy-while-locked), [the command mado](mado.md), reload / pause GlazeWM, restart the bar and the helper, open the config files, [uninstall](uninstall.md) |
| Software and Tools | [UniGetUI, Everything, WinUtil and virtualization on / off](#software-and-tools) |

Everything works with the keyboard alone. In the menu on the left, Up / Down choose a page and Enter or Right goes
into it, to where you were before; letters search. In a page, Tab / Shift+Tab or Up / Down move from row to row, Left / Right move along a row of buttons;
Space or Enter switches toggles and presses buttons, Left / Right change sliders and choices, and lists take Up /
Down / Enter (Up on the first entry and Down on the last leave the list). Page Up / Page Down go a page further, Home / End to
the first and last row. Esc goes back to the menu, and Esc in the
menu closes. Ctrl+1..8 jump to a page, Ctrl+Tab / Ctrl+Shift+Tab to the next / previous one. The shortcut dialog
saves with Ctrl+Enter; the sound and network panels open all settings with Ctrl+O. The focused control has an
accent frame, and its row a brighter name and line.

The mouse wheel scrolls as many lines as Windows is set to, and glides, unless animations were switched off in Windows before Madomakase was installed; the bar at the
right edge can be dragged, a click beside it goes a page further.

**Corner radius**: a window itself can only be square or have the 4 or 8 px that Windows knows. With a border thicker than 1 px,
which Madomakase draws, its outer edge can have any radius, up to 10 px at 2 px and 26 px at 10 px.

Settings writes only the lines of `config.yaml` that end in `# madomakase:<name>` and the `keybindings:` list, and then
tells GlazeWM to reload. Everything else in the file is yours; delete a marker to take a line over yourself.

## Language

Madomakase is in English, whatever language Windows has; dates with the names of days and months, times, numbers and the first
day of the week follow Windows' region. **German** can be chosen in the setup window or in Settings > System > Language: menus,
popups and notices. The texts are in `tools/lang-de.txt`, one per line; what is missing there stays English. YASB's own popups (calendar, media, CPU,
memory, volume), Flow Launcher and the setup's progress lines stay in English.

## Windows Update

**Windows Update:** two profiles from [Chris Titus Tech's WinUtil](https://github.com/ChrisTitusTech/winutil). **Settings > Windows Update**, a page of its own, shows which one is in use, also when WinUtil set it, and lists what each one changes:

| Profile | What it does |
|---|---|
| **Windows default** | Everything comes and installs by itself: security updates and new versions of Windows |
| **Recommended** | Security updates 4 days later, new versions of Windows 365 days later; they load by themselves, you start the installation. Windows Home does not let updates be put off, so it does less there |

Switching updates off altogether is not offered, as holes in Windows would stay open. Where that is set, by an earlier version, WinUtil or by hand, the page says so, and both profiles switch the updates on again.

**Drivers through Windows Update** have a switch of their own, and no profile changes it. Off: no drivers come with the updates, and Windows does not look online for a new device. Those that are installed stay.

Nothing changes at the first press of a profile: the button asks once more. Each change needs admin rights once and counts fully after a restart. On a PC whose updates come from an organisation's server nothing is changed. Settings > Health
says so when Windows no longer is as you chose. Uninstalling puts back what was there before the first change.

## Software and Tools

**Settings > Software and Tools** has programs that are good to have. UniGetUI, Everything and WinUtil are by other people, not a part of Madomakase, and nothing here needs them. Below them are the programs that some features do need.

- **[UniGetUI](https://github.com/Devolutions/UniGetUI)** (MIT): one window to find, install, update and remove programs through winget, the Microsoft Store, Scoop, Chocolatey, npm, pip and more. **Install** takes it
  from winget (`Devolutions.UniGetUI`), and where it is already there, the button opens it. It can start with Windows and look for updates by itself; its own settings switch that off.
- **[Everything](https://www.voidtools.com/)** (free): recommended if you look for files a lot. Flow Launcher finds every file on all drives with it, by any part of the name, at once; Windows' own search only knows the
  folders in its index. **Install** takes it from winget (`voidtools.Everything`), starts it and sets Flow Launcher up for it, which starts anew for that. Then there is a switch for it, also `mado software everything off`. It runs in the
  background and keeps its list of names on this PC.
- **[Chris Titus Tech's WinUtil](https://github.com/ChrisTitusTech/winutil)** (MIT): tweaks, programs, repairs and update settings for Windows. **Open** gets the newest release from GitHub (the same file as `irm christitus.com/win | iex`),
  compares it with GitHub's checksum and starts it with admin rights. It is not installed. The uninstaller does not undo what you change in it, so let WinUtil make a restore point first.

**Virtualization**, on the same page, opens Madomakase's own VirtToggle, which switches the Windows hypervisor off for games and
back on for WSL2 / Docker. Hyper-V, WSL2, Docker and Memory Integrity (VBS) all need the hypervisor, and it can cost
a little latency in competitive games. VirtToggle changes one boot setting (`bcdedit /set {current}
hypervisorlaunchtype Off | Auto`) and nothing is uninstalled, so a change takes effect after a reboot. It asks for
admin rights (UAC) only when you switch. If BitLocker protects the system drive, protection is suspended for that one reboot so Windows
does not ask for the recovery key; it resumes by itself. While the hypervisor is off, WSL2 and Docker cannot start, and
games whose anti-cheat requires Memory Integrity may refuse to run. From a terminal: `VirtToggle.exe --off` or
`--on`, plus `--reboot` to restart right away.

To update your programs and Windows from a terminal: [`mado update`](mado.md#all-updates-mado-update).

**Programs for Madomakase**, at the bottom of the page: AI agents, LocalSend, AnyDesk, WireGuard and more, each with what it is for. *Install* takes it from winget and accepts its terms, and then the row says
*Installed*. What winget does not have opens its page instead. The page looks again when you come back to it. In the terminal: `mado software list` and `mado software install anydesk`.

## Health

**Settings > Health** checks the installation when you open the page: GlazeWM, the bar, MadomakaseHelper and the launcher run and
answer, the widgets have no errors, all files are there and readable, and the desktop starts with Windows. What is wrong is at
the top, with a button that puts it right where that is possible. Programs that only some features need are in
[Software and Tools](#software-and-tools); a button leads there. A program that a widget on your bar cannot do without counts as a problem. **Copy report** is for a question on
GitHub: versions, results and which of these programs are missing, nothing personal.

## Notifications

**Settings > Notifications** has three choices: **Madomakase** (as it is at first), **Microsoft Windows** and **Nobody** (Windows throws them
away). With Madomakase, new ones show as popups in the theme's look below the bar of the main monitor, and the bell on the bar has the
list. **Win+N** opens it, too: the arrows choose, Enter opens, Del clears, Esc closes. Without the bell on the bar, Win+N opens Windows' own list.
A click does what a click on Windows' own popup does, right-click dismisses it. While a game or film is in fullscreen there are no popups, and each app can be blocked.
Buttons or text fields inside a notification are not there: a click opens the app.

**Windows' own popups are never seen meanwhile:** their window is made invisible, for alarms, calls and reminders, too. Those stay in Madomakase's popup until you answer them; that also ends the ringing. If the bar
does not run, or the bell is not on it, Windows' popups can be seen again, so that nothing is lost. Choosing another entry, or uninstalling, puts everything back.

**Silent** (also with a right-click on the bell) shows no popups, only the list. It is the same switch as **Do not disturb** in Windows: switched in one place, it is switched in the other, too. What Windows lets
pass all the same, such as an alarm, shows here as well.

**The sound:** Madomakase plays one when a popup comes, when a task is due and when the AI widget has an answer: a soft plop, or one of seven others. **Settings > Sound** has the
choice, the volume and *Mute notifications* for all of them. Each can also be switched off by itself: *Sound* in Settings > Notifications, the switch in the Tasks widget, and *Sound when the
answer is ready* in Settings > AI. *Silent* silences them, too. The sounds are by
[Aarni Koskela](https://github.com/akx/Notifications) and in the public domain (CC0); the plop is Madomakase's own.

**No two sounds at once:** while Madomakase shows the notifications, Windows' sounds for them are off (*Notification*, *New Mail Notification* and the like in Windows' list of sounds), and so are those that
apps bring along (each app's sound switch in Windows' notification settings), also the ringing of a call that comes as a notification. They come back when you let Windows show them again, or uninstall. Alarms and timers of Windows' clock still ring. A program that plays a sound by itself, not through Windows, still
does: that is a setting of the program.

## Feedback

**Settings > Feedback** is for problems, ideas and questions. It opens GitHub's page for a new issue in your browser with everything filled in; nothing is
sent before you press *Create* there, with your own GitHub account. For a problem it adds the report of Settings > Health and the errors of the last 30 days, which you see
beforehand and can leave out.

**When something crashes or does not work**, Madomakase writes down what failed, on your PC only (see
[Privacy and security](privacy.md)). Then, in Settings > Feedback:

1. Write what happened, as well as you can, and look at what goes along.
2. **Find the cause** opens your coding agent (Claude Code, Codex or Gemini CLI, with your own account) in a terminal. It gets what
   the page shows and a copy of Madomakase's files, in `%USERPROFILE%\madomakase-own\problems`, and looks for the cause there. Your desktop is not changed.
3. It writes a report with a possible fix, and asks whether to open it on GitHub; the page has the same button. You read it and press
   *Create* there. Without an agent, **Open on GitHub** takes what the page shows.

## Screenshots

**Print** or **Win+Shift+S** freezes the screens. Click a window to take it, drag for an area, **F** or Enter for the whole monitor. Then:

| Button | Key | |
|---|---|---|
| Copy | Enter | to the clipboard |
| Save | S | to Pictures\Screenshots |
| Save to | T | a folder and a name of your choice, as PNG, JPEG or BMP; it remembers the folder |
| Open with | O | the programs Windows suggests for pictures, or any other |
| Share | L | LocalSend, Windows' own share window (PCs nearby, mail, apps), the chat and mail programs of this PC, or their web page where the program is missing; also as a file or its path for the clipboard, and its folder |
| Ask AI | A | the AI popup with the picture, for a question about it (only when the AI widget is on the bar) |

In the lists: arrows and Enter, or the number. **Esc closes it from everywhere**; a right-click or Backspace goes one step back. With
something chosen, **F** or Print takes the monitor the mouse is on now.

Madomakase sends nothing itself (**Ask AI** only once you press Enter there): for a chat the picture is copied, the program or page opens, and you choose who gets it and press Ctrl+V.
A web page is only opened when you pick it. **Open with** and most of **Share** save the picture to Pictures\Screenshots first. While a
screenshot is being chosen, its keys work without a click, also when another window kept the keyboard; no key is stored.

## Terminal

**Settings > Terminal** chooses what **Win+Enter** opens: **Windows Terminal** or [Alacritty](https://alacritty.org), a small, fast
terminal without tabs. A button installs it (winget, `Alacritty.Alacritty`). The chosen one also opens for Linux and PowerShell in
the bar's Terminal widget, SSH in Remote PCs, and AI agents. Both follow the theme's colours and the font of Settings > Themes, and
the page sets the rest for both at once: text size, space around the text, opacity, window bar, cursor, scrolling back, copying, and what they
start with. It is kept in Windows Terminal's settings and translated for Alacritty, also when you change it in Windows Terminal itself: then
it counts for the next Alacritty window. Alacritty has no tabs, no scroll bar and no blur, three shapes of cursor, and cannot start Azure Cloud Shell.

A shortcut of your own can start a program in the chosen one: `shell-exec %LOCALAPPDATA%\MadomakaseHelper\MadomakaseHelper.exe --terminal wsl.exe -d Ubuntu`.

**Ctrl+Space** arrives in both, for tmux, Emacs and PowerShell's suggestions. **Ctrl+Shift+C**, **V** and **X** copy, paste and cut in both. Cut works on the line you are typing in PowerShell, on what is marked with
Shift+arrows, Home or End. Text marked with the mouse is only copied. Linux programs get Ctrl+X, which some use for something else (nano: exit).

Where windows float, a new Alacritty window is as big as the last one was made (120 columns and 30 rows until then), but never bigger than your biggest monitor. A size of your own
in `alacritty.toml` (`window.dimensions`) wins.

With **Window bar: Nothing** the coloured border of the focused window stays, in Alacritty too.

Alacritty's opacity is set on its window by MadomakaseHelper, text included, because its own needs a graphics driver that allows it (NVIDIA's does not). Without the focus it fades further, like every other window ([See-through windows](windows.md#see-through-windows)): 90% here and 90% there make 81%.

Windows Terminal is set in its own `settings.json`. For Alacritty, Madomakase writes two files of its own (colours and options), and
your `%APPDATA%\alacritty\alacritty.toml` gets one line that imports them. Everything else in it is yours, and wins. A file that was
there before is kept as `alacritty.toml.before-madomakase`.

## Sign-in screen

**Settings > Wallpaper** puts a picture on Windows' sign-in screen: **Use this wallpaper**, **Sign-in screen** on a preview, or `mado wallpaper sign-in`.
Windows shows the picture of the lock screen there, so it is on both. It is Windows' own setting, for your account only and without admin rights.
The picture from before is kept, or that Windows Spotlight chose it: **The one from before** brings it back, and so does the uninstaller.
Right after the PC starts Windows shows the picture of whoever signed in last.

## Save energy while locked

**Settings > System > Save energy while locked** (`mado system save-energy on`, off by default): when the PC is locked, by Win+L, by the lid or by closing
Remote Desktop, it gets a power plan that takes the processor, the graphics and the screen from Windows' Power saver, and all else from your own plan: sleep, lid,
network, Wi-Fi, USB and disks. So a server or a download goes on, and the PC sleeps no earlier than it would have. Work that needs much of the processor
takes longer meanwhile. Unlocked, your plan is back and the other one is gone. Nothing happens while another user works at the PC.

## PowerShell profile

**Settings > System > PowerShell profile** sets up PowerShell 7 with
[Chris Titus Tech's profile](https://github.com/ChrisTitusTech/powershell-profile), also known from his WinUtil: zoxide (`z name` jumps to
a folder you use), the oh-my-posh prompt, file icons and short commands, and makes PowerShell 7 the default in Windows Terminal. It takes a
fixed version of the profile, which comes with Madomakase, compared with its checksum, and switches the profile's own weekly update off, as that would run new code
from the internet unseen; `Update-Profile` fetches the newest version when you want it. Nothing is written above the prompt: PowerShell starts
without the line with its version (`-NoLogo` in Windows Terminal), and the profile without its hint; `Show-Help` lists its commands. Madomakase also changes four places in it so that a new
terminal is ready in about half the time: the file icons load with the first `ls`, `ll`, `la` or `dir` (which takes about 0.6 seconds longer that
one time), and the start scripts of oh-my-posh and zoxide are kept in `%LOCALAPPDATA%\madomakase-profile`. `Update-Profile` puts the original
profile there, without this; **Set up** brings it back. A profile you have is kept as a copy, and
**Restore** brings it back.

## Quick start guide

After a new installation a guide opens at every sign-in: the idea, the most important shortcuts, the three modes on cards that say what each
one is like ([Windows Mode](windows.md#windows-mode) as the easiest start, [Mac Mode](windows.md#mac-mode), Tiling; a click switches), a few first choices (layout,
focus follows mouse, taskbar, see-through windows, theme), the other features with a switch for each widget of the bar, the
programs some of them need with a button that installs them, small things to try that tick themselves off, buttons to the
settings and to Flow Launcher's, links. Tick **I am ready** in it and it stays away. **Settings > Quick start** opens it again
and switches "Show at every sign-in" on or off. It shows the shortcuts as they are set in your `config.yaml`, in English or
German as Windows is set.

After an update it opens once on **What's new**, with the notes of that release. **Win+?** shows all shortcuts on one
screen; Ctrl+P there, or **Shortcuts to print** in the guide, opens them as a page to print or save as PDF.
