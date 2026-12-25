// madomakase: to-dos and reminders. A click opens the list; a line is typed in, with or without a time, once or again and again.
// When it is time, a small window in the middle below the bar of the main monitor shows it until it is answered: done, or later.
//
// The list is reminders.json in MadomakaseHelper's folder, kept by Remind.cs, which also has the timer and the sound. What is typed
// goes there in a file, not on a command line. Here the file is looked at every 10 seconds, sooner only when something gets due.
// MadomakaseHelper.exe --remind popup opens and closes the list, for a shortcut.
pragma ComponentBehavior: Bound

import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import Yasb
import Yasb.Bar
import Yasb.Common
import "../MadoIcon"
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
    property string seen: ""
    property double now: Date.now()

    readonly property var ringing: items.filter(i => i.rang && !i.done).sort((a, b) => a.due - b.due)
    readonly property var coming: items.filter(i => i.due > 0 && !i.rang && !i.done).sort((a, b) => a.due - b.due)
    readonly property var rows: {
        const list = []
        const group = (name, of) => {
            if (of.length > 0)
                list.push({ head: name }, ...of.map(i => ({ item: i })))
        }
        group(t("Now"), ringing)
        group(t("Coming up"), coming)
        group(t("To do"), items.filter(i => i.due === 0 && !i.done))
        group(t("Done"), items.filter(i => i.done).sort((a, b) => b.done - a.done))
        return list
    }

    // the one chosen with the keyboard or under the mouse; "": none
    property string chosen: ""
    readonly property var order: rows.filter(r => r.item).map(r => r.item.id)
    property int place_: 0              // of the chosen one, for when it is gone
    onOrderChanged: {
        if (chosen !== "" && !order.includes(chosen))
            chosen = order[Math.min(place_, order.length - 1)] ?? ""
    }
    onChosenChanged: if (chosen !== "") place_ = order.indexOf(chosen)
    readonly property var current: items.find(i => i.id === chosen) ?? null

    property string editing: ""         // the id of the one that is changed
    property string repeat: ""
    readonly property var due: parse(when.text, repeat, now)      // null: not understood, 0: without a time
    readonly property var repeats: [{ id: "", name: t("Once") }, { id: "daily", name: t("Every day") }, { id: "weekdays", name: t("Weekdays") }, { id: "weekly", name: t("Every week") }, { id: "monthly", name: t("Every month") }]

    function look(): void {
        now = Date.now()
        const path = folder + "reminders.json"
        const text = FileStore.exists(path) ? FileStore.read(path) : "{}"
        if (text === "" || text === seen)
            return
        try {
            const o = JSON.parse(text)
            items = o.items ?? []
            busy = o.busy === true
            sound = o.sound !== false
            seen = text
        } catch (e) {
            // half written: next time
        }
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
        s = (" " + s + " ").replace(/ (at|in|on|um|am(?= [^\d ])) /g, " ").replace(/ (at|um) /g, " ").trim()
        const later = minutes => minutes > 0 ? from + minutes * 60000 : null
        let m = s.match(/^(\d{1,4}) ?(m|min|mins|minutes?|minuten)?$/)
        if (m)
            return weekday(later(Number(m[1])), again)
        m = s.match(/^(\d{1,3}) ?(h|hours?|std|stunden?)( ?(\d{1,2}) ?(m|min|minutes?|minuten)?)?$/)
        if (m)
            return weekday(later(Number(m[1]) * 60 + Number(m[4] ?? 0)), again)
        const today = new Date(from)
        m = s.match(/^(\d{1,3}) ?(d|days?|tagen?|w|weeks?|wochen?)$/)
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
        return id === "" ? "" : repeats.find(r => r.id === id)?.name ?? ""
    }

    // ---------------------------------------------------------------- what the popup does
    function add(): void {
        now = Date.now()
        if (field.text.trim() === "" || due === null)
            return
        ask({ do: editing === "" ? "add" : "change", id: editing, text: field.text.trim(), due: Math.round(due), repeat: due === 0 ? "" : repeat })
        blank()
        field.forceActiveFocus()
    }

    function blank(): void {
        field.text = ""
        when.text = ""
        repeat = ""
        editing = ""
    }

    function tick(item: var): void {
        if (item)
            ask({ do: item.done ? "open" : "done", id: item.id })
    }

    function edit(item: var): void {
        if (!item)
            return
        editing = item.id
        field.text = item.text
        repeat = item.repeat
        when.text = item.due > Date.now() ? typed(item.due) : ""
        // said for "every day at 9": the next one, or it would be without a time
        if (item.repeat !== "" && when.text === "")
            when.text = item.first.substring(11)
        field.forceActiveFocus()
    }

    function step(by: int): void {
        if (order.length === 0)
            return
        const at = order.indexOf(chosen)
        chosen = order[at < 0 ? (by > 0 ? 0 : order.length - 1) : Math.max(0, Math.min(order.length - 1, at + by))]
        list.positionViewAtIndex(rows.findIndex(r => r.item?.id === chosen), ListView.Contain)
    }

    function toggle(): void {
        if (popup.visible) {
            popup.close()
            return
        }
        look()
        blank()
        chosen = ringing[0]?.id ?? ""
        list.positionViewAtBeginning()
        place()
        popup.open()
        Qt.callLater(() => field.forceActiveFocus())
    }

    function place(): void {
        popup.place(root, bar.edge, theme.popup.gap, "center")
    }

    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: root.t("Reminders")
    Accessible.onPressAction: toggle()

    Component.onCompleted: look()
    Component.onDestruction: popup.hide()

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

    Timer {
        interval: popup.visible ? 1000 : Math.max(500, Math.min(10000, (root.coming[0]?.due ?? Infinity) - root.now + 400))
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
        glyph: "\u{f0020}"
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
        text: root.t("Reminders") + (root.ringing.length > 0 ? ": " + root.ringing.length + " " + root.t("due") : root.coming.length > 0 ? ": " + root.shown(root.coming[0].due) : "")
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

    // a small button of a row of choices
    component Chip: MadoButton {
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

                            Label {
                                Layout.fillWidth: true
                                text: root.shown(card.modelData.due) + (card.modelData.repeat ? "   " + root.repeated(card.modelData.repeat) : "")
                                color: root.colors.textTertiary
                                font.family: root.theme.popup.font.family
                                font.pixelSize: 11
                            }
                            // stays in the list
                            Act { text: "\u2715"; Accessible.name: root.t("Hide"); onPressed: root.ask({ do: "seen", id: card.modelData.id }) }
                        }
                        Label {
                            Layout.fillWidth: true
                            text: card.modelData.text
                            textFormat: Text.PlainText
                            wrapMode: Text.Wrap
                            maximumLineCount: 4
                            elide: Text.ElideRight
                            color: root.colors.text
                            font.family: root.theme.popup.font.family
                            font.pixelSize: 14
                            font.weight: 600
                        }
                        RowLayout {
                            Layout.topMargin: 6
                            spacing: 6

                            Chip { highlighted: true; text: root.t("Done"); font.family: root.theme.popup.font.family; onClicked: root.tick(card.modelData) }
                            Repeater {
                                model: [{ minutes: 10, name: "+10 min" }, { minutes: 60, name: "+1 h" }, { minutes: 1440, name: "+1 " + root.t("day") }]

                                Chip {
                                    required property var modelData

                                    text: modelData.name
                                    font.family: root.theme.popup.font.family
                                    onClicked: root.ask({ do: "later", id: card.modelData.id, minutes: modelData.minutes })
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

        title: "Mado Reminders"
        width: 530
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

            Shortcut { sequence: "Ctrl+E"; enabled: popup.visible; onActivated: root.edit(root.current) }
            Shortcut { sequence: "Ctrl+R"; enabled: popup.visible; onActivated: root.repeat = root.repeats[(root.repeats.findIndex(r => r.id === root.repeat) + 1) % root.repeats.length].id }

            ColumnLayout {
                id: content

                width: parent.width
                spacing: 0

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 10
                    spacing: 14

                    Label { Layout.fillWidth: true; text: root.t("Reminders"); color: root.colors.text; font.pixelSize: 14; font.weight: 600 }
                    Act { visible: root.items.some(i => i.done); text: root.t("Clear done"); onPressed: root.ask({ do: "clear" }) }
                    Act { text: root.sound ? root.t("Sound: on") : root.t("Sound: off"); onPressed: root.ask({ do: "sound", on: !root.sound }) }
                }

                MadoField {
                    id: field

                    theme: root.theme
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    maximumLength: 200
                    placeholderText: root.t("What? Enter adds it")
                    Keys.onPressed: event => {
                        if (event.key === Qt.Key_Return || event.key === Qt.Key_Enter) {
                            if (text.trim() !== "")
                                root.add()
                            else
                                root.tick(root.current)
                        } else if (event.key === Qt.Key_Down)
                            root.step(1)
                        else if (event.key === Qt.Key_Up)
                            root.step(-1)
                        else if (event.key === Qt.Key_Delete && text === "" && root.current)
                            root.ask({ do: "remove", id: root.chosen })
                        else
                            return
                        event.accepted = true
                    }
                }

                RowLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 8
                    spacing: 6

                    MadoField {
                        id: when

                        theme: root.theme
                        Layout.fillWidth: true
                        Layout.minimumWidth: 120
                        maximumLength: 40
                        topPadding: 6
                        bottomPadding: 6
                        font.pixelSize: 12
                        placeholderText: root.t("When?")
                        onAccepted: root.add()
                    }
                    Repeater {
                        model: ["5 min", "15 min", "30 min", "1 h", "2 h", root.t("tomorrow")]

                        Chip {
                            required property string modelData

                            highlighted: when.text === modelData
                            text: modelData
                            // a second click takes it back
                            onClicked: when.text = highlighted ? "" : modelData
                        }
                    }
                }

                RowLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 8
                    spacing: 6

                    Repeater {
                        model: root.repeats

                        Chip {
                            required property var modelData

                            Layout.fillWidth: true
                            highlighted: root.repeat === modelData.id
                            text: modelData.name
                            onClicked: {
                                root.repeat = modelData.id
                                if (modelData.id !== "" && when.text === "")
                                    when.text = "9:00"
                            }
                        }
                    }
                }

                Label {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.topMargin: 8
                    text: root.due === null ? root.t("When? 20 min, 2 h, 14:30, friday 9:00, 24.12. 18:00")
                        : root.due === 0 ? root.t("Without a time it is a to-do") : root.shown(root.due) + (root.repeat ? ", " + root.repeated(root.repeat) : "")
                    color: root.due === null ? root.colors.warning : root.due === 0 ? root.colors.textTertiary : root.colors.textSecondary
                    font.pixelSize: 12
                    wrapMode: Text.Wrap
                }

                ListView {
                    id: list

                    Layout.fillWidth: true
                    Layout.leftMargin: 6
                    Layout.rightMargin: 6
                    Layout.bottomMargin: 6
                    Layout.preferredHeight: Math.min(420, contentHeight)
                    visible: count > 0
                    clip: true
                    boundsBehavior: Flickable.StopAtBounds
                    model: root.rows
                    ScrollBar.vertical: ScrollBar { policy: list.contentHeight > 420 ? ScrollBar.AlwaysOn : ScrollBar.AlwaysOff }

                    delegate: Rectangle {
                        id: row

                        required property var modelData
                        readonly property var item: modelData.item ?? null
                        readonly property bool mine: item !== null && item.id === root.chosen

                        width: ListView.view.width
                        height: item ? Math.max(34, line.implicitHeight + 12) : 26
                        radius: 6
                        color: mine ? root.colors.selected : "transparent"

                        Label {
                            visible: row.item === null
                            anchors { left: parent.left; leftMargin: 8; bottom: parent.bottom; bottomMargin: 4 }
                            text: row.modelData.head ?? ""
                            color: root.colors.textTertiary
                            font.pixelSize: 11
                        }

                        MouseArea {
                            anchors.fill: parent
                            enabled: row.item !== null
                            hoverEnabled: true
                            onPositionChanged: root.chosen = row.item.id
                            onDoubleClicked: root.edit(row.item)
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
                            Label {
                                Layout.fillWidth: true
                                text: row.item?.text ?? ""
                                textFormat: Text.PlainText
                                wrapMode: Text.Wrap
                                maximumLineCount: row.mine ? 6 : 2
                                elide: Text.ElideRight
                                color: row.item?.done ? root.colors.textTertiary : root.colors.text
                                font.strikeout: row.item?.done > 0
                            }
                            Act { visible: row.mine && row.item.rang && !row.item.done; text: "+10 min"; onPressed: root.ask({ do: "later", id: row.item.id, minutes: 10 }) }
                            Act { visible: row.mine && !row.item.done; text: root.t("Change"); onPressed: root.edit(row.item) }
                            Act { visible: row.mine; text: root.t("Remove"); onPressed: root.ask({ do: "remove", id: row.item.id }) }
                            ColumnLayout {
                                visible: row.item?.due > 0 && !row.item?.done
                                spacing: 0

                                Label { Layout.alignment: Qt.AlignRight; text: row.item?.due > 0 ? root.shown(row.item.due) : ""; color: row.item?.rang ? root.colors.accent : root.colors.textSecondary; font.pixelSize: 12 }
                                Label { Layout.alignment: Qt.AlignRight; visible: text !== ""; text: root.repeated(row.item?.repeat ?? ""); color: root.colors.textTertiary; font.pixelSize: 11 }
                            }
                        }
                    }
                }

                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 12
                    text: root.editing !== "" ? root.t("Enter: save the change")
                        : root.current && field.text === "" ? root.t("Enter: done") + "   " + root.t("Ctrl+E: change") + "   " + root.t("Del: remove")
                        : root.t("Tab: when") + "   " + root.t("Ctrl+R: repeat") + (root.order.length > 0 ? "   " + root.t("Arrows: the list") : "")
                    color: root.colors.textTertiary
                    font.pixelSize: 11
                }
            }
        }
    }
}
