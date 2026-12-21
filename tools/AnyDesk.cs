// AnyDesk: what the bar's AnyDesk widget (WinoAnyDesk.qml) does.
//
//   OmarchyHelper.exe --anydesk state               anydesk.json next to settings.json: is it installed, and the entries
//   OmarchyHelper.exe --anydesk connect <id> [files]  a session, or a file transfer
//   OmarchyHelper.exe --anydesk save <id> <name>    into winomarchy's address book (or another name for one in it)
//   OmarchyHelper.exe --anydesk star <id>           favorite on / off; remove <id>: out of the address book
//   OmarchyHelper.exe --anydesk import              entries from a CSV file
//   OmarchyHelper.exe --anydesk app                 AnyDesk itself
//   OmarchyHelper.exe --anydesk popup               opens or closes the widget's popup, for a shortcut (Ctrl+Shift+F18, see Launcher.cs)
//
// Favorites and recent sessions come from AnyDesk's user.conf, which is only read. The address book of an AnyDesk account
// is on AnyDesk's servers and not open to other programs, so the widget has one of its own: anydesk-book.json.
// Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

static class AnyDesk
{
    sealed class Entry { public string Id = "", Alias = "", Name = ""; public bool Star, Fixed, Book, Recent; }

    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    static string StateFile { get { return Path.Combine(Folder, "anydesk.json"); } }
    static string BookFile { get { return Path.Combine(Folder, "anydesk-book.json"); } }

    public static int Command(string[] a)
    {
        if (a.Length == 0) return 2;
        string id = a.Length > 1 ? Clean(a[1]) : null;
        switch (a[0])
        {
            case "state": State(); return 0;
            case "app": return Run("");
            case "popup": return Popup();
            case "import": return Import();
            case "connect":
                if (id == null) { LayoutToast.Tell("Not an AnyDesk ID", "A number, an alias like name@ad, or an IP address"); return 2; }
                return Run(id + (a.Length > 2 && a[2] == "files" ? " --file-transfer" : ""));
            case "save": return id == null || a.Length < 3 ? 2 : Change(b => Find(b, id).Name = string.Join(" ", a.Skip(2)).Trim());
            case "star": return id == null ? 2 : Change(b => { var e = Find(b, id); e.Star = !e.Star; });
            case "remove": return id == null ? 2 : Change(b => b.RemoveAll(e => e.Id == id));
        }
        return 2;
    }

    // An ID without spaces, an alias or an address; null for anything else. It goes onto a command line: never an option.
    static string Clean(string s)
    {
        s = (s ?? "").Trim();
        if (Regex.IsMatch(s, @"^[0-9][0-9 ]*$")) s = s.Replace(" ", "");
        return Regex.IsMatch(s, @"^[A-Za-z0-9_][A-Za-z0-9_.\-]{0,79}(@[A-Za-z0-9_.\-]{1,60})?$") ? s : null;
    }

