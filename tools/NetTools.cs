// NetTools: the bar's network tools (MadoNetTools.qml).
//
//   MadomakaseHelper.exe --nettools info                  this PC's addresses, gateway, DNS servers (nettools-info.json)
//   MadomakaseHelper.exe --nettools run <tool> [target]   one tool; its output goes to nettools.json as it comes
//   MadomakaseHelper.exe --nettools stop                  ends the running one
// Tools: ping, trace, dns, whois, ports, devices, speed, connections, public, wifi, adapters, flushdns, calc (subnets:
// "192.168.1.10/24", "10.0.0.5 255.255.0.0", "fd42::/48", and with a second size the subnets it splits into).
// Most are done here rather than by Windows' programs, so the output reads the same in every Windows language. Ports uses
// nmap where it is installed, else a quick check of the common ports. Asked from outside only by: public (Cloudflare's
// trace page, 1.1.1.1), speed (Cloudflare's speed test), whois (the whois servers, IANA first).
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

static class NetTools
{
    const string StopName = @"Local\MadomakaseHelper.NetTools.Stop";
    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    static string RunFile { get { return Path.Combine(Folder, "nettools.json"); } }
    static string InfoFile { get { return Path.Combine(Folder, "nettools-info.json"); } }

    public static readonly string[] NeedTarget = { "ping", "trace", "dns", "whois", "ports" };

    public static int Command(string[] a)
    {
        if (a.Length == 0) return 2;
        if (a[0] == "info") { Json.WriteFile(InfoFile, Info()); return 0; }
        if (a[0] == "stop")
        {
            EventWaitHandle e;
            if (EventWaitHandle.TryOpenExisting(StopName, out e)) using (e) e.Set();
            return 0;
        }
        if (a[0] != "run" || a.Length < 2) return 2;
        string tool = a[1], target = a.Length > 2 ? a[2].Trim() : "";
        if (tool == "calc" && !System.Text.RegularExpressions.Regex.IsMatch(target, @"\A[0-9A-Fa-f.:/ ]{0,90}\z")) { Write(tool, target, "failed", new List<string> { "Not an address or a network: " + target }); return 2; }
        if (NeedTarget.Contains(tool) && !TargetOk(target)) { Write(tool, target, "failed", new List<string> { "Not a host name or an address: " + target }); return 2; }
        return Run(tool, target);
    }

    // a host name, an IPv4 or IPv6 address; never something a program could take for an option
    public static bool TargetOk(string t) { return t.Length > 0 && t.Length <= 253 && !t.StartsWith("-") && Regex.IsMatch(t, @"\A[A-Za-z0-9.:\-_\[\]]+\z"); }

    // ---------------------------------------------------------------- output
    static readonly object gate = new object();
    static List<string> lines = new List<string>();
    static string runTool, runTarget;
    static DateTime written;
    static ManualResetEvent stop;

    static bool Stopped { get { return stop.WaitOne(0); } }

    static void Say(string line)
    {
        lock (gate)
        {
            lines.Add(line);
            if (lines.Count > 1500) lines.RemoveRange(0, lines.Count - 1500);
            if (DateTime.UtcNow - written > TimeSpan.FromMilliseconds(200)) Flush("running");
        }
    }

    static void Flush(string state) { lock (gate) { Write(runTool, runTarget, state, lines); written = DateTime.UtcNow; } }

