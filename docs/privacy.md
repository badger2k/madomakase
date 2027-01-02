# Privacy and security

[Back to the README](../README.md)

Madomakase has no telemetry and no account. What it sends over the internet: the daily question to GitHub for a newer version
([updates](install.md#updates)), downloads you start (setup, updates, the offline setup, wallpapers, fonts, the speech recognition, programs you install with a button, through winget, and WinUtil from GitHub each time you open it), `mado update`, which asks winget's sources and Windows Update for newer versions when you type it, the network tools when you use them (the speed test and "public
address" ask Cloudflare, whois asks the whois servers), your questions to the AI service you choose, with the clipboard's text or the screenshot when you ask about those, the server of a calendar you connect, when you open the calendar or the Tasks widget (there not if its events are switched off), turn to a month or year further away or search all years (the words you search for stay on your PC), the server you connect your tasks to (after each change, when you open the widget and every 15 minutes; about once a minute if this PC does the tasks for the AI from a list there; nothing goes there until you connect one), a [calendar of your own](bar.md#your-calendar-on-the-bar) on that same server when you switch it on (looked at with your tasks, for its notices), python.org and pypi.org when you install a server for your tasks on this PC, and the web page of a chat or
mail service when you pick it under **Share** in a screenshot (you paste the picture there yourself). On a PC without winget the setup gets it from
Microsoft and GitHub. All of that is encrypted (https, TLS 1.2 or newer), but not the network tools ping, trace, DNS and whois, for which there is no such thing.
No program of Madomakase waits for connections from other PCs, with one exception that is off until you press *Install* in Settings > Sync Devices: the [server for your tasks](bar.md#your-tasks-on-other-devices). It has an account of Windows with few
rights, https and a password, and Windows' firewall lets in only your home network and VPNs. Use it only at home or over a VPN, and never open its port in your router.
LocalSend does, in your home network, while it is open, and its own tool for the time of a transfer or
a search for devices from the widget. The programs it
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
in the popup or all in Settings > AI, where keeping them can be switched off), the address book of the Remote widget, your alarms and timers (`timers.json`), your tasks and reminders (`reminders.json`) with the answers of the AI (`task-answers`; removing a task deletes them) and the events of your calendars
(`calendar.json`) and your [contacts](bar.md#contacts-on-the-bar) (`contacts.json`), which go only to the server you connected. The [daily copy](bar.md#your-tasks-on-other-devices) of tasks, calendar and contacts, if you switch it on, lies unencrypted in the folder you choose; uninstalling leaves it there. The only passwords kept are those of [calendars](bar.md#your-calendar-on-the-bar) and of the [server for your tasks](bar.md#your-tasks-on-other-devices) you connect, and secret .ics addresses: in Windows Credential Manager,
where Windows encrypts them for your account, never in a file. They go only to that server, over https. Removing the calendar or disconnecting the tasks deletes them, and so does uninstalling with its settings.
In [Just features and bar](install.md#just-features-and-bar) the bell keeps what Madomakase told you (the last 30, a week at most) in `own-notices.json` on this PC: titles of tasks and events, and the start of an answer of the AI. *Clear* empties it, and it is in no backup.

Conversations that went on in a terminal, up to 0.8.9, stay in *Documents > AI conversations* until you delete them.
For answers in the AI popup, Claude Code can search the web, and gets no tools that run commands or change files, and none of the services (MCP) you connected with it (only in a sandbox it can do more, when you switched that on,
with files in a folder you chose). Codex runs no commands there either, and is in its read-only sandbox. Gemini CLI is started in its normal mode, in which it refuses commands and changes to files when nobody can be asked; rules and services (MCP) you set up for it still count. Antigravity CLI gets bans for commands, files, pages and services, which count more than what you allowed it, and what it keeps of the question is deleted after the answer. A task that you sent to the AI goes online by itself at the time you set, or when the PC is back, to the tool that answers in the popup, with that time and the time you wrote it down. In the sandbox it may then
do what Settings > AI allows there; else Claude Code can only search the web and read pages, no files, and Codex runs no commands. With [the sandbox](ai.md#the-sandbox) Claude Code and Codex do not run on your PC at all. Docker's program for
that has its own account. Its usage data to Docker and its error reports are switched off by madomakase with your first question in the sandbox (`sbx settings set telemetry.disabled false` switches them on again, and it stays that way).

**Voice.** The [speech recognition](voice.md), off until you install it in Settings > Voice, works on your PC: what you say is sent nowhere and kept nowhere. The microphone is only open while you hold the keys, or between two presses. With the Voice widget on the bar, what was done ("New task: buy milk") stands in a file in Madomakase's folder for the seconds that the bar shows it, then the file is deleted. Text that is only typed is never in it.
The models are fetched from GitHub and Hugging Face, and the part that runs Whisper from NuGet, with the button or `mado voice install`; nothing is looked for by itself. A question you speak to the AI, and a marked text you want changed, go to your AI like one you type. Your own voice commands do only what you wrote down for them: open something, type a text, press keys, run mado or a tool of yours, or ask the AI. A web page is opened by your browser.

**Usage data of others.** What madomakase starts is told to send none: Claude Code, Codex and Gemini CLI for each answer in the AI popup and each task (in a terminal of your own they go on as you set them up), Docker Sandbox as above, and PowerShell 7
(`POWERSHELL_TELEMETRY_OPTOUT`, for your account). Your questions themselves still go to the service that answers them. Not in madomakase's hands is what Windows, winget and programs you install from Settings send.
Antigravity CLI has no switch for that from outside: type `agy`, then `/config`, and switch *Enable Telemetry* off; that counts for your Google account.

**Questions for admin rights** (UAC): Windows leaves them behind other windows, blinking on the taskbar, when the program that asks has no window in front. Madomakase brings such a question to
the front, once, not while you type and not over a game. The answer stays yours, and Windows' own settings for it are not changed. Off: Settings > Windows > *Questions for admin rights to the front*.

**One thing to know about GlazeWM:** other programs control it over a port on your own PC (127.0.0.1:6123), and it does not
check who asks. A web page could use that to start programs, once you allow it access to **other apps and services on this
device**. So the setup has Windows block that port for the web browsers on your PC (`tools/Set-PortGuard.ps1`, one filter per
browser, with admin rights). This does not depend on GlazeWM's version, so its updates do not undo it. For a browser you
install later, **Settings > Health** shows a **Block** button, and the next setup or update does it too. Not covered: browsers
from the Microsoft Store or Scoop, whose folder changes with each version, and web pages shown inside other programs. There,
choose **Block** when a website asks for that access. Uninstalling removes the filters. Programs on your PC can reach the port, too, also those of
another person who is signed in at the same time: switch users only on a PC you share with people you trust.
