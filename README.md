# Madomakase

A tiling desktop for **Windows 11**, inspired by [Omarchy](https://omarchy.org) and built on
[GlazeWM](https://github.com/glzr-io/glazewm) and [YASB 3](https://github.com/amnweb/yasb), with all of Omarchy's
themes one keypress away (default: Starship).

![Madomakase with the Starship theme: the bar, Madomakase Settings and Flow Launcher](screenshot.png)

> YASB 3 is **still in development**: there is no stable release yet, only development builds, and a new one can change
> or break something. The installer keeps the build you have until you ask for a newer one (`-Latest`).

One script sets up a fresh PC: it installs every dependency, writes all configs, and starts the desktop.

Madomakase stands on the work of many others: see [Credits and Support](#credits-and-support), and please consider supporting
them.

## Install

**With the setup program:** download
[madomakase-setup.exe](https://github.com/badger2k/madomakase/releases/latest/download/madomakase-setup.exe) and start it
with a double-click (not "Run as administrator"). It is not signed, so Windows may warn about an unknown publisher:
*More info > Run anyway*. It holds the same scripts as this repository; `--extract <folder>` only unpacks them.

**Without the internet:** each release from 0.8.9 on also has `madomakase-setup-offline.exe`, about 650 MB: the same setup with all programs and the wallpapers of
all themes in it, for Windows on x64. It fetches nothing. Keep one on a USB stick, for the day one of these programs is no longer to be found on the internet: see [when something is no longer online](#when-something-is-no-longer-online).

**Straight from GitHub, in a normal PowerShell window**

```powershell
irm https://raw.githubusercontent.com/badger2k/madomakase/main/install.ps1 | iex
```

**From a clone / downloaded ZIP:** double-click `install.cmd`, or

```powershell
git clone https://github.com/badger2k/madomakase.git
cd madomakase
.\install.cmd
```

A window asks for the language and a few options; the quick start guide has the rest afterwards (theme, tiling, layout,
taskbar). When the setup is done, its window closes. Windows asks for admin rights **once**, for everything
that needs them; the window says beforehand what that is. If nothing does, for example when you only update, there is no
prompt.

**On a new PC, first make Windows itself leaner, if you want that.** Madomakase runs best on a Windows without extras. Two projects
do this well, and both need a **new installation of Windows**, so do it before Madomakase, not after:

- [Chris Titus Tech's WinUtil](https://winutil.christitus.com/guides/win11creator/) makes a lean Windows 11 ISO ("Win11 Creator").
- [Atlas OS](https://atlasos.net/docs/install/) is made for games. It changes Windows deeply, does not
  support Windows Home, and only a new installation removes it.

They are not part of Madomakase; read what they change first. Neither is needed.

Where Windows' system protection is on, the first installation creates a **restore point** before it changes anything (a check box
in the window).

> To install from a fork, set `$env:MADOMAKASE_REPO = 'owner/repo'` first.

Running it again (or a newer version) **updates and keeps your settings**: bug fixes and new features are added, what you
changed stays. Everything is backed up to `~\.madomakase-backup\<timestamp>\` first.

**Until 24 December 2026 (the first 0.8.5) this was called "winomarchy"** (old name; another project has it, too). An update from then moves everything to the new names: settings, themes,
the bar, shortcuts, backups, and what you made yourself. Windows asks for admin rights once for that, where Win+L, the browser block or WireGuard
were set up. Only two things are for you: a script or shortcut of your own *outside* the desktop that starts `OmarchyHelper.exe` (old name) needs
`MadomakaseHelper.exe` now, and "Go back" offers no version from before the new name (they are kept as a backup).

- **GlazeWM** (`config.yaml`): what you chose in Settings, your shortcuts, window rules and other edits stay. The installer
  compares the file with the one it wrote last time and only changes what you did not touch. If you and the update
  changed the same line, or a new shortcut uses keys you gave to something else, yours stays and the installer says so.
- **Bar**: layout and edited `Mado...` widgets stay; widgets that are new are added.
- **Windows Terminal, Flow Launcher, wallpaper, themes you added**: only options you did not change are renewed.

To start over with the defaults, tick "Start over with the default configuration" or use `-Reset`. An existing YASB 2
configuration is replaced (it does not work with YASB 3).

<details>
<summary><b>Switches, for installing without the window</b></summary>

With any of these (for `install.cmd` or `install.ps1`) the window is skipped. What they do not mention stays as it is,
or gets the default on a fresh PC.

| Switch | Effect |
|---|---|
| `-Quiet` | no window, nothing else |
| `-Latest` | install the newest program versions instead of the tested ones, and the newest YASB 3 build over an installed one |
| `-Theme <name>` | theme to start with, e.g. `tokyo-night` (default: keep the current one, else `starship`) |
| `-BrowserTheme` / `-SkipBrowserTheme` | theme web browsers (default) or not |
| `-SkipWallpaper` | keep your current wallpaper |
| `-Reset` | start over with the default configuration instead of keeping your changes |
| `-Scrolling` | window scrolling mode (niri): every workspace starts in the [Scrolling](#layouts) layout |
| `-NoTiling` | no automatic tiling: windows float, everything else works the same (Win+Alt+T switches it) |
| `-SkipTaskbar` | leave the Windows taskbar alone |
| `-SkipSquareCorners` | rounded window corners (also in Settings > Windows) |
| `-SkipSpawnAtCursor` | keep GlazeWM's default of opening new windows on the focused monitor |
| `-KeepStartMenuKey` | let the Windows key on its own open Start again |
| `-SkipPortGuard` | Does not block GlazeWM's port for web browsers (see Privacy and security) |
| `-SkipRestorePoint` | no restore point of Windows before the first installation |
| `-KeepCursorSuppression` | Windows may hide the mouse pointer for touch and pen |
| `-KeepWindowsAnimations` | keep Windows' own window animations |
| `-NoFocusFollowsMouse` | no focus follows mouse |
| `-NoStart` | configure everything but don't start it yet |

</details>

**Updating from a version with the Zebar bar:** run the installer again. The bar starts with the default layout
(Settings > Bar changes it); themes and Settings stay. Its settings in `~\.glzr\zebar` can be deleted.

GlazeWM's own installer always brings the Zebar bar along. Madomakase does not use it: a fresh installation removes it again
at once, an update offers to ("Remove Zebar"). Desktop icons that the programs' installers add are removed as well.

YASB is not installed with winget, which still has YASB 2. The installer downloads the current
[development build](https://github.com/amnweb/yasb/releases/tag/dev) from YASB's GitHub releases, checks it against the
published checksum and its signature, and installs it for all users. A newer build may
break the bar, so the setup does not offer it: `install.cmd -Latest` or `madomakase-setup.exe -Latest` fetches it.

## What gets installed

| Component | Version | Role |
|---|---|---|
| [GlazeWM](https://github.com/glzr-io/glazewm) | 3.10.1 | tiling window manager and keyboard shortcuts |
| [YASB](https://github.com/amnweb/yasb) | 3 (development build) | the bar, one per monitor |
| [Flow Launcher](https://www.flowlauncher.com) | 2.1.4 | app launcher (Win+Space) |
| PowerShell 7, Windows Terminal, JetBrainsMono Nerd Font | latest | terminal, scripts, font |

The versions are pinned (`-Latest` lifts that), except YASB's.

#### When something is no longer online
The setup does not depend on one address. It takes each program from the first place that has it:

1. from its own file, with the offline setup;
2. from winget (YASB: from its releases on GitHub);
3. from its maker's address, in the version Madomakase was tested with (`setup/packages.json`);
4. from the offline setup of Madomakase's newest release that has one, fetched once for all that is missing.

A file is only used when its checksum is the right one. The way from 3 on asks for admin rights a second time. On Windows on ARM there is only 2.
A wallpaper that cannot be fetched is replaced by another one of its theme that is on the PC, or by the theme's colour. The PowerShell profile and its prompt come with Madomakase.
**Settings > Madomakase updates > Offline setup**, or `mado update offline`, saves the newest one in your downloads.
Not in it, because you choose them later: AI tools, Docker Sandbox, UniGetUI, WinUtil, more fonts, oh-my-posh, zoxide and Terminal-Icons for the PowerShell profile, and other programs that Settings installs. These still need the internet.

Configuration that the installer writes:

- **GlazeWM** (`~\.glzr\glazewm\config.yaml`): 10 workspaces per monitor, 8 px gaps, square corners, a border in the theme's
  accent on the focused window and a dimmed one on the others, windows hidden by cloaking,
  floating dialogs, and window rules that leave the launcher, game streaming, Remote Desktop and games alone. GlazeWM starts at
  login (Startup folder) and starts the bar and MadomakaseHelper itself.
- **YASB** (`~\.config\yasb\`, or `YASB_CONFIG_HOME`): `madomakase.json` holds the bar settings (Settings > Bar / Tray).
  MadomakaseHelper and Settings write YASB's own files from it and from the theme's palette: `config.yaml`,
  `layouts\madomakase.qml`, `themes\madomakase.qml` and a few widgets. YASB applies a changed file at once.
- **MadomakaseHelper** (`%LOCALAPPDATA%\MadomakaseHelper`), compiled on the PC from `tools\*.cs` (no binaries in the repo):
  - square corners on every window, also the ones GlazeWM does not manage (or rounded ones: Settings > Windows);
  - window borders thicker than the one pixel Windows draws, where chosen in Settings > Windows;
  - new windows open on the monitor the mouse is on when they are created, also if its workspace is empty
    (GlazeWM opens them on the focused workspace, which is often the other monitor);
  - a newly opened window gets the focus and the cursor jumps onto it, e.g. a terminal opened with a shortcut
    (Settings > Windows > Jump to new windows); not onto the descriptions, lists and menus a program pops up, which are
    handed back to Windows (GlazeWM takes those with a border for windows);
  - the launcher opened with Win+Space always gets the keyboard focus (Windows sometimes refuses it the
    foreground because the key press went to GlazeWM);
  - games installed in a Steam / Epic / GOG / Xbox / Riot / EA / Ubisoft / Rockstar folder are handed back to
    Windows (GlazeWM can only match windows by process name, class and title);
  - the Windows key alone no longer opens Start, and neither does any Win+... shortcut GlazeWM takes;
  - hides the idle mouse pointer (off by default; Settings > Windows);
  - focus follows mouse: the window the mouse comes onto gets the focus after a moment, without passing over windows
    quickly or crossing a gap doing anything. Windows' own setting for it ("activate a window by hovering over it") is kept
    off: it also pulls the mouse onto every window activated in another way. GlazeWM's own `focus_follows_cursor` (managed
    windows only) can be picked instead;
  - mouse follows focus: after a shortcut or a swipe the mouse goes to the focused window; not after a click or scrolling
    on the bar, so you can go on there;
  - writes the bar's YASB files (`--bar-config`) and tells it which workspaces do not tile;
  - workspaces without tiling (Win+Shift+T or Settings > Workspaces): new windows there, windows moved there and the
    ones already there float, and tile again when tiling is switched back on (GlazeWM has no such option);
  - tiling off altogether (Win+Alt+T or Settings > Workspaces > Tile windows): every window floats like on plain
    Windows, everything else (workspaces, borders, focus, the bar) stays on. Windows' own maximise and Snap then stop
    at the bar: the helper reserves the bar's strip on each monitor, as a taskbar does, and moves windows that cover it
    clear of it (maximised ones that GlazeWM stretches over the whole screen, and those a program puts at the top). GlazeWM
    floats new windows itself then (the lines marked "# madomakase:untiled_..." in config.yaml), and one it tiles again when it
    is restored or dropped is floated again. The bar does not mark workspaces then, and Settings hides the
    per-workspace switches (they only matter while tiling is on). The installer offers it as "No automatic tiling" (off
    by default). Win+arrows and Win+Shift+arrows are Windows' own
    Snap keys then: the helper comments out the keybindings between "# madomakase:tiling_keys begin / end" in config.yaml
    and GlazeWM reloads; they come back when tiling is on again;
  - where tiling is off (a workspace, or everywhere), "focus follows mouse" and "mouse follows focus" are off too, as on
    plain Windows, and a new window leaves the mouse where it is. Both come back where windows tile;
  - `--workspace N`, `--monitor` and `--move-monitor` for the workspace and monitor shortcuts (see Keybindings).
- **Windows**: taskbar auto-hide, window animations off (Settings > Windows > Windows' own animations), Win+Q / Win+K / Win+O freed from Windows (Search / Cast / rotation lock).

## The bar

Most widgets are YASB's own, with Madomakase's icons, font and the theme's colours; each opens YASB's popup on a click.
The launcher, the workspaces and the CPU gauge are Madomakase's, on top of YASB's data.

| Widget | Shows | Click | Also |
|---|---|---|---|
| Launcher | app grid | Flow Launcher or [Quick Launch](#launcher-flow-launcher-or-quick-launch) | |
| Workspaces | this monitor's 1-5 always, 6-10 once used; focused filled in the accent colour, shown on an unfocused monitor with an accent line, with windows boxed, without tiling dotted | go there | scroll: the open ones; the resize mode shows as a badge |
| Clock, date | in the Windows regional format | calendar | |
| Now playing | title and artist | cover, timeline, controls | scroll |
| Tray (main display) | icons wait behind the arrow | open the app | Ctrl+click: pin an icon to the bar, drag: reorder |
| Memory | switched off by default; usage | graph and details | right-click: free / total |
| CPU | switched off by default; needle gauge | graph and details | |
| Network traffic | switched off by default; download and upload now | the use per day, week and month, from Windows' own counters | right-click: the total since the bar started |
| Network | Wi-Fi signal or Ethernet; a shield next to it while a VPN is on | Wi-Fi networks; [WireGuard](#wireguard-tunnels-on-the-bar) tunnels where it is installed | |
| Bluetooth | off / on / connected | switch, paired devices | connected devices in the tooltip |
| LocalSend | switched off by default; dimmed while the app is not running, the progress of a transfer | [send and receive](#localsend-on-the-bar) | right-click: the app, middle-click: the folder, files can be dropped on it |
| Sound | volume | devices, volume per app; the microphone: which one, its level | scroll: volume, right-click: mute |
| Microphone | left of the clock; red and crossed out while all microphones are off | | click: all of them off, or on again |
| Night light | left of the clock; Windows' Night Light: lit while it is on | switch, strength | right-click: on / off, scroll while it is on: strength |
| Caffeine | switched off by default; a cup, full while it keeps the PC awake | the switch, for 30 minutes to 4 hours, and whether the display stays on, too | right-click: on / off |
| Battery | hidden on PCs without one | | right-click: time left |
| Remote | switched off by default; the remote desktop icon | [connect to other PCs](#remote-pcs-on-the-bar): AnyDesk, TeamViewer, RustDesk, Remote Desktop, Moonlight, SSH | |
| Messages | switched off by default; a speech bubble, with a dot while there is something new | [new messages](#messages-on-the-bar) from WhatsApp, Signal and Telegram, and your contacts there | in the list, right-click: put it away |
| Terminal | switched off by default; the terminal icon | the WSL distributions that are installed, and the profiles of Windows Terminal: PowerShell, and the others | arrows and Enter; Ctrl+Shift+Enter: as administrator. Win+Shift+Enter opens the list, also while the icon is off |
| Notifications | a bell, with a dot while there are some | [the list](#notifications), block an app, clear | right-click: silent |
| Network tools | switched off by default | ping, traceroute, DNS, whois, ports (nmap where installed), network scan (devices and their open ports), subnet calculator, speed test, connections, public IP, Wi-Fi, adapters, flush DNS | Enter in the field pings |
| AI | the AI icon | a question to Claude, ChatGPT, Gemini, Ask Brave, Claude Code, Codex, Docker Sandbox and more (Settings > AI); answers in the popup with Enter | right-click: the default service, middle-click: Settings > AI |
| Power | at the far right | the power menu of Win+Esc, in the corner under the bar | |
| Reminders | switched off by default; an alarm clock, in the accent colour while something is due | to-dos and reminders: type what, and when (`20 min`, `14:30`, `friday 9:00`), once or every day, weekday, week or month | |
| Keyboard layout | switched off by default | installed layouts | |

**Workspaces** can be square, rounded, squircles, circles or pills: Settings > Bar > Shape of the workspaces, or `mado bar workspace-shape circle`.

**After sleep or hibernation** the bar draws itself anew, so that the battery and the others show what is true now.

**Microphone** uses Windows' own mute, for every microphone at once, not only the one in use. One that you plug in while they are off is
switched off, too, and none is ever switched on without your click. A shortcut for it is in Settings > Keybindings ("All microphones off / on").

**Caffeine** ends by itself: after the time you chose, when you sign out, or on battery when that falls below 20 %. Closing the lid
and Sleep in the power menu still work. A shortcut for it is in Settings > Keybindings ("Caffeine on / off").

**Reminders** stay in the middle below the bar until you answer: done, or again in 10 minutes, an hour or a day; the x only hides them, they wait in
the list. While a fullscreen game is in front they wait for its end, and what was due while the PC slept or was off shows when it is back. In the list:
Enter adds or ticks off, Tab goes to the time, Ctrl+R changes how often, the arrows choose, Ctrl+E changes one, Del removes it. What is done goes after a
week. **Win+Shift+R** opens the list. In a terminal: `mado remind "Tea" in 5 min`.

A reminder can also be **a question for the AI**: *Ask the AI* next to the field, or Ctrl+I, e.g. "How did the match end?" in 1 h, or "The weather in Berlin today" every day at
7:00. The tool that answers in the [AI popup](#network-tools-and-ai-on-the-bar) is asked when it is time, looks it up on the web, and its answer stays below the bar like any other reminder. From
there: done, *Ask further* in the AI popup, or once more in 10 minutes or an hour. In the AI popup, **Ctrl+D** or the clock hands a question over. Say the place where it matters: the AI
is not told where you are. When it does not work, for example without internet, it is tried twice more within six minutes, then the notice says why. A question that comes again is
asked anew each time, also when you did not tick off the last answer, but after three answers in a row that nobody touched it waits for you: each one counts towards the limits of your
AI account. Ollama can be asked, too, but knows nothing new, as it cannot search the web. In a terminal: `mado remind ask "The weather in Berlin today" every day 7:00`.

**Right-click on the bar**, where no widget is: its settings, a screenshot, Task Manager, and loading the bar anew or ending it. How see-through the
bar is stands in Settings > Bar > Transparency; the workspaces follow it, its popups stay solid.

#### Your calendar on the bar

A click on the time or the date shows the month. With a calendar set up in **Settings > Calendar** it shows your events, too: dots on the days,
and below the events of the day you click and the next ones.

- **CalDAV**: Nextcloud, iCloud, Fastmail, mailbox.org and any other server. Use an app password where there is one.
- **An .ics address**: Google (*Secret address in iCal format*), Outlook (*Publish a calendar*), Proton (*Share with anyone*), holidays and so on. Google and
  Outlook offer CalDAV only with a sign-in Madomakase does not have, so this is the way for them.

Events are only read, never changed. Madomakase asks the server when you open the calendar and what it has is older than 15 minutes, or with *Fetch again*; nothing
runs in the background, and there are no reminders. It shows last month up to half a year ahead. Repeating events by hour, week number or day of the year show only their first one.

#### LocalSend on the bar

With [LocalSend](https://localsend.org) installed, the bar has a widget for sharing with the devices in your network:

- **Send** files, a folder or what is in the clipboard (text, a picture, copied files): choose it, or drop files on the icon
  or the popup, then click a device. The popup shows the progress, can cancel, and says why something was not accepted.
- **Devices nearby** are looked for when the popup opens; ones seen before stay in the list.
- **Received**: the last five, to open, copy or show in their folder. Programs and scripts are only shown, never started. A
  notice says when something arrives.
- The switch starts and quits the app, which does the receiving.

Sending needs LocalSend's official command line tool. **Get it** in the popup fetches it from LocalSend's releases on GitHub
and only keeps it if the checksum is right. On the other devices it appears under your PC's name as a sender of its own, so
you may have to accept it once more. From the app's settings file only the name, the folder and the list of received files
are read; its private key is not used.

#### Network tools and AI on the bar

**Network tools** is switched off at first (Settings > Bar). It shows this PC's addresses, gateway and DNS servers and runs
the tools on a host name or address; the output appears as it comes and can be copied. Most of them are done by MadomakaseHelper
itself. Only three ask outside this PC, and only when clicked: *Public IP* (Cloudflare's trace page), *Speed test*
(speed.cloudflare.com, about 35 MB) and *Whois* (the whois servers). *Ports* uses nmap where it is installed, else it checks the
37 most used ports.

**AI** works like a chat: the answers above, your question in a box at the bottom. In the box stand the service, its model and how long it thinks: click one to choose, or go through the services with Ctrl+Tab (with Shift: back), and Enter asks. For a tool that can do both, **Answer here / Own window** (Ctrl+O) says where; Ctrl+Enter always opens the default service in its own window. **?** shows all keys. Tab changes between the question and the answer, where the arrows, Page up / down and Home / End move a cursor, with Shift they select, and Ctrl+C copies. Web pages
open in the default browser with the question in them where the site takes one (Claude, ChatGPT, Ask Brave, Perplexity,
Copilot, Google AI Mode, Le Chat, Grok); else, and for the Claude and ChatGPT apps, it goes to the clipboard. Claude Code, Codex,
Gemini CLI and Ollama open in a Windows Terminal window of their own, with the model set in Settings > AI; a folder dialog asks
where each time (it can be switched off there). **Docker Sandbox** starts a coding agent (Claude Code, Codex, Copilot, ...)
in a Docker sandbox with that folder (`sbx run`, after `sbx login` once); the question goes to the clipboard. What the agent may use
is a [profile](#docker-sandbox), chosen with Ctrl+M. For answers in the popup from a sandbox: [secure answers](#secure-answers).

**No AI at all:** *Disable all AI features*, in the quick start guide (First steps) and at the top of Settings > AI. The popup, Make your
own, Docker Sandbox and every mention of AI elsewhere are gone, and Win+A opens Windows' quick settings. Programs stay installed. The same switch brings it all back.

**Enter** answers in the popup itself (without a tool for that, it asks the default service): Claude Code (`claude -p`), Codex (`codex exec`), Gemini CLI or Ollama gets the
question on its standard input in an empty folder, with your own account or model there; the answer appears as it comes and
can be copied. Headings, lists, tables and code are shown as such, and each code block has its own **Copy** (Ctrl+Shift+C: the last one). The popup grows with it, up to the height of the screen; the small movements meanwhile can be switched off (*Settings > AI > Animations*). Further questions continue the conversation, also after
closing the popup or a restart, until **Ctrl+N** starts a new one; Ctrl+L only hides the answers so far. The conversation is kept in
`%LOCALAPPDATA%\MadomakaseHelper\ai-answer.json` and goes along with each question; Claude Code saves no session of its own.
**History** (Ctrl+H) lists the earlier conversations: type to search in them, Enter goes on with one, Shift+Del deletes it. The newest 200 are kept; Settings > AI
switches that off and deletes them all.

**Explain, Translate, Shorten** (Alt+1, 2, 3) ask about the text in the clipboard, which is read only then. **Ask AI** in the [screenshot tool](#screenshots)
opens the popup with the picture, for Claude Code, Codex and Gemini CLI; Ollama cannot see pictures here. A web page or an app gets it through the clipboard.

**Settings > AI** switches each service on or off, chooses the default and the tool that answers, its **model** (one for answers in
the popup and another for the tool in a terminal), how long it
thinks, and instructions for every answer ("Keep it short"). In the popup **Ctrl+M** shows the models and **Ctrl+R** asks the last
question again, e.g. with another one. The models come from the tools: Codex' list for your account, what Ollama has on this PC,
and the names of Claude Code and Gemini CLI that always mean the newest version. Any other name can be typed in Settings.
**Ctrl+T** goes on in a terminal, when a conversation gets long or is worth keeping: it is saved as a text file in *Documents > AI conversations*, and
the tool starts there and reads it, with what you had typed as the next question. From then on it is a session of that tool, which can be taken up again
later (`claude --resume`). Ollama reads no files: there the conversation goes to the clipboard.
Madomakase sends nothing itself. **Win+A** opens the popup, ready to type, and closes it
(Settings > Keybindings changes it). Without that shortcut Win+A opens Windows' Quick Settings again.

#### Remote PCs on the bar

**Win+Ctrl+C** or a click: one list for **AnyDesk**, **TeamViewer**, **RustDesk**, **Remote Desktop (RDP)**, **Moonlight** and **SSH**. Type a
name to search it, or a computer name, an IP address (with a port if needed), user@host or an ID and press Enter to connect;
where several programs fit, the arrows choose. Typing *rdp* or *ssh* shows only those. **Ctrl+S** saves an entry with a name,
**Ctrl+D** makes it a favorite. **Ctrl+Enter** transfers files (AnyDesk, TeamViewer, RustDesk, SSH with sftp) or opens Moonlight with the
PC's games.

Windows has its colour filters on Win+Ctrl+C, but only where that shortcut is switched on in Windows Settings > Accessibility >
Colour filters (it is off by default). If you use it, change or remove the popup's shortcut in Settings > Keybindings.

The list is filled from what is on this PC, which is only read: AnyDesk's favorites and recent sessions, TeamViewer's log of
connections, RustDesk's favorites and the PCs it connected to, Windows' list of RDP connections, `.rdp` files in Documents and on the desktop, the PCs Moonlight knows, the hosts
in `~\.ssh\config` and PuTTY's saved sessions (not those inside WSL). Moonlight streams the desktop; a PC it does not know yet
is paired first. The address books of AnyDesk and TeamViewer accounts are on their servers, so the widget keeps one of its own
(`%LOCALAPPDATA%\MadomakaseHelper\remote-book.json`). *Import CSV* fills it: a column with IDs or computers, one with names, and if
you like one called *Type* with RDP, SSH, AnyDesk, TeamViewer, RustDesk or Moonlight. Passwords are never asked for or saved: the programs
do that themselves.
#### Messages on the bar
New messages from **WhatsApp**, **Signal** and **Telegram** in one list, one row for each chat. Enter or a click opens the chat in its
program, right-click puts the message away. Below them are your contacts: Enter on one, type a text, Enter again, and the chat opens in
WhatsApp or Telegram with the text in it. **You send it there.** Signal's links take no text, so there only the chat opens. For somebody new type
the number with its country code (+49 ...) or, for Telegram, *@name*; **Ctrl+S** saves it with a name. A shortcut for the popup: Settings > Keybindings.

- The programs have to be installed, signed in and running; Settings > Health installs them. Madomakase does not sign in to anything, and has no access to your chats.
- What shows here is what the program tells Windows for its notifications: no older messages, nothing from muted chats, and only as much of the text as the program shows there.
- **Telegram** draws its own notifications at first. Switch on in it: Settings > Notifications > *Use Windows notifications*.
- With Settings > Notifications on *Nobody* there are no new messages here, either, and a program blocked there is left out.

#### WireGuard tunnels on the bar
With [WireGuard for Windows](https://www.wireguard.com/install/) installed, the network popup lists its tunnels with a
switch each. Only administrators may see and switch them, so the first time there is an **Allow** button (one UAC prompt).
It creates a task that can do just two things, list the names of the tunnels and switch one that WireGuard already has; any
program you run could then switch them too. As in WireGuard's own window, turning one on turns the others off, unless its
`MultipleSimultaneousTunnels` option is set. New tunnels are added in WireGuard. The uninstaller removes the task, or
`Set-VpnAccess.ps1 -Sid <your SID> -Restore` as admin.

Which widgets show, where and in which order is set in **Settings > Bar**; colours follow the theme. Spacers
(Settings > Bar > Add spacer) add the typed number of pixels between two widgets. Drag the rows to move them; the bar changes when you
press Apply (Ctrl+S).

The icons on the bar are drawn by `MadoIcon`: it measures each symbol, makes all of them equally large, and centers them on the pixels of the
monitor, whatever its resolution and scaling. Widgets of your own can use it, too; *Make your own* does it by itself.

All popups share one look: quiet shades that the helper mixes from the theme's background and text (so they fit light and dark themes), the accent colour
only for what matters, and round buttons and fields (`MadoButton`, `MadoField`). YASB's own popups get the same shades.

**Without the graphics card:** the processor draws the bar, not the graphics card. It looks the same, needs 40 to 90 MB less
memory and wakes the processor less often (measured with an NVIDIA card: 10 instead of 27 times a second), which is good for a laptop's battery. *Settings > Bar > Draw without the graphics card* switches that off.
Programs started with YASB's own Quick Launch may then draw without the card, too; those from Flow Launcher do not. The setting is one line in YASB's
`.env`; whatever else is in that file stays as it is, and a line of your own for `QSG_RHI_PREFER_SOFTWARE_RENDERER` counts more.

To change more of a widget than Settings offers, edit its file in `~\.config\yasb\widgets\Mado...` (all options:
`yasbc addons install <widget>`, e.g. `Volume`, writes them to a file to copy from). An update keeps
your changes; `MadoTime`, `MadoDate`, `MadoTray`, `MadoQuickLaunch`, `MadoTerminalKey`, `MadoSpacer...`, `config.yaml`, and Madomakase's layout
and theme are written from Settings and the theme.

### Launcher: Flow Launcher or Quick Launch

**Settings > Bar > Launcher** sets what Win+Space and the launcher icon open:

- **Flow Launcher** (default): a program of its own, with plugins. Win+Space shows the running one directly, in about 0.1 s.
  It also finds the pages of Madomakase Settings by their names: type `update` for Madomakase updates and Windows Update. `mado` lists all pages. This is a small plugin of Madomakase that runs
  inside Flow Launcher, so it costs nothing while you do not search. Without the pages among all results: take away its word `*` in Flow Launcher's own settings > Plugins, or switch it off there.
- **Quick Launch**: YASB's own launcher, in the bar's colours. Type to find apps; a prefix and a space search something
  else: `/` files, `=` calculator, `>` shut down / lock / ..., `@` Windows settings, `?` the web, `c:` colours. The
  shortcut opens it on the monitor with the mouse, and closes it again.

With Quick Launch chosen, Flow Launcher stays installed and keeps running, and Win+Space opens it when YASB is not
running. To stop it from starting with Windows, switch that off in Flow Launcher's own settings.

**Good to know**

- The sound and network panels are on Win+Ctrl+A and Win+Ctrl+W. Play / pause is in the media popup; the keyboard's
  media keys work as always.
- Settings > Tray hides an app's tray icons altogether. YASB runs in its mode without a DLL in Explorer (`useHook: false`).
- GlazeWM's pause state has no badge (YASB does not report it).
- The font size is rounded to whole pixels.

## Settings

**Left / Right** go between the menu and the page, **Up / Down** through it, and **Space** changes what you are on. A slider is taken
hold of with Space, moved with Left / Right, and let go with Space. Type what you look for above the menu (or Ctrl+F): it finds pages
and single settings and goes there. After an update, *What's
new* and Settings > Madomakase updates list the new features, with a switch where there is something to switch on.

**Win+Alt+Space** opens Madomakase Settings:

| Page | What |
|---|---|
| Bar | widgets on / off, left / center / right, order; spacers of any length; bar height, font size, spacing. What is off has a section of its own: Space brings a widget back and holds it, Up / Down moves it, Enter puts it down; or drag it |
| Tray | which apps' tray icons show at all (pinning to the bar: Ctrl+click on the icon) |
| Windows | gaps, borders (on / off, 1 to 10 px thick), corner radius (0, square, is the default), see-through windows without focus (on by default, with how solid they are, and single windows), focus follows mouse (all windows / GlazeWM / off), mouse follows focus, Win + mouse moves and sizes windows, jump to new windows, smooth changes, hide the idle cursor |
| Workspaces | default layout for every workspace, tiling on / off; layout and tiling per monitor and workspace (the same switch as Win+Shift+T, remembered) |
| Keybindings | every GlazeWM shortcut; change, add, remove (Enter / double-click, Del) |
| Sound | output / input device and volume (also as a panel: Win+Ctrl+A) |
| Network | connection, Wi-Fi networks (also as a panel: Win+Ctrl+W) |
| Themes | all themes, next wallpaper, web browsers on / off |
| Wallpaper | previews: choose, add and remove pictures; another one on each monitor; change by itself every 5 minutes up to once a day; pictures fade into each other (*Smooth change*); one of them for the [sign-in screen](#sign-in-screen) |
| AI | who answers in the popup, with which model; the services it offers, the folder for command line tools |
| Docker Sandbox | [set up and profiles](#docker-sandbox): what a coding agent in a sandbox may use |
| Terminal | [which one opens](#terminal), and how Windows Terminal and Alacritty look |
| Calendar | [your events](#your-calendar-on-the-bar) on the bar |
| Make your own | [themes, widgets, tools, shortcuts and window rules](#make-your-own) made by your coding agent |
| Feedback | [report a problem or suggest something](#feedback) on GitHub |
| Updates | installed and newest version, what is new, update |
| Quick start | the [guide for new users](#quick-start-guide), at every sign-in or not |
| System | language, [the command mado](#the-command-mado), reload / pause GlazeWM, restart the bar and the helper, open the config files |
| Software and Tools | [UniGetUI, WinUtil and virtualization on / off](#software-and-tools) |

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

### The command mado

`mado` in PowerShell, or any other terminal, does what Settings does: it builds the same pages without showing them, so a setting
works the same way in both, and one that is added to a page is in the command, too. `mado help` lists all commands, `mado bar /?`
explains one with every setting, what it takes and how it is now.

```powershell
mado theme                        # all themes; asks which one you want
mado theme tokyo-night
mado windows                      # gaps, borders, opacity, ... and how they are now
mado windows gap 12               # or +4, -4
mado windows gap                  # only the value, for scripts
mado bar move clock left 1
mado workspaces this layout spiral
mado keys add win+shift+g "Close window"
mado make widget "the weather in Tokyo"    # your coding agent makes it
mado update                       # from the branch you follow: mado update branch <releases | testing | dev>
mado list opacity                 # finds settings
```

| Command | What |
|---|---|
| `theme`, `font`, `wallpaper` | list them, choose one; next, own and missing wallpapers |
| `bar`, `tray` | widgets on / off and their place, height, edge, font size; icons in the tray |
| `windows`, `workspaces`, `keys` | gaps, borders, mouse and focus; layouts and tiling; shortcuts (one that is taken is only replaced after a question) |
| `terminal`, `ai`, `sandbox` | the pages with those names |
| `sound`, `mic`, `night`, `awake`, `network`, `vpn` | volume and devices, all microphones, night light, keep awake, Wi-Fi, WireGuard |
| `remind` | to-dos and reminders: `mado remind "Tea" in 5 min`, `mado remind "Stand-up" every weekday 9:30`; questions for the AI: `mado remind ask "How did the match end?" in 1 h` |
| `notifications`, `calendar`, `feedback` | who shows them; which calendars; logging |
| `make` | [make your own](#make-your-own): start it, add, remove, run |
| `update`, `winupdate`, `software`, `health`, `system` | Madomakase's updates, those of Windows, UniGetUI and WinUtil, check and repair, restarts |
| `open`, `list`, `completion`, `help` | the window, all settings, the Tab key, help |

The beginning of a name is enough where only one fits. What cannot be taken back easily asks first; in a script `--yes` answers.
Shortcuts and window rules an agent made are only applied by somebody at the keyboard. It ends with 0 (done), 1 (did not work) or 2
(not understood). A password is only taken from the keyboard. Not in the command, because they need the window: adding calendars and
wallpapers for single monitors.

For the Tab key, put this line into your profile (`notepad $PROFILE`): `mado completion | Out-String | Invoke-Expression`

`mado.exe` is in `%LOCALAPPDATA%\MadomakaseHelper\bin`, which the installer adds to your own `Path`. Terminals that were open before do
not know it yet.

### Language

Madomakase is in English, whatever language Windows has; dates with the names of days and months, times, numbers and the first
day of the week follow Windows' region. **German** can be chosen in the setup window or in Settings > System > Language: menus,
popups and notices. The texts are in `tools/lang-de.txt`, one per line; what is missing there stays English. YASB's own popups (calendar, media, CPU,
memory, volume), Flow Launcher and the setup's progress lines stay in English.

### Updates
Once a day MadomakaseHelper asks GitHub for the newest release of Madomakase and says so in a notice, once per version. Nothing
else is sent. **Settings > Madomakase updates** shows what is new, checks at once, and installs it: **Update now** fetches the setup
program, compares it with the checksum GitHub has for it, and runs it without questions. Your settings are kept. The daily
check can be switched off there.

**Versions** on the same page chooses what you get: **Releases**, **Testing** (the `testing` branch: the next release, nearly
finished) or **I'm feeling brave** (the `dev` branch: every change at once; things may break). For a branch, "Update now"
fetches GitHub's archive of exactly the newest commit there (GitHub has no checksum for it; it comes over https from GitHub
itself) and installs it with the normal installer, as version `<release>-testing.<commit>`. Back on Releases, "Update now" goes
back to the newest release.

**Install again:** a power failure or a crash in the middle of an update leaves half of it. The setup notes when it starts and when it
is done. If it was cut off, Windows asks at the next sign-in whether to do it again, even when nothing of the desktop starts any
more: from a copy the setup keeps in `~\.madomakase-backup\installer`, checked, without the internet. Settings files that were
damaged come back from the last backup. **Install again** in Settings > Madomakase updates does the same at any time with the version that is
installed, fetched from GitHub anew (without the internet: from the copy). That is also the way to a release that was replaced under the same number.

**Go back:** each update keeps the version it replaces, with its settings, in `~\.madomakase-backup\versions`: the last three.
"Go back" puts one in place again, without the internet and without admin rights. The version of now is kept in the same way, so
you can change your mind. GlazeWM, YASB and other programs keep their version.

**Windows Update:** three profiles from [Chris Titus Tech's WinUtil](https://github.com/ChrisTitusTech/winutil). **Settings > Windows Update**, a page of its own, shows which one is in use, also when WinUtil set it, and lists what each one changes:

| Profile | What it does |
|---|---|
| **Windows default** | Everything comes and installs by itself: security updates and new versions of Windows |
| **Recommended** | Security updates 4 days later, new versions of Windows 365 days later; they load by themselves, you start the installation. Windows Home does not let updates be put off, so it does less there |
| **Off** | No updates at all, also no security updates: policies, services (BITS, wuauserv, UsoSvc) and tasks are switched off, and updates that were loaded are deleted. The Microsoft Store and new virus signatures can fail, too. Only for special cases |

**Drivers through Windows Update** have a switch of their own, and no profile changes it. Off: no drivers come with the updates, and Windows does not look online for a new device. Those that are installed stay.

Nothing changes at the first press of a profile: the button asks once more. Each change needs admin rights once and counts fully after a restart. On a PC whose updates come from an organisation's server nothing is changed. Settings > Health
says so when Windows no longer is as you chose. Uninstalling puts back what was there before the first change.

### Software and Tools
**Settings > Software and Tools** has programs that are good to have. UniGetUI and WinUtil are by other people, not a part of Madomakase, and nothing here needs them.

- **[UniGetUI](https://github.com/Devolutions/UniGetUI)** (MIT): one window to find, install, update and remove programs through winget, the Microsoft Store, Scoop, Chocolatey, npm, pip and more. **Install** takes it
  from winget (`Devolutions.UniGetUI`), and where it is already there, the button opens it. It can start with Windows and look for updates by itself; its own settings switch that off.
- **[Chris Titus Tech's WinUtil](https://github.com/ChrisTitusTech/winutil)** (MIT): tweaks, programs, repairs and update settings for Windows. **Open** gets the newest release from GitHub (the same file as `irm christitus.com/win | iex`),
  compares it with GitHub's checksum and starts it with admin rights. It is not installed. The uninstaller does not undo what you change in it, so let WinUtil make a restore point first.

**Virtualization**, on the same page, opens Madomakase's own VirtToggle, which switches the Windows hypervisor off for games and
back on for WSL2 / Docker. Hyper-V, WSL2, Docker and Memory Integrity (VBS) all need the hypervisor, and it can cost
a little latency in competitive games. VirtToggle changes one boot setting (`bcdedit /set {current}
hypervisorlaunchtype Off | Auto`) and nothing is uninstalled, so a change takes effect after a reboot. It asks for
admin rights (UAC). If BitLocker protects the system drive, protection is suspended for that one reboot so Windows
does not ask for the recovery key; it resumes by itself. While the hypervisor is off, WSL2 and Docker cannot start, and
games whose anti-cheat requires Memory Integrity may refuse to run. From a terminal: `VirtToggle.exe --off` or
`--on`, plus `--reboot` to restart right away.

### Health
**Settings > Health** checks the installation when you open the page: GlazeWM, the bar, MadomakaseHelper and the launcher run and
answer, the widgets have no errors, all files are there and readable, and the desktop starts with Windows. What is wrong is at
the top, with a button that puts it right where that is possible. Below it: the programs that are **not installed**, what you need
each one for (AnyDesk for AnyDesk connections in Remote PCs, a messenger for the Messages widget, an AI agent for answers in the AI popup ...), and a button that
installs it. A program that a widget on your bar cannot do without counts as a problem. **Copy report** is for a question on
GitHub: versions, results and which of these programs are missing, nothing personal.

### Notifications
**Settings > Notifications** has three choices: **Microsoft Windows** (as usual), **Madomakase** and **Nobody** (Windows throws them
away). With Madomakase, new ones show as popups in the theme's look below the bar of the main monitor, and the bell on the bar has the
list. **Win+N** opens it, too: the arrows choose, Enter opens, Del clears, Esc closes. Without the bell on the bar, Win+N opens Windows' own list.
A click does what a click on Windows' own popup does, right-click dismisses it. **Silent** (also with a right-click on the bell)
shows no popups, only the list, and each app can be blocked. While a game or film is in fullscreen there are no popups. They make no
sound, and buttons or text fields inside a notification are not there: a click opens the app. For this Windows' own Do not disturb is
switched on (alarms only), which hides Windows' popups; choosing another entry, or uninstalling, puts that back.

### Make your own
**Settings > Make your own** shows all you can make: *Theme*, *Widget*, *Tool*, *Shortcut* and *Window rule*. Choose one, describe what you want, and press Start. Your coding agent (Claude Code,
Codex, Gemini CLI or Docker Sandbox, with your own account) opens in a terminal in `%USERPROFILE%\madomakase-own`, with a guide to
Madomakase's methods, design and rules (`tools/own-guide.md`). The request tells the agent to keep to it, so you
only say what you want; **Read** shows the guide. By hand it works too. What was made is listed below that:

- a **theme** gets checked for all its colours and goes to Themes with **Add**
- a **widget** goes onto the bar with **Add**; its place: Settings > Bar
- a **tool** is a script: **Run** tries it, **Shortcut** leads to Settings > Keybindings, where it is under *My tools*
- a **shortcut** ("Win+G opens Steam", "which keys are free?") is only a proposal: you see the old and the new keys and press **Apply**. Refused are
  keys that are taken (with free ones to choose from), that Windows or typing need, and changes that leave no key for the terminal, Settings and
  the like. When GlazeWM does not take the new config, the old one is put back
- a **window rule** ("Spotify on workspace 5", "the calculator floats") is a proposal, too. It counts for windows opened after that; one you
  move by hand stays where you put it

For these two, **Take out** brings back what was there before.

It is code that runs on your PC with your rights, so add only what you trust. Updates and the uninstaller leave the folder alone, and
**Take out** removes something from the desktop, not from the folder. From a terminal: `MadomakaseHelper.exe --own check`.

### Docker Sandbox
[Docker Sandbox](https://docs.docker.com/ai/sandboxes/) runs a coding agent in a small virtual machine of its own. **Settings > Docker Sandbox** shows
what it needs, step by step (the program, a Windows feature with admin rights and a restart, your Docker account), and has the **profiles**:

| | |
|---|---|
| Folder | the agent can change it, works on a copy (Git), can only read it, or gets none; further folders, `:ro` at the end for only reading |
| Internet | what Docker Sandbox allows in general, everything, or nothing; hosts that are allowed or blocked on top; the home network stays out of reach unless you allow it |
| System | memory and processor cores at most; remove the sandbox when the agent ends |

*Normal*, *Read only* and *Strict* are there from the start. A sandbox gets its rights when it is made, so Madomakase makes one for each profile and
folder, and a new one after a profile was changed. The old ones are listed on the page, with a button that removes them. Your other sandboxes are left alone.
The AI service an agent works with needs the internet, so with *Nothing* only `shell` is of use. When the agent can only read your folder, it writes in
`~\madomakase-sandboxes`.

### Secure answers
**Settings > AI > Answer in a sandbox**: Claude Code or Codex then answers your questions in the AI popup from a small virtual machine, made with
[Docker Sandbox](https://docs.docker.com/ai/sandboxes/). It sees nothing of your PC but the question, the conversation and a screenshot you ask about. The row *Set up* shows
what is missing, with one button at a time: the program, a part of Windows (admin rights and a restart), your free Docker account, Docker's rule for the internet, and the
sign-in to your AI account. The popup then says **Answer here (secure)**, and so does each answer. Making the sandbox loads some hundred MB the first time.

| | |
|---|---|
| Internet | *Only the AI*: nothing but the service that answers (it can still search the web on its side). *Usual*: what Docker Sandbox allows in general. *Everything*. For the last two: addresses that are blocked, and the home network stays out of reach unless you allow it; for *Usual* also addresses on top |
| Folder | none, or one of yours, where it can *only read*; *save copies*: corrected and new files go to the folder `Corrected` inside it, and yours cannot be changed; or *change files* themselves, with no way back |
| Commands | off, or on: for Word, Excel, PowerPoint and PDF files, and for anything else that a command does better, such as sums or converting files |
| System | memory and processor cores at most |

- When something is missing, there is **no answer**, never one from outside the sandbox. **Set up** in the popup leads to the settings.
- Put files into the folder, ask in the popup ("correct the spelling in all files"), and find the result there: **Folder** at the top of the popup opens it. Text files of any kind work at once; for Word (`.docx`), Excel (`.xlsx`), PowerPoint (`.pptx`) and PDF files switch on *Let it run commands*. The old `.doc` and `.xls` are not among them, and a corrected PDF is written anew, so look at its layout.
- It cannot be given a folder to write to where programs, their settings or scripts that start by themselves are (Windows, Program Files, AppData, the PowerShell profile, hidden folders).
- Commands run behind a second lock inside the sandbox (bubblewrap, through Claude Code): without internet and admin rights, and they write only in that folder. Docker lets every sandbox open pages in your browser and use your SSH keys; this lock keeps commands away from both. For it and for the documents some packages are loaded once, from Debian and PyPI.
- Look at files from it as at files from anybody else before you open a program or a script among them.
- Apart from that it can only read and search, as without the sandbox: no services connected with your AI account. Your GitHub sign-in in Docker Sandbox is kept out of it, too.
- The sandbox stops about a minute after an answer and needs two to three seconds to start again. Docker's own background program stays (about 200 MB).
- Other settings make another sandbox, and the one from before is removed; so it is when you switch this off or uninstall. Your own sandboxes and the rules for all of them are left alone.
- Ollama answers as before: it is only a model on your PC and opens nothing. Gemini CLI cannot answer in a sandbox and opens in a terminal then. Tools in a terminal run as before.
- *Only the AI* needs Docker's rule *Balanced* or *Locked down*. Docker decides by the name of the address, and says itself that there are ways around that; see `sbx policy --help`.

### Feedback
**Settings > Feedback** is for problems, ideas and questions. It opens GitHub's page for a new issue in your browser with everything filled in; nothing is
sent before you press *Create* there, with your own GitHub account. For a problem it adds the report of Settings > Health and the errors of the last 30 days, which you see
beforehand and can leave out.

**When something crashes or does not work**, Madomakase writes down what failed, on your PC only (see
[Privacy and security](#privacy-and-security)). Then, in Settings > Feedback:

1. Write what happened, as well as you can, and look at what goes along.
2. **Find the cause** opens your coding agent (Claude Code, Codex, Gemini CLI or Docker Sandbox, with your own account) in a terminal. It gets what
   the page shows and a copy of Madomakase's files, in `%USERPROFILE%\madomakase-own\problems`, and looks for the cause there. Your desktop is not changed.
3. It writes a report with a possible fix, and asks whether to open it on GitHub; the page has the same button. You read it and press
   *Create* there. Without an agent, **Open on GitHub** takes what the page shows.

### Screenshots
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

### Terminal
**Settings > Terminal** chooses what **Win+Enter** opens: **Windows Terminal** or [Alacritty](https://alacritty.org), a small, fast
terminal without tabs. A button installs it (winget, `Alacritty.Alacritty`). The chosen one also opens for Linux and PowerShell in
the bar's Terminal widget, SSH in Remote PCs, and AI agents. Both follow the theme's colours and the font of Settings > Themes, and
the page sets the rest for both at once: text size, space around the text, opacity, window bar, cursor, scrolling back, copying, and what they
start with. It is kept in Windows Terminal's settings and translated for Alacritty, also when you change it in Windows Terminal itself: then
it counts for the next Alacritty window. Alacritty has no tabs, no scroll bar and no blur, three shapes of cursor, and cannot start Azure Cloud Shell.

A shortcut of your own can start a program in the chosen one: `shell-exec %LOCALAPPDATA%\MadomakaseHelper\MadomakaseHelper.exe --terminal wsl.exe -d Ubuntu`.

**Ctrl+Space** arrives in both, for tmux, Emacs and PowerShell's suggestions. **Ctrl+Shift+C**, **V** and **X** copy, paste and cut in both. Cut works on the line you are typing in PowerShell, on what is marked with
Shift+arrows, Home or End. Text marked with the mouse is only copied. Linux programs get Ctrl+X, which some use for something else (nano: exit).

With **Window bar: Nothing** the coloured border of the focused window stays, in Alacritty too.

Alacritty's opacity is set on its window by MadomakaseHelper, text included, because its own needs a graphics driver that allows it (NVIDIA's does not). Without the focus it fades further, like every other window ([See-through windows](#see-through-windows)): 90% here and 90% there make 81%.

Windows Terminal is set in its own `settings.json`. For Alacritty, Madomakase writes two files of its own (colours and options), and
your `%APPDATA%\alacritty\alacritty.toml` gets one line that imports them. Everything else in it is yours, and wins. A file that was
there before is kept as `alacritty.toml.before-madomakase`.

### Sign-in screen
**Settings > Wallpaper** puts a picture on Windows' sign-in screen: **Use this wallpaper**, **Sign-in screen** on a preview, or `mado wallpaper sign-in`.
Windows shows the picture of the lock screen there, so it is on both. It is Windows' own setting, for your account only and without admin rights.
The picture from before is kept, or that Windows Spotlight chose it: **The one from before** brings it back, and so does the uninstaller.
Right after the PC starts Windows shows the picture of whoever signed in last.

### PowerShell profile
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

### Privacy and security
Madomakase has no telemetry and no account. What it sends over the internet: the daily question to GitHub for a newer version
(above), downloads you start (setup, updates, the offline setup, wallpapers, fonts, programs you install with a button, through winget, and WinUtil from GitHub each time you open it), the network tools when you use them (the speed test and "public
address" ask Cloudflare, whois asks the whois servers), your questions to the AI service you choose, with the clipboard's text or the screenshot when you ask about those, the server of a calendar you connect, when you open the calendar, and the web page of a chat or
mail service when you pick it under **Share** in a screenshot (you paste the picture there yourself). The programs it
installs (YASB, Flow Launcher and others) have their own rules. A new installation switches off that Flow Launcher looks for updates of its plugins
every five hours: type `pm update` in it when you want that. An update leaves the switch as you have it (Flow Launcher's settings > General).
At each start it still fetches the public list of plugins (from jsDelivr or GitHub); it has no switch for that.

**Errors** of Madomakase's programs are written to `errors.log` in `%LOCALAPPDATA%\MadomakaseHelper`: the time, the version, which part it was, the kind of
error and the names of Madomakase's own functions. Texts in quotes, folders and files, addresses, and the names of you and the PC are
taken out before that; when nothing fails, nothing is written. Entries go after 30 days, and the file is never larger than 64 KB. Settings >
Feedback also looks up what the bar, GlazeWM and Windows noted about crashes, and takes only the kind of error and the place from there.
None of it leaves the PC unless you send it: to your coding agent, whose AI service then gets it, or to GitHub.

**No logging at all:** Settings > Feedback > *Logging*, or the same switch in the quick start guide. Then no program of Madomakase writes a log,
the setup neither, what was written is deleted, and Settings no longer looks at what others noted about crashes. A more detailed log, with the titles of windows, is
only written when somebody starts the helper with `--log`, and not when logging is off. YASB, GlazeWM and Windows keep logs of their
own on the PC, which Madomakase does not control.

On your PC, in `%LOCALAPPDATA%\MadomakaseHelper`, readable by you and administrators: your settings, the AI popup's conversation
(`ai-answer.json`; **Ctrl+L** only hides it, **Ctrl+N** starts a new one), the earlier ones with the screenshots you asked about (`ai-history`; the newest 200, delete them one by one
in the popup or all in Settings > AI, where keeping them can be switched off), the address book of the Remote widget, the contacts of the Messages widget (names and numbers, `messages-book.json`), your reminders (`reminders.json`) and the events of your calendars
(`calendar.json`). The only passwords kept are those of [calendars](#your-calendar-on-the-bar) you connect, and secret .ics addresses: in Windows Credential Manager,
where Windows encrypts them for your account, never in a file. They go only to that calendar's server, over https. Removing the calendar deletes them, and so does uninstalling with its settings.
The Messages widget reads new messages from Windows' notifications and writes them nowhere. A text you type there goes to the program in a link; the file it takes to get to the helper is deleted at once.
Conversations that you go on with in a terminal stay in *Documents > AI conversations* until you delete them.
For answers in the AI popup, Claude Code can search the web, and gets no tools that run commands or change files (only in a sandbox, when you switched that on, with files in a folder you chose), and Codex runs in its read-only
sandbox. Gemini CLI follows its own settings. A question that you gave to the reminders goes online by itself at the time you set, to the tool that answers in the popup, with that time and the time you wrote it down. Claude Code can
then only search the web and read pages, no files, and Codex runs no commands. Question and last answer are in `reminders.json`, and the last answer in the popup's history. With [secure answers](#secure-answers) Claude Code and Codex do not run on your PC at all. Docker's program for
that has its own account and sends its own usage data to Docker; `sbx settings set telemetry.disabled true` and `sbx daemon restart` switch that off.

**Questions for admin rights** (UAC): Windows leaves them behind other windows, blinking on the taskbar, when the program that asks has no window in front. Madomakase brings such a question to
the front, once, not while you type and not over a game. The answer stays yours, and Windows' own settings for it are not changed. Off: Settings > Windows > *Questions for admin rights to the front*.

**One thing to know about GlazeWM:** other programs control it over a port on your own PC (127.0.0.1:6123), and it does not
check who asks. A web page could use that to start programs, once you allow it access to **other apps and services on this
device**. So the setup has Windows block that port for the web browsers on your PC (`tools/Set-PortGuard.ps1`, one filter per
browser, with admin rights). This does not depend on GlazeWM's version, so its updates do not undo it. For a browser you
install later, **Settings > Health** shows a **Block** button, and the next setup or update does it too. Not covered: browsers
from the Microsoft Store or Scoop, whose folder changes with each version, and web pages shown inside other programs. There,
choose **Block** when a website asks for that access. Uninstalling removes the filters.

### Several users on one PC

GlazeWM can only run once per PC, not once per user. When users are switched without signing out (Start > your picture >
another user), Madomakase hands the desktop over: the user who is no longer at the screen gives way, their programs keep
running, and when they come back their desktop starts again with the windows on their workspaces. Both users need the
same version of Madomakase (0.7.1 or later). With an earlier one, or with GlazeWM without Madomakase, a notice says that it
is still running for the other user, and Madomakase starts as soon as that user has signed out.

### Quick start guide
After a new installation a guide opens at every sign-in: the idea, the most important shortcuts, a few first choices (layout,
focus follows mouse, taskbar, see-through windows, theme), the other features with a switch for each widget of the bar, the
programs some of them need with a button that installs them, small things to try that tick themselves off, buttons to the
settings and to Flow Launcher's, links. Tick **I am ready** in it and it stays away. **Settings > Quick start** opens it again
and switches "Show at every sign-in" on or off. It shows the shortcuts as they are set in your `config.yaml`, in English or
German as Windows is set.

After an update it opens once on **What's new**, with the notes of that release. **Win+?** shows all shortcuts on one
screen; Ctrl+P there, or **Shortcuts to print** in the guide, opens them as a page to print or save as PDF.

## Keybindings

Win+K shows and edits them all.

| Keys | Action |
|---|---|
| Win+Space | launcher (Flow Launcher, or Quick Launch if chosen in Settings > Bar) |
| Win+Enter | terminal |
| Win+Shift+Enter | choose one: PowerShell, a Linux distribution or another profile; Ctrl+Shift+Enter in the list opens it as administrator |
| Win+Shift+B | browser (the Windows default) / Win+Shift+Alt+B private window |
| Win+Shift+F / N / M | File Explorer / Notepad / Spotify |
| Win+Q, Win+W | close window |
| Win + left mouse button | hold both to drag a window from anywhere in it, the same as by its title bar; a tiled one goes where you drop it. Off: Settings > Windows |
| Win + right mouse button | hold both and drag to make a window larger or smaller, by the side or corner nearest to the mouse. Tiled: the others make room at once. Scrolling: the two in view share the width, and each window keeps its part until it closes |
| Win+T | toggle floating |
| Win+Shift+T | tiling on / off for the whole workspace (its windows float) |
| Win+Alt+T | tiling on / off everywhere (windows float, Win+arrows snap like on Windows; maximise and Snap stop below the bar) |
| Win+F | one window large, inside the gaps and below the bar, and back; in the Scrolling layout the neighbours still show at the edges |
| Win+Alt+F | fullscreen, over the bar |
| Win+M | minimise |
| Win+O | see-through on / off for the focused window (without focus it lets the wallpaper show through, or stays solid) |
| Win+Alt+O | the same for every window of the workspace |
| Win+J | toggle the tiling direction (where the next window goes) |
| Win+Shift+L | next tiling layout of this workspace (see [Layouts](#layouts)) |
| Win+L | locks the PC, as Windows has it |
| Win+Esc | power menu: lock, sign off, sleep, hibernate, restart, shut down |
| Win+? | all shortcuts on one screen; type to filter, Ctrl+P to print (Win+Shift and the key with the ? on it) |
| Win+Ctrl+T | Windows' taskbar hidden / shown |
| Touchpad: three-finger swipe left / right / up / down | focus the window to the right / left / below / above |
| Touchpad: four-finger swipe left / right | next / previous workspace, 1 to 10, empty ones too; stops at both ends |
| Win+Alt+R | resize mode: arrows / HJKL, Enter or Esc to leave |
| Win+Arrows / Win+Shift+Arrows | focus / move window |
| Win+- / Win++ (Shift: height) | narrower / wider |
| Win+Alt+Arrows | move the workspace to the monitor in that direction |
| Win+Alt+G | put a floating window back into the tiling |
| Win+Alt+Tab | cycle focus between tiled and floating windows |
| Win+1..0 | workspace 1-10 of the monitor under the mouse |
| Win+Shift+1..0 | move window to workspace and follow it |
| Win+Shift+Alt+1..0 | send window to workspace, stay |
| Win+Tab / Win+Shift+Tab | next / previous open workspace on the monitor under the mouse |
| Win+Ctrl+Tab | last used workspace |
| Win+Ctrl+Left / Right | previous / next workspace on the monitor under the mouse (also empty ones) |
| Ctrl+Alt+Tab (Shift) | next / previous monitor |
| Win+Ctrl+Shift+Space | theme picker |
| Win+Ctrl+Space | next wallpaper |
| Win+A | the AI popup (instead of Windows' Quick Settings) |
| Win+N | the [notifications](#notifications) on the bar (instead of Windows' own) |
| Win+Ctrl+C | other PCs: AnyDesk, TeamViewer, RustDesk, RDP, Moonlight, SSH |
| Win+Shift+R | reminders and to-dos (the Reminders widget has to be on) |
| Win+Ctrl+R | record the screen: Windows' own recorder, which Windows has on Win+Shift+R |
| Print / Win+Shift+S | a [screenshot](#screenshots) (instead of Windows' Snipping Tool) |
| Win+Alt+Space | Settings; Win+Ctrl+A sound panel, Win+Ctrl+W network panel, Win+K keybindings |
| Win+Ctrl+Shift+R / P / O / E | reload config / pause / redraw / quit GlazeWM |

**Workspaces per monitor:** every monitor has its own workspaces 1-10, for any number of monitors
up to six, and also when monitors are plugged in or removed while running (a laptop on a dock, a screen switched on
later). Switching (Win+1..0, Win+Tab, Win+Ctrl+arrows) acts on the monitor under the mouse, also when it shows an
empty workspace with nothing to focus; moving a window (Win+Shift+N) uses the monitor that window is on, and new
windows open on the monitor under the mouse. GlazeWM itself only knows one global list, so the config names them in
blocks of ten (1-10, 11-20, ... 51-60, labelled 1-10) without binding them to a monitor number, since those shift
when monitors come and go. MadomakaseHelper keeps them apart with three rules:
- every physical monitor owns one block, remembered by its device path in `%LOCALAPPDATA%\MadomakaseHelper\monitors.json`
  (the first time left to right); a monitor that comes back gets its block back;
- a monitor only holds workspaces of its own block: a workspace of another block on it (after an unplug, on a new
  monitor, or moved across with Win+Alt+arrows) is folded in, its windows go to the same number of this monitor's
  block where they are, and the foreign workspace closes, so no number exists twice and every window stays reachable;
- unplugged: its windows end up on the remaining monitor under that monitor's numbers; plugged in: the new monitor
  shows its own workspace 1, empty, and no window moves there by itself.

This runs after every monitor change (once it has settled, about 1.5 s), when GlazeWM restarts, and every 10 s as a
safety net, never while a fullscreen game is in front. YASB places its bars again by itself when monitors change.

GlazeWM tiles by splitting in the current tiling direction (Win+J toggles it, beside or below); it has no window
stacks and no per-workspace layouts.

### Windows' taskbar and the bar's position

**Settings > Windows > Taskbar** sets Windows' own taskbar to auto-hide (the default), hidden altogether or always shown;
Win+Ctrl+T switches between hidden and shown. **Settings > Bar > Position** puts the bar at the top or the bottom of every
monitor; at the bottom, hide the taskbar, else it covers the bar when it shows. If MadomakaseHelper is ended by force while
the taskbar is hidden, it stays hidden until the helper runs again or Explorer is restarted.

### Touchpad swipes

On laptops with a precision touchpad (nearly all since Windows 10), three fingers focus another window and four
fingers switch workspaces. Both work like natural scrolling: windows and workspaces move with your fingers, so a swipe to
the left brings the next window or workspace. Windows' own three- and four-finger swipes
are switched off for that; if both react at first, sign out and in once. **Settings > Windows > Touchpad swipes** turns it
off and gives Windows its swipes back. If swipes do nothing, start MadomakaseHelper with
`--log` and look at the `touchpad:` lines in `%TEMP%\MadomakaseHelper.log`.

### See-through windows
Windows without the focus let the wallpaper show through a little (**Settings > Windows > Opacity**). **Win+O** keeps the
focused window solid, or lets it fade again; **Win+Alt+O** does that for the whole workspace. A notice in the top right
corner says which it is now. **Settings > Windows** lists the open windows, **Settings > Workspaces** the workspaces. What is
set for a window counts before its workspace, and is forgotten when the window closes.

Games in "borderless windowed" mode stay solid by themselves: windows that fill the screen or have no frame. If one fades
anyway, press Win+O in it. GlazeWM's own transparency is off, it only knows one switch for all windows; MadomakaseHelper does
it instead.

### Layouts
GlazeWM itself only places windows beside or below each other. MadomakaseHelper arranges them into **Columns**, **Rows**,
**Main + stack right**, **Main + row below**, **Spiral** or **Scrolling**: Win+Shift+L goes through them on the workspace you are on (it is
remembered), **Settings > Workspaces > Default layout** sets one for every workspace. With "GlazeWM's own" (the default)
nothing is arranged until you press Win+Shift+L. With the main and spiral layouts, windows are put back in order whenever one
opens or closes. Win+Shift+L shows the name of the layout in the top right corner of the screen for a moment.
Programs that refuse to get smaller than a certain size (Steam: 1010 x 600) get the room from their neighbours, in every
layout; what cannot fit stays on its monitor and overlaps.
Switching the layout makes all tiles even again; sizes set by hand (Win+Plus, Win+Minus, Win + right mouse button) stay as long as the layout does.

While windows open, close or change layout, the monitor shows the old picture for a moment and fades to the finished
result, instead of every step in between (**Settings > Windows > Smooth changes**, on by default; not in games).

**Scrolling** works like niri, or Hyprland's scrolling layout. The installer can make it the default of every workspace
("Window scrolling mode (niri)", off by default). Two windows side by side, and with three or more a small piece of the neighbours at
the edges of the screen (at the first and last window only on the side where there are more). Click a piece and that
window gets the focus and scrolls into view; only touching it with the mouse does nothing, even with focus follows mouse.
Win+F switches between two windows and one. Every monitor scrolls by itself, and no window reaches over to the next one:
the windows out of view wait outside the screen, and the pieces are live pictures of them. For GlazeWM the windows stay tiled
side by side, so all its shortcuts work as ever.

**Win+L locks the PC**, as Windows has it. Up to 0.8.7 it switched the layouts. For that Windows had to be forbidden to lock at all, also
with the lid closed or by the screen saver; an update gives it back and asks for admin rights once. If you declined, **Settings > Health** says so and has a
button for it (`tools/Set-LockKey.ps1`). Over Remote Desktop, Win+L locks the PC you sit at and never gets to the other one; Win+Shift+L is an ordinary shortcut.
Whether closing the lid locks a laptop is up to Windows: Settings > Accounts > Sign-in options > "If you've been away" has to say "Every time" (or "When PC wakes up from sleep").

**Mouse pointer gone after Remote Desktop:** Windows hides the pointer while you use touch or a pen, and can get stuck
like that when you sign in at the PC again after a Remote Desktop connection. The installer therefore sets
`EnableCursorSuppression` to 0 (under `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System`, for all users of
the PC; an option in the window). The pointer then also stays visible with touch.

## Themes

All of Omarchy's themes, including the newer ones, plus six by HANCORE-linux (Batou, BlackTurq, Dos Moos, Greek Noir,
Kanso, Mechanoonna): Anduril Bluechip, Batou, BlackTurq, Catppuccin, Catppuccin Latte, Dos Moos, Ethereal, Everforest,
Flexoki Light, Greek Noir, Gruvbox, Hackerman, Jade Horse, Kanagawa, Kanso, Last Horizon, Lumon, Lupine, Matte Black,
Mechanoonna, Miasma, Nord, Osaka Jade, Retro 82, Ristretto, Rose Pine, Solitude, Starship (the default), Tokyo Night,
Vantablack, White.

**Win+Ctrl+Shift+Space** opens the picker: type to filter, arrows + Enter (or click) to apply, Esc to close.
From a terminal: `Set-MadomakaseTheme.ps1 -Theme tokyo-night` (`-List`, `-NextBackground`, `-Reapply`), in
`%LOCALAPPDATA%\MadomakaseTheme`. A theme applies to:

| What | How | When |
|---|---|---|
| GlazeWM window borders | the `# madomakase:border_*` colours in `config.yaml` | instantly (GlazeWM reloads) |
| bar | YASB theme `themes\madomakase.qml` | instantly |
| Madomakase Settings, theme picker | `%LOCALAPPDATA%\MadomakaseTheme\palette.json` | instantly |
| Windows Terminal | a `Madomakase` colour scheme set as default | instantly |
| Alacritty | colours of its own, imported by your `alacritty.toml` | instantly |
| Flow Launcher | generated `Madomakase.xaml` theme | instantly (Flow restarts) |
| wallpaper | the theme's Omarchy backgrounds (newer themes: from omarchy-themes-backgrounds; WebP stored as JPEG), downloaded on first use to `Pictures\Wallpapers\<theme>`; a theme without any: a plain background colour | instantly |
| Windows light / dark mode | light themes switch Windows (and apps that follow it) to light mode | instantly |
| Windows accent colour | the theme's accent in Windows' eight accent shades (Start, taskbar highlights, focus colour, title bars if switched on there); automatic accent from the wallpaper goes off | instantly |
| Chrome, Brave, Brave Origin, Chromium, Helium | `BrowserThemeColor` policy, like Omarchy on Linux | instantly |
| Firefox, LibreWolf (also Zen, Floorp, Waterfox) | `userChrome.css` / `userContent.css` in every profile | next browser start |

Notes:

- **Web browsers** follow the theme by default; **Settings > Themes > Theme web browsers** switches it off (the
  colour and the Firefox stylesheets are removed again) and on. Chromium-based browsers read the colour from a
  per-user policy, and Windows lets only administrators write policy keys, on purpose: policies can also
  force-install extensions, set a proxy or switch off Safe Browsing. So the first time it is needed (installer or
  the switch) one UAC prompt lets your account set values in just these keys (no subkeys, no permission changes;
  `tools/Grant-BrowserPolicyAccess.ps1`). A program running as you could then also set other value policies there;
  that is the trade-off. With browser theming off in the installer, keys an earlier run opened up are made admin-only
  again (`Grant-BrowserPolicyAccess.ps1 -Sid <your SID> -Revoke`, as admin). Like any policy, the colour makes the
  browser show "Managed by your organisation" and locks its own theme setting while set.
- **Firefox / LibreWolf**: the theme is a stylesheet imported into your `userChrome.css` (your own rules there are
  kept); `user.js` gets `toolkit.legacyUserProfileCustomizations.stylesheets = true` so Firefox loads it.
- **Font**: Settings > Themes > Font changes the bar, Madomakase's windows, Windows Terminal and Flow Launcher at once. There are 16
  [Nerd Fonts](https://www.nerdfonts.com) to choose from, and any other that is on your PC. One that is missing is fetched from
  the Nerd Fonts releases on GitHub, checked against GitHub's checksum and installed for your account only, without admin
  rights. The icons on the bar stay JetBrainsMono's, so that they keep their size.
- New Omarchy themes: run `tools/Update-ThemeList.ps1` (PowerShell 7 and git) to regenerate `themes/themes.json`. It reads
  Omarchy's release branch, then `dev`, then the next version, so newer themes such as Solitude and Starship are
  included, and takes their wallpapers from omarchy-themes-backgrounds where Omarchy itself has none.

## Files

```
install.ps1 / install.cmd        installer
uninstall.ps1 / uninstall.cmd    uninstaller (also in Windows' Installed apps)
setup/                          what both use: the window, the steps, the one step with admin rights (Admin.ps1), the way
                                back to a version from before (Rollback.ps1)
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
setup/Rename.ps1                 moves an installation from when the project had another name
setup/history/                   earlier versions of those files, to tell your changes in installations from before 0.5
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
tools/TilingKeys.cs              helper: with tiling off, Win+arrows go to Windows (Snap)
tools/Fullscreen.cs              helper: is a fullscreen game in front (then the helper leaves the desktop alone)
tools/Layouts.cs                 helper: tiling layouts (Win+Shift+L); names in LayoutNames.cs
tools/Scroller.cs                helper: places the windows of the Scrolling layout
tools/ScrollingGlaze.cs          helper: GlazeWM's side of it
tools/Touchpad.cs                helper: three- and four-finger swipes on laptops (Settings > Windows)
tools/Taskbar.cs                 helper: Windows' taskbar auto-hide / hidden / shown (Win+Ctrl+T)
tools/LayoutToast.cs             helper: the layout's name on the screen after Win+Shift+L
tools/Cover.cs                   helper: keeps the old picture in front while windows are put in place (smooth changes)
tools/Caffeine.cs                helper: keeps the PC awake for a while (--caffeine)
tools/Wake.cs                    helper: after sleep or hibernation the bar draws itself anew
tools/Corners.cs                 the radius of window corners, and how thick the borders are (shared)
tools/Frames.cs                  helper: window borders thicker than Windows' one pixel, drawn around the window
tools/OnTop.cs                   helper: keeps floating windows above the tiled ones
tools/SeeThrough.cs, Fader.cs    which windows are see-through without the focus, and the helper's part that does it
tools/GitHubRelease.cs, Updates.cs  the newest release, the daily check, fetching it (shared)
tools/LocalSend.cs               helper: the bar's LocalSend widget (--localsend)
tools/Remote.cs                  helper: the bar's Remote widget: AnyDesk, TeamViewer, RustDesk, RDP, Moonlight, SSH (--remote)
tools/Messages.cs                helper: the bar's Messages widget: contacts, opening a chat (--messages)
tools/Messengers.cs              WhatsApp, Signal and Telegram: installed or not, their links (shared)
tools/Remind.cs                  helper: the bar's Reminders widget and mado remind: the list, the times, the sound (--remind)
tools/Shells.cs                  helper: the bar's Terminal widget: WSL distributions, Windows Terminal's profiles (--shells), Win+Shift+Enter
tools/Shot.cs                    helper: screenshots (--screenshot)
tools/ShotShare.cs               helper: what a screenshot can be opened with, saved to and shared with
tools/Notices.cs                 who shows notifications: Windows, Madomakase or nobody (shared)
tools/NoticesPage.cs             Settings > Notifications
tools/Keybinds.cs                the shortcuts in GlazeWM's config: read, written, and what they can do (shared)
tools/Shortcuts.cs               proposals for shortcuts: checked, applied, taken back (shared)
tools/WindowRules.cs             where a program's windows open, and whether they tile (shared)
tools/Own.cs                     what users make themselves: check, add, take out (--own; shared)
tools/OwnPage.cs                 Settings > Make your own
tools/own-guide.md               the guide for the coding agent, copied to madomakase-own as AGENTS.md
tools/Set-ShellProfile.ps1       PowerShell 7 with Chris Titus Tech's profile and zoxide (-Restore undoes it)
tools/Terminals.cs               Windows Terminal or Alacritty: which one opens, and how they look (--terminal, shared)
tools/TerminalPage.cs            Settings > Terminal
tools/Sandbox.cs                 Docker Sandbox: the profiles, and the sandbox made from one (shared)
tools/SandboxPage.cs             Settings > Docker Sandbox
tools/AiSandbox.cs               secure answers in the AI popup: the rules, the sandbox, what is still missing (shared)
tools/AiSecure.cs                Settings > AI > Secure answers
tools/SoftwarePage.cs            Settings > Software and Tools: UniGetUI, and WinUtil loaded, checked and started
tools/WindowsUpdates.cs          Settings > Windows Update: the three profiles, and which one is in use
tools/Set-WindowsUpdate.ps1      admin step that sets one of them, after Chris Titus Tech's WinUtil (-Restore undoes it)
tools/Set-SandboxFeature.ps1     admin step that switches on Windows Hypervisor Platform, which Docker Sandbox needs (-Restore undoes it)
tools/FeedbackPage.cs            Settings > Feedback
tools/ErrorLog.cs                errors.log: errors written down on this PC, without what is private (shared)
tools/Problem.cs                 a folder in which the user's coding agent looks for a problem, and its report for GitHub (--problem, shared)
tools/problem-guide.md           the guide for that agent, copied to the folder as AGENTS.md
tools/Calendar.cs                calendars from CalDAV servers and .ics addresses, read only (--calendar, shared)
tools/Ics.cs                     reads events, also repeating ones, out of iCalendar texts (shared)
tools/CalendarPage.cs            Settings > Calendar
tools/TerminalFont.cs            gives Windows Terminal a new font once it can see it (shared)
tools/Fonts.cs                   the font of everything, and fetching another one (Settings > Themes; shared)
tools/NetTools.cs                helper: the bar's network tools (--nettools)
tools/AiHistory.cs               the AI popup's earlier conversations
tools/Ai.cs, AiModels.cs, AiLaunch.cs  the AI services, their models, Settings > AI, and the helper's part that opens them (--ai)
tools/Welcome.cs, WelcomeStart.cs  the quick start guide (MadomakaseSettings --welcome), and the helper's part that opens it
tools/Cheatsheet.cs              all shortcuts on one screen (Win+?, MadomakaseSettings --keys) and to print
tools/PowerActions.cs            the power menu's actions (Win+Esc)
tools/Set-LockKey.ps1            admin step that gives Win+L back to Windows (0.8.7 and older had taken it)
tools/BarState.cs                helper: tells the bar which workspaces do not tile
tools/Mic.cs                     helper: all microphones off / on for the bar (--mic)
tools/NightLight.cs              helper: Windows' Night Light on / off and strength for the bar (--night-light)
tools/MouseRules.cs              helper: focus follows mouse and mouse follows focus, except where tiling is off
tools/Vpn.cs                     helper: WireGuard tunnels for the bar (--vpn)
tools/Extras.cs                  the programs some features need (AI agents, LocalSend ...), and installing them with winget
tools/Health.cs                  Settings > Health: is everything there and running, and the buttons that put it right
tools/Test-Project.ps1           checks the project before a commit or a release: builds, lists, translations, security rules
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
tools/Launcher.cs                helper: Win+Space opens the launcher chosen in Settings (--launcher)
tools/MadomakaseHelper.exe.config   helper: runtime settings (no background garbage collector thread)
tools/MadomakaseSettings.cs      settings menu and the sound / network panels (Win+Alt+Space)
tools/Mado.cs                    the command mado: its commands and the help
tools/MadoSettings.cs            its settings: reads and uses the pages of Settings without showing them
tools/FlowPlugin.cs              the plugin for Flow Launcher: finds and lists the pages of Settings
tools/VirtToggle.cs              hypervisor off for games / on for WSL2 and Docker (Settings > Software and Tools)
tools/SystemApis.cs              volume, audio devices, Wi-Fi and network status (shared)
tools/Json.cs                    JSON reading / writing, paths of the config files (shared)
tools/Open-DefaultBrowser.ps1    browser hotkeys: starts the browser currently set as default in Windows
```

## Uninstall

*Windows Settings > Apps > Installed apps > Madomakase > Uninstall*, or `uninstall.cmd` in a clone, or

```powershell
irm https://raw.githubusercontent.com/badger2k/madomakase/main/uninstall.ps1 | iex
```

A window asks what to remove. Ticked is what came with Madomakase; a program that was there before it is not ticked and says so. Windows asks for admin rights once.

**Windows goes back to how it was before the first installation**

- Taskbar, wallpaper, picture of the sign-in screen, accent colour, light or dark mode, Win+L, Win+Q, Win+K, Win+O, Win+N, focus follows mouse, animations, mouse pointer, touchpad swipes, notifications and browser colours.
- Windows Update and drivers, and the virtualization switch (Settings > Software and Tools > Virtualization), if you changed them in Settings.
- The wallpapers that the offline setup put in `%LOCALAPPDATA%\madomakase-pictures` are deleted.
- Windows Terminal: colours, font, size, spacing, opacity, window bar and keys. Your profiles and everything else you changed there stay.
- Windows that are open get their corners and borders back, are solid again and come back onto the screen.
- A slide show or Windows spotlight comes back as its last picture; Windows Settings > Personalisation switches it on again.

**Your own configuration from before comes back:** GlazeWM's and YASB's, and the options of Flow Launcher if it stays.

**Deleted:** GlazeWM, YASB, Flow Launcher with its data, Zebar, PowerShell 7 and the JetBrainsMono font, where they came with Madomakase; settings, themes, the themes' wallpapers, fonts loaded in Settings, the plugin in Flow Launcher, passwords of calendars, sandboxes for
secure answers, scheduled tasks, the block for GlazeWM's port, registry entries, earlier versions, the command `mado` and its entry in `Path`, and temporary files. Your settings are backed up to `~\.madomakase-backup\<timestamp>\` first.

**PowerShell profile** (Chris Titus Tech): the one you had before comes back, and Windows Terminal's default. zoxide, oh-my-posh and
Terminal-Icons stay installed. A profile that Madomakase did not set up is not touched.

**These stay:** Windows Terminal; programs you installed from Settings (AI agents, LocalSend, UniGetUI, Docker Sandbox and others); your own pictures, screenshots and saved AI conversations; `madomakase-own` and `madomakase-sandboxes` with what you made; the
backups in `~\.madomakase-backup`. Night Light and the microphones stay as they are now: when all microphones are off, the uninstaller says so.

Madomakase keeps this record since version 0.8.7. An installation from before that uses its oldest backup instead. What is not known there gets Windows' or the program's default; PowerShell 7 and the font are then not ticked, and Flow Launcher's data stays.

Without the window: `-Quiet` removes what the window would have ticked; `-KeepManager` (GlazeWM), `-KeepYasb`, `-KeepFlowLauncher`, `-KeepShellProfile`,
`-KeepWindowsSettings` and `-KeepFiles` leave parts out.

## Credits and Support

Madomakase mostly brings other people's work together. Thank you to everyone who writes, translates, tests and supports
these projects, and to the communities around them. Madomakase is an independent project and not affiliated with any of
them.

**If you like and use this software, please consider supporting the people who make it.** Where a project does not take
donations, a star, a good bug report, a translation or a pull request helps too.

| Project | What it does here | By | Support |
|---|---|---|---|
| [GlazeWM](https://github.com/glzr-io/glazewm) | the tiling window manager everything is built on | [glzr.io](https://github.com/glzr-io), Lars Berger and contributors | star, contribute |
| [YASB](https://github.com/amnweb/yasb) | the bar, its widgets and Quick Launch | [amnweb](https://github.com/amnweb) and contributors | [GitHub Sponsors](https://github.com/sponsors/amnweb), [Ko-fi](https://ko-fi.com/amnweb) |
| [Flow Launcher](https://github.com/Flow-Launcher/Flow.Launcher) | the launcher | the Flow Launcher team, contributors and plugin authors | [GitHub Sponsors](https://github.com/sponsors/Flow-Launcher), [Open Collective](https://opencollective.com/flow-launcher) |
| [Omarchy](https://github.com/omacom/omarchy) | the idea, the look, the shortcuts, most themes and wallpapers | David Heinemeier Hansson, contributors and the authors of its themes | star, contribute |
| [HANCORE's Omarchy themes](https://github.com/HANCORE-linux) | Batou, BlackTurq, Dos Moos, Greek Noir, Kanso and Mechanoonna | [HANCORE](https://github.com/HANCORE-linux) | [GitHub Sponsors](https://github.com/sponsors/HANCORE-linux) |
| [Nerd Fonts](https://github.com/ryanoasis/nerd-fonts) | the icons in the font | [Ryan L McIntyre](https://github.com/ryanoasis) and contributors | [GitHub Sponsors](https://github.com/sponsors/ryanoasis) |
| [LocalSend](https://github.com/localsend/localsend) (optional, not installed by Madomakase) | sharing from the bar | Tien Do Nam and contributors | [GitHub Sponsors](https://github.com/sponsors/Tienisto) |
| [WinUtil](https://github.com/ChrisTitusTech/winutil) and [the PowerShell profile](https://github.com/ChrisTitusTech/powershell-profile) | the profiles for Windows Update, the optional PowerShell profile | Chris Titus Tech and contributors | [GitHub Sponsors](https://github.com/sponsors/ChrisTitusTech) |
| [JetBrains Mono](https://github.com/JetBrains/JetBrainsMono) | the font | JetBrains and contributors | star, contribute |

The Scrolling layout is written for Madomakase, but the idea comes from [niri](https://github.com/niri-wm/niri)
(support [its author](https://github.com/sponsors/YaLTeR)) and [Hyprland](https://github.com/hyprwm/Hyprland), which Omarchy
is built on (support [its author](https://ko-fi.com/vaxry)).

Something or somebody missing? Please open an issue.

## Licences

Madomakase is free software under the **GNU General Public License v3.0** ([LICENSE](LICENSE)): you may use, study,
share and change it; copies and changed versions you pass on must stay under GPL-3.0 and come with their source.

GlazeWM is a GPL-3.0 project by [glzr.io](https://github.com/glzr-io) and is installed with winget.
[YASB](https://github.com/amnweb/yasb) (MIT, by amnweb) is downloaded from its own releases. Neither is part of this repository.
The offline setup of a release does carry them, unchanged: GlazeWM with Zebar (GPL-3.0, with the source code of both), YASB, Flow Launcher, PowerShell, Windows Terminal (all MIT),
the JetBrainsMono Nerd Font (OFL 1.1), Microsoft's Visual C++ runtime, and the wallpapers named below. The licences and the source code are in it: `madomakase-setup-offline.exe --extract <folder>`, then `offline\licences` and `offline\source`.
[Chris Titus Tech's PowerShell profile](https://github.com/ChrisTitusTech/powershell-profile) and the theme cobalt2 of [oh-my-posh](https://github.com/JanDeDobbeleer/oh-my-posh) (both MIT) are in `tools/ctt-profile.txt` and `tools/cobalt2-theme.txt`, with their licences in `tools/ctt-licences.txt`. The profiles for Windows Update (`tools/Set-WindowsUpdate.ps1`) are adapted from [WinUtil](https://github.com/ChrisTitusTech/winutil) (MIT, by CT Tech Group LLC; its licence is in that file). Theme colours come from [Omarchy](https://github.com/omacom/omarchy) (MIT); its wallpapers are downloaded from there when a theme is first
applied; they are not in this repository. The palettes and wallpapers of Batou, BlackTurq, Dos Moos, Greek Noir, Kanso and Mechanoonna (all MIT) belong
to their author; the wallpapers are downloaded from
[HANCORE-linux](https://github.com/HANCORE-linux)'s repositories `omarchy-<name>-theme`.

## Disclaimer

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE
LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION
OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION
WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
