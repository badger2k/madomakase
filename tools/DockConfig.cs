// DockConfig: the settings of the dock (Dock.cs draws it, Settings > Dock and "mado dock" change it). settings.json "dock":
//   on            off until somebody switches it on
//   mode          "dodge": there until a window would lie under it; "always": windows leave room for it; "autohide": only with the
//                 mouse at the bottom edge of the screen
//   width         "fit": as wide as what is in it; "wide": across the screen, the gap on all sides; "edge": to the edges, as a taskbar
//   align         "center" or "left": the dock, or in a wide one its icons
//   size, gap, spacing    of the icons, to the edge of the screen, between the icons; in pixels at 100 %
//   transparency  percent, of its ground: the icons stay as they are
//   menu          the app menu's button (DockApps.cs): "icons": right before what is in it; "left": at the left end of the dock, which
//                 only differs where the dock is wider than its icons; "off"
//   menu_view     how the app menu shows them: "list" or "grid"
//   menu_pins     the programs pinned at the top of the app menu, as "items"
//   search        a search field at its left end; Flow Launcher opens there (FlowDock.cs)
//   running       also the open programs that are not kept in it
//   monitors      "all" or "main"
//   items         what is kept in it, from the left: { kind, name, target, exe }
//   taskbar_before   how Windows' taskbar was when the dock was switched on: it comes back with the dock off
//   room          what the helper has added to GlazeWM's gap at the bottom (KeepGap)
// Part of MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

static class DockConfig
{
    public const string Key = "dock";
    public static readonly string[] Modes = { "dodge", "always", "autohide" }, Widths = { "fit", "wide", "edge" }, Sides = { "center", "left" }, Menus = { "icons", "left", "off" };
    public const int MinSize = 20, MaxSize = 64, MaxGap = 40, MaxSpacing = 30, MaxItems = 40;
    // the window that says where the search field is (Dock.cs, FlowPlugin.cs has it, too)
    public const string SearchPlace = "madomakase dock search";
    public const int SearchSays = 0x8000 + 0x4D;                                  // what the plugin sends to it

    // App: Target is what the Start menu calls it (or a path), Exe its program. File: a path or a web address. Command: a command
    // line. Shortcut: one of the actions of Keybinds.cs, a command for GlazeWM
    public sealed class Item { public string Kind = "app", Name = "", Target = "", Exe = ""; }

    static Dictionary<string, object> Of(Dictionary<string, object> s) { return Json.Obj(Json.Get(s, Key)) ?? new Dictionary<string, object>(); }
    static int Number(Dictionary<string, object> s, string key, int fallback, int min, int max) { return Math.Max(min, Math.Min(max, Json.Int(Json.Get(Of(s), key), fallback))); }
    public static void Set(Dictionary<string, object> s, string key, object value) { var d = Of(s); d[key] = value; s[Key] = d; }

    public static bool On(Dictionary<string, object> s) { return !HelperSettings.JustBar && Json.Bool(Json.Get(Of(s), "on"), false); }
    static string One(Dictionary<string, object> s, string key, string[] of) { var v = Json.Get(Of(s), key) as string; return of.Contains(v) ? v : of[0]; }
    public static string Mode(Dictionary<string, object> s) { return One(s, "mode", Modes); }
    public static string Width(Dictionary<string, object> s) { return One(s, "width", Widths); }
    public static bool Left(Dictionary<string, object> s) { return One(s, "align", Sides) == "left"; }
    public static string Menu(Dictionary<string, object> s) { return One(s, "menu", Menus); }
    public static int Transparency(Dictionary<string, object> s) { return Number(s, "transparency", 0, 0, 100); }
    // never chosen: on in Windows Mode, also where its dock was changed since (width, behaviour)
    public static bool Search(Dictionary<string, object> s) { return Json.Bool(Json.Get(Of(s), "search"), Windows(s) || Mac(s) && Json.Get(s, BeforeWindows) != null); }
    public static int Size(Dictionary<string, object> s) { return Number(s, "size", 32, MinSize, MaxSize); }
    public static int GapSet(Dictionary<string, object> s) { return Number(s, "gap", 8, 0, MaxGap); }
    public static int Gap(Dictionary<string, object> s) { return Width(s) == "edge" ? 0 : GapSet(s); }
    public static int Spacing(Dictionary<string, object> s) { return Number(s, "spacing", 10, 2, MaxSpacing); }
    public static bool Running(Dictionary<string, object> s) { return Json.Bool(Json.Get(Of(s), "running"), true); }
    public static bool AllMonitors(Dictionary<string, object> s) { return Json.Get(Of(s), "monitors") as string != "main"; }

