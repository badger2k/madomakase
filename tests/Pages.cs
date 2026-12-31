// Pages: do the pages of Settings show what counts now? tools\Test-Project.ps1 builds this with all files of mado, which fills the pages
// without showing them, and runs it with its settings in a folder for the test (MADO_TEST). It changes nothing of the PC: the server in
// here does not exist and is never asked, and its key in Credential Manager is not touched. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

static class Pages
{
    static int wrong;
    static void Is(string what, object got, object want)
    {
        if (Equals(got, want)) return;
        wrong++;
        Console.WriteLine(what + ": " + (got ?? "null") + " instead of " + (want ?? "null"));
    }
    const BindingFlags In = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    [STAThread]
    static int Main(string[] a)
    {
        string file = HelperSettings.FilePath;
        // never the real ones
        if (a.Length == 0 || !file.StartsWith(a[0], StringComparison.OrdinalIgnoreCase)) { Console.WriteLine("the settings of this PC would be used: " + file); return 1; }
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        foreach (var t in new Action[] { NoServer, NoPhone, ServerDecides, TheFiles, TasksToo, Working })
            try { t(); } catch (Exception e) { wrong++; Console.WriteLine(t.Method.Name + ": " + (e.InnerException ?? e)); }
        return wrong == 0 ? 0 : 1;
    }

    // the page once more, with the settings as they are now
    static Page Anew(string key, Dictionary<string, object> s)
    {
        HelperSettings.Save(s);
        var p = MadoSettings.Open(key);
        p.GetType().GetMethod("Render", In, null, Type.EmptyTypes, null).Invoke(p, null);
        ThreadPool.Wait(30);
        return p;
    }
    // Content.Rows has only what is visible, and nothing is shown here
    static IEnumerable<Row> Rows(Control c) { foreach (Control k in c.Controls) { var r = k as Row; if (r != null) yield return r; else foreach (var x in Rows(k)) yield return x; } }
    static List<string> Labels(Page p) { return Rows(p).Select(r => r.Text).ToList(); }
    static string Values() { return string.Join("\n", MadoSettings.Of("ai").Where(x => x.Name.StartsWith("secure") || x.Name == "agent").Select(x => x.Name + "=" + x.Value)); }
    static bool Found(string text) { return Finder.Search(text, MainForm.All()).Any(h => h.Page == "ai" && h.Row != null && Lang.X(h.Row).Equals(text, StringComparison.OrdinalIgnoreCase)); }

    static object Server() { return Json.Parse("{\"on\":true,\"name\":\"Test\",\"at\":[\"192.0.2.1:5233\"],\"cert\":\"" + new string('a', 64) + "\",\"who\":\"codex\",\"rules\":{\"net\":\"ai\",\"commands\":false}}"); }

    // Madomakase Server is not public yet: until somebody switches its parts on, nothing says that there is one, and nothing of it counts
    static void NoServer()
    {
        var s = HelperSettings.Load();
        s.Remove(Ai.WithServer); s[Ai.ServerKey] = Server();
        var labels = Labels(Anew("ai", s));
        Is("no server on the page AI", string.Join(", ", labels.Where(l => l == "My server" || l == "Rules of the server" || l == "Files of the AI")), "");
        Is("this PC answers itself", labels.Contains("Answer in the sandbox") && Ai.Server(HelperSettings.Load()) == "", true);
        Is("the search does not know it", Finder.Search("server", MainForm.All()).Any(h => h.Row == "My server" || h.Row == MadoServer.Row || h.Row == MadoServer.Manage) || Finder.Search("team", MainForm.All()).Any(h => h.Row == "Team"), false);
        Is("no news about it", string.Join(", ", Features.New.Where(f => f.Server || (f.Title + f.Text).Contains("Madomakase Server")).Select(f => f.Title)), "");
        Func<string> commands = () => string.Join(" ", ((IEnumerable<object>)typeof(Mado).GetProperty("Here", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null, null)).Select(c => c.GetType().GetField("Name").GetValue(c)).Where(n => (string)n == "server" || (string)n == "team"));
        Is("mado does not list it", commands(), "");
        Func<string> uses = () => string.Join("|", ((IEnumerable<object>)typeof(Mado).GetProperty("Here", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null, null)).SelectMany(c => (string[])typeof(Mado).GetMethod("Uses", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new[] { c })));
        Is("nor the files there", uses().Contains("ai files") || uses().Contains("ai get") || uses().Contains("ai put"), false);
        AiPage.Files = true;
        Is("nor a view of them", Labels(Anew("ai", HelperSettings.Load())).Contains("To choose from") && !AiPage.Files, true);
        // every word that is shown without it: the names of the commands, what they take, the rows
        Func<bool> manage = () => { using (var p = new SystemPage()) { var handle = p.Handle; p.EnsureBuilt(); return Labels(p).Contains(MadoServer.Manage); } };
        Is("nor a button for its window", manage(), false);
        MadoServer.Settle();
        Is("with it there is one, and the search finds it", manage() && Finder.Search("manage the server", MainForm.All()).Any(h => h.Row == MadoServer.Manage), true);
        Is("connected before there was the switch: it goes on", MadoServer.On && Ai.Server(HelperSettings.Load()) == "Test" && commands().Length == 11, true);
        s = HelperSettings.Load(); s[Ai.WithServer] = false; HelperSettings.Save(s);
        MadoServer.Settle();
        Is("switched off stays off, and connected", !MadoServer.On && AiServer.Load(HelperSettings.Load()) != null, true);
        s = HelperSettings.Load(); s.Remove(Ai.WithServer); s.Remove(Ai.ServerKey); HelperSettings.Save(s);
        MadoServer.Settle();
        Is("without a server nothing is switched on", HelperSettings.Load().ContainsKey(Ai.WithServer), false);
    }

