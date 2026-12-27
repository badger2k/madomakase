// RemindSync: keeps the list of tasks here (Remind.cs) and the one on the server (TaskSync.cs) alike. The running helper starts it as a
// process of its own, --remind sync: a few seconds after something changed here, when the popup is opened, and every 15 minutes
// (30 on battery), not during a game. Without a network it tries again after 1, 5, then every 15 minutes.
//
// tasks-sync.json next to the list is what both had in common the last time: { "pair", "list", "tag", "items": [ { "id", "href", "uid",
// "mark", "text", "when", "done" } ], "others": { href: mark } }. So it can be told who changed something: what differs from that. Each of the text,
// the time and "done" for itself; if both changed the same one, the later change counts. "others" are there but not here: done before we
// saw them, or coming again in a way madomakase cannot work out.
//
// Tasks for the AI stay on this PC: nobody else may say what the AI does here, and it would do it on each PC.
// Removing: what is taken out here goes there, and the other way round, but not if the other side changed it since, not what is only
// gone here because it was done a week ago, and not everything at once because a server came back empty.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

static partial class Remind
{
    // how it went, for the widget: "sync" in reminders.json. Pair: this list and tasks-sync.json belong together
    sealed class SyncState { public bool On; public string Error = "", Pair = "", Name = ""; public long At, Tried; public int Fails; }

    static SyncState SyncFrom(object o)
    {
        Func<string, string> at = k => Json.Get(o, k) as string ?? "";
        return new SyncState { On = Json.Bool(Json.Get(o, "on"), false), Error = at("error"), Pair = at("pair"), Name = at("name"), At = (long)Json.Num(Json.Get(o, "at"), 0), Tried = (long)Json.Num(Json.Get(o, "tried"), 0), Fails = Json.Int(Json.Get(o, "fails"), 0) };
    }
    static object SyncTo(SyncState s) { return new Dictionary<string, object> { { "on", s.On }, { "name", s.Name }, { "at", s.At }, { "tried", s.Tried }, { "fails", s.Fails }, { "error", s.Error }, { "pair", s.Pair } }; }

    // when it is time again; after a change it waits a moment, as more may follow
    static long SyncDue(Book b)
    {
        var s = b.Sync;
        if (s.Fails > 0) return s.Tried + (s.Fails == 1 ? 1 : s.Fails == 2 ? 5 : 15) * 60000L;
        long usual = s.Tried + (SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline ? 30 : 15) * 60000L;
        return b.Touched > s.Tried ? Math.Min(usual, b.Touched + 3000) : usual;
    }

    // what the server is told of a task
    static string When(Item i) { return i.Due == 0 ? "" : (i.Due / 1000).ToString(CultureInfo.InvariantCulture) + "|" + i.Repeat + "|" + i.Rule; }
    static string When(Todo t) { return t.Due == 0 ? "" : (t.Due / 1000).ToString(CultureInfo.InvariantCulture) + "|" + t.Repeat + "|" + t.Rule; }
    static string Mark(Item i) { return i.Ai ? "" : i.Text + "\n" + When(i) + "\n" + (i.Done > 0); }

    // one that both have
    sealed class Pair_ { public string Id = "", Href = "", Uid = "", Mark = "", Text = "", When = ""; public bool Done; }

    sealed class Map
    {
        public string Pair = "", List = "", Tag = ""; public List<Pair_> Items = new List<Pair_>(); public Dictionary<string, string> Others = new Dictionary<string, string>();

        public static Map Read()
        {
            var m = new Map();
            object o;
            try { o = Json.ReadFile(TaskSync.MapFile); } catch { return m; }
            Func<object, string, string> at = (x, k) => Json.Get(x, k) as string ?? "";
            m.Pair = at(o, "pair"); m.List = at(o, "list"); m.Tag = at(o, "tag");
            foreach (var x in Json.List(Json.Get(o, "items"))) m.Items.Add(new Pair_ { Id = at(x, "id"), Href = at(x, "href"), Uid = at(x, "uid"), Mark = at(x, "mark"), Text = at(x, "text"), When = at(x, "when"), Done = Json.Bool(Json.Get(x, "done"), false) });
            foreach (var x in Json.Obj(Json.Get(o, "others")) ?? new Dictionary<string, object>()) m.Others[x.Key] = x.Value as string ?? "";
            return m;
        }

