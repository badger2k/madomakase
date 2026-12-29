// CalendarPage: Settings > Calendar: what the calendar on the bar shows, with a click on the time or the date (Calendar.cs). Calendars are
// connected and removed in Settings > Sync Devices (SyncPage.cs), so that there is one place for it. Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

sealed class CalendarPage : Page
{
    public CalendarPage() : base("calendar", "Calendar", "What you see with a click on the time or the date on the bar.") { }

    protected override void Build() { Render(); }
    // something may have been connected or removed meanwhile
    public override void Shown() { if (seen != Now()) Render(); }
    string seen;
    static string Now() { return string.Join("|", Calendar.All(HelperSettings.Load()).Select(a => a.Id + " " + string.Join(",", a.Off))) + "|" + Calendar.TasksToo + "|" + Contacts.Used + Contacts.Birthdays + "|" + (Calendar.WorkThere ? Calendar.SaidWork : "") + "|" + Calendar.MyWork().Write() + "|" + string.Join(",", Calendar.MyWork().Taken.Select(o => o.From + o.Name)); }

    void Render()
    {
        seen = Now();
        Body.SuspendLayout();
        Body.Clear();
        var all = Calendar.All(HelperSettings.Load());
        Dictionary<string, object> read = null;
        try { read = Json.ReadFile(Calendar.File_); } catch { }
        Body.Add(new Heading("On the bar", null), 0);
        foreach (var each in all) Show(each, all, Json.List(Json.Get(read, "accounts")).FirstOrDefault(o => Json.Get(o, "id") as string == each.Id));
        var tasks = new Toggle { Checked = Calendar.TasksToo };
        tasks.Changed += on =>
        {
            try { Calendar.TasksToo = on; BarConfig.Write(); seen = Now(); Say("Saved"); } catch (Exception e) { Fail(e.Message); }
        };
        Body.Add(new Row("Tasks in the calendar", "The tasks with a time on their days, to tick off there. Only while the Tasks widget is on the bar", tasks), 0);

        if (Contacts.Used)
        {
            var born = new Toggle { Checked = Contacts.Birthdays };
            born.Changed += on => { try { Contacts.Birthdays = on; BarConfig.Write(); seen = Now(); Say("Saved"); } catch (Exception e) { Fail(e.Message); } };
            Body.Add(new Row("Birthdays of your contacts", "On their days in the calendar, with the age if the contact has the year", born), 0);
        }

        Body.Add(new Heading("Connect a calendar", "In Settings > Sync Devices, where you also take one out again"), 0);
        if (!all.Any(a => a.Mine)) Body.Add(new Row("A calendar of your own", "The same on all your PCs and on your phone, without any service on the internet. You write events right on the bar", Go("Set up", "", "Set up")), 0);
        Body.Add(new Row("A calendar of the internet", "Google, iCloud, Outlook, Nextcloud, holidays ... only to read", Go("Connect", "web", "From")), 0);

        Working();
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
    }

    // ---------------------------------------------------------------- the working time (WorkTime.cs)
    static readonly string[] WeekDays = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
    List<int[]>[] before;                                                              // the hours that were there when somebody switched them off
    string dayOff = "";

    // false: it could not be saved. again: rows come or go
    bool Keep(WorkTime w, string said, bool again)
    {
        try { Calendar.SetWork(w); BarConfig.Write(); } catch (Exception e) { Fail(e.Message); return false; }
        seen = Now();
        if (again) Render();
        Say(said);
        return true;
    }

