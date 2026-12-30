// AiServer: the AI widget's questions go to a Madomakase Server of the user's own, a PC at home that
// answers for the others. This PC then needs no Docker and no AI account. Off until somebody pastes the code of the server into Settings > AI.
//
// settings.json "ai_server": { "on", "name": the server's, "at": [ "address:port" ], the one that answered the last time first, "cert": SHA-256
// of its certificate, "who": the agent there, "rules": what the AI may do there, only to show it }. The key for this PC is only in Windows Credential Manager (Calendar.Keep).
// - https only, only to an address at home or in a VPN, and only to the one certificate that the code brought along (Calendar.Known). The key is
//   not sent before that is checked.
// - It can only ask: what the AI may do is chosen on the server. The rules of the sandbox of this PC count only when this PC answers itself.
// - No answer comes from this PC in its place by itself: the widget says that the server is not there, and offers it.
// Shared by MadomakaseHelper (AiLaunch.cs) and MadomakaseSettings (AiPage.cs). C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

public static class AiServer
{
    public const string Id = "ai-server";                                              // the name of its key in Credential Manager
    const string CodeMark = "madoai1.";

    // what went wrong. Away: nobody answers there. Refused: it no longer knows this PC
    public sealed class Trouble : Exception { public bool Away, Refused; public Trouble(string said) : base(said) { } }

    public sealed class Connection { public string Name = "", Cert = "", Key = ""; public List<string> At = new List<string>(); }

    static Dictionary<string, object> Config(Dictionary<string, object> s) { return Json.Obj(Json.Get(s, Ai.ServerKey)) ?? new Dictionary<string, object>(); }
    static bool PlaceOk(string at) { return Regex.IsMatch(at ?? "", @"\A[A-Za-z0-9]([A-Za-z0-9.-]{0,100}[A-Za-z0-9])?:\d{1,5}\z"); }

    // null: not connected
    public static Connection Load(Dictionary<string, object> s)
    {
        var o = Config(s);
        var c = new Connection { Name = Json.Get(o, "name") as string ?? "", Cert = Json.Get(o, "cert") as string ?? "", At = Json.List(Json.Get(o, "at")).OfType<string>().Where(PlaceOk).ToList() };
        return c.At.Count > 0 && Regex.IsMatch(c.Cert, @"\A[0-9a-f]{64}\z") ? c : null;
    }

