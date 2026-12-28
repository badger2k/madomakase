// NoticesPage: Settings > Notifications: who shows them, silent mode, and the apps (Notices.cs does the work).
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Threading;

sealed class NoticesPage : Page
{
    public NoticesPage() : base("notifications", "Notifications", JustBar.On ? "Those of madomakase: tasks, events, answers of the AI. Windows shows the others itself." : "Who shows the notifications of Windows and your apps, and which ones.") { }

    Picker who;

    protected override void Build()
    {
        var s = HelperSettings.Load();
        who = new Picker(Theme.Px(200)) { Value = Notices.Mode(s), Options = new List<Option> {
            new Option { Id = "windows", Name = "Microsoft Windows" }, new Option { Id = "own", Name = "madomakase" }, new Option { Id = "off", Name = Lang.X("Nobody") } } };
        who.Changed += SetMode;
        if (JustBar.HasRow("notifications", "Shown by")) Body.Add(new Row("Shown by", "madomakase: popups below the bar and a list on it, and Windows' own popups and sounds are off. Alarms still ring. Nobody: Windows throws them away", who), 0);

        var silent = new Toggle { Checked = Notices.Silent(s) };
        silent.Changed += on => Safe(() => Notices.SetSilent(on));
        Body.Add(new Row("Silent", "No popups; new ones are only in the list on the bar. The same switch as Do not disturb in Windows", silent), 0);
        // switched in Windows, or on the bar, while this page is open
        var watch = new FileWatch(HelperSettings.FilePath, SynchronizationContext.Current, delegate { if (!IsDisposed) { silent.Checked = Notices.Silent(HelperSettings.Load()); silent.Invalidate(); } });
        Disposed += delegate { watch.Dispose(); };

        var sound = new Toggle { Checked = Notices.Sounds(s) };
        sound.Changed += on => Safe(() => Notices.Change(d => d["sound"] = on));
        Body.Add(new Row("Sound", "With the popups of madomakase. Which one and how loud: Settings > Sound", sound), 0);

        var time = new Slider { Width = Theme.Px(220), Min = 2, Max = 30, Value = Notices.Seconds(s), Suffix = " s" };
        time.Committed += v => Safe(() => Notices.Change(d => d["seconds"] = v));
        Body.Add(new Row("How long a popup stays", JustBar.On ? "It waits while the mouse is on it" : "It waits while the mouse is on it. Alarms and reminders that Windows keeps stay until you answer them", time), 0);
        if (JustBar.On) return;

        Body.Add(new Heading("Apps", "Off: no popup, and not in the list on the bar. Apps appear here once they have sent something"), 0);
        var blocked = Notices.Blocked(s);
        var apps = Notices.Apps();
        foreach (var a in apps)
        {
            string id = a.Id;
            var on = new Toggle { Checked = !blocked.Contains(id) };
            on.Changed += show => Safe(() => Notices.Block(id, !show));
            Body.Add(new Row(a.Name, null, on), 0);
        }
        if (apps.Count == 0) Body.Add(new Row("No app has sent anything yet", null), 0);
    }

    void Safe(Action a) { try { a(); } catch (Exception e) { Fail(e.Message); } }

    void SetMode(string mode)
    {
        who.Enabled = false;
        Say("Changing the notifications...");
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = null;
            try
            {
                Notices.SetMode(mode);
                // the popups come from the bell on the bar
                var bell = Features.All.Find(f => f.Widget == "notifications");
                if (mode == "own" && !Features.IsOn(bell)) Features.Set(bell, true);
            }
            catch (Exception e) { error = e.Message; }
            try
            {
                BeginInvoke((Action)delegate
                {
                    who.Enabled = true;
                    who.Value = Notices.Mode(HelperSettings.Load());
                    if (error != null) Fail(error); else Say(mode == "own" ? "Notifications come from madomakase now" : mode == "windows" ? "Notifications come from Windows now" : "Notifications are off");
                });
            }
            catch { }
        });
    }
}
