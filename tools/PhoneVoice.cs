// PhoneVoice: what a phone of the user's (Phones.cs) may ask besides questions for the AI: to understand what was said into it, and to take a task or an
// event. Each call came with the key of that phone (PhoneDoor.cs). "hear" and "tasks" in the answer of GET /hello say that this PC knows them.
//
//   POST /hear?start           somebody begins to speak: the engine (VoiceEngine.cs) loads its model meanwhile
//   POST /hear                 sound: 16 bit, 16000 a second, one channel, five minutes at most. { "text" }
//   POST /do                   { "id": 32 hex digits, "text": what was said, "at": when that was, in this form: 2027-01-31T09:05 }
//                              "Task, ...", "Event, ..."; anything else is a task, too. { "kind": "task" | "event", "text", "when" }
//                              The same id once more: it is there already, and the answer is the same. So a phone can send again what may have got lost
//   POST /undo?id=             takes it back
//   GET  /model                { "files": [ { "name", "size", "sum" } ] }: the model, for a phone that understands by itself
//   GET  /model?name=&from=    one of them, from this byte on
// - Never a task for the AI, and never a command for this PC: a phone that got lost can write on the list, and no more.
// - Neither the sound nor the text of it is kept.
// Part of MadomakaseHelper, in the process that answers the phones. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

static class PhoneVoice
{
    const int MostSound = 5 * 60 * VoiceEngine.Rate * 2 + 64000;

    // true: it was one of these
    public static bool Handle(Call c)
    {
        switch (c.What)
        {
            case "POST /hear": Hear(c); return true;
            case "POST /do": Do(c); return true;
            case "POST /undo": Undo(c); return true;
            case "GET /model": Model(c); return true;
        }
        return false;
    }
    public static void Tell(Dictionary<string, object> hello) { hello["hear"] = VoiceEngine.Ready; hello["tasks"] = true; }

    static void Wrong(Call c, int code, string why) { c.End(code, new Dictionary<string, object> { { "error", why } }); }

    // ---------------------------------------------------------------- speech
    static readonly VoiceEngine.Client engine = new VoiceEngine.Client();
    static readonly object gate = new object();
    static Timer rest;

    static void Hear(Call c)
    {
        if (!VoiceEngine.Ready) { c.Read(MostSound); Wrong(c, 409, "no speech recognition"); return; }
        if (c.Query.TrimStart('?') == "start")
        {
            c.End(200, new Dictionary<string, object>());
            if (Monitor.TryEnter(gate)) try { engine.Start(); Later(); } catch (Exception e) { ErrorLog.Add("phones", e); } finally { Monitor.Exit(gate); }
            return;
        }
        byte[] b = c.Read(MostSound);
        if (b == null || b.Length % 2 != 0) { c.End(400, (Dictionary<string, object>)null); return; }
        if (!Monitor.TryEnter(gate, 40000)) { Wrong(c, 503, "busy"); return; }
        try
        {
            engine.Start();
            engine.Forget();
            for (int at = 0; at < b.Length; at += 64000) { var part = new byte[Math.Min(64000, b.Length - at)]; Buffer.BlockCopy(b, at, part, 0, part.Length); engine.Sound(part); }
            string text = VoiceText.Clean(engine.End(), HelperSettings.Load());
            c.End(200, new Dictionary<string, object> { { "text", text } });
        }
        catch (IOException e) { ErrorLog.Add("phones", e); Wrong(c, 500, "the speech recognition did not work"); }
        finally { Later(); Monitor.Exit(gate); }
    }

    // gives the memory back after some minutes, as chosen in Settings > Voice; here never for ever
    static void Later()
    {
        int minutes = VoiceSettings.Minutes(HelperSettings.Load());
        if (rest == null) rest = new Timer(delegate { if (Monitor.TryEnter(gate)) try { engine.Stop(); } finally { Monitor.Exit(gate); } });
        rest.Change((minutes == 0 ? 30 : minutes) * 60000, Timeout.Infinite);
    }

    // ---------------------------------------------------------------- tasks and events
    sealed class Done { public Dictionary<string, object> Said, Back; }
    static readonly Dictionary<string, Done> done = new Dictionary<string, Done>();           // the last ones, to take them back
    static readonly Queue<string> order = new Queue<string>();

    static bool IdOk(string id) { return Regex.IsMatch(id ?? "", @"\A[0-9a-f]{32}\z"); }

