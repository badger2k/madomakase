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
        foreach (var t in new Action[] { ServerDecides, TasksToo })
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
