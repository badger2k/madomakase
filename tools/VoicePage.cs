// VoicePage: Settings > Voice: speak instead of typing (Voice.cs). The switch, the keys, which model listens (VoiceEngine.cs), what becomes of the text
// (VoiceText.cs), and what may be done with what was said: the built-in words and the user's own commands (VoiceOwn.cs). Three things have a view of
// their own in the same page: one command, the built-in words, the names. Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

sealed class VoicePage : Page
{
    public VoicePage() : base("voice", "Voice", "Speak instead of typing. What you say stays on this PC.") { }

    static volatile int percent = -1;                                                          // of the download; -1: none runs
    static VoiceEngine.Model loading;
    static ManualResetEvent stop;
    Row far;
    string tried = "", sure = "";                                                              // sure: the model whose "Remove" was pressed once

    string view = "";                                                                          // "", "own", "built", "names"
    VoiceOwn.Command edit;
    readonly Dictionary<string, Action> waiting = new Dictionary<string, Action>();            // words that were typed and are not saved yet

    protected override void Build() { Render(); }
    void Again() { Body.SuspendLayout(); Body.Clear(); Render(); Body.ResumeLayout(); Body.Restack(); }
    void Go(string to) { Finish(); view = to; Again(); }
    public override void Hidden() { Finish(); if (sure != "") { sure = ""; if (view == "") Again(); } }
    public override void Finish() { var all = waiting.Values.ToList(); waiting.Clear(); foreach (var w in all) w(); }

