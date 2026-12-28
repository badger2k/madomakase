// madomakase: Tasks (up to 0.8.10: Reminders): to-dos, reminders, and tasks for the AI. A click opens the list; a line is typed in, with or without a time, once or again and again.
// When it is time, a small window in the middle below the bar of the main monitor shows it until it is answered: done, or later.
//
// The list is reminders.json in MadomakaseHelper's folder, kept by Remind.cs, which also has the timer and the sound. What is typed
// goes there in a file, not on a command line. Here the file is looked at every 10 seconds, sooner only when something gets due.
// MadomakaseHelper.exe --remind popup (Win+Shift+D) opens and closes the list.
//
// One can also be sent to the AI ("ai" in the list): the helper starts it when it is time, with the tool that answers in the AI widget,
// and it is shown with the answer. The earlier answers are in task-answers\<id>.json; the popup reads them when somebody opens them.
// The AI widget hands a question over in reminders-draft.txt, the calendar (MadoCalendar.qml) a day: "day:2026-12-29".
//
// Today's events of the calendars (calendar.json, Calendar.cs) stand between today's tasks. They are only read, when the popup opens; a
// click, or Enter, makes a task of one that rings 15 minutes before it.
//
// The keys go to one of three places: the field (what is typed, also with the time in it: split), the list (Space, Enter, 1, 2, 3, Del; any
// letter goes back to the field), and the text of an answer. In full screen the list is at the left and the one chosen at the right.
// What was ticked off, moved or taken out can be undone for ten minutes (steps); it is only kept in here, not on the disk.
pragma ComponentBehavior: Bound

import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import Yasb
import Yasb.Bar
import Yasb.Common
import "../MadoIcon"
import "../MadoSides"
import "../MadoField"
import "../MadoButton"

