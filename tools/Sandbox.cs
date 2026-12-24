// Sandbox: profiles for Docker Sandbox (sbx): what a coding agent in a sandbox may use of this PC. Made in Settings > Docker
// Sandbox, chosen in the bar's AI popup, where the profile takes the place of the model.
//
// settings.json "sandboxes": [ { "id", "name", "agent", "folder", "more", "net", "allow", "deny", "lan", "memory", "cpus", "once" } ]
//   folder   "write": the folder itself; "clone": a copy of its Git repository inside, commits are fetched from there;
//            "read": it can only be read, the agent writes in a folder of its own (~\madomakase-sandboxes); "none": nothing
//   more     further folders; ":ro" at the end: only to read
//   net      "": what Docker Sandbox allows in general (sbx policy); "all": everything; "none": nothing
//   allow, deny   hosts on top of that; what is denied stays denied.  lan: the home network stays out of reach
//   memory in GB, cpus: 0 leaves it to sbx.  once: the sandbox is removed when the agent ends
//
// A sandbox gets its rights when it is made. So its name ends in a checksum of the profile and the folder: with a changed
// profile a new sandbox is made, the one from before stays until it is removed on that page.
// Shared by MadomakaseHelper (AiLaunch.cs) and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

public static class Sandbox
{
    public const string Key = "sandboxes", Prefix = "profile:", Mark = "mado-", OldMark = "wino-";      // old name: sandboxes made until the first 0.8.5, which are used on
    public static readonly string[] Folders = { "write", "clone", "read", "none" }, Nets = { "", "all", "none" };
    public static readonly string[] Lan = { "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "169.254.0.0/16" };

    public sealed class Profile
    {
        public string Id = "", Name = "", Agent = "claude", Folder = "write", Net = "";
        public List<string> More = new List<string>(), Allow = new List<string>(), Deny = new List<string>();
        public bool NoLan = true, Once;
        public int Memory, Cpus;

        // one line on what it may do
        public string About
        {
            get
            {
                return Agent + ", " + Lang.X(Folder == "write" ? "changes the folder" : Folder == "clone" ? "works on a copy" : Folder == "read" ? "only reads the folder" : "no folder")
                    + ", " + Lang.X(Net == "all" ? "all of the internet" : Net == "none" ? "no internet" : "usual internet") + (NoLan && Net != "none" ? ", " + Lang.X("no home network") : "");
            }
        }
    }

    public static string[] Agents { get { return Ai.Find("sbx").Models.Where(m => m != "").ToArray(); } }

    // ---------------------------------------------------------------- the profiles
    static readonly Func<Profile[]> Standard = () => new[]
    {
        new Profile { Id = "normal", Name = "Normal" },
        new Profile { Id = "reader", Name = "Read only", Folder = "read" },
        new Profile { Id = "strict", Name = "Strict", Folder = "none", Memory = 4, Cpus = 2, Once = true },
    };

    static List<string> Texts(object o, string key, Func<string, bool> good) { return Json.List(Json.Get(o, key)).OfType<string>().Where(good).ToList(); }
    // something unknown in the file: the last one, which allows the least
    static string OneOf(object value, string[] all) { return Array.IndexOf(all, value as string) >= 0 ? (string)value : all[all.Length - 1]; }
    public static bool FolderFits(string f) { return FolderOk(f) && f.Length > 3 && !f.EndsWith(":ro", StringComparison.Ordinal); }
    public static bool MoreOk(string f) { return FolderOk(f) && Directory.Exists(f.EndsWith(":ro", StringComparison.Ordinal) ? f.Substring(0, f.Length - 3) : f); }

    public static List<Profile> All(Dictionary<string, object> s)
    {
        if (!s.ContainsKey(Key)) return Standard().ToList();
        return Json.List(s[Key]).Where(o => Regex.IsMatch(Json.Get(o, "id") as string ?? "", @"\A[a-z0-9-]{1,20}\z")).Select(o => new Profile
        {
            Id = (string)Json.Get(o, "id"), Name = CleanName(Json.Get(o, "name") as string), Agent = OneOf(Json.Get(o, "agent"), Agents), Folder = OneOf(Json.Get(o, "folder"), Folders), Net = OneOf(Json.Get(o, "net"), Nets),
            More = Texts(o, "more", FolderOk), Allow = Texts(o, "allow", HostOk), Deny = Texts(o, "deny", HostOk),
            NoLan = Json.Bool(Json.Get(o, "lan"), true), Once = Json.Bool(Json.Get(o, "once"), false),
            Memory = Math.Max(0, Math.Min(256, Json.Int(Json.Get(o, "memory"), 0))), Cpus = Math.Max(0, Math.Min(128, Json.Int(Json.Get(o, "cpus"), 0))),
        }).ToList();
    }

    static Dictionary<string, object> Plain(Profile p)
    {
        return new Dictionary<string, object> { { "id", p.Id }, { "name", p.Name }, { "agent", p.Agent }, { "folder", p.Folder }, { "more", p.More.Cast<object>().ToList() }, { "net", p.Net }, { "allow", p.Allow.Cast<object>().ToList() },
            { "deny", p.Deny.Cast<object>().ToList() }, { "lan", p.NoLan }, { "memory", p.Memory }, { "cpus", p.Cpus }, { "once", p.Once } };
    }

    public static void Save(List<Profile> all)
    {
        var s = HelperSettings.Load();
        s[Key] = all.Select(p => (object)Plain(p)).ToList();
        HelperSettings.Save(s);
    }

    // "profile:<id>" as the model of Docker Sandbox; null: just an agent, or a profile that is gone
    public static Profile Of(Dictionary<string, object> s, string model) { return model != null && model.StartsWith(Prefix, StringComparison.Ordinal) ? All(s).FirstOrDefault(p => p.Id == model.Substring(Prefix.Length)) : null; }

    // the agent alone, where a profile makes no sense (Make your own needs its folder)
    public static string AgentOf(Dictionary<string, object> s, string model)
    {
        var p = Of(s, model);
        return p != null ? p.Agent : Array.IndexOf(Agents, model) >= 0 ? model : "claude";
    }

    // ---------------------------------------------------------------- what may be typed
    public static string CleanName(string n) { n = Regex.Replace(n ?? "", @"[^\w .+-]", "").Trim(); return n == "" ? "Profile" : n.Length > 30 ? n.Substring(0, 30) : n; }
    // a name with * in front, an address, a network; with a port where wanted
    public static bool HostOk(string h) { return Regex.IsMatch(h ?? "", @"\A(\*\*|(\*{1,2}\.)?[A-Za-z0-9]([A-Za-z0-9.-]{0,200}[A-Za-z0-9])?(/\d{1,2})?(:\d{1,5})?)\z"); }
    static bool FolderOk(string f) { return Regex.IsMatch(f ?? "", @"\A[A-Za-z]:\\[^""<>|*?:]*(:ro)?\z"); }

    // "a.com, b.com" -> the ones that are hosts; wrong: the first one that is not
    public static List<string> Hosts(string text, out string wrong)
    {
        var all = Regex.Split(text ?? "", @"[\s,;]+").Where(h => h != "").Distinct().ToList();
        wrong = all.FirstOrDefault(h => !HostOk(h));
        return all.Where(HostOk).ToList();
    }

    // ---------------------------------------------------------------- the sandbox
    static string Slug(string s) { s = Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-'); return (s.Length > 18 ? s.Substring(0, 18).Trim('-') : s) + (s == "" ? "x" : ""); }

    public static string NameOf(Profile p, string folder)
    {
        var rights = Plain(p);
        rights.Remove("name"); rights.Remove("once");                                      // these change nothing in it
        if (p.Folder == "none") folder = "";
        string sum;
        using (var sha = SHA256.Create()) sum = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Json.Write(rights) + "\n" + folder.TrimEnd('\\').ToLowerInvariant()))).Replace("-", "").Substring(0, 8).ToLowerInvariant();
        return Mark + Slug(p.Name) + (folder == "" ? "" : "-" + Slug(Path.GetFileName(folder.TrimEnd('\\')))) + "-" + sum;
    }

    // where the agent writes when it may only read the folder
    public static string Scratch(string name) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "madomakase-sandboxes", name); }

    // sbx create ...
    public static List<string> Create(Profile p, string name, string folder)
    {
        var a = new List<string> { "create", "--name", name };
        if (p.Memory > 0) { a.Add("--memory"); a.Add(p.Memory + "g"); }
        if (p.Cpus > 0) { a.Add("--cpus"); a.Add(p.Cpus.ToString()); }
        if (p.Folder == "clone") a.Add("--clone");
        foreach (string h in p.Net == "none" ? new List<string> { "**" } : (p.NoLan ? Lan : new string[0]).Concat(p.Deny)) { a.Add("--deny-network"); a.Add(h); }
        a.Add(p.Agent);
        if (p.Folder == "read") a.Add(Scratch(name)); else if (p.Folder != "none") a.Add(folder);
        if (p.Folder == "read") a.Add(folder.TrimEnd('\\') + ":ro");
        // the first folder has to be one that can be written to
        else if (p.Folder == "none" && p.More.Count > 0) a.Add(Scratch(name));
        a.AddRange(p.More);
        return a;
    }

    // hosts for sbx policy allow network --sandbox <name>; "": none
    public static string Allowed(Profile p) { return p.Net == "none" ? "" : string.Join(",", p.Net == "all" ? new List<string> { "**" } : p.Allow); }

    // a folder as the sandbox knows it: C:\Code -> /c/Code
    public static string Inside(string folder) { return "/" + char.ToLowerInvariant(folder[0]) + folder.Substring(2).Replace('\\', '/').TrimEnd('/'); }
}
