# Themes

[Back to the README](../README.md)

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

- **Web browsers** follow the theme once you switch it on, in the setup or in **Settings > Themes > Theme web browsers**.
  Off again, the colour and the Firefox stylesheets are removed. Up to 0.9.3 it was on by default; an update keeps it as it is. Chromium-based browsers read the colour from a
  per-user policy, and Windows lets only administrators write policy keys, on purpose: policies can also
  force-install extensions, set a proxy or switch off Safe Browsing. So the first time it is needed (installer or
  the switch) one UAC prompt lets your account set values in just these keys (no subkeys, no permission changes;
  `tools/Grant-BrowserPolicyAccess.ps1`). A program running as you could then also set the other policies of these browsers,
  and make them install an extension from the Chrome Web Store; that is the trade-off, and why it is off by default. Firefox and its
  relatives need none of this. With browser theming off in the installer, keys an earlier run opened up are made admin-only
  again (`Grant-BrowserPolicyAccess.ps1 -Sid <your SID> -Revoke`, as admin). Like any policy, the colour makes the
  browser show "Managed by your organisation" and locks its own theme setting while set.
- **Firefox / LibreWolf**: the theme is a stylesheet imported into your `userChrome.css` (your own rules there are
  kept); `user.js` gets `toolkit.legacyUserProfileCustomizations.stylesheets = true` so Firefox loads it.
- **Font**: Settings > Themes > Font changes the bar, Madomakase's windows, Windows Terminal and Flow Launcher at once. There are Segoe UI,
  the font of Windows, 18 [Nerd Fonts](https://www.nerdfonts.com), and any other Nerd Font that is on your PC. One that is missing is fetched from
  the Nerd Fonts releases on GitHub, checked against GitHub's checksum and installed for your account only, without admin
  rights. The icons on the bar stay JetBrainsMono's, so that they keep their size. In Segoe UI, Noto Sans and Arimo the letters are not
  equally wide, which a terminal needs: Windows Terminal and Alacritty get Cascadia Code with them. Noto Sans comes as single files, checked
  against madomakase's own checksums, because GitHub's archive with it has 591 MB.
- New Omarchy themes: run `tools/Update-ThemeList.ps1` (PowerShell 7 and git) to regenerate `themes/themes.json`. It reads
  Omarchy's release branch, then `dev`, then the next version, so newer themes such as Solitude and Starship are
  included, and takes their wallpapers from omarchy-themes-backgrounds where Omarchy itself has none.
