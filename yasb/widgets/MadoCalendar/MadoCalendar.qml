// madomakase: the time or the date with a calendar that shows your events and tasks. Not a widget of its own: MadoTime and MadoDate use it
// in place of YASB's clock when a calendar is set up in Settings > Calendar or the Tasks widget is on the bar (BarConfig.cs). Click: the
// calendar. A day: what is on it. Right-click on the bar: the other format. MadomakaseHelper fetches the events (Calendar.cs) when the popup opens.
// The tasks are those of the Tasks widget (MadoRemind.qml, Remind.cs): the list is read here, and what is ticked off goes to the helper in a
// file. "New task" opens that widget with the day, over reminders-draft.txt. Nothing of them is read while the popup is closed.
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

    function tickTask(i: var): void {
        undone = { item: i, place: 0, answers: [] }
        ask({ do: i.done > 0 ? "open" : "done", id: i.id })
    }
    function undo(): void {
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
                list.push({ from: from.getTime(), to: to.getTime(), day: e.d, title: e.t, place: e.p, color: e.c })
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
            out.push({ head: true, title: key(d) === key(now) ? t("Today") : region_.toString(d, "dddd, d MMMM"), when: "", place: "", color: "", first: i === 0 && tasks && next > now })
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
                out.push({ head: false, title: e.title || t("No title"), place: e.place, color: e.color, past: !e.day && e.to < now.getTime(),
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
                                    Layout.fillWidth: true
                                    spacing: 1

                                    // texts of others: never as rich text
                                    Label {
                                        Layout.fillWidth: true
                                        text: line.modelData.title
                                        textFormat: Text.PlainText
                                        elide: Text.ElideRight
                                        maximumLineCount: 2
                                        wrapMode: Text.Wrap
                                        color: line.modelData.head ? root.colors.textSecondary : root.colors.text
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
                                    visible: line.modelData.first === true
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
