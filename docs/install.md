# Installing and updating

[Back to the README](../README.md)

**On this page:** [Updating keeps your settings](#updating-keeps-your-settings) · [Switches, for installing without the window](#switches-for-installing-without-the-window) · [Just features and bar](#just-features-and-bar) · [The bar and its older versions](#the-bar-and-its-older-versions) · [When something is no longer online](#when-something-is-no-longer-online) · [What the installer writes](#what-the-installer-writes) · [Updates](#updates) · [Several users on one PC](#several-users-on-one-pc)

## Updating keeps your settings

Running it again (or a newer version) **updates and keeps your settings**: bug fixes and new features are added, what you
changed stays. Everything is backed up to `~\.madomakase-backup\<timestamp>\` first.

- **GlazeWM** (`config.yaml`): what you chose in Settings, your shortcuts, window rules and other edits stay. The installer
  compares the file with the one it wrote last time and only changes what you did not touch. If you and the update
  changed the same line, or a new shortcut uses keys you gave to something else, yours stays and the installer says so.
- **Bar**: layout and edited `Mado...` widgets stay; widgets that are new are added.
- **Windows Terminal, Flow Launcher, wallpaper, themes you added**: only options you did not change are renewed.

From a version before 0.8.5, when the project had another name, install
[0.9.2](https://github.com/badger2k/madomakase/releases/tag/v0.9.2) first: it moves your settings to the new name. Later versions no longer
know the old one and would be installed next to it.

To start over with the defaults, tick "Start over with the default configuration" or use `-Reset`. An existing YASB 2
configuration is replaced (it does not work with YASB 3).

## Switches, for installing without the window

With any of these (for `install.cmd` or `install.ps1`) the window is skipped. What they do not mention stays as it is,
or gets the default on a fresh PC.

| Switch | Effect |
|---|---|
| `-Quiet` | no window, nothing else |
| `-Latest` | install the newest program versions instead of the tested ones, and the newest YASB 3 build over an installed one |
| `-Theme <name>` | theme to start with, e.g. `tokyo-night` (default: keep the current one, else `starship`) |
| `-BrowserTheme` / `-SkipBrowserTheme` | theme web browsers, or not (the default on a new PC; an update keeps your choice) |
| `-SkipWallpaper` | keep your current wallpaper |
| `-Reset` | start over with the default configuration instead of keeping your changes |
| `-Scrolling` | window scrolling mode (niri): every workspace starts in the [Scrolling](windows.md#layouts) layout |
| `-NoTiling` | no automatic tiling: windows float, everything else works the same (Win+Alt+T switches it) |
| `-MacMode` | [Mac Mode](windows.md#mac-mode): no tiling, and the dock instead of Windows' taskbar |
| `-WindowsMode` | [Windows Mode](windows.md#windows-mode): no tiling, and the dock as a taskbar from edge to edge, with an app menu |
| `-JustBar` | [Just features and bar](#just-features-and-bar): only the bar and its tools, Windows stays as it is |
| `-Full` | back from there to the full version (so do `-Scrolling`, `-NoTiling`, `-MacMode` and `-WindowsMode`) |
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

## The bar and its older versions

**Updating from a version with the Zebar bar:** run the installer again. The bar starts with the default layout
(Settings > Bar changes it); themes and Settings stay. Its settings in `~\.glzr\zebar` can be deleted.

GlazeWM's own installer always brings the Zebar bar along. Madomakase does not use it: a fresh installation removes it again
at once, an update offers to ("Remove Zebar"). Desktop icons that the programs' installers add are removed as well.

YASB is not installed with winget, which still has YASB 2. The installer downloads the current
[development build](https://github.com/amnweb/yasb/releases/tag/dev) from YASB's GitHub releases, checks it against the
published checksum and its signature, and installs it for all users. A newer build may
break the bar, so the setup does not offer it: `install.cmd -Latest` or `madomakase-setup.exe -Latest` fetches it.

## When something is no longer online

The setup does not depend on one address. It takes each program from the first place that has it:

1. from its own file, with the offline setup;
2. from winget (YASB: from its releases on GitHub);
3. from its maker's address, in the version Madomakase was tested with (`setup/packages.json`);
4. from the offline setup of Madomakase's newest release that has one, fetched once for all that is missing.

A file is only used when its checksum is the right one. The way from 3 on asks for admin rights a second time. On Windows on ARM there is only 2.
A wallpaper that cannot be fetched is replaced by another one of its theme that is on the PC, or by the theme's colour. The PowerShell profile and its prompt come with Madomakase.
**Settings > Madomakase Updates > Offline setup**, or `mado update offline`, saves the newest one in your downloads.
Not in it, because you choose them later: AI tools, Docker Sandbox, UniGetUI, WinUtil, more fonts, oh-my-posh, zoxide and Terminal-Icons for the PowerShell profile, and other programs that Settings installs. These still need the internet.

## Just features and bar

Choose it in the setup under *Windows*, or use `-JustBar`. You get the bar and its tools, and Windows stays as you know it:

- **Not installed:** GlazeWM, Flow Launcher, themes and wallpapers. No tiling, no workspaces, no shortcuts for windows. Windows' taskbar and its tray icons,
  its look, its animations and the Windows key stay as they are.
- **On the bar:** Tasks, clock, date (with the calendar), AI, [contacts](bar.md#contacts-on-the-bar) and the bell. The contacts need an address book on a server: until one is connected, the widget shows where to do that. The other widgets are switched off in **Settings > Bar**, not gone. Workspaces, Layout, the launcher and the
  dock need what is not there and are not offered.
- **Font:** Arimo, which the setup installs for your account only (from [Nerd Fonts](https://www.nerdfonts.com), compared with a checksum). If it cannot be fetched, the bar has Windows' own font until the next update.
- **Light or dark**, as Windows' taskbar is (Windows Settings > Personalisation > Colours). It changes by itself.
- **Notifications:** Windows shows those of your apps, as always, and Win+N is Windows' list. What Madomakase itself has to say (an answer of the AI, a task that is due, an event, a received file)
  comes in its own popup and is kept in the list of the bell, a week at most.
- **Shortcuts:** Win+A asks the AI, Win+Shift+A chooses one, Win+Shift+D is Tasks, Win+Shift+C the calendar, Win+Alt+Space Settings, Win+? all of them. They are in
  `%LOCALAPPDATA%\MadomakaseHelper\keys.yaml`; Settings > Keybindings changes them. MadomakaseHelper takes them itself, without GlazeWM.
- **Updates** know this mode and keep it: from Settings, with `mado update`, and with the setup.

**From the full version to this one:** run the setup again and choose it. The setup says beforehand what goes: GlazeWM and Flow Launcher, if they came with Madomakase, the themes and their wallpapers, and Windows
gets its look from before. Your settings, tasks, calendar and what you made yourself stay; shortcuts, bar layout and theme are kept for the way back. A GlazeWM or Flow Launcher that you had before is not touched.
**And back:** run the setup again and choose one of the other ways. Settings > Madomakase Updates only goes back to earlier versions of the same kind.

## What the installer writes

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
  - tiling off altogether (Win+Alt+T or Settings > Modes > Tile windows): every window floats like on plain
    Windows, everything else (workspaces, borders, focus, the bar) stays on. Windows' own maximise and Snap then stop
    at the bar: the helper reserves the bar's strip on each monitor, as a taskbar does, and moves windows that cover it
    clear of it (maximised ones that GlazeWM stretches over the whole screen, and those a program puts at the top). GlazeWM
    floats new windows itself then (the lines marked "# madomakase:untiled_..." in config.yaml), and one it tiles again when it
    is restored or dropped is floated again. The bar does not mark workspaces then, and Settings hides the
    per-workspace switches (they only matter while tiling is on). The setup asks how windows are arranged: Tiling,
    Scrolling, Floating (this), [Mac Mode](windows.md#mac-mode) or [Windows Mode](windows.md#windows-mode). Win+arrows and Win+Shift+arrows are Windows' own
    Snap keys then: the helper comments out the keybindings between "# madomakase:tiling_keys begin / end" in config.yaml
    and GlazeWM reloads; they come back when tiling is on again;
  - where tiling is off (a workspace, or everywhere), "focus follows mouse" and "mouse follows focus" are off too, as on
    plain Windows, and a new window leaves the mouse where it is. Both come back where windows tile;
  - `--workspace N`, `--monitor` and `--move-monitor` for the workspace and monitor shortcuts (see [Workspaces per monitor](windows.md#workspaces-per-monitor)).
- **Windows**: taskbar hidden (Win+Ctrl+T shows it; Settings > Windows > Taskbar), window animations off (Settings > Windows > Windows' own animations), Win+Q / Win+S / Win+K / Win+O / Win+N freed from Windows (Search / Search / Cast / rotation lock / notifications).

## Updates

Once a day MadomakaseHelper asks GitHub for the newest release of Madomakase and says so in a notice, once per version. Nothing
else is sent. **Settings > Madomakase Updates** shows what is new, checks at once, and installs it: **Update now** fetches the setup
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
damaged come back from the last backup. **Install again** in Settings > Madomakase Updates does the same at any time with the version that is
installed, fetched from GitHub anew (without the internet: from the copy). That is also the way to a release that was replaced under the same number.

**Go back:** each update keeps the version it replaces, with its settings, in `~\.madomakase-backup\versions`: the last three.
"Go back" puts one in place again, without the internet and without admin rights. The version of now is kept in the same way, so
you can change your mind. GlazeWM, YASB and other programs keep their version.

## Several users on one PC

GlazeWM can only run once per PC, not once per user. When users are switched without signing out (Start > your picture >
another user), Madomakase hands the desktop over: the user who is no longer at the screen gives way, their programs keep
running, and when they come back their desktop starts again with the windows on their workspaces. Both users need the
same version of Madomakase (0.7.1 or later). With an earlier one, or with GlazeWM without Madomakase, a notice says that it
is still running for the other user, and Madomakase starts as soon as that user has signed out.
