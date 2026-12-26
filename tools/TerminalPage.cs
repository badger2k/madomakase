// TerminalPage: Settings > Terminal: which terminal opens, and how Windows Terminal and Alacritty look (Terminals.cs does the
// work). Both read their settings again at once. Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

sealed class TerminalPage : Page
{
    public TerminalPage() : base("terminal", "Terminal", "Which one opens, and how it looks. Colours and font: Themes page.") { }

    protected override void Build() { Render(); }
    public override void Shown() { Render(); }

    static readonly string[] CursorIds = { "bar", "vintage", "underscore", "doubleUnderscore", "filledBox", "emptyBox" };
    static readonly string[] CursorNames = { "Bar", "Vintage", "Underscore", "Double underscore", "Filled box", "Empty box" };

    void Render()
    {
        Body.SuspendLayout();
        Body.Clear();
        bool alacritty = Terminals.Alacritty != null;
        var which = new Chooser { Options = new[] { "Windows Terminal", "Alacritty" }, Index = Terminals.Chosen && alacritty ? 1 : 0, Enabled = alacritty };
        which.Changed += i => Safe(() =>
        {
            var s = HelperSettings.Load();
            if (i == 1) s[Terminals.Key] = "alacritty"; else s.Remove(Terminals.Key);
            HelperSettings.Save(s);
            if (i == 1) { Terminals.Translate(); Terminals.Write(); GlazeConfig.TerminalKey(); }
            Say("Opens now: " + which.Options[i]);
        });
        Body.Add(new Row("Opens", "With Win+Enter, for Linux and PowerShell on the bar, SSH and AI agents. Other profiles of Windows Terminal stay there", which), 0);
        if (!alacritty) Body.Add(Extras.Line(Extras.All.First(x => x.Id == "alacritty"), "A small, fast terminal without tabs, in the theme's colours. Windows asks for admin rights", Installed), 0);
        var command = new Btn("Show", false) { Width = Theme.Px(110) };
        command.Pressed += delegate { SystemPage.ShowCommand(); };
        Body.Add(new Row("At home in the terminal?", "The command mado does all of this, too: mado help lists its commands", command), 0);
        Body.Space(8);
        try { Terminals.Translate(); } catch { }                             // changed in Windows Terminal itself meanwhile
        var all = Terminals.Settings;
        if (all == null && !alacritty) Body.Add(new Note("Its settings are not there yet: open Windows Terminal once.", 1), 0);
        else Both(all, alacritty);
        if (all != null) { Body.Space(8); Windows(Terminals.Defaults(all)); }
        if (alacritty) { Body.Space(8); Alacritty(); }
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
    }

    void Installed() { Safe(() => { Terminals.Translate(); Terminals.Write(); }); Render(); }

    void Safe(Action a) { try { a(); } catch (Exception e) { Fail("That did not work: " + e.Message); } }

    Slider Slide(int min, int max, int step, int value, string suffix, Action<int> set)
    {
        var s = new Slider { Min = min, Max = max, Step = step, Value = Math.Max(min, Math.Min(max, value)), Suffix = suffix };
        s.Committed += v => Safe(() => { set(v); Say("Saved"); });
        return s;
    }

    Toggle Switch(bool value, Action<bool> set)
    {
        var t = new Toggle { Checked = value };
        t.Changed += on => Safe(() => { set(on); Say("Saved"); });
        return t;
    }

    Chooser Choose(string[] names, int index, Action<int> set)
    {
        var c = new Chooser { Options = names, Index = index };
        c.Changed += i => Safe(() => { set(i); Say("Saved"); });
        return c;
    }

    // ---------------------------------------------------------------- Windows Terminal
    // Changed for both: in Windows Terminal's settings, and from there for Alacritty (Terminals.Translate). Without Windows
    // Terminal's settings only for Alacritty.
    void Change(string key, object value, Action<Dictionary<string, object>, Dictionary<string, object>> windows)
    {
        if (Terminals.Settings == null) { Set(key, value); return; }
        Terminals.Change(windows);
        Terminals.Translate();
        Terminals.Write();
    }

