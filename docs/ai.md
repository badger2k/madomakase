# AI

[Back to the README](../README.md)

**On this page:** [The AI popup](#the-ai-popup) · [Secure answers](#secure-answers) · [Docker Sandbox](#docker-sandbox) · [Make your own](#make-your-own)

## The AI popup

**AI** works like a chat: the answers above, your question in a box at the bottom. In the box stand the service, its model and how long it thinks: click one to choose, or go through the services with Ctrl+Tab (with Shift: back), and Enter asks. For a tool that can do both, **Answer here / Own window** (Ctrl+O) says where; Ctrl+Enter always opens the default service in its own window. **?** shows all keys. Tab changes between the question and the answer, where the arrows, Page up / down and Home / End move a cursor, with Shift they select, and Ctrl+C copies. Web pages
open in the default browser with the question in them where the site takes one (Claude, ChatGPT, Ask Brave, Perplexity,
Copilot, Google AI Mode, Le Chat, Grok); else, and for the Claude and ChatGPT apps, it goes to the clipboard. Claude Code, Codex,
Gemini CLI and Ollama open in a Windows Terminal window of their own, with the model set in Settings > AI; a folder dialog asks
where each time (it can be switched off there). **Docker Sandbox** starts a coding agent (Claude Code, Codex, Copilot, ...)
in a Docker sandbox with that folder (`sbx run`, after `sbx login` once); the question goes to the clipboard. What the agent may use
is a [profile](#docker-sandbox), chosen with Ctrl+M. For answers in the popup from a sandbox: [secure answers](#secure-answers).

**No AI at all:** *Disable all AI features*, in the quick start guide (First steps) and at the top of Settings > AI. The popup, Make your
own, Docker Sandbox and every mention of AI elsewhere are gone, and Win+A opens Windows' quick settings. Programs stay installed. The same switch brings it all back.

**Enter** answers in the popup itself (without a tool for that, it asks the default service): Claude Code (`claude -p`), Codex (`codex exec`), Gemini CLI or Ollama gets the
question on its standard input in an empty folder, with your own account or model there; the answer appears as it comes and
can be copied. Headings, lists, tables and code are shown as such, and each code block has its own **Copy** (Ctrl+Shift+C: the last one). The popup grows with it, up to the height of the screen; the small movements meanwhile can be switched off (*Settings > AI > Animations*). Further questions continue the conversation, also after
closing the popup or a restart, until **Ctrl+N** starts a new one; Ctrl+L only hides the answers so far. The conversation is kept in
`%LOCALAPPDATA%\MadomakaseHelper\ai-answer.json` and goes along with each question; Claude Code saves no session of its own.
**History** (Ctrl+H) lists the earlier conversations: type to search in them, Enter goes on with one, Shift+Del deletes it. The newest 200 are kept; Settings > AI
switches that off and deletes them all.

**Explain, Translate, Shorten** (Alt+1, 2, 3) ask about the text in the clipboard, which is read only then. **Ask AI** in the [screenshot tool](settings.md#screenshots)
opens the popup with the picture, for Claude Code, Codex and Gemini CLI; Ollama cannot see pictures here. A web page or an app gets it through the clipboard.

**Settings > AI** switches each service on or off, chooses the default and the tool that answers, its **model** (one for answers in
the popup and another for the tool in a terminal), how long it
thinks, and instructions for every answer ("Keep it short"). In the popup **Ctrl+M** shows the models and **Ctrl+R** asks the last
question again, e.g. with another one. The models come from the tools: Codex' list for your account, what Ollama has on this PC,
and the names of Claude Code and Gemini CLI that always mean the newest version. Any other name can be typed in Settings.
**Ctrl+T** goes on in a terminal, when a conversation gets long or is worth keeping: it is saved as a text file in *Documents > AI conversations*, and
the tool starts there and reads it, with what you had typed as the next question. From then on it is a session of that tool, which can be taken up again
later (`claude --resume`). Ollama reads no files: there the conversation goes to the clipboard.
Madomakase sends nothing itself. **Win+A** opens the popup, ready to type, and closes it
(Settings > Keybindings changes it). Without that shortcut Win+A opens Windows' Quick Settings again.

## Secure answers

**Settings > AI > Answer in a sandbox**: Claude Code or Codex then answers your questions in the AI popup from a small virtual machine, made with
[Docker Sandbox](https://docs.docker.com/ai/sandboxes/). It sees nothing of your PC but the question, the conversation and a screenshot you ask about. The row *Set up* shows
what is missing, with one button at a time: the program, a part of Windows (admin rights and a restart), your free Docker account, Docker's rule for the internet, and the
sign-in to your AI account. The popup then says **Answer here (secure)**, and so does each answer. Making the sandbox loads some hundred MB the first time.

| | |
|---|---|
| Internet | *Only the AI*: nothing but the service that answers (it can still search the web on its side). *Usual*: what Docker Sandbox allows in general. *Everything*. For the last two: addresses that are blocked, and the home network stays out of reach unless you allow it; for *Usual* also addresses on top |
| Folder | none, or one of yours, where it can *only read*; *save copies*: corrected and new files go to the folder `Corrected` inside it, and yours cannot be changed; or *change files* themselves, with no way back |
| Commands | off, or on: for Word, Excel, PowerPoint and PDF files, and for anything else that a command does better, such as sums or converting files |
| System | memory and processor cores at most |

- When something is missing, there is **no answer**, never one from outside the sandbox. **Set up** in the popup leads to the settings.
- Put files into the folder, ask in the popup ("correct the spelling in all files"), and find the result there: **Folder** at the top of the popup opens it. Text files of any kind work at once; for Word (`.docx`), Excel (`.xlsx`), PowerPoint (`.pptx`) and PDF files switch on *Let it run commands*. The old `.doc` and `.xls` are not among them, and a corrected PDF is written anew, so look at its layout.
- It cannot be given a folder to write to where programs, their settings or scripts that start by themselves are (Windows, Program Files, AppData, the PowerShell profile, hidden folders).
- Commands run behind a second lock inside the sandbox (bubblewrap, through Claude Code): without internet and admin rights, and they write only in that folder. Docker lets every sandbox open pages in your browser and use your SSH keys; this lock keeps commands away from both. For it and for the documents some packages are loaded once, from Debian and PyPI.
- Look at files from it as at files from anybody else before you open a program or a script among them.
- Apart from that it can only read and search, as without the sandbox: no services connected with your AI account. Your GitHub sign-in in Docker Sandbox is kept out of it, too.
- The sandbox stops about a minute after an answer and needs two to three seconds to start again. Docker's own background program stays (about 200 MB).
- Other settings make another sandbox, and the one from before is removed; so it is when you switch this off or uninstall. Your own sandboxes and the rules for all of them are left alone.
- Ollama answers as before: it is only a model on your PC and opens nothing. Gemini CLI cannot answer in a sandbox and opens in a terminal then. Tools in a terminal run as before.
- *Only the AI* needs Docker's rule *Balanced* or *Locked down*. Docker decides by the name of the address, and says itself that there are ways around that; see `sbx policy --help`.

## Docker Sandbox

[Docker Sandbox](https://docs.docker.com/ai/sandboxes/) runs a coding agent in a small virtual machine of its own. **Settings > Docker Sandbox** shows
what it needs, step by step (the program, a Windows feature with admin rights and a restart, your Docker account), and has the **profiles**:

| | |
|---|---|
| Folder | the agent can change it, works on a copy (Git), can only read it, or gets none; further folders, `:ro` at the end for only reading |
| Internet | what Docker Sandbox allows in general, everything, or nothing; hosts that are allowed or blocked on top; the home network stays out of reach unless you allow it |
| System | memory and processor cores at most; remove the sandbox when the agent ends |

*Normal*, *Read only* and *Strict* are there from the start. A sandbox gets its rights when it is made, so Madomakase makes one for each profile and
folder, and a new one after a profile was changed. The old ones are listed on the page, with a button that removes them. Your other sandboxes are left alone.
The AI service an agent works with needs the internet, so with *Nothing* only `shell` is of use. When the agent can only read your folder, it writes in
`~\madomakase-sandboxes`.

## Make your own

**Settings > Make your own** shows all you can make: *Theme*, *Widget*, *Tool*, *Shortcut* and *Window rule*. Choose one, describe what you want, and press Start. Your coding agent (Claude Code,
Codex, Gemini CLI or Docker Sandbox, with your own account) opens in a terminal in `%USERPROFILE%\madomakase-own`, with a guide to
Madomakase's methods, design and rules (`tools/own-guide.md`). The request tells the agent to keep to it, so you
only say what you want; **Read** shows the guide. By hand it works too. What was made is listed below that:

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
