// madomakase: the time or the date with a calendar that shows your events and tasks. Not a widget of its own: MadoTime and MadoDate use it
// in place of YASB's clock when a calendar is set up in Settings > Calendar or the Tasks widget is on the bar (BarConfig.cs). Click: the
// calendar. A day: what is on it. Right-click on the bar: the other format. MadomakaseHelper fetches the events (Calendar.cs) when the popup opens.
// The tasks are those of the Tasks widget (MadoRemind.qml, Remind.cs): the list is read here, and what is ticked off goes to the helper in a
// file. "New task" opens that widget with the day, over reminders-draft.txt. Nothing of them is read while the popup is closed.
// The calendar on the server of Settings > Tasks Sync is one of your own: "+ Event" makes one there ("Dentist friday 14:00-15:00"), a click on one
// changes it or takes it out. What to do goes to the helper in calendar-ask.json (CalendarEdit.cs), and it answers in calendar-said.json.
// The look of the month follows YASB's Clock.qml (MIT, AmN).
pragma ComponentBehavior: Bound

import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import Yasb
import Yasb.Bar
import Yasb.Common
import Yasb.Themes
import "../MadoButton"
import "../MadoField"

Label {
    id: root

    required property BarBase bar
    property string format: "HH:mm"
    property string alternateFormat: "ddd d MMM yyyy  HH:mm"
    property string region: ""
    property bool calendars: true            // one is set up
    property bool tasks: false               // the Tasks widget is on the bar, and its tasks are wanted here

    // madomakase's words in the language chosen (Lang.cs); empty: English
    readonly property var words: {
        try {
            const path = Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\words.json"
            return FileStore.exists(path) ? JSON.parse(FileStore.read(path)) : {}
        } catch (e) {
            return {}
        }
    }
    function t(s: string): string { return words[s] ?? s }

    readonly property var theme: bar.theme
    readonly property var colors: theme.colors
    readonly property var region_: region ? Qt.locale(region) : Qt.locale()
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\"
    property bool other: false

    // calendar.json: { at, accounts: [ { name, error, calendars, events: [ { s, e: from, to; d: all day; t: title; p: place; c: colour } ] } ] }
    property string raw: ""
    property var events: []                   // with from, to as numbers
    property var days: ({})                   // "2026-12-24": the colours of its events, for the dots
    property string trouble: ""
    property string at: ""
    property bool own: false                  // there is a calendar that can be changed
    // the event that is being written: null, or { event: the one to change, null for a new one; text: how the line began }
    property var form: null
    property string wrong: ""                // why the last one could not be saved
    property date chosen: new Date()

    function refresh(): void {
        text = zones.format("", other ? alternateFormat : format, region)
        const now = new Date()
        tick.interval = (other ? alternateFormat : format).includes("s") ? 1000 - now.getMilliseconds() : 60000 - now.getSeconds() * 1000 - now.getMilliseconds()
        tick.restart()
    }

    // reminders.json: the list of the Tasks widget
    property string rawTasks: ""
    property var todo: []
    property var undone: null                // the last one ticked off here, as it was before

    function lookTasks(): void {
        const path = folder + "reminders.json"
        const text = tasks && FileStore.exists(path) ? FileStore.read(path) : ""
        if (text === "" || text === rawTasks)
            return
        try {
            todo = (JSON.parse(text).items ?? []).filter(i => i && i.due > 0)
            rawTasks = text
        } catch (e) {
            // half written: next time
        }
    }

    // What a task is on that day: "" nothing, "due", "done", or "again": one that repeats comes then, too. every: also those of each day
    function task(i: var, d: date, every: bool): string {
        const at = new Date(i.due), day = key(d), now = new Date()
        if (i.done > 0)                      // those of before stay on the day on which they were done
            return day === key(at) || i.due < i.done && day === key(new Date(i.done)) ? "done" : ""
        if (day === key(at) || i.due < start(now).getTime() && day === key(now))
            return "due"
        if (d < at || !i.repeat || (i.repeat === "daily" || i.repeat === "weekdays") && !every)
            return ""
        const first = new Date((i.first ?? "").substring(0, 10) + "T00:00")
        const comes = i.repeat === "daily" || i.repeat === "weekdays" && d.getDay() > 0 && d.getDay() < 6 || i.repeat === "weekly" && d.getDay() === first.getDay()
            || i.repeat === "monthly" && d.getDate() === Math.min(first.getDate(), new Date(d.getFullYear(), d.getMonth() + 1, 0).getDate())
        return comes ? "again" : ""
    }

    property var asks: []
    function ask(what: var): void {
        asks = asks.concat([what])
        flush()
    }
    // the file may still be there from the Tasks widget: the timer tries again
    function flush(): void {
        const path = folder + "reminders-ask.json"
        if (doer.running || asks.length === 0 || FileStore.exists(path) && FileStore.read(path) !== "")
            return
        if (FileStore.write(path, JSON.stringify({ asks: asks }))) {
            asks = []
            doer.run()
        }
    }

    // ---- the own calendar
    function formEvent(e: var): void {
        const at = d => key(d) + " " + Qt.formatTime(d, "HH:mm")
        let when = ""
        if (e) {
            const from = new Date(e.from), to = new Date(e.to), last = new Date(to.getFullYear(), to.getMonth(), to.getDate() - 1)
            when = e.day ? key(from) + (last > from ? " - " + key(last) : "") : e.to - e.from < 86400000 ? at(from) + "-" + Qt.formatTime(to, "HH:mm") : at(from) + " - " + at(to)
        }
        wrong = ""
        form = { event: e, text: e ? (e.title + " " + when).trim() : "" }
        entry.text = form.text
        if (!e || e.why === "")
            Qt.callLater(() => { entry.forceActiveFocus(); entry.cursorPosition = e ? e.title.length : entry.length })
    }
    // what stands in the line. Of an event only what somebody changed: the rest may be more than what is shown here
    readonly property var meant: {
        if (form === null)
            return null
        const e = form.event, r = read(entry.text, new Date(), e ? new Date(e.from) : chosen)
        if (!e)
            return { title: r.title, start: r.start, end: r.end, day: r.day, ok: r.title !== "" }
        const was = read(form.text, new Date(), new Date(e.from)), same = !r.said || +r.start === +was.start && +r.end === +was.end && r.day === was.day
        const title = r.title === was.title ? "" : r.title
        return { title: title, start: same ? new Date(e.from) : r.start, end: same ? new Date(e.to) : r.end, day: same ? e.day : r.day, ok: title !== "" || !same }
    }
    function spell(m: var): string {
        const day = d => region_.toString(d, d.getFullYear() === new Date().getFullYear() ? "ddd d MMM" : "ddd d MMM yyyy"), time = d => Qt.formatTime(d, "HH:mm")
        const last = new Date(m.end.getFullYear(), m.end.getMonth(), m.end.getDate() - 1)
        if (m.day)
            return day(m.start) + (last > m.start ? " \u2013 " + day(last) : "") + ", " + t("all day")
        return day(m.start) + ", " + time(m.start) + (key(m.start) === key(m.end) || m.end - m.start < 86400000 ? " \u2013 " + time(m.end) : " \u2013 " + day(m.end) + ", " + time(m.end))
    }
    property int asked: 0
    function change(what: var): void {
        if (changer.running)
            return
        what.id = ++asked
        wrong = ""
        if (FileStore.write(folder + "calendar-ask.json", JSON.stringify(what)))
            changer.run()
    }
    function saveEvent(): void {
        if (form === null || form.event && form.event.why !== "" || changer.running)
            return
        const m = meant, e = form.event
        if (!m.ok) {
            if (e)
                form = null                 // nothing was changed
            return
        }
        const at = d => key(d) + "T" + Qt.formatTime(d, "HH:mm")
        change({ do: e ? "change" : "add", title: m.title, s: at(m.start), e: at(m.end), d: m.day, h: e ? e.href : "", m: e ? e.mark : "" })
        if (!e)
            show = m.start
    }
    property var show: null                  // the day of a new event: chosen once it is there
    function answered(): void {
        const path = folder + "calendar-said.json"
        let o = null
        try {
            o = JSON.parse(FileStore.read(path))
        } catch (e) {
        }
        FileStore.write(path, "")               // it may have the text of an event that was taken out: only here in memory
        if (!o || o.id !== asked) {
            wrong = t("That did not work")
            return
        }
        look()
        if (o.error) {
            wrong = t(o.error)
            return
        }
        undone = o.undo ? { event: o.undo } : null
        form = null
        if (show && popup.visible) {
            chosen = start(show)
            popup.month = show.getMonth()
            popup.year = show.getFullYear()
        }
        show = null
    }

    // ---- "Dentist friday 14:00-15:00": the same as Read in CalendarEdit.cs, where it is explained. Change both, then compare them
    function read(text: string, now: date, chosen: var): var {
        const word = text.replace(/\s+/g, " ").trim().split(" "), today = start(now)
        let w = null, rest = word, end = false
        for (let n = Math.min(8, word.length); n > 0 && !w; n--)
            if ((w = when(word.slice(-n).join(" "), today))) {
                end = true
                rest = word.slice(0, -n)
            }
        for (let n = Math.min(8, word.length - 1); n > 0 && !w; n--)
            if ((w = when(word.slice(0, n).join(" "), today)))
                rest = word.slice(n)
        if (end && !w.exact && !w.day !== !w.time)
            for (let n = Math.min(5, rest.length - 1); n > 0; n--) {
                const more = when(rest.slice(0, n).join(" "), today)
                if (!more || more.exact || !more.day === !w.day || !more.day === !more.time || more.day && +more.last !== +more.day)
                    continue
                if (more.day) {
                    w.day = w.last = more.day
                    w.week = more.week
                } else if (+w.last === +w.day) {
                    w.time = more.time
                } else {
                    break
                }
                rest = rest.slice(n)
                break
            }
        const title = rest.join(" ").replace(/^[ ,;:-]+|[ ,;:-]+$/g, ""), said = w !== null
        if (w?.exact)
            return { title: title, start: w.exact[0], end: w.exact[1], day: false, said: said }
        let day = w?.day ?? (chosen ? start(chosen) : today)
        const next = (d, n) => new Date(d.getFullYear(), d.getMonth(), d.getDate() + n), at = minutes => new Date(day.getFullYear(), day.getMonth(), day.getDate(), 0, minutes)
        if (!w?.time)
            return { title: title, start: day, end: next(w?.day ? w.last : day, 1), day: true, said: said }
        if (at(w.time[0]) < now) {
            if (w.week && +day === +today)
                day = next(day, 7)
            else if (!w.day && !chosen)
                day = next(day, 1)
        }
        return { title: title, start: at(w.time[0]), end: at(w.time[1]), day: false, said: said }
    }

    // null, or { day, last, week, time: [from, to] in minutes, exact: [from, to] }
    function when(said: string, today: date): var {
        const s = said.toLowerCase().replace(/,/g, " ").replace(/ +/g, " ").trim(), whole = s.replace(/ (all[ -]day|ganzt\u00e4gig)$/, "")
        const only = dayOf(whole, today, false)
        if (only)
            return { day: only.day, last: only.day, week: only.kind === 2 }
        const span = timeOf(s)
        if (span)
            return { time: span }
        for (let i = s.indexOf(" "); i > 0; i = s.indexOf(" ", i + 1)) {
            const a = s.substring(0, i), b = s.substring(i + 1)
            let d = dayOf(a, today, true), c = d ? timeOf(b) : null
            if (!c) {
                c = timeOf(a)
                d = c ? dayOf(b, today, true) : null
            }
            if (c && d)
                return { day: d.day, last: d.day, week: d.kind === 2, time: c }
        }
        for (const sep of [" - ", " \u2013 ", "-", "\u2013", " to ", " until ", " till ", " bis "])
            for (let i = whole.indexOf(sep); i > 0; i = whole.indexOf(sep, i + 1)) {
                const a = whole.substring(0, i).trim(), b = whole.substring(i + sep.length).trim(), to = dayOf(b, today, false)
                if (to) {
                    let last = to.day, from = null
                    const n = a.match(/^(\d{1,2})\.?$/)
                    if (n && to.kind < 2) {
                        if (Number(n[1]) < 1 || Number(n[1]) >= last.getDate())
                            continue
                        from = { day: new Date(last.getFullYear(), last.getMonth(), Number(n[1])), kind: 0 }
                    } else if (!(from = dayOf(a, today, false))) {
                        continue
                    }
                    if (last < from.day) {
                        if (from.kind === 1)
                            from.day = new Date(from.day.getFullYear() - 1, from.day.getMonth(), from.day.getDate())
                        else if (to.kind > 0)
                            last = to.kind === 1 ? new Date(last.getFullYear() + 1, last.getMonth(), last.getDate()) : new Date(last.getFullYear(), last.getMonth(), last.getDate() + 7)
                    }
                    if (last < from.day)
                        continue
                    return { day: from.day, last: last }
                }
                if (sep.length === 1 || a.includes(sep) || b.includes(sep))
                    continue
                const x = when(a, today), y = when(b, today)
                if (!x?.day || !x.time || !y?.day || !y.time)
                    continue
                const at = (w, minutes) => new Date(w.day.getFullYear(), w.day.getMonth(), w.day.getDate(), 0, minutes), from = at(x, x.time[0]), end = at(y, y.time[0])
                if (end > from)
                    return { day: from, last: from, exact: [from, end] }
            }
        return null
    }

    function timeOf(s: string): var {
        const clock = "(\\d{1,2})(?::(\\d{2}))? ?(am|pm|uhr)?", minute = (h, m, half) => {
            h = Number(h)
            m = Number(m || 0)
            if (half === "am" || half === "pm") {
                if (h < 1 || h > 12)
                    return -1
                h = h % 12 + (half === "pm" ? 12 : 0)
            }
            return h > 24 || m > 59 || h === 24 && m > 0 ? -1 : h * 60 + m
        }
        let m = s.match(new RegExp("^(?:(at|from|um|von|ab) )?" + clock + " ?(?:[-\u2013]|to|until|till|bis) ?" + clock + "$"))
        if (m) {
            const [, lead, h, min, half, h2, min2, half2] = m
            if (!lead && !min && !min2 && !half && !half2)
                return null
            const one = half === "am" || half === "pm", two = half2 === "am" || half2 === "pm"
            let from = minute(h, min, one ? half : two && Number(h) <= 12 ? half2 : ""), to = minute(h2, min2, two ? half2 : one && Number(h2) <= 12 ? half : "")
            if (from < 0 || to < 0)
                return null
            if (one !== two && to <= from) {
                if (two && from >= 720)
                    from -= 720
                else if (one && to < 720)
                    to += 720
            }
            return from >= 1440 ? null : [from, to === from ? to + 60 : to < from ? to + 1440 : to]
        }
        m = s.match(new RegExp("^(?:(at|from|um|von|ab) )?" + clock + "(?: (?:for |f\u00fcr )?(\\d{1,3}) ?(m|min|mins|minutes?|minuten|h|hours?|std|stunden?))?$"))
        if (!m || !m[1] && !m[3] && !m[4])
            return null
        const from = minute(m[2], m[3], m[4]), length = m[5] ? Number(m[5]) * ("hs".includes(m[6][0]) ? 60 : 1) : 60
        return from < 0 || from >= 1440 || length < 1 ? null : [from, from + length]
    }

    function dayOf(said: string, today: date, shorts: bool): var {
        const s = said.replace(/^(?:on|am) /, ""), next = n => new Date(today.getFullYear(), today.getMonth(), today.getDate() + n), locales = [Qt.locale("en_US"), region_]
        if (s === "today" || s === "heute")
            return { day: next(0), kind: 0 }
        if (s === "tomorrow" || s === "morgen")
            return { day: next(1), kind: 0 }
        if (s === "day after tomorrow" || s === "\u00fcbermorgen")
            return { day: next(2), kind: 0 }
        const date = (y, month, d) => {
            const year = y ? Number(y) : today.getFullYear() + (month < today.getMonth() || month === today.getMonth() && Number(d) < today.getDate() ? 1 : 0), real = new Date(year, month, Number(d))
            return year < 1971 || year > 2200 || month < 0 || month > 11 || real.getMonth() !== month || real.getDate() !== Number(d) ? null : { day: real, kind: y ? 0 : 1 }
        }
        const month = word => {
            for (let i = 0; i < 12; i++)
                if (locales.some(l => l.monthName(i, Locale.LongFormat).toLowerCase().startsWith(word) || l.standaloneMonthName(i, Locale.LongFormat).toLowerCase().startsWith(word)))
                    return i
            return -1
        }
        let m = s.match(/^(\d{4})-(\d{1,2})-(\d{1,2})$/)
        if (m)
            return date(m[1], Number(m[2]) - 1, m[3])
        if ((m = s.match(/^(\d{1,2})\. ?(\d{1,2})\. ?(\d{4})?$/)))
            return date(m[3], Number(m[2]) - 1, m[1])
        if ((m = s.match(/^(\d{1,2})(?:\.|st|nd|rd|th)? (?:of )?([^\d\s.]{3,})\.?(?: (\d{4}))?$/)))
            return date(m[3], month(m[2]), m[1])
        if ((m = s.match(/^([^\d\s.]{3,})\.? (\d{1,2})(?:st|nd|rd|th)?(?: (\d{4}))?$/)))
            return date(m[3], month(m[1]), m[2])
        const name = s.replace(/\.+$/, "")
        for (let i = 0; i < 7; i++)
            for (const l of locales) {
                const full = l.dayName(next(i).getDay(), Locale.LongFormat).toLowerCase()
                if (name === full || shorts && name.length >= 2 && full.startsWith(name))
                    return { day: next(i), kind: 2 }
            }
        return null
    }

    function tickTask(i: var): void {
        undone = { item: i, place: 0, answers: [] }
        ask({ do: i.done > 0 ? "open" : "done", id: i.id })
    }
    function undo(): void {
        if (undone.event) {
            form = null
            change({ do: "undo", undo: undone.event })
            return
        }
        ask({ do: "undo", items: [undone] })
        undone = null
    }
    function newTask(): void {
        if (!FileStore.write(folder + "reminders-draft.txt", "day:" + key(chosen)))
            return
        popup.close()
        opener.run()
    }

    function key(d: date): string { return Qt.formatDate(d, "yyyy-MM-dd") }
    function start(d: date): var { return new Date(d.getFullYear(), d.getMonth(), d.getDate()) }

    function look(): void {
        lookTasks()
        const path = folder + "calendar.json"
        const text = FileStore.exists(path) ? FileStore.read(path) : ""
        if (text === "" || text === raw)
            return
        let o
        try {
            o = JSON.parse(text)
        } catch (e) {
            return                          // half written: next time
        }
        raw = text
        const list = [], dots = {}
        for (const a of o.accounts ?? []) {
            for (const e of a.events ?? []) {
                const from = new Date(e.s), to = new Date(e.e)
                list.push({ from: from.getTime(), to: to.getTime(), day: e.d, title: e.t, place: e.p, color: e.c, href: a.own && e.h || "", mark: e.m ?? "", why: e.w ?? "" })
                // each day it touches; one that ends at midnight does not touch the next
                for (let d = start(from), n = 0; n < 62 && (d < to || n === 0); d = new Date(d.getFullYear(), d.getMonth(), d.getDate() + 1), n++) {
                    const k = key(d)
                    dots[k] = dots[k] ?? []
                    if (dots[k].length < 3 && !dots[k].includes(e.c))
                        dots[k].push(e.c)
                }
            }
        }
        list.sort((a, b) => a.from - b.from || (b.day ? 1 : 0) - (a.day ? 1 : 0))
        days = dots
        events = list
        trouble = (o.accounts ?? []).filter(a => a.error).map(a => a.name + ": " + t(a.error)).join("\n")
        own = (o.accounts ?? []).some(a => a.own)
        at = o.at ?? ""
    }

    // from the chosen day on: its events, then the next ones within two weeks, with a line for each day
    readonly property var agenda: {
        const out = [], from = start(chosen), now = new Date()
        let shown = 0
        for (let i = 0; i < 14 && shown < 8; i++) {
            const d = new Date(from.getFullYear(), from.getMonth(), from.getDate() + i), next = new Date(d.getFullYear(), d.getMonth(), d.getDate() + 1)
            const here = events.filter(e => e.from < next.getTime() && (e.to > d.getTime() || e.from >= d.getTime()) && (i === 0 || e.from >= d.getTime()))
            const due = todo.map(x => ({ from: x.due, task: x, is: task(x, d, i === 0) })).filter(x => x.is !== "").slice(0, 30)
            // one that comes again: its time then
            for (const x of due)
                if (x.is === "again")
                    x.from = new Date(key(d) + "T" + (x.task.first.substring(11, 16) || "00:00")).getTime()
            if (here.length + due.length === 0 && i > 0)
                continue
            out.push({ head: true, title: key(d) === key(now) ? t("Today") : region_.toString(d, "dddd, d MMMM"), when: "", place: "", color: "", first: i === 0, soon: next > now })
            if (here.length + due.length === 0)
                out.push({ head: false, title: t("Nothing"), when: "", place: "", color: "", past: true })
            // all in the order of the day; what goes on since yesterday or all day comes first
            const order = x => x.task ? x.from : x.day ? 0 : Math.max(x.from, d.getTime())
            for (const e of here.slice(0, 12).concat(due).sort((a, b) => order(a) - order(b))) {
                shown++
                if (e.task) {
                    const late = e.is === "due" && e.from <= now.getTime()
                    out.push({ head: false, title: e.task.text, place: e.is === "again" ? t("Repeats") : "", color: "", past: e.is !== "due", task: e.task, is: e.is, late: late, ai: e.task.ai === true,
                        when: (e.is === "due" && e.from < d.getTime() ? region_.toString(new Date(e.from), "ddd d MMM") + " " : "") + Qt.formatTime(new Date(e.from), "HH:mm") })
                    continue
                }
                out.push({ head: false, title: e.title || t("No title"), place: e.place, color: e.color, event: e, past: !e.day && e.to < now.getTime(),
                    when: e.day ? t("all day") : (e.from < d.getTime() ? "..." : Qt.formatTime(new Date(e.from), "HH:mm")) + (e.to > e.from ? " - " + (e.to > next.getTime() ? "..." : Qt.formatTime(new Date(e.to), "HH:mm")) : "") })
            }
        }
        return out
    }

    function toggle(): void {
        if (popup.visible) {
            popup.close()
            return
        }
        const now = new Date()
        popup.today = now
        chosen = now
        popup.month = now.getMonth()
        popup.year = now.getFullYear()
        undone = null
        form = null
        look()
        if (calendars) {
            sync.command = [folder + "MadomakaseHelper.exe", "--calendar", "sync"]
            sync.run()
        }
        place()
        popup.open()
    }

    function place(): void { popup.place(root, bar.edge, theme.popup.gap, "center") }

    color: colors.text
    verticalAlignment: Text.AlignVCenter
    Accessible.role: Accessible.Button
    Accessible.name: text
    Accessible.onPressAction: toggle()

    Component.onCompleted: refresh()
    onOtherChanged: refresh()
    Component.onDestruction: popup.hide()

    TimeZones { id: zones }
    Timer { id: tick; onTriggered: root.refresh() }
    // only while the popup is open
    Timer { interval: 700; repeat: true; running: popup.visible; onTriggered: { root.look(); root.flush() } }

    Process { id: sync }
    Process { id: opener; command: [root.folder + "MadomakaseHelper.exe", "--remind", "popup"] }
    Process {
        id: doer

        command: [root.folder + "MadomakaseHelper.exe", "--remind", "do"]
        onChanged: {
            if (running)
                return
            root.lookTasks()
            root.flush()
        }
    }
    Process {
        id: changer

        command: [root.folder + "MadomakaseHelper.exe", "--calendar", "do"]
        onChanged: if (!running) root.answered()
    }
    Process { id: settings; command: [root.folder + "MadomakaseSettings.exe", "--page", "calendar"] }

    Connections {
        target: root.Window.window
        function onVisibleChanged() {
            if (!root.Window.window?.visible)
                popup.hide()
        }
        function onXChanged() { if (popup.visible) root.place() }
        function onYChanged() { if (popup.visible) root.place() }
    }
    Connections {
        target: popup
        function onHeightChanged() { if (popup.visible) root.place() }
    }

    MouseArea {
        anchors.fill: parent
        cursorShape: Qt.PointingHandCursor
        acceptedButtons: Qt.LeftButton | Qt.RightButton
        onClicked: mouse => {
            if (mouse.button === Qt.LeftButton)
                root.toggle()
            else
                root.other = !root.other
        }
    }

    BackdropPopup {
        id: popup

        property real reveal: 0
        property date today: new Date()
        property int month: today.getMonth()
        property int year: today.getFullYear()

        function showMonth(offset: int): void {
            const shown = new Date(year, month + offset, 1)
            month = shown.getMonth()
            year = shown.getFullYear()
        }

        title: "Calendar"
        width: 340
        height: content.implicitHeight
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

            ColumnLayout {
                id: content

                width: parent.width
                spacing: 8

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 0

                    Label {
                        Layout.fillWidth: true
                        text: `${root.region_.standaloneMonthName(popup.month)} ${popup.year}`
                        font.pixelSize: 14
                        font.weight: 600
                        color: root.colors.text
                    }
                    Repeater {
                        model: [{ label: "<", offset: -1 }, { label: ">", offset: 1 }]

                        delegate: Label {
                            required property var modelData

                            text: modelData.label
                            color: arrow.containsMouse ? root.colors.accent : root.colors.text
                            font.pixelSize: 18
                            leftPadding: 8
                            rightPadding: 8
                            MouseArea { id: arrow; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: popup.showMonth(parent.modelData.offset) }
                        }
                    }
                }

                GridLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    columns: 2
                    columnSpacing: 4
                    rowSpacing: 4

                    Item { implicitWidth: 20; implicitHeight: 1 }
                    DayOfWeekRow {
                        Layout.fillWidth: true
                        locale: root.region_
                        delegate: Label {
                            required property string shortName

                            text: shortName
                            color: root.colors.text
                            opacity: 0.6
                            font.pixelSize: 11
                            horizontalAlignment: Text.AlignHCenter
                        }
                    }
                    WeekNumberColumn {
                        Layout.fillHeight: true
                        month: popup.month
                        year: popup.year
                        locale: root.region_
                        delegate: Label {
                            required property int weekNumber

                            text: weekNumber
                            color: root.colors.text
                            opacity: 0.5
                            font.pixelSize: 11
                            horizontalAlignment: Text.AlignHCenter
                            verticalAlignment: Text.AlignVCenter
                        }
                    }
                    MonthGrid {
                        id: grid

                        Layout.fillWidth: true
                        Layout.preferredHeight: 6 * 32
                        month: popup.month
                        year: popup.year
                        locale: root.region_
                        delegate: Label {
                            id: day

                            required property var model
                            readonly property date date: root.start(model.date)
                            readonly property string name: root.key(date)
                            readonly property bool today: name === root.key(popup.today)

                            text: model.day
                            color: today ? root.colors.textOnAccent : root.colors.text
                            opacity: model.month === grid.month ? 1 : 0.35
                            font.pixelSize: 12
                            horizontalAlignment: Text.AlignHCenter
                            verticalAlignment: Text.AlignVCenter

                            Rectangle {
                                anchors.centerIn: parent
                                width: 26
                                height: 26
                                radius: 13
                                z: -1
                                color: day.today ? root.colors.accent : area.containsMouse ? root.colors.selected : "transparent"
                                border.width: day.name === root.key(root.chosen) && !day.today ? 1 : 0
                                border.color: root.colors.accent
                            }
                            Row {
                                anchors { horizontalCenter: parent.horizontalCenter; bottom: parent.bottom; bottomMargin: -1 }
                                spacing: 2
                                Repeater {
                                    model: root.days[day.name] ?? []
                                    delegate: Rectangle {
                                        required property string modelData

                                        width: 4
                                        height: 4
                                        radius: 2
                                        color: modelData || root.colors.accent
                                    }
                                }
                                // tasks: in the colour of the text, as the calendars have colours of their own
                                Rectangle {
                                    visible: root.todo.some(i => ["due", "again"].includes(root.task(i, day.date, false)))
                                    width: 4
                                    height: 4
                                    radius: 2
                                    color: root.colors.text
                                }
                            }
                            MouseArea { id: area; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: root.chosen = day.date }
                        }
                    }
                }

                Rectangle { Layout.fillWidth: true; Layout.leftMargin: 1; Layout.rightMargin: 1; implicitHeight: 1; color: root.colors.divider }

                ColumnLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    visible: root.form !== null
                    spacing: 6

                    readonly property bool fixed: (root.form?.event?.why ?? "") !== ""

                    MadoField {
                        id: entry

                        onVisibleChanged: if (!visible) focus = false           // else it would still take Esc and what is typed
                        Layout.fillWidth: true
                        theme: root.theme
                        visible: !parent.fixed
                        enabled: !changer.running
                        maximumLength: 340
                        placeholderText: root.t("Dentist friday 14:00-15:00")
                        Accessible.name: root.t("Event")
                        onTextChanged: root.wrong = ""
                        Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape) event.accepted = true }      // else the popup closes
                        Keys.onPressed: event => {
                            if (event.key === Qt.Key_Return || event.key === Qt.Key_Enter)
                                root.saveEvent()
                            else if (event.key === Qt.Key_Escape)
                                root.form = null
                            else
                                return
                            event.accepted = true
                        }
                    }
                    Label {
                        Layout.fillWidth: true
                        visible: text !== ""
                        text: root.wrong !== "" ? root.wrong : parent.fixed ? root.t(root.form.event.why === "guests" ? "It has guests. Change it on your phone or in another app, which tells them" : "It repeats. Change it on your phone or in another app") : root.meant ? root.spell(root.meant) : ""
                        textFormat: Text.PlainText
                        wrapMode: Text.Wrap
                        color: root.wrong !== "" ? root.colors.critical : root.colors.textSecondary
                        font.pixelSize: 12
                    }
                    RowLayout {
                        Layout.fillWidth: true
                        spacing: 6

                        MadoButton {
                            theme: root.theme
                            visible: !parent.parent.fixed
                            highlighted: enabled
                            enabled: !changer.running && root.meant?.ok === true
                            text: root.t(changer.running ? "Saving..." : root.form?.event ? "Save" : "Add")
                            onClicked: root.saveEvent()
                        }
                        MadoButton {
                            theme: root.theme
                            visible: !!root.form?.event && !parent.parent.fixed
                            enabled: !changer.running
                            text: root.t("Remove")
                            onClicked: root.change({ do: "remove", h: root.form.event.href, m: root.form.event.mark })
                        }
                        Item { Layout.fillWidth: true }
                        MadoButton { theme: root.theme; text: root.t("Cancel"); onClicked: root.form = null }
                    }
                }

                ScrollView {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 8
                    Layout.preferredHeight: Math.min(320, list.implicitHeight)
                    contentWidth: availableWidth

                    ColumnLayout {
                        id: list

                        width: parent.width - 8
                        spacing: 5

                        Repeater {
                            model: root.agenda

                            delegate: RowLayout {
                                id: line

                                required property var modelData

                                Layout.fillWidth: true
                                Layout.topMargin: modelData.head ? 4 : 0
                                spacing: 8
                                opacity: modelData.past ? 0.5 : 1

                                Rectangle {
                                    visible: !line.modelData.head && line.modelData.when !== "" && !line.modelData.task
                                    Layout.leftMargin: root.tasks ? 5 : 0          // the texts of events and tasks in one line
                                    Layout.rightMargin: root.tasks ? 6 : 0
                                    Layout.fillHeight: true
                                    implicitWidth: 3
                                    radius: 1
                                    color: line.modelData.color || root.colors.accent
                                }
                                Rectangle {
                                    readonly property bool can: line.modelData.task !== undefined && line.modelData.is !== "again"

                                    visible: line.modelData.task !== undefined
                                    Layout.alignment: Qt.AlignTop
                                    Layout.topMargin: 2
                                    implicitWidth: 14
                                    implicitHeight: 14
                                    radius: 7
                                    color: line.modelData.is === "done" ? root.colors.controlHover : "transparent"
                                    border.width: 1.5
                                    border.color: boxArea.containsMouse || line.modelData.late ? root.colors.accent : root.colors.textTertiary
                                    Accessible.role: Accessible.CheckBox
                                    Accessible.name: line.modelData.title
                                    Accessible.checked: line.modelData.is === "done"
                                    Accessible.onPressAction: if (can) root.tickTask(line.modelData.task)

                                    Label { anchors.centerIn: parent; visible: line.modelData.is === "done"; text: "\u2713"; color: root.colors.textSecondary; font.pixelSize: 10 }
                                    MouseArea { id: boxArea; anchors.fill: parent; anchors.margins: -4; enabled: parent.can; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: root.tickTask(line.modelData.task) }
                                }
                                Label { visible: line.modelData.ai === true; Layout.alignment: Qt.AlignTop; Layout.topMargin: 1; text: "\u{f1719}"; color: root.colors.textTertiary; font.family: root.theme.bar.iconFont.family; font.pixelSize: 13 }
                                ColumnLayout {
                                    id: words_

                                    // one of the own calendar: a click changes it
                                    readonly property bool can: !!line.modelData.event?.href

                                    Layout.fillWidth: true
                                    spacing: 1
                                    Accessible.role: can ? Accessible.Button : Accessible.StaticText
                                    Accessible.name: line.modelData.title
                                    Accessible.onPressAction: if (can) root.formEvent(line.modelData.event)

                                    HoverHandler { id: over; enabled: words_.can; cursorShape: Qt.PointingHandCursor }
                                    TapHandler { enabled: words_.can; onTapped: root.formEvent(line.modelData.event) }

                                    // texts of others: never as rich text
                                    Label {
                                        Layout.fillWidth: true
                                        text: line.modelData.title
                                        textFormat: Text.PlainText
                                        elide: Text.ElideRight
                                        maximumLineCount: 2
                                        wrapMode: Text.Wrap
                                        color: line.modelData.head ? root.colors.textSecondary : over.hovered ? root.colors.accent : root.colors.text
                                        font.pixelSize: line.modelData.head ? 12 : 13
                                        font.strikeout: line.modelData.is === "done"
                                    }
                                    Label {
                                        Layout.fillWidth: true
                                        visible: text !== ""
                                        text: [line.modelData.when, line.modelData.place].filter(x => x).join("   ")
                                        textFormat: Text.PlainText
                                        elide: Text.ElideRight
                                        color: line.modelData.late ? root.colors.accent : root.colors.textTertiary
                                        font.pixelSize: 12
                                    }
                                }
                                MadoButton {
                                    visible: line.modelData.first === true && root.own && root.form === null
                                    theme: root.theme
                                    leftPadding: 9
                                    rightPadding: 9
                                    topPadding: 3
                                    bottomPadding: 3
                                    font.pixelSize: 12
                                    text: "+ " + root.t("Event")
                                    onClicked: root.formEvent(null)
                                }
                                MadoButton {
                                    visible: line.modelData.first === true && root.tasks && line.modelData.soon
                                    theme: root.theme
                                    leftPadding: 9
                                    rightPadding: 9
                                    topPadding: 3
                                    bottomPadding: 3
                                    font.pixelSize: 12
                                    text: "+ " + root.t("Task")
                                    ToolTip.visible: hovered
                                    ToolTip.delay: 500
                                    ToolTip.text: root.t("A new task on this day")
                                    onClicked: root.newTask()
                                }
                            }
                        }
                    }
                }

                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    visible: root.trouble !== ""
                    text: root.trouble
                    textFormat: Text.PlainText
                    wrapMode: Text.Wrap
                    color: root.colors.critical
                    font.pixelSize: 12
                }

                Rectangle {
                    Layout.fillWidth: true
                    Layout.leftMargin: 1
                    Layout.rightMargin: 1
                    Layout.bottomMargin: 1
                    implicitHeight: 34
                    color: root.colors.backgroundSecondary

                    Label {
                        anchors { left: parent.left; leftMargin: 14; verticalCenter: parent.verticalCenter }
                        text: !root.calendars ? root.t("Connect a calendar") : sync.running ? root.t("Fetching...") : root.t("Fetch again") + (root.at ? "   " + Qt.formatTime(new Date(root.at), "HH:mm") : "")
                        color: again.containsMouse ? root.colors.text : root.colors.textSecondary
                        font.pixelSize: 12
                        MouseArea {
                            id: again
                            anchors.fill: parent
                            anchors.margins: -5
                            hoverEnabled: true
                            cursorShape: Qt.PointingHandCursor
                            onClicked: {
                                if (!root.calendars) {
                                    settings.start()
                                    popup.close()
                                    return
                                }
                                sync.command = [root.folder + "MadomakaseHelper.exe", "--calendar", "sync", "now"]
                                sync.run()
                            }
                        }
                    }
                    Label {
                        anchors { right: toSettings.left; rightMargin: 18; verticalCenter: parent.verticalCenter }
                        visible: root.undone !== null
                        text: root.t("Undo")
                        color: undoArea.containsMouse ? root.colors.text : root.colors.textSecondary
                        font.pixelSize: 12
                        MouseArea { id: undoArea; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: root.undo() }
                    }
                    Label {
                        id: toSettings

                        anchors { right: parent.right; rightMargin: 14; verticalCenter: parent.verticalCenter }
                        text: root.t("Settings")
                        color: setArea.containsMouse ? root.colors.text : root.colors.textSecondary
                        font.pixelSize: 12
                        MouseArea { id: setArea; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: { settings.start(); popup.close() } }
                    }
                }
            }
        }
    }
}