    // around the icons; the line below an open program is in it
    public const int Pad = 9;
    public static int Height(Dictionary<string, object> s) { return Size(s) + 2 * Pad; }
    // what windows leave free for it, from the edge of the screen (or of the bar, if that is at the bottom)
    public static int Room(Dictionary<string, object> s) { return On(s) && Mode(s) == "always" ? Gap(s) + Height(s) : 0; }

    // With the dock Windows' taskbar goes, and comes back without it, unless something else was chosen for it meanwhile.
    public static void Turn(Dictionary<string, object> s, bool on)
    {
        if (on == On(s)) return;
        var d = Of(s);
        string bar = Json.Get(s, "taskbar") as string;
        if (on)
        {
            if (bar == "hidden") d.Remove("taskbar_before"); else d["taskbar_before"] = bar ?? "autohide";
            s["taskbar"] = "hidden";
        }
        else
        {
            string before = Json.Get(d, "taskbar_before") as string;
            if (bar == "hidden" && (before == "autohide" || before == "shown")) s["taskbar"] = before;
            d.Remove("taskbar_before");
        }
        d["on"] = on;
        s[Key] = d;
    }

    // ---------------------------------------------------------------- Mac Mode and Windows Mode
    // Several settings with one switch (Settings > Modes, the setup, --mac-mode, --windows-mode). Neither is a setting of its own:
    //   Mac Mode       no tiling, and the dock
    //   Windows Mode   that, and the dock as a taskbar: always visible, edge to edge, with the app menu and the search field (Search)
    // Only one of them is on. "mac_before" and "windows_before" are how all of it was, for switching it off. Windows Mode lies on top of
    // Mac Mode: switched off, it brings that back, too, if it was on before.
    const string BeforeMac = "mac_before", BeforeWindows = "windows_before";
    static readonly string[] AsMac = { "mode", "always", "width", "fit" }, AsWindows = { "mode", "always", "width", "edge", "menu", "icons" };
    static bool Tiling(Dictionary<string, object> s) { return HelperSettings.Flag(s, "tiling", true); }
    public static bool Windows(Dictionary<string, object> s) { return On(s) && !Tiling(s) && Mode(s) == "always" && Width(s) == "edge"; }
    public static bool Mac(Dictionary<string, object> s) { return On(s) && !Tiling(s) && !Windows(s); }

    // changes one thing of the dock, and keeps in "before" what it was; "": never chosen
    static void Take(Dictionary<string, object> s, Dictionary<string, object> before, string key, string value)
    {
        if (!before.ContainsKey(key)) before[key] = Json.Get(Of(s), key) as string ?? "";
        Set(s, key, value);
    }

    // what was chosen anew meanwhile stays
    static void PutBack(Dictionary<string, object> s, object before, string[] taken)
    {
        for (int i = 0; i < taken.Length; i += 2)
        {
            string was = Json.Get(before, taken[i]) as string;
            if (was == null || Json.Get(Of(s), taken[i]) as string != taken[i + 1]) continue;
            if (was == "") { var d = Of(s); d.Remove(taken[i]); s[Key] = d; } else Set(s, taken[i], was);
        }
    }

    public static void SetMac(Dictionary<string, object> s, bool on)
    {
        if (on == Mac(s)) return;
        if (on)
        {
            if (Windows(s)) { SetWindows(s, false); if (Mac(s)) return; }
            s.Remove(BeforeWindows);
            var now = new Dictionary<string, object> { { "tiling", Tiling(s) }, { "dock", On(s) } };
            s["tiling"] = false;
            Turn(s, true);
            // no behaviour chosen so far: always there. The windows that were tiled until now fill the screen, and it would dodge them
            if (Json.Get(Of(s), "mode") == null) Take(s, now, "mode", "always");
            if (Windows(s)) Take(s, now, "width", "fit");                // else it would be the other one
            s[BeforeMac] = now;
            return;
        }
        // begun as Windows Mode, and its dock was changed since: then that one knows how it was
        var before = Json.Get(s, BeforeMac) ?? Json.Get(s, BeforeWindows);
        bool tiled = Json.Bool(Json.Get(before, "tiling"), true), dock = Json.Bool(Json.Get(before, "dock"), false);
        s["tiling"] = tiled || dock;                                     // both as now would be Mac Mode again
        if (!dock) Turn(s, false);
        PutBack(s, before, Json.Get(s, BeforeMac) != null ? AsMac : AsWindows);
        s.Remove(BeforeMac);
        s.Remove(BeforeWindows);
    }

