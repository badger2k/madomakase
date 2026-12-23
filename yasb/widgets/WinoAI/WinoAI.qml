// winomarchy: ask an AI, as a chat: the answers above, the question at the bottom. One list of services; the switch beside it says
// whether the marked one answers here (a command line tool, Settings > AI) or opens in its own window. Enter asks it. ? shows all keys.
// Right-click: the default service without a question. Middle-click: Settings > AI. OmarchyHelper.exe --ai popup (a shortcut in
// Settings > Keybindings) opens and closes the popup.
//
// OmarchyHelper opens the services, asks the tools and keeps the conversations (AiLaunch.cs, Ai.cs, AiHistory.cs); a screenshot
// to ask about comes from its screenshot tool (Shot.cs). Answers are shown with headings, lists, tables and code blocks: "html"
// below makes them from the text. Everything from an answer is escaped there, so nothing in it can load a picture from the web or
// be more than text; links open with a click, http and https only.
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

    // ---------------------------------------------------------------- whom to ask
    property var state: ({ "default": "", answer: "", providers: [] })
    readonly property var standard: state.providers.find(p => p.id === state["default"]) ?? null
    readonly property var answerer: state.providers.find(p => p.id === state.answer) ?? null
    property string choice: ""                // the marked service, "": the usual one
    property bool here: true                  // the switch: answers here, where the service can
    readonly property var picked: state.providers.find(p => p.id === choice) ?? (here ? answerer : null) ?? standard
    readonly property var target: picked ? { id: picked.id, here: here && picked.answers } : null

    // the command line tool that is asked, with its models and how long it thinks; null for a web page or an app
    readonly property var tool: picked && (picked.models ?? []).length > 0 ? picked : null
    // two choices on their own: for answers here, and for the tool in a terminal
    readonly property string kept: target?.here ? "" : "terminal_"
    readonly property string modelId: tool?.[kept + "model"] ?? ""
    readonly property string effort: tool?.[kept + "effort"] ?? ""
    readonly property var model: tool ? tool.models.find(m => m.id === modelId) ?? { id: modelId, name: modelId } : null
    property bool choosing: false             // the models are shown
    property string stale: ""                 // ai.json as it was when something was changed here

    // ---------------------------------------------------------------- the conversation
    // Until Ctrl+N: by, question, picture, state (running, done, stopped, failed; "": none), text, and the ones before, of which
    // those from number "from" on are shown (AiLaunch.cs)
    readonly property var nothing: ({ id: "", by: "", question: "", picture: "", state: "", text: "", before: [], from: 0 })
    property var answer: nothing
    property string old: ""                   // the file as it was when something was asked for: not yet the reply
    property bool mine: false                 // asked in this popup, not on the other monitor's bar
    readonly property var earlier: (answer.before ?? []).slice(answer.from ?? 0)
    readonly property bool asked: answer.state !== "" || earlier.length > 0
    readonly property bool thinking: answer.state === "running"
    readonly property string title: ((answer.before ?? [])[0]?.question ?? answer.question).replace(/\s+/g, " ")

    property string page: ""                  // "history", "help", or the conversation
    property var talks: []                    // the earlier ones
    property var picture: null                // a screenshot to ask about: at, width, height

    // what is shown, and the code in it, which its "copy" copies. The turns before the last one do not change while it comes in.
    readonly property string mark: "\u2063"   // before the last question: cannot be seen
    readonly property var above: {
        const codes = []
        return { html: earlier.map(t => ask1(t, "") + html(t.text, codes)).join(""), codes: codes }
    }
    readonly property var last: {
        const codes = above.codes.slice()
        return { html: answer.state === "" ? "" : ask1(answer, mark) + html(answer.text, codes), codes: codes }
    }
    readonly property string whole: above.html + last.html

    // Qt puts a table's lower margin into its last row: a low empty line instead. The two signs: see "bare"
    readonly property string gap: "<p style=\"margin:0;font-size:7px\">\u200B\u200B</p>"
    readonly property string mono: "JetBrainsMono NF, JetBrainsMono Nerd Font, Consolas"

    function esc(s: string): string {
        return s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;")
    }

    // a question, on a darker ground, with its screenshot (a file of ours, its name checked)
    function ask1(turn: var, before: string): string {
        const q = turn.question.length > 700 ? turn.question.slice(0, 700) + " ..." : turn.question
        const shot = /^[0-9]{17}-[0-9]{1,3}\.png$/.test(turn.picture ?? "")
            ? "<img src=\"file:///" + encodeURI((folder + "ai-history/" + turn.picture).replace(/\\/g, "/")) + "\" height=\"90\"><br>" : ""
        return "<table width=\"100%\" cellpadding=\"8\" cellspacing=\"0\" style=\"margin-top:6px\" bgcolor=\"" + colors.backgroundSecondary + "\"><tr><td>" + before + shot
            + "<span style=\"color:" + colors.accent + "\">" + esc(q).replace(/\n/g, "<br>") + "</span></td></tr></table>" + gap
    }

    // bold, italic, code and links in a line. Code, links and escaped signs are put aside first, so that nothing changes them.
    function inline(s: string): string {
        if (s.length > 5000)                    // no text for people: not worth the time
            return esc(s)
        const aside = []
        const keep = h => "\uE000" + (aside.push(h) - 1) + "\uE001"
        const link = (words, url) => keep("<a href=\"" + esc(url) + "\" style=\"color:" + colors.accent + "\">" + esc(words) + "</a>")
        s = s.replace(/[\uE000\uE001\u2063\u200B]/g, "")
            .replace(/(`+)(.+?)\1(?!`)/g, (m, ticks, code) => keep("<span style=\"font-family:" + mono + ";background-color:" + colors.backgroundSecondary + "\">" + esc(code.trim()) + "</span>"))
            .replace(/\\([\\`*_{}\[\]()#+\-.!|~<>])/g, (m, c) => keep(esc(c)))
            .replace(/!?\[([^\[\]]*)\]\((https?:\/\/[^\s()]+(?:\([^\s()]*\)[^\s()]*)*)(?:\s+"[^"]*")?\)/g, (m, words, url) => link(words || url, url))
            .replace(/https?:\/\/[^\s<>"'\uE000]*[^\s<>"'\uE000.,;:!?)\]}*_]/g, url => link(url, url))
        s = esc(s).replace(/\*\*\*(\S(?:.*?\S)?)\*\*\*/g, "<b><i>$1</i></b>")
            .replace(/\*\*(\S(?:.*?\S)?)\*\*/g, "<b>$1</b>")
            .replace(/(^|[^\w])__(\S(?:.*?\S)?)__(?!\w)/g, "$1<b>$2</b>")
            .replace(/(^|[^*\w])\*([^\s*](?:[^*]*[^\s*])?)\*(?![*\w])/g, "$1<i>$2</i>")
            .replace(/(^|[^\w])_([^\s_](?:[^_]*[^\s_])?)_(?!\w)/g, "$1<i>$2</i>")
            .replace(/~~(\S(?:.*?\S)?)~~/g, "<s>$1</s>")
        for (let i = 0; i < 3 && s.includes("\uE000"); i++)
            s = s.replace(/\uE000(\d+)\uE001/g, (m, n) => aside[n])
        return s
    }

    // An answer (Markdown) as the rich text Qt knows. codes: gets the text of each code block.
    function html(text: string, codes: var): string {
        const lines = text.replace(/\r/g, "").replace(/\t/g, "    ").split("\n")
        const cells = l => l.trim().replace(/\\\|/g, "\u2063").replace(/^\||\|$/g, "").split("|").map(c => c.trim().replace(/\u2063/g, "|"))
        const rule = /^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$/
        const starts = /^\s*(#{1,6}\s|>|```|~~~|[-*+]\s|\d{1,9}[.)]\s)/
        const p = (indent, hang, body) => "<p style=\"margin-top:0;margin-bottom:" + (hang ? 3 : 8) + "px;margin-left:" + indent + "px;text-indent:" + (hang ? -hang : 0) + "px\">" + body + "</p>"
        let out = "", levels = [], inside = 0
        for (let i = 0; i < lines.length; i++) {
            const line = lines[i]
            let m
            if (line.trim() === "")
                continue
            if ((m = line.match(/^(\s*)(`{3,}|~{3,})\s*([\w+#.\-]*)[^`]*$/))) {
                const code = [], end = new RegExp("^\\s*" + m[2][0] + "{" + m[2].length + ",}\\s*$"), cut = new RegExp("^ {0," + m[1].length + "}")
                for (i++; i < lines.length && !end.test(lines[i]); i++)
                    code.push(lines[i].replace(cut, ""))
                codes.push(code.join("\n"))
                // the words between the two signs of no width are left out when something is copied (bare)
                out += "<table width=\"100%\" cellpadding=\"6\" cellspacing=\"0\" style=\"margin-top:2px\" bgcolor=\"" + colors.backgroundSecondary + "\"><tr><td><span style=\"color:" + colors.textTertiary + "\">\u200B" + esc(m[3])
                    + "\u200B</span></td><td align=\"right\">\u200B<a href=\"copy:" + (codes.length - 1) + "\" style=\"color:" + colors.accent + ";text-decoration:none\">" + esc(t("Copy")) + "</a>\u200B</td></tr><tr><td colspan=\"2\"><pre style=\"margin:0;font-family:"
                    + mono + ";white-space:pre-wrap\">" + (esc(code.join("\n")) || " ") + "</pre></td></tr></table>" + gap
                continue
            }
            if (!/^\s/.test(line) && !starts.test(line))
                levels = [], inside = 0
            if ((m = line.match(/^\s{0,3}(#{1,6})\s+(.*?)\s*#*$/))) {
                levels = [], inside = 0
                out += "<p style=\"margin-top:6px;margin-bottom:6px;font-size:" + [18, 16, 15, 14, 13, 13][m[1].length - 1] + "px\"><b>" + inline(m[2]) + "</b></p>"
            } else if (/^\s{0,3}([-*_])(\s*\1){2,}\s*$/.test(line)) {
                out += "<hr>"
            } else if (line.includes("|") && i + 1 < lines.length && lines[i + 1].includes("-") && rule.test(lines[i + 1]) && cells(line).length === cells(lines[i + 1]).length) {
                const head = cells(line)
                out += "<table border=\"1\" cellpadding=\"5\" cellspacing=\"0\" style=\"margin-top:4px;border-collapse:collapse;border-style:solid;border-color:" + colors.textTertiary + "\"><tr>" + head.map(c => "<td><b>" + inline(c) + "</b></td>").join("") + "</tr>"
                for (i += 2; i < lines.length && lines[i].includes("|"); i++) {
                    const row = cells(lines[i])
                    out += "<tr>" + head.map((c, n) => "<td>" + inline(row[n] ?? "") + "</td>").join("") + "</tr>"
                }
                i--
                out += "</table>" + gap
            } else if ((m = line.match(/^\s*>\s?(.*)$/))) {
                const quote = [m[1]]
                while (i + 1 < lines.length && /^\s*>/.test(lines[i + 1]))
                    quote.push(lines[++i].replace(/^\s*>\s?/, ""))
                out += p(inside + 16, 0, "<i>" + quote.map(q => inline(q)).join("<br>") + "</i>")
            } else if ((m = line.match(/^(\s*)([-*+]|\d{1,9}[.)])\s+(.*)$/))) {
                const at = m[1].length
                while (levels.length > 0 && levels[levels.length - 1] >= at)
                    levels.pop()
                levels.push(at)
                let body = m[3]
                while (i + 1 < lines.length && /^\s+\S/.test(lines[i + 1]) && !starts.test(lines[i + 1]))
                    body += " " + lines[++i].trim()
                const sign = /\d/.test(m[2]) ? m[2] : (levels.length % 2 ? "\u2022" : "\u25E6")
                body = body.replace(/^\[ \]\s/, "\u2610 ").replace(/^\[[xX]\]\s/, "\u2611 ")
                const hang = 8 * (sign.length + 1)
                inside = 18 * (levels.length - 1) + 8 + hang
                out += p(inside, hang, sign + "\u00A0" + inline(body))
            } else {
                const part = [line.trim()]
                while (i + 1 < lines.length && lines[i + 1].trim() !== "" && !starts.test(lines[i + 1]) && !(lines[i + 1].includes("|") && rule.test(lines[i + 2] ?? "")))
                    part.push(lines[++i].trim())
                out += p(/^\s/.test(line) ? inside : 0, 0, part.map(q => inline(q)).join("<br>"))
            }
        }
        return out
    }

    // text out of the answer, without what is only shown
    function bare(s: string): string {
        return s.replace(/\u200B[^\u200B]*\u200B\n?/g, "").replace(/[\u2063\u200B]/g, "").replace(/\u00A0/g, " ").replace(/[\u2028\u2029]/g, "\n")
    }

    function toClipboard(s: string): void {
        clip.text = s
        clip.selectAll()
        clip.copy()
        clip.text = ""
    }

    // ---------------------------------------------------------------- the helper's files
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
        const p = fresh("ai-picture.json")
        if (p)
            picture = p
        else if (picture && !FileStore.exists(folder + "ai-picture.json"))
            picture = null
        if (page === "history") {
            const h = fresh("ai-history.json")
            if (h)
                talks = h.list
        }
    }

    function ask(words: var): void {
        const p = words[0] === "state" ? stater : words[0].startsWith("answer") || words[0] === "again" ? answering : opener
        p.command = [helper, "--ai"].concat(words)
        p.run()
    }

    // ---------------------------------------------------------------- asking
    // Enter: what was typed, to the marked service
    function submit(): void {
        submitTo(target?.id ?? "", target?.here ?? false, field.text.trim())
    }

    function submitTo(id: string, there: bool, q: string): void {
        const p = state.providers.find(x => x.id === id)
        if (!p)
            return
        const shot = picture !== null
        if (there) {
            if (thinking || (q === "" && !shot) || (shot && !p.sees))
                return
            answerWith(p, q === "" ? t("What is in this picture?") : q, shot)
        } else {
            ask((q === "" && !shot ? ["open", id] : hand("open", id, q)).concat(shot ? ["picture"] : []))
            popup.close()
        }
        picture = null
        field.text = ""
    }

    // the answer of a command line tool, in the popup
    function answerWith(p: var, q: string, shot: bool): void {
        const before = (answer.before ?? []).slice()
        if (answer.text !== "" && answer.state !== "failed")
            before.push({ by: answer.by, question: answer.question, picture: answer.picture ?? "", text: answer.text })
        old = (read("ai-answer.json") ?? {}).at ?? ""
        mine = true
        page = ""
        answer = { id: answer.id, by: p.name, question: q, picture: "", state: "running", text: "", before: before, from: answer.from ?? 0 }
        ask(hand("answer", p.id, q).concat(shot ? ["picture"] : []))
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

    // what is in the clipboard, or the screenshot that waits, with a question of ours
    readonly property var quick: [
        { name: "Explain", text: "Explain this in simple words:", shot: "Explain what this picture shows." },
        { name: "Translate", text: "Translate this into English, or into German if it is English already. Only the translation:", shot: "Translate the text in this picture into English, or into German if it is English already." },
        { name: "Shorten", text: "Say this much shorter, in its own language:", shot: "Sum up the text in this picture in a few sentences, in its own language." }
    ]
    property bool empty: false                // there was no text in the clipboard
    function quickly(n: int): void {
        empty = false
        if (picture) {
            submitTo(target?.id ?? "", target?.here ?? false, t(quick[n].shot))
            return
        }
        clip.text = ""
        clip.paste()
        const text = clip.text.trim()
        clip.text = ""
        empty = text === ""
        if (!empty)
            submitTo(target?.id ?? "", target?.here ?? false, t(quick[n].text) + "\n\n" + text)
        field.forceActiveFocus()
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

    // the answers out of sight (Ctrl+L); a new conversation (Ctrl+N), the old one stays in the history
    function leave(how: string): void {
        old = (read("ai-answer.json") ?? {}).at ?? ""
        mine = false
        answer = nothing
        page = ""
        keeper.command = [helper, "--ai", how]
        keeper.run()
        field.forceActiveFocus()
    }

    function turn(to: string): void {
        page = page === to ? "" : to
        if (page === "history") {
            search.text = ""
            keeper.command = [helper, "--ai", "history"]
            keeper.run()
            search.forceActiveFocus()
        } else {
            field.forceActiveFocus()
        }
    }

    function reopen(id: string): void {
        old = (read("ai-answer.json") ?? {}).at ?? ""
        page = ""
        keeper.command = [helper, "--ai", "reopen", id]
        keeper.run()
        field.forceActiveFocus()
    }

    function forget(id: string): void {
        talks = talks.filter(x => x.id !== id)
        keeper.command = [helper, "--ai", "forget", id]
        keeper.run()
    }

    function drop(): void {
        picture = null
        keeper.command = [helper, "--ai", "drop"]
        keeper.run()
        field.forceActiveFocus()
    }

    function step(by: int): void {
        const n = state.providers.length
        if (n > 0)
            choice = state.providers[(Math.max(0, state.providers.findIndex(p => p.id === picked?.id)) + by + n) % n].id
        field.forceActiveFocus()
    }

    function flip(): void {
        choice = picked?.id ?? ""
        here = !(target?.here ?? false)
        field.forceActiveFocus()
    }

    // Tab in the question or the answer: the other one; with Ctrl: whom Enter asks
    function tabbed(event: var): bool {
        if (event.key !== Qt.Key_Tab && event.key !== Qt.Key_Backtab)
            return false
        if (event.modifiers & Qt.ControlModifier)
            step(event.key === Qt.Key_Backtab || event.modifiers & Qt.ShiftModifier ? -1 : 1)
        else if (field.activeFocus && replyView.visible)
            reply.forceActiveFocus()
        else
            field.forceActiveFocus()
        event.accepted = true
        return true
    }

    // Esc goes back from the keys and the history first; "holds" keeps it from the popup's own shortcut, which closes it
    function holds(event: var): void {
        event.accepted = event.key === Qt.Key_Escape && page !== ""
    }
    function back(event: var): bool {
        if (event.key !== Qt.Key_Escape || page === "")
            return false
        turn(page)
        event.accepted = true
        return true
    }

    function place(): void {
        popup.place(root, bar.edge, theme.popup.gap, "center")
    }

    function show(): void {
        if (popup.visible)
            return
        choice = ""
        here = true
        page = ""
        empty = false
        choosing = false
        ask(["state"])
        look()
        place()
        popup.open()
        Qt.callLater(() => field.forceActiveFocus())
    }

    function toggle(): void {
        const shot = picture?.at
        if (popup.visible)
            look()
        if (popup.visible && picture?.at === shot)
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
    Process { id: keeper }
    Process { id: stopper; command: [root.helper, "--ai", "stop"] }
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

    // words that do something; their key shows when the mouse is over them
    component Action: Label {
        id: action

        property string key: ""
        property string hint: ""
        signal used()

        color: over.containsMouse ? root.colors.text : root.colors.accent
        font.pixelSize: 12
        ToolTip.visible: over.containsMouse && (key + hint) !== ""
        ToolTip.delay: 500
        ToolTip.text: root.t(key) + (key !== "" && hint !== "" ? ": " : "") + hint
        MouseArea { id: over; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: action.used() }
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

            Shortcut { sequence: "Ctrl+N"; enabled: popup.visible; onActivated: root.leave("new") }
            Shortcut { sequence: "Ctrl+H"; enabled: popup.visible; onActivated: root.turn("history") }
            Shortcut { sequence: "F1"; enabled: popup.visible; onActivated: root.turn("help") }
            Shortcut { sequence: "Ctrl+O"; enabled: popup.visible && (root.picked?.answers ?? false); onActivated: root.flip() }
            Shortcut { sequence: "Ctrl+M"; enabled: popup.visible && root.tool !== null; onActivated: root.choosing = !root.choosing }
            Shortcut { sequence: "Ctrl+L"; enabled: popup.visible && root.asked && !root.thinking; onActivated: root.leave("clear") }
            Shortcut { sequence: "Ctrl+R"; enabled: popup.visible && root.asked && !root.thinking; onActivated: root.again() }
            Shortcut { sequence: "Ctrl+T"; enabled: popup.visible && root.asked && !root.thinking && root.answerer !== null; onActivated: root.onward() }
            Shortcut { sequence: "Ctrl+Shift+C"; enabled: popup.visible && root.last.codes.length > 0; onActivated: root.toClipboard(root.last.codes[root.last.codes.length - 1]) }
            Shortcut { sequence: "Alt+1"; enabled: popup.visible; onActivated: root.quickly(0) }
            Shortcut { sequence: "Alt+2"; enabled: popup.visible; onActivated: root.quickly(1) }
            Shortcut { sequence: "Alt+3"; enabled: popup.visible; onActivated: root.quickly(2) }

            // for the clipboard only
            TextEdit { id: clip; visible: false; textFormat: TextEdit.PlainText }

            ColumnLayout {
                id: content

                // what the screen has left for the answers, the history and the keys: 90 is the footer and the margins
                readonly property real room: Math.max(120, Math.min(Screen.height, Screen.desktopAvailableHeight) - root.bar.height - root.theme.popup.gap - 16
                    - top.implicitHeight - status.implicitHeight - composer.implicitHeight - 90)

                width: parent.width
                spacing: 0

                RowLayout {
                    id: top

                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 10
                    spacing: 14

                    Label {
                        Layout.fillWidth: true
                        Layout.minimumWidth: 0
                        Layout.preferredWidth: 0
                        elide: Text.ElideRight
                        textFormat: Text.PlainText
                        text: root.page === "history" ? root.t("Earlier conversations") : root.page === "help" ? root.t("Keys") : root.asked ? root.title : root.t("Ask")
                        color: root.colors.text
                        font.pixelSize: 16
                        font.weight: 600
                    }
                    Action { text: root.page === "" ? root.t("History") : root.t("Back"); key: root.page === "" ? "Ctrl+H" : "Esc"; onUsed: root.turn(root.page === "" ? "history" : root.page) }
                    Action { text: root.t("New"); key: "Ctrl+N"; hint: root.t("a new conversation"); visible: root.page === "" && root.asked; onUsed: root.leave("new") }
                }

                // ---------------------------------------------------------------- all keys
                GridLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 14
                    visible: root.page === "help"
                    columns: 2
                    columnSpacing: 18
                    rowSpacing: 5

                    Repeater {
                        model: root.page !== "help" ? [] : [
                            "Enter", "ask", "Shift+Enter", "new line", "Ctrl+Tab", "the next service; with Shift the one before", "Ctrl+O", "answer here, or in its own window",
                            "Ctrl+Enter", root.t("ask ") + (root.standard?.name ?? ""), "Ctrl+M", "models", "Tab", "between question and answer; there the arrows move, with Shift they select", "Alt+1, 2, 3", "explain, translate, shorten what is in the clipboard",
                            "Ctrl+Shift+C", "copy the last code", "Ctrl+R", "the last question again", "Ctrl+T", "go on in a terminal", "Ctrl+H", "earlier conversations", "Ctrl+N", "a new conversation", "Ctrl+L", "hide the answers so far", "Esc", "back, close"
                        ]

                        delegate: Label {
                            required property int index
                            required property string modelData

                            Layout.fillWidth: index % 2 === 1
                            Layout.preferredWidth: index % 2 === 1 ? 400 : -1
                            wrapMode: Text.Wrap
                            text: root.t(modelData)
                            color: index % 2 === 0 ? root.colors.accent : root.colors.text
                            font.pixelSize: 12
                        }
                    }
                }

                // ---------------------------------------------------------------- earlier conversations
                ColumnLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 12
                    visible: root.page === "history"
                    spacing: 8

                    TextField {
                        id: search

                        Layout.fillWidth: true
                        placeholderText: root.t("Search")
                        color: root.colors.text
                        placeholderTextColor: root.colors.textTertiary
                        font.pixelSize: 13
                        selectByMouse: true
                        background: Rectangle { radius: 4; color: root.colors.control; border.width: 1; border.color: search.activeFocus ? root.colors.accent : root.colors.divider }
                        onTextChanged: list.currentIndex = 0
                        Keys.onShortcutOverride: event => root.holds(event)
                        Keys.onPressed: event => {
                            if (root.back(event))
                                return
                            const talk = list.found[list.currentIndex]
                            if (event.key === Qt.Key_Down)
                                list.incrementCurrentIndex()
                            else if (event.key === Qt.Key_Up)
                                list.decrementCurrentIndex()
                            else if ((event.key === Qt.Key_Return || event.key === Qt.Key_Enter) && talk)
                                root.reopen(talk.id)
                            else if (event.key === Qt.Key_Delete && (event.modifiers & Qt.ShiftModifier) && talk)
                                root.forget(talk.id)
                            else
                                return
                            event.accepted = true
                        }
                    }
                    ListView {
                        id: list

                        // all the words that are searched for, anywhere in it
                        readonly property var found: {
                            const words = search.text.toLowerCase().split(/\s+/).filter(w => w !== "")
                            return words.length === 0 ? root.talks : root.talks.filter(x => { const all = x.find.toLowerCase(); return words.every(w => all.includes(w)) })
                        }

                        Layout.fillWidth: true
                        Layout.preferredHeight: Math.min(contentHeight, 340, content.room)
                        visible: found.length > 0
                        clip: true
                        model: found
                        boundsBehavior: Flickable.StopAtBounds
                        ScrollBar.vertical: ScrollBar {}

                        delegate: Rectangle {
                            id: talk

                            required property var modelData
                            required property int index

                            width: list.width
                            height: 32
                            radius: 4
                            color: ListView.isCurrentItem ? root.colors.control : "transparent"

                            MouseArea { id: talkArea; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onEntered: list.currentIndex = talk.index; onClicked: root.reopen(talk.modelData.id) }
                            RowLayout {
                                anchors { fill: parent; leftMargin: 8; rightMargin: 12 }
                                spacing: 12

                                Label { Layout.fillWidth: true; Layout.minimumWidth: 0; Layout.preferredWidth: 0; elide: Text.ElideRight; textFormat: Text.PlainText; text: talk.modelData.title; color: root.colors.text; font.pixelSize: 13 }
                                Label { text: talk.modelData.when; color: root.colors.textTertiary; font.pixelSize: 12 }
                                Action { text: "\u2715"; key: "Shift+Del"; hint: root.t("delete"); opacity: talk.ListView.isCurrentItem ? 1 : 0; onUsed: root.forget(talk.modelData.id) }
                            }
                        }
                    }
                    Label { visible: list.found.length === 0; text: search.text === "" ? root.t("None yet. Conversations are kept here on this PC") : root.t("Nothing found"); color: root.colors.textTertiary; font.pixelSize: 12 }
                }

                // ---------------------------------------------------------------- the conversation
                ScrollView {
                    id: replyView

                    property real shown: -1

                    // the last question comes to the top, as far as the text below it allows; then it stays put
                    function follow(): void {
                        if (reply.activeFocus)                  // being read
                            return
                        const at = Math.max(0, reply.getText(0, reply.length).indexOf(root.mark))
                        const to = Math.max(0, Math.min(reply.positionToRectangle(at).y - 12, reply.implicitHeight - replyView.height))
                        if (to !== shown || replyView.contentItem.contentY !== to) {
                            reply.cursorPosition = at
                            replyView.contentItem.contentY = to
                        }
                        shown = to
                    }

                    onHeightChanged: Qt.callLater(follow)
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.preferredHeight: Math.max(50, Math.min(content.room, reply.implicitHeight))
                    visible: root.page === "" && root.asked

                    TextArea {
                        id: reply

                        readOnly: true
                        textFormat: TextEdit.RichText
                        selectByKeyboard: true
                        // a read-only field shows no cursor of its own
                        cursorDelegate: Rectangle { width: 2; height: reply.cursorRectangle.height; color: root.colors.accent; visible: reply.activeFocus }
                        onActiveFocusChanged: cursorVisible = activeFocus

                        // it is all put in anew as more comes: the cursor, the selection and the place stay
                        function fill(): void {
                            const from = reply.selectionStart, to = reply.selectionEnd, at = reply.cursorPosition, y = replyView.contentItem.contentY
                            reply.text = root.whole
                            if (reply.activeFocus) {
                                if (from !== to)
                                    reply.select(at === from ? to : from, at)
                                else
                                    reply.cursorPosition = Math.min(at, reply.length)
                                replyView.contentItem.contentY = y
                            }
                            Qt.callLater(replyView.follow)
                        }

                        Component.onCompleted: fill()
                        Connections {
                            target: root
                            function onWholeChanged() { reply.fill() }
                        }
                        onLinkActivated: link => {
                            if (link.startsWith("copy:"))
                                root.toClipboard(root.last.codes[Number(link.slice(5))] ?? "")
                            else if (/^https?:\/\//.test(link))
                                Qt.openUrlExternally(link)
                        }
                        HoverHandler { cursorShape: reply.hoveredLink !== "" ? Qt.PointingHandCursor : Qt.IBeamCursor }
                        ToolTip.visible: /^http/.test(reply.hoveredLink)
                        ToolTip.delay: 400
                        ToolTip.text: reply.hoveredLink

                        Keys.onPressed: event => {
                            if (root.tabbed(event) || root.back(event))
                                return
                            if ((event.modifiers & Qt.ControlModifier) && (event.key === Qt.Key_C || event.key === Qt.Key_Insert) && !(event.modifiers & Qt.ShiftModifier)) {
                                if (reply.selectedText !== "")
                                    root.toClipboard(root.bare(reply.selectedText))
                                event.accepted = true
                                return
                            }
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
                RowLayout {
                    id: status

                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.topMargin: 8
                    Layout.bottomMargin: 12
                    visible: root.page === "" && root.asked
                    spacing: 14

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
                    Action { text: root.t("Again"); key: "Ctrl+R"; visible: !root.thinking && root.answer.state !== ""; onUsed: root.again() }
                    Action { text: root.t("In a terminal"); key: "Ctrl+T"; hint: root.t("Goes on in a terminal; saved in Documents > AI conversations"); visible: !root.thinking && root.answerer !== null; onUsed: root.onward() }
                    Action {
                        text: root.thinking ? root.t("Stop") : root.t("Copy")
                        hint: root.thinking ? "" : root.t("the last answer")
                        visible: root.thinking || root.answer.text !== ""
                        onUsed: { if (root.thinking) stopper.run(); else root.toClipboard(root.answer.text) }
                    }
                }

                // ---------------------------------------------------------------- whom, and the question
                ColumnLayout {
                    id: composer

                    visible: root.page !== "history"
                    Layout.fillWidth: true
                    Layout.leftMargin: 14
                    Layout.rightMargin: 14
                    Layout.bottomMargin: 12
                    spacing: 10

                    Label {
                        Layout.fillWidth: true
                        visible: root.state.providers.length === 0
                        text: root.t("No service is switched on. Settings > AI")
                        color: root.colors.textTertiary
                        wrapMode: Text.Wrap
                    }
                    Flow {
                        Layout.fillWidth: true
                        spacing: 6

                        Repeater {
                            model: root.state.providers

                            delegate: Button {
                                required property var modelData

                                text: root.t(modelData.name)
                                highlighted: root.picked?.id === modelData.id
                                ToolTip.visible: hovered
                                ToolTip.delay: 600
                                ToolTip.text: modelData.answers ? root.t("Answers here, or opens in a terminal") : modelData.kind === "cli" ? root.t("Opens in a terminal") : modelData.kind === "app" ? root.t("The app; the question goes to the clipboard")
                                    : modelData.fills ? root.t("Opens the page with the question") : root.t("Opens the page; the question goes to the clipboard")
                                onClicked: { root.choice = modelData.id; field.forceActiveFocus() }
                                onDoubleClicked: root.submitTo(modelData.id, root.here && modelData.answers, field.text.trim())
                            }
                        }
                    }

                    // where the marked one answers; its model, and how long it thinks
                    RowLayout {
                        Layout.fillWidth: true
                        visible: root.picked !== null
                        spacing: 6

                        Button { text: root.t("Answer here"); visible: root.picked?.answers ?? false; highlighted: root.target?.here ?? false; onClicked: { if (!root.target?.here) root.flip() } }
                        Button { text: root.t("Own window"); visible: root.picked?.answers ?? false; highlighted: !(root.target?.here ?? false); onClicked: { if (root.target?.here) root.flip() } }
                        Label { visible: !(root.picked?.answers ?? false); text: root.picked?.kind === "web" ? root.t("Opens in the browser") : root.picked?.kind === "app" ? root.t("Opens the app") : root.t("Opens in a terminal"); color: root.colors.textTertiary; font.pixelSize: 12 }
                        Item { Layout.fillWidth: true }
                        Button {
                            visible: root.tool !== null
                            text: (root.tool?.id === "sbx" ? "" : root.t("Model: ")) + root.t(root.model?.name ?? "") + (root.choosing ? "  \u25B4" : "  \u25BE")
                            enabled: !root.thinking
                            onClicked: root.choosing = !root.choosing
                        }
                        Button {
                            visible: (root.tool?.efforts ?? []).length > 0
                            enabled: !root.thinking
                            text: root.t("Thinking: ") + root.t(root.effort || "default")
                            ToolTip.visible: hovered
                            ToolTip.delay: 600
                            ToolTip.text: root.t("Click: more, right to the most, then its own again")
                            onClicked: root.set("effort", root.tool.efforts[(root.tool.efforts.indexOf(root.effort) + 1) % root.tool.efforts.length])
                        }
                    }
                    Flow {
                        Layout.fillWidth: true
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

                    // the screenshot that is asked about
                    RowLayout {
                        Layout.fillWidth: true
                        visible: root.picture !== null
                        spacing: 12

                        Image {
                            Layout.preferredHeight: 56
                            Layout.preferredWidth: root.picture ? Math.min(180, 56 * root.picture.width / Math.max(1, root.picture.height)) : 0
                            fillMode: Image.PreserveAspectFit
                            asynchronous: true
                            cache: false
                            sourceSize.height: 112
                            // another one in the same file: the number is not read, but makes it another address
                            source: root.picture && popup.visible ? "file:///" + encodeURI((root.folder + "ai-picture.png").replace(/\\/g, "/")) + "#" + encodeURIComponent(root.picture.at) : ""
                        }
                        Label {
                            readonly property bool blind: (root.target?.here ?? false) && !(root.picked?.sees ?? false)

                            Layout.fillWidth: true
                            wrapMode: Text.Wrap
                            text: blind ? (root.picked?.name ?? "") + root.t(" cannot see pictures: choose another one") : root.t("Your question is about this screenshot")
                            color: blind ? root.colors.critical : root.colors.textSecondary
                            font.pixelSize: 12
                        }
                        Action { text: root.t("Remove"); onUsed: root.drop() }
                    }

                    RowLayout {
                        Layout.fillWidth: true
                        spacing: 8

                        ScrollView {
                            Layout.fillWidth: true
                            Layout.preferredHeight: Math.min(150, Math.max(52, field.implicitHeight))

                            TextArea {
                                id: field

                                wrapMode: TextEdit.Wrap
                                placeholderText: root.asked ? root.t("Ask further") : root.t("Ask anything")
                                color: root.colors.text
                                placeholderTextColor: root.colors.textTertiary
                                selectByMouse: true
                                font.pixelSize: 13
                                onTextChanged: root.empty = false
                                Keys.onShortcutOverride: event => root.holds(event)
                                background: Rectangle {
                                    radius: 4
                                    color: root.colors.control
                                    border.width: 1
                                    border.color: field.activeFocus ? root.colors.accent : root.colors.divider
                                }
                                Keys.onPressed: event => {
                                    if (root.tabbed(event) || root.back(event))
                                        return
                                    if (event.text === "?" && field.text === "") {
                                        root.turn("help")
                                        event.accepted = true
                                    } else if ((event.key === Qt.Key_Return || event.key === Qt.Key_Enter) && !(event.modifiers & Qt.ShiftModifier)) {
                                        if (!(event.modifiers & Qt.ControlModifier))
                                            root.submit()
                                        else if (root.standard)
                                            root.submitTo(root.standard.id, false, field.text.trim())
                                        event.accepted = true
                                    }
                                }
                            }
                        }
                        Button {
                            Layout.alignment: Qt.AlignBottom
                            text: root.target?.here ? root.t("Ask") : root.t("Open")
                            enabled: root.target !== null && !(root.target.here && root.thinking)
                            highlighted: field.text.trim() !== ""
                            onClicked: root.submit()
                        }
                    }

                    // what is in the clipboard
                    RowLayout {
                        Layout.fillWidth: true
                        spacing: 14

                        Label { text: root.picture ? root.t("Screenshot:") : root.t("Clipboard:"); color: root.colors.textSecondary; font.pixelSize: 12 }
                        Repeater {
                            model: root.quick

                            delegate: Action {
                                required property var modelData
                                required property int index

                                text: root.t(modelData.name)
                                key: "Alt+" + (index + 1)
                                onUsed: root.quickly(index)
                            }
                        }
                        Label { Layout.fillWidth: true; Layout.minimumWidth: 0; Layout.preferredWidth: 0; elide: Text.ElideRight; text: root.empty ? root.t("There is no text in the clipboard") : ""; color: root.colors.critical; font.pixelSize: 12 }
                    }
                }

                Rectangle {
                    Layout.fillWidth: true
                    Layout.leftMargin: 1
                    Layout.rightMargin: 1
                    Layout.bottomMargin: 1
                    implicitHeight: 32
                    color: root.colors.backgroundSecondary

                    Label {
                        anchors { left: parent.left; leftMargin: 14; verticalCenter: parent.verticalCenter }
                        text: root.page === "history" ? root.t("Enter: open") : root.t("Enter: ask") + root.t("   Ctrl+Tab: next service")
                        color: root.colors.textTertiary
                        font.pixelSize: 12
                    }
                    Action { anchors { right: setup.left; rightMargin: 18; verticalCenter: parent.verticalCenter } text: root.t("?: all keys"); onUsed: root.turn("help") }
                    Action { id: setup; anchors { right: parent.right; rightMargin: 14; verticalCenter: parent.verticalCenter } text: root.t("Settings"); onUsed: { settings.start(); popup.close() } }
                }
            }
        }
    }
}