        public void Save()
        {
            Json.WriteFile(TaskSync.MapFile, new Dictionary<string, object> { { "pair", Pair }, { "list", List }, { "tag", Tag },
                { "items", Items.Select(i => (object)new Dictionary<string, object> { { "id", i.Id }, { "href", i.Href }, { "uid", i.Uid }, { "mark", i.Mark }, { "text", i.Text }, { "when", i.When }, { "done", i.Done } }).ToList() },
                { "others", Others.ToDictionary(x => x.Key, x => (object)x.Value) } });
        }
    }

    // something to be sent: Now: how the task is here; null: take it out
    sealed class Send_ { public Pair_ Pair; public Item Now; }

    const int Suspicious = 5;                                                         // so many tasks gone at once, with an empty list there

    static int Sync()
    {
        bool mine;
        using (var one = new Mutex(true, @"Local\MadomakaseHelper.TaskSync", out mine))
        {
            if (!mine) return 0;                                                       // that one looks again before it ends
            try
            {
                var c = TaskSync.Load(HelperSettings.Load());
                if (c == null) { Change(b => { if (!b.Sync.On) return false; b.Sync = new SyncState(); return true; }, true); Signal(EventName); return 0; }
                string error = "", tidy = c.Name;
                long began = 0;
                try
                {
                    string secret = Calendar.Secret(TaskSync.Id);
                    if (secret == null) throw new InvalidOperationException("The password is missing: connect it again");
                    var list = new Uri(Calendar.Address(c.List).AbsoluteUri.TrimEnd('/') + "/");
                    string pass = Calendar.Basic(c.User, secret);
                    for (int round = 0; round < 6; round++)
                    {
                        began = Now;
                        bool again = Round(list, pass);
                        if (!again) { bool more = false; Change(b => { more = b.Touched >= began; return false; }, true); again = more; }
                        if (!again) break;
                    }
                }
                // not the message of the network: it may name the server
                catch (Exception e) { error = e is WebException || e is InvalidOperationException ? TaskSync.Explain(e) : e.GetType().Name; if (!(e is WebException)) log(ErrorLog.Add("tasks, sync", e)); }
                Change(b =>
                {
                    b.Sync.On = true; b.Sync.Name = tidy; b.Sync.Error = error; b.Sync.Tried = Math.Max(began, b.Sync.Tried);
                    if (error == "") { b.Sync.At = Now; b.Sync.Fails = 0; } else b.Sync.Fails++;
                    return true;
                }, true);
                Signal(EventName);
                return error == "" ? 0 : 1;
            }
            finally { one.ReleaseMutex(); }
        }
    }

