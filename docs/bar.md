# The bar

[Back to the README](../README.md)

**On this page:** [Tasks for the AI](#tasks-for-the-ai) · [Your tasks on other devices](#your-tasks-on-other-devices) · [Tasks for the AI on other devices](#tasks-for-the-ai-on-other-devices) · [Your calendar on the bar](#your-calendar-on-the-bar) · [LocalSend on the bar](#localsend-on-the-bar) · [Network tools on the bar](#network-tools-on-the-bar) · [Remote PCs on the bar](#remote-pcs-on-the-bar) · [Messages on the bar](#messages-on-the-bar) · [WireGuard tunnels on the bar](#wireguard-tunnels-on-the-bar) · [Changing the bar](#changing-the-bar) · [Launcher: Flow Launcher or Quick Launch](#launcher-flow-launcher-or-quick-launch)

Most widgets are YASB's own, with Madomakase's icons, font and the theme's colours; each opens YASB's popup on a click.
The launcher, the workspaces and the CPU gauge are Madomakase's, on top of YASB's data.

| Widget | Shows | Click | Also |
|---|---|---|---|
| Launcher | magnifying glass | Flow Launcher or [Quick Launch](#launcher-flow-launcher-or-quick-launch) | |
| Workspaces | this monitor's 1-5 always, 6-10 once used; focused filled in the accent colour, shown on an unfocused monitor with an accent line, with windows boxed, without tiling dotted | go there | scroll: the open ones; the resize mode shows as a badge |
| Clock, date | in the Windows regional format | calendar (**Win+Shift+C**) | |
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
| Notifications | a bell, with a dot while there are some | [the list](settings.md#notifications), block an app, clear | right-click: silent. In [Just features and bar](install.md#just-features-and-bar) only what Madomakase itself tells you |
| Network tools | switched off by default | ping, traceroute, DNS, whois, ports (nmap where installed), network scan (devices and their open ports), subnet calculator, speed test, connections, public IP, Wi-Fi, adapters, flush DNS | Enter in the field pings |
| AI | the AI icon | a question to Claude Code, Codex, Gemini CLI or Ollama; the answer appears right there, [also from a sandbox](ai.md#the-ai-widget) | right-click: [open another AI](ai.md#your-ais), middle-click: Settings > AI |
| Power | at the far right | the power menu of Win+Esc, in the corner under the bar | |
| Tasks | left of the clock; a check mark, in the accent colour while something is due | to-dos and reminders: type `Tea in 20 min` or `Stand-up every weekday 9:30`; or [send it to the AI](#tasks-for-the-ai) |  |
| Keyboard layout | switched off by default | installed layouts | |

**Workspaces** can be square, rounded, squircles, circles or pills: Settings > Bar > Shape of the workspaces, or `mado bar workspace-shape circle`. With [only one workspace per monitor](windows.md#workspaces-per-monitor) they are not on the bar.

**After sleep or hibernation** the bar draws itself anew, so that the battery and the others show what is true now.

**Microphone** uses Windows' own mute, for every microphone at once, not only the one in use. One that you plug in while they are off is
switched off, too, and none is ever switched on without your click. A shortcut for it is in Settings > Keybindings ("All microphones off / on").

**Caffeine** ends by itself: after the time you chose, when you sign out, or on battery when that falls below 20 %. Closing the lid
and Sleep in the power menu still work. A shortcut for it is in Settings > Keybindings ("Caffeine on / off").

**Tasks** (Reminders, up to 0.8.10) stay in the middle below the bar until you answer: done, or again in 10 minutes, an hour or a day; the x only hides them, they wait in
the list. While a fullscreen game is in front they wait for its end, and what was due while the PC slept or was off shows when it is back. What is done goes after a
week. **Win+Shift+D** opens the list. In a terminal: `mado tasks "Tea in 5 min"`.

**One line is enough:** `Tea in 20 min`, `Stand-up every weekday 9:30`, `tomorrow 9:00 dentist`. The line below shows what was understood. The time stands at the end or at the start; a
duration needs its "in" (`Run 20 min` stays as it is), and after words like "by", "until" or "next" nothing is taken for a time. If one was meant as text, press Ctrl+T. For the AI a day
alone does not count, as "the weather tomorrow" is its question. English and German words work. Tab shows the buttons for the time and how often (Ctrl+R), if you like those better:
the arrow keys go between them, **Enter** chooses one and makes the task at once, Space only chooses it. With the mouse: the time, then *Add*.

**In the list** (arrow down) the tasks stand under Due, Today, Later and To do; Done is folded, Enter opens it.

| Key | |
|---|---|
| Space | done, or not |
| Enter, Ctrl+E | change it; Esc leaves it as it was |
| 1, 2, 3 | 10 minutes on, 1 hour on, to tomorrow. A to-do gets a time that way |
| Del | remove |
| Ctrl+Z | undo: ticked off, moved, changed or removed in the last ten minutes, step by step |
| any letter | writes something new |

**F11**, or *Full screen* at the top, gives the widget all of the screen below the bar: the list at the left, the task or the AI's answer at the right. *Year* is only there, too: twelve months, and the more there is on a day, the stronger its colour. F11 again makes it small.

**Day, Month, Year** at the top, or **Ctrl+1**, **Ctrl+2**, **Ctrl+3**: *Day* shows the hours with what is at the same time side by side, and a line at the time it is now; *Year* shows twelve small months, stronger in colour the more there is on a day, with the number of events and tasks at each month. Enter goes closer (year, month, day), Backspace back out.
A double-click on an hour makes a new event there, in your own calendar.
The **gear** (Ctrl+,) has the sound, when tasks for the AI start, and your other devices.

### Tasks for the AI

*Send to AI* next to the field, or Ctrl+I, e.g. "How did the match end?" in 1 h, "The weather in Berlin today" every day at 7:00, or "Correct the
texts in my folder". The AI starts by itself at that time, without a time right away, with the tool that answers in the [AI widget](ai.md#the-ai-widget). In [the sandbox](ai.md#the-sandbox) it may do what
Settings > AI allows there: work with the files of its folders, and run commands if that is on. Without the sandbox it can only search the web and read pages. Say the place where it matters: the AI is
not told where you are. In the AI widget, **Ctrl+D** or the clock hands a question over.

- **The answers are kept**, the last 30 of each task, until you remove the task. The newest shows below the bar; the x puts it away for later. In the list, *Answers*, the right arrow or Ctrl+O shows them all: Left and
  Right go through them, *Copy* takes one along, and *Go on in the AI widget* asks further.
- **Missed**, because the PC was off, asleep or without a network: the task starts as soon as that is over, one that repeats only once. *Ask me*, behind the gear of the widget, makes it wait for
  your click instead (`mado tasks missed ask`). *Run now*, or Ctrl+Enter, starts any of them by hand. Without a network it tries again when Windows says that the network has changed, and every 15 minutes.
- **Paused**: behind the gear of the widget, or with Ctrl+P, you choose when tasks for the AI may start. *Not during games*, as it is at first: not while a game, a video or another program has all of the
  screen, but two minutes after it. *Paused*: none, until you switch them on again. *On*: always. What was due meanwhile starts then, one that repeats only once. *Run now* starts one all the same, and one
  that is at work already goes on. A game in a window, or one that you switched away from, does not count: use *Paused* there. In a terminal: `mado tasks pause <on | off | games>`.
- **When it does not work** for another reason, it is tried twice more within six minutes, then the notice says why. A task that may change files and failed after more than a minute is not tried again by itself.
  It has 10 minutes, or 30 where it may change files.
- A task that repeats runs each time, also when you did not read the last answer. Each one counts towards the limits of your AI account.

Ollama can do them, too, but knows nothing new, as it cannot search the web. In a terminal: `mado tasks ai "The weather in Berlin today" every day 7:00`, `mado tasks answers 1`.

### More about the bar

**Right-click on the bar**, where no widget is: its settings, a screenshot, Task Manager, and loading the bar anew or ending it. How see-through the
bar is stands in Settings > Bar > Transparency; the workspaces follow it, its popups stay solid.

### Your tasks on other devices

> **Use a server of your own only at home or over a VPN, such as WireGuard or Tailscale.** Never open its port to the internet in your router: then anybody could try to get in.

**Settings > Sync Devices** shows what is connected at the top, and below it a guide for each kind of device. Start with the PC that is the server:

- **This PC is the server.** For people without a server: one button puts [Radicale](https://radicale.org), free and open source, on this PC, after one question for admin rights, and connects this PC to it, with a calendar of your own if you like. Best on a PC that is
  always on. *Remove* takes all of it away again, and so does the uninstaller.
- **Connect another PC.** Copy the code on a PC that is connected, paste it on the other one under *Connect this PC*, done. Or without a code: address, name and password of a server or service.
- **Connect a phone.** Android with the free app [Tasks.org](https://tasks.org), and DAVx5 for the calendar: the page shows the address, name, password and fingerprint to type or compare. Each has a *QR code* for the phone's camera, so there is nothing to type: copy the text there and paste it into the app. *DAVx5 in one step* is one code with all of it, and DAVx5 opens with them. The codes are made on this PC. One with the password goes away when you leave the page.

About the server on your PC:

- It answers on port 5232, encrypted and with a password that madomakase makes up. Windows' firewall lets in only your home network and VPNs, and only where Windows calls the network *private*.
- It runs in an account of Windows with few rights, which does not see your files. Only the tasks and your calendar are on it. Its files come from python.org and pypi.org and are compared with checksums that are in madomakase.
- Its certificate is its own, so an app on the phone asks once whether to trust it: compare the fingerprint. A PC that got the code trusts exactly this certificate and no other.
- **The code and the password open your tasks and your calendar**: whoever has them can read and change them. Copied ones stay out of the clipboard's history. If one gets into wrong hands or a phone is lost: *New password*.
- Radicale that you installed yourself is not touched; connect to it as to any other server.

The list can be the same on all your PCs and on a phone. It is off until you connect a server: Nextcloud, Fastmail, mailbox.org, Radicale on a PC of
your own, or any other that knows CalDAV with tasks. If a calendar of yours comes from such a server, one click takes the same account. iCloud, Google, Outlook and Proton do not give
their tasks to other programs. On Android the free app Tasks.org shows and changes the same list.

- A change goes out after a few seconds, and what other devices changed comes in when you open the widget, else every 15 minutes (30 on battery), not during a game. Now: the button
  behind the gear, or `mado tasks sync`. Without a network everything works as before, and it catches up afterwards.
- The text, the time and whether it is done are taken over each by itself. If two devices change the same one, the later change counts.
- What another app adds to a task, such as notes, subtasks or a priority, stays there untouched, but the widget does not show it. A task that repeats in a way the widget has no button
  for, such as every second week, comes along and goes on that way; hourly ones and other odd rules stay out.
- **Tasks for the AI stay on the PC where you made them**, unless you give them [a list of their own](#tasks-for-the-ai-on-other-devices). Your ordinary tasks never go to the AI.
- *Disconnect* leaves the tasks where they are, on both sides.

**A calendar, too.** The switch *A calendar of your own* adds [a calendar of your own](#your-calendar-on-the-bar) on the same server. The code takes it along to your other PCs.

**Contacts, too.** The switch *Contacts* adds [an address book](#contacts-on-the-bar) on the same server.

**Export for other apps.** *Export* writes everything into a new folder, for when you want to use it elsewhere. The tasks can be exported without a server, too. In the terminal: `mado sync export [folder]`.

| File | For |
|---|---|
| `madomakase-calendar.ics` | Google Calendar, Outlook, Apple, Proton, Nextcloud, Thunderbird and most others. Google takes 1 MB at once, so many events become several files: import one after the other |
| `madomakase-tasks.ics`, `madomakase-ai-tasks.ics` | Nextcloud, Thunderbird and other apps that know tasks. Those for the AI have their last answer in the notes |
| `madomakase-tasks.csv` | the open tasks for Todoist (at most 300 in one file), or for a spreadsheet. A repetition that Todoist has no simple words for is there only once |
| `madomakase-contacts.vcf` | your contacts, for Google Contacts, Outlook, Apple, Proton, Nextcloud, Thunderbird and phones |

Google Tasks and Microsoft To Do have no import for such files. Calendars of the internet are not in the export: they are where they come from. The files are not encrypted.

**A daily copy.** *Daily copy* writes the tasks and the calendar as .ics files, and the contacts as a .vcf file, into a folder you choose, once a day, and keeps the last 14 days. `mado sync copy` makes one now. They are not encrypted, so choose a folder that only you can open.
To bring something back, import such a file: what is missing comes back, what is there is not changed. Before the server on this PC is removed, by the guide or the uninstaller, a last copy is made; if that fails, the server stays.

### Tasks for the AI on other devices

Ask your AI from the phone, and read its answers on every device. It is off at first. With your tasks on a server as above, **Settings > Sync Devices > Tasks for the AI** has three choices:

- *Stay on this PC*: as before.
- *This PC does them*: for **one** PC, best one that is always on. It makes a second list called **AI** next to your other one, and looks there once a minute (every 5 minutes on battery, not during a game).
- *Another PC does them*: for your other PCs, such as a notebook. *Send to AI* puts the task into the list, and the answer comes back into the Tasks widget.

On the phone, write a task into the list AI, in Tasks.org for example. Without a time the AI starts right away, with one at that time, and what you write in the notes goes along with the question. **The answer stands in the
notes of the same task**, below a line with the date, and the task stays open until you tick it off. One that repeats shows its newest answer there; the PC that does them keeps the last 30.

- **How soon you see it** is up to the app on the phone: Tasks.org looks at the server about once an hour by itself (that is fixed in the app), when you open it and it has not looked for 5 minutes, and at once when you pull its list down. Then it rings and shows the answer in the notification, at the earliest one to two minutes after the answer. Let Android run the app without battery limits, or it looks less often.
- **Only the web, unless you allow more.** Whoever can write to the list can ask your AI something. So for a task from another device it can only search the web (in the sandbox also read pages, if your home network is closed there): no files, no commands,
  whatever Settings > AI allows, and at most 10 such tasks start in an hour. The same goes for a task of this PC whose words were changed on another device. The other tasks of this PC keep their rights.
- **Files and commands for tasks from other devices** is a switch of its own on the PC that does them, off by default. Switched on, they may do what Settings > AI allows in the sandbox: its folders, and commands if they are on there. If your server answers for the AI widget, it decides that, and the switch is not there.
  Only in the sandbox: without it they stay with the web. Think of a lost phone before you do that: whoever gets into the list can then read, change and delete what is in those folders. The limit of 10 in an hour stays.
- **Your questions and the answers are on that server** then, readable for whoever runs it. When the AI could not answer, only that is said there; the reason stays in the Tasks widget of the PC that does them.
- If two PCs are set to do them, both say so after a while.

In a terminal: `mado sync ai-tasks <off | here | there>`. Files and commands can only be allowed in Settings.

## Your calendar on the bar

A click on the time or the date, or **Win+Shift+C**, shows the month. With a calendar connected in **Settings > Sync Devices** it shows your events, too: dots on the days,
and below the events of the day you click and the next ones.

**With your tasks.** While the Tasks widget is on the bar, the tasks with a time are in the calendar as well: a dot in the colour of the text on their days, and in the list between the events. The circle ticks one off, *Undo* takes that back.
One that repeats is on all its days; one of every day gets a dot only on the next. *+ Task* opens the Tasks widget for the day you chose: "Dentist 14:00" is then on that day, without a time it is at 9:00.
Without a time or a day a task is not in the calendar. Off: Settings > Calendar > Tasks in the calendar, or `mado calendar tasks off`.

**Today's events in the Tasks widget.** They stand under *Today*, between your tasks, until they are over. *Remind me*, or Enter, makes a task that rings 15 minutes before. Off: behind the gear, or `mado tasks events off`.
Events stay events and tasks stay tasks: nothing is copied between the two by itself, so your phone does not show it twice. Only a task that you make with *Remind me* has the time and name of the event in it, and goes to your other devices like all tasks if they are connected.

**Keys.** The line at the bottom shows the ones that count now; `?` or `F1` lists all of them.

**A calendar of your own**, without a service on the internet: one of your PCs keeps it for all your devices. Set up the server in [Settings > Sync Devices](#your-tasks-on-other-devices) and leave *A calendar of your own* switched on. Then:

- *+ Event* above the list, or `mado calendar add`: "Dentist friday 14:00-15:00", "Lunch tomorrow 12:30 for 45 min", "Holiday 3.8. - 14.8.". Below the line you see what was understood. Without a time it is a whole day, without a day the one you chose.
- **With the mouse** (Day, Week, Month):

  | Do | What happens |
  |---|---|
  | drag an event | another time, another day, in a team another person; on the strip at the top it becomes a whole day |
  | drag its upper or lower end | it starts or ends at another time |
  | hold Ctrl while dragging | a copy; **Alt**: to 5 minutes instead of 15; **Esc**: it stays where it was |
  | draw on empty hours, or over days of the month | a new event for that time |
  | draw with the right button, or with Shift | blocked time: hatched, and other apps show you as busy |
  | right-click | a menu: move, colour, notice, copy, cut, make it blocked time, write to the people, remove; on an empty place new, block, insert |

- A click on an event changes it or takes it out. *Undo* (Ctrl+Z) takes back the last 50 changes, Ctrl+Y does them again.
- **Events that repeat:** every day, on working days, every week (on the days you choose), every 2 weeks, every month, every year, with or without a last day. Or in words: `Standup every weekday 9:30`, `Gym every 2 weeks tuesday 18:00`. A change asks if it is for this one, for this one and those after it, or for all of them. A rule that madomakase cannot offer itself, such as "the last friday", is kept as it is.
- **Place, people, notes:** below the line. *With* finds your [contacts](#contacts-on-the-bar); then their address can be the place, *Write to them* opens your mail app, and their card shows the next events with them. Guests that another app invited are shown and stay on the event, but nobody is told what you change here.
- If something else is on at that time, the form says so.
- **Colours:** the row of dots below the line gives an event one of nine colours, or that of the calendar. It is stored in the usual way (`COLOR`), so other apps show it if they know that; many phone apps only know one colour for each calendar.
- **Birthdays:** *Repeats: every year*, or in words: `Mike 29.12. every year`.
- **A notice before it:** press *10 min*, *1 hour*, *1 day*, *1 week*, write another one into the small field (`3 days`), or put it at the end of the line: `Dentist friday 14:00 90 min before`. For whole days it comes at 9:00, a day or more before or on the day itself. The line below shows
  when. The notice stands in the Tasks widget until you answer it, *+10 min* works as for a task, and it is there after a game or after the PC was off, unless the event is over. It is an alarm of the event itself, so a calendar app on the phone can ring, too, and alarms set there ring here.
- On an Android phone the app DAVx5 puts it into the calendar app you have; the guide shows how. What you write there is on the bar the next time you open the calendar.
- *Import* takes an .ics file, or the .zip that Google Calendar gives under *Export*. Guests are left out.
- Madomakase sends no invitations and no mails. Away from home your devices reach the calendar only over your VPN.

**F11**, or the sign at the top, gives the calendar all of the screen below the bar: the events and tasks are written into the days, and the list of the chosen day is at the right. F11 again makes it small.

**Search.** Just type, or press **Ctrl+F**. It looks through titles and places of events, and through tasks with a time; accents and capital letters do not matter. Enter or a click goes to the day. What the bar has is found at once, that is the months around today;
*Search all years* asks your calendars for the rest, as does `mado calendar find dentist`. Your words are not sent: the server gives the events, and your PC compares them. A series stands there once, with its next date.

If your server is a **Madomakase Server**, its page *Categories* gives the colours a meaning ("red = Doctor"), and *Lists* makes further calendars of your own, such as *Family*. Here they are offered in the form and in the menu of an event (*Category*, *In the calendar*).

**Working time.** The page *Working time* of a Madomakase Server sets the business hours of each day of the week, in a team also other ones for single persons, the holidays of one of the 16 German states, and days off of your own. Then the calendar

- shades the time outside of the hours, in the calendar with others in the column of each person, and starts the day with them;
- shows holidays and days off with their name, in red;
- says so in the form if an event is on such a day or outside of the hours. It can be saved all the same. In a team that is about what the others see, not about private events;
- leaves these days out of events on *Working days*, if that is switched on there: five years ahead, for events that you make from then on.

The holidays are worked out on your PC, for every year, without the internet. A phone gets them as a calendar of its own if that is switched on.

**Keys**, much as in the Tasks widget:

| Where | Keys |
|---|---|
| Days | arrows; Page Up / Page Down or Ctrl+Left / Right for the months (in *Year*: years); Home for today; Enter for the hours of the day, Backspace back |
| List | **Tab** goes into it and back; Up / Down; Enter changes an event of your own calendar, Del removes it; **Alt+arrows** move it, with Shift its end; Ctrl+C / X / V copy, cut, insert; the menu key or Shift+F10 opens its menu; Space ticks off a task |
| Hours of a day | Up / Down through what is on the day, or through the hours; Left / Right for the day before and after; Enter, Space and Del as in the list |
| Writing an event | Down or Tab to the fields and buttons, arrows between them; Enter on a button chooses it and saves, Space only chooses; Ctrl+Enter saves from the notes; Esc cancels |
| Everywhere | **Ctrl+N** new event, **Ctrl+B** blocked time, **Ctrl+Z** / **Ctrl+Y** undo and redo, **Ctrl+T** new task for the day, **Ctrl+F** or just typing for the search, Ctrl+1 / 2 / 3 / 4 for Day, Week, Month, Year (that one on all of the screen), F5 to fetch again, F11 for all of the screen |

A double-click on a day of the month makes a new event, too.

**Calendars of the internet** are only read. Connect them, and take them out again, in **Settings > Sync Devices > Show a calendar of the internet**; which of them the bar shows is in **Settings > Calendar**:

- **CalDAV**: Nextcloud, iCloud, Fastmail, mailbox.org and any other server. Use an app password where there is one.
- **An .ics address**: Google (*Secret address in iCal format*), Outlook (*Publish a calendar*), Proton (*Share with anyone*), holidays and so on. Google and
  Outlook offer CalDAV only with a sign-in Madomakase does not have, so this is the way for them.

Madomakase asks the server when you open the calendar or the Tasks widget and what it has is older than 15 minutes (one minute for your own calendar), or with *Fetch again*; only
your own calendar is also looked at together with your tasks, every 15 minutes, for its notices. Events of other calendars ring only if you make a task of them. It reads last month up to half a year ahead, your own calendar up to a year and a half; another month or year is fetched when you turn to it. Repeating events by hour, week number or day of the year show only their first one.

## A team

If the server of your devices is a **Madomakase Server** that is set to a team, the calendar, the tasks and the contacts are for all of you. Paste the code that you got in **Settings > Sync Devices > Connect this PC**; nothing else has to be set.

The three widgets then have two sides, at the top or with `Ctrl+Tab`. Each one remembers which was open.

- **Just for me:** your own calendar, tasks and contacts, calendars of the internet and tasks for the AI. Only you see them.
- **With others:** the work of all. Each one has a work calendar and work tasks; all in the team see them, and add, change and remove entries for each other. **Company** is one calendar and one address book for all. A number at the name of a side says how many tasks are due there.
- **The calendar with others** opens with the day: a column for each person and one for the company, with when, what and where. The colour says what kind of event it is; what the colours mean stands below, and is set on the server (page *Categories*). `Tasks` or `Ctrl+Shift+T` shows the work tasks as well. A double click in a column makes an event there. With the keys: Down goes to the entries, Left and Right to the next person.
- **For** in the Tasks widget (`Ctrl+G`) and in the form of a new event says for whom; at first that is you. With several people each one gets a task of their own to tick off, and the event stands in the calendar of each. A new task from a colleague shows a notice.
- In the Tasks widget your own work comes first, then each of the others; a click on a name folds it. Only your own tasks ring.
- Below the calendar stands whose calendars are shown; a click on a name leaves one out, on this PC only.
- Tasks for the AI are always private.

A server that does the tasks for the AI (its page *Tasks for the AI*) says so in the code: then your list for the AI is done there, in a sandbox of your own, also while your PC is off.

In a terminal: `mado team`, `mado tasks "Call the supplier" --for bob`. On a phone DAVx5 and Tasks.org show the same calendars and lists. The one who runs the server could read its files, private ones, too.

## Contacts on the bar

People with their numbers, addresses and birthdays, in an address book on your own server. It is off until you switch on *Contacts* in **Settings > Sync Devices**, or type `mado sync contacts on`; for that the PC has to be connected to [a server](#your-tasks-on-other-devices) that knows contacts (CardDAV), such as the one madomakase sets up, or Nextcloud. Then a new icon is on the bar.

- **Find:** just type a name, a number, a company, or a word of an address or note. Enter opens the contact. There Enter copies a number or address, or writes a mail; *Call* gives the number to the app that Windows has for calls, such as Phone Link.
- **Write:** Ctrl+N makes a new one, Ctrl+E changes it, Del removes it, Ctrl+Z takes that back until you close the popup. Several numbers get a comma between them: `mobile +49 171 1234567, work 030 5550`.
- **In the calendar:** birthdays stand on their days, with the age if the year is known. Off: Settings > Calendar > Birthdays of your contacts. They are only shown there, not written into your calendar.
- **With events and tasks:** *+ Event* and *+ Task* start one with the name. An event or task with the full name of a contact in it has a small person next to it: a click there, or **Ctrl+K**, opens the contact.
- **On other devices:** the code for another PC takes the contacts along, and on Android DAVx5 puts them into the phone's own contacts app.
- **From another app:** *Import* in Settings > Sync Devices, or `mado contacts import file.vcf`. Who is there already stays as they are.

What another app stored with a contact and madomakase does not show, such as a picture, stays there untouched. In a terminal: `mado contacts`, `mado contacts find ada`, `mado contacts add "Ada Lovelace" +441234567`.
The popup has no shortcut of its own at first; give it one with [Make your own](ai.md#make-your-own) > *Shortcut*.

## LocalSend on the bar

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

## Network tools on the bar

**Network tools** is switched off at first (Settings > Bar). It shows this PC's addresses, gateway and DNS servers and runs
the tools on a host name or address; the output appears as it comes and can be copied. Most of them are done by MadomakaseHelper
itself. Only three ask outside this PC, and only when clicked: *Public IP* (Cloudflare's trace page), *Speed test*
(speed.cloudflare.com, about 35 MB) and *Whois* (the whois servers). *Ports* uses nmap where it is installed, else it checks the
37 most used ports.

## Remote PCs on the bar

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

## Messages on the bar

New messages from **WhatsApp**, **Signal** and **Telegram** in one list, one row for each chat. Enter or a click opens the chat in its
program, right-click puts the message away. Below them are your contacts: Enter on one, type a text, Enter again, and the chat opens in
WhatsApp or Telegram with the text in it. **You send it there.** Signal's links take no text, so there only the chat opens. For somebody new type
the number with its country code (+49 ...) or, for Telegram, *@name*; **Ctrl+S** saves it with a name. A shortcut for the popup: Settings > Keybindings.

- The programs have to be installed, signed in and running; Settings > Software and Tools installs them. Madomakase does not sign in to anything, and has no access to your chats.
- What shows here is what the program tells Windows for its notifications: no older messages, nothing from muted chats, and only as much of the text as the program shows there.
- **Telegram** draws its own notifications at first. Switch on in it: Settings > Notifications > *Use Windows notifications*.
- With Settings > Notifications on *Nobody* there are no new messages here, either, and a program blocked there is left out.

## WireGuard tunnels on the bar

With [WireGuard for Windows](https://www.wireguard.com/install/) installed, the network popup lists its tunnels with a
switch each. Only administrators may see and switch them, so the first time there is an **Allow** button (one UAC prompt).
It creates a task that can do just two things, list the names of the tunnels and switch one that WireGuard already has; any
program you run could then switch them too. As in WireGuard's own window, turning one on turns the others off, unless its
`MultipleSimultaneousTunnels` option is set. New tunnels are added in WireGuard. The uninstaller removes the task, or
`Set-VpnAccess.ps1 -Sid <your SID> -Restore` as admin.

## Changing the bar

Which widgets show, where and in which order is set in **Settings > Bar**; colours follow the theme. Spacers
(Settings > Bar > Add spacer) add the typed number of pixels between two widgets. Drag the rows to move them; the bar changes when you
press Apply (Ctrl+S).

The icons on the bar are drawn by `MadoIcon`: it measures each symbol, makes all of them equally large, and centers them on the pixels of the
monitor, whatever its resolution and scaling. Widgets of your own can use it, too; *Make your own* does it by itself.

All popups share one look: quiet shades that the helper mixes from the theme's background and text (so they fit light and dark themes), the accent colour
only for what matters, and round buttons and fields (`MadoButton`, `MadoField`). YASB's own popups get the same shades.
Their texts come in the chosen language through `MadoWords`.

**Without the graphics card:** the processor draws the bar, not the graphics card. It looks the same, needs 40 to 90 MB less
memory and wakes the processor less often (measured with an NVIDIA card: 10 instead of 27 times a second), which is good for a laptop's battery. *Settings > Bar > Draw without the graphics card* switches that off.
Programs started with YASB's own Quick Launch may then draw without the card, too; those from Flow Launcher do not. The setting is one line in YASB's
`.env`; whatever else is in that file stays as it is, and a line of your own for `QSG_RHI_PREFER_SOFTWARE_RENDERER` counts more.

To change more of a widget than Settings offers, edit its file in `~\.config\yasb\widgets\Mado...` (all options:
`yasbc addons install <widget>`, e.g. `Volume`, writes them to a file to copy from). An update keeps
your changes; `MadoTime`, `MadoDate`, `MadoTray`, `MadoQuickLaunch`, `MadoTerminalKey`, `MadoSpacer...`, `config.yaml`, and Madomakase's layout
and theme are written from Settings and the theme.

## Launcher: Flow Launcher or Quick Launch

**Settings > Bar > Launcher** sets what Win+Space, Win+S and the launcher icon open:

- **Flow Launcher** (default): a program of its own, with plugins. Win+Space shows the running one directly, in about 0.1 s.
  It also finds the pages of Madomakase Settings by their names: type `update` for Madomakase Updates and Windows Update. With the word `mado` in front it shows nothing else: `mado` lists all pages, `mado bar` finds one, and `mado gaps` also looks at what is on them. This is a small plugin of Madomakase that runs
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