    static void Write(string tool, string target, string state, List<string> text)
    {
        var o = new Dictionary<string, object> { { "tool", tool }, { "target", target }, { "state", state }, { "text", string.Join("\n", text) }, { "at", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) } };
        for (int i = 0; i < 5; i++) try { Json.WriteFile(RunFile, o); return; } catch (IOException) { Thread.Sleep(20); }
    }

    static int Run(string tool, string target)
    {
        // one at a time: a new one ends the one before
        using (var e = new EventWaitHandle(false, EventResetMode.ManualReset, StopName))
        {
            e.Set();
            Thread.Sleep(150);
            e.Reset();
        }
        bool created;
        using (var one = new Mutex(false, @"Local\MadomakaseHelper.NetTools.Run"))
        using (stop = new ManualResetEvent(false))
        using (var outside = new EventWaitHandle(false, EventResetMode.ManualReset, StopName, out created))
        {
            try { if (!one.WaitOne(3000)) return 1; } catch (AbandonedMutexException) { }
            var watch = ThreadPool.RegisterWaitForSingleObject(outside, delegate { stop.Set(); }, null, Timeout.Infinite, true);
            runTool = tool; runTarget = target;
            Flush("running");
            string state = "done";
            try
            {
                switch (tool)
                {
                    case "ping": PingHost(target); break;
                    case "trace": Trace(target); break;
                    case "dns": Lookup(target); break;
                    case "whois": Whois(target); break;
                    case "ports": Ports(target); break;
                    case "devices": Devices(); break;
                    case "speed": Speed(); break;
                    case "connections": Connections(); break;
                    case "public": Public(); break;
                    case "wifi": RunProgram(Path.Combine(Environment.SystemDirectory, "netsh.exe"), "wlan show interfaces"); break;
                    case "adapters": Adapters(); break;
                    case "calc": Calc(target); break;
                    case "flushdns": Say(DnsFlushResolverCache() ? "The DNS cache of this PC is empty now." : "Windows did not empty the DNS cache."); break;
                    default: Say("Unknown tool: " + tool); state = "failed"; break;
                }
                if (Stopped) { Say("Stopped."); state = "stopped"; }
            }
            catch (Exception ex) { Say("Error: " + (ex.InnerException ?? ex).Message); state = "failed"; }
            watch.Unregister(null);
            Flush(state);
            one.ReleaseMutex();
        }
        return 0;
    }

    // ---------------------------------------------------------------- this PC
    static Dictionary<string, object> Info()
    {
        var nic = MainAdapter();
        var info = new Dictionary<string, object> { { "adapter", "" }, { "local", "" }, { "gateway", "" }, { "dns", "" }, { "type", "" } };
        if (nic == null) return info;
        var ip = nic.GetIPProperties();
        info["adapter"] = nic.Name;
        info["type"] = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "Wi-Fi" : nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? "Ethernet" : nic.NetworkInterfaceType.ToString();
        info["local"] = string.Join(", ", ip.UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork).Select(u => u.Address + "/" + u.PrefixLength)
            .Concat(ip.UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetworkV6 && !u.Address.IsIPv6LinkLocal && u.SuffixOrigin != SuffixOrigin.Random).Take(1).Select(u => u.Address.ToString())));
        info["gateway"] = string.Join(", ", ip.GatewayAddresses.Select(g => g.Address).Where(g => !g.Equals(IPAddress.Any) && !g.IsIPv6LinkLocal).OrderBy(g => g.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).Select(g => g.ToString()).Distinct());
        info["dns"] = string.Join(", ", ip.DnsAddresses.Where(d => !d.IsIPv6SiteLocal).OrderBy(d => d.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).Select(d => d.ToString()).Distinct().Take(3));
        return info;
    }

    // the adapter with the default route
    static NetworkInterface MainAdapter()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .OrderByDescending(n => n.GetIPProperties().GatewayAddresses.Any(g => !g.Address.Equals(IPAddress.Any) && g.Address.AddressFamily == AddressFamily.InterNetwork))
            .ThenBy(n => n.NetworkInterfaceType == NetworkInterfaceType.Tunnel ? 1 : 0)
            .FirstOrDefault();
    }

    static void Adapters()
    {
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(x => x.NetworkInterfaceType != NetworkInterfaceType.Loopback).OrderByDescending(x => x.OperationalStatus == OperationalStatus.Up))
        {
            var ip = n.GetIPProperties();
            Say(n.Name + "  (" + n.Description + ")");
            Say("  " + n.OperationalStatus + ", " + n.NetworkInterfaceType + (n.Speed > 0 && n.OperationalStatus == OperationalStatus.Up ? ", " + Rate(n.Speed) : "") + ", MAC " + Mac(n.GetPhysicalAddress().GetAddressBytes()));
            foreach (var u in ip.UnicastAddresses) Say("  address  " + u.Address + (u.Address.AddressFamily == AddressFamily.InterNetwork ? "/" + u.PrefixLength : ""));
            foreach (var g in ip.GatewayAddresses) Say("  gateway  " + g.Address);
            foreach (var d in ip.DnsAddresses) Say("  DNS      " + d);
            try { if (n.Supports(NetworkInterfaceComponent.IPv4) && ip.GetIPv4Properties() != null) Say("  DHCP     " + (ip.GetIPv4Properties().IsDhcpEnabled ? "yes" : "no")); } catch { }
            Say("");
        }
    }

    static string Mac(byte[] b) { return b.Length == 0 ? "-" : string.Join(":", b.Select(x => x.ToString("X2"))); }
    static string Rate(long bits) { return bits >= 1000000000 ? (bits / 1e9).ToString("0.#", CultureInfo.CurrentCulture) + " Gbit/s" : (bits / 1e6).ToString("0", CultureInfo.CurrentCulture) + " Mbit/s"; }

    // ---------------------------------------------------------------- subnet calculator
    static void Calc(string input)
    {
        var parts = Regex.Split(input.Trim(), @"\s+").Where(x => x != "").ToList();
        if (parts.Count == 0)
        {
            // this PC's own network
            var nic = MainAdapter();
            var u = nic == null ? null : nic.GetIPProperties().UnicastAddresses.FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork);
            if (u == null) { Say("Type an address with its size, e.g. 192.168.1.10/24 or fd42::/48"); return; }
            parts.Add(u.Address + "/" + u.PrefixLength);
            Say("This PC's network:");
        }
        // "a.b.c.d/n", "a.b.c.d m.m.m.m", "a.b.c.d" (by its class), then perhaps "/n" to split into
        string first = parts[0];
        int prefix = -1, split = -1;
        int slash = first.IndexOf('/');
        if (slash >= 0) { if (!int.TryParse(first.Substring(slash + 1), out prefix)) throw new FormatException("the size after / is no number"); first = first.Substring(0, slash); }
        IPAddress ip;
        if (!IPAddress.TryParse(first, out ip)) throw new FormatException("not an address: " + first);
        foreach (var more in parts.Skip(1))
        {
            IPAddress mask;
            if (more.StartsWith("/") && int.TryParse(more.Substring(1), out split)) continue;
            if (prefix < 0 && IPAddress.TryParse(more, out mask) && mask.AddressFamily == AddressFamily.InterNetwork) { prefix = MaskLength(mask); if (prefix < 0) throw new FormatException(more + " is no netmask: its ones are not in one piece"); continue; }
            throw new FormatException("not understood: " + more);
        }
        if (ip.AddressFamily == AddressFamily.InterNetwork) Calc4(ip, prefix, split); else Calc6(ip, prefix < 0 ? 64 : prefix, split);
    }

    static int MaskLength(IPAddress mask)
    {
        uint m = Number(mask);
        int n = 0;
        while (n < 32 && (m & (0x80000000u >> n)) != 0) n++;
        return (n == 32 ? 0xFFFFFFFFu : ~(0xFFFFFFFFu >> n)) == m ? n : -1;
    }

    static uint Number(IPAddress a) { var b = a.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
    static string Dotted(uint n) { return (n >> 24) + "." + (n >> 16 & 255) + "." + (n >> 8 & 255) + "." + (n & 255); }
    static uint Mask(int prefix) { return prefix == 0 ? 0 : 0xFFFFFFFFu << (32 - prefix); }
    static string Bits(uint n, int prefix)
    {
        var s = new StringBuilder();
        for (int i = 0; i < 32; i++) { if (i > 0 && i % 8 == 0) s.Append('.'); if (i == prefix && i % 8 != 0) s.Append('|'); s.Append((n >> (31 - i) & 1) == 1 ? '1' : '0'); }
        return s.ToString();
    }

    static void Calc4(IPAddress ip, int prefix, int split)
    {
        uint a = Number(ip);
        if (prefix < 0) { prefix = a >> 24 < 128 ? 8 : a >> 24 < 192 ? 16 : 24; Say("No size given: the class of the address, /" + prefix + "."); }
        if (prefix > 32) throw new FormatException("an IPv4 network is /0 to /32");
        uint mask = Mask(prefix), net = a & mask, last = net | ~mask;
        long size = 1L << (32 - prefix);
        Say("Address       " + Dotted(a) + "/" + prefix);
        Say("Netmask       " + Dotted(mask) + "   (/" + prefix + ", wildcard " + Dotted(~mask) + ")");
        Say("Network       " + Dotted(net) + "/" + prefix);
        if (prefix == 32) Say("Host          only " + Dotted(a));
        else if (prefix == 31) Say("Hosts         " + Dotted(net) + " and " + Dotted(last) + "   (2, a point-to-point link)");
        else
        {
            Say("Broadcast     " + Dotted(last));
            Say("Hosts         " + Dotted(net + 1) + " - " + Dotted(last - 1) + "   (" + (size - 2).ToString("N0", CultureInfo.CurrentCulture) + ")");
        }
        Say("Addresses     " + size.ToString("N0", CultureInfo.CurrentCulture));
        Say("Kind          " + Kind4(a));
        Say("");
        Say("In bits (network | host)");
        Say("  address     " + Bits(a, prefix));
        Say("  netmask     " + Bits(mask, prefix));
        Say("  hex         " + a.ToString("X8") + "   netmask " + mask.ToString("X8"));
        if (split < 0) return;
        if (split <= prefix || split > 32) { Say(""); Say("To split it, the second size must be larger than /" + prefix + " and at most /32."); return; }
        long count = 1L << (split - prefix), each = 1L << (32 - split);
        Say("");
        Say("Into /" + split + ": " + count.ToString("N0", CultureInfo.CurrentCulture) + " networks of " + each.ToString("N0", CultureInfo.CurrentCulture) + " addresses" + (split <= 30 ? " (" + (each - 2).ToString("N0", CultureInfo.CurrentCulture) + " hosts each)" : ""));
        for (long i = 0; i < Math.Min(count, 256); i++)
        {
            uint s = (uint)(net + i * each), e = (uint)(s + each - 1);
            Say("  " + (Dotted(s) + "/" + split).PadRight(20) + (split <= 30 ? Dotted(s + 1) + " - " + Dotted(e - 1) + "   broadcast " + Dotted(e) : Dotted(s) + " - " + Dotted(e)));
        }
        if (count > 256) Say("  ... and " + (count - 256).ToString("N0", CultureInfo.CurrentCulture) + " more");
    }

    static string Kind4(uint a)
    {
        Func<string, int, bool> In = (n, p) => (a & Mask(p)) == Number(IPAddress.Parse(n));
        if (In("10.0.0.0", 8) || In("172.16.0.0", 12) || In("192.168.0.0", 16)) return "private (RFC 1918), not on the internet";
        if (In("100.64.0.0", 10)) return "shared by a provider (CGNAT, RFC 6598)";
        if (In("127.0.0.0", 8)) return "loopback: this computer itself";
        if (In("169.254.0.0", 16)) return "link-local: no DHCP answered";
        if (In("224.0.0.0", 4)) return "multicast";
        if (In("192.0.2.0", 24) || In("198.51.100.0", 24) || In("203.0.113.0", 24)) return "documentation (examples)";
        if (In("0.0.0.0", 8)) return "this network (0.0.0.0/8)";
        if (In("240.0.0.0", 4)) return a == 0xFFFFFFFFu ? "broadcast" : "reserved";
        return "public";
    }

    static void Calc6(IPAddress ip, int prefix, int split)
    {
        if (prefix < 0 || prefix > 128) throw new FormatException("an IPv6 network is /0 to /128");
        var b = ip.GetAddressBytes();
        var start = (byte[])b.Clone(); var end = (byte[])b.Clone();
        for (int i = 0; i < 128; i++)
            if (i >= prefix) { start[i / 8] &= (byte)~(0x80 >> (i % 8)); end[i / 8] |= (byte)(0x80 >> (i % 8)); }
        Say("Address       " + ip + "/" + prefix);
        Say("Network       " + new IPAddress(start) + "/" + prefix);
        Say("First         " + new IPAddress(start));
        Say("Last          " + new IPAddress(end));
        Say("Addresses     2^" + (128 - prefix) + (128 - prefix <= 62 ? " = " + (1L << (128 - prefix)).ToString("N0", CultureInfo.CurrentCulture) : ""));
        Say("Kind          " + Kind6(b));
        if (prefix <= 64 && prefix % 4 == 0) Say("Networks /64  2^" + (64 - prefix) + (64 - prefix <= 62 ? " = " + (1L << (64 - prefix)).ToString("N0", CultureInfo.CurrentCulture) : "") + " (one /64 is the usual size of one network)");
        if (split < 0) return;
        if (split <= prefix || split > 128) { Say(""); Say("To split it, the second size must be larger than /" + prefix + " and at most /128."); return; }
        int bits = split - prefix;
        Say("");
        Say("Into /" + split + ": 2^" + bits + " networks" + (bits > 4 ? ", the first 16:" : ":"));
        for (long i = 0; i < Math.Min(1L << Math.Min(bits, 20), 16); i++)
        {
            var s = (byte[])start.Clone();
            // the number i in the bits from prefix to split
            for (int k = 0; k < bits && k < 62; k++)
                if ((i >> (bits - 1 - k) & 1) == 1) { int bit = prefix + k; s[bit / 8] |= (byte)(0x80 >> (bit % 8)); }
            Say("  " + new IPAddress(s) + "/" + split);
        }
    }

    static string Kind6(byte[] b)
    {
        if (b.All(x => x == 0)) return "unspecified (::)";
        if (b.Take(15).All(x => x == 0) && b[15] == 1) return "loopback: this computer itself";
        if ((b[0] & 0xFE) == 0xFC) return "unique local (ULA, fc00::/7): private, not on the internet";
        if (b[0] == 0xFE && (b[1] & 0xC0) == 0x80) return "link-local (fe80::/10): only on this link";
        if (b[0] == 0xFF) return "multicast";
        if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8) return "documentation (2001:db8::/32)";
        if ((b[0] & 0xE0) == 0x20) return "global: on the internet";
        return "reserved";
    }

    // ---------------------------------------------------------------- ping, traceroute
    static IPAddress Resolve(string target)
    {
        IPAddress ip;
        if (IPAddress.TryParse(target.Trim('[', ']'), out ip)) return ip;
        var all = System.Net.Dns.GetHostAddresses(target);
        return all.FirstOrDefault(x => x.AddressFamily == AddressFamily.InterNetwork) ?? all.First();
    }

    static void PingHost(string target)
    {
        var ip = Resolve(target);
        Say("Ping " + target + (ip.ToString() != target ? " [" + ip + "]" : "") + ", 10 times");
        var times = new List<long>();
        int sent = 0;
        using (var p = new System.Net.NetworkInformation.Ping())
            for (int i = 0; i < 10 && !Stopped; i++)
            {
                sent++;
                var r = p.Send(ip, 2000);
                if (r.Status == IPStatus.Success) { times.Add(r.RoundtripTime); Say("Reply from " + r.Address + ": " + r.RoundtripTime + " ms" + (r.Options != null ? ", TTL " + r.Options.Ttl : "")); }
                else Say(Status(r.Status));
                if (i < 9) stop.WaitOne(1000);
            }
        Say("");
        Say(times.Count + " of " + sent + " answered (" + (sent - times.Count) * 100 / Math.Max(1, sent) + " % lost)" + (times.Count > 0 ? ": min " + times.Min() + " ms, average " + (long)times.Average() + " ms, max " + times.Max() + " ms" : ""));
    }

    static string Status(IPStatus s)
    {
        switch (s)
        {
            case IPStatus.TimedOut: return "No answer (timed out)";
            case IPStatus.DestinationHostUnreachable: return "Host unreachable";
            case IPStatus.DestinationNetworkUnreachable: return "Network unreachable";
            case IPStatus.TtlExpired: return "TTL expired on the way";
            default: return s.ToString();
        }
    }

    static void Trace(string target)
    {
        var ip = Resolve(target);
        Say("Route to " + target + (ip.ToString() != target ? " [" + ip + "]" : "") + ", at most 30 hops");
        var names = new Dictionary<string, Task<string>>();
        using (var p = new System.Net.NetworkInformation.Ping())
            for (int ttl = 1; ttl <= 30 && !Stopped; ttl++)
            {
                var ms = new List<string>();
                IPAddress at = null;
                bool reached = false;
                for (int i = 0; i < 3 && !Stopped; i++)
                {
                    var sw = Stopwatch.StartNew();
                    var r = p.Send(ip, 1500, new byte[32], new PingOptions(ttl, true));
                    if (r.Status == IPStatus.Success || r.Status == IPStatus.TtlExpired) { at = r.Address; ms.Add(Math.Max(1, sw.ElapsedMilliseconds) + " ms"); reached |= r.Status == IPStatus.Success; }
                    else ms.Add("*");
                }
                string name = "";
                if (at != null)
                {
                    var t = Task.Run(() => { try { return System.Net.Dns.GetHostEntry(at).HostName; } catch { return ""; } });
                    if (t.Wait(1500) && t.Result != "" && t.Result != at.ToString()) name = "  " + t.Result;
                }
                Say(ttl.ToString().PadLeft(2) + "  " + string.Join("  ", ms.Select(x => x.PadLeft(7))) + "  " + (at == null ? "no answer" : at + name));
                if (reached) { Say("Reached."); return; }
            }
    }

    // ---------------------------------------------------------------- DNS
    [DllImport("dnsapi.dll", CharSet = CharSet.Unicode, EntryPoint = "DnsQuery_W")] static extern int DnsQuery(string name, ushort type, uint options, IntPtr extra, out IntPtr results, IntPtr reserved);
    [DllImport("dnsapi.dll")] static extern bool DnsFlushResolverCache();
    [DllImport("dnsapi.dll")] static extern void DnsRecordListFree(IntPtr list, int type);

    static void Lookup(string target)
    {
        IPAddress ip;
        if (IPAddress.TryParse(target.Trim('[', ']'), out ip))
        {
            Say("Name of " + ip + ":");
            string arpa = ip.AddressFamily == AddressFamily.InterNetwork ? string.Join(".", ip.GetAddressBytes().Reverse()) + ".in-addr.arpa"
                : string.Join(".", ip.GetAddressBytes().SelectMany(b => new[] { b >> 4, b & 15 }).Reverse().Select(n => n.ToString("x"))) + ".ip6.arpa";
            if (!Query(arpa, 12)) Say("  none");
            return;
        }
        Say("DNS records of " + target + " (this PC's DNS server: " + (Info()["dns"] as string) + ")");
        foreach (var t in new[] { new { T = (ushort)1, N = "A" }, new { T = (ushort)28, N = "AAAA" }, new { T = (ushort)5, N = "CNAME" }, new { T = (ushort)15, N = "MX" }, new { T = (ushort)2, N = "NS" }, new { T = (ushort)16, N = "TXT" } })
        {
            if (Stopped) return;
            Say(t.N);
            if (!Query(target, t.T)) Say("  -");
        }
    }

    // the records of one type; DNS_RECORD: next, name, type, data length, flags, TTL, reserved, then the data (x64 and x86)
    static bool Query(string name, ushort type)
    {
        IntPtr list;
        if (DnsQuery(name, type, 0x8 /* DNS_QUERY_BYPASS_CACHE */, IntPtr.Zero, out list, IntPtr.Zero) != 0) return false;
        bool any = false;
        try
        {
            int p = IntPtr.Size, data = p * 2 + 16;
            for (IntPtr r = list; r != IntPtr.Zero; r = Marshal.ReadIntPtr(r))
            {
                if ((ushort)Marshal.ReadInt16(r, p * 2) != type) continue;
                uint ttl = (uint)Marshal.ReadInt32(r, p * 2 + 8);
                string value;
                switch (type)
                {
                    case 1: { var b = new byte[4]; Marshal.Copy(r + data, b, 0, 4); value = new IPAddress(b).ToString(); break; }
                    case 28: { var b = new byte[16]; Marshal.Copy(r + data, b, 0, 16); value = new IPAddress(b).ToString(); break; }
                    case 15: value = Marshal.ReadInt16(r, data + p) + " " + Marshal.PtrToStringUni(Marshal.ReadIntPtr(r, data)); break;
                    case 16:
                        {
                            int n = Marshal.ReadInt32(r, data);
                            var parts = new List<string>();
                            for (int i = 0; i < n; i++) parts.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(r, data + p + i * p)));
                            value = "\"" + string.Join("", parts) + "\"";
                            break;
                        }
                    default: value = Marshal.PtrToStringUni(Marshal.ReadIntPtr(r, data)); break;
                }
                Say("  " + value + "   (TTL " + ttl + " s)");
                any = true;
            }
        }
        finally { DnsRecordListFree(list, 1); }
        return any;
    }

    // ---------------------------------------------------------------- whois
    static void Whois(string target)
    {
        string query = target.Trim('[', ']');
        string server = "whois.iana.org", answer = Ask(server, query);
        // the answer comes without encryption: only a public name is asked next, nothing in the home network
        var refer = Regex.Match(answer, @"(?im)^(?:refer|whois):[ \t]*((?:[a-z0-9][a-z0-9-]{0,62}\.)+[a-z][a-z0-9-]{1,62})[ \t]*\r?$");
        if (refer.Success && !Stopped)
        {
            server = refer.Groups[1].Value;
            Say("From " + server + ":");
            answer = Ask(server, server == "whois.denic.de" ? "-T dn,ace " + query : query);
        }
        else Say("From " + server + ":");
        foreach (var l in answer.Replace("\r", "").Split('\n').Take(400)) Say(l);
    }

    static string Ask(string server, string query)
    {
        using (var c = new TcpClient())
        {
            if (!c.ConnectAsync(server, 43).Wait(8000)) throw new TimeoutException(server + " does not answer");
            c.ReceiveTimeout = 10000;
            var s = c.GetStream();
            var q = Encoding.ASCII.GetBytes(query + "\r\n");
            s.Write(q, 0, q.Length);
            var all = new MemoryStream();
            var buffer = new byte[8192];
            try { for (int n; (n = s.Read(buffer, 0, buffer.Length)) > 0 && all.Length < 400000; ) all.Write(buffer, 0, n); } catch (IOException) { }
            return Encoding.UTF8.GetString(all.ToArray());
        }
    }

    // ---------------------------------------------------------------- ports, devices
    static readonly int[] Common = { 21, 22, 23, 25, 53, 80, 110, 135, 139, 143, 443, 445, 465, 587, 631, 993, 995, 1433, 1883, 3000, 3306, 3389, 5000, 5353, 5432, 5900, 6379, 8000, 8008, 8080, 8443, 8888, 9000, 9100, 27017, 32400, 53317 };

    static string Nmap()
    {
        foreach (var d in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
        {
            string f = Path.Combine(Environment.GetFolderPath(d), "Nmap", "nmap.exe");
            if (File.Exists(f)) return f;
        }
        return null;
    }

    static void Ports(string target)
    {
        string nmap = Nmap();
        if (nmap != null) { Say("nmap, the 100 most used ports:"); RunProgram(nmap, "-T4 -F --open -Pn " + LocalSend.Quote(target)); return; }
        var ip = Resolve(target);
        Say("Open ports of " + target + (ip.ToString() != target ? " [" + ip + "]" : "") + ", the " + Common.Length + " most used (nmap is not installed: a quick check)");
        var open = new List<int>();
        var tasks = Common.Select(port => Task.Run(() =>
        {
            using (var c = new TcpClient(ip.AddressFamily))
                try { if (c.ConnectAsync(ip, port).Wait(1200) && c.Connected) lock (open) open.Add(port); } catch { }
        })).ToArray();
        Task.WaitAll(tasks, 8000);
        foreach (var p in open.OrderBy(x => x)) Say("  " + p.ToString().PadRight(6) + Service(p));
        Say(open.Count == 0 ? "None of them is open." : open.Count + " open.");
    }

    static string Service(int port)
    {
        switch (port)
        {
            case 21: return "FTP"; case 22: return "SSH"; case 23: return "Telnet"; case 25: case 465: case 587: return "mail (SMTP)"; case 53: return "DNS";
            case 80: case 8000: case 8008: case 8080: case 8888: case 3000: case 5000: case 9000: return "web (HTTP)"; case 443: case 8443: return "web (HTTPS)";
            case 110: case 995: return "mail (POP3)"; case 143: case 993: return "mail (IMAP)"; case 135: return "Windows RPC"; case 139: case 445: return "Windows file sharing (SMB)";
            case 631: return "printing (IPP)"; case 9100: return "printing (raw)"; case 1433: return "SQL Server"; case 1883: return "MQTT"; case 3306: return "MySQL";
            case 3389: return "Remote Desktop"; case 5353: return "mDNS"; case 5432: return "PostgreSQL"; case 5900: return "VNC"; case 6379: return "Redis";
            case 27017: return "MongoDB"; case 32400: return "Plex"; case 53317: return "LocalSend";
        }
        return "";
    }

    [DllImport("iphlpapi.dll")] static extern int SendARP(uint dest, uint source, byte[] mac, ref int length);

    // the devices in this PC's network: its /24 asked by ping, then names and hardware addresses
    static void Devices()
    {
        var nic = MainAdapter();
        var mine = nic == null ? null : nic.GetIPProperties().UnicastAddresses.FirstOrDefault(u => u.Address.AddressFamily == AddressFamily.InterNetwork);
        if (mine == null) { Say("No IPv4 network."); return; }
        var b = mine.Address.GetAddressBytes();
        Say("Network scan of " + b[0] + "." + b[1] + "." + b[2] + ".0/24: who answers, then the common ports of each (a minute or two at most)");
        var found = new List<Tuple<IPAddress, long>>();
        var all = Enumerable.Range(1, 254).Select(i => new IPAddress(new[] { b[0], b[1], b[2], (byte)i })).ToList();
        using (var gate = new SemaphoreSlim(48))
        {
            var tasks = all.Select(a => Task.Run(() =>
            {
                gate.Wait();
                try { if (Stopped) return; using (var p = new System.Net.NetworkInformation.Ping()) { var r = p.Send(a, 700); if (r.Status == IPStatus.Success) lock (found) found.Add(Tuple.Create(a, r.RoundtripTime)); } }
                catch { }
                finally { gate.Release(); }
            })).ToArray();
            Task.WaitAll(tasks, 60000);
        }
        if (Stopped) return;
        Say(found.Count + " answered. Their names, hardware addresses and open ports:");
        Say("");
        // per device: name, hardware address, and which of the common ports are open (at most 64 checks at a time)
        using (var gate = new SemaphoreSlim(64))
        {
            var lines = found.OrderBy(f => f.Item1.GetAddressBytes()[3]).Select(f => Task.Run(() =>
            {
                var mac = new byte[6]; int len = 6;
                string m = SendARP(BitConverter.ToUInt32(f.Item1.GetAddressBytes(), 0), 0, mac, ref len) == 0 ? Mac(mac.Take(len).ToArray()) : "";
                string name = "";
                var t = Task.Run(() => { try { return System.Net.Dns.GetHostEntry(f.Item1).HostName; } catch { return ""; } });
                if (t.Wait(2000) && t.Result != f.Item1.ToString()) name = t.Result;
                var open = OpenPorts(f.Item1, gate);
                var text = "  " + f.Item1.ToString().PadRight(16) + (m == "" ? "" : m + "  ") + (f.Item1.Equals(mine.Address) ? "(this PC) " : "") + name;
                return text + "\n" + (open.Count == 0 ? "      no common port open" : "      open: " + string.Join(", ", open.Select(p => p + (Service(p) == "" ? "" : " " + Service(p)))));
            })).ToList();
            foreach (var t in lines) { t.Wait(15000); if (t.IsCompleted) foreach (var l in t.Result.Split('\n')) Say(l); if (Stopped) return; }
        }
        Say("");
        Say("Devices that do not answer ping are missing; nmap -sn finds more.");
    }

    // which of the common ports are open on a device
    static List<int> OpenPorts(IPAddress ip, SemaphoreSlim gate)
    {
        var open = new List<int>();
        var tasks = Common.Select(port => Task.Run(() =>
        {
            gate.Wait();
            try { if (Stopped) return; using (var c = new TcpClient(ip.AddressFamily)) if (c.ConnectAsync(ip, port).Wait(800) && c.Connected) lock (open) open.Add(port); }
            catch { }
            finally { gate.Release(); }
        })).ToArray();
        Task.WaitAll(tasks, 12000);
        return open.OrderBy(p => p).ToList();
    }

    // ---------------------------------------------------------------- the internet
    static HttpWebRequest Request(string url, string method)
    {
        Trusted.Encrypt();
        var r = (HttpWebRequest)WebRequest.Create(url);
        r.Method = method; r.UserAgent = "madomakase"; r.Timeout = r.ReadWriteTimeout = 20000;
        r.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        return r;
    }

    static string Get(string url) { using (var a = Request(url, "GET").GetResponse()) using (var s = new StreamReader(a.GetResponseStream())) return s.ReadToEnd(); }

    static void Public()
    {
        foreach (var u in new[] { new { N = "IPv4", U = "https://1.1.1.1/cdn-cgi/trace" }, new { N = "IPv6", U = "https://[2606:4700:4700::1111]/cdn-cgi/trace" } })
        {
            try
            {
                var t = Get(u.U);
                string ip = Field(t, "ip"), where = Field(t, "loc"), colo = Field(t, "colo");
                string name = "";
                var task = Task.Run(() => { try { return System.Net.Dns.GetHostEntry(ip).HostName; } catch { return ""; } });
                if (task.Wait(2000) && task.Result != ip) name = task.Result;
                Say(u.N + ": " + ip + (name != "" ? "  " + name : ""));
                Say("      country " + where + ", via Cloudflare's " + colo);
            }
            catch { Say(u.N + ": none"); }
        }
    }

    static string Field(string text, string key) { var m = Regex.Match(text, "(?m)^" + key + "=(.*)$"); return m.Success ? m.Groups[1].Value.Trim() : ""; }

    // Cloudflare's speed test: the time to answer, then 25 MB down and 10 MB up
    static void Speed()
    {
        Say("Speed test with Cloudflare (speed.cloudflare.com), about 35 MB:");
        var pings = new List<double>();
        for (int i = 0; i < 8 && !Stopped; i++)
        {
            var sw = Stopwatch.StartNew();
            Get("https://speed.cloudflare.com/__down?bytes=0");
            pings.Add(sw.Elapsed.TotalMilliseconds);
        }
        if (Stopped) return;                                    // not all eight are there
        pings.Sort();
        Say("  Answers in " + pings[pings.Count / 2].ToString("0", CultureInfo.CurrentCulture) + " ms (jitter " + (pings[pings.Count - 2] - pings[1]).ToString("0", CultureInfo.CurrentCulture) + " ms)");
        long size = 25000000, got = 0;
        var down = Stopwatch.StartNew();
        using (var a = Request("https://speed.cloudflare.com/__down?bytes=" + size, "GET").GetResponse())
        using (var s = a.GetResponseStream())
        {
            var buffer = new byte[65536];
            var tick = Stopwatch.StartNew();
            for (int n; (n = s.Read(buffer, 0, buffer.Length)) > 0 && !Stopped; )
            {
                got += n;
                if (tick.ElapsedMilliseconds > 1000) { Say("  down ... " + Mbit(got, down.Elapsed.TotalSeconds)); tick.Restart(); }
            }
        }
        Say("  Download: " + Mbit(got, down.Elapsed.TotalSeconds));
        if (Stopped) return;
        var body = new byte[10000000];
        new Random().NextBytes(body);
        var up = Stopwatch.StartNew();
        var r = Request("https://speed.cloudflare.com/__up", "POST");
        r.ContentType = "application/octet-stream";
        r.ContentLength = body.Length;
        r.AllowWriteStreamBuffering = false;
        using (var s = r.GetRequestStream())
            for (int i = 0; i < body.Length && !Stopped; i += 65536) s.Write(body, i, Math.Min(65536, body.Length - i));
        if (Stopped) return;
        using (r.GetResponse()) { }
        Say("  Upload: " + Mbit(body.Length, up.Elapsed.TotalSeconds));
    }

    static string Mbit(long bytes, double seconds) { return (bytes * 8 / 1e6 / Math.Max(0.001, seconds)).ToString("0.0", CultureInfo.CurrentCulture) + " Mbit/s"; }

    // ---------------------------------------------------------------- connections
    [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int family, int kind, int reserved);

    static void Connections()
    {
        var rows = new List<Tuple<int, string, string, string, int>>();          // state, local, remote, family, pid
        foreach (int family in new[] { 2, 23 })
        {
            int size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, true, family, 5 /* TCP_TABLE_OWNER_PID_ALL */, 0);
            IntPtr t = Marshal.AllocHGlobal(size + 4096);
            try
            {
                size += 4096;
                if (GetExtendedTcpTable(t, ref size, true, family, 5, 0) != 0) continue;
                int n = Marshal.ReadInt32(t), row = family == 2 ? 24 : 56;
                for (int i = 0; i < n; i++)
                {
                    IntPtr r = t + 4 + i * row;
                    if (family == 2)
                    {
                        int state = Marshal.ReadInt32(r);
                        string local = new IPAddress((uint)Marshal.ReadInt32(r, 4)) + ":" + Port(r, 8), remote = new IPAddress((uint)Marshal.ReadInt32(r, 12)) + ":" + Port(r, 16);
                        rows.Add(Tuple.Create(state, local, remote, "", Marshal.ReadInt32(r, 20)));
                    }
                    else
                    {
                        var la = new byte[16]; Marshal.Copy(r, la, 0, 16);
                        var ra = new byte[16]; Marshal.Copy(r + 24, ra, 0, 16);
                        rows.Add(Tuple.Create(Marshal.ReadInt32(r, 48), "[" + new IPAddress(la) + "]:" + Port(r, 20), "[" + new IPAddress(ra) + "]:" + Port(r, 44), "6", Marshal.ReadInt32(r, 52)));
                    }
                }
            }
            finally { Marshal.FreeHGlobal(t); }
        }
        var names = new Dictionary<int, string>();
        Func<int, string> name = pid =>
        {
            string s;
            if (!names.TryGetValue(pid, out s)) { try { using (var p = System.Diagnostics.Process.GetProcessById(pid)) s = p.ProcessName; } catch { s = pid == 0 ? "" : "pid " + pid; } names[pid] = s; }
            return s;
        };
        var established = rows.Where(r => r.Item1 == 5 && !r.Item3.StartsWith("127.") && !r.Item3.StartsWith("[::1]")).OrderBy(r => name(r.Item5)).ToList();
        Say("Connections (" + established.Count + "):");
        foreach (var r in established) Say("  " + name(r.Item5).PadRight(22) + r.Item3.PadRight(30) + "from " + r.Item2);
        var listening = rows.Where(r => r.Item1 == 2).GroupBy(r => r.Item2).Select(g => g.First()).OrderBy(r => name(r.Item5)).ToList();
        Say("");
        Say("Listening (" + listening.Count + "):");
        foreach (var r in listening) Say("  " + name(r.Item5).PadRight(22) + r.Item2);
    }

    static int Port(IntPtr r, int at) { var b = new byte[2]; Marshal.Copy(r + at, b, 0, 2); return b[0] << 8 | b[1]; }

    // ---------------------------------------------------------------- a program of Windows
    // Some write UTF-8 (netsh in newer Windows), some the letters of the old console: read byte by byte, then each line for itself
    static readonly Encoding bytes = Encoding.GetEncoding(28591), utf8 = new UTF8Encoding(false, true);
    static string Letters(string line)
    {
        try { return utf8.GetString(bytes.GetBytes(line)); }
        catch (DecoderFallbackException) { return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage).GetString(bytes.GetBytes(line)); }
    }

    static void RunProgram(string exe, string arguments)
    {
        var i = new ProcessStartInfo(exe, arguments)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = bytes, StandardErrorEncoding = bytes
        };
        using (var p = System.Diagnostics.Process.Start(i))
        {
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) Say(Letters(e.Data)); };
            p.BeginErrorReadLine();
            var w = ThreadPool.RegisterWaitForSingleObject(stop, delegate { try { p.Kill(); } catch { } }, null, Timeout.Infinite, true);
            for (string l; (l = p.StandardOutput.ReadLine()) != null; ) Say(Letters(l).TrimEnd());
            p.WaitForExit();
            w.Unregister(null);
        }
    }
}
