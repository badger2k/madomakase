// MadoSettings: the settings for the command mado. They are not written down here a second time: a page of Settings is built
// without showing it, and its switches, sliders and choices are read and used as with the mouse. So the command can what the page can,
// also what is added there later, and does it the same way. Only the short names stand here; a row without one gets a name from its
// label. Test-Project looks whether the labels are still there. Part of mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

// The pages do slow things in the background and end with BeginInvoke. A command has to wait for that before it ends. In this
// program their "ThreadPool" is this class: one of ours comes before the one from "using System.Threading".
static class ThreadPool
{
    static int open;
    public static bool Busy { get { return Thread.VolatileRead(ref open) > 0; } }

    public static bool QueueUserWorkItem(WaitCallback what)
    {
        Interlocked.Increment(ref open);
        return System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { what(null); } finally { Interlocked.Decrement(ref open); } });
    }

    public static void Wait(int seconds)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        do { Application.DoEvents(); if (Busy) Thread.Sleep(5); } while (Busy && DateTime.UtcNow < end);
        Application.DoEvents();                                              // the last BeginInvoke
        if (Busy && DateTime.UtcNow < end) Wait((int)(end - DateTime.UtcNow).TotalSeconds);
    }
}

sealed class Setting
{
    public sealed class Choice { public string Name, Text, Hint, Id; }

    public string Name, Label, Hint;
    public Control Control;

    Toggle Switch { get { return Control as Toggle; } }
    Slider Slide { get { return Control as Slider; } }
    Chooser Few { get { return Control as Chooser; } }
    Tiles Marks { get { var t = Control as Tiles; return t != null && t.Marked != null ? t : null; } }       // any number of them
    Picker Many { get { return Control as Picker; } }
    Input Text { get { return Control as Input; } }

    public bool Enabled { get { for (var c = Control; c != null && !(c is Page); c = c.Parent) if (!c.Enabled) return false; return true; } }

    string Shown(int v) { return (Slide.Format != null ? Slide.Format(v) : v + Slide.Suffix).Trim(); }

    public List<Choice> Choices
    {
        get
        {
            if (Switch != null) return new List<Choice> { new Choice { Name = "on" }, new Choice { Name = "off" } };
            if (Few != null) return Few.Options.Select((o, i) => new Choice { Name = MadoSettings.Slug(o), Text = o, Id = i.ToString() }).ToList();
            if (Many == null) return new List<Choice>();
            // an ID that is a word is the best name, and some are numbers made up by a program
            return Many.Options.Select(o => new Choice { Name = o.Id == "" ? "default" : Regex.IsMatch(o.Id, @"^[A-Za-z0-9][\w.:/@-]{0,80}$") && !Regex.IsMatch(o.Id, @"[0-9a-f]{8}") ? o.Id : MadoSettings.Slug(o.Name), Text = o.Name, Hint = o.Hint, Id = o.Id }).ToList();
        }
    }

    public string Value
    {
        get
        {
            if (Switch != null) return Switch.Checked ? "on" : "off";
            if (Slide != null) return Shown(Slide.Value);
            if (Text != null) return Text.Text;
            if (Marks != null) return string.Join(",", Choices.Where((c, i) => Marks.Marked.Contains(i)).Select(c => c.Name));
            if (Few != null) { var all = Choices; return Few.Index < all.Count ? all[Few.Index].Name : ""; }
            var now = Choices.FirstOrDefault(c => c.Id == Many.Value);
            return now != null ? now.Name : Many.Value == "" ? "default" : Many.Value;
        }
    }

    // what may be given, for the help
    public string Allowed
    {
        get
        {
            if (Slide != null) return "<" + Shown(Slide.Min) + " - " + Shown(Slide.Max) + ">";
            if (Text != null) return "<\"" + Lang.X("text") + "\"> | none";
            return string.Join(" | ", Choices.Select(c => c.Name)) + (Many != null && Many.Other ? " | <" + Lang.X("name") + ">" : "");
        }
    }

