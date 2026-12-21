// winomarchy: AnyDesk. Click: a field for an ID or alias, which also searches the names, and below it the favorites, the
// recent sessions and the address book. Enter connects, Ctrl+Enter transfers files, the arrows choose, Ctrl+S saves with a
// name, Ctrl+D makes a favorite. Right-click: AnyDesk itself. OmarchyHelper.exe --anydesk popup (a shortcut in Settings >
// Keybindings) opens and closes the popup. OmarchyHelper does the work (AnyDesk.cs). Hidden where AnyDesk is not installed.
pragma ComponentBehavior: Bound

import QtQuick
import QtQuick.Controls
import QtQuick.Layouts
import Yasb
import Yasb.Bar
import Yasb.Common

Item {
    id: root

    required property BarBase bar
    readonly property var theme: bar.theme
    readonly property var colors: theme.colors
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\OmarchyHelper\\"
    readonly property string helper: folder + "OmarchyHelper.exe"

    property var app: ({ installed: false, entries: [] })
    readonly property string typed: field.text.trim()
    readonly property string wanted: address(typed)
    // what the list shows: whom the typed text means, then the entries it is found in
    readonly property var rows: {
        const words = typed.toLowerCase().split(/\s+/).filter(w => w !== "")
        const digits = typed.replace(/\s/g, "")
        const hits = app.entries.filter(e => {
            const text = (e.name + " " + e.alias + " " + e.id).toLowerCase()
            return words.every(w => text.includes(w)) || (/^\d+$/.test(digits) && e.id.includes(digits))
        })
        const known = app.entries.some(e => e.id === wanted || (e.alias !== "" && e.alias === wanted))
        const direct = wanted !== "" && !known && (hits.length === 0 || /^\d{9,}$/.test(wanted) || /[@.]/.test(wanted))
        return direct ? [{ id: wanted, alias: "", name: "", star: false, fixed: false, book: false, recent: false, direct: true }].concat(hits) : hits
    }
    readonly property var current: rows[list.currentIndex] ?? null
    property string saving: ""                // the ID that gets a name

    // as AnyDesk.cs takes it; "" for what is no ID, alias or IP address
    function address(text: string): string {
        const s = /^[0-9][0-9 ]*$/.test(text) ? text.replace(/ /g, "") : text
        return /^[A-Za-z0-9_][A-Za-z0-9_.\-]{0,79}(@[A-Za-z0-9_.\-]{1,60})?$/.test(s) ? s : ""
    }

    // 1234567890 -> 1 234 567 890, as AnyDesk writes it
    function pretty(id: string): string {
        return /^\d+$/.test(id) ? id.replace(/\B(?=(\d{3})+$)/g, " ") : id
    }

    function look(): void {
        const path = folder + "anydesk.json"
        try {
            const text = FileStore.exists(path) ? FileStore.read(path) : ""
            const a = text === "" ? null : JSON.parse(text)
            if (a && JSON.stringify(a) !== JSON.stringify(app))
                app = a
        } catch (e) {
            // half written: next time
        }
    }

    function ask(process: var, words: var): void {
        process.command = [helper, "--anydesk"].concat(words)
        process.run()
    }

    function connect(entry: var, files: bool): void {
        if (!entry)
            return
        ask(opener, files ? ["connect", entry.id, "files"] : ["connect", entry.id])
        popup.close()
    }

    function star(entry: var): void {
        if (entry && !entry.fixed)
            ask(changer, ["star", entry.id])
    }

    function name(entry: var): void {
        if (!entry)
            return
        saving = entry.id
        label.text = entry.name
        label.forceActiveFocus()
        label.selectAll()
    }

    function save(): void {
        if (label.text.trim() !== "")
            ask(changer, ["save", saving, label.text.trim()])
        saving = ""
        field.text = ""
        field.forceActiveFocus()
    }

    function show(): void {
        if (popup.visible)
            return
        ask(stater, ["state"])
        look()
        saving = ""
        field.text = ""
        list.currentIndex = 0
        place()
        popup.open()
        Qt.callLater(() => field.forceActiveFocus())
    }

    function toggle(): void {
        if (popup.visible)
            popup.close()
        else
            show()
    }

    function place(): void {
        popup.place(root, bar.edge, theme.popup.gap, "center")
    }

    onTypedChanged: list.currentIndex = 0

    implicitWidth: app.installed ? icon.implicitWidth : 0
    implicitHeight: icon.implicitHeight
    visible: app.installed
    Accessible.role: Accessible.Button
    Accessible.name: "AnyDesk"
    Accessible.onPressAction: show()

    Component.onCompleted: ask(stater, ["state"])
    Component.onDestruction: popup.hide()

    Timer {
        interval: popup.visible ? 300 : 4000
        repeat: true
        running: true
        triggeredOnStart: true
        onTriggered: root.look()
    }

    // the keys "OmarchyHelper.exe --anydesk popup" presses (AnyDesk.cs), with and without Win still held
    Hotkey {
        keys: "ctrl+shift+f18"
        screen: "active"
        onActivated: root.toggle()
    }
    Hotkey {
        keys: "win+ctrl+shift+f18"
        screen: "active"
        onActivated: root.toggle()
    }

    Process { id: stater }
    Process { id: opener }
    Process { id: changer }
    Process { id: importer; command: [root.helper, "--anydesk", "import"] }
    Process { id: program; command: [root.helper, "--anydesk", "app"] }

    Connections {
        target: root.Window.window
        function onVisibleChanged() {
            if (!root.Window.window?.visible)
                popup.hide()
        }
    }

    Connections {
        target: popup
        function onHeightChanged() {
            if (popup.visible)
                root.place()
        }
    }

    Label {
        id: icon

        anchors.verticalCenter: parent.verticalCenter
        text: "\uDB82\uDCB9"
        font.family: root.theme.bar.iconFont.family
        font.pixelSize: root.theme.bar.iconFont.pixelSize
        color: area.containsMouse || popup.visible ? root.colors.accent : root.colors.text
    }

    MouseArea {
        id: area

        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        acceptedButtons: Qt.LeftButton | Qt.RightButton
        onClicked: mouse => {
            if (mouse.button === Qt.RightButton)
                program.run()
            else
                root.toggle()
        }
    }

    ToolTip {
        popupType: Popup.Window
        visible: area.containsMouse && !popup.visible
        delay: 400
        text: "AnyDesk: connect; right-click: open it"
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }

    component Action: Label {
        id: action

        signal pressed

        color: actionArea.containsMouse ? root.colors.text : root.colors.textSecondary
        font.pixelSize: 12
        MouseArea {
            id: actionArea
            anchors.fill: parent
            anchors.margins: -5
            hoverEnabled: true
            cursorShape: Qt.PointingHandCursor
            onClicked: action.pressed()
        }
    }

    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "AnyDesk"
        width: 480
        height: content.implicitHeight
        anchor: root
        font.family: root.theme.popup.font.family
        font.pixelSize: 13
        theme: root.theme
        backdropItem: surface
        enter: NumberAnimation { target: popup; property: "reveal"; to: 1; duration: root.theme.popup.openDuration; easing.type: Easing.OutCubic }
        exit: NumberAnimation { target: popup; property: "reveal"; to: 0; duration: root.theme.popup.closeDuration; easing.type: Easing.InCubic }
        onVisibleChanged: { if (!visible) reveal = 0 }

        Rectangle {
            id: surface

            anchors.fill: parent
            radius: root.theme.popup.radius
            color: root.theme.popup.background
            border.width: 1
            border.color: root.theme.popup.border
            opacity: popup.reveal

            Shortcut { sequence: "Ctrl+S"; enabled: popup.visible && root.saving === ""; onActivated: root.name(root.current) }
            Shortcut { sequence: "Ctrl+D"; enabled: popup.visible && root.saving === ""; onActivated: root.star(root.current) }

            ColumnLayout {
                id: content

                width: parent.width
                spacing: 0

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 8

                    Label { Layout.fillWidth: true; text: "AnyDesk"; color: root.colors.text; font.pixelSize: 16; font.weight: 600 }
                    Label { text: "Enter: connect   Ctrl+Enter: files"; color: root.colors.textTertiary; font.pixelSize: 12 }
                }

                TextField {
                    id: field

                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    placeholderText: "ID, alias or name"
                    color: root.colors.text
                    placeholderTextColor: root.colors.textTertiary
                    selectByMouse: true
                    padding: 9
                    font.pixelSize: 14
                    background: Rectangle {
                        radius: 4
                        color: root.colors.control
                        border.width: 1
                        border.color: field.activeFocus ? root.colors.accent : root.colors.divider
                    }
                    Keys.onPressed: event => {
                        if (event.key === Qt.Key_Return || event.key === Qt.Key_Enter)
                            root.connect(root.current, (event.modifiers & Qt.ControlModifier) !== 0)
                        else if (event.key === Qt.Key_Down)
                            list.incrementCurrentIndex()
                        else if (event.key === Qt.Key_Up)
                            list.decrementCurrentIndex()
                        else
                            return
                        event.accepted = true
                    }
                }

                // a name for an ID
                RowLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 8
                    visible: root.saving !== ""
                    spacing: 10

                    Label { text: root.pretty(root.saving); color: root.colors.textSecondary; font.pixelSize: 12 }
                    TextField {
                        id: label

                        Layout.fillWidth: true
                        placeholderText: "Name; Enter saves"
                        color: root.colors.text
                        placeholderTextColor: root.colors.textTertiary
                        selectByMouse: true
                        padding: 7
                        background: Rectangle {
                            radius: 4
                            color: root.colors.control
                            border.width: 1
                            border.color: label.activeFocus ? root.colors.accent : root.colors.divider
                        }
                        onAccepted: root.save()
                    }
                }

                ListView {
                    id: list

                    Layout.fillWidth: true
                    Layout.topMargin: 10
                    Layout.bottomMargin: 8
                    Layout.preferredHeight: Math.min(10 * 40, count * 40)
                    visible: count > 0
                    clip: true
                    boundsBehavior: Flickable.StopAtBounds
                    model: root.rows
                    ScrollBar.vertical: ScrollBar { policy: list.count > 10 ? ScrollBar.AlwaysOn : ScrollBar.AlwaysOff }

                    delegate: Rectangle {
                        id: row

                        required property var modelData
                        required property int index
                        readonly property bool chosen: ListView.isCurrentItem

                        width: ListView.view.width
                        height: 40
                        color: chosen ? root.colors.control : "transparent"

                        MouseArea {
                            id: rowArea
                            anchors.fill: parent
                            hoverEnabled: true
                            cursorShape: Qt.PointingHandCursor
                            onPositionChanged: list.currentIndex = row.index
                            onClicked: root.connect(row.modelData, false)
                        }

                        RowLayout {
                            anchors { fill: parent; leftMargin: 14; rightMargin: 16 }
                            spacing: 12

                            Action {
                                text: row.modelData.star ? "\uDB81\uDCCE" : "\uDB81\uDCD2"
                                font.family: root.theme.bar.iconFont.family
                                font.pixelSize: 15
                                visible: !row.modelData.direct
                                color: row.modelData.star ? root.colors.accent : root.colors.textTertiary
                                onPressed: root.star(row.modelData)
                            }
                            ColumnLayout {
                                Layout.fillWidth: true
                                spacing: 0

                                Label {
                                    Layout.fillWidth: true
                                    text: row.modelData.direct ? "Connect to " + root.pretty(row.modelData.id) : row.modelData.name || row.modelData.alias || root.pretty(row.modelData.id)
                                    textFormat: Text.PlainText
                                    elide: Text.ElideRight
                                    color: root.colors.text
                                }
                                Label {
                                    Layout.fillWidth: true
                                    visible: !row.modelData.direct
                                    text: (row.modelData.alias ? row.modelData.alias + "   " : "") + root.pretty(row.modelData.id) + (row.modelData.recent ? "   recent" : "")
                                    textFormat: Text.PlainText
                                    elide: Text.ElideRight
                                    color: root.colors.textTertiary
                                    font.pixelSize: 11
                                }
                            }
                            Action { visible: row.chosen; text: "Files"; onPressed: root.connect(row.modelData, true) }
                            Action { visible: row.chosen; text: row.modelData.book ? "Rename" : "Save"; onPressed: root.name(row.modelData) }
                            Action { visible: row.chosen && row.modelData.book; text: "Remove"; onPressed: root.ask(changer, ["remove", row.modelData.id]) }
                        }
                    }
                }

                Label {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    visible: list.count === 0
                    text: root.typed === "" ? "No favorites or recent sessions yet. Type an ID and press Enter." : "Nothing found"
                    color: root.colors.textTertiary
                    wrapMode: Text.Wrap
                }

                Rectangle {
                    Layout.fillWidth: true
                    Layout.leftMargin: 1
                    Layout.rightMargin: 1
                    Layout.bottomMargin: 1
                    implicitHeight: 34
                    color: root.colors.backgroundSecondary

                    Action {
                        anchors { left: parent.left; leftMargin: 14; verticalCenter: parent.verticalCenter }
                        text: "Import CSV"
                        onPressed: { importer.run(); popup.close() }
                    }
                    Label { anchors.centerIn: parent; text: "Ctrl+S: save   Ctrl+D: favorite"; color: root.colors.textTertiary; font.pixelSize: 12 }
                    Action {
                        anchors { right: parent.right; rightMargin: 14; verticalCenter: parent.verticalCenter }
                        text: "Open AnyDesk"
                        onPressed: { program.run(); popup.close() }
                    }
                }
            }
        }
    }
}