# Uninstall

[Back to the README](../README.md)

*Settings > System > Uninstall madomakase*, `mado uninstall`, *Windows Settings > Apps > Installed apps > Madomakase > Uninstall*, `uninstall.cmd` in a clone, or

```powershell
irm https://raw.githubusercontent.com/badger2k/madomakase/main/uninstall.ps1 | iex
```

A window asks what to remove. Ticked is what came with Madomakase; a program that was there before it is not ticked and says so. Windows asks for admin rights once.

**Windows goes back to how it was before the first installation**

- Taskbar, wallpaper, picture of the sign-in screen, accent colour, light or dark mode, Win+L, Win+Q, Win+S, Win+K, Win+O, Win+N, focus follows mouse, animations, mouse pointer, touchpad swipes, notifications and browser colours.
- Windows Update and drivers, and the virtualization switch (Settings > Software and Tools > Virtualization), if you changed them in Settings.
- The wallpapers that the offline setup put in `%LOCALAPPDATA%\madomakase-pictures` are deleted.
- Windows Terminal: colours, font, size, spacing, opacity, window bar and keys. Your profiles and everything else you changed there stay.
- Windows that are open get their corners and borders back, are solid again and come back onto the screen.
- A slide show or Windows spotlight comes back as its last picture; Windows Settings > Personalisation switches it on again.

**Your own configuration from before comes back:** GlazeWM's and YASB's, and the options of Flow Launcher if it stays.

**Deleted:** GlazeWM, YASB, Flow Launcher with its data, Zebar, PowerShell 7 and the JetBrainsMono font, where they came with Madomakase; settings, themes, the themes' wallpapers, fonts loaded in Settings, the plugin in Flow Launcher, passwords of calendars and of the server for your tasks, the speech recognition, that server itself with its lists and your calendar if it was installed on this PC (you can keep it; a last copy goes to your folder for the daily copies, else to `~\madomakase-backup`, and if that fails the server stays), the sandbox of
the AI widget, scheduled tasks, the block for GlazeWM's port, registry entries, earlier versions, the command `mado` and its entry in `Path`, and temporary files. Your settings are backed up to `~\.madomakase-backup\<timestamp>\` first.

**PowerShell profile** (Chris Titus Tech): the one you had before comes back, and Windows Terminal's default. zoxide, oh-my-posh and
Terminal-Icons stay installed. A profile that Madomakase did not set up is not touched.

**These stay:** the daily copies of tasks and calendar; Windows Terminal; programs you installed from Settings (AI agents, LocalSend, UniGetUI, Everything, Docker Sandbox and others); your own pictures, screenshots and saved AI conversations; `madomakase-own` with what you made, `mado-sandbox` with your files; the
backups in `~\.madomakase-backup`. Night Light and the microphones stay as they are now: when all microphones are off, the uninstaller says so.

With [Just features and bar](install.md#just-features-and-bar) there is less to take away; a GlazeWM or Flow Launcher of your own, and their files, are left alone.

Madomakase keeps this record since version 0.8.7. An installation from before that uses its oldest backup instead. What is not known there gets Windows' or the program's default; PowerShell 7 and the font are then not ticked, and Flow Launcher's data stays.

Without the window: `-Quiet` removes what the window would have ticked; `-KeepManager` (GlazeWM), `-KeepYasb`, `-KeepFlowLauncher`, `-KeepShellProfile`,
`-KeepWindowsSettings` and `-KeepFiles` leave parts out.
