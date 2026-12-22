// winomarchy: Windows' Night Light. Click: popup with the switch and the strength, right-click: on / off, scroll while
// it is on: strength. OmarchyHelper does the work (NightLight.cs) and keeps night-light.json up to date, also when
// Windows' own settings or its schedule change something. Without that file a click opens Windows' settings.
pragma ComponentBehavior: Bound

import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import QtQuick.Shapes
import Yasb
import Yasb.Bar
import Yasb.Common

Item {
    id: root

    required property BarBase bar
    // winomarchy's words in the language chosen (Lang.cs); empty: English
    readonly property var words: {
        try {
            const path = Environment.value("LOCALAPPDATA") + "\\OmarchyHelper\\words.json"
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
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\OmarchyHelper\\"

    property bool known: false
    property bool on: false
    property int strength: 48
    // what was just asked for here shows at once; until then the file may still have the old state
    property double askedAt: 0
    property string waiting: ""

    function read(): void {
        if (Date.now() - askedAt < 1500)
            return
        const path = folder + "night-light.json"
        let state = null
        try {
            state = JSON.parse(FileStore.exists(path) ? FileStore.read(path) : "{}")
        } catch (e) {
            return          // half written: next time
        }
        known = state.on !== undefined
        if (known) {
            on = state.on
            strength = state.strength
        }
    }

    function ask(what: string): void {
        askedAt = Date.now()
        waiting = what
        if (!pace.running) {
            send()
            pace.start()
        }
    }

    function send(): void {
        if (waiting === "")
            return
        setter.command = [folder + "OmarchyHelper.exe", "--night-light", waiting]
        waiting = ""
        setter.run()
    }

    function setOn(value: bool): void {
        on = value
        ask(value ? "on" : "off")
    }

    function setStrength(value: int): void {
        strength = Math.max(0, Math.min(100, value))
        on = true
        ask(String(strength))
    }

    function place(): void {
        popup.place(root, bar.edge, theme.popup.gap, "center")
    }

    function togglePopup(): void {
        if (!known) {
            Qt.openUrlExternally("ms-settings:nightlight")
            return
        }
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

    // a slider that is dragged: one change at a time, the last one always
    Timer {
        id: pace

        interval: 250
        onTriggered: {
            if (root.waiting !== "") {
                root.send()
                start()
            }
        }
    }

    Timer {
        interval: popup.visible ? 500 : 2000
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

    // A full crescent, drawn: the font's one is not in the middle of its box. A circle of radius r, cut by one of 0.8 r whose
    // centre is 0.55 r to the upper right; its tips are at (-0.139, -0.990) and (0.990, 0.139), so it fills the box evenly.
    Shape {
        id: icon

        readonly property real size: root.theme.bar.iconFont.pixelSize
        readonly property real r: size * 0.43
        readonly property real c: size / 2

        anchors.verticalCenter: parent.verticalCenter
        implicitWidth: size
        implicitHeight: size
        width: size
        height: size
        preferredRendererType: Shape.CurveRenderer

        ShapePath {
            strokeWidth: -1
            fillColor: root.on ? root.colors.accent : root.colors.textTertiary
            startX: icon.c - 0.139 * icon.r
            startY: icon.c - 0.990 * icon.r
            PathArc { x: icon.c + 0.990 * icon.r; y: icon.c + 0.139 * icon.r; radiusX: icon.r; radiusY: icon.r; useLargeArc: true; direction: PathArc.Counterclockwise }
            PathArc { x: icon.c - 0.139 * icon.r; y: icon.c - 0.990 * icon.r; radiusX: icon.r * 0.8; radiusY: icon.r * 0.8; useLargeArc: true; direction: PathArc.Clockwise }
        }
    }

    MouseArea {
        id: area

        property int turned: 0

        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        acceptedButtons: Qt.LeftButton | Qt.RightButton
        onClicked: mouse => {
            if (mouse.button === Qt.LeftButton)
                root.togglePopup()
            else if (root.known)
                root.setOn(!root.on)
        }
        onWheel: wheel => {
            if (!root.on)
                return
            turned += wheel.angleDelta.y
            const steps = Math.trunc(turned / 120)
            turned -= steps * 120
            if (steps !== 0)
                root.setStrength(root.strength + steps * 5)
        }
    }

    ToolTip {
        id: tip

        popupType: Popup.Window
        visible: area.containsMouse && !popup.visible
        delay: 400
        text: !root.known ? root.t("Night light: open Windows' settings") : root.on ? root.t("Night light ") + root.strength + "%" : root.t("Night light off")
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }

    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "Night light"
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
                        text: root.t("Night light")
                        color: root.colors.text
                        font.pixelSize: 16
                        font.weight: 600
                    }
                    Switch {
                        checked: root.on
                        Accessible.name: "Night light"
                        onToggled: {
                            root.setOn(checked)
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
                    Layout.leftMargin: 16
                    Layout.rightMargin: 16
                    Layout.topMargin: 10
                    Layout.bottomMargin: 10
                    spacing: 10

                    Label {
                        text: root.t("Strength")
                        color: root.colors.textSecondary
                    }
                    Slider {
                        id: slider

                        Layout.fillWidth: true
                        from: 0
                        to: 100
                        value: root.strength
                        opacity: root.on ? 1 : 0.5
                        Accessible.name: "Strength of the night light"
                        onMoved: root.setStrength(Math.round(value))
                    }
                    Label {
                        Layout.preferredWidth: 36
                        horizontalAlignment: Text.AlignRight
                        text: root.strength + "%"
                        color: root.on ? root.colors.text : root.colors.textTertiary
                    }
                }

                Rectangle {
                    Layout.fillWidth: true
                    Layout.leftMargin: 1
                    Layout.rightMargin: 1
                    Layout.bottomMargin: 1
                    implicitHeight: 36
                    color: link.containsMouse ? root.colors.control : root.colors.backgroundSecondary

                    Label {
                        anchors { left: parent.left; leftMargin: 15; verticalCenter: parent.verticalCenter }
                        text: root.t("Schedule and more in Windows' settings")
                        font.pixelSize: 12
                        color: link.containsMouse ? root.colors.text : root.colors.textSecondary
                    }
                    MouseArea {
                        id: link

                        anchors.fill: parent
                        hoverEnabled: true
                        cursorShape: Qt.PointingHandCursor
                        onClicked: {
                            Qt.openUrlExternally("ms-settings:nightlight")
                            popup.close()
                        }
                    }
                }
            }
        }
    }
}
