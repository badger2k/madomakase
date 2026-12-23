// winomarchy: the microphones. Click: all of them off, or on again. Red and crossed out: all are off. OmarchyHelper does it
// (Mic.cs) and keeps mic.json up to date, also when Windows or a program switches one. Nothing is recorded.
pragma ComponentBehavior: Bound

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
    function t(s: string): string { return words[s] ?? s }

    readonly property var colors: bar.theme.colors
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\OmarchyHelper\\"

    property int count: 0
    property bool all: false                // as the file says
    // what was just asked for here shows at once; until then the file may still have the old state
    property double askedAt: 0
    // never red while the one in use can be heard: Windows tells YASB about that one at once
    readonly property bool asking: pause.running
    readonly property bool muted: count > 0 && all && (asking || !mic.available || mic.muted)

    function read(): void {
        if (Date.now() - askedAt < 1000)
            return
        const path = folder + "mic.json"
        try {
            const state = JSON.parse(FileStore.exists(path) ? FileStore.read(path) : "{}")
            count = state.count ?? 0
            all = state.muted === true
        } catch (e) {
            return          // half written: next time
        }
    }

    function toggle(): void {
        if (count === 0)
            return
        const mute = !muted
        askedAt = Date.now()
        pause.restart()
        all = mute
        setter.command = [folder + "OmarchyHelper.exe", "--mic", mute ? "mute" : "unmute"]
        setter.run()
    }

    implicitWidth: Math.ceil(bar.theme.bar.iconFont.pixelSize * 0.9)      // the two pictures are not equally wide
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: tip.text
    Accessible.onPressAction: toggle()

    Process { id: setter }

    AudioInput {
        id: mic

        onVolumeChanged: soon.restart()
        onDeviceChanged: soon.restart()
    }

    Timer { id: soon; interval: 200; onTriggered: root.read() }
    Timer { id: pause; interval: 1050; onTriggered: root.read() }
    // the microphones that are not in use, about which YASB hears nothing
    Timer { interval: 3000; repeat: true; running: true; triggeredOnStart: true; onTriggered: root.read() }

    Label {
        id: icon

        anchors.centerIn: parent
        text: root.muted ? "\uDB80\uDF6D" : "\uDB80\uDF6C"
        font: root.bar.theme.bar.iconFont
        color: root.count === 0 ? root.colors.textTertiary : root.muted ? root.colors.critical : area.containsMouse ? root.colors.accent : root.colors.text
    }

    MouseArea {
        id: area

        anchors.fill: parent
        anchors.margins: -3
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        onClicked: root.toggle()
    }

    ToolTip {
        id: tip

        popupType: Popup.Window
        visible: area.containsMouse
        delay: 400
        text: root.count === 0 ? root.t("No microphone") : root.muted ? root.t("All microphones are off; click: on") : root.t("Click: all microphones off")
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }
}
