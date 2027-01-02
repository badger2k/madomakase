// madomakase: alarms, timers and a stopwatch. Click, or a shortcut for "MadomakaseHelper.exe --timer popup": the popup. MadomakaseHelper
// keeps timers.json and rings (Timers.cs), so that nothing is lost when the bar starts anew; what is wanted goes there in timers-ask.json.
// Nothing counts here, either: each clock is worked out from the time it began or ends. Without anything that runs, this one only looks
// into the file now and then.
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
import "../MadoWords"

Item {
    id: root

    required property BarBase bar
    readonly property MadoWords lang: MadoWords {}
    function t(s: string): string { return lang.t(s) }

    readonly property var theme: bar.theme
    readonly property var colors: theme.colors
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\"
    readonly property bool mainMonitor: Qt.application.screens.length > 0 && Qt.application.screens[0].name === Screen.name

    property var alarms: []
    property var counts: []
    property var recent: []
    property double began: 0            // the stopwatch runs since then; 0: it stands
    property double sum: 0
    property var laps: []
    property string seen: ""
    property double looked: 0
    property double now: Date.now()

    readonly property var tabs: [{ id: "alarm", name: "Alarm" }, { id: "timer", name: "Timer" }, { id: "watch", name: "Stopwatch" }]
    property string tab: "timer"
    readonly property var items: tab === "alarm" ? alarms : tab === "timer" ? counts : []
    property string marked: ""          // the row that the keys are for
    readonly property int at: items.findIndex(i => i.id === marked)
    readonly property var current: items[at] ?? null
    property string editing: ""         // the alarm that the field changes
    property var picked: null           // days that were clicked; null: as the text says
    property var steps: []              // what was removed, for Ctrl+Z

    readonly property var ringing: alarms.filter(a => a.rang > 0).concat(counts.filter(c => c.rang > 0))
    // what the bar shows: the timer that ends first, else the stopwatch
    readonly property var lead: counts.filter(c => c.end > 0 && !c.rang).sort((a, b) => a.end - b.end)[0] ?? null
    readonly property var coming: alarms.filter(a => a.on && !a.rang && a.due > 0).sort((a, b) => a.due - b.due)[0] ?? null
    readonly property string beside: lead ? clock(rest(lead)) : began > 0 ? clock(Math.floor(elapsed / 1000) * 1000) : ""
    readonly property double elapsed: sum + (began > 0 ? Math.max(0, now - began) : 0)

    // ---------------------------------------------------------------- times
    function rest(c: var): double { return c.rang > 0 ? 0 : c.end > 0 ? Math.max(0, c.end - now) : c.left }
    function clock(ms: double): string {
        const s = Math.ceil(ms / 1000), two = n => String(n).padStart(2, "0")
        return (s >= 3600 ? Math.floor(s / 3600) + ":" + two(Math.floor(s / 60) % 60) : Math.floor(s / 60)) + ":" + two(s % 60)
    }
    function exact(ms: double): string { return clock(Math.floor(ms / 1000) * 1000) + (Qt.locale().decimalPoint || ".") + Math.floor(ms / 100) % 10 }
    // "in 7 h 12 min"
    function away(ms: double): string {
        const m = Math.max(1, Math.ceil(ms / 60000)), d = Math.floor(m / 1440), h = Math.floor(m / 60) % 24
        return t("in") + " " + (d > 0 ? d + " " + t(d === 1 ? "day" : "days") + (h > 0 ? " " + h + " h" : "") : (h > 0 ? h + " h" + (m % 60 > 0 ? " " : "") : "") + (h === 0 || m % 60 > 0 ? m % 60 + " min" : ""))
    }
    function hour(ms: double): string { return new Date(ms).toLocaleTimeString(Qt.locale(), Locale.ShortFormat) }
    function hourOf(time: string): string { return hour(new Date(2026, 0, 1, Number(time.substring(0, 2)), Number(time.substring(3))).getTime()) }
    function dayName(d: int): string { return Qt.locale().dayName(d % 7, Locale.ShortFormat).replace(/\.$/, "") }
    function dayNames(days: string): string {
        return days === "" ? t("Once") : days === "1234567" ? t("Every day") : days === "12345" ? t("Weekdays") : days === "67" ? t("Weekends") : days.split("").map(d => dayName(Number(d))).join(", ")
    }

    // the same patterns as in Timers.cs: change both
    readonly property string span_: "(?=\\d)(?:(\\d{1,2}) ?(?:h|hours?|std|stunden?))? ?(?:(\\d{1,4}) ?(?:m|min|mins|minutes?|minuten?))? ?(?:(\\d{1,4}) ?(?:s|secs?|seconds?|sek|sekunden?))?"
    readonly property string clock_: "(?:(\\d{1,2}):(?=\\d\\d:))?(\\d{1,3}):(\\d\\d)"
    readonly property string bare_: "()(\\d{1,4})()"
    readonly property string in_: "(?:(?:in|for|f\u00fcr) )?"
    readonly property string day_: "(?:mo(?:n(?:day|tag)?)?|tu(?:e(?:sday)?)?|di(?:enstag)?|we(?:d(?:nesday)?)?|mi(?:ttwoch)?|th(?:u(?:rsday)?)?|do(?:nnerstag)?|fr(?:i(?:day)?|eitag)?|sa(?:t(?:urday)?|mstag)?|su(?:n(?:day)?)?|so(?:nntag)?)"
    readonly property string every_: "(?:(every day|daily|jeden tag|t\u00e4glich)|((?:every |on )?weekdays?|(?:jeden )?werktags?)|((?:every |on |at )?weekends?|(?:am |jedes )?wochenende)|(?:every|jeden) (" + day_ + "(?:(?:, ?| and | und )" + day_ + ")*))"
    readonly property string at_: "(?:(?:at|um) )?(\\d{1,2})(?:[:.](\\d\\d))?(?: ?(am|pm|uhr))?"

    function readLength(text: string): var {
        const words = text.replace(/\s+/g, " ").trim()
        for (const how of [clock_, span_, bare_])
            for (let end = 0; end < 2; end++) {
                const m = words.match(new RegExp(end === 0 ? "^" + in_ + how + "(?:,? (.+))?$" : "^(.+?),? " + in_ + how + "$", "i"))
                if (!m)
                    continue
                const ms = (Number(m[1 + end] || 0) * 3600 + Number(m[2 + end] || 0) * 60 + Number(m[3 + end] || 0)) * 1000
                if (ms > 0 && ms < 360000000)
                    return { ms: ms, text: m[end === 0 ? 4 : 1] || "" }
            }
        return null
    }

    function readAlarm(text: string): var {
        const words = text.replace(/\s+/g, " ").trim()
        const ways = [["^" + at_ + " " + every_ + "(?: (.+))?$", 4, 1, 8], ["^(?:" + every_ + " )?" + at_ + "(?: (.+))?$", 1, 5, 8], ["^(.+?) " + at_ + " " + every_ + "$", 5, 2, 1],
            ["^" + every_ + " (.+) " + at_ + "$", 1, 6, 5], ["^(.+?)(?: " + every_ + ")? " + at_ + "$", 2, 6, 1]]
        for (const w of ways) {
            const m = words.match(new RegExp(w[0], "i"))
            if (!m)
                continue
            let h = Number(m[w[2]]), min = Number(m[w[2] + 1] || 0)
            const half = (m[w[2] + 2] || "").toLowerCase()
            if (half === "am" || half === "pm") {
                if (h < 1 || h > 12)
                    continue
                h = h % 12 + (half === "pm" ? 12 : 0)
            }
            if (h > 23 || min > 59)
                continue
            let days = m[w[1]] ? "1234567" : m[w[1] + 1] ? "12345" : m[w[1] + 2] ? "67" : ""
            for (const d of (m[w[1] + 3] || "").toLowerCase().match(/[a-z]{2,}/g) || [])
                if (d !== "and" && d !== "und")
                    days += Math.floor(["mo", "mo", "tu", "di", "we", "mi", "th", "do", "fr", "fr", "sa", "sa", "su", "so"].indexOf(d.substring(0, 2)) / 2) + 1
            return { time: String(h).padStart(2, "0") + ":" + String(min).padStart(2, "0"), days: sorted(days), text: m[w[3]] || "" }
        }
        return null
    }
    function sorted(days: string): string { return "1234567".split("").filter(d => days.includes(d)).join("") }

    readonly property var said: tab === "alarm" ? readAlarm(field.text) : tab === "timer" ? readLength(field.text) : null
    readonly property string days: picked ?? said?.days ?? ""

    // ---------------------------------------------------------------- the file, and what goes to the helper
    function look(): void {
        looked = now
        if (doer.running || asks.length > 0)
            return
        const path = folder + "timers.json", text = FileStore.exists(path) ? FileStore.read(path) : "{}"
        if (text === "" || text === seen)
            return
        try {
            const o = JSON.parse(text)
            alarms = o.alarms ?? []
            counts = (o.timers ?? []).sort((a, b) => (a.end || Infinity) - (b.end || Infinity))
            recent = o.recent ?? []
            began = o.watch?.start ?? 0
            sum = o.watch?.sum ?? 0
            laps = o.watch?.laps ?? []
            seen = text
        } catch (e) {
            // half written: next time
        }
    }

    property var asks: []
    function ask(what: var): void {
        asks = asks.concat([Object.assign({ at: Date.now() }, what)])
        flush()
    }
    function flush(): void {
        if (doer.running || asks.length === 0)
            return
        if (FileStore.write(folder + "timers-ask.json", JSON.stringify({ asks: asks }))) {
            asks = []
            doer.run()
        }
    }

    // Looks as seldom as possible: with what the bar shows at each full second, for the tenths ten times, else every five seconds
    function beat(): void {
        now = Date.now()
        if (now - looked >= 950 || now < looked)
            look()
        const tenths = popup.visible && tab === "watch" && began > 0
        const due = Math.min(coming?.due ?? Infinity, lead?.end ?? Infinity) - now
        pace.interval = tenths ? 100 : ringing.length > 0 || due < 0 ? 500 : Math.max(20, Math.min(due + 200,
            lead ? (lead.end - now) % 1000 + 15 : began > 0 ? 1015 - elapsed % 1000 : popup.visible ? 1000 : 5000))
        pace.restart()
    }

    // ---------------------------------------------------------------- what the popup does
    function add(): void {
        now = Date.now()
        if (said === null)
            return
        if (tab === "timer")
            ask({ do: "timer", length: said.ms, text: said.text })
        else
            ask(Object.assign({ do: "alarm", time: said.time, days: days, text: said.text }, editing !== "" ? { id: editing } : {}))
        blank()
    }
    // a length that was clicked; what stands in the field is its name
    function begin(ms: double, name: string): void {
        ask({ do: "timer", length: ms, text: name !== "" ? name : said?.text ?? field.text.trim() })
        blank()
    }
    function blank(): void {
        field.text = ""
        editing = ""
        picked = null
        if (tab !== "watch")
            field.forceActiveFocus()
    }
    function pickDay(d: string): void { picked = days.includes(d) ? days.replace(d, "") : sorted(days + d) }
    function edit(a: var): void {
        editing = a.id
        field.text = a.time + (a.text !== "" ? " " + a.text : "")
        picked = a.days
        field.forceActiveFocus()
    }
    function press(i: var): void {              // Space
        if (i.rang > 0)
            ask({ do: "stop", id: i.id })
        else if (i.time !== undefined)
            ask({ do: i.on ? "off" : "on", id: i.id })
        else
            ask({ do: i.end > 0 ? "pause" : "resume", id: i.id })
    }
    function remove(i: var): void {
        const n = items.indexOf(i)
        marked = (items[n + 1] ?? items[n - 1])?.id ?? ""
        // what is left of a timer that runs goes on meanwhile
        steps = steps.concat([i.time !== undefined ? { alarm: i } : { timer: i }]).slice(-20)
        ask({ do: "remove", id: i.id })
        if (editing === i.id || marked === "")
            blank()
    }
    function later(i: var, minutes: int): void {
        if (i.rang > 0)
            ask({ do: "later", id: i.id, minutes: minutes })
    }
    function undo(): void {
        if (steps.length === 0)
            return
        ask(Object.assign({ do: "undo" }, steps[steps.length - 1]))
        steps = steps.slice(0, -1)
    }
    function watch(to: string): void {
        now = Date.now()
        const all = elapsed
        ask({ do: "watch", to: to, at: now })
        // shown at once: a stopwatch that waits is none
        if (to === "start")
            began = now
        else if (to === "stop") {
            sum = all
            began = 0
        } else if (to === "lap")
            laps = laps.concat([all])
        else {
            began = sum = 0
            laps = []
        }
        seen = ""
        beat()
    }
    function copyLaps(): void {
        clip.text = laps.map((l, i) => (i + 1) + "\t" + exact(l - (laps[i - 1] ?? 0)) + "\t" + exact(l)).concat([exact(elapsed)]).join("\n")
        clip.selectAll()
        clip.copy()
    }
    function turn(to: string): void {
        tab = to
        marked = ""
        blank()
        if (to === "watch")
            face.forceActiveFocus()
        beat()
    }
    function mark(n: int): void {
        if (n < 0 || items.length === 0) {
            marked = ""
            field.forceActiveFocus()
            return
        }
        marked = items[Math.min(n, items.length - 1)].id
        list.forceActiveFocus()
        list.positionViewAtIndex(at, ListView.Contain)
    }

    function place(): void { popup.place(root, bar.edge, theme.popup.gap, "center") }
    function toggle(): void {
        if (popup.visible) {
            popup.close()
            return
        }
        now = Date.now()
        look()
        steps = []
        const loud = ringing[0]
        if (loud)
            tab = loud.time !== undefined ? "alarm" : "timer"
        marked = ""
        blank()
        place()
        popup.open()
        beat()
        Qt.callLater(() => loud ? mark(items.findIndex(i => i.id === loud.id)) : tab === "watch" ? face.forceActiveFocus() : field.forceActiveFocus())
    }

    implicitWidth: line.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: tip.text
    Accessible.onPressAction: toggle()

    Component.onCompleted: beat()
    Component.onDestruction: popup.hide()

    Process {
        id: doer

        command: [root.folder + "MadomakaseHelper.exe", "--timer", "do"]
        onChanged: {
            if (running)
                return
            root.flush()
            root.looked = 0
            root.beat()
        }
    }
    Process { id: soundPage; command: [root.folder + "MadomakaseSettings.exe", "--page", "sound"] }

    Timer { id: pace; onTriggered: root.beat() }

    // the keys "MadomakaseHelper.exe --timer popup" presses (Launcher.cs), with and without Win still held
    Hotkey {
        keys: "ctrl+alt+shift+f14"
        screen: "active"
        onActivated: root.toggle()
    }
    Hotkey {
        keys: "win+ctrl+alt+shift+f14"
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

    Row {
        id: line

        anchors.verticalCenter: parent.verticalCenter
        spacing: icon.gap

        MadoIcon {
            id: icon

            tight: root.beside !== ""
            bar: root.bar
            glyph: root.ringing.length > 0 ? "\u{f009e}" : "\u{f051b}"
            color: area.containsMouse || popup.visible || root.ringing.length > 0 ? root.colors.accent : root.colors.text
        }
        // as wide as with zeros, or the whole bar would tremble each second
        Label {
            visible: root.beside !== ""
            anchors.verticalCenter: parent.verticalCenter
            width: Math.ceil(zeros.advanceWidth) + 1
            text: root.beside
            color: root.colors.text
            font: zeros.font
        }
    }
    TextMetrics {
        id: zeros

        font.family: root.theme.bar.font.family
        font.weight: root.theme.bar.font.weight
        font.pixelSize: root.theme.bar.font.pixelSize
        text: root.beside.replace(/\d/g, "0")
    }

    MouseArea {
        id: area

        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        onClicked: root.toggle()
    }

    ToolTip {
        id: tip

        popupType: Popup.Window
        visible: area.containsMouse && !popup.visible
        delay: 400
        // when, not what: somebody may be looking
        text: root.t("Alarm, timer, stopwatch") + (root.coming ? "\n" + root.t("Alarm") + ": " + (root.coming.due - root.now > 86400000 ? root.dayName(new Date(root.coming.due).getDay()) + " " : "") + root.hour(root.coming.due) : "")
            + (root.lead ? "\n" + root.t("Timer") + ": " + root.hour(root.lead.end) : "")
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }

    component Small: MadoButton {
        id: small

        theme: root.theme
        leftPadding: 9
        rightPadding: 9
        topPadding: 5
        bottomPadding: 5
        font.family: root.theme.popup.font.family
    }

    // one of the buttons between the field and the list: the arrow keys go between them
    component Chip: Small {
        id: chip

        property bool adds: false           // Enter takes what is in the field, too, and makes it

        Keys.onPressed: event => {
            event.accepted = true
            if (event.key === Qt.Key_Left || event.key === Qt.Key_Right)
                chip.nextItemInFocusChain(event.key === Qt.Key_Right).forceActiveFocus(Qt.TabFocusReason)
            else if (event.key === Qt.Key_Up)
                field.forceActiveFocus()
            else if (event.key === Qt.Key_Down)
                root.mark(0)
            else if ((event.key === Qt.Key_Return || event.key === Qt.Key_Enter) && !event.isAutoRepeat)
                adds ? root.add() : click()
            else
                event.accepted = false
        }
    }

    // ---------------------------------------------------------------- what rings, until it is answered. It never takes the keyboard. Also over
    // a game: somebody set it for now, and it has to be possible to stop it
    property bool taskShown: false          // the Tasks widget has its own in the middle: this one stands beside it
    onRingingChanged: {
        if (ringing.length === 0)
            return
        try {
            const path = folder + "reminders.json"
            taskShown = FileStore.exists(path) && (JSON.parse(FileStore.read(path)).items ?? []).some(i => i.rang && !i.seen && !i.done)
        } catch (e) {
            taskShown = false
        }
    }
    Window {
        id: stack

        transientParent: null
        flags: Qt.Tool | Qt.FramelessWindowHint | Qt.WindowStaysOnTopHint | Qt.NoDropShadowWindowHint | Qt.WindowDoesNotAcceptFocus
        color: "transparent"
        visible: root.mainMonitor && !popup.visible && root.ringing.length > 0
        width: 340
        height: Math.max(1, cards.implicitHeight)
        x: root.Screen.virtualX + Math.round((root.Screen.width - width) / 2) - (root.taskShown ? 372 : 0)
        y: root.bar.edge === "bottom" ? root.Screen.virtualY + root.Screen.height - root.bar.height - 12 - height : root.Screen.virtualY + root.bar.height + 12

        Column {
            id: cards

            width: parent.width
            spacing: 8

            Repeater {
                model: root.ringing.slice(0, 4)

                delegate: Rectangle {
                    id: card

                    required property var modelData
                    readonly property bool alarm: modelData.time !== undefined
                    readonly property bool missed: modelData.rang - (alarm ? modelData.due : modelData.end) > 300000

                    width: cards.width
                    height: inside.implicitHeight + 28
                    color: root.theme.popup.background
                    border.width: 1
                    border.color: root.theme.popup.border
                    radius: root.theme.popup.radius

                    ColumnLayout {
                        id: inside

                        anchors { left: parent.left; right: parent.right; top: parent.top; margins: 14 }
                        spacing: 2

                        Label {
                            Layout.fillWidth: true
                            text: root.t(card.alarm ? "Alarm" : "Timer") + (card.missed ? "   " + root.t("Missed: the PC was off or asleep") : "")
                            elide: Text.ElideRight
                            color: root.colors.textTertiary
                            font.family: root.theme.popup.font.family
                            font.pixelSize: 11
                        }
                        Label {
                            text: card.alarm ? root.hourOf(card.modelData.time) : root.clock(card.modelData.length)
                            color: root.colors.accent
                            font.family: root.theme.popup.font.family
                            font.pixelSize: 26
                            font.weight: 600
                        }
                        Label {
                            Layout.fillWidth: true
                            visible: text !== ""
                            text: card.modelData.text
                            textFormat: Text.PlainText
                            wrapMode: Text.Wrap
                            maximumLineCount: 3
                            elide: Text.ElideRight
                            color: root.colors.text
                            font.family: root.theme.popup.font.family
                            font.pixelSize: 14
                        }
                        RowLayout {
                            Layout.topMargin: 8
                            spacing: 6

                            Small { highlighted: true; text: root.t("Stop"); onClicked: root.ask({ do: "stop", id: card.modelData.id }) }
                            Repeater {
                                model: card.alarm ? [5, 10, 30] : [1, 5]

                                Small {
                                    required property int modelData

                                    text: "+" + modelData + " min"
                                    onClicked: root.ask(card.alarm ? { do: "later", id: card.modelData.id, minutes: modelData } : { do: "more", id: card.modelData.id, ms: modelData * 60000 })
                                }
                            }
                            Small { visible: !card.alarm; text: root.t("Again"); onClicked: root.ask({ do: "again", id: card.modelData.id }) }
                        }
                    }
                }
            }
        }
    }

    // ---------------------------------------------------------------- the popup
    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "Mado Timer"
        width: 420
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

            Shortcut { sequence: "Ctrl+1"; enabled: popup.visible; onActivated: root.turn("alarm") }
            Shortcut { sequence: "Ctrl+2"; enabled: popup.visible; onActivated: root.turn("timer") }
            Shortcut { sequence: "Ctrl+3"; enabled: popup.visible; onActivated: root.turn("watch") }
            Shortcut { sequence: "Ctrl+Tab"; enabled: popup.visible; onActivated: root.turn(root.tabs[(root.tabs.findIndex(i => i.id === root.tab) + 1) % 3].id) }
            Shortcut { sequence: "Ctrl+Shift+Tab"; enabled: popup.visible; onActivated: root.turn(root.tabs[(root.tabs.findIndex(i => i.id === root.tab) + 2) % 3].id) }
            Shortcut { sequence: "Ctrl+Z"; enabled: popup.visible && root.steps.length > 0 && field.text === ""; onActivated: root.undo() }
            Shortcut { sequence: "Ctrl+,"; enabled: popup.visible; onActivated: { popup.close(); soundPage.run() } }

            // for the clipboard only
            TextEdit { id: clip; visible: false; textFormat: TextEdit.PlainText }

            ColumnLayout {
                id: content

                width: parent.width
                spacing: 0

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 12
                    Layout.bottomMargin: 10
                    spacing: 6

                    Repeater {
                        model: root.tabs

                        Small {
                            required property var modelData

                            focusPolicy: Qt.NoFocus
                            leftPadding: 12
                            rightPadding: 12
                            highlighted: root.tab === modelData.id
                            text: root.t(modelData.name)
                            onClicked: root.turn(modelData.id)
                        }
                    }
                    Item { Layout.fillWidth: true }
                    Label {
                        text: "\u{f0493}"
                        color: gear.containsMouse ? root.colors.accent : root.colors.textTertiary
                        font.family: root.theme.bar.iconFont.family
                        font.pixelSize: 15
                        Accessible.role: Accessible.Button
                        Accessible.name: root.t("Alarm sound")
                        Accessible.onPressAction: gear.go()
                        ToolTip.visible: gear.containsMouse
                        ToolTip.delay: 500
                        ToolTip.text: root.t("Alarm sound") + "   Ctrl+,"

                        MouseArea {
                            id: gear

                            function go(): void { popup.close(); soundPage.run() }
                            anchors.fill: parent
                            anchors.margins: -6
                            hoverEnabled: true
                            cursorShape: Qt.PointingHandCursor
                            onClicked: go()
                        }
                    }
                }
                Rectangle { Layout.fillWidth: true; implicitHeight: 1; color: root.colors.divider }

                // ---- a new one
                MadoField {
                    id: field

                    visible: root.tab !== "watch"
                    onVisibleChanged: if (!visible) focus = false
                    Layout.fillWidth: true
                    Layout.margins: 12
                    Layout.bottomMargin: 4
                    theme: root.theme
                    speak: root.t("Speak")
                    font.family: root.theme.popup.font.family
                    maximumLength: 120
                    placeholderText: root.t(root.tab === "alarm" ? "6:45 work, every weekday 7:00" : "10 min tea")
                    onAccepted: root.add()
                    Keys.onShortcutOverride: event => { if (event.key === Qt.Key_Escape && root.editing !== "") event.accepted = true }        // else the popup closes
                    Keys.onPressed: event => {
                        if (event.key === Qt.Key_Down)
                            root.mark(0)
                        else if (event.key === Qt.Key_Escape && root.editing !== "")
                            root.blank()
                        else
                            return
                        event.accepted = true
                    }
                }
                RowLayout {
                    visible: root.tab !== "watch"
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 12
                    Layout.preferredHeight: 28

                    Label {
                        Layout.fillWidth: true
                        elide: Text.ElideRight
                        textFormat: Text.PlainText
                        font.pixelSize: 12
                        color: root.said ? root.colors.textSecondary : root.colors.textTertiary
                        text: {
                            if (root.said === null)
                                return field.text.trim() === "" ? root.t(root.tab === "alarm" ? "A time, and a name if you like" : "How long, and a name if you like") : root.t(root.tab === "alarm" ? "When? For example 6:45" : "How long? For example 10 min")
                            const name = root.said.text !== "" ? "   " + root.said.text : ""
                            return root.tab === "alarm" ? root.hourOf(root.said.time) + "   " + root.dayNames(root.days) + name : root.clock(root.said.ms) + "   " + root.t("until") + " " + root.hour(root.now + root.said.ms) + name
                        }
                    }
                    Small {
                        visible: root.said !== null
                        focusPolicy: Qt.NoFocus
                        highlighted: true
                        text: root.t(root.editing !== "" ? "Save" : root.tab === "alarm" ? "Add" : "Start")
                        onClicked: root.add()
                    }
                }
                Flow {
                    visible: root.tab === "timer"
                    Layout.fillWidth: true
                    Layout.margins: 12
                    Layout.topMargin: 6
                    spacing: 6

                    Repeater {
                        model: root.tab === "timer" ? [1, 3, 5, 10, 15, 30, 60] : []

                        Chip {
                            required property int modelData

                            text: modelData === 60 ? "1 h" : modelData + " min"
                            onClicked: root.begin(modelData * 60000, "")
                        }
                    }
                    // the last ones, where they say more than the buttons above
                    Repeater {
                        model: root.tab === "timer" ? root.recent.filter(r => r.text !== "" || ![1, 3, 5, 10, 15, 30, 60].includes(r.length / 60000)) : []

                        Chip {
                            required property var modelData

                            width: Math.min(implicitWidth, 190)
                            text: root.clock(modelData.length) + (modelData.text !== "" ? " " + modelData.text : "")
                            onClicked: root.begin(modelData.length, modelData.text)
                        }
                    }
                }
                RowLayout {
                    visible: root.tab === "alarm"
                    Layout.fillWidth: true
                    Layout.margins: 12
                    Layout.topMargin: 6
                    spacing: 6

                    Repeater {
                        model: root.tab === "alarm" ? [1, 2, 3, 4, 5, 6, 7] : []

                        Chip {
                            required property int modelData

                            Layout.fillWidth: true
                            Layout.preferredWidth: 1
                            adds: true
                            leftPadding: 2
                            rightPadding: 2
                            highlighted: root.days.includes(String(modelData))
                            text: root.dayName(modelData)
                            onClicked: root.pickDay(String(modelData))
                        }
                    }
                }

                // ---- those that are there
                ListView {
                    id: list

                    visible: root.items.length > 0
                    Layout.fillWidth: true
                    Layout.leftMargin: 6
                    Layout.rightMargin: 6
                    Layout.preferredHeight: Math.min(contentHeight, 58 * 6)
                    clip: true
                    boundsBehavior: Flickable.StopAtBounds
                    model: root.items
                    onActiveFocusChanged: if (!activeFocus) root.marked = ""
                    Keys.onPressed: event => {
                        const i = root.current, key = event.key
                        if (!i || event.modifiers & (Qt.ControlModifier | Qt.AltModifier))
                            return
                        event.accepted = true
                        if (key === Qt.Key_Up)
                            root.mark(root.at - 1)
                        else if (key === Qt.Key_Down)
                            root.mark(root.at + 1)
                        else if (key === Qt.Key_Home)
                            root.mark(0)
                        else if (key === Qt.Key_End)
                            root.mark(root.items.length - 1)
                        else if (key === Qt.Key_Tab || key === Qt.Key_Backtab)
                            root.mark(-1)
                        else if (key === Qt.Key_Space || (key === Qt.Key_Return || key === Qt.Key_Enter) && (i.rang > 0 || root.tab === "timer")) {
                            if (!event.isAutoRepeat)
                                root.press(i)
                        } else if (key === Qt.Key_Return || key === Qt.Key_Enter)
                            root.edit(i)
                        else if (key === Qt.Key_Delete)
                            root.remove(i)
                        else if (key === Qt.Key_Plus || key === Qt.Key_1 && root.tab === "timer")
                            root.tab === "timer" ? root.ask({ do: "more", id: i.id, ms: 60000 }) : root.later(i, 10)
                        else if (key === Qt.Key_5 && root.tab === "timer")
                            root.ask({ do: "more", id: i.id, ms: 300000 })
                        else if (event.text !== "" && event.text >= " ") {
                            field.forceActiveFocus()
                            field.insert(field.length, event.text)
                        } else
                            event.accepted = false
                    }

                    delegate: Rectangle {
                        id: row

                        required property var modelData
                        readonly property bool alarm: modelData.time !== undefined
                        readonly property bool rings: modelData.rang > 0
                        readonly property bool on: rings || (alarm ? modelData.on : modelData.end > 0)
                        readonly property bool here: root.marked === modelData.id

                        width: list.width
                        height: 58
                        radius: 8
                        color: here ? root.colors.selected : "transparent"

                        HoverHandler { id: over }

                        // how much of it is left
                        Rectangle {
                            visible: !row.alarm && !row.rings
                            anchors { left: parent.left; bottom: parent.bottom; leftMargin: 10; bottomMargin: 3 }
                            width: (parent.width - 20) * Math.min(1, root.rest(row.modelData) / row.modelData.length)
                            height: 2
                            radius: 1
                            color: row.on ? root.colors.accent : root.colors.textTertiary
                        }
                        RowLayout {
                            anchors { fill: parent; leftMargin: 10; rightMargin: 8 }
                            spacing: 6

                            ColumnLayout {
                                Layout.fillWidth: true
                                spacing: 0

                                Label {
                                    text: row.alarm ? root.hourOf(row.modelData.time) : root.clock(root.rest(row.modelData))
                                    color: row.rings ? root.colors.accent : row.on ? root.colors.text : root.colors.textTertiary
                                    font.pixelSize: 19
                                    font.weight: 600
                                }
                                Label {
                                    Layout.fillWidth: true
                                    elide: Text.ElideRight
                                    textFormat: Text.PlainText
                                    color: root.colors.textTertiary
                                    font.pixelSize: 12
                                    text: (row.modelData.text !== "" ? row.modelData.text + "   " : "")
                                        + (row.alarm ? root.dayNames(row.modelData.days) + (row.on && !row.rings ? "   " + root.away(row.modelData.due - root.now) : "")
                                        : row.rings ? root.t("Time is up") : row.on ? root.t("until") + " " + root.hour(row.modelData.end) : root.t("Paused"))
                                }
                            }
                            Small { visible: row.rings; focusPolicy: Qt.NoFocus; highlighted: true; text: root.t("Stop"); onClicked: root.press(row.modelData) }
                            Small { visible: row.rings && row.alarm; focusPolicy: Qt.NoFocus; text: "+10 min"; onClicked: root.later(row.modelData, 10) }
                            Small { visible: !row.alarm; focusPolicy: Qt.NoFocus; text: "+1 min"; onClicked: root.ask({ do: "more", id: row.modelData.id, ms: 60000 }) }
                            Small { visible: !row.alarm && !row.rings; focusPolicy: Qt.NoFocus; text: root.t(row.on ? "Pause" : "Go on"); onClicked: root.press(row.modelData) }
                            Small { visible: row.alarm && !row.rings; focusPolicy: Qt.NoFocus; text: root.t("Change"); opacity: over.hovered || row.here ? 1 : 0; onClicked: root.edit(row.modelData) }
                            Switch {
                                visible: row.alarm && !row.rings
                                focusPolicy: Qt.NoFocus
                                checked: row.modelData.on === true
                                Accessible.name: root.t("Alarm") + " " + row.modelData.time
                                onToggled: root.press(row.modelData)
                            }
                            Small { focusPolicy: Qt.NoFocus; text: "\u2715"; Accessible.name: root.t("Remove"); opacity: over.hovered || row.here ? 1 : 0.35; onClicked: root.remove(row.modelData) }
                        }
                    }
                }

                // ---- the stopwatch
                Item {
                    id: face

                    visible: root.tab === "watch"
                    Layout.fillWidth: true
                    implicitHeight: 76
                    Keys.onPressed: event => {
                        const key = event.key
                        if (event.isAutoRepeat)
                            return
                        event.accepted = true
                        if (event.modifiers & Qt.ControlModifier && key === Qt.Key_C)
                            root.copyLaps()
                        else if (event.modifiers & (Qt.ControlModifier | Qt.AltModifier))
                            event.accepted = false
                        else if (key === Qt.Key_Space || key === Qt.Key_Return || key === Qt.Key_Enter)
                            root.watch(root.began > 0 ? "stop" : "start")
                        else if (key === Qt.Key_L && root.began > 0 && root.laps.length < 500)
                            root.watch("lap")
                        else if ((key === Qt.Key_R || key === Qt.Key_Delete) && root.elapsed > 0)
                            root.watch("reset")
                        else
                            event.accepted = false
                    }

                    Label {
                        anchors.centerIn: parent
                        width: Math.ceil(big.advanceWidth) + 2
                        text: root.exact(root.elapsed)
                        color: root.began > 0 ? root.colors.text : root.colors.textSecondary
                        font: big.font
                    }
                    TextMetrics {
                        id: big

                        font.family: root.theme.popup.font.family
                        font.pixelSize: 38
                        font.weight: 600
                        text: root.exact(root.elapsed).replace(/\d/g, "0")
                    }
                }
                RowLayout {
                    visible: root.tab === "watch"
                    Layout.alignment: Qt.AlignHCenter
                    Layout.bottomMargin: 12
                    spacing: 6

                    Small { focusPolicy: Qt.NoFocus; highlighted: root.began === 0; text: root.t(root.began > 0 ? "Stop" : root.sum > 0 ? "Go on" : "Start"); onClicked: root.watch(root.began > 0 ? "stop" : "start") }
                    Small { focusPolicy: Qt.NoFocus; enabled: root.began > 0 && root.laps.length < 500; text: root.t("Lap"); onClicked: root.watch("lap") }
                    Small { focusPolicy: Qt.NoFocus; enabled: root.elapsed > 0; text: root.t("Reset"); onClicked: root.watch("reset") }
                    Small { focusPolicy: Qt.NoFocus; visible: root.laps.length > 0; text: root.t("Copy"); onClicked: root.copyLaps() }
                }
                ListView {
                    id: rounds

                    visible: root.tab === "watch" && root.laps.length > 0
                    Layout.fillWidth: true
                    Layout.leftMargin: 16
                    Layout.rightMargin: 16
                    Layout.preferredHeight: Math.min(contentHeight, 26 * 8)
                    clip: true
                    boundsBehavior: Flickable.StopAtBounds
                    // the newest first
                    model: root.laps.length
                    delegate: RowLayout {
                        id: round

                        required property int index
                        readonly property int n: root.laps.length - 1 - index

                        width: rounds.width
                        height: 26

                        Label { Layout.fillWidth: true; text: root.t("Lap") + " " + (round.n + 1); color: root.colors.textTertiary; font.pixelSize: 12 }
                        Label { Layout.preferredWidth: 90; horizontalAlignment: Text.AlignRight; text: root.exact((root.laps[round.n] ?? 0) - (root.laps[round.n - 1] ?? 0)); color: root.colors.text }
                        Label { Layout.preferredWidth: 100; horizontalAlignment: Text.AlignRight; text: root.exact(root.laps[round.n] ?? 0); color: root.colors.textTertiary }
                    }
                }

                Rectangle { Layout.fillWidth: true; Layout.topMargin: 6; implicitHeight: 1; color: root.colors.divider }
                Label {
                    Layout.fillWidth: true
                    Layout.margins: 10
                    Layout.leftMargin: 14
                    elide: Text.ElideRight
                    color: root.colors.textTertiary
                    font.pixelSize: 11
                    text: root.tab === "watch" ? root.t("Space start and stop   L lap   R reset   Ctrl+C copy")
                        : list.activeFocus ? root.t(root.current?.rang > 0 ? "Enter stop   + later   Del remove" : root.tab === "alarm" ? "Space on and off   Enter change   Del remove   Ctrl+Z undo" : "Space pause   1 or 5 minutes more   Del remove   Ctrl+Z undo")
                        : root.tab === "alarm" ? root.t("It rings only while the PC is on and awake") : root.t("Down to the list   Ctrl+Tab stopwatch")
                }
            }
        }
    }
}
