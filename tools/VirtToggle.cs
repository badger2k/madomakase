// VirtToggle: switch the Windows hypervisor (Hyper-V, WSL2, Docker, Memory Integrity / VBS) off for gaming and back
// on for dev work. Settings > Software and Tools opens it.
//
// It changes one boot setting, for the next boot:  bcdedit /set {current} hypervisorlaunchtype Off | Auto
// Nothing is uninstalled: WSL, Docker and Hyper-V stay installed and simply cannot start while it is off.
// Changing a boot setting can make BitLocker ask for the recovery key, so protection is suspended for one reboot
// (it resumes by itself).
// This program has no admin rights. The switch has them: Set-Hypervisor.ps1, which has to be next to it (Elevated.cs, UAC).
// Colours follow the madomakase theme (%LOCALAPPDATA%\MadomakaseTheme\palette.json) when there is one.
//
//   VirtToggle.exe             the window
//   VirtToggle.exe --off|--on  set it for the next boot, no window (add --reboot to restart right away)
//                              ends with 0 when that is done, 1 if not
//
// Build: csc /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll VirtToggle.cs Elevated.cs Trusted.cs
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class Virt
{
    // what Set-Hypervisor.ps1 noted; Windows forgets it at the next start
    const string Noted = @"SOFTWARE\madomakase\Hypervisor";

    static string Read(string key, string name)
    {
        try
        {
            using (var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var k = root.OpenSubKey(key)) { string s = k == null ? null : k.GetValue(name) as string; return string.IsNullOrEmpty(s) ? null : s; }
        }
        catch { return null; }
    }

    // Launch type for the next boot: Off, Auto (or another value someone set by hand). Not set = Off. bcdedit tells only
    // administrators, so it is what was switched here since Windows started, or else what Windows started with.
    public static string NextBoot() { return Read(Noted, "Next") ?? StartedWith(Read(@"SYSTEM\CurrentControlSet\Control", "SystemStartOptions")); }

    public static string StartedWith(string options)
    {
        var m = Regex.Match(options ?? "", @"(?:^|\s)HYPERVISORLAUNCHTYPE=([A-Z])(\S*)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value.ToUpperInvariant() + m.Groups[2].Value.ToLowerInvariant() : "Off";
    }

    public static bool IsOn(string launchType) { return !launchType.Equals("Off", StringComparison.OrdinalIgnoreCase); }

    // With one UAC prompt. False: it was declined. Not on the window's own thread, as it waits.
    public static bool SetNextBoot(bool on)
    {
        int code = Elevated.Code(Path.Combine(Application.StartupPath, "Set-Hypervisor.ps1"), on ? "-On" : "-Off", 60000);
        if (code == Elevated.Declined) return false;
        if (code == Elevated.Slow) throw new Exception("Windows has not answered for a minute. Open this window again to see what it is set to.");
        if (code != 0) throw new Exception("Not changed. " + (Read(Noted, "Error") ?? "Set-Hypervisor.ps1 ended with code " + code + "."));
        return true;
    }

    // what the last switch did about BitLocker, for the user, or null
    public static string BitLocker()
    {
        switch (Read(Noted, "BitLocker"))
        {
            case "waits": return "BitLocker is suspended for this one reboot and resumes by itself.";
            case "failed": return "Could not suspend BitLocker: keep your recovery key at hand.";
            default: return null;
        }
    }

    public static bool RunningNow()
    {
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT HypervisorPresent FROM Win32_ComputerSystem"))
                foreach (ManagementObject o in s.Get()) return (bool)o["HypervisorPresent"];
        }
        catch { }
        return false;
    }

    public static string Vbs()
    {
        try
        {
            using (var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\DeviceGuard", "SELECT VirtualizationBasedSecurityStatus FROM Win32_DeviceGuard"))
                foreach (ManagementObject o in s.Get())
                    switch (Convert.ToInt32(o["VirtualizationBasedSecurityStatus"]))
                    {
                        case 0: return "off";
                        case 1: return "enabled, not running";
                        case 2: return "running";
                    }
        }
        catch { }
        return "unknown";
    }

    public static void Reboot() { Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), "/r /t 0") { UseShellExecute = false, CreateNoWindow = true }); }
}

