// AiDoor: how the AI in the sandbox of this PC is asked from another device: the calls, a question, an answer that is on its way. Who may
// ask, and what is done with a question, is in PhoneDoor.cs. https only.
//
// A device says who it is with its key: "Authorization: Bearer ...". Without a right one there is only a 401.
//   GET  /hello   { "v": 1, "keep": true, "name": this PC, "device": its name here, "who": "claude-code", "rules" }
//   POST /wake    somebody is typing: the sandbox starts
//   POST /ask     { "text", "model", "effort", "web": only the web, "pictures": [ { "name", "data": base64 of a PNG } ], "id": 32 hex digits }
//                 The answer comes line by line, each a JSON object, as it is written:
//                 { "step": "making" }  { "add": "more text" }  {} every two seconds  { "end": "done" | "failed", "text": why }
//   GET  /answer?id=&from=    the same lines for the question with that id, without the first characters ("from") that are there already.
//                 404: it is not known (any more)
//   POST /stop?id=            ends it
//   GET  /files, GET /file, PUT /file    the files of the AI (AiFolders.cs)
// - Without "id" whoever hangs up ends the answer. With it the answer goes on: a phone loses its connection, or sleeps. Its text is only in
//   memory then, until the next question of that device or for a quarter of an hour.
// Used by MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
#if !LINUX
using System.Net;
#endif

// one question on its way
public abstract class Call
{
    public string What = "", Key = "", Query = ""; public bool Page;                   // "POST /ask"; its Authorization; what stands after "?"; it comes from a page in a browser
    public abstract byte[] Read(int most);                                             // null: too large, or it does not say how large
    public abstract void End(int code, byte[] json);
    public abstract long Length { get; }                                               // -1: it does not say
    public abstract Stream Body(long most);                                            // what comes with it, piece by piece
    public abstract Stream Send(string kind, long length);
    public abstract Stream Open(string kind, Action gone);                             // the answer goes there piece by piece. gone: they hung up, where that can be known without writing

    static readonly JavaScriptSerializer lines = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
    public static byte[] Bytes(Dictionary<string, object> o, string after = "") { return new UTF8Encoding(false).GetBytes(lines.Serialize(o) + after); }
    public void End(int code, Dictionary<string, object> say) { End(code, say == null ? new byte[0] : Bytes(say)); }

    Dictionary<string, string> given;
    public string Of(string name) { given = given ?? Files.Query(Query); string v; return given.TryGetValue(name, out v) ? v : ""; }
}

// what somebody asks
public sealed class Asked
{
    public const int MostBytes = 60000000;
    const int MostText = 2000000, MostPictures = 4;
    public string Text = "", Model = "", Effort = "", Id = ""; public bool Web;
    public bool Beside;                                                      // those asked before go on, too
    public List<KeyValuePair<string, byte[]>> Pictures = new List<KeyValuePair<string, byte[]>>();

    // null: not what a program of ours sends
    public static Asked Understand(byte[] body, Ai.Provider agent)
    {
        object o;
        try { o = Json.Parse(new UTF8Encoding(false, true).GetString(body)); } catch (ArgumentException) { return null; } catch (InvalidOperationException) { return null; }
        var a = new Asked { Text = (Json.Get(o, "text") as string ?? "").Trim(), Model = Json.Get(o, "model") as string ?? "", Effort = Json.Get(o, "effort") as string ?? "", Web = Json.Bool(Json.Get(o, "web"), false), Id = Json.Get(o, "id") as string ?? "", Beside = Json.Bool(Json.Get(o, "beside"), false) };
        if (a.Text == "" || a.Text.Length > MostText || !Regex.IsMatch(a.Id, @"\A([0-9a-f]{32})?\z")) return null;
        // both go onto a command line: a name of a model, and one of a few words
        if (!Ai.ModelOk(a.Model) || a.Model.StartsWith("-", StringComparison.Ordinal)) return null;
        if (Array.IndexOf(AiModels.Efforts(agent), a.Effort) < 0) a.Effort = "";
        var pictures = Json.List(Json.Get(o, "pictures"));
        if (pictures.Count > MostPictures) return null;
        foreach (var p in pictures)
        {
            string name = Json.Get(p, "name") as string ?? "";
            byte[] data;
            try { data = Convert.FromBase64String(Json.Get(p, "data") as string ?? ""); } catch (FormatException) { return null; }
            if (!PictureOk(name) || data.Length < 8 || !data.Take(4).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47 }) || a.Pictures.Any(x => x.Key == name)) return null;
            a.Pictures.Add(new KeyValuePair<string, byte[]>(name, data));
        }
        return a;
    }
    public static bool PictureOk(string name) { return Regex.IsMatch(name ?? "", @"\A[A-Za-z0-9][A-Za-z0-9_-]{0,80}\.png\z"); }
}

