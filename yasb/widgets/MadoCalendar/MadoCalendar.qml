// madomakase: the time or the date with a calendar that shows your events and tasks. Not a widget of its own: MadoTime and MadoDate use it
// in place of YASB's clock when a calendar is set up in Settings > Calendar or the Tasks widget is on the bar (BarConfig.cs). Click: the
// calendar. A day: what is on it. Right-click on the bar: the other format. MadomakaseHelper fetches the events (Calendar.cs) when the popup opens.
// The tasks are those of the Tasks widget (MadoRemind.qml, Remind.cs): the list is read here, and what is ticked off goes to the helper in a
// file. "New task" opens that widget with the day, over reminders-draft.txt. Nothing of them is read while the popup is closed.
// The calendar on the server of Settings > Sync Devices is one of your own: "+ Event" makes one there ("Dentist friday 14:00-15:00"), a click on one
// changes it or takes it out. What to do goes to the helper in calendar-ask.json (CalendarEdit.cs), and it answers in calendar-said.json.
// The search (Ctrl+F, or just type) looks through what is here; "Search all years", and a month far from today, are asked for with calendar-find.json
// (CalendarFind.cs). F11: all of the screen, with the events written into the days, and the year. Day, Week, Month and Year: Ctrl+1, 2, 3, 4, or Enter and Backspace.
// With the mouse: an event is dragged to another time, day or person, at its ends it is made longer or shorter, with Ctrl it is copied. Drawing on
// empty time makes a new one, with the right button (or Shift) time that is blocked. A right-click opens a menu (MadoPick.qml). Of a series it asks
// whether only this one is meant, this one and those after it, or all. Ctrl+Z and Ctrl+Y go back and forth through what was changed.
// Keys: the arrows go through the days, Tab into the list and back; there Enter changes, Space ticks off, Del removes, Ctrl+Z undoes, as in the Tasks widget (dayKey).
// In a team there are two sides (MadoSides.qml): "Just for me", and "With others" with the work calendars and that of the company. That one opens with
// the day, a column for each person: when, what, where, and the colour says what kind it is (the names of the colours come from the server).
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
import "../MadoPick"
import "../MadoSides"
import "../MadoWords"

