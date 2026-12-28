// madomakase: the menu of a right-click in a popup, also with a question at its top. Not a widget: a part for them. Qt's own menus are a
// window of their own: the popup closes under it and takes it along, and the whole bar ends. This one lies in the popup, over the rest.
//
//   import "../MadoPick"
//   MadoPick { id: pick; theme: root.theme; onClosed: ... }                       as the last one in what fills the popup
//   pick.show(x, y, [{ text: root.t("Copy"), glyph: "\u{f018f}", hint: "Ctrl+C", run: () => ... }, { line: true }, { text: ..., rows: [...] }], "")
//   Keys.onPressed: event => { if (pick.open) event.accepted = pick.key(event) }
//
// A row: text; glyph, or color: a dot; hint: its key; on: it is what counts now; off: not possible; rows: what opens in its place; run.
import QtQuick
import QtQuick.Controls

Item {
    id: root

    required property var theme
    property bool open: false
    property string title: ""
    property var rows: []
    property var before: []                  // the menus above this one: { title, rows, at }
    property int at: -1                      // the row with the keys or the mouse
    property real px: 0
    property real py: 0
    signal closed()

    anchors.fill: parent
    visible: open
    z: 90

    function show(x: real, y: real, list: var, question: var): void {
        rows = tidy(list)
        title = question ?? ""
        before = []
        at = title !== "" ? rows.findIndex(can) : -1
        px = x
        py = y
        open = true
        roll.contentY = 0
    }
    // no line at the ends, and never two of them
    function tidy(list: var): var {
        const out = []
        for (const r of list)
            if (r && (!r.line || out.length > 0 && !out[out.length - 1].line))
                out.push(r)
        while (out.length > 0 && out[out.length - 1].line)
            out.pop()
        return out
    }
    function close(): void {
        if (!open)
            return
        open = false
        rows = []
        before = []
        closed()
    }
    function can(r: var): bool { return !r.line && !r.off }
    function use(i: int): void {
        const r = rows[i]
        if (!r || !can(r))
            return
        if (r.rows) {
            before = before.concat([{ title: title, rows: rows, at: i }])
            title = r.text
            rows = tidy(r.rows)
            at = Math.max(rows.findIndex(x => x.on === true), rows.findIndex(can))
            roll.contentY = 0
            return
        }
        close()
        r.run()
    }
    function back(): void {
        const b = before[before.length - 1]
        if (!b) {
            close()
            return
        }
        before = before.slice(0, -1)
        title = b.title
        rows = b.rows
        at = b.at
    }
    function step(by: int): void {
        for (let n = 1; n <= rows.length; n++) {
            const i = ((at < 0 && by < 0 ? 0 : at) + by * n + rows.length * 2) % rows.length
            if (can(rows[i])) {
                at = i
                const y = list.children[i]?.y ?? 0
                roll.contentY = Math.max(0, Math.min(y, Math.max(roll.contentY, y + 30 - roll.height)))
                return
            }
        }
    }
    function key(event: var): bool {
        const k = event.key
        if (k === Qt.Key_Escape)
            close()
        else if (k === Qt.Key_Up || k === Qt.Key_Backtab)
            step(-1)
        else if (k === Qt.Key_Down || k === Qt.Key_Tab)
            step(1)
        else if (k === Qt.Key_Return || k === Qt.Key_Enter || k === Qt.Key_Space || k === Qt.Key_Right && rows[at]?.rows) {
            if (!event.isAutoRepeat)
                use(at)
        } else if ((k === Qt.Key_Left || k === Qt.Key_Backspace) && before.length > 0)
            back()
        else if (event.text > " ") {
            // the next one that begins with that letter
            const s = event.text.toLowerCase(), order = rows.map((r, i) => (at + 1 + i) % rows.length), i = order.find(n => can(rows[n]) && rows[n].text.toLowerCase().startsWith(s))
            if (i !== undefined)
                at = i
        }
        return true                          // nothing below gets a key meanwhile
    }

    // a click beside it closes it, and does nothing else
    MouseArea { anchors.fill: parent; hoverEnabled: true; acceptedButtons: Qt.AllButtons; onPressed: root.close(); onWheel: {} }

    Rectangle {
        id: box

        x: Math.max(6, Math.min(root.px, root.width - width - 6))
        y: Math.max(6, Math.min(root.py, root.height - height - 6))
        width: Math.min(root.width - 12, Math.max(180, list.widest + 20, heading.visible ? Math.min(320, heading.implicitWidth + 28) : 0))
        height: Math.min(root.height - 12, list.implicitHeight + 12 + (heading.visible ? heading.height + 4 : 0))
        radius: 10
        color: root.theme.menu.background
        border.width: 1
        border.color: root.theme.menu.border

        MouseArea { anchors.fill: parent; hoverEnabled: true; acceptedButtons: Qt.AllButtons }
        Label {
            id: heading

            x: 14
            y: 8
            width: box.width - 28
            visible: root.title !== ""
            text: (root.before.length > 0 ? "\u2039  " : "") + root.title
            textFormat: Text.PlainText
            wrapMode: Text.Wrap
            color: headArea.containsMouse && root.before.length > 0 ? root.theme.colors.accent : root.theme.colors.textSecondary
            font.pixelSize: 12
            MouseArea { id: headArea; anchors.fill: parent; anchors.margins: -4; hoverEnabled: true; enabled: root.before.length > 0; cursorShape: Qt.PointingHandCursor; onClicked: root.back() }
        }
        Flickable {
            id: roll

            x: 6
            y: heading.visible ? heading.y + heading.height + 2 : 6
            width: box.width - 12
            height: box.height - y - 6
            contentHeight: list.implicitHeight
            boundsBehavior: Flickable.StopAtBounds
            interactive: contentHeight > height + 1
            clip: true

            Column {
                id: list

                readonly property real widest: { let w = 0; for (const c of children) w = Math.max(w, c.wants ?? 0); return w }

                width: parent.width
                Repeater {
                    model: root.rows
                    delegate: Item {
                        id: row

                        required property var modelData
                        required property int index
                        readonly property real wants: modelData.line ? 0 : name.implicitWidth + (hint.text !== "" ? hint.implicitWidth + 22 : 0) + 48

                        width: list.width
                        height: modelData.line ? 9 : 30
                        opacity: modelData.off ? 0.4 : 1
                        Accessible.role: modelData.line ? Accessible.Separator : Accessible.MenuItem
                        Accessible.name: modelData.text ?? ""
                        Accessible.onPressAction: root.use(index)

                        Rectangle { visible: row.modelData.line === true; anchors.verticalCenter: parent.verticalCenter; x: 6; width: parent.width - 12; height: 1; color: root.theme.colors.divider }
                        Rectangle { visible: !row.modelData.line && root.at === row.index; anchors.fill: parent; radius: 7; color: root.theme.colors.controlHover }
                        Rectangle { visible: row.modelData.color !== undefined; x: 12; anchors.verticalCenter: parent.verticalCenter; width: 11; height: 11; radius: 6; antialiasing: true; color: row.modelData.color || "transparent"; border.width: row.modelData.color ? 0 : 1.5; border.color: root.theme.colors.textSecondary }
                        Label { visible: row.modelData.color === undefined; x: 9; anchors.verticalCenter: parent.verticalCenter; text: row.modelData.glyph ?? (row.modelData.on ? "\u2713" : ""); font.family: root.theme.bar.iconFont.family; font.pixelSize: 15; color: root.theme.colors.textSecondary; Accessible.ignored: true }
                        Label {
                            id: name

                            x: 34
                            width: row.width - 34 - (hint.text !== "" ? hint.implicitWidth + 20 : 10)
                            anchors.verticalCenter: parent.verticalCenter
                            text: row.modelData.text ?? ""
                            textFormat: Text.PlainText
                            elide: Text.ElideRight
                            color: row.modelData.on ? root.theme.colors.accent : root.theme.colors.text
                            font.pixelSize: 13
                        }
                        Label { id: hint; anchors { right: parent.right; rightMargin: 10; verticalCenter: parent.verticalCenter }  text: row.modelData.rows ? "\u203a" : row.modelData.hint ?? ""; color: root.theme.colors.textTertiary; font.pixelSize: row.modelData.rows ? 15 : 11 }
                        MouseArea {
                            anchors.fill: parent
                            hoverEnabled: true
                            enabled: root.can(row.modelData)
                            cursorShape: Qt.PointingHandCursor
                            onEntered: root.at = row.index
                            onClicked: root.use(row.index)
                        }
                    }
                }
            }
        }
    }
}