    public static void SetWindows(Dictionary<string, object> s, bool on)
    {
        if (on == Windows(s)) return;
        if (on)
        {
            // on already, but its dock was changed since: how it was before that still counts
            var now = Mac(s) ? Json.Obj(Json.Get(s, BeforeWindows)) : null;
            if (now == null) now = new Dictionary<string, object> { { "tiling", Tiling(s) }, { "dock", On(s) } };
            s["tiling"] = false;
            Turn(s, true);
            for (int i = 0; i < AsWindows.Length; i += 2) if (AsWindows[i] != "menu" || Menu(s) == "off") Take(s, now, AsWindows[i], AsWindows[i + 1]);         // where its button is stays
            s[BeforeWindows] = now;
            return;
        }
        var before = Json.Get(s, BeforeWindows);
        s["tiling"] = Json.Bool(Json.Get(before, "tiling"), true);
        if (!Json.Bool(Json.Get(before, "dock"), false)) Turn(s, false);
        PutBack(s, before, AsWindows);
        s.Remove(BeforeWindows);
    }

    // --mac-mode, --windows-mode on | off | toggle (separate process)
    public static int ModeCommand(bool windows, string what)
    {
        var s = HelperSettings.Load();
        if (what != "on" && what != "off" && what != "toggle") return 1;
        if (windows) SetWindows(s, what == "toggle" ? !Windows(s) : what == "on"); else SetMac(s, what == "toggle" ? !Mac(s) : what == "on");
        HelperSettings.Save(s);
        return 0;
    }

    // ---------------------------------------------------------------- what is in it
    const string Helper = "shell-exec %LOCALAPPDATA%\\MadomakaseHelper\\MadomakaseHelper.exe";

    // until somebody changes it. With the search field nobody needs the launcher's sign, too
    static List<Item> First(bool search)
    {
        return Keybinds.Catalog.Where(a => !search && a.Command == Helper + " --launcher" || a.Command == Helper + " --terminal" || a.Group == "Apps" && (a.Name == "Web browser" || a.Name == "File explorer") || a.Group == "Madomakase" && a.Name == "Settings")
            .Select(a => new Item { Kind = "shortcut", Name = a.Name, Target = a.Command }).ToList();
    }

    public static List<Item> Items(Dictionary<string, object> s)
    {
        var all = Json.Get(Of(s), "items");
        return all == null ? First(Search(s)) : Read(all);
    }

    static List<Item> Read(object all)
    {
        return Json.List(all).Select(x => new Item { Kind = Json.Get(x, "kind") as string ?? "", Name = Json.Get(x, "name") as string ?? "", Target = Json.Get(x, "target") as string ?? "", Exe = Json.Get(x, "exe") as string ?? "" })
            .Where(i => i.Target != "" && (i.Kind == "app" || i.Kind == "file" || i.Kind == "command" || i.Kind == "shortcut")).Take(MaxItems).ToList();
    }

    public static readonly string[] Views = { "list", "grid" };
    public static string View(Dictionary<string, object> s) { return Json.Get(Of(s), "menu_view") as string == "grid" ? "grid" : "list"; }

    // the programs pinned in the app menu
    public static List<Item> Pins(Dictionary<string, object> s) { return Read(Json.Get(Of(s), "menu_pins")).Where(i => i.Kind == "app").ToList(); }
    public static void SetPins(Dictionary<string, object> s, IEnumerable<Item> pins) { Write(s, "menu_pins", pins); }

    public static void SetItems(Dictionary<string, object> s, IEnumerable<Item> items) { Write(s, "items", items); }
    static void Write(Dictionary<string, object> s, string key, IEnumerable<Item> items)
    {
        Set(s, key, items.Take(MaxItems).Select(i =>
        {
            var d = new Dictionary<string, object> { { "kind", i.Kind }, { "name", i.Name }, { "target", i.Target } };
            if (i.Exe != "") d["exe"] = i.Exe;
            return (object)d;
        }).ToList());
    }

    // what is shown for it
    public static string Title(Item i) { return i.Kind == "shortcut" ? Keybinds.Title(i.Name) : i.Name; }

    public static bool Same(Item a, Item b) { return a.Kind == b.Kind && string.Equals(a.Target, b.Target, StringComparison.OrdinalIgnoreCase); }

    // null: it is in now; else why not
    public static string Add(Item item)
    {
        var s = HelperSettings.Load();
        var all = Items(s);
        if (all.Any(x => Same(x, item))) return "That is in the dock already";
        if (all.Count >= MaxItems) return "The dock is full";
        all.Add(item);
        SetItems(s, all);
        HelperSettings.Save(s);
        return null;
    }

