// TerminalPage: Settings > Terminal: which terminal opens, and how Windows Terminal and Alacritty look (Terminals.cs does the
// work). Both read their settings again at once. Part of OmarchySettings. C# 5, ASCII only.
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
            if (i == 1) { Terminals.Write(); GlazeConfig.TerminalKey(); }
            Say("Opens now: " + which.Options[i]);
        });
        Body.Add(new Row("Opens", "With Win+Enter, for Linux and PowerShell on the bar, SSH and AI agents. Other profiles of Windows Terminal stay there", which), 0);
        if (!alacritty) Body.Add(Extras.Line(Extras.All.First(x => x.Id == "alacritty"), "A small, fast terminal without tabs, in the theme's colours. Windows asks for admin rights", Installed), 0);
        Body.Space(8);
        Windows();
        if (alacritty) { Body.Space(8); Alacritty(); }
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
    }

    void Installed() { Safe(Terminals.Write); Render(); }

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
    static int First(object padding, int standard)
    {
        var m = Regex.Match(Convert.ToString(padding, System.Globalization.CultureInfo.InvariantCulture) ?? "", @"\d+");
        return m.Success ? int.Parse(m.Value) : standard;
    }

    void Windows()
    {
        Body.Add(new Heading("Windows Terminal", null), 0);
        var all = Terminals.Settings;
        if (all == null) { Body.Add(new Note("Its settings are not there yet: open Windows Terminal once.", 1), 0); return; }
        var d = Terminals.Defaults(all);
        var font = Json.Get(d, "font");
        Body.Add(new Row("Text size", null, Slide(6, 30, 1, Json.Int(Json.Get(font, "size"), 12), " pt", v => Terminals.ChangeFont(f => f["size"] = v))), 0);
        Body.Add(new Row("Space around the text", null, Slide(0, 60, 1, First(Json.Get(d, "padding"), 8), " px", v => Terminals.Change((a, x) => x["padding"] = v.ToString()))), 0);
        Body.Add(new Row("Opacity", "Less: the wallpaper shows through", Slide(20, 100, 5, Json.Int(Json.Get(d, "opacity"), 100), " %", v => Terminals.Change((a, x) => x["opacity"] = v))), 0);
        Body.Add(new Row("Blur what is behind it", null, Switch(Json.Bool(Json.Get(d, "useAcrylic"), false), on => Terminals.Change((a, x) => x["useAcrylic"] = on))), 0);

        bool inTitle = Json.Bool(Json.Get(all, "showTabsInTitlebar"), true), always = Json.Bool(Json.Get(all, "alwaysShowTabs"), true), focus = (Json.Get(all, "launchMode") as string ?? "").IndexOf("focus", StringComparison.OrdinalIgnoreCase) >= 0;
        var bars = new[] { "Tabs in the title bar", "Title bar and tabs", "Title bar only", "Nothing" };
        Body.Add(new Row("Window bar", "Title bar only: tabs show from the second one on. Nothing: new windows have neither; Ctrl+Shift+P > focus mode brings the tabs back",
            Choose(bars, focus ? 3 : inTitle ? 0 : always ? 1 : 2, i => Terminals.Change((a, x) =>
            {
                a["showTabsInTitlebar"] = i == 0 || i == 3;
                a["alwaysShowTabs"] = i != 2;
                if (i == 3) a["launchMode"] = "focus"; else if ((Json.Get(a, "launchMode") as string ?? "").IndexOf("focus", StringComparison.OrdinalIgnoreCase) >= 0) a.Remove("launchMode");
            }))), 0);

        Body.Add(new Row("Cursor", null, Choose(CursorNames, Math.Max(0, Array.IndexOf(CursorIds, Json.Get(d, "cursorShape") as string)), i => Terminals.Change((a, x) => x["cursorShape"] = CursorIds[i]))), 0);
        Body.Add(new Row("Scroll bar", null, Switch(Json.Get(d, "scrollbarState") as string != "hidden", on => Terminals.Change((a, x) => x["scrollbarState"] = on ? "visible" : "hidden"))), 0);
        Body.Add(new Row("Lines to scroll back", null, Slide(1000, 30000, 1000, Json.Int(Json.Get(d, "historySize"), 9001), "", v => Terminals.Change((a, x) => x["historySize"] = v))), 0);
        Body.Add(new Row("Copy what is selected", "At once, without Ctrl+C", Switch(Json.Bool(Json.Get(all, "copyOnSelect"), false), on => Terminals.Change((a, x) => a["copyOnSelect"] = on))), 0);

        var profiles = Json.List(Json.Get(Json.Get(all, "profiles"), "list")).Where(p => !Json.Bool(Json.Get(p, "hidden"), false) && Json.Get(p, "guid") is string && Json.Get(p, "name") is string)
            .Select(p => new Option { Id = (string)Json.Get(p, "guid"), Name = (string)Json.Get(p, "name") }).ToList();
        if (profiles.Count > 1)
        {
            var start = new Picker(Theme.Px(220)) { Value = Json.Get(all, "defaultProfile") as string, Options = profiles };
            start.Changed += id => Safe(() => { Terminals.Change((a, x) => a["defaultProfile"] = id); Say("Saved"); });
            Body.Add(new Row("Starts with", null, start), 0);
        }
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
        Body.Add(new Heading("Alacritty", "Your own alacritty.toml wins over what is set here"), 0);
        Body.Add(new Row("Text size", null, Slide(6, 30, 1, Json.Int(Json.Get(a, "size"), 11), " pt", v => Set("size", v))), 0);
        Body.Add(new Row("Space around the text", null, Slide(0, 60, 1, Json.Int(Json.Get(a, "padding"), 14), " px", v => Set("padding", v))), 0);
        Body.Add(new Row("Opacity", "Of the whole window, with the text", Slide(20, 100, 5, Json.Int(Json.Get(a, "opacity"), 90), " %", v => Set("opacity", v))), 0);
        Body.Add(new Row("Window bar", "Off: only the text. For new windows", Switch(Json.Bool(Json.Get(a, "bar"), true), on => Set("bar", on))), 0);
        Body.Add(new Row("Cursor", null, Choose(new[] { "Block", "Bar", "Underscore" }, Math.Max(0, Array.IndexOf(Terminals.Shapes, Json.Get(a, "cursor") as string)), i => Set("cursor", Terminals.Shapes[i]))), 0);
        Body.Add(new Row("Cursor blinks", null, Switch(Json.Bool(Json.Get(a, "blink"), false), on => Set("blink", on))), 0);
        Body.Add(new Row("Lines to scroll back", null, Slide(1000, 100000, 1000, Json.Int(Json.Get(a, "history"), 10000), "", v => Set("history", v))), 0);
        Body.Add(new Row("Copy what is selected", "At once, without Ctrl+C", Switch(Json.Bool(Json.Get(a, "copy"), false), on => Set("copy", on))), 0);
        var programs = Terminals.Programs().Select(p => p.Key).ToArray();
        Body.Add(new Row("Starts with", "For new windows", Choose(programs, Math.Max(0, Array.IndexOf(programs, Json.Get(a, "shell") as string)), i => Set("shell", programs[i]))), 0);
        var open = new Btn("Open", false) { Width = Theme.Px(120) };
        open.Pressed += delegate { Safe(() => { Terminals.Write(); using (Process.Start(new ProcessStartInfo("notepad.exe", "\"" + Terminals.Users + "\"") { UseShellExecute = false })) { } }); };
        Body.Add(new Row("Your own options", "alacritty.toml: keys, colours, everything else", open), 0);
    }
}
