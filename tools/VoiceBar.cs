// The widget Voice on the bar (MadoSpeak.qml): while it is there, it shows what else the small popup of Voice.cs shows: bars that move with the voice, that it
// thinks, what was done, and the way back. Which of the two: VoiceSettings.Place. Over full screen, or without the bar, it is always the popup.
//
// The widget sleeps until an inner shortcut wakes it (Ctrl+Alt+Shift+F15), then it reads voice-bar.json some times a second until that file is gone. What stands
// there is how loud it is, and what was done ("Task: buy milk") for the seconds that it is shown. A text that is only typed never gets there.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

static partial class Voice
{
    static bool inBar, pulses, pillToo = true;                                                       // where it shows, from Begin or Say to Hide
    static string told = "";
    static int toldAt;
    static string BarFile { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "voice-bar.json"); } }

    static bool Shown { get { return inBar || pill.There; } }

    static void Choose(Dictionary<string, object> s)
    {
        string where = VoiceSettings.Place(s);
        inBar = where != "popup" && Launcher.BarRuns && !Fullscreen.Active;
        pillToo = !inBar || where == "both";
        pulses = VoiceSettings.Pulse(s) != "off" && Launcher.BarRuns && !Fullscreen.Active;
        told = "";
    }

    static void TellBar()
    {
        int now = Environment.TickCount;
        // only the pulse (MadoPulse.qml): it is told that it listens, and nothing of what was said
        if (!inBar && state != 1) { if (told != "") { told = ""; Gone(); } return; }
        if (state == 1 && told != "" && unchecked(now - toldAt) < 110) return;
        var o = new Dictionary<string, object> { { "what", state == 1 ? "listen" : state == 2 ? "think" : "said" } };
        if (!inBar) { }
        else if (state == 1) { o["levels"] = bars.Skip(bars.Length - 9).Select(b => (object)(int)(100 * b)).ToList(); o["held"] = held; }
        else if (state != 2) { o["head"] = head; o["note"] = note; o["undo"] = undo != null; o["text"] = asText != null && buttons.Any(b => b.What == AsText); }
        if (state != 3) o["at"] = (now & 0x7fffffff) / 1000;                                   // it still works: the bar gives up when nothing changes any more
        string text = Json.Write(o);
        if (text == told) return;
        try { File.WriteAllText(BarFile, text); } catch (IOException) { return; } catch (UnauthorizedAccessException) { return; }      // the widget reads it just now: next time
        bool first = told == "";
        told = text; toldAt = now;
        if (first) Wake();
    }

    // the keys of the widget. Those that are down already stay out of it, or the program in front would think that they were let go
    static void Wake()
    {
        var keys = new List<uint>();
        foreach (uint k in new uint[] { 0x11, 0x12, 0x10 }) if (!Down((int)k)) keys.Add(k);
        keys.Add(0x7E);
        WinKeyMask.Press(keys.ToArray());
    }

    static void LeaveBar()
    {
        inBar = pulses = false; pillToo = true; told = "";
        Gone();
    }
    static void Gone()
    {
        try { File.Delete(BarFile); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
