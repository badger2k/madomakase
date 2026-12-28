// IcsFile: the events and tasks of an .ics file, or of a .zip with some, as Google gives them, each one as the server wants it; and many of
// them as one text. For the copies, the export and the import (CalendarBackup.cs, CalendarExport.cs), and for the console of madomakase-server,
// which takes this file from here. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

public sealed class IcsFile
{
    const long MostBytes = 60000000;
    readonly Dictionary<string, List<string>> zones = new Dictionary<string, List<string>>();
    // by kind and UID ("VEVENT 1234"): the moved ones of a series belong to it
    internal readonly Dictionary<string, List<List<string>>> Items = new Dictionary<string, List<List<string>>>();

    IcsFile() { }
    // No guests: a server could write to all of them otherwise, and an event of last year would be an invitation anew
    public static IcsFile Of(IEnumerable<string> texts)
    {
        var x = new IcsFile();
        foreach (string text in texts)
            foreach (var part in Parts(IcsItem.Unfold(text)))
            {
                if (IcsItem.Is(part[0], "BEGIN:VTIMEZONE")) { x.zones[Zone(part)] = part; continue; }
                string kind = part[0].Trim().Substring(6).ToUpperInvariant(), uid = Value(part, "UID");
                var tidy = Tidy(part);
                if (uid == "") { uid = Hash(string.Join("\n", tidy)); tidy.Insert(1, "UID:" + uid); }
                if (Value(tidy, "DTSTAMP") == "") tidy.Insert(1, "DTSTAMP:" + TaskSync.Utc(TaskSync.Ms(DateTime.Now)));
                List<List<string>> one;
                if (!x.Items.TryGetValue(kind + " " + uid, out one)) x.Items[kind + " " + uid] = one = new List<List<string>>();
                one.Add(tidy);
            }
        return x;
    }

    public IEnumerable<string> Keys { get { return Items.Keys; } }
    public static string UidOf(string key) { return key.Substring(key.IndexOf(' ') + 1); }
    // always the same for the same one, so that a file that is taken over twice does not make it twice
    public static string NameOf(string key) { return Hash(key).Substring(0, 40) + ".ics"; }
    // these, with the time zones they need
    public string Text(IEnumerable<string> keys)
    {
        var lines = keys.SelectMany(k => Items[k]).SelectMany(p => p).ToList();
        var used = lines.SelectMany(l => Regex.Matches(l, @"(?<=;TZID=""?)[^"":;]+").Cast<Match>().Select(m => m.Value)).Distinct().Where(z => zones.ContainsKey(z)).SelectMany(z => zones[z]).ToList();
        return IcsItem.Folded(new[] { "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//madomakase//Import//EN" }.Concat(used).Concat(lines).Concat(new[] { "END:VCALENDAR" }));
    }

    // ---------------------------------------------------------------- one text out of many, and back
    // name: what an app may call the calendar it makes of it
    internal static string Together(IEnumerable<string> texts, string name = "")
    {
        var zones = new Dictionary<string, List<string>>();
        var body = new List<string>();
        foreach (string t in texts)
            foreach (var part in Parts(IcsItem.Unfold(t)))
                if (IcsItem.Is(part[0], "BEGIN:VTIMEZONE")) zones[Zone(part)] = part; else body.AddRange(part);
        return IcsItem.Folded(new[] { "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//madomakase//Backup//EN" }.Concat(name == "" ? new string[0] : new[] { "X-WR-CALNAME:" + name }).Concat(zones.Values.SelectMany(z => z)).Concat(body).Concat(new[] { "END:VCALENDAR" }));
    }

    // the time zones, events and tasks in it, each with all its lines
    internal static IEnumerable<List<string>> Parts(List<string> lines)
    {
        List<string> part = null;
        string end = "";
        foreach (string l in lines)
        {
            if (part == null)
            {
                var m = Regex.Match(l.Trim(), @"\ABEGIN:(VTIMEZONE|VEVENT|VTODO)\z", RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                part = new List<string>(); end = "END:" + m.Groups[1].Value;
            }
            part.Add(l);
            if (IcsItem.Is(l, end)) { yield return part; part = null; }
        }
    }

    internal static string Value(List<string> part, string name) { return part.Where(l => l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase) || l.StartsWith(name + ";", StringComparison.OrdinalIgnoreCase)).Select(l => { var x = Ics.Parse(l); return x == null ? "" : x.Value; }).FirstOrDefault() ?? ""; }
    static string Zone(List<string> part) { return Value(part, "TZID"); }

    static List<string> Tidy(List<string> part)
    {
        var tidy = new List<string>();
        for (int i = 0; i < part.Count; i++)
        {
            if (IcsItem.Is(part[i], "BEGIN:VALARM"))
            {
                int end = part.FindIndex(i, l => IcsItem.Is(l, "END:VALARM"));
                if (end < 0) end = part.Count - 2;
                var alarm = part.Skip(i).Take(end - i + 1).ToList();
                // one that sends e-mails or starts a program is none of ours
                if (Regex.IsMatch(Value(alarm, "ACTION"), @"\A(DISPLAY|AUDIO)\z", RegexOptions.IgnoreCase) && Value(alarm, "TRIGGER") != "") tidy.AddRange(alarm.Where(l => !Regex.IsMatch(l, @"\A(ATTENDEE|ATTACH)[:;]", RegexOptions.IgnoreCase)));
                i = end;
                continue;
            }
            if (!Regex.IsMatch(part[i], @"\A(ATTENDEE|ORGANIZER)[:;]", RegexOptions.IgnoreCase)) tidy.Add(part[i]);
        }
        return tidy;
    }

    static string Hash(string text) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").ToLowerInvariant(); }

    // An .ics file, or the ones in a .zip: read in memory, nothing is unpacked
    // end: only those are read out of a .zip. The console exports calendars and contacts together
    public static List<string> Texts(string file, string end = ".ics")
    {
        file = Trusted.Full((file ?? "").Trim().Trim('"'));
        if (!File.Exists(file)) throw new InvalidOperationException("There is no such file");
        if (new FileInfo(file).Length > MostBytes) throw new InvalidOperationException("The file is too large");
        var all = new List<string>();
        using (var s = File.OpenRead(file))
        {
            bool zip = s.ReadByte() == 'P' && s.ReadByte() == 'K';
            s.Position = 0;
            if (!zip) all.Add(Read(s));
            else
                try
                {
                    using (var z = new ZipArchive(s, ZipArchiveMode.Read))
                        foreach (var e in z.Entries.Where(e => e.FullName.EndsWith(end, StringComparison.OrdinalIgnoreCase)).Take(200)) {
                            using (var x = e.Open()) all.Add(Read(x));
                            if (all.Sum(t => (long)t.Length) > MostBytes) throw new InvalidOperationException("The file is too large");
                        }
                }
                catch (InvalidDataException) { throw new InvalidOperationException("There are no events or tasks in this file"); }
        }
        return all;
    }

    // the size a zip names for a file may be a lie: counted while reading
    static string Read(Stream s)
    {
        var all = new MemoryStream();
        var part = new byte[65536];
        for (int n; (n = s.Read(part, 0, part.Length)) > 0; ) { all.Write(part, 0, n); if (all.Length > MostBytes) throw new InvalidOperationException("The file is too large"); }
        return Encoding.UTF8.GetString(all.ToArray()).TrimStart('\uFEFF');
    }
}
