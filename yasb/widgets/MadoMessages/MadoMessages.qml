// madomakase: new messages from WhatsApp, Signal and Telegram, and your contacts there. Click: the list. Enter or a click on a message
// opens its chat, right-click puts it away. Enter on a contact: a line for a text, and Enter again opens the chat with it; the
// program sends it, not this. A number or @name that is not in the list works, too; Ctrl+S saves it with a name.
// MadomakaseHelper.exe --messages popup (a shortcut in Settings > Keybindings) opens and closes the popup.
//
// The messages are what the programs tell Windows for its notifications. YASB's notification service says when something changes,
// nothing here asks for it, and nothing of them is written to a file. MadomakaseHelper keeps the contacts and opens the chats
// (Messages.cs).
pragma ComponentBehavior: Bound

import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import Yasb
import Yasb.Bar
import Yasb.Common
import "../MadoField"
import "../MadoIcon"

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
    readonly property string helper: folder + "MadomakaseHelper.exe"
    readonly property var titles: ({ whatsapp: "WhatsApp", signal: "Signal", telegram: "Telegram" })

    property var app: ({ apps: [], quiet: {}, nobody: false, contacts: [] })      // messages.json
    property var blocked: []                                                       // apps the user blocked in the notifications
    property real now: Date.now()
    readonly property string typed: field.text.trim()

    // the notifications of the three, one row for each chat, the newest first
    readonly property var chats: {
        const all = new Map()
        const list = center.notifications.filter(n => appOf(n.appId) !== "" && !blocked.includes(n.appId)).sort((a, b) => b.time - a.time)
        for (const n of list) {
            const key = n.appId + "|" + n.title
            if (!all.has(key))
                all.set(key, { message: true, app: appOf(n.appId), name: n.title, body: n.body, time: n.time, ids: [] })
            all.get(key).ids.push(n.id)
        }
        return [...all.values()]
    }
    readonly property var rows: {
        const words = typed.toLowerCase().split(/\s+/).filter(w => w !== "")
        const digits = typed.replace(/[^0-9]/g, "")
        const found = text => words.every(w => text.toLowerCase().includes(w))
        const hits = app.contacts.filter(c => found(c.name + " " + c.to + " " + titles[c.app]) || (digits.length > 3 && c.to.includes(digits)))
            .map(c => ({ message: false, app: c.app, to: c.to, name: c.name, saved: true }))
        const direct = app.apps.map(a => ({ message: false, app: a, to: address(a, typed), name: "", saved: false }))
            .filter(d => d.to !== "" && !app.contacts.some(c => c.app === d.app && c.to === d.to))
        return chats.filter(c => found(c.name + " " + titles[c.app])).concat(/^[+0@]/.test(typed) ? direct.concat(hits) : hits.concat(direct))
    }
    readonly property var current: rows[list.currentIndex] ?? null
    property var writing: null                // the contact a text is for
    property var saving: null                 // the one that gets a name

    // why there may be nothing to see
    readonly property string hint: {
        if (!center.allowed)
            return t("Windows does not let apps read notifications: Settings > Privacy > Notifications")
        if (app.apps.length === 0)
            return t("WhatsApp, Signal and Telegram are not installed. Settings > Software and Tools has them.")
        if (app.nobody)
            return t("Notifications are switched off, so no new messages show here: Settings > Notifications")
        const off = app.apps.filter(a => app.quiet[a] === "windows").map(a => titles[a])
        const lines = off.length > 0 ? [t("Notifications are off in Windows for:") + " " + off.join(", ")] : []
        if (app.quiet.telegram === "app")
            lines.push(t("For new messages from Telegram, switch on in it: Settings > Notifications > Use Windows notifications"))
        return lines.join("\n")
    }

    // whose notification: the name Windows has for the program, for one without an installer its file
    function appOf(id: string): string {
        return /whatsapp/i.test(id) ? "whatsapp" : /^org\.whispersystems\.signal-desktop/i.test(id) || /[\\\/]Signal\.exe$/i.test(id) ? "signal"
            : /(^|[.\\\/])(telegram|unigram)/i.test(id) ? "telegram" : ""
    }

    // as Messengers.cs takes it; "" for what is none
    function address(app: string, text: string): string {
        if (app === "telegram" && /^@[A-Za-z][A-Za-z0-9_]{3,31}$/.test(text))
            return text
        if (!/^(\+|00)[0-9 ()\/.\-]{6,30}$/.test(text))
            return ""
        const all = text.replace("(0)", "").replace(/[^0-9]/g, "")
        const digits = text.startsWith("+") ? all : all.slice(2)
        return /^[1-9][0-9]{6,14}$/.test(digits) ? "+" + digits : ""
    }

    function age(time: real): string {
        const minutes = Math.max(0, Math.floor((now - time) / 60000))
        return minutes < 1 ? t("now") : minutes < 60 ? minutes + " min" : minutes < 1440 ? Math.floor(minutes / 60) + " h" : new Date(time).toLocaleDateString(Qt.locale(), Locale.ShortFormat)
    }

    function read(name: string): var {
        try {
            return FileStore.exists(folder + name) ? JSON.parse(FileStore.read(folder + name)) : null
        } catch (e) {
            return null                       // half written: next time
        }
    }

    function look(): void {
        const a = read("messages.json")
        if (a && JSON.stringify(a) !== JSON.stringify(app))
            app = a
    }

    function lookBlocked(): void {
        const list = read("notifications.json")?.blocked
        if (list && JSON.stringify(list) !== JSON.stringify(blocked))
            blocked = list
    }

    // in a file: names, numbers and texts are nothing for a command line
    function ask(process: var, what: var): void {
        if (FileStore.write(folder + "messages-ask.json", JSON.stringify(what)))
            process.run()
    }

    function open(row: var): void {
        if (!row)
            return
        if (row.message) {
            center.activate(row.ids[0])
            row.ids.slice(1).forEach(id => center.dismiss(id))
            popup.close()
        } else if (row.app === "signal") {
            send(row, "")                     // its links take no text
        } else {
            writing = row
            saving = null
            words_.text = ""
            words_.forceActiveFocus()
        }
    }

    // opens the chat; the text waits in it
    function send(row: var, text: string): void {
        ask(opener, { do: "open", app: row.app, to: row.to, text: text })
        popup.close()
    }

    function away(row: var): void {
        for (const id of row.ids)
            center.dismiss(id)
    }

    function name(row: var): void {
        if (!row || row.message)
            return
        writing = null
        saving = row
        label.text = row.name
        label.forceActiveFocus()
        label.selectAll()
    }

    function save(): void {
        if (label.text.trim() !== "")
            ask(changer, { do: "save", app: saving.app, to: saving.to, name: label.text.trim() })
        field.text = ""
        back()
    }

    function back(): void {
        writing = null
        saving = null
        field.forceActiveFocus()
    }

    function show(): void {
        if (popup.visible)
            return
        stater.run()
        look()
        lookBlocked()
        center.refresh()
        now = Date.now()
        writing = null
        saving = null
        field.text = ""
        list.currentIndex = 0
        place()
        popup.open()
        Qt.callLater(() => field.forceActiveFocus())
    }

    function toggle(): void {
        if (popup.visible)
            popup.close()
        else
            show()
    }

    function place(): void {
        popup.place(root, bar.edge, theme.popup.gap, "center")
    }

    onTypedChanged: list.currentIndex = 0

    // The mouse follows the focus into a popup that opens. An entry is marked only once the mouse is moved there, or Enter would open the one
    // it happens to lie on
    property var rested: null
    function moved(area: Item, mouse: var): bool {
        const at = area.mapToGlobal(mouse.x, mouse.y), was = rested
        rested = at
        return was !== null && (Math.abs(at.x - was.x) > 1 || Math.abs(at.y - was.y) > 1)
    }

    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: root.t("Messages")
    Accessible.onPressAction: show()

    Component.onCompleted: lookBlocked()
    Component.onDestruction: popup.hide()

    NotificationCenter {
        id: center

        onNotificationsChanged: {
            root.now = Date.now()
            root.lookBlocked()
        }
    }
    Process { id: stater; command: [root.helper, "--messages", "state"] }
    Process { id: opener; command: [root.helper, "--messages", "do"] }
    Process { id: changer; command: [root.helper, "--messages", "do"] }
    Process { id: health; command: [root.folder + "MadomakaseSettings.exe", "--page", "health"] }

    Timer {
        interval: 300
        repeat: true
        running: popup.visible
        onTriggered: root.look()
    }

    // the keys "MadomakaseHelper.exe --messages popup" presses (Messages.cs), with and without Win still held
    Hotkey {
        keys: "ctrl+shift+f16"
        screen: "active"
        onActivated: root.toggle()
    }
    Hotkey {
        keys: "win+ctrl+shift+f16"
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
        glyph: "\uDB80\uDF69"
        color: area.containsMouse || popup.visible ? root.colors.accent : root.colors.text

        // the bubble reaches into the corner: the edge keeps the dot apart from it
        Rectangle {
            x: parent.width - 6
            y: -1
            width: 8
            height: 8
            radius: 4
            border.width: 1.5
            border.color: root.theme.bar.background
            visible: root.chats.length > 0
            color: root.colors.accent
        }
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
        // who, not what: somebody may be looking. A hint reads < as markup, and a name in it could fetch a picture from the internet
        text: root.t("Messages") + (root.chats.length === 0 ? "" : ": " + root.chats.slice(0, 5).map(c => c.name).join(", ").replace(/</g, "\u2039"))
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }

    component Action: Label {
        id: action

        signal pressed

        color: actionArea.containsMouse ? root.colors.text : root.colors.textSecondary
        font.pixelSize: 12
        Accessible.role: Accessible.Button
        Accessible.name: text
        Accessible.onPressAction: pressed()

        MouseArea {
            id: actionArea
            anchors.fill: parent
            anchors.margins: -5
            hoverEnabled: true
            cursorShape: Qt.PointingHandCursor
            onClicked: action.pressed()
        }
    }

    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "Mado Messages"
        width: 460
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

            Shortcut { sequence: "Ctrl+S"; enabled: popup.visible && !root.saving; onActivated: root.name(root.writing ?? root.current) }

            ColumnLayout {
                id: content

                width: parent.width
                spacing: 0

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 8
                    spacing: 14

                    Label { Layout.fillWidth: true; text: root.t("Messages"); color: root.colors.text; font.pixelSize: 14; font.weight: 600 }
                    Label {
                        visible: root.current !== null && !root.current.message && !root.writing && !root.saving
                        text: root.t("Enter: write") + "   " + root.t("Ctrl+S: save")
                        color: root.colors.textTertiary
                        font.pixelSize: 12
                    }
                    Action { visible: root.chats.length > 0; text: root.t("Clear all"); onPressed: root.chats.forEach(c => root.away(c)) }
                }

                MadoField {
                    id: field

                    theme: root.theme
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    placeholderText: root.t("Name, number with +49 or the like, @name")
                    Keys.onPressed: event => {
                        if (event.key === Qt.Key_Return || event.key === Qt.Key_Enter)
                            root.open(root.current)
                        else if (event.key === Qt.Key_Down)
                            list.incrementCurrentIndex()
                        else if (event.key === Qt.Key_Up)
                            list.decrementCurrentIndex()
                        else
                            return
                        event.accepted = true
                    }
                }

                // a text for a contact, or a name for a number
                ColumnLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 10
                    visible: root.writing !== null || root.saving !== null
                    spacing: 6

                    Label {
                        readonly property var who: root.writing ?? root.saving

                        Layout.fillWidth: true
                        text: who ? (root.writing ? root.t("To:") + " " + (who.name || who.to) : who.to) + "   " + root.titles[who.app] : ""
                        textFormat: Text.PlainText
                        elide: Text.ElideRight
                        color: root.colors.textSecondary
                        font.pixelSize: 12
                    }
                    MadoField {
                        id: words_

                        // a link has room for 2000 signs, and some need nine of them
                        readonly property bool fits: root.length(text) < 1900

                        theme: root.theme
                        Layout.fillWidth: true
                        visible: root.writing !== null
                        placeholderText: root.t("Your text; Enter opens the chat with it")
                        onAccepted: {
                            if (fits)
                                root.send(root.writing, text)
                        }
                        Keys.onShortcutOverride: event => event.accepted = event.key === Qt.Key_Escape         // else the popup closes
                        Keys.onEscapePressed: root.back()
                    }
                    Label {
                        Layout.fillWidth: true
                        visible: root.writing !== null
                        text: words_.fits ? root.t("You send it there. Without a text, only the chat opens.") : root.t("Too long for a link: write it in the program.")
                        color: words_.fits ? root.colors.textTertiary : root.colors.critical
                        wrapMode: Text.Wrap
                        font.pixelSize: 11
                    }
                    MadoField {
                        id: label

                        theme: root.theme
                        Layout.fillWidth: true
                        visible: root.saving !== null
                        maximumLength: 80
                        placeholderText: root.t("Name; Enter saves")
                        onAccepted: root.save()
                        Keys.onShortcutOverride: event => event.accepted = event.key === Qt.Key_Escape         // else the popup closes
                        Keys.onEscapePressed: root.back()
                    }
                }

                ListView {
                    id: list

                    // clear of the popup's border, which the rows would cover
                    Layout.fillWidth: true
                    Layout.leftMargin: 6
                    Layout.rightMargin: 6
                    Layout.topMargin: 10
                    Layout.bottomMargin: 8
                    Layout.preferredHeight: Math.min(440, contentHeight)
                    visible: count > 0
                    clip: true
                    boundsBehavior: Flickable.StopAtBounds
                    model: root.rows
                    ScrollBar.vertical: ScrollBar { policy: list.contentHeight > 440 ? ScrollBar.AlwaysOn : ScrollBar.AlwaysOff }

                    delegate: Rectangle {
                        id: row

                        required property var modelData
                        required property int index
                        readonly property bool chosen: ListView.isCurrentItem

                        width: ListView.view.width
                        height: Math.max(40, lines.implicitHeight + 14)
                        radius: 6
                        color: chosen ? root.colors.selected : "transparent"

                        MouseArea {
                            id: spot
                            anchors.fill: parent
                            hoverEnabled: true
                            acceptedButtons: Qt.LeftButton | Qt.RightButton
                            cursorShape: Qt.PointingHandCursor
                            onPositionChanged: mouse => { if (root.moved(spot, mouse)) list.currentIndex = row.index }
                            onClicked: mouse => {
                                if (mouse.button === Qt.LeftButton)
                                    root.open(row.modelData)
                                else if (row.modelData.message)
                                    root.away(row.modelData)
                            }
                        }

                        RowLayout {
                            id: lines

                            anchors { left: parent.left; right: parent.right; verticalCenter: parent.verticalCenter; leftMargin: 10; rightMargin: 12 }
                            spacing: 12

                            // something new
                            Rectangle {
                                Layout.alignment: Qt.AlignTop
                                Layout.topMargin: 6
                                implicitWidth: 6
                                implicitHeight: 6
                                radius: 3
                                color: row.modelData.message ? root.colors.accent : "transparent"
                            }
                            ColumnLayout {
                                Layout.fillWidth: true
                                spacing: 1

                                Label {
                                    Layout.fillWidth: true
                                    text: row.modelData.message ? row.modelData.name + (row.modelData.ids.length > 1 ? "  (" + row.modelData.ids.length + ")" : "")
                                        : row.modelData.saved ? row.modelData.name : row.modelData.to
                                    textFormat: Text.PlainText
                                    elide: Text.ElideRight
                                    color: root.colors.text
                                    font.weight: row.modelData.message ? 600 : 400
                                }
                                Label {
                                    Layout.fillWidth: true
                                    visible: text !== ""
                                    text: row.modelData.message ? row.modelData.body : row.modelData.saved ? row.modelData.to : ""
                                    textFormat: Text.PlainText
                                    wrapMode: row.modelData.message ? Text.Wrap : Text.NoWrap
                                    maximumLineCount: row.modelData.message ? 2 : 1
                                    elide: Text.ElideRight
                                    color: row.modelData.message ? root.colors.textSecondary : root.colors.textTertiary
                                    font.pixelSize: row.modelData.message ? 12 : 11
                                }
                            }
                            Action { visible: row.chosen && !row.modelData.message; text: row.modelData.saved ? root.t("Rename") : root.t("Save"); onPressed: root.name(row.modelData) }
                            Action { visible: row.chosen && !row.modelData.message && row.modelData.saved; text: root.t("Remove"); onPressed: root.ask(changer, { do: "remove", app: row.modelData.app, to: row.modelData.to }) }
                            ColumnLayout {
                                Layout.alignment: row.modelData.message ? Qt.AlignTop : Qt.AlignVCenter
                                spacing: 1

                                Label { Layout.alignment: Qt.AlignRight; text: root.titles[row.modelData.app]; color: root.colors.textTertiary; font.pixelSize: 11 }
                                Label { Layout.alignment: Qt.AlignRight; visible: row.modelData.message; text: row.modelData.message ? root.age(row.modelData.time) : ""; color: root.colors.textTertiary; font.pixelSize: 11 }
                            }
                        }
                    }
                }

                Label {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    visible: list.count === 0 && root.app.apps.length > 0
                    text: root.typed !== "" ? root.t("Nothing found") : root.t("Nothing new. Type a number or @name, and Ctrl+S keeps it here.")
                    color: root.colors.textTertiary
                    wrapMode: Text.Wrap
                }

                Label {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.topMargin: list.count === 0 && root.app.apps.length === 0 ? 14 : 4
                    visible: text !== ""
                    text: root.hint
                    textFormat: Text.PlainText
                    color: root.colors.textTertiary
                    font.pixelSize: 12
                    wrapMode: Text.Wrap
                }

                Rectangle {
                    Layout.fillWidth: true
                    Layout.leftMargin: 1
                    Layout.rightMargin: 1
                    Layout.bottomMargin: 1
                    implicitHeight: 34
                    color: root.colors.backgroundSecondary

                    Action {
                        anchors { left: parent.left; leftMargin: 14; verticalCenter: parent.verticalCenter }
                        visible: root.app.apps.length === 0
                        text: root.t("Health")
                        onPressed: { health.run(); popup.close() }
                    }
                    Row {
                        anchors { right: parent.right; rightMargin: 14; verticalCenter: parent.verticalCenter }
                        spacing: 14
                        Repeater {
                            model: root.app.apps
                            delegate: Action {
                                required property string modelData
                                text: root.titles[modelData]
                                onPressed: { root.ask(opener, { do: "open", app: modelData }); popup.close() }
                            }
                        }
                    }
                }
            }
        }
    }

    // how long a text gets in a link
    function length(text: string): int {
        try {
            return encodeURIComponent(text).length
        } catch (e) {
            return 9999
        }
    }
}
