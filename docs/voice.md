# Voice: speak instead of typing

[Back to the README](../README.md)

Hold **AltGr + right Ctrl**, speak, let go: the text stands where the cursor is, in every program. The speech recognition runs on your PC, without internet and without an account.

**Switch it on:** Settings > Voice > *Install*, or `mado voice install`. That fetches the speech recognition once (about 690 MB). It knows German, English and 23 more European languages and
finds out by itself which one you speak. It needs no graphics card: once it is running, a sentence takes well below a second. There are [other models](#which-model-listens), too.

| | |
|---|---|
| Hold both keys, speak, let go | the text is typed |
| Press both shortly | hands-free, until you press them again (five minutes at most). Settings > Voice > *Start with a short press* switches that off: then only holding them records, and what you touch by accident is forgotten |
| Esc, while it listens | what you said is forgotten |
| The microphone in the field of the AI widget, Tasks, Timer and Calendar | the same with the mouse |

No right Ctrl on your keyboard? Settings > Voice > *Keys* has other pairs, and F9 or Pause alone.

A small sign at the bottom of the screen shows that it listens. If you would rather have it on the bar: Settings > Voice > *Where it shows*, or `mado voice where on-the-bar`. Small bars move with your
voice there, then what was done stands beside the icon for some seconds: a click takes it back, a right-click types it as text. Over full screen, where there is no bar, the sign comes as before.
The bar itself can pulse while the microphone is on, with the popup, too: Settings > Voice > *Pulsing bar*, or `mado voice pulse line | whole-bar | off`. It never presses Enter for you. Where a program runs with admin rights, or another window came to the front meanwhile, the text goes to the
clipboard instead, and the sign says so.

## More than text

The first word decides. What was done stands on the sign for some seconds: *Undo* or Esc takes it back, *As text* types it instead.

| You say | What happens |
|---|---|
| "**Task**, buy milk tomorrow at nine", "**Remind me** in ten minutes to call Bob" | a task |
| "**Timer** ten minutes", "**Wake me up** at half past six" | a timer, an alarm |
| "**Appointment**, dentist on Friday at three" | an event in [your own calendar](bar.md#your-calendar-on-the-bar); without one a task |
| "**Ask**, how warm is it in Rome?" | the AI widget opens with the answer |
| "**AI task**, every day at eight the weather in Rome", "**Ask the AI** every day at eight how the weather will be" | a task for the AI: it works by itself, and the answer is in the Tasks widget |
| "**Computer**, night light on" | a command |

In German: *Aufgabe*, *Erinnere mich*, *KI-Aufgabe* (or *Aufgabe an die KI*), *Timer*, *Weck mich*, *Termin*, *Frage*, *Computer*.

**Commands:** night light, silent notifications, staying awake (on, off); microphone off; volume 30, louder, quieter, mute; next wallpaper, dark theme, light theme, or the name of a theme; next layout;
screenshot; lock; stop the timer; open the tasks, the calendar, the timer, the AI, the notifications, the launcher, the settings, or a page of them ("Computer, open the sound settings"). It is a fixed list, and
none of them can lose anything. What is not on it does nothing.

**In a field of madomakase** (the popups of the bar, the launcher) there is only text: what you say goes into that field.

**Further words:** Settings > Voice > *Built-in words* takes words of yours for each of them ("note" for a task, another name instead of "Computer"), and switches single ones off. Those that are built in stay.

## Commands of your own

Settings > Voice > *New command*: what you say after "Computer", and what happens then.

| | |
|---|---|
| Open something | a program, a folder, a file or a web page (https) |
| Write a text | an address, a greeting, a prompt: it is typed where the cursor is |
| Press keys | goes to the window in front, for example Ctrl+Shift+M |
| A command of mado | `wallpaper next`, `caffeine on` ... Not `uninstall` and `make`. Nobody is there to answer a question, so what asks one does nothing |
| One of my tools | from [Make your own](../README.md) |
| Ask the AI | always the same question; the AI widget opens with the answer |
| Task for the AI | works in the background, also with a time |

With *Also without "Computer"* it works when you say nothing else than these words. What happens is fixed when you save it: no word of what you say goes into it. In a terminal:
`mado voice command add "good night" mado "caffeine off"`, `mado voice commands`.

## The text itself

- **Leave out fillers** (on): "uh", "um", and a word said twice.
- **Spoken signs** (off): "comma", "full stop", "question mark", "colon", "open bracket", "new line", "new paragraph". The recognition puts most signs by itself. A text with several lines is pasted as a whole, so that no Enter
  sends it off; in a terminal a new line stays a space, as it would run what is before it.
- **Names and words**: how a name is written, and what the recognition makes of it ("mado makase" becomes "Madomakase").

## Which model listens

Settings > Voice > *Speech recognition*, or `mado voice models`. Several can be installed, one is used. The times are for a sentence of five seconds on an ordinary desktop PC with a middle-class graphics card.

| | On the disk | In memory | A sentence | |
|---|---|---|---|---|
| Standard | 690 MB | 0.8 GB | 0.2-0.3 s | Parakeet v3: 25 European languages |
| More accurate | 690 MB | 0.7 GB | 0.2-0.3 s | Parakeet Ultra: the same languages, newer, fewer mistakes in the tests of its makers |
| Small | 155 MB | 0.3 GB | 0.1-0.2 s | FastConformer: German, English, Spanish, French |
| Whisper Turbo | 590 MB | graphics card | 0.3 s | 99 languages |
| Whisper Large | 1.1 GB | graphics card | 0.5 s | 99 languages, better with rare ones and bad sound |

Whisper needs a graphics card with 4 GB of its own memory (NVIDIA, AMD or Intel, through Vulkan). The very first time it takes about 15 seconds to get ready for that card. Only with Whisper a language can be fixed.

## Change a marked text

Mark a text in any program and say "**Make this shorter**", "**Make this more polite**", "**Translate this into English**" or "**Correct this**". A window shows the new text: Enter puts it in place of the old one, Esc
leaves everything as it was, and you can change it there before. In a terminal Enter copies it.

This part needs an AI: the marked text goes to the one chosen in Settings > AI, in its sandbox if that is on. It gets no tools for it: no files, no commands, no web. So a text from somebody else
cannot make it do anything.

## Privacy, memory and battery

- The microphone is only open while you hold the keys, or until the second press. Nothing listens for a word.
- Neither the sound nor the text is kept, in no file and no log. A question to the AI, and a text you want changed, go to your AI as if you had typed them.
- While you do not speak it costs nothing. The speech recognition (up to 1 GB of memory) starts when you begin to speak and ends five minutes after the last time; Settings > Voice > *Stay ready* changes that.

In a terminal: `mado voice on`, `mado voice off`, `mado voice listen` (as a short press), `mado voice remove`.

The models: Parakeet TDT 0.6b v3 and FastConformer by NVIDIA and Parakeet Ultra by Moondream (all CC BY 4.0), run by [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache 2.0) with ONNX Runtime (MIT); Whisper by OpenAI (MIT), run by
[whisper.cpp](https://github.com/ggml-org/whisper.cpp) in the build of [Whisper.net](https://github.com/sandrohanea/whisper.net) (both MIT). They are fetched from GitHub, Hugging Face and NuGet and checked with their checksums.
