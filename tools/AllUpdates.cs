// AllUpdates: what mado update finds and installs: madomakase itself, the programs winget knows, and Windows.
//
// Looking needs no admin rights and changes nothing. winget only prints a table in the language of Windows, so it is read from
// the right: source, new version, old version, ID. Windows is asked through its own Windows Update agent, with the settings of
// this PC. Installing its updates needs admin rights: Install-WindowsUpdates.ps1, one question for all of them.
// Extra: only by its own number, never with "all": drivers, optional updates, new versions of Windows.
// Only for the command mado. C# 5 / .NET Framework 4.5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

public static class AllUpdates
{
    public const string Self = "madomakase", Programs = "programs", Windows = "windows";

    public sealed class Item
    {
        public string Kind, Id, Name, From = "", To = "", Source = "", Note = "";
        public bool Extra;
        // the one that shows this text may close while it is replaced: these come last
        public bool Terminal { get { return Kind == Programs && Terminals.Contains(Id); } }
    }
    static readonly string[] Terminals = { "Microsoft.WindowsTerminal", "Microsoft.PowerShell", "Alacritty.Alacritty" };
    // madomakase brings these in the versions it was tested with
    static readonly string[] Ours = { "glzr-io.glazewm", "AmN.yasb", "Flow-Launcher.Flow-Launcher" };

    // wrong: what could not be asked, and why
    public static List<Item> Look(ICollection<string> kinds, Dictionary<string, string> wrong)
    {
        var found = new Dictionary<string, List<Item>>();
        var all = new Dictionary<string, Func<List<Item>>> { { Self, LookSelf }, { Programs, LookPrograms }, { Windows, LookWindows } };
        var work = new Dictionary<string, Thread>();
        foreach (string k in kinds)
        {
            string kind = k;
            var t = new Thread(() =>
            {
                List<Item> some = null; string why = null;
                try { some = all[kind](); } catch (Exception e) { why = e.Message; }
                lock (found) { if (some != null) found[kind] = some; else wrong[kind] = why; }
            }) { IsBackground = true };
            t.Start();
            work[kind] = t;
        }
        var end = DateTime.UtcNow.AddMinutes(4);                          // Windows can take minutes when it has not looked for long
        foreach (var w in work)
            if (!w.Value.Join(Math.Max(1, (int)(end - DateTime.UtcNow).TotalMilliseconds))) lock (found) wrong[w.Key] = Lang.X("No answer. Try again later");
        lock (found) return new[] { Self, Programs, Windows }.Where(found.ContainsKey).SelectMany(k => found[k]).ToList();
    }

    static List<Item> LookSelf()
    {
        Updates.Check();
        var l = new List<Item>();
        if (Updates.Available) l.Add(new Item { Kind = Self, Id = Self, Name = Self, From = Updates.Installed, To = Newest });
        return l;
    }
    public static string Newest { get { return Updates.Brave ? Updates.Branch + " " + (Updates.DevCommit.Length > 7 ? Updates.DevCommit.Substring(0, 7) : "?") : Updates.Latest; } }

