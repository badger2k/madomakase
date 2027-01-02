# Madomakase

A tiling desktop for **Windows 11**, inspired by [Omarchy](https://omarchy.org) and built on
[GlazeWM](https://github.com/glzr-io/glazewm) and [YASB 3](https://github.com/amnweb/yasb), with all of Omarchy's
themes one keypress away. One script sets up a fresh PC: it installs what is needed, writes all configs, and starts the desktop.

![Madomakase with the Starship theme: the bar, Madomakase Settings and Flow Launcher](screenshot.png)

## Index

| Here | More in detail |
|---|---|
| [Install](#install) | [Installing and updating](docs/install.md): switches, updates, going back, what the installer writes |
| [First steps](#first-steps) | [Windows, workspaces and layouts](docs/windows.md): layouts, several monitors, touchpad, see-through windows |
| [What it can do](#what-it-can-do) | [The bar](docs/bar.md): every widget, calendar, other PCs, the launcher |
| | [AI](docs/ai.md): your AIs in a list, the AI widget and its sandbox, make your own |
| | [Voice](docs/voice.md): speak instead of typing, tasks and commands by voice, on your PC alone |
| | [Settings](docs/settings.md): every page, screenshots, terminal, notifications, health |
| | [Themes](docs/themes.md): what they colour, browsers, fonts |
| [For the terminal: mado](#for-the-terminal-mado) | [The command mado](docs/mado.md) |
| [Privacy and security](#privacy-and-security) | [Privacy and security](docs/privacy.md): all that goes online, all that is kept on your PC |
| [Uninstall](#uninstall) | [Uninstall](docs/uninstall.md): what comes back, what goes, what stays |
| [Credits and Support](#credits-and-support), [Licences](#licences), [Disclaimer](#disclaimer) | [Files](docs/files.md): what each file of this repository is for |

## Install

**With the setup program:** download
[madomakase-setup.exe](https://github.com/badger2k/madomakase/releases/latest/download/madomakase-setup.exe) and start it
with a double-click (not "Run as administrator"). It is not signed, so Windows may warn about an unknown publisher:
*More info > Run anyway*. It holds the same scripts as this repository; `--extract <folder>` only unpacks them.

**Without the internet:** each release that is not a prerelease also has `madomakase-setup-offline.exe`, about 650 MB: the same setup with all programs and wallpapers
in it, for Windows on x64. Keep one on a USB stick, for the day one of these programs is
[no longer to be found](docs/install.md#when-something-is-no-longer-online).

**Straight from GitHub, in a normal PowerShell window**

```powershell
irm https://raw.githubusercontent.com/badger2k/madomakase/main/install.ps1 | iex
```

**From a clone or a downloaded ZIP:** double-click `install.cmd`. To install from a fork, set `$env:MADOMAKASE_REPO = 'owner/repo'` first.

A window asks for the language and a few options. Windows asks for admin rights **once**, for everything that needs them; the window
says beforehand what that is. Where Windows' system protection is on, the first installation makes a **restore point** first.
Running the setup again **updates and [keeps your settings](docs/install.md#updating-keeps-your-settings)**; a backup is made first.
**Only want the bar and its tools?** Choose [Just features and bar](docs/install.md#just-features-and-bar): Windows, its taskbar and your windows stay as they are.
Without the window: [switches](docs/install.md#switches-for-installing-without-the-window).

| Component | Version | Role |
|---|---|---|
| [GlazeWM](https://github.com/glzr-io/glazewm) | 3.10.1 | tiling window manager and keyboard shortcuts |
| [YASB](https://github.com/amnweb/yasb) | 3 (development build) | the bar, one per monitor |
| [Flow Launcher](https://www.flowlauncher.com) | 2.1.4 | app launcher (Win+Space or Win+S) |
| PowerShell 7, Windows Terminal, JetBrainsMono Nerd Font | latest | terminal, scripts, font |

> YASB 3 is **still in development**: there is no stable release yet, only development builds, and a new one can change
> or break something. The installer keeps the build you have until you ask for a newer one (`-Latest`).

**On a new PC, first make Windows itself leaner, if you want that.** Two projects do this well, and both need a **new installation of
Windows**, so do it before Madomakase, not after. They are not part of it; read what they change first. Neither is needed.

- [Chris Titus Tech's WinUtil](https://winutil.christitus.com/guides/win11creator/) makes a lean Windows 11 ISO ("Win11 Creator").
- [Atlas OS](https://atlasos.net/docs/install/) is made for games. It changes Windows deeply, does not
  support Windows Home, and only a new installation removes it.

## First steps

After the installation a [quick start guide](docs/settings.md#quick-start-guide) opens: the idea, the shortcuts, a few choices, and what else there is.
If you only remember three shortcuts:

- **Win+Space** starts anything: type the first letters, then Enter.
- **Win+?** shows all shortcuts on one screen, also to print. **Win+K** changes them.
- **Win+Alt+Space** opens Madomakase Settings.

## What it can do

- **Windows arrange themselves**, in [six layouts](docs/windows.md#layouts), also scrolling like niri. Each monitor has [ten workspaces](docs/windows.md#workspaces-per-monitor) of its own.
  Not for you? One shortcut lets windows float as usual, and the rest stays.
- **[A bar](docs/bar.md)** with what you choose: calendar, sound, network, battery, tasks, notifications, LocalSend, your other PCs and more.
- **[Themes](docs/themes.md)** for everything at once: borders, bar, terminal, launcher, browsers, wallpaper, Windows' own colours.
- **[AI, if you want it](docs/ai.md)**: ask from anywhere and read the answer in a popup, also from inside a sandbox, or let your coding agent make a theme, a widget or a shortcut for you.
  One switch takes all of it away.
- **[Voice](docs/voice.md)**: hold two keys and speak, and the text stands where the cursor is. Also tasks, timers and commands. It runs on your PC, without internet; off by default.
- **[Screenshots](docs/settings.md#screenshots)** to copy, save, open or share.
- **[Settings](docs/settings.md)** for all of it, by keyboard or mouse, in English or German, with [Windows Update](docs/settings.md#windows-update), a [health check](docs/settings.md#health)
  and [good tools for Windows](docs/settings.md#software-and-tools).
- **[Updates](docs/install.md#updates)** with one button, and a way back to the version before.

## For the terminal: mado

At home in the terminal? The command `mado` does what Settings does:

```powershell
mado help                         # all commands; mado bar /? explains one
mado theme tokyo-night
mado windows gap 12
mado tasks "Tea in 5 min"
mado update                       # Madomakase, your programs and Windows; asks which
```

It is there after the installation, in every new terminal. [All about it](docs/mado.md).

## Privacy and security

- **No telemetry, no account.** Once a day Madomakase asks GitHub for a newer version; that can be switched off. Everything else goes online only when you
  start it: [the whole list](docs/privacy.md). YASB, Flow Launcher and the other programs it installs have their own rules.
- **Errors** are written down on your PC only, without names, files or addresses, and are shared only if you choose to. *Logging* in Settings > Feedback switches that off.
- **Passwords** are never asked for, except for calendars and a server for your tasks, if you connect them. Those are kept in Windows Credential Manager.
- **Downloads** are compared with their checksum wherever there is one.
- **GlazeWM's port:** GlazeWM takes commands on a port of your own PC without checking who asks. The setup blocks that port for the web browsers on your PC;
  [what that covers, and what it does not](docs/privacy.md).

## Uninstall

*Windows Settings > Apps > Installed apps > Madomakase > Uninstall*, or `uninstall.cmd` in a clone, or

```powershell
irm https://raw.githubusercontent.com/badger2k/madomakase/main/uninstall.ps1 | iex
```

A window asks what to remove. Windows goes [back to how it was](docs/uninstall.md) before the first installation, and your settings are backed up first.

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
| [Noto Sans](https://github.com/notofonts/latin-greek-cyrillic) and [Arimo](https://github.com/googlefonts/Arimo) (optional; Arimo is the font of "Just features and bar") | fonts to choose in Settings | Google, Steve Matteson and contributors | star, contribute |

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
the JetBrainsMono Nerd Font and Arimo (both OFL 1.1), Microsoft's Visual C++ runtime, and the wallpapers named below. The licences and the source code are in it: `madomakase-setup-offline.exe --extract <folder>`, then `offline\licences` and `offline\source`.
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
