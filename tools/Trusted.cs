// Trusted: what every program of madomakase has to do in the same safe way, in one place: which programs of Windows it starts, the folder
// it works in, text that goes into a command of PowerShell, and the encryption on the internet. Test-Project.ps1 looks for
// places that do it on their own. Shared by MadomakaseHelper, MadomakaseSettings, mado and VirtToggle;
// it needs no other file. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

// Windows' own libraries come from Windows' own folder, never from the one our program is in
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

public static class Trusted
{
    static string Folder(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }

    // ---------------------------------------------------------------- programs
    // Always with their folder: a bare name is looked for in the current folder first, and a file of that name may have been put there
    // by somebody else (a folder with downloads, an unpacked archive).
    public static readonly string Explorer = Path.Combine(Folder(Environment.SpecialFolder.Windows), "explorer.exe");
    public static readonly string Notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");
    public static readonly string PowerShell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

    // PowerShell 7: for all of the PC, from the Store, or wherever Path has it. Not there: where it should be, for the message
    public static string Pwsh
    {
        get
        {
            string all = Path.Combine(Folder(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe");
            return File.Exists(all) ? all : Alias("pwsh.exe") ?? PathFolders().Select(d => At(d, "pwsh.exe")).FirstOrDefault(f => f != null) ?? all;
        }
    }

    // The folders in Path as it is now in the registry (we were started before a program may have been installed), then as we got it
    public static IEnumerable<string> PathFolders()
    {
        var all = new List<string>();
        foreach (var scope in new[] { Registry.CurrentUser.OpenSubKey("Environment"), Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Environment") })
            using (scope) if (scope != null) all.AddRange((Convert.ToString(scope.GetValue("Path", "", RegistryValueOptions.None)) ?? "").Split(';'));
        all.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'));
        return all.Select(x => Environment.ExpandEnvironmentVariables(x.Trim().Trim('"'))).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
    }
    static string At(string folder, string exe) { try { string f = Path.Combine(folder, exe); return File.Exists(f) ? f : null; } catch (ArgumentException) { return null; } }

    // how Windows names programs from the Store
    static string Alias(string exe) { string f = Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", exe); return File.Exists(f) ? f : null; }

    // ---------------------------------------------------------------- the folder a program works in
    // Whoever started us chose it, and all that we start gets it, too: Windows' compiler even takes .NET's files from there (issue 1).
    // So it is the user's own folder, and a path that somebody typed counts from the one before (Full).
    static string from;
    public static void Home()
    {
        try { from = Environment.CurrentDirectory; Environment.CurrentDirectory = Folder(Environment.SpecialFolder.UserProfile); } catch (Exception) { }
    }
    public static string Full(string path) { return Path.GetFullPath(from == null ? path : Path.Combine(from, path)); }

    // ---------------------------------------------------------------- PowerShell
    // Text between single quotes. PowerShell takes the curly ones (U+2018 to U+201B) for the same: a folder called like that would
    // end the text, and the rest of its name would be a command.
    public static string Quoted(string text) { return "'" + Regex.Replace(text, "['\u2018\u2019\u201A\u201B]", "$0$0") + "'"; }

    // ---------------------------------------------------------------- the internet
    // TLS 1.2 and 1.3 only. Programs built with Windows' own compiler would take SSL 3 and TLS 1.0 as well. Before Windows 11 there is no 1.3.
    public static void Encrypt()
    {
        int build;
        bool eleven = int.TryParse(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", "0") as string, out build) && build >= 22000;
        try { ServicePointManager.SecurityProtocol = eleven ? SecurityProtocolType.Tls12 | (SecurityProtocolType)12288 : SecurityProtocolType.Tls12; }
        catch (NotSupportedException) { ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12; }
    }
}
