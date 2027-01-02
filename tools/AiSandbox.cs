// AiSandbox: the sandbox of the bar's AI widget (Settings > AI > The sandbox). The tool that answers does not run on this PC then but
// in a small virtual machine of its own, made with Docker Sandbox (sbx), which sees nothing of the PC but the folders it is given.
// Only for the widget: sandboxes for other work are the user's own, and are never touched.
//
// settings.json "ai_sandbox": { "on", "made", "net", "allow", "deny", "lan", "folder", "use", "more", "commands", "memory", "cpus" }
//   on       the user wants it.  made: it was ready once. Until then the widget answers without it; from then on never, unless "on" is
//            taken away or Docker Sandbox is no longer on this PC
//   folder   the one it works with, as /folder; without one "mado-sandbox" in the user's folder
//   use      "change": it reads and changes the files there; "copies": it saves files in "Corrected" inside it, as /corrected, the others
//            cannot be changed; "read": it can only read
//   more     further folders: [ { "path", "write" } ], as /more/<name>
//   net      "ai": only the service that answers; "only": that and the hosts in "allow", nothing else; "": what Docker Sandbox allows in
//            general (sbx policy); "all": everything
//   allow    hosts on top of that ("only" and "").  deny: hosts that stay denied ("" and "all").  lan: the home network stays out of reach
//   commands it may run commands, for Word, Excel and PDF files and in general
//   memory in GB, cpus: 0 leaves it to sbx
// Madomakase Server uses this file, too, for the questions of other PCs: with a sandbox for each of them (Rules.For) and no folder.
//
// - A sandbox gets its rights when it is made, so its name ends in a checksum of them: other rules, another sandbox. The ones
//   from before are removed then; nothing is kept in them.
// - sbx has no rule "only this address" for one sandbox: what is allowed for all counts there, too, and a deny beats an allow.
//   So each address that is allowed in general is denied for this one, and looked at again before each question.
// - Your GitHub sign-in in sbx is for all sandboxes. Ours gets a word that is none in its place.
// - Docker lets every sandbox open pages in the browser of this PC and ask for signatures with its SSH keys, and rules of sbx do not
//   reach that. So commands run behind a second lock, the one of Claude Code (bubblewrap): no network at all, no admin rights, writing
//   only in the folder for it. It refuses to start without that lock. Codex has one of its own.
// - A file that was deleted or moved on this PC cannot be written under that name again while the sandbox is awake. So it is stopped
//   after each answer that could write (AiLaunch.cs).
// - An idle sandbox stops by itself after about a minute (sbx does that) and is back in two to three seconds.
// - Never without it in secret: when something is missing, the question is not answered, and the popup says what to do.
// Shared by MadomakaseHelper (AiLaunch.cs) and MadomakaseSettings. LINUX: the same for a program there; folders are only those in /srv, /mnt
// and /media then. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

