// AiLaunch: what the bar's AI widget (MadoAI.qml) does, see Ai.cs.
//
//   MadomakaseHelper.exe --ai state                    ai.json next to settings.json: the switched-on services, the default,
//                                                   the tools that can answer in the widget
//   MadomakaseHelper.exe --ai open <id> [question]     open one; without a question just the service
//   MadomakaseHelper.exe --ai answer <id> <question>   the answer of a command line tool, into ai-answer.json as it comes
//   MadomakaseHelper.exe --ai again <id>                the last question once more, in place of its answer
//   MadomakaseHelper.exe --ai continue <id>            goes on with the conversation in a terminal; it is saved as a text file first
//   MadomakaseHelper.exe --ai stop                     ends that
//   MadomakaseHelper.exe --ai clear                    hides the answers so far; the tool still gets them with the next question
//   MadomakaseHelper.exe --ai new                      a new conversation: forgets them; the old one stays in the history (AiHistory.cs)
//   MadomakaseHelper.exe --ai history                  ai-history.json: the earlier conversations
//   MadomakaseHelper.exe --ai reopen <id>              goes on with one of them. forget <id>: deletes it
//   MadomakaseHelper.exe --ai drop                     the screenshot that waits in the popup is not asked about after all
//   answer-file, open-file <id> [picture]           the question from ai-question.txt; with the screenshot in ai-picture.png (Shot.cs)
//   MadomakaseHelper.exe --ai model <id> [model]       the model for answers in the popup; without one the tool's own. effort: how
//                                                   long it thinks. terminal-model, terminal-effort: for it in a terminal
//   MadomakaseHelper.exe --ai popup                    opens or closes the widget's popup, for a shortcut (Ctrl+Shift+F19, see Launcher.cs; Windows keeps Win+Ctrl+Shift+F21)
//
// Web pages open in the default browser, with the question in the address where the site takes it; else it goes to the
// clipboard. Apps open from the Start menu, the question in the clipboard. Command line tools open in a Windows Terminal
// window of their own, in a folder asked for each time (Settings > AI); the question reaches them through a file that is
// deleted at once, so it is never on a command line. Answers in the widget: the tool's non-interactive mode (claude -p,
// codex exec, gemini, ollama run) in an empty folder, the question on its standard input.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

static class AiLaunch
{
    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    static string StateFile { get { return Path.Combine(Folder, "ai.json"); } }
    static string AnswerFile { get { return Path.Combine(Folder, "ai-answer.json"); } }
    const string StopName = @"Local\MadomakaseHelper.Ai.Stop";

    // started from within a Claude Code session, its markers would reach the tools started from here: Claude Code then refuses
    public static void Unmark()
    {
        foreach (var k in Environment.GetEnvironmentVariables().Keys.Cast<string>().Where(k => k.StartsWith("CLAUDECODE", StringComparison.OrdinalIgnoreCase) || k.StartsWith("CLAUDE_CODE_", StringComparison.OrdinalIgnoreCase)).ToList())
            Environment.SetEnvironmentVariable(k, null);
    }

    public static int Command(string[] a)
    {
        if (a.Length == 0) return 2;
        if (a[0] == "sandbox-forget") { AiSandbox.RemoveAll(); return 0; }                  // for the uninstaller
        Unmark();
        if (Ai.Off && a[0] == "state") try { File.Delete(StateFile); } catch { }              // the reminders look there whether the AI can be asked
        if (Ai.Off) return a[0] == "popup" ? QuickSettings() : 1;
        if (a[0] == "state") { State(); return 0; }
        if (a[0].StartsWith("continue", StringComparison.Ordinal) && a.Length == 2) return Continue(a[1], a[0] == "continue-file" ? TakeQuestion() : "");
        if (a[0] == "open" && a.Length >= 2) return Open(a[1], a.Length > 2 ? string.Join(" ", a.Skip(2)) : "");
        if (a[0] == "answer" && a.Length >= 3) return Answer(a[1], string.Join(" ", a.Skip(2)));
        if ((a[0] == "open-file" || a[0] == "answer-file") && a.Length >= 2)
        {
            string asked = TakeQuestion();
            bool withPicture = a.Length > 2 && a[2] == "picture" && File.Exists(PictureFile);
            return asked == "" && !withPicture ? 2 : a[0] == "open-file" ? Open(a[1], asked, withPicture) : Answer(a[1], asked, withPicture);
        }
        if (a[0] == "folder")
        {
            // the one the sandbox gets: to put files in and to see what came out
            var rules = AiSandbox.Load(HelperSettings.Load());
            if (rules.Folder == "" || !Directory.Exists(rules.Folder)) { LayoutToast.Tell("There is no folder", "Settings > AI > Secure answers"); return 1; }
            Process.Start(new ProcessStartInfo("explorer.exe", Quote(rules.Folder)) { UseShellExecute = false }).Dispose();
            return 0;
        }
        if (a[0] == "history") { AiHistory.WriteIndex(); return 0; }
        if (a[0] == "drop") { DropPicture(); return 0; }
        if (a[0] == "forget" && a.Length == 2) { AiHistory.Delete(a[1]); AiHistory.WriteIndex(); return 0; }
        if (a[0] == "reopen" && a.Length == 2)
        {
            var o = AiHistory.Load(a[1]);
            if (o == null) return 2;
            Halt();
            before = Json.List(Json.Get(o, "before")).ToList(); talk = a[1]; from = 0; picture = Json.Get(o, "picture") as string ?? "";
            Write(Json.Get(o, "by") as string, Json.Get(o, "question") as string, Json.Get(o, "state") as string, Json.Get(o, "text") as string, false);
            return 0;
        }
        if (a[0] == "again" && a.Length >= 2)
        {
            Halt();
            Dictionary<string, object> o = null;
            try { o = Json.ReadFile(AnswerFile); } catch { }
            string last = Json.Get(o, "question") as string;
            if (string.IsNullOrEmpty(last)) return 2;
            instead = true;
            picture = Json.Get(o, "picture") as string ?? "";
            return Answer(a[1], last);
        }
        if (a[0] == "clear")
        {
            Halt();
            Recall();
            from = before.Count;
            picture = "";
            Write("", "", "", "");
            return 0;
        }
        if (a[0] == "new")
        {
            Halt();
            Recall();
            if (!AiHistory.Keep(HelperSettings.Load())) AiHistory.DeletePictures(talk);
            before.Clear(); from = 0; talk = picture = "";
            Write("", "", "", "");
            return 0;
        }
        bool terminal = a[0].StartsWith("terminal-", StringComparison.Ordinal);
        if (terminal) a[0] = a[0].Substring(9);
        if ((a[0] == "model" || a[0] == "effort") && a.Length >= 2)
        {
            var p = Ai.Find(a[1]);
            string value = a.Length > 2 ? a[2] : "";
            if (p == null || p.Kind != "cli" || (a[0] == "model" ? !Ai.ModelOk(value) : !AiModels.Efforts(p).Contains(value))) return 2;
            var s = HelperSettings.Load();
            if (a[0] == "model") Ai.SetModel(s, p.Id, value, terminal); else Ai.SetEffort(s, p.Id, value, terminal);
            HelperSettings.Save(s);
            State();
            return 0;
        }
        if (a[0] == "popup")
        {
            if (!OnBar) { LayoutToast.Tell("The AI widget is off", "On: Settings > Bar. Free the keys: Win+K"); return 1; }
            WinKeyMask.Press(0x11, 0x10, 0x82);
            return 0;
        }
        if (a[0] == "stop")
        {
            if (Halt()) return 0;
            Dictionary<string, object> o = null;                         // the helper that answered is gone (restarted)
            try { o = Json.ReadFile(AnswerFile); } catch { }
            if (o == null || Json.Get(o, "state") as string != "running") return 0;
            before = Json.List(Json.Get(o, "before")); from = Json.Int(Json.Get(o, "from"), 0); talk = Json.Get(o, "id") as string ?? ""; picture = Json.Get(o, "picture") as string ?? "";
            Write(Json.Get(o, "by") as string, Json.Get(o, "question") as string, "stopped", Json.Get(o, "text") as string);
            return 0;
        }
        return 2;
    }

