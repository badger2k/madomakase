// madomakase: a terminal in one click. The popup lists the WSL distributions that are installed and the profiles of Windows
// Terminal: PowerShell, and the others. The arrows choose, Enter opens, Ctrl+Shift+Enter with admin rights. Win+Shift+Enter opens and
// closes it (MadomakaseHelper.exe --shells popup). MadomakaseHelper does the work (Shells.cs), and looks only when the popup opens.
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
    // switched off in Settings > Bar: no room on the bar, but the shortcut still opens the popup (BarConfig.cs)
    property bool iconHidden: false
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
    readonly property var glyphs: ({ WSL: "\uF31A", PowerShell: "\uEBC7", More: "\uEA85" })

    property var shells: []
    property string seen: ""

    function look(): void {
        const path = folder + "shells.json"
        const text = FileStore.exists(path) ? FileStore.read(path) : ""
        if (text === "" || text === seen)
            return
        try {
            shells = JSON.parse(text).shells
            seen = text
        } catch (e) {
            // half written: next time
        }
    }

    function open(shell: var, admin: bool): void {
        if (!shell)
            return
        opener.command = [helper, "--shells", admin ? "admin" : "open", shell.kind, shell.id]
        opener.run()
        popup.close()
    }

    function toggle(): void {
        if (popup.visible) {
            popup.close()
            return
        }
        stater.run()
        look()
        list.currentIndex = 0
        place()
        popup.open()
        Qt.callLater(() => list.forceActiveFocus())
    }

    function place(): void {
        popup.place(iconHidden ? bar : root, bar.edge, theme.popup.gap, "center")
    }

    // The mouse follows the focus into a popup that opens. An entry is marked only once the mouse is moved there, or Enter would open the one
    // it happens to lie on
    property var rested: null
    function moved(area: Item, mouse: var): bool {
        const at = area.mapToGlobal(mouse.x, mouse.y), was = rested
        rested = at
        return was !== null && (Math.abs(at.x - was.x) > 1 || Math.abs(at.y - was.y) > 1)
    }

    implicitWidth: iconHidden ? 0 : icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: "Terminal"
    Accessible.onPressAction: toggle()

    Component.onDestruction: popup.hide()

    Timer {
        interval: 300
        repeat: true
        running: popup.visible          // nothing of it is on the bar
        onTriggered: root.look()
    }

    // the keys "MadomakaseHelper.exe --shells popup" presses (Shells.cs), with and without Win still held
    Hotkey {
        keys: "ctrl+shift+f14"
        screen: "active"
        onActivated: root.toggle()
    }
    Hotkey {
        keys: "win+ctrl+shift+f14"
        screen: "active"
        onActivated: root.toggle()
    }

    Process { id: stater; command: [root.helper, "--shells", "state"] }
    Process { id: opener }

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
        visible: !root.iconHidden
        anchors.verticalCenter: parent.verticalCenter
        glyph: "\uDB80\uDD8D"
        color: area.containsMouse || popup.visible ? root.colors.accent : root.colors.text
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
        text: root.t("Terminal: WSL and PowerShell")
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }

    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "Mado Terminal"
        width: 360
        height: content.implicitHeight
        anchor: root.iconHidden ? root.bar : root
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

            ColumnLayout {
                id: content

                width: parent.width
                spacing: 0

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 2

                    Label { Layout.fillWidth: true; text: "Terminal"; color: root.colors.text; font.pixelSize: 14; font.weight: 600 }
                    Label { text: root.t("Enter: open"); color: root.colors.textTertiary; font.pixelSize: 12 }
                }

                ListView {
                    id: list

                    // clear of the popup's border, which the rows would cover
                    Layout.fillWidth: true
                    Layout.leftMargin: 6
                    Layout.rightMargin: 6
                    Layout.bottomMargin: 4
                    Layout.preferredHeight: Math.min(480, contentHeight)
                    clip: true
                    focus: true
                    boundsBehavior: Flickable.StopAtBounds
                    model: root.shells
                    Keys.onPressed: event => {
                        if (event.key === Qt.Key_Return || event.key === Qt.Key_Enter)
                            root.open(root.shells[currentIndex], (event.modifiers & Qt.ControlModifier) !== 0 && (event.modifiers & Qt.ShiftModifier) !== 0)
                        else if (event.key === Qt.Key_Escape)
                            popup.close()
                        else
                            return
                        event.accepted = true
                    }

                    delegate: Item {
                        id: row

                        required property var modelData
                        required property int index
                        readonly property bool chosen: ListView.isCurrentItem
                        // the first of a group has its name above it
                        readonly property bool first: index === 0 || root.shells[index - 1]?.group !== modelData.group

                        width: ListView.view.width
                        height: first ? 60 : 34
                        Accessible.role: Accessible.Button
                        Accessible.name: modelData.name
                        Accessible.onPressAction: root.open(modelData, false)

                        Label {
                            x: 10
                            y: 9
                            visible: row.first
                            text: root.t(row.modelData.group)
                            color: root.colors.textTertiary
                            font.pixelSize: 11
                        }
                        Rectangle {
                            anchors { left: parent.left; right: parent.right; bottom: parent.bottom }
                            height: 34
                            radius: 6
                            color: row.chosen ? root.colors.selected : "transparent"

                            RowLayout {
                                anchors { fill: parent; leftMargin: 10; rightMargin: 10 }
                                spacing: 10
    
                                Label {
                                    Layout.preferredWidth: 18
                                    text: root.glyphs[row.modelData.group] ?? ""
                                    font.family: root.theme.bar.iconFont.family
                                    font.pixelSize: 15
                                    color: root.colors.textSecondary
                                }
                                Label {
                                    Layout.fillWidth: true
                                    text: row.modelData.name
                                    textFormat: Text.PlainText
                                    elide: Text.ElideRight
                                    color: root.colors.text
                                }
                                Label { visible: row.modelData.standard; text: root.t("default"); color: root.colors.textTertiary; font.pixelSize: 11 }
                            }
                            MouseArea {
                                id: spot
                                anchors.fill: parent
                                hoverEnabled: true
                                cursorShape: Qt.PointingHandCursor
                                onPositionChanged: mouse => { if (root.moved(spot, mouse)) list.currentIndex = row.index }
                                onClicked: mouse => root.open(row.modelData, (mouse.modifiers & Qt.ControlModifier) !== 0 && (mouse.modifiers & Qt.ShiftModifier) !== 0)
                            }
                        }
                    }
                }

                Label {
                    Layout.leftMargin: 16
                    Layout.bottomMargin: 10
                    text: root.t("Ctrl+Shift+Enter: as administrator")
                    color: root.colors.textTertiary
                    font.pixelSize: 12
                }
            }
        }
    }
}