public static class AiSandbox
{
    public const string Key = "ai_sandbox", SignIn = "mado-signin";
    public static string Mark = "mado-answers-";                                             // how the names of ours begin
    public const string Work = "/home/agent/workspace", Reads = "/folder", Copies = "/corrected", Further = "/more/";       // in the sandbox: where the tool starts, the folder, the one for copies, the others
    public const string CopiesName = "Corrected", FolderName = "mado-sandbox";
    public static readonly string[] Nets = { "ai", "only", "", "all" }, Uses = { "change", "copies", "read" };
    static readonly string[] Lan = { "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "169.254.0.0/16", "100.64.0.0/10" /* Tailscale */ }, Lan6 = { "fc00::/7", "fe80::/10" };
    static bool Ours(string name) { return Regex.IsMatch(name, @"\A" + Mark + @"[a-z0-9-]{1,40}\z"); }

    public static string Standard { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), FolderName); } }

    // a further folder; Inside: its name in the sandbox
    public sealed class Place { public string Folder, Inside; public bool Write; }

    public sealed class Rules
    {
        public bool On, Made, NoLan = true, Commands;
        public string Net = "ai", Folder = Standard, Use = "change";                          // Folder "": none
        public string For = "";                                                               // whose it is, where there are several: "ab12-"
        public List<Place> More = new List<Place>();
        public List<string> Allow = new List<string>(), Deny = new List<string>();
        public int Memory = 2, Cpus = 2;

        // the folders it can write to, on this PC and in the sandbox
        public List<string> Writes { get { return (Use == "read" || Folder == "" ? new string[0] : new[] { Use == "copies" ? Path.Combine(Folder, CopiesName) : Folder }).Concat(More.Where(m => m.Write).Select(m => m.Folder)).ToList(); } }
        public List<string> WritesInside { get { return (Use == "read" || Folder == "" ? new string[0] : new[] { Use == "copies" ? Copies : Reads }).Concat(More.Where(m => m.Write).Select(m => m.Inside)).ToList(); } }
        // all it sees, in the sandbox
        public List<string> Sees { get { return (Folder == "" ? new string[0] : new[] { Reads }).Concat(More.Select(m => m.Inside)).Concat(WritesInside).Distinct().ToList(); } }

        public void Add(string folder, bool write)
        {
            string name = Regex.Replace(Path.GetFileName(folder.TrimEnd('\\')).ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-'), at = name = name == "" ? "folder" : name.Length > 30 ? name.Substring(0, 30) : name;
            for (int i = 2; More.Any(m => m.Inside == Further + at); i++) at = name + "-" + i;
            More.Add(new Place { Folder = folder.TrimEnd('\\'), Inside = Further + at, Write = write && WriteOk(folder) });
        }
    }

    // ---------------------------------------------------------------- settings
    public static Rules Load(Dictionary<string, object> s)
    {
        var o = Json.Obj(Json.Get(s, Key)) ?? new Dictionary<string, object>();
        string net = Json.Get(o, "net") as string, folder = Json.Get(o, "folder") as string ?? "", use = Json.Get(o, "use") as string;
        bool own = FolderFits(folder), on = Json.Bool(Json.Get(o, "on"), false);
        var r = new Rules
        {
            // without "made": from before 0.8.10, where it was used as soon as it was on
            On = on, Made = Json.Bool(Json.Get(o, "made"), on), NoLan = Json.Bool(Json.Get(o, "lan"), true), Commands = Json.Bool(Json.Get(o, "commands"), false),
            Net = Array.IndexOf(Nets, net) >= 0 ? net : "ai",                                  // something unknown: the one that allows the least
            // no folder, as it could be before 0.8.10: the standard one, which is empty
            Folder = own ? folder.TrimEnd('\\') : Standard, Use = !own ? "change" : Array.IndexOf(Uses, use) >= 0 ? use : "read",
            Allow = Json.List(Json.Get(o, "allow")).OfType<string>().Where(HostOk).ToList(), Deny = Json.List(Json.Get(o, "deny")).OfType<string>().Where(HostOk).ToList(),
            Memory = Math.Max(0, Math.Min(64, Json.Int(Json.Get(o, "memory"), 2))), Cpus = Math.Max(0, Math.Min(128, Json.Int(Json.Get(o, "cpus"), 2))),
        };
        if (r.Use != "read" && !WriteOk(r.Writes[0])) r.Use = "read";
        foreach (var m in Json.List(Json.Get(o, "more")))
        {
            string at = Json.Get(m, "path") as string ?? "";
            if (FolderFits(at) && Overlaps(r, at) == null) r.Add(at, Json.Bool(Json.Get(m, "write"), false));
        }
        return r;
    }

    // ---- what may be typed or chosen
#if LINUX
    // one that somebody made for it: none of the system, and none of a user
    public static bool FolderFits(string f) { return Regex.IsMatch(f ?? "", @"\A/(srv|mnt|media)(/[^/""<>|*?:\\\x00-\x1f]+)+\z") && !f.Split('/').Any(p => p == "." || p == ".."); }
#else
    // a folder on a drive, not a whole drive
    public static bool FolderFits(string f) { return Regex.IsMatch(f ?? "", @"\A[A-Za-z]:\\[^""<>|*?:]+\z"); }
#endif
    // a name with * in front, an address, a network; with a port where wanted
    public static bool HostOk(string h) { return Regex.IsMatch(h ?? "", @"\A(\*\*|(\*{1,2}\.)?[A-Za-z0-9]([A-Za-z0-9.-]{0,200}[A-Za-z0-9])?(/\d{1,2})?(:\d{1,5})?)\z"); }

    // every address there is: no list of some
    public static bool Everything(string h) { return Regex.IsMatch(h ?? "", @"\A(\*+|.*/0)(:\d+)?\z"); }
    // "a.com, b.com" -> the ones that are hosts; wrong: the first one that is not
    public static List<string> Hosts(string text, out string wrong)
    {
        var all = Regex.Split(text ?? "", @"[\s,;]+").Where(h => h != "").Distinct().ToList();
        wrong = all.FirstOrDefault(h => !HostOk(h));
        return all.Where(HostOk).ToList();
    }

    // the folder it has already that is in this one, or has it in itself: the stricter of the two would count for nothing. null: none
    public static string Overlaps(Rules r, string folder)
    {
        string mine;
        try { mine = Whole(Path.GetFullPath(folder)); } catch { return folder; }
        return new[] { r.Folder }.Concat(r.More.Select(m => m.Folder)).FirstOrDefault(f => mine.StartsWith(Whole(f), StringComparison.OrdinalIgnoreCase) || Whole(f).StartsWith(mine, StringComparison.OrdinalIgnoreCase));
    }

    // "C:\a" and "C:\ab" are two
    static string Whole(string folder) { return folder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar; }

    // Not where programs, their settings or scripts are that start by themselves: what the AI read could make it write something there
    // that runs outside of the sandbox later. Neither one of these, nor a folder in one, nor one that holds one.
#if LINUX
    public static bool WriteOk(string folder) { return FolderFits(folder); }
#else
    public static bool WriteOk(string folder)
    {
        Func<Environment.SpecialFolder, string> at = f => Environment.GetFolderPath(f);
        string docs = at(Environment.SpecialFolder.MyDocuments), home = at(Environment.SpecialFolder.UserProfile), mine;
        try { mine = Path.GetFullPath(folder).TrimEnd('\\') + "\\"; } catch { return false; }
        if (mine.StartsWith(home + "\\.", StringComparison.OrdinalIgnoreCase)) return false;                                // .ssh, .config, .glzr and so on
        return new[] { at(Environment.SpecialFolder.Windows), at(Environment.SpecialFolder.ProgramFiles), at(Environment.SpecialFolder.ProgramFilesX86), at(Environment.SpecialFolder.CommonApplicationData),
            at(Environment.SpecialFolder.LocalApplicationData), at(Environment.SpecialFolder.ApplicationData), Path.Combine(home, "AppData"), Path.Combine(docs, "PowerShell"), Path.Combine(docs, "WindowsPowerShell"), Path.Combine(home, "madomakase-own") }
            .Where(d => d.Length > 3).Select(d => d.TrimEnd('\\') + "\\").All(d => !d.StartsWith(mine, StringComparison.OrdinalIgnoreCase) && !mine.StartsWith(d, StringComparison.OrdinalIgnoreCase));
    }
#endif

    public static void Save(Rules r)
    {
        var s = HelperSettings.Load();
        s[Key] = new Dictionary<string, object> { { "on", r.On }, { "made", r.Made }, { "net", r.Net }, { "allow", r.Allow.Cast<object>().ToList() }, { "deny", r.Deny.Cast<object>().ToList() }, { "lan", r.NoLan },
            { "folder", r.Folder }, { "use", r.Use }, { "more", r.More.Select(m => (object)new Dictionary<string, object> { { "path", m.Folder }, { "write", m.Write } }).ToList() },
            { "commands", r.Commands }, { "memory", r.Memory }, { "cpus", r.Cpus } };
        HelperSettings.Save(s);
    }

    // it was ready for the first time: from now on the widget answers only from there
    public static void SetMade() { var r = Load(HelperSettings.Load()); if (!r.Made) { r.Made = true; Save(r); } }

    // ---------------------------------------------------------------- who answers, and where
    // Is it used? Not when it is switched off, not before it was ready once, and not when Docker Sandbox was removed from this PC.
    public static bool Used(Rules r) { return r.On && r.Made && Ai.Tool("sbx") != null; }

    // the one that works in it: the one chosen, or Claude Code
    public static Ai.Provider Who(Dictionary<string, object> s) { var p = Ai.Find(Ai.Answerer(s)); return Agent(p) != null ? p : Ai.Find("claude-code"); }
    public static Ai.Provider[] Able { get { return Ai.All.Where(p => Agent(p) != null).ToArray(); } }

    // Does this question go there? One that was switched on but never was ready: as soon as nothing is missing any more.
    public static bool Guards(Ai.Provider p, Rules r)
    {
        if (!r.On || Agent(p) == null || Ai.Tool("sbx") == null) return false;
        string said;
        return r.Made || Next(r, Agent(p), out said) >= Step.Sandbox;
    }
    // the agent of sbx that is this tool; null: there is none
    public static string Agent(Ai.Provider p) { return p == null ? null : p.Id == "claude-code" ? "claude" : p.Id == "codex" ? "codex" : p.Id == "antigravity" ? "antigravity" : null; }
    // what sbx makes the sandbox from, the command in there, and the name of its account in "sbx secret"
    static string Kit(string agent) { return agent == "antigravity" ? "docker.io/sbx/antigravity:latest" : agent; }
    static string Command(string agent) { return agent == "antigravity" ? "agy" : agent; }
    static string AccountOf(string agent) { return agent == "codex" ? "openai" : agent == "antigravity" ? "google" : "anthropic"; }

    // ---------------------------------------------------------------- sbx
    public sealed class Result { public int Code; public string Out = "", Error = ""; public bool Good { get { return Code == 0; } } public string Said { get { return First(Error + "\n" + Out); } } }

    static string First(string text)
    {
        string line = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l != "" && !l.StartsWith("info:", StringComparison.Ordinal)) ?? "";
        return line.StartsWith("error: ", StringComparison.Ordinal) ? line.Substring(7) : line;
    }

    // stop: ends it (the popup's Stop); null: none
    public static Result Run(string tool, IEnumerable<string> arguments, int seconds, WaitHandle stop = null, string input = null)
    {
        var r = new Result { Code = -1 };
        var i = new ProcessStartInfo(tool, "--no-input " + string.Join(" ", arguments.Select(Terminals.Quote))) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        i.StandardOutputEncoding = i.StandardErrorEncoding = new UTF8Encoding(false);
        try
        {
            using (var p = Process.Start(i))
            {
                var output = p.StandardOutput.ReadToEndAsync();
                var error = p.StandardError.ReadToEndAsync();
                if (input != null) p.StandardInput.Write(input);
                p.StandardInput.Close();
                var until = DateTime.UtcNow.AddSeconds(seconds);
                while (!p.WaitForExit(50))
                {
                    bool halted = stop != null && stop.WaitOne(0);
                    if (!halted && DateTime.UtcNow < until) continue;
                    try { p.Kill(); } catch { }
                    r.Error = halted ? "Stopped" : "Docker Sandbox does not answer";
                    return r;
                }
                p.WaitForExit();
                r.Out = output.Result; r.Error = error.Result; r.Code = p.ExitCode;
            }
        }
        catch (Exception e) { r.Error = e.Message; }
        return r;
    }

    // the sandboxes there are; null: sbx is not ready
    static List<string> There(string tool, WaitHandle stop, out string said)
    {
        var r = Run(tool, new[] { "ls", "-q" }, 30, stop);
        said = r.Said;
        return r.Good ? r.Out.Split('\n').Select(l => l.Trim()).Where(l => l != "").ToList() : null;
    }

    // ---------------------------------------------------------------- only the service that answers
    static readonly Dictionary<string, string[]> Service = new Dictionary<string, string[]>
    {
        // not mcp-proxy.anthropic.com: that leads to the services connected with the account
        { "claude", new[] { "api.anthropic.com", "platform.claude.com", "*.anthropic.com", "**.anthropic.com", "*.claude.com", "**.claude.com" } },
        { "codex", new[] { "chatgpt.com", "**.chatgpt.com", "openai.com", "*.openai.com", "**.openai.com", "api.openai.com", "auth.openai.com" } },
        // Docker's usual rules name this one only as a part of **.googleapis.com, and a deny beats an allow: so that stays, without Exits
        { "antigravity", new[] { "generativelanguage.googleapis.com", "**.googleapis.com" } },
    };
    // Google's addresses where somebody else could pick something up, and the one for usage data
    static readonly string[] Exits = { "storage.googleapis.com", "**.storage.googleapis.com", "www.googleapis.com", "play.googleapis.com", "firestore.googleapis.com", "pubsub.googleapis.com", "sheets.googleapis.com", "docs.googleapis.com", "gmail.googleapis.com", "script.googleapis.com", "drive.googleapis.com",
        "bigquery.googleapis.com", "logging.googleapis.com", "firebasestorage.googleapis.com", "identitytoolkit.googleapis.com", "fcm.googleapis.com", "forms.googleapis.com", "chat.googleapis.com", "people.googleapis.com", "calendar-json.googleapis.com" };

    static string Host(string address) { return Regex.Replace(address, @":\d{1,5}\z", ""); }
    static bool Covers(string pattern, string host)
    {
        if (pattern.IndexOf('/') >= 0) return pattern.EndsWith("/0", StringComparison.Ordinal);
        return pattern == "*" || Regex.IsMatch(host, @"\A" + Regex.Escape(pattern).Replace(@"\*\*", ".*").Replace(@"\*", "[^.]*") + @"\z", RegexOptions.IgnoreCase);
    }

    static string PortOf(string address) { var m = Regex.Match(address, @":(\d{1,5})\z"); return m.Success ? m.Groups[1].Value : ""; }
    // the rule is just what was asked for: the same host, and the same port where one was named
    static bool Is(string rule, string wanted) { return Host(rule).Equals(Host(wanted), StringComparison.OrdinalIgnoreCase) && (PortOf(wanted) == "" || PortOf(wanted) == PortOf(rule)); }
    static bool Meets(string a, string b) { string p = PortOf(a), q = PortOf(b); return p == "" || (q == "" ? p == "443" || p == "80" : p == q); }

    // What has to be denied, from "sbx policy ls <sandbox> --json", so that only the service and the hosts of "also" are left; missing: those
    // of them that are not allowed yet. Throws where that cannot be told, or would block one of them, too: what is denied wins
    public static List<string> ToDeny(string json, string agent) { List<string> missing; return ToDeny(json, agent, new List<string>(), out missing); }
    public static List<string> ToDeny(string json, string agent, List<string> also, out List<string> missing)
    {
        var allowed = new List<string>(); var denied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rules = Json.List(Json.Get(Json.Parse(json), "rules"));
        if (rules.Count == 0) throw new InvalidOperationException("Docker Sandbox does not say what it allows");
        foreach (var rule in rules)
        {
            string type = Json.Get(rule, "resource_type") as string ?? "", decision = Json.Get(rule, "decision") as string ?? "", state = Json.Get(rule, "status") as string ?? "active";
            if (type.StartsWith("filesystem", StringComparison.Ordinal) || state != "active") continue;
            foreach (string at in Json.List(Json.Get(rule, "resources")).OfType<string>()) if (decision == "deny") denied.Add(at); else allowed.Add(at);
        }
        var list = allowed.Where(a => !denied.Contains(a) && !Service[agent].Contains(Host(a), StringComparer.OrdinalIgnoreCase) && !also.Any(w => Is(a, w))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Any(a => Service[agent].Any(h => h[0] != '*' && Covers(Host(a), h))))
            throw new InvalidOperationException(Lang.X("Docker Sandbox allows every address in general, so \"Only the AI\" does not work. In a terminal: sbx policy reset, then sbx policy init balanced"));
        foreach (string w in also)
        {
            string wide = list.FirstOrDefault(a => Covers(Host(a), Host(w)) && Meets(a, w));
            if (wide != null) throw new InvalidOperationException(string.Format(Lang.X("Docker Sandbox knows {0} only as a part of {1}. Allow {1}, or take {0} out of the list"), w, Host(wide)));
        }
        if (agent == "antigravity") list.AddRange(Exits.Where(x => !denied.Contains(x) && !list.Contains(x, StringComparer.OrdinalIgnoreCase) && !also.Any(w => Is(x, w) || Covers(x, Host(w)))));
        missing = also.Where(w => !allowed.Any(a => Is(a, w))).ToList();
        if (list.Any(a => !Regex.IsMatch(a, @"\A[A-Za-z0-9*\[][A-Za-z0-9.*:/\[\]_-]*\z"))) throw new InvalidOperationException("Docker Sandbox has a rule madomakase does not know");
        return list;
    }

    static string OnlyService(string tool, string name, string agent, List<string> also, WaitHandle stop)
    {
        for (int i = 0; i < 2; i++)
        {
            var now = Run(tool, new[] { "policy", "ls", name, "--json" }, 30, stop);
            if (!now.Good) return now.Said;
            List<string> list, missing;
            try { list = ToDeny(now.Out, agent, also, out missing); } catch (Exception e) { return Lang.X(e.Message); }
            if (list.Count == 0 && missing.Count == 0) return null;
            if (missing.Count > 0)
            {
                var let = Run(tool, new[] { "policy", "allow", "network", "--sandbox", name, string.Join(",", missing) }, 60, stop);
                if (!let.Good) return let.Said;
            }
            for (int at = 0; at < list.Count; at += 400)                                       // a command line has an end
            {
                var set = Run(tool, new[] { "policy", "deny", "network", "--sandbox", name, string.Join(",", list.Skip(at).Take(400)) }, 60, stop);
                if (!set.Good) return set.Said;
            }
        }
        return "Docker Sandbox did not take the rules";
    }

    // ---------------------------------------------------------------- the sandbox
    // nothing but the service, and maybe some hosts
    static bool Closed(Rules r) { return r.Net == "ai" || r.Net == "only"; }
