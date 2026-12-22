// winomarchy: other PCs by AnyDesk, TeamViewer, Remote Desktop, Moonlight and SSH. Click: a field for an ID, a computer name or an IP address,
// which also searches the names, and below it the favorites, the recent ones and the address book. Enter connects, Ctrl+Enter
// transfers files (AnyDesk, TeamViewer, SSH) or shows the games (Moonlight), the arrows choose, Ctrl+S saves with a name, Ctrl+D makes a
// favorite. OmarchyHelper.exe --remote popup (a shortcut in Settings > Keybindings) opens and closes the popup.
// OmarchyHelper does the work (Remote.cs).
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
    // winomarchy's words in the language chosen (Lang.cs); empty: English
    readonly property var words: {
        try {
            const path = Environment.value("LOCALAPPDATA") + "\\OmarchyHelper\\words.json"
            return FileStore.exists(path) ? JSON.parse(FileStore.read(path)) : {}
        } catch (e) {
            return {}
        }
    }
    function t(s: string): string {
        const bare = s.trim()
        return words[bare] ? s.replace(bare, () => words[bare]) : s
    }

    readonly property var theme: bar.theme
    readonly property var colors: theme.colors
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\OmarchyHelper\\"
    readonly property string helper: folder + "OmarchyHelper.exe"

    property var app: ({ programs: [], entries: [] })
    readonly property var titles: ({ anydesk: "AnyDesk", teamviewer: "TeamViewer", rdp: "RDP", moonlight: "Moonlight", ssh: "SSH" })
    readonly property string typed: field.text.trim()
    // what the list shows: the entries the typed text is found in, and connecting to what was typed, first where it can only be that
    readonly property var rows: {
        const words = typed.toLowerCase().split(/\s+/).filter(w => w !== "")
        const digits = typed.replace(/\s/g, "")
        const hits = app.entries.filter(e => {
            const text = (e.name + " " + e.alias + " " + e.id + " " + titles[e.kind]).toLowerCase()
            return words.every(w => text.includes(w)) || (/^\d+$/.test(digits) && e.id.includes(digits))
        })
        const direct = kinds(typed).map(k => ({ kind: k, id: address(k, typed), alias: "", name: "", star: false, fixed: false, book: false, recent: false, direct: true }))
            .filter(d => d.id !== "" && !app.entries.some(e => e.kind === d.kind && (e.id.toLowerCase() === d.id.toLowerCase() || (e.kind !== "rdp" && e.alias === d.id))))
        return /^\d{9,}$/.test(digits) || /[@.:]/.test(typed) ? direct.concat(hits) : hits.concat(direct)
    }
    readonly property var current: rows[list.currentIndex] ?? null
    property var saving: null                 // the entry that gets a name

    // which programs an address can be meant for: a long number is an ID, name@ad AnyDesk's, user@host for SSH
    function kinds(text: string): var {
        const all = /^[0-9][0-9 ]*$/.test(text) ? ["anydesk", "teamviewer"] : /@ad$/i.test(text) ? ["anydesk"] : text.includes("@") ? ["ssh", "anydesk"]
            : ["rdp", "ssh", "moonlight", "anydesk"]
        return titles[text.toLowerCase()] ? [] : all.filter(k => app.programs.includes(k))     // "ssh": the entries of that kind
    }

    // as Remote.cs takes it; "" for what is no address
    function address(kind: string, text: string): string {
        if (kind === "teamviewer")
            return /^[0-9]{6,12}$/.test(text.replace(/ /g, "")) ? text.replace(/ /g, "") : ""
        if (kind === "ssh")
            return /^([A-Za-z0-9_][A-Za-z0-9_.\-]{0,60}@)?[A-Za-z0-9_][A-Za-z0-9_.\-]{0,120}(:[0-9]{1,5})?$/.test(text) ? text : ""
        if (kind !== "anydesk")
            return /^[A-Za-z0-9_][A-Za-z0-9_.\-]{0,120}(:[0-9]{1,5})?$/.test(text) ? text : ""
        const s = /^[0-9][0-9 ]*$/.test(text) ? text.replace(/ /g, "") : text
        return /^[A-Za-z0-9_][A-Za-z0-9_.\-]{0,79}(@[A-Za-z0-9_.\-]{1,60})?$/.test(s) ? s : ""
    }

    // the second line of an entry
    function detail(e: var): string {
        const id = (e.kind === "moonlight" || e.kind === "ssh") && e.alias ? "" : e.id.includes("\\") ? "" : pretty(e.id)
        return [e.alias, id, e.recent ? root.t("recent") : ""].filter(s => s !== "").join("   ")
    }

    // 1234567890 -> 1 234 567 890, as AnyDesk writes it
    function pretty(id: string): string {
        return /^\d+$/.test(id) ? id.replace(/\B(?=(\d{3})+$)/g, " ") : id
    }

    function look(): void {
        const path = folder + "remote.json"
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
        process.command = [helper, "--remote"].concat(words)
        process.run()
    }

    function connect(entry: var, more: bool): void {
        if (!entry)
            return
        ask(opener, ["connect", entry.kind, entry.id].concat(more ? ["more"] : []))
        popup.close()
    }

    function open(kind: string): void {
        ask(opener, ["app", kind])
        popup.close()
    }

    function star(entry: var): void {
        if (entry && !entry.fixed)
            ask(changer, ["star", entry.kind, entry.id])
    }

    function name(entry: var): void {
        if (!entry)
            return
        saving = entry
        label.text = entry.name
        label.forceActiveFocus()
        label.selectAll()
    }

    function save(): void {
        if (label.text.trim() !== "")
            ask(changer, ["save", saving.kind, saving.id, label.text.trim()])
        saving = null
        field.text = ""
        field.forceActiveFocus()
    }

    function show(): void {
        if (popup.visible)
            return
        ask(stater, ["state"])
        look()
        saving = null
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

    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: "Remote PCs"
    Accessible.onPressAction: show()

    Component.onCompleted: ask(stater, ["state"])
    Component.onDestruction: popup.hide()

    Timer {
        interval: 300
        repeat: true
        running: popup.visible          // nothing of it is on the bar
        triggeredOnStart: true
        onTriggered: root.look()
    }

    // the keys "OmarchyHelper.exe --remote popup" presses (Remote.cs), with and without Win still held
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
    Process { id: importer; command: [root.helper, "--remote", "import"] }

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
        onClicked: root.toggle()
    }

    ToolTip {
        popupType: Popup.Window
        visible: area.containsMouse && !popup.visible
        delay: 400
        text: root.t("Remote PCs: AnyDesk, TeamViewer, RDP, Moonlight, SSH")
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

        title: "Remote PCs"
        width: root.words["Ask"] ? 690 : 610                // German is longer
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

            Shortcut { sequence: "Ctrl+S"; enabled: popup.visible && !root.saving; onActivated: root.name(root.current) }
            Shortcut { sequence: "Ctrl+D"; enabled: popup.visible && !root.saving; onActivated: root.star(root.current) }

            ColumnLayout {
                id: content

                width: parent.width
                spacing: 0

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 8

                    Label { Layout.fillWidth: true; text: root.t("Remote"); color: root.colors.text; font.pixelSize: 16; font.weight: 600 }
                    Label { text: root.t("Enter: connect") + (!root.current || root.current.kind === "rdp" || root.current.id.startsWith("putty:") ? "" : root.current.kind === "moonlight" ? root.t("   Ctrl+Enter: games") : root.t("   Ctrl+Enter: files")) + root.t("   Ctrl+S: save   Ctrl+D: favorite"); color: root.colors.textTertiary; font.pixelSize: 12 }
                }

                TextField {
                    id: field

                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    placeholderText: root.t("Name, computer, IP address or ID")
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
                    visible: root.saving !== null
                    spacing: 10

                    Label { text: root.saving ? root.titles[root.saving.kind] : ""; color: root.colors.textSecondary; font.pixelSize: 12 }
                    TextField {
                        id: label

                        Layout.fillWidth: true
                        placeholderText: root.t("Name; Enter saves")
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

                    // clear of the popup's border, which the rows would cover
                    Layout.fillWidth: true
                    Layout.leftMargin: 6
                    Layout.rightMargin: 6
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
                        radius: 4
                        color: chosen ? root.colors.control : "transparent"
                        border.width: chosen ? 1 : 0
                        border.color: root.colors.accent

                        MouseArea {
                            id: rowArea
                            anchors.fill: parent
                            hoverEnabled: true
                            cursorShape: Qt.PointingHandCursor
                            onPositionChanged: list.currentIndex = row.index
                            onClicked: root.connect(row.modelData, false)
                        }

                        RowLayout {
                            anchors { fill: parent; leftMargin: 8; rightMargin: 10 }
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
                                    text: row.modelData.direct ? root.titles[row.modelData.kind] + root.t(": connect to ") + root.pretty(row.modelData.id) : row.modelData.name || (row.modelData.kind === "rdp" ? "" : row.modelData.alias) || root.pretty(row.modelData.id)
                                    textFormat: Text.PlainText
                                    elide: Text.ElideRight
                                    color: root.colors.text
                                }
                                Label {
                                    Layout.fillWidth: true
                                    visible: !row.modelData.direct
                                    text: root.detail(row.modelData)
                                    textFormat: Text.PlainText
                                    elide: Text.ElideRight
                                    color: root.colors.textTertiary
                                    font.pixelSize: 11
                                }
                            }
                            Action { visible: row.chosen && row.modelData.kind !== "rdp" && !row.modelData.id.startsWith("putty:") && !(row.modelData.direct && row.modelData.kind === "moonlight"); text: row.modelData.kind === "moonlight" ? root.t("Games") : root.t("Files"); onPressed: root.connect(row.modelData, true) }
                            Action { visible: row.chosen; text: row.modelData.book ? root.t("Rename") : root.t("Save"); onPressed: root.name(row.modelData) }
                            Action { visible: row.chosen && row.modelData.book; text: root.t("Remove"); onPressed: root.ask(changer, ["remove", row.modelData.kind, row.modelData.id]) }
                            Label { visible: !row.modelData.direct; text: root.titles[row.modelData.kind]; color: root.colors.textTertiary; font.pixelSize: 11 }
                        }
                    }
                }

                Label {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    visible: list.count === 0
                    text: root.typed === "" ? root.t("No PCs yet. Type a name, an IP address or an ID and press Enter.") : root.t("Nothing found")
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
                        text: root.t("Import CSV")
                        onPressed: { importer.run(); popup.close() }
                    }
                    Row {
                        anchors { right: parent.right; rightMargin: 14; verticalCenter: parent.verticalCenter }
                        spacing: 14
                        Repeater {
                            model: root.app.programs.filter(p => p !== "ssh")
                            delegate: Action {
                                required property string modelData
                                text: root.titles[modelData]
                                onPressed: root.open(modelData)
                            }
                        }
                    }
                }
            }
        }
    }
}