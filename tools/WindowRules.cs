// WindowRules: what happens to a program's windows when they open: onto a workspace, floating, tiled or left alone. A coding agent
// proposes them (Settings > Make your own), in madomakase-own\rules\<id>.json; the user applies them:
//   { "title": "...", "hint": "...", "rules": [
//       { "process": "Spotify", "workspace": 5, "monitor": "main", "follow": true },
//       { "process": "ApplicationFrameHost", "title": "Rechner", "state": "float" } ] }
// "title" (a part of it) and "class" narrow it down. "monitor": "main" or left out: the one the window opens on, as every monitor has
// its own workspaces 1-10. "follow": the workspace is shown then. "state": "float", "tile" or "ignore".
//
// They are in settings.json ("window_rules") and MadomakaseHelper applies them, once, when a window opens. Not GlazeWM's own window_rules:
// GlazeWM runs those again on all open windows with every reload of its config, so that a window moved by hand jumps back.
// Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class WindowRules
{
    public const string Key = "window_rules";

    public sealed class Rule
    {
        public string Id, Process, Class, Title, State;
        public int Workspace;                                            // 1-10; 0: where it is
        public bool Main, Follow;

        public bool Fits(string process, string cls, string title)
        {
            return string.Equals(Process, process, StringComparison.OrdinalIgnoreCase) && (Class == null || Class == cls) && (Title == null || (title ?? "").IndexOf(Title, StringComparison.OrdinalIgnoreCase) >= 0);
        }
        public string Who { get { return Process + (Title == null ? "" : " \"" + Title + "\"") + (Class == null ? "" : " [" + Class + "]"); } }
        public string What
        {
            get
            {
                var p = new List<string>();
                if (Workspace > 0) p.Add(Lang.X("to workspace " + Workspace) + (Main ? " " + Lang.X("of the main monitor") : "") + (Follow ? ", " + Lang.X("which is shown then") : ""));
                if (State != null) p.Add(Lang.X(State == "float" ? "floats" : State == "tile" ? "tiles" : "is left alone"));
                return string.Join(", ", p);
            }
        }
    }

    // the desktop's own windows
    static readonly Regex Own_ = new Regex(@"^(Madomakase.*|yasb|glazewm.*|Flow\.Launcher|VirtToggle|dwm|LockApp|LogonUI|consent|SearchHost|StartMenuExperienceHost|ShellExperienceHost|TextInputHost)$", RegexOptions.IgnoreCase);

    static Rule Read(object x, List<string> wrong)
    {
        var r = new Rule { Process = Json.Get(x, "process") as string, Class = Json.Get(x, "class") as string, Title = Json.Get(x, "title") as string, State = Json.Get(x, "state") as string,
            Main = Json.Get(x, "monitor") as string == "main", Follow = Json.Bool(Json.Get(x, "follow"), false) };
        object n = Json.Get(x, "workspace");
        r.Workspace = Json.Int(n, 0);
        if (r.Process == null || !Regex.IsMatch(r.Process, @"^[\p{L}\p{N}_][\p{L}\p{N}_ .+()&-]{0,79}\z") || r.Process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) wrong.Add("\"process\": the program's name without .exe, as --own windows shows it");
        else if (Own_.IsMatch(r.Process)) wrong.Add(r.Process + " belongs to the desktop: no rules for it");
        foreach (var t in new[] { r.Class, r.Title }) if (t != null && (t.Trim() == "" || t.Length > 200 || t.Any(char.IsControl))) wrong.Add("\"class\" and \"title\": 1 to 200 characters, or leave them out");
        if (n != null && (!(n is int) || r.Workspace < 1 || r.Workspace > 10)) wrong.Add("\"workspace\": 1 to 10");
        if (Json.Get(x, "monitor") != null && !r.Main) wrong.Add("\"monitor\": \"main\", or leave it out");
        if (r.State != null && !new[] { "float", "tile", "ignore" }.Contains(r.State)) wrong.Add("\"state\": float, tile or ignore");
        if (n == null && r.State == null) wrong.Add((r.Process ?? "a rule") + ": \"workspace\" or \"state\" is missing");
        if (n == null && (r.Main || r.Follow)) wrong.Add("\"monitor\" and \"follow\" go with \"workspace\"");
        if (n != null && r.State == "ignore") wrong.Add("a window that is left alone cannot go to a workspace");
        return r;
    }

    // those that are applied; one that does not read is left out
    public static List<Rule> All(Dictionary<string, object> s)
    {
        var list = new List<Rule>();
        foreach (var x in Json.List(Json.Get(s, Key)))
        {
            var wrong = new List<string>();
            var r = Read(x, wrong);
            r.Id = Json.Get(x, "id") as string;
            if (wrong.Count == 0 && r.Id != null) list.Add(r);
        }
        return list;
    }

    // the first that fits, those that say more before the others
    public static Rule For(List<Rule> all, string process, string cls, string title)
    {
        return all.Where(r => r.Fits(process, cls, title)).OrderByDescending(r => (r.Title != null ? 2 : 0) + (r.Class != null ? 1 : 0)).FirstOrDefault();
    }

    static object Stored(string id, object x) { var d = new Dictionary<string, object>(Json.Obj(x)); d["id"] = id; return d; }

    public static void Look(Own.Item it, object o)
    {
        var s = HelperSettings.Load();
        var mine = Json.List(Json.Get(s, Key)).Where(x => Json.Get(x, "id") as string == it.Id).ToList();
        var wants = Json.List(Json.Get(o, "rules")).ToList();
        if (wants.Count == 0 || wants.Count > 30) it.Wrong.Add("\"rules\": a list of 1 to 30");
        var others = All(s).Where(r => r.Id != it.Id).ToList();
        var seen = new List<Rule>();
        foreach (var x in wants)
        {
            if (Json.Obj(x) == null) { it.Wrong.Add("\"rules\": each one is { ... }"); continue; }
            int before = it.Wrong.Count;
            var r = Read(x, it.Wrong);
            if (it.Wrong.Count > before) continue;
            Func<Rule, bool> same = y => string.Equals(y.Process, r.Process, StringComparison.OrdinalIgnoreCase) && string.Equals(y.Title, r.Title, StringComparison.OrdinalIgnoreCase) && y.Class == r.Class;
            var other = others.FirstOrDefault(same);
            if (other != null) it.Wrong.Add("there is a rule for " + r.Who + " already (" + other.Id + ": " + other.What + "): change that one, or take it out");
            if (seen.Any(same)) it.Wrong.Add(r.Who + " is there twice");
            seen.Add(r);
            it.Changes.Add(r.Who + ":  " + r.What);
            if (r.Process.Equals("explorer", StringComparison.OrdinalIgnoreCase) && r.Class == null && r.State == "ignore") it.Wrong.Add("explorer is also the desktop: add \"class\": \"CabinetWClass\" for its windows");
            if (r.Process.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) && r.Title == null) it.Hints.Add("ApplicationFrameHost is the frame of many Windows apps: add \"title\"");
            if (r.Title != null) it.Hints.Add(r.Who + ": counts what the title is when the window opens; programs may set it later");
        }
        it.Added = mine.Count > 0;
        it.Changed = it.Added && Json.Write(mine) != Json.Write(wants.Where(x => Json.Obj(x) != null).Select(x => Stored(it.Id, x)).ToList());
    }

    // rules: null: takes them out
    public static void Put(string id, object o)
    {
        var s = HelperSettings.Load();
        var list = Json.List(Json.Get(s, Key)).Where(x => Json.Get(x, "id") as string != id).ToList();
        if (o != null) list.AddRange(Json.List(Json.Get(o, "rules")).Select(x => Stored(id, x)));
        if (list.Count == 0) s.Remove(Key); else s[Key] = list;
        HelperSettings.Save(s);
    }

    // --own windows [process]: for the agent. The titles can be private: only those of a program it asks for
    public static string List(string process)
    {
        var data = Json.Get(GlazeIpc.Request("query windows"), "windows");
        var lines = Json.List(data).Where(w => process == null || string.Equals(Json.Get(w, "processName") as string, process, StringComparison.OrdinalIgnoreCase))
            .Select(w => (Json.Get(w, "processName") as string ?? "?").PadRight(28) + "class " + (Json.Get(w, "className") as string ?? "?") + (process == null ? "" : "   title " + (Json.Get(w, "title") as string ?? ""))).Distinct().OrderBy(l => l, StringComparer.OrdinalIgnoreCase).ToList();
        return lines.Count == 0 ? "no such window is open\n" : string.Join("\n", lines) + "\n";
    }
}