    void Both(Dictionary<string, object> all, bool alacritty)
    {
        bool wt = all != null;
        var d = wt ? Terminals.Defaults(all) : null;
        var a = Json.Get(HelperSettings.Load(), Terminals.LookKey);
        Body.Add(new Heading("How it looks", wt && alacritty ? "For Windows Terminal and Alacritty" : null), 0);
        Body.Add(new Row("Text size", null, Slide(6, 30, 1, wt ? Json.Int(Json.Get(Json.Get(d, "font"), "size"), 12) : Json.Int(Json.Get(a, "size"), 11), " pt", v => Change("size", v, (w, x) =>
        {
            var font = Json.Obj(Json.Get(x, "font"));
            if (font == null) x["font"] = font = new Dictionary<string, object>();
            font["size"] = v;
        }))), 0);
        Body.Add(new Row("Space around the text", null, Slide(0, 60, 1, wt ? Terminals.First(Json.Get(d, "padding"), 8) : Json.Int(Json.Get(a, "padding"), 14), " px", v => Change("padding", v, (w, x) => x["padding"] = v.ToString()))), 0);
        Body.Add(new Row("Opacity", alacritty ? "Less: the wallpaper shows through. In Alacritty the text fades, too" : "Less: the wallpaper shows through", Slide(20, 100, 5, wt ? Json.Int(Json.Get(d, "opacity"), 100) : Json.Int(Json.Get(a, "opacity"), 90), " %", v => Change("opacity", v, (w, x) => x["opacity"] = v))), 0);

        if (wt)
        {
            int bar = Terminals.Bare(all) ? 3 : Json.Bool(Json.Get(all, "showTabsInTitlebar"), true) ? 0 : Json.Bool(Json.Get(all, "alwaysShowTabs"), true) ? 1 : 2;
            Body.Add(new Row("Window bar", alacritty ? "For new windows. Alacritty has no tabs: a title bar, or with Nothing none" : "Title bar only: tabs show from the second one on. Nothing: new windows have neither; Ctrl+Shift+P > focus mode brings the tabs back",
                Choose(new[] { "Tabs in the title bar", "Title bar and tabs", "Title bar only", "Nothing" }, bar, i => Change("bar", i != 3, (w, x) =>
                {
                    w["showTabsInTitlebar"] = i == 0 || i == 3;
                    w["alwaysShowTabs"] = i != 2;
                    if (i == 3) w["launchMode"] = "focus"; else if (Terminals.Bare(w)) w.Remove("launchMode");
                }))), 0);
            Body.Add(new Row("Cursor", alacritty ? "Alacritty has a bar, a block and an underscore: it takes the nearest" : null, Choose(CursorNames, Math.Max(0, Array.IndexOf(CursorIds, Json.Get(d, "cursorShape") as string)), i => Change("cursor", null, (w, x) => x["cursorShape"] = CursorIds[i]))), 0);
        }
        else
        {
            Body.Add(new Row("Window bar", "Off: only the text. For new windows", Switch(Json.Bool(Json.Get(a, "bar"), true), on => Set("bar", on))), 0);
            Body.Add(new Row("Cursor", null, Choose(new[] { "Block", "Bar", "Underscore" }, Math.Max(0, Array.IndexOf(Terminals.Shapes, Json.Get(a, "cursor") as string)), i => Set("cursor", Terminals.Shapes[i]))), 0);
        }
        Body.Add(new Row("Lines to scroll back", null, Slide(1000, 30000, 1000, wt ? Json.Int(Json.Get(d, "historySize"), 9001) : Json.Int(Json.Get(a, "history"), 10000), "", v => Change("history", v, (w, x) => x["historySize"] = v))), 0);
        Body.Add(new Row("Copy what is selected", "At once, without Ctrl+C", Switch(wt ? Json.Bool(Json.Get(all, "copyOnSelect"), false) : Json.Bool(Json.Get(a, "copy"), false), on => Change("copy", on, (w, x) => w["copyOnSelect"] = on))), 0);

        if (!wt)
        {
            var programs = Terminals.Programs();
            Body.Add(new Row("Starts with", "For new windows", Choose(programs.Select(p => p.Key).ToArray(), Math.Max(0, programs.FindIndex(p => p.Key == Json.Get(a, "shell") as string)), i => Set("shell", programs[i].Key))), 0);
            return;
        }
        var profiles = Terminals.Profiles(all).Where(p => !Json.Bool(Json.Get(p, "hidden"), false) && Json.Get(p, "guid") is string && Json.Get(p, "name") is string).ToList();
        if (profiles.Count < 2) return;
        string now = Json.Get(all, "defaultProfile") as string;
        bool fits = Terminals.Shell(profiles.FirstOrDefault(p => Json.Get(p, "guid") as string == now)) != null;
        var start = new Picker(Theme.Px(220)) { Value = now, Options = profiles.Select(p => new Option { Id = (string)Json.Get(p, "guid"), Name = (string)Json.Get(p, "name") }).ToList() };
        start.Changed += id => Safe(() => { Change("shell", null, (w, x) => w["defaultProfile"] = id); Say("Saved"); Render(); });
        Body.Add(new Row("Starts with", !alacritty ? null : fits ? "For new windows" : "Only Windows Terminal can start this one. Alacritty starts what it did before", start), 0);
    }

    void Windows(object d)
    {
        Body.Add(new Heading("Only Windows Terminal", "Alacritty has none of these"), 0);
        Body.Add(new Row("Blur what is behind it", null, Switch(Json.Bool(Json.Get(d, "useAcrylic"), false), on => Terminals.Change((a, x) => x["useAcrylic"] = on))), 0);
        Body.Add(new Row("Scroll bar", null, Switch(Json.Get(d, "scrollbarState") as string != "hidden", on => Terminals.Change((a, x) => x["scrollbarState"] = on ? "visible" : "hidden"))), 0);
    }

    // ---------------------------------------------------------------- Alacritty
    static void Set(string key, object value)
    {
        var s = HelperSettings.Load();
        var a = Json.Obj(Json.Get(s, Terminals.LookKey)) ?? new Dictionary<string, object>();
        a[key] = value;
        s[Terminals.LookKey] = a;
        HelperSettings.Save(s);
        Terminals.Write();
    }

    void Alacritty()
    {
        var a = Json.Get(HelperSettings.Load(), Terminals.LookKey);
        Body.Add(new Heading("Only Alacritty", null), 0);
        Body.Add(new Row("Cursor blinks", null, Switch(Json.Bool(Json.Get(a, "blink"), false), on => Set("blink", on))), 0);
        Body.Add(new Note("A new window that floats is as big as the last one was made. Where windows tile, the layout decides.", 1), 0);
        var open = new Btn("Open", false) { Width = Theme.Px(120) };
        open.Pressed += delegate { Safe(() => { Terminals.Write(); using (Process.Start(new ProcessStartInfo("notepad.exe", "\"" + Terminals.Users + "\"") { UseShellExecute = false })) { } }); };
        Body.Add(new Row("Your own options", "alacritty.toml: keys, colours, everything else. It wins over what is set here", open), 0);
    }
}
