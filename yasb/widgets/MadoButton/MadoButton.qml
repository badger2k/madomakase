// madomakase: a button in a popup, round and quiet. Not a widget: a part for them, so that all popups look the same.
//
//   import "../MadoButton"
//   MadoButton { theme: root.theme; text: root.t("Files"); onClicked: ... }
//
// highlighted: what is going on right now, in the accent colour.
import QtQuick
import QtQuick.Controls

AbstractButton {
    id: root

    required property var theme
    property bool highlighted: false

    // a click leaves the keys where they are; Tab gets here
    focusPolicy: Qt.TabFocus
    leftPadding: 12
    rightPadding: 12
    topPadding: 7
    bottomPadding: 7
    font.pixelSize: 12

    HoverHandler { cursorShape: Qt.PointingHandCursor }

    background: Rectangle {
        radius: 8
        color: root.highlighted ? root.theme.colors.accent : !root.enabled ? root.theme.colors.card : root.down ? root.theme.colors.selected : root.hovered ? root.theme.colors.controlHover : root.theme.colors.control
        border.width: root.visualFocus ? 1 : 0
        border.color: root.theme.colors.accent
    }
    contentItem: Label {
        text: root.text
        textFormat: Text.PlainText
        elide: Text.ElideRight
        horizontalAlignment: Text.AlignHCenter
        verticalAlignment: Text.AlignVCenter
        font: root.font
        color: root.highlighted ? root.theme.colors.textOnAccent : root.enabled ? root.theme.colors.text : root.theme.colors.textTertiary
    }
}