    // The phones are not public yet: "mado server on" does not show them, only "mado phone on"
    static void NoPhone()
    {
        var s = HelperSettings.Load(); s[Ai.WithServer] = true; s.Remove(Phones.WithPhone); HelperSettings.Save(s);
        Func<string> seen = () => string.Join(", ", Labels(Anew("ai", HelperSettings.Load())).Where(Phones.Rows.Contains)) + (Finder.Search("phones", MainForm.All()).Any(h => h.Row == "Phones") ? " search" : "")
            + (Features.New.Any(f => f.Row == "Phones") ? " news" : "")
            + (((IEnumerable<object>)typeof(Mado).GetProperty("Here", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null, null)).Any(c => (string)c.GetType().GetField("Name").GetValue(c) == "phone") ? " mado" : "");
        Is("nothing says that a phone can ask", seen(), "");
        Phones.Show(true);
        Is("until mado phone on", seen(), "Phones search news mado");
        Phones.Show(false);
        s = HelperSettings.Load(); s.Remove(Ai.WithServer); HelperSettings.Save(s);
    }

    // Settings > AI > Files of the AI (AiFiles.cs): the list is put in here, as nobody is asked
    static void TheFiles()
    {
        var s = HelperSettings.Load(); s[Ai.WithServer] = true; s[Ai.ServerKey] = Server();
        var p = Anew("ai", s);
        Is("the row is there", Labels(p).Contains("Files of the AI"), true);
        var l = new AiServer.Listing { All = true, Write = true };
        l.Folders.Add(new KeyValuePair<string, bool>("Recipes", false));
        foreach (string n in new[] { "Open", "Folder" }) l.Items.Add(new AiServer.Item { Name = n, Dir = n == "Folder", Size = 1234567, At = DateTime.Now });
        AiPage.Files = true;
        p.GetType().GetField("listing", In).SetValue(p, l);
        p.GetType().GetMethod("RenderFiles", In).Invoke(p, null);
        Is("the files", string.Join("|", Labels(p)), "Test|Recipes|Open|Folder");
        // they are no words of ours: neither translated nor in the search
        Is("names stay as they are", Rows(p).All(r => r.Plain), true);
        l.Write = false; p.GetType().GetMethod("RenderFiles", In).Invoke(p, null);
        Is("only to read: nothing to add", KeyNav.Stops(p).OfType<Btn>().Any(b => b.Text == "Add files"), false);
        AiPage.Files = false;
        Is("names from a Linux", string.Join("|", new[] { "a/b.txt", "..\\x", "a:b?.txt", "con.txt", "x. ", "...", new string('y', 300) + ".pdf" }.Select(n => { string f = AiServer.LocalName(n); return f.Length > 100 ? f.Length + f.Substring(f.Length - 4) : f; })), "b.txt|x|a_b_.txt|_con.txt|x|_|150.pdf");
        s = HelperSettings.Load(); s.Remove(Ai.WithServer); s.Remove(Ai.ServerKey); HelperSettings.Save(s);
    }

