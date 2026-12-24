// madomakase: Caffeine, keeps the PC awake. Click: popup with the switch, for how long, and whether the display stays on,
// too; right-click: on / off. MadomakaseHelper does the work (Caffeine.cs) and keeps caffeine.json up to date.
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

    property bool on: false
    property double until: 0        // ms since 1970; 0: until it is switched off
    property bool display: true
    property double now: Date.now()
    // what was just asked for here shows at once; until then the file may still have the old state
    property double askedAt: 0

    readonly property string remaining: {
        if (!on || until === 0)
            return ""
        const minutes = Math.max(1, Math.ceil((until - now) / 60000))
        return minutes < 60 ? minutes + " min" : Math.floor(minutes / 60) + ":" + String(minutes % 60).padStart(2, "0") + " h"
    }

    function read(): void {
        now = Date.now()
        if (now - askedAt < 1500)
            return
        const path = folder + "caffeine.json"
        let state = null
        try {
            state = JSON.parse(FileStore.exists(path) ? FileStore.read(path) : "{}")
        } catch (e) {
            return          // half written: next time
        }
        on = state.on === true && (state.until === 0 || state.until > now)
        until = state.until || 0
        display = state.display !== false
    }

    // minutes: 0 off, -1 until it is switched off
    function set(minutes: int): void {
        askedAt = now = Date.now()
        on = minutes !== 0
        until = minutes > 0 ? askedAt + minutes * 60000 : 0
        setter.command = [folder + "MadomakaseHelper.exe", "--caffeine", minutes === 0 ? "off" : minutes < 0 ? "on" : String(minutes)]
        setter.run()
    }

    function setDisplay(value: bool): void {
        askedAt = Date.now()
        display = value
        setter.command = [folder + "MadomakaseHelper.exe", "--caffeine", value ? "display" : "no-display"]
        setter.run()
    }

    function place(): void {
        popup.place(root, bar.edge, theme.popup.gap, "center")
    }

    function togglePopup(): void {
        if (popup.visible) {
            popup.close()
            return
        }
        read()
        place()
        popup.open()
    }

    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: tip.text
    Accessible.onPressAction: togglePopup()

    Component.onDestruction: popup.hide()

    Process {
        id: setter
    }

    Timer {
        interval: popup.visible ? 1000 : 5000
        repeat: true
        running: true
        triggeredOnStart: true
        onTriggered: root.read()
    }

    Connections {
        target: root.Window.window
        function onVisibleChanged() {
            if (!root.Window.window?.visible)
                popup.hide()
        }
    }

    MadoIcon {
        id: icon

        bar: root.bar
        anchors.verticalCenter: parent.verticalCenter
        glyph: root.on ? "\u{f0176}" : "\u{f06ca}"
        color: root.on ? root.colors.accent : root.colors.textTertiary
    }

    MouseArea {
        id: area

        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        acceptedButtons: Qt.LeftButton | Qt.RightButton
        onClicked: mouse => {
            if (mouse.button === Qt.LeftButton)
                root.togglePopup()
            else
                root.set(root.on ? 0 : -1)
        }
    }

    ToolTip {
        id: tip

        popupType: Popup.Window
        visible: area.containsMouse && !popup.visible
        delay: 400
        text: !root.on ? root.t("Caffeine off") : root.remaining === "" ? root.t("The PC stays awake") : root.t("The PC stays awake: ") + root.remaining
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }

    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "Caffeine"
        width: 300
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
                    Layout.leftMargin: 16
                    Layout.rightMargin: 12
                    Layout.topMargin: 10
                    Layout.bottomMargin: 6

                    Label {
                        Layout.fillWidth: true
                        text: root.t("Caffeine")
                        color: root.colors.text
                        font.pixelSize: 16
                        font.weight: 600
                    }
                    Switch {
                        checked: root.on
                        Accessible.name: "Caffeine"
                        onToggled: {
                            root.set(checked ? -1 : 0)
                            checked = Qt.binding(() => root.on)
                        }
                    }
                }

                Rectangle {
                    Layout.fillWidth: true
                    implicitHeight: 1
                    color: root.colors.divider
                }

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 12
                    spacing: 6

                    Repeater {
                        model: [{ minutes: 30, name: "30 min" }, { minutes: 60, name: "1 h" }, { minutes: 120, name: "2 h" }, { minutes: 240, name: "4 h" }]

                        Rectangle {
                            id: time

                            required property var modelData

                            Layout.fillWidth: true
                            implicitHeight: 30
                            color: timeArea.containsMouse ? root.colors.control : root.colors.backgroundSecondary
                            border.width: 1
                            border.color: root.colors.divider
                            Accessible.role: Accessible.Button
                            Accessible.name: modelData.name

                            Label {
                                anchors.centerIn: parent
                                text: time.modelData.name
                                font.pixelSize: 12
                                color: root.colors.text
                            }
                            MouseArea {
                                id: timeArea

                                anchors.fill: parent
                                hoverEnabled: true
                                cursorShape: Qt.PointingHandCursor
                                onClicked: root.set(time.modelData.minutes)
                            }
                        }
                    }
                }

                RowLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 16
                    Layout.rightMargin: 12
                    Layout.bottomMargin: 6

                    Label {
                        Layout.fillWidth: true
                        text: root.t("Keep the display on, too")
                        color: root.colors.textSecondary
                    }
                    Switch {
                        checked: root.display
                        Accessible.name: "Keep the display on, too"
                        onToggled: {
                            root.setDisplay(checked)
                            checked = Qt.binding(() => root.display)
                        }
                    }
                }

                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 16
                    Layout.rightMargin: 16
                    Layout.bottomMargin: 12
                    wrapMode: Text.WordWrap
                    text: !root.on ? root.t("The PC sleeps as Windows is set") : root.remaining === "" ? root.t("Awake until you switch it off or sign out") : root.t("Awake for another ") + root.remaining
                    font.pixelSize: 12
                    color: root.on ? root.colors.accent : root.colors.textTertiary
                }
            }
        }
    }
}
