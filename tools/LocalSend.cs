// LocalSend: what the bar's LocalSend widget (MadoLocalSend.qml) shows and does.
//
// The app has no interface for other programs, and devices only take files from a sender with a certificate of its own. So
// sending and searching is done by LocalSend's official command line tool, "localsend-cli", which the widget fetches after a
// click (from LocalSend's releases on GitHub, if the checksum is right). It has an identity of its own; the app's private
// key, which is in the app's settings.json, is never used. From that file only the device's name, the folder and the list
// of received files are taken.
//
//   MadomakaseHelper.exe --localsend state | scan | setup | app | start | quit | folder | cancel | dismiss
//                                 pick-files | pick-folder | clipboard | payload <path>... | send <address> <name>
//                                 open <number> | show <number> | copy <number>      a received file, 0: the newest
// Each is a process of its own. Results are in localsend.json (the app), localsend-devices.json and localsend-send.json next
// to settings.json. The running helper keeps the first one up to date and says when something was received.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

static class LocalSend
{
    const string Repository = "localsend/localsend", CancelName = @"Local\MadomakaseHelper.LocalSend.Cancel";
    const int Port = 53318;                                          // the app has 53317
    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    static string ToolFolder { get { return Path.Combine(Folder, "localsend"); } }
    static string Tool { get { return Path.Combine(ToolFolder, "localsend-cli.exe"); } }
    static string AppFile { get { return Path.Combine(Folder, "localsend.json"); } }
    static string DevicesFile { get { return Path.Combine(Folder, "localsend-devices.json"); } }
    static string SendFile { get { return Path.Combine(Folder, "localsend-send.json"); } }

    static Dictionary<string, object> Read(string file)
    {
        try { if (File.Exists(file)) return Json.ReadFile(file) ?? new Dictionary<string, object>(); } catch { }
        return new Dictionary<string, object>();
    }

    static void Write(string file, object o)
    {
        for (int i = 0; i < 5; i++) try { Json.WriteFile(file, o); return; } catch (IOException) { Thread.Sleep(30); } catch { return; }
    }