    // Settings > Calendar: the working hours of this PC, and those of a server only while its parts are on
    static void Working()
    {
        var s = HelperSettings.Load(); s.Remove(Ai.WithServer); s[Calendar.WorkKey] = "hours: 1-5 08:00-12:00 13:00-17:00; holidays: DE-BY assumption; closed: *-12-24 Christmas Eve";
        var labels = Labels(Anew("calendar", s));
        Is("the rows for the working hours", new[] { "Working hours", "Monday", "Sunday", "Public holidays", "Assumption Day, 15 August", "Peace Festival, 8 August", "Christmas Eve", "Add a day off", "Repeating events leave them out" }.Where(l => !labels.Contains(l)).Count(), 0);
        Is("mado knows them", string.Join(" ", MadoSettings.Of("calendar").Where(x => x.Name == "monday" || x.Name == "holidays").Select(x => x.Value)), "08:00-12:00, 13:00-17:00 DE-BY");
        // the text is shown to people as the hours are read again
        Is("a week without hours", Calendar.MyWork().Hours[""][0].Count + "/" + Calendar.MyWork().Hours[""][1].Count, "0/2");
        var now = new DateTime(2027, 3, 1);
        Func<string, string> off = t => { try { var o = CalendarPage.ReadOff(t, now); return o.From + " " + o.To + " " + o.Name; } catch (InvalidOperationException e) { return e.Message; } };
        Is("days off", off("Company holiday 2.8. - 13.8."), "2027-08-02 2027-08-13 Company holiday");
        Is("each year", off("Heiligabend 24.12. jedes Jahr"), "*-12-24 *-12-24 Heiligabend");
        Is("no date", off("Company holiday"), "Type a name and a date, for example: Company holiday 2.8. - 13.8.");
        Is("a time is no day", off("Dentist 2.8. 14:00").StartsWith("Type a name"), true);
        Is("no name", off("2.8."), "Type the name first");
        Is("several days each year", off("Break 24.12. - 26.12. every year"), "Only a single day can be off every year");

        string folder = Path.GetDirectoryName(HelperSettings.FilePath);
        Json.WriteFile(Path.Combine(folder, "calendar.json"), Json.Parse("{\"accounts\":[{\"id\":\"hosted\",\"own\":true,\"work\":{\"text\":\"hours: 1-3 09:00-13:00\"},\"events\":[]}]}"));
        Json.WriteFile(Team.File_, Json.Parse("{\"at\":1,\"me\":\"ada\",\"people\":[{\"login\":\"ada\",\"name\":\"Ada\",\"calendar\":\"x\",\"tasks\":\"y\",\"me\":true}],\"company\":{},\"colors\":{}}"));
        Is("hours and team of a server do not count without its parts", Calendar.Work().Land + (Team.Load() == null), "DE-BYTrue");
        s = HelperSettings.Load(); s[Ai.WithServer] = true;
        labels = Labels(Anew("calendar", s));
        Is("with them they do", Calendar.Work().Write() + (Team.Load() != null) + labels.Contains("Set by your server") + labels.Contains("Working hours"), "hours: 1-3 09:00-13:00TrueTrueFalse");
        Calendar.KeepWork();
        Is("and the bar gets them", Json.Get(Json.ReadFile(Path.Combine(folder, "work.json")), "text"), "hours: 1-3 09:00-13:00");
        s = HelperSettings.Load(); s.Remove(Ai.WithServer); HelperSettings.Save(s);
        Calendar.SetWork(Calendar.MyWork());
        Is("without them the own ones again", (Json.Get(Json.ReadFile(Path.Combine(folder, "work.json")), "text") as string ?? "").Contains("DE-BY"), true);
        Team.Leave();
        Is("switched off, no team is left for the widgets", File.Exists(Team.File_), false);
    }

