# AI

[Back to the README](../README.md)

**On this page:** [Your AIs](#your-ais) · [The AI widget](#the-ai-widget) · [The sandbox](#the-sandbox) · [My server](#my-server) · [Make your own](#make-your-own)

There are two things, and **Settings > AI** has both on one page:

| | |
|---|---|
| **Win+Shift+A** | lets you choose one of your AIs and opens it: a web page, an app, or a coding agent in a terminal |
| **Win+A** | opens the AI widget of the bar: you ask there, and the answer appears right there |

**No AI at all:** *Disable all AI features*, in the quick start guide (First steps) and at the top of Settings > AI. The widget, Make your
own and every mention of AI elsewhere are gone, and Win+A opens Windows' quick settings. Programs stay installed. The same switch brings it all back.

## Your AIs

**Win+Shift+A**, or a right-click on the AI icon of the bar, shows them in a list: **Enter** opens the first one, a number or a click any other.
**Settings > AI > To choose from** says which ones are in it. A new installation starts with none, and the shortcut then opens that page. The **default AI**
stands first. With only one of them switched on there is no list: it opens at once, also when the AI widget is not on the bar.
`mado ai open` always opens the default one, `mado ai open claude` that one. "Your default AI" can get a shortcut of its own in Settings > Keybindings.

- **On the web**, in your default browser: Claude, ChatGPT, Gemini, Copilot, Perplexity, Ask Brave, Google AI Mode, Le Chat, Grok, DeepSeek
- **An app**: Claude or ChatGPT, once it is installed, or OpenCode
- **In a terminal**: Claude Code, Codex, Gemini CLI, OpenCode (on Windows or in your default Linux in WSL), [herdr](https://herdr.dev) (several agents in one terminal, which go on when it is closed)
  or Docker Sandbox. A folder dialog asks where it starts; switched off, it starts in the folder you set. Claude Code, Codex and Gemini CLI have a model of their own there
- **Local**, with models on this PC or at home: Ollama in a terminal, the apps LM Studio and Jan, or the **address** of a page of your own, such as Open WebUI or llama.cpp (`http://localhost:3000`)

What is not on the PC yet stands at the end of the list: choose it, and a button installs it with winget. Docker Sandbox opens its dashboard, or at once an agent in a sandbox for the folder
(*What opens*). Those sandboxes are your own; madomakase only takes care of [the one of the widget](#the-sandbox).

If you had a shortcut of your own on Win+Shift+A before an update, it stays yours. Settings > AI says so, and Settings > Keybindings gives the list ("Choose an AI") other keys.

## The AI widget

It works like a chat: the answers above, your question in a box at the bottom, and **Enter** asks. In the box stand who answers, its model, how long it thinks, and whether it works in
[the sandbox](#the-sandbox): click one to choose. **?** shows all keys.

Claude Code (`claude -p`), Codex (`codex exec`), Gemini CLI or Ollama gets the question on its standard input, with your own account or model there. The widget has those that are installed. On a new
installation nobody is chosen yet: the widget asks once who answers, and Settings > AI > Agent changes it. Ctrl+Tab goes through them when there are several, and in the sandbox it is always the one you chose. The answer appears as it comes and can be copied. Headings, lists, tables and
code are shown as such, and each code block has its own **Copy** (Ctrl+Shift+C: the last one). The popup grows with it, up to the height of the screen; the small movements meanwhile can be
switched off (*Settings > AI > Animations*).

**You need not wait:** close the widget while it thinks. When the answer is ready, a short notice says so, with a soft plop, and the icon on the bar turns green (red when it did not work) until you open the widget.
*Settings > AI* switches the notice and the sound off, *Settings > Sound* has others to choose from. Over a game or a film in fullscreen there is neither, only the icon.

**F11**, or *Full screen* at the top, gives a long conversation all of the screen below the bar. F11 again makes it small, and so does a new conversation.

Tab changes between the question and the answer, where the arrows, Page up / down and Home / End move a cursor, with Shift they select, and Ctrl+C copies. Further questions continue the conversation, also after
closing the popup or a restart, until **Ctrl+N** starts a new one; Ctrl+L only hides the answers so far. The conversation is kept in
`%LOCALAPPDATA%\MadomakaseHelper\ai-answer.json` and goes along with each question; Claude Code saves no session of its own.
**History** (Ctrl+H) lists the earlier conversations: type to search in them, Enter goes on with one, Shift+Del deletes it. The newest 200 are kept; Settings > AI
switches that off and deletes them all.

**Explain, Translate, Shorten** (Alt+1, 2, 3) ask about the text in the clipboard, which is read only then. **Ask AI** in the [screenshot tool](settings.md#screenshots)
opens the popup with the picture, for Claude Code, Codex and Gemini CLI; Ollama cannot see pictures here. **Ctrl+D** gives the question to the [tasks](bar.md#tasks-for-the-ai): the AI gets it later, or every day.

**Settings > AI** also has instructions for every answer ("Keep it short"). In the popup **Ctrl+M** shows the models and **Ctrl+R** asks the last
question again, e.g. with another one. The models come from the tools: Codex' list for your account, what Ollama has on this PC,
and the names of Claude Code and Gemini CLI that always mean the newest version. Any other name can be typed in Settings.
Madomakase sends nothing itself. **Win+A** opens the popup, ready to type, and closes it
(Settings > Keybindings changes it). Without that shortcut Win+A opens Windows' Quick Settings again.

## The sandbox

**Settings > AI > Answer in the sandbox**: Claude Code or Codex then works in a small virtual machine, made with [Docker Sandbox](https://docs.docker.com/ai/sandboxes/), and sees only the
folders you give it, the question, the conversation and a screenshot you ask about. The row *Set up* shows what is missing, with one button at a time: the program, a part of Windows
(admin rights and a restart), your free Docker account, Docker's rule for the internet, and the sign-in to your AI account. Then the sandbox is made, which loads some hundred MB the first
time. **From then on the widget uses it for every question.** Until then it answers without it, and says so in the box.

If it stays at one step: *Restart Windows now* is needed once after the part of Windows was switched on; if it still says so afterwards, virtualization is off in the BIOS or the hypervisor of Windows is.
When Docker Sandbox itself has a problem, the row shows what it says, and **Look closer** runs its own check (`sbx diagnose`).

It is only for the AI widget and the [tasks](bar.md#tasks-for-the-ai) you send to the AI, which run by the same rules while nobody watches. If you want coding agents in sandboxes for other work, make them yourself (`sbx run` in a terminal); Madomakase leaves them alone.

| | |
|---|---|
| Sandbox folder | `mado-sandbox` in your user folder, or another one. The agent may *change files* there (no way back, so put copies in it), *save copies* (corrected and new files go to the folder `Corrected` inside it, and yours cannot be changed) or *only read* |
| More folders | none, or as many as you like, each *only read* or *change files* |
| Internet | *Only the AI*: nothing but the service that answers (it can still search the web on its side). *Only these*: that, and the addresses you list; everything else is blocked. *Usual*: what Docker Sandbox allows in general. *All addresses*. For the last two: addresses that are blocked, and the home network (with Tailscale) stays out of reach unless you allow it; for *Usual* also addresses on top |
| Commands | off, or on: for Word, Excel, PowerPoint and PDF files, and for anything else that a command does better, such as sums or converting files |
| System | memory and processor cores at most |

- Once the sandbox was ready, no answer comes from outside it by accident: when something is missing, the widget says so, and **Set up** leads to the settings. It answers without the sandbox again when you switch it off there, or when Docker Sandbox is no longer on the PC.
- Without the sandbox the agent works on your PC itself. It gets no tools there that run commands or change files, and none of the services (MCP) you connected with it.
- Put files into the folder, ask in the popup ("correct the spelling in all files"), and find the result there: **Folder** at the top of the popup opens it. Text files of any kind work at once; for Word (`.docx`), Excel (`.xlsx`), PowerPoint (`.pptx`) and PDF files switch on *Let it run commands*. The old `.doc` and `.xls` are not among them, and a corrected PDF is written anew, so look at its layout.
- It cannot be given a folder to write to where programs, their settings or scripts that start by themselves are (Windows, Program Files, AppData, the PowerShell profile, hidden folders).
- Commands run behind a second lock inside the sandbox (bubblewrap, through Claude Code): without internet and admin rights, and they write only in the folders where it may change files. Docker lets every sandbox open pages in your browser and use your SSH keys; this lock keeps commands away from both. For it and for the documents some packages are loaded once, from Debian and PyPI.
- Look at files from it as at files from anybody else before you open a program or a script among them.
- Apart from that it can only read and search, as without the sandbox: no services connected with your AI account. Your GitHub sign-in in Docker Sandbox is kept out of it, too.
- The sandbox stops about a minute after an answer, or at once when it could change files, and needs two to three seconds to start again. It starts while you type, so you rarely wait for it. Docker's own background program stays (about 200 MB).
- Other settings make another sandbox, and the one from before is removed. When you switch it off, it stays for the next time, with a button that removes it; uninstalling removes it, too. Your folders stay.
- Ollama and Gemini CLI cannot work in it: they answer only while it is off.
- *Only these* takes whole sites (`example.com`, `*.example.org`, also with a port), not single pages: Docker looks at the name of the address, not at what comes after it. A search is done by the service of your AI, so it also finds other sites, but cannot open them. If Docker allows an address only as a part of a larger one (`*.github.com`), the answer says so: allow the larger one, or leave it out.
- *Only the AI* and *Only these* need Docker's rule *Balanced* or *Locked down*. Docker decides by the name of the address, and says itself that there are ways around that; see `sbx policy --help`.
- Up to 0.8.9 there were profiles for other work with Docker Sandbox. They are gone, but the sandboxes made with them are still there: `sbx ls` lists them, `sbx rm <name>` removes one.

## My server

One PC at home can answer for the others: with Madomakase Server on it (a program of its own, not public yet), the AI widget of your laptop needs no Docker, no agent and no AI account.
On the server: **AI > Add a device**, which copies a code. On this PC: paste it in **Settings > AI > My server**. The box of the widget then shows the name of the server.

- It is reached in your home network or over a VPN, encrypted, and only if it shows the certificate that came with the code. The key in the code is for this PC alone and is kept in Windows Credential Manager; on the server you can take one PC out.
- The question, the conversation, your instructions and a screenshot you ask about go there. It sees no files of this PC, and it answers in a sandbox that is only for you: the one of your tasks, if the server knows whose PC this is, with a folder there that keeps its files.
- What the AI may do there, its folders and the addresses it may open, is chosen on the server, not here: the row *Rules of the server* shows it. The settings for the sandbox of this PC are not shown while the server answers, and `mado ai` does not change them. The model and how long it thinks you still choose here.
- [Tasks for the AI](bar.md#tasks-for-the-ai) are done there, too. When the server is not there they wait and try again.
- When it does not answer, the widget says so and offers **Answer on this PC**, if there is an agent. It never does that by itself.
- The switch in that row lets this PC answer itself again; *Disconnect* forgets the server and the key. Either way the agent and the sandbox of this PC are back in Settings, as you had set them. They also count when you choose **Answer on this PC**.

## Make your own

**Settings > Make your own** shows all you can make: *Theme*, *Widget*, *Tool*, *Shortcut* and *Window rule*. Choose one, describe what you want, and press Start. Your coding agent (Claude Code,
Codex or Gemini CLI, with your own account) opens in a terminal in `%USERPROFILE%\madomakase-own`, with a guide to
Madomakase's methods, design and rules (`tools/own-guide.md`). The request tells the agent to keep to it, so you
only say what you want; **Read** shows the guide. By hand it works too.

Tools and widgets are checked for the same safety rules madomakase keeps itself. One that wants admin rights, runs text or a download as a program, sends
without encryption, switches off the check of certificates, waits for connections or changes Defender or the firewall is "Not ready", with the file and the
line. What may be right but you should know stands below it: it goes on the internet, deletes something, seems to use the microphone or to have a password
in it. The check finds mistakes, not somebody who hides something: it is code that runs with your rights, so add only what you trust.

What was made is listed below that:

- a **theme** gets checked for all its colours and goes to Themes with **Add**
- a **widget** goes onto the bar with **Add**; its place: Settings > Bar
- a **tool** is a script: **Run** tries it, **Shortcut** leads to Settings > Keybindings, where it is under *My tools*
- a **shortcut** ("Win+G opens Steam", "which keys are free?") is only a proposal: you see the old and the new keys and press **Apply**. Refused are
  keys that are taken (with free ones to choose from), that Windows or typing need, and changes that leave no key for the terminal, Settings and
  the like. When GlazeWM does not take the new config, the old one is put back
- a **window rule** ("Spotify on workspace 5", "the calculator floats") is a proposal, too. It counts for windows opened after that; one you
  move by hand stays where you put it

For these two, **Take out** brings back what was there before.

It is code that runs on your PC with your rights, so add only what you trust. Updates and the uninstaller leave the folder alone, and
**Take out** removes something from the desktop, not from the folder. From a terminal: `MadomakaseHelper.exe --own check`.