    // true: something was in the way, or changed meanwhile: once more
    static bool Round(Uri list, string pass)
    {
        var map = Map.Read();
        string pair = "";
        Change(b => { pair = b.Sync.Pair; return false; }, true);
        // another list, or the one here was put back from somewhere: as if they met for the first time. Nothing is taken out then
        if (pair == "" || map.Pair != pair || map.List != list.AbsoluteUri) map = new Map { Pair = Guid.NewGuid().ToString("N"), List = list.AbsoluteUri };

        // ---- what is there, and which of it is new
        string tag = TaskSync.Tag(list, pass);
        var there = new Dictionary<string, TaskSync.Found>();                            // all, without their texts
        var fresh = new Dictionary<string, Todo>();                                      // the ones that are not as they were
        bool look = tag == "" || tag != map.Tag;
        if (look)
        {
            foreach (var f in TaskSync.All(list, pass)) there[TaskSync.Same(list, f.Href)] = f;
            if (there.Count == 0 && map.Items.Count(i => !i.Done) >= Suspicious) { map.Items.Clear(); log("the server's list of tasks came back empty: sent anew"); }
            var known = new Dictionary<string, string>(map.Others);
            foreach (var i in map.Items) known[TaskSync.Same(list, i.Href)] = i.Mark;
            string mark;
            var ask = there.Where(x => !known.TryGetValue(x.Key, out mark) || mark == "" || mark != x.Value.Mark).Select(x => x.Value.Href).ToList();
            foreach (var f in TaskSync.Texts(list, pass, ask))
            {
                string key = TaskSync.Same(list, f.Href);
                if (!there.ContainsKey(key)) continue;
                there[key].Mark = f.Mark;
                Todo t = null;
                try { t = Todo.Read(f.Text); } catch (Exception e) { log(ErrorLog.Add("tasks, sync, one that cannot be read", new InvalidDataException(e.GetType().Name))); }
                if (t == null) map.Others[key] = f.Mark; else fresh[key] = t;
            }
        }
        foreach (string gone in map.Others.Keys.Where(k => look && !there.ContainsKey(k)).ToList()) map.Others.Remove(gone);

        // ---- both lists become alike here; what the server does not have yet is noted
        var send = new List<Send_>();
        Change(b =>
        {
            b.Sync.Pair = map.Pair;
            Func<string, Item> item = id => b.Items.FirstOrDefault(i => i.Id == id && !i.Ai);
            var seen = new HashSet<string>();
            foreach (var p in map.Items.ToList())
            {
                string key = TaskSync.Same(list, p.Href);
                seen.Add(key);
                var i = item(p.Id);
                Todo t;
                fresh.TryGetValue(key, out t);
                if (look && !there.ContainsKey(key))
                {
                    // gone there: here, too, unless it changed here since
                    map.Items.Remove(p);
                    if (i != null && i.Text == p.Text && When(i) == p.When && (i.Done > 0) == p.Done) Drop(b, x => x == i);
                    continue;
                }
                if (i == null)
                {
                    // gone here. Changed there since: it comes back. Only tidied up after a week (Look): it stays there
                    bool changed = t != null && !t.Strange && t.Done == 0 && (t.Text != p.Text || When(t) != p.When || p.Done);
                    if (changed || p.Done) { map.Items.Remove(p); seen.Remove(key); if (!changed) { map.Others[key] = there.ContainsKey(key) ? there[key].Mark : p.Mark; seen.Add(key); } }
                    else send.Add(new Send_ { Pair = p });
                    continue;
                }
                if (t != null) { Merge(i, p, t); p.Mark = there[key].Mark; if (t.Uid != "") p.Uid = t.Uid; }
                if (i.Text != p.Text || When(i) != p.When || (i.Done > 0) != p.Done) send.Add(new Send_ { Pair = p, Now = Copy(i) });
            }
            foreach (var x in fresh.Where(x => !seen.Contains(x.Key)))
            {
                var t = x.Value;
                var free = b.Items.Where(i => !i.Ai && !map.Items.Any(p => p.Id == i.Id));
                // ours from before, or the same one written down on both
                var i_ = free.FirstOrDefault(i => i.Id == t.Uid) ?? free.FirstOrDefault(i => i.Done == 0 && t.Done == 0 && i.Text == Short(t) && When(i) == When(t));
                if (i_ == null && (t.Done > 0 || t.Strange || Short(t) == "" || b.Items.Count >= Most)) { map.Others[x.Key] = b.Items.Count >= Most ? "" : there[x.Key].Mark; continue; }
                map.Others.Remove(x.Key);
                var p_ = new Pair_ { Href = there[x.Key].Href, Uid = t.Uid, Mark = there[x.Key].Mark };
                if (i_ == null) b.Items.Add(i_ = new Item { Id = b.Items.Any(i => i.Id == t.Uid) || !IdOk(t.Uid) ? Guid.NewGuid().ToString("N") : t.Uid, Made = Now });
                p_.Id = i_.Id;
                Merge(i_, null, t, p_);
                map.Items.Add(p_);
                if (i_.Text != p_.Text || When(i_) != p_.When || (i_.Done > 0) != p_.Done) send.Add(new Send_ { Pair = p_, Now = Copy(i_) });
            }
            foreach (var i in b.Items.Where(i => !i.Ai && i.Done == 0 && IdOk(i.Id) && !map.Items.Any(p => p.Id == i.Id)))
                send.Add(new Send_ { Pair = new Pair_ { Id = i.Id, Uid = i.Id }, Now = Copy(i) });
            return true;
        }, true);
        map.Save();                                                                   // the list here is as the server's now; what is to be sent still differs
        Signal(EventName);

        // ---- to the server, one after the other
        bool again = false;
        try
        {
            foreach (var s in send)
            {
                var p = s.Pair;
                try
                {
                    if (s.Now == null) { try { TaskSync.Delete(list, pass, p.Href, p.Mark); } catch (WebException e) { if (TaskSync.Code(e) != 404 && TaskSync.Code(e) != 410) throw; } map.Items.Remove(p); continue; }
                    bool new_ = p.Href == "";
                    string href = new_ ? new Uri(list, p.Id + ".ics").AbsolutePath : p.Href, mark = null;
                    Todo t;
                    if (new_) t = Todo.New(p.Uid);
                    else
                    {
                        // changed in the text the server has now; if that is another one than we know, it refuses (If-Match)
                        var f = TaskSync.Get(list, pass, p.Href);
                        t = Todo.Read(f.Text);
                        if (t == null) { again = true; map.Tag = ""; continue; }
                        mark = p.Mark != "" ? p.Mark : f.Mark;
                    }
                    if (new_ || s.Now.Text != p.Text) t.SetText(s.Now.Text);
                    if (new_ || When(s.Now) != p.When) t.SetWhen(s.Now.Due, s.Now.Repeat, s.Now.Rule, s.Now.First);
                    if (!new_ && (s.Now.Done > 0) != p.Done) t.SetDone(s.Now.Done);
                    p.Mark = TaskSync.Put(list, pass, href, t.Write(s.Now.Edited > 0 ? s.Now.Edited : Now), mark);
                    p.Href = href; p.Text = s.Now.Text; p.When = When(s.Now); p.Done = s.Now.Done > 0;
                    if (new_) map.Items.Add(p);
                }
                catch (WebException e)
                {
                    int code = TaskSync.Code(e);
                    if (code != 404 && code != 409 && code != 410 && code != 412) throw;
                    again = true;                                                         // somebody else was faster
                }
            }
            map.Tag = again ? "" : tag;
        }
        finally { map.Save(); }
        return again;
    }

