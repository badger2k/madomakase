// madomakase: "Just for me" and "With others", the two sides of Calendar, Tasks and Contacts in a team (Team.cs). Not a widget: a part for
// them. What is private is only on the first side, what the others see, too, only on the second. Click or Ctrl+Tab.
//
//   import "../MadoSides"
//   MadoSides { id: sides; theme: root.theme; words: root.lang.words; folder: root.folder; which: "calendar"; team: root.team.length > 0 }
//
// others: the second side is open. Each widget remembers it in others.json: { "calendar": true, ... }. The setup writes that file, too
// (install.ps1 -WithOthers). It is read when the popup opens: look().
import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import Yasb

RowLayout {
    id: root

    required property var theme
    required property var words
    required property string folder
    required property string which           // calendar, tasks or contacts
    property bool team: false                // there are others
    property int due: 0                      // what waits on the side that is not open
    property bool wanted: false              // the second side was chosen
    readonly property bool others: wanted && team
    signal turned()

    function t(s: string): string { return words[s] ?? s }
    function read(): var {
        try {
            const path = folder + "others.json"
            return FileStore.exists(path) ? JSON.parse(FileStore.read(path)) ?? {} : {}
        } catch (e) {
            return {}
        }
    }
    function look(): void { wanted = read()[which] === true }
    // another widget opens on that side the next time
    function keep(name: string, on: bool): void {
        const o = read()
        o[name] = on
        FileStore.write(folder + "others.json", JSON.stringify(o))
    }
    function turn(on: bool): void {
        if (on === wanted)
            return
        wanted = on
        keep(which, on)
        turned()
    }

    // chosen before there is a team: it says what is missing (the widget does), and the way back is here
    readonly property bool offered: team || wanted      // not "visible": that is false as well while the row around it is hidden
    visible: offered
    spacing: 2

    Repeater {
        model: [{ on: false, name: "Just for me" }, { on: true, name: "With others" }]

        delegate: Label {
            id: tab

            required property var modelData
            readonly property bool on: root.wanted === modelData.on

            text: root.t(modelData.name) + (!on && root.due > 0 ? "  " + root.due : "")
            color: !on && root.due > 0 ? root.theme.colors.accent : on || area.containsMouse ? root.theme.colors.text : root.theme.colors.textSecondary
            font.pixelSize: 12
            font.weight: on ? 600 : 400
            leftPadding: 10
            rightPadding: 10
            topPadding: 5
            bottomPadding: 5
            background: Rectangle { radius: 8; color: tab.on ? root.theme.colors.controlHover : "transparent" }
            Accessible.role: Accessible.PageTab
            Accessible.name: text
            Accessible.onPressAction: root.turn(modelData.on)
            ToolTip.visible: area.containsMouse
            ToolTip.delay: 500
            ToolTip.text: root.t("Ctrl") + "+Tab: " + root.t(modelData.on ? "work, and what the others see, too" : "what only you see")
            MouseArea { id: area; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: root.turn(tab.modelData.on) }
        }
    }
}