    void Render()
    {
        far = null;
        if (!VoiceEngine.Fits) { Body.Add(new Row("Speak instead of typing", "This needs Windows for 64 bit processors of Intel or AMD"), 0); return; }
        if (view == "own") { OneCommand(); return; }
        if (view == "built") { BuiltIn(); return; }
        if (view == "names") { Names(); return; }

        var s = HelperSettings.Load();
        bool ready = VoiceEngine.Ready, on = VoiceSettings.On(s) && ready;
        if (!ready)
        {
            var get = new Btn("Install", true) { Width = Theme.Px(110), Enabled = percent < 0 };
            get.Pressed += delegate { Fetch(VoiceEngine.Models[0]); };
            Body.Add(new Row("Speak instead of typing", string.Format(Lang.X("Hold AltGr + right Ctrl, speak, let go: the text stands where the cursor is. For this the speech recognition is fetched once, about {0} MB. It works without internet and without an account"), VoiceEngine.Models[0].Megabytes), get), 0);
            Models(s, false);
            Credits();
            return;
        }
        var use = new Toggle { Checked = on };
        use.Changed += v => { VoiceSettings.Set("on", v); Again(); Say(v ? "Hold the keys and speak" : "Voice is off"); };
        Body.Add(new Row("Speak instead of typing", "Hold the keys, speak, let go: the text stands where the cursor is. Esc forgets it. The microphone is only on meanwhile", use), 0);
        if (on)
        {
            var keys = new Chooser { Options = VoiceSettings.Pairs.Select(p => Lang.X(p.Name)).ToArray() };
            keys.Index = Array.IndexOf(VoiceSettings.Pairs, VoiceSettings.KeysOf(s));
            keys.Changed += i => { VoiceSettings.Set("keys", VoiceSettings.Pairs[i].Id); Say("Saved"); };
            Body.Add(new Row("Keys", "Both together. For a keyboard without a right Ctrl take another pair", keys), 0);
            Body.Add(new Row("Start with a short press", "Press the keys shortly: it listens hands-free until the next press. Off: only while you hold them, so nothing is recorded by accident", Switch("tap", VoiceSettings.Tap(s))), 0);
            var place = new Tiles(Theme.Px(400), new[] { "Popup", "On the bar", "Both" });
            place.Index = Array.IndexOf(VoiceSettings.Places, VoiceSettings.Place(s));
            place.Changed += i => { try { VoiceSettings.SetPlace(VoiceSettings.Places[i]); Say("Saved"); } catch (Exception e) { Fail("Could not save the bar: " + e.Message); } };
            Body.Add(new Row("Where it shows", "While it listens, and what it did: a small popup at the bottom of the screen, or the Voice widget on the bar. Over full screen always the popup", place), 0);
            var pulse = new Tiles(Theme.Px(400), new[] { "Off", "Line", "Whole bar" });
            pulse.Index = Array.IndexOf(VoiceSettings.Pulses, VoiceSettings.Pulse(s));
            pulse.Changed += i => { try { VoiceSettings.SetPulse(VoiceSettings.Pulses[i]); Say("Saved"); } catch (Exception e) { Fail("Could not save the bar: " + e.Message); } };
            Body.Add(new Row("Pulsing bar", "While the microphone is on, the bar pulses in the accent colour of the theme: a line at its edge, or all of it. Not over full screen", pulse), 0);
            var field = new Input(Theme.Px(320), false) { Text = tried };
            field.Box.TextChanged += delegate { tried = field.Text; };
            Body.Add(new Row("Try it", "Click into the field, hold the keys and say something", field), 0);
        }
        Models(s, on);
        if (on)
        {
            Body.Add(new Heading("Text", null), 0);
            Body.Add(new Row("Leave out fillers", "\"uh\", \"um\" and words that were said twice while looking for the next one", Switch("fillers", VoiceSettings.Fillers(s))), 0);
            Body.Add(new Row("Spoken signs", "\"comma\", \"full stop\", \"question mark\", \"colon\", \"open bracket\", \"new line\" and \"new paragraph\" become the sign. The recognition already puts most of them by itself. In a terminal a new line stays a space", Switch("signs", VoiceSettings.Signs(s))), 0);
            var names = new Btn("Change", false) { Width = Theme.Px(110) };
            names.Pressed += delegate { Go("names"); };
            var all = VoiceSettings.Names(s);
            Body.Add(new Row("Names and words", all.Count == 0 ? Lang.X("How names and special words are written that it gets wrong") : string.Join(", ", all.Take(12).Select(n => n.Write)) + (all.Count > 12 ? ", ..." : ""), names), 0);

            Body.Add(new Heading("What you say", "The first word decides. Everything done can be taken back for some seconds: Undo, or Esc"), 0);
            Body.Add(new Row("Tasks, timers and questions", "\"Task, buy milk tomorrow at nine\", \"Timer ten minutes\", \"Appointment, dentist on Friday at three\", \"Ask, how warm is it in Rome?\", \"AI task, every day at eight the weather\"", Switch("sort", VoiceSettings.Sorts(s))), 0);
            Body.Add(new Row("Commands", "\"Computer, night light on\", \"Computer, dark theme\", \"Computer, volume 30\", \"Computer, open my tasks\", \"Computer, lock\". Only from a fixed list, none can lose anything", Switch("commands", VoiceSettings.Commands(s))), 0);
            Body.Add(new Row("Change marked text", "Mark a text and say \"Make this shorter\" or \"Translate this into English\": your AI writes it anew, and you see it before it is put in. The text goes to the AI chosen in Settings > AI", Switch("change", VoiceSettings.Changes(s))), 0);
            var built = new Btn("Change", false) { Width = Theme.Px(110) };
            built.Pressed += delegate { Go("built"); };
            Body.Add(new Row("Built-in words", "Further words of yours for tasks, timers and each command, or switch single ones off", built), 0);

            Body.Add(new Heading("My commands", "\"Computer, good night\": and what you chose for it happens"), 0);
            var add = new Btn("Add", true) { Width = Theme.Px(110) };
            add.Pressed += delegate { edit = new VoiceOwn.Command(); Go("own"); };
            Body.Add(new Row("New command", "Opens something, writes a text, presses keys, runs a command of mado or a tool of yours, or asks the AI", add), 0);
            foreach (var c in VoiceOwn.Load(s))
            {
                var mine = c;
                var change = new Btn("Change", false) { Width = Theme.Px(110) };
                change.Pressed += delegate { edit = mine; Go("own"); };
                string with = VoiceSettings.One(c.With, 90);
                Body.Add(new Row("\"" + (c.Alone ? "" : "Computer, ") + VoiceOwn.Ways(c.Say)[0] + "\"", Lang.X(VoiceOwn.Kinds.First(k => k.Id == c.Do).Name) + ": " + with, change) { Plain = true }, 0);
            }

            Body.Add(new Heading("Memory", null), 0);
            var stay = new Chooser { Options = VoiceSettings.MinuteChoices.Select(m => m == 0 ? Lang.X("Always") : m == 1 ? Lang.X("1 minute") : string.Format(Lang.X("{0} minutes"), m)).ToArray() };
            stay.Index = Array.IndexOf(VoiceSettings.MinuteChoices, VoiceSettings.Minutes(s));
            stay.Changed += i => { VoiceSettings.Set("minutes", VoiceSettings.MinuteChoices[i]); Say("Saved"); };
            Body.Add(new Row("Stay ready", "How long the speech recognition stays in memory after you spoke: up to 1 GB, with Whisper that of the graphics card. After that the first text takes 2 to 3 seconds longer", stay), 0);
        }
        Credits();
    }

