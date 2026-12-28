// madomakase: the menu of a right-click on the bar, in place of YASB's own (BarMenu.qml in YASB, MIT, on which it is based). It opens
// madomakase's screenshot tool and the settings of the bar; "Always show
// the bar" is only there while it hides by itself (Settings > Bar > Hide by itself). layouts\madomakase.qml names it (BarConfig.cs).
pragma ComponentBehavior: Bound

import QtQuick
import QtQuick.Controls
import Yasb
import Yasb.Bar
import Yasb.Common

// Qt keeps popup windows inside the work area and under the bar, so the menu has a window of its own
Window {
    id: barMenu

    required property BarBase bar
    required property point position
    required property rect area

    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\"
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

    // at the click, away from the bar's edge, inside the screen
    readonly property real menuX: Math.max(area.x, Math.min(position.x, area.x + area.width - menu.width))
    readonly property real menuY: Math.max(area.y, Math.min(bar.edge === "bottom" ? position.y - menu.implicitHeight : position.y,
        area.y + area.height - menu.implicitHeight))

    title: "Mado Menu"
    flags: Qt.Tool | Qt.FramelessWindowHint | Qt.WindowStaysOnTopHint | Qt.NoDropShadowWindowHint
    color: "transparent"
    x: menuX
    y: menuY
    width: menu.width
    height: menu.implicitHeight

    Component.onCompleted: {
        show()
        requestActivate()
        menu.open()
    }
    onActiveChanged: {
        if (!active)
            close()
    }
    onVisibleChanged: {
        if (!visible)
            destroy()
    }

    Process { id: shot; command: [barMenu.folder + "MadomakaseHelper.exe", "--screenshot"] }
    Process { id: settings; command: [barMenu.folder + "MadomakaseSettings.exe", "--page", "bar"] }
    Process { id: stay; command: [barMenu.folder + "MadomakaseHelper.exe", "--bar-hide", "off"] }
    Process { id: tasks; command: "taskmgr" }

    component Entry: MenuItem {
        id: entry

        required property string glyph
        leftPadding: 36
        rightPadding: 14

        Text {
            x: 12
            anchors.verticalCenter: parent.verticalCenter
            text: entry.glyph
            font.family: barMenu.bar.theme.bar.iconFont.family
            font.pixelSize: 14
            color: entry.palette.text
            Accessible.ignored: true
        }
    }

    Menu {
        id: menu

        popupType: Popup.Item
        width: 220
        topInset: 0
        leftInset: 0
        rightInset: 0
        bottomInset: 0
        font: barMenu.bar.theme.menu.font
        palette.text: barMenu.bar.theme.colors.text
        background: Rectangle {
            implicitWidth: 220
            radius: barMenu.bar.theme.menu.radius
            color: barMenu.bar.theme.menu.background
            border.color: barMenu.bar.theme.menu.border
        }
        enter: Transition {
            NumberAnimation { property: "opacity"; from: 0; to: 1; duration: barMenu.bar.theme.menu.openDuration; easing.type: Easing.OutCubic }
        }
        onClosed: barMenu.close()

        Entry { glyph: "\uDB81\uDC93"; text: barMenu.t("Bar settings"); onTriggered: settings.start() }
        Entry { glyph: "\uDB80\uDD00"; text: barMenu.t("Take a screenshot"); onTriggered: shot.start() }
        Entry { glyph: "\uDB81\uDCC5"; text: barMenu.t("Task Manager"); onTriggered: tasks.start() }

        MenuSeparator {}

        Entry {
            glyph: "\uDB81\uDC03"
            visible: barMenu.bar.context.autoHide
            height: visible ? implicitHeight : 0
            text: barMenu.t("Always show the bar")
            onTriggered: stay.start()
        }
        Entry { glyph: "\uDB81\uDC50"; text: barMenu.t("Reload the bar"); onTriggered: barMenu.bar.context.reload() }
        Entry { glyph: "\uDB80\uDD56"; text: barMenu.t("Exit the bar"); onTriggered: barMenu.bar.context.exit() }
    }
}
