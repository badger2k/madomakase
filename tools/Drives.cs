// Drives: the folders that a Madomakase Server has for this PC, as drives in Explorer: "private-..." of its person, "ai-..." what their AI works with,
// "team". Which there are, the server says; one on Windows names those of everybody, so only those of this person count, and of them the open ones. Not finished: only there with MadoServer.On (Unfinished.cs).
// - Signed in with the password for calendar and tasks: the user name comes from it, as the server works it out as well.
// - Somewhere else, another PC may have the address of the server. So nothing is connected before the server has shown the certificate that came with the
//   code, and each connection has to be encrypted: that needs the password on both sides, and whoever does not have it gets and shows no file.
// - Windows does not keep the connections. The helper looks each minute, after signing in and when the network is another one: it connects what is
//   missing, and lets go what cannot be reached for some minutes, or Explorer would wait for it each time.
// - A letter stays with its folder once it has one. One that something else has, also a network drive that is not connected now, is never taken.
// settings.json "drives": { "off": true, "letters": { "private": "P" } }; drives.json: { "host", "error", "misses", "all": [ { "name", "letter", "why" } ] },
// what this has connected, and nothing else is ever let go. Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

public static class Drives
{
    public const string Key = "drives";
    public sealed class Drive { public string Name = "", Letter = "", Why = ""; public string Kind { get { return KindOf(Name); } } public bool On { get { return Why == ""; } } }
    // kind, what it is called, and the letter it likes best
    static readonly string[][] kinds = { new[] { "private", "Private folder", "P" }, new[] { "ai", "Folder of the AI", "K" }, new[] { "team", "Folder of the team", "T" } };
    public static string[] Kinds { get { return kinds.Select(k => k[0]).ToArray(); } }
    public static string Label(string kind) { return kinds.First(k => k[0] == kind)[1]; }
    static string KindOf(string share) { return share == "team" ? "team" : share.StartsWith("ai-", StringComparison.Ordinal) ? "ai" : "private"; }
    // those of the person that this PC is connected for
    internal static List<string> Mine(IEnumerable<string> all, string user) { return all.Where(x => ShareOk(x) && (x == "team" || x == "private-" + user || x == "ai-" + user)).OrderBy(x => Array.IndexOf(Kinds, KindOf(x))).ToList(); }
    internal static bool ShareOk(string share) { return Regex.IsMatch(share ?? "", @"\A((private|ai)-[a-z][a-z0-9]{0,19}|team)\z"); }

