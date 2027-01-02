# The command mado

[Back to the README](../README.md)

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
mado update                       # updates for Madomakase, your programs and Windows; asks which you want
mado list opacity                 # finds settings
```

| Command | What |
|---|---|
| `theme`, `font`, `wallpaper` | list them, choose one; next, own and missing wallpapers |
| `bar`, `tray` | widgets on / off and their place, height, edge, font size; icons in the tray |
| `windows`, `workspaces`, `keys` | gaps, borders, mouse and focus; layouts, tiling, one workspace or several; shortcuts (one that is taken is only replaced after a question) |
| `modes` | tiling on / off and the two modes: `mado modes tiling off` |
| `mac-mode` | `mado mac-mode on`: windows float, and the dock is there; `off` brings back how it was |
| `windows-mode` | `mado windows-mode on`: windows float, and the dock is a taskbar with an app menu; `off` brings back how it was |
| `dock` | the dock: `mado dock on`, `mado dock mode auto-hide`, `mado dock add program spotify`, `mado dock list` |
| `voice` | speak instead of typing: `mado voice install`, `mado voice on`, `mado voice keys f9`, `mado voice where on-the-bar`, `mado voice listen`, `mado voice models`, `mado voice use whisper`, `mado voice command add "good night" mado "caffeine off"`, `mado voice word add "Madomakase" "mado makase"`, `mado voice remove` |
| `terminal` | the page with that name |
| `ai` | your AIs (`mado ai open`, `mado ai open claude`, `mado ai choices +claude`, `mado ai default codex`), the AI widget and its sandbox: `mado ai secure on`, `mado ai secure-folder`, `mado ai secure-more add <folder>` |
| `alarm`, `timer`, `stopwatch` | `mado timer 10 min tea`, `mado alarm every weekday 6:45 work`, `mado alarm stop` for what rings, `mado stopwatch start` |
| `sound`, `mic`, `night`, `awake`, `network`, `vpn` | volume and devices, the sound of notifications (`mado sound notice-sound glass`, `mado sound notice-mute on`), all microphones, night light, keep awake, Wi-Fi, WireGuard |
| `tasks` | to-dos and reminders: `mado tasks "Tea" in 5 min`, `mado tasks "Stand-up" every weekday 9:30`; for the AI: `mado tasks ai "How did the match end?" in 1 h`, `mado tasks answers 1`; the same as on your other devices, now: `mado tasks sync`. `mado remind` still works |
| `sync` | the calendar on your server and the daily copy: `mado sync calendar on`, `mado sync daily-copy on`, `mado sync copy`; files for other apps: `mado sync export [folder]`; who does the tasks for the AI: `mado sync ai-tasks here`; devices are connected in the window: `mado open sync` |
| `calendar` | your events: `mado calendar next`; into the calendar on your server: `mado calendar add "Dentist friday 14:00-15:00"` or `"Mike 29.12. every year 2 days before"`, `mado calendar import file.ics`; search in all years: `mado calendar find dentist`; which calendars are shown; working hours and holidays: `mado calendar holidays DE-BY`, those of any other country `mado calendar import-holidays file.ics` |
| `contacts` | people: `mado contacts find ada`, `mado contacts add "Ada Lovelace" +441234567`, `mado contacts import file.vcf`; first `mado sync contacts on` |
| `notifications`, `feedback` | who shows them; logging |
| `make` | [make your own](ai.md#make-your-own): start it, add, remove, run |
| `update` | [all updates](#all-updates-mado-update): `mado update`, `mado update check`, `mado update programs`; which versions of Madomakase you get: `mado update branch testing` |
| `winupdate`, `software`, `health`, `system` | when Windows gets its updates, UniGetUI, Everything (`mado software everything on`) and WinUtil, check and repair, restarts |
| `open`, `list`, `completion`, `help` | the window, all settings, the Tab key, help |
| `uninstall` | remove Madomakase; asks first, also with `--yes` |

The beginning of a name is enough where only one fits. What cannot be taken back easily asks first; in a script `--yes` answers.
Shortcuts and window rules an agent made are only applied by somebody at the keyboard. It ends with 0 (done), 1 (did not work) or 2
(not understood). A password is only taken from the keyboard. Not in the command, because they need the window: adding calendars, connecting devices for the tasks, and
wallpapers for single monitors.

## All updates: mado update

`mado update` looks for newer versions of three things at once and shows them in one list with numbers. Then it asks which you want: `a` for all, numbers such as `1 3 5-7`, or just Enter for none. Nothing is installed before you answer.

| Part | What | Alone |
|---|---|---|
| Madomakase | from the branch you follow: `mado update branch <releases / testing / dev>` | `mado update madomakase` (installs it without a question) |
| Programs | what winget knows and has a newer version of | `mado update programs` |
| Windows | what Windows Update has for this PC | `mado update windows` |

- **`mado update check`** only looks. It needs no admin rights.
- **Only by number**, never with `a`: drivers, optional updates, new versions of Windows, programs that update themselves, and, with the *Recommended* [profile](settings.md#windows-update), updates of Windows younger than it lets through. Drivers are not shown at all if you switched them off in Settings > Windows Update.
- **Left out:** GlazeWM, YASB and Flow Launcher. Madomakase brings them in the versions it was tested with.
- Each program may ask for admin rights, the updates of Windows ask once for all. The terms of what you choose are accepted for you. A program that is open may be closed or say that it has to be closed first.
- Windows Terminal, PowerShell and Alacritty come after the others, as this may close the terminal you are in, and Madomakase comes last, because its setup starts the bar and GlazeWM again.
- Windows is never restarted by itself: `mado` says when it needs one.
- In a script, `mado update --yes` installs all but those that go only by number.

For the Tab key, put this line into your profile (`notepad $PROFILE`): `mado completion | Out-String | Invoke-Expression`

`mado.exe` is in `%LOCALAPPDATA%\MadomakaseHelper\bin`, which the installer adds to your own `Path`. Terminals that were open before do
not know it yet.
