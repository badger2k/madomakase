// Antigravity: how the AI widget asks Google's Antigravity CLI (agy), the follower of Gemini CLI: what it may do, its question on
// standard input, and what comes back. Called by AiLaunch.cs.
//
// What it may do stands in "--settings" of that one start, over the user's own. Tried with version 1.6.7 against a stand-in for Google
// that wanted everything (January 2027):
// - A ban ("deny") wins over all the user allowed, also for its helpers ("subagents"), and the answer goes on. What is neither allowed
//   nor banned ends the answer without a word, as nobody can be asked: so each thing is one of the two here.
// - There is no rule for searching the web: Google's model does that itself.
// - Its lock for commands (enableTerminalSandbox: no network, no admin rights, writing only where "write_file" allows it) is simply left
//   out where it cannot work. So Locked tries it first, and without it there is no answer.
// - It keeps each conversation on the disk: Forget takes ours out again.
// - Its usage data has no switch here, only one in its own /config: docs/privacy.md says so.
// C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public static class Antigravity
{
    public const string Id = "antigravity";

    // rules: of the sandbox, null without one. web: words from another device, so nothing but the web. page: whether it may open pages
    public static List<string> Arguments(AiSandbox.Rules rules, bool web, bool page, bool picture, string model, string effort)
    {
        var allow = new List<object>(); var deny = new List<object> { "mcp(*)", "execute_url(*)" };
        bool commands = rules != null && !web && rules.Commands, writes = rules != null && !web && rules.Writes.Count > 0;
        // In the sandbox there is nothing to read but what it may see. On the PC only a picture, in the folder where it starts: that one,
        // and what else lies in the folder for temporary files, it may read without a rule
        if (rules != null && !web) allow.Add("read_file(*)"); else if (!picture) deny.Add("read_file(*)");
        // not where its own settings are: it could give itself more rights
        // the folders by name as well: the lock for commands opens only those
        if (writes) { allow.Add("write_file(*)"); allow.AddRange(rules.WritesInside.Select(d => (object)("write_file(" + d + ")"))); deny.AddRange(new[] { "write_file(/home/agent)", "write_file(/etc)", "write_file(/usr)", "write_file(/opt)", "write_file(/var)" }); } else deny.Add("write_file(*)");
        (page ? allow : deny).Add("read_url(*)");
        if (commands) allow.Add("command(*)"); else deny.AddRange(new[] { "command(*)", "unsandboxed(*)" });
        var set = new Dictionary<string, object> { { "toolPermission", "request-review" }, { "allowNonWorkspaceAccess", false }, { "enableTerminalSandbox", true }, { "permissions", new Dictionary<string, object> { { "allow", allow }, { "deny", deny } } } };
        // in the sandbox it has no Google account, only a key, and not even that: Docker puts it in on the way out
        if (rules != null) set["modelProvider"] = "gemini";
        // no slash commands: a question may begin with one
        var a = new List<string> { "--no-server", "--disable-slash-commands", "--input-format", "stream-json", "--output-format", "stream-json", "--settings", Json.Write(set) };
        if (rules != null && !web) foreach (string d in rules.Sees) { a.Add("--add-dir"); a.Add(d); }
        if (model != "") { a.Add("--model"); a.Add(model); }
        if (effort != "") { a.Add("--effort"); a.Add(effort); }
        return a;
    }

    public static string Question(string text) { return Json.Write(new Dictionary<string, object> { { "event", "user" }, { "message", new Dictionary<string, object> { { "role", "user" }, { "content", text } } } }).Replace("\r", "").Replace("\n", " ") + "\n"; }

    // What it says, line by line: one JSON object each
    public sealed class Reader
    {
        readonly StringBuilder rest = new StringBuilder(), text = new StringBuilder();
        int step = -1;
        string end;
        public string Talk = "", Error = "";                              // its conversation; what went wrong
        public readonly HashSet<string> Kept = new HashSet<string>();     // what it keeps on the disk: that one, and those of its helpers
        public bool Ended;
        public string Text { get { return end ?? text.ToString(); } }

        public void Add(string more)
        {
            rest.Append(more);
            string all = rest.ToString();
            int at = all.LastIndexOf('\n');
            if (at < 0) return;
            rest.Clear(); rest.Append(all, at + 1, all.Length - at - 1);
            foreach (string line in all.Substring(0, at).Split('\n')) Line(line.Trim());
        }

        void Line(string line)
        {
            if (!line.StartsWith("{", StringComparison.Ordinal)) return;
            object o;
            try { o = Json.Parse(line); } catch { return; }
            string what = Json.Get(o, "event") as string, talk = Json.Get(o, "conversation_id") as string ?? "";
            if (what == "init") Talk = talk;
            foreach (string id in new[] { talk, Json.Get(Json.Get(o, what ?? ""), "conversation_id") as string ?? "" }) if (Number.IsMatch(id)) Kept.Add(id);
            if (what == "step_update")
            {
                var u = Json.Get(o, "step_update");
                string t = Json.Get(u, "text_delta") as string;
                if (t == null || Json.Get(u, "step_type") as string != "agent_response" || (Json.Get(u, "conversation_id") as string ?? Talk) != Talk) return;     // not what its helpers say
                int now = Json.Int(Json.Get(u, "step_index"), 0);
                if (step >= 0 && now != step && text.Length > 0) text.Append("\n\n");
                step = now;
                text.Append(t);
            }
            if (what != "result") return;
            Ended = true;
            var r = Json.Get(o, "result");
            string answer = Json.Get(r, "response") as string ?? "";
            if (answer.Trim() != "") end = answer;
            if (Json.Get(r, "status") as string != "SUCCESS") Error = Plain(Json.Get(r, "error") as string ?? "");
            else if (answer.Trim() == "" && text.ToString().Trim() == "") Error = "Antigravity CLI wanted to do something that it may not do here, and ended without an answer";
        }
    }

    // its own words, but for what somebody can do something about
    static string Plain(string error)
    {
        if (error.Contains("API_KEY_INVALID") || error.Contains("API key not valid")) return "Google does not accept the key for the sandbox. A new one: Settings > AI > Set up";
        if (error.Contains("authentication failed")) return "Antigravity CLI is not signed in on this PC: type agy in a terminal once";
        if (error == "") return "Antigravity CLI ended without an answer";
        return error.Length > 600 ? error.Substring(0, 600) + " ..." : error;
    }

    // for the shell in the sandbox, before it starts. What is left of earlier questions goes; can the lock work at all?
    // "cat": sbx does not come back from a program that says something and ends without reading its input
    public static string Before(bool commands) { return "find ~/.gemini/antigravity-cli/brain ~/.gemini/antigravity-cli/conversations -mindepth 1 -maxdepth 1 -mmin +60 -exec rm -rf {} + 2>/dev/null; " + (commands ? Locked : ""); }
    const string Locked = "unshare -Urnmp --fork true 2>/dev/null || { cat >/dev/null; echo \"Commands cannot be locked up in this sandbox. Switch them off: Settings > AI > Let it run commands\" >&2; exit 97; }; ";

    // Its own command leaves the folder with the whole text behind, so that goes as well. Kept: nothing but numbers
    static readonly Regex Number = new Regex(@"\A[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}\z");
    public static void Forget(string tool, IEnumerable<string> kept)
    {
        string brain = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini", "antigravity-cli", "brain");
        try
        {
            using (var p = Process.Start(new ProcessStartInfo(tool, "conversations clean --yes " + string.Join(" ", kept)) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() })) p.WaitForExit(10000);
            foreach (string id in kept) if (Directory.Exists(Path.Combine(brain, id))) Directory.Delete(Path.Combine(brain, id), true);
        }
        catch (Exception e) { System.Diagnostics.Trace.WriteLine("Antigravity, forget: " + e.Message); }
    }
    public static string[] ForgetInside(IEnumerable<string> kept) { string all = string.Join(" ", kept); return new[] { "sh", "-c", "agy conversations clean --yes " + all + " >/dev/null 2>&1; cd ~/.gemini/antigravity-cli/brain && rm -rf -- " + all }; }
}
