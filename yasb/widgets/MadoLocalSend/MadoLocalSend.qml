// madomakase: LocalSend (localsend.org), to share with the devices in the home network. Click: popup to send files, a folder
// or the clipboard, with the devices nearby and what was received last. Files can be dropped on the icon or the popup.
// Right-click: the app. Middle-click: the folder for received files. During a transfer the icon shows how far it is.
// MadomakaseHelper does the work (LocalSend.cs). Hidden where LocalSend is not installed.
pragma ComponentBehavior: Bound

import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import Yasb
import Yasb.Bar
import Yasb.Common
import "../MadoButton"
import "../MadoIcon"

Item {
    id: root

    required property BarBase bar
    // madomakase's words in the language chosen (Lang.cs); empty: English
    readonly property var words: {
        try {
            const path = Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\words.json"
            return FileStore.exists(path) ? JSON.parse(FileStore.read(path)) : {}
        } catch (e) {
            return {}
        }
    }
    function t(s: string): string {
        const bare = s.trim()
        return words[bare] ? s.replace(bare, () => words[bare]) : s
    }

    readonly property var theme: bar.theme
    readonly property var colors: theme.colors
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\"
    readonly property string helper: folder + "MadomakaseHelper.exe"

    property var app: ({ installed: false, running: false, tool: false, alias: "", received: [] })
    property var nearby: ({ searching: false, devices: [] })
    property var sending: ({})
    readonly property var payload: sending.payload ?? { kind: "none", label: "" }
    readonly property var transfer: sending.transfer ?? null
    readonly property bool busy: transfer !== null && (transfer.state === "waiting" || transfer.state === "sending" || transfer.state === "setup")
    readonly property bool ready: payload.kind === "files" || payload.kind === "clipboard"
    property bool dropping: false

    function load(name: string, fallback: var): var {
        const path = folder + name
        try {
            const text = FileStore.exists(path) ? FileStore.read(path) : ""
            return text === "" ? fallback : JSON.parse(text)
        } catch (e) {
            return fallback         // half written: next time
        }
    }

    // only what changed is set anew, or the lists would be built again all the time
    function look(): void {
        const a = load("localsend.json", app)
        if (JSON.stringify(a) !== JSON.stringify(app))
            app = a
        const s = load("localsend-send.json", sending)
        if (JSON.stringify(s) !== JSON.stringify(sending))
            sending = s
        if (!popup.visible)
            return
        const n = load("localsend-devices.json", nearby)
        if (JSON.stringify(n) !== JSON.stringify(nearby))
            nearby = n
    }

    function ask(process: var, words: var): void {
        process.command = [helper, "--localsend"].concat(words)
        process.run()
    }

    function search(): void {
        if (app.tool)
            ask(scanner, ["scan"])
    }

    function path(url: var): string {
        const text = decodeURIComponent(String(url))
        if (text.startsWith("file:///"))
            return text.substring(8).replace(/\//g, "\\")
        return text.startsWith("file://") ? text.substring(5).replace(/\//g, "\\") : ""
    }

    function take(urls: var): void {
        const paths = Array.from(urls).map(path).filter(p => p !== "")
        if (paths.length > 0 && !busy)
            ask(other, ["payload"].concat(paths))
    }

    function ago(time: string): string {
        const minutes = Math.floor((Date.now() - Date.parse(time)) / 60000)
        return minutes < 1 ? root.t("just now") : minutes < 60 ? minutes + root.t(" min ago") : minutes < 1440 ? Math.floor(minutes / 60) + " h ago" : Math.floor(minutes / 1440) + " d ago"
    }

    function place(): void {
        popup.place(root, bar.edge, theme.popup.gap, "center")
    }

    function show(withClipboard: bool): void {
        if (popup.visible)
            return
        // files chosen before stay until they are sent; otherwise what is in the clipboard now
        if (withClipboard && !busy && (payload.kind !== "files" || transfer?.state === "done"))
            ask(other, ["clipboard"])
        ask(stater, ["state"])          // the helper looks only now and then whether the app runs
        look()
        place()
        popup.open()
        search()
    }

    implicitWidth: app.installed ? row.implicitWidth : 0
    implicitHeight: row.implicitHeight
    visible: app.installed
    Accessible.role: Accessible.Button
    Accessible.name: "LocalSend"
    Accessible.onPressAction: show(true)

    Component.onDestruction: popup.hide()

    // a screenshot to share (Shot.cs): it is chosen already
    Hotkey {
        keys: "ctrl+shift+f17"
        screen: "active"
        onActivated: root.show(false)
    }
    Hotkey {
        keys: "win+ctrl+shift+f17"
        screen: "active"
        onActivated: root.show(false)
    }

    Process { id: stater }
    Process { id: scanner }
    Process { id: sender }
    Process { id: picker }
    Process { id: other }

    Timer {
        interval: popup.visible || root.busy ? 300 : 5000
        repeat: true
        running: true
        triggeredOnStart: true
        onTriggered: root.look()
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
        id: row

        anchors.verticalCenter: parent.verticalCenter
        spacing: 6

        MadoIcon {
            bar: root.bar
            anchors.verticalCenter: parent.verticalCenter
            glyph: "\uDB81\uDC8A"
            color: root.busy || root.dropping ? root.colors.accent : root.app.running ? root.colors.text : root.colors.textTertiary
        }
        Label {
            anchors.verticalCenter: parent.verticalCenter
            visible: root.transfer?.state === "sending"
            text: (root.transfer?.percent ?? 0) + "%"
            color: root.colors.accent
        }
    }

    MouseArea {
        id: area

        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        acceptedButtons: Qt.LeftButton | Qt.RightButton | Qt.MiddleButton
        onClicked: mouse => {
            if (mouse.button === Qt.RightButton)
                root.ask(other, ["app"])
            else if (mouse.button === Qt.MiddleButton)
                root.ask(other, ["folder"])
            else if (popup.visible)
                popup.close()
            else
                root.show(true)
        }
    }

    DropArea {
        anchors.fill: parent
        onEntered: drag => {
            drag.accepted = drag.hasUrls
            root.dropping = drag.hasUrls
            if (drag.hasUrls)
                root.show(false)
        }
        onExited: root.dropping = false
        onDropped: drop => {
            root.dropping = false
            root.take(drop.urls)
            drop.accept(Qt.CopyAction)
        }
    }

    ToolTip {
        popupType: Popup.Window
        visible: area.containsMouse && !popup.visible
        delay: 400
        // a hint reads < as markup: names of other devices must not
        text: (root.busy ? root.transfer.note : root.app.running ? "LocalSend, " + root.app.alias : root.t("LocalSend is not running: nothing can be received")).replace(/</g, "\u2039")
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }

    // a line of text that does something
    component Act: Label {
        id: act

        signal pressed()

        color: !enabled ? root.colors.textTertiary : actArea.containsMouse ? root.colors.text : root.colors.textSecondary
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

    component Title: Label {
        Layout.leftMargin: 16
        Layout.topMargin: 10
        Layout.bottomMargin: 4
        color: root.colors.textSecondary
        font.pixelSize: 12
    }

    component Line: Rectangle {
        Layout.fillWidth: true
        implicitHeight: 1
        color: root.colors.divider
    }

    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "LocalSend"
        width: 360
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

            DropArea {
                anchors.fill: parent
                onEntered: drag => drag.accepted = drag.hasUrls
                onDropped: drop => {
                    root.take(drop.urls)
                    drop.accept(Qt.CopyAction)
                }
            }

            ColumnLayout {
                id: content

                width: parent.width
                spacing: 0

                // ---- the app
                RowLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 16
                    Layout.rightMargin: 12
                    Layout.topMargin: 10
                    Layout.bottomMargin: 6

                    ColumnLayout {
                        Layout.fillWidth: true
                        spacing: 0

                        Label {
                            text: "LocalSend"
                            color: root.colors.text
                            font.pixelSize: 14
                            font.weight: 600
                        }
                        Label {
                            Layout.fillWidth: true
                            text: root.app.running ? root.t("Receiving as ") + root.app.alias : root.t("Off: nothing can be received")
                            textFormat: Text.PlainText
                            elide: Text.ElideRight
                            color: root.colors.textSecondary
                            font.pixelSize: 12
                        }
                    }
                    Switch {
                        checkable: false
                        checked: root.app.running
                        Accessible.name: "Receive with LocalSend"
                        onClicked: root.ask(other, [root.app.running ? "quit" : "start"])
                    }
                }

                Line {}

                // ---- what to send
                Title { text: root.t("Send") }

                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 16
                    Layout.rightMargin: 16
                    text: root.payload.label !== "" ? root.payload.label : root.t("Choose something, or drop files here")
                    textFormat: Text.PlainText
                    elide: Text.ElideRight
                    color: root.ready ? root.colors.text : root.colors.textTertiary
                }
                RowLayout {
                    Layout.leftMargin: 16
                    Layout.topMargin: 8
                    Layout.bottomMargin: 8
                    spacing: 8
                    enabled: !root.busy

                    MadoButton { theme: root.theme; text: root.t("Files"); onClicked: root.ask(picker, ["pick-files"]) }
                    MadoButton { theme: root.theme; text: root.t("Folder"); onClicked: root.ask(picker, ["pick-folder"]) }
                    MadoButton { theme: root.theme; text: root.t("Clipboard"); onClicked: root.ask(other, ["clipboard"]) }
                }

                // ---- the transfer
                ColumnLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 16
                    Layout.rightMargin: 16
                    Layout.bottomMargin: 8
                    visible: root.transfer !== null
                    spacing: 6

                    RowLayout {
                        Layout.fillWidth: true

                        Label {
                            Layout.fillWidth: true
                            text: (root.transfer?.note ?? "") + (root.transfer?.state === "sending" || root.transfer?.state === "setup" ? "  " + root.transfer.percent + "%" : "")
                            textFormat: Text.PlainText
                            wrapMode: Text.Wrap
                            color: root.transfer?.state === "failed" ? root.colors.critical : root.transfer?.state === "done" ? root.colors.success : root.colors.text
                        }
                        Act {
                            visible: root.transfer?.state !== "setup"
                            text: root.busy ? root.t("Cancel") : root.t("Hide")
                            onPressed: root.ask(other, [root.busy ? "cancel" : "dismiss"])
                        }
                    }
                    Rectangle {
                        Layout.fillWidth: true
                        implicitHeight: 4
                        visible: root.transfer?.state === "sending" || root.transfer?.state === "setup"
                        radius: 2
                        color: root.colors.controlBorder

                        Rectangle {
                            radius: 2
                            width: parent.width * (root.transfer?.percent ?? 0) / 100
                            height: parent.height
                            color: root.colors.accent
                        }
                    }
                }

                // ---- to whom
                ColumnLayout {
                    Layout.fillWidth: true
                    visible: root.app.tool
                    spacing: 0

                    RowLayout {
                        Layout.fillWidth: true
                        Layout.rightMargin: 16

                        Title {
                            Layout.fillWidth: true
                            text: root.nearby.searching ? root.t("To (searching...)") : root.t("To")
                        }
                        Act {
                            text: root.t("Search again")
                            enabled: !root.nearby.searching
                            onPressed: root.search()
                        }
                    }
                    Label {
                        Layout.fillWidth: true
                        Layout.leftMargin: 16
                        Layout.rightMargin: 16
                        Layout.bottomMargin: 8
                        visible: root.nearby.devices.length === 0
                        text: root.nearby.searching ? root.t("Looking for devices in your network") : root.t("No devices found. LocalSend has to be open on them.")
                        wrapMode: Text.Wrap
                        color: root.colors.textTertiary
                        font.pixelSize: 12
                    }
                    Repeater {
                        model: root.nearby.devices

                        delegate: Rectangle {
                            id: device

                            required property var modelData
                            readonly property bool usable: root.ready && !root.busy

                            Layout.fillWidth: true
                            Layout.leftMargin: 6
                            Layout.rightMargin: 6
                            implicitHeight: 36
                            radius: 6
                            color: deviceArea.containsMouse && usable ? root.colors.selected : "transparent"
                            Accessible.role: Accessible.Button
                            Accessible.name: "Send to " + modelData.name

                            RowLayout {
                                anchors.fill: parent
                                anchors.leftMargin: 10
                                anchors.rightMargin: 10
                                spacing: 10

                                Label {
                                    text: "\uDB80\uDD21"
                                    font.family: root.theme.bar.iconFont.family
                                    font.pixelSize: 16
                                    color: device.modelData.here ? root.colors.accent : root.colors.textTertiary
                                }
                                Label {
                                    Layout.fillWidth: true
                                    text: device.modelData.name
                                    textFormat: Text.PlainText
                                    elide: Text.ElideRight
                                    color: device.modelData.here ? root.colors.text : root.colors.textSecondary
                                }
                                Label {
                                    text: deviceArea.containsMouse && device.usable ? root.t("Send") : device.modelData.here ? device.modelData.address : root.t("seen before")
                                    textFormat: Text.PlainText
                                    color: deviceArea.containsMouse && device.usable ? root.colors.accent : root.colors.textTertiary
                                    font.pixelSize: 12
                                }
                            }
                            MouseArea {
                                id: deviceArea

                                anchors.fill: parent
                                hoverEnabled: true
                                cursorShape: device.usable ? Qt.PointingHandCursor : Qt.ArrowCursor
                                onClicked: {
                                    if (device.usable)
                                        root.ask(sender, ["send", device.modelData.address, device.modelData.name])
                                }
                            }
                        }
                    }
                    Item { implicitHeight: 6 }
                }

                // ---- the tool is not there yet
                ColumnLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 16
                    Layout.rightMargin: 16
                    Layout.bottomMargin: 10
                    visible: !root.app.tool
                    spacing: 8

                    Label {
                        Layout.fillWidth: true
                        text: root.t("To send from here, LocalSend's own command line tool is needed (10 MB, from LocalSend's releases on GitHub).")
                        wrapMode: Text.Wrap
                        color: root.colors.textSecondary
                        font.pixelSize: 12
                    }
                    MadoButton {
                        theme: root.theme
                        text: root.t("Get it")
                        enabled: !root.busy
                        onClicked: root.ask(sender, ["setup"])
                    }
                }

                // ---- received
                ColumnLayout {
                    Layout.fillWidth: true
                    visible: root.app.received.length > 0
                    spacing: 0

                    Line {}
                    Title { text: root.t("Received") }

                    Repeater {
                        model: root.app.received

                        delegate: Rectangle {
                            id: item

                            required property var modelData
                            required property int index

                            Layout.fillWidth: true
                            Layout.leftMargin: 6
                            Layout.rightMargin: 6
                            implicitHeight: 40
                            radius: 6
                            color: itemArea.containsMouse ? root.colors.selected : "transparent"
                            opacity: modelData.there ? 1 : 0.5

                            MouseArea {
                                id: itemArea

                                anchors.fill: parent
                                hoverEnabled: true
                                cursorShape: Qt.PointingHandCursor
                                onClicked: root.ask(other, [item.modelData.message ? "copy" : "open", String(item.index)])
                            }
                            RowLayout {
                                anchors.fill: parent
                                anchors.leftMargin: 10
                                anchors.rightMargin: 10
                                spacing: 12

                                ColumnLayout {
                                    Layout.fillWidth: true
                                    spacing: 0

                                    Label {
                                        Layout.fillWidth: true
                                        text: item.modelData.name
                                        textFormat: Text.PlainText
                                        elide: Text.ElideMiddle
                                        color: root.colors.text
                                    }
                                    Label {
                                        Layout.fillWidth: true
                                        text: item.modelData.from + ", " + root.ago(item.modelData.at) + (item.modelData.size ? ", " + item.modelData.size : "")
                                        textFormat: Text.PlainText
                                        elide: Text.ElideRight
                                        color: root.colors.textTertiary
                                        font.pixelSize: 11
                                    }
                                }
                                Act {
                                    visible: item.modelData.there
                                    text: root.t("Copy")
                                    onPressed: root.ask(other, ["copy", String(item.index)])
                                }
                                Act {
                                    visible: item.modelData.there && !item.modelData.message
                                    text: root.t("Folder")
                                    onPressed: root.ask(other, ["show", String(item.index)])
                                }
                            }
                        }
                    }
                    Item { implicitHeight: 6 }
                }

                // ---- the app's own window, the folder
                Rectangle {
                    Layout.fillWidth: true
                    Layout.leftMargin: 1
                    Layout.rightMargin: 1
                    Layout.bottomMargin: 1
                    implicitHeight: 36
                    color: root.colors.backgroundSecondary

                    Act {
                        anchors { left: parent.left; leftMargin: 15; verticalCenter: parent.verticalCenter }
                        text: root.t("Open LocalSend")
                        onPressed: {
                            root.ask(other, ["app"])
                            popup.close()
                        }
                    }
                    Act {
                        anchors { right: parent.right; rightMargin: 15; verticalCenter: parent.verticalCenter }
                        text: root.t("Folder for received files")
                        onPressed: {
                            root.ask(other, ["folder"])
                            popup.close()
                        }
                    }
                }
            }
        }
    }
}
