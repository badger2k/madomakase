// madomakase: network tools. Click: this PC's addresses, a target, and ping, traceroute, DNS, whois, ports, a network scan
// (devices and their open ports), a subnet calculator, a speed test, connections, the public address, Wi-Fi, adapters, flushing the DNS cache; the output appears as it
// comes and can be copied. MadomakaseHelper does the work (NetTools.cs). Enter in the target field pings it.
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

    property var info: ({ adapter: "", type: "", local: "", gateway: "", dns: "" })
    property var run: ({ tool: "", target: "", state: "", text: "" })
    readonly property bool busy: run.state === "running"

    readonly property var tools: [
        { id: "ping", name: "Ping", target: true }, { id: "trace", name: "Traceroute", target: true }, { id: "dns", name: "DNS", target: true },
        { id: "whois", name: "Whois", target: true }, { id: "ports", name: "Ports", target: true }, { id: "devices", name: root.t("Network scan"), target: false },
        { id: "speed", name: root.t("Speed test"), target: false }, { id: "connections", name: root.t("Connections"), target: false }, { id: "public", name: root.t("Public IP"), target: false },
        { id: "wifi", name: root.t("Wi-Fi"), target: false }, { id: "adapters", name: root.t("Adapters"), target: false }, { id: "flushdns", name: root.t("Flush DNS"), target: false }, { id: "calc", name: root.t("Subnet calculator"), target: false, uses: true }
    ]

    function load(name: string, fallback: var): var {
        try {
            const text = FileStore.exists(folder + name) ? FileStore.read(folder + name) : ""
            return text === "" ? fallback : JSON.parse(text)
        } catch (e) {
            return fallback         // half written: next time
        }
    }

    function look(): void {
        const i = load("nettools-info.json", info)
        if (JSON.stringify(i) !== JSON.stringify(info))
            info = i
        const r = load("nettools.json", run)
        if (r.at !== run.at || r.state !== run.state)
            run = r
    }

    function start(tool: var): void {
        const t = target.text.trim()
        if (tool.target && t === "") {
            target.forceActiveFocus()
            return
        }
        // the calculator takes what is in the field, or this PC's network when it is empty
        worker.command = [helper, "--nettools", "run", tool.id].concat(tool.target || (tool.uses && t !== "") ? [t] : [])
        worker.run()
        run = { tool: tool.id, target: t, state: "running", text: "", at: "" }
    }

    function place(): void {
        popup.place(root, bar.edge, theme.popup.gap, "center")
    }

    function show(): void {
        if (popup.visible)
            return
        asker.run()
        look()
        place()
        popup.open()
        Qt.callLater(() => target.forceActiveFocus())
    }

    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: "Network tools"
    Accessible.onPressAction: show()

    Component.onDestruction: popup.hide()

    Process { id: worker }
    Process { id: stopper; command: [root.helper, "--nettools", "stop"] }
    Process { id: asker; command: [root.helper, "--nettools", "info"] }

    Timer {
        interval: 250
        repeat: true
        running: popup.visible || root.busy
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

    MadoIcon {
        id: icon

        bar: root.bar
        anchors.verticalCenter: parent.verticalCenter
        glyph: "\uDB80\uDF17"
        color: root.busy || area.containsMouse || popup.visible ? root.colors.accent : root.colors.text
    }

    MouseArea {
        id: area

        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        onClicked: popup.visible ? popup.close() : root.show()
    }

    ToolTip {
        popupType: Popup.Window
        visible: area.containsMouse && !popup.visible
        delay: 400
        text: root.busy ? root.t("Network tools") + ": " + root.run.tool + root.t(" is running") : root.t("Network tools")
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }

    component Fact: RowLayout {
        id: fact

        property string name
        property string value

        Layout.fillWidth: true
        visible: value !== ""
        spacing: 10

        Label { text: fact.name; textFormat: Text.PlainText; color: root.colors.textTertiary; font.pixelSize: 12; Layout.preferredWidth: 70 }
        Label { text: fact.value; color: root.colors.text; font.pixelSize: 12; Layout.fillWidth: true; elide: Text.ElideRight; textFormat: Text.PlainText }
    }

    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "Network tools"
        width: 620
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
                spacing: 0

                ColumnLayout {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 8
                    spacing: 3

                    Label {
                        text: root.t("Network tools")
                        color: root.colors.text
                        font.pixelSize: 14
                        font.weight: 600
                        Layout.bottomMargin: 4
                    }
                    Fact { name: root.t("Adapter"); value: root.info.adapter + (root.info.type && root.info.type !== root.info.adapter ? " (" + root.info.type + ")" : "") }
                    Fact { name: root.t("Address"); value: root.info.local }
                    Fact { name: root.t("Gateway"); value: root.info.gateway }
                    Fact { name: "DNS"; value: root.info.dns }
                }

                RowLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    spacing: 8

                    MadoField {
                        id: target

                        theme: root.theme
                        Layout.fillWidth: true
                        placeholderText: root.t("Host name or address, e.g. 1.1.1.1 or example.com")
                        text: "1.1.1.1"
                        onAccepted: root.start(root.tools[0])
                    }
                    MadoButton {
                        Layout.fillHeight: true
                        theme: root.theme
                        text: root.busy ? root.t("Stop") : root.t("Clear")
                        enabled: root.busy || root.run.text !== ""
                        onClicked: {
                            if (root.busy)
                                stopper.run()
                            else
                                root.run = { tool: "", target: "", state: "", text: "", at: root.run.at }
                        }
                    }
                }

                Flow {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.topMargin: 8
                    Layout.bottomMargin: 8
                    spacing: 6

                    Repeater {
                        model: root.tools

                        delegate: MadoButton {
                            required property var modelData

                            theme: root.theme
                            text: root.t(modelData.name)
                            highlighted: root.run.tool === modelData.id && root.busy
                            onClicked: root.start(modelData)
                        }
                    }
                }

                ScrollView {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.preferredHeight: 280
                    visible: root.run.tool !== "" || root.run.text !== ""

                    TextArea {
                        ContextMenu.menu: null          // as in MadoField
                        id: output

                        readOnly: true
                        verticalAlignment: TextEdit.AlignTop
                        selectByMouse: true
                        wrapMode: TextEdit.NoWrap
                        text: root.run.text
                        color: root.colors.text
                        font.family: root.theme.popup.font.family
                        font.pixelSize: 12
                        padding: 12
                        background: Rectangle { radius: 10; color: root.colors.card; border.width: 1; border.color: root.colors.controlBorder }
                        // follow the end while it runs
                        onTextChanged: if (root.busy) Qt.callLater(() => { output.cursorPosition = output.length })
                    }
                }

                Rectangle {
                    Layout.fillWidth: true
                    Layout.topMargin: 10
                    Layout.leftMargin: 1
                    Layout.rightMargin: 1
                    Layout.bottomMargin: 1
                    implicitHeight: 34
                    color: root.colors.backgroundSecondary

                    Label {
                        anchors { left: parent.left; leftMargin: 14; verticalCenter: parent.verticalCenter }
                        text: root.busy ? root.t("Running...") : root.run.state === "failed" ? root.t("Did not work") : root.run.state === "stopped" ? root.t("Stopped") : root.run.state === "done" ? root.t("Done") : ""
                        color: root.run.state === "failed" ? root.colors.critical : root.colors.textSecondary
                        font.pixelSize: 12
                    }
                    Label {
                        anchors { right: parent.right; rightMargin: 14; verticalCenter: parent.verticalCenter }
                        visible: root.run.text !== ""
                        text: root.t("Copy the output")
                        color: copyArea.containsMouse ? root.colors.text : root.colors.textSecondary
                        font.pixelSize: 12
                        MouseArea { id: copyArea; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: { output.selectAll(); output.copy(); output.deselect() } }
                    }
                }
            }
        }
    }
}