    static string Program
    {
        get
        {
            return new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }
                .Select(f => Path.Combine(Environment.GetFolderPath(f), "AnyDesk", "AnyDesk.exe")).FirstOrDefault(File.Exists);
        }
    }

    static int Run(string arguments)
    {
        string exe = Program;
        if (exe == null) { LayoutToast.Tell("AnyDesk is not installed", "anydesk.com"); return 1; }
        try { using (Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) })) return 0; }
        catch (Exception e) { LayoutToast.Tell("AnyDesk did not start", e.Message); return 1; }
    }

    static int Popup()
    {
        bool there = false;
        try
        {
            var l = Json.ReadFile(HelperSettings.LayoutFile);
            there = new[] { "left", "center", "right" }.Any(s => Json.List(Json.Get(l, s)).Contains("anydesk")) && !Json.List(Json.Get(l, "hidden")).Contains("anydesk");
        }
        catch { }
        if (Program == null) { LayoutToast.Tell("AnyDesk is not installed", "anydesk.com"); return 1; }
        if (!there) { LayoutToast.Tell("The AnyDesk widget is off", "On: Settings > Bar"); return 1; }
        WinKeyMask.Press(0x11, 0x10, 0x81);
        return 0;
    }

    // ---------------------------------------------------------------- entries
    // user.conf: ad.roster.items (recent) and ad.roster.favorites, entries "id,alias or id,name,picture" with ; between them
    static List<Entry> Roster(string key)
    {
        var result = new List<Entry>();
        try
        {
            string text;
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AnyDesk", "user.conf");
            if (!File.Exists(file)) return result;
            using (var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(s, Encoding.UTF8)) text = r.ReadToEnd();
            string line = text.Split('\n').FirstOrDefault(l => l.StartsWith(key + "=", StringComparison.Ordinal));
            if (line == null) return result;
            foreach (string item in line.Substring(key.Length + 1).Trim().Split(';'))
            {
                var f = item.Split(',');
                string id = Clean(f[0]);
                if (id == null || result.Any(e => e.Id == id)) continue;
                result.Add(new Entry { Id = id, Alias = f.Length > 1 && f[1] != f[0] ? f[1].Trim() : "", Name = f.Length > 3 ? string.Join(",", f.Skip(2).Take(f.Length - 3)).Trim() : f.Length > 2 ? f[2].Trim() : "" });
            }
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
        return result;
    }

    static List<Entry> Book()
    {
        if (!File.Exists(BookFile)) return new List<Entry>();
        return Json.List(Json.Get(Json.ReadFile(BookFile), "entries"))
            .Select(o => new Entry { Id = Json.Get(o, "id") as string ?? "", Name = Json.Get(o, "name") as string ?? "", Star = Json.Bool(Json.Get(o, "star"), false), Book = true })
            .Where(e => Clean(e.Id) == e.Id).ToList();
    }

    static Entry Find(List<Entry> book, string id)
    {
        var e = book.FirstOrDefault(x => x.Id == id);
        if (e != null) return e;
        var known = Roster("ad.roster.favorites").Concat(Roster("ad.roster.items")).FirstOrDefault(x => x.Id == id);
        e = new Entry { Id = id, Name = known == null ? "" : known.Name, Book = true };
        book.Add(e);
        return e;
    }

    // one at a time: each click is a process of its own. A book that cannot be read is left alone, not written anew.
    static int Change(Action<List<Entry>> what)
    {
        using (var one = new Mutex(false, @"Local\OmarchyHelper.AnyDesk"))
        {
            bool mine = false;
            try
            {
                try { mine = one.WaitOne(5000); } catch (AbandonedMutexException) { mine = true; }
                if (!mine) return 1;
                var book = Book();
                what(book);
                Json.WriteFile(BookFile, new Dictionary<string, object> { { "entries", book.Select(e => (object)new Dictionary<string, object> { { "id", e.Id }, { "name", e.Name }, { "star", e.Star } }).ToList() } });
            }
            catch (Exception e) { LayoutToast.Tell("AnyDesk address book: not saved", e.Message); return 1; }
            finally { if (mine) one.ReleaseMutex(); }
        }
        State();
        return 0;
    }

    static void State()
    {
        var all = new List<Entry>();
        Action<Entry> add = e =>
        {
            var have = all.FirstOrDefault(x => x.Id == e.Id);
            if (have == null) { all.Add(e); return; }
            if (have.Name == "") have.Name = e.Name;
            if (have.Alias == "") have.Alias = e.Alias;
            have.Star |= e.Star; have.Fixed |= e.Fixed; have.Recent |= e.Recent; have.Book |= e.Book;
        };
        try { Book().ForEach(add); } catch { }                            // first: its names count
        foreach (var e in Roster("ad.roster.favorites")) { e.Star = e.Fixed = true; add(e); }
        var recent = Roster("ad.roster.items");
        foreach (var e in recent) { e.Recent = true; add(e); }
        var order = recent.Select(e => e.Id).ToList();
        var sorted = all.OrderBy(e => e.Star ? 0 : e.Recent ? 1 : 2).ThenBy(e => !e.Star && e.Recent ? order.IndexOf(e.Id) : 0).ThenBy(e => e.Name == "" ? e.Id : e.Name, StringComparer.CurrentCultureIgnoreCase);
        Json.WriteFile(StateFile, new Dictionary<string, object>
        {
            { "installed", Program != null },
            { "entries", sorted.Select(e => (object)new Dictionary<string, object> { { "id", e.Id }, { "alias", e.Alias }, { "name", e.Name }, { "star", e.Star }, { "fixed", e.Fixed }, { "book", e.Book }, { "recent", e.Recent } }).ToList() },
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
                using (var d = new OpenFileDialog { Title = "AnyDesk addresses from a CSV file", Filter = "CSV (*.csv;*.txt)|*.csv;*.txt|All files|*.*" }) if (d.ShowDialog(owner) == DialogResult.OK) file = d.FileName;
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
        if (found.Count == 0) { LayoutToast.Tell("No AnyDesk IDs in that file", "A column with IDs or aliases, one with names"); return 1; }
        int added = 0;
        int r = Change(book =>
        {
            foreach (var e in found)
            {
                var have = book.FirstOrDefault(x => x.Id == e.Id);
                if (have == null) { e.Book = true; book.Add(e); added++; } else if (e.Name != "") have.Name = e.Name;
            }
        });
        if (r == 0) LayoutToast.Tell("AnyDesk address book", added + " added, " + (found.Count - added) + " were there already");
        return r;
    }

    // With a header its names say which column is which; without one the IDs are where the numbers or name@ad are.
    static List<Entry> Parse(string text)
    {
        var result = new List<Entry>();
        string first = text.Split('\n')[0];
        char sep = new[] { ';', '\t', ',' }.OrderByDescending(c => first.Count(x => x == c)).First();
        var rows = Rows(text, sep).Where(r => r.Any(c => c.Trim() != "")).ToList();
        if (rows.Count == 0) return result;
        Func<string, bool> address = c => { c = c.Trim(); return Regex.IsMatch(c, @"^[0-9][0-9 ]{7,}$") || Regex.IsMatch(c, @"^[\w.\-]+@[\w.\-]+$") && Clean(c) != null; };
        int id = -1, alias = -1, name = -1;
        if (!rows[0].Any(address))
        {
            var head = rows[0].Select(c => c.Trim().ToLowerInvariant()).ToList();
            id = head.FindIndex(c => Regex.IsMatch(c, @"\b(id|cid|address|adresse|anydesk)\b"));
            alias = head.FindIndex(c => c.Contains("alias"));
            name = head.FindIndex(c => Regex.IsMatch(c, @"name|label|bezeichnung|description|comment|kommentar") && !c.Contains("alias"));
            rows.RemoveAt(0);
        }
        foreach (var r in rows)
        {
            Func<int, string> at = i => i >= 0 && i < r.Count ? r[i].Trim() : "";
            string who = at(id) != "" ? at(id) : at(alias);
            if (who == "") who = r.FirstOrDefault(address) ?? "";
            string clean = Clean(who);
            if (clean == null || result.Any(e => e.Id == clean)) continue;
            string label = name >= 0 ? at(name) : r.Select(c => c.Trim()).FirstOrDefault(c => c != "" && c != who.Trim() && !address(c)) ?? "";
            result.Add(new Entry { Id = clean, Name = label });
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