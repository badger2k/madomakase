# Windows, workspaces and layouts

[Back to the README](../README.md)

**On this page:** [Layouts](#layouts) · [Moving and sizing with the mouse](#moving-and-sizing-with-the-mouse) · [Workspaces per monitor](#workspaces-per-monitor) · [See-through windows](#see-through-windows) · [Touchpad swipes](#touchpad-swipes) · [Mac Mode](#mac-mode) · [Windows Mode](#windows-mode) · [Windows' taskbar and the bar's position](#windows-taskbar-and-the-bars-position) · [The dock](#the-dock) · [Win+L, and the mouse pointer](#winl-and-the-mouse-pointer)

## Layouts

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

## Moving and sizing with the mouse

Hold the Windows key and drag anywhere in a window: the left button moves it, the right one changes its size, by the side or corner nearest to the mouse.
A tiled window goes where you drop it, and when you size one, the others make room at once. In Scrolling the two windows in view share the width, and each keeps its part until it closes.
Off: Settings > Windows.

## Workspaces per monitor

Every monitor has its own workspaces 1-10, for any number of monitors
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

**One is enough?** *Settings > Workspaces > Several workspaces* off, or `mado workspaces several off`: each monitor has a single workspace then. The
windows of the others come to it, the numbers leave the bar, and the shortcuts for workspaces rest, so Windows gets Win+1..0 and Win+Tab
back. Switched on again, the numbers are back at their place on the bar and the shortcuts work as before; the windows stay where they are.
"One workspace / several" can get a shortcut in Settings > Keybindings.

GlazeWM tiles by splitting in the current tiling direction (Win+J toggles it, beside or below); it has no window
stacks and no per-workspace layouts.

## See-through windows

Windows without the focus let the wallpaper show through a little (**Settings > Windows > Opacity**). **Win+O** keeps the
focused window solid, or lets it fade again; **Win+Alt+O** does that for the whole workspace. A notice in the top right
corner says which it is now. **Settings > Windows** lists the open windows, **Settings > Workspaces** the workspaces. What is
set for a window counts before its workspace, and is forgotten when the window closes.

Games in "borderless windowed" mode stay solid by themselves: windows that fill the screen or have no frame. If one fades
anyway, press Win+O in it. GlazeWM's own transparency is off, it only knows one switch for all windows; MadomakaseHelper does
it instead.

## Touchpad swipes

On laptops with a precision touchpad (nearly all since Windows 10), three fingers focus another window and four
fingers switch workspaces. Both work like natural scrolling: windows and workspaces move with your fingers, so a swipe to
the left brings the next window or workspace. Windows' own three- and four-finger swipes
are switched off for that; if both react at first, sign out and in once. **Settings > Windows > Touchpad swipes** turns it
off and gives Windows its swipes back. If swipes do nothing, start MadomakaseHelper with
`--log` and look at the `touchpad:` lines in `%TEMP%\MadomakaseHelper.log`.

## Windows' taskbar and the bar's position

**Settings > Windows > Taskbar** sets Windows' own taskbar to hidden altogether (the default, in every mode), auto-hide or always shown;
Win+Ctrl+T switches between hidden and shown. **Settings > Bar > Position** puts the bar at the top or the bottom of every
monitor; at the bottom, leave the taskbar hidden, else it covers the bar when it shows. Up to 0.8.11 the default was auto-hide: the first start
after an update changes it to hidden, once. Choose auto-hide again and it stays. If MadomakaseHelper is ended by force while
the taskbar is hidden, it stays hidden until the helper runs again or Explorer is restarted.

## The dock

A small dock at the bottom of the screen for programs, commands and shortcuts, in the colours of the theme. It is off by
default: **Settings > Dock**, or `mado dock on`. While it is on, Windows' taskbar is hidden; switched off, the taskbar is as it was before.

| Behaviour | What it does |
|---|---|
| Dodge windows (default) | it goes when a window would lie under it, and comes back when there is room. Best on workspaces that do not tile |
| Always visible | it stays, and windows keep clear of it: tiled, floating and maximised ones |
| Auto-hide | it is only there when you ask for it |

When it is hidden, move the mouse to the bottom edge of the screen. It lies above all other windows, but never above
something in full screen: games, also borderless ones, videos, Win+Alt+F.

- **What is in it**: programs, shortcuts (all that a key can do), files, folders, web pages and commands, in your order. Behind a line
  come the other programs with an open window. A stroke under an icon: it is open; a longer one: it is in front.
- **Click**: opens it or brings its window to the front, and goes through its windows if there are several. **Shift+click** or the middle
  button opens a new one. **Right-click**: its windows, keep it in the dock or take it out, move it, close it.
- **Look**: as wide as what is in it, across the screen, or edge to edge like a taskbar; the icons in the middle or at the left; how much of the
  wallpaper shows through; size of the icons, space between them and to the edge of the screen; all monitors or the main one. Its corners are
  those of the windows (Settings > Windows > Corner radius).
- **App menu**: the button with the nine squares opens all programs of the Start menu from A to Z. Type to find one (a part of its name, or the
  first letters of its words), then Enter; a right-click keeps it in the dock. Files, Settings and the power menu are beside the field (Tab gets
  there, too). A right-click or Ctrl+P pins a program at the top of the menu, Ctrl+Up / Ctrl+Down moves it there; Settings > Dock and
  `mado dock pin` do that, too. Its programs are a list, or a grid of large icons: the first button beside the field, Ctrl+G, or Settings > Dock.
  The button is beside the icons; where the dock is wider than those, it can be at its left end instead. It can
  be switched off. "App menu" can get a shortcut in Settings > Keybindings.
- **Search field** (on by default in Windows Mode, else off): a field at the left of the dock. Win+Space or a click, and you type right in it. It grows to the right with your
  words, and what Flow Launcher finds stands in a panel centred above it, in the colours of your theme. Field and panel have the corners of your
  windows. At the edge of the screen, where there is no room to the left, the panel begins at that edge. While something is in full screen Flow
  Launcher opens where it always did. Madomakase's plugin in Flow Launcher does this and leaves Flow Launcher's own settings alone; without the
  plugin the field still opens Flow Launcher, in its usual place.

"Dock on / off" can get a shortcut in Settings > Keybindings.

## Mac Mode

**Settings > Modes > Mac Mode** (also in the setup and the quick start guide, `mado mac-mode on`, and `-MacMode` for `install.ps1`) is two switches in one: windows float
instead of tiling, and the dock takes the place of Windows' taskbar. If you never chose how the dock behaves, it is always visible then. Switched off, tiling,
dock and taskbar are as they were before. Everything else stays: workspaces, shortcuts, the bar. "Mac Mode on / off" can get a shortcut in Settings > Keybindings.

## Windows Mode

**Settings > Modes > Windows Mode** (also in the setup and the quick start guide, `mado windows-mode on`, and `-WindowsMode` for `install.ps1`) makes the desktop
work like plain Windows, so it is the easiest start for everybody who does not know tiling window managers: windows float, and the dock is a taskbar: always visible, edge to edge, with the app menu and the search field. The Windows key, pressed alone,
opens and closes that menu (Ctrl+Esc still opens Start). Only one of the two modes is on at a time. Switched off, everything is as it was before, also a Mac Mode that was on. What you change on the Dock page meanwhile stays; with another width or
behaviour it is no longer Windows Mode but Mac Mode.
The launcher's icon is not on the bar in this mode, as the dock has the app menu and the search; Win+Space and Win+S still open the launcher.

## Win+L, and the mouse pointer

**Win+L locks the PC**, as Windows has it. Up to 0.8.7 it switched the layouts. For that Windows had to be forbidden to lock at all, also
with the lid closed or by the screen saver; an update gives it back and asks for admin rights once. If you declined, **Settings > Health** says so and has a
button for it (`tools/Set-LockKey.ps1`). Over Remote Desktop, Win+L locks the PC you sit at and never gets to the other one; Win+Shift+L is an ordinary shortcut.
Whether closing the lid locks a laptop is up to Windows: Settings > Accounts > Sign-in options > "If you've been away" has to say "Every time" (or "When PC wakes up from sleep").

**Mouse pointer gone after Remote Desktop:** Windows hides the pointer while you use touch or a pen, and can get stuck
like that when you sign in at the PC again after a Remote Desktop connection. The installer therefore sets
`EnableCursorSuppression` to 0 (under `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System`, for all users of
the PC; an option in the window). The pointer then also stays visible with touch.
