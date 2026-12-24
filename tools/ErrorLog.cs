// ErrorLog: errors of madomakase's own programs, written down on this PC so that a bug can be found later:
// %LOCALAPPDATA%\MadomakaseHelper\errors.log. Settings > Feedback shows and deletes it. "Logging" there and
// in the quick start guide ("error_log") switches off every log of madomakase, also that of --log, and deletes what is there.
//
// Nothing is sent anywhere, and nothing is written while all is well. An entry has the time, the version, which part it was,
// the kind of error and the names of madomakase's own functions. What Windows says about an error can hold a name, so its
// text is cleaned first (Clean): no folders or files of the user, names in quotes, addresses, or names of the user or the PC.
// The same error is written the 1st, 10th, 100th ... time only. Kept: 30 days, and no more than 64 KB.
// Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

public static class ErrorLog
{
    public const string Key = "error_log";
    const int Days = 30, Most = 64 * 1024;
    const string Stamp = "yyyy-MM-dd HH:mm:ss";
    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    public static string FilePath { get { return Path.Combine(Folder, "errors.log"); } }
    static string ToldFile { get { return Path.Combine(Folder, "errors-told.txt"); } }
    // the helper's --log: every decision, with titles of windows. Only for somebody who starts it that way
    public static string DetailsPath { get { return Path.Combine(Path.GetTempPath(), "MadomakaseHelper.log"); } }

    // settings that cannot be read may say no: then nothing is written
    public static bool On { get { try { return !File.Exists(HelperSettings.FilePath) || HelperSettings.Flag(Json.ReadFile(HelperSettings.FilePath), Key, true); } catch { return false; } } }

    public static void Choose(bool on)
    {
        var s = HelperSettings.Load();
        s[Key] = on;
        HelperSettings.Save(s);
        if (!on) Delete();
    }

    static string program = "MadomakaseHelper";
    static readonly Dictionary<string, int> seen = new Dictionary<string, int>();
    static readonly object gate = new object();

    // For log(...) in a catch: returns the line that --log gets. The file is written on another thread: this may be a mouse hook.
    public static string Add(string part, Exception e)
    {
        try
        {
            if (!Expected(e))
            {
                string key = part + "|" + e.GetType().Name + "|" + (e.TargetSite == null ? "" : e.TargetSite.Name);
                int n;
                lock (gate) { if (seen.Count > 200) seen.Clear(); seen.TryGetValue(key, out n); seen[key] = ++n; }
                if (n == 1 || n == 10 || n == 100 || n == 1000 || n == 10000)
                    ThreadPool.QueueUserWorkItem(delegate { Write(part + (n > 1 ? ", " + n + " times since the start" : ""), e); });
            }
        }
        catch { }
        return part + ": " + e.Message;
    }

    // no network, or GlazeWM is gone for a moment: that is no bug
    static bool Expected(Exception e)
    {
        for (; e != null; e = e.InnerException)
            if (e is System.Net.WebException || e is System.Net.Sockets.SocketException || e is System.Net.WebSockets.WebSocketException || e is OperationCanceledException || e is ThreadAbortException) return true;
        return false;
    }

    // Errors nobody caught. ended: called when the program ends because of one. goOn: null, or what to do after an error in a
    // window, where the program can go on; without it, it ends, so that a broken window does not stay over everything.
    // windows: this one shows some. Else Windows Forms is left alone, loading it would make a shortcut slower.
    public static void Watch(string name, bool windows, Action ended, Action goOn)
    {
        program = name;
        int done = 0;
        Action<Exception> crash = e => { if (Interlocked.Exchange(ref done, 1) != 0) return; Write("crash", e); if (ended != null) try { ended(); } catch { } };
        AppDomain.CurrentDomain.UnhandledException += (s, a) => crash(a.ExceptionObject as Exception);
        if (windows) InWindows(crash, goOn);
    }

