// winomarchy: ask an AI. Click: a field for the question and a button per service switched on in Settings > AI; Enter asks
// the default one. Right-click: the default service without a question. Middle-click: Settings > AI.
// OmarchyHelper opens them (AiLaunch.cs, Ai.cs): web pages with the question in them, apps, command line tools.
pragma ComponentBehavior: Bound

import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import Yasb
import Yasb.Bar
import Yasb.Common

Item {
    id: root

    required property BarBase bar
    readonly property var theme: bar.theme
    readonly property var colors: theme.colors
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\OmarchyHelper\\"
    readonly property string helper: folder + "OmarchyHelper.exe"

    property var state: ({ "default": "", providers: [] })
    readonly property var standard: state.providers.find(p => p.id === state["default"]) ?? null

    function look(): void {
        try {
            const path = folder + "ai.json"
            const text = FileStore.exists(path) ? FileStore.read(path) : ""
            if (text === "")
                return
            const s = JSON.parse(text)
            if (JSON.stringify(s) !== JSON.stringify(state))
                state = s
        } catch (e) {
            // half written: next time
        }
    }

    function ask(words: var): void {
        const p = words[0] === "state" ? stater : opener
        p.command = [helper, "--ai"].concat(words)
        p.run()
    }

    // the question to a service, or none
    function send(id: string): void {
        const q = field.text.trim()
        ask(q === "" ? ["open", id] : ["open", id, q])
        field.text = ""
        popup.close()
    }

    function place(): void {
        popup.place(root, bar.edge, theme.popup.gap, "center")
    }

    function show(): void {
        if (popup.visible)
            return
        ask(["state"])
        look()
        place()
        popup.open()
        Qt.callLater(() => field.forceActiveFocus())
    }

    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: "AI"
    Accessible.onPressAction: show()

    Component.onCompleted: ask(["state"])
    Component.onDestruction: popup.hide()

    Timer {
        interval: popup.visible ? 400 : 4000
        repeat: true
        running: true
        triggeredOnStart: true
        onTriggered: root.look()
    }

    Process { id: stater }
    Process { id: opener }
    Process { id: settings; command: [root.folder + "OmarchySettings.exe", "--page", "ai"] }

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

    Label {
        id: icon

        anchors.verticalCenter: parent.verticalCenter
        text: "\uDB81\uDE74"
        font.family: root.theme.bar.iconFont.family
        font.pixelSize: root.theme.bar.iconFont.pixelSize
        color: area.containsMouse || popup.visible ? root.colors.accent : root.colors.text
    }

    MouseArea {
        id: area

        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        acceptedButtons: Qt.LeftButton | Qt.RightButton | Qt.MiddleButton
        onClicked: mouse => {
            if (mouse.button === Qt.RightButton) {
                if (root.standard)
                    root.ask(["open", root.standard.id])
            } else if (mouse.button === Qt.MiddleButton) {
                settings.start()
            } else if (popup.visible) {
                popup.close()
            } else {
                root.show()
            }
        }
    }

    ToolTip {
        popupType: Popup.Window
        visible: area.containsMouse && !popup.visible
        delay: 400
        text: root.standard ? "Ask " + root.standard.name + "; right-click: open it" : "AI: Settings > AI"
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }

    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "AI"
        width: 440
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

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 8

                    Label {
                        Layout.fillWidth: true
                        text: "Ask"
                        color: root.colors.text
                        font.pixelSize: 16
                        font.weight: 600
                    }
                    Label {
                        text: root.standard ? "Enter: " + root.standard.name : ""
                        color: root.colors.textTertiary
                        font.pixelSize: 12
                    }
                }

                ScrollView {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.preferredHeight: Math.min(150, Math.max(64, field.implicitHeight))

                    TextArea {
                        id: field

                        wrapMode: TextEdit.Wrap
                        placeholderText: "Ask anything. Shift+Enter: new line"
                        color: root.colors.text
                        placeholderTextColor: root.colors.textTertiary
                        selectByMouse: true
                        font.pixelSize: 13
                        background: Rectangle {
                            radius: 4
                            color: root.colors.control
                            border.width: 1
                            border.color: field.activeFocus ? root.colors.accent : root.colors.divider
                        }
                        Keys.onPressed: event => {
                            if ((event.key === Qt.Key_Return || event.key === Qt.Key_Enter) && !(event.modifiers & Qt.ShiftModifier)) {
                                if (root.standard)
                                    root.send(root.standard.id)
                                event.accepted = true
                            }
                        }
                    }
                }

                Flow {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.topMargin: 10
                    spacing: 6

                    Repeater {
                        model: root.state.providers

                        delegate: Button {
                            required property var modelData

                            text: modelData.name
                            highlighted: modelData.id === root.state["default"]
                            ToolTip.visible: hovered
                            ToolTip.delay: 600
                            ToolTip.text: modelData.kind === "cli" ? "Opens in a terminal" : modelData.kind === "app" ? "The app; the question goes to the clipboard"
                                : modelData.fills ? "Opens the page with the question" : "Opens the page; the question goes to the clipboard"
                            onClicked: root.send(modelData.id)
                        }
                    }
                }

                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 10
                    visible: root.state.providers.length === 0
                    text: "No service is switched on. Settings > AI"
                    color: root.colors.textTertiary
                    wrapMode: Text.Wrap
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
                        text: "Paste the clipboard"
                        color: pasteArea.containsMouse ? root.colors.text : root.colors.textSecondary
                        font.pixelSize: 12
                        MouseArea { id: pasteArea; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: { field.paste(); field.forceActiveFocus() } }
                    }
                    Label {
                        anchors { right: parent.right; rightMargin: 14; verticalCenter: parent.verticalCenter }
                        text: "Settings"
                        color: setArea.containsMouse ? root.colors.text : root.colors.textSecondary
                        font.pixelSize: 12
                        MouseArea { id: setArea; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: { settings.start(); popup.close() } }
                    }
                }
            }
        }
    }
}