    // null: done
    public string Set(string to)
    {
        if (!Enabled) return "This cannot be changed at the moment";
        string low = to.Trim().ToLowerInvariant();
        if (Switch != null)
        {
            bool on = low == "toggle" ? !Switch.Checked : new[] { "on", "true", "yes", "1" }.Contains(low);
            if (!on && low != "toggle" && !new[] { "off", "false", "no", "0" }.Contains(low)) return Wrong(to);
            Switch.Take(on);
            return null;
        }
        if (Slide != null)
        {
            // +4 and -4: from where it is, in the numbers that are shown ("standard" is 0). The steps are for the mouse
            var by = Regex.Match(low, @"^([+-])(\d{1,6})$");
            double? want = by.Success ? (Number(Shown(Slide.Value)) ?? 0) + (by.Groups[1].Value == "+" ? 1 : -1) * int.Parse(by.Groups[2].Value) : Number(low);
            var steps = Enumerable.Range(Slide.Min, Slide.Max - Slide.Min + 1);
            var fits = (by.Success ? steps.OrderBy(i => Math.Abs((Number(Shown(i)) ?? 0) - want.Value)) : steps.Where(i => Shown(i).ToLowerInvariant() == low || want != null && (Number(Shown(i)) ?? 0) == want)).Take(1).ToList();
            if (fits.Count == 0) return Wrong(to);
            int v = fits[0];
            Slide.Set(v, true);
            return null;
        }
        if (Text != null)
        {
            Text.Text = low == "none" ? "" : to.Trim();                      // Windows PowerShell leaves an empty "" out
            // the page saves when the keyboard leaves the box
            typeof(Control).GetMethod("OnLeave", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(Text.Box, new object[] { EventArgs.Empty });
            return null;
        }
        var all = Choices;
        if (Marks != null)
        {
            // a,b,c: these and no others. +a or -a: this one on, or off
            var words = low.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var now = new HashSet<int>(Marks.Marked);
            if (words.Length > 0 && words.All(w => w[0] != '+' && w[0] != '-')) now.Clear();
            foreach (var w in words)
            {
                var one = Find(all, w.TrimStart('+', '-'));
                if (one == null) return Wrong(w);
                if (w[0] == '-') now.Remove(int.Parse(one.Id)); else now.Add(int.Parse(one.Id));
            }
            if (now.Count == 0) return "One of them stays on";
            var marks = Marks;                                                // first what is new: one is always on
            foreach (int i in now.Where(i => !marks.Marked.Contains(i)).Concat(marks.Marked.Where(i => !now.Contains(i))).ToList()) marks.Flip(i);
            return null;
        }
        var hit = Find(all, low);
        if (hit == null && Many != null && Many.Other) { Many.Take(to.Trim()); return null; }
        if (hit == null) return Wrong(to);
        if (Few != null) Few.Take(int.Parse(hit.Id)); else Many.Take(hit.Id);
        return null;
    }

    // the whole name, or its beginning where only one has it
    public static Choice Find(List<Choice> all, string low)
    {
        var hit = all.FirstOrDefault(c => c.Name.ToLowerInvariant() == low || (c.Text ?? "").ToLowerInvariant() == low);
        if (hit != null || low == "") return hit;
        var some = all.Where(c => c.Name.ToLowerInvariant().StartsWith(low)).ToList();
        return some.Count == 1 ? some[0] : null;
    }

    static double? Number(string s)
    {
        var m = Regex.Match(s.Replace(',', '.'), @"^(\d+(?:\.\d+)?)\s*(px|pt|%|s|gb|mb)?$", RegexOptions.IgnoreCase);
        return m.Success ? double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : (double?)null;
    }

    string Wrong(string to) { return string.Format(Lang.X("\"{0}\" does not fit. Possible: {1}"), to, Allowed); }
}

static class MadoSettings
{
    // page: label=name, split by |. "-": not for the command (only what the page looks at, or it has a command of its own)
    static readonly Dictionary<string, string> Names = new Dictionary<string, string>
    {
        { "themes", "Theme web browsers=browsers|Font=font" },
        { "wallpaper", "Change by itself=cycle|Every=every|In any order=shuffle|Smooth change=fade|Use=from|Different on each monitor=each-monitor|Monitor=-|Pictures=-|Sign-in screen=-" },
        { "bar", "Launcher=launcher|Position=position|Bar height=height|Font size=font-size|Stronger text=stronger-text|Transparency=transparency|Shape of the workspaces=workspace-shape|Space between widgets=spacing|Draw without the graphics card=no-graphics-card" },
        { "dock", "Show the dock=show|Behaviour=mode|Icon size=size|Gap to the edge of the screen=gap|Space between the icons=spacing|Width=width|Icons=align|Transparency=transparency|App menu=app-menu|View of the app menu=menu-view|Search field=search|Where=monitors|Open programs=open-programs|Program=-|Shortcut=-|File, folder or web page=-|Command=-|Pin a program=-" },
        { "windows", "Between windows=gap|Screen edges=edge-gap|Window border=border|Border thickness=border-width|Corner radius=corners|See-through windows=see-through|Opacity=opacity|Focus follows mouse=focus-follows-mouse|Mouse follows focus=mouse-follows-focus|" +
            "Win + mouse moves and sizes windows=win-drag|Questions for admin rights to the front=admin-prompt-front|Taskbar=taskbar|Jump to new windows=focus-new|Windows' own animations=animations|Smooth changes=smooth|Touchpad swipes=touchpad|" +
            "Hide the cursor when idle=hide-cursor|Hide after=hide-cursor-after" },
        { "workspaces", "Default layout=default-layout|Several workspaces=several|Monitor=-" },
        { "modes", "Tile windows=tiling|Mac Mode=mac-mode|Windows Mode=windows-mode" },
        { "terminal", "Opens=program|Text size=text-size|Space around the text=padding|Opacity=opacity|Window bar=window-bar|Cursor=cursor|Lines to scroll back=scrollback|Copy what is selected=copy-on-select|Starts with=starts-with|Blur what is behind it=blur|Scroll bar=scroll-bar|Cursor blinks=cursor-blinks" },
        { "ai", "Disable all AI features=disable-all|My server=server|Rules of the server=-|Files of the AI=-|Phones=phones|Add a phone=-|Without the camera=-|To choose from=choices|Default AI=default|Address=address|What opens=sandbox-agent|Agent=agent|Model=model|Thinking=thinking|Instructions=instructions|Animations=animations|Notice when the answer is ready=notice|Sound when the answer is ready=plop|Keep conversations=history|Answer in the sandbox=secure|Internet in the sandbox=secure-internet|Also allowed=secure-allow|Allowed addresses=secure-only|Blocked=secure-block|" +
            "Keep it off the home network=secure-no-lan|What it may do there=secure-files|Let it run commands=secure-commands|Memory for the sandbox=secure-memory|Cores for the sandbox=secure-cores|Model in the terminal=terminal-model|Thinking in the terminal=terminal-thinking|" +
            "Ask for the folder=ask-folder|Folder=folder|*=-" },                // *: the further folders, mado ai secure-more
        { "voice", "Speak instead of typing=on|Keys=keys|Start with a short press=short-press|Where it shows=where|Pulsing bar=pulse|Try it=-|Language=language|Leave out fillers=fillers|Spoken signs=signs|Names and words=-|Tasks, timers and questions=sort|Commands=commands|Change marked text=change|Built-in words=-|New command=-|Stay ready=stay" },
        { "notifications", "Shown by=shown-by|Silent=silent|Sound=sound|How long a popup stays=seconds" },
        { "sound", "Volume=-|Mute=-|Mute notifications=notice-mute|Notification volume=notice-volume|Notification sound=notice-sound|Alarm volume=alarm-volume|Alarm sound=alarm-sound" },          // mado sound volume is in Mado.cs
        { "calendar", "Tasks in the calendar=tasks|Birthdays of your contacts=birthdays|Working hours=working-hours|Public holidays=holidays|Assumption Day, 15 August=assumption|Peace Festival, 8 August=peace|Corpus Christi=corpus-christi|Repeating events leave them out=skip-days-off|Holidays of another country=-|Add a day off=-|Your calendar=-|A calendar of your own=-|A calendar of the internet=-" },
        // files and commands for tasks from other devices: only somebody who sees the warning switches them on
        { "sync", "Tasks for the AI=ai-tasks|A calendar of your own=calendar|Contacts=contacts|Daily copy=daily-copy|Folder for the copies=copy-folder|Drives of the server=drives|*=-" },
        { "system", "Language=language|Save energy while locked=save-energy|Madomakase Server (in development)=server|Manage the server=-|Uninstall madomakase=-" },
        { "winupdate", "Drivers through Windows Update=drivers" },
        { "software", "Everything in Flow Launcher=-" },                     // mado software everything
        { "updates", "Check once a day=daily-check|Versions=branch" },
        { "feedback", "Logging=logging|*=-" },
    };

