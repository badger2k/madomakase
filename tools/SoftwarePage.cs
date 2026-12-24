// SoftwarePage: Settings > Software and Tools: programs of other people that are good to have on any PC: UniGetUI and Chris
// Titus Tech's WinUtil. None is a part of madomakase, and nothing of madomakase needs them.
//
// WinUtil is one script that needs admin rights. It is taken from the newest release on GitHub at the press of the button (the
// same file that "irm christitus.com/win | iex" gets) and only runs if it has the checksum GitHub has for it: see Elevated.cs.
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

static class WinUtil
{
    const string Project = "ChrisTitusTech/winutil", Name = "winutil.ps1";
    // the uninstaller deletes it by this name (Remove-Temporary in setup\Before.ps1)
    static string Script { get { return Path.Combine(Path.GetTempPath(), "madomakase-winutil.ps1"); } }

    static string Sum(string file)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file))).Replace("-", "").ToLowerInvariant();
    }

    // Waits until Windows' question is answered; throws where it did not work.
    public static void Start(Action<string> say)
    {
        say("Getting the newest version from GitHub...");
        var file = GitHubRelease.Latest(Project).Assets.FirstOrDefault(a => a.Name == Name);
        if (file == null || !file.Url.StartsWith("https://github.com/" + Project + "/releases/download/", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(Lang.X("The newest release has no WinUtil to start"));
        if (!File.Exists(Script) || Sum(Script) != file.Sha256) GitHubRelease.Download(file, Script, null);
        say("Windows asks for admin rights...");
        if (!Elevated.Open(Script, file.Sha256)) throw new InvalidOperationException(Lang.X("Admin rights were declined"));
    }
}

class SoftwarePage : Page
{
    public SoftwarePage() : base("software", "Software and Tools", "Good programs of other people. None of them is a part of madomakase.") { }

    static bool starting;                                        // WinUtil, also when the page was filled anew meanwhile

    protected override void Build() { Render(); }
    public override void Shown() { Render(); }

    void Render()
    {
        Body.SuspendLayout();
        Body.Clear();
        Programs();
        Body.Space(8);
        Windows();
        Body.Space(20);
        Body.ResumeLayout();
        Body.Restack();
    }

    void Programs()
    {
        const string what = "One window to find, install, update and remove programs. It works with winget, the Microsoft Store, Scoop, Chocolatey, npm, pip and more, so you need no commands for them";
        Body.Add(new Heading("Your programs", "Install new ones, and keep all of them up to date"), 0);
        string exe = Extras.UniGetUI;
        if (exe == null) Body.Add(Extras.Line(Extras.All.First(x => x.Id == "unigetui"), what, Render), 0);
        else
        {
            var open = new Btn("Open", false) { Width = Theme.Px(120) };
            open.Pressed += delegate { Sys.Open(exe); };
            Body.Add(new Row("UniGetUI", what, open), 0);
        }
        Body.Add(new Note("Free and open source, by Devolutions. It can stay in the tray, start with Windows and look for updates by itself: its own settings switch that off."
            + (exe == null ? " Install takes it from winget and accepts its terms." : ""), 2), Theme.Px(6));
    }

    void Windows()
    {
        Body.Add(new Heading("Windows itself", "Set it up, clean it up and repair it"), 0);
        var open = new Btn(starting ? "Starting..." : "Open", false) { Width = Theme.Px(120), Enabled = !starting };
        open.Pressed += delegate { Launch(); };
        Body.Add(new Row("Chris Titus Tech's WinUtil", "One window with tweaks for Windows, programs to install, repairs and settings for updates. It is not installed: each start gets the newest version from GitHub, checks it and asks for admin rights", open), 0);
        Body.Add(new Note("Free and open source, by Chris Titus Tech. It changes Windows deeply, so read what a tweak does before you run it, and let it make a restore point first. Uninstalling madomakase does not undo what you change there.", 3), Theme.Px(6));
    }

    void Launch()
    {
        if (starting) return;
        starting = true;
        Render();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string error = null;
            try { WinUtil.Start(t => Later(delegate { Say(t); })); } catch (Exception e) { error = e.Message; }
            starting = false;
            Later(delegate { Render(); if (error != null) Fail("That did not work: " + error); else Say("WinUtil starts. Its window comes after a few seconds"); });
        });
    }
    void Later(Action what) { try { BeginInvoke(what); } catch { } }      // the window was closed
}