    static Toggle Switch(string what, bool now) { var t = new Toggle { Checked = now }; t.Changed += v => VoiceSettings.Set(what, v); return t; }
    void Credits() { Body.Add(new Note("Speech recognition: Parakeet and FastConformer by NVIDIA, Parakeet Ultra by Moondream (CC BY 4.0), run by sherpa-onnx (Apache 2.0) and ONNX Runtime (MIT); Whisper by OpenAI (MIT), run by whisper.cpp and Whisper.net (MIT)", 2), 10); }

    // ---------------------------------------------------------------- the models
    void Models(Dictionary<string, object> s, bool on)
    {
        Body.Add(new Heading("Speech recognition", "Which model listens. Several can be on the PC, one is used"), 0);
        var now = VoiceEngine.Chosen(s);
        string card; double gb = VoiceEngine.Graphics(out card);
        foreach (var m in VoiceEngine.Models)
        {
            var mine = m;
            string hint = Lang.X(m.Hint) + " \u00b7 " + m.Megabytes + " MB";
            if (m.Whisper) hint += ". " + (!VoiceEngine.HasVulkan ? Lang.X("This PC has no graphics card that fits") : gb < VoiceEngine.Enough ? Lang.X("Needs a graphics card with 4 GB of its own memory: here it would be slow") : string.Format(Lang.X("Fits your {0}"), card));
            if (percent >= 0 && loading == m)
            {
                var no = new Btn("Cancel", false) { Width = Theme.Px(110) };
                no.Pressed += delegate { var e = stop; if (e != null) e.Set(); };
                Body.Add(far = new Row(m.Name, Percent(), no), 0);
                continue;
            }
            if (!m.Ready)
            {
                var get = new Btn("Install", false) { Width = Theme.Px(110), Enabled = percent < 0 && (!m.Whisper || VoiceEngine.HasVulkan) };
                get.Pressed += delegate { Fetch(mine); };
                Body.Add(new Row(m.Name, hint, get), 0);
                continue;
            }
            var away = new Btn(sure == m.Id ? "Really?" : "Remove", false) { Width = Theme.Px(100), Danger = sure == m.Id, Enabled = percent < 0 };
            away.Pressed += delegate { if (sure != mine.Id) { sure = mine.Id; Again(); return; } Away(mine); };
            var take = new Btn(m == now ? "In use" : "Use", false) { Width = Theme.Px(110), Enabled = m != now };
            take.Pressed += delegate { VoiceSettings.Set("model", mine.Id); Again(); Say(Lang.X(mine.Name) + ": " + Lang.X("listens from now on")); };
            // the one that is used cannot go while the keys listen for it
            Body.Add(m == now && on ? new Row(m.Name, hint, take) : new Row(m.Name, hint, away, take), 0);
        }
        if (!on) return;
        if (now == null || !now.Whisper) { Body.Add(new Note("This model finds out by itself which language you speak. A language can only be fixed with Whisper.", 1), 8); return; }
        var language = new Picker(Theme.Px(240)) { Options = VoiceSettings.Languages.Select(l => new Option { Id = l, Name = VoiceSettings.LanguageName(l), Hint = "" }).ToList(), Value = VoiceSettings.Language(s) };
        language.Changed += id => { VoiceSettings.Set("language", id); Say("Saved"); };
        Body.Add(new Row("Language", "Automatic finds it out each time you speak. A fixed one makes fewer mistakes with short sentences", language), 0);
    }

