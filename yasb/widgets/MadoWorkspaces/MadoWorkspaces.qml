// madomakase: this monitor's workspaces 1-10, on YASB's GlazeWM service.
//
// GlazeWM knows one list of workspaces; MadomakaseHelper gives every monitor a block of ten (1-10, 11-20, ...), labelled
// 1-10 here. YASB's own GlazeWM widget lists only the open ones; this one always shows 1-5, and 6-10 once used.
// Focused: filled in the accent colour. Shown on an unfocused monitor: accent line. With windows: boxed. Without
// tiling (Win+Shift+T): dotted line. Click to go there, scroll through the open ones. GlazeWM's binding mode
// (resize) shows as a badge; click it to leave the mode.
// Their shape is a choice in Settings > Bar and stands in the bar's layout (BarConfig.cs). With a see-through bar they are
// see-through as well, but never so much that the focused one could not be found.
import QtQuick
import QtQuick.Controls
import QtQuick.Shapes
import Yasb
import Yasb.Bar

Item {
    id: root

    readonly property int perMonitor: 10
    readonly property int alwaysShown: 5

    required property BarBase bar
    readonly property var colors: bar.theme.colors
    // square, rounded, squircle, circle or pill
    readonly property string shape: bar.workspaceShape ?? "square"
    readonly property real solid: bar.color.a
    readonly property color focusedFill: Qt.alpha(colors.accent, 0.55 + 0.45 * solid)
    readonly property color occupiedFill: Qt.alpha(colors.controlBorder, 0.25 + 0.75 * solid)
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

    function rounding(height: real): real {
        return shape === "square" ? 0 : shape === "rounded" ? Math.round(height * 0.25) : height / 2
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
        spacing: root.shape === "square" ? 2 : 4

        Repeater {
            model: root.entries

            delegate: Item {
                id: button

                required property var modelData
                readonly property var workspace: modelData.workspace
                readonly property bool focused: workspace !== null && workspace.focused
                readonly property bool displayed: workspace !== null && workspace.displayed
                readonly property bool occupied: workspace !== null && workspace.windowCount > 0
                readonly property bool untiled: root.floating.includes(`"${modelData.name}"`)

                readonly property color fill: focused ? root.focusedFill : occupied ? root.occupiedFill : "transparent"
                // shown on this monitor while another one has the focus
                readonly property bool waiting: displayed && !focused

                width: root.shape === "circle" || root.shape === "squircle" ? Math.max(height, label.implicitWidth + 6)
                    : root.shape === "pill" ? Math.max(height + 10, label.implicitWidth + 18) : Math.max(22, label.implicitWidth + 12)
                height: root.height - 8

                Rectangle {
                    anchors.fill: parent
                    visible: root.shape !== "squircle"
                    radius: root.rounding(height)
                    color: button.fill
                    border.width: button.waiting && root.shape !== "square" ? 2 : 0
                    border.color: root.colors.accent
                }

                // between a square and a circle: no straight line in it
                Loader {
                    anchors.fill: parent
                    active: root.shape === "squircle"
                    sourceComponent: Shape {
                        id: squircle

                        readonly property real edge: button.waiting ? 1 : 0

                        antialiasing: true                                    // without the graphics card its edge is rough otherwise
                        preferredRendererType: Shape.CurveRenderer

                        ShapePath {
                            fillColor: button.fill
                            strokeColor: button.waiting ? root.colors.accent : "transparent"
                            strokeWidth: button.waiting ? 2 : -1
                            PathSvg {
                                path: {
                                    const e = squircle.edge, w = squircle.width - e, h = squircle.height - e
                                    const x = squircle.width / 2, y = squircle.height / 2, a = squircle.width * 0.09, b = squircle.height * 0.09
                                    return `M ${e} ${y} C ${e} ${b} ${a} ${e} ${x} ${e} S ${w} ${b} ${w} ${y} S ${squircle.width - a} ${h} ${x} ${h} S ${e} ${squircle.height - b} ${e} ${y} Z`
                                }
                            }
                        }
                    }
                }

                Label {
                    id: label

                    anchors.centerIn: parent
                    text: button.modelData.label
                    color: button.focused ? root.colors.textOnAccent
                        : button.occupied || button.displayed || area.containsMouse ? root.colors.text : root.solid < 1 ? root.colors.textSecondary : root.colors.textTertiary
                }

                // the others have a ring instead: a line does not fit into them
                Rectangle {
                    visible: button.waiting && root.shape === "square"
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
            width: visible ? mode.implicitWidth + (root.shape === "square" ? 12 : 18) : 0
            height: root.height - 8
            radius: root.rounding(height)
            color: root.focusedFill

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
