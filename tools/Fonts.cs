// Fonts: the font of the bar, madomakase's windows, Windows Terminal and Flow Launcher (Settings > Themes > Font; settings.json
// "font", a family name; not set: JetBrainsMono, which the setup installs, and Arimo in "Just features and bar", which has no page Themes: setup\JustBar.ps1). Icons on the bar always come from JetBrainsMono,
// so that they keep their size and height.
//
// Segoe UI is Windows' own: nothing is fetched. In it, Noto Sans and Arimo the letters are not equally wide, which a terminal cannot
// use: it gets Cascadia Code then (Terminal).
//
// All others are Nerd Fonts. One that is not on this PC comes from https://github.com/ryanoasis/nerd-fonts, checked against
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
    public const string Key = "font", Standard = "JetBrainsMono NF", ForTerminals = "CaskaydiaCove NF", ForBar = "Arimo Nerd Font";
    const string Repository = "ryanoasis/nerd-fonts", Registered = @"Software\Microsoft\Windows NT\CurrentVersion\Fonts";

    // Name: as people know it; Family: as Windows knows it; File: how its files begin; Zip: GitHub's archive, Mb: its size;
    // Even: all letters are equally wide. Without File: a part of Windows
    public sealed class Font { public string Name, Family, File, Zip; public int Mb; public bool Even = true; }

    static readonly string Windows = Has("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";       // Windows 11's, else 10's

    static Font F(string name, string family, string file, string zip, int mb) { return new Font { Name = name, Family = family, File = file, Zip = zip, Mb = mb }; }
    public static readonly Font[] Known =
    {
        F("JetBrains Mono", Standard, "JetBrainsMono", "JetBrainsMono", 128),
        new Font { Name = "Segoe UI", Family = Windows, Even = false },
        new Font { Name = "Noto Sans", Family = "NotoSans NF", File = "NotoSans", Mb = 24, Even = false },                              // Noto, below
        new Font { Name = "Arimo", Family = ForBar, File = "Arimo", Zip = "Arimo", Mb = 12, Even = false },
        F("Cascadia Code", "CaskaydiaCove NF", "CaskaydiaCove", "CascadiaCode", 54),
        F("Fira Code", "FiraCode Nerd Font", "FiraCode", "FiraCode", 27),
        F("Hack", "Hack Nerd Font", "Hack", "Hack", 18),
        F("Meslo", "MesloLGS Nerd Font", "MesloLGS", "Meslo", 111),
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

    // The archive with Noto Sans has 591 MB, for all of Noto. So its files come one by one, always from this version: GitHub has no
    // checksums for them, these are ours
    const string NotoFrom = "https://raw.githubusercontent.com/ryanoasis/nerd-fonts/v3.5.1/patched-fonts/Noto/Sans/";
    static readonly Dictionary<string, string> Noto = new Dictionary<string, string>
    {
        { "NotoSansNerdFont-Bold.ttf", "a05aa6c3b16240aa1d5493d0478d88f431a7dc5b9fdceb1137b90d3f05cefe12" },
        { "NotoSansNerdFont-Italic.ttf", "ddb49003efd38ec84614ee3513a92f038b5d2b4e9a76889ac4d730376f65403a" },
        { "NotoSansNerdFont-BoldItalic.ttf", "e9601b9e69f1b7ef6f1ccb99b58e66db400323c7593aae37b62c358d5ecbc520" },
        { "NotoSansNerdFontPropo-Regular.ttf", "71fa2f0714558b8d34c9e24f9a631922de0ca67e4434a48cf80139f88ae5c84c" },
        { "NotoSansNerdFontPropo-Bold.ttf", "2967489a0ca7d765d632af832f2b1d11f44a66d2191180137055a320bdc5233e" },
        { "NotoSansNerdFontPropo-Italic.ttf", "ed428916ad67b9354270445663c28355283c3e876d0c6881fe207bd1b7897b29" },
        { "NotoSansNerdFontPropo-BoldItalic.ttf", "04f3dbc1b6a77d5f696ac5eef4376087d7f9eb01a64e065f487cbfacebd08af5" },
        { "NotoSansNerdFont-Regular.ttf", "8a0ffe34bc035f959d0e76fad35060f3d1ab9feffdd49ac6d0a16d48993e1286" },         // the last one: Installed looks for it
    };

    static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts"); } }

    static bool Has(string family) { try { using (new FontFamily(family)) return true; } catch (ArgumentException) { return false; } }

    // The weight between the usual one and bold is a family of its own for Windows, and only found by that name. Not Medium: at 100 % it looks as the usual
    // one does. "": this font has none, only bold
    public static string Stronger(string family) { return new[] { " SemiBold", " Semibold", " DemiBold" }.Select(x => family + x).FirstOrDefault(Has) ?? ""; }

    // a program that already runs does not see a font that was just added: then the file counts
    public static bool Installed(string family)
    {
        if (Has(family)) return true;
        var k = Known.FirstOrDefault(x => x.Family == family);
        return k != null && k.File != null && File.Exists(Path.Combine(Folder, k.File + "NerdFont-Regular.ttf"));
    }

    public static string Chosen(Dictionary<string, object> s)
    {
        var f = Json.Get(s, Key) as string;
        if (f != null && Regex.IsMatch(f, @"\A[\w][\w .+-]{1,60}\z") && Installed(f)) return f;
        // the setup could not fetch it: Windows' own
        return !Json.Bool(Json.Get(s, "just_bar"), false) ? Standard : Installed(ForBar) ? ForBar : Has(Windows) ? Windows : Standard;
    }

    static string Now { get { try { return Chosen(HelperSettings.Load()); } catch { return Standard; } } }

    // Are all letters equally wide? One that is not in the list is measured
    static bool Even(string family)
    {
        var k = Known.FirstOrDefault(x => x.Family == family);
        if (k != null) return k.Even;
        try
        {
            using (var b = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(b))
            using (var f = new System.Drawing.Font(family, 40, FontStyle.Regular, GraphicsUnit.Pixel))
                return Math.Abs(g.MeasureString("iiii", f, 9999, StringFormat.GenericTypographic).Width - g.MeasureString("WWWW", f, 9999, StringFormat.GenericTypographic).Width) < 2;
        }
        catch (ArgumentException) { return true; }                                    // not there, or without a regular one
    }

    // the one a terminal gets with it
    public static string Terminal(string family) { return Even(family) ? family : Installed(ForTerminals) ? ForTerminals : Standard; }

    // what has to be fetched for it, with the one for the terminal
    public static List<Font> Missing(string family)
    {
        return Known.Where(f => f.File != null && (f.Family == family || f.Family == ForTerminals && !Even(family)) && !Installed(f.Family)).ToList();
    }

    // for madomakase's windows
    public static string Ui { get { return Now; } }
    public static System.Drawing.Font Get(string name, float px, FontStyle style) { return new System.Drawing.Font(name, px, style, GraphicsUnit.Pixel); }

    // for the bar: the variant whose icons are as wide as they are drawn
    public static string Bar
    {
        get
        {
            string f = Now, wide = f.EndsWith(" NF", StringComparison.Ordinal) ? f + "P" : f.EndsWith(" Nerd Font", StringComparison.Ordinal) ? f + " Propo" : f;
            return wide != f && (f == Standard || Installed(wide) || Known.Any(x => x.Family == f)) ? wide : f;
        }
    }

    // The bar's digits: in Segoe UI the 1 is narrower, and everything beside the clock would move each minute
    public static bool BarEven { get { return Even(Now); } }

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
        if (f.Zip == null) { FetchNoto(progress); return; }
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
                    Add(k, to);
                    n++;
                }
            if (n == 0) throw new InvalidDataException("no font files in " + asset.Name);
            Tell();
        }
        finally { try { File.Delete(zip); } catch { } }
    }

    static void FetchNoto(Action<int> progress)
    {
        Directory.CreateDirectory(Folder);
        int n = 0;
        foreach (var one in Noto)
        {
            string to = Path.Combine(Folder, one.Key);
            if (!File.Exists(to)) GitHubRelease.Download(new GitHubRelease.Asset { Name = one.Key, Url = NotoFrom + one.Key, Sha256 = one.Value, Size = 3 << 20 }, to, null);
            progress(++n * 100 / Noto.Count);
        }
        using (var k = Registry.CurrentUser.CreateSubKey(Registered)) foreach (string file in Noto.Keys) Add(k, Path.Combine(Folder, file));
        Tell();
    }

    static void Add(RegistryKey k, string file)
    {
        k.SetValue(Path.GetFileNameWithoutExtension(file) + " (TrueType)", file);           // from the next sign-in on
        AddFontResource(file);                                                             // and until then
    }
    static void Tell() { SendNotifyMessage(new IntPtr(0xFFFF), 0x1D /* WM_FONTCHANGE */, IntPtr.Zero, IntPtr.Zero); }
}
