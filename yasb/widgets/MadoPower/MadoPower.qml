// madomakase: opens the power menu (lock, sign off, sleep, ...), as Win+Esc does, but under the icon. Another click closes it.
import QtQuick
import QtQuick.Controls
import Yasb
import Yasb.Bar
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


    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: "Power menu"
    Accessible.onPressAction: menu.start()

    Process {
        id: menu

        command: [Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\MadomakaseSettings.exe", "--panel", "power", "--at-bar"]
    }

    MadoIcon {
        id: icon

        bar: root.bar
        anchors.verticalCenter: parent.verticalCenter
        glyph: "\uDB81\uDC25"
        thicker: 0.2                            // the sign is thinner than the other icons
        color: area.containsMouse ? root.bar.theme.colors.accent : root.bar.theme.colors.text
    }

    MouseArea {
        id: area

        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        onClicked: menu.start()
    }

    ToolTip {
        popupType: Popup.Window
        visible: area.containsMouse
        delay: 400
        text: root.t("Power menu")
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }
}
