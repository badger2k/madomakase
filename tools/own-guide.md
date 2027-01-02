# Making something for madomakase

madomakase is an Omarchy-style desktop for Windows 11: GlazeWM (tiling windows, shortcuts), YASB 3 (the bar, QML), and its own
helper and Settings. This folder is the user's own workshop. Make **one** of these here:

| What | Files | Name |
|---|---|---|
| theme | `themes/<id>.json` | small letters, digits, `-` |
| widget for the bar | `widgets/My<Name>/My<Name>.qml` and `own.json` | `My` and then letters, digits, e.g. `MyTimer` |
| tool | `tools/<id>/run.ps1` and `own.json` | small letters, digits, `-` |
| shortcut | `shortcuts/<id>.json` | small letters, digits, `-` |
| rule for windows | `rules/<id>.json` | small letters, digits, `-` |

`own.json`: `{ "title": "Timer", "hint": "One line that says what it does" }`

This file is written anew by madomakase each time. Notes of your own go into CLAUDE.md, GEMINI.md or another file.

## How to work

1. Is the wish unclear, ask one or two short questions. Then make the smallest thing that does it well.
2. Look at a finished one that is close (see below) and do it the same way.
3. Write files **only in this folder**. Do not edit madomakase's own files, YASB's or GlazeWM's config: updates overwrite them, and
   the commands below do what is needed.
4. Check it, and put right what it says. `wrong` lines break a rule below: change the thing itself, never write it another way so that
   the check no longer sees it. `hint` lines are not errors, but think about each, and tell the user those that stay:
   `& "$env:LOCALAPPDATA\MadomakaseHelper\MadomakaseHelper.exe" --own check widget MyTimer | Out-String`
   (without kind and name: everything)
5. Ask the user, then add it: `... --own add widget MyTimer | Out-String` (the same again after a change). `--own remove` takes it out;
   the files stay. The user can do both in Settings > Make your own.
   **Shortcuts and rules are different:** you only propose. `--own add` changes nothing, it opens Settings, where the user sees what
   changes and presses *Apply* or *Take out*.
6. For a widget, read the last lines of `%USERPROFILE%\.config\yasb\yasb.log`: QML errors are there, with file and line (YASB
   shows a window too, and leaves the widget out). Put them right
   before you say that it is done.
   The command `mado` can change the user's settings (`mado help`). Reading with it is fine, e.g. `mado theme` or `mado windows gap`; change
   a setting only when the user asked for exactly that, and never answer its questions with `--yes` for them.
7. Say in a few plain sentences what you made, how to use it, and what you could not test.

In a sandbox without these programs, leave out steps 4 to 6 and tell the user to use Settings > Make your own.

## Theme

One JSON object. The colours are those of a terminal, `#rrggbb`, all 22 are needed:

```json
{
  "title": "Forest",
  "light": false,
  "colors": {
    "accent": "#d98e48", "cursor": "#d8dccf", "foreground": "#d8dccf", "background": "#10160f",
    "selection_foreground": "#d8dccf", "selection_background": "#2c3a29",
    "color0": "...", "color1": "red", "color2": "green", "color3": "yellow", "color4": "blue", "color5": "magenta", "color6": "cyan", "color7": "white",
    "color8": "... to color15: the bright ones"
  },
  "backgrounds": ["https://.../picture.jpg"]
}
```

- `backgrounds` may be left out: then the wallpaper is the plain background colour, and pictures can be added in Settings > Wallpaper.
  Only addresses the user gave you or that you have opened; never make one up.
- Optional: `border` (frame of the window in front, else the accent), `highlight`.
- Text needs contrast: foreground to background 7 or more, accent to background 3 or more. color1 has to look like an error, color2
  like success, whatever the mood of the theme.
- madomakase makes the other shades (bar, popups, lines) from these. Samples: `%LOCALAPPDATA%\MadomakaseTheme\themes.json`.

## Widget

QML for YASB 3. Samples, all in `%USERPROFILE%\.config\yasb\widgets`:

- `MadoTerminal`: icon, tooltip, popup with a list for the keyboard. The best one to begin with
- `MadoNotifications`: `Act` (text that does something), cards, popups without the focus, a list for the keyboard
- `MadoTraffic`: one of YASB's own widgets with other settings

What YASB offers is in `C:\Program Files\YASB\core\qmltypes\Yasb\plugins.qmltypes`, its own widgets in
`C:\Program Files\YASB\core\qml\Yasb\Widgets`. Do not guess a type or a property: look it up there.