    public static string Pin(Item item)
    {
        var s = HelperSettings.Load();
        var all = Pins(s);
        if (all.Any(x => Same(x, item))) return "That is pinned already";
        if (all.Count >= MaxItems) return "No more fit in there";
        all.Add(item);
        SetPins(s, all);
        HelperSettings.Save(s);
        return null;
    }

    public static bool Web(string target) { return Regex.IsMatch(target, @"^https?://[^\s""<>]+$", RegexOptions.IgnoreCase); }

    // A file, a folder or a web address as it was typed. null: neither
    public static Item FileItem(string text)
    {
        string t = (text ?? "").Trim().Trim('"').Trim();
        if (Regex.IsMatch(t, @"^www\.[^\s""<>]+$", RegexOptions.IgnoreCase)) t = "https://" + t;
        if (Web(t)) { Uri u; return Uri.TryCreate(t, UriKind.Absolute, out u) ? new Item { Kind = "file", Name = Regex.Replace(u.Host, "^www\\.", ""), Target = t } : null; }
        try
        {
            string p = Environment.ExpandEnvironmentVariables(t);
            if (!Path.IsPathRooted(p) || !File.Exists(p) && !Directory.Exists(p)) return null;
            p = Path.GetFullPath(p);
            string name = Path.GetFileNameWithoutExtension(p.TrimEnd('\\'));
            return new Item { Kind = "file", Name = name == "" ? p : name, Target = p, Exe = p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p : "" };
        }
        catch (Exception) { return null; }                               // no path at all
    }

    // program and what comes after it
    public static string[] Split(string line)
    {
        var m = Regex.Match(Environment.ExpandEnvironmentVariables(line.Trim()), "^(?:\"([^\"]+)\"|(\\S+))\\s*(.*)$", RegexOptions.Singleline);
        return new[] { m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value, m.Groups[3].Value };
    }

