// AiFiles: Settings > AI > Files of the AI: what the AI has made on the PC that answers for this one (AiServer.cs), to look at and to save here, and
// what it is given from here. It takes the place of the page AI until one goes back. Not finished: only there with MadoServer.On.
// C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

partial class AiPage
{
    const int Shown_ = 200;
    public static bool Files;                                                           // these are to be seen, not the page AI
    static bool HasFiles { get { return MadoServer.On && AiServer.Load(HelperSettings.Load()) != null; } }

    string where = "", at = "", trouble = "", doing = "";                              // where: a folder that was given; at: the way in there
    AiServer.Listing listing;
    int asked;                                                                          // only the last question for a list counts
    bool allShown;
    ManualResetEvent halt;                                                              // files are on the way
    Note progress;
    readonly Dictionary<string, string> saved = new Dictionary<string, string>();     // where each of them is on this PC
    readonly List<string> taken = new List<string>();                                  // files of this PC whose names are there already

    public void OpenFiles() { Files = true; where = at = ""; listing = null; Render(); }
    void CloseFiles() { Files = false; if (halt != null) halt.Set(); if (found == null) { Body.Clear(); Build(); } else Render(); }

    // asked for from outside while the window is open
    public void Turn(bool files) { if (files) OpenFiles(); else if (Files) CloseFiles(); }

    static string Inside(string folder, string name) { return folder == "" ? name : folder + "/" + name; }
    static string Size_(long n) { return n < 1000 ? n + " B" : n < 1000000 ? (n / 1000.0).ToString("0.#") + " KB" : n < 1000000000 ? (n / 1000000.0).ToString("0.#") + " MB" : (n / 1000000000.0).ToString("0.#") + " GB"; }

    void Look(string where_, string at_, string said = null)
    {
        int me = ++asked;
        if (where_ != where || at_ != at) { listing = null; taken.Clear(); allShown = false; }
        where = where_; at = at_; trouble = "";
        if (listing == null) RenderFiles();
        ThreadPool.QueueUserWorkItem(delegate
        {
            AiServer.Listing l = null; string wrong = "";
            try { l = AiServer.List(where_, at_); } catch (Exception e) { wrong = e.Message; }
            try { BeginInvoke((Action)delegate { if (me != asked || !Files) return; listing = l; trouble = wrong; RenderFiles(); if (said != null && wrong == "") Say(said); }); } catch (InvalidOperationException) { }
        });
    }

    Btn FileButton(string text, bool first, Action what) { var b = new Btn(text, first) { Width = Theme.Px(110) }; b.Pressed += delegate { what(); }; return b; }

    void RenderFiles()
    {
        if (!AllowDrop) { AllowDrop = true; DragEnter += (o, e) => { e.Effect = Files && halt == null && listing != null && listing.Write && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; }; DragDrop += (o, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null) BeginInvoke((Action)(() => Give(f, false))); }; }
        Body.SuspendLayout();
        Body.Clear();
        progress = null;
        string server = AiServer.Load(HelperSettings.Load()).Name, here = where == "" ? at : where + (at == "" ? "" : "/" + at);
        Body.Add(new Heading("Files of the AI", "What the AI has made for you, and what you give it"), 0);
        var back = FileButton("Back", false, () => { if (where == "" && at == "") CloseFiles(); else if (at == "") Look("", ""); else Look(where, at.Contains("/") ? at.Substring(0, at.LastIndexOf('/')) : ""); });
        if (halt != null)
        {
            var stop = FileButton("Stop", false, () => halt.Set());
            progress = new Note(doing, 1);
            Body.Add(new Row(Lang.X("On the way"), "This can take a while with large files", stop) { Plain = true }, 0); Body.Add(progress, 0);
        }
        else if (listing != null && listing.Write)
        {
            var add = FileButton("Add files", true, () => { using (var d = new OpenFileDialog { Multiselect = true, CheckFileExists = true, Title = Lang.X("Files for the AI") }) if (d.ShowDialog(FindForm()) == DialogResult.OK) Give(d.FileNames, false); });
            Body.Add(new Row(here == "" ? server : server + " / " + here, "Drop files here, or choose them. In a question call them by their names", add, back) { Plain = true }, 0);
        }
        else Body.Add(new Row(here == "" ? server : server + " / " + here, listing != null ? "The AI may only read here, so nothing can be added" : trouble != "" ? trouble : "Asking the server...", back) { Plain = true }, 0);

