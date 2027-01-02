# Voice: speak instead of typing

[Back to the README](../README.md)

Hold **AltGr + right Ctrl**, speak, let go: the text stands where the cursor is, in every program. The speech recognition runs on your PC, without internet and without an account.

**Switch it on:** Settings > Voice > *Install*, or `mado voice install`. That fetches the speech recognition once (about 690 MB). It knows German, English and 23 more European languages and
finds out by itself which one you speak. It needs no graphics card: once it is running, a sentence takes well below a second.

| | |
|---|---|
| Hold both keys, speak, let go | the text is typed |
| Press both shortly | hands-free, until you press them again (five minutes at most) |
| Esc, while it listens | what you said is forgotten |
| The microphone in the field of the AI widget, Tasks, Timer and Calendar | the same with the mouse |

No right Ctrl on your keyboard? Settings > Voice > *Keys* has other pairs, and F9 or Pause alone.

A small sign at the bottom of the screen shows that it listens. It never presses Enter for you. Where a program runs with admin rights, or another window came to the front meanwhile, the text goes to the
clipboard instead, and the sign says so.

## More than text

The first word decides. What was done stands on the sign for some seconds: *Undo* or Esc takes it back, *As text* types it instead.

| You say | What happens |
|---|---|
| "**Task**, buy milk tomorrow at nine", "**Remind me** in ten minutes to call Bob" | a task |
| "**Timer** ten minutes", "**Wake me up** at half past six" | a timer, an alarm |
| "**Appointment**, dentist on Friday at three" | an event in [your own calendar](bar.md#your-calendar-on-the-bar); without one a task |
| "**Ask**, how warm is it in Rome?" | the AI widget opens with the answer |
| "**Computer**, night light on" | a command |

In German: *Aufgabe*, *Erinnere mich*, *Timer*, *Weck mich*, *Termin*, *Frage*, *Computer*.

**Commands:** night light, silent notifications, staying awake (on, off); microphone off; volume 30, louder, quieter, mute; next wallpaper, dark theme, light theme, or the name of a theme; next layout;
screenshot; lock; stop the timer; open the tasks, the calendar, the timer, the AI, the notifications, the launcher, the settings, or a page of them ("Computer, open the sound settings"). It is a fixed list, and
none of them can lose anything. What is not on it does nothing.

**In a field of madomakase** (the popups of the bar, the launcher) there is only text: what you say goes into that field.

## Change a marked text

Mark a text in any program and say "**Make this shorter**", "**Make this more polite**", "**Translate this into English**" or "**Correct this**". A window shows the new text: Enter puts it in place of the old one, Esc
leaves everything as it was, and you can change it there before. In a terminal Enter copies it.

This part needs an AI: the marked text goes to the one chosen in Settings > AI, in its sandbox if that is on. It gets no tools for it: no files, no commands, no web. So a text from somebody else
cannot make it do anything.

## Privacy, memory and battery

- The microphone is only open while you hold the keys, or until the second press. Nothing listens for a word.
- Neither the sound nor the text is kept, in no file and no log. A question to the AI, and a text you want changed, go to your AI as if you had typed them.
- While you do not speak it costs nothing. The speech recognition (1 GB of memory) starts when you begin to speak and ends five minutes after the last time; Settings > Voice > *Stay ready* changes that.

In a terminal: `mado voice on`, `mado voice off`, `mado voice listen` (as a short press), `mado voice remove`.

The model is Parakeet TDT 0.6b v3 by NVIDIA (CC BY 4.0), run by [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (Apache 2.0) with ONNX Runtime (MIT). They are fetched from GitHub and Hugging Face, or from a second place if
the first one is gone, and checked with their checksums.