// An answer that is on its way, for one device: what there is of it so far
public sealed class Answering
{
    const int Minutes = 15, Most = 5000000, Kept = 6;
    public readonly ManualResetEvent Stop = new ManualResetEvent(false);
    readonly ManualResetEvent done = new ManualResetEvent(false);
    readonly object gate = new object();
    readonly StringBuilder text = new StringBuilder();
    readonly string id;
    string step = "", end = "", why = "";
    Timer forget;
    Answering(string id) { this.id = id; }

    // from the one that works on it: { "step" } or { "add" }
    public void Say(Dictionary<string, object> what)
    {
        lock (gate)
        {
            string add = Json.Get(what, "add") as string;
            if (add == null) step = Json.Get(what, "step") as string ?? "";
            else if (text.Length + add.Length <= Most) text.Append(add);
            Monitor.PulseAll(gate);
        }
    }
    // "done" or "failed", and why. The first one counts
    public void End(string how, string because) { lock (gate) { if (end != "") return; end = how; why = because ?? ""; Monitor.PulseAll(gate); } }

    // sends it from there on, until it is over. false: they hung up
    bool Follow(Call c, int from)
    {
        bool gone = false;
        var to = c.Open("application/x-ndjson; charset=utf-8", () => { lock (gate) { gone = true; Monitor.PulseAll(gate); } });
        string told = "";
        try
        {
            for (bool first = true; ; first = false)
            {
                Dictionary<string, object> line = new Dictionary<string, object>();
                bool last = false;
                lock (gate)
                {
                    if (!first && !gone && end == "" && text.Length <= from && step == told) Monitor.Wait(gate, 2000);
                    if (gone) return false;
                    if (first) { }                                       // at once: it is here
                    else if (text.Length > from) { line["add"] = text.ToString(from, text.Length - from); from = text.Length; }
                    else if (end != "") { line["end"] = end; line["text"] = why; last = true; }
                    else if (step != told) { told = step; if (step != "") line["step"] = step; }
                }
                byte[] b = Call.Bytes(line, "\n");
                to.Write(b, 0, b.Length); to.Flush();
                if (last) return true;
            }
        }
        catch (Exception) { return false; }                              // however the system calls it
        finally { try { to.Close(); } catch (Exception) { } }
    }

    // ---------------------------------------------------------------- one answer at a time for each device: a new question ends those before,
    // unless it says that it is asked beside them. Then the oldest goes once there are too many
    static readonly Dictionary<string, List<Answering>> all = new Dictionary<string, List<Answering>>();
    static Answering Of(string device, string id) { lock (all) { List<Answering> his; return id != "" && all.TryGetValue(device, out his) ? his.Find(a => a.id == id) : null; } }

    // work: does it, on a thread of its own, and says End
    public static void Ask(string device, Call c, Asked asked, Action<Answering> work)
    {
        var a = new Answering(asked.Id);
        var before = new List<Answering>();
        lock (all)
        {
            List<Answering> his;
            if (!all.TryGetValue(device, out his)) all[device] = his = new List<Answering>();
            while (his.Count > (asked.Beside ? Kept - 1 : 0)) { before.Add(his[0]); his.RemoveAt(0); }
            his.Add(a);
        }
        new Thread(delegate()
        {
            try
            {
                foreach (var b in before) b.Stop.Set();
                foreach (var b in before) b.done.WaitOne(40000);
                if (!a.Stop.WaitOne(0)) work(a);
            }
            catch (Exception e) { a.End("failed", e.Message); }
            a.End("failed", "");
            a.done.Set();
            if (asked.Id == "") a.Forget(device); else a.forget = new Timer(delegate { a.Forget(device); }, null, Minutes * 60000, Timeout.Infinite);
        }) { IsBackground = true }.Start();
        if (!a.Follow(c, 0) && asked.Id == "") a.Stop.Set();
    }
    void Forget(string device) { lock (all) { List<Answering> his; if (all.TryGetValue(device, out his) && his.Remove(this) && his.Count == 0) all.Remove(device); } }

