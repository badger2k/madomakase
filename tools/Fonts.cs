// Fonts: the font of the bar, madomakase's windows, Windows Terminal and Flow Launcher (Settings > Themes > Font; settings.json
// "font", a family name; not set: JetBrainsMono, which the setup installs, or Meslo in "Just features and bar"). Icons on the bar always
// come from JetBrainsMono, so that they keep their size and height.
//
// All of them are Nerd Fonts. One that is not on this PC comes from https://github.com/ryanoasis/nerd-fonts, checked against
// GitHub's checksum, and is installed for this user only: no admin rights. Only .ttf fonts are listed: WinForms cannot draw .otf.
// Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

public static class Fonts
{
    public const string Key = "font", Standard = "JetBrainsMono NF", Small = "MesloLGS Nerd Font";
    // where nobody chose one. Meslo is loaded by the setup of "Just features and bar" (setup/JustBar.ps1); without it the one of the icons
    static string Usual { get { return HelperSettings.JustBar && Installed(Small) ? Small : Standard; } }
    const string Repository = "ryanoasis/nerd-fonts", Registered = @"Software\Microsoft\Windows NT\CurrentVersion\Fonts";

    // Name: as people know it; Family: as Windows knows it; File: how its files begin; Zip: GitHub's archive, Mb: its size
    public sealed class Font { public string Name, Family, File, Zip; public int Mb; }

    static Font F(string name, string family, string file, string zip, int mb) { return new Font { Name = name, Family = family, File = file, Zip = zip, Mb = mb }; }
    public static readonly Font[] Known =
    {
        F("JetBrains Mono", Standard, "JetBrainsMono", "JetBrainsMono", 128),
        F("Cascadia Code", "CaskaydiaCove NF", "CaskaydiaCove", "CascadiaCode", 54),
        F("Fira Code", "FiraCode Nerd Font", "FiraCode", "FiraCode", 27),
        F("Hack", "Hack Nerd Font", "Hack", "Hack", 18),
        F("Meslo", Small, "MesloLGS", "Meslo", 111),
        F("Source Code Pro", "SauceCodePro NF", "SauceCodePro", "SourceCodePro", 55),
        F("Roboto Mono", "RobotoMono Nerd Font", "RobotoMono", "RobotoMono", 50),
        F("Ubuntu Mono", "UbuntuMono Nerd Font", "UbuntuMono", "UbuntuMono", 16),
        F("IBM Plex Mono", "BlexMono Nerd Font", "BlexMono", "IBMPlexMono", 62),
        F("Victor Mono", "VictorMono NF", "VictorMono", "VictorMono", 86),
        F("Lilex", "Lilex Nerd Font", "Lilex", "Lilex", 40),
        F("0xProto", "0xProto Nerd Font", "0xProto", "0xProto", 12),
        F("Space Mono", "SpaceMono Nerd Font", "SpaceMono", "SpaceMono", 15),
        F("Intel One Mono", "IntoneMono NF", "IntoneMono", "IntelOneMono", 31),
        F("Martian Mono", "MartianMono NF", "MartianMono", "MartianMono", 23),
        F("Inconsolata", "Inconsolata Nerd Font", "Inconsolata", "Inconsolata", 8),
    };

    static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts"); } }

    // a program that already runs does not see a font that was just added: then the file counts
    public static bool Installed(string family)
    {
        try { using (var f = new FontFamily(family)) return true; } catch (ArgumentException) { }
        var k = Known.FirstOrDefault(x => x.Family == family);
        return k != null && File.Exists(Path.Combine(Folder, k.File + "NerdFont-Regular.ttf"));
    }

    public static string Chosen(Dictionary<string, object> s)
    {
        var f = Json.Get(s, Key) as string;
        return f != null && Regex.IsMatch(f, @"\A[\w][\w .+-]{1,60}\z") && Installed(f) ? f : Usual;
    }

    static string Now { get { try { return Chosen(HelperSettings.Load()); } catch { return Usual; } } }

    // for madomakase's windows
    public static string Ui { get { return Now; } }

    // for the bar: the variant whose icons are as wide as they are drawn
    public static string Bar
    {
        get
        {
            string f = Now, wide = f.EndsWith(" NF", StringComparison.Ordinal) ? f + "P" : f.EndsWith(" Nerd Font", StringComparison.Ordinal) ? f + " Propo" : f;
            return wide != f && (f == Standard || Installed(wide) || Known.Any(x => x.Family == f)) ? wide : f;
        }
    }

    // the known ones, and other Nerd Fonts that are on this PC
    public static List<Font> All()
    {
        var list = Known.ToList();
        using (var c = new System.Drawing.Text.InstalledFontCollection())
            foreach (var f in c.Families)
                if ((f.Name.EndsWith(" NF", StringComparison.Ordinal) || f.Name.EndsWith(" Nerd Font", StringComparison.Ordinal)) && list.All(x => x.Family != f.Name))
                    list.Add(new Font { Name = Regex.Replace(f.Name, " (NF|Nerd Font)$", ""), Family = f.Name });
        return list;
    }

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int AddFontResource(string file);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SendNotifyMessage(IntPtr h, int m, IntPtr w, IntPtr l);

    // progress: percent. Regular, bold and italic of the two variants that are used; the archive has up to a hundred more.
    public static void Fetch(Font f, Action<int> progress)
    {
        var asset = GitHubRelease.Latest(Repository).Assets.FirstOrDefault(a => a.Name == f.Zip + ".zip");
        if (asset == null) throw new InvalidDataException(f.Zip + ".zip is not in the newest release of Nerd Fonts");
        string zip = Path.Combine(Path.GetTempPath(), "madomakase-font-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            GitHubRelease.Download(asset, zip, progress);
            Directory.CreateDirectory(Folder);
            int n = 0;
            using (var z = ZipFile.OpenRead(zip))
            using (var k = Registry.CurrentUser.CreateSubKey(Registered))
                foreach (var e in z.Entries)
                {
                    // the name is checked whole, so no file can land anywhere else
                    if (!Regex.IsMatch(e.FullName, @"\A" + Regex.Escape(f.File) + @"NerdFont(Propo)?-(Regular|Bold|Italic|BoldItalic)\.ttf\z") || e.Length > 30 << 20) continue;
                    string to = Path.Combine(Folder, e.FullName);
                    if (!File.Exists(to)) e.ExtractToFile(to + ".part", true);
                    if (File.Exists(to + ".part")) File.Move(to + ".part", to);
                    k.SetValue(Path.GetFileNameWithoutExtension(e.FullName) + " (TrueType)", to);           // from the next sign-in on
                    AddFontResource(to);                                                                      // and until then
                    n++;
                }
            if (n == 0) throw new InvalidDataException("no font files in " + asset.Name);
            SendNotifyMessage(new IntPtr(0xFFFF), 0x1D /* WM_FONTCHANGE */, IntPtr.Zero, IntPtr.Zero);
        }
        finally { try { File.Delete(zip); } catch { } }
    }
}