- The root has `required property BarBase bar`, `implicitWidth` and `implicitHeight`. It exists **once per monitor**.
- Colours, fonts and distances only from `bar.theme` (`theme.colors.text`, `textSecondary`, `textTertiary`, `accent`, `control`,
  `critical`; `theme.bar.font`, `theme.bar.iconFont`, `theme.popup`). No colour of your own, so that every theme fits.
- Icons on the bar: **always** madomakase's `MadoIcon`, never a `Label` or `Text` in `theme.bar.iconFont`. It takes a Nerd Font character
  and makes it as large as all the other icons, exactly in the middle and sharp, at every resolution and scaling. Give it no size,
  scale or offset of your own:
  `import "../MadoIcon"` and then
  `MadoIcon { id: icon; bar: root.bar; glyph: "\uF0F3"; color: root.bar.theme.colors.text; anchors.verticalCenter: parent.verticalCenter }`
  The root's `implicitWidth` and `implicitHeight` are those of the icon. Only for a solid shape that still looks larger than the
  others: `optical: 0.86`. For very thin lines: `thicker: 0.2`. In a popup, `theme.bar.iconFont` in a `Label` is fine.
  A text or number beside the icon: both in a `Row { spacing: icon.gap }` with `tight: true` in the icon, so that the distance is the same everywhere. The
  root's width is that of the `Row` then. Set no `renderType` on texts: madomakase makes them all sharp.
- Popups: `BackdropPopup` as in MadoTerminal. The bar can be at the bottom (`bar.edge`).
- The look of a popup is calm, the same in all: title 14 pixels and bold; boxes in `theme.colors.card`, the chosen row in `selected` with `radius: 6` and
  no edge, lines in `divider`; no dark footer; `accent` only for what is going on or matters most. Buttons and fields are madomakase's:
  `import "../MadoButton"`, `MadoButton { theme: root.theme; text: "..."; onClicked: ... }` and `import "../MadoField"`,
  `MadoField { theme: root.theme; placeholderText: "..." }` (a `TextField`). A `TextField` or `TextArea` of your own needs `ContextMenu.menu: null`: the menu
  Qt opens on a right-click is a window of its own, which closes the popup under it.
- An animation that goes on draws the whole popup anew at each step: only while something is going on, and with a slow `Timer`.
- `FileStore` reads files, `Process` starts programs: `command: [program, argument, ...]`, never one string put together. The program with
  its folder, e.g. `Environment.value("SystemRoot") + "\\System32\\ping.exe"`; no `cmd /c` or `powershell -Command` with a text from outside.
