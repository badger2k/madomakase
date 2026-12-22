// winomarchy: opens the power menu (lock, sign off, sleep, ...), as Win+Esc does, but under the icon. Another click closes it.
import QtQuick
import QtQuick.Controls
import Yasb
import Yasb.Bar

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


    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: "Power menu"
    Accessible.onPressAction: menu.start()

    Process {
        id: menu

        command: [Environment.value("LOCALAPPDATA") + "\\OmarchyHelper\\OmarchySettings.exe", "--panel", "power", "--at-bar"]
    }

    Label {
        id: icon

        anchors.verticalCenter: parent.verticalCenter
        text: "\uDB81\uDC25"
        font.family: root.bar.theme.bar.iconFont.family
        font.pixelSize: root.bar.theme.bar.iconFont.pixelSize + 2
        style: Text.Outline                     // a little thicker: the sign is thinner than the other icons
        styleColor: Qt.alpha(color, 0.2)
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
