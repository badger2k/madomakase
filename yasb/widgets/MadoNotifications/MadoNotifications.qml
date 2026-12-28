// madomakase: notifications. The bell opens the list; right-click: silent on / off. With Settings > Notifications on
// "madomakase", new ones also show as popups below the bar of the main monitor, in place of Windows' own (Notices.cs).
// YASB's notification service tells when something changes, nothing here asks for it. What a notification says stays in
// Windows' own notification centre; nothing is written to a file.
// In "Just features and bar" Windows shows its own, and this has only those of madomakase ("mine": an answer of the AI, a task, a file that
// came): the helper keeps them in own-notices.json (OwnNotices.cs), and "news" in notifications.json tells when there is another one.
// MadomakaseHelper.exe --notifications popup (Win+N) opens and closes the list. In it the arrows choose, Enter opens, Del clears.
pragma ComponentBehavior: Bound

import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import Yasb
import Yasb.Bar
import Yasb.Common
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
    readonly property bool mainMonitor: Qt.application.screens.length > 0 && Qt.application.screens[0].name === Screen.name

    // notifications.json: own, silent, busy, showing (Windows has a popup up, which is hidden), sound, seconds, blocked
    property var settings: ({ own: false, silent: false, busy: false, seconds: 6, blocked: [] })
    property string seen: ""
    property var known: null            // ids that were there before; null: not looked yet
    property double rang: 0             // when the sound was played last
    readonly property bool mine: settings.mine === true
    // Windows' notifications are not even read where they are not shown
    readonly property var center: windows.item
    property var own: []
    readonly property var all: mine ? own : center ? center.notifications : []
    readonly property var items: all.filter(n => !settings.blocked.includes(n.appId))
    readonly property var rows: {
        const groups = new Map()
        for (const n of items) {
            const key = n.appId + "|" + n.appName
            if (!groups.has(key))
                groups.set(key, [{ head: true, appId: n.appId, appName: n.appName ? (mine ? root.t(n.appName) : n.appName) : root.t("Unknown app"), icon: n.icon }])
            groups.get(key).push({ head: false, item: n })
        }
        return [].concat(...groups.values())
    }

    // the one chosen with the keyboard; 0: none
    property real chosen: 0
    readonly property var order: rows.filter(r => !r.head).map(r => r.item.id)
    onOrderChanged: if (chosen !== 0 && !order.includes(chosen)) chosen = order.length > 0 ? order[0] : 0

    function step(by: int): void {
        if (order.length === 0)
            return
        const at = order.indexOf(chosen)
        chosen = order[at < 0 ? 0 : Math.max(0, Math.min(order.length - 1, at + by))]
        list.positionViewAtIndex(rows.findIndex(r => !r.head && r.item.id === chosen), ListView.Contain)
    }

    function look(): void {
        const path = folder + "notifications.json"
        const text = FileStore.exists(path) ? FileStore.read(path) : ""
        if (text === "" || text === seen)
            return
        try {
            const news = settings.news
            settings = JSON.parse(text)
            seen = text
            if (mine && settings.news !== news)
                read()
        } catch (e) {
            // half written: next time
        }
    }

    // ours, from the helper
    function read(): void {
        const path = folder + "own-notices.json"
        try {
            own = FileStore.exists(path) ? JSON.parse(FileStore.read(path)).items : []
        } catch (e) {
            return
        }
        Qt.callLater(changed)
    }

    function dismiss(number: real): void {
        if (!mine) {
            center.dismiss(number)
            return
        }
        own = own.filter(n => n.id !== number)
        tell(["drop", String(number)])
    }
    function clear(appId: string): void {
        if (mine) {
            own = appId === "" ? [] : own.filter(n => n.appId !== appId)
            tell(appId === "" ? ["clear"] : ["clear", appId])
        } else if (appId === "")
            center.clearAll()
        else
            center.clearApp(appId)
    }

    function tell(words: var): void {
        teller.command = [helper, "--notifications"].concat(words)
        teller.run()
    }

    function age(time: real): string {
        const minutes = Math.max(0, Math.floor((Date.now() - time) / 60000))
        return minutes < 1 ? t("now") : minutes < 60 ? minutes + " min" : minutes < 1440 ? Math.floor(minutes / 60) + " h" : new Date(time).toLocaleDateString(Qt.locale(), Locale.ShortFormat)
    }

    // new ones become popups; ones that are gone take theirs with them
    function changed(): void {
        if (!mine)
            look()
        const list = all
        const before = known
        known = new Set(list.map(n => n.id))
        for (let i = toasts.count - 1; i >= 0; --i)
            if (!known.has(toasts.get(i).number))
                toasts.remove(i)
        // YASB reads an app's icon only when it is first needed, and gives it a new address then
        for (let i = 0; i < toasts.count; ++i) {
            const n = list.find(n => n.id === toasts.get(i).number)
            toasts.setProperty(i, "picture", n.logo || n.icon || "")
        }
        if (before === null || !mainMonitor || !settings.own && !mine)
            return
        const fresh = list.filter(n => !before.has(n.id) && !settings.blocked.includes(n.appId) && n.shown !== true).slice(0, 4).reverse()
        if (mine) {
            // what sends it has its own sound
            if (!settings.silent && !settings.busy)
                fresh.forEach(pop)
            return
        }
        if (settings.silent || settings.busy) {
            // does Windows let it pass all the same, as an alarm? Over a film only one that stays
            if (fresh.length > 0) {
                waiting = waiting.concat(fresh.map(n => n.id))
                pass.interval = settings.busy ? 9000 : 1200
                pass.restart()
            }
            return
        }
        // one sound for several that come together; the alarms of Windows' clock ring by themselves
        if (fresh.some(n => !String(n.appId).startsWith("Microsoft.WindowsAlarms_")) && settings.sound !== false && Date.now() - rang > 3000) {
            rang = Date.now()
            ringer.run()
        }
        fresh.forEach(pop)
    }

    function pop(n: var): void {
        toasts.insert(0, { number: n.id, app: mine ? t(n.appName) : n.appName, title: n.title, body: n.body, picture: n.logo || n.icon || "" })
        if (toasts.count > 4)
            toasts.remove(4)
    }

    // came while it is silent, or while a film has all of the screen
    property var waiting: []
    Timer {
        id: pass

        onTriggered: {
            root.look()
            const ids = root.waiting
            root.waiting = []
            if (root.settings.showing === true)
                root.all.filter(n => ids.includes(n.id)).slice(0, 4).reverse().forEach(root.pop)
        }
    }

    // a click: what a click on Windows' own popup does. An alarm rings until its notification is gone
    function answer(number: real): void {
        if (mine) {
            own = own.filter(n => n.id !== number)
            tell(["open", String(number)])
            return
        }
        center.activate(number)
        ending.number = number
        ending.restart()
    }
    Timer {
        id: ending

        property real number: 0

        interval: 500
        onTriggered: if (!root.mine && root.center.notifications.some(n => n.id === number)) root.center.dismiss(number)
    }

    function drop(number: real): void {
        for (let i = 0; i < toasts.count; ++i)
            if (toasts.get(i).number === number) {
                toasts.remove(i)
                return
            }
    }

    function toggle(): void {
        if (popup.visible) {
            popup.close()
            return
        }
        look()
        toasts.clear()
        if (!mine)
            center.refresh()
        chosen = 0
        list.positionViewAtBeginning()
        place()
        popup.open()
        Qt.callLater(() => surface.forceActiveFocus())
    }

    // with the keyboard: the newest one is chosen at once
    function press(): void {
        toggle()
        if (popup.visible)
            step(0)
    }

    function place(): void {
        popup.place(root, bar.edge, theme.popup.gap, "center")
    }

    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: root.t("Notifications")
    Accessible.onPressAction: toggle()

    Component.onCompleted: {
        look()
        windows.active = !mine
    }
    Component.onDestruction: popup.hide()

    Loader {
        id: windows

        active: false
        sourceComponent: NotificationCenter { onNotificationsChanged: root.changed() }
    }
    // the helper cannot call the bar: a look at a small file. The popups are on the main monitor, the others only have a dot
    Timer {
        interval: root.mainMonitor ? 2000 : 6000
        repeat: true
        running: root.mine && !popup.visible
        onTriggered: root.look()
    }
    ListModel { id: toasts; dynamicRoles: true }
    Process { id: teller }
    Process { id: ringer; command: [root.helper, "--notifications", "sound"] }

    Timer {
        interval: 300
        repeat: true
        running: popup.visible
        onTriggered: root.look()
    }
    // the keys "MadomakaseHelper.exe --notifications popup" presses (Launcher.cs), with and without Win still held
    Hotkey {
        keys: "ctrl+shift+f15"
        screen: "active"
        onActivated: root.press()
    }
    Hotkey {
        keys: "win+ctrl+shift+f15"
        screen: "active"
        onActivated: root.press()
    }

    // the silent switch changed with a right-click
    Timer { id: soon; interval: 400; onTriggered: root.look() }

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
        glyph: root.settings.silent ? "\uF1F6" : "\uF0F3"
        color: area.containsMouse || popup.visible ? root.colors.accent : root.settings.silent ? root.colors.textTertiary : root.colors.text

        Rectangle {
            x: parent.width - 3
            y: 1
            width: 5
            height: 5
            radius: 2.5
            visible: root.items.length > 0
            color: root.colors.accent
        }
    }

    MouseArea {
        id: area

        anchors.fill: parent
        hoverEnabled: true
        acceptedButtons: Qt.LeftButton | Qt.RightButton
        cursorShape: Qt.PointingHandCursor
        onClicked: mouse => {
            if (mouse.button === Qt.LeftButton) {
                root.toggle()
                return
            }
            root.tell(["silent", root.settings.silent ? "off" : "on"])
            soon.restart()
        }
    }

    ToolTip {
        popupType: Popup.Window
        visible: area.containsMouse && !popup.visible
        delay: 400
        text: root.t("Notifications") + ": " + root.items.length + (root.settings.silent ? ", " + root.t("silent") : "")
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

    // ---------------------------------------------------------------- the popups. They never take the keyboard
    Window {
        readonly property int gap: 12

        transientParent: null
        flags: Qt.Tool | Qt.FramelessWindowHint | Qt.WindowStaysOnTopHint | Qt.NoDropShadowWindowHint | Qt.WindowDoesNotAcceptFocus
        color: "transparent"
        visible: toasts.count > 0
        width: 340
        height: Math.max(1, column.implicitHeight)
        x: root.Screen.virtualX + root.Screen.width - width - gap
        y: root.bar.edge === "bottom" ? root.Screen.virtualY + root.Screen.height - root.bar.height - gap - height : root.Screen.virtualY + root.bar.height + gap

        Column {
            id: column

            width: parent.width
            spacing: 8

            Repeater {
                model: toasts

                delegate: Rectangle {
                    id: toast

                    required property var model

                    width: column.width
                    height: lines.implicitHeight + 24
                    color: root.theme.popup.background
                    border.width: 1
                    border.color: toastArea.containsMouse ? root.colors.accent : root.theme.popup.border
                    radius: root.theme.popup.radius

                    // Windows still has its own up, for a moment longer than ours, or until somebody answers it: an alarm, a call or a reminder
                    property bool held: false
                    property bool stays: false
                    readonly property double since: Date.now()

                    // it waits while the mouse is on it
                    Timer {
                        interval: toast.held ? 1000 : root.settings.seconds * 1000
                        repeat: true
                        running: !toastArea.containsMouse
                        onTriggered: {
                            root.look()
                            if (root.settings.showing === true) {
                                toast.held = true
                                toast.stays = Date.now() - toast.since > Math.max(10, root.settings.seconds + 5) * 1000
                            } else
                                root.drop(toast.model.number)
                        }
                    }

                    MouseArea {
                        id: toastArea

                        anchors.fill: parent
                        hoverEnabled: true
                        acceptedButtons: Qt.LeftButton | Qt.RightButton
                        cursorShape: Qt.PointingHandCursor
                        // left: what a click on Windows' own popup does; right: away with it
                        onClicked: mouse => {
                            const number = toast.model.number
                            if (mouse.button === Qt.LeftButton)
                                root.answer(number)
                            else
                                root.dismiss(number)
                            root.drop(number)
                        }
                    }

                    Image {
                        id: picture

                        x: 12
                        y: 12
                        width: visible ? 32 : 0
                        height: 32
                        visible: status === Image.Ready
                        source: toast.model.picture
                        sourceSize: Qt.size(64, 64)
                        fillMode: Image.PreserveAspectFit
                    }

                    Column {
                        id: lines

                        anchors { left: picture.right; right: parent.right; top: parent.top; leftMargin: 12; rightMargin: 12; topMargin: 12 }
                        spacing: 2

                        Label { width: parent.width; visible: text !== ""; text: toast.model.app; textFormat: Text.PlainText; elide: Text.ElideRight; color: root.colors.textTertiary; font.family: root.theme.popup.font.family; font.pixelSize: 11 }
                        Label { width: parent.width; visible: text !== ""; text: toast.model.title; textFormat: Text.PlainText; elide: Text.ElideRight; color: root.colors.text; font.family: root.theme.popup.font.family; font.pixelSize: 13; font.weight: 600 }
                        Label { width: parent.width; visible: text !== ""; text: toast.model.body; textFormat: Text.PlainText; wrapMode: Text.Wrap; maximumLineCount: 3; elide: Text.ElideRight; color: root.colors.textSecondary; font.family: root.theme.popup.font.family; font.pixelSize: 12 }
                        Label { width: parent.width; topPadding: 4; visible: toast.stays; text: root.t("Click: open") + "   " + root.t("Right-click: put away"); color: root.colors.textTertiary; font.family: root.theme.popup.font.family; font.pixelSize: 11 }
                    }
                }
            }
        }
    }

    // ---------------------------------------------------------------- the list
    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "Mado Notifications"
        width: 380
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

            Keys.onPressed: event => {
                if (event.key === Qt.Key_Down)
                    root.step(1)
                else if (event.key === Qt.Key_Up)
                    root.step(-1)
                else if ((event.key === Qt.Key_Return || event.key === Qt.Key_Enter) && root.chosen !== 0) {
                    root.answer(root.chosen)
                    popup.close()
                } else if (event.key === Qt.Key_Delete && root.chosen !== 0) {
                    const gone = root.chosen, at = root.order.indexOf(gone)
                    root.chosen = root.order[at + 1] ?? root.order[at - 1] ?? 0
                    root.dismiss(gone)
                } else
                    return
                event.accepted = true
            }

            ColumnLayout {
                id: content

                width: parent.width
                spacing: 0

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    spacing: 14

                    Label { Layout.fillWidth: true; text: root.t("Notifications"); color: root.colors.text; font.pixelSize: 14; font.weight: 600 }
                    Act {
                        text: root.settings.silent ? root.t("Silent: on") : root.t("Silent: off")
                        onPressed: root.tell(["silent", root.settings.silent ? "off" : "on"])
                    }
                    Act { visible: root.items.length > 0; text: root.t("Clear all"); onPressed: root.clear("") }
                }

                Label {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.topMargin: 0
                    visible: root.items.length === 0
                    text: root.mine || root.center?.allowed !== false ? root.t("Nothing new") : root.t("Windows does not let apps read notifications: Settings > Privacy > Notifications")
                    wrapMode: Text.Wrap
                    color: root.colors.textTertiary
                }

                ListView {
                    id: list

                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 10
                    Layout.preferredHeight: Math.min(480, contentHeight)
                    visible: root.items.length > 0
                    clip: true
                    boundsBehavior: Flickable.StopAtBounds
                    model: root.rows

                    delegate: Item {
                        id: row

                        required property var modelData

                        width: ListView.view.width
                        height: modelData.head ? 32 : card.height + 6

                        RowLayout {
                            anchors.fill: parent
                            visible: row.modelData.head
                            spacing: 12

                            Image {
                                Layout.preferredWidth: 16
                                Layout.preferredHeight: 16
                                visible: source.toString() !== ""
                                source: row.modelData.icon ?? ""
                                sourceSize: Qt.size(32, 32)
                            }
                            Label { Layout.fillWidth: true; text: row.modelData.appName ?? ""; textFormat: Text.PlainText; elide: Text.ElideRight; color: root.colors.textSecondary; font.pixelSize: 12 }
                            Act { visible: !root.mine && (row.modelData.appId ?? "") !== ""; text: root.t("Block"); font.pixelSize: 11; onPressed: root.tell(["block", row.modelData.appId]) }
                            Act { text: root.t("Clear"); font.pixelSize: 11; onPressed: root.clear(row.modelData.appId) }
                        }

                        Rectangle {
                            id: card

                            readonly property var item: row.modelData.item ?? ({})

                            width: parent.width
                            height: texts.implicitHeight + 16
                            visible: !row.modelData.head
                            radius: 8
                            color: cardArea.containsMouse || card.item.id === root.chosen ? root.colors.selected : root.colors.card

                            MouseArea {
                                id: cardArea

                                anchors.fill: parent
                                hoverEnabled: true
                                acceptedButtons: Qt.LeftButton | Qt.RightButton
                                cursorShape: Qt.PointingHandCursor
                                onClicked: mouse => {
                                    if (mouse.button === Qt.RightButton) {
                                        root.dismiss(card.item.id)
                                        return
                                    }
                                    root.answer(card.item.id)
                                    popup.close()
                                }
                            }

                            Column {
                                id: texts

                                anchors { left: parent.left; right: parent.right; top: parent.top; margins: 8 }
                                spacing: 2

                                RowLayout {
                                    width: parent.width

                                    Label { Layout.fillWidth: true; text: card.item.title ?? ""; textFormat: Text.PlainText; elide: Text.ElideRight; color: root.colors.text; font.weight: 600 }
                                    Label { text: card.item.time ? root.age(card.item.time) : ""; color: root.colors.textTertiary; font.pixelSize: 11 }
                                }
                                Label { width: parent.width; visible: text !== ""; text: card.item.body ?? ""; textFormat: Text.PlainText; wrapMode: Text.Wrap; maximumLineCount: 4; elide: Text.ElideRight; color: root.colors.textSecondary; font.pixelSize: 12 }
                            }
                        }
                    }
                }

                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 12
                    visible: root.chosen !== 0
                    text: root.t("Enter: open") + "   " + root.t("Del: clear")
                    color: root.colors.textTertiary
                    font.pixelSize: 11
                }
            }
        }
    }
}