class VirtForm : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

    Color bg = Color.FromArgb(0x1c, 0x1b, 0x19), panel = Color.FromArgb(0x23, 0x22, 0x20), line = Color.FromArgb(0x45, 0x41, 0x3a),
          muted = Color.FromArgb(0xa8, 0x99, 0x84), fg = Color.FromArgb(0xf0, 0xe4, 0xc5), accent = Color.FromArgb(0xd4, 0xbd, 0x99),
          red = Color.FromArgb(0xc5, 0x56, 0x4a), green = Color.FromArgb(0xc2, 0xa5, 0x71);
    readonly Label now, next, vbs, msg;
    readonly Button game, dev, reboot;
    bool light;

    public VirtForm()
    {
        LoadPalette();
        Text = "VirtToggle"; FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen; AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(480, 340); BackColor = bg; ForeColor = fg; KeyPreview = true;
        Font = new Font(FontName(), 10f);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var title = new Label { Text = "VIRTUALIZATION", Location = new Point(20, 16), AutoSize = true, ForeColor = accent, Font = new Font(Font, FontStyle.Bold) };
        Controls.Add(title);
        now = Status("Hypervisor now", 50); next = Status("After the next reboot", 76); vbs = Status("Memory Integrity / VBS", 102);

        game = Btn("Gaming: hypervisor off", 20, 144, 215);
        dev = Btn("Dev: hypervisor on", 245, 144, 215);
        reboot = Btn("Reboot now", 20, 188, 215);
        var close = Btn("Close", 245, 188, 215);
        game.Click += delegate { Switch(false); };
        dev.Click += delegate { Switch(true); };
        reboot.Click += delegate
        {
            if (MessageBox.Show(this, "Save your work first. Reboot now?", "VirtToggle", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Virt.Reboot();
        };
        close.Click += delegate { Close(); };

        msg = new Label { Location = new Point(20, 236), Size = new Size(440, 92), ForeColor = muted };
        Controls.Add(msg);
        Refresh_();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = light ? 0 : 1; DwmSetWindowAttribute(Handle, 20, ref dark, 4);   // dark title bar
    }

    protected override bool ProcessCmdKey(ref Message m, Keys k)
    {
        if (k == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref m, k);
    }

    static string FontName()
    {
        using (var f = new Font("JetBrainsMono NF", 10f)) return f.Name == "JetBrainsMono NF" ? f.Name : "Segoe UI";
    }

    void LoadPalette()
    {
        string text;
        try { text = File.ReadAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"MadomakaseTheme\palette.json")); }
        catch { return; }
        Func<string, Color, Color> get = (key, fb) =>
        {
            var m = Regex.Match(text, "\"" + key + "\"\\s*:\\s*\"(#[0-9a-fA-F]{6})\"");
            return m.Success ? ColorTranslator.FromHtml(m.Groups[1].Value) : fb;
        };
        bg = get("base_00", bg); panel = get("base_01", panel); line = get("base_02", line); muted = get("base_04", muted);
        fg = get("base_05", fg); accent = get("base_0d", accent); red = get("base_08", red); green = get("base_0b", green);
        light = bg.GetBrightness() > 0.5f;
    }

    Label Status(string label, int y)
    {
        Controls.Add(new Label { Text = label, Location = new Point(20, y), Size = new Size(220, 22), ForeColor = muted });
        var value = new Label { Location = new Point(245, y), Size = new Size(215, 22), Font = new Font(Font, FontStyle.Bold) };
        Controls.Add(value);
        return value;
    }

    Button Btn(string text, int x, int y, int w)
    {
        var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, 34), FlatStyle = FlatStyle.Flat, BackColor = panel, ForeColor = fg, UseVisualStyleBackColor = false };
        b.FlatAppearance.BorderColor = line;
        b.FlatAppearance.MouseOverBackColor = line;
        b.GotFocus += delegate { b.FlatAppearance.BorderColor = accent; };
        b.LostFocus += delegate { b.FlatAppearance.BorderColor = line; };
        b.EnabledChanged += delegate { b.ForeColor = b.Enabled ? fg : muted; };
        Controls.Add(b);
        return b;
    }

    void Set(Label l, bool on, string text) { l.Text = text; l.ForeColor = on ? red : green; }

    void Refresh_()
    {
        try
        {
            bool running = Virt.RunningNow();
            string launch = Virt.NextBoot();
            bool on = Virt.IsOn(launch);
            Set(now, running, running ? "on" : "off");
            Set(next, on, on ? "on (" + launch + ")" : "off");
            string v = Virt.Vbs();
            vbs.Text = v; vbs.ForeColor = v == "running" ? red : v == "off" ? green : fg;
            game.Enabled = on; dev.Enabled = !on;
            reboot.Enabled = running != on;
            msg.ForeColor = muted;
            msg.Text = running != on ? "A change is waiting for a reboot." : on
                ? "WSL2 and Docker work. Gaming mode turns the hypervisor off from the next boot."
                : "Gaming mode. WSL2, Docker and Hyper-V cannot start until Dev mode and a reboot.";
            (game.Enabled ? game : dev).Focus();
        }
        catch (Exception e) { msg.ForeColor = red; msg.Text = e.Message; }
    }

    void Switch(bool on)
    {
        game.Enabled = dev.Enabled = reboot.Enabled = false;
        msg.ForeColor = muted; msg.Text = "Windows asks for admin rights ...";
        ThreadPool.QueueUserWorkItem(delegate
        {
            string wrong = null;
            try { if (!Virt.SetNextBoot(on)) wrong = "Admin rights were declined: nothing was changed."; } catch (Exception e) { wrong = e.Message; }
            try { BeginInvoke((Action)delegate { Switched(on, wrong); }); } catch (InvalidOperationException) { }      // closed meanwhile
        });
    }

    void Switched(bool on, string wrong)
    {
        Refresh_();
        if (wrong != null) { msg.ForeColor = red; msg.Text = wrong; return; }
        if (!reboot.Enabled) return;                               // back to how Windows runs now
        string bl = Virt.BitLocker();
        msg.Text = (on ? "The hypervisor starts again after the next reboot (WSL2, Docker)."
                       : "The hypervisor stays off after the next reboot (WSL2 and Docker won't start).")
                   + (bl != null ? "\n" + bl : "");
        reboot.Focus();
    }
}

static class Program
{
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr c);

    [STAThread]
    static int Main(string[] args)
    {
        bool off = args.Contains("--off"), on = args.Contains("--on");
        if (off || on)
        {
            try
            {
                if (!Virt.SetNextBoot(on)) return 1;
                if (args.Contains("--reboot")) Virt.Reboot();
                return 0;
            }
            catch (Exception e) { MessageBox.Show(e.Message, "VirtToggle", MessageBoxButtons.OK, MessageBoxIcon.Error); return 1; }
        }

        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }   // per-monitor v2
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new VirtForm());
        return 0;
    }
}
