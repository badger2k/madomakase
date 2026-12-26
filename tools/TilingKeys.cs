// TilingKeys: while tiling is off (settings.json "tiling": false), Win+arrows and Win+Shift+arrows are Windows'
// own again (Snap: left / right half, maximise, restore, minimise; Win+Shift+arrows: other monitor, full height).
//
// GlazeWM takes every key combination it has a keybinding for, and a binding mode cannot leave a few keys out (an
// active mode replaces all keybindings, and every config reload ends it). So the keybindings between
//   # madomakase:tiling_keys begin   and   # madomakase:tiling_keys end
// in config.yaml are commented out ("#~ ") while tiling is off and back in when it is on, and GlazeWM reloads its
// config. Lines that are comments already stay as they are.
//
// The same for the shortcuts of the workspaces while there is only one per monitor (settings.json "workspaces": false): those are found
// by what they do, wherever they stand, also the user's own.
//
// GlazeWM's own defaults change with it (the lines marked "# madomakase:untiled_..."), so that it does not work against
// that: new windows float at once, where their program puts them and not above all others, and a window that is restored
// floats again instead of being tiled. Without the outer gap a window as big as the workspace stays an ordinary window:
// GlazeWM would otherwise make it fullscreen, over the bar.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

static class TilingKeys
{
    const string Begin = "# madomakase:tiling_keys begin", End = "# madomakase:tiling_keys end", Off = "#~ ";
    static readonly Regex Marked = new Regex(@"^(\s*\w+:\s*)(.*?)(\s*#\s*madomakase:(untiled_\w+)\s*)$");

    // an entry that does nothing but go to workspaces, or send a window there
    static readonly Regex Entry = new Regex(@"^-\s*commands:\s*\[(.*)\]\s*$"), Quoted = new Regex("\"((?:[^\"\\\\]|\\\\.)*)\"");
    static readonly Regex Goes = new Regex(@"MadomakaseHelper\.exe --(workspace|move-to-workspace|follow-to-workspace) |^(focus|move) --(recent-workspace$|workspace |(next|prev)(-active)?-workspace)");
    static bool OfWorkspaces(string line)
    {
        var m = Entry.Match(line);
        if (!m.Success) return false;
        var all = Quoted.Matches(m.Groups[1].Value).Cast<Match>().Select(x => x.Groups[1].Value).ToList();
        return all.Count > 0 && all.All(x => Goes.IsMatch(x));
    }

    static string Value(string name, bool off)
    {
        switch (name)
        {
            case "untiled_state": return off ? "\"floating\"" : "\"tiling\"";
            case "untiled_centered": case "untiled_on_top": return off ? "false" : "true";
            case "untiled_gap": return off ? "{ top: \"0px\", right: \"0px\", bottom: \"0px\", left: \"0px\" }" : "null";
            default: return null;
        }
    }

    public static readonly object Gate = new object();                  // config.yaml: one writer at a time

    // off: tiling is off, the keys go to Windows. Returns whether config.yaml changed (GlazeWM then reloads it).
    public static bool Apply(bool off, Action<string> log)
    {
        lock (Gate)
        {
            try
            {
                string path = HelperSettings.GlazeConfig;
                if (!File.Exists(path)) return false;
                string text = File.ReadAllText(path);
                var lines = text.Split('\n');                                 // each line keeps its own "\r", if any
                bool inside = false, found = false, changed = false, one = !HelperSettings.Workspaces(HelperSettings.Load()), pair = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string cr = lines[i].EndsWith("\r", StringComparison.Ordinal) ? "\r" : "";
                    string line = lines[i].Substring(0, lines[i].Length - cr.Length);
                    string t = line.TrimStart();
                    if (t.StartsWith(Begin, StringComparison.Ordinal)) { inside = true; found = true; continue; }
                    if (t.StartsWith(End, StringComparison.Ordinal)) { inside = false; continue; }
                    var m = Marked.Match(line);
                    string value = m.Success ? Value(m.Groups[4].Value, off) : null;
                    if (value != null && value != m.Groups[2].Value) { lines[i] = m.Groups[1].Value + value + m.Groups[3].Value + cr; changed = true; }
                    if (t.Length == 0) continue;
                    string awake = t.StartsWith(Off, StringComparison.Ordinal) ? t.Substring(Off.Length) : t;
                    // its second line are the keys
                    bool mine = OfWorkspaces(awake) || pair && awake.StartsWith("bindings:", StringComparison.Ordinal);
                    pair = mine && awake.StartsWith("-", StringComparison.Ordinal);
                    if (!inside && !mine) continue;
                    bool asleep = mine ? one : off;
                    string indent = line.Substring(0, line.Length - t.Length);
                    if (asleep && !t.StartsWith("#", StringComparison.Ordinal)) { lines[i] = indent + Off + t + cr; changed = true; }
                    else if (!asleep && t.StartsWith(Off, StringComparison.Ordinal)) { lines[i] = indent + t.Substring(Off.Length) + cr; changed = true; }
                }
                if (!found) { log("tiling keys: config.yaml has no \"" + Begin + "\" block (run the installer again)"); }
                if (!changed) return false;
                File.WriteAllText(path, string.Join("\n", lines), new UTF8Encoding(false));
                bool ok = GlazeIpc.Command("wm-reload-config");
                log("tiling keys: Win+arrows " + (off ? "go to Windows (Snap)" : "are GlazeWM's") + (one ? ", no shortcuts for workspaces" : "") + (ok ? "" : " (GlazeWM did not reload)"));
                return true;
            }
            catch (Exception e) { log(ErrorLog.Add("tiling keys", e)); return false; }
        }
    }
}