    static readonly Dictionary<string, string> Words = new Dictionary<string, string> { { "I'm feeling brave", "dev" }, { "GlazeWM's own", "glazewm" }, { "Docker Sandbox", "sbx" }, { "Dodge windows", "dodge" }, { "Always visible", "always" }, { "As its icons", "fit" }, { "Across the screen", "wide" }, { "Edge to edge", "edge" }, { "All monitors", "all" }, { "Main monitor", "main" }, { "Stay on this PC", "off" }, { "This PC does them", "here" }, { "Another PC does them", "there" } };

    public static string Slug(string s)
    {
        string own;
        if (Words.TryGetValue(s, out own)) return own;
        var ai = Ai.All.FirstOrDefault(p => p.Name == s);                    // as for mado ai open
        if (ai != null) return ai.Id;
        int layout = Array.IndexOf(LayoutNames.Titles, s);
        if (layout >= 0) return LayoutNames.Ids[layout];                     // as for one workspace
        return Regex.Replace(Regex.Replace(s.ToLowerInvariant().Replace("\u00e4", "ae").Replace("\u00f6", "oe").Replace("\u00fc", "ue").Replace("\u00df", "ss"), "['.]", ""), "[^a-z0-9]+", "-").Trim('-');
    }

    // it is there, but not now: the server of the user answers, and decides that
    public static bool Away(string key, string name)
    {
        string text;
        return Names.TryGetValue(key, out text) && text.Split('|').Any(x => x.Substring(x.LastIndexOf('=') + 1) == name && !Ai.Counts(key, x.Substring(0, x.LastIndexOf('='))));
    }
    public const string Theirs = "Your server answers and decides that. The settings for this PC itself count again after: mado ai server off";