#if LINUX
    static string Known(string folder) { return folder; }                                   // "A" and "a" are two there
#else
    static string Known(string folder) { return folder.ToLowerInvariant(); }
#endif
    static string NameOf(Rules r, string agent)
    {
        string rights = string.Join("\n", new[] { "4", r.Net, r.Net == "" || r.Net == "only" ? string.Join(",", r.Allow) : "", Closed(r) ? "" : string.Join(",", r.Deny), r.NoLan.ToString(), Known(r.Folder), r.Use, r.Memory.ToString(), r.Cpus.ToString(), r.Commands ? "commands 1" : "" }
            .Concat(r.More.Select(m => Known(m.Folder) + "|" + m.Inside + "|" + m.Write)));
        using (var sha = SHA256.Create()) return Mark + r.For + agent + "-" + BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(rights))).Replace("-", "").Substring(0, 8).ToLowerInvariant();
    }

    // sbx wants one folder that can be written to before one that can only be read: an empty one
    static string Empty(Rules r) { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "ai-sandbox" + (r.For == "" ? "" : "-" + r.For.TrimEnd('-'))); }

    static List<string> Create(Rules r, string agent, string name)
    {
        var a = new List<string> { "create", "--name", name, "--no-progress", "--skills", "off", "--static-mcp", "none" };
        if (r.Memory > 0) { a.Add("--memory"); a.Add(r.Memory + "g"); }
        if (r.Cpus > 0) { a.Add("--cpus"); a.Add(Math.Min(r.Cpus, Environment.ProcessorCount).ToString()); }
        foreach (string h in (r.NoLan ? Lan : new string[0]).Concat(Closed(r) ? new List<string>() : r.Deny)) { a.Add("--deny-network"); a.Add(h); }
        a.Add(Kit(agent));
        a.Add(Empty(r));
        if (r.Folder != "") a.Add(r.Folder + ":" + Reads + (r.Use == "change" ? "" : ":ro"));
        if (r.Folder != "" && r.Use == "copies") a.Add(r.Writes[0] + ":" + Copies);
        foreach (var m in r.More) a.Add(m.Folder + ":" + m.Inside + (m.Write ? "" : ":ro"));
        return a;
    }

    // What commands need, put in while the sandbox still has the usual internet: the lock, and what reads and writes documents. Always
    // the versions that were tried; only finished packages, whose checksums pip compares, so no script of theirs runs here.
    public const string Documents = "python-docx, openpyxl, python-pptx, pypdf, pdfplumber, reportlab";
    // A new sandbox looks for packages of its own at first, and apt works for one at a time: hence the second tries.
    static Result Equip(string tool, string name, WaitHandle stop)
    {
        const string script = "set -e; cd /; export DEBIAN_FRONTEND=noninteractive; n=0; until apt-get update -qq && apt-get install -y -qq --no-install-recommends -o DPkg::Lock::Timeout=60 bubblewrap socat ripgrep; do n=$((n+1)); [ $n -lt 30 ]; sleep 2; done; "
            + "command -v pip >/dev/null || apt-get install -y -qq --no-install-recommends python3-pip; "                                       // not in each image
            + "pip install --break-system-packages --root-user-action ignore --no-input --no-cache-dir --only-binary :all: -q python-docx==1.2.0 openpyxl==3.1.5 python-pptx==1.0.2 pypdf==7.4.2 pdfplumber==0.11.11 reportlab==5.2.0; bwrap --version";
        var r = Run(tool, new[] { "exec", "-u", "root", name, "sh", "-c", script }, 300, stop);
        if (!r.Good) r.Error = Lang.X("What commands need could not be loaded into the sandbox: it takes Docker's usual internet (sbx policy) once. It says: ") + r.Said;
        return r;
    }

    // Claude Code's own settings for commands, on its command line, where nothing in the sandbox can change them
    public static string Lock(Rules r)
    {
        return Json.Write(new Dictionary<string, object> { { "sandbox", new Dictionary<string, object> {
            { "enabled", true }, { "failIfUnavailable", true }, { "autoAllowBashIfSandboxed", true }, { "allowUnsandboxedCommands", false },
            { "filesystem", new Dictionary<string, object> { { "allowWrite", r.WritesInside.Cast<object>().ToList() } } },
            { "network", new Dictionary<string, object> { { "allowedDomains", new List<object>() }, { "strictAllowlist", true } } } } } });
    }

    // Docker's program sends usage data to Docker until it is told not to. Once: whoever switches it on again is left alone. Its service hears
    // of it at its next start: at once if no sandbox is awake, else with the next start of the PC
    static void Hush(string tool, WaitHandle stop)
    {
        string mark = Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "sbx-quiet.txt");
        if (File.Exists(mark)) return;
        var r = Run(tool, new[] { "settings", "set", "telemetry.disabled", "true" }, 30, stop);
        if (!r.Good) { System.Diagnostics.Trace.WriteLine("sandbox, usage data: " + r.Said); return; }            // an sbx without the switch, or stopped: at the next question
        Run(tool, new[] { "settings", "set", "diagnostics.autoUpload", "no" }, 30, stop);
        File.WriteAllText(mark, "sbx settings set telemetry.disabled true");
