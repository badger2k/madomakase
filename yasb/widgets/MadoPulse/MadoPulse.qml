// madomakase: the bar pulses while the microphone listens, so that nobody forgets it. A widget without a place of its own (MadoPulseBar, BarConfig.cs), as YASB
// only hears the keys of widgets; there only when it is switched on: Settings > Voice > Pulsing bar. A line at the edge, or all of the bar behind the widgets.
// At rest nothing runs: the helper wakes it with the inner shortcut of the Voice widget (VoiceBar.cs), and only then it reads voice-bar.json. Without the
// graphics card each step is drawn anew, so these are some calm steps a second and no animation that runs on.
import QtQuick
import Yasb
import Yasb.Bar

Item {
    id: root

    required property BarBase bar
    property bool whole: false
    property bool moves: true                              // false: Windows' animations were off before madomakase, so it only shines

    readonly property string path: Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\voice-bar.json"
    property bool listens: false
    property string seen: ""
    property double began: 0
    property double changed: 0
    property int turn: 0
    property real strength: 1

    function look(): void {
        const now = Date.now(), text = FileStore.exists(path) ? FileStore.read(path) : ""
        if (text !== "" && text !== seen) {
            try {
                const what = JSON.parse(text).what
                seen = text
                changed = now
                if (what === "listen" && !listens)
                    began = now
                listens = what === "listen"
            } catch (e) {
                // half written: next time
            }
        } else if (text === "" ? now - changed > (seen === "" ? 2000 : 0) : now - changed > 15000) {
            // gone, or the helper ended in the middle of it
            listens = false
            pace.stop()
        }
    }

    visible: false

    Hotkey {
        keys: "ctrl+alt+shift+f15"
        screen: "active"
        onActivated: {
            root.seen = ""
            root.changed = Date.now()
            root.turn = 0
            pace.start()
            root.look()
        }
    }

    Timer {
        id: pace

        interval: 80
        repeat: true
        onTriggered: {
            root.turn++
            if (root.turn % 3 === 0 || !root.listens)
                root.look()
            // from bright to faint and back in 1.6 seconds
            root.strength = root.moves ? 0.6 + 0.4 * Math.cos((Date.now() - root.began) / 1600 * 2 * Math.PI) : 1
        }
    }

    Rectangle {
        parent: root.bar.background
        visible: root.listens
        width: parent.width
        height: root.whole ? parent.height : 3
        y: root.whole || root.bar.edge === "bottom" ? 0 : parent.height - height
        color: root.bar.theme.colors.accent
        opacity: root.whole ? 0.3 * root.strength : root.strength
    }
}
