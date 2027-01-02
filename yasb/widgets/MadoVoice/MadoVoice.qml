// madomakase: a small microphone beside a field: what one says stands in it. Only there while speaking is switched on (Settings > Voice): the helper
// keeps voice.txt as long as it listens to the keys (Voice.cs), which shows how it goes, too. Not a widget: a part for them, MadoField has it already.
//
//   import "../MadoVoice"
//   MadoVoice { theme: root.theme; text: root.t("Speak"); onClicked: field.forceActiveFocus() }
import QtQuick
import QtQuick.Controls
import Yasb

AbstractButton {
    id: root

    required property var theme
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\"
    property bool there: false
    property bool shown: true                // the field can be seen
    // looked at each time the popup opens, not with a timer
    readonly property bool open: shown && (Window.window?.visible ?? false)

    onOpenChanged: if (open) there = FileStore.exists(folder + "voice.txt")
    implicitWidth: there ? 28 : 0
    implicitHeight: 28
    visible: there
    focusPolicy: Qt.NoFocus
    Accessible.name: text
    ToolTip.visible: hovered
    ToolTip.delay: 500
    ToolTip.text: text
    onClicked: ear.run()

    Process { id: ear; command: [root.folder + "MadomakaseHelper.exe", "--voice", "here"] }
    HoverHandler { cursorShape: Qt.PointingHandCursor }
    background: Rectangle { radius: 14; color: root.hovered ? root.theme.colors.controlHover : "transparent" }
    contentItem: Label {
        text: "\u{f036c}"
        font.family: root.theme.bar.iconFont.family
        font.pixelSize: 15
        horizontalAlignment: Text.AlignHCenter
        verticalAlignment: Text.AlignVCenter
        color: root.hovered ? root.theme.colors.text : root.theme.colors.textSecondary
    }
}