    static void InWindows(Action<Exception> crash, Action goOn)
    {
        System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.CatchException);
        System.Windows.Forms.Application.ThreadException += (s, a) =>
        {
            if (goOn == null) { crash(a.Exception); Environment.Exit(1); }
            Add("window", a.Exception);
            try { goOn(); } catch { }
        };
    }

    static void Write(string part, Exception e)
    {
        try
        {
            if (!On) return;
            string text = Entry(DateTime.Now, Updates.Installed, program, part, e);
            for (int i = 0; ; i++)
                try
                {
                    var f = new FileInfo(FilePath);
                    if (f.Exists && f.Length + text.Length > Most) Keep(Most / 2);
                    File.AppendAllText(FilePath, text, new UTF8Encoding(false));
                    return;
                }
                catch (IOException) { if (i == 5) return; Thread.Sleep(20); }                   // another of our programs writes
        }
        catch { }
    }

    public static string Entry(DateTime at, string version, string name, string part, Exception e)
    {
        var sb = new StringBuilder(at.ToString(Stamp, CultureInfo.InvariantCulture) + "  " + version + "  " + name + "  " + part + "\r\n");
        for (int depth = 0; e != null && depth < 4; e = e.InnerException, depth++)
        {
            string said = Message(e);
            sb.Append("  " + (depth > 0 ? "because of " : "") + e.GetType().FullName + " (0x" + e.HResult.ToString("X8") + ")" + (said == "" ? "" : ": " + said) + "\r\n");
            int n = 0;
            foreach (var f in new StackTrace(e, false).GetFrames() ?? new StackFrame[0])
            {
                var m = f.GetMethod();
                if (m == null) continue;
                if (++n > 14) break;
                sb.Append("    at " + (m.DeclaringType == null ? "" : m.DeclaringType.FullName + ".") + m.Name + "(" + string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name)) + ")\r\n");
            }
        }
        return sb.ToString();
    }

    // A text that could not be read is repeated in the message of such errors, whatever it was: only what kind it was
    static string Message(Exception e)
    {
        if (e is ArgumentException || e is FormatException || e is KeyNotFoundException || e is System.Xml.XmlException) return "";
        for (var t = e.GetType(); t != null; t = t.BaseType) if (t == typeof(SystemException)) return Clean(e.Message);
        return "";
    }

    // ---------------------------------------------------------------- nothing private
    static readonly Regex Quoted = new Regex("(?<![\\w])(?:'([^'\\r\\n]*)'|\"([^\"\\r\\n]*)\"|\\u201E([^\\u201C\\u201D\\r\\n]*)[\\u201C\\u201D]|\\u201C([^\\u201D\\r\\n]*)\\u201D|\\u00AB([^\\u00BB\\r\\n]*)\\u00BB)(?![\\w])");
    // folders of madomakase, the bar and GlazeWM: these say something and are the same everywhere
    static readonly Regex Ours = new Regex(@"^(?:~\\AppData\\Local\\Madomakase(?:Helper|Theme)|~\\\.config\\yasb|~\\\.glzr)(?:\\[A-Za-z0-9_.-]+)*$", RegexOptions.IgnoreCase);

    public static string Clean(string s)
    {
        s = Regex.Replace(s ?? "", @"\s+", " ").Trim();
        s = Home(s);
        s = Quoted.Replace(s, m => { string v = string.Concat(m.Groups.Cast<Group>().Skip(1).Select(g => g.Value)); return Ours.IsMatch(v) ? "'" + v + "'" : "'...'"; });
        // a path without quotes: nobody knows where it ends, so all of the rest goes
        s = Regex.Replace(s, @"(?<!')(?:~|\b[A-Za-z]:|\\)\\.*$", "<path>");
        s = Private(s);
        s = Regex.Replace(s, @"\b(?=\w*\d)(?=\w*[A-Za-z])\w{20,}\b", "<id>");
        return s.Length > 300 ? s.Substring(0, 300) + "..." : s;
    }

    static string Home(string s)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return home == "" ? s : Regex.Replace(s, Regex.Escape(home) + @"(?=$|[\\/\s'""])", "~", RegexOptions.IgnoreCase);
    }

    // addresses and names; also for a text that is to be public
    public static string Private(string s)
    {
        s = Home(s);
        s = Regex.Replace(s, @"(?i)([A-Z]:[\\/]+Users[\\/]+)(?!Public\b|<)[^\\/\s'""<>|]+", "$1<user>");
        s = Regex.Replace(s, @"\b(?!https?://github\.com/)[A-Za-z][A-Za-z0-9+.-]*://[^\s'""<>)]+", "<address>");
        s = Regex.Replace(s, @"[\w.+-]+@[\w-]+(?:\.[\w-]+)+", "<mail>");
        s = Regex.Replace(s, @"\bS-1-\d+(?:-\d+){2,}", "<id>");
        s = Regex.Replace(s, @"(?i)\b[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\b", "<id>");
        s = Regex.Replace(s, @"(?i)(?<![\w:])(?:[0-9a-f]{2}[:-]){5}[0-9a-f]{2}(?![\w:])", "<address>");
        s = Regex.Replace(s, @"(?i)(?<![\w:\]])(?=[0-9a-f:]*\d)[0-9a-f]{1,4}:[0-9a-f:]*:[0-9a-f]{0,4}(?![\w:])", m => Regex.IsMatch(m.Value, @"^\d\d?:\d\d:\d\d$") ? m.Value : "<address>");
        s = Regex.Replace(s, @"(?i)\b(?:gh[pousr]_|github_pat_|sk-|xox[bp]-)[\w-]{10,}", "<key>");
        // of a home or company network anywhere; others look like the number of a version, so not in lines with one
        s = Regex.Replace(s, @"(?<![\w.])(?:10|192\.168|172\.(?:1[6-9]|2\d|3[01])|169\.254)(?:\.(?:25[0-5]|2[0-4]\d|1?\d?\d)){2,3}(?![\w.]*\d)", m => m.Value.Split('.').Length == 4 ? "<address>" : m.Value);
        s = Regex.Replace(s, @"(?m)^(?!.*(?i:version|GlazeWM|YASB|Launcher)).*$", l => Regex.Replace(l.Value, @"(?<![\w.])(?!127\.0\.0\.1\b)(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)(?![\w.]*\d)", "<address>"));
        foreach (var name in new[] { new[] { Environment.UserName, "<user>" }, new[] { Environment.MachineName, "<pc>" } })
            if (name[0].Length > 2 && !Regex.IsMatch(name[0], "^(user|admin|administrator|windows|desktop|madomakase|test|guest)$", RegexOptions.IgnoreCase))
                s = Regex.Replace(s, @"(?<![\w-])" + Regex.Escape(name[0]) + @"(?![\w-])", name[1], RegexOptions.IgnoreCase);
        return s;
    }

    // ---------------------------------------------------------------- reading
    // the entries of the last 30 days, the oldest first
    public static List<string> Entries()
    {
        var list = new List<string>();
        if (!File.Exists(FilePath)) return list;
        string text;
        using (var f = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f, Encoding.UTF8)) text = r.ReadToEnd();
        foreach (var l in text.Replace("\r", "").Split('\n'))
            if (l.StartsWith("  ")) { if (list.Count > 0) list[list.Count - 1] += "\r\n" + l; }
            else if (Time(l) != DateTime.MinValue) list.Add(l);
        return list.Where(x => Time(x) > DateTime.Now.AddDays(-Days)).ToList();
    }

    static DateTime Time(string entry)
    {
        DateTime t;
        return entry.Length > Stamp.Length && DateTime.TryParseExact(entry.Substring(0, Stamp.Length), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : DateTime.MinValue;
    }

    static void Keep(int most)
    {
        var list = Entries();
        while (list.Count > 0 && list.Sum(x => x.Length + 2) > most) list.RemoveAt(0);
        if (list.Count == 0) File.Delete(FilePath); else File.WriteAllText(FilePath, string.Join("\r\n", list) + "\r\n", new UTF8Encoding(false));
    }

    public static void Delete() { File.Delete(FilePath); File.Delete(ToldFile); File.Delete(DetailsPath); }

    // At the helper's start: old entries go. Returns true when the helper crashed the last time and nobody was told.
    public static bool Start()
    {
        if (!File.Exists(FilePath)) return false;
        Keep(Most);
        var last = Entries().LastOrDefault(x => Regex.IsMatch(x, @"\A[^\r\n]*  MadomakaseHelper  crash\r?$", RegexOptions.Multiline));
        if (last == null) return false;
        string at = last.Substring(0, Stamp.Length);
        if (File.Exists(ToldFile) && File.ReadAllText(ToldFile).Trim() == at) return false;
        File.WriteAllText(ToldFile, at);
        return true;
    }
}