    // is the widget in the bar?
    public static bool OnBar
    {
        get
        {
            try
            {
                var l = Json.ReadFile(HelperSettings.LayoutFile);
                return new[] { "left", "center", "right" }.Any(s => Json.List(Json.Get(l, s)).Contains("ai")) && !Json.List(Json.Get(l, "hidden")).Contains("ai");
            }
            catch { return false; }
        }
    }

    // ---------------------------------------------------------------- a screenshot to ask about
    // Shot.cs leaves it here and opens the popup, which shows it above the question. One that was never asked about goes after a while.
    static string PictureFile { get { return Path.Combine(Folder, "ai-picture.png"); } }
    static string PictureNote { get { return Path.Combine(Folder, "ai-picture.json"); } }

    public static void AskAbout(Bitmap p)
    {
        p.Save(PictureFile, System.Drawing.Imaging.ImageFormat.Png);
        Json.WriteFile(PictureNote, new Dictionary<string, object> { { "at", DateTime.UtcNow.ToString("o") }, { "width", p.Width }, { "height", p.Height } });
        WinKeyMask.Press(0x11, 0x10, 0x82);
    }

    static void DropPicture() { foreach (var f in new[] { PictureNote, PictureFile }) try { File.Delete(f); } catch { } }

    // with the question: a web page and an app get it through the clipboard
    static void ClipPicture(string file, string text, string name)
    {
        OnSta(delegate
        {
            try
            {
                using (var b = new Bitmap(file))
                using (var png = new MemoryStream(File.ReadAllBytes(file)))
                {
                    var d = new DataObject();
                    d.SetData(DataFormats.Bitmap, true, b);
                    d.SetData("PNG", false, png);
                    if (text != "") d.SetText(text);
                    Clipboard.SetDataObject(d, true, 10, 50);
                }
            }
            catch { }
        });
        LayoutToast.Tell("The screenshot is in the clipboard", "Paste it into " + name + " with Ctrl+V");
    }

    // The widget leaves the question in a file: a command line can be read by other programs, is kept in Windows' log on some
    // PCs, and has room for 32,000 characters at most.
    static string TakeQuestion()
    {
        string f = Path.Combine(Folder, "ai-question.txt"), text = "";
        try { text = File.ReadAllText(f, Encoding.UTF8); } catch { }
        try { File.Delete(f); } catch { }
        return text.Trim();
    }

    // without AI, Win+A does what it does in Windows
    static int QuickSettings()
    {
        try { using (Process.Start(new ProcessStartInfo("ms-actioncenter:controlcenter/&showFooter=true") { UseShellExecute = true })) { } return 0; } catch { return 1; }
    }