#if !LINUX
        // there it is a service of its own, which the system starts
        var all = Run(tool, new[] { "ls", "--json" }, 30, stop);
        if (all.Good && !Regex.IsMatch(all.Out, "\"status\":\\s*\"(?!stopped\")")) Run(tool, new[] { "daemon", "restart" }, 60, stop);
#endif
    }

    // The sandbox for these rules, ready to be asked: its name, or null and what is wrong. making: it is not there yet, which takes a while.
    public static string Ready(string tool, Rules r, string agent, WaitHandle stop, Action making, out string wrong)
    {
        string name = NameOf(r, agent);
        var there = There(tool, stop, out wrong);
        if (there == null) { if (wrong.IndexOf("not signed in", StringComparison.OrdinalIgnoreCase) >= 0) wrong = Lang.X("Docker Sandbox is signed out of your Docker account. Sign in again: Settings > AI"); return null; }
        wrong = null;
        Hush(tool, stop);
        // its own folders are made where they are missing; one that was deleted since: a sandbox that is awake would still look for the old one
        var folder = r.Folder == "" ? new string[0] : new[] { r.Folder };
        var missing = folder.Concat(r.More.Select(m => m.Folder)).FirstOrDefault(f => !Directory.Exists(f) && !f.Equals(Standard, StringComparison.OrdinalIgnoreCase));
        if (missing != null) { wrong = Lang.X("There is no folder") + " " + missing; return null; }
        Directory.CreateDirectory(Empty(r));
        var made = folder.Concat(r.Writes).Where(f => !Directory.Exists(f)).ToList();
        foreach (string f in made) Directory.CreateDirectory(f);
        if (made.Count > 0 && there.Contains(name)) Run(tool, new[] { "stop", name }, 30, stop);
        if (!there.Contains(name))
        {
            if (making != null) making();
            var secret = Run(tool, new[] { "secret", "set", "github", "--sandbox", name, "--force" }, 30, stop, "none");
            if (!secret.Good) { wrong = secret.Said; return null; }
            var done = Run(tool, Create(r, agent, name), 1800, stop);                          // the first time the image is loaded: some hundred MB, also where the internet is slow
            string allow = r.Net == "all" ? "**" : r.Net == "" ? string.Join(",", r.Allow) : "";
            if (done.Good && allow != "") done = Run(tool, new[] { "policy", "allow", "network", "--sandbox", name, allow }, 30, stop);
            // on their own: an sbx that does not know these addresses must not cost the sandbox
            if (done.Good && r.NoLan) { var six = Run(tool, new[] { "policy", "deny", "network", "--sandbox", name, string.Join(",", Lan6) }, 30, stop); if (!six.Good) System.Diagnostics.Trace.WriteLine("sandbox, IPv6: " + six.Said); }
            if (done.Good && r.Commands) done = Equip(tool, name, stop);
            if (!done.Good) { wrong = done.Said; Remove(tool, name); return null; }            // half a sandbox must not be used
            foreach (string old in there.Where(n => Ours(n) && n.StartsWith(Mark + r.For + agent + "-", StringComparison.Ordinal))) Remove(tool, old);
        }
        if (Closed(r)) { wrong = OnlyService(tool, name, agent, r.Net == "only" ? r.Allow.Where(h => !Everything(h)).ToList() : new List<string>(), stop); if (wrong != null) return null; }
        return name;
    }

    // it starts, if it is there: it goes to sleep again after about a minute
    public static void Wake(string tool, Rules r, string agent)
    {
        string name = NameOf(r, agent), said;
        var there = There(tool, null, out said);
        if (there != null && there.Contains(name)) Run(tool, new[] { "exec", name, "true" }, 30);
    }

    public static Result Remove(string tool, string name)
    {
        var r = Run(tool, new[] { "rm", "--force", name }, 60);
        if (Ours(name)) Run(tool, new[] { "secret", "rm", "github", "--sandbox", name, "--force" }, 30);     // sbx keeps it otherwise
        return r;
    }

    // all of ours: secure answers are switched off, or made anew. whose: only those of one (Rules.For)
    public static void RemoveAll(string whose = "")
    {
        string tool = Ai.Tool("sbx"), said;
        var there = tool == null ? null : There(tool, null, out said);
        if (there != null) foreach (string n in there.Where(n => Ours(n) && n.StartsWith(Mark + whose, StringComparison.Ordinal))) Remove(tool, n);
    }

    // What the tools of others are told when madomakase starts them: no usage data, no error reports, no questions how it was. Only for that
    // one start: the same tool in a terminal of the user goes on as they set it up. Codex: Silent
    public static readonly string[] Quiet = { "DISABLE_TELEMETRY=1", "DISABLE_ERROR_REPORTING=1", "DISABLE_FEEDBACK_COMMAND=1", "CLAUDE_CODE_DISABLE_FEEDBACK_SURVEY=1", "DO_NOT_TRACK=1", "GEMINI_TELEMETRY_ENABLED=false" };
    public static readonly string[] Silent = { "-c", "analytics.enabled=false", "-c", "feedback.enabled=false" };

    // sbx exec ...: before the tool's own arguments. Nothing of what sbx puts in for GitHub and SSH keys
    public static List<string> Ask(string name, string agent) { return new List<string> { "--no-input", "exec", "-i", "--no-progress", "-w", Work, "-e", "GH_TOKEN=", "-e", "SSH_AUTH_SOCK=", "-e", "NO_COLOR=1" }.Concat(Quiet.SelectMany(q => new[] { "-e", q })).Concat(new[] { name, Command(agent) }).ToList(); }

    // The same, but the tool notes its number in there, so that End can end this one while others are at work in the same sandbox: a killed
    // "sbx exec" goes on inside. first: what has to work before
    public static List<string> Noted(List<string> ask, string mark, string first = "")
    {
        var a = ask.Take(ask.Count - 1).ToList();
        a.AddRange(new[] { "sh", "-c", "find /tmp -maxdepth 1 -name 'mado-*' -mmin +60 -delete 2>/dev/null; " + first + "echo $$ > /tmp/mado-" + mark + "; exec \"$@\"", "sh", ask[ask.Count - 1] });
        return a;
    }
    public static void End(string tool, string name, string mark) { Run(tool, new[] { "exec", name, "sh", "-c", "kill $(cat /tmp/mado-" + mark + "); rm -f /tmp/mado-" + mark }, 30); }

    // ---------------------------------------------------------------- what is still to do
    // Restart: the part of Windows is on, but does not run (said: why, where that can be told). Trouble: sbx does not work, and says why
    public enum Step { Program, Windows, Restart, Trouble, Docker, Internet, Account, Sandbox, Done }

    // One after the other: the first one that is missing. Only looks.
    public static Step Next(Rules r, string agent, out string said)
    {
        said = "";
        string tool = Ai.Tool("sbx");
        if (tool == null) return Step.Program;
        // First of all: without it the service of sbx does not even start, and every sign-in would be for nothing
#if LINUX
        if (!Running) { said = "/dev/kvm"; return Step.Trouble; }
#else
        if (!Running)
        {
            if (!Hypervisor) return Step.Windows;
            if (NoVirtualization) said = Lang.X("Virtualization is switched off in the BIOS of this PC. Switch it on there: Intel VT-x, or SVM on AMD");
            return Step.Restart;
        }
#endif
        var there = There(tool, null, out said);
        if (there == null) return SignedOut(said) ? Step.Docker : Step.Trouble;
        said = "";
        var policy = Run(tool, new[] { "policy", "ls", "--json" }, 30);
        if (!policy.Good && !Regex.IsMatch(policy.Said, "initialized|policy init|setup required", RegexOptions.IgnoreCase)) { said = policy.Said; return SignedOut(said) ? Step.Docker : Step.Trouble; }
        try { if (!policy.Good || Json.List(Json.Get(Json.Parse(policy.Out), "rules")).Count == 0) return Step.Internet; } catch { return Step.Internet; }
        if (!SignedIn(tool, agent)) return Step.Account;
        return there.Contains(NameOf(r, agent)) ? Step.Done : Step.Sandbox;
    }

    static bool SignedOut(string said) { return (said ?? "").IndexOf("not signed in", StringComparison.OrdinalIgnoreCase) >= 0; }

