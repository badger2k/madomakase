# Set-PortGuard.ps1 - run elevated (the setup and Settings > Health do this with a UAC prompt).
#
# GlazeWM takes commands, also "start this program", on ws://127.0.0.1:6123 and does not check who asks. A web page can ask
# too, once somebody has clicked "Allow" on the browser's question about other apps on this device. So this keeps web
# browsers away from that one port, whatever GlazeWM's version is: a filter in Windows for each browser, which stays until
# it is taken back. Everything else (the bar, MadomakaseHelper, GlazeWM's own command line) and all other ports are untouched.
#
# An ordinary rule of Windows' firewall does nothing here: it does not apply to connections within the PC. The filters of the
# Windows Filtering Platform below it do.
#
# Which browsers: those registered with Windows, for all users or for the user with this SID. A browser installed later needs
# another run; Settings > Health says so. HKLM\SOFTWARE\madomakase, PortGuard, lists what is blocked, for everyone to read.
#
#   powershell -ExecutionPolicy Bypass -File Set-PortGuard.ps1 -Sid S-1-5-21-...            block
#   powershell -ExecutionPolicy Bypass -File Set-PortGuard.ps1 -Sid S-1-5-21-... -Restore   take it back, for all users
# -Check only builds it and lists the browsers, without admin rights.
param([Parameter(Mandatory = $true)][ValidatePattern('^S-1-[0-9-]+$')][string]$Sid, [switch]$Restore, [switch]$Check)
$ErrorActionPreference = 'Stop'
[Environment]::CurrentDirectory = [Environment]::SystemDirectory        # Add-Type takes System.dll from the current folder (see Common.ps1)
$state = 'HKLM:\SOFTWARE\madomakase'
$states = $state, 'HKLM:\SOFTWARE\winomarchy'                 # the second is the old name
function Remove-List([string]$Key) {
    if (-not (Test-Path $Key)) { return }
    Remove-ItemProperty $Key -Name PortGuard -ErrorAction SilentlyContinue
    $k = Get-Item $Key
    if (-not $k.ValueCount -and -not $k.SubKeyCount) { Remove-Item $Key }
}

function Get-Browsers {
    foreach ($root in 'HKEY_LOCAL_MACHINE', "HKEY_USERS\$Sid") {
        foreach ($k in Get-ChildItem "Registry::$root\SOFTWARE\Clients\StartMenuInternet" -ErrorAction SilentlyContinue) {
            $c = Get-ItemProperty -LiteralPath "$($k.PSPath)\shell\open\command" -ErrorAction SilentlyContinue
            if ($c -and [string]$c.'(default)' -match '^"?([A-Za-z]:\\[^"<>|*?]+?\.exe)') { $Matches[1] }
        }
    }
}

