// Problem: something does not work, and the user's own coding agent looks for the cause. Settings > Feedback makes a folder for
// it, %USERPROFILE%\madomakase-own\problems\<date-time>:
//   report.md     what the user wrote, the report of Settings > Health and the errors that were written down: as shown before
//   source\       a copy of madomakase's own files as they are installed here. The desktop itself is not touched
//   AGENTS.md     what the agent has to know (problem-guide.md); CLAUDE.md and GEMINI.md point to it
//   issue.md      written by the agent: what it found, for GitHub, with a possible fix. "# title" on the first line
//
//   MadomakaseHelper.exe --problem agent <folder's name> <agent>    opens the agent there
//   MadomakaseHelper.exe --problem issue <folder's name>            opens GitHub's page for a new issue with issue.md filled in
//   MadomakaseHelper.exe --problem crashed                          says that Settings or a command crashed
//
// Nothing is sent from here: the agent works with the user's own account when the user starts it, and an issue is created by
// the user, on GitHub's page. Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class Problem
{
    public const string Repository = "https://github.com/badger2k/madomakase", PasteHere = "Paste the text here with Ctrl+V";
    const int Fits = 2000;                                      // characters of an address that Windows hands on safely
    static readonly Regex Name = new Regex(@"\A\d{4}-\d\d-\d\d-\d{6}\z");
    static string HelperDir { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    static string Root { get { return Path.Combine(Own.Root, "problems"); } }

    public static string Place(string name) { return Name.IsMatch(name) && Directory.Exists(Path.Combine(Root, name)) ? Path.Combine(Root, name) : null; }

    // the newest first
    public static List<string> All()
    {
        return Directory.Exists(Root) ? Directory.GetDirectories(Root).Select(Path.GetFileName).Where(n => Name.IsMatch(n)).OrderByDescending(n => n, StringComparer.Ordinal).ToList() : new List<string>();
    }

    public static string Make(string report)
    {
        // the copies of madomakase in earlier ones are not needed again; what was written there stays
        foreach (var old in All()) try { string s = Path.Combine(Root, old, "source"); if (Directory.Exists(s)) Directory.Delete(s, true); } catch { }
        string name = DateTime.Now.ToString("yyyy-MM-dd-HHmmss", System.Globalization.CultureInfo.InvariantCulture), to = Path.Combine(Root, name);
        Directory.CreateDirectory(to);
        File.WriteAllText(Path.Combine(to, "report.md"), report.Replace("\r\n", "\n") + "\n", new UTF8Encoding(false));
        File.Copy(Path.Combine(HelperDir, "problem-guide.md"), Path.Combine(to, "AGENTS.md"), true);
        foreach (var f in new[] { "CLAUDE.md", "GEMINI.md" }) File.WriteAllText(Path.Combine(to, f), "@AGENTS.md\n");
        // all of it is kept for "Install this version again" (setup\Repair.ps1); an older installation has only the programs' files
        string kept = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".madomakase-backup", "installer"), source = Path.Combine(to, "source");
        if (Directory.Exists(Path.Combine(kept, "tools"))) Copy(kept, source);
        else
        {
            Directory.CreateDirectory(Path.Combine(source, "tools"));
            foreach (var f in Directory.GetFiles(HelperDir).Where(f => f.EndsWith(".cs") || f.EndsWith(".ps1"))) File.Copy(f, Path.Combine(source, "tools", Path.GetFileName(f)));
            string widgets = Path.Combine(HelperSettings.BarDir, "widgets");
            if (Directory.Exists(widgets)) foreach (var d in Directory.GetDirectories(widgets, "Mado*")) Copy(d, Path.Combine(source, "yasb", "widgets", Path.GetFileName(d)));
        }
        return name;
    }

    static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(from)) Copy(d, Path.Combine(to, Path.GetFileName(d)));
    }

    public const string Request = "Read AGENTS.md in this folder first: it says how to look for a problem in madomakase. Then read report.md, find the cause in source, and tell me what you found.";

    // what the agent wrote: title and text, without what is private. null: nothing yet
    public static string[] Issue(string name)
    {
        string place = Place(name), file = place == null ? "" : Path.Combine(place, "issue.md");
        if (!File.Exists(file) || new FileInfo(file).Length > 60000) return null;
        string text = ErrorLog.Private(File.ReadAllText(file, Encoding.UTF8).Replace("\r\n", "\n")).Trim();
        int end = text.IndexOf('\n');
        string title = (end < 0 ? text : text.Substring(0, end)).TrimStart('#', ' ').Trim();
        if (title == "" || end < 0) return null;
        return new[] { title.Length > 150 ? title.Substring(0, 150) : title, text.Substring(end).Trim() };
    }

    // GitHub's page for a new issue, filled in; a long text goes to the clipboard, to paste it there: then true. Needs an STA thread
    public static bool Open(string title, string body)
    {
        string start = Repository + "/issues/new?title=" + Uri.EscapeDataString(title) + "&body=", all = start + Uri.EscapeDataString(body);
        bool paste = all.Length > Fits;
        if (paste) System.Windows.Forms.Clipboard.SetText(body);
        using (Process.Start(new ProcessStartInfo(paste ? start + Uri.EscapeDataString("(" + Lang.X(PasteHere) + ")") : all) { UseShellExecute = true })) { }
        return paste;
    }
}