    void Working()
    {
        Body.Add(new Heading("Working hours and holidays", "The calendar shades the rest and shows the holidays with their name"), 0);
        if (Calendar.WorkThere) { Body.Add(new Row("Set by your server", "Its page Working time says when you work and which days are off"), 0); return; }
        var w = Calendar.MyWork();
        List<int[]>[] days;
        bool set = w.Hours.TryGetValue("", out days);
        var on = new Toggle { Checked = set };
        on.Changed += yes =>
        {
            var x = Calendar.MyWork();
            if (!yes) { x.Hours.TryGetValue("", out before); x.Hours.Remove(""); }
            else x.Hours[""] = before ?? Enumerable.Range(0, 7).Select(i => i == 0 || i == 6 ? new List<int[]>() : new List<int[]> { new[] { 540, 1020 } }).ToArray();
            Keep(x, "Saved", true);
        };
        Body.Add(new Row("Working hours", set ? "For example 8-12, 13-17. A day without hours is free" : "For each day of the week", on), 0);
        if (set) for (int i = 0; i < 7; i++) Hours(i, days[(i + 1) % 7]);

        var land = new Picker(Theme.Px(260)) { Value = w.Land == "" ? "none" : w.Land,
            Options = new[] { new Option { Id = "none", Name = Lang.X("None"), Hint = "" } }.Concat(WorkTime.Lands.Select(l => new Option { Id = l[0], Name = WorkTime.LandName(l[0]), Hint = "" })).ToList() };
        land.Changed += id =>
        {
            var x = Calendar.MyWork();
            x.Land = id == "none" ? "" : id;
            x.Parts.Clear();
            if (id == "DE-BY") x.Parts.Add("assumption");                              // in most towns, Munich among them
            Keep(x, "Saved", true);
        };
        Body.Add(new Row("Public holidays", "Of one German state, worked out on this PC for every year", land), 0);
        foreach (string one in WorkTime.PartsOf(w.Land))
        {
            string part = one;
            var t = new Toggle { Checked = w.Parts.Contains(part) };
            t.Changed += yes => { var x = Calendar.MyWork(); if (yes) x.Parts.Add(part); else x.Parts.Remove(part); Keep(x, "Saved", true); };
            Body.Add(new Row(part == "assumption" ? "Assumption Day, 15 August" : part == "peace" ? "Peace Festival, 8 August" : "Corpus Christi",
                part == "assumption" ? "In most towns of Bavaria, but not in all" : part == "peace" ? "Only in the city of Augsburg" : "Only in some towns of this state", t), 0);
        }
        Abroad();
        foreach (var one in w.Closed.OrderBy(o => o.From, StringComparer.Ordinal))
        {
            var o = one;
            var away = new Btn("Remove", false) { Width = Theme.Px(110) };
            away.Pressed += delegate { var x = Calendar.MyWork(); x.Closed.RemoveAll(c => c.From == o.From && c.To == o.To && c.Name == o.Name); Keep(x, "Removed", true); };
            Body.Add(new Row(o.Name, Span(o), away), 0);
        }
        var line = new Input(Theme.Px(260), false) { Text = dayOff };
        line.Box.MaxLength = 100;
        line.Box.TextChanged += delegate { dayOff = line.Text; };
        line.Box.KeyDown += (s, e) => { if (e.KeyCode != Keys.Enter) return; e.SuppressKeyPress = true; AddOff(); };
        var add = new Btn("Add", false) { Width = Theme.Px(110) };
        add.Pressed += delegate { AddOff(); };
        Body.Add(new Row("Add a day off", "Name and date, for example: Company holiday 2.8. - 13.8. Or: Christmas Eve 24.12. every year", line, add), 0);

        if (w.Land == "" && w.Closed.Count + w.Taken.Count == 0) return;
        var skip = new Toggle { Checked = w.Skip };
        skip.Changed += yes => { var x = Calendar.MyWork(); x.Skip = yes; Keep(x, "Saved", false); };
        Body.Add(new Row("Repeating events leave them out", string.Format(Lang.X("Events on working days are not entered on these days, {0} years ahead. For events you make from now on"), Series.Ahead), skip), 0);
        var next = w.In(DateTime.Today.Year).Concat(w.In(DateTime.Today.Year + 1)).Where(x => x.Item2 >= DateTime.Today && x.Item1 < DateTime.Today.AddYears(1)).ToList();
        Body.Add(new Note(Lang.X("In the next twelve months:") + " " + string.Join("; ", next.Select(x => Short(x.Item1) + (x.Item2 > x.Item1 ? " - " + Short(x.Item2) : "") + " " + x.Item3)), Math.Min(6, 1 + next.Count / 3)), 0);
    }

