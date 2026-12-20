// AiLaunch: what the bar's AI widget (WinoAI.qml) does, see Ai.cs.
//
//   OmarchyHelper.exe --ai state                    ai.json next to settings.json: the switched-on services, the default
//   OmarchyHelper.exe --ai open <id> [question]     open one; without a question just the service
//
// Web pages open in the default browser, with the question in the address where the site takes it; else it goes to the
// clipboard. Apps open from the Start menu, the question in the clipboard. Command line tools open in Windows Terminal (or a
// PowerShell window) in the folder of Settings > AI; the question reaches them through a file that is deleted at once, so it
// is never on a command line.
// Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class AiLaunch
{
    static string StateFile { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "ai.json"); } }

    public static int Command(string[] a)
    {
        if (a.Length == 0) return 2;
        if (a[0] == "state") { State(); return 0; }
        if (a[0] == "open" && a.Length >= 2) return Open(a[1], a.Length > 2 ? string.Join(" ", a.Skip(2)) : "");
        return 2;
    }

    static void State()
    {
        var s = HelperSettings.Load();
        var found = Ai.Look();
        var on = Ai.All.Where(p => Ai.Enabled(s, p, found) && found.Has(p)).ToList();
        string standard = Ai.Default(s);
        if (!on.Any(p => p.Id == standard) && on.Count > 0) standard = on[0].Id;
        Json.WriteFile(StateFile, new Dictionary<string, object>
        {
            { "default", standard },
            { "providers", on.Select(p => (object)new Dictionary<string, object> { { "id", p.Id }, { "name", p.Name }, { "kind", p.Kind }, { "fills", p.Url != null || p.Kind == "cli" } }).ToList() },
        });
    }

    static int Open(string id, string question)
    {
        var p = Ai.Find(id);
        if (p == null) return 2;
        question = (question ?? "").Trim();
        var s = HelperSettings.Load();
        var found = Ai.Look();
        string where = found.Where(p);
        if (where == null) { LayoutToast.Tell(p.Name + " is not installed", "Settings > AI"); return 1; }
        try
        {
            if (p.Kind == "web")
            {
                bool fits = p.Url != null && question != "" && question.Length <= 1800;
                Process.Start(new ProcessStartInfo(fits ? p.Url.Replace("{q}", Uri.EscapeDataString(question)) : p.Home) { UseShellExecute = true }).Dispose();
                if (question != "" && !fits) Clip(question, p.Name);
            }
            else if (p.Kind == "app")
            {
                // an app from the Store has an app ID, a classic program its path
                if (where.Contains(":\\") && File.Exists(where)) Process.Start(new ProcessStartInfo(where) { UseShellExecute = true }).Dispose();
                else Process.Start(new ProcessStartInfo("explorer.exe", "\"shell:AppsFolder\\" + where + "\"") { UseShellExecute = false }).Dispose();
                if (question != "") Clip(question, p.Name);
            }
            else Terminal(p, where, Ai.Model(s, p), Ai.Folder(s), question);
            return 0;
        }
        catch (Exception e) { LayoutToast.Tell(p.Name + " did not open", e.Message); return 1; }
    }

    static void Clip(string text, string name)
    {
        var t = new Thread(delegate() { try { Clipboard.SetText(text); } catch { } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join(2000);
        LayoutToast.Tell("Your question is in the clipboard", "Paste it into " + name + " with Ctrl+V");
    }

    static string Single(string s) { return "'" + s.Replace("'", "''") + "'"; }

    static void Terminal(Ai.Provider p, string tool, string model, string folder, string question)
    {
        string dir = Path.Combine(Path.GetTempPath(), "winomarchy-ai");
        Directory.CreateDirectory(dir);
        foreach (var old in Directory.GetFiles(dir)) try { if (DateTime.UtcNow - File.GetLastWriteTimeUtc(old) > TimeSpan.FromHours(1)) File.Delete(old); } catch { }
        string name = Guid.NewGuid().ToString("N"), ask = Path.Combine(dir, name + ".txt"), script = Path.Combine(dir, name + ".ps1");
        if (!Ai.ModelOk(model)) model = "";
        var args = new List<string>();
        if (p.Id == "ollama")
        {
            if (model == "") model = OllamaModel(tool);
            if (model != "") { args.Add("run"); args.Add(model); }
            else { args.Add("list"); question = ""; }                        // no model yet: what there is
        }
        else if (model != "" && p.ModelFlag != null) { args.Add(p.ModelFlag); args.Add(model); }
        if (question != "") File.WriteAllText(ask, question, new UTF8Encoding(false));
        File.WriteAllText(script, string.Join("\r\n", new[]
        {
            "# " + p.Name + " from the bar's AI widget; deletes itself and the question",
            "$q = ''",
            "$f = " + Single(ask),
            "if (Test-Path -LiteralPath $f) { $q = [IO.File]::ReadAllText($f); Remove-Item -LiteralPath $f }",
            "Remove-Item -LiteralPath $PSCommandPath -ErrorAction SilentlyContinue",
            "$host.UI.RawUI.WindowTitle = " + Single(p.Name),
            "Set-Location -LiteralPath " + Single(folder),
            "$tool = " + Single(tool),
            "$a = @(" + string.Join(", ", args.Select(Single)) + ")",
            // a .cmd would read & | < > in the question as commands of its own
            "if ($q -and $tool -like '*.cmd' -and $q -match '[&|<>^%\"]') { Set-Clipboard -Value $q; Write-Host 'Your question is in the clipboard: paste it with Ctrl+V.' -ForegroundColor Yellow; $q = '' }",
            "if ($q) { " + (p.PromptFlag != null && p.Id != "ollama" ? "$a += " + Single(p.PromptFlag) + "; " : "") + "$a += $q }",
            // quotes in the question reach a program unchanged: PowerShell 7 is told so, 5.1 gets them escaped
            "if ($tool -like '*.exe') { if ($PSVersionTable.PSVersion.Major -ge 7) { $PSNativeCommandArgumentPassing = 'Standard' } else { $a = @($a | ForEach-Object { $_ -replace '(\\\\*)\"', '$1$1\\\"' }) } }",
            "& $tool @a",
            ""
        }), new UTF8Encoding(true));
        string shell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe");
        if (!File.Exists(shell)) shell = "powershell.exe";
        string command = Quote(shell) + " -NoLogo -NoExit -ExecutionPolicy Bypass -File " + Quote(script);
        try
        {
            // Windows Terminal reads ; as the start of another command
            Process.Start(new ProcessStartInfo("wt.exe", "-w new new-tab --title " + Quote(p.Name) + " -d " + Quote(folder).Replace(";", "\\;") + " " + command) { UseShellExecute = true }).Dispose();
        }
        catch
        {
            Process.Start(new ProcessStartInfo(shell, "-NoLogo -NoExit -ExecutionPolicy Bypass -File " + Quote(script)) { UseShellExecute = true, WorkingDirectory = folder }).Dispose();
        }
    }

    static string Quote(string s) { return LocalSend.Quote(s); }

    // the first model Ollama has; "" if none
    static string OllamaModel(string tool)
    {
        try
        {
            var i = new ProcessStartInfo(tool, "list") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using (var p = Process.Start(i))
            {
                string text = p.StandardOutput.ReadToEnd();
                p.WaitForExit(4000);
                var line = text.Split('\n').Skip(1).Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
                string m = line == null ? "" : line.Split(' ')[0];
                return Ai.ModelOk(m) ? m : "";
            }
        }
        catch { return ""; }
    }
}