Label {
    id: root

    required property BarBase bar
    property string format: "HH:mm"
    property string alternateFormat: "ddd d MMM yyyy  HH:mm"
    font.kerning: false                       // Arimo moves two 1 together: 11:11 would be narrower than 11:12
    property string region: ""
    property bool calendars: true            // one is set up
    property bool birthdays: false           // those of the contacts are shown (Settings > Calendar)
    property bool tasks: false               // the Tasks widget is on the bar, and its tasks are wanted here

    readonly property MadoWords lang: MadoWords {}
    function t(s: string): string { return lang.t(s) }

    readonly property var theme: bar.theme
    readonly property var colors: theme.colors
    readonly property var region_: region ? Qt.locale(region) : Qt.locale()
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\"
    property bool other: false
    property int minute: 0                    // of the day: the line of now in the view of a day

    // calendar.json: { at, accounts: [ { name, error, calendars, events: [ { s, e: from, to; d: all day; t: title; p: place; c: colour } ] } ] }
    property string raw: ""
    property var accounts: []
    property var events: []                   // with from, to as numbers
    property var days: ({})                   // "2026-12-24": its events
    property string trouble: ""
    property string at: ""
    property bool own: false                  // there is a calendar that can be changed
    // the working time of Settings > Calendar, or that of the server (work.json, WorkTime.cs): { hours: { "": for each day of the week from Sunday on [[from, to]] in minutes, login: of one of the team }, days: { "2026-12-25": its name } }
    property var work: ({})
    property string readWork: ""
    function lookWork(): void {
        const path = folder + "work.json", text = FileStore.exists(path) ? FileStore.read(path) : ""
        if (text === readWork)
            return
        try {
            work = text === "" ? {} : JSON.parse(text) ?? {}
            readWork = text
        } catch (e) {
            // half written: next time
        }
    }
    // the name of a holiday or a day off; "": it is none
    function freeDay(d: date): string { return work.days?.[key(d)] ?? "" }
    // when somebody works on that day: [[from, to]], [] not at all, null: nobody said. who: a login or "company"; undefined: one's own calendar
    function hoursOf(d: date, who: var): var {
        const all = work.hours ?? {}, of = all[who === "company" ? "" : who ?? mine] ?? all[""]
        return !of ? null : freeDay(d) !== "" ? [] : of[d.getDay()] ?? []
    }
    // the event that is being written: null, or { event: the one to change, null for a new one; text: how the line began }
    property var form: null
    property string wrong: ""                // why the last one could not be saved
    property date chosen: new Date()

    function refresh(): void {
        text = zones.format("", other ? alternateFormat : format, region)
        const now = new Date()
        minute = now.getHours() * 60 + now.getMinutes()
        tick.interval = (other ? alternateFormat : format).includes("s") ? 1000 - now.getMilliseconds() : 60000 - now.getSeconds() * 1000 - now.getMilliseconds()
        tick.restart()
    }

    // reminders.json: the list of the Tasks widget
    property string rawTasks: ""
    property var dated: []                   // those with a time
    // those of the side that is open; of the team only when somebody wants to see them
    readonly property var todo: !others ? dated.filter(i => !i.who) : tasksToo ? dated.filter(i => i.who && !veiled.includes(i.who)) : []

    function lookTasks(): void {
        const path = folder + "reminders.json"
        const text = tasks && FileStore.exists(path) ? FileStore.read(path) : ""
        if (text === "" || text === rawTasks)
            return
        try {
            const o = JSON.parse(text)
            dated = (o.items ?? []).filter(i => i && i.due > 0 && !i.note)      // a notice says what is here anyway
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

    // ---- the contacts (MadoContacts.qml): one whose name stands in a title
    property var people: []
    property string rawPeople: ""
    function lookPeople(): void {
        const path = folder + "contacts.json", text = FileStore.exists(path) ? FileStore.read(path) : ""
        if (text === rawPeople)
            return
        try {
            people = text === "" ? [] : (JSON.parse(text).items ?? []).map(i => ({ h: i.h, name: i.name, low: i.name.toLowerCase(), birthday: i.birthday, org: i.org ?? "", address: i.address ?? "", mail: i.mails?.[0]?.[1] ?? "", file: i.h.substring(i.h.lastIndexOf("/") + 1) })).filter(i => i.low !== "")
            rawPeople = text
        } catch (e) {
            // half written: next time
        }
    }
    function person(title: string): var {
        const s = title.toLowerCase(), end = c => c === undefined || !(/[0-9]/.test(c) || c.toLowerCase() !== c.toUpperCase())
        let best = null
        for (const p of people) {
            const i = p.low.length > 2 ? s.indexOf(p.low) : -1           // a "Jo" is too often something else
            if (i >= 0 && end(s[i - 1]) && end(s[i + p.low.length]) && p.low.length > (best?.low.length ?? 0))
                best = p
        }
        return best
    }
    // who an event is with: those who were written down there, else somebody whose name is in the title
    function contact(p: var): var { return people.find(x => p.c !== "" && x.file === p.c) ?? people.find(x => x.low === p.n.toLowerCase()) ?? null }
    function personOf(e: var, title: string): var {
        for (const p of e?.with ?? []) {
            const found = contact(p)
            if (found)
                return found
        }
        return person(title)
    }
    // the mail addresses: only what is one goes to another program
    readonly property var mailLike: /^[^\s@<>"?&%]{1,64}@[^\s@<>"?&%\/\\]{1,190}$/
    function mailsOf(e: var): var { return [...new Set((e.with ?? []).map(p => contact(p)?.mail ?? "").concat((e.guests ?? []).map(g => g.m)).filter(m => mailLike.test(m)))] }
    function writeTo(e: var): void {
        const to = mailsOf(e)
        if (to.length === 0)
            return
        Qt.openUrlExternally("mailto:" + to.map(m => encodeURIComponent(m).replace("%40", "@")).join(",") + "?subject=" + encodeURIComponent(e.title) + "&body=" + encodeURIComponent([e.title, span(e), e.place].filter(x => x).join("\r\n") + "\r\n"))
        popup.close()
    }
    function openPerson(p: var): void {
        if (!p || !FileStore.write(folder + "contacts-open.txt", p.h))
            return
        popup.close()
        toPerson.restart()
    }

    // their birthdays, last year to in five years
    function birthdayEvents(): var {
        const out = [], y0 = new Date().getFullYear() - 1
        for (const p of birthdays ? people : []) {
            const m = /^(\d{4}|--)-?(\d\d)-(\d\d)$/.exec(p.birthday ?? "")
            if (!m)
                continue
            for (let y = y0; y < y0 + 7; y++) {
                const d = new Date(y, +m[2] - 1, Math.min(+m[3], new Date(y, +m[2], 0).getDate())), age = m[1] === "--" ? 0 : y - +m[1]
                if (age >= 0)
                    out.push({ from: d.getTime(), to: new Date(y, d.getMonth(), d.getDate() + 1).getTime(), day: true, title: p.name + (age > 0 ? " (" + age + ")" : ""), place: t("Birthday"), color: "", href: "", mark: "", why: "", freq: "yearly", slot: "", notices: [], series: "contact" + p.h, person: p })
            }
        }
        return out
    }
    onRawPeopleChanged: if (birthdays) rebuild()

    // ---- a team (Team.cs): the work calendars of the others and that of the company are shown, and can be written into
    property var team: []                    // { login, name, color, me }, the company at the end; empty: there is none
    property var teamKinds: ({})             // what the colours mean there: { "tomato": "Customer visit" }
    property var ownKinds: ({})              // and in one's own calendar
    readonly property var kinds: others ? teamKinds : ownKinds
    // one's own calendars, if there are several (the console of madomakase-server makes them): the first is that of madomakase
    property var mines: []                   // { login: "" or "=madomakase-calendar-1a2b3c4d", name, color }
    function mineOf(id: string): string { const m = /\/(madomakase-calendar-[0-9a-f]{8})\/?$/.exec(id); return m ? "=" + m[1] : "" }
    readonly property bool others: sides.others
    readonly property string mine: team.find(p => p.me)?.login ?? ""
    readonly property var cols: { const on = team.filter(p => !veiled.includes(p.login)); return on.length > 0 ? on : team }
    readonly property bool columns: others && view === "day"
    property bool tasksToo: false            // the tasks of the team are shown as well
    function showTasks(on: bool): void { tasksToo = on; sides.keep("calendar_tasks", on) }
    onOthersChanged: {
        form = null
        seek.text = ""
        unmark()
        if (others || view === "day")
            look_(others ? "day" : "month")
        rebuild()
    }
    property string readTeam: ""
    property var veiled: []                  // whose are not shown on this PC: "" one's own, a login, "company"
    property bool readVeiled: false
    function lookTeam(): void {
        const path = folder + "team.json", text = FileStore.exists(path) ? FileStore.read(path) : "", kept = folder + "calendar-veiled.json"
        try {
            if (!readVeiled && text !== "") {
                veiled = FileStore.exists(kept) ? JSON.parse(FileStore.read(kept)) : []
                readVeiled = true
                raw = ""
            }
            if (text === readTeam)
                return
            const o = text === "" ? {} : JSON.parse(text)
            team = (o.people ?? []).map(p => ({ login: p.login, name: p.me ? t("Me") : p.name, color: p.color, me: p.me })).concat(o.company?.calendar ? [{ login: "company", name: t("Company"), color: o.company.color, me: false }] : [])
            teamKinds = o.colors ?? {}
            readTeam = text
        } catch (e) {
            // half written: next time
        }
    }
    function veil(who: string): void {
        veiled = veiled.includes(who) ? veiled.filter(w => w !== who) : veiled.concat([who])
        FileStore.write(folder + "calendar-veiled.json", JSON.stringify(veiled))
        rebuild()
    }
    // all of an event for the mouse that rests on it. Without a "<" nothing in it can be taken for rich text
    function told(e: var): string { return [e.title || t("No title"), span(e), e.place, (e.with ?? []).map(p => p.n).join(", "), e.who ? named(e.who) : e.cal ? mines.find(c => c.login === e.cal)?.name : ""].filter(x => x).join("\n").replace(/</g, "\u2039") }
    function named(who: var): string { return who ? team.find(p => p.login === who)?.name ?? who : "" }
    // whose calendars a new event goes into
    property var whom: [""]
    function pressWhom(who: string): void {
        const usual = others ? mine : "", next = whom.includes(who) ? whom.filter(w => w !== who) : whom.length === 1 && whom[0] === usual ? [who] : whom.concat([who])
        whom = next.length === 0 ? [usual] : next
    }

    // ---- the own calendar
    property string rhythm: ""               // how it repeats: "", "daily", "weekdays", "weekly", "biweekly", "monthly", "yearly"; "other": a rule of another app
    property var weekOn: []                  // each week on these days (0: Sunday); empty: on the day it begins
    property bool blocked: false             // time that is kept free
    property var joined: []                  // who it is with: { n: name, c: file of the contact }
    property string scope: "one"             // of a series: "one", "after" (and those after it), "" all of them
    readonly property var rhythms: [{ id: "", name: "Once" }, { id: "daily", name: "Every day" }, { id: "weekdays", name: "Working days" }, { id: "weekly", name: "Every week" }, { id: "biweekly", name: "Every 2 weeks" }, { id: "monthly", name: "Every month" }, { id: "yearly", name: "Every year" }]
    property var ring: null                  // the notice: { m: minutes before, days: counted in days }, null: none
    // the colours to choose from, by their names in CSS (Appointment.Colours in CalendarEdit.cs); "": that of the calendar
    readonly property var tints: [{ id: "", name: "The calendar's colour" }, { id: "tomato", name: "Red" }, { id: "darkorange", name: "Orange" }, { id: "gold", name: "Yellow" }, { id: "mediumseagreen", name: "Green" }, { id: "lightseagreen", name: "Turquoise" }, { id: "dodgerblue", name: "Blue" }, { id: "mediumpurple", name: "Purple" }, { id: "hotpink", name: "Pink" }, { id: "slategray", name: "Grey" }]
    property string tint: ""
    readonly property bool kindly: Object.keys(kinds).length > 0
    property bool rung: false                // somebody chose it: else one that is there stays as it is
    // Of whole days a notice counted in days comes at 9:00, not at midnight
    function before(r: var, day: bool): int { return r.m - (day && r.days ? 540 : 0) }
    function ringOf(e: var): var {
        const n = e.notices[0]
        return n === undefined ? null : e.day && (n + 540) % 1440 === 0 ? { m: n + 540, days: true } : { m: n, days: n > 0 && n % 1440 === 0 }
    }
    function setRing(r: var): void {
        const x = extras(entry.text)
        rhythm = meant.kind
        if (x.kind !== "" || x.ring)
            entry.text = x.text             // else the words in the text would count
        ring = r
        rung = true
    }
    function setRhythm(kind: string): void {
        const x = extras(entry.text)
        if (x.ring) {
            ring = x.ring
            rung = true
        }
        if (x.kind !== "" || x.ring)
            entry.text = x.text
        rhythm = kind
        if (kind !== "weekly" && kind !== "biweekly")
            weekOn = []
    }
    function pressDay(d: int): void {
        const now = weekOn.length > 0 ? weekOn : [meant.start.getDay()], next = now.includes(d) ? now.filter(x => x !== d) : now.concat([d])
        weekOn = next.length > 0 ? next : now
    }
    function join_(name: string, file: string): void {
        name = name.replace(/\s+/g, " ").trim()
        if (name !== "" && !joined.some(p => p.n.toLowerCase() === name.toLowerCase()))
            joined = joined.concat([{ n: name, c: file }])
        withField.text = ""
    }
    // contacts that fit what is typed there
    readonly property var fitting: {
        const s = fold(withField.text).trim()
        return s === "" ? [] : people.filter(p => fold(p.name).split(/[ -]/).some(w => w.startsWith(s)) || fold(p.name).includes(s) || fold(p.org).startsWith(s)).slice(0, 4)
    }
    // "3 days", "90 min" in the small field
    function amount(said: string): var {
        const x = extras("x " + said.trim() + " before")
        return x.text === "x" ? x.ring : null
    }
    function amountOf(r: var): string {
        return r === null ? "" : r.m > 0 && r.m % 1440 === 0 ? r.m / 1440 + " d" : r.m > 0 && r.m % 60 === 0 ? r.m / 60 + " h" : r.m + " min"
    }
    // time: "14:00-15:00" for a new one, if somebody chose it in the view of a day; who: in whose column
    function formEvent(e: var, time: var, who: var): void {
        const at = d => written(d) + " " + Qt.formatTime(d, "HH:mm")
        let when = ""
        if (e) {
            const from = new Date(e.from), to = new Date(e.to), last = new Date(to.getFullYear(), to.getMonth(), to.getDate() - 1)
            when = e.day ? written(from) + (last > from ? " - " + written(last) : "") : e.to - e.from < 86400000 ? at(from) + "-" + Qt.formatTime(to, "HH:mm") : at(from) + " - " + at(to)
        }
        wrong = ""
        whom = [others ? who || marked?.event?.who || marked?.task?.who || mine : ""]
        form = { event: e, text: e ? (e.title + " " + when).trim() : "" }
        rhythm = e?.freq ?? ""
        weekOn = e?.weekOn ?? []
        blocked = e?.blocked ?? false
        joined = e?.with ?? []
        scope = e && e.slot !== "" && e.freq !== "yearly" ? "one" : ""
        tint = e?.tint ?? ""
        withField.text = ""
        endField.text = e?.until ? written(new Date(e.until + "T00:00")) : ""
        notesField.text = e?.notes ?? ""
        placeField.text = e?.place ?? ""
        ring = e ? ringOf(e) : null
        rung = false
        amountField.text = ring && !rings(e.day).some(r => r.m === ring.m && r.days === ring.days) ? amountOf(ring) : ""
        entry.text = e ? form.text : time ? " " + time : ""
        if (!e || e.why === "")
            Qt.callLater(() => { entry.forceActiveFocus(); entry.cursorPosition = e ? e.title.length : time ? 0 : entry.length })
    }
    // a day as it stands in the line, and as read() understands it: "12.1.2027" where a day is written so, else "2027-01-12"
    function written(d: date): string { return lang.dots(region_) ? d.getDate() + "." + (d.getMonth() + 1) + "." + d.getFullYear() : key(d) }
    // until when it repeats: "2026-12-24"; "": on and on; null: that is no day
    readonly property var until: {
        const s = endField.text.trim().toLowerCase()
        if (s === "")
            return ""
        const d = dayOf(s, start(new Date()), true)
        return d ? key(d.day) : null
    }
    readonly property string named_: blocked ? t("Reserved") : ""        // blocked time needs no title of its own
    // what stands in the line. Of an event only what somebody changed: the rest may be more than what is shown here
    readonly property var meant: {
        if (form === null)
            return null
        const e = form.event, r = read(entry.text, new Date(), e ? new Date(e.from) : chosen), notes = notesField.text.trim()
        if (!e) {
            const kind = r.kind || rhythm
            return { title: r.title || named_, start: r.start, end: r.end, day: r.day, kind: kind, ring: r.ring ?? ring, notices: null, ok: (r.title || named_) !== "" && (kind === "" || until !== null) }
        }
        const was = read(form.text, new Date(), new Date(e.from)), same = !r.said || +r.start === +was.start && +r.end === +was.end && r.day === was.day
        const title = r.title === was.title ? "" : r.title
        const day = same ? e.day : r.day, kind = r.kind && r.kind !== was.kind ? r.kind : rhythm, turned = rung || r.ring !== null || day !== e.day && e.notices.length === 1
        const again = scope !== "one" && kind !== "other" && (kind !== e.freq || kind !== "" && (until !== (e.until ?? "") || JSON.stringify(weekOn) !== JSON.stringify(e.weekOn)))
        // notices: those of the event, as nobody changed them. again: how it repeats is another way now; moved: when it is
        return { title: title, start: same ? new Date(e.from) : r.start, end: same ? new Date(e.to) : r.end, day: day, kind: kind, ring: r.ring ?? ring, notices: turned ? null : e.notices, again: again, moved: !same,
            ok: (kind === "" || until !== null) && (title !== "" || !same || again || turned || tint !== e.tint || placeField.text.trim() !== e.place || blocked !== e.blocked || !e.cut && notes !== e.notes || JSON.stringify(joined) !== JSON.stringify(e.with)) }
    }
    // what else is at that time, for the same person
    readonly property var clash: {
        const m = meant
        if (m === null || m.day || !popup.visible)
            return []
        const a = m.start.getTime(), b = m.end.getTime(), e = form.event, who = e ? [e.who] : whom.map(w => w.startsWith("=") ? "" : w)
        return events.filter(x => !x.day && x.from < b && x.to > a && who.includes(x.who) && !(e && x.href === e.href && x.slot === e.slot)).slice(0, 3)
    }
    // a holiday, or not in the working hours: only said, it can be saved. Of a team that counts for what the others see, not for one's own calendar
    readonly property string unusual: {
        const m = meant
        if (m === null || !popup.visible)
            return ""
        const free = freeDay(m.start)
        if (free !== "")
            return t("A day off") + ": " + free
        if (m.day)
            return ""
        const a = m.start.getHours() * 60 + m.start.getMinutes(), b = a + (m.end - m.start) / 60000, e = form.event, who = e ? [e.who] : whom
        const out = who.filter(w => mine === "" || w !== "" && !w.startsWith("=")).filter(w => {
            const h = hoursOf(m.start, mine === "" ? undefined : w)
            // over a break it may go on, but not lie in it
            return h !== null && (h.length === 0 || a < h[0][0] || b > h[h.length - 1][1] || !h.some(s => a < s[1] && b > s[0]))
        })
        return out.length === 0 ? "" : t("Outside the working hours") + (mine === "" || who.length === 1 && who[0] === mine ? "" : ": " + out.map(named).join(", "))
    }
    function spell(m: var): string {
        const day = d => lang.date(region_, d, d.getFullYear() === new Date().getFullYear() ? "ddd d MMM" : "ddd d MMM yyyy"), time = d => Qt.formatTime(d, "HH:mm")
        const last = new Date(m.end.getFullYear(), m.end.getMonth(), m.end.getDate() - 1), s = m.start
        const when = m.day ? day(s) + (last > s ? " \u2013 " + day(last) : "") + ", " + t("all day")
            : day(s) + ", " + time(s) + (key(s) === key(m.end) || m.end - s < 86400000 ? " \u2013 " + time(m.end) : " \u2013 " + day(m.end) + ", " + time(m.end))
        const said = (m.notices ?? (m.ring ? [before(m.ring, m.day)] : [])).map(n => new Date(s.getFullYear(), s.getMonth(), s.getDate(), s.getHours(), s.getMinutes() - n)).map(d => day(d) + ", " + time(d))
        const many = m.kind === "" ? "" : ", " + (m.kind === "other" ? t("Repeats") : t(rhythms.find(r => r.id === m.kind).name).toLowerCase()) + (until ? " " + t("until") + " " + day(new Date(until + "T00:00")) : "")
        return when + many + (said.length > 0 ? "\n" + t("Notice") + ": " + said.join("; ") : "")
    }
    // One after the other, also when somebody is faster than the server. Each has the mark of what it changes: the one from before it gives a new one
    property int asked: 0
    property var line_: []
    function change(what: var): void {
        what.id = ++asked
        wrong = ""
        line_ = line_.concat([what])
        send()
    }
    function send(): void {
        if (changer.running || line_.length === 0)
            return
        if (FileStore.write(folder + "calendar-ask.json", JSON.stringify(line_[0])))
            changer.run()
        else
            line_ = []
    }
    // which one is meant: where it is, its mark, and of a series the time it would be at by its rule
    property var marks_: ({})                // those that came while something was dragged: the event that is held has the old one
    function which(e: var, what: var): var { return Object.assign({ h: e.href, m: marks_[e.href] ?? e.mark, i: e.slot, o: at_(new Date(e.from)) }, what) }
    function at_(d: date): string { return key(d) + "T" + Qt.formatTime(d, "HH:mm") }
    // of a series it asks first. where: { x, y } in the popup, null: in its middle
    function scoped(e: var, what: var, where: var): void {
        if (e.slot === "") {
            change(which(e, what))
            return
        }
        const go = s => () => change(which(e, Object.assign({ which: s }, what))), all = { text: t("All of them"), glyph: "\u{f0456}", run: go("") }
        const some = [{ text: t("Only this one"), glyph: "\u{f00f6}", run: go("one") }]
        if (what.to === undefined) // into another calendar goes one of them or the whole series
            some.push({ text: t("This one and those after it"), glyph: "\u{f0054}", run: go("after") })
        openPick(where, e.freq === "yearly" ? [all].concat(some) : some.concat([all]), t(what.do === "remove" ? "It repeats. Remove which?" : "It repeats. Change which?"))
    }
    function removeEvent(e: var, where: var): void { scoped(e, { do: "remove" }, where) }
    function saveEvent(): void {
        if (form === null || form.event && form.event.why !== "" || changer.running)
            return
        if (withField.text.trim() !== "")
            fitting.length === 1 ? join_(fitting[0].name, fitting[0].file) : join_(withField.text, "")
        const m = meant, e = form.event
        if (!m.ok) {
            if (until === null && m.kind !== "")
                endField.forceActiveFocus() // that is no day
            else if (e)
                form = null                 // nothing was changed
            else
                entry.forceActiveFocus()    // what is it?
            return
        }
        const what = { do: e ? "change" : "add", title: m.title }
        if (!e || m.moved || m.day !== e.day)
            Object.assign(what, { s: at_(m.start), e: at_(m.end), d: m.day })
        if (!e && m.kind !== "" || e && m.again)
            Object.assign(what, { r: m.kind, u: until, wd: weekOn })
        if (tint !== (e?.tint ?? ""))
            what.k = tint
        if (placeField.text.trim() !== (e?.place ?? ""))
            what.l = placeField.text.trim()
        if (blocked !== (e?.blocked ?? false))
            what.b = blocked
        if (!e?.cut && notesField.text.trim() !== (e?.notes ?? ""))
            what.x = notesField.text.trim()
        if (JSON.stringify(joined) !== JSON.stringify(e?.with ?? []))
            what.with = joined
        if (!e && (others || mines.length > 0))
            what.for = whom
        if (!m.notices)
            what.n = m.ring ? before(m.ring, m.day) : null
        change(e ? which(e, Object.assign({ which: scope }, what)) : what)
        if (!e)
            show = m.start
    }
    property var show: null                  // the day of a new event: chosen once it is there
    // the ones there are buttons for
    function rings(day: bool): var {
        return day ? [{ name: "Same day", m: 0, days: true }, { name: "1 day", m: 1440, days: true }, { name: "1 week", m: 10080, days: true }]
            : [{ name: "10 min", m: 10, days: false }, { name: "1 hour", m: 60, days: false }, { name: "1 day", m: 1440, days: true }, { name: "1 week", m: 10080, days: true }]
    }
    function answered(): void {
        const path = folder + "calendar-said.json"
        let o = null
        try {
            o = JSON.parse(FileStore.read(path))
        } catch (e) {
        }
        FileStore.write(path, "")               // it may have the text of an event that was taken out: only here in memory
        const what = line_[0]
        line_ = line_.slice(1)
        if (!o || o.id !== what?.id) {
            wrong = t("That did not work")
            line_ = steps = []
            held = null
            return
        }
        // what waits, and what can be taken back, may be about the same events: with their new marks
        const marks = o.marks ?? {}
        marks_ = Object.assign({}, marks_, marks)
        const fresh = u => u.all ? { all: u.all.map(fresh) } : marks[u.href] !== undefined ? Object.assign({}, u, { mark: marks[u.href] }) : u
        const renew = list => list.map(u => u.event ? { event: fresh(u.event) } : u)
        past = renew(past)
        future = renew(future)
        line_ = line_.map(w => w.h && marks[w.h] !== undefined ? Object.assign({}, w, { m: marks[w.h] }) : w)
        if (!o.error) {
            // what was looked up may be the old version of it
            const words = foundFor
            extra = []
            months = {}
            foundFor = ""
            if (words !== "" && words === query)
                find({ words: words })
            later.restart()
        }
        if (line_.length === 0)
            held = null
        raw = ""
        look()
        if (o.error) {
            wrong = t(o.error)
            line_ = steps = []
            held = null
            return
        }
        if (o.undo) {
            if (what.back === "undo")
                future = future.concat([{ event: o.undo }])
            else {
                past = past.concat([{ event: o.undo }]).slice(-50)
                if (what.back !== "redo")
                    future = []
            }
        }
        if (line_.length > 0) {
            send()
            return
        }
        if (follow !== null) {
            const f = follow
            follow = null
            show_(f.day)
            mark = f.row
            markIn = f.where
        }
        form = null
        if (show && popup.visible)
            show_(show)
        show = null
        step_()
    }

    // ---- "Dentist friday 14:00-15:00": the same as Read in CalendarEdit.cs, where it is explained. Change both, then compare them
    function read(text: string, now: date, chosen: var): var {
        const x = extras(text), r = readWhen(x.text, now, chosen)
        r.kind = x.kind
        r.ring = x.ring
        return r
    }
    // "every year", "every monday", and at the end "2 days before"
    readonly property var repeats: {
        const days = "mondays?|tuesdays?|wednesdays?|thursdays?|fridays?|saturdays?|sundays?|mon|tue|wed|thu|fri|sat|sun|montag|dienstag|mittwoch|donnerstag|freitag|samstag|sonnabend|sonntag", alone = "(?= \\d{1,4}[.: -]|$)"
        return [["yearly", "every year|each year|jedes jahr|(?:yearly|annually|j\u00e4hrlich)(?= \\d{1,4}[.-]|$)"], ["daily", "(?:every|each) day|jeden tag|(?:daily|t\u00e4glich)" + alone], ["weekdays", "(?:every|each) (?:weekday|workday|working day)|jeden (?:werktag|arbeitstag)|werktags"],
            ["biweekly", "every (?:2|two|other|second) weeks?|alle (?:2|zwei) wochen|jede zweite woche"], ["weekly", "(?:every|each) week|jede woche|(?:weekly|w\u00f6chentlich)" + alone],
            ["monthly", "(?:every|each) month|jeden monat|(?:monthly|monatlich)" + alone], ["weekly", "(?:every|each|jeden) (?=(?:" + days + ")(?: |$))"]].map(r => ({ id: r[0], is: new RegExp("(?:^| )(?:" + r[1] + ")" + (r[1].endsWith(" |$))") ? "" : "(?= |$)"), "i") }))
    }
    function extras(said: string): var {
        let text = said.replace(/\s+/g, " ").trim(), kind = "", ring = null
        for (let i = 0; i < 2; i++) {
            let m = text.match(/(?:^| )(?:(?:and )?(?:remind|notify|tell)(?: me)? |(?:erinnere|erinnern|erinnerung)(?: mich)? )?(\d{1,3}|an?|one|eine[mnr]?|ein) ?(m|min|mins|minutes?|minuten?|h|hours?|std|stunden?|d|days?|tag(?:en?)?|w|weeks?|wochen?) (?:before|vorher|davor)$/i)
            if (m && ring === null) {
                const unit = m[2][0].toLowerCase(), one = unit === "m" ? 1 : unit === "h" || unit === "s" ? 60 : unit === "w" ? 10080 : 1440, n = /^\d/.test(m[1]) ? Number(m[1]) : 1
                if (n * one <= 366 * 1440) {
                    ring = { m: n * one, days: one >= 1440 }
                    text = text.substring(0, m.index)
                }
            }
            for (const r of kind === "" ? repeats : []) {
                m = text.match(r.is)
                if (m) {
                    kind = r.id
                    text = (text.substring(0, m.index) + " " + text.substring(m.index + m[0].length).trim()).trim()
                    break
                }
            }
        }
        return { text: text.trim(), kind: kind, ring: ring }
    }
    function readWhen(text: string, now: date, chosen: var): var {
        const word = text.split(" "), today = start(now)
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
        // "monday" on a monday that was chosen: that one
        if (w?.week && chosen && start(chosen) >= today && chosen.getDay() === w.day.getDay())
            w.day = w.last = start(chosen)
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
        const s = said.toLowerCase().replace(/,/g, " ").replace(/ +/g, " ").trim(), whole = s.replace(/ (all[ -]day|(?:the )?whole day|den ganzen tag|ganzt\u00e4gig)$/, "")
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
        const name = s.replace(/\.+$/, "").replace(/^(?:next|n\u00e4chste[nr]?|kommende[nr]?|this|diese[nr]?) /, ""), after = /^(?:next|n\u00e4|ko)/.test(s) && name !== s ? 1 : 0     // "next monday" on a monday: in a week
        for (let i = after; i < 7 + after; i++)
            for (const l of locales) {
                const full = l.dayName(next(i).getDay(), Locale.LongFormat).toLowerCase()
                if (name === full || shorts && name.length >= 2 && full.startsWith(name))
                    return { day: next(i), kind: 2 }
            }
        return null
    }

    // what brings back how it was, the last one at the end: { event } what the helper gave for it, or { item, place, answers } for a task
    property var past: []
    property var future: []
    function tasked(i: var, what: var): void {
        past = past.concat([{ item: i, place: 0, answers: [] }]).slice(-50)
        future = []
        ask(what)
    }
    function tickTask(i: var): void { tasked(i, { do: i.done > 0 ? "open" : "done", id: i.id }) }
    property var steps: []                   // pressed while the server had not answered yet: one after the other
    function step_(): void {
        while (steps.length > 0 && !changer.running && line_.length === 0) {
            const s = steps[0]
            steps = steps.slice(1)
            s === "undo" ? undo() : redo()
        }
    }
    function undo(): void {
        if (nudger.running) {
            nudger.stop()                     // moved with the keys and not sent yet
            held = null
            return
        }
        if (changer.running || line_.length > 0) {
            steps = steps.concat(["undo"])
            return
        }
        const u = past[past.length - 1]
        if (!u)
            return
        past = past.slice(0, -1)
        form = null
        if (u.event)
            change({ do: "undo", undo: u.event, back: "undo" })
        else {
            const now = dated.find(x => x.id === u.item.id)
            if (now)
                future = future.concat([{ item: now, place: 0, answers: [] }])
            ask({ do: "undo", items: [u] })
        }
    }
    function redo(): void {
        if (changer.running || line_.length > 0) {
            steps = steps.concat(["redo"])
            return
        }
        const u = future[future.length - 1]
        if (!u)
            return
        future = future.slice(0, -1)
        form = null
        if (u.event)
            change({ do: "undo", undo: u.event, back: "redo" })
        else {
            const now = dated.find(x => x.id === u.item.id)
            if (now)
                past = past.concat([{ item: now, place: 0, answers: [] }])
            ask({ do: "undo", items: [u] })
        }
    }
    function newTask(): void { draftTask("day:" + key(chosen)) }

    // ---- with the mouse: an event or a task that is dragged, or time that is drawn. The view says which day and time is under the mouse (spot):
    // { date, who: in whose column, minute: among the hours, whole: where the ones without a time are }
    property var drag: null                  // { mode: "move", "start", "end", "new", event, task, title, color, from, to, day, who, copy, block, at: { x, y } }
    property var held: null                  // the same, until the server has it: or it would jump back for a moment
    readonly property var ghost: drag ?? held
    property var hoursThere: null            // the hours of a day or a week, while they are shown
    readonly property var board: hoursThere ?? (view === "month" ? grid : null)      // the view that is shown, for spot()
    property var clip_: null                 // what was copied or cut: { event, cut }
    property var follow: null                // the row that was moved with the keys stays marked
    function free(x: var): bool { return x.event ? x.event.href !== "" && x.event.why === "" : !!x.task && x.is === "due" }
    function shift(ms: real, days: int, minutes: int): real { const d = new Date(ms); return new Date(d.getFullYear(), d.getMonth(), d.getDate() + days, d.getHours(), d.getMinutes() + minutes).getTime() }
    function minutesOf(d: date): int { return d.getHours() * 60 + d.getMinutes() }
    function snapped(ms: real, step: int): real { const m = minutesOf(new Date(ms)); return shift(ms, 0, Math.round(m / step) * step - m) }
    function dragTo(x: var, mode: string, first: var, p: var, mods: int): void {
        const now = board?.spot(p.x, p.y) ?? null, step = mods & Qt.AltModifier ? 5 : 15
        if (!first || !now) {
            // beside the days: let go there, it stays where it was
            const e = x.event
            if (mode !== "new")
                drag = { mode: mode, event: e, task: x.task, title: x.title, color: x.color, from: e ? e.from : x.task.due, to: e ? e.to : x.task.due, day: e?.day === true, who: e?.who, copy: false, at: p }
            return
        }
        const days = Math.round((start(now.date).getTime() - start(first.date).getTime()) / 86400000), on = (d, m) => new Date(d.getFullYear(), d.getMonth(), d.getDate(), 0, m).getTime()
        if (mode === "new") {
            const block = !!(mods & Qt.ShiftModifier) || x.block === true, whole = first.minute === undefined
            const a = days < 0 ? now.date : first.date, b = days < 0 ? first.date : now.date, low = whole ? 0 : Math.min(first.minute, now.minute ?? 0), high = whole ? 0 : Math.max(first.minute, now.minute ?? 0)
            drag = { mode: mode, title: block ? t("Reserved") : "", color: "", day: whole, who: first.who, block: block, at: p,
                from: whole ? on(a, 0) : on(first.date, Math.floor(low / step) * step), to: whole ? shift(on(b, 0), 1, 0) : on(first.date, Math.min(1440, Math.max(Math.floor(low / step) * step + step, Math.ceil(high / step) * step))) }
            return
        }
        const e = x.event, from = e ? e.from : x.task.due, to = e ? e.to : from + 1800000
        const d = { mode: mode, event: e, task: x.task, title: x.title, color: x.color, from: from, to: to, day: e?.day === true, who: now.who ?? e?.who, copy: !!e && !!(mods & Qt.ControlModifier), at: p }
        if (mode === "start")
            d.from = Math.min(snapped(on(now.date, now.minute ?? 0), step), shift(to, 0, -15))
        else if (mode === "end")
            d.to = Math.max(snapped(on(now.date, now.minute ?? 1440), step), shift(from, 0, 15))
        else if (now.whole && e && !d.day && first.minute !== undefined) {
            d.day = true
            d.from = on(now.date, 0)
            d.to = shift(d.from, 1, 0)
        } else if (now.minute !== undefined && d.day) {
            d.day = false
            d.from = on(now.date, Math.min(1410, Math.floor(now.minute / step) * step))
            d.to = d.from + 3600000
        } else {
            const by = now.minute === undefined || first.minute === undefined ? 0 : now.minute - first.minute
            d.from = shift(from, days, by)
            if (by !== 0)
                d.from = snapped(d.from, step)
            d.to = d.day ? shift(to, days, 0) : d.from + (to - from)
        }
        drag = d
    }
    function drop(): void {
        const d = drag
        drag = null
        if (d === null)
            return
        const e = d.event
        if (d.mode === "new") {
            const from = new Date(d.from), to = new Date(d.to), last = new Date(shift(d.to, -1, 0))
            if (d.block) {
                held = d
                block(d)
                return
            }
            chosen = start(from)
            formEvent(null, d.day ? last > from ? written(from) + " - " + written(last) : "" : Qt.formatTime(from, "HH:mm") + "-" + (minutesOf(to) === 0 ? "24:00" : Qt.formatTime(to, "HH:mm")), d.who)
        } else if (d.task) {
            if (d.from !== d.task.due)
                tasked(d.task, { do: "later", id: d.task.id, to: d.from })
        } else if (d.copy || d.from !== e.from || d.to !== e.to || d.day !== e.day || d.who !== e.who) {
            held = d
            settleDrag(d, d.at)
        }
    }
    // where: for the question
    function settleDrag(d: var, where: var): void {
        const e = d.event, what = { do: d.copy ? "copy" : "change", s: at_(new Date(d.from)), e: at_(new Date(d.to)), d: d.day }
        if (d.copy) {
            what.for = [d.who || e.cal]
            change(which(e, what))
            return
        }
        if (d.who !== e.who)
            what.to = d.who
        else if (e.slot === "") {
            // it is there at once, so the next drag finds it: the server is asked one after the other
            spread(events.map(x => same(x, e) ? Object.assign({}, x, { from: d.from, to: d.to, day: d.day }) : x))
            if (follow !== null) {
                show_(follow.day)
                mark = follow.row
                markIn = follow.where
            }
        }
        scoped(e, what, where)
    }
    // Qt gives copies of them to what is drawn, so they are not compared with ===
    function same(a: var, b: var): bool { return !!a && !!b && (a.href !== undefined ? a.href === b.href && a.slot === b.slot && a.from === b.from && a.title === b.title : a.id === b.id && a.due === b.due) }
    // with Alt and the arrows; longer: only its end. Several of them are one change
    function nudge(x: var, minutes: int, longer: bool): void {
        if (!free(x))
            return
        const e = x.event, d = held !== null && same(held.event ?? held.task, e ?? x.task) ? held : { mode: "move", event: e, task: x.task, title: x.title, color: x.color, from: e ? e.from : x.task.due, to: e ? e.to : x.task.due + 1800000, day: e?.day === true, who: e?.who, where: markIn }
        const days = Math.abs(minutes) >= 1440 ? minutes / 1440 : 0, by = days !== 0 ? 0 : minutes
        if (d.day && by !== 0 || !e && longer)
            return
        const to = shift(d.to, days, by)
        if (longer && to < shift(d.from, d.day ? 1 : 0, d.day ? 0 : 15))
            return
        held = Object.assign({}, d, { from: longer ? d.from : shift(d.from, days, by), to: to })
        nudger.restart()
    }
    function nudged(): void {
        const d = held
        if (d === null || drag !== null)
            return
        if (d.task) {
            held = null
            if (d.from !== d.task.due)
                tasked(d.task, { do: "later", id: d.task.id, to: d.from })
            return
        }
        if (d.from === d.event.from && d.to === d.event.to) {
            held = null
            return
        }
        follow = { row: "e" + d.from + " " + d.event.href + " " + d.event.title, where: d.where, day: new Date(d.from) }
        settleDrag(d, null)
    }
    // time that is kept free. d: { from, to, day, who }; without it the form asks
    function block(d: var): void {
        if (!d) {
            formEvent(null)
            blocked = true
            return
        }
        const what = { do: "add", title: t("Reserved"), b: true, s: at_(new Date(d.from)), e: at_(new Date(d.to)), d: d.day }
        if (others)
            what.for = [d.who || mine]
        change(what)
    }
    function take(e: var, cut: bool): void { clip_ = { event: e, cut: cut && e.href !== "" && e.why === "" } }
    // the day that is chosen, for the keys
    function spotNow(): var { return { date: chosen, who: others ? marked?.event?.who || mine : "" } }
    function put(spot: var): void {
        if (clip_ === null || !own)
            return
        const e = clip_.event, day = start(spot.date), first = new Date(e.from), timed = spot.minute !== undefined, whole = e.day && !timed
        const from = whole ? day.getTime() : shift(day.getTime(), 0, timed ? Math.floor(spot.minute / 30) * 30 : e.day ? 540 : minutesOf(first)), who = spot.who ?? (others ? mine : "")
        const d = { event: e, title: e.title, color: e.color, from: from, to: whole ? shift(from, Math.round((e.to - e.from) / 86400000), 0) : from + (e.day ? 3600000 : e.to - e.from), day: whole, who: who, copy: !clip_.cut }
        if (e.href === "") {
            const what = { do: "add", title: e.title, l: e.place, s: at_(new Date(d.from)), e: at_(new Date(d.to)), d: d.day }
            if (others)
                what.for = [who]
            change(what)
            return
        }
        if (clip_.cut)
            clip_ = null
        held = d
        settleDrag(d, null)
    }

    // ---- the menus. where: { x, y } in the popup; null, with the keys: in its middle
    function openPick(where: var, rows: var, title: string): void {
        nav.forceActiveFocus()
        pick.show(where?.x ?? surface.width / 2 - 120, where?.y ?? surface.height / 3, rows, title)
    }
    // x: a row of a list or of the hours, or what is in a day of the month
    function menuOf(x: var, where: var): void {
        const e = x.event, i = x.task, ctrl = t("Ctrl") + "+"
        if (i) {
            const now = new Date(), to = (days, minutes) => () => tasked(i, { do: "later", id: i.id, to: shift(Math.max(i.due, start(now).getTime()), days, minutes) })
            openPick(where, [x.is === "again" ? null : { text: t(i.done > 0 ? "Not done" : "Done"), glyph: "\u{f0134}", hint: t("Space"), run: () => tickTask(i) },
                x.is !== "due" ? null : { text: t("Put off"), glyph: "\u{f0150}", rows: [{ text: t("By an hour"), run: () => tasked(i, { do: "later", id: i.id, to: shift(Math.max(i.due, now.getTime()), 0, 60) }) }, { text: t("By a day"), run: to(1, 0) }, { text: t("By a week"), run: to(7, 0) }] },
                { text: t("Open the tasks"), glyph: "\u{f0349}", run: () => { popup.close(); opener.run() } }, { line: true },
                i.ai || (i.answers ?? []).length > 0 ? null : { text: t("Remove"), glyph: "\u{f01b4}", run: () => tasked(i, { do: "remove", id: i.id }) }], x.title)
            return
        }
        const mine_ = e.href !== "", can = free(x), whoIs = (e.with ?? []).map(p => contact(p)).concat([e.person ?? person(e.title)]).filter((p, n, all) => p && all.indexOf(p) === n), by = (days, minutes) => () => { const d = { event: e, title: e.title, color: e.color, from: shift(e.from, days, minutes), to: shift(e.to, days, minutes), day: e.day, who: e.who }; held = d; settleDrag(d, where) }
        const set = what => () => scoped(e, Object.assign({ do: "change" }, what), where), tone = kindly ? tints.filter(c => c.id === "" || kinds[c.id]) : tints
        openPick(where, [
            !mine_ ? null : { text: t(can ? "Change" : "Show"), glyph: "\u{f03eb}", hint: "Enter", run: () => formEvent(e) }, { line: true },
            !can ? null : { text: t("Move"), glyph: "\u{f0150}", rows: (e.day ? [] : [{ text: t("An hour earlier"), run: by(0, -60) }, { text: t("An hour later"), run: by(0, 60) }]).concat([{ text: t("A day earlier"), run: by(-1, 0) }, { text: t("A day later"), run: by(1, 0) }, { text: t("A week later"), run: by(7, 0) }]) },
            !can ? null : { text: t(kindly ? "Category" : "Colour"), glyph: "\u{f03d8}", rows: tone.map(c => ({ text: kindly ? c.id === "" ? t("No category") : kinds[c.id] : t(c.name), color: c.id, on: e.tint === c.id, run: set({ k: c.id }) })) },
            !can ? null : { text: t("Notice"), glyph: "\u{f009a}", rows: [{ text: t("None"), on: e.notices.length === 0, run: set({ n: null }) }].concat(rings(e.day).map(r => ({ text: t(r.name), on: e.notices.includes(before(r, e.day)), run: set({ n: before(r, e.day) }) }))) },
            !can || team.length + mines.length === 0 ? null : { text: t("In the calendar"), glyph: "\u{f0849}", rows: (mines.length > 0 ? mines : [{ login: "", name: t("Just for me") }]).concat(team).map(p => ({ text: p.name, color: p.color ?? "", on: p.login === (e.who || e.cal), run: p.login === (e.who || e.cal) ? () => {} : set({ to: p.login }) })) },
            !can ? null : { text: t(e.blocked ? "Not blocked any more" : "As blocked time"), glyph: "\u{f073a}", run: set({ b: !e.blocked }) }, { line: true },
            { text: t("Copy"), glyph: "\u{f018f}", hint: ctrl + "C", run: () => take(e, false) },
            !can ? null : { text: t("Cut"), glyph: "\u{f0190}", hint: ctrl + "X", run: () => take(e, true) },
            mine_ || !own || e.person ? null : { text: t("Into my calendar"), glyph: "\u{f00f3}", run: () => { take(e, false); put({ date: new Date(e.from), who: others ? mine : "" }) } },
            !can ? null : { text: t("Once more"), glyph: "\u{f0191}", run: () => { const d = { event: e, title: e.title, color: e.color, from: e.from, to: e.to, day: e.day, who: e.who, copy: true }; settleDrag(d, where) } },
            !tasks ? null : { text: t("A task from it"), glyph: "\u{f0134}", run: () => taskFrom(e) }, { line: true }]
            .concat(whoIs.map(p => ({ text: p.name, glyph: "\u{f0004}", run: () => openPerson(p) })), mailsOf(e).length === 0 ? [] : [{ text: t("Write to them"), glyph: "\u{f01ee}", run: () => writeTo(e) }], [{ line: true }],
            !mine_ ? [] : [{ text: t("Remove"), glyph: "\u{f01b4}", hint: t("Del"), run: () => removeEvent(e, where) }]), x.title)
    }
    // on a day, or at a time of it, where nothing is
    function menuAt(spot: var, where: var): void {
        const day = start(spot.date), timed = spot.minute !== undefined, m = timed ? Math.min(1380, Math.floor(spot.minute / 30) * 30) : 0, a = shift(day.getTime(), 0, m), time = timed ? Qt.formatTime(new Date(a), "HH:mm") : ""
        const d = { from: a, to: timed ? shift(a, 0, 60) : shift(a, 1, 0), day: !timed, who: spot.who }, soon = day >= start(new Date())
        chosen = day
        openPick(where, [
            !own ? null : { text: t("New event"), glyph: "\u{f00f3}", hint: t("Ctrl") + "+N", run: () => formEvent(null, timed ? time + "-" + Qt.formatTime(new Date(d.to), "HH:mm") : "", spot.who) },
            !own ? null : { text: t(timed ? "Block this hour" : "Block the day"), glyph: "\u{f073a}", run: () => { held = Object.assign({ title: t("Reserved"), color: "" }, d); block(d) } },
            !tasks || !soon ? null : { text: t("New task"), glyph: "\u{f0134}", hint: t("Ctrl") + "+T", run: () => timed ? draftTask("text: " + key(day) + " " + time) : newTask() },
            !own || clip_ === null ? null : { text: t("Insert") + ": " + clip_.event.title, glyph: "\u{f0192}", hint: t("Ctrl") + "+V", run: () => put(spot) }, { line: true },
            view === "day" && !others ? null : { text: t("Open the day"), glyph: "\u{f00f6}", run: () => { show_(day); look_("day") } },
            key(day) === key(new Date()) ? null : { text: t("Today"), glyph: "\u{f00ed}", hint: t("Home"), run: () => show_(new Date()) }, { line: true },
            past.length === 0 ? null : { text: t("Undo"), glyph: "\u{f054c}", hint: t("Ctrl") + "+Z", run: undo }, future.length === 0 ? null : { text: t("Redo"), glyph: "\u{f044e}", hint: t("Ctrl") + "+Y", run: redo }],
            lang.date(region_, day, "ddd d MMM") + (timed ? ", " + time : ""))
    }
    function taskFrom(e: var): void { draftTask("text:" + e.title.replace(/\s+/g, " ") + " " + key(new Date(e.from)) + (e.day ? "" : " " + Qt.formatTime(new Date(e.from), "HH:mm"))) }
    function draftTask(s: string): void {
        if (!FileStore.write(folder + "reminders-draft.txt", s))
            return
        if (team.length > 0)
            sides.keep("tasks", others)      // the same side there
        popup.close()
        opener.run()
    }

    function key(d: date): string { return Qt.formatDate(d, "yyyy-MM-dd") }
    function start(d: date): var { return new Date(d.getFullYear(), d.getMonth(), d.getDate()) }

    function look(): void {
        lookTasks()
        lookPeople()
        lookTeam()
        lookWork()
        if (drag !== null)
            return                          // else what is held with the mouse would be made anew, and be gone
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
        accounts = o.accounts ?? []
        trouble = accounts.filter(a => a.error).map(a => a.name + ": " + t(a.error)).join("\n")
        const here = accounts.find(a => a.own), beside = (here?.calendars ?? []).filter(c => mineOf(c.id) !== "")
        own = here !== undefined
        ownKinds = here?.colors ?? {}
        mines = beside.length === 0 ? [] : [here.calendars[0]].concat(beside).map(c => ({ login: mineOf(c.id), name: c.name, color: c.color }))
        at = o.at ?? ""
        rebuild()
    }

    // what was read, and what was looked up in other years
    function rebuild(): void {
        const list = [], there = {}
        marks_ = {}
        const add = (e, mine) => {
            const from = new Date(e.s), to = new Date(e.e), same = e.s + e.e + e.k + (e.h || e.t) + (e.i ?? "")
            if (there[same] || (mine && e.who ? !others || veiled.includes(e.who) : others))
                return
            there[same] = true
            const event = { from: from.getTime(), to: to.getTime(), day: e.d, title: e.t, place: e.p, color: others && !e.q ? String(colors.textSecondary) : e.c, href: mine && e.h || "", mark: e.m ?? "", tint: e.q ?? "", why: e.w ?? "", notices: e.n ?? [], who: mine && e.who || "", cal: mine && !e.who ? mineOf(e.k) : "", series: e.r ? e.k + e.r : "",
                slot: e.i ?? "", freq: e.f ?? "", weekOn: e.wd ?? [], until: e.u ?? "", blocked: e.b === true, notes: e.x ?? "", cut: e.xl === true, with: e.with ?? [], guests: e.g ?? [] }
            list.push(event)
        }
        for (const a of accounts)
            for (const e of a.events ?? [])
                add(e, a.own)
        for (const e of extra)
            add(e, e.own)
        // one that stands in a calendar as well is not shown twice
        for (const b of others ? [] : birthdayEvents())
            if (!list.some(e => e.day && e.from === b.from && e.title.toLowerCase().includes(b.title.replace(/ \(\d+\)$/, "").toLowerCase())))
                list.push(b)
        spread(list)
    }
    // in their order, and to their days
    function spread(list: var): void {
        const dots = {}
        list.sort((a, b) => a.from - b.from || (b.day ? 1 : 0) - (a.day ? 1 : 0))
        for (const e of list) {
            // each day it touches; one that ends at midnight does not touch the next
            for (let d = start(new Date(e.from)), n = 0; n < 62 && (d < e.to || n === 0); d = new Date(d.getFullYear(), d.getMonth(), d.getDate() + 1), n++) {
                const k = key(d)
                dots[k] = dots[k] ?? []
                dots[k].push(e)
            }
        }
        days = dots
        events = list
    }

    // ---- search
    property bool seeking: false             // the field is open. In full screen it always is
    property int picked: -1                  // the row that Enter opens
    readonly property string query: fold(seek.text).trim()
    property var extra: []                   // events of other years, as in calendar-found.json. Gone when the popup closes
    property string foundFor: ""             // all years were searched for these words
    property bool foundMore: false
    property var months: ({})                // those that were looked up
    property var wanted: null
    property var looking: null
    property int sought: 0
    property string farTrouble: ""

    function fold(s: string): string { return s.toLowerCase().normalize("NFD").replace(/[\u0300-\u036f]/g, "") }      // the same as Fold in CalendarFind.cs
    function openSearch(s: string): void {
        form = null
        seeking = true
        Qt.callLater(() => {
            seek.forceActiveFocus()
            if (s !== "")
                seek.text = s
            else
                seek.selectAll()
        })
    }
    function closeSearch(): void {
        seek.text = ""
        seeking = false
        nav.forceActiveFocus()
    }
    function span(e: var): string {
        const day = d => lang.date(region_, new Date(d), "ddd d MMM yyyy"), time = d => Qt.formatTime(new Date(d), "HH:mm"), last = e.to - (e.day ? 1 : 0)
        const far = e.to > e.from && key(new Date(e.from)) !== key(new Date(last))
        return e.day ? day(e.from) + (far ? " \u2013 " + day(last) : "") : day(e.from) + ", " + time(e.from) + (e.to > e.from ? " \u2013 " + (far ? day(e.to) + ", " : "") + time(e.to) : "")
    }
    readonly property var results: {
        if (query === "")
            return []
        const parts = query.split(/ +/), hit = s => { const f = fold(s); return parts.every(w => f.includes(w)) }, now = Date.now(), coming = [], before = [], series = {}
        for (const e of events) {
            if (!hit([e.title, e.place, e.notes ?? ""].concat((e.with ?? []).map(p => p.n), (e.guests ?? []).map(g => g.n)).join(" ")))
                continue
            const row = { head: false, title: e.title || t("No title"), when: span(e), place: e.place, color: e.color, event: e, at: e.from, past: e.to < now }
            if (e.series !== "") {            // of one that repeats the next one, else the last one
                const was = series[e.series]
                if (was && !was.past)
                    continue
                series[e.series] = row
                continue
            }
            (row.past ? before : coming).push(row)
        }
        for (const s in series) {
            series[s].place = [series[s].place, t("Repeats")].filter(x => x).join("   ")
            ;(series[s].past ? before : coming).push(series[s])
        }
        for (const i of todo)
            if (hit(i.text))
                (i.done > 0 ? before : coming).push({ head: false, title: i.text, when: span({ from: i.due, to: i.due }), place: i.repeat ? t("Repeats") : "", color: "", at: i.due, past: i.done > 0, task: i, is: i.done > 0 ? "done" : "due", late: !i.done && i.due <= now, ai: i.ai === true })
        coming.sort((a, b) => a.at - b.at)
        before.sort((a, b) => b.at - a.at)
        const out = [], head = s => out.push({ head: true, title: s, when: "", place: "", color: "" })
        if (coming.length > 0) {
            head(t("Coming up"))
            out.push(...coming.slice(0, 60))
        }
        if (before.length > 0) {
            head(t("Earlier"))
            out.push(...before.slice(0, 60))
        }
        if (out.length === 0)
            head(t("Nothing found"))
        return out
    }
    onQueryChanged: { picked = query === "" ? -1 : 1; farTrouble = "" }
    function step(by: int): void {
        let i = picked + by
        while (results[i]?.head)
            i += by
        if (i > 0 && i < results.length)
            picked = i
    }
    function show_(d: date): void {
        chosen = start(d)
        popup.month = d.getMonth()
        popup.year = d.getFullYear()
    }
    // a row of the search: its day
    function go(row: var): void {
        if (!row || row.head)
            return
        show_(new Date(row.at))
        if (!big)
            closeSearch()
    }

    function find(what: var): void {
        wanted = what
        runFind()
    }
    function runFind(): void {
        if (finder.running || wanted === null)
            return
        looking = wanted
        wanted = null
        farTrouble = ""
        if (FileStore.write(folder + "calendar-find.json", JSON.stringify({ id: ++sought, words: looking.words ?? "", from: looking.from ?? "", to: looking.to ?? "" })))
            finder.run()
    }
    function found(): void {
        const path = folder + "calendar-found.json"
        let o = null
        try {
            o = JSON.parse(FileStore.read(path))
        } catch (e) {
        }
        FileStore.write(path, "")               // only here in memory
        if (popup.visible && o && o.id === sought) {
            if (looking.words) {
                foundFor = looking.words
                foundMore = o.more
            } else if (!o.error) {
                months[looking.name] = true
            }
            farTrouble = o.error
            extra = extra.concat(o.events)
            rebuild()
        }
        looking = null
        runFind()
    }
    // is the month shown in what was read? calendar.json only has those around today
    function far(): void {
        const all = view === "year", first = all ? new Date(popup.year, 0, 1) : new Date(popup.year, popup.month, -6), last = all ? new Date(popup.year + 1, 0, 1) : new Date(popup.year, popup.month + 1, 15), name = popup.year + (all ? "" : "-" + popup.month)
        if (popup.visible && calendars && !months[name] && accounts.some(a => a.from && (a.from > key(first) || a.to < key(last))))
            find({ from: key(first), to: key(last), name: name })
    }

    // ---- a day, a month or a year
    property string view: "month"
    readonly property bool week: view === "week"
    readonly property bool hourly: view === "day" || week
    readonly property string weekOf: { const d = start(chosen); return key(new Date(d.getFullYear(), d.getMonth(), d.getDate() - (d.getDay() - region_.firstDayOfWeek + 7) % 7)) }
    readonly property var weekDays: { const d = new Date(weekOf + "T00:00"); return [0, 1, 2, 3, 4, 5, 6].map(i => new Date(d.getFullYear(), d.getMonth(), d.getDate() + i)) }
    // the one with the Thursday of that week, as in the month
    function weekNumber(d: date): int {
        const thursday = new Date(d.getFullYear(), d.getMonth(), d.getDate() + 3 - (d.getDay() + 6) % 7)
        return 1 + Math.round((thursday - new Date(thursday.getFullYear(), 0, 4)) / 604800000 - (3 - (new Date(thursday.getFullYear(), 0, 4).getDay() + 6) % 7) / 7)
    }
    function look_(at: string): void {
        if (at === "year" && !big)
            return
        unmark()
        // the day that is shown has to be one of the month or year somebody turned to
        if ((at === "day" || at === "week") && (chosen.getFullYear() !== popup.year || view === "month" && chosen.getMonth() !== popup.month))
            show_(new Date(popup.year, popup.month, 1))
        view = at
        later.restart()
    }
    // the arrows at the top
    function page(by: int): void {
        if (hourly)
            move(week ? by * 7 : by, 0)
        else if (view === "year")
            popup.year += by
        else
            popup.showMonth(by)
    }
    readonly property string headline: view === "year" ? String(popup.year) : week ? lang.date(region_, weekDays[0], weekDays[0].getMonth() === weekDays[6].getMonth() ? "d" : "d MMM") + " \u2013 " + lang.date(region_, weekDays[6], "d MMM yyyy") + ", " + t("week") + " " + weekNumber(weekDays[3]) : view === "day" ? lang.date(region_, chosen, big || columns ? "dddd, d MMMM yyyy" : "ddd d MMM yyyy") : `${region_.standaloneMonthName(popup.month)} ${popup.year}`

    // what is on a day, for its view (who: of one in the team): whole for the strip at the top, else from and to in minutes, and side by side what is at the same time
    function dayItems(d: date, least: real, who: var): var {
        const from = start(d), next = new Date(d.getFullYear(), d.getMonth(), d.getDate() + 1), out = [], minutes = x => x.getHours() * 60 + x.getMinutes()
        for (const e of days[key(d)] ?? []) {
            if (who !== undefined && e.who !== who)
                continue
            const a = e.from < from.getTime() ? 0 : minutes(new Date(e.from)), b = e.to >= next.getTime() ? 1440 : minutes(new Date(e.to))
            out.push({ row: rowOf(e, null, d), title: e.title || t("No title"), place: e.place, color: e.color, event: e, whole: e.day || a === 0 && b === 1440, a: a, b: b, past: e.to < Date.now(), when: span_(e) })
        }
        for (const i of todo) {
            const is = who === undefined || i.who === who ? task(i, d, true) : ""
            if (is === "")
                continue
            const at = is === "again" ? new Date(key(d) + "T" + (i.first.substring(11, 16) || "00:00")) : new Date(i.due), late = is === "due" && key(at) !== key(d)      // one of before, still open
            out.push({ row: rowOf(null, i, d), title: i.text, place: "", color: "", event: null, task: i, is: is, whole: late, a: minutes(at), b: minutes(at) + 30, past: is === "done", when: late ? lang.date(region_, at, "ddd d MMM") : Qt.formatTime(at, "HH:mm") })
        }
        const timed = out.filter(x => !x.whole).sort((x, y) => x.a - y.a || y.b - x.b)
        let lanes = [], group = [], end = -1
        const close = () => { for (const x of group) x.of = lanes.length }
        for (const x of timed) {
            if (x.a >= end) {
                close()
                lanes = []
                group = []
            }
            const stop = Math.max(x.b, x.a + least)
            let lane = lanes.findIndex(l => l <= x.a)
            if (lane < 0)
                lane = lanes.push(0) - 1
            lanes[lane] = stop
            x.lane = lane
            group.push(x)
            end = Math.max(end, stop)
        }
        close()
        return { whole: out.filter(x => x.whole), timed: timed }
    }
    function span_(e: var): string { return Qt.formatTime(new Date(e.from), "HH:mm") + (e.to > e.from ? " \u2013 " + Qt.formatTime(new Date(e.to), "HH:mm") : "") }

    // how much is on each day of the year that is shown, and in each month
    readonly property var fullYear: {
        const count = {}, month = Array(12).fill(0), y = popup.year
        if (view !== "year" || !popup.visible)
            return { count: count, month: month }
        const add = (d, n) => { if (d.getFullYear() === y) { const k = key(d); count[k] = (count[k] ?? 0) + n } }
        for (const k in days)
            if (k.startsWith(y + "-"))
                count[k] = days[k].length
        for (const e of events) {
            const d = new Date(e.from)
            if (d.getFullYear() === y)
                month[d.getMonth()]++
        }
        for (const i of todo) {
            if (i.done > 0)
                continue
            const due = new Date(i.due), first = due < popup.today ? popup.today : due
            add(first, 1)
            if (first.getFullYear() === y)
                month[first.getMonth()]++
            // those of each day would fill the year; they have no dots in the month either
            if (i.repeat === "weekly")
                for (let d = new Date(due.getFullYear(), due.getMonth(), due.getDate() + 7); d.getFullYear() <= y; d = new Date(d.getFullYear(), d.getMonth(), d.getDate() + 7))
                    add(d, 1)
            else if (i.repeat === "monthly")
                for (let n = 1; new Date(due.getFullYear(), due.getMonth() + n, 1).getFullYear() <= y; n++) {
                    const last = new Date(due.getFullYear(), due.getMonth() + n + 1, 0).getDate()
                    add(new Date(due.getFullYear(), due.getMonth() + n, Math.min(last, Number((i.first ?? "").substring(8, 10)) || due.getDate())), 1)
                }
        }
        return { count: count, month: month }
    }

    // ---- all of the screen below the bar (F11), as in the Tasks and the AI widget. It stays so until F11 again
    property bool big: false
    readonly property real side: big ? Math.min(420, Math.round(popup.width * 0.34)) : popup.width       // the part with the search and the list
    function resize(on: bool): void {
        big = on
        if (!on && view === "year")
            view = "month"                  // twelve months do not fit into the small one
        unmark()
        if (!on && query === "")
            seeking = false
        Qt.callLater(() => { if (popup.visible) root.place() })
    }
    // With the arrow keys. Somebody may have turned to another month since the day was chosen: then it goes on from what is shown
    function move(days: int, by: int): void {
        const y = popup.year, m = popup.month, off = (start(chosen) - new Date(y, m, 1)) / 86400000
        if (by !== 0)
            show_(new Date(y, m + by, Math.min(chosen.getDate(), new Date(y, m + by + 1, 0).getDate())))
        else if (!hourly && (view === "year" ? chosen.getFullYear() !== y : off < -6 || off > 41))
            show_(new Date(y, m, days < 0 ? new Date(y, m + 1, 0).getDate() : 1))
        else
            show_(new Date(chosen.getFullYear(), chosen.getMonth(), chosen.getDate() + days))
    }

    // ---- the event or task that is marked with the keys: in the list, or among the hours of a day
    property string markIn: ""               // "": the arrows go through the days. "list", "hours"
    property string mark: ""                 // its row (rowOf)
    property int markAt: 0                   // which one it was: if it goes, the one that takes its place
    signal rolled(by: int)                   // the hours of the day, up or down
    function rowOf(e: var, i: var, d: date): string { return e ? "e" + e.from + " " + e.href + " " + e.title : "t" + i.id + " " + key(d) }
    readonly property int wholeMost: big ? 8 : 4       // of those without a time, above the hours
    function rows(where: string): var {
        if (where === "list")
            return query === "" ? agenda.filter(r => r.row) : []
        const all = []
        for (let c = 0; c < (columns ? cols.length : 1); c++) {
            const o = dayItems(chosen, 30, columns ? cols[c].login : undefined), at = week ? weekDays.findIndex(d => key(d) === key(chosen)) : c
            for (const x of o.whole.slice(0, wholeMost).concat(o.timed))
                all.push(Object.assign(x, { col: at }))
        }
        return all
    }
    // to the next column that has something, to what is there at about the same time
    function aside(by: int): void {
        const all = rows("hours"), from = marked
        for (let c = from.col + by; c >= 0 && c < cols.length; c += by) {
            const there = all.filter(r => r.col === c).sort((x, y) => Math.abs(x.a - from.a) - Math.abs(y.a - from.a))
            if (there.length > 0) {
                setMark("hours", all.indexOf(there[0]))
                return
            }
        }
    }
    readonly property var marked: markIn === "" ? null : rows(markIn).find(r => r.row === mark) ?? null
    function unmark(): void { markIn = ""; mark = "" }
    function setMark(where: string, i: int): void {
        const all = rows(where)
        if (all.length === 0) {
            unmark()
            return
        }
        markAt = Math.max(0, Math.min(i, all.length - 1))
        mark = all[markAt].row
        markIn = where
    }
    // false: there is nothing to go to
    function enter(where: string): bool {
        const all = rows(where)
        if (all.length > 0)
            setMark(where, Math.max(0, all.findIndex(r => !r.past)))
        return all.length > 0
    }
    function stepMark(by: int): void {
        const where = hourly && markIn !== "list" ? "hours" : "list", all = rows(where)
        if (markIn === "") {
            if (by < 0 || !enter(where))
                rolled(by)
            return
        }
        const i = all.findIndex(r => r.row === mark) + by
        if (i < 0)
            unmark()
        else if (i < all.length)
            setMark(where, i)
        else if (where === "hours")
            rolled(by)
    }
    // ticked off, changed or removed: the list is another one now
    function settle(): void { if (markIn !== "" && marked === null) setMark(markIn, markAt) }
    onMarkedChanged: if (markIn !== "" && marked === null) Qt.callLater(settle)
    onChosenChanged: unmark()
    // the line with the keys that count now
    readonly property string hint: sheet ? "" : drag !== null ? (drag.mode === "new" ? t("Shift or the right button: blocked time") : t("Ctrl: a copy   Alt: to 5 minutes   Esc: leave it")) : form !== null ? t(form.event?.why ? "Esc: back" : editor.usesKeys ? "Space: choose   Enter: choose and save   Esc: cancel" : notesField.activeFocus ? "Ctrl+Enter: save   Tab: on   Esc: cancel" : "Enter: save   Tab: place, people, colour   Esc: cancel")
        : query !== "" ? t("Up / Down: choose   Enter: open   Esc: back")
        : marked?.task ? (marked.is === "due" ? t("Space: done") + "   " : marked.is === "done" ? t("Space: not done") + "   " : "") + t("Tab: back")
        : marked !== null ? (!marked.event?.href ? "" : marked.event.why !== "" ? t("Enter: show") + "   " : t("Enter: change   Del: remove   Alt+arrows: move") + "   ") + (columns ? t("Arrows: the others") + "   " : "") + t("Tab: back")
        : t("Arrows: days   Tab: the list") + (own ? "   " + (clip_ !== null ? t("Ctrl+V: insert") : t("Ctrl+N: event")) : "")
    property bool sheet: false               // the list of all keys is open: ? or F1
    onSheetChanged: if (sheet) nav.forceActiveFocus()
    readonly property var keys: [[t("Days")], [t("Arrows"), t("a day, a week")], [t("Page up / down"), t("a month")], [t("Home"), t("today")], ["Enter", t("open the day")], [t("Backspace"), t("back to the month")], [t("Ctrl") + "+1  2  3" + (big ? "  4" : ""), t(big ? "day, week, month, year" : "day, week, month")],
        [t("The list")], ["Tab", t("into the list, and back")], ["Enter", t("change the event")], [t("Del"), t("remove it")]].concat(tasks ? [[t("Space"), t("task done, or not")]] : [], people.length > 0 ? [[t("Ctrl") + "+K", t("the contact")]] : [], own ? [[t("Alt+arrows"), t("move it, with Shift: its end")], [t("Ctrl") + "+C  X  V", t("copy, cut, insert")]] : [], [[t("Ctrl") + "+Z  Y", t("undo, redo")], [t("Menu key"), t("all that can be done with it")]],
        sides.offered ? [[t("With others")], [t("Ctrl") + "+Tab", t("just for me, or with others")]].concat(others && tasks ? [[t("Ctrl+Shift+T"), t("the tasks as well")]] : []) : [],
        own || tasks ? [[t("New")]] : [], own ? [[t("Ctrl") + "+N", t("event")], [t("Ctrl") + "+B", t("blocked time")]] : [], tasks ? [[t("Ctrl") + "+T", t("task on this day")]] : [],
        own ? [[t("With the mouse")], [t("Drag"), t("another time, day or person")], [t("At its ends"), t("longer or shorter")], [t("Ctrl"), t("a copy; Alt: to 5 minutes")], [t("Draw"), t("a new event, also over days")], [t("Right button"), t("a menu; drawn: blocked time")]] : [],
        [[t("More")], [t("Letters"), t("search, also Ctrl+F")], ["F5", t("fetch again")], ["F11", t(big ? "small again" : "full screen")], ["Esc", t("close")], ["?", t("these keys, also F1")]])

    function dayKey(event: var): bool {
        if (pick.open)
            return pick.key(event)
        if (drag !== null) {
            if (event.key === Qt.Key_Escape)
                drag = null                   // it stays where it was
            return true
        }
        const k = event.key, ctrl = event.modifiers & Qt.ControlModifier, enterKey = k === Qt.Key_Return || k === Qt.Key_Enter, by = k === Qt.Key_Left || k === Qt.Key_Up || k === Qt.Key_PageUp ? -1 : 1
        if (sheet) {
            if (k === Qt.Key_Up || k === Qt.Key_Down)
                keysRoll.contentY = Math.max(0, Math.min(keysRoll.contentHeight - keysRoll.height, keysRoll.contentY + by * 40))
            else if (k !== Qt.Key_Shift && k !== Qt.Key_Control && k !== Qt.Key_Alt && !event.isAutoRepeat)
                sheet = false
        } else if (event.text === "?")
            sheet = true
        else if (form !== null && (k === Qt.Key_Escape || enterKey && (form.event?.why ?? "") !== ""))
            form = null
        else if (k === Qt.Key_Escape && clip_ !== null)
            clip_ = null
        else if (k === Qt.Key_Escape && query !== "")
            closeSearch()
        else if (ctrl && k === Qt.Key_Z) {
            event.modifiers & Qt.ShiftModifier ? redo() : undo()
        } else if (ctrl && k === Qt.Key_Y)
            redo()
        else if (ctrl && (k === Qt.Key_C || k === Qt.Key_X)) {
            if (marked?.event)
                take(marked.event, k === Qt.Key_X)
        } else if (ctrl && k === Qt.Key_V)
            put(spotNow(), true)
        else if (ctrl && k === Qt.Key_B) {
            if (own)
                block()
        } else if (k === Qt.Key_Menu || k === Qt.Key_F10 && event.modifiers & Qt.ShiftModifier)
            marked !== null ? menuOf(marked, null) : menuAt(spotNow(), null)
        else if (event.modifiers & Qt.AltModifier && (k === Qt.Key_Up || k === Qt.Key_Down || k === Qt.Key_Left || k === Qt.Key_Right)) {
            if (marked !== null)
                nudge(marked, k === Qt.Key_Left || k === Qt.Key_Right ? by * 1440 : by * 15, !!(event.modifiers & Qt.ShiftModifier))
        }
        else if (ctrl && (k === Qt.Key_Left || k === Qt.Key_Right) || k === Qt.Key_PageUp || k === Qt.Key_PageDown)
            move(0, by * (view === "year" ? 12 : 1))
        else if (k === Qt.Key_Tab || k === Qt.Key_Backtab) {
            if (query !== "")
                seek.forceActiveFocus()
            else if (markIn === "list")
                unmark()
            else if (!enter("list"))
                markIn === "hours" ? unmark() : hourly && enter("hours")
        } else if (k === Qt.Key_Left || k === Qt.Key_Right)
            columns && markIn === "hours" && marked !== null ? aside(by) : move(by, 0)
        else if (k === Qt.Key_Up || k === Qt.Key_Down)
            hourly || markIn !== "" ? stepMark(by) : move(by * 7, 0)
        else if (enterKey) {
            if (marked?.event?.href)
                formEvent(marked.event)
            else if (marked === null && view !== "day")
                look_(view === "year" ? "month" : "day")
        } else if (k === Qt.Key_Space) {
            if (marked?.task && marked.is !== "again" && !event.isAutoRepeat)
                tickTask(marked.task)
        } else if (k === Qt.Key_Delete) {
            const e = marked?.event
            if (e?.href && !event.isAutoRepeat)
                removeEvent(e, null)
        } else if (k === Qt.Key_Backspace) {
            if (view === "day" || big)
                look_(view === "day" ? "month" : "year")
        } else if (k === Qt.Key_Home)
            show_(new Date())
        else if (event.text > " " && !(event.modifiers & (Qt.ControlModifier | Qt.AltModifier | Qt.MetaModifier)))
            openSearch(event.text)
        else
            return false
        return true
    }

    // ---- the buttons below the line of an event
    function cells(item: Item, out: var): var {
        for (const c of item.children) {
            if (!c.visible)
                continue
            if (c.isCell === true) {
                if (c.enabled)
                    out.push(c)
            } else {
                cells(c, out)
            }
        }
        return out
    }
    // save: it is one that chooses something. Enter chooses it and saves, Space only chooses
    function cellKey(item: Item, save: bool, event: var): bool {
        const k = event.key
        if (event.modifiers & (Qt.ControlModifier | Qt.AltModifier | Qt.MetaModifier))
            return false
        const all = cells(editor, []), i = all.indexOf(item), at = c => c.mapToItem(editor, c.width / 2, c.height / 2)
        const to = c => (c ?? entry).forceActiveFocus(Qt.TabFocusReason)
        if (k === Qt.Key_Return || k === Qt.Key_Enter) {
            if (event.isAutoRepeat)
                return true
            if (!save || !item.highlighted)
                item.click()
            if (save)
                saveEvent()
        } else if (k === Qt.Key_Escape)
            form = null
        else if (k === Qt.Key_Tab || k === Qt.Key_Right && all[i + 1])
            to(all[i + 1])
        else if (k === Qt.Key_Backtab || k === Qt.Key_Left && all[i - 1])
            to(all[i - 1])
        else if (k === Qt.Key_Up || k === Qt.Key_Down) {
            const by = k === Qt.Key_Up ? -1 : 1, me = at(item), there = all.map(c => ({ c: c, p: at(c) })).filter(o => (o.p.y - me.y) * by > 8)
            there.sort((a, b) => Math.abs(a.p.y - me.y) - Math.abs(b.p.y - me.y) || Math.abs(a.p.x - me.x) - Math.abs(b.p.x - me.x))
            if (there.length > 0 || by < 0)
                to(there[0]?.c)
        } else
            return k === Qt.Key_Left || k === Qt.Key_Right
        return true
    }

    function fetch(): void {
        if (!calendars || sync.running)
            return
        sync.command = [folder + "MadomakaseHelper.exe", "--calendar", "sync", "now"]
        sync.run()
    }

    // from the chosen day on: its events, then the next ones within two weeks, with a line for each day
    readonly property var agenda: {
        const out = [], from = start(chosen), now = new Date()
        let shown = 0
        for (let i = 0; i < (big ? 31 : 14) && shown < (big ? 40 : 8); i++) {
            if (i > 0 && hourly && !big)
                break                       // the view of the day shows them
            const d = new Date(from.getFullYear(), from.getMonth(), from.getDate() + i), next = new Date(d.getFullYear(), d.getMonth(), d.getDate() + 1)
            const here = events.filter(e => e.from < next.getTime() && (e.to > d.getTime() || e.from >= d.getTime()) && (i === 0 || e.from >= d.getTime()))
            const due = todo.map(x => ({ from: x.due, task: x, is: task(x, d, i === 0) })).filter(x => x.is !== "").slice(0, 30)
            // one that comes again: its time then
            for (const x of due)
                if (x.is === "again")
                    x.from = new Date(key(d) + "T" + (x.task.first.substring(11, 16) || "00:00")).getTime()
            if (here.length + due.length === 0 && i > 0 && freeDay(d) === "")
                continue
            out.push({ head: true, title: (key(d) === key(now) ? t("Today") : lang.date(region_, d, "dddd, d MMMM")) + (freeDay(d) ? "  " + freeDay(d) : ""), when: "", place: "", color: "", first: i === 0, soon: next > now })
            if (hourly && !big)
                break
            if (here.length + due.length === 0 && i === 0)
                out.push({ head: false, title: t("Nothing"), when: "", place: "", color: "", past: true })
            // all in the order of the day; what goes on since yesterday or all day comes first
            const order = x => x.task ? x.from : x.day ? 0 : Math.max(x.from, d.getTime())
            for (const e of here.slice(0, 12).concat(due).sort((a, b) => order(a) - order(b))) {
                shown++
                if (e.task) {
                    const late = e.is === "due" && e.from <= now.getTime()
                    out.push({ row: rowOf(null, e.task, d), on: d, head: false, title: e.task.text, place: e.is === "again" ? t("Repeats") : "", color: "", past: e.is !== "due", task: e.task, is: e.is, late: late, ai: e.task.ai === true,
                        when: (e.is === "due" && e.from < d.getTime() ? lang.date(region_, new Date(e.from), "ddd d MMM") + " " : "") + Qt.formatTime(new Date(e.from), "HH:mm") })
                    continue
                }
                out.push({ row: rowOf(e, null, d), on: d, head: false, title: e.title || t("No title"), place: e.place, color: e.color, event: e, past: !e.day && e.to < now.getTime(),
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
        past = []
        future = []
        form = null
        drag = null
        held = null
        pick.close()
        sheet = false
        unmark()
        if (view === "year" && !big)
            view = "month"
        seek.text = ""
        seeking = false
        extra = []
        months = {}
        foundFor = ""
        farTrouble = ""
        raw = ""
        sides.look()
        tasksToo = sides.read().calendar_tasks === true
        look()
        if (others)
            view = "day"                    // who does what today
        if (calendars) {
            sync.command = [folder + "MadomakaseHelper.exe", "--calendar", "sync"]
            sync.run()
        }
        place()
        popup.fit()
        popup.open()
        // somebody chose "Event" in the contacts: a new one with that name
        const draft = folder + "calendar-draft.txt", name = FileStore.exists(draft) ? FileStore.read(draft).replace(/\s+/g, " ") : ""
        if (name !== "")
            FileStore.write(draft, "")
        // or one of the events with them: its day
        const day = /^@(\d{12,14})$/.exec(name.trim())
        if (day)
            show_(new Date(Number(day[1])))
        Qt.callLater(() => {
            nav.forceActiveFocus()
            if (name.trim() !== "" && !day && own) {
                formEvent(null)
                entry.text = name.trim() + " "
            }
        })
    }
    onFormChanged: if (form === null && popup.visible && !seek.activeFocus) nav.forceActiveFocus()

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

    Process { id: contacter; command: [root.folder + "MadomakaseHelper.exe", "--contacts", "popup"] }
    Timer { id: toPerson; interval: 250; onTriggered: contacter.run() }              // until this popup has given the keyboard back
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
    Process {
        id: finder

        command: [root.folder + "MadomakaseHelper.exe", "--calendar", "find"]
        onChanged: if (!running) root.found()
    }
    Timer { id: nudger; interval: 700; onTriggered: root.nudged() }
    Timer { id: later; interval: 400; onTriggered: root.far() }        // not while somebody goes on turning the pages
    Process { id: toSync; command: [root.folder + "MadomakaseSettings.exe", "--page", "sync"] }
    Process { id: settings; command: [root.folder + "MadomakaseSettings.exe", "--page", root.calendars ? "calendar" : "sync"] }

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
        function onWidthChanged() { if (popup.visible) root.place() }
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

    // one of the buttons below the line of an event
    component Cell: MadoButton {
        id: cell_

        readonly property bool isCell: true
        property bool save: false

        theme: root.theme
        Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape) event.accepted = true }      // else the popup closes
        Keys.onPressed: event => { event.accepted = root.cellKey(cell_, save, event) }
    }

    component Small: Cell {
        save: true
        leftPadding: 8
        rightPadding: 8
        height: 26
        font.pixelSize: 11
    }

    component Views: RowLayout {
        spacing: 2

        Repeater {
            model: [{ id: "day", name: "Day", key: "1" }, { id: "week", name: "Week", key: "2" }, { id: "month", name: "Month", key: "3" }].concat(root.big ? [{ id: "year", name: "Year", key: "4" }] : [])

            delegate: Label {
                id: tab

                required property var modelData
                readonly property bool on: root.view === modelData.id

                text: root.t(modelData.name)
                color: on || tabArea.containsMouse ? root.colors.text : root.colors.textSecondary
                font.pixelSize: 12
                leftPadding: 9
                rightPadding: 9
                topPadding: 4
                bottomPadding: 4
                background: Rectangle { radius: 8; color: tab.on ? root.colors.controlHover : "transparent" }
                Accessible.role: Accessible.PageTab
                Accessible.name: text
                Accessible.onPressAction: root.look_(modelData.id)
                ToolTip.visible: tabArea.containsMouse
                ToolTip.delay: 500
                ToolTip.text: root.t("Ctrl") + "+" + modelData.key
                MouseArea { id: tabArea; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: root.look_(tab.modelData.id) }
            }
        }
        Item { Layout.fillWidth: true; implicitWidth: 10 }
        Label {
            visible: root.key(root.chosen) !== root.key(popup.today) || popup.month !== popup.today.getMonth() || popup.year !== popup.today.getFullYear()
            text: root.t("Today")
            color: todayArea.containsMouse ? root.colors.text : root.colors.textSecondary
            font.pixelSize: 12
            rightPadding: 6
            MouseArea { id: todayArea; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: root.show_(new Date()) }
            ToolTip.visible: todayArea.containsMouse
            ToolTip.delay: 500
            ToolTip.text: root.t("Home")
        }
    }

    // the hours of the chosen day; with others a column for each of them
    component DayView: ColumnLayout {
        id: hours

        readonly property real hour: root.big ? 60 : 44
        // a day; with others a column for each of them; a week: one for each day
        readonly property var people: root.week ? root.weekDays.map(d => ({ date: d, who: undefined, name: root.lang.date(root.region_, d, "ddd d"), color: "" })) : root.columns ? root.cols.map(p => ({ date: root.chosen, who: p.login, name: p.name, color: p.color })) : [{ date: root.chosen, who: undefined, name: "", color: "" }]
        readonly property bool several: people.length > 1
        readonly property var on: people.map(p => root.dayItems(p.date, 22 / hour * 60, p.who))
        readonly property var timed: { const all = []; on.forEach((o, i) => { for (const x of o.timed) all.push(Object.assign(x, { col: i })) }); return all }
        readonly property int wholes: Math.max(...on.map(o => Math.min(o.whole.length, root.wholeMost)))
        readonly property bool fuller: on.some(o => o.whole.length > root.wholeMost)
        // many people: the columns do not get narrower than this, and go on at the right
        readonly property real column: several ? Math.max(root.week ? 90 : 130, (roll.width - 46) / people.length) : roll.width - 46

        spacing: 6

        // when the first of them begins to work; 8 o'clock if nobody said, or nobody does
        readonly property int opens: { const all = people.map(p => root.hoursOf(p.date, p.who)?.[0]?.[0] ?? -1).filter(m => m >= 0); return all.length > 0 ? Math.min(...all) : 480 }
        // what is not working time, for each column: [from, to]
        readonly property var shut: people.map(p => {
            const open = root.hoursOf(p.date, p.who), out = []
            let at = 0
            for (const s of open ?? [[0, 1440]]) {
                if (s[0] > at)
                    out.push([at, s[0]])
                at = s[1]
            }
            return at < 1440 ? out.concat([[at, 1440]]) : out
        })

        // to the first one of the day, else to the hour before now or before work begins; with others today to now
        function begin(): void {
            const now = people.some(p => root.key(p.date) === root.key(new Date())) ? root.minute : opens, first = root.columns && now === root.minute ? now : Math.min(now, ...timed.map(x => x.a))
            roll.contentY = Math.max(0, Math.min(roll.contentHeight - roll.height, (first / 60 - 1) * hour))
        }
        function to(y: real): void { roll.contentY = Math.max(0, Math.min(roll.contentHeight - roll.height, y)) }
        Component.onCompleted: { root.hoursThere = hours; Qt.callLater(begin) }
        Component.onDestruction: if (root.hoursThere === hours) root.hoursThere = null
        // what is under the mouse
        function spot(x: real, y: real): var {
            const p = roll.contentItem.mapFromItem(surface, x, y), top = roll.mapFromItem(surface, x, y), one = people[Math.max(0, Math.min(people.length - 1, Math.floor((p.x - 46) / column)))]
            if (top.y < 0)
                return { date: one.date, who: one.who, whole: true }
            return { date: one.date, who: one.who, minute: Math.max(0, Math.min(1440, (p.y - 6) / hour * 60)) }
        }
        // at the edge the hours go on
        Timer {
            interval: 40
            repeat: true
            running: root.drag !== null && !root.drag.day
            onTriggered: {
                const y = roll.mapFromItem(surface, 0, root.drag?.at.y ?? 0).y
                if (y > 0 && y < 24)
                    hours.to(roll.contentY - 8)
                else if (y > roll.height - 24)
                    hours.to(roll.contentY + 8)
            }
        }
        Connections {
            target: root
            function onChosenChanged() { if (!root.week) Qt.callLater(hours.begin) }
            function onWeekChanged() { Qt.callLater(hours.begin) }
            function onBigChanged() { Qt.callLater(hours.begin) }
            function onColumnsChanged() { Qt.callLater(hours.begin) }
            function onRolled(by) { hours.to(roll.contentY + by * hours.hour) }
            function onMarkChanged() {
                const x = root.markIn === "" && root.mark === "" ? undefined : hours.timed.find(i => i.row === root.mark)
                if (x) {
                    const top = x.a / 60 * hours.hour, bottom = Math.max(top + 22, x.b / 60 * hours.hour) + 12, left = x.col * hours.column
                    hours.to(top < roll.contentY ? top - 8 : bottom > roll.contentY + roll.height ? Math.min(top - 8, bottom - roll.height) : roll.contentY)
                    roll.contentX = Math.max(0, Math.min(left, Math.max(roll.contentX, left + hours.column + 46 - roll.width)))
                }
            }
        }

        // whose column it is, and what is all day
        Item {
            id: tops

            readonly property real names: hours.several ? 26 : 0

            Layout.fillWidth: true
            // also when there is nothing: something can be dropped here, and if it came only then the hours would jump away under the mouse
            implicitHeight: names + Math.max(1, hours.wholes) * 24 + (hours.fuller ? 16 : 0)
            clip: true

            MouseArea { anchors.fill: parent; acceptedButtons: Qt.RightButton; onClicked: mouse => { const p = mapToItem(surface, mouse.x, mouse.y); root.menuAt(hours.spot(p.x, p.y), p) } }
            Repeater {
                model: hours.people.length
                delegate: Item {
                    id: top_

                    required property int index
                    readonly property var person: hours.people[index] ?? null
                    readonly property var whole: hours.on[index]?.whole ?? []

                    x: hours.several ? 46 + index * hours.column - roll.contentX : 0
                    width: hours.several ? hours.column - 5 : tops.width
                    height: tops.height

                    readonly property bool now: root.week && top_.person !== null && root.key(top_.person.date) === root.key(popup.today)

                    Rectangle { visible: root.columns; x: 2; y: 7; width: 8; height: 8; radius: 4; antialiasing: true; color: top_.person?.color || root.colors.accent }
                    Rectangle { visible: root.week && root.key(top_.person?.date ?? root.chosen) === root.key(root.chosen); x: -2; y: 0; width: parent.width; height: 22; radius: 6; color: root.colors.controlHover }
                    Label {
                        visible: hours.several
                        x: root.week ? 4 : 16
                        y: 2
                        width: parent.width - x
                        readonly property string free: root.week && top_.person ? root.freeDay(top_.person.date) : ""

                        text: (top_.person?.name ?? "") + (free ? "  " + free : "")
                        textFormat: Text.PlainText
                        elide: Text.ElideRight
                        color: top_.now ? root.colors.accent : free ? root.colors.critical : root.colors.text
                        ToolTip.visible: free !== "" && dayArea.containsMouse
                        ToolTip.delay: 300
                        ToolTip.text: free
                        font.pixelSize: 13
                        font.weight: 600
                        MouseArea { id: dayArea; anchors.fill: parent; enabled: root.week; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: { root.chosen = top_.person.date; root.look_("day") } }
                    }
                    Rectangle { visible: root.ghost !== null && root.ghost.day && root.ghost.mode !== "new" && root.start(top_.person?.date ?? root.chosen).getTime() >= root.ghost.from && root.start(top_.person?.date ?? root.chosen).getTime() < root.ghost.to && (top_.person?.who === undefined || top_.person.who === root.ghost.who); y: tops.names; width: parent.width; height: 22; radius: 5; color: "transparent"; border.width: 1.5; border.color: root.ghost?.color || root.colors.accent }
                    Column {
                        y: tops.names
                        width: parent.width
                        spacing: 2
                        Repeater {
                            model: top_.whole.slice(0, root.wholeMost)
                            delegate: Block { required property var modelData; width: top_.width; height: 22; what: modelData; line: modelData.title + (modelData.task ? "   " + modelData.when : modelData.place && hours.several ? ", " + modelData.place : "") }
                        }
                        Label { visible: top_.whole.length > root.wholeMost; text: "+ " + (top_.whole.length - root.wholeMost); color: root.colors.textSecondary; font.pixelSize: 11 }
                    }
                }
            }
        }

        Flickable {
            id: roll

            Layout.fillWidth: true
            Layout.fillHeight: true
            clip: true
            contentWidth: Math.max(width, 46 + hours.people.length * hours.column)
            contentHeight: 24 * hours.hour + 12
            boundsBehavior: Flickable.StopAtBounds
            ScrollBar.vertical: ScrollBar {}
            ScrollBar.horizontal: ScrollBar { visible: roll.contentWidth > roll.width + 1 }

            Repeater {
                model: hours.shut.reduce((out, all, i) => out.concat(all.map(s => ({ col: i, a: s[0], b: s[1] }))), [])
                delegate: Rectangle {
                    required property var modelData

                    x: 44 + modelData.col * hours.column
                    y: modelData.a / 60 * hours.hour + 6
                    width: hours.several ? hours.column : roll.contentWidth - 44
                    height: (modelData.b - modelData.a) / 60 * hours.hour
                    color: Qt.alpha(root.colors.text, 0.06)
                }
            }

            Repeater {
                model: 24
                delegate: Rectangle {
                    required property int index

                    x: 44
                    y: index * hours.hour + 6
                    width: roll.contentWidth - 44
                    height: 1
                    color: root.colors.divider
                }
            }
            Repeater {
                model: hours.several ? hours.people.length : 0
                delegate: Rectangle {
                    required property int index

                    x: 43 + index * hours.column
                    width: 1
                    height: roll.contentHeight
                    color: root.colors.divider
                }
            }
            // empty time: drawing makes a new one
            MouseArea {
                id: empty

                property var first: null
                property point down
                property bool going: false

                function place_(mouse: var): var { return mapToItem(surface, mouse.x, mouse.y) }

                x: 44
                y: 6
                width: roll.contentWidth - 44
                height: 24 * hours.hour
                acceptedButtons: Qt.LeftButton | Qt.RightButton
                onPressed: mouse => {
                    const p = place_(mouse)
                    // with a finger it scrolls
                    preventStealing = mouse.source === Qt.MouseEventNotSynthesized
                    down = Qt.point(mouse.x, mouse.y)
                    going = false
                    first = preventStealing && root.own ? hours.spot(p.x, p.y) : null
                }
                onPositionChanged: mouse => {
                    if (first === null || !going && Math.abs(mouse.y - down.y) < 7)
                        return
                    going = true
                    root.dragTo({ block: !!(mouse.buttons & Qt.RightButton) }, "new", first, place_(mouse), mouse.modifiers)
                }
                onReleased: if (going) root.drop()
                onCanceled: { going = false; root.drag = null }
                onClicked: mouse => {
                    if (going)
                        return
                    const p = place_(mouse), spot = hours.spot(p.x, p.y)
                    if (mouse.button === Qt.RightButton)
                        root.menuAt(spot, p)
                    else if (root.week)
                        root.chosen = spot.date
                }
                // an hour from that half hour on
                onDoubleClicked: mouse => {
                    if (!root.own || mouse.button !== Qt.LeftButton)
                        return
                    const p = place_(mouse), spot = hours.spot(p.x, p.y), at = Math.min(46, Math.floor(spot.minute / 30)), time = n => String(Math.floor(n / 2)).padStart(2, "0") + (n % 2 ? ":30" : ":00")
                    root.chosen = root.start(spot.date)
                    root.formEvent(null, time(at) + "-" + time(at + 2), spot.who)
                }
            }
            Repeater {
                model: hours.timed
                delegate: Block {
                    required property var modelData
                    readonly property real wide: (hours.column - 8) / modelData.of
                    // with others: when, what and where, each in a line of its own if there is room
                    readonly property bool three: hours.several && height > 50

                    x: 46 + modelData.col * hours.column + modelData.lane * wide
                    y: modelData.a / 60 * hours.hour + 7
                    width: wide - 3
                    height: Math.max(20, (modelData.b - modelData.a) / 60 * hours.hour - 2)
                    what: modelData
                    sizes: true
                    head: three ? modelData.when : ""
                    line: height < 36 || hours.several && !three ? modelData.when.substring(0, 5) + " " + modelData.title + (hours.several && height < 36 && modelData.place ? ", " + modelData.place : "") : modelData.title
                    more: height < 36 ? "" : hours.several ? modelData.place : [modelData.when, modelData.place].filter(x => x).join("   ")
                }
            }
            // where what is dragged or drawn would be, or a new one while it is written
            Repeater {
                model: hours.people.length
                delegate: Rectangle {
                    id: ghost_

                    required property int index
                    readonly property var is: root.ghost ?? (root.form !== null && !root.form.event && root.meant !== null ? { from: root.meant.start.getTime(), to: root.meant.end.getTime(), day: root.meant.day, title: root.meant.title, color: root.tint, who: undefined, whom: root.whom } : null)
                    readonly property var one: hours.people[index]
                    readonly property real begins: root.start(one.date).getTime()
                    readonly property real ends: root.shift(begins, 1, 0)
                    readonly property real a: is ? Math.max(0, (is.from - begins) / 60000) : 0
                    readonly property real b: is ? Math.min(1440, (is.to - begins) / 60000) : 0

                    visible: is !== null && !is.day && is.from < ends && is.to > begins && (one.who === undefined || (is.whom ? is.whom.includes(one.who) : one.who === is.who))
                    x: 46 + index * hours.column
                    y: a / 60 * hours.hour + 7
                    width: hours.column - 8
                    height: Math.max(20, (b - a) / 60 * hours.hour - 2)
                    radius: 5
                    color: Qt.alpha(is?.color || root.colors.accent, 0.25)
                    border.width: 1.5
                    border.color: is?.color || root.colors.accent
                    opacity: root.drag === null && root.held !== null ? 0.6 : 1
                    Label { x: 8; y: 3; width: parent.width - 12; text: ghost_.is ? Qt.formatTime(new Date(ghost_.is.from), "HH:mm") + " \u2013 " + Qt.formatTime(new Date(ghost_.is.to), "HH:mm") + "  " + (ghost_.is.copy ? "+ " : "") + ghost_.is.title : ""; textFormat: Text.PlainText; elide: Text.ElideRight; color: root.colors.text; font.pixelSize: 12 }
                }
            }
            Rectangle {
                readonly property int day: hours.people.findIndex(p => root.key(p.date) === root.key(popup.today))

                visible: day >= 0
                x: 40 + (root.week ? 6 + day * hours.column : 0)
                y: root.minute / 60 * hours.hour + 6
                width: root.week ? hours.column : roll.contentWidth - 44
                height: 1
                color: root.colors.accent
                Rectangle { x: -3; y: -3; width: 7; height: 7; radius: 4; color: root.colors.accent }
            }
            // the hours stay where they are when the columns go to the side
            Item {
                x: roll.contentX
                width: 42
                height: roll.contentHeight
                Rectangle { anchors.fill: parent; visible: roll.contentX > 0; color: root.theme.popup.background }
                Repeater {
                    model: 24
                    delegate: Label { required property int index; y: index * hours.hour + 6 - height / 2; text: String(index).padStart(2, "0") + ":00"; color: root.colors.textTertiary; font.pixelSize: 11 }
                }
            }
        }
    }

    // blocked time: lines across it
    component Hatch: Canvas {
        onWidthChanged: requestPaint()
        onHeightChanged: requestPaint()
        onPaint: {
            const c = getContext("2d")
            c.reset()
            c.strokeStyle = Qt.alpha(root.colors.text, 0.16)
            c.lineWidth = 2
            for (let x = -height; x < width; x += 9) {
                c.beginPath()
                c.moveTo(x, height)
                c.lineTo(x + height, 0)
                c.stroke()
            }
        }
    }

    // over an event or a task: a click opens it, the right button its menu, and it can be dragged; with sizes also at its ends
    component Mover: MouseArea {
        id: mover

        property var what
        property bool sizes: false
        property var first: null
        property point down
        property string mode: ""
        property bool going: false
        readonly property string edge: !sizes || !what.event || !root.free(what) || height < 24 ? "" : mouseY < 5 ? "start" : mouseY > height - 7 ? "end" : ""

        hoverEnabled: true
        acceptedButtons: Qt.LeftButton | Qt.RightButton
        cursorShape: going ? (mode === "move" ? Qt.ClosedHandCursor : Qt.SizeVerCursor) : edge !== "" ? Qt.SizeVerCursor : what.event?.href || what.task ? Qt.PointingHandCursor : Qt.ArrowCursor
        onPressed: mouse => {
            const p = mapToItem(surface, mouse.x, mouse.y)
            preventStealing = mouse.source === Qt.MouseEventNotSynthesized
            down = Qt.point(mouse.x, mouse.y)
            going = false
            mode = mouse.button === Qt.LeftButton && preventStealing && root.free(what) ? edge || "move" : ""
            first = mode === "" ? null : root.board?.spot(p.x, p.y) ?? null
        }
        onPositionChanged: mouse => {
            if (mode === "" || first === null || !pressed || !going && Math.abs(mouse.x - down.x) + Math.abs(mouse.y - down.y) < 7 || going && root.drag === null)
                return
            going = true
            const p = mapToItem(surface, mouse.x, mouse.y)
            root.dragTo(what, mode, first, p, mouse.modifiers)
        }
        onReleased: if (going) root.drop()
        onCanceled: { going = false; root.drag = null }
        onClicked: mouse => {
            if (going)
                return
            const p = mapToItem(surface, mouse.x, mouse.y)
            if (mouse.button === Qt.RightButton)
                root.menuOf(what, p)
            else if (what.event?.href)
                root.formEvent(what.event)
        }
    }

    // an event or a task in the view of a day. Texts of others: never as rich text
    component Block: Item {
        id: slab

        property var what
        property string head: ""
        property string line: ""
        property string more: ""
        property bool sizes: false           // it has ends that can be moved

        readonly property bool marked: root.markIn === "hours" && root.mark === what.row

        opacity: root.ghost !== null && (what.event ? root.same(root.ghost.event, what.event) : !!what.task && root.same(root.ghost.task, what.task)) && !root.ghost.copy ? 0.3 : what.past ? 0.55 : 1
        clip: true

        Rectangle { anchors.fill: parent; radius: 5; color: slab.what.event ? slab.what.color || root.colors.accent : root.colors.text; opacity: (blockArea.containsMouse || slab.marked ? 0.32 : 0.2) * (slab.what.event ? 1 : 0.4) }
        Rectangle { visible: slab.marked; anchors.fill: parent; radius: 5; color: "transparent"; border.width: 1; border.color: root.colors.accent }
        Rectangle { visible: !!slab.what.event; width: 3; height: parent.height; radius: 1; color: slab.what.color || root.colors.accent }
        Hatch { visible: slab.what.event?.blocked === true; anchors.fill: parent }
        Mover {
            id: blockArea
            anchors.fill: parent
            what: slab.what
            sizes: slab.sizes
            ToolTip.visible: containsMouse && !pressed && root.drag === null && !pick.open
            ToolTip.delay: 700
            ToolTip.text: slab.what.event ? root.told(slab.what.event) : slab.line.replace(/</g, "\u2039")
        }
        // in a week with others: whose it is
        Rectangle { visible: root.week && root.others && !!slab.what.event?.who; anchors { right: parent.right; top: parent.top; margins: 4 } width: 8; height: 8; radius: 4; color: root.team.find(p => p.login === slab.what.event?.who)?.color ?? "transparent" }
        Rectangle {
            visible: !slab.what.event
            x: 6
            y: Math.min(5, (parent.height - height) / 2)
            width: 11
            height: 11
            radius: 6
            color: "transparent"
            border.width: 1.5
            border.color: tickArea.containsMouse ? root.colors.accent : root.colors.textTertiary
            Label { anchors.centerIn: parent; visible: slab.what.is === "done"; text: "\u2713"; color: root.colors.textSecondary; font.pixelSize: 8 }
            MouseArea { id: tickArea; anchors.fill: parent; anchors.margins: -5; enabled: !!slab.what.task && slab.what.is !== "again"; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: root.tickTask(slab.what.task) }
        }
        Column {
            x: slab.what.event ? 9 : 23
            y: slab.more !== "" || slab.head !== "" ? 4 : Math.min(4, (parent.height - height) / 2)
            width: parent.width - x - 4
            Label { width: parent.width; visible: text !== ""; text: slab.head; textFormat: Text.PlainText; elide: Text.ElideRight; color: root.colors.textSecondary; font.pixelSize: 11 }
            Label { width: parent.width; text: slab.line; textFormat: Text.PlainText; elide: Text.ElideRight; color: root.colors.text; font.pixelSize: 12; font.strikeout: slab.what.is === "done" }
            Label { width: parent.width; visible: text !== ""; text: slab.more; textFormat: Text.PlainText; elide: Text.ElideRight; color: root.colors.textSecondary; font.pixelSize: 11 }
        }
    }

    // twelve small months: the more there is on a day, the stronger its ground
    // Not a Grid: that asks for the size of its months, which follow from its own, and so it never came to rest
    component YearView: Item {
        id: twelve

        readonly property int columns: width > height ? 4 : 3
        readonly property real columnSpacing: 28
        readonly property real rowSpacing: 18

        Repeater {
            model: 12
            delegate: Item {
                id: small

                required property int index
                readonly property int before: (new Date(popup.year, index, 1).getDay() - root.region_.firstDayOfWeek + 7) % 7
                readonly property int count: new Date(popup.year, index + 1, 0).getDate()
                readonly property real head: 28
                readonly property real cellW: width / 7
                readonly property real cellH: (height - head) / 6

                x: index % twelve.columns * (width + twelve.columnSpacing)
                y: Math.floor(index / twelve.columns) * (height + twelve.rowSpacing)
                width: (twelve.width - (twelve.columns - 1) * twelve.columnSpacing) / twelve.columns
                height: (twelve.height - (12 / twelve.columns - 1) * twelve.rowSpacing) / (12 / twelve.columns)

                Label {
                    id: heading

                    text: root.region_.standaloneMonthName(small.index, Locale.LongFormat)
                    color: nameArea.containsMouse || popup.year === popup.today.getFullYear() && small.index === popup.today.getMonth() ? root.colors.accent : root.colors.text
                    font.pixelSize: 14
                    font.weight: 600
                    MouseArea { id: nameArea; anchors.fill: parent; anchors.margins: -3; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: { popup.month = small.index; root.look_("month") } }
                }
                Label { anchors { right: parent.right; baseline: heading.baseline }  visible: text !== "0"; text: root.fullYear.month[small.index]; color: root.colors.textTertiary; font.pixelSize: 12 }

                Repeater {
                    model: small.count
                    delegate: Item {
                        id: cell

                        required property int index
                        readonly property string name: popup.year + "-" + String(small.index + 1).padStart(2, "0") + "-" + String(index + 1).padStart(2, "0")
                        readonly property int much: root.fullYear.count[name] ?? 0
                        readonly property bool today: name === root.key(popup.today)

                        x: (small.before + index) % 7 * small.cellW
                        y: small.head + Math.floor((small.before + index) / 7) * small.cellH
                        width: small.cellW
                        height: small.cellH

                        Rectangle {
                            anchors.fill: parent
                            anchors.margins: 1.5
                            radius: 6
                            color: cell.today ? root.colors.accent : cell.much > 0 ? Qt.alpha(root.colors.accent, Math.min(0.6, 0.12 + cell.much * 0.12)) : cellArea.at === cell.index ? root.colors.controlHover : root.colors.card
                            border.width: cell.name === root.key(root.chosen) && !cell.today || cellArea.at === cell.index ? 1 : 0
                            border.color: root.colors.accent
                        }
                        Label { anchors.centerIn: parent; text: cell.index + 1; color: cell.today ? root.colors.textOnAccent : root.work.days?.[cell.name] ? root.colors.critical : root.colors.text; font.pixelSize: 12 }
                    }
                }
                // one for all days of the month
                MouseArea {
                    id: cellArea

                    readonly property int at: {
                        const n = Math.floor(mouseY / small.cellH) * 7 + Math.floor(mouseX / small.cellW) - small.before
                        return containsMouse && n >= 0 && n < small.count ? n : -1
                    }

                    y: small.head
                    width: small.width
                    height: small.cellH * 6
                    hoverEnabled: true
                    cursorShape: at >= 0 ? Qt.PointingHandCursor : Qt.ArrowCursor
                    readonly property string free: at >= 0 ? root.freeDay(new Date(popup.year, small.index, at + 1)) : ""
                    ToolTip.visible: free !== ""
                    ToolTip.delay: 300
                    ToolTip.text: free
                    onClicked: if (at >= 0) root.show_(new Date(popup.year, small.index, at + 1))
                    onDoubleClicked: if (at >= 0) root.look_("day")
                }
            }
        }
    }

    // a small sign at the top
    component Sign: Label {
        id: sign

        property string tip: ""
        signal pressed

        color: signArea.containsMouse ? root.colors.accent : root.colors.text
        font.family: root.theme.bar.iconFont.family
        font.pixelSize: 16
        leftPadding: 5
        rightPadding: 5
        Accessible.role: Accessible.Button
        Accessible.name: tip
        Accessible.onPressAction: pressed()
        ToolTip.visible: signArea.containsMouse
        ToolTip.delay: 500
        ToolTip.text: tip
        MouseArea { id: signArea; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: sign.pressed() }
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

        title: "Mado Calendar"
        width: root.big ? root.Screen.width - 16 : root.week ? Math.min(root.Screen.width - 16, 830) : root.columns ? Math.min(root.Screen.width - 16, Math.max(340, 76 + root.cols.length * 176)) : 340
        height: root.big ? Math.min(root.Screen.height, root.Screen.desktopAvailableHeight) - root.bar.height - root.theme.popup.gap - 8 : tall

        // what is in it, a moment later: its height follows from the width, and asked at once it stayed at what it was before
        readonly property real needs: content.implicitHeight + panel.implicitHeight + 8
        property real tall: 0
        function fit(): void { tall = needs }
        onNeedsChanged: Qt.callLater(fit)
        onMonthChanged: later.restart()
        onYearChanged: later.restart()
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

            MadoPick { id: pick; theme: root.theme; onClosed: Qt.callLater(() => { if (root.line_.length === 0) root.held = null; if (root.form !== null && !pick.open && nav.activeFocus) entry.forceActiveFocus() }) }
            // what is dragged over the days of a month: it goes with the mouse
            Rectangle {
                visible: root.drag !== null && root.drag.mode !== "new" && !root.hourly
                z: 80
                x: Math.min((root.drag?.at.x ?? 0) + 12, surface.width - width - 6)
                y: (root.drag?.at.y ?? 0) + 6
                width: Math.min(220, held_.implicitWidth + 20)
                height: 24
                radius: 6
                color: root.theme.menu.background
                border.width: 1
                border.color: root.drag?.color || root.colors.accent
                Label { id: held_; anchors { left: parent.left; right: parent.right; margins: 9; verticalCenter: parent.verticalCenter }  text: (root.drag?.copy ? "+ " : "") + (root.drag ? root.lang.date(root.region_, new Date(root.drag.from), "ddd d MMM") + "  " + root.drag.title : ""); textFormat: Text.PlainText; elide: Text.ElideRight; color: root.colors.text; font.pixelSize: 12 }
            }
            Shortcut { sequence: "F11"; enabled: popup.visible; onActivated: root.resize(!root.big) }
            Shortcut { sequence: "Ctrl+F"; enabled: popup.visible; onActivated: root.openSearch("") }
            Shortcut { sequence: "Ctrl+N"; enabled: popup.visible && root.own; onActivated: root.formEvent(null) }

            Shortcut { sequence: "Ctrl+T"; enabled: popup.visible && root.tasks && root.form === null && root.start(root.chosen) >= root.start(new Date()); onActivated: root.newTask() }
            Shortcut { sequence: "Ctrl+K"; enabled: popup.visible && root.form === null; onActivated: root.openPerson(root.personOf((root.query !== "" ? root.results[root.picked] : root.marked)?.event, (root.query !== "" ? root.results[root.picked]?.title : root.marked?.event?.title ?? root.marked?.task?.text) ?? "")) }
            Shortcut { sequence: "F1"; enabled: popup.visible; onActivated: root.sheet = !root.sheet }
            Shortcut { sequence: "F5"; enabled: popup.visible; onActivated: root.fetch() }
            Shortcut { sequence: "Ctrl+Tab"; enabled: popup.visible && sides.offered; onActivated: sides.turn(!sides.wanted) }
            Shortcut { sequence: "Ctrl+Shift+T"; enabled: popup.visible && root.others && root.tasks; onActivated: root.showTasks(!root.tasksToo) }
            Shortcut { sequence: "Ctrl+1"; enabled: popup.visible; onActivated: root.look_("day") }
            Shortcut { sequence: "Ctrl+2"; enabled: popup.visible; onActivated: root.look_("week") }
            Shortcut { sequence: "Ctrl+3"; enabled: popup.visible; onActivated: root.look_("month") }
            Shortcut { sequence: "Ctrl+4"; enabled: popup.visible && root.big; onActivated: root.look_("year") }

            // the keys while no field has them: the arrows go through the days, and what is typed is searched for
            Item {
                id: nav

                focus: true
                Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape && (root.sheet || pick.open || root.drag !== null || root.clip_ !== null || root.form !== null || root.query !== "")) event.accepted = true }      // else the popup closes
                Keys.onPressed: event => { event.accepted = root.dayKey(event) }
            }

            ColumnLayout {
                id: content

                width: root.big ? parent.width - root.side : parent.width
                height: root.big ? parent.height : implicitHeight
                spacing: 8

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 0

                    Label {
                        Layout.fillWidth: true
                        text: root.headline
                        elide: Text.ElideRight
                        font.pixelSize: root.big ? 20 : 14
                        font.weight: 600
                        color: root.colors.text
                    }
                    Views { visible: root.big; Layout.rightMargin: 10 }
                    Sign { visible: !root.big; text: "\u{f0349}"; tip: root.t("Search") + "   " + root.t("Ctrl") + "+F"; onPressed: root.seeking ? root.closeSearch() : root.openSearch("") }
                    Sign { text: "\u{f0625}"; tip: root.t("All keys") + "   ?"; onPressed: root.sheet = !root.sheet }
                    Sign { text: root.big ? "\u{f0294}" : "\u{f0293}"; tip: root.t(root.big ? "Smaller" : "Full screen") + "   F11"; onPressed: root.resize(!root.big) }
                    Repeater {
                        model: [{ label: "<", offset: -1 }, { label: ">", offset: 1 }]

                        delegate: Label {
                            required property var modelData

                            text: modelData.label
                            color: arrow.containsMouse ? root.colors.accent : root.colors.text
                            font.pixelSize: 18
                            leftPadding: 8
                            rightPadding: 8
                            MouseArea { id: arrow; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: root.page(parent.modelData.offset) }
                        }
                    }
                }

                RowLayout {
                    visible: sides.offered
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14

                    MadoSides { id: sides; theme: root.theme; words: root.lang.words; folder: root.folder; which: "calendar"; team: root.team.length > 0 }
                    Item { Layout.fillWidth: true }
                    MadoButton {
                        visible: root.others && root.tasks
                        theme: root.theme
                        leftPadding: 9
                        rightPadding: 9
                        topPadding: 4
                        bottomPadding: 4
                        highlighted: root.tasksToo
                        text: root.t("Tasks")
                        ToolTip.visible: hovered
                        ToolTip.delay: 500
                        ToolTip.text: root.t("Ctrl+Shift+T") + ": " + root.t("the tasks as well")
                        onClicked: root.showTasks(!root.tasksToo)
                    }
                }
                Label {
                    visible: sides.wanted && root.team.length === 0
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    text: root.t("No team yet: paste the code of your team in Settings > Sync Devices. Until then this is only yours")
                    wrapMode: Text.Wrap
                    color: teamArea.containsMouse ? root.colors.accent : root.colors.textSecondary
                    font.pixelSize: 12
                    MouseArea { id: teamArea; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: { toSync.start(); popup.close() } }
                }

                Views { visible: !root.big; Layout.fillWidth: true; Layout.leftMargin: 14; Layout.rightMargin: 14 }

                Loader {
                    active: root.hourly && popup.visible
                    visible: active
                    Layout.fillWidth: true
                    Layout.fillHeight: root.big
                    Layout.preferredHeight: root.week ? 520 : 400
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: root.big ? 14 : 0
                    sourceComponent: DayView {}
                }
                Loader {
                    active: root.view === "year" && popup.visible
                    visible: active
                    Layout.fillWidth: true
                    Layout.fillHeight: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: root.big ? 14 : 0
                    sourceComponent: YearView {}
                }

                GridLayout {
                    visible: root.view === "month"
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: root.big ? 14 : 0
                    Layout.fillHeight: root.big
                    columns: 2
                    columnSpacing: 4
                    rowSpacing: 4

                    Item { implicitWidth: 20; implicitHeight: 1 }
                    // sizes of their own: what these three ask for is what they last were, and after full screen the small one stayed large
                    DayOfWeekRow {
                        Layout.fillWidth: true
                        Layout.preferredWidth: 1
                        Layout.preferredHeight: 15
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
                        Layout.preferredWidth: 26
                        Layout.preferredHeight: 1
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
                        Layout.preferredWidth: 1
                        Layout.preferredHeight: 6 * 32
                        Layout.fillHeight: root.big
                        month: popup.month
                        year: popup.year
                        locale: root.region_
                        // the day under the mouse, for what is dragged
                        function spot(x: real, y: real): var {
                            const p = contentItem.mapFromItem(surface, x, y), on = contentItem.childAt(p.x, p.y)
                            return on?.date ? { date: on.date } : null
                        }
                        delegate: Item {
                            id: tile

                            required property var model
                            readonly property date date: root.start(model.date)
                            readonly property string name: root.key(date)
                            readonly property bool today: name === root.key(popup.today)
                            readonly property bool chosen: name === root.key(root.chosen)
                            readonly property var events: root.days[name] ?? []
                            readonly property string free: root.work.days?.[name] ?? ""
                            readonly property var tasks: root.todo.filter(i => ["due", "again"].includes(root.task(i, date, false)))
                            // full screen: as many as there is room for, in the order of the day
                            readonly property int room: Math.max(0, Math.floor((height - 32) / 23))
                            readonly property var all: !root.big ? [] : events.map(e => ({ at: e.day ? 0 : Math.max(e.from, date.getTime()), title: (root.others ? root.named(e.who) + ": " : "") + (e.title || root.t("No title")), event: e, color: e.color, time: e.day || e.from < date.getTime() ? "" : Qt.formatTime(new Date(e.from), "HH:mm") }))
                                .concat(tasks.map(i => ({ at: i.due, title: (root.others ? root.named(i.who) + ": " : "") + i.text, event: null, task: i, is: root.task(i, date, false), color: "", time: root.task(i, date, false) === "again" ? i.first.substring(11, 16) : Qt.formatTime(new Date(i.due), "HH:mm") }))).sort((a, b) => a.time === b.time ? 0 : a.time < b.time ? -1 : 1)

                            opacity: model.month === grid.month ? 1 : 0.35

                            Rectangle {
                                anchors.fill: parent
                                visible: root.big
                                radius: 8
                                color: tile.chosen || area.containsMouse ? root.colors.controlHover : root.colors.card
                                border.width: tile.chosen ? 1 : 0
                                border.color: root.colors.accent
                            }
                            // what is dragged or drawn would be on this day
                            Rectangle { visible: root.ghost !== null && tile.date.getTime() < root.ghost.to && root.shift(tile.date.getTime(), 1, 0) > root.ghost.from; anchors.fill: parent; radius: 8; color: Qt.alpha(root.ghost?.color || root.colors.accent, 0.18); border.width: 1; border.color: root.ghost?.color || root.colors.accent }
                            MouseArea {
                                id: area

                                property point down
                                property bool going: false

                                anchors.fill: parent
                                hoverEnabled: true
                                preventStealing: true
                                acceptedButtons: Qt.LeftButton | Qt.RightButton
                                cursorShape: Qt.PointingHandCursor
                                onPressed: mouse => { down = Qt.point(mouse.x, mouse.y); going = false }
                                // drawn over several days
                                onPositionChanged: mouse => {
                                    if (!pressed || !root.own || !going && contains(Qt.point(mouse.x, mouse.y)))
                                        return
                                    going = true
                                    root.dragTo({ block: !!(mouse.buttons & Qt.RightButton) }, "new", { date: tile.date }, mapToItem(surface, mouse.x, mouse.y), mouse.modifiers)
                                }
                                onReleased: if (going) root.drop()
                                onCanceled: { going = false; root.drag = null }
                                onClicked: mouse => {
                                    if (going)
                                        return
                                    root.chosen = tile.date
                                    if (mouse.button === Qt.RightButton)
                                        root.menuAt({ date: tile.date }, mapToItem(surface, mouse.x, mouse.y))
                                }
                                onDoubleClicked: mouse => { if (root.own && mouse.button === Qt.LeftButton) root.formEvent(null) }
                            }
                            Rectangle {
                                anchors.centerIn: number
                                width: 26
                                height: 26
                                radius: 13
                                color: tile.today ? root.colors.accent : (root.big ? numberArea.containsMouse : area.containsMouse) ? root.colors.selected : "transparent"
                                border.width: tile.chosen && !tile.today && !root.big ? 1 : 0
                                border.color: root.colors.accent
                            }
                            Label {
                                id: number

                                x: root.big ? 16 - width / 2 : (tile.width - width) / 2
                                y: root.big ? 16 - height / 2 : (tile.height - height) / 2
                                text: tile.model.day
                                color: tile.today ? root.colors.textOnAccent : tile.free ? root.colors.critical : root.colors.text
                                font.pixelSize: 12
                                MouseArea { id: numberArea; anchors.fill: parent; anchors.margins: -8; enabled: root.big; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: { root.chosen = tile.date; root.look_("day") } }
                            }
                            Label {
                                visible: root.big && tile.free !== ""
                                anchors { left: parent.left; right: parent.right; leftMargin: 34; rightMargin: 6 }
                                y: 16 - height / 2
                                text: tile.free
                                textFormat: Text.PlainText
                                elide: Text.ElideRight
                                color: root.colors.critical
                                font.pixelSize: 11
                            }
                            Row {
                                anchors { horizontalCenter: parent.horizontalCenter; bottom: parent.bottom; bottomMargin: -1 }
                                visible: !root.big
                                spacing: 2
                                Repeater {
                                    model: root.big ? [] : [...new Set(tile.events.map(e => e.color))].slice(0, 3)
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
                                    visible: tile.tasks.length > 0
                                    width: 4
                                    height: 4
                                    radius: 2
                                    color: root.colors.text
                                }
                            }
                            Column {
                                anchors { left: parent.left; right: parent.right; top: parent.top; topMargin: 30; leftMargin: 4; rightMargin: 4 }
                                spacing: 2
                                Repeater {
                                    model: tile.all.length > tile.room ? tile.all.slice(0, Math.max(0, tile.room - 1)) : tile.all
                                    delegate: Item {
                                        id: chip

                                        required property var modelData

                                        width: parent.width
                                        height: 21
                                        opacity: root.ghost !== null && modelData.event !== null && root.same(root.ghost.event, modelData.event) && !root.ghost.copy ? 0.3 : modelData.event && modelData.event.to < popup.today.getTime() ? 0.6 : 1

                                        Rectangle { anchors.fill: parent; visible: chip.modelData.event !== null; radius: 4; color: chip.modelData.event?.color || root.colors.accent; opacity: chipArea.containsMouse ? 0.4 : 0.22 }
                                        Rectangle { x: 6; anchors.verticalCenter: parent.verticalCenter; visible: chip.modelData.event === null; width: 9; height: 9; radius: 5; color: "transparent"; border.width: 1; border.color: root.colors.textTertiary }
                                        Label {
                                            anchors { left: parent.left; right: parent.right; leftMargin: chip.modelData.event ? 6 : 20; rightMargin: 4; verticalCenter: parent.verticalCenter }
                                            text: (chip.modelData.time ? chip.modelData.time + " " : "") + chip.modelData.title
                                            textFormat: Text.PlainText
                                            elide: Text.ElideRight
                                            color: root.colors.text
                                            font.pixelSize: 12
                                        }
                                        Hatch { visible: chip.modelData.event?.blocked === true; anchors.fill: parent }
                                        Mover { id: chipArea; anchors.fill: parent; what: chip.modelData; onPressed: root.chosen = tile.date; ToolTip.visible: containsMouse && !pressed && root.drag === null && !pick.open; ToolTip.delay: 700; ToolTip.text: chip.modelData.event ? root.told(chip.modelData.event) : chip.modelData.title.replace(/</g, "\u2039") }
                                    }
                                }
                                Label { visible: root.big && tile.all.length > tile.room; leftPadding: 6; text: "+ " + (tile.all.length - Math.max(0, tile.room - 1)); color: root.colors.textSecondary; font.pixelSize: 11 }
                            }
                        }
                    }
                }
            }

            Rectangle { visible: root.big; x: content.width; y: 1; width: 1; height: parent.height - 2; color: root.colors.divider }

            // the search, the event that is being written, and the list: below the month, in full screen at its right
            ColumnLayout {
                id: panel

                x: root.big ? content.width + 1 : 0
                y: root.big ? 0 : content.height + 8
                width: root.big ? root.side - 1 : parent.width
                height: root.big ? parent.height : implicitHeight
                spacing: 8

                Rectangle { visible: !root.big; Layout.fillWidth: true; Layout.leftMargin: 1; Layout.rightMargin: 1; implicitHeight: 1; color: root.colors.divider }

                MadoField {
                    id: seek

                    onVisibleChanged: if (!visible) focus = false
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: root.big ? 14 : 0
                    visible: root.big || root.seeking
                    theme: root.theme
                    maximumLength: 100
                    placeholderText: root.t(root.tasks ? "Search events and tasks" : "Search events")
                    Accessible.name: root.t("Search")
                    Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape) event.accepted = true }      // else the popup closes
                    Keys.onPressed: event => {
                        if (event.key === Qt.Key_Escape)
                            root.closeSearch()
                        else if (event.key === Qt.Key_Down || event.key === Qt.Key_Up)
                            root.query === "" && event.key === Qt.Key_Down ? nav.forceActiveFocus() : root.step(event.key === Qt.Key_Up ? -1 : 1)
                        else if (event.key === Qt.Key_Return || event.key === Qt.Key_Enter)
                            root.results[root.picked] ? root.go(root.results[root.picked]) : allYears.visible && allYears.click()
                        else if (event.key === Qt.Key_Tab || event.key === Qt.Key_Backtab)
                            (allYears.visible && allYears.enabled ? allYears : nav).forceActiveFocus(Qt.TabFocusReason)
                        else
                            return
                        event.accepted = true
                    }
                }

                ColumnLayout {
                    id: editor

                    // of its own: the buttons are made anew with each new list, and the one with the keys would be gone
                    readonly property bool whole: root.meant?.day === true

                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    visible: root.form !== null
                    spacing: 6

                    readonly property bool fixed: (root.form?.event?.why ?? "") !== ""
                    readonly property bool usesKeys: ![entry, amountField, placeField, withField, endField, notesField].some(f => f.activeFocus)

                    MadoField {
                        id: entry

                        onVisibleChanged: if (!visible) focus = false           // else it would still take Esc and what is typed
                        Layout.fillWidth: true
                        theme: root.theme
                        visible: !parent.fixed
                        enabled: !changer.running
                        onEnabledChanged: if (enabled && visible) forceActiveFocus()      // it was not saved: go on writing
                        maximumLength: 340
                        placeholderText: root.t("Dentist friday 14:00-15:00")
                        speak: root.t("Speak")
                        Accessible.name: root.t("Event")
                        onTextChanged: root.wrong = ""
                        Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape) event.accepted = true }      // else the popup closes
                        Keys.onPressed: event => {
                            if (event.key === Qt.Key_Return || event.key === Qt.Key_Enter)
                                root.saveEvent()
                            else if (event.key === Qt.Key_Escape)
                                root.form = null
                            else if (event.key === Qt.Key_Tab || event.key === Qt.Key_Down)
                                root.cells(editor, [])[0]?.forceActiveFocus(Qt.TabFocusReason)
                            else if (event.key === Qt.Key_Backtab)
                                root.cells(editor, []).pop()?.forceActiveFocus(Qt.TabFocusReason)
                            else
                                return
                            event.accepted = true
                        }
                    }
                    Label {
                        Layout.fillWidth: true
                        visible: text !== ""
                        text: root.wrong !== "" ? root.wrong : parent.fixed ? root.t("madomakase cannot read this event. Change it in the app that made it") : root.meant === null ? "" : root.until === null ? root.t("Until when? For example 24.12.") : root.spell(root.meant)
                        textFormat: Text.PlainText
                        wrapMode: Text.Wrap
                        color: root.wrong !== "" ? root.colors.critical : root.colors.textSecondary
                        font.pixelSize: 12
                    }
                    Label {
                        Layout.fillWidth: true
                        visible: text !== "" && !parent.fixed
                        text: root.clash.length > 0 ? root.t("At that time") + ": " + root.clash.map(e => root.span_(e) + " " + (e.title || root.t("No title"))).join("; ") : ""
                        textFormat: Text.PlainText
                        wrapMode: Text.Wrap
                        maximumLineCount: 2
                        elide: Text.ElideRight
                        color: root.colors.accent
                        font.pixelSize: 11
                    }
                    Label {
                        Layout.fillWidth: true
                        visible: text !== "" && !parent.fixed
                        text: root.unusual
                        textFormat: Text.PlainText
                        elide: Text.ElideRight
                        color: root.colors.accent
                        font.pixelSize: 11
                    }
                    // of a series: which ones
                    Flow {
                        Layout.fillWidth: true
                        visible: !parent.fixed && (root.form?.event?.slot ?? "") !== ""
                        spacing: 4

                        Repeater {
                            model: [{ id: "one", name: "Only this one" }, { id: "after", name: "This one and those after it" }, { id: "", name: "All of them" }]
                            delegate: Small {
                                required property var modelData

                                save: false
                                highlighted: root.scope === modelData.id
                                text: root.t(modelData.name)
                                onClicked: root.scope = modelData.id
                            }
                        }
                    }
                    Label {
                        Layout.fillWidth: true
                        visible: text !== ""
                        text: root.form?.event?.who ? root.t("In the calendar") + ": " + root.named(root.form.event.who) : root.form?.event?.cal ? root.t("In the calendar") + ": " + (root.mines.find(c => c.login === root.form.event.cal)?.name ?? "") : ""
                        textFormat: Text.PlainText
                        color: root.colors.textTertiary
                        font.pixelSize: 11
                    }
                    MadoField {
                        id: placeField

                        readonly property bool isCell: true

                        onVisibleChanged: if (!visible) focus = false
                        Layout.fillWidth: true
                        implicitHeight: 28
                        topPadding: 4
                        bottomPadding: 4
                        font.pixelSize: 12
                        visible: !parent.fixed
                        enabled: !changer.running
                        theme: root.theme
                        maximumLength: 200
                        placeholderText: root.t("Place")
                        Accessible.name: root.t("Place")
                        Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape) event.accepted = true }
                        Keys.onPressed: event => {
                            if (event.key === Qt.Key_Return || event.key === Qt.Key_Enter)
                                root.saveEvent()
                            else if ([Qt.Key_Escape, Qt.Key_Tab, Qt.Key_Backtab, Qt.Key_Up, Qt.Key_Down].includes(event.key))
                                root.cellKey(placeField, false, event)
                            else
                                return
                            event.accepted = true
                        }
                    }
                    // who it is with: contacts, or just a name
                    MadoField {
                        id: withField

                        readonly property bool isCell: true

                        onVisibleChanged: if (!visible) focus = false
                        Layout.fillWidth: true
                        implicitHeight: 28
                        topPadding: 4
                        bottomPadding: 4
                        font.pixelSize: 12
                        visible: !parent.fixed
                        enabled: !changer.running
                        theme: root.theme
                        maximumLength: 100
                        placeholderText: root.t(root.people.length > 0 ? "With: a contact or a name" : "With: a name")
                        Accessible.name: root.t("With")
                        Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape) event.accepted = true }
                        Keys.onPressed: event => {
                            const k = event.key
                            if (k === Qt.Key_Return || k === Qt.Key_Enter) {
                                if (text.trim() === "")
                                    root.saveEvent()
                                else
                                    root.fitting.length > 0 ? root.join_(root.fitting[0].name, root.fitting[0].file) : root.join_(text, "")
                            } else if (k === Qt.Key_Backspace && text === "" && root.joined.length > 0)
                                root.joined = root.joined.slice(0, -1)
                            else if ([Qt.Key_Escape, Qt.Key_Tab, Qt.Key_Backtab, Qt.Key_Up, Qt.Key_Down].includes(k))
                                root.cellKey(withField, false, event)
                            else
                                return
                            event.accepted = true
                        }
                    }
                    Flow {
                        Layout.fillWidth: true
                        visible: !parent.fixed && (root.joined.length > 0 || root.fitting.length > 0)
                        spacing: 4

                        Repeater {
                            model: root.fitting
                            delegate: Small {
                                required property var modelData

                                save: false
                                text: "+ " + modelData.name
                                onClicked: root.join_(modelData.name, modelData.file)
                            }
                        }
                        Repeater {
                            model: root.fitting.length > 0 ? [] : root.joined
                            delegate: Small {
                                required property var modelData

                                save: false
                                highlighted: true
                                text: modelData.n + "  \u00d7"
                                ToolTip.visible: hovered
                                ToolTip.delay: 500
                                ToolTip.text: root.t("Leave out")
                                onClicked: root.joined = root.joined.filter(p => p !== modelData)
                            }
                        }
                        Small {
                            readonly property string there: root.joined.map(p => root.contact(p)?.address ?? "").find(a => a !== "") ?? ""

                            save: false
                            visible: there !== "" && placeField.text.trim() === "" && root.fitting.length === 0
                            text: root.t("At their address")
                            onClicked: placeField.text = there
                        }
                    }
                    Label {
                        Layout.fillWidth: true
                        visible: text !== ""
                        text: (root.form?.event?.guests ?? []).length > 0 ? root.t("Invited") + ": " + root.form.event.guests.map(g => g.n).join(", ") + ". " + root.t("They are not told what you change here") : ""
                        textFormat: Text.PlainText
                        wrapMode: Text.Wrap
                        color: root.colors.textTertiary
                        font.pixelSize: 11
                    }
                    // several can be chosen: then it is in the calendar of each
                    Flow {
                        Layout.fillWidth: true
                        visible: (root.others || root.mines.length > 0) && root.form !== null && !root.form.event
                        spacing: 4

                        Label { height: 26; verticalAlignment: Text.AlignVCenter; text: root.t(root.others ? "For" : "In the calendar"); color: root.colors.textSecondary; font.pixelSize: 11 }
                        Repeater {
                            model: root.others ? root.team : root.mines
                            delegate: Small {
                                required property var modelData

                                highlighted: root.whom.includes(modelData.login)
                                text: modelData.name
                                onClicked: root.pressWhom(modelData.login)
                            }
                        }
                    }
                    Label {
                        Layout.fillWidth: true
                        visible: !parent.fixed && root.form?.event?.freq === "yearly" && root.scope === ""
                        text: root.t("What you change or remove here counts for all years")
                        wrapMode: Text.Wrap
                        color: root.colors.textTertiary
                        font.pixelSize: 11
                    }
                    Flow {
                        Layout.fillWidth: true
                        visible: !parent.fixed
                        spacing: 4

                        Small {
                            save: false
                            visible: root.scope !== "one"
                            highlighted: (root.meant?.kind ?? "") !== ""
                            text: root.t("Repeats") + ": " + (root.meant?.kind === "other" ? root.t("in its own way") : root.t(root.rhythms.find(r => r.id === (root.meant?.kind ?? "")).name))
                            onClicked: { const p = mapToItem(surface, 0, height + 4); root.openPick(p, root.rhythms.map(r => ({ text: root.t(r.name), on: root.meant?.kind === r.id, run: () => root.setRhythm(r.id) })), "") }
                        }
                        MadoField {
                            id: endField

                            readonly property bool isCell: true

                            onVisibleChanged: if (!visible) focus = false
                            visible: root.scope !== "one" && !["", "other"].includes(root.meant?.kind ?? "")
                            width: 104
                            height: 26
                            topPadding: 3
                            bottomPadding: 3
                            font.pixelSize: 11
                            theme: root.theme
                            maximumLength: 24
                            placeholderText: root.t("without an end")
                            Accessible.name: root.t("until")
                            Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape) event.accepted = true }
                            Keys.onPressed: event => {
                                if (event.key === Qt.Key_Return || event.key === Qt.Key_Enter)
                                    root.saveEvent()
                                else if (event.key === Qt.Key_Left && cursorPosition > 0 || event.key === Qt.Key_Right && cursorPosition < length)
                                    return
                                else if ([Qt.Key_Escape, Qt.Key_Tab, Qt.Key_Backtab, Qt.Key_Left, Qt.Key_Right, Qt.Key_Up, Qt.Key_Down].includes(event.key))
                                    root.cellKey(endField, false, event)
                                else
                                    return
                                event.accepted = true
                            }
                        }
                        Small { save: false; highlighted: root.blocked; text: root.t("Blocked time"); onClicked: root.blocked = !root.blocked }
                    }
                    // each week on these days
                    Row {
                        visible: !parent.fixed && root.scope !== "one" && ["weekly", "biweekly"].includes(root.meant?.kind ?? "")
                        spacing: 3

                        Repeater {
                            model: 7
                            delegate: Small {
                                required property int index
                                readonly property int on: (root.region_.firstDayOfWeek + index) % 7

                                save: false
                                leftPadding: 4
                                rightPadding: 4
                                width: 34
                                highlighted: root.weekOn.length > 0 ? root.weekOn.includes(on) : root.meant?.start.getDay() === on
                                text: root.region_.dayName(on, Locale.ShortFormat)
                                onClicked: root.pressDay(on)
                            }
                        }
                    }
                    Flow {
                        Layout.fillWidth: true
                        visible: !parent.fixed
                        spacing: 4

                        Label { height: 26; verticalAlignment: Text.AlignVCenter; text: root.t("Notice before"); color: root.colors.textSecondary; font.pixelSize: 11 }
                        Repeater {
                            model: root.form !== null ? root.rings(editor.whole) : []
                            delegate: Small {
                                required property var modelData

                                highlighted: { const r = root.meant?.ring; return !!r && r.m === modelData.m && r.days === modelData.days }
                                text: root.t(modelData.name)
                                onClicked: { const off = highlighted; amountField.text = ""; root.setRing(off ? null : { m: modelData.m, days: modelData.days }) }
                            }
                        }
                        // any other: "3 days"
                        MadoField {
                            id: amountField

                            readonly property bool isCell: true

                            onVisibleChanged: if (!visible) focus = false
                            width: 84
                            height: 26
                            topPadding: 3
                            bottomPadding: 3
                            font.pixelSize: 11
                            theme: root.theme
                            maximumLength: 12
                            placeholderText: root.t("3 days")
                            Accessible.name: root.t("Notice before")
                            onTextEdited: root.setRing(root.amount(text))
                            Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape) event.accepted = true }
                            Keys.onPressed: event => {
                                if (event.key === Qt.Key_Return || event.key === Qt.Key_Enter)
                                    root.saveEvent()
                                else if (event.key === Qt.Key_Left && cursorPosition > 0 || event.key === Qt.Key_Right && cursorPosition < length)
                                    return
                                else if ([Qt.Key_Escape, Qt.Key_Tab, Qt.Key_Backtab, Qt.Key_Left, Qt.Key_Right, Qt.Key_Up, Qt.Key_Down].includes(event.key))
                                    root.cellKey(amountField, false, event)
                                else
                                    return
                                event.accepted = true
                            }
                        }
                    }
                    // the team has names for its colours: only those can be chosen, and the one that it has
                    Flow {
                        Layout.fillWidth: true
                        visible: !parent.fixed && root.kindly
                        spacing: 4

                        Repeater {
                            model: root.kindly ? [{ id: "" }].concat(root.tints.filter(c => c.id !== "" && (root.kinds[c.id] || c.id === root.form?.event?.tint))) : []
                            delegate: Small {
                                id: kind

                                required property var modelData

                                leftPadding: 22
                                highlighted: root.tint === modelData.id
                                text: modelData.id === "" ? root.t("No category") : root.kinds[modelData.id] ?? root.t(modelData.name)
                                onClicked: root.tint = modelData.id
                                Rectangle { x: 8; anchors.verticalCenter: parent.verticalCenter; width: 9; height: 9; radius: 5; antialiasing: true; color: kind.modelData.id || "transparent"; border.width: 1; border.color: kind.highlighted ? root.colors.textOnAccent : root.colors.textTertiary }
                            }
                        }
                    }
                    RowLayout {
                        Layout.fillWidth: true
                        visible: !parent.fixed && !root.kindly
                        spacing: 2

                        Repeater {
                            model: root.tints
                            delegate: Small {
                                id: dot

                                required property var modelData
                                readonly property bool on: root.tint === modelData.id

                                leftPadding: 0
                                rightPadding: 0
                                implicitWidth: 26
                                highlighted: on
                                text: ""
                                Accessible.name: root.t(modelData.name)
                                ToolTip.visible: hovered
                                ToolTip.delay: 500
                                ToolTip.text: root.t(modelData.name)
                                onClicked: root.tint = modelData.id
                                background: Rectangle { radius: 8; color: dot.on || dot.hovered || dot.activeFocus ? root.colors.controlHover : "transparent"; border.width: dot.activeFocus ? 1 : 0; border.color: root.colors.accent }

                                Rectangle {
                                    anchors.centerIn: parent
                                    width: dot.on ? 14 : 12
                                    height: width
                                    radius: width / 2
                                    antialiasing: true
                                    color: dot.modelData.id || "transparent"
                                    border.width: dot.modelData.id === "" ? 1.5 : 0
                                    border.color: root.colors.textSecondary
                                }
                            }
                        }
                        Item { Layout.fillWidth: true }
                    }
                    ScrollView {
                        Layout.fillWidth: true
                        Layout.preferredHeight: Math.max(30, Math.min(root.big ? 160 : 72, notesField.implicitHeight))
                        visible: !parent.fixed
                        contentWidth: availableWidth

                        TextArea {
                            id: notesField

                            readonly property bool isCell: true

                            ContextMenu.menu: null          // as in MadoField
                            onVisibleChanged: if (!visible) focus = false
                            readOnly: root.form?.event?.cut === true          // only its beginning is here
                            enabled: !changer.running
                            wrapMode: Text.Wrap
                            textFormat: TextEdit.PlainText
                            selectByMouse: true
                            leftPadding: 12
                            rightPadding: 12
                            topPadding: 6
                            bottomPadding: 6
                            font.pixelSize: 12
                            color: root.colors.text
                            placeholderTextColor: root.colors.textTertiary
                            placeholderText: root.t("Notes")
                            Accessible.name: root.t("Notes")
                            background: Rectangle { radius: 10; color: root.colors.card; border.width: 1; border.color: notesField.activeFocus ? Qt.tint(root.colors.controlBorder, Qt.alpha(root.colors.accent, 0.45)) : root.colors.controlBorder }
                            Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape) event.accepted = true }
                            Keys.onPressed: event => {
                                if ((event.key === Qt.Key_Return || event.key === Qt.Key_Enter) && event.modifiers & Qt.ControlModifier)
                                    root.saveEvent()
                                else if ([Qt.Key_Escape, Qt.Key_Tab, Qt.Key_Backtab].includes(event.key))
                                    root.cellKey(notesField, false, event)
                                else
                                    return
                                event.accepted = true
                            }
                        }
                    }
                    RowLayout {
                        Layout.fillWidth: true
                        spacing: 6

                        Cell {
                            visible: !parent.parent.fixed
                            highlighted: enabled
                            enabled: !changer.running && root.meant?.ok === true
                            text: root.t(changer.running ? "Saving..." : root.form?.event ? "Save" : "Add")
                            onClicked: root.saveEvent()
                        }
                        Cell {
                            visible: !!root.form?.event && !parent.parent.fixed
                            enabled: !changer.running
                            text: root.t("Remove")
                            onClicked: root.change(root.which(root.form.event, { do: "remove", which: root.scope }))
                        }
                        Cell { visible: !!root.form?.event && root.mailsOf(root.form.event).length > 0; text: root.t("Write to them"); onClicked: root.writeTo(root.form.event) }
                        Item { Layout.fillWidth: true }
                        Cell { text: root.t("Cancel"); onClicked: root.form = null }
                    }
                }

                // whose calendars are shown: a click leaves one out
                Flow {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    visible: root.others && root.form === null && root.query === ""
                    spacing: 12

                    Repeater {
                        model: root.others ? root.team : []
                        delegate: Row {
                            id: legend

                            required property var modelData
                            readonly property bool on: !root.veiled.includes(modelData.login)

                            spacing: 5
                            opacity: on ? 1 : 0.45
                            Accessible.role: Accessible.CheckBox
                            Accessible.name: modelData.name
                            Accessible.checked: on
                            Accessible.onPressAction: root.veil(modelData.login)

                            Rectangle { anchors.verticalCenter: parent.verticalCenter; width: 8; height: 8; radius: 4; antialiasing: true; color: legend.on ? legend.modelData.color || root.colors.accent : "transparent"; border.width: 1; border.color: legend.modelData.color || root.colors.accent }
                            Label { text: legend.modelData.name; textFormat: Text.PlainText; color: legendOver.hovered ? root.colors.accent : root.colors.textSecondary; font.pixelSize: 11 }
                            HoverHandler { id: legendOver; cursorShape: Qt.PointingHandCursor }
                            TapHandler { onTapped: root.veil(legend.modelData.login) }
                        }
                    }
                }

                // what the colours mean
                Flow {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    visible: root.kindly && root.form === null && root.query === ""
                    spacing: 12

                    Repeater {
                        model: root.kindly ? root.tints.filter(c => root.kinds[c.id]) : []
                        delegate: Row {
                            required property var modelData

                            spacing: 5
                            Rectangle { anchors.verticalCenter: parent.verticalCenter; width: 3; height: 11; radius: 1; color: parent.modelData.id }
                            Label { text: root.kinds[parent.modelData.id]; textFormat: Text.PlainText; color: root.colors.textTertiary; font.pixelSize: 11 }
                        }
                    }
                }

                ScrollView {
                    id: scroll

                    visible: root.big || root.form === null      // the small one has no room for both
                    Layout.fillHeight: root.big
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 8
                    Layout.preferredHeight: Math.min(root.query !== "" ? 420 : 320, list.implicitHeight)
                    contentWidth: availableWidth

                    ColumnLayout {
                        id: list

                        width: parent.width - 8
                        spacing: 5

                        Repeater {
                            model: root.query !== "" ? root.results : root.agenda

                            delegate: RowLayout {
                                id: line

                                required property var modelData
                                required property int index
                                readonly property bool byKey: root.query === "" && root.markIn === "list" && !!modelData.row && modelData.row === root.mark
                                readonly property bool marked: byKey || root.query !== "" && index === root.picked

                                // the marked one is always to be seen
                                onMarkedChanged: reveal()
                                Component.onCompleted: if (marked) Qt.callLater(reveal)
                                function reveal(): void {
                                    const view = scroll.contentItem
                                    if (marked)
                                        view.contentY = Math.max(0, Math.min(y - 24, Math.max(view.contentY, y + height - view.height)))
                                }

                                Layout.fillWidth: true
                                Layout.topMargin: modelData.head ? 4 : 0
                                spacing: 8
                                opacity: modelData.past ? 0.5 : 1

                                // the ground of the marked one; it takes no room
                                Item {
                                    z: -1
                                    Layout.rightMargin: -8
                                    Layout.alignment: Qt.AlignTop
                                    implicitWidth: 0
                                    implicitHeight: 1
                                    Rectangle { visible: line.byKey; x: 0; y: -parent.y - 2; width: line.width; height: line.height + 4; radius: 6; color: root.colors.selected }
                                }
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

                                    // one of the own calendar: a click changes it. In the search a click shows the day
                                    readonly property bool can: root.query !== "" ? !line.modelData.head : !!line.modelData.event?.href
                                    function use(): void { if (root.query !== "") root.go(line.modelData); else root.formEvent(line.modelData.event) }

                                    Layout.fillWidth: true
                                    spacing: 1
                                    Accessible.role: can ? Accessible.Button : Accessible.StaticText
                                    Accessible.name: line.modelData.title
                                    Accessible.onPressAction: if (can) use()

                                    HoverHandler { id: over; enabled: words_.can; cursorShape: Qt.PointingHandCursor }
                                    TapHandler { enabled: words_.can; onTapped: words_.use() }
                                    TapHandler { acceptedButtons: Qt.RightButton; enabled: !!line.modelData.event || !!line.modelData.task; onTapped: point => root.menuOf(line.modelData, words_.mapToItem(surface, point.position.x, point.position.y)) }
                                    // onto a day of the month
                                    DragHandler {
                                        id: hold

                                        target: null
                                        enabled: root.query === "" && root.view === "month" && !!line.modelData.on && root.free(line.modelData)
                                        acceptedDevices: PointerDevice.Mouse
                                        onActiveChanged: if (!active) root.drop()
                                        onCentroidChanged: if (active) root.dragTo(line.modelData, "move", { date: line.modelData.on }, words_.mapToItem(surface, centroid.position.x, centroid.position.y), centroid.modifiers)
                                        onCanceled: root.drag = null
                                    }

                                    // texts of others: never as rich text
                                    Label {
                                        Layout.fillWidth: true
                                        text: line.modelData.title
                                        textFormat: Text.PlainText
                                        elide: Text.ElideRight
                                        maximumLineCount: 2
                                        wrapMode: Text.Wrap
                                        color: line.modelData.head ? root.colors.textSecondary : over.hovered || line.marked ? root.colors.accent : root.colors.text
                                        font.pixelSize: line.modelData.head ? 12 : 13
                                        font.strikeout: line.modelData.is === "done"
                                    }
                                    Label {
                                        Layout.fillWidth: true
                                        visible: text !== ""
                                        text: [line.modelData.when, line.modelData.place, (line.modelData.event?.with ?? []).map(p => p.n).join(", "), line.modelData.event?.blocked ? root.t("Blocked time") : "", root.named(line.modelData.event?.who ?? line.modelData.task?.who), root.others ? root.kinds[line.modelData.event?.tint] ?? "" : ""].filter(x => x).join("   ")
                                        textFormat: Text.PlainText
                                        elide: Text.ElideRight
                                        color: line.modelData.late ? root.colors.accent : root.colors.textTertiary
                                        font.pixelSize: 12
                                    }
                                }
                                Sign {
                                    readonly property var who: line.modelData.head ? null : root.personOf(line.modelData.event, line.modelData.title)

                                    visible: who !== null
                                    Layout.alignment: Qt.AlignTop
                                    text: "\u{f0004}"
                                    font.pixelSize: 14
                                    color: root.colors.textTertiary
                                    tip: root.t("The contact") + "   " + root.t("Ctrl") + "+K"
                                    onPressed: root.openPerson(who)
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
                                    ToolTip.visible: hovered
                                    ToolTip.delay: 500
                                    ToolTip.text: root.t("Ctrl") + "+N"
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
                                    ToolTip.text: root.t("A new task on this day") + "   " + root.t("Ctrl") + "+T"
                                    onClicked: root.newTask()
                                }
                            }
                        }
                    }
                }

                MadoButton {
                    id: allYears

                    onVisibleChanged: if (!visible && activeFocus) seek.forceActiveFocus()
                    onEnabledChanged: if (!enabled && root.query !== "" && popup.visible) seek.forceActiveFocus()
                    Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape) event.accepted = true }      // else the popup closes
                    Keys.onPressed: event => {
                        const k = event.key
                        if (k === Qt.Key_Return || k === Qt.Key_Enter)
                            click()
                        else if (k === Qt.Key_Escape)
                            root.closeSearch()
                        else if (k === Qt.Key_Tab || k === Qt.Key_Backtab || k === Qt.Key_Up)
                            seek.forceActiveFocus()
                        else
                            return
                        event.accepted = true
                    }
                    Layout.leftMargin: 14
                    visible: root.query !== "" && root.calendars && (root.foundFor !== root.query || root.farTrouble !== "" || finder.running)
                    enabled: !finder.running
                    theme: root.theme
                    text: root.t(finder.running ? "Searching..." : "Search all years")
                    onClicked: root.find({ words: root.query })
                }
                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    visible: root.query !== "" && root.foundFor === root.query && root.foundMore
                    text: root.t("There are more. Another word makes it shorter")
                    wrapMode: Text.Wrap
                    color: root.colors.textSecondary
                    font.pixelSize: 12
                }
                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    visible: text !== ""
                    text: root.form === null && root.wrong !== "" ? root.wrong : root.farTrouble || root.trouble
                    textFormat: Text.PlainText
                    wrapMode: Text.Wrap
                    color: root.colors.critical
                    font.pixelSize: 12
                }

                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    text: root.hint
                    Layout.preferredHeight: root.big ? implicitHeight : 28          // two lines, or the popup jumps while the arrows are used
                    wrapMode: Text.Wrap
                    maximumLineCount: 2
                    verticalAlignment: Text.AlignVCenter
                    elide: Text.ElideRight
                    color: root.colors.textTertiary
                    font.pixelSize: 11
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
                        text: !root.calendars ? root.t("Connect a calendar") : sync.running || finder.running ? root.t("Fetching...") : root.t("Fetch again") + (root.at ? "   " + Qt.formatTime(new Date(root.at), "HH:mm") : "")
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
                                root.fetch()
                            }
                        }
                    }
                    Label {
                        anchors { right: toSettings.visible ? toSettings.left : parent.right; rightMargin: toSettings.visible ? 18 : 14; verticalCenter: parent.verticalCenter }
                        visible: root.past.length > 0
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

            // all keys, over the rest; any key or a click closes it
            Rectangle {
                anchors.fill: parent
                anchors.margins: 1
                visible: root.sheet
                radius: root.theme.popup.radius
                color: root.theme.popup.background

                MouseArea { anchors.fill: parent; hoverEnabled: true; onClicked: root.sheet = false; onWheel: wheel => { keysRoll.contentY = Math.max(0, Math.min(Math.max(0, keysRoll.contentHeight - keysRoll.height), keysRoll.contentY - wheel.angleDelta.y / 2)) } }
                Flickable {
                    id: keysRoll

                    anchors { top: parent.top; bottom: parent.bottom; topMargin: 14; bottomMargin: 14; horizontalCenter: parent.horizontalCenter }
                    width: Math.min(parent.width - 28, 420)
                    contentHeight: keysList.implicitHeight
                    clip: true
                    interactive: false

                    Column {
                        id: keysList

                        width: parent.width
                        spacing: 2

                        Repeater {
                            model: root.sheet ? root.keys : []
                            delegate: Item {
                                required property var modelData
                                required property int index
                                readonly property bool head: modelData.length === 1

                                width: keysList.width
                                height: head ? (index > 0 ? 26 : 18) : 17

                                Label { anchors.bottom: parent.bottom; text: modelData[0]; color: head ? root.colors.text : root.colors.accent; font.pixelSize: head ? 13 : 12; font.weight: head ? 600 : 400 }
                                Label { visible: !head; anchors.bottom: parent.bottom; x: 128; width: parent.width - x; elide: Text.ElideRight; text: modelData[1] ?? ""; color: root.colors.textSecondary; font.pixelSize: 12 }
                            }
                        }
                    }
                }
            }
        }
    }
}
