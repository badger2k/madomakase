// madomakase: sharp text on the bar and in all its popups, YASB's own as well. Not a widget: a part of the bar (layouts\madomakase.qml, BarConfig.cs).
//
// Qt draws text in a way of its own that fits every size and looks soft at small ones, most of all at 125 % and 150 %. Windows' way puts the lines on
// whole pixels. Qt has no switch for all texts at once, so each one is told: what is there at the start, and later what a list or a popup makes anew.
// On the bar each text also gets its place: capitals and digits in the middle, as the icons (MadoIcon.qml). By itself the box of the font is in the
// middle, and in many fonts (Arimo) the letters stand higher in it; at 125 % Windows then moves each text to another pixel.
// Nothing runs at rest. Signs of the icon font stay as they are: they have no lines that could be moved.
import QtQuick
import QtQuick.Controls
import Yasb.Bar

Item {
    id: root

    required property BarBase bar
    readonly property var icons: [bar.theme.bar.iconFont.family, bar.theme.popup.iconFont.family]

    visible: false

    Component.onCompleted: Qt.callLater(begin)

    function begin(): void {
        walk(bar, true)
        const tip = root.ToolTip.toolTip            // the one that all share
        if (tip)
            walk(tip.contentItem, false)
        for (const slot of bar.slots)
            watch.createObject(slot.content, { of: slot.content, places: true })
        place.restart()
    }

    function sign(text: string): bool {
        const c = text.charCodeAt(0)
        return text.length <= 2 && (c >= 0xD800 && c < 0xE000 || c >= 0xE000 && c < 0xF900)
    }

    // onBar: not in a popup
    function walk(o: var, onBar: bool): void {
        if (!o)
            return
        if (o.renderType === Text.QtRendering && o.text !== undefined && !(icons.includes(o.font?.family) && sign(o.text))) {
            o.renderType = Text.NativeRendering
            if (onBar && o.lineCount !== undefined && o.font.family === capital.font.family)
                o.transform = [level.createObject(o, { of: o })]
        }
        if (o.children === undefined) {
            // a window or a popup. Anything else has no such item
            if (o.contentItem) {
                follow(o.contentItem, o, false)
                walk(o.contentItem, false)
            }
            return
        }
        if (o instanceof Repeater || o instanceof Loader || o instanceof ListView || o instanceof GridView)
            follow(o, o, onBar)
        for (const child of Array.from(o.children))
            walk(child, onBar)
        for (const other of Array.from(o.resources))
            walk(other, onBar)
    }

    // once for each: a popup is looked at again whenever it opens
    function follow(holder: Item, of: var, onBar: bool): void {
        if (!Array.from(holder.children).some(c => c.objectName === "mado sharp"))
            watch.createObject(holder, { of: of, onBar: onBar })
    }

    Component {
        id: watch

        Item {
            id: eye

            required property var of
            property bool places: false
            property bool onBar: false

            objectName: "mado sharp"
            visible: false

            Component.onCompleted: {
                if (places) {
                    of.xChanged.connect(() => place.restart())
                    for (const loader of Array.from(of.children))
                        loader.xChanged?.connect(() => place.restart())
                } else if (of instanceof Repeater)
                    of.itemAdded.connect((index, item) => root.walk(item, eye.onBar))
                else if (of instanceof Loader)
                    of.loaded.connect(() => root.walk(of.item, eye.onBar))
                else if (of.children !== undefined)
                    of.contentItem.childrenChanged.connect(() => root.walk(of.contentItem, eye.onBar))
                else
                    of.visibleChanged.connect(() => { if (of.visible) root.walk(of.contentItem, false) })
            }
        }
    }

    // how high a capital of the bar's font is
    TextMetrics {
        id: capital

        font.family: root.bar.theme.bar.font.family
        font.weight: root.bar.theme.bar.font.weight
        font.pixelSize: 200
        text: "H"
    }
    Component {
        id: level

        Translate {
            required property Item of
            readonly property int moved: root.bar.moved ?? 0
            readonly property real dpr: root.Screen.devicePixelRatio || 1

            y: {
                moved
                if (of.lineCount > 1 || !of.parent)
                    return 0
                const high = capital.tightBoundingRect.height / 200 * Math.round(of.font.pixelSize * dpr)
                const top = of.parent.mapToItem(null, of.x, of.y).y, middle = root.bar.mapToItem(null, 0, root.bar.height / 2).y
                // Qt puts the box of the text on a whole pixel, which can be half a one beside the middle of the bar
                const inBar = Math.abs(top + of.height / 2 - middle) <= 1
                // there the middle is that of the icons, which are on whole pixels, too: the one of the bar can be up to half a one beside it
                const side = Math.round(Math.ceil(root.bar.theme.bar.iconFont.pixelSize) * 6 / 7 * dpr)
                const center = inBar ? Math.round(middle * dpr - side / 2 - 0.02) + side / 2 : (top + of.height / 2) * dpr
                // the line that the letters stand on is a whole pixel of the monitor
                const line = Math.round(center + high / 2 - 0.02)
                // at 100 % Qt rounds the place in the box and the way to it each by itself
                return dpr === 1 ? line - Math.round(top) - Math.round(of.baselineOffset) : line / dpr - top - of.baselineOffset
            }
        }
    }

    // the texts, and at 125 % the icons, look for whole pixels again when the widgets have moved
    Timer {
        id: place

        interval: 30
        onTriggered: if (root.bar.moved !== undefined) root.bar.moved++
    }
}
