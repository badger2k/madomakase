// VoicePage: Settings > Voice: speak instead of typing (Voice.cs). The switch, the download of the engine (VoiceEngine.cs), the keys, and what may be done with
// what was said. Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

sealed class VoicePage : Page
{
    public VoicePage() : base("voice", "Voice", "Speak instead of typing. What you say stays on this PC.") { }

    static volatile int percent = -1;                                                          // of the download; -1: none runs
    static ManualResetEvent stop;
    Note far;
    string tried = "";

    protected override void Build() { Render(); }
    void Again() { Body.SuspendLayout(); Body.Clear(); Render(); Body.ResumeLayout(); Body.Restack(); }

    void Render()
    {
        var s = HelperSettings.Load();
        bool ready = VoiceEngine.Ready, on = VoiceSettings.On(s) && ready;
        if (!VoiceEngine.Fits) { Body.Add(new Row("Speak instead of typing", "This needs Windows for 64 bit processors of Intel or AMD"), 0); return; }
        if (percent >= 0)
        {
            var no = new Btn("Cancel", false) { Width = Theme.Px(110) };
            no.Pressed += delegate { var e = stop; if (e != null) e.Set(); };
            Body.Add(new Row("Speak instead of typing", "The speech recognition is fetched. You can leave this page", no), 0);
            Body.Add(far = new Note(percent + " %", 1), 6);
            return;
        }
        if (!ready)
        {
            var get = new Btn("Install", true) { Width = Theme.Px(110) };
            get.Pressed += Fetch;
            Body.Add(new Row("Speak instead of typing", "Hold AltGr + right Ctrl, speak, let go: the text stands where the cursor is. For this the speech recognition is fetched once, about " + VoiceEngine.Megabytes + " MB. It works without internet and without an account", get), 0);
            Credits();
            return;
        }
        var use = new Toggle { Checked = on };
        use.Changed += v => { VoiceSettings.Set("on", v); Again(); Say(v ? "Hold the keys and speak" : "Voice is off"); };
        Body.Add(new Row("Speak instead of typing", "Hold the keys, speak, let go: the text stands where the cursor is. A short press of both: hands-free until the next press. Esc forgets it. The microphone is only on meanwhile", use), 0);
        if (on)
        {
            var keys = new Chooser { Options = VoiceSettings.Pairs.Select(p => Lang.X(p.Name)).ToArray() };
            keys.Index = Array.IndexOf(VoiceSettings.Pairs, VoiceSettings.KeysOf(s));
            keys.Changed += i => { VoiceSettings.Set("keys", VoiceSettings.Pairs[i].Id); Say("Saved"); };
            Body.Add(new Row("Keys", "Both together. For a keyboard without a right Ctrl take another pair", keys), 0);
            var field = new Input(Theme.Px(320), false) { Text = tried };
            field.Box.TextChanged += delegate { tried = field.Text; };
            Body.Add(new Row("Try it", "Click into the field, hold the keys and say something", field), 0);

            Body.Add(new Heading("What you say", "The first word decides. Everything done can be taken back for some seconds: Undo, or Esc"), 0);
            var sort = new Toggle { Checked = VoiceSettings.Sorts(s) };
            sort.Changed += v => VoiceSettings.Set("sort", v);
            Body.Add(new Row("Tasks, timers and questions", "\"Task, buy milk tomorrow at nine\", \"Timer ten minutes\", \"Appointment, dentist on Friday at three\", \"Ask, how warm is it in Rome?\"", sort), 0);
            var commands = new Toggle { Checked = VoiceSettings.Commands(s) };
            commands.Changed += v => VoiceSettings.Set("commands", v);
            Body.Add(new Row("Commands", "\"Computer, night light on\", \"Computer, dark theme\", \"Computer, volume 30\", \"Computer, open my tasks\", \"Computer, lock\". Only from a fixed list, none can lose anything", commands), 0);
            var change = new Toggle { Checked = VoiceSettings.Changes(s) };
            change.Changed += v => VoiceSettings.Set("change", v);
            Body.Add(new Row("Change marked text", "Mark a text and say \"Make this shorter\" or \"Translate this into English\": your AI writes it anew, and you see it before it is put in. The text goes to the AI chosen in Settings > AI", change), 0);

            Body.Add(new Heading("Memory", null), 0);
            var stay = new Chooser { Options = VoiceSettings.MinuteChoices.Select(m => m == 0 ? Lang.X("Always") : m == 1 ? Lang.X("1 minute") : string.Format(Lang.X("{0} minutes"), m)).ToArray() };
            stay.Index = Array.IndexOf(VoiceSettings.MinuteChoices, VoiceSettings.Minutes(s));
            stay.Changed += i => { VoiceSettings.Set("minutes", VoiceSettings.MinuteChoices[i]); Say("Saved"); };
            Body.Add(new Row("Stay ready", "How long the speech recognition stays in memory after you spoke: about 1 GB. After that the first text takes 3 seconds longer", stay), 0);
        }
        else
        {
            var away = new Btn(sure ? "Really?" : "Remove", false) { Width = Theme.Px(110) };
            away.Pressed += delegate { if (!sure) { sure = true; away.Text = "Really?"; away.Invalidate(); return; } Away(); };
            Body.Add(new Row("Remove the speech recognition", "Frees about " + VoiceEngine.Megabytes + " MB on the disk", away), 0);
        }
        Credits();
    }
    bool sure;
    public override void Hidden() { sure = false; }

    void Credits() { Body.Add(new Note("Speech recognition: Parakeet TDT 0.6b v3 by NVIDIA (CC BY 4.0), run by sherpa-onnx (Apache 2.0) and ONNX Runtime (MIT)", 2), 10); }

    void Fetch()
    {
        percent = 0;
        stop = new ManualResetEvent(false);
        Again();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string wrong = null;
            bool ended = false;
            int said = -1;
            try { VoiceEngine.Install(p => { percent = p; if (p == said) return; said = p; Ui(() => { if (far != null && !far.IsDisposed) { far.Text = p + " %"; far.Invalidate(); } }); }, stop); VoiceSettings.Set("on", true); }
            catch (OperationCanceledException) { ended = true; }
            catch (Exception e) { wrong = e.Message; }
            percent = -1;
            Ui(() => { far = null; Again(); if (wrong != null) Fail(wrong); else Say(ended ? "Canceled" : "Ready: hold the keys and speak"); });
        });
    }

    void Away()
    {
        sure = false;
        ThreadPool.QueueUserWorkItem(delegate
        {
            string wrong = null;
            try { VoiceSettings.Set("on", false); VoiceEngine.Remove(); } catch (Exception e) { wrong = e.Message; }
            Ui(() => { Again(); if (wrong == null) Say("Removed"); else Fail(wrong); });
        });
    }

    void Ui(Action what) { try { BeginInvoke(what); } catch (InvalidOperationException) { } }
}