    // ---------------------------------------------------------------- the app
    static string App()
    {
        foreach (var p in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData })
            foreach (var sub in new[] { @"LocalSend\localsend_app.exe", @"Programs\LocalSend\localsend_app.exe" })
            {
                string f = Path.Combine(Environment.GetFolderPath(p), sub);
                if (File.Exists(f)) return f;
            }
        foreach (var p in Process.GetProcessesByName("localsend_app")) using (p) try { return p.MainModule.FileName; } catch { }
        return null;
    }

    static bool Running { get { var all = Process.GetProcessesByName("localsend_app"); foreach (var p in all) p.Dispose(); return all.Length > 0; } }

    public static bool Installed { get { return App() != null; } }

    // a screenshot: chosen for sending in the widget's popup, or in LocalSend itself where the widget is off
    public static int Share(string file)
    {
        bool there = false;
        try
        {
            var l = Json.ReadFile(HelperSettings.LayoutFile);
            there = BarOrderParts.Any(s => Json.List(Json.Get(l, s)).Contains("localsend")) && !Json.List(Json.Get(l, "hidden")).Contains("localsend");
        }
        catch { }
        if (!there) { using (Process.Start(new ProcessStartInfo(App(), Quote(file)) { UseShellExecute = false })) return 0; }
        Payload("files", new List<string> { file });
        WinKeyMask.Press(0x11, 0x10, 0x80);                                  // Ctrl+Shift+F17, see Launcher.cs
        return 0;
    }
    static readonly string[] BarOrderParts = { "left", "center", "right" };

    static string AppSettings(string app)
    {
        string portable = app == null ? null : Path.Combine(Path.GetDirectoryName(app), "settings.json");
        return portable != null && File.Exists(portable) ? portable : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LocalSend", "settings.json");
    }

    sealed class Received { public string Id, Name, Path, From; public bool Message; public long Size; public DateTime At; }
    sealed class AppData { public string Alias = Environment.MachineName, Folder = ""; public List<Received> Received = new List<Received>(); }

    // the app's name on the network, its folder and what it received, newest first
    static AppData Look(string app)
    {
        var a = new AppData();
        try
        {
            var s = Json.ReadFile(AppSettings(app));
            var name = Json.Get(s, "flutter.ls_alias") as string;
            if (!string.IsNullOrEmpty(name)) a.Alias = name;
            a.Folder = Json.Get(s, "flutter.ls_destination") as string ?? "";
            a.Received = Json.List(Json.Get(s, "flutter.ls_receive_history")).Select(x => x is string ? Json.Parse((string)x) : x).Select(d => new Received
            {
                Id = Json.Get(d, "id") as string ?? "", Name = Json.Get(d, "fileName") as string ?? "", Path = Json.Get(d, "path") as string ?? "", From = Json.Get(d, "senderAlias") as string ?? "",
                Message = Json.Bool(Json.Get(d, "isMessage"), false), Size = Convert.ToInt64(Json.Get(d, "fileSize") ?? 0L), At = Time(Json.Get(d, "timestamp"))
            }).OrderByDescending(r => r.At).ToList();
        }
        catch { }                                                    // not there yet, or being written
        if (a.Folder == "" || !Directory.Exists(a.Folder)) a.Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        return a;
    }

    static DateTime Time(object o)
    {
        DateTime t;
        return DateTime.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t) ? t : DateTime.MinValue;
    }

    static string lastState;

    static List<Received> Publish()
    {
        string app = App();
        var a = Look(app);
        var state = new Dictionary<string, object>
        {
            { "installed", app != null }, { "running", app != null && Running }, { "tool", File.Exists(Tool) }, { "alias", a.Alias }, { "folder", a.Folder },
            // of a message only that there is one: its text stays in the app until it is asked for
            { "received", a.Received.Take(5).Select(r => (object)new Dictionary<string, object> {
                { "name", r.Message ? "Message" : r.Name }, { "from", r.From }, { "message", r.Message }, { "there", r.Message || File.Exists(r.Path) }, { "size", r.Message ? "" : Size(r.Size) },
                { "at", r.At.ToString("o", CultureInfo.InvariantCulture) } }).ToList() }
        };
        string text = Json.Write(state);
        if (text != lastState || !File.Exists(AppFile)) { Write(AppFile, state); lastState = text; }
        return a.Received;
    }

    static string Size(long n)
    {
        double v = n;
        int unit = 0;
        while (v >= 1000 && unit < 4) { v /= 1000; unit++; }
        return (unit == 0 ? n.ToString(CultureInfo.CurrentCulture) : v.ToString("0.0", CultureInfo.CurrentCulture)) + " " + new[] { "B", "KB", "MB", "GB", "TB" }[unit];
    }

    // ---------------------------------------------------------------- the running helper
    static System.Threading.Timer timer;
    static FileWatch watch;
    static readonly object looking = new object();
    static string newest;

    public static void Start(Action<string> log)
    {
        timer = new System.Threading.Timer(delegate
        {
            bool there = App() != null;
            if (!Fullscreen.Now) News(log);
            if (there && watch == null)
                try { string f = AppSettings(App()); if (Directory.Exists(Path.GetDirectoryName(f))) watch = new FileWatch(f, null, delegate { News(log); }); } catch (Exception e) { log(ErrorLog.Add("localsend", e)); }
            timer.Change(there ? 15000 : 60000, Timeout.Infinite);       // only whether it runs: files received are heard of at once (watch)
        }, null, 3000, Timeout.Infinite);
    }

    static void News(Action<string> log)
    {
        lock (looking)
            try
            {
                var r = Publish();
                string id = r.Count == 0 ? "" : r[0].Id;
                if (newest != null && id != newest)
                {
                    string before = newest;
                    var fresh = r.TakeWhile(x => x.Id != before).Where(x => DateTime.UtcNow - x.At < TimeSpan.FromMinutes(2)).ToList();
                    if (fresh.Count > 0) LayoutToast.Notify("localsend", fresh.Count > 1 ? fresh.Count + " files received" : fresh[0].Message ? "Message received" : Short(fresh[0].Name), "LocalSend, from " + Short(fresh[0].From));
                }
                newest = id;
            }
            catch (Exception e) { log(ErrorLog.Add("localsend", e)); }
    }

    static string Short(string s) { s = Regex.Replace(s, @"[\x00-\x1f]", " "); return s.Length > 48 ? s.Substring(0, 45) + "..." : s; }

    // ---------------------------------------------------------------- commands
    public static int Command(string[] a)
    {
        if (a.Length == 0) return 2;
        try
        {
            switch (a[0])
            {
                case "state": Publish(); return 0;
                case "setup": return Setup();
                case "scan": return Scan();
                case "cancel":
                    EventWaitHandle stop;
                    if (EventWaitHandle.TryOpenExisting(CancelName, out stop)) using (stop) stop.Set();
                    return 0;
                case "dismiss": Change(s => s.Remove("transfer")); return 0;
                case "app": case "start": return Open(a[0] == "start");
                case "quit":
                    foreach (var p in Process.GetProcessesByName("localsend_app")) using (p) { p.Kill(); p.WaitForExit(2000); }      // closing its window only hides it in the tray
                    Publish();
                    return 0;
                case "folder": Process.Start(Trusted.Explorer, "\"" + Look(App()).Folder + "\""); return 0;
                case "clipboard": Payload("clipboard", null); return 0;
                case "payload": Payload("files", a.Skip(1).ToList()); return 0;
                case "pick-files": case "pick-folder": return Pick(a[0] == "pick-folder");
                case "send": return a.Length < 3 ? 2 : Send(a[1], a[2]);
                case "open": case "show": case "copy": return a.Length < 2 ? 2 : Item(a[0], int.Parse(a[1]));
            }
            return 2;
        }
        catch (Exception e) { Transfer("failed", "", 0, (e.InnerException ?? e).Message); return 1; }
    }

    static int Open(bool hidden)
    {
        string app = App();
        if (app == null) return 1;
        Process.Start(new ProcessStartInfo(app, hidden ? "--hidden" : "") { UseShellExecute = true });
        for (int i = 0; i < 20 && !Running; i++) Thread.Sleep(150);
        Publish();
        return 0;
    }

    // ---------------------------------------------------------------- received files
    // opening these would run something: they are only shown in their folder. Windows is asked, too, which kinds it takes for
    // dangerous, and which ones run without their ending (PATHEXT: Python and others add theirs).
    static readonly Regex Runs = new Regex(@"\.(exe|com|scr|pif|msi|msix|msixbundle|appx|appxbundle|appinstaller|bat|cmd|ps1|psm1|psd1|vbs|vbe|js|jse|wsf|wsh|hta|reg|lnk|url|jar|cpl|dll|inf|msc|chm|hlp|application|appref-ms|gadget|scf|iso|img|vhdx?|py|pyw|pyz|pyzw|" +
        "msp|mst|msu|ws|wsb|wsc|sct|shb|shs|ps1xml|cdxml|settingcontent-ms|library-ms|search-ms|searchconnector-ms|theme|themepack|deskthemepack|diagcab|diagpkg|ppkg|jnlp|rdp|rdpx|website|xbap|" +
        // Office: macros, add-ins, and files that fetch data
        "xll|xla|xlam|xlsm|xltm|xlsb|docm|dotm|pptm|potm|ppsm|ppam|sldm|one|onepkg|onetoc2|iqy|oqy|rqy|dqy|slk|odc|ad[ep]|md[abew]|accd[aber]|mam|mof|osd)$", RegexOptions.IgnoreCase);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern bool AssocIsDangerous(string ending);

    public static bool IsRunnable(string path)
    {
        string name = path.TrimEnd(' ', '.'), ending = Path.GetExtension(name);
        return Runs.IsMatch(name) || ending != "" && (AssocIsDangerous(ending) || (Environment.GetEnvironmentVariable("PATHEXT") ?? "").Split(';').Contains(ending, StringComparer.OrdinalIgnoreCase));
    }

    static int Item(string what, int number)
    {
        var all = Look(App()).Received;
        if (number < 0 || number >= all.Count) return 1;
        var r = all[number];
        if (r.Message) { OnSta(delegate { Clipboard.SetText(r.Name); }); LayoutToast.Tell("Message copied", "LocalSend, from " + Short(r.From)); return 0; }
        if (!File.Exists(r.Path)) { LayoutToast.Tell("Not there any more", Short(r.Name)); return 1; }
        if (what == "copy") { OnSta(delegate { Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { r.Path }); }); LayoutToast.Tell("File copied", Short(r.Name)); return 0; }
        if (what == "open" && !IsRunnable(r.Path)) Process.Start(new ProcessStartInfo(r.Path) { UseShellExecute = true });
        else Process.Start(Trusted.Explorer, "/select,\"" + r.Path + "\"");
        return 0;
    }

    static void OnSta(ThreadStart what)                              // the clipboard and dialogs need such a thread
    {
        Exception error = null;
        var t = new Thread(delegate() { try { what(); } catch (Exception e) { error = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw error;
    }

    // ---------------------------------------------------------------- what to send
    static void Payload(string kind, List<string> paths)
    {
        string label = "";
        if (kind == "clipboard")
        {
            OnSta(delegate
            {
                if (Clipboard.ContainsFileDropList()) paths = Clipboard.GetFileDropList().Cast<string>().ToList();
                else if (Clipboard.ContainsImage()) label = "Picture in the clipboard";
                else if (Clipboard.ContainsText()) label = "Text in the clipboard (" + Clipboard.GetText().Length + " characters)";      // not the text itself
            });
            if (paths != null) kind = "files"; else if (label == "") kind = "none";
        }
        if (kind == "files")
        {
            paths = paths.Where(p => File.Exists(p) || Directory.Exists(p)).Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (paths.Count == 0) kind = "none";
            else if (paths.Count == 1) label = Path.GetFileName(paths[0].TrimEnd('\\')) + (File.Exists(paths[0]) ? " (" + Size(new FileInfo(paths[0]).Length) + ")" : " (folder)");
            else label = paths.Count + " items: " + string.Join(", ", paths.Take(5).Select(p => Path.GetFileName(p.TrimEnd('\\'))));
        }
        Change(s =>
        {
            s["payload"] = new Dictionary<string, object> { { "kind", kind }, { "label", kind == "none" ? "The clipboard has nothing to send" : label }, { "paths", kind == "files" ? paths : new List<string>() } };
            s.Remove("transfer");
        });
    }

    static int Pick(bool folder)
    {
        List<string> paths = null;
        OnSta(delegate
        {
            using (var owner = new Form { TopMost = true, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, Opacity = 0, Size = new System.Drawing.Size(1, 1), StartPosition = FormStartPosition.Manual, Location = Cursor.Position })
            {
                owner.Show();
                owner.Activate();
                if (folder)
                    using (var d = new FolderBrowserDialog { Description = Lang.T("Send a folder with LocalSend", "Einen Ordner mit LocalSend senden"), ShowNewFolderButton = false }) { if (d.ShowDialog(owner) == DialogResult.OK) paths = new List<string> { d.SelectedPath }; }
                else
                    using (var d = new OpenFileDialog { Title = Lang.T("Send files with LocalSend", "Dateien mit LocalSend senden"), Multiselect = true, CheckFileExists = true }) { if (d.ShowDialog(owner) == DialogResult.OK) paths = d.FileNames.ToList(); }
            }
        });
        if (paths == null) return 1;
        Payload("files", paths);
        return 0;
    }

    // ---------------------------------------------------------------- localsend-cli
    static void Change(Action<Dictionary<string, object>> change) { var s = Read(SendFile); change(s); Write(SendFile, s); }

    // state: setup, waiting, sending, done, failed
    static void Transfer(string state, string to, int percent, string note)
    {
        Change(s => s["transfer"] = new Dictionary<string, object> { { "state", state }, { "to", to }, { "percent", percent }, { "note", note } });
    }

    static int Setup()
    {
        const string What = "Fetching LocalSend's command line tool";
        Transfer("setup", "", 0, What);
        string arch = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? "";
        var name = new Regex("^LocalSend-CLI-[0-9.]+-windows-" + (arch == "ARM64" ? "arm-64" : "x86-64") + @"\.exe$");
        var a = GitHubRelease.Latest(Repository).Assets.FirstOrDefault(x => name.IsMatch(x.Name));
        if (a == null) throw new InvalidDataException("LocalSend's newest release has no command line tool for this PC");
        Directory.CreateDirectory(ToolFolder);
        GitHubRelease.Download(a, Tool, p => { if (p % 5 == 0) Transfer("setup", "", p, What); });
        Change(s => s.Remove("transfer"));
        Publish();
        return 0;
    }

    static Process Run(string arguments, bool input)
    {
        var i = new ProcessStartInfo(Tool, "--alias " + Quote(Look(App()).Alias) + " --port " + Port + " " + arguments)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = input,
            StandardOutputEncoding = new UTF8Encoding(false), StandardErrorEncoding = new UTF8Encoding(false)
        };
        i.EnvironmentVariables["XDG_CONFIG_HOME"] = ToolFolder;      // its identity: apart from one the user may have for it
        return Process.Start(i);
    }

    // one argument as Windows programs read their command line
    public static string Quote(string a) { return Terminals.Quote(a); }

    static readonly Regex Escape = new Regex(@"\x1b\[[0-9;?]*[A-Za-z]"), Redraw = new Regex(@"\x1b\[(1?G|2?K)");

    // its output as it comes: lines, and the progress that it draws over itself
    static void Listen(Process p, Action<string> line)
    {
        var text = new StringBuilder();
        var buffer = new char[1024];
        for (int n; (n = p.StandardOutput.Read(buffer, 0, buffer.Length)) > 0; )
        {
            text.Append(buffer, 0, n);
            var parts = Redraw.Replace(text.ToString(), "\n").Split('\r', '\n');
            for (int i = 0; i < parts.Length - 1; i++) Say(parts[i], line);
            // the last one may go on; a progress bar is whole at once and has no end of its own
            string rest = parts[parts.Length - 1];
            if (Percent(Escape.Replace(rest, "")) >= 0) Say(rest, line);
            text.Clear();
            text.Append(rest);
        }
        Say(text.ToString(), line);
    }

    static void Say(string raw, Action<string> line) { string l = Escape.Replace(raw, "").Trim(); if (l.Length > 0) line(l); }

    // Searching: the tool has no command for it, but names every device it meets while it looks for the one to send to. Here
    // that is a name nobody has, so nothing is ever sent.
    static int Scan()
    {
        if (!File.Exists(Tool)) return 1;
        bool created;
        using (var one = new Mutex(true, @"Local\MadomakaseHelper.LocalSend.Scan", out created))
        {
            if (!created) return 0;
            var devices = Json.List(Json.Get(Read(DevicesFile), "devices")).OfType<Dictionary<string, object>>().ToList();
            foreach (var d in devices) d["here"] = false;
            var own = new HashSet<string>(NetworkInterface.GetAllNetworkInterfaces().SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(u => Plain(u.Address.ToString())));
            Action<bool> save = searching => Write(DevicesFile, new Dictionary<string, object> { { "searching", searching }, { "devices", devices
                .OrderByDescending(d => Json.Bool(Json.Get(d, "here"), false)).ThenBy(d => Json.Get(d, "name") as string, StringComparer.OrdinalIgnoreCase).Take(12).Cast<object>().ToList() } });
            save(true);
            try
            {
                using (var p = Run("send --to " + Quote("madomakase-search-" + Guid.NewGuid().ToString("N")) + " --text -", true))
                using (new System.Threading.Timer(delegate { try { p.Kill(); } catch { } }, null, 20000, Timeout.Infinite))
                {
                    p.ErrorDataReceived += delegate { };
                    p.BeginErrorReadLine();
                    p.StandardInput.Write("x");
                    p.StandardInput.Close();
                    Listen(p, l =>
                    {
                        string name, address;
                        if (!Device(l, out name, out address) || own.Contains(Plain(address))) return;
                        // the same one again, or it has got another address
                        devices.RemoveAll(d => Json.Get(d, "address") as string == address || Json.Get(d, "name") as string == name && !Json.Bool(Json.Get(d, "here"), false));
                        devices.Add(new Dictionary<string, object> { { "name", name }, { "address", address }, { "here", true } });
                        save(true);
                    });
                    p.WaitForExit();
                }
            }
            finally { save(false); }
        }
        return 0;
    }

    // "D Nice Orange (192.168.1.20)"
    public static bool Device(string line, out string name, out string address)
    {
        var m = Regex.Match(line, @"^D (.+) \(([^()]+)\)$");
        IPAddress ip;
        name = m.Groups[1].Value;
        address = m.Groups[2].Value;
        return m.Success && IPAddress.TryParse(address, out ip);
    }

    static string Plain(string ip) { int i = ip.IndexOf('%'); return i < 0 ? ip : ip.Substring(0, i); }

    static int Send(string address, string name)
    {
        IPAddress ip;
        if (!IPAddress.TryParse(address, out ip)) return 2;
        bool created;
        using (var one = new Mutex(true, @"Local\MadomakaseHelper.LocalSend.Send", out created))
        using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, CancelName))
        {
            if (!created) return 1;
            stop.Reset();
            var payload = Json.Get(Read(SendFile), "payload");
            string kind = Json.Get(payload, "kind") as string, what = Json.Get(payload, "label") as string ?? "", text = null, temporary = null;
            var paths = Json.List(Json.Get(payload, "paths")).OfType<string>().Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
            if (kind == "clipboard")
                OnSta(delegate
                {
                    if (Clipboard.ContainsImage())
                    {
                        temporary = Path.Combine(Path.GetTempPath(), "Clipboard " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ".png");
                        using (var i = Clipboard.GetImage()) i.Save(temporary, System.Drawing.Imaging.ImageFormat.Png);
                        paths = new List<string> { temporary };
                    }
                    else if (Clipboard.ContainsText()) text = Clipboard.GetText();
                });
            if (string.IsNullOrEmpty(text) && paths.Count == 0) { Transfer("failed", name, 0, "There is nothing to send any more"); return 1; }
            try { return Send(address, name, paths, text, what, stop); }
            finally { if (temporary != null) try { File.Delete(temporary); } catch { } }
        }
    }

    static int Send(string address, string name, List<string> paths, string text, string what, EventWaitHandle stop)
    {
        Transfer("waiting", name, 0, "Waiting for " + name + " to accept");
        // the paths are whole ones, so none can be taken for an option; the text goes another way, it is nobody's business
        using (var p = Run("send --to " + address + (text != null ? " --text -" : " " + string.Join(" ", paths.Select(Quote))), text != null))
        {
            var error = new StringBuilder();
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) error.Append(e.Data).Append('\n'); };
            p.BeginErrorReadLine();
            if (text != null)
            {
                var b = new UTF8Encoding(false).GetBytes(text);
                p.StandardInput.BaseStream.Write(b, 0, b.Length);
                p.StandardInput.Close();
            }
            bool cancelled = false;
            var waiting = ThreadPool.RegisterWaitForSingleObject(stop, delegate { cancelled = true; try { p.Kill(); } catch { } }, null, Timeout.Infinite, true);
            string reason = "";
            int percent = 0;
            Listen(p, l =>
            {
                int now = Percent(l);
                if (now > percent) Transfer("sending", name, percent = now, "Sending to " + name);
                else if (now < 0 && l.StartsWith("S ")) { int i = l.IndexOf(": ", StringComparison.Ordinal); reason = i < 0 ? l.Substring(2) : l.Substring(i + 2); }
            });
            p.WaitForExit();
            waiting.Unregister(null);
            if (cancelled) { Transfer("failed", name, 0, "Cancelled"); return 1; }
            if (p.ExitCode == 0)
            {
                Transfer("done", name, 100, "Sent to " + name);
                LayoutToast.Tell("Sent to " + Short(name), Short(what));
                return 0;
            }
            reason = Reason(reason, error.ToString(), name);
            Transfer("failed", name, 0, reason);
            LayoutToast.Tell("Not sent to " + Short(name), Short(reason));
            return 1;
        }
    }

    public static string Reason(string said, string error, string name)
    {
        string r = said != "" ? said : error.Trim();
        if (r.StartsWith("Error: ")) r = r.Substring(7);
        if (r.Contains("was not discovered")) return name + " was not found";
        if (r.Contains("PIN required")) return name + " asks for a PIN: send from the app";
        return r == "" ? "It did not work" : r;
    }

    // "S Phone [####----] 12.5 MB / 80.0 MB [3.1 MB/s] [ETA: 21s]": how much of it; -1: not such a line
    public static int Percent(string line)
    {
        var m = Regex.Match(line, @"^S .*\[[#-]+\] ([0-9.]+) ([KMGT]?)B / ([0-9.]+) ([KMGT]?)B");
        if (!m.Success) return -1;
        double done = Bytes(m.Groups[1].Value, m.Groups[2].Value), all = Bytes(m.Groups[3].Value, m.Groups[4].Value);
        return all <= 0 ? 0 : Math.Max(0, Math.Min(100, (int)(done * 100 / all)));
    }

    static double Bytes(string n, string unit)
    {
        double v;
        double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        return v * Math.Pow(1000, unit == "" ? 0 : "KMGT".IndexOf(unit[0]) + 1);
    }
}
