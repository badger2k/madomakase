// madomakase: gives one of YASB's own widgets our icon, and the same gap to its number as everywhere else. YASB draws the sign as text: how large it is
// and how far the number is away from it depends on the sign and on the widget, and at 125 % on where it falls. What it shows, its colour and when it
// is there still come from YASB. If YASB builds its widget differently one day, it looks as YASB made it.
//
//   import "../MadoIcon"
//   Volume { id: sound; MadoBeside { widget: sound } }
import QtQuick
import Yasb.Bar

Item {
    id: root

    required property Item widget
    // the largest of several steps, drawn faint behind the others
    property string largest: ""
    property color faint: widget.bar.theme.colors.textDisabled
    // a step that is none of them: nothing behind it
    property string alone: ""

    visible: false

    function family(item: var): bool { return item.text !== undefined && item.font?.family === widget.bar.theme.bar.iconFont.family }

    Component.onCompleted: {
        for (const row of Array.from(widget.children)) {
            if (row.spacing === undefined)
                continue
            const all = Array.from(row.children)
            for (let i = 0; i < all.length; i++) {
                const sign = family(all[i]) ? all[i] : Array.from(all[i].children).find(c => c.objectName === "icon" && family(c))
                if (!sign)
                    continue
                const label = all.slice(i + 1).find(c => c.text !== undefined) ?? null
                const mine = icon.createObject(row, { sign: sign, box: all[i], label: label })
                if (!mine) {
                    console.warn("MadoBeside.qml:0 Error: " + icon.errorString())       // Settings > Health finds it
                    return
                }
                // a Row leaves out what has no width
                all[i].opacity = 0
                all[i].width = 0
                for (const later of all.slice(i + 1)) {
                    later.parent = null            // and to the end again, behind the icon
                    later.parent = row
                }
                row.spacing = Qt.binding(() => mine.gap)
                return
            }
        }
    }

    Component {
        id: icon

        Item {
            id: pair

            required property Item sign
            required property Item box
            required property var label
            readonly property alias gap: front.gap

            anchors.verticalCenter: parent?.verticalCenter
            visible: box.visible && front.glyph !== ""
            implicitWidth: front.implicitWidth
            implicitHeight: front.implicitHeight

            MadoIcon {
                bar: root.widget.bar
                visible: root.largest !== "" && front.glyph !== root.alone && front.glyph !== root.largest
                glyph: root.largest
                tight: front.tight
                color: root.faint
            }
            MadoIcon {
                id: front

                bar: root.widget.bar
                glyph: pair.sign.text
                largest: root.largest
                tight: pair.label !== null && pair.label.text !== ""
                color: pair.sign.color
            }
        }
    }
}