    static string Percent() { return percent >= 99 ? Lang.X("Getting ready...") : percent + " % \u00b7 " + Lang.X("You can leave this page"); }

    void Fetch(VoiceEngine.Model m)
    {
        if (percent >= 0) return;
        percent = 0; loading = m; sure = "";
        stop = new ManualResetEvent(false);
        Again();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string wrong = null;
            bool ended = false, first = !VoiceEngine.Ready;
            int said = -1;
            try
            {
                VoiceEngine.Install(m, p => { percent = p; if (p == said) return; said = p; Ui(() => { if (far != null && !far.IsDisposed) { far.Hint = Percent(); far.Invalidate(); } }); }, stop);
                VoiceSettings.Set("model", m.Id);
                if (first) VoiceSettings.Set("on", true);
            }
            catch (OperationCanceledException) { ended = true; }
            catch (Exception e) { wrong = e.Message; }
            percent = -1;
            Ui(() => { if (view == "") Again(); if (wrong != null) Fail(wrong); else Say(ended ? "Canceled" : "Ready: hold the keys and speak"); });
        });
    }

    void Away(VoiceEngine.Model m)
    {
        sure = "";
        ThreadPool.QueueUserWorkItem(delegate
        {
            string wrong = null;
            try
            {
                var other = VoiceEngine.Models.FirstOrDefault(x => x != m && x.Ready);
                if (other == null) VoiceSettings.Set("on", false);
                else if (VoiceEngine.Chosen(HelperSettings.Load()) == m) VoiceSettings.Set("model", other.Id);
                VoiceEngine.Remove(m);
            }
            catch (Exception e) { wrong = e.Message; }
            Ui(() => { Again(); if (wrong == null) Say("Removed"); else Fail(wrong); });
        });
    }

    // ---------------------------------------------------------------- one command of the user's own
    void Top(string title, string hint)
    {
        var back = new Btn("Back", false) { Width = Theme.Px(110) };
        back.Pressed += delegate { edit = null; Go(""); };
        Body.Add(new Row(title, hint, back), 0);
    }

    Note problem;
    void OneCommand()
    {
        var c = edit;
        Top(c.Id == "" ? "New command" : "Change command", "What happens is fixed here. Nothing else of what you say goes into it");
        var say = new Input(Theme.Px(360), false) { Text = c.Say };
        Cue.Set(say.Box, "good night, I am off");
        say.Box.MaxLength = 300;
        say.Box.TextChanged += delegate { c.Say = say.Text; Look(); };
        Body.Add(new Row("You say", "What comes after \"Computer\". Several ways with a comma between them", say), 0);
        var alone = new Toggle { Checked = c.Alone };
        alone.Changed += v => { c.Alone = v; Look(); };
        Body.Add(new Row("Also without \"Computer\"", "If you say nothing else than these words", alone), 0);

        Body.Add(new Heading("What happens", null), 0);
        var kinds = new Tiles(Theme.Px(700), VoiceOwn.Kinds.Select(k => Lang.X(k.Name)).ToArray()) { Index = Array.FindIndex(VoiceOwn.Kinds, k => k.Id == c.Do) };
        kinds.Changed += i => { c.Do = VoiceOwn.Kinds[i].Id; c.With = ""; Again(); };
        Body.Add(kinds, 6);
        Body.Add(new Note(VoiceOwn.Kinds.First(k => k.Id == c.Do).Hint, 1), 8);
        if (c.Do == "tool")
        {
            var tools = Own.All("tool").Where(t => t.Wrong.Count == 0).ToList();
            if (tools.Count == 0) Body.Add(new Note("There is none yet. Settings > Make your own > Tool makes one", 1) { Colour = Theme.Accent }, 8);
            else
            {
                if (!tools.Any(t => t.Id == c.With)) c.With = tools[0].Id;
                var which = new Tiles(Theme.Px(700), tools.Select(t => t.Title).ToArray()) { Index = tools.FindIndex(t => t.Id == c.With) };
                which.Changed += i => { c.With = tools[i].Id; Look(); };
                Body.Add(which, 8);
            }
        }
        else
        {
            bool lines = c.Do == "text" || c.Do == "ask" || c.Do == "task";
            var with = new Input(Theme.Px(700), false);
            if (lines) { with.Height = Theme.Px(110); with.Box.Multiline = true; with.Box.AcceptsReturn = true; with.Box.ScrollBars = ScrollBars.Vertical; }
            with.Text = c.With.Replace("\r", "").Replace("\n", "\r\n");
            with.Box.MaxLength = VoiceOwn.MostText;
            with.Box.TextChanged += delegate { c.With = with.Text.Replace("\r", ""); Look(); };
            if (c.Do == "keys") with.Box.KeyDown += (o, e) => { string k = Pressed(e); if (k != "") { with.Text = k; e.SuppressKeyPress = e.Handled = true; } };
            Body.Add(with, 8);
            if (c.Do == "open")
            {
                var file = new Btn("File or program...", false); var folder = new Btn("Folder...", false);
                file.Pressed += delegate { using (var d = new OpenFileDialog { DereferenceLinks = false }) if (d.ShowDialog(FindForm()) == DialogResult.OK) with.Text = d.FileName; };
                folder.Pressed += delegate { using (var d = new FolderBrowserDialog()) if (d.ShowDialog(FindForm()) == DialogResult.OK) with.Text = d.SelectedPath; };
                Body.Add(new ButtonBar(file, folder), 4);
            }
        }
        Body.Add(problem = new Note("", 1) { Colour = Theme.Red }, 8);
        var save = new Btn("Save", true); var test = new Btn("Save and try", false); var drop = new Btn("Remove", false);
        save.Pressed += delegate { if (Keep()) { edit = null; Go(""); Say("Saved"); } };
        test.Pressed += delegate { if (Keep()) { Helper("--voice own " + c.Id); Say("Saved"); } };
        drop.Pressed += delegate { VoiceOwn.Remove(c.Id); edit = null; Go(""); Say("Removed"); };
        // a text and keys go to the window in front, and that would be this one
        var bar = new List<Btn> { save };
        if (c.Do != "text" && c.Do != "keys") bar.Add(test);
        if (c.Id != "") bar.Add(drop);
        Body.Add(new ButtonBar(bar.ToArray()), 4);
    }
    void Look() { if (problem != null) problem.Set("", Theme.Red); }
    bool Keep()
    {
        string wrong = VoiceOwn.Put(edit);
        if (wrong == null) return true;
        problem.Set(wrong, Theme.Red);
        return false;
    }
    static void Helper(string args)
    {
        string dir = Path.GetDirectoryName(HelperSettings.FilePath);
        using (Process.Start(new ProcessStartInfo(Path.Combine(dir, "MadomakaseHelper.exe"), args) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir })) { }
    }

    // keys that are pressed in the field; "": they are for the field itself
    static string Pressed(KeyEventArgs e)
    {
        bool f = e.KeyCode >= Keys.F1 && e.KeyCode <= Keys.F12;
        if (!e.Control && !e.Alt && !f || e.Control && e.Alt) return "";                        // AltGr writes @ and the like
        string k = e.KeyCode >= Keys.D0 && e.KeyCode <= Keys.D9 ? ((char)e.KeyCode).ToString() : e.KeyCode.ToString().ToLowerInvariant();
        k = Keybinds.Keys.FirstOrDefault(x => x == k || x.Length > 0 && Keybinds.Vk(x) != 0 && Keybinds.Vk(x) == (int)e.KeyCode);
        return k == null ? "" : new Binding { Ctrl = e.Control, Alt = e.Alt, Shift = e.Shift, Key = k }.Pretty.Replace(" ", "");
    }

    // ---------------------------------------------------------------- the built-in words
    void BuiltIn()
    {
        var s = HelperSettings.Load();
        var mine = VoiceOwn.Of(s);
        Top("Built-in words", "Write further words that should do the same, several with a comma. Those that are built in stay as they are");
        for (int part = 0; part < 2; part++)
        {
            Body.Add(part == 0 ? new Heading("The first word", "\"Note, buy milk\" is a task once \"note\" is written behind Task") : new Heading("After \"Computer\"", null), 0);
            foreach (var b in VoiceOwn.All.Where(x => x.Word == (part == 0)))
            {
                string id = b.Id;
                var more = new Input(Theme.Px(240), false) { Text = VoiceOwn.MoreOf(s, id) };
                Cue.Set(more.Box, "further words");
                more.Box.MaxLength = 300;
                more.Box.TextChanged += delegate { string t = more.Text; waiting[id] = () => VoiceOwn.Change(id, "more", t); };
                more.Box.Leave += delegate { Finish(); };
                string example = "\"" + Lang.X(b.Example) + "\"";
                if (id == "computer") { Body.Add(new Row(b.Name, example, more), 0); continue; }
                var use = new Toggle { Checked = !mine.Off.Contains(id) };
                use.Changed += v => VoiceOwn.Change(id, "off", !v);
                Body.Add(new Row(b.Name, example, more, use), 0);
            }
        }
    }

    // ---------------------------------------------------------------- names
    string newWrite = "", newHeard = "";
    void Names()
    {
        Top("Names and words", "How it is written, and what the recognition makes of it. Say the name a few times in the field Try it to see that");
        var write = new Input(Theme.Px(170), false) { Text = newWrite }; var heard = new Input(Theme.Px(260), false) { Text = newHeard };
        Cue.Set(write.Box, "Madomakase"); Cue.Set(heard.Box, "mado makase, mad omakase");
        write.Box.TextChanged += delegate { newWrite = write.Text; }; heard.Box.TextChanged += delegate { newHeard = heard.Text; };
        write.Box.MaxLength = 60; heard.Box.MaxLength = 300;
        var add = new Btn("Add", true) { Width = Theme.Px(100) };
        Action put = delegate
        {
            string w = VoiceSettings.One(newWrite, 60);
            if (w == "") { Fail("Write the name first"); return; }
            var all = VoiceSettings.Names(HelperSettings.Load());
            if (all.Count >= VoiceSettings.MostNames) { Fail("There are too many"); return; }
            all.RemoveAll(n => n.Write == w);
            all.Insert(0, new VoiceSettings.Name { Write = w, Heard = newHeard });
            VoiceSettings.SetNames(all);
            newWrite = newHeard = "";
            Again(); Say("Saved");
        };
        add.Pressed += put;
        KeyEventHandler enter = (o, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = e.Handled = true; put(); } };
        write.Box.KeyDown += enter; heard.Box.KeyDown += enter;
        Body.Add(new Row("New", "Written, and heard", write, heard, add), 0);
        foreach (var n in VoiceSettings.Names(HelperSettings.Load()))
        {
            string name = n.Write;
            var as_ = new Input(Theme.Px(260), false) { Text = n.Heard };
            as_.Box.MaxLength = 300;
            as_.Box.TextChanged += delegate { string t = as_.Text; waiting["name " + name] = () => { var all = VoiceSettings.Names(HelperSettings.Load()); foreach (var x in all.Where(x => x.Write == name)) x.Heard = t; VoiceSettings.SetNames(all); }; };
            as_.Box.Leave += delegate { Finish(); };
            var away = new Btn("Remove", false) { Width = Theme.Px(100) };
            away.Pressed += delegate { Finish(); VoiceSettings.SetNames(VoiceSettings.Names(HelperSettings.Load()).Where(x => x.Write != name)); Again(); Say("Removed"); };
            Body.Add(new Row(name, null, as_, away) { Plain = true }, 0);
        }
    }

    void Ui(Action what) { try { BeginInvoke(what); } catch (InvalidOperationException) { } }
}