    static string Short(Todo t) { return t.Text.Length > Longest ? t.Text.Substring(0, Longest).Trim() : t.Text; }
    static Item Copy(Item i) { return new Item { Id = i.Id, Text = i.Text, Due = i.Due, Repeat = i.Repeat, Rule = i.Rule, First = i.First, Done = i.Done, Edited = i.Edited }; }

    // The task here gets what changed there. was: what both had, null: they meet for the first time. Afterwards "both" is what the server has.
    static void Merge(Item i, Pair_ was, Todo t, Pair_ both = null)
    {
        both = both ?? was;
        bool first = was == null, later = t.Changed > i.Edited;
        string text = Short(t) != "" ? Short(t) : i.Text, when = When(t);                 // without a title there: ours stays
        bool done = t.Done > 0, new_ = i.Text == "";
        // theirs: only they changed it, or both did and they later
        Func<bool, bool, bool> theirs = (here, there) => there && (!here || later) || new_;
        if (i.Text != text && theirs(first || i.Text != was.Text, first || text != was.Text)) i.Text = text;
        if (When(i) != when && !t.Strange && theirs(first || When(i) != was.When, first || when != was.When))
        {
            var before = i.First;
            i.Due = t.Due; i.Repeat = t.Repeat; i.Rule = t.Rule; i.First = "";
            if (i.Repeat != "" || i.Rule != "") i.First = Begin(t, before);
            i.Fresh();
            if (i.Due > 0 && i.Due < Now - Late) i.Rang = true;                         // over already: it is shown, but does not ring any more
        }
        if ((i.Done > 0) != done && theirs(first || (i.Done > 0) != was.Done, first || done != was.Done)) { i.Done = done ? t.Done : 0; i.Offline = i.Held = false; }
        both.Text = text; both.When = t.Strange ? When(i) : when; both.Done = done;
    }

    // When one that comes again was meant for: what we wrote there, if it is still true or only went on to one of its next times
    static string Begin(Todo t, string before)
    {
        var due = Local(t.Due);
        DateTime first;
        foreach (string s in new[] { t.First, before })
            if (DateTime.TryParseExact(s, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out first) && (s == t.First && !t.Moved || t.Rule == "" && first <= due && first.Hour == due.Hour && first.Minute == due.Minute && Fits(due.Date, first, t.Repeat))) return s;
        return due.ToString(Stamp, CultureInfo.InvariantCulture);
    }
}