    // The line that the server gives for one PC; null: it is none
    public static Connection FromCode(string code)
    {
        code = Regex.Replace(code ?? "", @"\s+", "");
        if (!Regex.IsMatch(code, @"\Amadoai1\.[A-Za-z0-9_-]{20,4000}\z")) return null;
        try
        {
            string b = code.Substring(CodeMark.Length).Replace('-', '+').Replace('_', '/');
            var o = Json.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(b + new string('=', (4 - b.Length % 4) % 4))));
            var c = new Connection { Name = Regex.Replace(Json.Get(o, "n") as string ?? "", @"[^\w .-]", ""), Cert = Json.Get(o, "c") as string ?? "", Key = Json.Get(o, "k") as string ?? "", At = Json.List(Json.Get(o, "a")).OfType<string>().Where(PlaceOk).Take(8).ToList() };
            if (c.Name.Length > 60) c.Name = c.Name.Substring(0, 60);
            return c.At.Count > 0 && Regex.IsMatch(c.Cert, @"\A[0-9a-f]{64}\z") && Regex.IsMatch(c.Key, @"\A[A-Za-z0-9_-]{43}\z") ? c : null;
        }
        catch (Exception e) { if (e is FormatException || e is ArgumentException || e is InvalidOperationException) return null; throw; }
    }

    // ---------------------------------------------------------------- connecting
    // asks the server first: nothing is kept of a code that does not work
    public static void Connect(Connection c)
    {
        var hello = Hello(c, 8);
        var s = HelperSettings.Load();
        Calendar.Keep(Id, "madomakase", c.Key);
        s[Ai.ServerKey] = new Dictionary<string, object> { { "on", true }, { "name", c.Name == "" ? "Server" : c.Name }, { "at", c.At.Cast<object>().ToList() }, { "cert", c.Cert }, { "who", Who(hello) }, { "rules", Told(hello) } };
        try { HelperSettings.Save(s); } catch { Calendar.Forget(Id); throw; }
    }
    public static void Disconnect() { var s = HelperSettings.Load(); if (s.Remove(Ai.ServerKey)) HelperSettings.Save(s); Calendar.Forget(Id); }
    public static void Switch(bool on) { var s = HelperSettings.Load(); var c = Config(s); if (c.Count == 0) return; c["on"] = on; s[Ai.ServerKey] = c; HelperSettings.Save(s); }

    static string Who(Dictionary<string, object> hello) { return Json.Get(hello, "who") as string == "codex" ? "codex" : "claude-code"; }

    // ---------------------------------------------------------------- what the AI may do there
    static string Short(object o, int most) { string t = Regex.Replace(o as string ?? "", @"[\x00-\x1f\x7f]+", " ").Trim(); return t.Length > most ? t.Substring(0, most) + "..." : t; }
    static List<object> Names(object o) { return Json.List(o).OfType<string>().Take(50).Select(n => (object)Short(n, 80)).Where(n => (string)n != "").ToList(); }
    // as the server says it with each hello; one from before that says nothing
    static Dictionary<string, object> Told(Dictionary<string, object> hello)
    {
        var o = Json.Obj(Json.Get(hello, "rules"));
        if (o == null) return new Dictionary<string, object>();
        return new Dictionary<string, object> { { "net", Short(Json.Get(o, "net"), 10) }, { "hosts", Names(Json.Get(o, "hosts")) }, { "commands", Json.Bool(Json.Get(o, "commands"), false) }, { "files", Json.Bool(Json.Get(o, "files"), false) }, { "folders", Names(Json.Get(o, "folders")) } };
    }
    // in words, for Settings > AI; "": not known
    public static string Rules(Dictionary<string, object> s)
    {
        var o = Json.Obj(Json.Get(Config(s), "rules"));
        if (o == null || o.Count == 0) return "";
        string net = Json.Get(o, "net") as string, hosts = string.Join(", ", Names(Json.Get(o, "hosts")));
        var folders = Names(Json.Get(o, "folders"));
        return Lang.X("Internet: ") + (net == "all" ? Lang.X("every address") : net == "" ? Lang.X("what Docker Sandbox allows for all") : net == "only" && hosts != "" ? string.Format(Lang.X("the AI and {0}"), hosts) : Lang.X("only the AI"))
            + ". " + Lang.X("Files: ") + (Json.Bool(Json.Get(o, "files"), false) ? Lang.X("a folder of your own on the server") + (folders.Count > 0 ? ", " + string.Join(", ", folders) : "") : folders.Count > 0 ? string.Join(", ", folders) : Lang.X("none"))
            + ". " + Lang.X("Commands: ") + Lang.X(Json.Bool(Json.Get(o, "commands"), false) ? "yes" : "no");
    }

    // ---------------------------------------------------------------- asking it
    static HttpWebRequest Request(Connection c, string at, string method, string path, int seconds)
    {
        if (!Calendar.AtHome(at.Substring(0, at.LastIndexOf(':')))) throw new Trouble("The server is not in your home network or VPN");
        Trusted.Encrypt();
        var u = new Uri("https://" + at + path);
        Calendar.Trust(u.AbsoluteUri, c.Cert);
        var q = Calendar.Request(u);
        q.Method = method; q.Timeout = q.ReadWriteTimeout = seconds * 1000; q.Proxy = null;
        q.Headers["Authorization"] = "Bearer " + c.Key;
        return q;
    }

    static Trouble Explain(WebException e)
    {
        var r = e.Response as HttpWebResponse;
        if (r != null && r.StatusCode == HttpStatusCode.Unauthorized) return new Trouble("Your server does not know this PC any more. Connect it again: Settings > AI") { Refused = true };
        if (r != null) return new Trouble(string.Format(Lang.X("Your server did not take the question ({0})"), (int)r.StatusCode));
        if (e.Status == WebExceptionStatus.TrustFailure || e.Status == WebExceptionStatus.SecureChannelFailure) return new Trouble("Another device answers at the address of your server, or its certificate is a new one. Connect it again: Settings > AI") { Refused = true };
        return new Trouble("Your server does not answer. Is it on, and are you at home or in the VPN?") { Away = true };
    }

    // Finds the address that answers, all at once: at home and on the road it is another one. That one comes first in c.At then
    static Dictionary<string, object> Hello(Connection c, int seconds)
    {
        var places = c.At.ToList();
        var got = new Dictionary<string, object>[places.Count]; var wrong = new Trouble[places.Count];
        int left = places.Count, first = -1;
        using (var done = new ManualResetEvent(false))
        {
            for (int n = 0; n < places.Count; n++)
            {
                int i = n;
                new Thread(delegate()
                {
                    try
                    {
                        using (var r = Request(c, places[i], "GET", "/hello", seconds).GetResponse())
                        using (var t = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                        {
                            var o = Json.Obj(Json.Parse(Some(t, 4000)));
                            if (o != null && Json.Int(Json.Get(o, "v"), 0) == 1) { got[i] = o; Interlocked.CompareExchange(ref first, i, -1); }
                            else wrong[i] = new Trouble("Your server is another version. Update madomakase and the server");
                        }
                    }
                    catch (WebException e) { wrong[i] = Explain(e); if (e.Response != null) e.Response.Close(); }
                    catch (Trouble e) { wrong[i] = e; }
                    catch (Exception e) { wrong[i] = new Trouble(e.Message); }
                    if (Interlocked.Decrement(ref left) == 0 || first >= 0) try { done.Set(); } catch (ObjectDisposedException) { }
                }) { IsBackground = true }.Start();
            }
            done.WaitOne((seconds + 4) * 1000);
        }
        if (first < 0) throw wrong.Where(w => w != null).OrderBy(w => w.Refused ? 0 : w.Away ? 1 : 2).FirstOrDefault() ?? new Trouble("Your server does not answer. Is it on, and are you at home or in the VPN?") { Away = true };
        c.At.Remove(places[first]); c.At.Insert(0, places[first]);
        return got[first];
    }

    static string Some(StreamReader t, int most) { var b = new char[most]; int n = t.ReadBlock(b, 0, most); return new string(b, 0, n); }

    static Connection Ready(int seconds)
    {
        var s = HelperSettings.Load();
        var c = Load(s);
        if (c == null) throw new Trouble("This PC is not connected to a server: Settings > AI") { Refused = true };
        c.Key = Calendar.Secret(Id);
        if (c.Key == null) throw new Trouble("The key for your server is missing on this PC. Connect it again: Settings > AI") { Refused = true };
        string before = c.At[0];
        var hello = Hello(c, seconds);
        string who = Who(hello);
        var rules = Told(hello);
        // the next question goes there at once, and the widget shows who answers there now
        if (c.At[0] != before || who != Ai.ServerWho(s).Id || Json.Write(rules) != Json.Write(Json.Get(Config(s), "rules") ?? new Dictionary<string, object>()))
            try { s = HelperSettings.Load(); var o = Config(s); if (o.Count > 0) { o["at"] = c.At.Cast<object>().ToList(); o["who"] = who; o["rules"] = rules; s[Ai.ServerKey] = o; HelperSettings.Save(s); } } catch (IOException) { }
        return c;
    }

    // for Settings > AI and Health: null, or what is wrong
    public static string Wrong() { try { Ready(5); return null; } catch (Trouble e) { return Lang.X(e.Message); } }

    // somebody is typing: the sandbox there starts
    public static void Wake()
    {
        try { var c = Ready(5); var q = Request(c, c.At[0], "POST", "/wake", 5); q.ContentLength = 0; using (q.GetResponse()) { } }
        catch (Trouble) { } catch (WebException) { }
    }

    public sealed class Question { public string Text = "", Model = "", Effort = ""; public bool Web; public List<string> Pictures = new List<string>(); }

    // Asks, and hands on what comes while it comes: add gets the next piece of the answer, making is called when a sandbox is made first.
    // Returns null when the answer is complete, else why it is not. Setting stop ends it here and there. Throws Trouble when it does not
    // come that far.
    public static string Ask(Question what, WaitHandle stop, Action making, Action<string> add)
    {
        var c = Ready(5);
        if (stop.WaitOne(0)) return "";
        var o = new Dictionary<string, object> { { "text", what.Text }, { "model", what.Model }, { "effort", what.Effort }, { "web", what.Web },
            { "pictures", what.Pictures.Select(p => (object)new Dictionary<string, object> { { "name", Path.GetFileName(p) }, { "data", Convert.ToBase64String(File.ReadAllBytes(p)) } }).ToList() } };
        byte[] body = new UTF8Encoding(false).GetBytes(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(o));
        // the server says something every two seconds
        var q = Request(c, c.At[0], "POST", "/ask", 25);
        q.ContentType = "application/json; charset=utf-8"; q.ContentLength = body.Length;
        q.ServicePoint.Expect100Continue = false;
        var watch = System.Threading.ThreadPool.RegisterWaitForSingleObject(stop, delegate { q.Abort(); }, null, Timeout.Infinite, true);
        try
        {
            using (var to = q.GetRequestStream()) to.Write(body, 0, body.Length);
            using (var r = q.GetResponse())
            using (var t = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                for (string line; (line = t.ReadLine()) != null; )
                {
                    var x = Json.Parse(line);
                    string more = Json.Get(x, "add") as string, end = Json.Get(x, "end") as string;
                    if (more != null) add(more);
                    if (Json.Get(x, "step") as string == "making" && making != null) making();
                    if (end != null) return end == "done" ? null : (Json.Get(x, "text") as string ?? "").Trim() == "" ? Lang.X("Your server gave no answer") : Json.Get(x, "text") as string;
                }
            return Lang.X("Your server broke off");
        }
        catch (WebException e) { if (stop.WaitOne(0)) return ""; var why = Explain(e); if (e.Response != null) e.Response.Close(); throw why; }
        catch (IOException) { if (stop.WaitOne(0)) return ""; return Lang.X("Your server broke off"); }
        finally { watch.Unregister(null); }
    }

    // ---------------------------------------------------------------- the files of the AI there (AiFiles.cs)
    // What the AI of this person sees: a folder that is theirs, where is "", and those they were given, by their names. path is in there, with "/"
    public sealed class Item { public string Name = ""; public bool Dir; public long Size; public DateTime At; }
    public sealed class Listing { public List<Item> Items = new List<Item>(); public bool All, Write; public List<KeyValuePair<string, bool>> Folders = new List<KeyValuePair<string, bool>>(); }
    // there is one with this name already
    public sealed class Taken : Exception { public Taken(string said) : base(said) { } }

    static string Way(string what, string where, string path, bool replace) { return what + "?in=" + Uri.EscapeDataString(where) + "&path=" + Uri.EscapeDataString(path) + (replace ? "&replace=1" : ""); }
    static Exception Refused(WebException e)
    {
        var r = e.Response as HttpWebResponse;
        if (r == null || r.StatusCode == HttpStatusCode.Unauthorized) return Explain(e);
        string why = "";
        try { using (var t = new StreamReader(r.GetResponseStream(), Encoding.UTF8)) why = Short(Json.Get(Json.Parse(Some(t, 4000)), "error"), 200); } catch (Exception x) { if (!(x is IOException) && !(x is ArgumentException) && !(x is InvalidOperationException) && !(x is WebException)) throw; }
        // one from before there was this says 404 and nothing else
        if (why == "") return new Trouble(r.StatusCode == HttpStatusCode.NotFound ? "Your server cannot show files yet. Update it" : string.Format(Lang.X("Your server did not take that ({0})"), (int)r.StatusCode));
        return r.StatusCode == HttpStatusCode.Conflict ? new Taken(why) : (Exception)new Trouble(why);
    }

    public static Listing List(string where, string path)
    {
        var c = Ready(5);
        try
        {
            using (var r = Request(c, c.At[0], "GET", Way("/files", where, path, false), 25).GetResponse())
            using (var t = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
            {
                var o = Json.Obj(Json.Parse(Some(t, 2000000))) ?? new Dictionary<string, object>();
                var l = new Listing { All = Json.Bool(Json.Get(o, "all"), true), Write = Json.Bool(Json.Get(o, "write"), false) };
                foreach (var f in Json.List(Json.Get(o, "folders"))) { string n = Json.Get(f, "in") as string ?? ""; if (n != "") l.Folders.Add(new KeyValuePair<string, bool>(n, Json.Bool(Json.Get(f, "write"), false))); }
                foreach (var f in Json.List(Json.Get(o, "items")))
                {
                    var i = new Item { Name = Json.Get(f, "name") as string ?? "", Dir = Json.Bool(Json.Get(f, "dir"), false), Size = (long)Json.Num(Json.Get(f, "size"), 0) };
                    if (i.Name == "" || i.Name.Any(x => x < ' ' || x == '/' || x == '\\')) continue;
                    double at = Json.Num(Json.Get(f, "at"), 0);
                    if (at > 0 && at < 4e12) i.At = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(at).ToLocalTime();
                    l.Items.Add(i);
                }
                l.Items = l.Items.OrderBy(i => i.Dir ? 0 : 1).ThenByDescending(i => i.At).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                return l;
            }
        }
        catch (WebException e) { throw Refused(e); }
    }

    // a name that Windows can have; the AI works in a Linux
    public static string LocalName(string name)
    {
        name = Regex.Replace(name.Substring(name.LastIndexOfAny(new[] { '/', '\\' }) + 1), "[<>:\"|?*\\x00-\\x1f]", "_").TrimEnd('.', ' ');
        if (name.Length > 150) name = name.Substring(0, 150 - Math.Min(20, Path.GetExtension(name).Length)).TrimEnd('.', ' ') + (Path.GetExtension(name).Length <= 20 ? Path.GetExtension(name) : "");
        return name == "" || Regex.IsMatch(name, @"\A(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|\z)", RegexOptions.IgnoreCase) ? "_" + name : name;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr like);
    // Windows then treats it as what a browser has loaded: it asks before a program starts, and Office opens it to read first
    static void FromOutside(string file)
    {
        using (var h = CreateFileW(file + ":Zone.Identifier", 0x40000000, 0, IntPtr.Zero, 2, 0, IntPtr.Zero))
            if (!h.IsInvalid) using (var f = new FileStream(h, FileAccess.Write)) { var b = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n"); f.Write(b, 0, b.Length); }
    }

    // Into this folder, under a name that is free there; returns where it is. progress: percent
    public static string Get(string where, string path, string folder, Action<int> progress, WaitHandle stop)
    {
        var c = Ready(5);
        // what is left of one that was broken off with the program
        try { foreach (string old in Directory.GetFiles(folder, ".mado-*.part")) if (Regex.IsMatch(Path.GetFileName(old), @"\A\.mado-[0-9a-f]{32}\.part\z") && File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) File.Delete(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        string part = Path.Combine(folder, ".mado-" + Guid.NewGuid().ToString("N") + ".part");
        var q = Request(c, c.At[0], "GET", Way("/file", where, path, false), 30);
        var watch = System.Threading.ThreadPool.RegisterWaitForSingleObject(stop, delegate { q.Abort(); }, null, Timeout.Infinite, true);
        try
        {
            using (var r = q.GetResponse())
            using (var from = r.GetResponseStream())
            using (var to = new FileStream(part, FileMode.CreateNew, FileAccess.Write))
                if (Copy(from, to, r.ContentLength, progress) != r.ContentLength) throw new Trouble("Your server broke off");
            FromOutside(part);
            string name = LocalName(path), bare = Path.GetFileNameWithoutExtension(name), end = Path.GetExtension(name);
            for (int i = 1; ; i++)
            {
                string at = Path.Combine(folder, i == 1 ? name : bare + " (" + i + ")" + end);
                if (File.Exists(at) || Directory.Exists(at)) continue;
                try { File.Move(part, at); return at; } catch (IOException) { if (i > 999 || !File.Exists(at)) throw; }
            }
        }
        catch (WebException e) { if (stop.WaitOne(0)) return null; throw Refused(e); }
        catch (IOException) { if (stop.WaitOne(0)) return null; throw; }
        finally { watch.Unregister(null); try { File.Delete(part); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    // One file into a folder there. Taken: replace says that it may take the place of the one with its name. False: stopped
    public static bool Put(string where, string path, string file, bool replace, Action<int> progress, WaitHandle stop)
    {
        var c = Ready(5);
        using (var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            long size = from.Length;
            var q = Request(c, c.At[0], "PUT", Way("/file", where, path, replace), 30);
            q.Timeout = 300000;                                                         // a large one is copied there once more
            q.AllowWriteStreamBuffering = false; q.ContentLength = size; q.ContentType = "application/octet-stream";
            // it says no before all of it is on the way
            q.ServicePoint.Expect100Continue = size > 0;
            var watch = System.Threading.ThreadPool.RegisterWaitForSingleObject(stop, delegate { q.Abort(); }, null, Timeout.Infinite, true);
            try
            {
                if (size > 0)
                {
                    var to = q.GetRequestStream();
                    // it has said no already, so nothing more is taken: what it said comes with the answer
                    try { if (Copy(from, to, size, progress) != size) { q.Abort(); throw new Trouble("The file has changed meanwhile"); } } catch (NotSupportedException) { }
                    to.Close();
                }
                using (q.GetResponse()) return true;
            }
            catch (WebException e) { if (stop.WaitOne(0)) return false; throw Refused(e); }
            catch (IOException) { if (stop.WaitOne(0)) return false; throw new Trouble("Your server broke off"); }
            finally { watch.Unregister(null); }
        }
    }
    static long Copy(Stream from, Stream to, long size, Action<int> progress)
    {
        var b = new byte[81920]; long done = 0; int said = -1;
        for (int n; done < size && (n = from.Read(b, 0, (int)Math.Min(b.Length, size - done))) > 0; )
        {
            to.Write(b, 0, n); done += n;
            int now = (int)(done * 100 / size);
            if (now != said) { said = now; if (progress != null) progress(now); }
        }
        return done;
    }
}
