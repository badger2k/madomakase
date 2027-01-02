// madomakase: a line to type in, in a popup: round, a soft ground, a thin edge. Not a widget: a part for them, so that all popups look
// the same. Everything else is as in a TextField, but without its menu on a right-click: that is a window of its own, so the popup closes
// under it and takes the field with it, and the whole bar ends. Ctrl+C, X, V and Z work.
//
//   import "../MadoField"
//   MadoField { theme: root.theme; placeholderText: root.t("Search"); onAccepted: ... }
//
// speak: what the microphone in it says to the mouse ("Speak"); "": none. It is only there where speaking is switched on (MadoVoice.qml).
import QtQuick
import QtQuick.Controls
import "../MadoVoice"

TextField {
    id: root

    required property var theme
    property string speak: ""

    ContextMenu.menu: null
    leftPadding: 12
    rightPadding: ear.visible ? 36 : 12
    topPadding: 9
    bottomPadding: 9
    font.pixelSize: 13
    selectByMouse: true
    color: theme.colors.text
    placeholderTextColor: theme.colors.textTertiary
    MadoVoice {
        id: ear

        theme: root.theme
        text: root.speak
        shown: root.speak !== "" && root.visible
        anchors { right: parent.right; rightMargin: 5; verticalCenter: parent.verticalCenter }
        onClicked: root.forceActiveFocus()
    }
    background: Rectangle {
        radius: 10
        color: root.theme.colors.card
        border.width: 1
        // a little of the accent while the keys go there
        border.color: root.activeFocus ? Qt.tint(root.theme.colors.controlBorder, Qt.alpha(root.theme.colors.accent, 0.45)) : root.theme.colors.controlBorder
    }
}