Item {
    id: root

    required property BarBase bar
    // madomakase's words in the language chosen (Lang.cs); empty: English
    readonly property var words: {
        try {
            const path = folder + "words.json"
            return FileStore.exists(path) ? JSON.parse(FileStore.read(path)) : {}
        } catch (e) {
            return {}
        }
    }
    function t(s: string): string { return words[s] ?? s }

    readonly property var theme: bar.theme
    readonly property var colors: theme.colors
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\"
    readonly property bool mainMonitor: Qt.application.screens.length > 0 && Qt.application.screens[0].name === Screen.name

    property var items: []
    property bool busy: false           // a fullscreen game is in front
    property bool sound: true
    property bool askMissed: false      // a missed task for the AI waits for a click
    property string pause: "games"      // when tasks for the AI do not start: never, games (a program in fullscreen), always
    readonly property var pauses: ["never", "games", "always"]
    property var sync: ({})             // the list is on a server, too: { on, at, error } (RemindSync.cs)
    property bool aiOff: false          // Settings > AI > Disable all AI features: nothing about it here, either
    // files and commands for them: Settings > Sync Devices
    readonly property string farText: sync.files === true ? t("from another device: also with files and commands, as the sandbox allows") : t("from another device: only with the web")
    readonly property bool elsewhere: sync.ai === "there"      // another PC does the tasks for the AI
    readonly property bool aiHere: !aiOff && (aiName !== "" || elsewhere || items.some(i => i.ai))
    property string seen: ""
    property double now: Date.now()

    // ---- the others in a team (Team.cs). Two sides (MadoSides.qml): what is private, with the tasks for the AI; and the work of all, one's
    // own first, then each of the others in a group of its own
    readonly property bool withOthers: sides.others
    function here(item: var): bool { return !item.who === !withOthers }
    onWithOthersChanged: {
        if (editing !== "" || forAi)
            blank()
        whom = [withOthers ? me : ""]
        unfolded = {}
        chosen = ""
        reading = ""
        readEvents = ""
        lookEvents()
        lookToday()
    }
    property string me: ""              // what oneself is called there; "": no team
    property var team: []
    readonly property var others: team.filter(p => !p.me)
    readonly property var ours: items.filter(i => !i.who || i.who === me)
    property string readTeam: ""
    function lookTeam(): void {
        const path = folder + "team.json", text = me !== "" && FileStore.exists(path) ? FileStore.read(path) : ""
        if (text === readTeam)
            return
        try {
            team = text === "" ? [] : JSON.parse(text).people ?? []
            readTeam = text
        } catch (e) {
            // half written: next time
        }
    }
    function named(login: string): string { return team.find(p => p.login === login)?.name ?? login }
    // who the new task is for: logins; on the private side only "", oneself
    property var whom: [""]
    function forWhom(login: string, only: bool): void {
        const on = whom.includes(login)
        const next = only || editing !== "" ? [login] : on ? whom.filter(w => w !== login) : whom.concat([login])
        whom = next.length === 0 ? [me] : next
    }
    // a single colleague instead of oneself: the first click on one means that
    function pressWhom(login: string): void {
        if (login !== me && whom.length === 1 && whom[0] === me)
            whom = [login]
        else
            forWhom(login, false)
    }

    readonly property var ringing: ours.filter(i => i.rang && !i.done).sort((a, b) => a.due - b.due)
    readonly property var asking: ours.filter(i => i.ai && !i.rang && !i.done && (i.state === "asking" || i.tries > 0 || i.offline || i.held))     // the AI is, or will be soon once more
    readonly property var coming: ours.filter(i => i.due > 0 && !i.rang && !i.done && !asking.includes(i)).sort((a, b) => a.due - b.due)
    // midnight. Not "now" itself: the list would be made anew each second
    readonly property double nextDay: { const d = new Date(now); return new Date(d.getFullYear(), d.getMonth(), d.getDate() + 1).getTime() }
    property var unfolded: ({})         // the groups that can be opened: those that are done, and the colleagues
    readonly property string doneHead: "#done"
    function open_(id: string): bool { return unfolded[id] ?? (id !== doneHead) }
    readonly property var rows: {
        const list = []
        const group = (name, of) => {
            if (of.length > 0)
                list.push({ head: name }, ...of.map(i => ({ id: i.id, item: i })))
        }
        group(t("Due"), ringing.concat(asking).filter(here))
        // events and tasks in the order of the day; what is all day, or goes on since yesterday, comes first
        const today = events.map(e => ({ id: e.id, event: e, at: e.at })).concat(coming.filter(i => here(i) && i.due < nextDay).map(i => ({ id: i.id, item: i, at: i.due })))
        if (today.length > 0)
            list.push({ head: t("Today") }, ...today.sort((a, b) => a.at - b.at))
        group(t("Later"), coming.filter(i => here(i) && i.due >= nextDay))
        group(t("To do"), ours.filter(i => here(i) && i.due === 0 && !i.done))
        group(t("Answers"), ours.filter(i => here(i) && i.done && answered(i)).sort((a, b) => b.done - a.done))
        for (const p of withOthers ? others : []) {
            const of = items.filter(i => i.who === p.login), id = "#" + p.login
            // open, unless somebody closed it
            if (of.length > 0)
                list.push({ id: id, head: p.name, count: of.filter(i => !i.done).length }, ...(open_(id) ? of.sort((a, b) => (a.done ? 1 : 0) - (b.done ? 1 : 0) || (a.due || 9e15) - (b.due || 9e15)).map(i => ({ id: i.id, item: i })) : []))
        }
        const finished = ours.filter(i => here(i) && i.done && !answered(i)).sort((a, b) => b.done - a.done)
        if (finished.length > 0)
            list.push({ id: doneHead, head: t("Done"), count: finished.length }, ...(unfolded[doneHead] ? finished.map(i => ({ id: i.id, item: i })) : []))
        return list
    }

    // ---------------------------------------------------------------- today's events
    property bool showEvents: true
    property bool calendars: false      // one is connected
    property double fetched: 0          // when the server was asked
    property string readEvents: ""
    property var nearEvents: []         // of today and tomorrow, as somebody may be up at midnight
    property var events: []             // what is left of today
    readonly property var event: events.find(e => e.id === chosen) ?? null

    function lookEvents(): void {
        const path = folder + "calendar.json"
        const text = FileStore.exists(path) ? FileStore.read(path) : ""
        const today = new Date().toDateString()
        if (text === "" || today + text === readEvents)
            return
        try {
            const o = JSON.parse(text), day = new Date(), list = []
            const from = new Date(day.getFullYear(), day.getMonth(), day.getDate()).getTime(), until = new Date(day.getFullYear(), day.getMonth(), day.getDate() + 2).getTime()
            for (const a of o.accounts ?? [])
                for (const e of a.events ?? []) {
                    if (withOthers ? e.who !== me && e.who !== "company" : e.who)
                        continue                    // a colleague's, or one of the other side
                    const s = new Date(e.s).getTime(), end = new Date(e.e).getTime()
                    if (s < until && Math.max(end, s + 1) > from)
                        list.push({ id: "@" + s + " " + end + " " + e.t + " " + e.k, from: s, to: end, day: e.d === true, title: e.t || t("No title"), place: e.p ?? "", color: e.c ?? "" })
                }
            calendars = (o.accounts ?? []).length > 0
            fetched = new Date(o.at ?? 0).getTime()
            nearEvents = list.filter((e, i) => list.findIndex(x => x.id === e.id) === i)      // the same one from two accounts
            readEvents = today + text
        } catch (e) {
            // half written: next time
        }
    }

    // one that is over leaves the list; without an end it stays a quarter of an hour
    function lookToday(): void {
        const date = new Date(now), from = new Date(date.getFullYear(), date.getMonth(), date.getDate()).getTime()
        const list = !showEvents ? [] : nearEvents.filter(e => e.from < nextDay && Math.max(e.to, e.from + 900000) > now && (e.to > from || e.from >= from)).slice(0, 30)
            .map(e => Object.assign({ at: e.day || e.from < from ? 0 : e.from }, e))
        if (JSON.stringify(list) !== JSON.stringify(events))
            events = list
    }

    function clock(time: real): string { return new Date(time).toLocaleTimeString(Qt.locale(), Locale.ShortFormat) }
    function eventTime(e: var): string {
        return e.day ? t("all day") : e.at === 0 ? (e.to > nextDay ? t("all day") : t("until") + " " + clock(e.to)) : clock(e.from) + (e.to > e.from ? " \u2013 " + (e.to > nextDay ? "..." : clock(e.to)) : "")
    }
    // the task for one: 15 minutes before, or when it starts if that is sooner; 0: too late, or all day
    function bell(e: var): double { return !e || e.at === 0 || e.from <= now ? 0 : e.from - 900000 > now ? e.from - 900000 : e.from }
    function bellText(e: var): string { return (clock(e.from) + " " + e.title).substring(0, 200).trim() }
    function belled(e: var): var { return !e ? null : items.find(i => !i.done && i.due > 0 && i.text === bellText(e)) ?? null }
    function ring(e: var): void {
        if (bell(e) > 0 && !belled(e))
            ask({ do: "add", text: bellText(e), due: Math.round(bell(e)), repeat: "", ai: false })
    }

    // the other PC is asked, and has not answered yet
    function waits(item: var): bool { return item?.ai === true && item.away === true && !item.done && item.state === "" && item.due <= now }

    // has answers that can be read (one from before 0.8.11 has only the last, in the list itself)
    function answered(item: var): bool { return item?.ai === true && (item.count > 0 || (item.answer ?? "") !== "" && item.state !== "failed") }

    // ---------------------------------------------------------------- the answers of one task, in place of the list
    property string reading: ""         // its id. In full screen it is empty: there the one chosen in the list is beside it
    property var answers: []            // the newest first
    property int page: 0
    property string loaded: ""          // which ones these are, to read the file only when it is another one
    readonly property var read: items.find(i => i.id === (big ? chosen : reading)) ?? null
    readonly property var answer: answers[page] ?? null
    readonly property bool atReader: big ? reader.activeFocus : reading !== ""
    onReadChanged: {
        if (read)
            load()
        else if (reading !== "" && !big)
            back()
        else
            unload()
    }

    function stored(item: var): var {
        const path = folder + "task-answers\\" + item.id + ".json"
        let list = []
        try {
            if (FileStore.exists(path))
                list = JSON.parse(FileStore.read(path)).answers ?? []
        } catch (e) {
            // half written: the last one is in the list
        }
        return list.length === 0 && item.answer && item.state !== "failed" ? [{ at: item.at, by: item.by, text: item.answer, task: item.text }] : list
    }

    function load(): void {
        const which = read.id + " " + (read.at ?? 0) + " " + (read.count ?? 0)
        if (which === loaded)
            return
        loaded = which
        page = 0
        answers = answered(read) ? stored(read) : []
    }

    function unload(): void {
        loaded = ""
        page = 0
        answers = []
    }

    function open(item: var): void {
        if (!answered(item))
            return
        if (big)
            chosen = item.id
        else
            reading = item.id
        ask({ do: "read", id: item.id })
        Qt.callLater(() => reader.forceActiveFocus())
    }

    function back(): void {
        if (reading !== "")
            chosen = reading
        reading = ""
        enter()
    }

    // clears: a second press on Del for one with answers takes it out
    property string sure: ""
    function remove(item: var): void {
        if (!item)
            return
        if (answered(item) && sure !== item.id) {
            sure = item.id
            return
        }
        sure = ""
        remember([item], true)
        ask({ do: "remove", id: item.id })
    }

    // ---------------------------------------------------------------- undo: how tasks were before, the last ten minutes
    property var steps: []

    function remember(of: var, gone: bool): void {
        const before = of.filter(i => i).map(i => ({ item: i, place: items.findIndex(x => x.id === i.id), answers: gone && i.ai ? stored(i) : [] })).sort((a, b) => a.place - b.place)
        if (before.length > 0)
            steps = steps.slice(-19).concat([{ at: Date.now(), items: before }])
    }

    function undo(): void {
        const last = steps[steps.length - 1]
        if (!last)
            return
        steps = steps.slice(0, -1)
        ask({ do: "undo", items: last.items })
        chosen = last.items[0].item.id
        if (last.items[0].item.done && !answered(last.items[0].item))
            unfolded = Object.assign({}, unfolded, { [doneHead]: true })
    }

    function clear(): void {
        remember(ours.filter(i => here(i) && i.done && !answered(i)), true)
        ask(me === "" ? { do: "clear" } : { do: "clear", work: withOthers })
    }

    // to another time: some minutes on, or 1440 to tomorrow at the same time (a to-do: at 9)
    function put(item: var, minutes: int): void {
        if (!item)
            return
        let to = Math.max(Date.now(), item.due) + minutes * 60000
        if (minutes === 1440) {
            const date = new Date(item.due > 0 ? item.due : Date.now()), today = new Date()
            if (item.due === 0)
                date.setHours(9, 0, 0, 0)
            if (date.getTime() < nextDay)
                date.setFullYear(today.getFullYear(), today.getMonth(), today.getDate() + 1)
            else
                date.setDate(date.getDate() + 1)
            to = date.getTime()
        }
        remember([item], false)
        ask({ do: "later", id: item.id, to: Math.round(to) })
    }

    // the one chosen with the keyboard or under the mouse; "": none
    property string chosen: ""
    readonly property var order: rows.filter(r => r.id).map(r => r.id)
    property int place_: 0              // of the chosen one, for when it is gone
    // later: while the new list is worked out a task that goes to another group is in none of them for a moment
    onOrderChanged: Qt.callLater(settle)
    function settle(): void {
        if (chosen !== "" && !order.includes(chosen)) {
            // the next one, but not on to those that are done
            const first = order.findIndex(id => id.startsWith("#")), left = first < 0 ? order : order.slice(0, first)
            chosen = left[Math.min(Math.max(0, place_), left.length - 1)] ?? ""
        } else if (chosen !== "") {
            place_ = order.indexOf(chosen)
        }
        if (list.activeFocus)
            chosen === "" ? field.forceActiveFocus() : show_()
    }
    onChosenChanged: {
        sure = ""
        if (chosen !== "")
            place_ = order.indexOf(chosen)
    }
    readonly property var current: items.find(i => i.id === chosen) ?? null

    property string editing: ""         // the id of the one that is changed
    property string repeat: ""
    property bool forAi: false          // what is typed is sent to the AI
    property string aiName: ""          // who answers it; "": nobody, or AI is off
    property bool aiKnown: false        // false: it was just switched on again
    property double aiSeen: 0
    readonly property string aiGlyph: "\u{f1719}"
    property bool more: false           // the rows for the time and how often are shown
    property bool options: false        // the settings behind the gear
    property bool literal: false        // the time in the text belongs to the text
    readonly property var inText: literal || when.text !== "" ? null : split(field.text, forAi, now)      // the time that is in the text
    readonly property string words_: inText ? inText.text : field.text.trim()
    readonly property string often: inText && inText.repeat !== "" ? inText.repeat : repeat
    readonly property var due: inText ? parse(dayed(inText.when), often, now) : parse(dayed(when.text), repeat, now)      // null: not understood, 0: without a time
    property string onDay: ""           // the day chosen in the calendar, as 2026-12-29: for what is typed without one of its own
    function dayed(s: string): string {
        s = s.trim()
        if (onDay === "" || s !== "" && !/^((at|um) \d{1,2}(:\d{2})?|\d{1,2}:\d{2}|((at|um) )?\d{1,2}(:\d{2})? ?(am|pm|uhr))$/i.test(s))
            return s
        if (s === "") {
            // nine o'clock; today the next full hour that is not too near
            const next = new Date(now + 1800000)
            s = onDay !== Qt.formatDate(new Date(now), "yyyy-MM-dd") ? "9:00" : next.getHours() < 23 ? (next.getHours() + 1) + ":00" : ""
        }
        return s === "" ? "" : onDay + " " + s
    }
    readonly property var repeats: [{ id: "", name: t("Once") }, { id: "daily", name: t("Every day") }, { id: "weekdays", name: t("Weekdays") }, { id: "weekly", name: t("Every week") }, { id: "monthly", name: t("Every month") }]

    function look(): void {
        now = Date.now()
        if (popup.visible)
            lookToday()
        if (steps.length > 0 && now - steps[steps.length - 1].at > 600000)
            steps = []
        const path = folder + "reminders.json"
        const text = FileStore.exists(path) ? FileStore.read(path) : "{}"
        if (text === "" || text === seen)
            return
        try {
            const o = JSON.parse(text)
            items = (o.items ?? []).filter(i => i)
            busy = o.busy === true
            sound = o.sound !== false
            showEvents = o.events !== false
            askMissed = o.missed === "ask"
            pause = pauses.includes(o.pause) ? o.pause : "games"
            sync = o.sync ?? {}
            me = o.me ?? ""
            seen = text
        } catch (e) {
            // half written: next time
        }
    }

    // which AI tool answers (AiLaunch.cs writes it down)
    function lookAi(): void {
        try {
            const path = folder + "ai.json"
            const o = FileStore.exists(path) ? JSON.parse(FileStore.read(path)) : {}
            aiKnown = o.off === true || o.providers !== undefined
            aiOff = o.off === true
            aiName = (o.providers ?? []).find(p => p.id === o.answer)?.name ?? ""
        } catch (e) {
            // half written: next time
        }
    }

    // an answer without the signs of Markdown, for the small places
    function plain(text: string): string {
        return text.replace(/\r/g, "").replace(/\[([^\[\]]+)\]\(https?:[^\s()]*\)/g, "$1").replace(/\*\*|__|`+/g, "").replace(/^#{1,6}\s+/gm, "").replace(/^(\s*)[-*]\s+/gm, "$1\u2022 ").replace(/\n{3,}/g, "\n\n").trim()
    }

    // what was asked for while the helper is still busy with the last one waits
    property var asks: []

    function ask(what: var): void {
        asks = asks.concat([what])
        flush()
    }

    function flush(): void {
        if (doer.running || asks.length === 0)
            return
        if (FileStore.write(folder + "reminders-ask.json", JSON.stringify({ asks: asks }))) {
            asks = []
            doer.run()
        }
    }

    // ---------------------------------------------------------------- times, as in Remind.cs (When): change both
    function parse(text: string, again: string, from: double): var {
        let s = text.toLowerCase().replace(/[\s,]+/g, " ").trim()
        if (s === "")
            return again === "" ? 0 : null
        s = (" " + s + " ").replace(/ (at|um) (\d{1,2}) $/, " $2:00 ").replace(/ (half an hour|einer halben stunde) /, " 30 min ").replace(/ (an?|one|einer|einem) (hour|stunde|day|tag|week|woche) /, " 1 $2 ")
        s = s.replace(/ (at|in|on|um|am(?= [^\d ])) /g, " ").replace(/ (at|um) /g, " ").trim()
        const later = minutes => minutes > 0 ? from + minutes * 60000 : null
        let m = s.match(/^(\d{1,4}) ?(m|min|mins|minutes?|minuten)?$/)
        if (m)
            return weekday(later(Number(m[1])), again)
        m = s.match(/^(\d{1,3}) ?(h|hours?|std|stunden?)( ?(\d{1,2}) ?(m|min|minutes?|minuten)?)?$/)
        if (m)
            return weekday(later(Number(m[1]) * 60 + Number(m[4] ?? 0)), again)
        const today = new Date(from)
        m = s.match(/^(\d{1,3}) ?(d|days?|tag(?:en?)?|w|weeks?|wochen?)$/)
        if (m) {
            const days = Number(m[1]) * (m[2][0] === "w" ? 7 : 1)
            return days > 0 ? weekday(new Date(today.getFullYear(), today.getMonth(), today.getDate() + days, today.getHours(), today.getMinutes()).getTime(), again) : null
        }

        let y = today.getFullYear(), mo = today.getMonth(), d = today.getDate(), named = false, week = false
        const iso = s.match(/^(\d{4})-(\d{1,2})-(\d{1,2})( |$)/), dots = s.match(/^(\d{1,2})\.(\d{1,2})\.(\d{4})?( |$)/)
        m = iso ?? dots
        if (m) {
            const day = Number(iso ? m[3] : m[1]), month = Number(m[2]) - 1
            let year = iso ? Number(m[1]) : m[3] ? Number(m[3]) : y
            if (dots && !m[3] && (month < mo || month === mo && day < d))
                year++
            const real = new Date(year, month, day)
            if (year < 2000 || real.getMonth() !== month || real.getDate() !== day)
                return null
            y = year
            mo = month
            d = day
            named = true
        } else {
            m = s.match(/^([^\d ]{2,})( |$)/)
            if (m) {
                const word = m[1].replace(/\.$/, "")
                if (word === "tomorrow" || word === "morgen") {
                    d++
                } else if (word !== "today" && word !== "heute") {
                    const names = day => [Qt.locale("en_US"), Qt.locale()].map(l => l.dayName(day, Locale.LongFormat).toLowerCase())
                    const at = [0, 1, 2, 3, 4, 5, 6].findIndex(i => names((today.getDay() + i) % 7).some(n => n.startsWith(word)))
                    if (at < 0)
                        return null
                    d += at
                    week = true
                }
                named = true
            }
        }
        if (named)
            s = s.substring(m[0].length).trim()
        if (s === "")
            s = "9:00"
        m = s.match(/^(\d{1,2})(:(\d{2}))? ?(am|pm|uhr)?$/)
        if (!m)
            return null
        let hour = Number(m[1])
        const minute = Number(m[3] ?? 0)
        if (m[4] === "am" || m[4] === "pm") {
            if (hour < 1 || hour > 12)
                return null
            hour = hour % 12 + (m[4] === "pm" ? 12 : 0)
        }
        if (hour > 23 || minute > 59)
            return null
        let result = new Date(y, mo, d, hour, minute)
        if (result.getTime() <= from) {
            if (named && !week)
                return null
            result = new Date(y, mo, d + (week ? 7 : 1), hour, minute)
        }
        return weekday(result.getTime(), again)
    }

    // The time in a text: "Tea in 20 min", "Stand-up every weekday 9:30", "tomorrow 9:00 dentist". As in Remind.cs (Split), where it says what counts
    // and what does not: change both. null: there is none.
    readonly property var grammar: {
        const locales = [Qt.locale("en_US"), Qt.locale()], all = [0, 1, 2, 3, 4, 5, 6], sign = s => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")
        const both = of => of(locales[0]).concat(of(locales[1]))          // no flatMap in Qt
        const names = both(l => all.map(d => sign(l.dayName(d, Locale.LongFormat).toLowerCase()))).join("|")
        const clock = "(?:(?:at|um) )?(?:\\d{1,2}:\\d{2}(?: ?(?:am|pm|uhr))?|\\d{1,2} ?(?:am|pm|uhr))|(?:at|um) \\d{1,2}"
        const day = "today|tomorrow|heute|morgen|" + names + "|\\d{4}-\\d{1,2}-\\d{1,2}|\\d{1,2}\\.\\d{1,2}\\.(?:\\d{4})?"
        const span = "in (?:\\d{1,4} ?(?:m|min|mins|minutes?|minuten)|\\d{1,3} ?(?:h|hours?|std|stunden?)(?: ?\\d{1,2} ?(?:m|min|minutes?|minuten)?)?|\\d{1,3} ?(?:d|days?|tag(?:en?)?|w|weeks?|wochen?)|(?:an?|one|einer|einem) (?:hour|stunde|day|tag|week|woche)|half an hour|einer halben stunde)"
        const often = "every day|every weekday|every week|every month|on weekdays|jeden tag|jede woche|jeden monat|t\u00e4glich|werktags|(?:every|jeden) (?:" + names + ")", alone = "daily|weekdays|weekly|monthly"
        const whole = s => new RegExp("^(?:" + s + ")$")
        return {
            shorts: both(l => all.map(d => ({ find: new RegExp("(^| )" + sign(l.dayName(d, Locale.ShortFormat).replace(/\.$/, "")) + "\\.?(?= (?:at |um )?\\d)", "g"), name: l.dayName(d, Locale.LongFormat) }))),
            before: new RegExp("(^| )(?:on|am) (?=" + day + ")", "g"),
            span: whole(span), day: whole(day), often: whole(often), clock: whole(clock),
            dayClock: new RegExp("^(" + day + ") (" + clock + ")$"), clockDay: new RegExp("^(" + clock + ") (" + day + ")$"),
            oftenClock: new RegExp("^(" + often + "|" + alone + ") (" + clock + ")$"), clockOften: new RegExp("^(" + clock + ") (" + often + "|" + alone + ")$"),
            open: /(?:^| )(?:for|until|till|by|from|since|before|after|the|this|next|last|of|and|or|to|every|f\u00fcr|bis|von|seit|vor|nach|ab|der|den|dem|die|zum|zur|zu|und|oder|n\u00e4chsten?|letzten?|diesen?|jeden)$/
        }
    }

    function split(text: string, ai: bool, from: double): var {
        const g = grammar, word = text.replace(/\s+/g, " ").trim().split(" ")
        for (const end of [true, false])
            for (let n = Math.min(6, word.length - 1); n > 0; n--) {
                let said = (end ? word.slice(-n) : word.slice(0, n)).join(" ")
                for (const s of g.shorts)
                    said = said.replace(s.find, "$1" + s.name)
                said = said.toLowerCase().replace(/,+$/, "").replace(g.before, "$1")
                let when = "", often = "", m
                if (g.span.test(said))
                    when = said
                else if ((m = said.match(g.dayClock)))
                    when = m[1] + " " + m[2]
                else if ((m = said.match(g.clockDay)))
                    when = m[2] + " " + m[1]
                else if ((m = said.match(g.oftenClock)))
                    [often, when] = [m[1], m[2]]
                else if ((m = said.match(g.clockOften)))
                    [often, when] = [m[2], m[1]]
                else if (g.often.test(said))
                    [often, when] = [said, "9:00"]
                else if (g.clock.test(said) || !ai && (end ? g.day.test(said) : /^(tomorrow|morgen)$/.test(said)))
                    when = said
                else
                    continue
                let again = ""
                if (often !== "") {
                    again = /^(every day|daily|jeden tag|t\u00e4glich)$/.test(often) ? "daily" : /weekdays?$|^werktags$/.test(often) ? "weekdays" : /month|monat/.test(often) ? "monthly" : "weekly"
                    if (again === "weekly" && !/^(every week|weekly|jede woche)$/.test(often))
                        when = often.replace(/^\S+ /, "") + " " + when                  // every friday
                }
                const rest = (end ? word.slice(0, -n) : word.slice(n)).join(" ").replace(/^[ ,;:-]+|[ ,;:-]+$/g, "")
                if (rest === "" || end && g.open.test(rest.toLowerCase()) || !(parse(when, again, from) > 0))
                    return null
                return { text: rest, when: when, repeat: again }
            }
        return null
    }

    // "every weekday" said for a Saturday starts on Monday
    function weekday(time: var, again: string): var {
        if (time === null || again !== "weekdays")
            return time
        const date = new Date(time)
        while (date.getDay() === 0 || date.getDay() === 6)
            date.setDate(date.getDate() + 1)
        return date.getTime()
    }

    function days(time: real): int {
        const a = new Date(now), b = new Date(time)
        return Math.round((new Date(b.getFullYear(), b.getMonth(), b.getDate()) - new Date(a.getFullYear(), a.getMonth(), a.getDate())) / 86400000)
    }

    function shown(time: real): string {
        const date = new Date(time), clock = date.toLocaleTimeString(Qt.locale(), Locale.ShortFormat), n = days(time)
        return n === 0 ? clock : n === 1 ? t("Tomorrow") + " " + clock : n === -1 ? t("Yesterday") + " " + clock
            : (n > 0 && n < 7 ? date.toLocaleDateString(Qt.locale(), "ddd") : date.toLocaleDateString(Qt.locale(), Locale.ShortFormat)) + " " + clock
    }

    // the same in a way that parse understands
    function typed(time: real): string {
        const date = new Date(time)
        return (days(time) === 0 ? "" : Qt.formatDate(date, "yyyy-MM-dd") + " ") + Qt.formatTime(date, "HH:mm")
    }

    function repeated(id: string): string {
        if (id === "rule")
            return t("Repeats")           // in a way that another device chose
        return id === "" ? "" : repeats.find(r => r.id === id)?.name ?? ""
    }

    // ---------------------------------------------------------------- what the popup does
    function add(): void {
        now = Date.now()
        // what is missing gets the cursor
        if (words_ === "" || due === null) {
            (words_ === "" ? field : when).forceActiveFocus()
            return
        }
        const was = editing
        if (was !== "")
            remember([items.find(i => i.id === was)], false)
        ask({ do: was === "" ? "add" : "change", id: was, text: words_, due: Math.round(due), repeat: due === 0 ? "" : often, ai: forAi, for: team.length > 0 && !forAi ? whom : [] })
        blank()
        if (was !== "" && order.includes(was)) {
            chosen = was
            list.forceActiveFocus()
        } else {
            field.forceActiveFocus()
        }
    }

    function blank(): void {
        field.text = ""
        when.text = ""
        repeat = ""
        editing = ""
        onDay = ""
        forAi = false
        more = false
        whom = [withOthers ? me : ""]
        literal = false
    }

    // how often; without a time it is at nine
    function choose(id: string): void {
        if (inText && inText.repeat !== "")
            apart()
        repeat = id
        more = true
        if (id !== "" && when.text === "" && !inText)
            when.text = "9:00"
        else if (id === "" && when.text === "9:00")
            when.text = ""
    }

    // one of the buttons for the time
    function choose_(time: string): void {
        if (inText)
            apart()
        when.text = time
    }

    // A button is pressed for what the text says, too: the button counts, and the text is only the task
    function apart(): void {
        const was = inText
        if (was.repeat !== "")
            repeat = was.repeat
        field.text = was.text
        when.text = was.when
    }

    // ---- the keys in the rows for the time (1) and how often (2), and on the button Add (3)
    function cells(tier: int): var {
        const from = tier === 1 ? times : tier === 2 ? oftens : teamRow, all = tier === 1 ? [when] : []
        for (let i = 0; i < from.count; i++)
            all.push(from.itemAt(i))
        return all
    }

    // the one above or below
    function near(item: Item, tier: int): void {
        const middle = i => i.mapToItem(null, i.width / 2, 0).x, x = middle(item)
        cells(tier).reduce((a, b) => Math.abs(middle(b) - x) < Math.abs(middle(a) - x) ? b : a).forceActiveFocus(Qt.TabFocusReason)
    }

    function cellKey(item: Item, tier: int, pick: var, event: var): bool {
        const key = event.key
        if (event.modifiers & (Qt.ControlModifier | Qt.AltModifier))
            return false
        if (key === Qt.Key_Return || key === Qt.Key_Enter) {
            if (!event.isAutoRepeat) {
                if (pick)
                    pick()
                add()
            }
        } else if (key === Qt.Key_Left || key === Qt.Key_Right) {
            const all = tier === 3 ? [] : cells(tier).filter(i => i)
            all[all.indexOf(item) + (key === Qt.Key_Left ? -1 : 1)]?.forceActiveFocus(Qt.TabFocusReason)
        } else if (key === Qt.Key_Up)
            tier === 1 || !more ? field.forceActiveFocus() : near(item, tier === 3 && teamRow.count > 0 ? 4 : tier === 1 ? 1 : tier === 2 ? 1 : 2)
        else if (key === Qt.Key_Down)
            tier === 1 ? near(item, 2) : tier === 2 && teamRow.count > 0 ? near(item, 4) : enter()
        else if (key === Qt.Key_Escape && editing !== "")
            leave()
        else
            return false
        return true
    }

    // an answer in the AI widget, to go on there; at: which one, 0: the last
    function show(item: var, at: real): void {
        if (!answered(item))
            return
        popup.close()
        ask({ do: "show", id: item.id, at: at })
    }

    function copy(s: string): void {
        clip.text = s
        clip.selectAll()
        clip.copy()
        clip.text = ""
    }

    // ---- the contacts (MadoContacts.qml): one whose name stands in a title
    property var people: []
    property string rawPeople: ""
    function lookPeople(): void {
        const path = folder + "contacts.json", text = FileStore.exists(path) ? FileStore.read(path) : ""
        if (text === rawPeople)
            return
        try {
            people = text === "" ? [] : (JSON.parse(text).items ?? []).map(i => ({ h: i.h, name: i.name, low: i.name.toLowerCase(), birthday: i.birthday })).filter(i => i.low.length > 2)
            rawPeople = text
        } catch (e) {
            // half written: next time
        }
    }
    function person(title: string): var {
        const s = title.toLowerCase(), end = c => c === undefined || !/[\p{L}\p{N}]/u.test(c)
        let best = null
        for (const p of people) {
            const i = s.indexOf(p.low)
            if (i >= 0 && end(s[i - 1]) && end(s[i + p.low.length]) && p.low.length > (best?.low.length ?? 0))
                best = p
        }
        return best
    }
    function openPerson(p: var): void {
        if (!p || !FileStore.write(folder + "contacts-open.txt", p.h))
            return
        popup.close()
        toPerson.restart()
    }

    // a question from the AI popup, a day from the calendar, or "text:" and a name from the contacts
    function draft(): string {
        const path = folder + "reminders-draft.txt"
        const text = FileStore.exists(path) ? FileStore.read(path).replace(/\s+/g, " ").trim() : ""
        if (text !== "")
            FileStore.write(path, "")
        return text
    }

    function tick(item: var): void {
        if (!item)
            return
        remember([item], false)
        ask({ do: item.done ? "open" : "done", id: item.id })
    }

    function edit(item: var): void {
        if (!item)
            return
        blank()
        editing = item.id
        forAi = item.ai === true
        whom = [item.who ?? ""]
        field.text = item.text
        literal = split(item.text, forAi, Date.now()) !== null        // it was meant so
        repeat = item.repeat
        when.text = item.due > Date.now() ? typed(item.due) : ""
        // said for "every day at 9": the next one, or it would be without a time
        if ((item.repeat !== "" || item.rule) && when.text === "")
            when.text = item.first.substring(11)
        more = when.text !== ""
        field.forceActiveFocus()
    }

    function leave(): void {
        const was = editing
        blank()
        chosen = was
        enter()
    }

    // ---- the keys in the list
    function show_(): void {
        const at = rows.findIndex(r => r.id === chosen)
        if (at >= 0)
            list.positionViewAtIndex(at > 0 && !rows[at - 1].id ? at - 1 : at, ListView.Contain)      // with the name of its group
        if (at >= 0)
            list.positionViewAtIndex(at, ListView.Contain)
    }

    function fold(id: string, on: bool): void {
        unfolded = Object.assign({}, unfolded, { [id]: !on })
        // they are below the end of what is seen
        if (!on)
            Qt.callLater(() => list.positionViewAtIndex(rows.findIndex(r => r.id === id), ListView.Beginning))
    }

    function enter(): void {
        if (order.length === 0) {
            field.forceActiveFocus()
            return
        }
        if (!order.includes(chosen))
            chosen = order[0]
        list.forceActiveFocus()
        show_()
    }

    // false: up from the first one, back to the field
    function step(by: int): bool {
        const at = order.indexOf(chosen)
        if (at + by < 0 && at <= 0)
            return false
        chosen = order[Math.max(0, Math.min(order.length - 1, at + by))] ?? ""
        show_()
        return true
    }

    function listKey(event: var): bool {
        const key = event.key, item = current, head = chosen.startsWith("#"), event_ = root.event
        const ctrl = event.modifiers & Qt.ControlModifier, alt = event.modifiers & Qt.AltModifier
        if (ctrl && !alt || alt && !ctrl)
            return false
        if (key === Qt.Key_Down)
            step(1)
        else if (key === Qt.Key_Up)
            step(-1) || (more ? near(oftens.itemAt(0), teamRow.count > 0 ? 4 : 2) : field.forceActiveFocus())
        else if (key === Qt.Key_PageDown)
            step(8)
        else if (key === Qt.Key_PageUp)
            step(-Math.min(8, Math.max(1, order.indexOf(chosen))))
        else if (key === Qt.Key_Home)
            step(-Math.max(0, order.indexOf(chosen)))
        else if (key === Qt.Key_End)
            step(order.length)
        else if (key === Qt.Key_Tab || key === Qt.Key_Backtab)
            field.forceActiveFocus()
        else if (key === Qt.Key_Right && !head)
            open(item)
        else if (key === Qt.Key_Left && !head)
            return true
        else if (event.isAutoRepeat)                              // a key held down must not tick off the whole list
            return true
        else if (head && [Qt.Key_Space, Qt.Key_Return, Qt.Key_Enter, Qt.Key_Left, Qt.Key_Right].includes(key))
            fold(chosen, key === Qt.Key_Left || key !== Qt.Key_Right && open_(chosen))
        else if (key === Qt.Key_Space)
            tick(item)
        else if (key === Qt.Key_Return || key === Qt.Key_Enter)
            event_ ? ring(event_) : item?.done && answered(item) ? open(item) : edit(item)
        else if (key === Qt.Key_Delete)
            head ? chosen === doneHead && clear() : remove(item)
        else if (!head && [Qt.Key_1, Qt.Key_2, Qt.Key_3].includes(key))
            put(item, [10, 60, 1440][key - Qt.Key_1])
        else if (event.text.length > 0 && event.text >= " ") {    // something new is written
            field.forceActiveFocus()
            field.insert(field.length, event.text)
        } else
            return false
        return true
    }

    // The mouse follows the focus into a popup that opens. A task is marked only once the mouse is moved there (as in MadoAI)
    property var rested: null
    function moved(area: Item, mouse: var): bool {
        const at = area.mapToGlobal(mouse.x, mouse.y), was = rested
        rested = at
        return was !== null && (Math.abs(at.x - was.x) > 1 || Math.abs(at.y - was.y) > 1)
    }

    function toggle(): void {
        if (popup.visible) {
            popup.close()
            return
        }
        look()
        lookTeam()
        sides.look()
        lookAi()
        lookEvents()
        lookToday()
        // at most every 15 minutes, as in the calendar
        if (calendars && showEvents && now - fetched > 900000)
            fetch.run()
        // what other devices changed
        if (sync.on && now - (sync.tried ?? 0) > 60000)
            ask({ do: "sync" })
        // that takes a little and seldom changes
        if (now - aiSeen > (aiKnown ? 600000 : 10000)) {
            aiSeen = now
            aiState.run()
        }
        blank()
        reading = ""
        options = false
        unfolded = {}
        rested = null
        lookPeople()
        let question = draft()
        if (/^day:\d{4}-\d{2}-\d{2}$/.test(question)) {
            onDay = question.substring(4)
            question = ""
        }
        // a task for one of the contacts: only its beginning
        const start = question.startsWith("text:") ? question.substring(5).trim() + " " : ""
        if (start !== "") {
            question = ""
            field.text = start
            field.cursorPosition = start.length
        }
        if (question !== "") {
            sides.wanted = false            // the AI works for one person, not for the team
            forAi = true
            field.text = question
            field.cursorPosition = 0
            more = true
        }
        chosen = big && question === "" && onDay === "" ? ringing.find(here)?.id ?? "" : ""
        list.positionViewAtBeginning()
        place()
        popup.open()
        Qt.callLater(() => (question === "" ? field : when).forceActiveFocus())
    }

    // All of the screen below the bar (F11), as in the AI widget. It stays so until F11 again.
    // The list at the left, the one chosen at the right.
    property bool big: false
    readonly property real wide: Math.min(popup.width, 1500)      // lines as wide as the screen are hard to read
    readonly property real side: big ? Math.round((popup.width - wide) / 2) : 0
    readonly property real left_: big ? Math.round(wide * 0.42) : popup.width
    function resize(on: bool): void {
        const was = atReader ? read?.id ?? "" : "", inList = list.activeFocus
        if (on) {
            if (was !== "")
                chosen = was
            big = true
            reading = ""
        } else {
            reading = was
            big = false
        }
        Qt.callLater(() => {
            if (popup.visible)
                root.place()
            if (was !== "")
                reader.forceActiveFocus()
            else if (inList)
                root.enter()
            else
                field.forceActiveFocus()
        })
    }

    function place(): void {
        popup.place(root, bar.edge, theme.popup.gap, "center")
    }

    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: root.t("Tasks")
    Accessible.onPressAction: toggle()

    Component.onCompleted: look()
    Component.onDestruction: popup.hide()

    Process { id: contacter; command: [root.folder + "MadomakaseHelper.exe", "--contacts", "popup"] }
    Timer { id: toPerson; interval: 250; onTriggered: contacter.run() }              // until this popup has given the keyboard back
    Process {
        id: doer

        command: [root.folder + "MadomakaseHelper.exe", "--remind", "do"]
        onChanged: {
            if (running)
                return
            root.look()
            root.flush()
        }
    }

    Process {
        id: fetch

        command: [root.folder + "MadomakaseHelper.exe", "--calendar", "sync"]
        onChanged: {
            if (running)
                return
            root.lookEvents()
            root.lookToday()
        }
    }

    Process {
        id: calendarPage

        command: [root.folder + "MadomakaseSettings.exe", "--page", "calendar"]
    }

    Process {
        id: syncPage

        command: [root.folder + "MadomakaseSettings.exe", "--page", "sync"]
    }

    Process {
        id: aiState

        command: [root.folder + "MadomakaseHelper.exe", "--ai", "state"]
        onChanged: if (!running) root.lookAi()
    }

    Timer {
        interval: popup.visible ? 1000 : root.asking.some(i => !i.held) ? 2000 : Math.max(500, Math.min(10000, (root.coming[0]?.due ?? Infinity) - root.now + 400))
        repeat: true
        running: true
        onTriggered: root.look()
    }

    // the keys "MadomakaseHelper.exe --remind popup" presses (Launcher.cs), with and without Win still held
    Hotkey {
        keys: "ctrl+shift+f13"
        screen: "active"
        onActivated: root.toggle()
    }
    Hotkey {
        keys: "win+ctrl+shift+f13"
        screen: "active"
        onActivated: root.toggle()
    }

    Connections {
        target: root.Window.window
        function onVisibleChanged() {
            if (!root.Window.window?.visible)
                popup.hide()
        }
    }

    Connections {
        target: popup
        function onHeightChanged() {
            if (popup.visible)
                root.place()
        }
    }

    MadoIcon {
        id: icon

        bar: root.bar
        anchors.verticalCenter: parent.verticalCenter
        glyph: "\u{f012c}"
        thicker: 0.7                            // a check mark alone is thinner than the other icons
        color: area.containsMouse || popup.visible || root.ringing.length > 0 ? root.colors.accent : root.colors.text
    }

    MouseArea {
        id: area

        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        onClicked: root.toggle()
    }

    ToolTip {
        popupType: Popup.Window
        visible: area.containsMouse && !popup.visible
        delay: 400
        // when, not what: somebody may be looking
        text: root.t("Tasks") + (root.ringing.length > 0 ? ": " + root.ringing.length + " " + root.t("due") : root.coming.length > 0 ? ": " + root.shown(root.coming[0].due) : "") + (root.aiHere && root.pause === "always" ? "\n" + root.t("AI tasks") + ": " + root.t("paused") : "")
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }

    // a line of text that does something
    component Act: Label {
        id: act

        signal pressed()

        color: actArea.containsMouse ? root.colors.accent : root.colors.textTertiary
        font.pixelSize: 12
        Accessible.role: Accessible.Button
        Accessible.name: text
        Accessible.onPressAction: pressed()

        MouseArea {
            id: actArea

            anchors.fill: parent
            anchors.margins: -5
            hoverEnabled: true
            cursorShape: Qt.PointingHandCursor
            onClicked: act.pressed()
        }
    }

    component Large: Act {
        text: root.t(root.big ? "Smaller" : "Full screen")
        ToolTip.visible: largeArea.hovered
        ToolTip.delay: 500
        ToolTip.text: "F11" + (root.big ? "" : ": " + root.t("the list at the left, the task or its answer at the right"))
        onPressed: root.resize(!root.big)

        HoverHandler { id: largeArea }
    }

    // a small button of a row of choices
    component Chip: MadoButton {
        id: chip

        property int tier: 0            // the row it is in, for the arrow keys; 0: none
        property var pick: null         // Enter chooses it, and the task is made

        Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape && tier > 0 && root.editing !== "") event.accepted = true }      // else the popup closes
        Keys.onPressed: event => {
            if (tier > 0)
                event.accepted = root.cellKey(chip, tier, pick, event)
            else if ((event.key === Qt.Key_Return || event.key === Qt.Key_Enter) && event.modifiers === Qt.NoModifier) {
                event.accepted = true
                if (!event.isAutoRepeat)
                    click()
            } else
                event.accepted = false
        }
        theme: root.theme
        leftPadding: 9
        rightPadding: 9
        topPadding: 5
        bottomPadding: 5
    }

    // ---------------------------------------------------------------- what is due, until it is answered. It never takes the keyboard
    Window {
        id: stack

        readonly property int gap: 12
        readonly property var shown: root.ringing.filter(i => !i.seen).slice(0, 4)

        transientParent: null
        flags: Qt.Tool | Qt.FramelessWindowHint | Qt.WindowStaysOnTopHint | Qt.NoDropShadowWindowHint | Qt.WindowDoesNotAcceptFocus
        color: "transparent"
        visible: root.mainMonitor && !root.busy && !popup.visible && shown.length > 0
        width: 380
        height: Math.max(1, column.implicitHeight)
        x: root.Screen.virtualX + Math.round((root.Screen.width - width) / 2)
        y: root.bar.edge === "bottom" ? root.Screen.virtualY + root.Screen.height - root.bar.height - gap - height : root.Screen.virtualY + root.bar.height + gap

        Column {
            id: column

            width: parent.width
            spacing: 8

            Repeater {
                model: stack.shown

                delegate: Rectangle {
                    id: card

                    required property var modelData
                    readonly property bool ai: modelData.ai === true
                    readonly property bool failed: modelData.state === "failed"
                    readonly property bool missed: modelData.state === "missed"

                    width: column.width
                    height: lines.implicitHeight + 28
                    color: root.theme.popup.background
                    border.width: 1
                    border.color: root.theme.popup.border
                    radius: root.theme.popup.radius

                    ColumnLayout {
                        id: lines

                        anchors { left: parent.left; right: parent.right; top: parent.top; margins: 14 }
                        spacing: 4

                        RowLayout {
                            Layout.fillWidth: true

                            Label { visible: card.ai; text: root.aiGlyph; color: root.colors.accent; font.family: root.theme.bar.iconFont.family; font.pixelSize: 13 }
                            Label {
                                Layout.fillWidth: true
                                elide: Text.ElideRight
                                text: root.shown(card.ai && card.modelData.at && !card.missed ? card.modelData.at : card.modelData.due) + (card.modelData.repeat || card.modelData.rule ? "   " + root.repeated(card.modelData.repeat || "rule") : "")
                                    + (card.ai && card.modelData.by && !card.missed ? "   " + card.modelData.by : "")
                                color: root.colors.textTertiary
                                font.family: root.theme.popup.font.family
                                font.pixelSize: 11
                            }
                            // stays in the list
                            Act { text: "\u2715"; Accessible.name: root.t("Later"); onPressed: root.ask({ do: "seen", id: card.modelData.id }) }
                        }
                        Label {
                            Layout.fillWidth: true
                            text: card.modelData.text
                            textFormat: Text.PlainText
                            wrapMode: Text.Wrap
                            maximumLineCount: card.ai ? 2 : 4
                            elide: Text.ElideRight
                            color: card.ai ? root.colors.textSecondary : root.colors.text
                            font.family: root.theme.popup.font.family
                            font.pixelSize: card.ai ? 12 : 14
                            font.weight: card.ai ? 400 : 600
                        }
                        // the answer; a long one can be scrolled
                        Flickable {
                            id: reader

                            Layout.fillWidth: true
                            Layout.topMargin: 2
                            Layout.preferredHeight: Math.min(stack.shown.length > 1 ? 130 : 280, said.implicitHeight)
                            visible: card.ai
                            clip: true
                            contentHeight: said.implicitHeight
                            boundsBehavior: Flickable.StopAtBounds
                            ScrollBar.vertical: ScrollBar { policy: reader.contentHeight > reader.height ? ScrollBar.AlwaysOn : ScrollBar.AlwaysOff }

                            Label {
                                id: said

                                width: reader.width - 12
                                text: card.missed ? root.t("Missed: the PC was off, asleep or had no network") : (card.failed ? root.t("The AI could not answer.") + "\n" : "") + root.plain(card.modelData.answer ?? "")
                                textFormat: Text.PlainText
                                wrapMode: Text.Wrap
                                color: card.failed || card.missed ? root.colors.textSecondary : root.colors.text
                                font.family: root.theme.popup.font.family
                                font.pixelSize: 13
                                lineHeight: 1.15
                            }
                        }
                        RowLayout {
                            Layout.topMargin: 6
                            spacing: 6

                            Chip { visible: !root.aiOff && (card.failed || card.missed); highlighted: true; text: root.t("Run now"); font.family: root.theme.popup.font.family; onClicked: root.ask({ do: "again", id: card.modelData.id }) }
                            Chip { highlighted: !card.failed && !card.missed; text: card.missed ? root.t("Skip") : root.t("Done"); font.family: root.theme.popup.font.family; onClicked: root.tick(card.modelData) }
                            Chip { visible: !root.aiOff && card.ai && !card.failed && !card.missed; text: root.t("Ask further"); font.family: root.theme.popup.font.family; onClicked: root.show(card.modelData, 0) }
                            // for the AI: run it once more then
                            Repeater {
                                model: [{ minutes: 10, name: "+10 min" }, { minutes: 60, name: "+1 h" }].concat(card.ai ? [] : [{ minutes: 1440, name: "+1 " + root.t("day") }])

                                Chip {
                                    required property var modelData

                                    text: modelData.name
                                    font.family: root.theme.popup.font.family
                                    onClicked: { root.remember([card.modelData], false); root.ask({ do: "later", id: card.modelData.id, minutes: modelData.minutes }) }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    // ---------------------------------------------------------------- the list
    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "Mado Tasks"
        width: root.big ? root.Screen.width - 16 : 560
        height: root.big ? Math.min(root.Screen.height, root.Screen.desktopAvailableHeight) - root.bar.height - root.theme.popup.gap - 8
            : root.reading !== "" ? pages.implicitHeight : content.implicitHeight
        anchor: root
        font.family: root.theme.popup.font.family
        font.pixelSize: 13
        theme: root.theme
        backdropItem: surface
        enter: NumberAnimation { target: popup; property: "reveal"; to: 1; duration: root.theme.popup.openDuration; easing.type: Easing.OutCubic }
        exit: NumberAnimation { target: popup; property: "reveal"; to: 0; duration: root.theme.popup.closeDuration; easing.type: Easing.InCubic }
        onVisibleChanged: { if (!visible) reveal = 0 }

        Rectangle {
            id: surface

            anchors.fill: parent
            radius: root.theme.popup.radius
            color: root.theme.popup.background
            border.width: 1
            border.color: root.theme.popup.border
            opacity: popup.reveal

            Shortcut { sequence: "F11"; enabled: popup.visible; onActivated: root.resize(!root.big) }
            Shortcut { sequence: "Ctrl+,"; enabled: popup.visible && root.reading === ""; onActivated: root.options = !root.options }
            Shortcut { sequence: "Ctrl+P"; enabled: popup.visible && root.reading === "" && root.aiHere; onActivated: { root.options = true; root.ask({ do: "pause", to: root.pauses[(root.pauses.indexOf(root.pause) + 1) % 3] }) } }
            Shortcut { sequence: "Ctrl+K"; enabled: popup.visible && root.reading === ""; onActivated: root.openPerson(root.person(root.current?.text ?? "")) }
            Shortcut { sequence: "Ctrl+E"; enabled: popup.visible && root.reading === ""; onActivated: root.edit(root.current) }
            Shortcut { sequence: "Ctrl+G"; enabled: popup.visible && root.reading === "" && root.withOthers && !root.forAi; onActivated: { root.more = true; Qt.callLater(() => teamRow.itemAt(0)?.forceActiveFocus(Qt.TabFocusReason)) } }
            Shortcut { sequence: "Ctrl+Tab"; enabled: popup.visible && sides.offered && root.reading === ""; onActivated: { sides.turn(!sides.wanted); field.forceActiveFocus() } }
            Shortcut { sequence: "Ctrl+I"; enabled: popup.visible && aiChip.visible; onActivated: { root.forAi = !root.forAi; field.forceActiveFocus() } }
            Shortcut { sequence: "Ctrl+T"; enabled: popup.visible && root.reading === "" && (root.inText !== null || root.literal); onActivated: root.literal = !root.literal }
            Shortcut { sequence: "Ctrl+Z"; enabled: popup.visible && root.reading === ""; onActivated: root.undo() }
            Shortcut { sequence: "Ctrl+O"; enabled: popup.visible && !(root.aiOff && root.atReader); onActivated: root.atReader ? root.show(root.read, root.answer?.at ?? 0) : root.open(root.current) }
            Shortcut { sequence: "Ctrl+Return"; enabled: popup.visible && !root.aiOff && (root.reading !== "" ? root.read : root.current)?.ai === true; onActivated: root.ask({ do: "again", id: root.reading !== "" ? root.reading : root.chosen }) }
            Shortcut { sequence: "Ctrl+R"; enabled: popup.visible && root.reading === ""; onActivated: root.choose(root.repeats[(root.repeats.findIndex(r => r.id === root.repeat) + 1) % root.repeats.length].id) }

            // for the clipboard only
            TextEdit { id: clip; visible: false; textFormat: TextEdit.PlainText }

            Rectangle {
                visible: root.big
                x: root.side + root.left_
                y: 14
                width: 1
                height: parent.height - 28
                color: root.colors.divider ?? root.colors.controlBorder
            }

            // ---- the answers of one task; in full screen also the task itself, beside the list
            ColumnLayout {
                id: pages

                visible: root.big || root.reading !== ""
                x: root.big ? root.side + root.left_ + 8 : 0
                width: root.big ? root.wide - root.left_ - 8 : parent.width
                height: root.big ? parent.height : implicitHeight
                spacing: 0

                RowLayout {
                    Layout.fillHeight: false
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 6
                    visible: !root.big || root.answers.length > 1
                    spacing: 14

                    Act { visible: !root.big; text: "\u2039 " + root.t("Tasks"); onPressed: root.back() }
                    Item { Layout.fillWidth: true }
                    Act { visible: root.page + 1 < root.answers.length; text: "\u2039 " + root.t("older"); onPressed: root.page++ }
                    Label { visible: root.answers.length > 1; text: (root.answers.length - root.page) + " / " + root.answers.length; color: root.colors.textTertiary; font.pixelSize: 12 }
                    Act { visible: root.page > 0; text: root.t("newer") + " \u203a"; onPressed: root.page-- }
                    Large { visible: !root.big }
                }
                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: root.big && root.answers.length < 2 ? 14 : 0
                    visible: root.read !== null
                    text: root.answer?.task || (root.read?.text ?? "")
                    textFormat: Text.PlainText
                    wrapMode: Text.Wrap
                    maximumLineCount: root.big ? 10 : 4
                    elide: Text.ElideRight
                    color: root.colors.text
                    font.pixelSize: root.big ? 16 : 14
                    font.weight: 600
                }
                // in full screen: when, how often, and what can be done with it
                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 6
                    visible: root.big && root.read !== null
                    wrapMode: Text.Wrap
                    text: !root.read ? "" : (root.read.done ? root.t("Done") + ": " + root.shown(root.read.done) : root.read.due > 0 ? root.shown(root.read.due) : root.t("To do")) + (root.read.repeat ? ", " + root.repeated(root.read.repeat) : "")
                        + (root.read.ai && !root.read.done && root.read.state === "asking" ? "   " + root.t("at work...") : root.read.held && !root.read.done ? "   " + (root.aiOff ? root.t("AI is off") : root.t("paused")) : root.read.offline && !root.read.done ? "   " + root.t("waits for the network") : root.waits(root.read) ? "   " + root.t("with the other PC") : "")
                        + (root.read.far && !root.read.away ? "   " + root.farText : "")
                    color: root.read?.rang && !root.read.done ? root.colors.accent : root.colors.textSecondary
                    font.pixelSize: 13
                }
                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 6
                    visible: root.big && root.read?.ai === true && !root.read.done && (root.read.state === "missed" || root.read.state === "failed")
                    text: !visible ? "" : root.read.state === "missed" ? root.t("Missed: the PC was off, asleep or had no network") : root.t("The AI could not answer.") + "\n" + root.plain(root.read.answer ?? "")
                    textFormat: Text.PlainText
                    wrapMode: Text.Wrap
                    color: root.colors.textSecondary
                }
                Flow {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 12
                    visible: root.big && root.read !== null
                    spacing: 6

                    Chip { highlighted: root.read?.rang === true && !root.read.done; text: root.read?.done ? root.t("Not done") : root.t("Done"); onClicked: root.tick(root.read) }
                    Repeater {
                        model: [{ minutes: 10, name: "+10 min" }, { minutes: 60, name: "+1 h" }, { minutes: 1440, name: root.t("Tomorrow") }]

                        Chip {
                            required property var modelData

                            text: modelData.name
                            onClicked: root.put(root.read, modelData.minutes)
                        }
                    }
                    Chip { text: root.t("Change"); onClicked: root.edit(root.read) }
                    Chip { visible: root.read?.ai === true && !root.aiOff && root.read.state !== "asking"; text: root.t("Run now"); onClicked: root.ask({ do: "again", id: root.read.id }) }
                    Chip { text: root.sure !== "" && root.sure === root.read?.id ? root.t("Really?") : root.t("Remove"); onClicked: root.remove(root.read) }
                }
                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: root.big ? 18 : 3
                    visible: !root.big || root.answer !== null
                    elide: Text.ElideRight
                    text: (root.answer ? root.shown(root.answer.at) + (root.answer.by ? "   " + root.answer.by : "") : "") + (!root.big && root.read?.state === "asking" ? "   " + root.t("at work...") : "")
                    color: root.colors.textTertiary
                    font.pixelSize: 12
                }
                ScrollView {
                    id: sheet

                    Layout.fillWidth: true
                    Layout.fillHeight: root.big
                    Layout.margins: 6
                    Layout.topMargin: 10
                    Layout.preferredHeight: Math.min(480, reader.implicitHeight)
                    visible: !root.big || root.answer !== null
                    clip: true

                    TextArea {
                        ContextMenu.menu: null          // as in MadoField
                        id: reader

                        leftPadding: 8
                        rightPadding: 14
                        topPadding: 0
                        bottomPadding: 0
                        readOnly: true
                        selectByMouse: true
                        text: root.plain(root.answer?.text ?? "")
                        textFormat: TextEdit.PlainText
                        wrapMode: TextEdit.Wrap
                        verticalAlignment: TextEdit.AlignTop
                        color: root.colors.text
                        font.pixelSize: root.big ? 14 : 13
                        background: null
                        onTextChanged: { cursorPosition = 0; sheet.contentItem.contentY = 0 }
                        Keys.onShortcutOverride: event => event.accepted = event.key === Qt.Key_Escape         // else the popup closes
                        Keys.onPressed: event => {
                            const view = sheet.contentItem, most = Math.max(0, view.contentHeight - view.height)
                            const to = y => view.contentY = Math.max(0, Math.min(most, y))
                            if (event.key === Qt.Key_Escape || event.key === Qt.Key_Backspace || root.big && event.key === Qt.Key_Tab)
                                root.back()
                            else if (event.modifiers & Qt.ShiftModifier)
                                return
                            else if (event.key === Qt.Key_Left)
                                root.page = Math.min(root.answers.length - 1, root.page + 1)
                            else if (event.key === Qt.Key_Right)
                                root.page = Math.max(0, root.page - 1)
                            else if (event.key === Qt.Key_Down)
                                to(view.contentY + 40)
                            else if (event.key === Qt.Key_Up)
                                to(view.contentY - 40)
                            else if (event.key === Qt.Key_PageDown || event.key === Qt.Key_Space)
                                to(view.contentY + view.height * 0.9)
                            else if (event.key === Qt.Key_PageUp)
                                to(view.contentY - view.height * 0.9)
                            else
                                return
                            event.accepted = true
                        }
                    }
                }
                RowLayout {
                    Layout.fillHeight: false
                    Layout.leftMargin: 14
                    Layout.topMargin: 6
                    visible: !root.big || root.answer !== null
                    spacing: 6

                    Chip { text: copied.running ? root.t("Copied") : root.t("Copy"); onClicked: { root.copy(root.answer?.text ?? ""); copied.restart(); reader.forceActiveFocus() } }
                    Chip { visible: !root.aiOff; text: root.t("Go on in the AI widget"); onClicked: root.show(root.read, root.answer?.at ?? 0) }
                    Chip { visible: !root.big; enabled: root.read?.state !== "asking"; text: root.t("Run now"); onClicked: { root.ask({ do: "again", id: root.reading }); reader.forceActiveFocus() } }
                    Timer { id: copied; interval: 1500 }
                }

                // ---- nothing chosen: there is room for the keys
                Label { Layout.margins: 14; visible: root.big && !root.read; text: root.t("Keys"); color: root.colors.text; font.pixelSize: 14; font.weight: 600 }
                GridLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    visible: root.big && !root.read
                    columns: 2
                    columnSpacing: 24
                    rowSpacing: 8

                    Repeater {
                        model: ["Enter", root.t("add what you typed"), "Tab", root.t("the time, and how often"), root.t("Down"), root.t("into the list"), root.t("Space"), root.t("done, or not"), "Enter", root.t("in the list: change it"), "1  2  3", root.t("10 minutes, 1 hour on, or to tomorrow"), root.t("Del"), root.t("remove"), root.t("Ctrl") + "+Z", root.t("undo")].concat(root.people.length > 0 ? [root.t("Ctrl") + "+K", root.t("the contact")] : [])
                            .concat(aiChip.visible ? [root.t("Ctrl") + "+I", root.t("send it to the AI"), root.t("Right"), root.t("the answers of the AI")] : []).concat([root.t("Ctrl") + "+,", root.t("settings"), "F11", root.t("small again")])

                        Label {
                            required property string modelData
                            required property int index

                            Layout.fillWidth: index % 2 === 1
                            text: modelData
                            wrapMode: Text.Wrap
                            color: index % 2 === 0 ? root.colors.textSecondary : root.colors.textTertiary
                        }
                    }
                }
                Item { Layout.fillHeight: true; visible: root.big && root.answer === null }

                Label {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.topMargin: 10
                    Layout.bottomMargin: 12
                    visible: !root.big || root.answer !== null
                    text: root.big && !reader.activeFocus ? root.t("Right: read it") : (root.answers.length > 1 ? root.t("Left / Right: older, newer") + "   " : "") + (root.aiOff ? "" : root.t("Ctrl+O: go on in the AI widget") + "   ") + root.t("Esc: back")
                    color: root.colors.textTertiary
                    font.pixelSize: 11
                }
            }

            ColumnLayout {
                id: content

                visible: root.big || root.reading === ""
                x: root.side
                width: root.left_
                height: root.big ? parent.height : implicitHeight
                spacing: 0

                RowLayout {
                    Layout.fillHeight: false
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 10
                    spacing: 14

                    Label { Layout.fillWidth: true; text: root.t("Tasks"); color: root.colors.text; font.pixelSize: 14; font.weight: 600 }

                    Act {
                        visible: root.steps.length > 0
                        text: root.t("Undo")
                        ToolTip.visible: undoArea.hovered
                        ToolTip.delay: 500
                        ToolTip.text: root.t("Ctrl") + "+Z: " + (root.steps[root.steps.length - 1]?.items[0].item.text ?? "").replace(/</g, "\u2039")          // a hint reads < as markup
                        onPressed: root.undo()

                        HoverHandler { id: undoArea }
                    }
                    Act { visible: root.aiHere && root.pause === "always"; text: root.t("AI tasks") + ": " + root.t("paused"); color: root.colors.accent; onPressed: root.options = true }
                    Large {}
                    Act {
                        text: "\uf013"
                        color: root.options || gearArea.hovered ? root.colors.accent : root.colors.textTertiary
                        font.family: root.theme.bar.iconFont.family
                        font.pixelSize: 14
                        Accessible.name: root.t("Settings")
                        ToolTip.visible: gearArea.hovered
                        ToolTip.delay: 500
                        ToolTip.text: root.t("Settings") + "   " + root.t("Ctrl") + "+,"
                        onPressed: root.options = !root.options

                        HoverHandler { id: gearArea }
                    }
                }

                // ---- behind the gear
                Rectangle {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 10
                    implicitHeight: settings.implicitHeight + 20
                    visible: root.options
                    radius: 10
                    color: root.colors.card

                    GridLayout {
                        id: settings

                        anchors { left: parent.left; right: parent.right; top: parent.top; margins: 10; leftMargin: 12 }
                        columns: 2
                        columnSpacing: 14
                        rowSpacing: 8

                        Label { text: root.t("Sound"); color: root.colors.textSecondary; font.pixelSize: 12 }
                        Row {
                            spacing: 6

                            Repeater {
                                model: [true, false]

                                Chip {
                                    required property bool modelData

                                    highlighted: root.sound === modelData
                                    text: modelData ? root.t("On") : root.t("Off")
                                    onClicked: root.ask({ do: "sound", on: modelData })
                                }
                            }
                        }
                        // Settings > Calendar
                        Label { text: root.t("Today's events"); color: root.colors.textSecondary; font.pixelSize: 12 }
                        Row {
                            spacing: 6

                            Repeater {
                                model: root.calendars ? [true, false] : []

                                Chip {
                                    required property bool modelData

                                    highlighted: root.showEvents === modelData
                                    text: modelData ? root.t("On") : root.t("Off")
                                    onClicked: root.ask({ do: "events", on: modelData })
                                }
                            }
                            Chip {
                                visible: !root.calendars
                                text: root.t("Connect a calendar")
                                onClicked: {
                                    popup.close()
                                    calendarPage.run()
                                }
                            }
                        }
                        // when tasks for the AI may start
                        Label { visible: root.aiHere; text: root.t("AI tasks"); color: root.colors.textSecondary; font.pixelSize: 12 }
                        Row {
                            visible: root.aiHere
                            spacing: 6

                            Repeater {
                                model: [root.t("On"), root.t("Not during games"), root.t("Paused")]

                                Chip {
                                    required property string modelData
                                    required property int index

                                    highlighted: root.pause === root.pauses[index]
                                    text: modelData
                                    ToolTip.visible: hovered
                                    ToolTip.delay: 500
                                    ToolTip.text: "Ctrl+P: " + [root.t("they start at their time"), root.t("they wait while a game or another program has all of the screen, and start two minutes after it"), root.t("none starts by itself until you switch them on again")][index]
                                    onClicked: root.ask({ do: "pause", to: root.pauses[index] })
                                }
                            }
                        }
                        Label { visible: root.aiHere; text: root.t("Missed AI tasks"); color: root.colors.textSecondary; font.pixelSize: 12 }
                        Row {
                            visible: root.aiHere
                            spacing: 6

                            Repeater {
                                model: [false, true]

                                Chip {
                                    required property bool modelData

                                    highlighted: root.askMissed === modelData
                                    text: modelData ? root.t("Ask me") : root.t("Start by themselves")
                                    ToolTip.visible: hovered
                                    ToolTip.delay: 500
                                    ToolTip.text: root.t("When the PC was off, asleep or had no network at the time of a task for the AI: it starts by itself once that is over, or waits for your click")
                                    onClicked: root.ask({ do: "missed", ask: modelData })
                                }
                            }
                        }
                        // the same list on other PCs and a phone: Settings > Sync Devices
                        Label { text: root.t("Other devices"); color: root.colors.textSecondary; font.pixelSize: 12 }
                        Row {
                            spacing: 6

                            Chip {
                                visible: root.sync.on === true
                                highlighted: !root.sync.error
                                text: root.sync.error ? root.t("Try again") : root.sync.at ? root.t("Synced") + " " + root.shown(root.sync.at) : root.t("Sync now")
                                ToolTip.visible: hovered
                                ToolTip.delay: 500
                                ToolTip.text: root.sync.error ? root.t(root.sync.error) : root.t("Sync now")
                                onClicked: root.ask({ do: "sync" })
                            }
                            Chip {
                                text: root.sync.on === true ? root.t("Settings") : root.t("Connect...")
                                ToolTip.visible: hovered
                                ToolTip.delay: 500
                                ToolTip.text: root.t("The same list on your other PCs and on a phone, over a server of your choice")
                                onClicked: {
                                    popup.close()
                                    syncPage.run()
                                }
                            }
                        }
                        Label {
                            Layout.columnSpan: 2
                            Layout.fillWidth: true
                            visible: root.sync.on === true && !!root.sync.error
                            text: root.t(root.sync.error ?? "")
                            textFormat: Text.PlainText
                            wrapMode: Text.Wrap
                            color: root.colors.textTertiary
                            font.pixelSize: 11
                        }
                    }
                }

                MadoSides {
                    id: sides

                    Layout.fillHeight: false
                    Layout.leftMargin: 14
                    Layout.bottomMargin: 8
                    theme: root.theme
                    words: root.words
                    folder: root.folder
                    which: "tasks"
                    team: root.team.length > 0
                    due: root.ringing.filter(i => !root.here(i)).length
                }
                Label {
                    visible: sides.wanted && root.team.length === 0
                    Layout.fillHeight: false
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 8
                    text: root.t("No team yet: paste the code of your team in Settings > Sync Devices. Until then this is only yours")
                    wrapMode: Text.Wrap
                    color: root.colors.textSecondary
                    font.pixelSize: 12
                }

                RowLayout {
                    Layout.fillHeight: false
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    spacing: 6

                    MadoField {
                        id: field

                        theme: root.theme
                        Layout.fillWidth: true
                        maximumLength: root.forAi ? 1000 : 200
                        placeholderText: root.onDay !== "" ? root.t("New task for") + " " + new Date(root.onDay + "T00:00").toLocaleDateString(Qt.locale(), "dddd, d MMMM") : root.forAi ? root.t("For example: the weather in Berlin every day 7:00") : root.t("For example: Tea in 20 min")
                        onTextChanged: if (text === "") root.literal = false
                        Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape && root.editing !== "") event.accepted = true }      // else the popup closes
                        Keys.onPressed: event => {
                            if (event.key === Qt.Key_Return || event.key === Qt.Key_Enter)
                                root.add()
                            else if (event.key === Qt.Key_Down)
                                root.more ? when.forceActiveFocus() : root.enter()
                            else if (event.key === Qt.Key_Tab) {
                                root.more = true
                                Qt.callLater(() => when.forceActiveFocus())
                            } else if (event.key === Qt.Key_Escape && root.editing !== "")
                                root.leave()
                            else if (event.key === Qt.Key_Z && event.modifiers === Qt.ControlModifier && text === "")
                                root.undo()
                            else
                                return
                            event.accepted = true
                        }
                    }
                    Chip {
                        Layout.fillHeight: true
                        highlighted: root.more
                        text: root.t("Time")
                        ToolTip.visible: hovered
                        ToolTip.delay: 500
                        ToolTip.text: "Tab: " + root.t("the time, and how often")
                        onClicked: {
                            root.more = !root.more
                            if (!root.more) {
                                when.text = ""
                                root.repeat = ""
                            }
                            Qt.callLater(() => (root.more ? when : field).forceActiveFocus())
                        }
                    }
                    Chip {
                        id: aiChip

                        Layout.fillHeight: true
                        visible: !root.withOthers && !root.aiOff && (root.aiName !== "" || root.elsewhere || root.forAi)
                        highlighted: root.forAi
                        text: root.t("Send to AI")
                        ToolTip.visible: hovered
                        ToolTip.delay: 500
                        ToolTip.text: "Ctrl+I: " + root.t("the AI starts by itself when it is time, and its answer is kept here")
                        onClicked: { root.forAi = !root.forAi; field.forceActiveFocus() }
                    }
                }

                RowLayout {
                    Layout.fillHeight: false
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 8
                    visible: root.more
                    spacing: 6

                    MadoField {
                        id: when

                        theme: root.theme
                        Layout.fillWidth: true
                        Layout.minimumWidth: 110
                        maximumLength: 40
                        topPadding: 6
                        bottomPadding: 6
                        font.pixelSize: 12
                        placeholderText: root.t("When?")
                        Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape && root.editing !== "") event.accepted = true }
                        Keys.onPressed: event => {
                            if (event.key === Qt.Key_Return || event.key === Qt.Key_Enter)
                                root.add()
                            else if (event.key === Qt.Key_Down)
                                root.near(when, 2)
                            else if (event.key === Qt.Key_Right && event.modifiers === Qt.NoModifier && cursorPosition === length && selectedText === "")
                                times.itemAt(0).forceActiveFocus(Qt.TabFocusReason)
                            else if (event.key === Qt.Key_Backtab || event.key === Qt.Key_Up)
                                field.forceActiveFocus()
                            else if (event.key === Qt.Key_Escape && root.editing !== "")
                                root.leave()
                            else
                                return
                            event.accepted = true
                        }
                    }
                    Repeater {
                        id: times

                        model: ["5 min", "15 min", "30 min", "1 h", "2 h", root.t("tomorrow")]

                        Chip {
                            required property string modelData

                            tier: 1
                            pick: () => root.choose_(modelData)
                            highlighted: when.text === modelData
                            text: modelData
                            // a second click takes it back
                            onClicked: root.choose_(highlighted ? "" : modelData)
                        }
                    }
                }

                RowLayout {
                    Layout.fillHeight: false
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 8
                    visible: root.more
                    spacing: 6

                    Repeater {
                        id: oftens

                        model: root.repeats

                        Chip {
                            required property var modelData

                            tier: 2
                            pick: () => root.choose(modelData.id)
                            Layout.fillWidth: true
                            highlighted: root.often === modelData.id
                            text: modelData.name
                            onClicked: root.choose(modelData.id)
                        }
                    }
                }

                // in a team: for whom. Several can be chosen: then each one gets a task of their own
                RowLayout {
                    Layout.fillHeight: false
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 8
                    visible: root.withOthers && !root.forAi && (root.more || field.text.trim() !== "")
                    spacing: 8

                    Label { Layout.alignment: Qt.AlignTop; Layout.topMargin: 6; text: root.t("For"); color: root.colors.textTertiary; font.pixelSize: 12 }
                    Flow {
                        Layout.fillWidth: true
                        spacing: 6

                        Repeater {
                            id: teamRow

                            model: root.withOthers ? root.team.map(p => ({ login: p.login, name: p.me ? root.t("Me") : p.name })) : []

                            Chip {
                                required property var modelData

                                tier: 4
                                pick: () => { if (!highlighted) root.pressWhom(modelData.login) }
                                highlighted: root.whom.includes(modelData.login)
                                text: modelData.name
                                ToolTip.visible: hovered
                                ToolTip.delay: 500
                                ToolTip.text: "Ctrl+G: " + root.t("all in the team see it")
                                onClicked: root.pressWhom(modelData.login)
                            }
                        }
                    }
                }

                // what becomes of it
                RowLayout {
                    Layout.fillHeight: false
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.topMargin: 8
                    Layout.bottomMargin: 4
                    visible: root.more || field.text.trim() !== "" || root.onDay !== ""
                    spacing: 14

                    Label {
                        Layout.fillWidth: true
                        Layout.alignment: Qt.AlignVCenter
                        text: root.due === null ? root.t("When? 20 min, 2 h, 14:30, friday 9:00, 24.12. 18:00")
                            : root.due === 0 ? root.forAi ? root.elsewhere ? root.t("Without a time your other PC starts it right away") : root.t("Without a time the AI starts right away") : root.t("Without a time it is a to-do")
                            : (root.inText ? "\u201c" + root.words_ + "\u201d   " : "") + root.shown(root.due) + (root.often ? ", " + root.repeated(root.often) : "") + (root.forAi ? "   " + (root.elsewhere ? root.t("your other PC does it, only with the web") : root.aiName !== "" ? root.aiName + " " + root.t("starts by itself then") : root.t("No AI tool that answers here is set up. Settings > AI")) : "")
                        textFormat: Text.PlainText
                        color: root.due === null ? root.colors.warning : root.due === 0 ? root.colors.textTertiary : root.colors.textSecondary
                        font.pixelSize: 12
                        wrapMode: Text.Wrap
                    }
                    Act {
                        Layout.alignment: Qt.AlignVCenter
                        visible: root.onDay !== ""
                        text: root.t("Not on this day")
                        onPressed: { root.onDay = ""; field.forceActiveFocus() }
                    }
                    Act {
                        Layout.alignment: Qt.AlignVCenter
                        visible: root.inText !== null || root.literal && root.editing === ""
                        text: root.literal ? root.t("Use the time") : root.t("Not a time")
                        ToolTip.visible: textArea.hovered
                        ToolTip.delay: 500
                        ToolTip.text: root.t("Ctrl") + "+T: " + root.t("the time stays in the text, and it does not ring")
                        onPressed: { root.literal = !root.literal; field.forceActiveFocus() }

                        HoverHandler { id: textArea }
                    }
                    Chip {
                        tier: 3
                        Layout.alignment: Qt.AlignVCenter
                        enabled: root.words_ !== "" && root.due !== null
                        highlighted: enabled
                        text: root.editing !== "" ? root.t("Save") : root.t("Add")
                        onClicked: root.add()
                    }
                }

                ListView {
                    id: list

                    Layout.fillWidth: true
                    Layout.leftMargin: 6
                    Layout.rightMargin: 6
                    Layout.topMargin: 6
                    Layout.bottomMargin: 6
                    Layout.fillHeight: root.big
                    Layout.preferredHeight: Math.min(420, contentHeight)
                    visible: count > 0
                    clip: true
                    boundsBehavior: Flickable.StopAtBounds
                    keyNavigationEnabled: false                 // listKey does that
                    activeFocusOnTab: true
                    model: root.rows
                    onActiveFocusChanged: if (activeFocus && !root.order.includes(root.chosen)) root.enter()
                    Keys.onPressed: event => event.accepted = root.listKey(event)
                    ScrollBar.vertical: ScrollBar { policy: list.contentHeight > list.height + 1 ? ScrollBar.AlwaysOn : ScrollBar.AlwaysOff }

                    delegate: Rectangle {
                        id: row

                        required property var modelData
                        readonly property var item: modelData.item ?? null
                        readonly property var event: modelData.event ?? null
                        readonly property bool head: modelData.id?.startsWith("#") === true
                        readonly property bool mine: modelData.id !== undefined && modelData.id === root.chosen
                        readonly property bool acts: mine && item !== null && !root.big            // in full screen they are at the right
                        readonly property bool ai: item?.ai === true
                        readonly property bool answered: root.answered(item)

                        width: ListView.view.width
                        height: item ? Math.max(34, line.implicitHeight + 12) : event ? Math.max(30, eventLine.implicitHeight + 10) : 28
                        radius: 6
                        color: mine ? root.colors.selected : "transparent"
                        border.width: mine && list.activeFocus ? 1 : 0
                        border.color: Qt.tint(root.colors.controlBorder, Qt.alpha(root.colors.accent, 0.45))

                        Label {
                            visible: row.item === null && row.event === null
                            anchors { left: parent.left; leftMargin: 8; bottom: parent.bottom; bottomMargin: 6 }
                            text: (row.modelData.head ?? "") + (row.head ? "   " + row.modelData.count + "  " + (root.open_(row.modelData.id) ? "\u2039" : "\u203a") : "")
                            textFormat: Text.PlainText
                            color: row.head && rowArea.containsMouse ? root.colors.accent : root.colors.textTertiary
                            font.pixelSize: 11
                        }

                        MouseArea {
                            id: rowArea

                            anchors.fill: parent
                            enabled: row.modelData.id !== undefined
                            hoverEnabled: true
                            cursorShape: row.head ? Qt.PointingHandCursor : Qt.ArrowCursor
                            // in full screen a click chooses: on its way to the right the mouse goes over other tasks
                            onPositionChanged: mouse => { if (root.moved(rowArea, mouse) && !root.big && !list.activeFocus) root.chosen = row.modelData.id }
                            onClicked: {
                                root.chosen = row.modelData.id
                                list.forceActiveFocus()
                                if (row.head)
                                    root.fold(row.modelData.id, root.open_(row.modelData.id))
                            }
                            onDoubleClicked: if (row.item) root.edit(row.item)
                        }

                        // an event: nothing to tick off
                        RowLayout {
                            id: eventLine

                            readonly property var belled: root.belled(row.event)

                            visible: row.event !== null
                            anchors { left: parent.left; right: parent.right; verticalCenter: parent.verticalCenter; leftMargin: 14; rightMargin: 12 }
                            spacing: 15

                            Rectangle {
                                Layout.fillHeight: true
                                Layout.minimumHeight: 16
                                implicitWidth: 3
                                radius: 1
                                color: row.event?.color || root.colors.textTertiary
                            }
                            // texts of others: never as rich text
                            Label {
                                Layout.fillWidth: true
                                text: (row.event?.title ?? "") + (row.mine && row.event?.place ? "   " + row.event.place : "")
                                textFormat: Text.PlainText
                                wrapMode: Text.Wrap
                                maximumLineCount: 2
                                elide: Text.ElideRight
                                color: root.colors.textSecondary
                            }
                            Act {
                                visible: row.mine && eventLine.belled === null && root.bell(row.event) > 0
                                text: root.t("Remind me")
                                ToolTip.visible: bellArea.hovered
                                ToolTip.delay: 500
                                ToolTip.text: "Enter: " + root.t("a task that rings 15 minutes before")
                                onPressed: root.ring(row.event)

                                HoverHandler { id: bellArea }
                            }
                            Label { visible: eventLine.belled !== null; text: "\uf0f3"; color: root.colors.textTertiary; font.family: root.theme.bar.iconFont.family; font.pixelSize: 11 }
                            Label { text: row.event ? root.eventTime(row.event) : ""; color: root.colors.textTertiary; font.pixelSize: 12 }
                        }

                        Act {
                            visible: row.modelData.id === root.doneHead && (root.unfolded[root.doneHead] === true || row.mine)
                            anchors { right: parent.right; rightMargin: 12; bottom: parent.bottom; bottomMargin: 6 }
                            text: root.t("Clear done")
                            onPressed: root.clear()
                        }

                        RowLayout {
                            id: line

                            visible: row.item !== null
                            anchors { left: parent.left; right: parent.right; verticalCenter: parent.verticalCenter; leftMargin: 8; rightMargin: 12 }
                            spacing: 10

                            Rectangle {
                                Layout.alignment: Qt.AlignVCenter
                                implicitWidth: 16
                                implicitHeight: 16
                                radius: 8
                                color: row.item?.done ? root.colors.controlHover : "transparent"
                                border.width: 1.5
                                border.color: boxArea.containsMouse || row.item?.rang && !row.item?.done ? root.colors.accent : root.colors.textTertiary
                                Accessible.role: Accessible.CheckBox
                                Accessible.name: row.item?.text ?? ""
                                Accessible.checked: row.item?.done > 0
                                Accessible.onPressAction: root.tick(row.item)

                                Label { anchors.centerIn: parent; visible: row.item?.done > 0; text: "\u2713"; color: root.colors.textSecondary; font.pixelSize: 11 }
                                MouseArea {
                                    id: boxArea

                                    anchors.fill: parent
                                    anchors.margins: -7
                                    hoverEnabled: true
                                    cursorShape: Qt.PointingHandCursor
                                    onClicked: root.tick(row.item)
                                }
                            }
                            Label { visible: row.ai; text: root.aiGlyph; color: root.colors.textTertiary; font.family: root.theme.bar.iconFont.family; font.pixelSize: 13 }
                            Act {
                                readonly property var who: row.item === null ? null : root.person(row.item.text)

                                visible: who !== null
                                text: "\u{f0004}"
                                font.family: root.theme.bar.iconFont.family
                                font.pixelSize: 13
                                Accessible.name: root.t("The contact")
                                ToolTip.visible: whoArea.hovered
                                ToolTip.delay: 500
                                ToolTip.text: root.t("The contact") + "   " + root.t("Ctrl") + "+K"
                                onPressed: root.openPerson(who)

                                HoverHandler { id: whoArea }
                            }
                            ColumnLayout {
                                Layout.fillWidth: true
                                spacing: 2

                                Label {
                                    Layout.fillWidth: true
                                    text: row.item?.text ?? ""
                                    textFormat: Text.PlainText
                                    wrapMode: Text.Wrap
                                    maximumLineCount: row.acts ? 6 : 2
                                    elide: Text.ElideRight
                                    color: row.item?.done && !row.answered ? root.colors.textTertiary : root.colors.text
                                    font.strikeout: row.item?.done > 0 && !row.answered
                                }
                                Label {
                                    Layout.fillWidth: true
                                    visible: row.ai && row.item.rang && !row.item.done
                                    text: !visible ? "" : row.item.state === "missed" ? root.t("Missed: the PC was off, asleep or had no network") : root.plain(row.item.answer)
                                    textFormat: Text.PlainText
                                    wrapMode: Text.Wrap
                                    maximumLineCount: root.big ? 2 : 6
                                    elide: Text.ElideRight
                                    color: root.colors.textSecondary
                                    font.pixelSize: 12
                                }
                                // more words than fit beside a task for the AI
                                RowLayout {
                                    Layout.topMargin: 2
                                    visible: row.acts && row.ai
                                    spacing: 14

                                    Act { visible: row.answered; text: row.item?.count > 1 ? root.t("Answers") + ": " + row.item.count : root.t("Answer"); onPressed: root.open(row.item) }
                                    Act { visible: row.ai && !root.aiOff && row.item.state !== "asking"; text: root.t("Run now"); onPressed: root.ask({ do: "again", id: row.item.id }) }
                                    Act { visible: !row.item?.done; text: root.t("Change"); onPressed: root.edit(row.item) }
                                    Act { text: root.sure !== "" && root.sure === row.item?.id ? root.t("Really?") : root.t("Remove"); onPressed: root.remove(row.item) }
                                }
                                Label {
                                    visible: text !== ""
                                    text: !row.item?.who ? "" : [row.item.from && row.item.from !== row.item.who ? root.t("from") + " " + (row.item.from === root.me ? root.t("you") : root.named(row.item.from)) : ""].filter(s => s).join(", ")
                                    textFormat: Text.PlainText
                                    color: root.colors.textTertiary
                                    font.pixelSize: 11
                                }
                                Label { visible: row.acts && row.item.far === true && !row.item.away; text: root.farText; color: root.colors.textTertiary; font.pixelSize: 11 }
                            }
                            Act { visible: row.acts && !row.ai && row.item.rang && !row.item.done; text: "+10 min"; onPressed: root.put(row.item, 10) }
                            Act { visible: row.acts && !row.ai && !row.item.done; text: root.t("Change"); onPressed: root.edit(row.item) }
                            Act { visible: row.acts && !row.ai; text: root.t("Remove"); onPressed: root.remove(row.item) }
                            Label { visible: row.answered && row.item.unread > 0 && !row.item.rang; text: row.item?.unread + " " + root.t("new"); color: root.colors.accent; font.pixelSize: 12 }
                            ColumnLayout {
                                visible: row.item?.due > 0 && !row.item?.done
                                spacing: 0

                                Label { Layout.alignment: Qt.AlignRight; text: row.item?.ai && row.item.state === "asking" ? root.t("at work...") : row.item?.held ? root.aiOff ? root.t("AI is off") : root.t("paused") : row.item?.offline ? root.t("waits for the network") : root.waits(row.item) ? root.t("with the other PC") : row.item?.due > 0 ? root.shown(row.item.due) : ""; color: row.item?.rang ? root.colors.accent : root.colors.textSecondary; font.pixelSize: 12 }
                                Label { Layout.alignment: Qt.AlignRight; visible: text !== ""; text: root.repeated(row.item?.repeat || (row.item?.rule ? "rule" : "")); color: root.colors.textTertiary; font.pixelSize: 11 }
                            }
                        }
                    }
                }

                Item { Layout.fillHeight: true; visible: root.big && !list.visible }

                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 4
                    Layout.bottomMargin: 12
                    readonly property string keys: root.sure !== "" ? root.t("Del again: take it out with its answers")
                        : list.activeFocus && root.chosen.startsWith("#") && root.chosen !== root.doneHead ? root.t("Space: show or hide them")
                        : list.activeFocus && root.chosen === root.doneHead ? root.t("Space: show or hide them") + "   " + root.t("Del: clear done")
                        : list.activeFocus && root.event ? (root.belled(root.event) ? root.t("You will be reminded") : root.bell(root.event) > 0 ? root.t("Enter: remind me 15 minutes before") : root.t("From your calendar"))
                        : list.activeFocus && root.current ? (root.current.done ? root.t("Space: not done") : root.t("Space: done")) + "   " + (root.current.done && root.answered(root.current) ? root.t("Enter: the answers") : root.t("Enter: change") + (root.answered(root.current) ? "   " + root.t("Right: the answers") : "")) + "   " + root.t("1 2 3: +10 min, +1 h, tomorrow") + "   " + root.t("Del: remove") + (root.current.ai && !root.aiOff ? "   " + root.t("Ctrl+Enter: run now") : "")
                        : Window.activeFocusItem?.tier === 1 || Window.activeFocusItem?.tier === 2 ? (root.words_ === "" ? root.t("Space: choose it") : (root.editing !== "" ? root.t("Enter: choose it and save") : root.t("Enter: choose it and add")) + "   " + root.t("Space: only choose it")) + "   " + root.t("Arrows: the others")
                        : root.editing !== "" ? root.t("Enter: save the change") + "   " + root.t("Esc: leave it as it was")
                        : (field.text.trim() !== "" ? root.t("Enter: add") + "   " : "") + (root.more ? root.t("Ctrl+R: how often") : root.t("Tab: time")) + (aiChip.visible ? "   " + root.t("Ctrl+I: send to AI") : "") + (root.order.length > 0 && !root.more ? "   " + root.t("Down: the list") : "")
                    text: keys.replace(/(\S) (?=\S)/g, "$1\u00a0")              // a new line only between two of them
                    color: root.colors.textTertiary
                    font.pixelSize: 11
                    wrapMode: Text.Wrap
                }
            }
        }
    }
}