$source = @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
public static class PortGuard
{
    [StructLayout(LayoutKind.Sequential)] struct Value { public uint Type; public ulong Data; }
    [StructLayout(LayoutKind.Sequential)] struct Condition { public Guid Field; public uint Match; public Value Value; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Filter
    {
        public Guid Key; public string Name, Description; public uint Flags; public IntPtr Provider; public uint DataSize; public IntPtr Data;
        public Guid Layer, SubLayer; public Value Weight; public uint Count; public IntPtr Conditions; public uint Action; public Guid Callout;
        public ulong Context, Context2; public IntPtr Reserved; public ulong Id; public Value Effective;
    }
    [DllImport("fwpuclnt.dll", CharSet = CharSet.Unicode)] static extern uint FwpmEngineOpen0(string server, uint auth, IntPtr identity, IntPtr session, out IntPtr engine);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmEngineClose0(IntPtr engine);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmTransactionBegin0(IntPtr engine, uint flags);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmTransactionCommit0(IntPtr engine);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmFilterDeleteByKey0(IntPtr engine, ref Guid key);
    [DllImport("fwpuclnt.dll")] static extern uint FwpmFilterAdd0(IntPtr engine, ref Filter filter, IntPtr security, out ulong id);
    [DllImport("fwpuclnt.dll", CharSet = CharSet.Unicode)] static extern uint FwpmGetAppIdFromFileName0(string file, out IntPtr id);
    [DllImport("fwpuclnt.dll")] static extern void FwpmFreeMemory0(ref IntPtr p);

    const int Most = 64;
    // fixed keys, so that a later run finds the filters of an earlier one
    static Guid Key(int i) { return new Guid(0x6b1f3c52, 0x9d0e, 0x4a57, 0x8f, 0x61, 0x3a, 0x7c, 0x5e, 0x20, 0xd0, (byte)i); }
    static void Ok(uint code) { if (code != 0) throw new Win32Exception((int)code, "Windows Filtering Platform: error 0x" + code.ToString("x8")); }

    // Replaces the filters by one for each of these programs; none: only removes them. All or nothing.
    public static void Set(string[] programs)
    {
        if (programs.Length > Most) throw new ArgumentException("too many browsers");
        IntPtr engine;
        Ok(FwpmEngineOpen0(null, 10, IntPtr.Zero, IntPtr.Zero, out engine));
        int size = Marshal.SizeOf(typeof(Condition));
        IntPtr conditions = Marshal.AllocHGlobal(3 * size);
        try
        {
            Ok(FwpmTransactionBegin0(engine, 0));                                     // closing without a commit undoes it
            for (int i = 0; i < Most; i++) { var k = Key(i); uint r = FwpmFilterDeleteByKey0(engine, ref k); if (r != 0x80320003) Ok(r); }      // not there
            for (int i = 0; i < programs.Length; i++)
            {
                IntPtr app;
                Ok(FwpmGetAppIdFromFileName0(programs[i], out app));
                try
                {
                    // this program, to 127.0.0.1, port 6123
                    Put(conditions, 0, "d78e1e87-8644-4ea5-9437-d809ecefc971", 12, (ulong)app.ToInt64());
                    Put(conditions, 1, "b235ae9a-1d64-49b8-a44c-5ff3d9095045", 3, 0x7f000001);
                    Put(conditions, 2, "c35a604d-d22b-4e1a-91b4-68f674ee674b", 2, 6123);
                    var f = new Filter { Key = Key(i), Name = "madomakase: no web browser on GlazeWM's port", Description = programs[i], Flags = 1 /* stays after a restart */,
                        Layer = new Guid("c38d57d1-05a7-4c33-904f-7fbceee60e82") /* outgoing connections, IPv4 */, Count = 3, Conditions = conditions, Action = 0x1001 /* block */ };
                    ulong id;
                    Ok(FwpmFilterAdd0(engine, ref f, IntPtr.Zero, out id));
                }
                finally { FwpmFreeMemory0(ref app); }
            }
            Ok(FwpmTransactionCommit0(engine));
        }
        finally { Marshal.FreeHGlobal(conditions); FwpmEngineClose0(engine); }
    }

    static void Put(IntPtr list, int i, string field, uint type, ulong data)
    {
        int size = Marshal.SizeOf(typeof(Condition));
        Marshal.StructureToPtr(new Condition { Field = new Guid(field), Value = new Value { Type = type, Data = data } }, new IntPtr(list.ToInt64() + i * size), false);
    }
}
'@

$browsers = @(Get-Browsers | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Sort-Object -Unique)
if ($Check) { Add-Type -TypeDefinition $source; return $browsers }

# The compiler works in the folder for temporary files. The user's own could be changed by any program of theirs meanwhile,
# so it gets one that only administrators can open.
$tmp = Join-Path ([Environment]::GetFolderPath('Windows')) ('Temp\madomakase-' + [guid]::NewGuid().ToString('N'))
$acl = New-Object Security.AccessControl.DirectorySecurity
$acl.SetSecurityDescriptorSddlForm('O:BAG:BAD:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)')
[void][IO.Directory]::CreateDirectory($tmp, $acl)
$before = $env:TMP, $env:TEMP
try {
    $env:TMP = $env:TEMP = $tmp
    if (-not ('PortGuard' -as [type])) { Add-Type -TypeDefinition $source }
} finally {
    $env:TMP, $env:TEMP = $before
    Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
}

if ($Restore) {
    [PortGuard]::Set([string[]]@())
    foreach ($s in $states) { Remove-List $s }
    return
}
# those of other users of this PC stay blocked
$old = @($states | ForEach-Object { (Get-ItemProperty $_ -ErrorAction SilentlyContinue).PortGuard } | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) })
$all = [string[]]@($browsers + $old | Sort-Object -Unique)
[PortGuard]::Set($all)
if (-not (Test-Path $state)) { [void](New-Item $state) }
Set-ItemProperty $state -Name PortGuard -Value $all -Type MultiString
Remove-List $states[1]
