// madomakase: speak instead of typing, on the bar. Click: it listens, another click: done. Small bars move with the voice, then it thinks, then what was done
// stands beside the icon for some seconds: a click takes it back, a right-click types it as text instead. In place of the small popup at the bottom of the
// screen, or with it: Settings > Voice. MadomakaseHelper does the work (Voice.cs, VoiceBar.cs).
// At rest nothing runs: the helper wakes the widget with an inner shortcut, and only then it reads voice-bar.json, until that file is gone.
pragma ComponentBehavior: Bound

import QtQuick
import QtQuick.Controls
import Yasb
import Yasb.Bar
import "../MadoIcon"
import "../MadoWords"

Item {
    id: root

    required property BarBase bar
    readonly property MadoWords lang: MadoWords {}
    function t(s: string): string { return lang.t(s) }

    readonly property var colors: bar.theme.colors
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\"

    property var told: null
    readonly property string what: told?.what ?? ""        // listen, think, said
    property string seen: ""
    property double changed: 0                             // when the file last said something new
    property int step: 0

    function look(): void {
        const path = folder + "voice-bar.json", now = Date.now()
        const text = FileStore.exists(path) ? FileStore.read(path) : ""
        if (text !== "" && text !== seen) {
            try {
                told = JSON.parse(text)
                seen = text
                changed = now
            } catch (e) {
                // half written: next time
            }
        } else if (text === "" ? now - changed > (seen === "" ? 2000 : 200) : now - changed > 15000) {
            // gone, or the helper ended in the middle of it
            told = null
            seen = ""
            pace.stop()
        }
        step = Math.floor(now / 300) % 3
    }
    function wake(): void {
        if (!pace.running)
            changed = Date.now()
        pace.start()
        look()
    }
    function tell(what: string): void {
        doer.command = [folder + "MadomakaseHelper.exe", "--voice", what]
        doer.run()
    }

    implicitWidth: line.implicitWidth
    implicitHeight: line.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: tip.text
    Accessible.onPressAction: tell("toggle")

    Process { id: doer }
    Process { id: page; command: [root.folder + "MadomakaseSettings.exe", "--page", "voice"] }

    // some times a second, and only while there is something to show
    Timer { id: pace; interval: root.what === "said" ? 250 : 120; repeat: true; onTriggered: root.look() }

    Hotkey {
        keys: "ctrl+alt+shift+f15"
        screen: "active"
        onActivated: root.wake()
    }

    Row {
        id: line

        anchors.verticalCenter: parent.verticalCenter
        spacing: icon.gap

        MadoIcon {
            id: icon

            bar: root.bar
            visible: root.what !== "listen" && root.what !== "think"
            tight: root.what === "said"
            glyph: "\u{f05cb}"
            color: root.what === "said" || area.containsMouse ? root.colors.accent : root.colors.text
        }

        Item {
            id: box

            visible: !icon.visible
            width: 26
            height: icon.height

            Repeater {
                model: root.what === "listen" ? 9 : 0

                Rectangle {
                    required property int index

                    x: index * 3
                    width: 2
                    height: 2 * Math.round(1 + (box.height / 2 - 1) * Math.min(100, root.told?.levels?.[index] ?? 0) / 100)
                    y: (box.height - height) / 2
                    color: root.colors.critical
                }
            }
            Repeater {
                model: root.what === "think" ? 3 : 0

                Rectangle {
                    required property int index

                    x: 3 + index * 8
                    y: (box.height - height) / 2
                    width: 4
                    height: 4
                    radius: 2
                    color: index === root.step ? root.colors.accent : root.colors.textTertiary
                }
            }
        }

        Label {
            anchors.verticalCenter: parent.verticalCenter
            visible: root.what === "said"
            width: Math.min(implicitWidth, 420, root.bar.width * 0.2)
            elide: Text.ElideRight
            textFormat: Text.PlainText
            text: (root.told?.head ?? "") + (root.told?.note ? ": " + root.told.note : "")
            color: root.colors.text
        }
        Label {
            anchors.verticalCenter: parent.verticalCenter
            visible: root.what === "said" && root.told?.undo === true
            text: root.t("Undo")
            color: root.colors.accent
            font.underline: area.containsMouse
        }
    }

    MouseArea {
        id: area

        anchors.fill: parent
        anchors.margins: -3
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        acceptedButtons: Qt.LeftButton | Qt.RightButton
        onClicked: mouse => {
            if (mouse.button === Qt.RightButton) {
                if (root.what === "said" && root.told?.text === true)
                    root.tell("text")
                else if (root.what === "listen")
                    root.tell("cancel")
                else
                    page.start()
            } else if (root.what === "said" && root.told?.undo === true)
                root.tell("undo")
            else if (root.what !== "think")
                root.tell("toggle")
        }
    }

    ToolTip {
        id: tip

        popupType: Popup.Window
        visible: area.containsMouse
        delay: 400
        text: root.what === "listen" ? root.t("Click: done. Right-click: forget it")
            : root.what === "think" ? root.t("Understanding")
            : root.what === "said" && root.told?.text === true ? (root.told?.undo === true ? root.t("Click: take it back. Right-click: type it as text") : root.t("Right-click: type it as text"))
            : root.what === "said" && root.told?.undo === true ? root.t("Click: take it back")
            : root.t("Click: speak. Right-click: settings")
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }
}
