// madomakase: sharp text on the bar and in all its popups, YASB's own as well. Not a widget: a part of the bar (layouts\madomakase.qml, BarConfig.cs).
//
// Qt draws text in a way of its own that fits every size and looks soft at small ones, most of all at 125 % and 150 %. Windows' way puts the lines on
// whole pixels. Qt has no switch for all texts at once, so each one is told: what is there at the start, and later what a list or a popup makes anew.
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
        walk(bar)
        const tip = root.ToolTip.toolTip            // the one that all share
        if (tip)
            walk(tip.contentItem)
        for (const slot of bar.slots)
            watch.createObject(slot.content, { of: slot.content, places: true })
        place.restart()
    }

    function sign(text: string): bool {
        const c = text.charCodeAt(0)
        return text.length <= 2 && (c >= 0xD800 && c < 0xE000 || c >= 0xE000 && c < 0xF900)
    }

    function walk(o: var): void {
        if (!o)
            return
        if (o.renderType === Text.QtRendering && o.text !== undefined && !(icons.includes(o.font?.family) && sign(o.text)))
            o.renderType = Text.NativeRendering
        if (o.children === undefined) {
            // a window or a popup. Anything else has no such item
            if (o.contentItem) {
                follow(o.contentItem, o)
                walk(o.contentItem)
            }
            return
        }
        if (o instanceof Repeater || o instanceof Loader || o instanceof ListView || o instanceof GridView)
            follow(o, o)
        for (const child of Array.from(o.children))
            walk(child)
        for (const other of Array.from(o.resources))
            walk(other)
    }

    // once for each: a popup is looked at again whenever it opens
    function follow(holder: Item, of: var): void {
        if (!Array.from(holder.children).some(c => c.objectName === "mado sharp"))
            watch.createObject(holder, { of: of })
    }

    Component {
        id: watch

        Item {
            id: eye

            required property var of
            property bool places: false

            objectName: "mado sharp"
            visible: false

            Component.onCompleted: {
                if (places) {
                    of.xChanged.connect(() => place.restart())
                    for (const loader of Array.from(of.children))
                        loader.xChanged?.connect(() => place.restart())
                } else if (of instanceof Repeater)
                    of.itemAdded.connect((index, item) => root.walk(item))
                else if (of instanceof Loader)
                    of.loaded.connect(() => root.walk(of.item))
                else if (of.children !== undefined)
                    of.contentItem.childrenChanged.connect(() => root.walk(of.contentItem))
                else
                    of.visibleChanged.connect(() => { if (of.visible) root.walk(of.contentItem) })
            }
        }
    }

    // at 125 % the icons look for whole pixels again when the widgets have moved (MadoIcon.qml)
    Timer {
        id: place

        interval: 30
        onTriggered: if (root.bar.moved !== undefined && root.Screen.devicePixelRatio % 1 !== 0) root.bar.moved++
    }
}