    // ---------------------------------------------------------------- settings, and how it is
    static string StateFile { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "drives.json"); } }
    static object State() { try { return File.Exists(StateFile) ? Json.ReadFile(StateFile) : null; } catch (Exception e) { if (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is InvalidOperationException) return null; throw; } }
    public static string Host { get { return Json.Get(State(), "host") as string ?? ""; } }
    public static string Error { get { return Json.Get(State(), "error") as string ?? ""; } }
    public static List<Drive> All { get { return Of(State()); } }
    static List<Drive> Of(object state)
    {
        return Json.List(Json.Get(state, "all")).Select(d => new Drive { Name = Json.Get(d, "name") as string ?? "", Letter = Json.Get(d, "letter") as string ?? "", Why = Json.Get(d, "why") as string ?? "" })
            .Where(d => ShareOk(d.Name) && LetterOk(d.Letter)).ToList();
    }
    static bool LetterOk(string l) { return Regex.IsMatch(l ?? "", @"\A[D-Z]\z"); }

    static bool Off(Dictionary<string, object> s) { return Json.Bool(Json.Get(Json.Get(s, Key), "off"), false); }
    // the server has made its certificate itself: that is one of ours
    static TaskSync.Connection Server(Dictionary<string, object> s) { var c = !MadoServer.On ? null : TaskSync.Load(s); return c == null || c.Cert == "" ? null : c; }
    public static bool Can { get { return Server(HelperSettings.Load()) != null; } }
    public static bool On { get { var s = HelperSettings.Load(); return Server(s) != null && !Off(s); } }
    public static void Switch(bool on) { Change(o => { if (on) o.Remove("off"); else o["off"] = true; }); Look(true); }

    static void Change(Action<Dictionary<string, object>> what)
    {
        var s = HelperSettings.Load();
        var o = Json.Obj(Json.Get(s, Key)) ?? new Dictionary<string, object>();
        what(o);
        if (o.Count == 0) s.Remove(Key); else s[Key] = o;
        HelperSettings.Save(s);
    }
    static string Letter(string kind) { string l = Json.Get(Json.Get(Json.Get(HelperSettings.Load(), Key), "letters"), kind) as string; return LetterOk(l) ? l : ""; }
    static void Keep(string kind, string letter) { Change(o => { var all = Json.Obj(Json.Get(o, "letters")) ?? new Dictionary<string, object>(); all[kind] = letter; o["letters"] = all; }); }

    // In use, or somebody's network drive that is only not connected now. Those of the other kinds as well
    static HashSet<string> Taken(string but)
    {
        var all = new HashSet<string>(DriveInfo.GetDrives().Select(d => d.Name.Substring(0, 1).ToUpperInvariant()));
        using (var k = Registry.CurrentUser.OpenSubKey("Network")) if (k != null) all.UnionWith(k.GetSubKeyNames().Select(n => n.ToUpperInvariant()));
        foreach (string k in Kinds.Where(k => k != but)) if (Letter(k) != "") all.Add(Letter(k));
        return all;
    }
    internal static string Pick(string kind, ICollection<string> taken) { return new[] { kinds.First(k => k[0] == kind)[2] }.Concat("PQRSTUVWXYZONMLKJIHGFED".Select(c => c + "")).FirstOrDefault(l => !taken.Contains(l)) ?? ""; }
    public static List<string> Free(string kind) { var t = Taken(kind); string has = Letter(kind); return "DEFGHIJKLMNOPQRSTUVWXYZ".Select(c => c + "").Where(l => l == has || !t.Contains(l)).ToList(); }
    // another letter for one of them
    public static void Move(string kind, string letter)
    {
        letter = (letter ?? "").TrimEnd(':').ToUpperInvariant();
        if (!LetterOk(letter)) throw new InvalidOperationException("A drive has a letter from D to Z");
        if (letter == Letter(kind)) return;
        if (Taken(kind).Contains(letter)) throw new InvalidOperationException(string.Format(Lang.X("Something else has the letter {0}"), letter + ":"));
        Locked(delegate
        {
            object was = State();
            foreach (var d in Of(was).Where(d => d.Kind == kind)) if (!Drop(Json.Get(was, "host") as string ?? "", d, false)) throw new InvalidOperationException("Files on this drive are still open. Close them first");
            Keep(kind, letter);
        });
        Look(true);
    }

    // ---------------------------------------------------------------- Windows
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] class NETRESOURCE { public int Scope, Type = 1, Display, Usage; public string Local, Remote, Comment, Provider; }
    [DllImport("mpr.dll", CharSet = CharSet.Unicode)] static extern int WNetAddConnection2W(NETRESOURCE r, string password, string user, int flags);
    [DllImport("mpr.dll", CharSet = CharSet.Unicode)] static extern int WNetCancelConnection2W(string name, int flags, bool force);
    [DllImport("mpr.dll", CharSet = CharSet.Unicode)] static extern int WNetGetConnectionW(string local, StringBuilder remote, ref int length);
    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)] static extern int NetShareEnum(string server, int level, out IntPtr all, int most, out int read, out int total, ref int next);
    [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr p);

    // 4: not kept by Windows, 0x8000: only encrypted
    static int Connect(string host, string share, string letter, string user, string secret) { return WNetAddConnection2W(new NETRESOURCE { Remote = @"\\" + host + @"\" + share, Local = letter == null ? null : letter + ":" }, secret, user, 4 | 0x8000); }
    static string Behind(string letter) { int n = 1024; var b = new StringBuilder(n); return WNetGetConnectionW(letter + ":", b, ref n) == 0 ? b.ToString() : ""; }
    // Windows as a server also connects a folder that is closed for this PC: only a look into it says so
    static bool Closed(string letter) { try { Directory.EnumerateFileSystemEntries(letter + ":\\").Any(); return false; } catch (UnauthorizedAccessException) { return true; } catch (IOException) { return false; } }
    static bool Ours(string host, Drive d) { return Behind(d.Letter).Equals(@"\\" + host + @"\" + d.Name, StringComparison.OrdinalIgnoreCase); }
    // false: a file there is still open. Only what is behind the letter as this has put it there
    static bool Drop(string host, Drive d, bool force)
    {
        if (host != "" && Ours(host, d)) { int e = WNetCancelConnection2W(d.Letter + ":", 0, force); if (e != 0 && e != 2250) return false; }
        Named(host, d.Name, null);
        return true;
    }
    static void Named(string host, string share, string label)
    {
        string at = @"Software\Microsoft\Windows\CurrentVersion\Explorer\MountPoints2\##" + host + "#" + share;
        try
        {
            if (label != null) using (var k = Registry.CurrentUser.CreateSubKey(at)) k.SetValue("_LabelFromReg", label);
            else Registry.CurrentUser.DeleteSubKeyTree(at, false);
        }
        catch (UnauthorizedAccessException) { } catch (IOException) { }
    }
    // null: it does not say
    static List<string> There(string host)
    {
        IntPtr all; int n, total, next = 0;
        if (NetShareEnum(@"\\" + host, 1, out all, -1, out n, out total, ref next) != 0) return null;
        try { return Enumerable.Range(0, n).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(all, i * 3 * IntPtr.Size))).ToList(); }
        finally { NetApiBufferFree(all); }
    }
    static bool Answers(string host) { try { using (var c = new TcpClient()) { var a = c.BeginConnect(host, 445, null, null); bool ok = a.AsyncWaitHandle.WaitOne(2500) && c.Connected; if (ok) c.EndConnect(a); return ok; } } catch (SocketException) { return false; } }

    internal static string User(string secret) { using (var sha = SHA256.Create()) return "mado-" + string.Concat(sha.ComputeHash(Encoding.ASCII.GetBytes(secret)).Take(4).Select(b => b.ToString("x2"))); }
    static string Said(int e)
    {
        if (e == 5 || e == 86 || e == 1326 || e == 1327 || e == 1331) return "The server does not let this PC in. Connect it again with a new code";
        if (e == 1219) return "This PC is connected to the server with another name already. Disconnect that drive first";
        if (e == 53 || e == 64 || e == 67 || e == 121 || e == 1231) return Away;
        return new System.ComponentModel.Win32Exception(e).Message;
    }
    const string Away = "The server cannot be reached";

    // ---------------------------------------------------------------- connecting
    static void Locked(Action what)
    {
        using (var m = new Mutex(false, "Local\\madomakase-drives"))
        {
            bool mine;
            try { mine = m.WaitOne(60000); } catch (AbandonedMutexException) { mine = true; }
            if (!mine) throw new InvalidOperationException("Try again in a moment");
            try { what(); } finally { m.ReleaseMutex(); }
        }
    }

    // Windows says for half a minute that it does not find a server which was away while files were open there, also when it is back
    static volatile bool soon;
    static DateTime asked = DateTime.MinValue;                                          // when the server last said which there are
    // now: somebody waits for it. Otherwise the server is asked for its folders every ten minutes only
    // away: the server is about to be forgotten
    public static void Look(bool now = false, bool away = false)
    {
        var s = HelperSettings.Load();
        var c = away || Off(s) ? null : Server(s);
        if (c == null && !File.Exists(StateFile)) return;
        Locked(delegate
        {
            object was = State();
            string before = Json.Get(was, "host") as string ?? "", host = c == null ? "" : new Uri(c.Url).Host;
            var had = Of(was);
            soon = false;
            // switched off, or another server
            if (host != before) had = had.Where(d => !Drop(before, d, false)).ToList();
            if (c == null)
            {
                if (had.Count > 0) { Write(before, "Files on this drive are still open. Close them first", 0, had); if (now) throw new InvalidOperationException("Files on this drive are still open. Close them first"); return; }
                try { File.Delete(StateFile); } catch (IOException) { }
                return;
            }
            if (host != before) { asked = DateTime.MinValue; if (had.Count > 0) return; }
            if (!Answers(host))
            {
                int misses = Json.Int(Json.Get(was, "misses"), 0) + 1;
                if (misses >= 3) foreach (var d in had) { Drop(host, d, true); d.Why = Away; }
                Write(host, Away, Math.Min(misses, 3), had);
                return;
            }
            bool whole = had.Count > 0 && had.All(d => d.On && Ours(host, d));
            if (whole && !now && DateTime.UtcNow - asked < TimeSpan.FromMinutes(10)) { if (Json.Int(Json.Get(was, "misses"), 0) != 0 || Json.Get(was, "error") as string != "") Write(host, "", 0, had); return; }
            // nothing of ours goes to somebody else who has this address now
            if (!Calendar.IsThere(c.Url, c.Cert)) { Write(host, "Another server answers at this address", 0, had); return; }
            string secret = Calendar.Secret(TaskSync.Id);
            if (string.IsNullOrEmpty(secret)) { Write(host, Said(5), 0, had); return; }
            string user = User(secret);
            int e = Connect(host, "IPC$", null, user, secret);
            var there = e == 0 ? There(host) : null;
            soon = e == 53;
            if (e != 0) { foreach (var d in had.Where(d => !Ours(host, d))) d.Why = Said(e); Write(host, Said(e), 0, had); return; }
            if (there == null) { WNetCancelConnection2W(@"\\" + host + @"\IPC$", 0, false); Write(host, Away, 0, had); return; }
            asked = DateTime.UtcNow;
            there = Mine(there, c.User);
            foreach (var d in had.Where(d => !there.Contains(d.Name)).ToList()) if (Drop(host, d, true)) had.Remove(d);
            var all = there.Select(name => had.FirstOrDefault(d => d.Name == name) ?? new Drive { Name = name }).ToList();
            foreach (var d in all.ToList())
            {
                string l = Letter(d.Kind);
                if (l == "") { l = Pick(d.Kind, Taken(d.Kind)); if (l == "") { d.Letter = "Z"; d.Why = "There is no letter left for this drive"; continue; } }
                d.Letter = l; d.Why = "";
                if (Ours(host, d)) { if (Closed(l) && Drop(host, d, true)) all.Remove(d); continue; }
                if (Taken(d.Kind).Contains(l)) { d.Why = string.Format(Lang.X("Something else has the letter {0}"), l + ":"); continue; }
                Named(host, d.Name, Lang.X(Label(d.Kind)));
                e = Connect(host, d.Name, l, user, secret);
                // allowed a moment ago: the connection that is there already hears of it a little later
                for (int i = 0; e == 67 && i < 3; i++) { Thread.Sleep(1000); e = Connect(host, d.Name, l, user, secret); }
                // not open for this PC: as if it was not there. A letter is only given away for one that is
                if (e == 5 || e == 0 && Closed(l)) { Drop(host, d, true); all.Remove(d); continue; }
                if (e != 0) d.Why = Said(e);
                if (Letter(d.Kind) == "") Keep(d.Kind, l);
            }
            WNetCancelConnection2W(@"\\" + host + @"\IPC$", 0, false);
            Write(host, "", 0, all);
        });
    }
    static void Write(string host, string error, int misses, List<Drive> all)
    {
        Json.WriteFile(StateFile, new Dictionary<string, object> { { "host", host }, { "error", error }, { "misses", misses }, { "all", all.Select(d => (object)new Dictionary<string, object> { { "name", d.Name }, { "letter", d.Letter }, { "why", d.Why } }).ToList() } });
    }

    // the helper: each minute, and soon after the network has changed
    static Timer clock;
    static int looking;
    public static void Start(Action<string> log)
    {
        clock = new Timer(delegate
        {
            if (Interlocked.Exchange(ref looking, 1) == 1) return;
            try { Look(); } catch (Exception e) { log("drives: " + e.Message); } finally { looking = 0; }
            if (soon) clock.Change(10000, 60000);
        }, null, 4000, 60000);
        NetworkChange.NetworkAddressChanged += delegate { clock.Change(3000, 60000); };
    }
}
