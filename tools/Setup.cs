// winomarchy-setup.exe: the installer as one file, for a release (built by tools\Build-Release.ps1).
// It holds this repository as a zip, unpacks it to a new temporary folder, runs install.ps1 from there with Windows
// PowerShell and deletes the folder again. Switches are handed on (winomarchy-setup.exe -Quiet, see README).
//   winomarchy-setup.exe --extract <folder>     only unpack
// C# 5 / .NET Framework 4.5, ASCII only.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;

[assembly: AssemblyTitle("winomarchy setup")]
[assembly: AssemblyProduct("winomarchy")]
[assembly: AssemblyCompany("badger2k")]
[assembly: AssemblyCopyright("GPL-3.0")]

static class Setup
{
    static void Unpack(string folder)
    {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("winomarchy.zip"))
        using (var zip = new ZipArchive(s, ZipArchiveMode.Read)) zip.ExtractToDirectory(folder);
    }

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
        if (args.Length == 2 && args[0] == "--extract") { Unpack(Path.GetFullPath(args[1])); return 0; }
        Console.Title = "winomarchy setup";
        string folder = Path.Combine(Path.GetTempPath(), "winomarchy-setup-" + Guid.NewGuid().ToString("N"));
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
        // started with a double-click, or it did not work: keep the text readable
        if ((args.Length == 0 || code != 0) && !Console.IsInputRedirected)
        {
            Console.WriteLine();
            Console.Write("Press any key to close this window.");
            Console.ReadKey(true);
        }
        return code;
    }
}
