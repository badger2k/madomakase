# winomarchy

An [Omarchy](https://omarchy.org)-style tiling desktop for **Windows 11**, built on
[GlazeWM](https://github.com/glzr-io/glazewm) and [Zebar](https://github.com/glzr-io/zebar), with all of Omarchy's
themes one keypress away (default: Starship).

This is the GlazeWM port of [winomarchy-komorebi](https://github.com/badger2k/winomarchy-komorebi): the same keys, themes,
launcher, settings menu, sound / network panels and bar widgets, on a different window manager.

One script sets up a fresh PC: it installs every dependency with winget, writes all configs, and starts the desktop.

> **Switching from winomarchy-komorebi:** the installer stops komorebi, whkd and masir and turns their autostart
> off; both editions share `%LOCALAPPDATA%\OmarchyHelper` and `%LOCALAPPDATA%\OmarchyTheme`. Run the winomarchy-komorebi
> installer again to switch back.

## Install

Open a **normal** PowerShell window (not "Run as administrator"). winget asks for UAC itself where an installer needs it.

**From a clone / downloaded ZIP**

```powershell
.\install.cmd
```

(or double-click `install.cmd`)

**Straight from GitHub, no clone**

```powershell
irm https://raw.githubusercontent.com/badger2k/winomarchy/main/install.ps1 | iex
```

> To install from a fork, set `$env:WINOMARCHY_REPO = 'owner/repo'` first.

Options (pass to `install.cmd` or `install.ps1`):

| Switch | Effect |
|---|---|
| `-Latest` | install the newest package versions instead of the tested pinned ones |
| `-Theme <name>` | theme to start with, e.g. `tokyo-night` (default: keep the current one, else `starship`) |
| `-SkipBrowserTheme` | don't theme web browsers (on by default; Settings > Themes switches it any time) |
| `-SkipWallpaper` | keep your current wallpaper |
| `-SkipTaskbar` | don't auto-hide the Windows taskbar |
| `-SkipSquareCorners` | keep Windows 11's rounded corners on windows GlazeWM does not manage (menus, dialogs) |
| `-SkipSpawnAtCursor` | keep GlazeWM's default of opening new windows on the focused monitor |
| `-KeepStartMenuKey` | let the Windows key on its own open Start again |
| `-KeepWindowsAnimations` | keep Windows' own window animations |
| `-NoFocusFollowsMouse` | no focus follows mouse |
| `-NoStart` | configure everything but don't start it yet |

Re-running is safe: existing configs are backed up to `~\.winomarchy-backup\<timestamp>\` first, and the bar
layout you chose in Settings is kept.

## What gets installed

| Component | Version | Role |
|---|---|---|
| [GlazeWM](https://github.com/glzr-io/glazewm) | 3.10.1 | tiling window manager and keyboard shortcuts |
| [Zebar](https://github.com/glzr-io/zebar) | 3.3.1 | the bar, one per monitor |
| [Flow Launcher](https://www.flowlauncher.com) | 2.1.4 | app launcher (Win+Space) |
| PowerShell 7, Windows Terminal, JetBrainsMono Nerd Font | latest | terminal, scripts, font |

The versions are pinned (`-Latest` lifts that). Configuration that the installer writes:

- **GlazeWM** (`~\.glzr\glazewm\config.yaml`): 10 workspaces per monitor, 8 px gaps, square corners, a border in the theme's
  accent on the focused window and a dimmed one on the others, windows hidden by cloaking,
  floating dialogs, and window rules that leave the launcher, game streaming and games alone. GlazeWM starts at
  login (Startup folder) and starts the bar and OmarchyHelper itself.
- **Zebar** (`~\.glzr\zebar\winomarchy\`): the `winomarchy` widget pack, docked to the top of every monitor
  so windows keep clear of it. Zebar's starter bar is replaced in `~\.glzr\zebar\settings.json`.
- **OmarchyHelper** (`%LOCALAPPDATA%\OmarchyHelper`), compiled on the PC from `tools\*.cs` (no binaries in the repo):
  - square corners on every window, also the ones GlazeWM does not manage;
  - new windows open on the monitor under the mouse (GlazeWM opens them on the focused workspace, which is
    often the other monitor);
  - a newly opened window gets the focus and the cursor jumps onto it, e.g. a terminal opened with a shortcut
    (Settings > Windows > Jump to new windows);
  - Flow Launcher opened with Win+Space always gets the keyboard focus (Windows sometimes refuses it the
    foreground because the key press went to GlazeWM);
  - games installed in a Steam / Epic / GOG / Xbox / Riot / EA / Ubisoft / Rockstar folder are handed back to
    Windows (GlazeWM can only match windows by process name, class and title);
  - the Windows key alone no longer opens Start, and neither does any Win+... shortcut GlazeWM takes;
  - hides the idle mouse pointer (off by default; Settings > Windows);
  - keeps Windows' own focus follows mouse ("activate a window by hovering over it") on, the default mode: it
    covers every window including dialogs and ignored ones, focuses without raising, and waits 150 ms so crossing a
    gap changes nothing. GlazeWM's own `focus_follows_cursor` (managed windows only) can be picked instead;
  - keeps `state.json` in the widget pack up to date, the one file the bar polls: stamps of `layout.json` and
    `theme.css`, the windows of the tray apps switched off in Settings > Tray, the workspaces without tiling;
  - workspaces without tiling (Win+Shift+T or Settings > Windows): new windows there, windows moved there and the
    ones already there float, and tile again when tiling is switched back on (GlazeWM has no such option);
  - tiling off altogether (Win+Alt+T or Settings > Windows > Tile windows): every window floats like on plain
    Windows, everything else (workspaces, borders, focus, the bar) stays on. Windows' own maximise and Snap then stop
    below the bar: while tiling is off the helper reserves the bar's strip on each monitor as an invisible app bar
    (like the taskbar does), and gives it back when tiling is on again; maximised windows that GlazeWM stretches over
    the whole screen are moved below the bar. The bar does not mark workspaces then, and Settings hides the
    per-workspace switches (they only matter while tiling is on). Win+arrows and Win+Shift+arrows are Windows' own
    Snap keys then: the helper comments out the keybindings between "# omarchy:tiling_keys begin / end" in config.yaml
    and GlazeWM reloads; they come back when tiling is on again;
  - `--workspace N`, `--monitor` and `--move-monitor` for the workspace and monitor shortcuts (see Keybindings).
- **Windows**: taskbar auto-hide, window animations off, Win+Q / Win+K freed from Windows (Search / Cast).

## The bar

Left: launcher (click for Flow Launcher) and the workspaces of that monitor. 1-5 are always shown, 6-10 once used;
the focused one is filled in the accent colour, ones with windows are boxed, ones moved to another monitor are
dimmed, ones without tiling are underlined with dots. Click one to go there, scroll to cycle the open ones. GlazeWM's pause state and the resize mode show up as
badges.

Center: clock, weekday and date (in the Windows regional format), now playing (click: play / pause, right-click: next).

Right: system tray (main display only; Ctrl+click an icon to hide it behind the arrow, also Windows' own sound,
network and Bluetooth icons; whole apps in Settings > Tray), memory, the CPU needle gauge (click: Task Manager),
network (click: network panel), Bluetooth (off / on / connected, the devices in its tooltip; click: Bluetooth
settings, right-click: on / off; hidden on PCs without Bluetooth), sound (click: sound panel, scroll: volume,
right-click: mute) and battery (hidden on PCs without one). The keyboard layout widget is there too, switched off.
Which widgets show, where and in which order is set in **Settings > Bar** (stored in `layout.json` of the widget
pack, picked up within two seconds); colours follow the theme (`theme.css`, written by the theme switcher).
Spacers (Settings > Bar > Add spacer) add the chosen number of pixels between two widgets; move them like a widget.

The bar is built to stay idle: providers poll only as often as their widget needs (CPU every 2 s, memory 5 s,
keyboard 3 s, network 10 s, battery 30 s), the clock is formatted once a minute, an update re-renders only the
widgets that use it, and the bar reads one small file (`state.json`) every two seconds instead of all its files.

## Settings

**Win+Alt+Space** opens Winomarchy Settings:

| Page | What |
|---|---|
| Bar | widgets on / off, left / center / right, order; spacers of any length; bar height, font size, spacing |
| Tray | which apps' tray icons show, and the single icons hidden with Ctrl+click; hidden ones wait behind an arrow |
| Windows | gaps, borders, workspaces without tiling (per monitor), focus follows mouse (Windows / GlazeWM / off), mouse follows focus, jump to new windows, hide the idle cursor |
| Keybindings | every GlazeWM shortcut; change, add, remove (Enter / double-click, Del) |
| Sound | output / input device and volume (also as a panel: Win+Ctrl+A or a click on the volume) |
| Network | connection, Wi-Fi networks (also as a panel: Win+Ctrl+W or a click on the network icon) |
| Themes | all themes, next wallpaper, web browsers on / off |
| System | reload / pause GlazeWM, restart the bar and the helper, open the config files, virtualization on / off |

**Settings > System > Virtualization** opens VirtToggle, which switches the Windows hypervisor off for games and
back on for WSL2 / Docker. Hyper-V, WSL2, Docker and Memory Integrity (VBS) all need the hypervisor, and it can cost
a little latency in competitive games. VirtToggle changes one boot setting (`bcdedit /set {current}
hypervisorlaunchtype Off | Auto`) and nothing is uninstalled, so a change takes effect after a reboot. It asks for
admin rights (UAC). If BitLocker protects the system drive, protection is suspended for that one reboot so Windows
does not ask for the recovery key; it resumes by itself. While the hypervisor is off, WSL2 and Docker cannot start, and
games whose anti-cheat requires Memory Integrity may refuse to run. From a terminal: `VirtToggle.exe --off` or
`--on`, plus `--reboot` to restart right away.

Everything works with the keyboard alone. In the menu on the left, Up / Down choose a page and Enter or Right goes
into it. In a page, Tab / Shift+Tab or Up / Down move from row to row, Left / Right move along a row of buttons;
Space or Enter switches toggles and presses buttons, Left / Right change sliders and choices, and lists take Up /
Down / Enter (Up on the first entry and Down on the last leave the list). Esc goes back to the menu, and Esc in the
menu closes. Ctrl+1..8 jump to a page, Ctrl+Tab / Ctrl+Shift+Tab to the next / previous one. The shortcut dialog
saves with Ctrl+Enter; the sound and network panels open all settings with Ctrl+O. The focused control has an
accent frame.

Settings writes only the lines of `config.yaml` that end in `# omarchy:<name>` and the `keybindings:` list, and then
tells GlazeWM to reload. Everything else in the file is yours; delete a marker to take a line over yourself.

## Keybindings

The same keys as winomarchy-komorebi. Win+K shows and edits them all.

| Keys | Action |
|---|---|
| Win+Space | launcher (Flow Launcher) |
| Win+Enter | terminal |
| Win+Shift+Enter, Win+Shift+B | browser (the Windows default) / Win+Shift+Alt+B private window |
| Win+Shift+F / N / M | File Explorer / Notepad / Spotify |
| Win+Q, Win+W | close window |
| Win+T | toggle floating |
| Win+Shift+T | tiling on / off for the whole workspace (its windows float) |
| Win+Alt+T | tiling on / off everywhere (windows float, Win+arrows snap like on Windows; maximise and Snap stop below the bar) |
| Win+F | maximise (inside the gaps, below the bar) |
| Win+Ctrl+F, Win+Alt+F | fullscreen |
| Win+M | minimise |
| Win+J | toggle the tiling direction (where the next window goes) |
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
| Win+Alt+Space | Settings; Win+Ctrl+A sound panel, Win+Ctrl+W network panel, Win+K keybindings |
| Win+Ctrl+Shift+R / P / O / E | reload config / pause / redraw / quit GlazeWM |

**Workspaces per monitor:** like komorebi, every monitor has its own workspaces 1-10, for any number of monitors
up to six, and also when monitors are plugged in or removed while running (a laptop on a dock, a screen switched on
later). Switching (Win+1..0, Win+Tab, Win+Ctrl+arrows) acts on the monitor under the mouse, also when it shows an
empty workspace with nothing to focus; moving a window (Win+Shift+N) uses the monitor that window is on, and new
windows open on the monitor under the mouse. GlazeWM itself only knows one global list, so the config names them in
blocks of ten (1-10, 11-20, ... 51-60, labelled 1-10) without binding them to a monitor number, since those shift
when monitors come and go. OmarchyHelper keeps them apart with three rules:
- every physical monitor owns one block, remembered by its device path in `%LOCALAPPDATA%\OmarchyHelper\monitors.json`
  (the first time left to right); a monitor that comes back gets its block back;
- a monitor only holds workspaces of its own block: a workspace of another block on it (after an unplug, on a new
  monitor, or moved across with Win+Alt+arrows) is folded in, its windows go to the same number of this monitor's
  block where they are, and the foreign workspace closes, so no number exists twice and every window stays reachable;
- unplugged: its windows end up on the remaining monitor under that monitor's numbers; plugged in: the new monitor
  shows its own workspace 1, empty, and no window moves there by itself.

This runs after every monitor change (once it has settled, about 1.5 s), when GlazeWM restarts, and every 10 s as a
safety net, never while a fullscreen game is in front. When the monitors' positions, sizes or scaling changed, the
helper also restarts Zebar so every bar is drawn afresh; with tiling off the space reserved for the bar stays meanwhile.

Differences to the komorebi edition: GlazeWM has no window stacks and no per-workspace layouts (it tiles by
splitting in the current tiling direction), so the stack keys move workspaces between monitors, put floating windows
back and cycle tiled / floating focus instead, and Win+J toggles the tiling direction.

## Themes

All of Omarchy's themes, including the newer ones, plus Mechanoonna: Anduril Bluechip, Catppuccin, Catppuccin
Latte, Ethereal, Everforest, Flexoki Light, Gruvbox, Hackerman, Jade Horse, Kanagawa, Last Horizon, Lumon, Lupine,
Matte Black, Mechanoonna, Miasma, Nord, Osaka Jade, Retro 82, Ristretto, Rose Pine, Solitude, Starship (the default),
Tokyo Night, Vantablack, White.

**Win+Ctrl+Shift+Space** opens the picker: type to filter, arrows + Enter (or click) to apply, Esc to close.
From a terminal: `Set-OmarchyTheme.ps1 -Theme tokyo-night` (`-List`, `-NextBackground`, `-Reapply`), in
`%LOCALAPPDATA%\OmarchyTheme`. A theme applies to:

| What | How | When |
|---|---|---|
| GlazeWM window borders | the `# omarchy:border_*` colours in `config.yaml` | instantly (GlazeWM reloads) |
| bar | `theme.css` in the widget pack | within two seconds |
| Winomarchy Settings, theme picker | `%LOCALAPPDATA%\OmarchyTheme\palette.json` | instantly |
| Windows Terminal | an `Omarchy` colour scheme set as default | instantly |
| Flow Launcher | generated `Omarchy.xaml` theme | instantly (Flow restarts) |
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
  that is the trade-off. Installed with `-SkipBrowserTheme`, keys an earlier run opened up are made admin-only
  again (`Grant-BrowserPolicyAccess.ps1 -Sid <your SID> -Revoke`, as admin). Like any policy, the colour makes the
  browser show "Managed by your organisation" and locks its own theme setting while set.
- **Firefox / LibreWolf**: the theme is a stylesheet imported into your `userChrome.css` (your own rules there are
  kept); `user.js` gets `toolkit.legacyUserProfileCustomizations.stylesheets = true` so Firefox loads it.
- New Omarchy themes: run `tools/Update-ThemeList.ps1` (PowerShell 7 and git) to regenerate `themes/themes.json`. It reads
  Omarchy's release branch, then `dev`, then the next version, so newer themes such as Solitude and Starship are
  included, and takes their wallpapers from omarchy-themes-backgrounds where Omarchy itself has none.

## Files

```
install.ps1 / install.cmd        installer
config/glazewm.yaml              GlazeWM config ({{SPOTIFY}} and the Zebar path filled in by the installer)
zebar/omarchy/                   Zebar widget pack "winomarchy": zpack.json, bar.html, bar.js, bar.css,
                                 layout.json (widgets, set in Settings), theme.css (colours, set by the theme)
zebar/omarchy/vendor/            the bar's libraries (Zebar client API, Luxon, Tauri API), bundled; sources in its README
LICENSE                          GNU General Public License v3.0
themes/themes.json               all themes: Omarchy colors.toml values + wallpaper URLs
flowlauncher/Omarchy.xaml.tpl    Flow Launcher theme template
firefox/omarchy-theme.css.tpl    Firefox / LibreWolf theme template
terminal/mechanoonna.json        Windows Terminal defaults (font, padding, opacity)
tools/Set-OmarchyTheme.ps1       applies a theme
tools/OmarchyThemes.cs           theme picker (Win+Ctrl+Shift+Space)
tools/Grant-BrowserPolicyAccess.ps1  opt-in admin step for theming Chromium-based browsers (-Revoke undoes it)
tools/Update-ThemeList.ps1       regenerates themes.json from Omarchy
tools/OmarchyHelper.cs           helper: square corners, windows open at the cursor, games, workspace and monitor keys
tools/GlazeIpc.cs                GlazeWM IPC client (WebSocket on 127.0.0.1:6123; shared)
tools/WinKeyMask.cs              helper: the Windows key doesn't open Start
tools/CursorHider.cs             helper: hides the mouse pointer while the mouse is idle (Settings > Windows)
tools/HoverFocus.cs              helper: keeps Windows' own focus follows mouse on (the default mode)
tools/TrayHider.cs               helper: finds the windows of hidden tray apps for the bar
tools/FloatingWorkspaces.cs      helper: workspaces without tiling (Win+Shift+T, Settings > Windows)
tools/WorkArea.cs                helper: with tiling off, maximise and Snap stop below the bar
tools/TilingKeys.cs              helper: with tiling off, Win+arrows go to Windows (Snap)
tools/Fullscreen.cs              helper: is a fullscreen game in front (then the helper leaves the desktop alone)
tools/Bluetooth.cs               helper: Bluetooth state for the bar (Windows API, event driven), --bluetooth on/off/toggle
tools/BarState.cs                helper: state.json, the one small file the bar polls
tools/MonitorLayout.cs           helper: every monitor its own block of workspaces, also when monitors come and go
tools/LauncherFocus.cs           helper: Flow Launcher opened with Win+Space gets the keyboard focus
tools/OmarchyHelper.exe.config   helper: runtime settings (no background garbage collector thread)
tools/OmarchySettings.cs         settings menu and the sound / network panels (Win+Alt+Space)
tools/VirtToggle.cs              hypervisor off for games / on for WSL2 and Docker (Settings > System)
tools/SystemApis.cs              volume, audio devices, Wi-Fi and network status (shared)
tools/Json.cs                    JSON reading / writing, paths of the config files (shared)
tools/Open-DefaultBrowser.ps1    browser hotkeys: starts the browser currently set as default in Windows
```

## Uninstall

```powershell
glazewm command wm-exit
Remove-Item "$([Environment]::GetFolderPath('Startup'))\GlazeWM.lnk" -ErrorAction SilentlyContinue
winget uninstall glzr-io.glazewm; winget uninstall glzr-io.zebar; winget uninstall Flow-Launcher.Flow-Launcher
Remove-Item "$HOME\.glzr", "$env:LOCALAPPDATA\OmarchyHelper", "$env:LOCALAPPDATA\OmarchyTheme" -Recurse
```

To remove the browser theming, delete the `BrowserThemeColor` value under
`HKCU\Software\Policies\Google\Chrome`, `...\BraveSoftware\Brave`, `...\Chromium` and `...\imput\Helium`, and the
`@import "omarchy-theme.css";` line from each Firefox/LibreWolf profile's `chrome\userChrome.css`.

Then turn the taskbar's auto-hide off again in *Settings > Personalization > Taskbar*.

## Licences

winomarchy is free software under the **GNU General Public License v3.0** ([LICENSE](LICENSE)): you may use, study,
share and change it; copies and changed versions you pass on must stay under GPL-3.0 and come with their source.

GlazeWM and Zebar are GPL-3.0 projects by [glzr.io](https://github.com/glzr-io); they are installed with winget, not
redistributed here. The bar bundles Zebar's client library (GPL-3.0), Luxon (MIT) and the Tauri API (Apache-2.0 / MIT)
in `zebar/omarchy/vendor` (versions, sources and checksums in its README), so it makes no request to a CDN at
runtime. Theme colours come from
[Omarchy](https://github.com/basecamp/omarchy) (MIT); its wallpapers are downloaded from there when a theme is first
applied, not redistributed here. The Mechanoonna palette and wallpapers belong to their author and are downloaded
from [HANCORE-linux/omarchy-mechanoonna-theme](https://github.com/HANCORE-linux/omarchy-mechanoonna-theme).