    // ---------------------------------------------------------------- the Start menu
    // all programs in it, also those from the Store; on a thread of its own for COM
    public static List<Item> Programs()
    {
        var found = new List<Item>();
        var t = new Thread(delegate()
        {
            try
            {
                var shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                var items = Call(Call(shell, "NameSpace", "shell:AppsFolder"), "Items");
                int n = (int)Get(items, "Count");
                for (int i = 0; i < n; i++)
                {
                    var one = Call(items, "Item", i);
                    string name = Get(one, "Name") as string, id = Get(one, "Path") as string, exe = null;
                    if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(id) || id.IndexOf('"') >= 0 || Regex.IsMatch(id, @"^https?:|\.(chm|txt|html?|url|pdf|rtf)$", RegexOptions.IgnoreCase)) continue;
                    try { exe = Call(one, "ExtendedProperty", "System.Link.TargetParsingPath") as string; } catch { }
                    if (string.IsNullOrEmpty(exe) && id.IndexOf(":\\", StringComparison.Ordinal) > 0) exe = id;
                    lock (found) found.Add(new Item { Name = name, Target = id, Exe = exe != null && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe : "" });
                }
            }
            catch { }
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join(20000);
        lock (found) return found.GroupBy(x => x.Target, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static object Call(object o, string method, params object[] args) { return o.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, o, args); }
    static object Get(object o, string property) { return o.GetType().InvokeMember(property, BindingFlags.GetProperty, null, o, null); }

    // ---------------------------------------------------------------- the sign of one that has no icon
    // Windows' own icon font; one or two characters that are no sign are drawn as text (the number of a workspace)
    static readonly string[][] Signs =
    {
        new[] { @"--launcher\b", "\uE721" }, new[] { @"--apps\b", "\uE8FD" }, new[] { @"--terminal\b|--shells\b|shell-exec wt\b", "\uE756" }, new[] { @"Open-DefaultBrowser", "\uE774" }, new[] { @"notepad", "\uE70B" }, new[] { @"shell-exec explorer\b", "\uEC50" },
        new[] { @"--panel audio", "\uE767" }, new[] { @"--panel network", "\uE968" }, new[] { @"--panel power", "\uE7E8" }, new[] { @"--page keybindings|--keys\b", "\uE765" }, new[] { @"MadomakaseSettings\.exe", "\uE713" },
        new[] { @"--ai\b", "\uE99A" }, new[] { @"--remote\b", "\uE8AF" }, new[] { @"--messages\b", "\uE8BD" }, new[] { @"--notifications\b", "\uEA8F" }, new[] { @"--remind\b", "\uE9D5" }, new[] { @"--screenshot\b", "\uE722" },
        new[] { @"--record\b", "\uE714" }, new[] { @"--caffeine\b", "\uEC32" }, new[] { @"--mic\b", "\uE720" }, new[] { @"--next-layout\b", "\uF0E2" }, new[] { @"--toggle-taskbar\b|--dock\b", "\uE90E" },
        new[] { @"MadomakaseThemes\.exe", "\uE790" }, new[] { @"-NextBackground\b", "\uE91B" }, new[] { @"^close\b", "\uE8BB" }, new[] { @"minimized", "\uE921" }, new[] { @"--single\b|fullscreen", "\uE740" },
    };

    public static string Sign(Item i)
    {
        if (i.Kind == "file") return "\uE71B";
        if (i.Kind == "command") return "\uE756";
        if (i.Kind != "shortcut") return "\uECAA";
        var n = Regex.Match(i.Target, @"--workspace (\d+)$");
        if (n.Success) return n.Groups[1].Value;
        var s = Signs.FirstOrDefault(x => Regex.IsMatch(i.Target, x[0], RegexOptions.IgnoreCase));
        return s == null ? "\uE945" : s[1];
    }

    // ---------------------------------------------------------------- room for it
    // "Always visible": tiled windows leave it free by GlazeWM's gap at the bottom, as they do for the bar. The helper keeps the gap
    // in step, also after an update has written config.yaml anew. The gap is not touched while the dock never needed it.
    public static int BottomGap(Dictionary<string, object> s, int edge)
    {
        int bar = 0;
        try { var l = Json.ReadFile(HelperSettings.LayoutFile); if (BarConfig.Bottom(l)) bar = BarConfig.Height(l); } catch { }
        return edge + bar + Room(s);
    }

    static readonly object gate = new object();
    public static bool KeepGap()
    {
        if (HelperSettings.JustBar) return false;                       // no GlazeWM
        lock (gate)
        {
            var s = HelperSettings.Load();
            int room = Room(s), had = Json.Int(Json.Get(Of(s), "room"), 0);
            if (!File.Exists(HelperSettings.GlazeConfig)) return false;
            string text = File.ReadAllText(HelperSettings.GlazeConfig);
            var edge = Regex.Match(text, @"(?m):\s*""?(\d+)px""?\s*#\s*madomakase:outer_gap\s*$");
            int at = edge.Success ? int.Parse(edge.Groups[1].Value) : 8;
            bool bar = BarRoom(text, at);
            if (room == 0 && had == 0) return bar;
            if (bar) text = File.ReadAllText(HelperSettings.GlazeConfig);
            string now = Regex.Replace(text, @"(?m)^(\s*bottom:\s*)""?\d+px""?(\s*#\s*madomakase:outer_gap_bottom[ \t]*\r?)$",
                m => m.Groups[1].Value + "\"" + BottomGap(s, at) + "px\"" + m.Groups[2].Value);
            if (now != text) File.WriteAllText(HelperSettings.GlazeConfig, now, new UTF8Encoding(false));
            if (room != had) { s = HelperSettings.Load(); Set(s, "room", room); HelperSettings.Save(s); }
            if (now != text) GlazeIpc.Command("wm-reload-config");
            return bar || now != text;
        }
    }

    // The first 0.9.3 had a bar that could hide by itself, with no gap for it. Where that stayed, windows went below the bar: they get
    // its room back. A gap that somebody wrote there themselves stays, if the bar fits into it
    static bool BarRoom(string text, int edge)
    {
        int bar; bool low;
        try { var l = Json.ReadFile(HelperSettings.LayoutFile); bar = BarConfig.Height(l); low = BarConfig.Bottom(l); } catch { return false; }
        bool changed = false;
        string now = Regex.Replace(text, @"(?m)^(\s*" + (low ? "bottom" : "top") + @":\s*)""?(\d+)px""?(\s*#\s*madomakase:outer_gap_" + (low ? "bottom" : "top") + @"[ \t]*\r?)$", m =>
        {
            int gap = int.Parse(m.Groups[2].Value);
            if (gap >= bar && gap != edge) return m.Value;
            changed = true;
            return m.Groups[1].Value + "\"" + (edge + bar) + "px\"" + m.Groups[3].Value;
        });
        if (!changed) return false;
        File.WriteAllText(HelperSettings.GlazeConfig, now, new UTF8Encoding(false));
        GlazeIpc.Command("wm-reload-config");
        return true;
    }

    // --dock on | off | toggle (separate process); the running helper applies it
    public static int Command(string what)
    {
        var s = HelperSettings.Load();
        if (what != "on" && what != "off" && what != "toggle") return 1;
        Turn(s, what == "toggle" ? !On(s) : what == "on");
        HelperSettings.Save(s);
        return 0;
    }
}