    static Form host;
    static readonly Dictionary<string, Page> pages = new Dictionary<string, Page>();

    // built, and filled: some look for programs first
    public static Page Open(string key)
    {
        Page p;
        if (pages.TryGetValue(key, out p) && !p.IsDisposed) return p;
        if (host == null || host.IsDisposed) { Theme.Load(); host = new Form { ShowInTaskbar = false, Width = 1040, Height = 720 }; host.CreateControl(); }
        p = pages[key] = MainForm.All().First(x => x.Key == key);
        var none = Page.Status;
        Page.Status = delegate { };                                          // not asked for
        try
        {
            host.Controls.Add(p);
            var handle = p.Handle;                                           // or BeginInvoke has nowhere to go
            p.EnsureBuilt();
            ThreadPool.Wait(30);
        }
        finally { Page.Status = none; }
        return p;
    }

    static IEnumerable<Row> Rows(Control c)
    {
        // of those docked to the top the last one is the uppermost
        foreach (Control k in c.Controls) { var r = k as Row; if (r != null) yield return r; else foreach (var x in Rows(k)) yield return x; }
    }

    public static List<Setting> Of(string key)
    {
        string text;
        var names = (Names.TryGetValue(key, out text) ? text : "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).ToDictionary(x => x.Substring(0, x.LastIndexOf('=')), x => x.Substring(x.LastIndexOf('=') + 1));
        var list = new List<Setting>();
        foreach (var row in Rows(Open(key)))
        {
            if (key == "workspaces" && Regex.IsMatch(row.Text, @"^Workspace \d+$")) continue;          // mado workspaces <number>
            string name;
            if (!names.TryGetValue(row.Text, out name) && !names.TryGetValue("*", out name)) name = key == "tray" && row.Hint != null ? Slug(Regex.Replace(row.Hint, @"\.exe\b.*$", "", RegexOptions.IgnoreCase)) : Slug(row.Text);
            if (name == "-" || name == "") continue;
            var controls = row.Controls.Cast<Control>().Where(c => c is Toggle || c is Slider || c is Chooser || c is Picker || c is Input).ToList();
            // the switch is what the row is about; what stands beside it: its model, how much it thinks
            var first = controls.FirstOrDefault(c => c is Toggle) ?? controls.FirstOrDefault();
            foreach (var c in controls)
            {
                string full = c == first ? name : name + (c is Picker ? "-model" : "-thinking");
                for (int i = 2; list.Any(s => s.Name == full); i++) full = name + "-" + i;
                list.Add(new Setting { Name = full, Label = row.Text, Hint = full == "every" ? "In minutes" : row.Hint, Control = c });
            }
        }
        // the switch before what stands beside it
        return list.Select((s, i) => new { s, i }).GroupBy(x => x.s.Control.Parent).SelectMany(g => g.OrderBy(x => x.s.Control is Toggle ? 0 : 1).ThenBy(x => x.s.Control.Left)).Select(x => x.s).ToList();
    }

    // null: done. What the page says comes by Page.Status
    public static string Set(string key, Setting s, string to)
    {
        string wrong = s.Set(to);
        if (wrong != null) return wrong;
        Open(key).Finish();
        ThreadPool.Wait(300);
        return null;
    }
}
