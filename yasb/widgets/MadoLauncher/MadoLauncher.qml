// madomakase: magnifying glass that opens Flow Launcher (Win+Space does the same).
import QtQuick
import QtQuick.Controls
import Yasb
import Yasb.Bar
import "../MadoIcon"

Item {
    id: root

    required property BarBase bar

    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight

    Process {
        id: flow

        command: [Environment.value("LOCALAPPDATA") + "\\FlowLauncher\\Flow.Launcher.exe"]
    }

    MadoIcon {
        id: icon

        bar: root.bar
        anchors.verticalCenter: parent.verticalCenter
        glyph: "\uDB80\uDF49"
        thicker: 0.3                            // the sign is thinner than the other icons
        color: root.bar.theme.colors.accent
    }

    MouseArea {
        anchors.fill: parent
        cursorShape: Qt.PointingHandCursor
        onClicked: flow.start()
    }
}