    // "a", or numbers of the list: "1 3, 5-7". null: something in it does not fit
    public static List<Item> Pick(string typed, List<Item> all)
    {
        var take = new HashSet<Item>();
        foreach (string w in Regex.Replace(typed.ToLowerInvariant(), @"\s*-\s*", "-").Split(new[] { ' ', ',', ';', '\t' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (w == "a" || w == "all" || w == "alle") { foreach (var i in all.Where(i => !i.Extra)) take.Add(i); continue; }
            if (w == "n" || w == "no" || w == "nein" || w == "0") { if (typed.Trim().Length == w.Length) return new List<Item>(); return null; }
            var m = Regex.Match(w, @"\A(\d{1,4})(?:-(\d{1,4}))?\z");
            if (!m.Success) return null;
            int from = int.Parse(m.Groups[1].Value), to = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : from;
            if (from < 1 || to < from || to > all.Count) return null;
            for (int n = from; n <= to; n++) take.Add(all[n - 1]);
        }
        return all.Where(take.Contains).ToList();
    }

    // ---------------------------------------------------------------- winget
    // names come from outside: nothing in them may move the cursor or colour the terminal
    static string Plain(string s) { return Regex.Replace(s ?? "", @"[\p{Cc}\p{Cf}]", "").Trim(); }

    static int Winget(string with, int seconds, out string text)
    {
        var start = new ProcessStartInfo(Extras.Winget, with + " --accept-source-agreements --disable-interactivity") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
        using (var p = Process.Start(start))
        {
            var read = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(seconds * 1000)) { try { p.Kill(); } catch { } throw new InvalidOperationException(Lang.X("winget does not answer")); }
            text = read.Wait(3000) ? read.Result : "";                    // an installer that goes on may hold it open
            return p.ExitCode;
        }
    }

    static List<Item> LookPrograms()
    {
        string text;
        int code = Winget("upgrade", 180, out text);
        var l = Read(text);
        // -1978335212 and -1978335189: nothing found, nothing newer
        if (l.Count == 0 && code != 0 && code != -1978335212 && code != -1978335189) throw new InvalidOperationException("winget: 0x" + code.ToString("X8"));
        return l.Where(i => !Ours.Contains(i.Id, StringComparer.OrdinalIgnoreCase)).ToList();
    }

    // A second table holds programs that winget leaves alone unless they are named: those that look after their updates themselves
    public static List<Item> Read(string text)
    {
        var l = new List<Item>();
        int table = 0;
        foreach (string raw in (text ?? "").Split('\n'))
        {
            string line = Plain(raw.Substring(raw.TrimEnd('\r').LastIndexOf('\r') + 1));          // what it wrote over: a spinner
            if (Regex.IsMatch(line, "^-{10,}$")) { table++; continue; }
            if (table == 0) continue;
            string source = "";
            var s = Regex.Match(line, @"\s(winget|msstore|winget-font)$");
            if (s.Success) { source = s.Groups[1].Value; line = line.Substring(0, s.Index).TrimEnd(); }
            var m = Regex.Match(line, @"^(.*\S)\s+([\p{L}\p{N}][\p{L}\p{N}._+-]*)\s+((?:[<>] )?\S+)\s+(\S+)$");
            if (!m.Success || !m.Groups[2].Value.Contains(".") && source != "msstore") continue;
            string id = m.Groups[2].Value;
            if (l.Any(i => i.Id == id)) continue;
            l.Add(new Item { Kind = Programs, Id = id, Name = m.Groups[1].Value, From = m.Groups[3].Value, To = m.Groups[4].Value, Source = source, Extra = table > 1, Note = table > 1 ? "updates itself" : "" });
        }
        return l;
    }

    // null: done. restart: it is only finished after one
    public static string InstallProgram(Item i, ref bool restart)
    {
        string text;
        int code = Winget("upgrade --id " + i.Id + " --exact" + (i.Source == "" ? "" : " --source " + i.Source) + " --silent --accept-package-agreements", 3600, out text);
        switch (unchecked((uint)code))
        {
            case 0: return null;
            case 0x8A150109: restart = true; return null;
            case 0x8A15010A: restart = true; return Lang.X("Restart Windows first, then try again");
            case 0x8A150101: case 0x8A150103: case 0x8A150111: return Lang.X("It is running. Close it and try again");
            case 0x8A15010C: return Lang.X("It was cancelled");
            case 0x8A15002B: return Lang.X("winget found no update that fits how it was installed");
            default: return "winget: 0x" + code.ToString("X8");
        }
    }

    // ---------------------------------------------------------------- Windows
    const string Upgrades = "3689bdc8-b205-4af4-8d4a-a63924c5e9d5", Definitions = "e0789628-ce08-4437-be74-2495b842f43b";

    static List<Item> LookWindows()
    {
        if (WindowsUpdates.Now == "off") throw new InvalidOperationException(Lang.X("Updates are switched off, so this PC gets no security updates. Settings > Windows Update switches them on again"));
        int wait = WindowsUpdates.Later;
        var l = new List<Item>();
        try
        {
            dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session", true));
            session.ClientApplicationID = Self;
            dynamic all = session.CreateUpdateSearcher().Search("IsInstalled=0 and IsHidden=0").Updates;
            for (int n = 0; n < (int)all.Count; n++)
            {
                dynamic u = all.Item(n);
                var i = new Item { Kind = Windows, Id = (string)u.Identity.UpdateID + "." + (int)u.Identity.RevisionNumber, Name = Plain((string)u.Title) };
                if (!Regex.IsMatch(i.Id, @"\A[0-9a-fA-F-]{36}\.[0-9]+\z")) continue;
                var kinds = new List<string>();
                for (int c = 0; c < (int)u.Categories.Count; c++) kinds.Add(((string)u.Categories.Item(c).CategoryID).ToLowerInvariant());
                if ((int)u.Type == 2) { if (!WindowsUpdates.Drivers) continue; i.Note = "driver"; }
                else if (kinds.Contains(Upgrades)) i.Note = "new version of Windows";
                else if ((bool)u.BrowseOnly) i.Note = "optional";
                // the Recommended profile lets others try them first
                else if (wait > 0 && !kinds.Contains(Definitions) && (DateTime.UtcNow - (DateTime)u.LastDeploymentChangeTime).TotalDays < wait) i.Note = string.Format(Lang.X("younger than {0} days"), wait);
                i.Extra = i.Note != "";
                l.Add(i);
            }
        }
        catch (System.Runtime.InteropServices.COMException e) { throw new InvalidOperationException("Windows Update: 0x" + e.ErrorCode.ToString("X8")); }
        return l;
    }

    // One question for admin rights. said: a line whenever it goes on. Returns what went wrong, by ID
    public static Dictionary<string, string> InstallWindows(List<Item> some, Action<string> said, ref bool restart)
    {
        int code = 1;
        Exception fault = null;
        string before = Work, last = before;
        var run = new Thread(() =>
        {
            try { code = Elevated.Code(Path.Combine(Sys.HelperDir, "Install-WindowsUpdates.ps1"), "", 3 * 3600 * 1000, new Dictionary<string, string> { { "-Ids", string.Join(",", some.Select(i => i.Id)) } }); }
            catch (Exception e) { fault = e; }
        });
        run.Start();
        while (!run.Join(500))
        {
            string now = Work;
            if (now == last) continue;
            last = now;
            var m = Regex.Match(now, @"\A\d+ (load|install) (\S+)\z");
            var i = m.Success ? some.FirstOrDefault(x => x.Id == m.Groups[2].Value) : null;
            if (i != null) said(string.Format(Lang.X(m.Groups[1].Value == "load" ? "Fetching {0}" : "Installing {0}"), i.Name));
        }
        if (fault != null) throw new InvalidOperationException(fault.Message);
        if (code == Elevated.Declined) throw new InvalidOperationException(Lang.X("Admin rights were declined"));
        if (code == Elevated.Slow) throw new InvalidOperationException(Lang.X("It takes long and goes on in the background"));
        var wrong = new Dictionary<string, string>();
        var end = Regex.Match(Work, @"\A\d+ done (.*)\z");
        if (Work == before || !end.Success) throw new InvalidOperationException("Windows Update: " + code);
        var results = end.Groups[1].Value.Split(' ').Select(x => x.Split('=')).Where(x => x.Length == 2).ToDictionary(x => x[0], x => x[1]);
        if (results.ContainsKey("error")) throw new InvalidOperationException("Windows Update: " + results["error"]);
        foreach (var i in some)
        {
            string how;
            if (!results.TryGetValue(i.Id.ToLowerInvariant(), out how)) wrong[i.Id] = Lang.X("Windows no longer offers it");
            else if (how != "ok") wrong[i.Id] = how;
        }
        restart |= results.ContainsKey("restart");
        return wrong;
    }
    // what the script says about itself; the time in front makes two runs different
    static string Work { get { using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\madomakase")) return k == null ? "" : k.GetValue("UpdatesWork") as string ?? ""; } }
}