    // Settings > AI: with a server of one's own the settings of the sandbox of this PC are gone, everywhere; without it they are back as they were
    static void ServerDecides()
    {
        string folder = Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "Recipes");
        Directory.CreateDirectory(folder);
        // "Docker Sandbox" is the row that installs it, which Win+Shift+A may have as well
        var server = Server();
        foreach (string net in AiSandbox.Nets)
        {
            var s = HelperSettings.Load();
            s[Ai.WithServer] = true;
            Ai.SetAnswerer(s, "claude-code");
            s.Remove(Ai.ServerKey);
            HelperSettings.Save(s);
            var r = AiSandbox.Load(s);
            r.On = true; r.Net = net; r.Commands = true; r.Memory = 7; r.More.Clear(); r.Add(folder, false);
            if (net != "ai") r.Allow = new List<string> { "example.com" };
            AiSandbox.Save(r);

            var p = Anew("ai", HelperSettings.Load());
            var before = Labels(p); string values = Values(), kept = Json.Write(HelperSettings.Load());
            Is("the sandbox of this PC is there (" + net + ")", before.Contains("Internet in the sandbox") && before.Contains("Recipes") && before.Contains("Agent"), true);
            Is("found without a server", Found("Internet in the sandbox"), true);

            // a set-up that was not ready when the server came: it must not go on, and make a sandbox
            var missing = p.GetType().GetField("missing", In);
            missing.SetValue(p, Activator.CreateInstance(missing.FieldType, true));
            s = HelperSettings.Load(); s[Ai.ServerKey] = server;
            var with = Labels(Anew("ai", s));
            Is("the set-up of this PC stops", missing.GetValue(p), null);
            Is("rows of this PC while the server answers (" + net + ")", string.Join(", ", with.Where(l => Ai.OnlyHere.Contains(l) || l == "Recipes")), "");
            Is("rows that go away and are not in Ai.OnlyHere (" + net + ")", string.Join(", ", before.Where(l => !with.Contains(l) && !Ai.OnlyHere.Contains(l) && l != "Recipes" && l != "Docker Sandbox")), "");
            Is("what counts for both stays", new[] { "My server", "Rules of the server", "Model", "Thinking", "Instructions", "Keep conversations", "To choose from" }.All(with.Contains), true);
            Is("found with a server", Found("Internet in the sandbox") || Found("Sandbox folder") || !Found("My server"), false);
            Is("mado says why", MadoSettings.Away("ai", "secure-internet") && MadoSettings.Away("ai", "agent") && !MadoSettings.Away("ai", "model") && !MadoSettings.Away("ai", "folder"), true);

            // switched off, and disconnected
            s = HelperSettings.Load(); Json.Obj(s[Ai.ServerKey])["on"] = false;
            Is("back when it is switched off (" + net + ")", string.Join("|", Labels(Anew("ai", s))), string.Join("|", before));
            s = HelperSettings.Load(); s.Remove(Ai.ServerKey);
            Is("back when it is disconnected (" + net + ")", string.Join("|", Labels(Anew("ai", s))), string.Join("|", before));
            Is("with the same values", Values(), values);
            Is("and the same settings", Json.Write(HelperSettings.Load()), kept);
            Is("found again", Found("Internet in the sandbox") && !MadoSettings.Away("ai", "agent"), true);
        }
    }

    // Settings > Sync Devices: what tasks from other devices may do on this PC is no question while the server does them
    static void TasksToo()
    {
        const string row = "Files and commands for tasks from other devices";
        var s = HelperSettings.Load();
        s[Ai.WithServer] = true;
        s[TaskSync.Key] = Json.Parse("{\"name\":\"x\",\"url\":\"https://192.0.2.1:5232/x/\",\"user\":\"x\",\"list\":\"https://192.0.2.1:5232/x/t/\",\"ai\":\"here\",\"ai_list\":\"https://192.0.2.1:5232/x/ai/\",\"ai_files\":true,\"cert\":\"" + new string('b', 64) + "\"}");
        s.Remove(Ai.ServerKey);
        Is("files for tasks, this PC answers", Labels(Anew("sync", s)).Contains(row), true);
        s = HelperSettings.Load(); s[Ai.ServerKey] = Server();
        var with = Labels(Anew("sync", s));
        Is("files for tasks, the server answers", with.Contains(row) || !with.Contains("Tasks for the AI"), false);
        s = HelperSettings.Load(); s.Remove(Ai.ServerKey);
        Is("files for tasks, disconnected", Labels(Anew("sync", s)).Contains(row) && TaskSync.Load(HelperSettings.Load()).Files, true);
    }
}
