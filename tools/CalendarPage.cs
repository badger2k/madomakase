// CalendarPage: Settings > Calendar: what the calendar on the bar shows, with a click on the time or the date (Calendar.cs). Calendars are
// connected and removed in Settings > Sync Devices (SyncPage.cs), so that there is one place for it. Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

sealed class CalendarPage : Page
{
    public CalendarPage() : base("calendar", "Calendar", "What you see with a click on the time or the date on the bar.") { }

    protected override void Build() { Render(); }
    // something may have been connected or removed meanwhile
    public override void Shown() { if (seen != Now()) Render(); }
    string seen;
    static string Now() { return string.Join("|", Calendar.All(HelperSettings.Load()).Select(a => a.Id + " " + string.Join(",", a.Off))) + "|" + Calendar.TasksToo + "|" + Contacts.Used + Contacts.Birthdays; }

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
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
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