        foreach (string f in taken.ToList())
        {
            string file = f;
            Body.Add(new Row(Path.GetFileName(file), "There is one with this name already", FileButton("Replace", false, () => { taken.Remove(file); Give(new[] { file }, true); }), FileButton("Leave it", false, () => { taken.Remove(file); RenderFiles(); })) { Plain = true }, 0);
        }
        if (listing != null)
        {
            Body.Space(8);
            foreach (var x in listing.Folders) { string name = x.Key; Body.Add(new Row(name, x.Value ? "A folder of the server. The AI may change files there" : "A folder of the server, only to read", FileButton("Open", false, () => Look(name, ""))) { Plain = true }, 0); }
            int n = 0;
            foreach (var x in listing.Items.Take(allShown ? int.MaxValue : Shown_))
            {
                string name = x.Name, way = Inside(at, name), key = where + "\n" + way, there; n++;
                if (x.Dir) { Body.Add(new Row(name, "Folder", FileButton("Open", false, () => Look(where, way))) { Plain = true }, 0); continue; }
                if (saved.TryGetValue(key, out there) && !File.Exists(there)) { saved.Remove(key); there = null; }
                string file = there;
                var buttons = new List<Control>();
                if (file != null) buttons.Add(FileButton("Show", false, () => { try { using (Process.Start(Trusted.Explorer, "/select,\"" + file + "\"")) { } } catch (System.ComponentModel.Win32Exception e) { Fail(e.Message); } }));
                buttons.Add(FileButton("Save", false, () => Take(key, way)));
                Body.Add(new Row(name, Size_(x.Size) + ", " + x.At.ToString("g"), buttons.ToArray()) { Plain = true }, 0);
            }
            if (n < listing.Items.Count) Body.Add(new Row(string.Format(Lang.X("There are {0} more"), listing.Items.Count - n), null, FileButton("Show all", false, () => { allShown = true; RenderFiles(); })) { Plain = true }, 0);
            if (!listing.All) Body.Add(new Note("There are even more. Only the first 2000 are shown", 1), 0);
            if (n == 0 && listing.Folders.Count == 0) Body.Add(new Note(at == "" && where == "" ? "There is nothing yet. Ask the AI for a file, for example: write a packing list into list.txt" : "This folder is empty", 1), 0);
        }
        else if (trouble != "") Body.Add(new Row(Lang.X("Try again"), null, FileButton("Try again", false, () => Look(where, at))) { Plain = true }, 0);
        Body.Space(16);
        Body.ResumeLayout();
        Body.Restack();
    }

    // files on the way, one after the other, until it is over or stopped. what: returns what to say
    void OnTheWay(Func<ManualResetEvent, Action<string>, string> what)
    {
        if (halt != null) return;
        var stop = halt = new ManualResetEvent(false);
        doing = Lang.X("Asking the server...");
        RenderFiles();
        Action<string> tell = s => { doing = s; try { BeginInvoke((Action)delegate { if (progress != null) { progress.Text = s; progress.Invalidate(); } }); } catch (InvalidOperationException) { } };
        ThreadPool.QueueUserWorkItem(delegate
        {
            string said = null, wrong = null;
            try { said = what(stop, tell); } catch (Exception e) { wrong = e.Message; }
            try { BeginInvoke((Action)delegate { halt = null; if (wrong != null) Fail(wrong); else if (said != null) Say(said); if (Files) { RenderFiles(); Look(where, at); } }); } catch (InvalidOperationException) { halt = null; }
        });
    }

    void Take(string key, string way)
    {
        string from = where, name = way.Substring(way.LastIndexOf('/') + 1);
        OnTheWay((stop, tell) =>
        {
            string file = AiServer.Get(from, way, Updates.Downloads, p => tell(name + ", " + p + " %"), stop);
            if (file == null) return "Stopped";
            Invoke((Action)delegate { saved[key] = file; });
            return string.Format(Lang.X("Saved in Downloads: {0}"), Path.GetFileName(file));
        });
    }

    void Give(string[] files, bool replace)
    {
        if (halt != null || listing == null || !listing.Write) return;
        string to = where, folder = at;
        var known = new HashSet<string>(listing.Items.Select(i => i.Name), StringComparer.OrdinalIgnoreCase);
        var real = files.Where(File.Exists).ToList();
        if (real.Count == 0) { Fail("Only files can be added, no folders"); return; }
        if (!replace) { foreach (string f in real.Where(f => known.Contains(Path.GetFileName(f)) && !taken.Contains(f))) taken.Add(f); real.RemoveAll(f => taken.Contains(f)); }
        if (real.Count == 0) { RenderFiles(); return; }
        OnTheWay((stop, tell) =>
        {
            int done = 0;
            foreach (string f in real)
            {
                string name = Path.GetFileName(f), many = real.Count > 1 ? " (" + (done + 1) + "/" + real.Count + ")" : "";
                try { if (!AiServer.Put(to, Inside(folder, name), f, replace, p => tell(name + many + ", " + p + " %"), stop)) return "Stopped"; done++; }
                catch (AiServer.Taken) { string x = f; Invoke((Action)delegate { taken.Add(x); }); }
            }
            return done == 0 ? null : done == 1 ? "Added. The AI can use it now" : string.Format(Lang.X("{0} files added. The AI can use them now"), done);
        });
    }
}
