// PhoneDoor: answers the user's phones (Phones.cs) from the sandbox of the AI widget. The protocol is in AiDoor.cs, the files in AiFolders.cs,
// what was spoken, and tasks, in PhoneVoice.cs.
//
//   MadomakaseHelper.exe --phone serve <pid>     listens. A process of its own, only while it is switched on in Settings > AI: what comes in from
//                                            the network is not read by the helper itself. It ends with the helper (pid)
//   MadomakaseHelper.exe --phone answer <event> <pid>  one question, as it came, on its standard input; the answer line by line on its standard output.
//                                            Asked like one of the widget (AiLaunch.ForPhone), with the same rules
// - Only from the sandbox. Without it there is no answer: what somebody asks from outside never reaches a tool on this PC itself.
// - Nothing is written down: no question, no answer.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

static class PhoneDoor
{
    // ---------------------------------------------------------------- in the helper: it is there while it is switched on
    static readonly object gate = new object();
    static Action<string> log = delegate { };
    static Process door;
    static int failed;
    static Timer again;

    public static void Start(Action<string> l) { log = l; LoadSettings(); }

    public static void LoadSettings()
    {
        bool on = Phones.On(HelperSettings.Load()) && Phones.Installed != "";
        lock (gate)
        {
            if (on == (door != null)) return;
            failed = 0;
            if (on) Open(); else { var d = door; door = null; try { d.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }
        }
    }

    static void Open()
    {
        var p = new Process { StartInfo = Me("serve " + Process.GetCurrentProcess().Id), EnableRaisingEvents = true };
        // a few times, always later: another program may have the port for a while
        p.Exited += delegate
        {
            lock (gate)
            {
                if (door != p) return;                                   // switched off
                log("phones: ended");
                if (++failed > 6) return;                                // Settings > Health says that nobody answers
                again = new Timer(delegate { lock (gate) if (door == p) Open(); }, null, failed * 10000, Timeout.Infinite);
            }
        };
        door = p;
        p.Start();
    }

    static ProcessStartInfo Me(string what) { return new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--phone " + what) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(HelperSettings.FilePath) }; }

    // ---------------------------------------------------------------- the two processes
    public static int Command(string[] a)
    {
        int pid;
        if (a.Length == 2 && a[0] == "serve" && int.TryParse(a[1], out pid)) return Serve(pid);
        if (a.Length == 3 && a[0] == "answer" && int.TryParse(a[2], out pid)) return Answer(a[1], pid);
        return 2;
    }

    // ends this process when that one does
    static void EndWith(int pid, Action first)
    {
        Process p;
        try { p = Process.GetProcessById(pid); } catch (ArgumentException) { Environment.Exit(0); return; }
        new Thread(delegate() { p.WaitForExit(); first(); Environment.Exit(0); }) { IsBackground = true }.Start();
    }

    static int Serve(int pid)
    {
        AiLaunch.Unmark();
        EndWith(pid, delegate { });
        try { return HttpDoor.Run(Phones.Port, Calendar.AtHome, Handle, delegate { }); }
        catch (System.Net.HttpListenerException e) { ErrorLog.Add("phones", e); return 1; }
    }

    static readonly SemaphoreSlim answers = new SemaphoreSlim(2);

    static void Handle(Call c)
    {
        // a browser says where a page is from; the app never does
        var p = c.Page ? null : Phones.Who(c.Key);
        if (p == null) { c.End(401, (Dictionary<string, object>)null); return; }
        var s = HelperSettings.Load();
        var rules = AiSandbox.Load(s);
        var who = AiSandbox.Who(s);
        bool ready = !Ai.Off && AiSandbox.Used(rules);
        switch (c.What)
        {
            case "GET /hello":
                var hello = new Dictionary<string, object> { { "v", 1 }, { "keep", true }, { "beside", true }, { "name", Environment.MachineName }, { "device", p.Name }, { "who", who.Id }, { "rules", Told(rules) } };
                PhoneVoice.Tell(hello);
                c.End(200, hello);
                break;
            case "POST /wake":
                c.End(200, new Dictionary<string, object>());
                if (ready) AiSandbox.Wake(Ai.Tool("sbx"), rules, AiSandbox.Agent(who));
                break;
            case "POST /ask":
                byte[] body = c.Read(Asked.MostBytes);
                var asked = body == null ? null : Asked.Understand(body, who);
                if (asked == null) c.End(400, (Dictionary<string, object>)null); else Answering.Ask(p.Id, c, asked, a => Work(a, body));
                break;
            case "GET /answer": Answering.More(p.Id, c); break;
            case "POST /stop": Answering.Halt(p.Id, c); break;
            case "GET /files": case "GET /file": case "PUT /file":
                if (ready) Files.Handle(c, rules, delegate { });
                else c.End(403, new Dictionary<string, object> { { "error", "The sandbox of the AI is off on that PC" } });
                break;
            default: if (!PhoneVoice.Handle(c)) c.End(404, (Dictionary<string, object>)null); break;
        }
    }

    // what the AI may do here, for the app to show
    static Dictionary<string, object> Told(AiSandbox.Rules r)
    {
        return new Dictionary<string, object> { { "net", r.Net }, { "hosts", r.Net == "only" ? r.Allow : new List<string>() }, { "commands", r.Commands }, { "files", true }, { "folders", r.More.Select(m => Path.GetFileName(m.Folder)).ToList() } };
    }

    // one question, in a process of its own: it is asked there as one of the widget
    static void Work(Answering a, byte[] body)
    {
        bool turn = false;
        try
        {
            if (!(turn = answers.Wait(60000))) { a.End("failed", Lang.X("This PC is busy with other questions. Try again in a moment")); return; }
            string name = Guid.NewGuid().ToString("N");
            bool created;
            using (var halt = new EventWaitHandle(false, EventResetMode.ManualReset, StopName + name, out created))
            {
                var i = Me("answer " + name + " " + Process.GetCurrentProcess().Id);
                i.RedirectStandardInput = i.RedirectStandardOutput = true;
                i.StandardOutputEncoding = new UTF8Encoding(false);
                using (var p = Process.Start(i))
                {
                    var watch = ThreadPool.RegisterWaitForSingleObject(a.Stop, delegate { halt.Set(); }, null, Timeout.Infinite, true);
                    try { using (var to = p.StandardInput.BaseStream) to.Write(body, 0, body.Length); } catch (IOException) { }
                    for (string line; (line = p.StandardOutput.ReadLine()) != null; )
                    {
                        Dictionary<string, object> o;
                        try { o = Json.Obj(Json.Parse(line)); } catch (ArgumentException) { continue; }
                        if (o == null) continue;
                        if (o.ContainsKey("end")) a.End(Json.Get(o, "end") as string == "done" ? "done" : "failed", Json.Get(o, "text") as string); else a.Say(o);
                    }
                    p.WaitForExit();
                    watch.Unregister(null);
                }
            }
        }
        finally { if (turn) answers.Release(); }
    }

    const string StopName = @"Local\MadomakaseHelper.Ai.Phone.";
    static int Answer(string name, int pid)
    {
        byte[] body;
        using (var from = Console.OpenStandardInput()) using (var m = new MemoryStream()) { from.CopyTo(m); body = m.ToArray(); }
        var asked = Asked.Understand(body, AiSandbox.Who(HelperSettings.Load()));
        if (asked == null || !System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[0-9a-f]{32}\z")) return 2;
        string stop = StopName + name;
        // switched off, or madomakase ended: the answer ends, too, and the sandbox gets a moment to stop
        EndWith(pid, delegate { EventWaitHandle e; if (EventWaitHandle.TryOpenExisting(stop, out e)) using (e) e.Set(); Thread.Sleep(20000); });
        using (var to = Console.OpenStandardOutput())
        {
            Action<Dictionary<string, object>> say = o => { byte[] b = Call.Bytes(o, "\n"); lock (to) try { to.Write(b, 0, b.Length); to.Flush(); } catch (IOException) { } };
            string sent = "", step = "";
            Action<string> more = text =>
            {
                // at the end what stands around the answer is cut off: that is there already, or nothing
                if (text.Length > sent.Length && text.StartsWith(sent, StringComparison.Ordinal)) { say(new Dictionary<string, object> { { "add", text.Substring(sent.Length) } }); sent = text; }
            };
            var r = AiLaunch.ForPhone(asked, stop, now =>
            {
                if (now.State != "running") return;
                if (now.Step != step) { step = now.Step; if (step != "") say(new Dictionary<string, object> { { "step", step } }); }
                more(now.Text.TrimStart());
            });
            if (r.State == "done" || r.State == "stopped") more(r.Text);
            say(new Dictionary<string, object> { { "end", r.State == "done" ? "done" : "failed" }, { "text", r.State != "failed" || r.Text.Trim() == sent.Trim() ? "" : r.Text } });
        }
        return 0;
    }
}