    // The holidays of any country, from .ics files (HolidayFile.cs)
    bool choosing;
    void Abroad()
    {
        const string row = "Holidays of another country";
        var h = HolidayFile.Load();
        var take = new Btn("Import", false) { Width = Theme.Px(120) };
        take.Pressed += delegate
        {
            string[] files;
            using (var d = new OpenFileDialog { Filter = Lang.X("Calendars") + "|*.ics;*.zip", Multiselect = true }) { if (d.ShowDialog(FindForm()) != DialogResult.OK) return; files = d.FileNames; }
            Holidays(() => { choosing = false; return string.Format(Lang.X("Taken over: {0} days"), HolidayFile.Import(files).Free.Count()); });
        };
        if (h == null) { Body.Add(new Row(row, "From an .ics file, as websites with holidays and other calendars give one. For several years choose several files at once", take), 0); return; }
        var which = new Btn(choosing ? "Close" : "Choose", false) { Width = Theme.Px(110) };
        which.Pressed += delegate { choosing = !choosing; Render(); };
        var away = new Btn("Remove", false) { Width = Theme.Px(110) };
        away.Pressed += delegate { Holidays(() => { HolidayFile.Forget(); return Lang.X("Removed"); }); };
        Body.Add(new Row(row, h.Name + ". " + (h.Last < DateTime.Today ? Lang.X("They are over: import a file for this year") : string.Format(Lang.X("Until {0}. A new file takes their place"), Short(h.Last))), which, take, away), 0);
        if (choosing) foreach (string one in h.Names)
        {
            string name = one;
            var days = h.Days.Where(d => d.Value == name).ToList();
            var t = new Toggle { Checked = !h.Off.Contains(name) };
            t.Changed += yes => Holidays(() => { var x = HolidayFile.Load(); if (x != null) { if (yes) x.Off.Remove(name); else x.Off.Add(name); x.Save(); } return Lang.X("Saved"); });
            Body.Add(new Row(name, Short((days.Any(d => d.Key >= DateTime.Today) ? days.First(d => d.Key >= DateTime.Today) : days.Last()).Key), t), 0);
        }
    }
    void Holidays(Func<string> what)
    {
        string said;
        try { said = what(); BarConfig.Write(); }
        catch (Exception e) { if (!(e is InvalidOperationException) && !(e is System.IO.IOException) && !(e is UnauthorizedAccessException)) throw; Fail(e.Message); return; }
        seen = Now();
        Render();
        Say(said);
    }

    static string Short(DateTime d) { return d.ToString("ddd ", CultureInfo.CurrentCulture) + d.ToString("d", CultureInfo.CurrentCulture); }

    void Hours(int day, List<int[]> spans)
    {
        string was = WorkTime.Shown(spans);
        var f = new Input(Theme.Px(260), false) { Text = was };
        f.Box.MaxLength = 60;
        Action keep = delegate
        {
            if (f.Text.Trim() == was) return;
            var to = WorkTime.Spans(f.Text);
            if (to == null) { Fail(string.Format(Lang.X("{0}: please type the hours like this: 8-12, 13-17"), Lang.X(WeekDays[day]))); return; }
            var x = Calendar.MyWork();
            if (!x.Hours.ContainsKey("")) return;                                      // switched off with the same click
            // days that are alike share one list
            x.Hours[""] = x.Hours[""].Select((d, i) => i == (day + 1) % 7 ? to : d).ToArray();
            if (Keep(x, "Saved", false)) f.Text = was = WorkTime.Shown(to);
        };
        f.Box.Leave += delegate { keep(); };
        f.Box.KeyDown += (s, e) => { if (e.KeyCode != Keys.Enter) return; e.SuppressKeyPress = true; keep(); };
        Body.Add(new Row(WeekDays[day], null, f), 0);
    }

