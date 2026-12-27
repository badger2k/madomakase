// TaskServer: a server for the lists of tasks on this PC, for somebody who has none (Settings > Sync Devices > This PC is the server):
// Radicale, put there by Set-TaskServer.ps1 with admin rights, which also has the list of its files. This is the side without admin
// rights: it fetches the files, thinks of a password and knows the addresses under which other devices find this PC.
// The password is never in a file or on a command line: Windows Credential Manager has it (TaskSync.Connect), the server a hash of it.
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

public static class TaskServer
{
    public const int Port = 5232;
    public const string User = "tasks";
    public static string Here { get { return "https://127.0.0.1:" + Port + "/"; } }

    static string Script { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "Set-TaskServer.ps1"); } }
    static string State(string name) { try { return Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\madomakase", name, null) as string ?? ""; } catch { return ""; } }

    // "": none of ours
    public static string Installed { get { return State("TaskServer"); } }
    public static string Certificate { get { string c = State("TaskServerCert"); return TaskSync.CertOk(c) ? c : ""; } }
    public static string Version { get { var m = Regex.Match(File.ReadAllText(Script), @"(?m)^\$Version = '([\d.-]+)'"); return m.Success ? m.Groups[1].Value : ""; } }

    // somebody waits for connections there
    public static bool Answers { get { return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == Port); } }

    // ---------------------------------------------------------------- the network
    static bool Private(byte[] b) { return b[0] == 10 || b[0] == 172 && b[1] >= 16 && b[1] < 32 || b[0] == 192 && b[1] == 168; }
    static bool Tailscale(byte[] b) { return b[0] == 100 && b[1] >= 64 && b[1] < 128; }

    // a server in a home network, a VPN or on this PC, by its address or name
    public static bool AtHome(string host)
    {
        IPAddress one;
        IPAddress[] all;
        try { all = IPAddress.TryParse(host.Trim('[', ']'), out one) ? new[] { one } : Dns.GetHostAddresses(host); } catch (SocketException) { return false; }
        return all.Length > 0 && all.All(a => IPAddress.IsLoopback(a) || a.IsIPv6LinkLocal || a.AddressFamily == AddressFamily.InterNetworkV6 && (a.GetAddressBytes()[0] & 0xfe) == 0xfc || a.AddressFamily == AddressFamily.InterNetwork && (Private(a.GetAddressBytes()) || Tailscale(a.GetAddressBytes())));
    }

    // The addresses of this PC in a home network or a VPN; the one that also leads to the internet first
    public static List<string> Addresses()
    {
        var all = new List<KeyValuePair<int, string>>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback))
        {
            var p = n.GetIPProperties();
            bool out_ = p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            foreach (var a in p.UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork).Select(a => a.Address.GetAddressBytes()))
                // without a way out: Hyper-V, WSL and Docker have such networks for this PC alone; a VPN is no network card
                if (Tailscale(a)) all.Add(new KeyValuePair<int, string>(1, string.Join(".", a)));
                else if (Private(a) && (out_ || !n.Description.StartsWith("Hyper-V", StringComparison.OrdinalIgnoreCase))) all.Add(new KeyValuePair<int, string>(out_ ? 0 : 2, string.Join(".", a)));
        }
        return all.OrderBy(a => a.Key).Select(a => a.Value).Distinct().ToList();
    }

    // Windows calls the network public: its firewall keeps the other devices out. Only the ones that lead somewhere count
    public static bool Public()
    {
        try
        {
            using (var q = new ManagementObjectSearcher(@"root\StandardCimv2", "SELECT NetworkCategory, IPv4Connectivity FROM MSFT_NetConnectionProfile"))
            using (var all = q.Get())
            {
                var found = all.Cast<ManagementBaseObject>().Where(o => Convert.ToInt32(o["IPv4Connectivity"]) > 1).Select(o => Convert.ToInt32(o["NetworkCategory"])).ToList();
                return found.Count > 0 && found.All(c => c == 0);
            }
        }
        catch (ManagementException) { return false; }
    }

    // ---------------------------------------------------------------- its files
    sealed class Part { public string Name, Hash, Url; public long Size; }
    static List<Part> Parts()
    {
        var all = Regex.Matches(File.ReadAllText(Script), @"(?m)^([\w.-]+) \| ([0-9a-f]{64}) \| (\d+) \| (https://\S+?)\r?$").Cast<Match>()
            .Select(m => new Part { Name = m.Groups[1].Value, Hash = m.Groups[2].Value, Size = long.Parse(m.Groups[3].Value), Url = m.Groups[4].Value }).ToList();
        if (all.Count == 0) throw new InvalidDataException("Set-TaskServer.ps1 is damaged");
        return all;
    }
    public static int Megabytes { get { return (int)(Parts().Sum(p => p.Size) >> 20) + 1; } }

    static bool Fine(string file, string hash)
    {
        if (!File.Exists(file)) return false;
        using (var sha = SHA256.Create()) using (var f = File.OpenRead(file)) return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").Equals(hash, StringComparison.OrdinalIgnoreCase);
    }

    // From the makers' addresses; one that is gone comes out of the offline setup of madomakase's newest release
    static void Fetch(string to, Action<string> say)
    {
        Directory.CreateDirectory(to);
        var missing = new List<Part>();
        var all = Parts();
        for (int i = 0; i < all.Count; i++)
        {
            var p = all[i];
            string file = Path.Combine(to, p.Name);
            if (Fine(file, p.Hash)) continue;
            say(string.Format(Lang.X("Fetching the server: {0} of {1}"), i + 1, all.Count));
            try { GitHubRelease.Save(p.Url, file, p.Size, null); } catch (Exception e) { if (!(e is WebException || e is IOException || e is InvalidOperationException)) throw; }
            if (!Fine(file, p.Hash)) missing.Add(p);
        }
        if (missing.Count == 0) return;
        say("Not everything is at its address any more: fetching madomakase's own copy...");
        string setup = Updates.FetchOffline(n => say(string.Format(Lang.X("Fetching the offline setup: {0} %"), n)), to), open = Path.Combine(to, "release");
        using (var x = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(setup, "--extract " + "\"" + open + "\"") { UseShellExecute = false, CreateNoWindow = true })) x.WaitForExit(300000);
        foreach (var p in missing)
        {
            string from = Path.Combine(open, "offline", p.Name);
            if (!Fine(from, p.Hash)) throw new InvalidDataException(string.Format(Lang.X("{0} could not be fetched"), p.Name));
            File.Copy(from, Path.Combine(to, p.Name), true);
        }
    }

    // ---------------------------------------------------------------- what needs admin rights
    static void Elevate(string what, Dictionary<string, string> with)
    {
        int code = Elevated.Code(Script, what, 300000, with);
        if (code == Elevated.Declined) throw new InvalidOperationException("Admin rights were declined");
        if (code == 0) return;
        string why = State("TaskServerError");
        throw new InvalidOperationException(code == Elevated.Slow ? "The server is not ready after five minutes" : why == "" ? "The server could not be set up" : why);
    }

    // a new one, or a newer version. Returns the password of a new one; null: the one there is stays
    public static string Install(bool fresh, Action<string> say)
    {
        string to = Path.Combine(Path.GetTempPath(), "madomakase-server"), password = fresh ? NewPassword() : null;
        try
        {
            Fetch(to, say);
            say("Installing: Windows asks for admin rights...");
            var with = new Dictionary<string, string> { { "-Folder", to }, { "-Names", string.Join(",", Addresses()) } };
            if (fresh) with["-Login"] = User + ":" + Hash(password);
            Elevate("-Install", with);
        }
        finally { try { Directory.Delete(to, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        return password;
    }

    public static string ChangePassword() { string p = NewPassword(); Elevate("-Password", new Dictionary<string, string> { { "-Login", User + ":" + Hash(p) } }); return p; }
    public static void Restart() { Elevate("-Restart", null); }
    public static void Remove() { Elevate("-Remove", null); }

    // ---------------------------------------------------------------- the password
    // to be typed on a phone: small letters and digits that do not look alike, 24 of 31 (118 bits)
    static string NewPassword()
    {
        const string abc = "abcdefghjkmnpqrstuvwxyz23456789";
        var p = new StringBuilder();
        var one = new byte[1];
        using (var r = RandomNumberGenerator.Create())
            for (int n = 0; n < 24; ) { r.GetBytes(one); if (one[0] >= 248) continue; if (n > 0 && n % 6 == 0) p.Append('-'); p.Append(abc[one[0] % 31]); n++; }
        return p.ToString();
    }

    // SHA-512 crypt ("$6$"), as Radicale reads it, with its usual 5000 rounds: for a password of chance more would only cost time, at each question
    internal static string Hash(string password, string salt = null)
    {
        const string abc = "./0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
        if (salt == null) { var b = new byte[16]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); salt = string.Concat(b.Select(x => abc[x & 63])); }
        byte[] key = Encoding.UTF8.GetBytes(password), s = Encoding.ASCII.GetBytes(salt);
        using (var sha = SHA512.Create())
        {
            Func<byte[], int, byte[]> fill = (from, n) => Enumerable.Range(0, n).Select(i => from[i % from.Length]).ToArray();
            byte[] alt = sha.ComputeHash(key.Concat(s).Concat(key).ToArray());
            var a = key.Concat(s).Concat(fill(alt, key.Length)).ToList();
            for (int n = key.Length; n > 0; n >>= 1) a.AddRange((n & 1) != 0 ? alt : key);
            byte[] now = sha.ComputeHash(a.ToArray());
            byte[] p = fill(sha.ComputeHash(Enumerable.Repeat(key, key.Length).SelectMany(x => x).ToArray()), key.Length);
            byte[] q = fill(sha.ComputeHash(Enumerable.Repeat(s, 16 + now[0]).SelectMany(x => x).ToArray()), s.Length);
            for (int i = 0; i < 5000; i++)
            {
                IEnumerable<byte> c = (i & 1) != 0 ? p : now;
                if (i % 3 != 0) c = c.Concat(q);
                if (i % 7 != 0) c = c.Concat(p);
                now = sha.ComputeHash(c.Concat((i & 1) != 0 ? now : p).ToArray());
            }
            var o = new StringBuilder("$6$" + salt + "$");
            Action<int, int> put = (v, n) => { for (; n > 0; n--) { o.Append(abc[v & 63]); v >>= 6; } };
            for (int i = 0, x = 0, y = 21, z = 42; i < 21; i++) { put(now[x] << 16 | now[y] << 8 | now[z], 4); int t = x + 1; x = y + 1; y = z + 1; z = t; }
            put(now[63], 2);
            return o.ToString();
        }
    }
}
