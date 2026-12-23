// winomarchy: ask an AI. Click: a field for the question and a button per service switched on in Settings > AI. Enter
// answers in the popup (a command line tool, Settings > AI), Ctrl+Enter asks the default service; without such a tool Enter does. Ctrl+Tab: Enter asks the next one. Ctrl+M: its models, Ctrl+R: the last question again, e.g. with another one. Tab: between question and answer. Right-click: the default service without a question. Middle-click: Settings > AI. Ctrl+N: a new conversation, Ctrl+L: hides the answers. OmarchyHelper.exe --ai popup (a shortcut in Settings > Keybindings) opens and closes the popup.
// OmarchyHelper opens them (AiLaunch.cs, Ai.cs): web pages with the question in them, apps, command line tools.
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

    property var state: ({ "default": "", answer: "", providers: [] })
    readonly property var standard: state.providers.find(p => p.id === state["default"]) ?? null
    readonly property var answerers: state.providers.filter(p => p.answers)
    readonly property var answerer: state.providers.find(p => p.id === state.answer) ?? null
    // whom Enter asks: the tool that answers here, else the default service; Ctrl+Tab goes through the buttons
    property var choice: null
    readonly property var targets: answerers.map(p => ({ id: p.id, here: true })).concat(state.providers.map(p => ({ id: p.id, here: false })))
    readonly property var target: targets.find(t => choice && t.id === choice.id && t.here === choice.here)
        ?? (answerer ? { id: answerer.id, here: true } : standard ? { id: standard.id, here: false } : null)

    // the command line tool that is asked, with its models and how long it thinks; null for a web page or an app
    readonly property var tool: state.providers.find(p => target !== null && p.id === target.id && (p.models ?? []).length > 0) ?? null
    // two choices on their own: for answers here, and for the tool in a terminal
    readonly property string kept: target?.here ? "" : "terminal_"
    readonly property string modelId: tool?.[kept + "model"] ?? ""
    readonly property string effort: tool?.[kept + "effort"] ?? ""
    readonly property var model: tool ? tool.models.find(m => m.id === modelId) ?? { id: modelId, name: modelId } : null
    property bool choosing: false             // the models are shown
    property string stale: ""                 // ai.json as it was when something was changed here

    // the conversation, until Ctrl+N: by, question, state (running, done, stopped, failed; "": none), text, and the ones
    // before, of which those from number "from" on are shown (AiLaunch.cs)
    readonly property var nothing: ({ by: "", question: "", state: "", text: "", before: [], from: 0 })
    property var answer: nothing
    property string old: ""                   // the file as it was when something was asked for: not yet the reply
    property bool mine: false                 // asked in this popup, not on the other monitor's bar
    readonly property var earlier: (answer.before ?? []).slice(answer.from ?? 0)
    readonly property bool asked: answer.state !== "" || earlier.length > 0
    readonly property string above: earlier.map(t => "> " + t.question + "\n\n" + t.text + "\n\n\n").join("")
    readonly property string intro: answer.state === "" ? "" : "> " + answer.question + "\n\n"
    readonly property string whole: above + intro + answer.text
    readonly property bool thinking: answer.state === "running"

    function read(name: string): var {
        try {
            const path = folder + name
            const text = FileStore.exists(path) ? FileStore.read(path) : ""
            return text === "" ? null : JSON.parse(text)
        } catch (e) {
            return null             // half written: next time
        }
    }

    // like read, but null too when the file is as it was the last time: a long conversation is not worked through again and again
    property var seen: ({})
    function fresh(name: string): var {
        const path = folder + name
        const text = FileStore.exists(path) ? FileStore.read(path) : ""
        if (text === "" || text === seen[name])
            return null
        try {
            const value = JSON.parse(text)
            seen[name] = text
            return value
        } catch (e) {
            return null             // half written: next time
        }
    }

    // The question goes to the helper in a file, not on its command line, which other programs can read.
    function hand(what: string, id: string, q: string): var {
        return FileStore.write(folder + "ai-question.txt", q) ? [what + "-file", id] : [what, id, q]
    }

    function look(): void {
        const s = fresh("ai.json")
        if (s && JSON.stringify(s) !== stale && JSON.stringify(s) !== JSON.stringify(state)) {
            stale = ""
            state = s
        }
        const a = fresh("ai-answer.json")
        if (a && a.at !== old && a.at !== answer.at) {
            if (mine && a.state === "failed" && field.text === "")
                field.text = a.question             // to try again
            if (a.state !== "running")
                mine = false
            old = ""
            answer = a
        }
    }

    function ask(words: var): void {
        const p = words[0] === "state" ? stater : words[0].startsWith("answer") || words[0] === "again" ? answering : opener
        p.command = [helper, "--ai"].concat(words)
        p.run()
    }

    // the answer of a command line tool, in the popup
    function answerWith(id: string): void {
        const q = field.text.trim()
        if (q === "" || id === "" || thinking)
            return
        const before = (answer.before ?? []).slice()
        if (answer.text !== "" && answer.state !== "failed")
            before.push({ by: answer.by, question: answer.question, text: answer.text })
        old = (read("ai-answer.json") ?? {}).at ?? ""
        mine = true
        answer = { by: (state.providers.find(p => p.id === id) ?? {}).name ?? "", question: q, state: "running", text: "", before: before, from: answer.from ?? 0 }
        ask(hand("answer", id, q))
        field.text = ""
        field.forceActiveFocus()
    }

    // the last question once more, in place of its answer
    function again(): void {
        const id = target?.here ? target.id : answerer?.id ?? ""
        if (id === "" || thinking || answer.state === "")
            return
        old = (read("ai-answer.json") ?? {}).at ?? ""
        mine = true
        answer = Object.assign({}, answer, { by: state.providers.find(p => p.id === id)?.name ?? "", state: "running", text: "" })
        ask(["again", id])
        field.forceActiveFocus()
    }

    // the conversation goes on in a terminal, with the tool that answers here
    function onward(): void {
        const id = target?.here ? target.id : answerer?.id ?? ""
        if (id === "" || thinking || !asked)
            return
        const q = field.text.trim()
        ask(q === "" ? ["continue", id] : hand("continue", id, q))
        field.text = ""
        popup.close()
    }

    // what: "model" or "effort". Shown at once; the helper keeps it for the next time
    function set(what: string, value: string): void {
        if (!tool)
            return
        const id = tool.id
        stale = JSON.stringify(read("ai.json") ?? {})
        state = Object.assign({}, state, { providers: state.providers.map(p => p.id === id ? Object.assign({}, p, { [kept + what]: value }) : p) })
        setter.command = [helper, "--ai", (kept === "" ? "" : "terminal-") + what, id].concat(value === "" ? [] : [value])
        setter.run()
        field.forceActiveFocus()
    }

    // the answers out of sight (Ctrl+L); or forgotten, for a new conversation (Ctrl+N)
    function clear(): void {
        leave(clearer)
    }

    function renew(): void {
        leave(renewer)
    }

    function leave(how: var): void {
        old = (read("ai-answer.json") ?? {}).at ?? ""
        mine = false
        answer = nothing
        how.run()
        field.forceActiveFocus()
    }

    function step(by: int): void {
        const n = targets.length
        if (n > 0)
            choice = targets[(Math.max(0, targets.findIndex(t => isTarget(t.id, t.here))) + by + n) % n]
        field.forceActiveFocus()
    }

    // Tab in the question or the answer: the other one; with Ctrl: whom Enter asks
    function tabbed(event: var): bool {
        if (event.key !== Qt.Key_Tab && event.key !== Qt.Key_Backtab)
            return false
        if (event.modifiers & Qt.ControlModifier)
            step(event.key === Qt.Key_Backtab || event.modifiers & Qt.ShiftModifier ? -1 : 1)
        else if (field.activeFocus && asked)
            reply.forceActiveFocus()
        else
            field.forceActiveFocus()
        event.accepted = true
        return true
    }

    function isTarget(id: string, here: bool): bool {
        return target !== null && target.id === id && target.here === here
    }

    // the question to a service, or none
    function send(id: string): void {
        const q = field.text.trim()
        ask(q === "" ? ["open", id] : hand("open", id, q))
        field.text = ""
        popup.close()
    }

    function place(): void {
        popup.place(root, bar.edge, theme.popup.gap, "center")
    }

    function show(): void {
        if (popup.visible)
            return
        choice = null
        choosing = false
        ask(["state"])
        look()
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

    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: "AI"
    Accessible.onPressAction: show()

    Component.onCompleted: ask(["state"])
    Component.onDestruction: popup.hide()

    Timer {
        // nothing of it is on the bar: only while it can be seen, or an answer is on its way
        interval: popup.visible ? 300 : 1000
        repeat: true
        running: popup.visible || root.thinking
        triggeredOnStart: true
        onTriggered: root.look()
    }

    // the keys "OmarchyHelper.exe --ai popup" presses (AiLaunch.cs), with and without Win still held; on the monitor in use
    Hotkey {
        keys: "ctrl+shift+f19"
        screen: "active"
        onActivated: root.toggle()
    }
    Hotkey {
        keys: "win+ctrl+shift+f19"
        screen: "active"
        onActivated: root.toggle()
    }

    Process { id: stater }
    Process { id: opener }
    Process { id: answering }
    Process { id: setter }
    Process { id: stopper; command: [root.helper, "--ai", "stop"] }
    Process { id: clearer; command: [root.helper, "--ai", "clear"] }
    Process { id: renewer; command: [root.helper, "--ai", "new"] }
    Process { id: settings; command: [root.folder + "OmarchySettings.exe", "--page", "ai"] }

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
        text: "\uDB85\uDF19"
        font.family: root.theme.bar.iconFont.family
        font.pixelSize: root.theme.bar.iconFont.pixelSize
        color: area.containsMouse || popup.visible ? root.colors.accent : root.colors.text
    }

    MouseArea {
        id: area

        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        acceptedButtons: Qt.LeftButton | Qt.RightButton | Qt.MiddleButton
        onClicked: mouse => {
            if (mouse.button === Qt.RightButton) {
                if (root.standard)
                    root.ask(["open", root.standard.id])
            } else if (mouse.button === Qt.MiddleButton) {
                settings.start()
            } else {
                root.toggle()
            }
        }
    }

    ToolTip {
        popupType: Popup.Window
        visible: area.containsMouse && !popup.visible
        delay: 400
        text: root.standard ? root.t("Ask ") + root.standard.name + root.t("; right-click: open it") : root.t("AI: Settings > AI")
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }

    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "AI"
        width: 640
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

            Shortcut {
                sequence: "Ctrl+L"
                enabled: popup.visible && root.asked && !root.thinking
                onActivated: root.clear()
            }
            Shortcut {
                sequence: "Ctrl+M"
                enabled: popup.visible && root.tool !== null
                onActivated: root.choosing = !root.choosing
            }
            Shortcut {
                sequence: "Ctrl+R"
                enabled: popup.visible && root.asked && !root.thinking
                onActivated: root.again()
            }
            Shortcut {
                sequence: "Ctrl+T"
                enabled: popup.visible && root.asked && !root.thinking && root.answerers.length > 0
                onActivated: root.onward()
            }
            Shortcut {
                sequence: "Ctrl+N"
                enabled: popup.visible
                onActivated: root.renew()
            }

            ColumnLayout {
                id: content

                width: parent.width
                spacing: 0

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 8

                    Label {
                        Layout.fillWidth: true
                        text: root.t("Ask")
                        color: root.colors.text
                        font.pixelSize: 16
                        font.weight: 600
                    }
                    Label {
                        text: (root.targets.length > 1 ? root.t("Ctrl+Tab: switch   ") : "")
                            + (!root.target ? "" : root.t("Enter: ") + (root.target.here ? root.t("answer here") : root.state.providers.find(p => p.id === root.target.id)?.name ?? ""))
                            + (root.standard && !root.isTarget(root.standard.id, false) ? root.t("   Ctrl+Enter: ") + root.standard.name : "")
                        color: root.colors.textTertiary
                        font.pixelSize: 12
                    }
                }

                ScrollView {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.preferredHeight: Math.min(150, Math.max(64, field.implicitHeight))

                    TextArea {
                        id: field

                        wrapMode: TextEdit.Wrap
                        placeholderText: root.t("Ask anything. Shift+Enter: new line")
                        color: root.colors.text
                        placeholderTextColor: root.colors.textTertiary
                        selectByMouse: true
                        font.pixelSize: 13
                        background: Rectangle {
                            radius: 4
                            color: root.colors.control
                            border.width: 1
                            border.color: field.activeFocus ? root.colors.accent : root.colors.divider
                        }
                        Keys.onPressed: event => {
                            if (root.tabbed(event))
                                return
                            if ((event.key === Qt.Key_Return || event.key === Qt.Key_Enter) && !(event.modifiers & Qt.ShiftModifier)) {
                                if (event.modifiers & Qt.ControlModifier) {
                                    if (root.standard)
                                        root.send(root.standard.id)
                                } else if (root.target) {
                                    if (root.target.here)
                                        root.answerWith(root.target.id)
                                    else
                                        root.send(root.target.id)
                                }
                                event.accepted = true
                            }
                        }
                    }
                }

                Flow {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.topMargin: 10
                    spacing: 6

                    Repeater {
                        model: root.state.providers

                        delegate: Button {
                            required property var modelData

                            text: root.t(modelData.name)
                            highlighted: root.isTarget(modelData.id, false)
                            ToolTip.visible: hovered
                            ToolTip.delay: 600
                            ToolTip.text: modelData.kind === "cli" ? root.t("Opens in a terminal") : modelData.kind === "app" ? root.t("The app; the question goes to the clipboard")
                                : modelData.fills ? root.t("Opens the page with the question") : root.t("Opens the page; the question goes to the clipboard")
                            onClicked: root.send(modelData.id)
                        }
                    }
                }

                // answers here: one button per tool that can
                RowLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 10
                    visible: root.answerers.length > 0
                    spacing: 6

                    Label { text: root.t("Answer here:"); color: root.colors.textSecondary; font.pixelSize: 12 }
                    Repeater {
                        model: root.answerers

                        delegate: Button {
                            required property var modelData

                            text: root.t(modelData.name)
                            enabled: !root.thinking
                            highlighted: root.isTarget(modelData.id, true)
                            onClicked: {
                                root.choice = { id: modelData.id, here: true }
                                root.answerWith(modelData.id)
                                field.forceActiveFocus()
                            }
                        }
                    }
                    Item { Layout.fillWidth: true }
                }

                // the model of the one that is asked, and how long it thinks
                RowLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 10
                    visible: root.tool !== null
                    spacing: 6

                    Label { text: root.t(root.tool?.id === "sbx" ? "Profile or agent:" : root.kept === "" ? "Model:" : "Terminal model:"); color: root.colors.textSecondary; font.pixelSize: 12 }
                    Button {
                        text: root.t(root.model?.name ?? "") + (root.choosing ? "  \u25B4" : "  \u25BE")
                        enabled: !root.thinking
                        onClicked: root.choosing = !root.choosing
                    }
                    Label { Layout.leftMargin: 8; visible: (root.tool?.efforts ?? []).length > 0; text: root.t("Thinking:"); color: root.colors.textSecondary; font.pixelSize: 12 }
                    Button {
                        visible: (root.tool?.efforts ?? []).length > 0
                        enabled: !root.thinking
                        text: root.t(root.effort || "default")
                        ToolTip.visible: hovered
                        ToolTip.delay: 600
                        ToolTip.text: root.t("Click: more, right to the most, then its own again")
                        onClicked: root.set("effort", root.tool.efforts[(root.tool.efforts.indexOf(root.effort) + 1) % root.tool.efforts.length])
                    }
                    Label {
                        Layout.fillWidth: true
                        Layout.minimumWidth: 0
                        Layout.preferredWidth: 0
                        horizontalAlignment: Text.AlignRight
                        elide: Text.ElideRight
                        text: root.t("Ctrl+M: models")
                        color: root.colors.textTertiary
                        font.pixelSize: 12
                    }
                }
                Flow {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 12
                    visible: root.choosing && root.tool !== null
                    spacing: 6

                    Repeater {
                        model: root.choosing && root.tool ? root.tool.models : []

                        delegate: Button {
                            required property var modelData

                            text: root.t(modelData.name)
                            highlighted: modelData.id === root.modelId
                            ToolTip.visible: hovered && modelData.hint !== ""
                            ToolTip.delay: 400
                            ToolTip.text: root.t(modelData.hint)
                            onClicked: {
                                root.set("model", modelData.id)
                                root.choosing = false
                            }
                        }
                    }
                }

                ColumnLayout {
                    id: answerBox

                    // as tall as the answer, up to what the screen has left: 90 is the line above it, the margins and the footer
                    readonly property real room: Math.min(Screen.height, Screen.desktopAvailableHeight) - root.bar.height - root.theme.popup.gap - 16 - y - 90

                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 10
                    visible: root.asked
                    spacing: 6

                    RowLayout {
                        Layout.fillWidth: true

                        Label {
                            Layout.fillWidth: true
                            Layout.minimumWidth: 0
                            Layout.preferredWidth: 0
                            elide: Text.ElideRight
                            text: root.thinking ? root.answer.by + root.t(" is thinking...") : root.answer.state === "failed" ? root.answer.by + root.t(": that did not work")
                                : root.answer.state === "stopped" ? root.t("Stopped") : root.answer.by
                            color: root.answer.state === "failed" ? root.colors.critical : root.colors.textSecondary
                            font.pixelSize: 12
                        }
                        Label {
                            Layout.rightMargin: 10
                            text: reply.activeFocus ? root.t("Tab: question") : root.t("Tab: answer")
                            color: root.colors.textTertiary
                            font.pixelSize: 12
                        }
                        Label {
                            Layout.rightMargin: 10
                            text: root.t("Ctrl+R: again")
                            visible: !root.thinking && root.answer.state !== ""
                            color: againArea.containsMouse ? root.colors.text : root.colors.accent
                            font.pixelSize: 12
                            MouseArea { id: againArea; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: root.again() }
                        }
                        Label {
                            Layout.rightMargin: 10
                            text: root.t("Ctrl+L: clear")
                            visible: !root.thinking
                            color: clearArea.containsMouse ? root.colors.text : root.colors.accent
                            font.pixelSize: 12
                            MouseArea { id: clearArea; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: root.clear() }
                        }
                        Label {
                            Layout.rightMargin: 10
                            text: root.t("Ctrl+T: terminal")
                            visible: !root.thinking && root.answerers.length > 0
                            color: onArea.containsMouse ? root.colors.text : root.colors.accent
                            font.pixelSize: 12
                            ToolTip.visible: onArea.containsMouse
                            ToolTip.delay: 600
                            ToolTip.text: root.t("Goes on in a terminal; saved in Documents > AI conversations")
                            MouseArea { id: onArea; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: root.onward() }
                        }
                        Label {
                            text: root.thinking ? root.t("Stop") : root.t("Copy")
                            visible: root.thinking || root.answer.text !== ""
                            color: actArea.containsMouse ? root.colors.text : root.colors.accent
                            font.pixelSize: 12
                            MouseArea {
                                id: actArea
                                anchors.fill: parent
                                anchors.margins: -5
                                hoverEnabled: true
                                cursorShape: Qt.PointingHandCursor
                                onClicked: {
                                    if (root.thinking) {
                                        stopper.run()
                                    } else {
                                        const at = reply.cursorPosition
                                        reply.select(root.above.length + root.intro.length, reply.length)
                                        reply.copy()
                                        reply.deselect()
                                        reply.cursorPosition = at
                                    }
                                }
                            }
                        }
                    }
                    ScrollView {
                        id: replyView

                        property real shown: -1

                        // the last question comes to the top, as far as the text below it allows; then it stays put
                        function follow(): void {
                            if (reply.activeFocus)                  // being read
                                return
                            const flick = replyView.contentItem
                            const to = Math.max(0, Math.min(reply.positionToRectangle(root.above.length).y - 6, reply.implicitHeight - replyView.height))
                            if (to !== shown) {
                                reply.cursorPosition = root.above.length
                                flick.contentY = to
                            }
                            shown = to
                        }

                        onHeightChanged: Qt.callLater(follow)
                        Layout.fillWidth: true
                        Layout.preferredHeight: Math.max(60, Math.min(answerBox.room, reply.implicitHeight))

                        TextArea {
                            id: reply

                            readOnly: true
                            selectByKeyboard: true
                            // a read-only field shows no cursor of its own
                            cursorDelegate: Rectangle { width: 2; height: reply.cursorRectangle.height; color: root.colors.accent; visible: reply.activeFocus }
                            onActiveFocusChanged: cursorVisible = activeFocus

                            // what comes is added at the end: the cursor, the selection and the place stay
                            function fill(): void {
                                if (reply.length > 0 && root.whole.startsWith(reply.text))
                                    reply.insert(reply.length, root.whole.slice(reply.length))
                                else
                                    reply.text = root.whole
                                Qt.callLater(replyView.follow)
                            }

                            Component.onCompleted: fill()
                            Connections {
                                target: root
                                function onWholeChanged() { reply.fill() }
                            }
                            Keys.onPressed: event => {
                                if (root.tabbed(event))
                                    return
                                const page = event.key === Qt.Key_PageDown ? 1 : event.key === Qt.Key_PageUp ? -1 : 0
                                if (page === 0)
                                    return
                                const c = reply.cursorRectangle
                                const to = reply.positionAt(c.x, c.y + c.height / 2 + page * (replyView.height - 2 * c.height))
                                if (event.modifiers & Qt.ShiftModifier)
                                    reply.moveCursorSelection(to)
                                else
                                    reply.cursorPosition = to
                                event.accepted = true
                            }
                            selectByMouse: true
                            wrapMode: TextEdit.Wrap
                            verticalAlignment: TextEdit.AlignTop
                            color: root.colors.text
                            font.pixelSize: 13
                            background: Rectangle {
                                radius: 4
                                color: root.colors.control
                                border.width: 1
                                border.color: reply.activeFocus ? root.colors.accent : "transparent"
                            }
                        }
                    }
                }

                Label {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 10
                    visible: root.state.providers.length === 0
                    text: root.t("No service is switched on. Settings > AI")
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

                    Label {
                        anchors { left: parent.left; leftMargin: 14; verticalCenter: parent.verticalCenter }
                        text: root.t("Paste the clipboard")
                        color: pasteArea.containsMouse ? root.colors.text : root.colors.textSecondary
                        font.pixelSize: 12
                        MouseArea { id: pasteArea; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: { field.paste(); field.forceActiveFocus() } }
                    }
                    Label {
                        anchors.centerIn: parent
                        text: root.t("Ctrl+N: new session")
                        color: newArea.containsMouse ? root.colors.text : root.colors.textSecondary
                        font.pixelSize: 12
                        MouseArea { id: newArea; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: root.renew() }
                    }
                    Label {
                        anchors { right: parent.right; rightMargin: 14; verticalCenter: parent.verticalCenter }
                        text: root.t("Settings")
                        color: setArea.containsMouse ? root.colors.text : root.colors.textSecondary
                        font.pixelSize: 12
                        MouseArea { id: setArea; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: { settings.start(); popup.close() } }
                    }
                }
            }
        }
    }
}
