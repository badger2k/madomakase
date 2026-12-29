// RemindSync: keeps the list of tasks here (Remind.cs) and the one on the server (TaskSync.cs) alike. The running helper starts it as a
// process of its own, --remind sync: a few seconds after something changed here, when the popup is opened, and every 15 minutes
// (30 on battery), not during a game. Without a network it tries again after 1, 5, then every 15 minutes.
//
// tasks-sync.json next to the list is what both had in common the last time: { "pair", "list", "tag", "items": [ { "id", "href", "uid",
// "mark", "text", "when", "done" } ], "others": { href: mark } }. So it can be told who changed something: what differs from that. Each of the text,
// the time and "done" for itself; if both changed the same one, the later change counts. "others" are there but not here: done before we
// saw them, or coming again in a way madomakase cannot work out.
//
// Tasks for the AI stay on this PC, or are on a list of their own there (Settings > Sync Devices, "ai" in TaskSync.cs). One PC does those
// ("here"), whoever wrote them; the answer goes into the notes of the task, below what somebody wrote there. On the others ("there") they are
// only shown ("away"). Whoever can write to that list could tell the AI what to do, so a task whose words came from there is marked ("far"):
// for it the AI only has the web, no files and no commands (AiLaunch.cs), unless Settings > Sync Devices allows what the sandbox does, and MostFar of them start in an hour. The PC that does them asks
// the server each minute whether that list has changed (Peek), as a server cannot say so by itself. It has a map of its own, tasks-sync-ai.json.
// In a team (Team.cs) there is a list for each one's work as well, all of them alike here: "who" says whose a task is. Only one's own ring.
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
    // Ai: as in TaskSync.cs; Twice: when another PC was seen that does the tasks for the AI, too
    sealed class SyncState { public bool On, Files; public string Error = "", Pair = "", PairAi = "", Name = "", Ai = ""; public long At, Tried, Twice; public int Fails; public Dictionary<string, string> PairWork = new Dictionary<string, string>(); }

    static SyncState SyncFrom(object o)
    {
        Func<string, string> at = k => Json.Get(o, k) as string ?? "";
        var s = new SyncState { On = Json.Bool(Json.Get(o, "on"), false), Error = at("error"), Pair = at("pair"), PairAi = at("pair_ai"), Name = at("name"), Ai = at("ai"), Files = Json.Bool(Json.Get(o, "files"), false), Twice = (long)Json.Num(Json.Get(o, "twice"), 0), At = (long)Json.Num(Json.Get(o, "at"), 0), Tried = (long)Json.Num(Json.Get(o, "tried"), 0), Fails = Json.Int(Json.Get(o, "fails"), 0) };
        foreach (var p in Json.Obj(Json.Get(o, "pair_work")) ?? new Dictionary<string, object>()) s.PairWork[p.Key] = p.Value as string ?? "";
        return s;
    }
    static object SyncTo(SyncState s) { return new Dictionary<string, object> { { "on", s.On }, { "name", s.Name }, { "at", s.At }, { "tried", s.Tried }, { "fails", s.Fails }, { "error", s.Error }, { "pair", s.Pair }, { "ai", s.Ai }, { "files", s.Files }, { "pair_ai", s.PairAi }, { "twice", s.Twice }, { "pair_work", s.PairWork.ToDictionary(p => p.Key, p => (object)p.Value) } }; }

    // when it is time again; after a change it waits a moment, as more may follow
    static long SyncDue(Book b)
    {
        var s = b.Sync;
        if (s.Fails > 0) return s.Tried + (s.Fails == 1 ? 1 : s.Fails == 2 ? 5 : 15) * 60000L;
        long usual = s.Tried + (SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline ? 30 : 15) * 60000L;
        return b.Touched > s.Tried ? Math.Min(usual, b.Touched + 3000) : usual;
    }

    // when to ask whether the list for the AI has changed; 0: not at all. Where another PC does them only while an answer is waited for
    static long peeked;
    static int peeking;
    static long PeekDue(Book b, long now)
    {
        if (!b.Sync.On || b.Sync.Ai == "" || b.Sync.Fails > 0) return 0;
        if (b.Sync.Ai == "there" && !b.Items.Any(i => i.Away && i.Done == 0 && i.State == "" && i.Due <= now && i.Due > now - 15 * 60000)) return 0;
        long last = Math.Min(now, Math.Max(Interlocked.Read(ref peeked), b.Sync.Tried));
        return last + (b.Sync.Ai == "here" && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline ? 5 : 1) * 60000L;
    }

    // One small question to the server, in the running helper: a program of its own each minute would take more
    static void Peek()
    {
        if (Interlocked.Exchange(ref peeking, 1) == 1) return;
        try
        {
            var c = TaskSync.Load(HelperSettings.Load());
            string secret = c == null || c.Ai == "" ? null : Calendar.Secret(TaskSync.Id);
            if (secret == null) return;
            string tag = TaskSync.Tag(new Uri(Calendar.Address(c.AiList).AbsoluteUri.TrimEnd('/') + "/"), Calendar.Basic(c.User, secret));
            bool changed = false;
            // a server that has no such mark: it takes the whole look, so not each minute
            Change(b => { changed = b.Sync.On && (tag == "" ? Now - b.Sync.Tried > 5 * 60000 : tag != Map.Read(true).Tag); if (changed) b.Sync.Tried = 0; return changed; }, true);
            if (changed) Look();
        }
        catch (WebException) { }                                                       // the next whole look says what is wrong
        catch (Exception e) { log(ErrorLog.Add("tasks, sync", e)); }
        finally { Interlocked.Exchange(ref peeking, 0); }
    }

    // what the server is told of a task
    static string When(Item i) { return i.Due == 0 || i.Free ? "" : (i.Due / 1000).ToString(CultureInfo.InvariantCulture) + "|" + i.Repeat + "|" + i.Rule; }
    static string When(Todo t) { return t.Due == 0 ? "" : (t.Due / 1000).ToString(CultureInfo.InvariantCulture) + "|" + t.Repeat + "|" + t.Rule; }
    static string Mark(Item i, bool aiToo) { return i.Note || i.Ai && !aiToo ? "" : i.Text + "\n" + When(i) + "\n" + (i.Done > 0) + "\n" + Said(i); }
    // the answer that the server has to know, if this PC does the tasks for the AI
    static string Said(Item i) { return i.Ai && !i.Away && i.At > 0 && (i.State == "done" || i.State == "failed") ? i.State + "|" + i.At.ToString(CultureInfo.InvariantCulture) : ""; }

    // one that both have
    sealed class Pair_ { public string Id = "", Href = "", Uid = "", Mark = "", Text = "", When = "", Said = ""; public bool Done; }

    sealed class Map
    {
        public string Pair = "", List = "", Tag = ""; public List<Pair_> Items = new List<Pair_>(); public Dictionary<string, string> Others = new Dictionary<string, string>();

        bool ai; string who;
        string File_ { get { return who == "" ? TaskSync.MapFile(ai) : TaskSync.WorkMap(who); } }

        public static Map Read(bool ai, string who = "")
        {
            var m = new Map { ai = ai, who = who };
            object o;
            try { o = Json.ReadFile(m.File_); } catch { return m; }
            Func<object, string, string> at = (x, k) => Json.Get(x, k) as string ?? "";
            m.Pair = at(o, "pair"); m.List = at(o, "list"); m.Tag = at(o, "tag");
            foreach (var x in Json.List(Json.Get(o, "items"))) m.Items.Add(new Pair_ { Id = at(x, "id"), Href = at(x, "href"), Uid = at(x, "uid"), Mark = at(x, "mark"), Text = at(x, "text"), When = at(x, "when"), Said = at(x, "said"), Done = Json.Bool(Json.Get(x, "done"), false) });
            foreach (var x in Json.Obj(Json.Get(o, "others")) ?? new Dictionary<string, object>()) m.Others[x.Key] = x.Value as string ?? "";
            return m;
        }

        public static Map New(bool ai, string who, string list) { return new Map { ai = ai, who = who, Pair = Guid.NewGuid().ToString("N"), List = list }; }

        public void Save()
        {
            Json.WriteFile(File_, new Dictionary<string, object> { { "pair", Pair }, { "list", List }, { "tag", Tag },
                { "items", Items.Select(i => (object)new Dictionary<string, object> { { "id", i.Id }, { "href", i.Href }, { "uid", i.Uid }, { "mark", i.Mark }, { "text", i.Text }, { "when", i.When }, { "done", i.Done }, { "said", i.Said } }).ToList() },
                { "others", Others.ToDictionary(x => x.Key, x => (object)x.Value) } });
        }
    }

    // something to be sent: Now: how the task is here; null: take it out
    sealed class Send_ { public Pair_ Pair; public Item Now; }

    const int Suspicious = 5;                                                         // so many tasks gone at once, with an empty list there

    static int Sync()
    {
        using (var one = new Mutex(false, @"Local\MadomakaseHelper.TaskSync"))
        {
            bool mine;
            try { mine = one.WaitOne(60000); } catch (AbandonedMutexException) { mine = true; }
            if (!mine) return 0;                                                       // it has the list of a server that takes its time
            try
            {
                var c = TaskSync.Load(HelperSettings.Load());
                if (c == null) { Change(b => { if (!b.Sync.On) return false; b.Sync = new SyncState(); Alone(b, null); return true; }, true); Signal(EventName); return 0; }
                string error = "", tidy = c.Name;
                long began = 0;
                ended.Clear();
                Change(b =>
                {
                    b.Sync.Ai = c.Ai; b.Sync.Files = AiLaunch.FilesFor(c);
                    // whoever does them from now on. Switched off: those of the other PC wait for a click
                    if (c.Ai != "") foreach (var i in b.Items.Where(i => i.Ai && i.Done == 0 && i.State != "asking")) i.Away = c.Ai == "there";
                    return true;
                }, true);
                try
                {
                    string secret = Calendar.Secret(TaskSync.Id);
                    if (secret == null) throw new InvalidOperationException("The password is missing: connect it again");
                    Func<string, Uri> at = a => new Uri(Calendar.Address(a).AbsoluteUri.TrimEnd('/') + "/");
                    Uri list = at(c.List), listAi = c.Ai == "" ? null : at(c.AiList);
                    string pass = Calendar.Basic(c.User, secret);
                    for (int round = 0; round < 6; round++)
                    {
                        began = Now;
                        bool again = Round(list, pass, null);
                        if (listAi != null)
                            try { again |= Round(listAi, pass, c); }
                            catch (WebException e) { if (TaskSync.Code(e) == 404 || TaskSync.Code(e) == 410) throw new InvalidOperationException("The list for the AI is no longer on the server. Choose again who does those tasks: Settings > Sync Devices"); throw; }
                        again |= Work(c, pass, round == 0);
                        if (!again) { bool more = false; Change(b => { more = b.Touched >= began; return false; }, true); again = more; }
                        if (!again) break;
                    }
                }
                // not the message of the network: it may name the server
                catch (Exception e) { error = e is WebException || e is InvalidOperationException ? TaskSync.Explain(e) : e.GetType().Name; if (!(e is WebException)) log(ErrorLog.Add("tasks, sync", e)); }
                if (error == "") try { TaskSync.Loosen(c); } catch (IOException) { }                      // the next time then
                Change(b =>
                {
                    b.Sync.On = true; b.Sync.Name = tidy; b.Sync.Error = error; b.Sync.Tried = Math.Max(began, b.Sync.Tried);
                    if (error == "") { b.Sync.At = Now; b.Sync.Fails = 0; } else b.Sync.Fails++;
                    if (error == "" && c.Ai == "here" && b.Sync.Twice > Now - 3600000) b.Sync.Error = "Another PC does the tasks for the AI, too. Only one should: Settings > Sync Devices";
                    return true;
                }, true);
                foreach (string id in ended) Signal(StopName(id));
                Signal(EventName);
                return error == "" ? 0 : 1;
            }
            finally { one.ReleaseMutex(); }
        }
    }

    // No team any more, or somebody left it: the tasks of the others go, one's own stay as private ones. With the parts for the server switched
    // off (MadoServer.cs) all of them go: they are on the server, and would be there twice when it is on again
    static void Alone(Book b, Team t)
    {
        if (!MadoServer.On) { t = null; Drop(b, i => i.Who != ""); }
        Drop(b, i => i.Who != "" && i.Who != b.Me && (t == null || t.With(i.Who) == null));
        if (t == null || t.Me == null) { foreach (var i in b.Items) i.Who = i.From = ""; b.Me = ""; }
        foreach (string gone in b.Sync.PairWork.Keys.Where(k => t == null || t.With(k) == null).ToList()) { b.Sync.PairWork.Remove(gone); try { File.Delete(TaskSync.WorkMap(gone)); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    // the work of everybody in the team
    static bool Work(TaskSync.Connection c, string pass, bool first)
    {
        var t = first ? Team.Fresh(c, pass) : Team.Load();
        Change(b => { Alone(b, t); if (t != null && t.Me != null) b.Me = t.Me.Login; return true; }, true);
        bool again = false;
        if (t == null) return false;
        foreach (var p in t.People)
        {
            Uri list = TaskSync.Folder(p.Tasks);
            // nothing new here, and none of the colleagues' lists changed there: one small question each
            try { again |= Round(list, pass, null, p.Login); }
            catch (WebException e)
            {
                int code = TaskSync.Code(e);
                if (code != 403 && code != 404 && code != 410) throw;
                if (Team.Fresh(c, pass, true) == null) return false;                       // somebody has just left the team
            }
        }
        return again;
    }

    // true: something was in the way, or changed meanwhile: once more
    // who: whose work it is; "": the private ones. c: this is the list for the AI; null: the one for people
    static bool Round(Uri list, string pass, TaskSync.Connection c, string who = "")
    {
        bool ai = c != null, here = ai && c.Ai == "here";
        var map = Map.Read(ai, who);
        string pair = "", me = "";
        Change(b => { if (who != "") b.Sync.PairWork.TryGetValue(who, out pair); else pair = ai ? b.Sync.PairAi : b.Sync.Pair; pair = pair ?? ""; me = b.Me; return false; }, true);
        // another list, or the one here was put back from somewhere: as if they met for the first time. Nothing is taken out then
        if (pair == "" || map.Pair != pair || map.List != list.AbsoluteUri) map = Map.New(ai, who, list.AbsoluteUri);
        bool met = map.Tag != "";                                                    // not for the first time: what is new there is news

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
            if (who != "") b.Sync.PairWork[who] = map.Pair; else if (ai) b.Sync.PairAi = map.Pair; else b.Sync.Pair = map.Pair;
            Func<string, Item> item = id => b.Items.FirstOrDefault(i => i.Id == id && i.Ai == ai && i.Who == who);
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
                    if (i != null && i.Text == p.Text && When(i) == p.When && (i.Done > 0) == p.Done) { if (i.State == "asking") ended.Add(i.Id); Drop(b, x => x == i); }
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
                if (t != null) { if (here && t.Pc != "" && t.Pc != c.Pc && t.AnsweredAt > Math.Max(i.At, c.Since)) b.Sync.Twice = Now; Merge(i, p, t, null, c); p.Mark = there[key].Mark; if (t.Uid != "") p.Uid = t.Uid; }
                if (Differs(i, p, here)) send.Add(new Send_ { Pair = p, Now = Copy(i) });
            }
            foreach (var x in fresh.Where(x => !seen.Contains(x.Key)))
            {
                var t = x.Value;
                var free = b.Items.Where(i => i.Ai == ai && i.Who == who && !i.Note && !map.Items.Any(p => p.Id == i.Id));
                // ours from before, or the same one written down on both
                var i_ = free.FirstOrDefault(i => i.Id == t.Uid) ?? free.FirstOrDefault(i => i.Done == 0 && t.Done == 0 && i.Text == Short(t, ai) && When(i) == When(t));
                if (i_ == null && (t.Done > 0 || t.Strange || Short(t, ai) == "" || b.Items.Count >= Most)) { map.Others[x.Key] = b.Items.Count >= Most ? "" : there[x.Key].Mark; continue; }
                map.Others.Remove(x.Key);
                var p_ = new Pair_ { Href = there[x.Key].Href, Uid = t.Uid, Mark = there[x.Key].Mark };
                if (i_ == null) b.Items.Add(i_ = new Item { Id = b.Items.Any(i => i.Id == t.Uid) || !IdOk(t.Uid) ? Guid.NewGuid().ToString("N") : t.Uid, Made = Now, Ai = ai, Away = ai && !here, Who = who, From = who == "" ? "" : t.From, New = met && who != "" && who == me && t.From != me });
                p_.Id = i_.Id;
                Merge(i_, null, t, p_, c);
                map.Items.Add(p_);
                if (Differs(i_, p_, here)) send.Add(new Send_ { Pair = p_, Now = Copy(i_) });
            }
            foreach (var i in b.Items.Where(i => i.Ai == ai && i.Who == who && !i.Note && i.Done == 0 && IdOk(i.Id) && !map.Items.Any(p => p.Id == i.Id)))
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
                    if (new_) { t = Todo.New(p.Uid); if (who != "") t.From = s.Now.From; }
                    else
                    {
                        // changed in the text the server has now; if that is another one than we know, it refuses (If-Match)
                        var f = TaskSync.Get(list, pass, p.Href);
                        t = Todo.Read(f.Text);
                        if (t == null) { again = true; map.Tag = ""; continue; }
                        mark = p.Mark != "" ? p.Mark : f.Mark;
                    }
                    if (new_ || s.Now.Text != p.Text) t.SetText(s.Now.Text);
                    if (new_ || When(s.Now) != p.When) t.SetWhen(s.Now.Free ? 0 : s.Now.Due, s.Now.Repeat, s.Now.Rule, s.Now.First, !ai);
                    if (!new_ && (s.Now.Done > 0) != p.Done) t.SetDone(s.Now.Done);
                    // what went wrong in words that say nothing about this PC
                    if (here && Said(s.Now) != "" && Said(s.Now) != p.Said)
                        t.SetAnswer(s.Now.State, s.Now.At, s.Now.By, c.Pc, (s.Now.State == "done" ? Lang.X("Answer") : Lang.X("No answer")) + ", " + Local(s.Now.At).ToString("g") + (s.Now.By == "" ? "" : ", " + s.Now.By),
                            s.Now.State == "done" ? s.Now.Answer : Lang.X("The AI could not answer. The reason is in Tasks on the PC that does the tasks for the AI."));
                    p.Mark = TaskSync.Put(list, pass, href, t.Write(s.Now.Edited > 0 ? s.Now.Edited : Now), mark);
                    p.Href = href; p.Text = s.Now.Text; p.When = When(s.Now); p.Done = s.Now.Done > 0; if (here && Said(s.Now) != "") p.Said = Said(s.Now);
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

    static string Short(Todo t, bool ai) { int most = ai ? LongestQuestion : Longest; return t.Text.Length > most ? t.Text.Substring(0, most).Trim() : t.Text; }
    static Item Copy(Item i) { return new Item { Id = i.Id, Who = i.Who, From = i.From, Text = i.Text, Due = i.Due, Repeat = i.Repeat, Rule = i.Rule, First = i.First, Done = i.Done, Edited = i.Edited, Ai = i.Ai, Away = i.Away, Free = i.Free, State = i.State, At = i.At, By = i.By, Answer = i.Answer }; }
    static bool Differs(Item i, Pair_ p, bool here) { return i.Text != p.Text || When(i) != p.When || (i.Done > 0) != p.Done || here && Said(i) != "" && Said(i) != p.Said; }

    // The task here gets what changed there. was: what both had, null: they meet for the first time. Afterwards "both" is what the server has.
    static void Merge(Item i, Pair_ was, Todo t, Pair_ both, TaskSync.Connection c)
    {
        both = both ?? was;
        bool first = was == null, later = t.Changed > i.Edited;
        bool ai = c != null, here = ai && c.Ai == "here", anew = false, now = false, words = false;
        string text = Short(t, ai) != "" ? Short(t, ai) : i.Text, when = When(t);         // without a title there: ours stays
        bool done = t.Done > 0, new_ = i.Text == "";
        // theirs: only they changed it, or both did and they later
        Func<bool, bool, bool> theirs = (ours, other) => other && (!ours || later) || new_;
        if (i.Text != text && theirs(first || i.Text != was.Text, first || text != was.Text))
        {
            i.Text = text;
            // another question: asked at once, unless it has a time that is still to come
            if (ai) words = anew = i.Far = true;
        }
        if (ai && i.Extra != Cut(t.Extra)) { i.Extra = Cut(t.Extra); i.Far = true; anew |= i.State == "asking"; }
        if (When(i) != when && !t.Strange && theirs(first || When(i) != was.When, first || when != was.When))
        {
            var before = i.First;
            i.Repeat = t.Repeat; i.Rule = t.Rule; i.First = "";
            if (i.Repeat != "" || i.Rule != "") i.First = Begin(t, before);
            if (ai)
            {
                // without a time: at once. Only the time was taken away from one that has its answer: it stays as it is
                i.Free = t.Due == 0;
                if (!i.Free) i.Due = t.Due;
                if (!i.Free || i.State != "done" && i.State != "failed") anew = true;
                now |= anew && i.Free;
            }
            else
            {
                i.Due = t.Due;
                i.Fresh();
                if (i.Due > 0 && i.Due < Now - Late) i.Rang = true;                     // over already: it is shown, but does not ring any more
            }
        }
        // a new one without a time says so with the same words as one that has none yet
        if (ai && new_ && t.Due == 0) { i.Free = anew = now = true; }
        if (anew)
        {
            if (i.State == "asking") ended.Add(i.Id);
            if (now || words && !new_ && i.Repeat == "" && i.Rule == "" && i.Due <= Now) i.Due = Now;
            i.Fresh();
            i.Go = i.Repeat == "" && i.Rule == "" && i.Due <= Now;                       // somebody wants it now: not a missed one
        }
        if (ai) Heard(i, was == null, t, here);
        if ((i.Done > 0) != done && theirs(first || (i.Done > 0) != was.Done, first || done != was.Done)) { i.Done = done ? t.Done : 0; i.Offline = i.Held = false; if (ai && done) { if (i.State == "asking") { ended.Add(i.Id); i.State = ""; } i.Unread = 0; } }
        both.Text = text; both.When = t.Strange ? When(i) : when; both.Done = done;
    }

    const int LongestExtra = 3000;
    static string Cut(string s) { return s.Length > LongestExtra ? s.Substring(0, LongestExtra) : s; }

    // The answer another PC wrote there. Where this one does them only if they meet for the first time, so that it does not ask all of them anew
    static void Heard(Item i, bool first, Todo t, bool here)
    {
        long day = 24 * 3600000L;
        if (t.State == "" || t.AnsweredAt <= i.At || t.AnsweredAt > Now + 3600000 || here && (!first || i.At > 0)) return;
        string said = t.Answer.Length > LongestAnswer ? t.Answer.Substring(0, LongestAnswer) + " ..." : t.Answer;
        if (t.Pc == "" && said == i.Answer) return;                                       // an app that does not keep when it was: the one we have
        bool again = i.Repeat != "" || i.Rule != "", late = t.AnsweredAt < Now - day;
        var all = Answers(i);
        i.At = t.AnsweredAt; i.By = t.By; i.Talk = "";
        i.Answer = said;
        if (t.State == "done")
        {
            all.Insert(0, Entry(i.At, i.By, i.Answer, Whole(i), ""));
            SaveAnswers(i, all.Take(MostAnswers).ToList());
            i.Unread = here || late ? 0 : i.Unread + 1;
        }
        // of one that comes again it may be the answer from the time before
        if (again && i.At < i.Due && i.Due <= Now) return;
        i.State = t.State; i.Go = false;
        i.Rang = here || late;
    }

    static string Whole(Item i) { return i.Text + (i.Extra == "" ? "" : "\n" + i.Extra); }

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
