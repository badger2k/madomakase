// madomakase: ask an AI, as a chat: the answers above, the question in a box at the bottom. In the box, as words to click: who answers (a
// command line tool, Settings > AI), its model, how long it thinks, and whether it works in the sandbox. ? shows all keys.
// Right-click: the list of the AIs that open elsewhere (web pages, apps, agents in a terminal), as Win+Shift+A. Middle-click: Settings > AI. MadomakaseHelper.exe --ai popup (a shortcut in
// Settings > Keybindings) opens and closes the popup.
//
// MadomakaseHelper asks the tools and keeps the conversations (AiLaunch.cs, Ai.cs, AiHistory.cs); a screenshot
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
import "../MadoField"
import "../MadoVoice"
import "../MadoIcon"
import "../MadoWords"

Item {
    id: root

    required property BarBase bar
    readonly property MadoWords lang: MadoWords {}
    function t(s: string): string { return lang.t(s) }

    readonly property var theme: bar.theme
    readonly property var colors: theme.colors
    readonly property string folder: Environment.value("LOCALAPPDATA") + "\\MadomakaseHelper\\"
    readonly property string helper: folder + "MadomakaseHelper.exe"

    // ---------------------------------------------------------------- how it looks
    // Quiet grounds and lines (BarConfig.cs mixes them from the theme). The accent is only for the question and what is going on.
    readonly property color ground: theme.popup.background
    readonly property color soft: colors.card
    readonly property color line: colors.controlBorder
    function glow(part: real): color {
        return Qt.tint(line, Qt.alpha(colors.accent, part))
    }

    // Movement: on, until it is switched off in Settings > AI. Each step draws the whole popup anew, by the processor (without the
    // graphics card): 8 a second are enough for something this slow, not 60.
    readonly property bool moves: state.moves !== false
    property real beat: 0                     // 0 to 1, again and again
    function wave(late: real): real {
        return 0.5 - 0.5 * Math.cos(2 * Math.PI * (beat - late))
    }
    Timer {
        interval: 125
        repeat: true
        running: root.thinking && root.moves && popup.visible
        onTriggered: root.beat = (root.beat + 0.07) % 1
    }

    // ---------------------------------------------------------------- whom to ask
    property var state: ({ answer: "", providers: [] })
    readonly property var answerer: state.providers.find(p => p.id === state.answer) ?? null
    property string choice: ""                // the marked one, "": the usual one
    readonly property var picked: state.providers.find(p => p.id === choice) ?? answerer
    readonly property bool several: state.providers.length > 1
    readonly property bool secure: state.secure === true         // it works in the sandbox (AiSandbox.cs)
    readonly property string server: state.server ?? ""          // the name of the user's own server that answers (AiServer.cs)

    readonly property string modelId: picked?.model ?? ""
    readonly property string effort: picked?.effort ?? ""
    readonly property var model: picked ? (picked.models ?? []).find(m => m.id === modelId) ?? { id: modelId, name: modelId } : null
    property string choosing: ""              // what is being chosen: "service", "model", "effort"
    property string stale: ""                 // ai.json as it was when something was changed here

    // ---------------------------------------------------------------- the conversation
    // Until Ctrl+N: by, question, picture, state (running, done, stopped, failed; "": none), text, and the ones before, of which
    // those from number "from" on are shown (AiLaunch.cs)
    readonly property var nothing: ({ id: "", by: "", question: "", picture: "", state: "", text: "", before: [], from: 0 })
    property var answer: nothing
    property string old: ""                   // the file as it was when something was asked for: not yet the reply
    property bool grows: false                // what comes is added below what is there: it may fade in
    property bool mine: false                 // asked in this popup, not on the other monitor's bar
    readonly property var earlier: (answer.before ?? []).slice(answer.from ?? 0)
    readonly property bool asked: answer.state !== "" || earlier.length > 0
    readonly property bool thinking: answer.state === "running"
    readonly property string title: ((answer.before ?? [])[0]?.question ?? answer.question).replace(/\s+/g, " ")

    // ---------------------------------------------------------------- an answer that came while the popup was closed
    // The icon shows it until the popup is opened: "done", "failed" or "". The helper tells it, with a sound (AiLaunch.cs)
    property string ready: ""
    // the theme's green, where it is one
    readonly property color green: colors.success.hslHue > 0.2 && colors.success.hslHue < 0.48 && colors.success.hslSaturation > 0.2 ? colors.success
        : colors.text.hslLightness > 0.5 ? "#7fcf8a" : "#2c8a43"
    // somebody looks at it, perhaps on another monitor: a bar whose icon is still green finds it there
    function saw(): void {
        ready = ""
        if (answer.at && answer.state !== "running" && read("ai-seen.json")?.at !== answer.at)
            FileStore.write(folder + "ai-seen.json", JSON.stringify({ at: answer.at }))
    }
    Timer {
        interval: 3000
        repeat: true
        running: root.ready !== ""
        onTriggered: { if (root.read("ai-seen.json")?.at === root.answer.at) root.ready = "" }
    }

    // ---------------------------------------------------------------- large
    // All of the screen below the bar, for a long conversation (F11). It stays so until F11 again or a new conversation.
    property bool big: false
    readonly property real side: big ? Math.max(0, (popup.width - 1080) / 2) : 0        // lines as wide as the screen are hard to read
    function resize(on: bool): void {
        big = on
        replyView.shown = -1
        Qt.callLater(() => { if (popup.visible) root.place() })
        field.forceActiveFocus()
    }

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
    // for code: the font of the bar, if all its letters are equally wide
    readonly property string mono: (narrow.advanceWidth === broad.advanceWidth ? root.theme.popup.font.family + ", " : "") + "JetBrainsMono NF, JetBrainsMono Nerd Font, Consolas"
    TextMetrics { id: narrow; font.family: root.theme.popup.font.family; font.pixelSize: 100; text: "iiii" }
    TextMetrics { id: broad; font.family: root.theme.popup.font.family; font.pixelSize: 100; text: "WWWW" }

    function esc(s: string): string {
        return s.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;")
    }

    // a question, in the accent colour, with its screenshot (a file of ours, its name checked)
    function ask1(turn: var, before: string): string {
        const q = turn.question.length > 700 ? turn.question.slice(0, 700) + " ..." : turn.question
        const shot = /^[0-9]{17}-[0-9]{1,3}\.png$/.test(turn.picture ?? "")
            ? "<img src=\"file:///" + encodeURI((folder + "ai-history/" + turn.picture).replace(/\\/g, "/")) + "\" height=\"90\"><br>" : ""
        return "<p style=\"margin-top:10px;margin-bottom:8px\">" + before + shot + "<span style=\"color:" + colors.accent + "\">" + esc(q).replace(/\n/g, "<br>") + "</span></p>"
    }

    // bold, italic, code and links in a line. Code, links and escaped signs are put aside first, so that nothing changes them.
    function inline(s: string): string {
        if (s.length > 5000)                    // no text for people: not worth the time
            return esc(s)
        const aside = []
        const keep = h => "\uE000" + (aside.push(h) - 1) + "\uE001"
        const link = (words, url) => keep("<a href=\"" + esc(url) + "\" style=\"color:" + colors.accent + "\">" + esc(words) + "</a>")
        s = s.replace(/[\uE000\uE001\u2063\u200B]/g, "")
            .replace(/(`+)(.+?)\1(?!`)/g, (m, ticks, code) => keep("<span style=\"font-family:" + mono + ";background-color:" + line + "\">" + esc(code.trim()) + "</span>"))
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
                out += "<table width=\"100%\" cellpadding=\"8\" cellspacing=\"0\" style=\"margin-top:2px\" bgcolor=\"" + soft + "\"><tr><td><span style=\"color:" + colors.textTertiary + "\">\u200B" + esc(m[3])
                    + "\u200B</span></td><td align=\"right\">\u200B<a href=\"copy:" + (codes.length - 1) + "\" style=\"color:" + colors.textSecondary + ";text-decoration:none\">" + esc(t("Copy")) + "</a>\u200B</td></tr><tr><td colspan=\"2\"><pre style=\"margin:0;font-family:"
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
                out += "<table border=\"1\" cellpadding=\"5\" cellspacing=\"0\" style=\"margin-top:4px;border-collapse:collapse;border-style:solid;border-color:" + line + "\"><tr>" + head.map(c => "<td><b>" + inline(c) + "</b></td>").join("") + "</tr>"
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
            if (a.state !== "running") {
                if (mine && !opening && (!popup.visible || popup.closing) && (a.state === "done" || a.state === "failed")) {
                    ready = a.state
                    teller.run()
                }
                mine = false
                woken = 0                           // it may have stopped after that
            }
            old = ""
            grows = grows || a.state === "running"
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
        const p = words[0] === "state" ? stater : words[0] === "launch" || words[0] === "open" || words[0] === "folder" ? opener : answering
        p.command = [helper, "--ai"].concat(words)
        p.run()
    }

    // ---------------------------------------------------------------- asking
    // Enter: what was typed, to the marked one
    function submit(): void {
        ask1st(field.text.trim())
    }

    function ask1st(q: string): void {
        const shot = picture !== null
        if (!picked || thinking || (q === "" && !shot) || (shot && !picked.sees))
            return
        answerWith(picked, q === "" ? t("What is in this picture?") : q, shot)
        picture = null
        field.text = ""
    }

    // Somebody types a question: the sandbox starts meanwhile, which takes it two to three seconds. It stays awake for about a minute.
    property double woken: 0
    function wake(): void {
        if (!secure && server === "" || thinking || field.text === "" || Date.now() - woken < 50000)
            return
        woken = Date.now()
        waker.run()
    }
    // the answer of a command line tool, in the popup
    function answerWith(p: var, q: string, shot: bool): void {
        const before = (answer.before ?? []).slice()
        if (answer.text !== "" && answer.state !== "failed")
            before.push({ by: answer.by, question: answer.question, picture: answer.picture ?? "", text: answer.text })
        old = (read("ai-answer.json") ?? {}).at ?? ""
        mine = true
        grows = true
        choosing = ""
        page = ""
        answer = { id: answer.id, by: p.name + (server !== "" ? " (" + server + ")" : secure ? " (" + t("secure") + ")" : ""), question: q, picture: "", state: "running", text: "", before: before, from: answer.from ?? 0 }
        ask(hand("answer", p.id, q).concat(shot ? ["picture"] : []))
        field.forceActiveFocus()
    }

    // the last question once more, in place of its answer
    function again(): void {
        const id = picked?.id ?? ""
        if (id === "" || thinking || answer.state === "")
            return
        old = (read("ai-answer.json") ?? {}).at ?? ""
        mine = true
        answer = Object.assign({}, answer, { by: state.providers.find(p => p.id === id)?.name ?? "", state: "running", text: "" })
        ask(["again", id])
        field.forceActiveFocus()
    }

    // the last question once more, by this PC: the server is not there, and somebody wants that
    function askHere(): void {
        if (thinking || answer.state === "")
            return
        old = (read("ai-answer.json") ?? {}).at ?? ""
        mine = true
        answer = Object.assign({}, answer, { by: t("This PC"), state: "running", text: "" })
        ask(["here"])
        field.forceActiveFocus()
    }

    // The question typed, or the last one, goes to the tasks: sent by itself later, or every day (MadoRemind)
    readonly property string laterText: field.text.trim() !== "" ? field.text.trim() : asked && !thinking ? answer.question : ""
    readonly property bool canLater: laterText !== "" && laterText.length <= 1000 && answerer !== null && page === ""
    function later(): void {
        if (!canLater || !FileStore.write(folder + "reminders-draft.txt", laterText))
            return
        field.text = ""
        popup.close()
        reminders.run()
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
            ask1st(t(quick[n].shot))
            return
        }
        clip.text = ""
        clip.paste()
        const text = clip.text.trim()
        clip.text = ""
        empty = text === ""
        if (!empty)
            ask1st(t(quick[n].text) + "\n\n" + text)
        field.forceActiveFocus()
    }

    // nobody is chosen yet: this one answers from now on. Shown at once; the helper keeps it
    function appoint(id: string): void {
        stale = JSON.stringify(read("ai.json") ?? {})
        state = Object.assign({}, state, { answer: id })
        setter.command = [helper, "--ai", "answer", id]
        setter.run()
        field.forceActiveFocus()
    }

    // what: "model" or "effort". Shown at once; the helper keeps it for the next time
    function set(what: string, value: string): void {
        if (!picked)
            return
        const id = picked.id
        stale = JSON.stringify(read("ai.json") ?? {})
        state = Object.assign({}, state, { providers: state.providers.map(p => p.id === id ? Object.assign({}, p, { [what]: value }) : p) })
        setter.command = [helper, "--ai", what, id].concat(value === "" ? [] : [value])
        setter.run()
        field.forceActiveFocus()
    }
    // the answers out of sight (Ctrl+L); a new conversation (Ctrl+N), the old one stays in the history
    function leave(how: string): void {
        old = (read("ai-answer.json") ?? {}).at ?? ""
        mine = false
        grows = false
        answer = nothing
        if (how === "new" && big)
            resize(false)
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
        grows = false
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
        if (choosing !== "service")
            choosing = ""
        const n = state.providers.length
        if (n > 0 && !answerer)
            appoint(state.providers[by > 0 ? 0 : n - 1].id)
        else if (n > 0)
            choice = state.providers[(Math.max(0, state.providers.findIndex(p => p.id === picked?.id)) + by + n) % n].id
        field.forceActiveFocus()
    }

    Timer { id: closer; interval: 150; onTriggered: root.choosing = "" }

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

    property bool opening: false
    function show(): void {
        if (popup.visible)
            return
        choice = ""
        woken = 0
        page = ""
        empty = false
        choosing = ""
        ask(["state"])
        opening = true
        look()
        opening = false
        saw()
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

    // ---------------------------------------------------------------- the AIs that open elsewhere
    property var choices: []
    readonly property var signs: ({ web: "\uEB01", app: "\uEB7F", cli: "\uEA85", local: "\uEB50" })

    function lookAtChoices(): void {
        const c = fresh("ai-choices.json")
        if (c)
            choices = c.choices
    }

    function choose(which: var): void {
        if (!which)
            return
        ask(["open", which.id])
        chooser.close()
    }

    function toggleChoices(): void {
        if (chooser.visible) {
            chooser.close()
            return
        }
        popup.close()
        lister.run()
        lookAtChoices()
        chooserList.currentIndex = 0
        chooser.place(root, bar.edge, theme.popup.gap, "center")
        chooser.open()
        Qt.callLater(() => chooserList.forceActiveFocus())
    }

    // The mouse follows the focus into a popup that opens. An entry is marked only once the mouse is moved there, or Enter would open the one
    // it happens to lie on
    property var rested: null
    function moved(area: Item, mouse: var): bool {
        const at = area.mapToGlobal(mouse.x, mouse.y), was = rested
        rested = at
        return was !== null && (Math.abs(at.x - was.x) > 1 || Math.abs(at.y - was.y) > 1)
    }

    implicitWidth: icon.implicitWidth
    implicitHeight: icon.implicitHeight
    Accessible.role: Accessible.Button
    Accessible.name: "AI"
    Accessible.onPressAction: show()

    Component.onCompleted: ask(["state"])
    Component.onDestruction: { popup.hide(); chooser.hide() }

    Timer {
        // nothing of it is on the bar: only while it can be seen, or an answer is on its way
        interval: popup.visible ? 300 : 1000
        repeat: true
        running: popup.visible || root.thinking
        triggeredOnStart: true
        onTriggered: root.look()
    }

    // the keys "MadomakaseHelper.exe --ai popup" presses (AiLaunch.cs), with and without Win still held; on the monitor in use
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

    // the same for "--ai launch"
    Hotkey {
        keys: "ctrl+shift+pause"
        screen: "active"
        onActivated: root.toggleChoices()
    }
    Hotkey {
        keys: "win+ctrl+shift+pause"
        screen: "active"
        onActivated: root.toggleChoices()
    }
    Timer {
        interval: 300
        repeat: true
        running: chooser.visible
        onTriggered: root.lookAtChoices()
    }

    Process { id: lister; command: [root.helper, "--ai", "choices"] }
    Process { id: stater }
    Process { id: opener }
    Process { id: answering }
    Process { id: setter }
    Process { id: keeper }
    Process { id: teller; command: [root.helper, "--ai", "ready"] }
    Process { id: waker; command: [root.helper, "--ai", "wake"] }
    Process { id: stopper; command: [root.helper, "--ai", "stop"] }
    Process { id: reminders; command: [root.helper, "--remind", "popup"] }
    Process { id: settings; command: [root.folder + "MadomakaseSettings.exe", "--page", "ai"] }
    Process { id: files; command: [root.folder + "MadomakaseSettings.exe", "--page", "aifiles"] }

    Connections {
        target: root.Window.window
        function onVisibleChanged() {
            if (!root.Window.window?.visible) {
                popup.hide()
                chooser.hide()
            }
        }
    }

    Connections {
        target: popup
        function onHeightChanged() {
            if (popup.visible)
                root.place()
        }
    }

    MadoIcon {
        id: icon

        bar: root.bar
        anchors.verticalCenter: parent.verticalCenter
        glyph: "\uDB85\uDF19"
        color: area.containsMouse || popup.visible || chooser.visible ? root.colors.accent : root.ready === "done" ? root.green : root.ready === "failed" ? root.colors.critical : root.colors.text
    }

    MouseArea {
        id: area

        anchors.fill: parent
        hoverEnabled: true
        cursorShape: Qt.PointingHandCursor
        acceptedButtons: Qt.LeftButton | Qt.RightButton | Qt.MiddleButton
        onClicked: mouse => {
            if (mouse.button === Qt.RightButton) {
                root.ask(["launch"])
            } else if (mouse.button === Qt.MiddleButton) {
                settings.start()
            } else {
                root.toggle()
            }
        }
    }

    ToolTip {
        popupType: Popup.Window
        visible: area.containsMouse && !popup.visible && !chooser.visible
        delay: 400
        text: (root.ready === "done" ? root.t("The answer is ready") : root.ready === "failed" ? root.t("That did not work") : root.t("Ask ") + (root.answerer?.name ?? root.t("AI"))) + "\n" + root.t("Right-click: open another AI")
        y: root.bar.edge === "bottom" ? -implicitHeight - 6 : root.height + 6
    }

    // words that do something; their key shows when the mouse is over them
    component Action: Label {
        id: action

        property string key: ""
        property string hint: ""
        property bool faint: false
        signal used()

        color: over.containsMouse ? root.colors.text : faint ? root.colors.textTertiary : root.colors.textSecondary
        font.pixelSize: faint ? 11 : 12
        ToolTip.visible: over.containsMouse && (key + hint) !== ""
        ToolTip.delay: 500
        ToolTip.text: root.t(key) + (key !== "" && hint !== "" ? ": " : "") + hint
        MouseArea { id: over; anchors.fill: parent; anchors.margins: -5; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: action.used() }
    }

    // a word in the box: opens what can be chosen, or is one of these
    component Choice: AbstractButton {
        id: word

        property string opens: ""             // "service", "model", "effort"
        property string key: ""
        property string hint: ""
        property bool chosen: false
        readonly property bool open: opens !== "" && root.choosing === opens

        focusPolicy: Qt.NoFocus
        padding: 8
        topPadding: 5
        bottomPadding: 5
        ToolTip.visible: hovered && (key + hint) !== ""
        ToolTip.delay: 600
        ToolTip.text: root.t(key) + (key !== "" && hint !== "" ? ": " : "") + hint
        onClicked: { if (opens !== "") root.choosing = open ? "" : opens }
        HoverHandler { cursorShape: Qt.PointingHandCursor }
        background: Rectangle { radius: 6; color: word.hovered || word.open || word.chosen ? root.line : "transparent" }
        contentItem: Label {
            text: word.text + (word.opens === "" ? "" : word.open ? " \u25B4" : " \u25BE")
            textFormat: Text.PlainText
            elide: Text.ElideRight
            color: !word.enabled ? root.colors.textTertiary : word.hovered || word.open || word.chosen ? root.colors.text : root.colors.textSecondary
            font.pixelSize: 12
        }
    }

    BackdropPopup {
        id: chooser

        property real reveal: 0

        title: "Mado AIs"
        width: 320
        height: chooserBody.implicitHeight
        anchor: root
        font.family: root.theme.popup.font.family
        font.pixelSize: 13
        theme: root.theme
        backdropItem: choiceSurface
        enter: NumberAnimation { target: chooser; property: "reveal"; to: 1; duration: root.theme.popup.openDuration; easing.type: Easing.OutCubic }
        exit: NumberAnimation { target: chooser; property: "reveal"; to: 0; duration: root.theme.popup.closeDuration; easing.type: Easing.InCubic }
        onVisibleChanged: { if (!visible) { reveal = 0; root.rested = null } }
        onHeightChanged: { if (visible) place(root, root.bar.edge, root.theme.popup.gap, "center") }

        Rectangle {
            id: choiceSurface

            anchors.fill: parent
            radius: root.theme.popup.radius
            color: root.theme.popup.background
            border.width: 1
            border.color: root.theme.popup.border
            opacity: chooser.reveal

            ColumnLayout {
                id: chooserBody

                width: parent.width
                spacing: 0

                RowLayout {
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.bottomMargin: 8

                    Label { Layout.fillWidth: true; text: root.t("Open an AI"); color: root.colors.text; font.pixelSize: 14; font.weight: 600 }
                    Label { text: root.t("Enter: open"); color: root.colors.textTertiary; font.pixelSize: 12 }
                }

                ListView {
                    id: chooserList

                    Layout.fillWidth: true
                    Layout.leftMargin: 6
                    Layout.rightMargin: 6
                    Layout.preferredHeight: Math.min(480, contentHeight)
                    clip: true
                    focus: true
                    boundsBehavior: Flickable.StopAtBounds
                    model: root.choices
                    Keys.onPressed: event => {
                        if (event.key === Qt.Key_Return || event.key === Qt.Key_Enter)
                            root.choose(root.choices[currentIndex])
                        else if (event.key >= Qt.Key_1 && event.key <= Qt.Key_9)
                            root.choose(root.choices[event.key - Qt.Key_1])
                        else if (event.key === Qt.Key_Escape)
                            chooser.close()
                        else
                            return
                        event.accepted = true
                    }

                    delegate: Rectangle {
                        id: one

                        required property var modelData
                        required property int index

                        width: ListView.view.width
                        height: 34
                        radius: 6
                        color: ListView.isCurrentItem ? root.colors.selected : "transparent"
                        Accessible.role: Accessible.Button
                        Accessible.name: modelData.name
                        Accessible.onPressAction: root.choose(modelData)

                        RowLayout {
                            anchors { fill: parent; leftMargin: 10; rightMargin: 10 }
                            spacing: 10

                            Label {
                                Layout.preferredWidth: 18
                                text: root.signs[one.modelData.kind] ?? ""
                                font.family: root.theme.bar.iconFont.family
                                font.pixelSize: 15
                                color: root.colors.textSecondary
                            }
                            Label {
                                Layout.fillWidth: true
                                text: one.modelData.name
                                textFormat: Text.PlainText
                                elide: Text.ElideRight
                                color: root.colors.text
                            }
                            Label { visible: one.modelData.standard; text: root.t("default"); color: root.colors.textTertiary; font.pixelSize: 11 }
                            Label { Layout.preferredWidth: 10; horizontalAlignment: Text.AlignRight; text: one.index < 9 ? one.index + 1 : ""; color: root.colors.textTertiary; font.pixelSize: 12 }
                        }
                        MouseArea {
                            id: spot
                            anchors.fill: parent
                            hoverEnabled: true
                            cursorShape: Qt.PointingHandCursor
                            onPositionChanged: mouse => { if (root.moved(spot, mouse)) chooserList.currentIndex = one.index }
                            onClicked: root.choose(one.modelData)
                        }
                    }
                }

                Label {
                    Layout.leftMargin: 16
                    Layout.topMargin: 6
                    Layout.bottomMargin: 10
                    text: root.t("Which ones: Settings > AI")
                    color: which.containsMouse ? root.colors.text : root.colors.textTertiary
                    font.pixelSize: 12
                    MouseArea { id: which; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onClicked: { settings.start(); chooser.close() } }
                }
            }
        }
    }

    BackdropPopup {
        id: popup

        property real reveal: 0

        title: "AI"
        width: root.big ? root.Screen.width - 16 : 640
        height: root.big ? Math.min(root.Screen.height, root.Screen.desktopAvailableHeight) - root.bar.height - root.theme.popup.gap - 8 : content.implicitHeight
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
            Shortcut { sequence: "F11"; enabled: popup.visible; onActivated: root.resize(!root.big) }
            Shortcut { sequence: "F1"; enabled: popup.visible; onActivated: root.turn("help") }
            Shortcut { sequence: "Ctrl+M"; enabled: popup.visible && (root.picked?.models ?? []).length > 0; onActivated: root.choosing = root.choosing === "model" ? "" : "model" }
            Shortcut { sequence: "Ctrl+L"; enabled: popup.visible && root.asked && !root.thinking; onActivated: root.leave("clear") }
            Shortcut { sequence: "Ctrl+R"; enabled: popup.visible && root.asked && !root.thinking; onActivated: root.again() }

            Shortcut { sequence: "Ctrl+D"; enabled: popup.visible && root.canLater; onActivated: root.later() }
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
                height: root.big ? parent.height : implicitHeight
                spacing: 0

                RowLayout {
                    id: top

                    Layout.fillHeight: false
                    Layout.fillWidth: true
                    Layout.margins: 14
                    Layout.leftMargin: 14 + root.side
                    Layout.rightMargin: 14 + root.side
                    Layout.bottomMargin: 10
                    spacing: 14

                    Label {
                        Layout.fillWidth: true
                        Layout.minimumWidth: 0
                        Layout.preferredWidth: 0
                        elide: Text.ElideRight
                        textFormat: Text.PlainText
                        text: root.page === "history" ? root.t("Earlier conversations") : root.page === "help" ? root.t("Keys") : (root.answer.before ?? []).length > 0 ? root.title : root.t("Ask")
                        color: root.colors.textSecondary
                        font.pixelSize: 13
                    }
                    Action { text: root.t("Folder"); hint: root.t("opens the folder the sandbox works with") + ": " + (root.state.folder ?? ""); visible: root.page === "" && root.secure && (root.state.folder ?? "") !== ""; onUsed: root.ask(["folder"]) }
                    Action { text: root.t(root.big ? "Smaller" : "Full screen"); key: "F11"; visible: root.page === "" && (root.asked || root.big); onUsed: root.resize(!root.big) }
                    Action { text: root.page === "" ? root.t("History") : root.t("Back"); key: root.page === "" ? "Ctrl+H" : "Esc"; onUsed: root.turn(root.page === "" ? "history" : root.page) }
                    Action { text: root.t("New"); key: "Ctrl+N"; hint: root.t("a new conversation"); visible: root.page === "" && root.asked; onUsed: root.leave("new") }
                }

                // ---------------------------------------------------------------- all keys
                GridLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14 + root.side
                    Layout.rightMargin: 14 + root.side
                    Layout.bottomMargin: 14
                    Layout.fillHeight: false
                    visible: root.page === "help"
                    columns: 2
                    columnSpacing: 18
                    rowSpacing: 5

                    Repeater {
                        model: root.page !== "help" ? [] : [
                            "Enter", "ask", "Shift+Enter", "new line"].concat(root.several ? ["Ctrl+Tab", "the next agent; with Shift the one before"] : []).concat([
                            "Ctrl+M", "models", "Tab", "between question and answer; there the arrows move, with Shift they select", "Alt+1, 2, 3", "explain, translate, shorten what is in the clipboard",
                            "Ctrl+Shift+C", "copy the last code", "Ctrl+R", "the last question again", "Ctrl+D", "send it later, or every day: goes to the tasks", "Ctrl+H", "earlier conversations", "Ctrl+N", "a new conversation", "F11", "all of the screen, and small again", "Ctrl+L", "hide the answers so far", "Esc", "back, close"
                        ])
                        delegate: Label {
                            required property int index
                            required property string modelData

                            Layout.fillWidth: index % 2 === 1
                            Layout.preferredWidth: index % 2 === 1 ? 400 : -1
                            wrapMode: Text.Wrap
                            text: root.t(modelData)
                            color: index % 2 === 0 ? root.colors.text : root.colors.textSecondary
                            font.pixelSize: 12
                        }
                    }
                }

                // ---------------------------------------------------------------- earlier conversations
                ColumnLayout {
                    Layout.fillWidth: true
                    Layout.leftMargin: 14 + root.side
                    Layout.rightMargin: 14 + root.side
                    Layout.bottomMargin: 12
                    Layout.fillHeight: false
                    visible: root.page === "history"
                    spacing: 8

                    MadoField {
                        id: search

                        theme: root.theme
                        Layout.fillWidth: true
                        placeholderText: root.t("Search")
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
                        Layout.preferredHeight: Math.min(contentHeight, root.big ? popup.height - 150 : 340, content.room)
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
                            radius: 6
                            color: ListView.isCurrentItem ? root.colors.selected : "transparent"

                            MouseArea { id: talkArea; anchors.fill: parent; hoverEnabled: true; cursorShape: Qt.PointingHandCursor; onPositionChanged: mouse => { if (root.moved(talkArea, mouse)) list.currentIndex = talk.index }; onClicked: root.reopen(talk.modelData.id) }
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
                    // it gets taller step by step. Not with the bar at the bottom: there the popup would have to move as well
                    property real tall: Math.max(30, Math.min(content.room, reply.implicitHeight))
                    Behavior on tall {
                        enabled: root.moves && root.grows && !root.big && popup.reveal === 1 && replyView.visible && root.bar.edge !== "bottom"
                        NumberAnimation { duration: 160; easing.type: Easing.OutCubic }
                    }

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
                    Layout.leftMargin: 6
                    Layout.rightMargin: 14
                    Layout.preferredHeight: tall
                    Layout.fillHeight: root.big
                    visible: root.page === "" && root.asked

                    TextArea {
                        ContextMenu.menu: null          // as in MadoField
                        id: reply

                        leftPadding: 8 + root.side
                        rightPadding: 6 + root.side
                        topPadding: 0
                        bottomPadding: 0

                        readOnly: true
                        textFormat: TextEdit.RichText
                        selectByKeyboard: true
                        // a read-only field shows no cursor of its own
                        cursorDelegate: Rectangle { width: 2; height: reply.cursorRectangle.height; color: root.colors.accent; visible: reply.activeFocus }
                        onActiveFocusChanged: cursorVisible = activeFocus

                        // it is all put in anew as more comes: the cursor, the selection and the place stay
                        function fill(): void {
                            const from = reply.selectionStart, to = reply.selectionEnd, at = reply.cursorPosition, y = replyView.contentItem.contentY
                            const tall = reply.implicitHeight
                            reply.text = root.whole
                            if (root.moves && root.grows && popup.reveal === 1 && root.theme.popup.background.a === 1 && reply.implicitHeight > tall) {
                                veil.y = tall
                                veil.height = reply.implicitHeight - tall
                                lift.restart()
                            }
                            if (reply.activeFocus) {
                                if (from !== to)
                                    reply.select(at === from ? to : from, at)
                                else
                                    reply.cursorPosition = Math.min(at, reply.length)
                                replyView.contentItem.contentY = y
                            }
                            Qt.callLater(replyView.follow)
                        }

                        // lies on what is new and goes away: so only that fades in, and the text stays one piece. Without the graphics card Qt
                        // does not draw the text under it anew by itself: a short first answer would stay out of sight
                        Rectangle { id: veil; width: parent.width; color: root.ground; opacity: 0; visible: opacity > 0 }
                        NumberAnimation { id: lift; target: veil; property: "opacity"; from: 1; to: 0; duration: 260; easing.type: Easing.OutQuad; onFinished: reply.update() }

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
                        ToolTip.text: reply.hoveredLink.replace(/</g, "%3C")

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
                        font.pixelSize: root.big ? 14 : 13
                        // a line beside it while the keys go there
                        background: Item { Rectangle { x: root.side; width: 2; height: parent.height; radius: 1; color: root.colors.accent; visible: reply.activeFocus } }
                    }
                }
                RowLayout {
                    id: status

                    Layout.fillHeight: false
                    Layout.fillWidth: true
                    Layout.leftMargin: 14 + root.side
                    Layout.rightMargin: 14 + root.side
                    Layout.topMargin: 8
                    Layout.bottomMargin: 12
                    visible: root.page === "" && root.asked
                    spacing: 14

                    // three dots that breathe, one after the other
                    Row {
                        Layout.rightMargin: -6
                        visible: root.thinking
                        spacing: 4

                        Repeater {
                            model: 3

                            delegate: Rectangle {
                                required property int index

                                width: 5
                                height: 5
                                radius: 2.5
                                color: root.colors.accent
                                opacity: root.moves ? 0.25 + 0.75 * root.wave(index * 0.16) : 0.7
                            }
                        }
                    }
                    Label {
                        Layout.fillWidth: true
                        Layout.minimumWidth: 0
                        Layout.preferredWidth: 0
                        elide: Text.ElideRight
                        text: root.thinking && root.answer.step === "making" ? root.t("Making the sandbox, only this once. It can take a minute...")
                            : root.thinking ? root.answer.by + root.t(" is thinking...") : root.answer.state === "failed" ? root.answer.by + root.t(": that did not work")
                            : root.answer.state === "stopped" ? root.t("Stopped") : root.answer.by
                        color: root.answer.state === "failed" ? root.colors.critical : root.colors.textTertiary
                        font.pixelSize: 12
                    }
                    // something is missing for the sandbox (AiSandbox.cs)
                    Action { text: root.t("Set up"); hint: root.t("Settings > AI"); visible: root.answer.state === "failed" && root.answer.step === "setup"; onUsed: { settings.run(); popup.close() } }
                    Action { text: root.t("Answer on this PC"); hint: root.t("your server is not there: this PC can answer this question itself"); visible: root.answer.state === "failed" && root.server !== "" && root.state.here === true; onUsed: root.askHere() }
                    Action { text: root.t("Files"); hint: root.t("what the AI has made on your server"); visible: !root.thinking && root.server !== "" && root.answer.text !== ""; onUsed: { files.run(); popup.close() } }
                    Action { text: root.t("Again"); key: "Ctrl+R"; visible: !root.thinking && root.answer.state !== ""; onUsed: root.again() }

                    Action {
                        text: root.thinking ? root.t("Stop") : root.t("Copy")
                        hint: root.thinking ? "" : root.t("the last answer")
                        visible: root.thinking ? !send.stops : root.answer.text !== ""
                        onUsed: { if (root.thinking) stopper.run(); else root.toClipboard(root.answer.text) }
                    }
                }

                // large: the question stays at the bottom, also below the keys
                Item { Layout.fillHeight: true; visible: root.big && !replyView.visible }

                // ---------------------------------------------------------------- the question, and whom it goes to
                ColumnLayout {
                    id: composer

                    Layout.fillHeight: false
                    visible: root.page !== "history"
                    Layout.fillWidth: true
                    Layout.leftMargin: 14 + root.side
                    Layout.rightMargin: 14 + root.side
                    Layout.bottomMargin: 10
                    spacing: 10

                    RowLayout {
                        Layout.fillWidth: true
                        visible: root.state.providers.length === 0
                        spacing: 12

                        Label {
                            Layout.fillWidth: true
                            text: root.t("There is no agent on this PC yet that can answer here: Claude Code, Codex, Gemini CLI or Ollama")
                            color: root.colors.textSecondary
                            wrapMode: Text.Wrap
                        }
                        Action { text: root.t("Set up"); hint: root.t("Settings > AI"); onUsed: { settings.run(); popup.close() } }
                    }

                    // nobody is chosen in advance
                    ColumnLayout {
                        Layout.fillWidth: true
                        visible: root.answerer === null && root.state.providers.length > 0
                        spacing: 6

                        Label {
                            Layout.fillWidth: true
                            text: root.t("Who answers here? Click one, or press Ctrl+Tab. You can change it at any time")
                            color: root.colors.textSecondary
                            wrapMode: Text.Wrap
                        }
                        Flow {
                            Layout.fillWidth: true
                            spacing: 4

                            Repeater {
                                model: root.state.providers

                                delegate: Choice {
                                    required property var modelData

                                    text: modelData.name
                                    onClicked: root.appoint(modelData.id)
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
                            readonly property bool blind: root.picked !== null && !root.picked.sees

                            Layout.fillWidth: true
                            wrapMode: Text.Wrap
                            textFormat: Text.PlainText
                            text: blind ? (root.picked?.name ?? "") + root.t(" cannot see pictures: choose another one") : root.t("Your question is about this screenshot")
                            color: blind ? root.colors.critical : root.colors.textSecondary
                            font.pixelSize: 12
                        }
                        Action { text: root.t("Remove"); onUsed: root.drop() }
                    }

                    // one box for all: the text, below it whom it goes to, and the button
                    Rectangle {
                        Layout.fillWidth: true
                        implicitHeight: inBox.implicitHeight + 12
                        radius: 10
                        color: root.soft
                        border.width: 1
                        border.color: root.thinking && root.moves ? root.glow(0.15 + 0.6 * root.wave(0)) : field.activeFocus ? root.glow(0.45) : root.line

                        MouseArea { anchors.fill: parent; cursorShape: Qt.IBeamCursor; onClicked: field.forceActiveFocus() }
                        ColumnLayout {
                            id: inBox

                            anchors { left: parent.left; right: parent.right; top: parent.top; margins: 6 }
                            spacing: 2

                            ScrollView {
                                Layout.fillWidth: true
                                Layout.preferredHeight: Math.min(150, Math.max(34, field.implicitHeight))

                                TextArea {
                                    ContextMenu.menu: null          // as in MadoField
                                    id: field

                                    leftPadding: 8
                                    rightPadding: 8
                                    topPadding: 7
                                    bottomPadding: 7
                                    wrapMode: TextEdit.Wrap
                                    placeholderText: root.asked ? root.t("Ask further") : root.t("Ask anything")
                                    color: root.colors.text
                                    placeholderTextColor: root.colors.textTertiary
                                    selectByMouse: true
                                    font.pixelSize: 13
                                    onTextChanged: { root.empty = false; root.wake() }
                                    Keys.onShortcutOverride: event => root.holds(event)
                                    background: null
                                    Keys.onPressed: event => {
                                        if (root.tabbed(event) || root.back(event))
                                            return
                                        if (event.text === "?" && field.text === "") {
                                            root.turn("help")
                                            event.accepted = true
                                        } else if ((event.key === Qt.Key_Return || event.key === Qt.Key_Enter) && !(event.modifiers & Qt.ShiftModifier)) {
                                            root.submit()
                                            event.accepted = true
                                        }
                                    }
                                }
                            }

                            RowLayout {
                                Layout.fillWidth: true
                                spacing: 2

                                Choice { text: root.picked?.name ?? ""; opens: root.several ? "service" : ""; key: root.several ? "Ctrl+Tab" : ""; hint: root.t(root.several ? "the next agent; with Shift the one before" : "Settings > AI chooses who answers"); visible: root.picked !== null }
                                Choice {
                                    text: (root.modelId === "" ? root.t("Model: ") : "") + root.t(root.model?.name ?? "")
                                    opens: "model"
                                    Layout.maximumWidth: 190
                                    key: "Ctrl+M"
                                    hint: root.t("models")
                                    visible: (root.picked?.models ?? []).length > 0
                                    enabled: !root.thinking
                                }
                                Choice { text: root.t("Thinking: ") + root.t(root.effort || "default"); opens: "effort"; visible: (root.picked?.efforts ?? []).length > 0; enabled: !root.thinking }
                                // where it works; a click leads to the switch for it
                                Choice {
                                    text: root.server !== "" ? root.server : root.t(root.secure ? "In the sandbox" : root.state.pending ? "No sandbox yet" : "No sandbox")
                                    hint: root.t(root.server !== "" ? "Your own server answers, in a sandbox there. Settings > AI" : root.secure ? "It works in a small virtual machine and sees only the folders you gave it. Settings > AI" : root.state.pending ? "The sandbox is not ready: until then it works on this PC itself. Settings > AI sets it up" : "It works on this PC itself. Settings > AI has a sandbox for it")
                                    visible: root.picked !== null
                                    onClicked: { settings.run(); popup.close() }
                                }
                                Item { Layout.fillWidth: true }

                                MadoVoice {
                                    theme: root.theme
                                    text: root.t("Speak")
                                    shown: field.visible
                                    onClicked: field.forceActiveFocus()
                                }
                                // the same question at another time
                                AbstractButton {
                                    id: clock

                                    implicitWidth: 28
                                    implicitHeight: 28
                                    focusPolicy: Qt.NoFocus
                                    visible: root.answerer !== null
                                    enabled: root.canLater
                                    Accessible.name: ToolTip.text
                                    ToolTip.visible: hovered
                                    ToolTip.delay: 500
                                    ToolTip.text: "Ctrl+D: " + root.t("send it later, or every day: goes to the tasks")
                                    onClicked: root.later()
                                    HoverHandler { cursorShape: Qt.PointingHandCursor }
                                    background: Rectangle { radius: 14; color: clock.hovered && clock.enabled ? root.line : "transparent" }
                                    contentItem: Label {
                                        text: "\u{f0020}"
                                        font.family: root.theme.bar.iconFont.family
                                        font.pixelSize: 16
                                        horizontalAlignment: Text.AlignHCenter
                                        verticalAlignment: Text.AlignVCenter
                                        color: clock.enabled ? clock.hovered ? root.colors.text : root.colors.textSecondary : root.colors.textTertiary
                                    }
                                }

                                // asks; while an answer comes in: stops it
                                AbstractButton {
                                    id: send

                                    readonly property bool stops: root.thinking
                                    readonly property bool ready: stops || field.text.trim() !== "" || root.picture !== null

                                    implicitWidth: 28
                                    implicitHeight: 28
                                    focusPolicy: Qt.NoFocus
                                    enabled: root.picked !== null
                                    Accessible.name: ToolTip.text
                                    ToolTip.visible: hovered
                                    ToolTip.delay: 500
                                    ToolTip.text: root.t(stops ? "Stop" : "Ask")
                                    onClicked: { if (stops) stopper.run(); else root.submit() }
                                    HoverHandler { cursorShape: Qt.PointingHandCursor }
                                    background: Rectangle {
                                        radius: 14
                                        color: send.ready ? root.colors.accent : root.line
                                        opacity: send.down ? 0.7 : send.hovered ? 0.85 : 1
                                    }
                                    contentItem: Item {
                                        // an arrow up, drawn, as a letter would not be in the middle in every font; a square: stop
                                        Repeater {
                                            model: send.stops ? [] : [[13, 9, 2, 11, 0], [10, 11.5, 2, 7, 45], [16, 11.5, 2, 7, -45]]

                                            delegate: Rectangle {
                                                required property var modelData

                                                x: modelData[0]; y: modelData[1] - (modelData[4] !== 0 ? 2 : 0); width: modelData[2]; height: modelData[3]
                                                rotation: modelData[4]
                                                radius: 1
                                                antialiasing: true
                                                color: send.ready ? root.colors.textOnAccent : root.colors.textTertiary
                                            }
                                        }
                                        Rectangle { visible: send.stops; anchors.centerIn: parent; width: 10; height: 10; radius: 2; color: root.colors.textOnAccent }
                                    }
                                }
                            }

                            // what can be chosen, while one of the words above is open: below them, so that they stay where they are
                            Flow {
                                Layout.fillWidth: true
                                Layout.leftMargin: 2
                                Layout.topMargin: 4
                                Layout.bottomMargin: 0
                                visible: root.choosing !== ""
                                spacing: 4

                                Repeater {
                                    model: root.choosing === "service" ? root.state.providers : root.choosing === "model" ? root.picked?.models ?? []
                                        : root.choosing === "effort" ? (root.picked?.efforts ?? []).map(e => ({ id: e, name: e || "default", hint: "" })) : []

                                    delegate: Choice {
                                        required property var modelData

                                        text: root.t(modelData.name)
                                        chosen: modelData.id === (root.choosing === "service" ? root.picked?.id : root.choosing === "model" ? root.modelId : root.effort)
                                        hint: root.t(modelData.hint ?? "")
                                        onClicked: {
                                            if (root.choosing === "service")
                                                root.choice = modelData.id
                                            else
                                                root.set(root.choosing, modelData.id)
                                            closer.restart()
                                        }
                                    }
                                }
                            }
                        }
                    }

                    // what is in the clipboard
                    RowLayout {
                        Layout.fillWidth: true
                        Layout.leftMargin: 2
                        spacing: 14

                        Label { text: root.picture ? root.t("Screenshot:") : root.t("Clipboard:"); color: root.colors.textTertiary; font.pixelSize: 12 }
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

                // ---------------------------------------------------------------- the most used keys, faint
                RowLayout {
                    Layout.fillWidth: true
                    Layout.fillHeight: false
                    Layout.leftMargin: 16 + root.side
                    Layout.rightMargin: 14 + root.side
                    Layout.bottomMargin: 12
                    spacing: 18

                    Label {
                        Layout.fillWidth: true
                        Layout.minimumWidth: 0
                        Layout.preferredWidth: 0
                        elide: Text.ElideRight
                        text: root.page === "history" ? root.t("Enter: open") : root.t("Enter: ask") + (root.several ? root.t("   Ctrl+Tab: next agent") : "")
                        color: root.colors.textTertiary
                        font.pixelSize: 11
                    }
                    Action { text: root.t("?: all keys"); faint: true; onUsed: root.turn("help") }
                    Action { text: root.t("Settings"); faint: true; onUsed: { settings.start(); popup.close() } }
                }
            }
        }
    }
}
