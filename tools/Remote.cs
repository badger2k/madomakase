// Remote: what the bar's Remote widget (MadoRemote.qml) does: other PCs by AnyDesk, TeamViewer, RustDesk, Remote Desktop (RDP), Moonlight and SSH.
//
//   MadomakaseHelper.exe --remote state                      remote.json next to settings.json: what is installed, and the entries
//   MadomakaseHelper.exe --remote connect <kind> <id> [more]   kind: anydesk, teamviewer, rustdesk, rdp, moonlight, ssh. more: files instead
//                                                         (SSH: sftp); for Moonlight its own window opens, with the PC's games
//   MadomakaseHelper.exe --remote save <kind> <id> <name>    into the address book (or another name for an entry in it)
//   MadomakaseHelper.exe --remote star <kind> <id>           favorite on / off; remove <kind> <id>: out of the address book
//   MadomakaseHelper.exe --remote import                     entries from a CSV file
//   MadomakaseHelper.exe --remote app <kind>                 the program itself
//   MadomakaseHelper.exe --remote popup                      opens or closes the widget's popup, for a shortcut (Ctrl+Shift+F18, see Launcher.cs)
//
// Read, never written: AnyDesk's favorites and recent sessions (user.conf), Windows' list of RDP connections (registry) and
// .rdp files in Documents and on the desktop, the PCs Moonlight knows (registry), TeamViewer's log of connections, RustDesk's PCs and favorites, the hosts in
// ~\.ssh\config and PuTTY's saved sessions. The address book of an AnyDesk account is
// on AnyDesk's servers and not open to other programs; the widget's own is remote-book.json. No passwords anywhere.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Remote
{
    sealed class Entry
    {
        public string Kind = "", Id = "", Alias = "", Name = "";
        public bool Star, Fixed, Book, Recent;
        public bool Same(string kind, string id) { return Kind == kind && string.Equals(Id, id, StringComparison.OrdinalIgnoreCase); }
    }

    static readonly string[] Kinds = { "anydesk", "teamviewer", "rustdesk", "rdp", "moonlight", "ssh" };
    const string RdpKey = @"Software\Microsoft\Terminal Server Client";
    const string PuttyKey = @"Software\SimonTatham\PuTTY\Sessions";
    const string MoonlightKey = @"Software\Moonlight Game Streaming Project\Moonlight\hosts";

    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    static string StateFile { get { return Path.Combine(Folder, "remote.json"); } }
    static string BookFile { get { return Path.Combine(Folder, "remote-book.json"); } }

    public static int Command(string[] a)
    {
        if (a.Length == 0) return 2;
        if (a[0] == "state") { State(); return 0; }
        if (a[0] == "popup") return Popup();
        if (a[0] == "import") return Import();
        string kind = a.Length > 1 ? a[1] : "";
        if (!Kinds.Contains(kind)) return 2;
        if (a[0] == "app") return Run(kind, "");
        string id = a.Length > 2 ? Clean(kind, a[2]) : null;
        if (id == null) { LayoutToast.Tell("Not an address", "A computer name, an IP address or an AnyDesk ID"); return 2; }
        switch (a[0])
        {
            case "connect": return Connect(kind, id, a.Length > 3 && a[3] == "more");
            case "save": return a.Length < 4 ? 2 : Change(b => Find(b, kind, id).Name = string.Join(" ", a.Skip(3)).Trim());
            case "star": return Change(b => { var e = Find(b, kind, id); e.Star = !e.Star; });
            case "remove": return Change(b => b.RemoveAll(e => e.Same(kind, id)));
        }
        return 2;
    }

    const string Putty = "putty:";                                        // the ID of a PuTTY session is this and its name

    // What goes onto a command line, never an option of the program: a name, an IP address (with a port), an AnyDesk ID or
    // alias, a TeamViewer or RustDesk ID (for another RustDesk server: ID@server), user@host, or one of the .rdp files and PuTTY sessions that are listed. null for anything else.
    static string Clean(string kind, string s)
    {
        s = (s ?? "").Trim();
        if (kind == "rdp" && s.EndsWith(".rdp", StringComparison.OrdinalIgnoreCase) && s.Contains("\\")) return RdpFiles().FirstOrDefault(f => string.Equals(f, s, StringComparison.OrdinalIgnoreCase));
        if (kind == "ssh" && s.StartsWith(Putty, StringComparison.Ordinal)) return PuttySessions().Contains(s.Substring(Putty.Length)) ? s : null;
        if (kind == "teamviewer") return Regex.IsMatch(s = s.Replace(" ", ""), @"^[0-9]{6,12}\z") ? s : null;
        if (kind == "rustdesk")
        {
            if (Regex.IsMatch(s, @"^[0-9][0-9 ]*$")) s = s.Replace(" ", "");
            return Regex.IsMatch(s, @"^[A-Za-z0-9_][A-Za-z0-9_.\-]{0,79}(:[0-9]{1,5})?(@[A-Za-z0-9][A-Za-z0-9.\-]{0,79}(:[0-9]{1,5})?)?\z") ? s : null;
        }
        if (kind == "ssh") return Regex.IsMatch(s, @"^([A-Za-z0-9_][A-Za-z0-9_.\-]{0,60}@)?[A-Za-z0-9_][A-Za-z0-9_.\-]{0,120}(:[0-9]{1,5})?\z") ? s : null;
        if (kind == "anydesk" && Regex.IsMatch(s, @"^[0-9][0-9 ]*$")) s = s.Replace(" ", "");
        return Regex.IsMatch(s, kind == "anydesk" ? @"^[A-Za-z0-9_][A-Za-z0-9_.\-]{0,79}(@[A-Za-z0-9_.\-]{1,60})?\z" : @"^[A-Za-z0-9_][A-Za-z0-9_.\-]{0,120}(:[0-9]{1,5})?\z") ? s : null;
    }

    // ---------------------------------------------------------------- the programs
    static string Program(string kind)
    {
        if (kind == "rdp") return new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "mstsc.exe") }.FirstOrDefault(File.Exists);
        if (kind == "ssh") return new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "OpenSSH", "ssh.exe") }.FirstOrDefault(File.Exists) ?? Program("putty");
        string file = kind == "anydesk" ? @"AnyDesk\AnyDesk.exe" : kind == "teamviewer" ? @"TeamViewer\TeamViewer.exe" : kind == "rustdesk" ? @"RustDesk\rustdesk.exe" : kind == "putty" ? @"PuTTY\putty.exe" : @"Moonlight Game Streaming\Moonlight.exe";
        return new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }.Select(f => Path.Combine(Environment.GetFolderPath(f), file)).FirstOrDefault(File.Exists);
    }

    static string Title(string kind) { return kind == "anydesk" ? "AnyDesk" : kind == "rdp" ? "Remote Desktop" : kind == "teamviewer" ? "TeamViewer" : kind == "rustdesk" ? "RustDesk" : kind == "ssh" ? "SSH" : kind == "putty" ? "PuTTY" : "Moonlight"; }

    static int Run(string kind, string arguments)
    {
        string exe = Program(kind);
        if (exe == null) { LayoutToast.Tell(Title(kind) + " is not installed", kind == "moonlight" ? "moonlight-stream.org" : kind == "anydesk" ? "anydesk.com" : kind == "teamviewer" ? "teamviewer.com" : kind == "rustdesk" ? "rustdesk.com" : ""); return 1; }
        try { using (Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) })) return 0; }
        catch (Exception e) { LayoutToast.Tell(Title(kind) + " did not start", e.Message); return 1; }
    }

    static int Connect(string kind, string id, bool more)
    {
        if (kind == "anydesk") return Run(kind, id + (more ? " --file-transfer" : ""));
        if (kind == "rdp") return Run(kind, id.Contains("\\") ? "\"" + id + "\"" : "/v:" + id);
        if (kind == "teamviewer") return Run(kind, "--id " + id + (more ? " --mode fileTransfer" : ""));
        if (kind == "rustdesk") return Run(kind, (more ? "--file-transfer " : "--connect ") + id);
        if (kind == "ssh") return id.StartsWith(Putty, StringComparison.Ordinal) ? Run("putty", "-load " + LocalSend.Quote(id.Substring(Putty.Length))) : Ssh(id, more);
        if (more) return Run(kind, "");
        // a PC that Moonlight does not know yet has to be paired first: it shows the PIN for that
        string app = MoonlightApp(id);
        return Run(kind, app == null ? "pair " + id : "stream " + id + " " + LocalSend.Quote(app));
    }

    static int Popup()
    {
        bool there = false;
        try
        {
            var l = Json.ReadFile(HelperSettings.LayoutFile);
            there = new[] { "left", "center", "right" }.Any(s => Json.List(Json.Get(l, s)).Contains("remote")) && !Json.List(Json.Get(l, "hidden")).Contains("remote");
        }
        catch { }
        if (!there) { LayoutToast.Tell("The Remote widget is off", "On: Settings > Bar"); return 1; }
        WinKeyMask.Press(0x11, 0x10, 0x81);
        return 0;
    }

    // ---------------------------------------------------------------- SSH
    // in a window of Windows Terminal, or without it one of its own. Names from ~\.ssh\config go to ssh as they are.
    static int Ssh(string id, bool files)
    {
        string exe = Program("ssh");
        if (exe == null || Path.GetFileName(exe) != "ssh.exe") { LayoutToast.Tell("SSH is not installed", "Windows Settings > System > Optional features: OpenSSH Client"); return 1; }
        if (files) exe = Path.Combine(Path.GetDirectoryName(exe), "sftp.exe");
        int colon = id.LastIndexOf(':');
        var arguments = colon > 0 ? new[] { files ? "-P" : "-p", id.Substring(colon + 1), id.Substring(0, colon) } : new[] { id };
        try { Terminals.OpenSsh(id, exe, arguments); return 0; }
        catch
        {
            try { using (Process.Start(new ProcessStartInfo(exe, string.Join(" ", arguments)) { UseShellExecute = true })) return 0; }
            catch (Exception e) { LayoutToast.Tell("SSH did not start", e.Message); return 1; }
        }
    }

    // the Host names in ~\.ssh\config and the files it includes, without patterns; HostName, User and Port for the second line
    static List<Entry> SshHosts()
    {
        var result = new List<Entry>();
        string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
        try { SshFile(Path.Combine(home, "config"), home, result, 0); } catch { }
        return result;
    }

    static void SshFile(string file, string home, List<Entry> result, int depth)
    {
        if (depth > 4 || !File.Exists(file)) return;
        var now = new List<Entry>();                                      // the hosts the lines are about
        string host = "", user = "", port = "";
        Action end = delegate
        {
            foreach (var e in now) e.Alias = (user != "" ? user + "@" : "") + (host != "" ? host : e.Id) + (port != "" ? ":" + port : "");
            now.Clear(); host = user = port = "";
        };
        foreach (string line in File.ReadAllLines(file))
        {
            var m = Regex.Match(line, @"^\s*(\w+)(?:\s*=\s*|\s+)(.+?)\s*$");
            if (!m.Success) continue;
            string value = m.Groups[2].Value.Trim('"');
            switch (m.Groups[1].Value.ToLowerInvariant())
            {
                case "host":
                    end();
                    foreach (string name in value.Split(new[] { ' ', '\t', '"' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (name.IndexOfAny(new[] { '*', '?', '!' }) >= 0 || Clean("ssh", name) == null || result.Any(e => e.Same("ssh", name))) continue;
                        var e2 = new Entry { Kind = "ssh", Id = name, Name = name };
                        now.Add(e2); result.Add(e2);
                    }
                    break;
                case "match": end(); break;
                case "hostname": if (host == "") host = value; break;
                case "user": if (user == "") user = value; break;
                case "port": if (port == "") port = value; break;
                case "include":
                    foreach (string p in value.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string full = p.StartsWith("~") ? Path.Combine(Path.GetDirectoryName(home), p.TrimStart('~').TrimStart('/', '\\')) : Path.Combine(home, p);
                        full = full.Replace('/', '\\');
                        string dir = Path.GetDirectoryName(full);
                        if (Directory.Exists(dir)) foreach (string f in Directory.GetFiles(dir, Path.GetFileName(full))) SshFile(f, home, result, depth + 1);
                    }
                    break;
            }
        }
        end();
    }

    // names are kept with %20 and the like
    static List<string> PuttySessions()
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(PuttyKey))
                if (k != null && Program("putty") != null) return k.GetSubKeyNames().Select(n => Uri.UnescapeDataString(n)).Where(n => n != "Default Settings").ToList();
        }
        catch { }
        return new List<string>();
    }

    static List<Entry> PuttyEntries()
    {
        var result = new List<Entry>();
        foreach (string name in PuttySessions())
        {
            string host = "";
            try { using (var s = Registry.CurrentUser.OpenSubKey(PuttyKey + "\\" + Uri.EscapeDataString(name))) if (s != null) host = s.GetValue("HostName") as string ?? ""; } catch { }
            result.Add(new Entry { Kind = "ssh", Id = Putty + name, Name = name, Alias = (host == "" ? "" : host + "   ") + "PuTTY" });
        }
        return result;
    }

    // ---------------------------------------------------------------- TeamViewer
    // Connections.txt: a line per session, the newest last: ID, start, end, user, kind, number, tabs between them
    static List<Entry> TeamViewerRecent()
    {
        var result = new List<Entry>();
        try
        {
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TeamViewer", "Connections.txt");
            if (Program("teamviewer") == null || !File.Exists(file)) return result;
            string text;
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(s, Encoding.Default, true)) text = r.ReadToEnd();
            foreach (string line in text.Split('\n').Reverse())
            {
                string id = Clean("teamviewer", line.Split('\t')[0]);
                if (id == null || result.Any(e => e.Id == id)) continue;
                result.Add(new Entry { Kind = "teamviewer", Id = id, Recent = true });
                if (result.Count == 30) break;
            }
        }
        catch { }
        return result;
    }

    // ---------------------------------------------------------------- RustDesk
    // peers\<ID>.toml: a file per PC, changed when it was last used; favorites are a list of IDs in RustDesk_local.toml. The files of the
    // PCs can hold a saved password (encrypted): only the lines with the names are looked at. An ID with a character that no file name
    // may have is "base64_" and its code.
    static List<Entry> RustDesk()
    {
        var result = new List<Entry>();
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RustDesk", "config");
            var peers = new DirectoryInfo(Path.Combine(dir, "peers"));
            if (Program("rustdesk") == null) return result;
            var stars = new List<string>();
            string local = Path.Combine(dir, "RustDesk_local.toml");
            if (File.Exists(local))
            {
                var list = Regex.Match(File.ReadAllText(local), @"(?ms)^fav\s*=\s*\[(.*?)\]");
                stars = Regex.Matches(list.Groups[1].Value, "'([^']*)'|\"([^\"]*)\"").Cast<Match>().Select(m => m.Groups[1].Value + m.Groups[2].Value).ToList();
            }
            if (peers.Exists) foreach (var f in peers.GetFiles("*.toml").OrderByDescending(f => f.LastWriteTimeUtc).Take(60))
            {
                string id = Path.GetFileNameWithoutExtension(f.Name);
                if (id.StartsWith("base64_", StringComparison.Ordinal)) try { id = Encoding.UTF8.GetString(Convert.FromBase64String(id.Substring(7))); } catch (FormatException) { continue; }
                if ((id = Clean("rustdesk", id)) == null || result.Any(e => e.Same("rustdesk", id))) continue;
                string host = "", user = "", alias = "", part = "";
                foreach (string line in File.ReadLines(f.FullName))
                {
                    var m = Regex.Match(line, @"^\s*\[([^\]]+)\]\s*$");
                    if (m.Success) { part = m.Groups[1].Value; continue; }
                    m = Regex.Match(line, "^\\s*(hostname|username|alias)\\s*=\\s*(?:'([^']*)'|\"([^\"\\\\]*)\")\\s*$");
                    if (!m.Success) continue;
                    string value = (m.Groups[2].Value + m.Groups[3].Value).Trim();
                    if (part == "info") { if (m.Groups[1].Value == "hostname") host = value; else if (m.Groups[1].Value == "username") user = value; }
                    else if (part == "options" && m.Groups[1].Value == "alias") alias = value;
                }
                result.Add(new Entry { Kind = "rustdesk", Id = id, Name = alias != "" ? alias : host, Alias = user != "" && host != "" ? user + "@" + host : host, Recent = true });
            }
            foreach (string s in stars)
            {
                string id = Clean("rustdesk", s);
                if (id == null) continue;
                var e = result.FirstOrDefault(x => x.Same("rustdesk", id));
                if (e == null) result.Add(e = new Entry { Kind = "rustdesk", Id = id });
                e.Star = e.Fixed = true;
            }
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
        return result;
    }

    // ---------------------------------------------------------------- AnyDesk
    // user.conf: ad.roster.items (recent) and ad.roster.favorites, entries "id,alias or id,name,picture" with ; between them
    static List<Entry> Roster(string key)
    {
        var result = new List<Entry>();
        try
        {
            string text;
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AnyDesk", "user.conf");
            if (Program("anydesk") == null || !File.Exists(file)) return result;
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(s, Encoding.UTF8)) text = r.ReadToEnd();
            string line = text.Split('\n').FirstOrDefault(l => l.StartsWith(key + "=", StringComparison.Ordinal));
            if (line == null) return result;
            foreach (string item in line.Substring(key.Length + 1).Trim().Split(';'))
            {
                var f = item.Split(',');
                string id = Clean("anydesk", f[0]);
                if (id == null || result.Any(e => e.Id == id)) continue;
                result.Add(new Entry { Kind = "anydesk", Id = id, Alias = f.Length > 1 && f[1] != f[0] ? f[1].Trim() : "", Name = f.Length > 3 ? string.Join(",", f.Skip(2).Take(f.Length - 3)).Trim() : f.Length > 2 ? f[2].Trim() : "" });
            }
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
        return result;
    }

    // ---------------------------------------------------------------- Remote Desktop
    // Default: MRU0 (the last one), MRU1 ...; Servers: every PC connected to, with the user name used there
    static List<Entry> RdpRecent()
    {
        var result = new List<Entry>();
        Action<string> add = s => { string id = Clean("rdp", s); if (id != null && !result.Any(e => e.Same("rdp", id))) result.Add(new Entry { Kind = "rdp", Id = id, Recent = true }); };
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RdpKey + @"\Default"))
                if (k != null) foreach (string v in k.GetValueNames().Where(n => Regex.IsMatch(n, @"^MRU\d+$")).OrderBy(n => int.Parse(n.Substring(3)))) add(k.GetValue(v) as string);
            using (var k = Registry.CurrentUser.OpenSubKey(RdpKey + @"\Servers"))
                if (k != null) foreach (string name in k.GetSubKeyNames())
                {
                    if (!result.Any(e => e.Id.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))) add(name);      // listed with its port
                    using (var s = k.OpenSubKey(name))
                    {
                        string user = s == null ? null : s.GetValue("UsernameHint") as string;
                        foreach (var e in result.Where(x => x.Same("rdp", name) || x.Id.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))) e.Alias = user ?? "";
                    }
                }
        }
        catch { }
        return result;
    }

    // Default.rdp is Remote Desktop's own, hidden
    static List<string> RdpFiles()
    {
        var result = new List<string>();
        foreach (var f in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.DesktopDirectory })
            try { result.AddRange(new DirectoryInfo(Environment.GetFolderPath(f)).GetFiles("*.rdp").Where(x => (x.Attributes & FileAttributes.Hidden) == 0).Select(x => x.FullName)); } catch { }
        return result;
    }

    // ---------------------------------------------------------------- Moonlight
    static T Moonlights<T>(T none, Func<RegistryKey, T, T> each)
    {
        try
        {
            using (var hosts = Registry.CurrentUser.OpenSubKey(MoonlightKey))
                if (hosts != null) foreach (string n in hosts.GetSubKeyNames()) using (var h = hosts.OpenSubKey(n)) if (h != null) none = each(h, none);
        }
        catch { }
        return none;
    }

    static List<Entry> MoonlightHosts()
    {
        return Moonlights(new List<Entry>(), (h, list) =>
        {
            string id = Clean("moonlight", h.GetValue("uuid") as string);
            string address = new[] { "manualaddress", "localaddress", "remoteaddress" }.Select(k => h.GetValue(k) as string).FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "";
            if (id != null) list.Add(new Entry { Kind = "moonlight", Id = id, Name = h.GetValue("hostname") as string ?? "", Alias = address, Recent = true });
            return list;
        });
    }

    // what to stream: the desktop where there is one, else the first app; null: Moonlight does not know this PC
    static string MoonlightApp(string id)
    {
        return Moonlights<string>(null, (h, found) =>
        {
            bool this_ = new[] { "uuid", "hostname", "manualaddress", "localaddress", "remoteaddress" }.Any(k => string.Equals(h.GetValue(k) as string, id, StringComparison.OrdinalIgnoreCase));
            if (!this_) return found;
            var apps = new List<string>();
            using (var list = h.OpenSubKey("apps"))
                if (list != null) foreach (string n in list.GetSubKeyNames().OrderBy(x => x.Length).ThenBy(x => x)) using (var a = list.OpenSubKey(n)) { string name = a.GetValue("name") as string; if (!string.IsNullOrEmpty(name)) apps.Add(name); }
            return apps.FirstOrDefault(x => x.Equals("Desktop", StringComparison.OrdinalIgnoreCase)) ?? apps.FirstOrDefault() ?? "Desktop";
        });
    }

    // ---------------------------------------------------------------- the address book
    static List<Entry> Book()
    {
        if (!File.Exists(BookFile)) return new List<Entry>();
        return Json.List(Json.Get(Json.ReadFile(BookFile), "entries"))
            .Select(o => new Entry { Kind = Json.Get(o, "kind") as string ?? "", Id = Json.Get(o, "id") as string ?? "", Name = Json.Get(o, "name") as string ?? "", Star = Json.Bool(Json.Get(o, "star"), false), Book = true })
            .Where(e => Kinds.Contains(e.Kind) && e.Id != "").ToList();
    }

    static Entry Find(List<Entry> book, string kind, string id)
    {
        var e = book.FirstOrDefault(x => x.Same(kind, id));
        if (e != null) return e;
        var known = Known().FirstOrDefault(x => x.Same(kind, id));
        e = new Entry { Kind = kind, Id = id, Name = known == null ? "" : known.Name, Book = true };
        book.Add(e);
        return e;
    }

    // one at a time: each click is a process of its own. A book that cannot be read is left alone, not written anew.
    static int Change(Action<List<Entry>> what)
    {
        using (var one = new Mutex(false, @"Local\MadomakaseHelper.Remote"))
        {
            bool mine = false;
            try
            {
                try { mine = one.WaitOne(5000); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) return 1;
                var book = Book();
                what(book);
                Json.WriteFile(BookFile, new Dictionary<string, object> { { "entries", book.Select(e => (object)new Dictionary<string, object> { { "kind", e.Kind }, { "id", e.Id }, { "name", e.Name }, { "star", e.Star } }).ToList() } });
            }
            catch (Exception e) { LayoutToast.Tell("Address book: not saved", e.Message); return 1; }
            finally { if (mine) one.ReleaseMutex(); }
        }
        State();
        return 0;
    }

    // what the programs know themselves, the last used first
    static List<Entry> Known()
    {
        var result = Roster("ad.roster.favorites");
        foreach (var e in result) e.Star = e.Fixed = true;
        var recent = Roster("ad.roster.items");
        foreach (var e in recent) e.Recent = true;
        result.AddRange(recent);
        result.AddRange(TeamViewerRecent());
        result.AddRange(RustDesk());
        result.AddRange(RdpRecent());
        result.AddRange(RdpFiles().Select(f => new Entry { Kind = "rdp", Id = f, Name = Path.GetFileNameWithoutExtension(f), Alias = Path.GetFileName(f) }));
        if (Program("moonlight") != null) result.AddRange(MoonlightHosts());
        result.AddRange(SshHosts());
        result.AddRange(PuttyEntries());
        return result;
    }

    static void State()
    {
        var all = new List<Entry>();
        Action<Entry> add = e =>
        {
            var have = all.FirstOrDefault(x => x.Same(e.Kind, e.Id));
            if (have == null) { all.Add(e); return; }
            if (have.Name == "") have.Name = e.Name;
            if (have.Alias == "") have.Alias = e.Alias;
            have.Star |= e.Star; have.Fixed |= e.Fixed; have.Recent |= e.Recent; have.Book |= e.Book;
        };
        try { Book().ForEach(add); } catch { }                            // first: its names count
        var known = Known();
        known.ForEach(add);
        Func<Entry, int> used = e => known.FindIndex(k => k.Recent && k.Same(e.Kind, e.Id));
        var sorted = all.OrderBy(e => e.Star ? 0 : e.Recent ? 1 : 2).ThenBy(e => e.Star ? 0 : used(e)).ThenBy(e => e.Name == "" ? e.Id : e.Name, StringComparer.CurrentCultureIgnoreCase);
        Json.WriteFile(StateFile, new Dictionary<string, object>
        {
            { "programs", Kinds.Where(k => Program(k) != null).Cast<object>().ToList() },
            { "entries", sorted.Select(e => (object)new Dictionary<string, object> { { "kind", e.Kind }, { "id", e.Id }, { "alias", e.Alias }, { "name", e.Name }, { "star", e.Star }, { "fixed", e.Fixed }, { "book", e.Book }, { "recent", e.Recent } }).ToList() },
        });
    }

    // ---------------------------------------------------------------- CSV
    static int Import()
    {
        string file = null;
        var t = new Thread(delegate()
        {
            using (var owner = new Form { TopMost = true, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, Opacity = 0, Size = new System.Drawing.Size(1, 1), StartPosition = FormStartPosition.Manual, Location = Cursor.Position })
            {
                owner.Show();
                owner.Activate();
                using (var d = new OpenFileDialog { Title = Lang.T("Addresses from a CSV file", "Adressen aus einer CSV-Datei"), Filter = "CSV (*.csv;*.txt)|*.csv;*.txt|All files|*.*" }) if (d.ShowDialog(owner) == DialogResult.OK) file = d.FileName;
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        return file == null ? 1 : ImportFile(file);
    }

    static int ImportFile(string file)
    {
        List<Entry> found;
        try { found = Parse(File.ReadAllText(file)); } catch (Exception e) { LayoutToast.Tell("Could not read the file", e.Message); return 1; }
        if (found.Count == 0) { LayoutToast.Tell("No addresses in that file", "A column with AnyDesk IDs or computers, one with names"); return 1; }
        int added = 0;
        int r = Change(book =>
        {
            foreach (var e in found)
            {
                var have = book.FirstOrDefault(x => x.Same(e.Kind, e.Id));
                if (have == null) { e.Book = true; book.Add(e); added++; } else if (e.Name != "") have.Name = e.Name;
            }
        });
        if (r == 0) LayoutToast.Tell("Address book", added + " added, " + (found.Count - added) + " were there already");
        return r;
    }

    // With a header its names say which column is which; without one the addresses are where AnyDesk IDs, name@ad, IP
    // addresses or names with a dot are. A type column says which program; without one IDs and name@ad are AnyDesk's.
    static List<Entry> Parse(string text)
    {
        var result = new List<Entry>();
        string first = text.Split('\n')[0];
        char sep = new[] { ';', '\t', ',' }.OrderByDescending(c => first.Count(x => x == c)).First();
        var rows = Rows(text, sep).Where(r => r.Any(c => c.Trim() != "")).ToList();
        if (rows.Count == 0) return result;
        Func<string, bool> anydesk = c => Regex.IsMatch(c.Trim(), @"^[0-9][0-9 ]{7,}$|^[\w.\-]+@[\w.\-]+$");
        Func<string, bool> address = c => anydesk(c) || Regex.IsMatch(c.Trim(), @"^[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)+(:[0-9]{1,5})?$");
        int id = -1, alias = -1, name = -1, type = -1;
        if (!rows[0].Any(address))
        {
            var head = rows[0].Select(c => c.Trim().ToLowerInvariant()).ToList();
            type = head.FindIndex(c => Regex.IsMatch(c, @"^(type|typ|art|protocol|protokoll|kind|program|programm)$"));
            id = head.FindIndex(c => Regex.IsMatch(c, @"\b(id|cid|address|adresse|anydesk|host|hostname|server|computer|ip)\b"));
            alias = head.FindIndex(c => c.Contains("alias"));
            name = head.FindIndex(c => Regex.IsMatch(c, @"name|label|bezeichnung|description|comment|kommentar") && !c.Contains("alias") && !c.Contains("host"));
            if (id < 0 && alias < 0) name = type = -1;                       // not a header that says anything
            else rows.RemoveAt(0);
        }
        foreach (var r in rows)
        {
            Func<int, string> at = i => i >= 0 && i < r.Count ? r[i].Trim() : "";
            string who = at(id) != "" ? at(id) : at(alias);
            if (who == "") who = r.FirstOrDefault(address) ?? "";
            string said = at(type).ToLowerInvariant();
            string kind = said.Contains("anydesk") ? "anydesk" : said.Contains("moonlight") ? "moonlight" : said.Contains("teamviewer") ? "teamviewer" : said.Contains("rustdesk") ? "rustdesk" : said.Contains("ssh") ? "ssh" : said.Contains("rdp") || said.Contains("remote") ? "rdp" : anydesk(who) ? "anydesk" : "rdp";
            string clean = who.Contains("\\") ? null : Clean(kind, who);
            if (clean == null || result.Any(e => e.Same(kind, clean))) continue;
            string label = name >= 0 ? at(name) : r.Where((c, i) => i != type).Select(c => c.Trim()).FirstOrDefault(c => c != "" && c != who.Trim() && !address(c)) ?? "";
            result.Add(new Entry { Kind = kind, Id = clean, Name = label });
        }
        return result;
    }
    static IEnumerable<List<string>> Rows(string text, char sep)
    {
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"') quoted = true;
            else if (c == sep) { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n') { row.Add(cell.ToString()); cell.Clear(); yield return row; row = new List<string>(); }
            else if (c != '\r') cell.Append(c);
        }
        row.Add(cell.ToString());
        yield return row;
    }
}