    public static void More(string device, Call c)
    {
        var a = Of(device, c.Of("id"));
        int from;
        if (a == null || !int.TryParse(c.Of("from"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out from)) { c.End(404, (Dictionary<string, object>)null); return; }
        a.Follow(c, from);
    }
    public static void Halt(string device, Call c)
    {
        var a = Of(device, c.Of("id"));
        if (a != null) a.Stop.Set();
        c.End(a == null ? 404 : 200, new Dictionary<string, object>());
    }
}

#if !LINUX
// Windows itself (http.sys) does the network and the encryption: an administrator gave this user the address before
public static class HttpDoor
{
    static readonly SemaphoreSlim slots = new SemaphoreSlim(24);

    // log: what went wrong. Comes back when it cannot listen any more
    public static int Run(int port, Func<string, bool> atHome, Action<Call> handle, Action<string> log)
    {
        var l = new HttpListener { IgnoreWriteExceptions = false };
        l.Prefixes.Add("https://+:" + port + "/");
        l.TimeoutManager.HeaderWait = l.TimeoutManager.DrainEntityBody = TimeSpan.FromSeconds(15);
        l.TimeoutManager.EntityBody = l.TimeoutManager.IdleConnection = TimeSpan.FromSeconds(60);
        l.Start();
        log("started");
        while (true)
        {
            HttpListenerContext c;
            try { c = l.GetContext(); } catch (HttpListenerException) { if (!l.IsListening) return 1; continue; }
            if (!slots.Wait(0)) { c.Response.Abort(); continue; }
            var one = c;
            new Thread(delegate()
            {
                // the firewall says who may come already; twice is better
                try { var from = one.Request.RemoteEndPoint; if (from != null && atHome((from.Address.IsIPv4MappedToIPv6 ? from.Address.MapToIPv4() : from.Address).ToString())) handle(new Came(one)); else one.Response.Abort(); }
                catch (Exception e) { log(e.GetType().Name); try { one.Response.Abort(); } catch (Exception) { } }
                finally { slots.Release(); }
            }) { IsBackground = true }.Start();
        }
    }

    sealed class Came : Call
    {
        readonly HttpListenerContext c;
        public Came(HttpListenerContext c) { this.c = c; What = c.Request.HttpMethod + " " + c.Request.Url.AbsolutePath; Query = c.Request.Url.Query; Key = c.Request.Headers["Authorization"]; Page = c.Request.Headers["Origin"] != null; }
        public override byte[] Read(int most)
        {
            var q = c.Request;
            if (q.ContentLength64 <= 0 || q.ContentLength64 > most) return null;
            var b = new byte[q.ContentLength64];
            for (int at = 0, n; at < b.Length; at += n) if ((n = q.InputStream.Read(b, at, b.Length - at)) <= 0) return null;
            return b;
        }
        public override long Length { get { return c.Request.ContentLength64; } }
        public override Stream Body(long most) { return c.Request.InputStream; }
        public override Stream Send(string kind, long length) { c.Response.ContentType = kind; c.Response.ContentLength64 = length; return c.Response.OutputStream; }
        public override void End(int code, byte[] json)
        {
            c.Response.StatusCode = code;
            c.Response.ContentType = "application/json; charset=utf-8";
            c.Response.ContentLength64 = json.Length;
            c.Response.Close(json, true);
        }
        // whoever hung up is noticed with the next thing that is written
        public override Stream Open(string kind, Action gone) { c.Response.ContentType = kind; c.Response.SendChunked = true; return c.Response.OutputStream; }
    }
}
#endif
