// AiModels: which models a command line tool can be asked with, for Settings > AI and the widget. Lists written down here
// would be old within weeks, so the tools say it themselves where they can:
//
//   Codex        ~\.codex\models_cache.json, which it fetches for the account signed in there
//   Ollama       ollama list: what is on this PC
//   Claude Code  its aliases, which always mean the newest one of a kind, then the versions current when this was written
//   Gemini CLI   its aliases
//   Antigravity  those of version 1.6.7: it says them only online, for the account
//
// Any other name can be typed in Settings. Shared by MadomakaseHelper (AiLaunch.cs) and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

public static class AiModels
{
    public sealed class Model { public string Id, Name, Hint; }

    static Model M(string id, string name, string hint) { return new Model { Id = id, Name = name, Hint = hint }; }

    static readonly Model[] Claude =
    {
        M("fable", "Fable", "Newest: for the hardest questions"), M("opus", "Opus", "Newest: thorough"), M("sonnet", "Sonnet", "Newest: fast and good"), M("haiku", "Haiku", "Newest: the fastest"),
        M("claude-fable-5-2", "Fable 5.2", "Always this version"), M("claude-opus-5-6", "Opus 5.6", "Always this version"), M("claude-sonnet-5-6", "Sonnet 5.6", "Always this version"), M("claude-haiku-5-5", "Haiku 5.5", "Always this version"),
    };
    static readonly Model[] Gemini =
    {
        M("auto", "Auto", "Gemini CLI chooses"), M("pro", "Pro", "Thorough"), M("flash", "Flash", "Fast"), M("flash-lite", "Flash Lite", "The fastest"),
    };

    static readonly Model[] Google =
    {
        M("gemini-4-neon", "Gemini 4 Neon", "Google"), M("gemini-4-argon", "Gemini 4 Argon", "Google"), M("gemini-4-carbon", "Gemini 4 Carbon", "Google"), M("gemini-4-hydrogen", "Gemini 4 Hydrogen", "Google"), M("gemini-3.8-flash", "Gemini 3.8 Flash", "Google"),
    };

    // the first one is the tool's own choice (Id "")
    public static List<Model> Of(Ai.Provider p, string tool)
    {
        var list = new List<Model>();
        if (p.Kind != "cli") return list;
        list.Add(M("", "Default", p.Id == "ollama" ? "The first one on this PC" : "What is set in " + p.Name));
        try
        {
            if (p.Id == "claude-code") list.AddRange(Claude);
            else if (p.Id == "gemini-cli") list.AddRange(Gemini);
            else if (p.Id == "antigravity") list.AddRange(Google);
            else if (p.Id == "codex") list.AddRange(Codex());
            else if (p.Id == "ollama") list.AddRange(Ollama(tool));
        }
        catch { }
        return list;
    }

    // how long it thinks, "" the tool's own
    public static string[] Efforts(Ai.Provider p)
    {
        return p.Id == "claude-code" ? new[] { "", "low", "medium", "high", "xhigh", "max" } : p.Id == "codex" || p.Id == "antigravity" ? new[] { "", "low", "medium", "high" } : new string[0];
    }

    // The file has changed its shape before: every list called "models" in it counts whose entries have a "slug". The hidden
    // ones are left out, as in Codex' own list.
    static List<Model> Codex()
    {
        string home = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (string.IsNullOrEmpty(home)) home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        string file = Path.Combine(home, "models_cache.json");
        var found = new List<KeyValuePair<double, Model>>();
        if (File.Exists(file)) Search(Json.Parse(File.ReadAllText(file)), found, 0);
        return found.OrderBy(x => x.Key).Select(x => x.Value).ToList();
    }

    static void Search(object o, List<KeyValuePair<double, Model>> found, int depth)
    {
        if (depth > 6) return;
        var d = Json.Obj(o);
        if (d == null) { foreach (var x in Json.List(o)) Search(x, found, depth + 1); return; }
        foreach (var k in d)
        {
            if (k.Key != "models") { Search(k.Value, found, depth + 1); continue; }
            foreach (var m in Json.List(k.Value))
            {
                string slug = Json.Get(m, "slug") as string;
                if (string.IsNullOrEmpty(slug) || !Ai.ModelOk(slug) || Json.Get(m, "visibility") as string == "hide" || found.Any(x => x.Value.Id == slug)) continue;
                string hint = Json.Get(m, "description") as string ?? "";
                found.Add(new KeyValuePair<double, Model>(Json.Num(Json.Get(m, "priority"), 1000), M(slug, Json.Get(m, "display_name") as string ?? slug, hint)));
            }
        }
    }

    static List<Model> Ollama(string tool)
    {
        var list = new List<Model>();
        if (tool == null) return list;
        var i = new ProcessStartInfo(tool, "list") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
        using (var p = Process.Start(i))
        {
            var read = p.StandardOutput.ReadToEndAsync();
            if (!read.Wait(4000)) { try { p.Kill(); } catch { } return list; }
            foreach (string line in read.Result.Split('\n').Skip(1))                                    // the first line: names of the columns
            {
                var cells = line.Split(new[] { "  ", "\t" }, StringSplitOptions.RemoveEmptyEntries).Select(c => c.Trim()).ToArray();
                if (cells.Length > 0 && cells[0] != "" && Ai.ModelOk(cells[0])) list.Add(M(cells[0], cells[0], cells.Length > 2 ? cells[2] : ""));
            }
        }
        return list;
    }
}