    static string Span(WorkTime.Off o)
    {
        Func<string, DateTime> day = s => DateTime.ParseExact(s.Replace("*", "2028"), "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return o.Yearly ? string.Format(Lang.X("{0}, every year"), day(o.From).ToString("m", CultureInfo.CurrentCulture)) : Short(day(o.From)) + (o.To == o.From ? "" : " - " + Short(day(o.To)));
    }

    // the line is read as in the calendar: "Company holiday 2.8. - 13.8.", "Christmas Eve 24.12. every year"
    internal static WorkTime.Off ReadOff(string line, DateTime now)
    {
        var r = CalendarEdit.Read(line, now, null);
        if (!r.Said || !r.Day || r.Kind != "" && r.Kind != "yearly") throw new InvalidOperationException("Type a name and a date, for example: Company holiday 2.8. - 13.8.");
        if (r.Title == "") throw new InvalidOperationException("Type the name first");
        if (!WorkTime.NameOk(r.Title)) throw new InvalidOperationException("That name does not work");
        bool yearly = r.Kind == "yearly";
        Func<DateTime, string> key = d => (yearly ? "*" : d.ToString("yyyy", CultureInfo.InvariantCulture)) + d.ToString("-MM-dd", CultureInfo.InvariantCulture);
        var o = new WorkTime.Off { From = key(r.Start), To = key(r.End.AddDays(-1)), Name = r.Title };
        if (yearly && o.To != o.From) throw new InvalidOperationException("Only a single day can be off every year");
        if (!WorkTime.Right(o)) throw new InvalidOperationException("It ends before it begins, or lasts longer than three months");
        return o;
    }
    void AddOff()
    {
        try
        {
            var o = ReadOff(dayOff, DateTime.Now);
            var x = Calendar.MyWork();
            if (x.Closed.Any(c => c.From == o.From && c.To == o.To && c.Name == o.Name)) throw new InvalidOperationException("That one is there already");
            if (x.Closed.Count >= WorkTime.MostClosed) throw new InvalidOperationException("These are too many. Remove some that are over");
            x.Closed.Add(o);
            string line = dayOff; dayOff = "";
            if (!Keep(x, "Added", true)) dayOff = line;
        }
        catch (InvalidOperationException e) { Fail(e.Message); }
    }

    Btn Go(string text, string guide, string row)
    {
        var b = new Btn(text, false) { Width = Theme.Px(130) };
        b.Pressed += delegate { var m = FindForm() as MainForm; if (m == null) return; SyncPage.Start = guide; m.Go("sync", row); };
        return b;
    }

    void Show(Calendar.Account x, List<Calendar.Account> all, object read)
    {
        string error = Json.Get(read, "error") as string ?? "";
        if (x.Mine) { Body.Add(new Row("Your calendar", error != "" ? error : read == null ? "Not read yet" : "On your server, for all your devices. Click the time or the date on the bar to write events"), 0); return; }
        var parts = Json.List(Json.Get(read, "calendars")).Where(o => Json.Get(o, "id") is string).ToList();
        if (error != "" || read == null || x.Kind == "ics" || parts.Count == 0)
            Body.Add(new Row(x.Name, error != "" ? error : read == null ? "Not read yet" : string.Format(Lang.X("{0} events, last month up to in half a year"), Json.List(Json.Get(read, "events")).Count)), 0);
        if (x.Kind == "ics") return;
        foreach (var o in parts)
        {
            string id = (string)Json.Get(o, "id");
            var t = new Toggle { Checked = !x.Off.Contains(id) };
            t.Changed += on =>
            {
                if (on) x.Off.Remove(id); else if (!x.Off.Contains(id)) x.Off.Add(id);
                try { Calendar.Save(all); } catch (Exception e) { Fail(e.Message); return; }
                // a server can take its time
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string wrong = null;
                    try { Calendar.Sync(true); } catch (Exception e) { wrong = Calendar.Explain(e); }
                    try { BeginInvoke((Action)delegate { if (wrong != null) Fail(wrong); else Say("Saved"); }); } catch (InvalidOperationException) { }
                });
            };
            Body.Add(new Row(Json.Get(o, "name") as string ?? id, x.Name, t), 0);
        }
    }
}
