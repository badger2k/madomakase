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
        foreach (var t in new Action[] { SettingsStay, Certificates, Contacts_, Sandbox, OnlyThese, Quotes, Codes })
            try { t(); } catch (Exception e) { wrong++; Console.WriteLine(t.Method.Name + ": " + (e.InnerException ?? e)); }
        return wrong == 0 ? 0 : 1;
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
}