#if LINUX
    static bool Running { get { try { using (new FileStream("/dev/kvm", FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) return true; } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } } }
#else
    // Can this PC run virtual machines right now? Asked as sbx does it. Without the part of Windows its DLL is missing; before the
    // restart, and where virtualization is switched off, it says no.
    [DllImport("WinHvPlatform.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int WHvGetCapability(int code, out int value, int size, out int written);
    static bool Running { get { try { int yes, n; return WHvGetCapability(0, out yes, 4, out n) == 0 && yes != 0; } catch (DllNotFoundException) { return false; } catch (EntryPointNotFoundException) { return false; } } }

    // Only asked where no hypervisor runs: with one Windows says no here, too
    static bool NoVirtualization
    {
        get
        {
            try
            {
                using (var q = new System.Management.ManagementObjectSearcher("SELECT VirtualizationFirmwareEnabled FROM Win32_Processor"))
                    foreach (System.Management.ManagementObject o in q.Get()) using (o) return o["VirtualizationFirmwareEnabled"] is bool && !(bool)o["VirtualizationFirmwareEnabled"];
            }
            catch { }
            return false;
        }
    }

    // Windows Hypervisor Platform, the part of Windows that runs the virtual machines: is it switched on, also if only from the next start on?
    public static bool Hypervisor
    {
        get
        {
            // by Set-SandboxFeature.ps1, and Windows still waits for its restart
            try
            {
                using (var ours = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\madomakase"))
                using (var waits = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending"))
                    if (waits != null && ours != null && Convert.ToInt32(ours.GetValue("SandboxFeature", 0)) == 1) return true;
            }
            catch { }
            try
            {
                using (var q = new System.Management.ManagementObjectSearcher("SELECT InstallState FROM Win32_OptionalFeature WHERE Name='HypervisorPlatform'"))
                    foreach (System.Management.ManagementObject o in q.Get()) using (o) if (Convert.ToInt32(o["InstallState"]) == 1) return true;
            }
            catch { }
            return false;
        }
    }

#endif

    // Is the AI account known to sbx? Its list has names only, never the key.
    public static bool SignedIn(string tool, string agent)
    {
        var r = Run(tool, new[] { "secret", "ls", "--json" }, 30);
        try { return r.Good && Json.List(Json.Get(Json.Parse(r.Out), "secrets")).Any(x => Json.Get(x, "scope") as string == "global" && Json.Get(x, "name") as string == AccountOf(agent)); } catch { return false; }
    }

#if !LINUX
    // The sign-in, for a terminal: the browser opens, sbx keeps the account in Windows' own store. Claude Code signs in from within a
    // sandbox: one just for that.
    public static string SignInScript(string tool, string agent)
    {
        string t = "& " + Trusted.Quoted(tool) + " ";
        if (agent == "codex") return t + "secret set openai --oauth";
        // A key, no Google account: with that the agent could read the sign-in itself, and Docker advises against it
        if (agent == "antigravity") return "Start-Process 'https://aistudio.google.com/apikey'; " + t + "secret set google";
        // one that is left from a sign-in that was broken off would be in the way
        return t + "rm --force " + SignIn + " 2>$null | Out-Null; " + t + "create --name " + SignIn + " claude; if ($LASTEXITCODE -eq 0) { " + t + "run --name " + SignIn + " -- auth login }; " + t + "rm --force " + SignIn;
    }
#endif
}
