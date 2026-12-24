// Elevated: runs one of madomakase's own scripts with admin rights, after one UAC prompt (Set-LockKey.ps1, Set-VpnAccess.ps1,
// Grant-BrowserPolicyAccess.ps1, Set-WindowsUpdate.ps1).
//
// The scripts are in the user's own folders, where every program of the user can change them, also while the prompt is on the
// screen. So the elevated side reads the file once, compares it with the checksum it had before the prompt, and runs it from
// memory. Windows PowerShell is started by its full path: a bare name could be another program (App Paths in the registry).
// setup\Common.ps1 (Get-AdminCommand) does the same. Everything new that needs admin rights goes this way.
// Shared by MadomakaseHelper and MadomakaseSettings. C# 5 / .NET Framework 4.5, ASCII only.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

public static class Elevated
{
    public static string PowerShell { get { return Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"); } }

    // For the user signed in. what: one more switch, e.g. "-Restore". Returns false if the prompt was declined.
    // Windows puts its question in front only for the window that is in front, and has to be told which one that is. Else it
    // only blinks on the taskbar, which may be hidden. ErrorDialog is what hands the window on; it shows nothing itself.
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    public static ProcessStartInfo InFront(ProcessStartInfo start) { start.ErrorDialog = true; start.ErrorDialogParentHandle = GetForegroundWindow(); return start; }

    public static bool Run(string script, string what) { return Code(script, what, 60000) != Declined; }

    // The script's exit code, or Declined, or Slow: it still runs after that time.
    public const int Declined = -1, Slow = -2;
    public static int Code(string script, string what, int wait)
    {
        string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
        var start = new ProcessStartInfo(PowerShell, Arguments(script, sid, what)) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
        try { using (var p = Process.Start(InFront(start))) return p.WaitForExit(wait) ? p.ExitCode : Slow; }
        catch (Win32Exception) { return Declined; }
    }

    public static string Arguments(string script, string sid, string what)
    {
        if (!Regex.IsMatch(sid, @"\AS-1-[0-9-]+\z") || !Regex.IsMatch(what, @"\A(-[A-Za-z]+)?\z")) throw new ArgumentException("not a switch: " + what);
        string hash;
        using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(script))).Replace("-", "");
        // commands only from Windows' own modules: PowerShell would look in a folder of the user first
        string command = "$env:PSModulePath = $PSHOME + '\\Modules'; $b = [IO.File]::ReadAllBytes('" + script.Replace("'", "''") + "'); " +
            "if (([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($b)) -replace '-') -ne '" + hash + "') { exit 3 }; " +
            "& ([scriptblock]::Create([Text.Encoding]::UTF8.GetString($b))) -Sid " + sid + " " + what;
        return "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
    }
}