    // ---------------------------------------------------------------- on in a terminal
    // The conversation goes into a text file in Documents\AI conversations. The tool starts there and reads it, so its own
    // session, which it can take up again later, begins with it. next: what was typed in the popup, not asked yet.
    static int Continue(string id, string next)
    {
        var p = Ai.Find(id);
        if (p == null || !p.Answers) return 2;
        Halt();
        Recall();
        if (before.Count == 0) return 2;
        string tool = Ai.Look().Where(p);
        if (tool == null) { LayoutToast.Tell(p.Name + " is not installed", "Settings > AI"); return 1; }
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AI conversations");
            Directory.CreateDirectory(folder);
            string about = Regex.Replace(Json.Get(before[0], "question") as string ?? "", @"[^\w]+", " ").Trim();
            if (about.Length > 40) about = about.Substring(0, 40).Trim();
            string name = DateTime.Now.ToString("yyyy-MM-dd HHmmss") + (about == "" ? "" : " " + about) + ".md";
            foreach (string f in before.Select(b => Json.Get(b, "picture") as string).Where(AiHistory.PictureOk)) try { File.Copy(AiHistory.PictureFile(f), Path.Combine(folder, f), true); } catch { }
            File.WriteAllText(Path.Combine(folder, name), string.Concat(before.Select(b => "## " + Json.Get(b, "question") + "\r\n\r\n" + (AiHistory.PictureOk(Json.Get(b, "picture") as string) ? "![](" + Json.Get(b, "picture") + ")\r\n\r\n" : "") + "*" + Json.Get(b, "by") + "*\r\n\r\n" + Json.Get(b, "text") + "\r\n\r\n")), new UTF8Encoding(false));
            string model = Ai.Model(HelperSettings.Load(), p, true);
            if (p.Id == "ollama")
            {
                // it reads no files, and with a question it would answer once and end
                string all = WithConversation(next == "" ? "Say in one sentence where we are." : next);
                Terminal(p, tool, model, folder, "");
                Clip(all, p.Name, "The conversation is in the clipboard");
            }
            else Terminal(p, tool, model, folder, "Read the file " + name + " in this folder. It is our conversation so far, from another window. " +
                (next == "" ? "Then say in one or two sentences, in its language, where we are, and wait for my next message." : "Then go on with it. My next message: " + next));
            return 0;
        }
        catch (Exception e) { LayoutToast.Tell(p.Name + " did not open", e.Message); return 1; }
    }

    static void State()
    {
        try { if (File.Exists(PictureNote) && DateTime.UtcNow - File.GetLastWriteTimeUtc(PictureNote) > TimeSpan.FromMinutes(30)) DropPicture(); } catch { }
        var s = HelperSettings.Load();
        var found = Ai.Look();
        var on = Ai.Usable(s, found);
        var safe = AiSandbox.Load(s);
        string standard = Ai.Default(s);
        if (!on.Any(p => p.Id == standard) && on.Count > 0) standard = on[0].Id;
        var answering = on.Where(p => AiSandbox.Answers(p, safe)).ToList();
        string answerer = Ai.Answerer(s);
        if (!answering.Any(p => p.Id == answerer)) answerer = answering.Count > 0 ? answering[0].Id : "";
        Json.WriteFile(StateFile, new Dictionary<string, object>
        {
            { "default", standard },
            { "answer", answerer },
            { "folder", safe.On && safe.Folder != "" ? Path.GetFileName(safe.Folder.TrimEnd('\\')) : "" },
            { "moves", Ai.Moves(s) && !System.Windows.Forms.SystemInformation.TerminalServerSession },
            { "providers", on.Select(p => (object)new Dictionary<string, object> { { "id", p.Id }, { "name", p.Name }, { "kind", p.Kind }, { "fills", p.Url != null || p.Kind == "cli" && p.Id != "sbx" }, { "answers", AiSandbox.Answers(p, safe) }, { "secure", AiSandbox.Guards(p, safe) }, { "sees", p.Sees },
                { "model", p.Kind == "cli" ? Ai.Model(s, p, false) : "" }, { "effort", Ai.Effort(s, p, false) },
                { "terminal_model", p.Id == "sbx" ? Ai.SandboxAgent(s) : p.Kind == "cli" ? Ai.Model(s, p, true) : "" }, { "terminal_effort", Ai.Effort(s, p, true) }, { "efforts", AiModels.Efforts(p).Cast<object>().ToList() },
                { "models", AiModels.Of(p, found.Where(p)).Select(m => (object)new Dictionary<string, object> { { "id", m.Id }, { "name", m.Name }, { "hint", m.Hint } }).ToList() } }).ToList() },
        });
    }

    // Settings > Make your own: the agent in that folder (Own.cs)
    public static int Make(string kind, string id)
    {
        string wish = "";
        try { wish = File.ReadAllText(Own.RequestFile, Encoding.UTF8).Trim(); File.Delete(Own.RequestFile); } catch { }
        if (Ai.Off) return 1;
        var p = Ai.Find(id);
        var found = Ai.Look();
        if (p == null || !Own.Agents(found).Contains(p)) return 2;
        try
        {
            Own.Prepare();
            var s = HelperSettings.Load();
            Terminal(p, found.Where(p), p.Id == "sbx" ? Sandbox.AgentOf(s, Ai.SandboxAgent(s)) : Ai.Model(s, p, true), Own.Root, wish != "" ? wish : Own.Request(kind, ""));
            return 0;
        }
        catch (Exception e) { LayoutToast.Tell(p.Name + " did not open", e.Message); return 1; }
    }

    // Settings > Feedback: the agent looks for a problem, in the folder made for it (Problem.cs)
    public static int Look(string name, string id)
    {
        if (Ai.Off) return 1;
        var p = Ai.Find(id);
        var found = Ai.Look();
        string place = Problem.Place(name);
        if (place == null || p == null || !Own.Agents(found).Contains(p)) return 2;
        try
        {
            var s = HelperSettings.Load();
            Terminal(p, found.Where(p), p.Id == "sbx" ? Sandbox.AgentOf(s, Ai.SandboxAgent(s)) : Ai.Model(s, p, true), place, Problem.Request);
            return 0;
        }
        catch (Exception e) { LayoutToast.Tell(p.Name + " did not open", e.Message); return 1; }
    }

    static int Open(string id, string question, bool withPicture = false)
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
                if (withPicture) ClipPicture(PictureFile, fits ? "" : question, p.Name);
                else if (question != "" && !fits) Clip(question, p.Name);
            }
            else if (p.Kind == "app")
            {
                Ai.OpenApp(where);
                if (withPicture) ClipPicture(PictureFile, question, p.Name);
                else if (question != "") Clip(question, p.Name);
            }
            else
            {
                string folder = Ai.Folder(s);
                var profile = p.Id == "sbx" ? Sandbox.Of(s, Ai.SandboxAgent(s)) : null;
                // never with more rights than the one that was chosen
                if (p.Id == "sbx" && profile == null && Ai.SandboxAgent(s).StartsWith(Sandbox.Prefix, StringComparison.Ordinal)) { LayoutToast.Tell("This profile is gone", "Settings > Docker Sandbox"); return 1; }
                if (Ai.AskFolder(s) && (profile == null || profile.Folder != "none"))
                {
                    folder = PickFolder(p.Name + ": in which folder?", folder);
                    if (folder == null) return 1;                    // cancelled
                    var now = HelperSettings.Load(); Ai.SetFolder(now, folder); HelperSettings.Save(now);
                }
                // a tool in a terminal reads it as a file; from inside a sandbox that is out of reach, and Ollama has no way to
                if (withPicture && p.Sees)
                {
                    using (var b = new Bitmap(PictureFile)) question = "Look at the picture " + Shot.Store(b) + "\n\n" + question;
                }
                else if (withPicture) ClipPicture(PictureFile, "", p.Name);
                if (profile != null) { InSandbox(profile, where, folder, question); return 0; }
                Terminal(p, where, p.Id == "sbx" ? Sandbox.AgentOf(s, Ai.SandboxAgent(s)) : Ai.Model(s, p, true), folder, question);
            }
            return 0;
        }
        catch (Exception e) { LayoutToast.Tell(p.Name + " did not open", e.Message); return 1; }
        finally { if (withPicture) DropPicture(); }
    }

    static void Clip(string text, string name, string title = "Your question is in the clipboard")
    {
        OnSta(delegate { try { Clipboard.SetText(text); } catch { } });
        LayoutToast.Tell(title, "Paste it into " + name + " with Ctrl+V");
    }

    static void OnSta(ThreadStart what)
    {
        var t = new Thread(what);
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
    }

    static string Single(string s) { return "'" + s.Replace("'", "''") + "'"; }

    // where the scripts for the terminal are, which delete themselves; ones that could not are cleared away
    static string ScriptFolder()
    {
        string dir = Path.Combine(Path.GetTempPath(), "madomakase-ai");
        Directory.CreateDirectory(dir);
        foreach (var old in Directory.GetFiles(dir)) try { if (DateTime.UtcNow - File.GetLastWriteTimeUtc(old) > TimeSpan.FromHours(1)) File.Delete(old); } catch { }
        return dir;
    }

    // Docker Sandbox with a profile: the sandbox is made once for this profile and folder, and used again after that.
    static void InSandbox(Sandbox.Profile p, string tool, string folder, string question)
    {
        if (p.Folder != "none" && !Sandbox.FolderFits(folder)) { LayoutToast.Tell("Docker Sandbox", "Choose a folder on a drive of this PC, not a whole drive"); return; }
        string name = Sandbox.NameOf(p, folder), start = p.Folder == "none" ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : folder;
        var create = Sandbox.Create(p, name, folder);
        if (create.Contains(Sandbox.Scratch(name))) Directory.CreateDirectory(Sandbox.Scratch(name));
        string allow = Sandbox.Allowed(p), script = Path.Combine(ScriptFolder(), Guid.NewGuid().ToString("N") + ".ps1");
        var run = new List<string>();
        if (p.Folder == "read") { run.Add("-w"); run.Add(Sandbox.Inside(folder)); }                          // else it would start in its own, empty one
        File.WriteAllText(script, string.Join("\r\n", new[]
        {
            "# Docker Sandbox with the profile " + p.Name + "; deletes itself",
            "Remove-Item -LiteralPath $PSCommandPath -ErrorAction SilentlyContinue",
            "$host.UI.RawUI.WindowTitle = " + Single("Docker Sandbox - " + p.Name),
            "$tool = " + Single(tool),
            "$name = " + Single(name),
            "Write-Host " + Single(p.Name + ": " + p.About) + " -ForegroundColor DarkGray",
            "$there = @(& $tool ls -q)",
            "if ($LASTEXITCODE -ne 0) { Write-Host 'Docker Sandbox is not set up yet: Settings > Docker Sandbox' -ForegroundColor Yellow; return }",
            "$old = " + Single(Sandbox.OldMark + name.Substring(Sandbox.Mark.Length)),
            "if ($there -notcontains $name -and $there -contains $old) { $name = $old }",
            "if ($there -notcontains $name) {",
            "    $a = @(" + string.Join(", ", create.Select(Single)) + ")",
            "    & $tool @a",
            "    if ($LASTEXITCODE -ne 0) { Write-Host 'The sandbox could not be made.' -ForegroundColor Yellow; return }",
            allow == "" ? "" : "    & $tool policy allow network --sandbox $name " + Single(allow),
            "}",
            "$a = @('run', '--name', $name) + @(" + string.Join(", ", run.Select(Single)) + ")",
            "& $tool @a",
            p.Once ? "& $tool rm --force $name" : "",
            // the agent's own folder goes along when nothing is in it
            p.Once && create.Contains(Sandbox.Scratch(name)) ? "$own = " + Single(Sandbox.Scratch(name)) + "; if (-not (Get-ChildItem -LiteralPath $own -Force)) { Remove-Item -LiteralPath $own }" : "",
            ""
        }), new UTF8Encoding(true));
        if (question != "") Clip(question, "Docker Sandbox");
        Terminals.Open("Docker Sandbox - " + p.Name, start, Elevated.PowerShell, "-NoLogo", "-NoExit", "-ExecutionPolicy", "Bypass", "-File", script);
    }

    static void Terminal(Ai.Provider p, string tool, string model, string folder, string question)
    {
        string dir = ScriptFolder();
        string name = Guid.NewGuid().ToString("N"), ask = Path.Combine(dir, name + ".txt"), script = Path.Combine(dir, name + ".ps1");
        if (!Ai.ModelOk(model)) model = "";
        var args = new List<string>();
        if (p.Id == "ollama")
        {
            if (model == "") model = OllamaModel(tool);
            if (model != "") { args.Add("run"); args.Add(model); }
            else { args.Add("list"); question = ""; }                        // no model yet: what there is
        }
        else if (p.Id == "sbx")
        {
            // sbx run <agent> <folder>: the agent gets the folder in its sandbox; how it takes a question differs per agent
            args.Add("run"); args.Add(model == "" ? "claude" : model); args.Add(folder);
            if (question != "") Clip(question, p.Name);
            question = "";
        }
        else if (model != "" && p.ModelFlag != null) { args.Add(p.ModelFlag); args.Add(model); }
        string effort = Ai.Effort(HelperSettings.Load(), p, true);
        if (effort != "") { args.Add(p.Id == "codex" ? "-c" : "--effort"); args.Add(p.Id == "codex" ? "model_reasoning_effort=" + effort : effort); }
        if (question != "") File.WriteAllText(ask, question, new UTF8Encoding(false));
        File.WriteAllText(script, string.Join("\r\n", new[]
        {
            "# " + p.Name + " from the bar's AI widget; deletes itself and the question",
            "$q = ''",
            "$f = " + Single(ask),
            "if (Test-Path -LiteralPath $f) { $q = [IO.File]::ReadAllText($f); Remove-Item -LiteralPath $f }",
            "Remove-Item -LiteralPath $PSCommandPath -ErrorAction SilentlyContinue",
            "$host.UI.RawUI.WindowTitle = " + Single(p.Name + " - " + Path.GetFileName(folder.TrimEnd('\\'))),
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
        try { Terminals.Open(p.Name, folder, shell, "-NoLogo", "-NoExit", "-ExecutionPolicy", "Bypass", "-File", script); }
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

    // ---------------------------------------------------------------- answers in the widget
    // The conversation is in ai-answer.json: "before" are the earlier questions with their answers, shown from number
    // "from" on, the rest is the last one. It goes along with each question, so the tools need not save sessions.
    static List<object> before = new List<object>();
    static int from;
    static bool instead;                                                  // again: the last answer does not count
    static string talk = "";                                              // the conversation's number in the history; "" before its first question
    static string picture = "";                                           // the one that belongs to the last question
    const int Most = 100000;                                              // characters of it that go along, the newest

    static void Recall()
    {
        Dictionary<string, object> o = null;
        try { o = Json.ReadFile(AnswerFile); } catch { }
        if (o == null) return;
        before = Json.List(Json.Get(o, "before")).ToList();
        from = Json.Int(Json.Get(o, "from"), 0);
        talk = Json.Get(o, "id") as string ?? "";
        string text = Json.Get(o, "text") as string ?? "";
        if (text != "" && !instead && Json.Get(o, "state") as string != "failed")
            before.Add(new Dictionary<string, object> { { "by", Json.Get(o, "by") }, { "question", Json.Get(o, "question") }, { "picture", Json.Get(o, "picture") as string ?? "" }, { "text", text } });
    }

    // the pictures of the conversation, the newest four, as files where the tool starts; returns their names
    static List<string> LayOut(string work)
    {
        foreach (var f in Directory.GetFiles(work, "*.png")) try { File.Delete(f); } catch { }
        var names = before.Select(b => Json.Get(b, "picture") as string).Concat(new[] { picture }).Where(n => AiHistory.PictureOk(n) && File.Exists(AiHistory.PictureFile(n))).Distinct().ToList();
        names = names.Skip(Math.Max(0, names.Count - 4)).ToList();
        foreach (var n in names) File.Copy(AiHistory.PictureFile(n), Path.Combine(work, n), true);
        return names;
    }

    static string WithConversation(string question)
    {
        var parts = new List<string>();
        int length = 0;
        for (int i = before.Count - 1; i >= 0; i--)
        {
            string seen = Json.Get(before[i], "picture") as string;
            string part = "<user>\n" + (AiHistory.PictureOk(seen) ? "[the picture " + seen + "]\n" : "") + Json.Get(before[i], "question") + "\n</user>\n<assistant>\n" + Json.Get(before[i], "text") + "\n</assistant>\n";
            if ((length += part.Length) > Most) break;
            parts.Insert(0, part);
        }
        if (parts.Count == 0) return question;
        return "Our conversation so far:\n\n" + string.Concat(parts) + "\nAnswer my next message, as a continuation of it:\n\n" + question;
    }

    // ends a running answer and waits until it is written; false: there is none
    static bool Halt()
    {
        bool any = false;
        for (int i = 0; i < 60; i++)
        {
            EventWaitHandle e;
            if (!EventWaitHandle.TryOpenExisting(StopName, out e)) return any;
            using (e) e.Set();
            any = true;
            Thread.Sleep(50);
        }
        return any;
    }

    static void Write(string by, string question, string state, string text, bool keep = true, string step = "")
    {
        if (alone != null) { alone.By = by; alone.State = state; alone.Text = text ?? ""; alone.Step = step; return; }
        var o = new Dictionary<string, object> { { "id", talk }, { "by", by }, { "question", question }, { "picture", picture }, { "state", state }, { "text", text }, { "step", step }, { "at", DateTime.UtcNow.ToString("o") }, { "before", before }, { "from", from } };
        for (int i = 0; i < 5; i++) try { Json.WriteFile(AnswerFile, o); break; } catch (IOException) { Thread.Sleep(20); }
        if (keep && !string.IsNullOrEmpty(text) && (state == "done" || state == "stopped") && AiHistory.Keep(HelperSettings.Load())) AiHistory.Save(o);
    }

    static readonly Regex Escape = new Regex(@"\x1b\[[0-9;?]*[A-Za-z]|\x1b\][^\x07]*\x07");

    // ---------------------------------------------------------------- a question that a reminder asks at its time (Remind.cs)
    // In a process of its own, next to the popup's conversation and not in it. Nobody watches: so it can only search the web and read
    // pages there. No files, no commands, no services connected with the account, also where the popup may use some of them.
    // State: done, failed, stopped. Step "off": nobody is there to ask, so another try does not help
    public sealed class Reply { public string By = "", State = "", Text = "", Step = ""; }
    static Reply alone;
    static string aloneStop;
    const int AloneMinutes = 10;
    const string AloneTools = "WebSearch,WebFetch";

    // which tool answers: the one chosen in the popup, or the first that can; null: none
    static Ai.Provider Answerer(Dictionary<string, object> s, Ai.Found found, AiSandbox.Rules rules)
    {
        var can = Ai.Usable(s, found).Where(p => AiSandbox.Answers(p, rules)).ToList();
        return can.FirstOrDefault(p => p.Id == Ai.Answerer(s)) ?? can.FirstOrDefault();
    }

    // written: when somebody typed it in. stop: the name of the event that ends it
    public static Reply AskAlone(string question, DateTime written, string stop)
    {
        Unmark();
        alone = new Reply { State = "failed", Step = "off" };
        aloneStop = stop;
        if (Ai.Off) { alone.Text = Lang.X("AI is switched off. Settings > AI"); return alone; }
        var s = HelperSettings.Load();
        var p = Answerer(s, Ai.Look(), AiSandbox.Load(s));
        if (p == null) { alone.Text = Lang.X("No AI tool that answers here is set up. Settings > AI"); return alone; }
        Func<DateTime, string> at = t => t.ToString("dddd, yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        aloneTold = "It is " + at(DateTime.Now) + ". I wrote the question below on " + at(written) + ", to be asked by itself now. I cannot answer a question back, so answer as well as you can. "
            + "Look up on the web what is new or may have changed, and do not guess. Say it if you cannot find it. "
            + "Answer in the language of the question, short, in plain text without Markdown: a few sentences or lines, only the answer.\n\n";
        Answer(p.Id, question);
        return alone;
    }
    static string aloneTold = "";

    // the answer of a reminder in the popup, to ask further: from the history; without one below the conversation there is
    public static bool Show(string id, string by, string question, string text)
    {
        if (Ai.Off || !OnBar) { LayoutToast.Tell("The AI widget is off", "On: Settings > Bar"); return false; }
        Unmark();
        if (AiHistory.Load(id) != null) Command(new[] { "reopen", id });
        else
        {
            Halt();
            Recall();
            if (!AiHistory.IdOk(talk)) talk = AiHistory.NewId();
            picture = "";
            Write(by, question, "done", text);
        }
        WinKeyMask.Press(0x11, 0x10, 0x82);
        return true;
    }

    // is it the conversation in the popup now?
    public static bool Current(string id)
    {
        try { return Json.Get(Json.ReadFile(AnswerFile), "id") as string == id; } catch { return false; }
    }

    static int Answer(string id, string question, bool withPicture = false)
    {
        var p = Ai.Find(id);
        question = (question ?? "").Trim();
        if (p == null || !p.Answers || question == "") return 2;
        if (alone == null)
        {
            Halt();                                                       // a new question ends the one before
            Recall();
            if (!AiHistory.IdOk(talk)) talk = AiHistory.NewId();
        }
        if (withPicture)
        {
            picture = AiHistory.NextPicture(talk);
            try { File.Move(PictureFile, AiHistory.PictureFile(picture)); } catch (IOException) { picture = ""; }
            DropPicture();
        }
        if (picture != "" && !p.Sees) { Write(p.Name, question, "failed", p.Name + " cannot see pictures."); return 1; }
        var s = HelperSettings.Load();
        var rules = AiSandbox.Load(s);
        bool safe = AiSandbox.Guards(p, rules);
        if (!AiSandbox.Answers(p, rules)) { Write(p.Name, question, "failed", string.Format(Lang.X("Secure answers are on, and {0} cannot answer in a sandbox. Claude Code and Codex can."), p.Name), true, "setup"); return 1; }
        string tool = safe ? Ai.Tool("sbx") : Ai.Look().Where(p);
        if (tool == null) { Write(p.Name, question, "failed", (safe ? "Docker Sandbox" : p.Name) + " is not installed.", true, safe ? "setup" : ""); return 1; }
        string model = Ai.Model(s, p, false);
        if (!Ai.ModelOk(model)) model = "";
        string effort = Ai.Effort(s, p, false);
        var args = new List<string>();
        switch (p.Id)
        {
            // Only answers: Claude Code without commands and changes to files, whatever the user's own settings allow, Codex in its
            // read-only sandbox. A text pasted into the question could hold instructions of somebody else.
            // In a sandbox, too: there only what reads, and no way to the services connected with the account. Files and commands
            // only when that was switched on in Settings.
            case "claude-code": args.Add("-p"); args.Add("--no-session-persistence");
                if (alone != null)
                {
                    args.AddRange(new[] { "--strict-mcp-config", "--tools", AloneTools, "--allowedTools", AloneTools });
                    if (safe) args.AddRange(new[] { "--setting-sources", "" });
                }
                else if (safe)
                {
                    // no settings from inside the sandbox, and files only in the folders: it could give itself more rights else
                    string can = "Read,Glob,Grep,WebSearch,WebFetch" + (rules.Commands ? ",Bash" : "");
                    args.AddRange(new[] { "--strict-mcp-config", "--setting-sources", "", "--permission-mode", "acceptEdits", "--allowedTools", can, "--tools", can + (rules.Writes != "" ? ",Write,Edit" : "") });
                    if (rules.Commands) { args.Add("--settings"); args.Add(AiSandbox.Lock(rules)); }
                    foreach (string d in new[] { rules.Folder != "" ? AiSandbox.Reads : "", rules.WritesInside }.Where(d => d != "").Distinct()) { args.Add("--add-dir"); args.Add(d); }
                }
                // it may search the web without asking: nobody could say yes here. Not open pages: that could carry something out
                else { args.Add("--disallowedTools"); args.Add("Bash,PowerShell,Edit,Write,NotebookEdit"); args.Add("--allowedTools"); args.Add("WebSearch"); }
                if (model != "") { args.Add("--model"); args.Add(model); } if (effort != "") { args.Add("--effort"); args.Add(effort); } break;
            case "codex": args.Add("exec"); args.Add("--skip-git-repo-check"); args.Add("--sandbox"); args.Add(alone == null && safe && (rules.Writes != "" || rules.Commands) ? "workspace-write" : "read-only");
                if (alone != null) args.AddRange(new[] { "-c", "web_search=live", "-c", "features.shell_tool=false" });
                else if (safe && rules.Writes != "") { args.Add("--add-dir"); args.Add(rules.WritesInside); }
                if (model != "") { args.Add("-m"); args.Add(model); } if (effort != "") { args.Add("-c"); args.Add("model_reasoning_effort=" + effort); } args.Add("-"); break;
            case "gemini-cli": if (model != "") { args.Add("-m"); args.Add(model); } break;
            case "ollama":
                if (model == "") model = OllamaModel(tool);
                if (model == "") { Write(p.Name, question, "failed", "Ollama has no model yet: ollama pull <model>"); return 1; }
                args.Add("run"); args.Add(model); break;
        }
        string work = Path.Combine(Path.GetTempPath(), "madomakase-ai", alone != null ? "reminders" : "answers");
        Directory.CreateDirectory(work);
        var pictures = LayOut(work);
        if (p.Id == "codex") args.InsertRange(args.Count - 1, pictures.Select(n => "--image=" + n));
        string look = picture == "" ? "" : "My message is about the picture " + (p.Id == "gemini-cli" ? "@" : "") + picture + " in this folder. Look at it first.\n\n";
        if (alone != null) look = aloneTold;
        else if (safe && rules.Folder != "") look = "You can read my folder " + Path.GetFileName(rules.Folder.TrimEnd('\\')) + " as " + AiSandbox.Reads + "."
            + (rules.Use == "copies" ? " Its files cannot be changed: save corrected or new files in " + AiSandbox.Copies + ", under the same names, which I see as " + AiSandbox.CopiesName + " in that folder." : rules.Use == "change" ? " When I ask for corrections or changes, change those files themselves, not a copy, whatever was said about it before." : "") + "\n\n" + look;
        if (alone == null && safe && rules.Commands) look = "You can run commands, but without internet. python3 has " + AiSandbox.Documents + ". Keep the formatting of documents.\n\n" + look;
        var known = AiModels.Of(p, tool).FirstOrDefault(m => m.Id == model);
        string by = p.Name + (model == "" ? "" : ", " + (known == null ? model : known.Name)) + (safe ? " (" + Lang.X("secure") + ")" : "");
        if (safe)
        {
            int code = Secure(p, rules, tool, args, by, question, Path.GetFullPath(work), pictures, Told(s, look + question));
            foreach (var n in pictures) try { File.Delete(Path.Combine(work, n)); } catch { }
            return code;
        }
        // "work" is empty but for the pictures: the tools may read where they start
        var i = tool.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase)
            ? new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File " + Quote(tool) + " " + string.Join(" ", args.Select(Quote)))
            : new ProcessStartInfo(tool, string.Join(" ", args.Select(Quote)));
        i.WorkingDirectory = work;
        bool created;
        using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, aloneStop ?? StopName, out created))
        {
            if (alone == null) stop.Reset();
            Write(by, question, "running", "");
            Listen(i, stop, p.Name, by, question, Told(s, look + question), null);
        }
        foreach (var n in pictures) try { File.Delete(Path.Combine(work, n)); } catch { }
        return 0;
    }

    static string Told(Dictionary<string, object> s, string question)
    {
        string rules = Ai.Instructions(s);
        return (rules == "" ? "" : "How to answer: " + rules + "\n\n") + WithConversation(question);
    }

    // Settings > AI > Secure answers: the same question, asked in the sandbox (AiSandbox.cs). When something is missing there is no
    // answer: never one from outside the sandbox in its place.
    static int Secure(Ai.Provider p, AiSandbox.Rules rules, string sbx, List<string> args, string by, string question, string work, List<string> pictures, string told)
    {
        string agent = AiSandbox.Agent(p), wrong;
        bool created;
        using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, aloneStop ?? StopName, out created))
        {
            if (alone == null) stop.Reset();
            Write(by, question, "running", "");
            string name = AiSandbox.Ready(sbx, rules, agent, stop, delegate { Write(by, question, "running", "", true, "making"); }, out wrong);
            foreach (var n in name == null ? new List<string>() : pictures)
            {
                var copied = AiSandbox.Run(sbx, new[] { "cp", Path.Combine(work, n), name + ":" + AiSandbox.Work + "/" + n }, 60, stop);
                if (!copied.Good) { wrong = copied.Said; name = null; break; }
            }
            if (stop.WaitOne(0)) { Write(by, question, "stopped", ""); return 0; }
            if (name == null) { Write(p.Name, question, "failed", wrong, true, "setup"); return 1; }
            var i = new ProcessStartInfo(sbx, string.Join(" ", AiSandbox.Ask(name, agent).Concat(args).Select(Quote)));
            string left = rules.Writes == "" ? "" : Path.Combine(rules.Writes, ".claude");
            bool tidy = alone == null && left != "" && !Directory.Exists(left);
            // it would go on in there without us: the sandbox stops, too, and is back with the next question
            bool good = Listen(i, stop, p.Name, by, question, told, delegate { if (alone == null) AiSandbox.Run(sbx, new[] { "stop", name }, 30); });
            if (!good && !AiSandbox.SignedIn(sbx, agent)) Write(p.Name, question, "failed", string.Format(Lang.X("{0} is not signed in for the sandbox yet."), p.Name), true, "setup");
            if (alone != null) return 0;                                  // it wrote nothing, and the popup may be asking in the same sandbox
            if (rules.Writes != "" || rules.Commands) { if (!stop.WaitOne(0)) AiSandbox.Run(sbx, new[] { "stop", name }, 30); }          // why: see AiSandbox.cs
            else if (pictures.Count > 0 && !stop.WaitOne(0)) AiSandbox.Run(sbx, new[] { "exec", name, "rm", "-f" }.Concat(pictures.Select(n => AiSandbox.Work + "/" + n)), 30);
            // Claude Code leaves an empty folder of its own where it wrote; what is not empty stays (Delete refuses it)
            if (tidy) foreach (string d in new[] { Path.Combine(left, ".cc-writes"), left }) try { if (Directory.Exists(d)) Directory.Delete(d); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return 0;
    }

    // Runs the tool and writes what it says while it comes. false: it failed.
    static bool Listen(ProcessStartInfo i, EventWaitHandle stop, string name, string by, string question, string told, Action halted)
    {
        i.UseShellExecute = false; i.CreateNoWindow = true;
        i.RedirectStandardInput = i.RedirectStandardOutput = i.RedirectStandardError = true;
        i.StandardOutputEncoding = i.StandardErrorEncoding = new UTF8Encoding(false);
        // started from a Claude Code session, the helper would pass that on: Claude Code then refuses
        foreach (var k in i.EnvironmentVariables.Keys.Cast<string>().Where(k => k.StartsWith("CLAUDECODE", StringComparison.OrdinalIgnoreCase) || k.StartsWith("CLAUDE_CODE_", StringComparison.OrdinalIgnoreCase)).ToList())
            i.EnvironmentVariables.Remove(k);
        i.EnvironmentVariables["NO_COLOR"] = "1";
        bool good = true;
        var text = new StringBuilder();
        var error = new StringBuilder();
        bool stopped = false;
        using (var proc = Process.Start(i))
        {
            var watch = ThreadPool.RegisterWaitForSingleObject(stop, delegate { stopped = true; try { proc.Kill(); } catch { } }, null, alone != null ? AloneMinutes * 60000 : Timeout.Infinite, true);
            proc.ErrorDataReceived += (o, e) => { if (e.Data != null) lock (error) error.AppendLine(e.Data); };
            proc.BeginErrorReadLine();
            var input = new StreamWriter(proc.StandardInput.BaseStream, new UTF8Encoding(false));
            input.Write(told);
            input.Close();
            var last = DateTime.MinValue;
            var buffer = new char[2048];
            for (int n; (n = proc.StandardOutput.Read(buffer, 0, buffer.Length)) > 0; )
            {
                text.Append(buffer, 0, n);
                if (DateTime.UtcNow - last > TimeSpan.FromMilliseconds(250)) { Write(by, question, "running", Escape.Replace(text.ToString(), "")); last = DateTime.UtcNow; }
            }
            if (!proc.WaitForExit(300000)) try { proc.Kill(); } catch { }
            watch.Unregister(null);
            string answer = Escape.Replace(text.ToString(), "").Trim();
            good = stopped || proc.ExitCode == 0;
            if (stopped) { Write(by, question, "stopped", answer); if (halted != null) halted(); }
            else if (proc.ExitCode != 0 && (answer == "" || halted != null || alone != null)) Write(name, question, "failed", answer != "" ? answer : Escape.Replace(error.ToString(), "").Trim());
            else Write(by, question, "done", answer);
        }
        return good;
    }

    // ---------------------------------------------------------------- the folder: Windows' own dialog
    [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class FileOpenDialog { }
    [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr parent);
        void SetFileTypes(uint count, IntPtr types);
        void SetFileTypeIndex(uint index);
        void GetFileTypeIndex(out uint index);
        void Advise(IntPtr sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint options);
        void GetOptions(out uint options);
        void SetDefaultFolder(IShellItem item);
        void SetFolder(IShellItem item);
        void GetFolder(out IShellItem item);
        void GetCurrentSelection(out IShellItem item);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetResult(out IShellItem item);
    }
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem
    {
        void BindToHandler(IntPtr bc, ref Guid handler, ref Guid iid, out IntPtr result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr bc, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    // null: cancelled
    public static string PickFolder(string title, string start)
    {
        string chosen = null;
        OnSta(delegate
        {
            using (var owner = new Form { TopMost = true, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, Opacity = 0, Size = new Size(1, 1), StartPosition = FormStartPosition.Manual, Location = Cursor.Position })
            {
                owner.Show();
                owner.Activate();
                var d = (IFileDialog)new FileOpenDialog();
                try
                {
                    d.SetOptions(0x20 | 0x40 | 0x800);                         // folders, file system only, must exist
                    d.SetTitle(title);
                    d.SetOkButtonLabel("Start here");
                    if (Directory.Exists(start))
                    {
                        IShellItem at;
                        var iid = typeof(IShellItem).GUID;
                        try { SHCreateItemFromParsingName(start, IntPtr.Zero, ref iid, out at); d.SetFolder(at); } catch { }
                    }
                    if (d.Show(owner.Handle) == 0)
                    {
                        IShellItem result;
                        d.GetResult(out result);
                        string path;
                        result.GetDisplayName(0x80058000 /* SIGDN_FILESYSPATH */, out path);
                        chosen = path;
                    }
                }
                finally { Marshal.ReleaseComObject(d); }
            }
        });
        return chosen;
    }
}
