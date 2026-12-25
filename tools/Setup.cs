// madomakase-setup.exe: the installer as one file, for a release (built by tools\Build-Release.ps1).
// It holds this repository as a zip, unpacks it to a new temporary folder, runs install.ps1 from there with Windows
// PowerShell and deletes the folder again. Switches are handed on (madomakase-setup.exe -Quiet, see docs/install.md).
//   madomakase-setup.exe --extract <folder>     only unpack
// madomakase-setup-offline.exe is the same program, built with OFFLINE, with the programs and wallpapers attached behind its end
// (tools\Build-Offline.ps1): files in the folder "offline", which install.ps1 looks for. How they are attached, one after the other:
// length of the name (int), name (UTF-8), length (long), content. At the very end where they begin (long), and Mark.
// C# 5 / .NET Framework 4.5, ASCII only.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;

[assembly: AssemblyTitle("madomakase setup")]
[assembly: AssemblyProduct("madomakase")]
[assembly: AssemblyCompany("badger2k")]
[assembly: AssemblyCopyright("GPL-3.0")]

static class Setup
{
    static void Unpack(string folder)
    {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("madomakase.zip"))
        using (var zip = new ZipArchive(s, ZipArchiveMode.Read)) zip.ExtractToDirectory(folder);
#if OFFLINE
        Console.WriteLine("Unpacking the programs ...");
        Attached(Path.Combine(folder, "offline"));
#endif
    }

#if OFFLINE
    const string Mark = "MADOMAKASE-OFFLINE-1";

    static void Attached(string folder)
    {
        const string broken = "this file is not whole. Please download it again.";
        using (var f = new FileStream(Assembly.GetExecutingAssembly().Location, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
        using (var r = new BinaryReader(f, Encoding.UTF8))
        {
            long end = f.Length - Mark.Length - 8;
            f.Position = end;
            long at = r.ReadInt64();
            if (Encoding.ASCII.GetString(r.ReadBytes(Mark.Length)) != Mark || at <= 0 || at > end) throw new InvalidDataException(broken);
            string root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
            var buffer = new byte[1 << 20];
            f.Position = at;
            while (f.Position < end)
            {
                int length = r.ReadInt32();
                if (length <= 0 || length > 300) throw new InvalidDataException(broken);
                string to = Path.GetFullPath(Path.Combine(root, Encoding.UTF8.GetString(r.ReadBytes(length))));
                if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(broken);
                long left = r.ReadInt64();
                if (left < 0 || left > end - f.Position) throw new InvalidDataException(broken);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                using (var o = File.Create(to))
                    while (left > 0)
                    {
                        int n = r.Read(buffer, 0, (int)Math.Min(left, buffer.Length));
                        if (n <= 0) throw new InvalidDataException(broken);
                        o.Write(buffer, 0, n);
                        left -= n;
                    }
            }
        }
    }
#endif

    // one argument as Windows programs read their command line
    static string Quote(string a)
    {
        if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
        var b = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in a)
        {
            if (c == '\\') { slashes++; continue; }
            b.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c);
            slashes = 0;
        }
        return b.Append('\\', slashes * 2).Append('"').ToString();
    }

    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--extract")
        {
            try { Unpack(Path.GetFullPath(args[1])); return 0; } catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
        }
        Console.Title = "madomakase setup";
        string folder = Path.Combine(Path.GetTempPath(), "madomakase-setup-" + Guid.NewGuid().ToString("N"));
        int code = 1;
        try
        {
            Unpack(folder);
            string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess ? "Sysnative" : "System32", @"WindowsPowerShell\v1.0\powershell.exe");
            var start = new ProcessStartInfo(powershell, "-NoProfile -ExecutionPolicy Bypass -File " + string.Join(" ", new[] { Path.Combine(folder, "install.ps1") }.Concat(args).Select(Quote))) { UseShellExecute = false };
            using (var p = Process.Start(start)) { p.WaitForExit(); code = p.ExitCode; }
        }
        catch (Exception e) { Console.WriteLine("Setup failed: " + e.Message); }
        finally { try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch { } }
        // done: the window closes. It did not work: keep the text readable
        if (code != 0 && !Console.IsInputRedirected)
        {
            Console.WriteLine();
            Console.Write("Press any key to close this window.");
            Console.ReadKey(true);
        }
        return code;
    }
}
