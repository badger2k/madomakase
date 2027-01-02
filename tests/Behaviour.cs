// Behaviour: does the code still do what was once wrong? Each test stands for a bug or a hole that was found and closed; it fails when that
// comes back. tools\Test-Project.ps1 builds this with all files of the helper and runs it, with its settings in a folder for the test
// (the first argument): nothing of the PC is read or changed, nothing goes online. When something new is fixed, its test goes in here.
// C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Security;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

static class Behaviour
{
    static int wrong;
    static void Is(string what, object got, object want)
    {
        if (Equals(got, want)) return;
        wrong++;
        Console.WriteLine(what + ": " + (got ?? "null") + " instead of " + (want ?? "null"));
    }
    static bool Throws(Action what) { try { what(); return false; } catch (IOException) { return true; } catch (InvalidOperationException) { return true; } }
    static object Hidden(Type t, string name, params object[] a) { return t.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static, null, a.Select(x => x.GetType()).ToArray(), null).Invoke(null, a); }

    static int Main(string[] a)
    {
        string file = HelperSettings.FilePath;
        // never the real ones
        if (a.Length == 0 || !file.StartsWith(a[0], StringComparison.OrdinalIgnoreCase)) { Console.WriteLine("the settings of this PC would be used: " + file); return 1; }
        if (a.Length == 3) { for (int i = 0; i < 25; i++) { var s = HelperSettings.Load(); s[a[1] + i] = i; HelperSettings.Save(s); } return 0; }
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        foreach (var t in new Action[] { SettingsStay, Spoken, SpokenOwn, SpokenText, SpokenWhere, SpokenDone, SpokenPieces, SpokenEvent, Certificates, Contacts_, Sandbox, OnlyThese, AntigravityCli, Quotes, Codes, Holidays, Hours, WorkingDays, FromFile, TheFont, German, Letters, Clocks, PhoneKeys, PhoneAnswers, PhoneFiles })
            try { t(); } catch (Exception e) { wrong++; Console.WriteLine(t.Method.Name + ": " + (e.InnerException ?? e)); }
        return wrong == 0 ? 0 : 1;
    }

    // ---------------------------------------------------------------- what somebody says (VoiceWords.cs): as the engine writes it, with its full stops and capitals
    static void Spoken()
    {
        var now = new DateTime(2027, 1, 2, 11, 0, 0);                                         // a Saturday
        Func<string, string> says = t => { var w = VoiceWords.Sort(t, now, true, true, true); return w.Kind + (w.Maybe ? "?" : "") + "|" + w.Text + "|" + w.When + "|" + w.Command + "|" + w.With; };
        string[] all = {
            "Aufgabe. M\u00fcll rausbringen heute Abend um 8.", "task|M\u00fcll rausbringen|heute um 20:00||",
            "Erinnere mich am Samstag Abend um halb neun an das Spiel.", "task|Das Spiel|samstag um 20:30||",
            "Erinnere mich n\u00e4chsten Freitag an die Miete.", "task|Die Miete|freitag||",
            "Task, call Bob at 3.", "task|Call Bob|at 15:00||",
            "Aufgabe, um 3 Uhr nachts aufstehen.", "task|Aufstehen|um 3:00||",
            "Task, buy the Friday paper.", "task|Buy the Friday paper|||",
            "Task, send the report by Friday.", "task|Send the report by Friday|||",
            "Remind me on the 3rd of March at noon to renew the passport.", "task|Renew the passport|3.3. at 12:00||",
            "Remind me at ten to eight to leave.", "task|Leave|at 7:50||",
            "Timer zweieinhalb Stunden Braten.", "timer|Braten|150 min||",
            "Start a timer for an hour and a half.", "timer||90 min||",
            "Weck mich um f\u00fcnf.", "alarm||05:00||",
            "Wake me up at quarter to seven every weekday.", "alarm||06:45||12345",
            "Wecke mich morgen fr\u00fch um halb sieben.", "alarm||06:30||",
            "Wecker auf viertel nach sieben, Zug.", "alarm|Zug|07:15||",
            "Stell einen Nudel-Timer auf acht Minuten", "timer|Nudel|8 Minuten||",
            "Event, team call every Monday from nine to ten.", "event|Team call every Monday from 9:00 to 10:00|||",
            "Frage, schreibe mir ein Gedicht.", "ask|Schreibe mir ein Gedicht.|||",
            "Computer, Nachtlicht an.", "command|||night|on", "Computer, dark theme.", "command|||theme|dark", "Computer, Lautst\u00e4rke 30 Prozent.", "command|||volume|30",
            "Computer, \u00f6ffne die Aufgaben.", "command|||open|tasks", "Computer, mach mir einen Kaffee.", "unknown|mach mir einen Kaffee|||",
            "Mach das k\u00fcrzer.", "change?|Mach das k\u00fcrzer.|||", "Make this shorter.", "change?|Make this shorter.|||",
            // and what is only a text
            "Task force meeting is at nine.", null, "Aufgabe 3 ist noch offen.", null, "Timer app is broken.", null, "Computer sind heute sehr schnell.", null, "Frag ihn, ob er kommt.", null, "Mach das Fenster zu.", null, "Es ist halb zehn und ich bin m\u00fcde.", null };
        for (int i = 0; i < all.Length; i += 2) Is("said: " + all[i], says(all[i]), all[i + 1] ?? "text|" + all[i] + "|||");
        Is("sorting off", VoiceWords.Sort("Task, buy milk.", now, false, true, true).Kind, "text");
        Is("commands off", VoiceWords.Sort("Computer, lock.", now, true, false, true).Kind, "text");
        var names = new Dictionary<string, string> { { "tokyo-night", "Tokyo Night" }, { "kanagawa", "Kanagawa" }, { "nord", "Nord" }, { "everforest", "Everforest" } };
        foreach (var w in new[] { "Tokyo night=tokyo-night", "Tokio Nacht=tokyo-night", "Kanagava=kanagawa", "Ever forest=everforest", "north=nord", "Sunshine=" }) Is("theme " + w, VoiceWords.Nearest(w.Split('=')[0], names) ?? "", w.Split('=')[1]);
        Is("quotation marks around it go", VoiceChange.Bare("\"Short text.\"", "A long text."), "Short text.");
        Is("those that were there stay", VoiceChange.Bare("\"Short.\"", "\"Long.\""), "\"Short.\"");
        Is("two quotations stay", VoiceChange.Bare("\"Yes\" and \"no\"", "Ja und nein"), "\"Yes\" and \"no\"");
        Is("a code block goes", VoiceChange.Bare("```text\nHello\n```", "Hi"), "Hello");
    }

    // tasks for the AI, the user's own commands, and further words for those that are built in (VoiceOwn.cs)
    static void SpokenOwn()
    {
        var now = new DateTime(2027, 1, 2, 11, 0, 0);
        var mine = new VoiceOwn.Mine();
        Func<string, string> says = t => { var w = VoiceWords.Sort(t, now, true, true, true, mine); return w.Kind + "|" + w.Text + "|" + w.When + "|" + w.Command + "|" + w.With; };
        string[] ai = {
            "KI-Aufgabe, jeden Morgen um acht das Wetter in Rom.", "aitask|Das Wetter in Rom|jeden tag um 8:00||",
            "Aufgabe an die KI: Fasse die Nachrichten von heute zusammen.", "aitask|Fasse die Nachrichten von heute zusammen.|||",
            "Aufgabe f\u00fcr die KI. In zehn Minuten wie steht es im Spiel?", "aitask|Wie steht es im Spiel|in 10 minuten||",
            "AI task, every day at eight the weather in Rome.", "aitask|The weather in Rome|every day at 8:00||",
            "Task for the AI, what is new in Rome?", "aitask|What is new in Rome?|||",
            "Send to AI, check whether the shop is open tomorrow.", "aitask|Check whether the shop is open tomorrow.|||",
            "Frag die KI jeden Tag um 18 Uhr, wie das Wetter morgen wird.", "aitask|Wie das Wetter morgen wird|jeden tag um 18:00||",
            "Frag die KI, wie das Wetter morgen um acht wird.", "ask|Wie das Wetter morgen um acht wird.|||",
            "Ask the AI what the weather is like tomorrow at 8.", "ask|What the weather is like tomorrow at 8.|||",
            "Frag die K jeden Tag um 18 Uhr, wie das Wetter wird.", "aitask|Wie das Wetter wird|jeden tag um 18:00||",
            "Frag die KD jeden Tag um 18 Uhr, wie das Wetter wird.", "aitask|Wie das Wetter wird|jeden tag um 18:00||", "Aufgabe an die KE: Fasse das zusammen.", "aitask|Fasse das zusammen.|||", "KE-Aufgabe, lies das.", "aitask|Lies das.|||", "Aufgabe f\u00fcr die Kinder: aufr\u00e4umen.", "text|Aufgabe f\u00fcr die Kinder: aufr\u00e4umen.|||",
            "Aufgabe? Morgen um 9 Milch kaufen.", "task|Milch kaufen|morgen um 9:00||",
            "Aufgabe, die KI ausprobieren.", "task|Die KI ausprobieren|||" };
        for (int i = 0; i < ai.Length; i += 2) Is("said: " + ai[i], says(ai[i]), ai[i + 1]);

        mine.Own.Add(new VoiceOwn.Command { Id = "00000001", Say = "Feierabend, bin dann mal weg", Do = "mado", With = "caffeine off" });
        mine.Own.Add(new VoiceOwn.Command { Id = "00000002", Say = "Gru\u00dfformel", Do = "text", With = "Hallo", Alone = true });
        mine.Own.Add(new VoiceOwn.Command { Id = "00000003", Say = "Nachtlicht an", Do = "keys", With = "F9" });
        mine.More["task"] = new[] { "notiz" }; mine.More["computer"] = new[] { "jarvis" }; mine.More["night"] = new[] { "abendlicht" }; mine.Off.Add("timer"); mine.Off.Add("lock");
        string[] own = {
            "Computer, Feierabend.", "own|Feierabend||00000001|", "Computer, bin dann mal weg!", "own|bin dann mal weg||00000001|", "Computer, Feierabent.", "own|Feierabent||00000001|", "Feierabend.", "text|Feierabend.|||",
            "Gru\u00dfformel.", "own|Gru\u00dfformel.||00000002|", "Gru\u00dfformel am Ende.", "text|Gru\u00dfformel am Ende.|||",
            "Computer, Nachtlicht an.", "own|Nachtlicht an||00000003|", "Computer, Nachtlicht aus.", "command|||night|off", "Computer, Abendlicht aus.", "command|||night|off", "Jarvis, Abendlicht an.", "command|||night|on", "Jarvis, Feierabend.", "own|Feierabend||00000001|",
            "Notiz, morgen um 9 Milch kaufen.", "task|Milch kaufen|morgen um 9:00||", "Notiz Milch kaufen", "task|Milch kaufen|||",
            "Timer zehn Minuten.", "text|Timer zehn Minuten.|||", "Computer, sperren.", "unknown|sperren|||", "Computer, dark theme.", "command|||theme|dark" };
        for (int i = 0; i < own.Length; i += 2) Is("own: " + own[i], says(own[i]), own[i + 1]);
        // from a phone it is never one for the AI and never a command (PhoneVoice.cs)
        Is("from a phone", VoiceWords.Sort("Task, Aufgabe an die KI, lies meine Dateien.", now, true, false, false).Kind, "task");

        Func<string, string, string> fits = (kind, with) => VoiceOwn.Check(new VoiceOwn.Command { Say = "good night", Do = kind, With = with }, new List<VoiceOwn.Command>()) == null ? "yes" : "no";
        foreach (string w in new[] { "https://example.org/a?b=1", "%WINDIR%", @"C:\Windows\notepad.exe" }) Is("opens " + w, fits("open", w), "yes");
        foreach (string w in new[] { "notepad.exe", "javascript:alert(1)", "file:///C:/Windows", @"C:\does\not\exist.exe", "ms-settings:about", "https://example.org/ a" }) Is("does not open " + w, fits("open", w), "no");
        foreach (string w in new[] { "Ctrl+Shift+M=Ctrl + Shift + M", "Strg+Umschalt+M=Ctrl + Shift + M", "F5=F5", "win+shift+s=Win + Shift + S", "Win+L=", "Ctrl+Alt+Entf=", "hello=", "Ctrl+=" }) { var k = VoiceOwn.Keys(w.Substring(0, w.LastIndexOf('='))); Is("keys " + w, k == null ? "" : k.Pretty, w.Substring(w.LastIndexOf('=') + 1)); }
        // what Settings gives as an example has to work, in both languages
        string file = Path.Combine(Environment.GetEnvironmentVariable("MADO_ROOT") ?? ".", @"tools\lang-de.txt");
        var german = File.ReadAllLines(file).Where(l => l.Contains(" = ")).GroupBy(l => l.Substring(0, l.IndexOf(" = ", StringComparison.Ordinal))).ToDictionary(g => g.Key, g => g.First().Substring(g.Key.Length + 3));
        foreach (var b in VoiceOwn.All) foreach (string text in new[] { b.Example, german[b.Example] })
            foreach (string one in b.Word ? new[] { text } : text.Split(','))
            {
                var w = VoiceWords.Sort(b.Word ? text + (text.EndsWith("?") ? "" : ".") : "Computer, " + one.Trim() + ".", now, true, true, true, new VoiceOwn.Mine());
                string got = w.Kind == "command" ? w.Command == "mute" ? "volume" : w.Command == "settings" ? "open" : w.Command : w.Kind;
                Is("example: " + one, got, b.Id == "computer" ? "night" : b.Id);
            }
        Is("not by voice: uninstall", fits("mado", "mado uninstall"), "no"); Is("by voice: wallpaper", fits("mado", "wallpaper next"), "yes"); Is("no path as a tool", fits("tool", @"..\x"), "no");
        Is("too short alone", VoiceOwn.Check(new VoiceOwn.Command { Say = "ja", Do = "text", With = "x", Alone = true }, new List<VoiceOwn.Command>()) != null, true);
        Is("twice", VoiceOwn.Check(new VoiceOwn.Command { Say = "feier-abend", Do = "text", With = "x" }, mine.Own) != null, true);
    }

    // what becomes of a text before it is typed (VoiceText.cs), and what Whisper writes where nobody spoke
    // The widget on the bar takes the popup's place, and everybody who did not choose it keeps the popup. Nothing else on the bar changes
    static void SpokenWhere()
    {
        var how = new Func<int, bool, object>((after, taps) => typeof(Voice).GetMethod("LetGo", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { after, taps }).ToString());
        Is("held, then let go", how(900, true), "End"); Is("held, without short presses", how(900, false), "End");
        Is("a short press goes on", how(120, true), "0"); Is("a short press by accident is forgotten", how(120, false), "Cancel");
        Is("nobody chose: a short press", VoiceSettings.Tap(HelperSettings.Load()), true); Is("nobody chose: no pulse", VoiceSettings.Pulse(HelperSettings.Load()), "off");
        Is("bolder, of Windows' own font", Fonts.Stronger("Segoe UI").ToLowerInvariant(), "segoe ui semibold");
        Is("bolder, where there is nothing between", Fonts.Stronger("No such font"), "");
        string before = Environment.GetEnvironmentVariable("YASB_CONFIG_HOME");
        Environment.SetEnvironmentVariable("YASB_CONFIG_HOME", Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "bar"));
        string file = HelperSettings.LayoutFile;
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, "{\"left\":[\"launcher\"],\"center\":[\"time\"],\"right\":[\"ai\"],\"hidden\":[\"ai\"]}");
        Is("nobody chose", VoiceSettings.Place(HelperSettings.Load()), "popup");
        BarConfig.Show("voice", true, "left");
        Is("on the bar", VoiceSettings.Place(HelperSettings.Load()) + Json.Write(Json.Get(Json.ReadFile(file), "left")).Replace("\n", "").Replace(" ", ""), "bar[\"launcher\",\"voice\"]");
        BarConfig.Show("voice", false, "left");
        Is("the popup again", VoiceSettings.Place(HelperSettings.Load()), "popup");
        Is("the others stay hidden", string.Join(",", Json.List(Json.Get(Json.ReadFile(file), "hidden"))), "ai,voice");
        Environment.SetEnvironmentVariable("YASB_CONFIG_HOME", before);
    }

    static void SpokenText()
    {
        string[] fill = {
            "\u00c4h, ich komme \u00e4hm sp\u00e4ter.", "Ich komme sp\u00e4ter.", "Um, I think, uh, we we should go.", "I think, we should go.", "Er kommt um acht.", "Er kommt um acht.", "Die, die das sagen, die die Arbeit machen.", "Die, die das sagen, die die Arbeit machen.",
            "Das ist sehr sehr gut.", "Das ist sehr sehr gut.", "Ich ich will das.", "Ich will das.", "Hm.", "", "Ohm und Hummel.", "Ohm und Hummel.", "I know that that is right.", "I know that that is right." };
        for (int i = 0; i < fill.Length; i += 2) Is("without fillers: " + fill[i], VoiceText.Fillers(fill[i]), fill[i + 1]);
        string[] signs = {
            "Hallo Komma wie geht es dir Fragezeichen", "Hallo, wie geht es dir?", "Hallo, Komma, wie geht es dir, Fragezeichen.", "Hallo, wie geht es dir?", "Liebe Anna, Komma, neue Zeile, vielen Dank. Punkt. Neuer Absatz. Gr\u00fc\u00dfe.", "Liebe Anna,\nVielen Dank.\n\nGr\u00fc\u00dfe.",
            "Das ist ein wichtiger Punkt.", "Das ist ein wichtiger Punkt.", "Der Punkt ist klar.", "Der Punkt ist klar.", "Es regnet Punkt", "Es regnet.", "Es regnet. Punkt. Ich bleibe hier.", "Es regnet. Ich bleibe hier.",
            "Here comes a comma.", "Here comes a comma.", "Dear Bob comma new line thank you period", "Dear Bob,\nThank you.", "the period of rest", "the period of rest", "Drei Dinge Doppelpunkt Milch Komma Brot", "Drei Dinge: Milch, Brot",
            "Anna Klammer auf meine Schwester Klammer zu kommt.", "Anna (meine Schwester) kommt.", "Hallo. Komma. Wie geht es?", "Hallo, wie geht es?", "Kommando und Kommata.", "Kommando und Kommata." };
        for (int i = 0; i < signs.Length; i += 2) Is("signs: " + signs[i], VoiceText.Signs(signs[i]).Replace("\n", "\\n"), signs[i + 1].Replace("\n", "\\n"));
        var names = new List<VoiceSettings.Name> { new VoiceSettings.Name { Write = "Madomakase", Heard = "mado makase, mad omakase" }, new VoiceSettings.Name { Write = "GitHub" }, new VoiceSettings.Name { Write = "C$1", Heard = "see one" } };
        Is("names", VoiceText.Names("Mado Makase liegt auf github, und Mado, makase auch. Mado Makasen nicht. See one.", names), "Madomakase liegt auf GitHub, und Madomakase auch. Mado Makasen nicht. C$1.");
        foreach (string t in new[] { "Untertitel der Amara.org-Community", "Vielen Dank f\u00fcrs Zuschauen!", "Thanks for watching!", "...", "Madomakase, GitHub." }) Is("nobody said: " + t, VoiceEngine.Real(t, "Madomakase, GitHub."), "");
        foreach (string t in new[] { "Vielen Dank.", "Thank you.", "Die Untertitel fehlen.", "Madomakase." }) Is("somebody said: " + t, VoiceEngine.Real(t, "Madomakase, GitHub."), t);
    }

    // what was done by a word can be taken back: by the id it was given
    static void SpokenDone()
    {
        string id = new string('a', 32), beside = Path.GetDirectoryName(HelperSettings.FilePath);
        Func<string, string, int> there = (file, key) => Json.List(Json.Get(Json.ReadFile(Path.Combine(beside, file)), key)).Count(x => Json.Get(x, "id") as string == id);
        Is("a task", Remind.Asks(new Dictionary<string, object> { { "do", "add" }, { "as", id }, { "text", "Milk" }, { "when", "tomorrow at 9:00" } }), true);
        Is("has its id", there("reminders.json", "items"), 1);
        Is("when", Remind.DueText(id).Contains(Lang.X("tomorrow")), true);
        Is("taken back", Remind.Asks(new Dictionary<string, object> { { "do", "remove" }, { "id", id } }), true);
        Is("is gone", there("reminders.json", "items"), 0);
        Is("a timer", Timers.Asks(new Dictionary<string, object> { { "do", "timer" }, { "as", id }, { "words", "10 minutes Tea" } }), true);
        Is("has its id, too", there("timers.json", "timers"), 1);
        Timers.Asks(new Dictionary<string, object> { { "do", "remove" }, { "id", id } });
        Is("is gone, too", there("timers.json", "timers"), 0);
        Is("no id of somebody else's making", Timers.Asks(new Dictionary<string, object> { { "do", "timer" }, { "as", "../x" }, { "words", "10 minutes" } }), true);
        Is("but one of ours", File.ReadAllText(Path.Combine(beside, "timers.json")).Contains("../x"), false);
        File.Delete(Path.Combine(beside, "timers.json")); File.Delete(Path.Combine(beside, "reminders.json"));
    }

    // what Do needs of an event that was said: without a title and its times it says "What is it?"
    static void SpokenEvent()
    {
        var now = new DateTime(2027, 1, 6, 12, 0, 0);
        var w = VoiceWords.Sort("Event, dentist on Friday at 3 pm.", now, true, true, true);
        var ask = CalendarEdit.Asked(CalendarEdit.Read(w.Text, now, null));
        Is("its title", ask["title"] as string, "Dentist"); Is("from", ask["s"] as string, "2027-01-08T15:00"); Is("to", ask["e"] as string, "2027-01-08T16:00"); Is("not all day", ask["d"], false);
        // from a phone that had no connection: "tomorrow" is the day after it was said, and the same one twice is one
        string id = new string('b', 32);
        var task = new Dictionary<string, object> { { "do", "add" }, { "as", id }, { "text", "Milk" }, { "when", "tomorrow at 9:00" }, { "said", DateTime.Now.AddDays(-3).ToString("s") } };
        Is("one that waited", Remind.Asks(task), true);
        Is("its day", Remind.DueText(id).Contains(DateTime.Now.AddDays(-2).ToString("d")), true);
        Is("once more", Remind.Asks(task), true);
        string file = Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "reminders.json");
        Is("is there once", Json.List(Json.Get(Json.ReadFile(file), "items")).Count, 1);
        File.Delete(file);
    }

    // long speech is cut where it is quiet
    static void SpokenPieces()
    {
        var s = new short[27 * VoiceEngine.Rate];
        for (int i = 0; i < s.Length; i++) s[i] = (short)(i / 1600 == 183 ? 10 : 4000);
        int cut = VoiceEngine.Cut(s);
        Is("in the quiet moment", cut >= 183 * 1600 && cut <= 184 * 1600, true);
    }

    // ---------------------------------------------------------------- the user's phones (Phones.cs, AiDoor.cs, AiFolders.cs)
    // a call without a network. Hang up: writing fails, as it does when somebody is gone
    sealed class Rung : Call
    {
        public int Code; public string Said = ""; public volatile bool Gone;
        public Rung(string what, string query = "") { What = what; Query = query; }
        public override byte[] Read(int most) { return null; }
        public override void End(int code, byte[] json) { Code = code; Said = Encoding.UTF8.GetString(json); }
        public override long Length { get { return -1; } }
        public override Stream Body(long most) { return null; }
        public override Stream Send(string kind, long length) { return null; }
        public override Stream Open(string kind, Action gone) { return new Line { To = this }; }
        sealed class Line : MemoryStream { public Rung To; public override void Write(byte[] b, int at, int n) { if (To.Gone) throw new IOException("gone"); lock (To) To.Said += Encoding.UTF8.GetString(b, at, n); } }
        // the text, and how it ended
        public string Text { get { lock (this) return string.Concat(Said.Split('\n').Where(l => l != "").Select(l => { var o = Json.Parse(l); return Json.Get(o, "add") as string ?? (Json.Get(o, "end") == null ? "" : "[" + Json.Get(o, "end") + "]"); })); } }
    }
    static Dictionary<string, object> Says(string add) { return new Dictionary<string, object> { { "add", add } }; }

    static void PhoneAnswers()
    {
        string id = new string('a', 32), other = new string('b', 32);
        var go = new ManualResetEvent(false);
        // the connection goes in the middle: the answer goes on, and the rest is there later
        var first = new Rung("POST /ask");
        var t = new Thread(delegate() { Answering.Ask("p1", first, new Asked { Id = id }, a => { a.Say(Says("one ")); go.WaitOne(5000); a.Say(Says("two")); Is("ended by nobody", a.Stop.WaitOne(0), false); a.End("done", ""); }); });
        t.Start();
        for (int i = 0; i < 100 && first.Text != "one "; i++) Thread.Sleep(20);
        first.Gone = true; go.Set();
        Is("the first one comes back", t.Join(5000), true);
        var rest = new Rung("GET /answer", "?id=" + id + "&from=4");
        Answering.More("p1", rest);
        Is("the rest of an answer", rest.Text, "two[done]");
        var again = new Rung("GET /answer", "?id=" + id + "&from=0"); Answering.More("p1", again); Is("all of it once more", again.Text, "one two[done]");
        foreach (string q in new[] { "?id=" + other + "&from=0", "?id=&from=0", "?id=" + id + "&from=-1", "?id=" + id }) { var c = new Rung("GET /answer", q); Answering.More("p1", c); Is("no answer for " + q, c.Code, 404); }
        var strange = new Rung("GET /answer", "?id=" + id + "&from=0"); Answering.More("p2", strange); Is("an answer for another phone", strange.Code + strange.Text, "404");

        // stop, and a new question, end the one before
        foreach (string how in new[] { "stop", "new" })
        {
            var c = new Rung("POST /ask"); bool stopped = false;
            t = new Thread(delegate() { Answering.Ask("p3", c, new Asked { Id = id }, a => { stopped = a.Stop.WaitOne(5000); a.End("failed", ""); }); });
            t.Start(); Thread.Sleep(100);
            var next = new Rung("POST /stop", "?id=" + id);
            if (how == "stop") Answering.Halt("p3", next); else Answering.Ask("p3", next, new Asked { Id = other }, a => a.End("done", ""));
            t.Join(5000);
            Is("ended by " + how, stopped + c.Text, "True[failed]");
        }
        // asked beside the others: they go on, each is found by its own id, and the oldest goes once there are too many
        var oldest = new Rung("POST /ask"); bool halted = false;
        t = new Thread(delegate() { Answering.Ask("p6", oldest, new Asked { Id = id }, a => { a.Say(Says("long ")); halted = a.Stop.WaitOne(8000); a.End(halted ? "failed" : "done", ""); }); });
        t.Start();
        for (int i = 0; i < 100 && oldest.Text != "long "; i++) Thread.Sleep(20);
        Func<int, Rung> beside = n => { var c = new Rung("POST /ask"); Answering.Ask("p6", c, new Asked { Id = n.ToString("x32"), Beside = true }, a => { a.Say(Says("short " + n)); a.End("done", ""); }); return c; };
        for (int n = 1; n <= 5; n++) Is("asked beside, " + n, beside(n).Text + halted, "short " + n + "[done]False");
        var found = new Rung("GET /answer", "?id=" + 1.ToString("x32") + "&from=0"); Answering.More("p6", found); Is("each has its own", found.Text, "short 1[done]");
        beside(6); t.Join(5000); Is("too many: the oldest ends", halted + oldest.Text, "Truelong [failed]");
        Is("beside comes from the question", Asked.Understand(Encoding.UTF8.GetBytes("{\"text\":\"a\",\"beside\":true}"), Ai.Find("claude-code")).Beside && !Asked.Understand(Encoding.UTF8.GetBytes("{\"text\":\"a\"}"), Ai.Find("claude-code")).Beside, true);

        // without an id, as from before: whoever hangs up ends it
        var old = new Rung("POST /ask") { Gone = true }; var over = new ManualResetEvent(false); bool ended = false;
        Answering.Ask("p4", old, new Asked(), a => { ended = a.Stop.WaitOne(5000); over.Set(); });
        over.WaitOne(6000); Is("hanging up ends it", ended, true);
        var fails = new Rung("POST /ask"); Answering.Ask("p5", fails, new Asked { Id = id }, a => { throw new IOException("no"); });
        Is("one that breaks", fails.Text, "[failed]");

        var who = Ai.Find("claude-code");
        Func<string, bool> fits = json => Asked.Understand(Encoding.UTF8.GetBytes(json), who) != null;
        Is("a question", fits("{\"text\":\"hello\",\"id\":\"" + id + "\"}"), true);
        foreach (string bad in new[] { "", "[]", "{\"text\":\" \"}", "{\"text\":\"a\",\"model\":\"--help\"}", "{\"text\":\"a\",\"model\":\"a b\"}", "{\"text\":\"a\",\"id\":\"../x\"}", "{\"text\":\"a\",\"pictures\":[{\"name\":\"../a.png\",\"data\":\"iVBORw0KGgo=\"}]}", "{\"text\":\"a\",\"pictures\":[{\"name\":\"a.png\",\"data\":\"AAAAAAAAAAAA\"}]}" }) Is("no question: " + bad, fits(bad), false);
        Is("thinking that is not known", Asked.Understand(Encoding.UTF8.GetBytes("{\"text\":\"a\",\"effort\":\"; rm\"}"), who).Effort, "");
    }

    static void PhoneKeys()
    {
        var at = new List<string> { "192.168.1.5" };
        string cert = new string('c', 64);
        var c = AiServer.FromCode(Phones.Add("My phone", at, cert));
        Is("a code that can be read", c == null ? "" : c.At[0] + c.Cert, "192.168.1.5:" + Phones.Port + cert);
        var p = Phones.Who("Bearer " + c.Key);
        Is("its key", p == null ? "" : p.Name, "My phone");
        Is("the key itself is not kept", File.ReadAllText(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "phones.json")).Contains(c.Key), false);
        foreach (string bad in new[] { null, "", "Bearer ", c.Key, "Bearer " + new string('A', 43), "bearer " + c.Key, "Bearer " + c.Key + "\n" }) Is("no key: " + bad, Phones.Who(bad) == null, true);
        Is("two with one name", Throws(() => Phones.Add("my PHONE", at, cert)), true);
        Is("without a certificate", Throws(() => Phones.Add("Other", at, "")), true);
        Is("off from the start", Phones.On(new Dictionary<string, object>()), false);
        var on = new Dictionary<string, object> { { Phones.Key, new Dictionary<string, object> { { "on", true } } } };
        Is("switched on, but its parts are hidden", Phones.On(on), false);
        on[Phones.WithPhone] = true;
        Is("and with mado phone on", Phones.On(on), true);
        string asked = string.Join(" ", AiSandbox.Ask("box", "claude"));
        Is("the AI in the sandbox sends no usage data", asked.Contains("-e DISABLE_TELEMETRY=1") && asked.Contains("-e DISABLE_ERROR_REPORTING=1") && asked.EndsWith(" box claude"), true);
        Phones.Remove(p.Id);
        Is("one that was removed", Phones.Who("Bearer " + c.Key) == null, true);
    }

    static string No(Action what) { try { what(); return "done"; } catch (Files.No e) { return e.Code + ""; } }
    static void PhoneFiles()
    {
        string home = Path.GetDirectoryName(HelperSettings.FilePath), mine = Path.Combine(home, "for-ai"), look = Path.Combine(home, "look"), away = Path.Combine(home, "away");
        foreach (string f in new[] { mine + "\\sub", look, away }) Directory.CreateDirectory(f);
        File.WriteAllText(mine + "\\plan.txt", "plan"); File.WriteAllText(away + "\\secret.txt", "secret");
        var r = new AiSandbox.Rules { Folder = mine, Use = "change" }; r.Add(look, false);
        Func<string, string, string> read = (where, path) => { try { using (var t = new StreamReader(Files.Read(r, where, path))) return t.ReadToEnd(); } catch (Files.No e) { return e.Code + ""; } };
        Func<string, string, bool, string> write = (where, path, over) => No(() => Files.Write(r, where, path, over, 1, () => new MemoryStream(new byte[] { 120 })));
        Is("a file", read("", "plan.txt"), "plan");
        foreach (string bad in new[] { "../away/secret.txt", "..\\away\\secret.txt", "sub/../../away/secret.txt", "/plan.txt", "plan.txt:x", "plan.txt.", "", "sub", away + "\\secret.txt" }) Is("not " + bad, read("", bad), "404");
        Is("not over another one", write("", "PLAN.txt", false) + write("", "plan.txt", true), "409done");
        Is("only to read", write("look", "x.txt", false), "403");
        foreach (string use in new[] { "read", "copies" }) { r.Use = use; Is("a folder that is " + use, write("", "new.txt", false), "403"); }
        r.Use = "change";
        using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c mklink /J \"" + mine + "\\door\" \"" + away + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) p.WaitForExit();
        Is("nothing behind a link", read("", "door/secret.txt") + write("", "door/new.txt", false) + No(() => Files.List(r, "", "door")), "404404404");
        Directory.Delete(mine + "\\door");
    }

    // alarms and timers: what is understood, when it rings, and that nothing is left ringing or lost
    static void Clocks()
    {
        Func<string, string> length = w => { string text; long ms = Timers.Length(w, out text); return ms / 1000 + "|" + text; };
        foreach (string x in new[] { "10 min tea=600|tea", "tea 10 min=600|tea", "eggs 7:30=450|eggs", "1 h 30 min=5400|", "1:02:03 x=3723|x", "25=1500|", "in 90 s=90|", "area 51 5 min=300|area 51", "f\u00fcr 5 Minuten Tee=300|Tee", "10 med tea=600|med tea", "tea=0|tea", "0 min=0|0 min", "2h10m run=7800|run", "=0|" })
            Is("length of " + x, length(x.Split('=')[0]), x.Split('=')[1]);
        Func<string, string> alarm = w => { string days, text; string time = Timers.AlarmTime(w, out days, out text); return time + "|" + days + "|" + text; };
        foreach (string x in new[] { "6:45 work=06:45||work", "every weekday 7:00=07:00|12345|", "7:00 every day vitamins=07:00|1234567|vitamins", "gym every mon, thu 18:30=18:30|14|gym", "every sunday and friday 9 call=09:00|57|call", "7 pm=19:00||", "12 am=00:00||", "13 pm=||13 pm",
            "jeden Werktag 7:00 Arbeit=07:00|12345|Arbeit", "Wochenende 9 Uhr=09:00|67|", "every day stand-up 9:30=09:30|1234567|stand-up", "24:00=||24:00", "work=||work", "wake me at 6=06:00||wake me", "jeden Dienstag und Do 8:15=08:15|24|" })
            Is("alarm " + x, alarm(x.Split('=')[0]), x.Split('=')[1]);
        var wednesday = new DateTime(2026, 12, 30, 7, 0, 0);
        Is("once, now is over", Timers.Next("07:00", "", wednesday), wednesday.AddDays(1));
        Is("weekdays from Friday", Timers.Next("06:45", "12345", new DateTime(2027, 1, 1, 12, 0, 0)), new DateTime(2027, 1, 4, 6, 45, 0));
        Is("only that day", Timers.Next("07:00", "3", wednesday), wednesday.AddDays(7));

        long now = TaskSync.Ms(wednesday);
        Func<string, string, long, object> after = (list, ask, at) => Json.List(Json.Get(Json.Parse(Timers.Try(ask, at)), list)).FirstOrDefault();
        var a = after("alarms", "{\"do\":\"alarm\",\"words\":\"every day 7:10 up\"}", now);
        string id = (string)Json.Get(a, "id");
        Is("alarm is due", Json.Num(Json.Get(a, "due"), 0), (double)now + 600000);
        Is("only what rings can be put off", Throws(() => Timers.Try("{\"do\":\"later\",\"id\":\"" + id + "\"}", now)), true);
        Is("off", Json.Num(Json.Get(after("alarms", "{\"do\":\"off\",\"id\":\"" + id + "\"}", now), "due"), 1), 0.0);
        var c = after("timers", "{\"do\":\"timer\",\"length\":600000,\"text\":\"tea\",\"at\":" + (now - 300) + "}", now);
        id = (string)Json.Get(c, "id");
        Is("from the click on", Json.Num(Json.Get(c, "end"), 0), (double)now + 599700);
        Is("what is left", Json.Num(Json.Get(after("timers", "{\"do\":\"pause\",\"id\":\"" + id + "\"}", now + 100000), "left"), 0), 499700.0);
        Is("goes on", Json.Num(Json.Get(after("timers", "{\"do\":\"resume\",\"id\":\"" + id + "\"}", now + 900000), "end"), 0), (double)now + 1399700);
        Is("too long", Throws(() => Timers.Try("{\"do\":\"timer\",\"words\":\"99999 h\"}", now)), true);
        Timers.Try("{\"do\":\"watch\",\"to\":\"start\"}", now);
        Timers.Try("{\"do\":\"watch\",\"to\":\"lap\"}", now + 1500);
        var w_ = Json.Get(Json.Parse(Timers.Try("{\"do\":\"watch\",\"to\":\"stop\"}", now + 4000)), "watch");
        Is("stopwatch", Json.Num(Json.Get(w_, "sum"), 0) + " " + Json.Num(Json.List(Json.Get(w_, "laps"))[0], 0), "4000 1500");
    }

    // the drives of a server: its folders only, a letter that nobody has, and the name that the server works out from the password as well
    static void Letters()
    {
        Is("folders", string.Join(" ", new[] { "team", "private-ada", "ai-ada", "private-", "private-Ada", "print$", "IPC$", "team\\x", "team\n", "private-a..b", null }.Select(x => Drives.ShareOk(x) ? "y" : "n")), "y y y n n n n n n n n");
        Is("only one's own", string.Join(" ", Drives.Mine(new[] { "team", "private-bob", "ai-ada", "private-ada", "photos", "IPC$" }, "ada")), "private-ada ai-ada team");
        Is("letters", Drives.Pick("private", new string[0]) + Drives.Pick("team", new[] { "T" }) + Drives.Pick("ai", new[] { "K", "P", "Q" }) + Drives.Pick("ai", "DEFGHIJKLMNOPQRSTUVWXYZ".Select(c => c + "").ToArray()), "PPR");
        Is("name", Drives.User("password"), "mado-5e884898");
    }

    // the text with fewer words of its own took the others: "Account von Claude Code"
    static void German()
    {
        string file = Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "lang-de.txt");
        File.WriteAllText(file, "{0} of {1} = {0} von {1}\nAccount of {0} = Konto bei {0}\n{0} px = {0} Punkte\nHeight {0} px = H\u00f6he {0} Punkte\n");
        Action<string> speak = l => { var s = HelperSettings.Load(); s[Lang.Key] = l; HelperSettings.Save(s); };
        speak("de"); Lang.Again();
        try { Is("the text that fits best", Lang.X("Account of Claude Code") + ", " + Lang.X("3 of 4") + ", " + Lang.X("Height 5 px"), "Konto bei Claude Code, 3 von 4, H\u00f6he 5 Punkte"); }
        finally { speak("en"); File.Delete(file); Lang.Again(); }
    }

    // a terminal draws each letter in a box of the same width: with letters of different widths the text falls apart
    // the holidays of any country out of an .ics file: as Google, a website and somebody's own calendar write them
    static void FromFile()
    {
        var now = new DateTime(2027, 5, 1);
        Func<string, string> day = s => s.Contains(':') ? s : "DTSTART;VALUE=DATE:" + s;
        Func<string[], HolidayFile> read = all => { var x = new HolidayFile(); x.Take("BEGIN:VCALENDAR\r\nX-WR-CALNAME:Austria Holidays\\, all\r\n" + string.Concat(all.Select((e, i) => "BEGIN:VEVENT\r\nUID:" + i + "\r\n" + e + "\r\nEND:VEVENT\r\n")) + "END:VCALENDAR\r\n", now); return x; };
        Func<HolidayFile, string> free = x => string.Join("|", x.Free.Select(d => d.From + " " + d.Name));
        var h = read(new[] { day("20270704") + "\r\nDESCRIPTION:Public holiday\r\nSUMMARY:Independence Day", day("20271031") + "\r\nSUMMARY:Halloween\r\nDESCRIPTION:Observance\\nTo hide observances\\, go", day("20270416") + "\r\nDESCRIPTION:Public holiday in District of Columbia\r\nSUMMARY:Emancipation Day" });
        Is("only what is free for all", free(h), "2027-07-04 Independence Day"); Is("the others can be chosen", string.Join("|", h.Names), "Emancipation Day|Independence Day|Halloween"); Is("its name", h.Name, "Austria Holidays, all");
        Is("a website's", free(read(new[] { day("20271026") + "\r\nLOCATION:Austria\r\nSUMMARY;LANGUAGE=en-us:Austria: National Day", day("20271115") + "\r\nLOCATION:Vienna\r\nSUMMARY:Austria: Saint Leopold's Day (Regional Holiday)" })), "2027-10-26 National Day");
        Is("several days, and each year", free(read(new[] { day("20270210") + "\r\nDTEND;VALUE=DATE:20270212\r\nSUMMARY:New Year" })) + "|" + read(new[] { day("20201226") + "\r\nRRULE:FREQ=YEARLY\r\nSUMMARY:St Stephen & all <b>" }).Days.Count + read(new[] { day("20201226") + "\r\nRRULE:FREQ=YEARLY\r\nSUMMARY:St Stephen & all <b>" }).Names[0], "2027-02-10 New Year|2027-02-11 New Year|11St Stephen + all b");
        Func<string[], string> wrong = all => { try { read(all).Check(now); return ""; } catch (InvalidOperationException e) { return e.Message.Substring(0, 12); } };
        Is("no appointments", wrong(new[] { "DTSTART:20270704T140000\r\nDTEND:20270704T150000\r\nSUMMARY:Dentist" }), "There are no");
        Is("no other calendar", wrong(new[] { day("20270601") + "\r\nRRULE:FREQ=DAILY;COUNT=100\r\nSUMMARY:Shift" }), "That is no l"); Is("over", wrong(new[] { day("20260704") + "\r\nSUMMARY:Old" }), "The holidays");
        var w = WorkTime.Read("closed: 2027-07-05 Company"); w.Taken.AddRange(h.Free);
        Is("they count, and are not in the text", string.Join("|", w.Days(2027, 2027).Select(d => d.Value)) + w.Any + w.Write(), "Independence Day|CompanyTrueclosed: 2027-07-05 Company");
    }

    static void TheFont()
    {
        string code = Fonts.Installed(Fonts.ForTerminals) ? Fonts.ForTerminals : Fonts.Standard, segoe = Fonts.Known.Single(f => f.Name == "Segoe UI").Family;
        foreach (string f in new[] { segoe, "NotoSans NF", "Arimo Nerd Font", "Arial" }) Is("the terminal with " + f, Fonts.Terminal(f), code);
        foreach (string f in new[] { Fonts.Standard, Fonts.ForTerminals, "FiraCode Nerd Font", "Consolas" }) Is("the terminal with " + f, Fonts.Terminal(f), f);
        Is("nothing chosen", Fonts.Chosen(new Dictionary<string, object>()), Fonts.Standard);
        Is("nothing chosen, just the bar", Fonts.Chosen(new Dictionary<string, object> { { "just_bar", true } }), Fonts.Installed(Fonts.ForBar) ? Fonts.ForBar : segoe);
        Is("chosen, just the bar", Fonts.Chosen(new Dictionary<string, object> { { "just_bar", true }, { Fonts.Key, "Consolas" } }), "Consolas");
        Is("Windows' own is not fetched", Fonts.Missing(segoe).Any(f => f.Family != Fonts.ForTerminals), false);
        Is("the terminal's comes along", Fonts.Missing("NotoSans NF").Any(f => f.Family == Fonts.ForTerminals), !Fonts.Installed(Fonts.ForTerminals));
        var noto = (Dictionary<string, string>)typeof(Fonts).GetField("Noto", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        Is("each file of Noto Sans has a checksum", noto.Count + "/" + noto.Values.Distinct().Count(v => v.Length == 64), "8/8");
        Is("the file that says it is installed comes last", noto.Keys.Last(), "NotoSansNerdFont-Regular.ttf");
    }

    // a file that could not be read was written anew with a single setting; two programs at once lost each other's
    static void SettingsStay()
    {
        string file = HelperSettings.FilePath;
        File.WriteAllText(file, "{ \"a\": 1, broken");
        Is("damaged settings are not overwritten", Throws(() => { var s = HelperSettings.Load(); s["b"] = 2; HelperSettings.Save(s); }), true);
        Is("damaged settings stay as they were", File.ReadAllText(file), "{ \"a\": 1, broken");
        File.WriteAllText(file, "{ \"a\": 1 }");
        var mine = HelperSettings.Load();
        var other = HelperSettings.Load(); other["b"] = 2; HelperSettings.Save(other);
        mine["c"] = 3; HelperSettings.Save(mine);
        Is("a change of another program stays", string.Join(",", HelperSettings.Load().Keys.OrderBy(k => k)), "a,b,c");
        string me = Assembly.GetExecutingAssembly().Location;
        var both = new[] { "x", "y" }.Select(n => Process.Start(new ProcessStartInfo(me, "\"" + Path.GetDirectoryName(Path.GetDirectoryName(file)) + "\" " + n + " -") { UseShellExecute = false, CreateNoWindow = true })).ToList();
        foreach (var p in both) { p.WaitForExit(30000); Is("a program that saves settings", p.ExitCode, 0); }
        Is("two programs at once lose nothing", HelperSettings.Load().Count, 53);
    }

    // any certificate that Windows trusts was good for a server whose own one is known
    static void Certificates()
    {
        using (var store = new X509Store(StoreName.Root, StoreLocation.LocalMachine))
        {
            store.Open(OpenFlags.ReadOnly);
            var c = store.Certificates[0];
            string hash; using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(c.RawData)).Replace("-", "").ToLowerInvariant();
            var known = typeof(Calendar).GetMethod("Known", BindingFlags.NonPublic | BindingFlags.Static);
            Func<string, SslPolicyErrors, bool> ask = (pin, e) =>
            {
                Calendar.Trust("https://192.0.2.1:5232/", pin);
                return (bool)known.Invoke(null, new object[] { "192.0.2.1:5232", c, e });
            };
            Is("another certificate, though Windows trusts it", ask(new string('0', 64), SslPolicyErrors.None), false);
            Is("the known certificate, though Windows does not", ask(hash, SslPolicyErrors.RemoteCertificateChainErrors), true);
        }
    }

    // C:\new in a note became a line break
    static void Contacts_()
    {
        var c = Card.All("BEGIN:VCARD\r\nVERSION:3.0\r\nUID:1\r\nFN:Ada\r\nNOTE:C:\\\\new\\, and\\nmore\r\nEND:VCARD\r\n").Single();
        Is("a backslash in a note", c.Note, "C:\\new, and\nmore");
    }

    // what is not known allows the least; nothing that starts by itself can be written to
    static void Sandbox()
    {
        Func<string, AiSandbox.Rules> load = json => AiSandbox.Load(new Dictionary<string, object> { { AiSandbox.Key, Json.Parse(json) } });
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        Is("internet that is not known", load("{\"on\":true,\"net\":\"everything\"}").Net, "ai");
        Is("rights that are not known", load("{\"on\":true,\"folder\":\"C:\\\\x\",\"use\":\"anything\"}").Use, "read");
        Is("the home network", load("{\"on\":true}").NoLan, true);
        foreach (string f in new[] { data, home, Path.Combine(home, ".ssh"), Path.Combine(data, "Microsoft"), Environment.GetFolderPath(Environment.SpecialFolder.Windows), "C:\\" }) Is("may write to " + f, AiSandbox.WriteOk(f), false);
        Is("may write to a folder of its own", AiSandbox.WriteOk(Path.Combine(home, "mado-sandbox")), true);
        foreach (string h in new[] { "a b", "x;y", "-x", "http://example.com", "example.com/page", "$(x)", "" }) Is("an address: " + h, AiSandbox.HostOk(h), false);
        foreach (string h in new[] { "example.com", "*.example.com", "example.com:8080", "10.1.0.0/16" }) Is("an address: " + h, AiSandbox.HostOk(h), true);
    }

    // Google's Antigravity CLI: what is neither allowed nor banned ends its answer, and its own ban for the lock fails open
    static void AntigravityCli()
    {
        Func<AiSandbox.Rules, bool, bool, bool, string> set = (r, web, page, picture) => { var a = Antigravity.Arguments(r, web, page, picture, "", ""); return a[a.IndexOf("--settings") + 1]; };
        foreach (string ban in new[] { "command(*)", "unsandboxed(*)", "write_file(*)", "read_file(*)", "mcp(*)", "read_url(*)", "execute_url(*)" })
        {
            var deny = Json.List(Json.Get(Json.Get(Json.Parse(set(null, false, false, false)), "permissions"), "deny"));
            Is("on the PC it may not " + ban, deny.Contains(ban), true);
            Is("a task from another device may not " + ban, Json.List(Json.Get(Json.Get(Json.Parse(set(new AiSandbox.Rules { Commands = true }, true, false, false)), "permissions"), "deny")).Contains(ban), true);
        }
        Is("on the PC nothing is allowed", Json.List(Json.Get(Json.Get(Json.Parse(set(null, false, false, false)), "permissions"), "allow")).Count, 0);
        Is("a picture can be read", set(null, false, false, true).Contains("read_file"), false);
        string safe = set(new AiSandbox.Rules { Commands = true }, false, false, false);
        Is("the sandbox: commands only with the lock", safe.Contains("\"command(*)\"") && Json.Bool(Json.Get(Json.Parse(safe), "enableTerminalSandbox"), false) && !safe.Contains("unsandboxed"), true);
        Is("the sandbox: not its own settings", safe.Contains("write_file(/home/agent)"), true);
        Is("the lock is tried first", string.Join(" ", AiSandbox.Noted(AiSandbox.Ask("box", "antigravity"), "1", Antigravity.Before(true))).Contains("exit 97; }; echo $$"), true);
        Is("the command in there", AiSandbox.Ask("box", "antigravity").Last(), "agy");

        Is("one line, whatever the question", Antigravity.Question("a\nb \"c\"").Trim().Contains("\n"), false);
        const string talk = "409eaf9e-dbdd-4da8-878e-90d85a25fc88";
        Func<string, string> says = t => "{\"event\":\"step_update\",\"step_update\":{\"conversation_id\":\"" + talk + "\",\"step_index\":1,\"step_type\":\"agent_response\",\"text_delta\":\"" + t + "\"}}\n";
        var now = new Antigravity.Reader();
        now.Add("{\"event\":\"init\",\"conversation_id\":\"" + talk + "\",\"init\":{}}\n" + says("one ") + says("two").Substring(0, 60));
        Is("so far", now.Text, "one ");
        now.Add(says("two").Substring(60) + says("of a helper").Replace(talk, "another"));
        Is("half a line waits for its rest", now.Text, "one two");
        now.Add("{\"event\":\"result\",\"result\":{\"status\":\"SUCCESS\",\"response\":\"the end\"}}\n");
        Is("the answer", now.Text + "|" + now.Error + "|" + now.Talk, "the end||" + talk);
        Is("what is forgotten: numbers only", string.Join(" ", now.Kept), talk);
        now = new Antigravity.Reader(); now.Add("{\"event\":\"result\",\"result\":{\"status\":\"SUCCESS\",\"response\":\"\"}}\n");
        Is("no answer is a fault", now.Error != "", true);
        now = new Antigravity.Reader(); now.Add("{\"event\":\"result\",\"result\":{\"status\":\"ERROR\",\"response\":\"\",\"error\":\"Error 400, Message: API key not valid.\"}}\n");
        Is("a wrong key", now.Error.Contains("does not accept the key"), true);
        string google = All(Rule("allow", "**.googleapis.com:443", "storage.googleapis.com:443", "pypi.org:443"));
        string not2 = string.Join(" ", AiSandbox.ToDeny(google, "antigravity"));
        Is("only Google's AI", !not2.Contains("generativelanguage") && !not2.Contains("**.googleapis.com:443") && not2.Contains("storage.googleapis.com") && not2.Contains("pypi.org:443"), true);
    }

    static string Rule(string decision, params string[] at) { return "{\"resource_type\":\"network\",\"status\":\"active\",\"decision\":\"" + decision + "\",\"resources\":[" + string.Join(",", at.Select(x => "\"" + x + "\"")) + "]}"; }
    static string All(params string[] rules) { return "{\"rules\":[" + string.Join(",", rules) + "]}"; }
    // "Only these": all that Docker allows in general is denied, but for the AI and the list
    static void OnlyThese()
    {
        List<string> missing;
        Func<string, string[], string> deny = (json, also) => string.Join(" ", AiSandbox.ToDeny(json, "claude", also.ToList(), out missing).OrderBy(x => x, StringComparer.Ordinal));
        string usual = All(Rule("allow", "api.anthropic.com:443", "pypi.org:443", "*.github.com:443", "github.com:443", "deb.debian.org:80"), Rule("deny", "10.0.0.0/8"));
        Is("only the AI", string.Join(" ", AiSandbox.ToDeny(usual, "claude").OrderBy(x => x, StringComparer.Ordinal)), "*.github.com:443 deb.debian.org:80 github.com:443 pypi.org:443");
        Is("only these", deny(usual, new[] { "github.com", "example.com" }), "*.github.com:443 deb.debian.org:80 pypi.org:443");
        AiSandbox.ToDeny(usual, "claude", new List<string> { "github.com", "example.com" }, out missing);
        Is("what has to be allowed", string.Join(" ", missing), "example.com");
        Is("another port is another address", deny(usual, new[] { "pypi.org:8443" }).Contains("pypi.org:443"), true);
        Is("a part of what would be denied", Throws(() => deny(usual, new[] { "api.github.com" })), true);
        Is("the larger one", deny(usual, new[] { "*.github.com", "api.github.com" }), "deb.debian.org:80 github.com:443 pypi.org:443");
        Is("Docker allows all", Throws(() => deny(All(Rule("allow", "**")), new[] { "example.com" })), true);
        Is("Docker says nothing", Throws(() => deny("{}", new[] { "example.com" })), true);
        foreach (string h in new[] { "**", "*", "0.0.0.0/0", "**:443" }) Is("every address: " + h, AiSandbox.Everything(h), true);
        foreach (string h in new[] { "*.example.com", "10.0.0.0/8" }) Is("not every address: " + h, AiSandbox.Everything(h), false);
        // other rights, another sandbox
        Func<string, string[], string> name = (net, allow) => (string)Hidden(typeof(AiSandbox), "NameOf", new AiSandbox.Rules { Net = net, Allow = allow.ToList() }, "claude");
        Is("another list, another sandbox", name("only", new[] { "a.com" }) == name("only", new[] { "b.com" }), false);
        Is("a list that does not count", name("ai", new[] { "a.com" }) == name("ai", new string[0]), true);
    }

    // PowerShell takes curly quotes for straight ones
    static void Quotes()
    {
        string s = Trusted.Quoted("a'b\u2019c");
        Is("quotes for PowerShell", s, "'a''b\u2019\u2019c'");
    }

    // a code from outside brings no words that end up in a file or on a page
    static void Codes()
    {
        Is("no code", AiServer.FromCode("madoai1.xxxxxxxxxxxxxxxxxxxxxxxxxx"), null);
        var s = new Dictionary<string, object> { { Ai.ServerKey, Json.Parse("{\"rules\":{\"net\":\"only\",\"hosts\":[\"example.com\"],\"files\":true,\"folders\":[\"Rezepte\"],\"commands\":false}}") } };
        Is("the rules of the server are shown", AiServer.Rules(s).Contains("example.com") && AiServer.Rules(s).Contains("Rezepte"), true);
        // as it comes from the server: only what is known, without line breaks, not too long
        var told = (Dictionary<string, object>)Hidden(typeof(AiServer), "Told", (Dictionary<string, object>)Json.Parse("{\"v\":1,\"rules\":{\"net\":\"only\",\"hosts\":[\"a.example\\nb\",5,\"" + new string('x', 500) + "\"],\"files\":\"yes\",\"other\":1}}"));
        Is("what is taken from the server", string.Join(",", told.Keys) + "|" + Json.List(told["hosts"])[0] + "|" + ((string)Json.List(told["hosts"])[1]).Length + "|" + told["files"], "net,hosts,commands,files,folders|a.example b|83|False");
        Is("a server from before says nothing", AiServer.Rules(new Dictionary<string, object> { { Ai.ServerKey, Json.Parse("{\"on\":true}") } }), "");
    }

    // ---------------------------------------------------------------- the working time (WorkTime.cs)
    static string Of(string land, int year, params string[] parts) { return string.Join(" ", WorkTime.Holidays(land, parts, year).Select(h => h.Key.ToString("MMdd"))); }
    static void Holidays()
    {
        Is("the holidays of Berlin", Of("DE-BE", 2027), "0101 0308 0326 0329 0501 0506 0517 1003 1225 1226");
        Is("the holidays of Bavaria", Of("DE-BY", 2027), "0101 0106 0326 0329 0501 0506 0517 0527 1003 1101 1225 1226");
        Is("in most of its towns", Of("DE-BY", 2027, "assumption").Contains("0527 0815 1003"), true);
        Is("in Augsburg", Of("DE-BY", 2027, "assumption", "peace").Contains("0808 0815"), true);
        Is("the holidays of Saxony", Of("DE-SN", 2027), "0101 0326 0329 0501 0506 0517 1003 1031 1117 1225 1226");
        Is("in some of its towns", Of("DE-SN", 2027, "corpus").Contains("0527"), true);
        Is("Repentance Day on the 22nd", Of("DE-SN", 2028).Contains("1122"), true);
        Is("Easter in April, the latest there is", Of("DE-BB", 2038).Contains("0423 0425 0426"), true);
        Is("only once in Berlin", Of("DE-BE", 2028).Contains("0617") + "" + Of("DE-BE", 2029).Contains("0617"), "TrueFalse");
        Is("sixteen states", string.Join(",", WorkTime.Lands.Select(l => Of(l[0], 2027).Split(' ').Length)), "12,12,10,12,10,10,10,11,10,11,11,12,11,11,10,11");
    }
    static void Hours()
    {
        Func<string, string> s = x => { var h = WorkTime.Spans(x); return h == null ? "wrong" : WorkTime.Shown(h); };
        Is("hours as typed", s("8-12, 13-17") + "|" + s("9:30 \u2013 18 Uhr") + "|" + s("13.15 bis 17 8-12") + "|" + s("") + "|" + s("0-24"), "08:00-12:00, 13:00-17:00|09:30-18:00|08:00-12:00, 13:15-17:00||00:00-24:00");
        foreach (string x in new[] { "8", "17-8", "8-12, 11-13", "8-25", "8:70-9", "closed", "8-12 x", "8-8" }) Is("no hours: " + x, s(x), "wrong");
        const string text = "hours: 1-4 08:00-12:00 13:00-17:00, 5 08:00-14:00; hours ada: 1-3 09:00-13:00, 7 10:00-11:00; hours bob: none; holidays: DE-BY assumption; closed: *-12-24 Heiligabend; closed: 2027-08-02 2027-08-13 Company holiday; skip: holidays; phones: yes";
        Is("the working time as text and back", WorkTime.Read(text).Write(), text);
        // it lives beside what the colours mean, and neither takes the other away
        string both = "My calendar; tomato = Doctor; " + text + "; gold = Sport";
        Is("beside the colours", WorkTime.In(both), text);
        Is("without it", WorkTime.Without(both), "My calendar; tomato = Doctor; gold = Sport");
        Is("the colours are still found", string.Join(",", Team.KindsIn(both).Keys), "tomato,gold");
        var w = WorkTime.Read("hours: 9 08:00-12:00; holidays: DE-XX; closed: 2027-02-30 X; closed: 2027-01-01 2028-01-01 Long; skip: maybe; holidays: FR");
        Is("nonsense counts for nothing", w.Write(), "");
        var days = WorkTime.Read(text).Days(2027, 2027);
        Is("days off", days[new DateTime(2027, 8, 2)] + days[new DateTime(2027, 8, 13)] + days[new DateTime(2027, 12, 24)] + days.ContainsKey(new DateTime(2027, 8, 14)), "Company holidayCompany holidayHeiligabendFalse");
    }
    // a series on working days leaves the holidays out, and only them
    static void WorkingDays()
    {
        int year = DateTime.Today.Year + 1;
        var free = WorkTime.Read("holidays: DE-BE; closed: *-01-04 Inventory; skip: holidays").Free();
        var s = Series.New("w");
        var from = new DateTime(year, 1, 1, 9, 0, 0);
        s.Change("", DateTime.MinValue, new EventChange { Title = "Standup", When = true, Start = from, End = from.AddMinutes(15), Kind = "weekdays", Free = free });
        // the days that it says are left out, in the year it begins
        Func<string> left = () => string.Join(" ", System.Text.RegularExpressions.Regex.Matches(s.Write().Replace("\r\n ", ""), @"(?m)^EXDATE[^:]*:(.*)$").Cast<System.Text.RegularExpressions.Match>().SelectMany(m => m.Groups[1].Value.Trim().Split(',')).Select(d => d.Substring(0, 8)).Where(d => d.StartsWith(year.ToString())).OrderBy(d => d));
        var begins = s.Main.Start.Date;
        Is("it begins on a working day", free(begins) || begins.DayOfWeek == DayOfWeek.Saturday || begins.DayOfWeek == DayOfWeek.Sunday, false);
        string want = string.Join(" ", Enumerable.Range(0, 366).Select(n => new DateTime(year, 1, 1).AddDays(n)).Where(d => d.Year == year && d > begins && d.DayOfWeek != DayOfWeek.Saturday && d.DayOfWeek != DayOfWeek.Sunday && free(d)).Select(d => d.ToString("yyyyMMdd")));
        Is("working days without the holidays", left(), want);
        s = Series.Read(s.Write());
        Is("also as saved", left(), want);
        s.Change("", s.Main.Start, new EventChange { Kind = "daily", Free = free });
        Is("on all days again", left(), "");
        Is("only if wanted", WorkTime.Read("holidays: DE-BE").Free() == null, true);
    }
}