    static void Do(Call c)
    {
        byte[] b = c.Read(20000);
        object o = null;
        try { if (b != null) o = Json.Parse(new UTF8Encoding(false, true).GetString(b)); } catch (ArgumentException) { } catch (InvalidOperationException) { }
        string id = Json.Get(o, "id") as string, text = (Json.Get(o, "text") as string ?? "").Trim();
        if (!IdOk(id) || text == "" || text.Length > 1000) { c.End(400, (Dictionary<string, object>)null); return; }
        // it may have waited on the phone: "tomorrow" is the day after it was said
        DateTime at, now = DateTime.Now;
        if (!DateTime.TryParseExact(Json.Get(o, "at") as string ?? "", "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out at) || at > now.AddMinutes(5) || at < now.AddDays(-90)) at = now;
        lock (done)
        {
            Done d;
            if (!done.TryGetValue(id, out d))
            {
                string wrong;
                d = Take(id, text, at, out wrong);
                if (d == null) { Wrong(c, 500, wrong); return; }
                done[id] = d;
                order.Enqueue(id);
                if (order.Count > 300) done.Remove(order.Dequeue());
            }
            c.End(200, d.Said);
        }
    }

    static Done Take(string id, string text, DateTime at, out string wrong)
    {
        wrong = "";
        var w = VoiceWords.Sort(text, at, true, false, false);
        if (w.Kind != "task" && w.Kind != "event") w = VoiceWords.Sort("Task, " + text, at, true, false, false);
        if (w.Kind != "task" && w.Kind != "event") w = new VoiceWords.Said { Kind = "task", Text = text };
        string when = w.When;
        if (w.Kind == "event")
        {
            var e = CalendarEdit.Read(w.Text, at, null);
            // without a calendar of one's own it is a task, as on this PC itself (VoiceDo.cs)
            if (TaskSync.HasCalendar(TaskSync.Load(HelperSettings.Load())))
                try
                {
                    var back = CalendarEdit.Do(CalendarEdit.Asked(e));
                    return new Done { Back = back, Said = Said("event", e.Title, e.Start.ToString(e.Day ? "ddd d MMM" : "ddd d MMM, HH:mm")) };
                }
                catch (Exception x) { wrong = CalendarEdit.Explain(x); return null; }
            w.Text = e.Title;
            when = e.Start.ToString(e.Day ? "d.M.yyyy" : "d.M.yyyy 'um' H:mm", CultureInfo.InvariantCulture);
        }
        var ask = new Dictionary<string, object> { { "do", "add" }, { "as", id }, { "text", w.Text }, { "when", when }, { "said", at.ToString("s", CultureInfo.InvariantCulture) } };
        if (!Remind.Asks(ask)) { ask["when"] = ""; if (!Remind.Asks(ask)) { wrong = "not saved"; return null; } }
        return new Done { Said = Said("task", w.Text, Remind.DueText(id)) };
    }
    static Dictionary<string, object> Said(string kind, string text, string when) { return new Dictionary<string, object> { { "kind", kind }, { "text", text }, { "when", when } }; }

    static void Undo(Call c)
    {
        string id = c.Of("id");
        if (!IdOk(id)) { c.End(400, (Dictionary<string, object>)null); return; }
        lock (done)
        {
            Done d;
            if (!done.TryGetValue(id, out d)) { c.End(404, (Dictionary<string, object>)null); return; }
            bool good = true;
            if (d.Back == null) good = Remind.Asks(new Dictionary<string, object> { { "do", "remove" }, { "id", id } });
            else try { CalendarEdit.Do(new Dictionary<string, object> { { "do", "undo" }, { "undo", d.Back } }); } catch (Exception x) { Wrong(c, 500, CalendarEdit.Explain(x)); return; }
            if (good) done.Remove(id);
            c.End(good ? 200 : 500, new Dictionary<string, object>());
        }
    }

    // ---------------------------------------------------------------- the model
    static void Model(Call c)
    {
        if (VoiceEngine.ModelFiles().Count == 0) { Wrong(c, 409, "no speech recognition"); return; }       // another model is used here: the phone fetches it elsewhere
        string name = c.Of("name");
        if (name == "") { c.End(200, new Dictionary<string, object> { { "files", VoiceEngine.ModelFiles().Select(m => new Dictionary<string, object> { { "name", m.Key }, { "size", new FileInfo(m.Value).Length } }).ToArray() } }); return; }
        string file = VoiceEngine.ModelFiles().Where(m => m.Key == name).Select(m => m.Value).FirstOrDefault();
        if (file == null) { c.End(404, (Dictionary<string, object>)null); return; }
        long from;
        if (!long.TryParse(c.Of("from"), NumberStyles.None, CultureInfo.InvariantCulture, out from)) from = 0;
        using (var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan))
        {
            if (from >= f.Length) { c.End(400, (Dictionary<string, object>)null); return; }
            f.Position = from;
            using (var to = c.Send("application/octet-stream", f.Length - from)) f.CopyTo(to, 1 << 16);
        }
    }
}