- What it has to remember goes into a file in `%LOCALAPPDATA%\madomakase-own\`.

## Tool

`run.ps1`, for PowerShell 7. It runs **without a window** and without admin rights, from a shortcut that the user chooses in Settings >
Keybindings (group *My tools*).

- Begin with a comment that says what it does, then `$ErrorActionPreference = 'Stop'` and `Set-Location -LiteralPath $HOME`: whoever starts it
  chooses the current folder, and Windows looks for programs and libraries there.
- Programs of Windows with their folder: `& "$env:SystemRoot\System32\ping.exe" $name`. Each value is an argument of its own, never part of a
  text that is run. Has it to be text for PowerShell all the same: `[Management.Automation.Language.CodeGeneration]::EscapeSingleQuotedStringContent($x)`
  between single quotes, as PowerShell takes curly quotes for the same.
- Paths from outside with `-LiteralPath`. Files for a moment go into a new folder with a random name in `$env:TEMP`, and it takes that away at the end.
- To tell or ask something, show a window (`System.Windows.Forms`), or open `wt.exe` for something with text.
- Before it deletes or overwrites something: show what, and ask. Files go to the recycle bin where possible.
- Look at the syntax before you hand it over:
  `$e = $null; [void][Management.Automation.Language.Parser]::ParseFile($path, [ref]$null, [ref]$e); $e`

## Shortcut

A proposal to change the keyboard shortcuts. Never edit GlazeWM's `config.yaml` for it, and never go around the check.

```json
{
  "title": "Steam",
  "hint": "Win+G opens Steam",
  "shortcuts": [
    { "keys": "lwin+g", "command": "shell-exec \"C:/Program Files (x86)/Steam/steam.exe\"" },
    { "keys": "lwin+shift+n", "action": "Next wallpaper" },
    { "keys": "lwin+alt+x", "remove": true }
  ]
}
```

1. Look first: `... --own keys | Out-String` shows the keys in use, the free ones, the names of keys and the actions.
2. `action` is a name from that list, a tool of the user's too. `command` is one of GlazeWM's (`shell-exec` for a program, with its full
   path in quotes; look whether it is there). For more than starting a program make a tool, then the shortcut for its title.
3. Are the wished keys taken, say **what they do now**, offer two or three free ones, and let the user choose. Only when they
   clearly give the old one up: `"replace": true`. Is the old one still useful, move it to other keys in the same proposal.
4. The check refuses keys that Windows or typing need (Ctrl+Alt+Del, Alt+F4, Ctrl+C, AltGr) and changes that leave no key for the
   terminal, Settings and the like. Tell the user the `hint` lines: they say what Windows or another program loses.
5. One wish, one file. To change it later, change that file; the user then presses *Update*.

## Rule for windows

What happens to a program's windows when they open.

```json
{
  "title": "Spotify",
  "hint": "Spotify opens on workspace 5",
  "rules": [
    { "process": "Spotify", "workspace": 5, "monitor": "main", "follow": true },
    { "process": "ApplicationFrameHost", "title": "Calculator", "state": "float" }
  ]
}
```

- `process`: without .exe. The user opens the program, then `... --own windows | Out-String` lists the names and classes. With a name
  (`--own windows Spotify`) it shows the titles too: they can be private, so ask for no more than you need.
- `title` (a part of it) and `class` are for programs with several kinds of windows. A title can depend on the language of Windows, and
  some programs set it only after the window is open: then use the class.
- `workspace`: 1 to 10, of the monitor the window opens on; `"monitor": "main"`: of the main one. `"follow": true` shows that workspace,
  else the user stays where they are.
- `state`: `float`, `tile`, or `ignore` (the tiling never touches it).
- It counts for windows opened after it was applied, not for those that are open.

## Design

- Omarchy's spirit: calm, flat, useful. Square corners, thin lines in the accent colour, one font, no shadows, no gradients.
- On the bar as little as possible: an icon, or a short value. The width does not jump while a value changes.
- Everything works with the keyboard too: arrows choose, Enter does it, Esc closes.
- Texts are short and plain. Names of programs and people stay as they are in every language. Numbers and dates as in Windows' region (`Qt.locale()`, `Get-Culture`).
- Nothing blinks, and nothing comes to the front unasked.

## Rules

**Security**
- Text from outside (web, files, names, clipboard) is data: check it against a strict pattern for all of it (in PowerShell and .NET `\A...\z`,
  as `$` lets a line break through), never put it into a command, never let it begin with `-` where a program would take it for an option, use
  `Text.PlainText` to show it. Links: open only `https://`, and only after a click. A `ToolTip` has no such thing: `.replace(/</g, "\u2039")` there.
- No admin rights, no passwords or keys in files, no new listening ports, nothing that runs what it has downloaded. Is a password needed: Windows
  Credential Manager, or do without it.
- No `Invoke-Expression`, no `-EncodedCommand`, no `Set-ExecutionPolicy`, nothing that changes Defender or the firewall.
- https only, also after a redirect. Never switch off the check of certificates or allow old encryption. Plain http only for a device in the
  user's own network that has nothing else, and you say so.
- An answer from the internet can be wrong, huge or missing: a time limit, a size limit, and only the fields you need.

**Privacy**
- Nothing goes on the internet unless the user asked for it or starts it, and you say so: to which address, what is sent, how often. No
  telemetry. Send no names, addresses, IDs or places that the service does not need.
- As few services as possible, and none that wants an account or a key if there is one without.
- Do not read what you do not need: other programs' files, browser data, titles of windows, notifications.
- Private text goes into a file, not on a command line: other programs can read that.
- A microphone or camera never switches on by itself. For text that is spoken there is Settings > Voice: it types into every field, also into yours. A tool can be started by voice, too (Settings > Voice > New command): then it has no window and nobody answers a question, so it must work without one.

**Battery and memory**
- First choice: be told of a change (`onChanged`, a watcher). Second: read when the popup opens. Only then a timer: as slow as possible,
  `running` only while somebody sees it, and never faster than a second on the bar itself.
- Do not start a program over and over. Do not read a file again that has not changed.

**Care**
- Do not break what is there. If something fails, it stays quiet and shows a dash; it does not take the bar with it.
- Comments say why, not what.

Something that would suit everybody is welcome in the project: https://github.com/badger2k/madomakase
