// madomakase: your contacts, in an address book on the server of Settings > Sync Devices (Contacts.cs). Click: the list. What is typed is
// searched for; Enter opens a contact, and there Enter copies a number or an address, or writes a mail. Ctrl+N: a new one, Ctrl+E: change
// it, Del: take it out (Ctrl+Z brings it back). Ctrl+T and Ctrl+D make a task or an event with that name.
// MadomakaseHelper.exe --contacts popup opens and closes it; the calendar and the Tasks widget put into contacts-open.txt whom to show.
// Nothing is read while the popup is closed.
pragma ComponentBehavior: Bound

import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import Yasb
import Yasb.Bar
import Yasb.Common
import "../MadoButton"
import "../MadoField"
import "../MadoIcon"
import "../MadoSides"
import "../MadoWords"

Item {
    id: root

    required property BarBase bar
    readonly property MadoWords lang: MadoWords {}
    function t(s: string): string { return lang.t(s) }

    readonly property var theme: bar.theme
    readonly property var colors: theme.colors
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\"
    readonly property string helper: folder + "MadomakaseHelper.exe"

    property string raw: ""
    property var book: ({ items: [], error: "", events: false, tasks: false })      // contacts.json
    property bool known: false               // the file was there
    property string open: ""                 // the contact that is shown, by where it is on the server; "": the list
    readonly property var one: open === "" ? null : book.items.find(i => i.h === open) ?? null
    property var form: null                  // null, or { item: the one to change, null for a new one }
    property var undone: null                // what brings back the last change; until something is typed
    property string wrong: ""
    property string said: ""                 // "Copied"

    function fold(s: string): string { return s.toLowerCase().normalize("NFD").replace(/[\u0300-\u036f]/g, "").replace(/\u00df/g, "ss") }
    readonly property var rows: {
        const parts = fold(field.text).split(/\s+/).filter(w => w !== ""), digits = field.text.replace(/[^0-9]/g, "").replace(/^0+/, "")
        // the own ones, or those of the company (MadoSides.qml); a search looks through both
        if (parts.length === 0)
            return !sides.others ? book.items.filter(i => i.who !== "company" || book.company !== true) : book.items.filter(i => i.who === "company")
        const starts = [], others = []
        for (const i of book.items) {
            const name = fold(i.name), all = [name, fold(i.org), i.phones.map(p => p[1]).join(" "), fold(i.mails.map(p => p[1]).join(" ")), fold(i.address), fold(i.note)].join(" ")
            if (parts.every(w => all.includes(w)) || digits.length > 3 && /^[+0-9 ()\/-]+$/.test(field.text) && i.phones.some(p => p[1].replace(/[^0-9]/g, "").includes(digits)))
                (name.split(/[ -]/).some(w => w.startsWith(parts[0])) ? starts : others).push(i)
        }
        return starts.concat(others)
    }

    function born(s: string): string {
        const m = /^(\d{4}|--)-?(\d\d)-(\d\d)$/.exec(s)
        if (!m)
            return ""
        const year = m[1] === "--" ? 0 : +m[1], now = new Date(), month = +m[2] - 1, day = +m[3]
        // a 29 February is celebrated on the 28th where there is none
        const on = y => new Date(y, month, Math.min(day, new Date(y, month + 1, 0).getDate()))
        let next = on(now.getFullYear())
        if (next < new Date(now.getFullYear(), now.getMonth(), now.getDate()))
            next = on(now.getFullYear() + 1)
        const age = year > 0 ? next.getFullYear() - year : 0
        return lang.date(Qt.locale(), new Date(year || 2000, month, day), year > 0 ? "d MMMM yyyy" : "d MMMM") + "   " + lang.date(Qt.locale(), next, "ddd d MMM yyyy") + (age > 0 ? ": " + age : "")
    }

    // the lines of the one that is shown
    readonly property var lines: {
        if (one === null)
            return []
        const kinds = { mobile: t("Mobile"), work: t("At work"), home: t("At home") }, out = []
        for (const p of one.phones)
            out.push({ kind: "phone", head: kinds[p[0]] ?? t("Phone"), text: p[1] })
        for (const p of one.mails)
            out.push({ kind: "mail", head: t("Mail") + (p[0] && kinds[p[0]] ? ", " + kinds[p[0]] : ""), text: p[1] })
        if (one.address)
            out.push({ kind: "address", head: t("Address"), text: one.address })
        if (one.birthday)
            out.push({ kind: "born", head: t("Birthday"), text: born(one.birthday) })
        if (one.note)
            out.push({ kind: "note", head: t("Notes"), text: one.note })
        return out.concat(meetings)
    }
    // the next events with them: those they were written down for (MadoCalendar.qml), and those with their name in the title
    property var meetings: []
    function meet(): void {
        const path = folder + "calendar.json", there = {}, out = []
        let accounts = []
        try {
            accounts = one !== null && FileStore.exists(path) ? JSON.parse(FileStore.read(path)).accounts ?? [] : []
        } catch (e) {
            return                          // half written: next time
        }
        const name = one?.name.toLowerCase() ?? "", file = one?.h.substring(one.h.lastIndexOf("/") + 1), now = Date.now()
        const named = title => {
            const i = title.toLowerCase().indexOf(name), end = c => c === undefined || !(/[0-9]/.test(c) || c.toLowerCase() !== c.toUpperCase())
            return name.length > 2 && i >= 0 && end(title[i - 1]) && end(title[i + name.length])
        }
        for (const a of accounts)
            for (const e of a.events ?? []) {
                const from = new Date(e.s), same = e.s + e.e + e.t
                if (new Date(e.e).getTime() <= now || there[same] || !(e.with ?? []).some(p => p.c ? p.c === file : p.n.toLowerCase() === name) && !named(e.t))
                    continue
                there[same] = true
                out.push({ kind: "event", at: from.getTime(), head: lang.date(Qt.locale(), from, "ddd d MMM") + (e.d ? "" : ", " + Qt.formatTime(from, "HH:mm")), text: e.t + (e.p ? ", " + e.p : "") })
            }
        meetings = out.sort((a, b) => a.at - b.at).slice(0, 5)
    }
    property int at: 0                       // the line that Enter uses
    onOpenChanged: at = 0
    onOneChanged: meet()

    function use(line: var): void {
        if (!line)
            return
        if (line.kind === "mail")
            mail(line)
        else if (line.kind === "event")
            showDay(line)
        else
            copy(line)
    }
    // that day in the calendar, which takes it from its file
    function showDay(line: var): void {
        if (!FileStore.write(folder + "calendar-draft.txt", "@" + line.at))
            return
        popup.close()
        other.command = [helper, "--calendar", "popup"]
        later.restart()
    }
    function copy(line: var): void {
        clip.text = line.text
        clip.selectAll()
        clip.copy()
        clip.text = ""
        said = t("Copied")
        quiet.restart()
    }
    // from a server: only what is an address or a number goes to another program
    function mail(line: var): void {
        if (/^[^\s@<>"?&%]{1,64}@[^\s@<>"?&%\/\\]{1,190}$/.test(line.text)) {
            Qt.openUrlExternally("mailto:" + encodeURIComponent(line.text).replace("%40", "@"))
            popup.close()
        }
    }
    function call(line: var): void {
        const n = line.text.replace(/\(0\)/, "").replace(/[ ()\/.-]/g, "")
        if (/^\+?[0-9*]{2,30}$/.test(n)) {
            Qt.openUrlExternally("tel:" + n)
            popup.close()
        }
    }

    // a task or an event with that name: the other widgets take it from their file
    function hand(where: string): void {
        if (one === null || where === "task" && !book.tasks || where === "event" && !book.events)
            return
        const name = one.name.replace(/\s+/g, " ")
        if (!FileStore.write(folder + (where === "task" ? "reminders-draft.txt" : "calendar-draft.txt"), where === "task" ? "text:" + name + " " : name + " "))
            return
        popup.close()
        other.command = [helper, where === "task" ? "--remind" : "--calendar", "popup"]
        later.restart()
    }

    function look(): void {
        const path = folder + "contacts.json", text = FileStore.exists(path) ? FileStore.read(path) : ""
        known = text !== ""
        if (text === "" || text === raw)
            return
        try {
            book = JSON.parse(text)
            raw = text
            if (!book.items.some(i => i.h === open))
                open = ""
            at = Math.max(0, Math.min(at, lines.length - 1))
        } catch (e) {
            // half written: next time
        }
    }

    // ---- changing
    property int asked: 0
    function ask(what: var): void {
        if (doer.running)
            return
        what.id = ++asked
        wrong = ""
        if (FileStore.write(folder + "contacts-ask.json", JSON.stringify(what)))
            doer.run()
    }
    function answered(): void {
        let o = null
        try {
            o = JSON.parse(FileStore.read(folder + "contacts-said.json"))
        } catch (e) {
        }
        FileStore.write(folder + "contacts-said.json", "")            // it may have the text of one that was taken out: only here in memory
        raw = ""
        look()
        if (!o || o.id !== asked || o.error) {
            wrong = o?.id === asked ? t(o.error) : t("That did not work")
            return
        }
        undone = o.undo ?? null
        if (form !== null) {
            form = null
            if (o.new)
                open = o.new
        }
        if (one === null)
            open = ""
        focusBack()
    }
    readonly property var kindWords: ({ mobile: "mobile ", work: "work ", home: "home " })
    function several(list: var): string { return list.map(p => (p[0] ? t(kindWords[p[0]].trim()) + " " : "") + p[1]).join(", ") }
    // as it is written in Germany and as everybody can read it: 29.12.1984, 29.12.
    function day(s: string): string { return s === "" ? "" : s.startsWith("--") ? s.substring(5) + "." + s.substring(2, 4) + "." : s.substring(8) + "." + s.substring(5, 7) + "." + s.substring(0, 4) }

    readonly property var parts: [{ id: "name", name: t("Name") }, { id: "org", name: t("Company") }, { id: "phones", name: t("Phone") }, { id: "mails", name: t("Mail") }, { id: "address", name: t("Address") }, { id: "birthday", name: t("Birthday") }, { id: "note", name: t("Notes") }]
    readonly property var cues: ({ phones: t("mobile +49 171 1234567, work 030 5550"), mails: "ada@example.com", address: t("Street 1, 12345 City"), birthday: "10.12.1985, 10.12." })
    property var before: ({})
    function write(item: var): void {
        const i = item ?? { name: field.text.trim(), org: "", phones: [], mails: [], address: "", birthday: "", note: "" }
        wrong = ""
        shared = sides.others
        before = item ? { name: i.name, org: i.org, phones: several(i.phones), mails: several(i.mails), address: i.address, birthday: day(i.birthday), note: i.note.replace(/\n/g, " / ") } : {}
        form = { item: item, start: item ? before : { name: i.name } }
        Qt.callLater(() => inputs.itemAt(0)?.box.forceActiveFocus())
    }
    property bool shared: false              // a new one goes into the address book of the company, which a team has (Team.cs)
    function save(): void {
        const what = { do: form.item ? "change" : "add", h: form.item?.h ?? "", m: form.item?.m ?? "" }
        if (!form.item && shared && book.company === true)
            what.for = "company"
        let some = false
        for (let i = 0; i < inputs.count; i++) {
            const id = parts[i].id, text = inputs.itemAt(i).box.text.trim()
            if (text !== (before[id] ?? "")) {        // only what somebody changed
                what[id] = id === "note" ? text.replace(/ \/ /g, "\n") : text
                some = true
            }
        }
        if (form.item && !some)
            back()
        else if (!form.item && !what.name)
            inputs.itemAt(0).box.forceActiveFocus()
        else
            ask(what)
    }
    function remove(): void { if (one !== null) ask({ do: "remove", h: one.h, m: one.m }) }
    function undo(): void {
        if (undone !== null && !doer.running) {
            const u = undone
            undone = null
            ask({ do: "undo", undo: u })
        }
    }

    function back(): void {
        if (form !== null)
            form = null
        else if (open !== "")
            open = ""
        else if (field.text !== "")
            field.text = ""
        else
            popup.close()
        wrong = ""
        focusBack()
    }
    function focusBack(): void { if (form === null) (open !== "" ? card : field).forceActiveFocus() }
    function choose(i: var): void {
        if (!i)
            return
        open = i.h
        at = 0
        wrong = ""
        Qt.callLater(focusBack)
    }

    function toggle(): void {
        if (popup.visible) {
            popup.close()
            return
        }
        const path = folder + "contacts-open.txt", who = FileStore.exists(path) ? FileStore.read(path).trim() : ""
        if (who !== "")
            FileStore.write(path, "")
        field.text = ""
        form = null
        undone = null
        wrong = said = ""
        look()
        open = book.items.some(i => i.h === who) ? who : ""
        list.currentIndex = 0
        list.positionViewAtBeginning()
        sides.look()
        sync.run()
        place()
        popup.open()
        Qt.callLater(focusBack)
    }
    function place(): void { popup.place(root, bar.edge, theme.popup.gap, "center") }

    // The mouse follows the focus into a popup that opens. An entry is marked only once the mouse is moved there, or Enter would open the one
    // it happens to lie on
    property var rested: null
    function moved(area: Item, mouse: var): bool {
        const p = area.mapToGlobal(mouse.x, mouse.y), was = rested
        rested = p
        return was !== null && (Math.abs(p.x - was.x) > 1 || Math.abs(p.y - was.y) > 1)
    }

    readonly property string hint: form !== null ? t("Enter: save") + "   " + t("Tab: next") + "   " + t("Esc: back")
        : one !== null ? (lines.length > 0 ? (lines[at]?.kind === "mail" ? t("Enter: write") + "   " + t("Ctrl+C: copy") : lines[at]?.kind === "event" ? t("Enter: open") + "   " + t("Ctrl+C: copy") : t("Enter: copy")) + "   " : "") + t("Ctrl+E: change") + "   " + t("Del: remove") + "   " + t("Esc: back")
        : (rows.length > 0 ? t("Enter: open") + "   " : "") + t("Ctrl+N: new")

    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: root.t("Contacts")
    Accessible.onPressAction: toggle()
    Component.onDestruction: popup.hide()

    Process { id: sync; command: [root.helper, "--contacts", "sync"]; onChanged: if (!running) root.look() }
    Process { id: doer; command: [root.helper, "--contacts", "do"]; onChanged: if (!running) root.answered() }
    Process { id: other }
    Process { id: settings; command: [root.folder + "MadomakaseSettings.exe", "--page", "sync"] }
    TextEdit { id: clip; visible: false }
    Timer { id: later; interval: 250; onTriggered: other.run() }                       // until this popup has given the keyboard back
    Timer { id: quiet; interval: 1500; onTriggered: root.said = "" }

    Hotkey { keys: "ctrl+alt+shift+f13"; screen: "active"; onActivated: root.toggle() }
    Hotkey { keys: "win+ctrl+alt+shift+f13"; screen: "active"; onActivated: root.toggle() }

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
        glyph: "\u{f0004}"
        color: area.containsMouse || popup.visible ? root.colors.accent : root.colors.text
    }
    MouseArea { id: area; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: root.toggle() }
    ToolTip {
        popupType: Popup.Window
        visible: area.containsMouse && !popup.visible
        delay: 400
        text: root.t("Contacts")
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }

    component Small: MadoButton {
        theme: root.theme
        leftPadding: 9
        rightPadding: 9
        topPadding: 4
        bottomPadding: 4
    }

    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "Mado Contacts"
        width: 400
        height: content.implicitHeight
        anchor: root
        font.family: root.theme.popup.font.family
        font.pixelSize: 13
        theme: root.theme
        backdropItem: surface
        enter: NumberAnimation { target: popup; property: "reveal"; to: 1; duration: root.theme.popup.openDuration; easing.type: Easing.OutCubic }
        exit: NumberAnimation { target: popup; property: "reveal"; to: 0; duration: root.theme.popup.closeDuration; easing.type: Easing.InCubic }
        onVisibleChanged: { if (!visible) { reveal = 0; root.rested = null } }

        Rectangle {
            id: surface

            anchors.fill: parent
            radius: root.theme.popup.radius
            color: root.theme.popup.background
            border.width: 1
            border.color: root.theme.popup.border
            opacity: popup.reveal

            Shortcut { sequence: "Ctrl+Tab"; enabled: popup.visible && sides.visible && root.form === null && root.one === null; onActivated: sides.turn(!sides.wanted) }
            Shortcut { sequence: "Ctrl+N"; enabled: popup.visible && root.form === null && root.known; onActivated: root.write(null) }
            Shortcut { sequence: "Ctrl+E"; enabled: popup.visible && root.form === null && (root.one !== null || root.rows.length > 0); onActivated: { if (root.one === null) root.choose(root.rows[list.currentIndex]); root.write(root.one) } }
            Shortcut { sequence: "Ctrl+Z"; enabled: popup.visible && root.form === null && root.undone !== null; onActivated: root.undo() }
            Shortcut { sequence: "Ctrl+T"; enabled: popup.visible && root.form === null; onActivated: root.hand("task") }
            Shortcut { sequence: "Ctrl+D"; enabled: popup.visible && root.form === null; onActivated: root.hand("event") }

            ColumnLayout {
                id: content

                width: parent.width
                spacing: 0

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 10
                    spacing: 8

                    Small { visible: root.form !== null || root.one !== null; text: "\u2039"; ToolTip.visible: hovered; ToolTip.delay: 500; ToolTip.text: "Esc"; onClicked: root.back() }
                    Label {
                        Layout.fillWidth: true
                        text: root.form !== null ? (root.form.item ? root.form.item.name : root.t("New contact")) : root.one?.name ?? root.t("Contacts")
                        textFormat: Text.PlainText
                        elide: Text.ElideRight
                        color: root.colors.text
                        font.pixelSize: 14
                        font.weight: 600
                    }
                    Label { visible: root.said !== ""; text: root.said; color: root.colors.accent; font.pixelSize: 12 }
                    Small { visible: root.form === null && root.one === null && root.known; text: "+ " + root.t("New"); ToolTip.visible: hovered; ToolTip.delay: 500; ToolTip.text: root.t("Ctrl") + "+N"; onClicked: root.write(null) }
                }

                MadoSides {
                    id: sides

                    theme: root.theme
                    words: root.lang.words
                    folder: root.folder
                    which: "contacts"
                    team: root.book.company === true
                    visible: (team || wanted) && root.form === null && root.one === null && root.known
                    Layout.leftMargin: 14
                    Layout.bottomMargin: 8
                    onOthersChanged: list.currentIndex = 0
                }

                // ---- the list
                MadoField {
                    id: field

                    theme: root.theme
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    visible: root.form === null && root.one === null && root.known
                    placeholderText: root.t("Name, number, company ...")
                    onTextChanged: list.currentIndex = 0
                    onTextEdited: root.undone = null
                    Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape && text !== "") event.accepted = true }      // else the popup closes
                    Keys.onPressed: event => {
                        const k = event.key
                        if (k === Qt.Key_Return || k === Qt.Key_Enter)
                            root.rows.length > 0 ? root.choose(root.rows[list.currentIndex]) : root.write(null)
                        else if (event.matches(StandardKey.Undo) && root.undone !== null)
                            root.undo()                        // else the field takes back what was typed in it
                        else if (k === Qt.Key_Down)
                            list.incrementCurrentIndex()
                        else if (k === Qt.Key_Up)
                            list.decrementCurrentIndex()
                        else if (k === Qt.Key_PageDown || k === Qt.Key_PageUp)
                            list.currentIndex = Math.max(0, Math.min(list.count - 1, list.currentIndex + (k === Qt.Key_PageDown ? 8 : -8)))
                        else if (k === Qt.Key_Escape && text !== "")
                            text = ""
                        else
                            return
                        event.accepted = true
                    }
                }
                ListView {
                    id: list

                    Layout.fillWidth: true
                    Layout.leftMargin: 6
                    Layout.rightMargin: 6
                    Layout.topMargin: 8
                    Layout.preferredHeight: Math.min(440, contentHeight)
                    visible: field.visible && count > 0
                    clip: true
                    boundsBehavior: Flickable.StopAtBounds
                    model: root.rows
                    ScrollBar.vertical: ScrollBar { policy: list.contentHeight > 440 ? ScrollBar.AlwaysOn : ScrollBar.AlwaysOff }

                    delegate: Rectangle {
                        id: row

                        required property var modelData
                        required property int index
                        readonly property string more: (modelData.phones[0]?.[1] ?? modelData.mails[0]?.[1] ?? "") + (modelData.who === "company" ? "   \u{f0849}" : "")

                        width: ListView.view.width
                        height: 34
                        radius: 6
                        color: ListView.isCurrentItem ? root.colors.selected : "transparent"
                        Accessible.role: Accessible.Button
                        Accessible.name: modelData.name
                        Accessible.onPressAction: root.choose(modelData)

                        // texts of others: never as rich text
                        Label { id: name_; anchors { left: parent.left; leftMargin: 10; verticalCenter: parent.verticalCenter } width: Math.min(implicitWidth, parent.width - 20 - Math.min(140, more_.implicitWidth + 12)); text: row.modelData.name; textFormat: Text.PlainText; elide: Text.ElideRight; color: root.colors.text }
                        Label { id: more_; anchors { right: parent.right; rightMargin: 12; left: name_.right; leftMargin: 12; verticalCenter: parent.verticalCenter } horizontalAlignment: Text.AlignRight; text: row.more; textFormat: Text.PlainText; elide: Text.ElideRight; color: root.colors.textTertiary; font.pixelSize: 12 }
                        MouseArea { id: spot; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onPositionChanged: mouse => { if (root.moved(spot, mouse)) list.currentIndex = row.index } onClicked: root.choose(row.modelData) }
                    }
                }
                Label {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 4
                    visible: field.visible && list.count === 0
                    text: field.text !== "" ? root.t("Nothing found") + ". " + root.t("Enter makes a new contact") : sync.running ? root.t("Fetching...") : root.t("Nobody is here yet. Ctrl+N writes one, and Settings > Sync Devices takes a file of another app")
                    color: root.colors.textTertiary
                    wrapMode: Text.Wrap
                }
                Label {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.topMargin: 0
                    visible: !root.known
                    text: root.t("The contacts are off. Settings > Sync Devices")
                    color: root.colors.textTertiary
                    wrapMode: Text.Wrap
                }

                // ---- one of them
                FocusScope {
                    id: card

                    Layout.fillWidth: true
                    Layout.leftMargin: 6
                    Layout.rightMargin: 6
                    implicitHeight: cardLines.implicitHeight
                    visible: root.form === null && root.one !== null
                    Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape) event.accepted = true }      // else the popup closes
                    Keys.onPressed: event => {
                        const k = event.key, by = k === Qt.Key_Up || k === Qt.Key_Backtab ? -1 : 1, line = root.lines[root.at]
                        if (k === Qt.Key_Escape || k === Qt.Key_Backspace || k === Qt.Key_Left)
                            root.back()
                        else if (k === Qt.Key_Up || k === Qt.Key_Down || k === Qt.Key_Tab || k === Qt.Key_Backtab)
                            root.at = Math.max(0, Math.min(root.lines.length - 1, root.at + by))
                        else if (event.matches(StandardKey.Copy) && line)
                            root.copy(line)
                        else if ((k === Qt.Key_Return || k === Qt.Key_Enter) && !event.isAutoRepeat)
                            root.use(line)
                        else if (k === Qt.Key_Delete && !event.isAutoRepeat)
                            root.remove()
                        else
                            return
                        event.accepted = true
                    }

                    ColumnLayout {
                        id: cardLines

                        width: parent.width
                        spacing: 2

                        Label { Layout.leftMargin: 8; Layout.bottomMargin: 6; visible: text !== ""; text: root.one?.org === root.one?.name ? "" : root.one?.org ?? ""; textFormat: Text.PlainText; color: root.colors.textSecondary; font.pixelSize: 12 }
                        Repeater {
                            model: root.lines
                            delegate: Rectangle {
                                id: line

                                required property var modelData
                                required property int index

                                Layout.fillWidth: true
                                implicitHeight: texts.implicitHeight + 12
                                radius: 6
                                color: root.at === index ? root.colors.selected : "transparent"

                                MouseArea { id: over; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onPositionChanged: mouse => { if (root.moved(over, mouse)) root.at = line.index } onClicked: { root.at = line.index; root.use(line.modelData) } }
                                RowLayout {
                                    id: texts

                                    anchors { left: parent.left; right: parent.right; leftMargin: 8; rightMargin: 8; verticalCenter: parent.verticalCenter }
                                    spacing: 8

                                    ColumnLayout {
                                        Layout.fillWidth: true
                                        spacing: 1

                                        Label { text: line.modelData.head; textFormat: Text.PlainText; color: root.colors.textTertiary; font.pixelSize: 11 }
                                        Label { Layout.fillWidth: true; text: line.modelData.text; textFormat: Text.PlainText; wrapMode: Text.Wrap; maximumLineCount: line.modelData.kind === "note" ? 12 : 3; elide: Text.ElideRight; color: root.colors.text }
                                    }
                                    Small { visible: root.at === line.index && line.modelData.kind === "phone"; text: root.t("Call"); ToolTip.visible: hovered; ToolTip.delay: 500; ToolTip.text: root.t("With the app that Windows has for calls, such as Phone Link"); onClicked: root.call(line.modelData) }
                                    Small { visible: root.at === line.index; text: root.t("Copy"); onClicked: root.copy(line.modelData) }
                                }
                            }
                        }
                        Label { Layout.leftMargin: 8; visible: root.lines.length === 0; text: root.t("Only the name is known"); color: root.colors.textTertiary }
                        RowLayout {
                            Layout.leftMargin: 8
                            Layout.rightMargin: 8
                            Layout.topMargin: 8
                            spacing: 6

                            Small { visible: root.book.events === true; text: "+ " + root.t("Event"); ToolTip.visible: hovered; ToolTip.delay: 500; ToolTip.text: root.t("Ctrl") + "+D"; onClicked: root.hand("event") }
                            Small { visible: root.book.tasks === true; text: "+ " + root.t("Task"); ToolTip.visible: hovered; ToolTip.delay: 500; ToolTip.text: root.t("Ctrl") + "+T"; onClicked: root.hand("task") }
                            Item { Layout.fillWidth: true }
                            Small { text: root.t("Change"); ToolTip.visible: hovered; ToolTip.delay: 500; ToolTip.text: root.t("Ctrl") + "+E"; onClicked: root.write(root.one) }
                            Small { text: root.t("Remove"); ToolTip.visible: hovered; ToolTip.delay: 500; ToolTip.text: root.t("Del"); onClicked: root.remove() }
                        }
                    }
                }

                // ---- the form
                ColumnLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    visible: root.form !== null
                    spacing: 6

                    Repeater {
                        id: inputs

                        model: root.form === null ? [] : root.parts
                        delegate: RowLayout {
                            id: input

                            required property var modelData
                            required property int index
                            readonly property alias box: box_

                            Layout.fillWidth: true
                            spacing: 8

                            Label { Layout.preferredWidth: 84; text: input.modelData.name; textFormat: Text.PlainText; color: root.colors.textSecondary; font.pixelSize: 12 }
                            MadoField {
                                id: box_

                                function go(by: int): void { inputs.itemAt((input.index + by + inputs.count) % inputs.count).box.forceActiveFocus(Qt.TabFocusReason) }

                                theme: root.theme
                                Layout.fillWidth: true
                                topPadding: 6
                                bottomPadding: 6
                                maximumLength: input.modelData.id === "note" ? 4000 : 400
                                placeholderText: root.cues[input.modelData.id] ?? ""
                                Component.onCompleted: { text = root.form?.start[input.modelData.id] ?? ""; cursorPosition = text.length }
                                onAccepted: root.save()
                                Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape) event.accepted = true }      // else the popup closes
                                Keys.onPressed: event => {
                                    const k = event.key
                                    if (k === Qt.Key_Escape)
                                        root.back()
                                    else if (k === Qt.Key_Tab || k === Qt.Key_Down)
                                        go(1)
                                    else if (k === Qt.Key_Backtab || k === Qt.Key_Up)
                                        go(-1)
                                    else
                                        return
                                    event.accepted = true
                                }
                            }
                        }
                    }
                    Label { Layout.fillWidth: true; text: root.t("Several numbers or addresses: a comma between them"); wrapMode: Text.Wrap; color: root.colors.textTertiary; font.pixelSize: 11 }
                    RowLayout {
                        visible: root.book.company === true && root.form !== null && !root.form.item
                        spacing: 6

                        Small { highlighted: !root.shared; text: root.t("Private"); onClicked: root.shared = false }
                        Small { highlighted: root.shared; text: root.t("Company"); onClicked: root.shared = true }
                        Label { Layout.fillWidth: true; text: root.t(root.shared ? "all in the team see it" : "only you see it"); elide: Text.ElideRight; color: root.colors.textTertiary; font.pixelSize: 11 }
                    }
                    RowLayout {
                        Layout.topMargin: 2
                        spacing: 6

                        Small { highlighted: true; enabled: !doer.running; text: root.t("Save"); onClicked: root.save() }
                        Small { text: root.t("Cancel"); onClicked: root.back() }
                    }
                }

                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 8
                    visible: text !== ""
                    text: root.wrong !== "" ? root.wrong : root.book.error ? root.t(root.book.error) : ""
                    textFormat: Text.PlainText
                    wrapMode: Text.Wrap
                    color: root.colors.critical
                    font.pixelSize: 12
                }
                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 10
                    visible: root.known
                    text: root.hint
                    wrapMode: Text.Wrap
                    color: root.colors.textTertiary
                    font.pixelSize: 11
                }
                Rectangle {
                    Layout.fillWidth: true
                    Layout.leftMargin: 1
                    Layout.rightMargin: 1
                    Layout.topMargin: 10
                    Layout.bottomMargin: 1
                    implicitHeight: 34
                    color: root.colors.backgroundSecondary

                    Label {
                        anchors { left: parent.left; leftMargin: 14; verticalCenter: parent.verticalCenter }
                        text: root.undone !== null ? root.t("Undo") : doer.running || sync.running ? root.t("Fetching...") : root.known ? root.book.items.length + " " + root.t("Contacts") : ""
                        color: undoArea.containsMouse && undoArea.enabled ? root.colors.text : root.colors.textSecondary
                        font.pixelSize: 12
                        MouseArea { id: undoArea; anchors.fill: parent; anchors.margins: -5; enabled: root.undone !== null; hoverEnabled: true; cursorShape: enabled ? Qt.PointingHandCursor : Qt.ArrowCursor; onClicked: root.undo() }
                    }
                    Label {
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
