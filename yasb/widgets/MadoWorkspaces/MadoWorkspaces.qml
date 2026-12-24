// madomakase: this monitor's workspaces 1-10, on YASB's GlazeWM service.
//
// GlazeWM knows one list of workspaces; MadomakaseHelper gives every monitor a block of ten (1-10, 11-20, ...), labelled
// 1-10 here. YASB's own GlazeWM widget lists only the open ones; this one always shows 1-5, and 6-10 once used.
// Focused: filled in the accent colour. Shown on an unfocused monitor: accent line. With windows: boxed. Without
// tiling (Win+Shift+T): dotted line. Click to go there, scroll through the open ones. GlazeWM's binding mode
// (resize) shows as a badge; click it to leave the mode.
import QtQuick
import QtQuick.Controls
import Yasb
import Yasb.Bar

Item {
    id: root

    readonly property int perMonitor: 10
    readonly property int alwaysShown: 5

    required property BarBase bar
    readonly property var colors: bar.theme.colors
    // names of the workspaces without tiling, from MadomakaseHelper
    property string floating: ""

    readonly property var entries: {
        const open = {}
        let shown = ""
        for (const w of list.workspaces) {
            open[w.name] = w
            if (w.displayed)
                shown = w.name
        }
        const first = Number(shown)
        const base = first > 0 ? Math.floor((first - 1) / perMonitor) * perMonitor : 0
        const result = []
        for (let n = 1; n <= perMonitor; n++) {
            const name = String(base + n)
            if (n <= alwaysShown || open[name])
                result.push({ name: name, label: String(n), workspace: open[name] ?? null })
        }
        return result
    }

    // to the next or previous open workspace of this monitor. YASB's own switchWorkspace takes the monitor with the focus.
    property int turned: 0

    function turn(delta: int): void {
        turned += delta
        const steps = Math.trunc(turned / 120)
        turned -= steps * 120
        const open = entries.filter(e => e.workspace)
        const at = open.findIndex(e => e.workspace.displayed)
        if (steps === 0 || at < 0 || open.length < 2)
            return
        const to = ((at - Math.sign(steps)) % open.length + open.length) % open.length
        list.activateWorkspace(open[to].name)
    }

    function go(entry: var): void {
        if (entry.workspace) {
            list.activateWorkspace(entry.name)
            return
        }
        // not open yet: MadomakaseHelper opens it on the monitor under the mouse, which is this bar's
        opener.command = [Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\MadomakaseHelper.exe", "--workspace", entry.label]
        opener.run()
    }

    implicitWidth: row.implicitWidth
    implicitHeight: row.implicitHeight
    visible: list.connected

    GlazewmWorkspaceList {
        id: list

        screenName: root.bar.screenName
    }

    GlazewmBindingModes {
        id: modes
    }

    Process {
        id: opener
    }

    Timer {
        interval: 2000
        repeat: true
        running: root.visible
        triggeredOnStart: true
        onTriggered: {
            const path = Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\bar-state.json"
            const text = FileStore.exists(path) ? FileStore.read(path) : ""
            if (text !== root.floating)
                root.floating = text
        }
    }

    WheelHandler {
        onWheel: event => root.turn(event.angleDelta.y)
    }

    Row {
        id: row

        anchors.verticalCenter: parent.verticalCenter
        spacing: 2

        Repeater {
            model: root.entries

            delegate: Rectangle {
                id: button

                required property var modelData
                readonly property var workspace: modelData.workspace
                readonly property bool focused: workspace !== null && workspace.focused
                readonly property bool displayed: workspace !== null && workspace.displayed
                readonly property bool occupied: workspace !== null && workspace.windowCount > 0
                readonly property bool untiled: root.floating.includes(`"${modelData.name}"`)

                width: Math.max(22, label.implicitWidth + 12)
                height: root.height - 8
                color: focused ? root.colors.accent : occupied ? root.colors.controlBorder : "transparent"

                Label {
                    id: label

                    anchors.centerIn: parent
                    text: button.modelData.label
                    color: button.focused ? root.colors.textOnAccent
                        : button.occupied || button.displayed || area.containsMouse ? root.colors.text : root.colors.textTertiary
                }

                // shown on this monitor while another one has the focus
                Rectangle {
                    visible: button.displayed && !button.focused
                    anchors { left: parent.left; right: parent.right; bottom: parent.bottom }
                    height: 2
                    color: root.colors.accent
                }

                Row {
                    visible: button.untiled
                    anchors { horizontalCenter: parent.horizontalCenter; bottom: parent.bottom; bottomMargin: 3 }
                    spacing: 2

                    Repeater {
                        model: 3
                        Rectangle { width: 2; height: 1; color: label.color }
                    }
                }

                MouseArea {
                    id: area

                    anchors.fill: parent
                    hoverEnabled: true
                    cursorShape: Qt.PointingHandCursor
                    onClicked: root.go(button.modelData)
                }
            }
        }

        Rectangle {
            visible: modes.active
            width: visible ? mode.implicitWidth + 12 : 0
            height: root.height - 8
            color: root.colors.accent

            Label {
                id: mode

                anchors.centerIn: parent
                text: modes.displayName
                color: root.colors.textOnAccent
            }

            MouseArea {
                anchors.fill: parent
                cursorShape: Qt.PointingHandCursor
                onClicked: modes.disableBindingMode()
            }
        }
    }
}
