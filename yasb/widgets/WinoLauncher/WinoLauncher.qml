// winomarchy: app grid that opens Flow Launcher (Win+Space does the same).
import QtQuick
import QtQuick.Controls
import Yasb
import Yasb.Bar

Item {
    id: root

    required property BarBase bar

    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight

    Process {
        id: flow

        command: [Environment.value("LOCALAPPDATA") + "\\FlowLauncher\\Flow.Launcher.exe"]
    }

    Label {
        id: icon

        anchors.verticalCenter: parent.verticalCenter
        text: "\uDB80\uDC3B"
        font.family: root.bar.theme.bar.iconFont.family
        font.pixelSize: root.bar.theme.bar.iconFont.pixelSize + 2
        color: root.bar.theme.colors.accent
    }

    MouseArea {
        anchors.fill: parent
        cursorShape: Qt.PointingHandCursor
        onClicked: flow.start()
    }
}
