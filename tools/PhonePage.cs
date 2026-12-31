// PhonePage: Settings > AI > Phones: the user's phones ask the AI of this PC with the app (Phones.cs). The switch, the phones, the code for a new
// one. Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

partial class AiPage
{
    string phoneBusy = "", phoneCode = "", phoneName = "", phoneSure = "";

    void PhoneRows(Dictionary<string, object> s, bool used)
    {
        const string title = "Phones";
        if (!MadoServer.HasRow("ai", title)) return;
        if (phoneBusy != "") { Body.Add(new Row(title, phoneBusy, new Note("...", 1) { Width = Theme.Px(110) }), 0); return; }
        bool on = Phones.On(s) && Phones.Installed != "";
        if (!used && !on) { Body.Add(new Row(title, "The app of madomakase asks the AI of this PC. For that the sandbox above has to be ready: phones get their answers only from there"), 0); return; }

        var use = new Toggle { Checked = on };
        use.Changed += v => { phoneCode = ""; if (v && Phones.Installed == "") Door("-Install", () => Phones.Switch(true), "Your phones can ask now"); else { Phones.Switch(v); Say(v ? "Your phones can ask now" : "Nobody can ask from outside any more"); Again(); } };
        var controls = new List<Control>();
        if (!on && Phones.Installed != "")
        {
            var away = Sure("all", "Remove", () => Door("-Remove", Phones.Forget, "Removed: port, certificate and phones"));
            controls.Add(away);
        }
        controls.Add(use);
        Body.Add(new Row(title, on ? used ? "They ask the AI of this PC, in the sandbox, with the rules above. Only from your home network or your VPN, and only while this PC is on"
                : "The sandbox above is not ready, so phones get no answers now"
            : "The app of madomakase for Android asks the AI of this PC, in the sandbox. Opens port 5235 for your home network and your VPN; Windows asks for admin rights the first time", controls.ToArray()), 0);
        if (!on) return;

        List<Phones.Phone> all;
        try { all = Phones.All(); } catch (Exception e) { Body.Add(new Note(e.Message, 1), 0); return; }
        foreach (var p in all)
        {
            var one = p;
            Body.Add(new Row(one.Name, string.Format(Lang.X("Since {0}"), one.Added.ToLocalTime().ToString("d")), Sure(one.Id, "Remove", () => { Phones.Remove(one.Id); phoneCode = ""; Say("This phone can ask no more"); Again(); })), 0);
        }
        var name = new Input(Theme.Px(240), false) { Text = phoneName };
        name.Box.MaxLength = 40;
        name.Box.TextChanged += delegate { phoneName = name.Text; };
        var add = new Btn("Add", false) { Width = Theme.Px(110) };
        add.Pressed += delegate
        {
            try { phoneCode = Phones.Add(phoneName, TaskServer.Addresses(), Phones.Certificate); phoneName = ""; } catch (Exception e) { Fail(e.Message); return; }
            Again();
            BeginInvoke((Action)(() => { if (phonePicture != null && phoneCode != "") Body.Reveal(phonePicture); }));
        };
        Body.Add(new Row("Add a phone", "A name for it, e.g. My phone. Then a code appears that the app scans", name, add), 0);
        if (phoneCode == "") return;
        if (TaskServer.Public()) Body.Add(new Note("Windows calls your network public, so its firewall keeps the phone out. Windows Settings > Network: make it private", 1) { Colour = Theme.Red }, 6);
        Body.Add(new Note("In the app: Scan the code. It is the key of this phone: show it to nobody else. It is not shown a second time.", 1), 6);
        Body.Space(8);
        Body.Add(phonePicture = new QrPicture(phoneCode), 0);
        Body.Space(8);
        var copy = new Btn("Copy", false) { Width = Theme.Px(110) };
        copy.Pressed += delegate { try { Clipboard.SetText(phoneCode); Say("The code is in the clipboard"); } catch (System.Runtime.InteropServices.ExternalException e) { Fail(e.Message); } };
        var done = new Btn("Done", true) { Width = Theme.Px(110) };
        done.Pressed += delegate { phoneCode = ""; Again(); };
        Body.Add(new Row("Without the camera", "The code as text, to paste in the app", copy, done), 0);
    }
    QrPicture phonePicture;
    public override void Hidden() { if (phoneCode != "" || phoneSure != "") { phoneCode = phoneSure = ""; Again(); } }

    // asks once more on the button itself
    Btn Sure(string id, string text, Action what)
    {
        var b = new Btn(phoneSure == id ? "Really?" : text, false) { Width = Theme.Px(110) };
        b.Pressed += delegate { if (phoneSure != id) { phoneSure = id; b.Text = "Really?"; b.Invalidate(); return; } phoneSure = ""; what(); };
        return b;
    }

    // what needs admin rights, and what follows when it worked
    void Door(string what, Action then, string said)
    {
        phoneBusy = "Windows asks for admin rights..."; Again();
        ThreadPool.QueueUserWorkItem(delegate
        {
            string wrong = null;
            try
            {
                int code = Elevated.Code(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "Set-PhoneDoor.ps1"), what, 120000, what == "-Install" ? new Dictionary<string, string> { { "-Names", string.Join(",", TaskServer.Addresses()) } } : null);
                if (code == Elevated.Declined) wrong = "Admin rights were declined";
                else if (code != 0) wrong = code == Elevated.Slow || Phones.Error == "" ? "That did not work" : Phones.Error;
                else then();
            }
            catch (Exception e) { wrong = e.Message; }
            try { BeginInvoke((Action)delegate { phoneBusy = ""; Again(); if (wrong == null) Say(said); else Fail(wrong); }); } catch (InvalidOperationException) { phoneBusy = ""; }
        });
    }
}
