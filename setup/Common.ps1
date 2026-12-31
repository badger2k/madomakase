# Common.ps1 - shared by install.ps1 and uninstall.ps1: small helpers, the setup
# window, the one step that runs with admin rights, and what Windows was set to before. Written for Windows PowerShell 5.1.
# Windows' own compiler (Add-Type, csc.exe) takes System.dll from the current folder if there is one. Started by something that Flow
# Launcher opened, that is Flow Launcher's folder with the files of .NET 9, and nothing compiled (issue 1). PowerShell and its process
# each have a current folder. Not System32: programs started from here pass theirs on, and terminals would open there.
$script:CameFrom = (Get-Location).Path
Set-Location -LiteralPath $HOME
[Environment]::CurrentDirectory = $HOME

$HelperDir = "$env:LOCALAPPDATA\MadomakaseHelper"
$ThemeDir = "$env:LOCALAPPDATA\MadomakaseTheme"
$HelperName = 'MadomakaseHelper'
$ThemeName = 'MadomakaseTheme'; $WidgetName = 'Mado'
$Utf8NoBom = New-Object System.Text.UTF8Encoding $false
$BarDir = if ($env:YASB_CONFIG_HOME) { $env:YASB_CONFIG_HOME } else { Join-Path $HOME '.config\yasb' }
$BarFile = "$BarDir\madomakase.json"
$UserSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value

function Write-Step($msg) { Write-Host "`n==> $msg" -ForegroundColor Yellow }
function Write-Ok($msg)   { Write-Host "    $msg" -ForegroundColor DarkGray }
$script:Notes = New-Object 'Collections.Generic.List[string]'
function Write-Note($msg) { $script:Notes.Add($msg); Write-Host "    ! $msg" -ForegroundColor Magenta }
function Show-Notes([string]$Title) {
    Add-Type -AssemblyName System.Windows.Forms
    [void][Windows.Forms.MessageBox]::Show((Tr 'The setup is done. It noted:') + "`n`n- " + ($script:Notes -join "`n- "), $Title, 'OK', 'Information')
}

function Write-Utf8File([string]$Path, [string]$Text) {
    $dir = Split-Path $Path -Parent
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    [IO.File]::WriteAllText($Path, $Text, $Utf8NoBom)
}

function Read-Json([string]$Path) { Get-Content $Path -Raw -Encoding UTF8 | ConvertFrom-Json }
function Write-Json([string]$Path, $Object) { Write-Utf8File $Path ($Object | ConvertTo-Json -Depth 50) }

function Set-Prop($Object, [string]$Name, $Value) {
    if ($Object.PSObject.Properties[$Name]) { $Object.$Name = $Value }
    else { $Object | Add-Member -NotePropertyName $Name -NotePropertyValue $Value }
}

function Read-Text([string]$Path) { [IO.File]::ReadAllText($Path) }

# What the last installation wrote (configuration, bar widgets, options of other programs): an update compares it with
# what is there now to tell your changes from the old defaults.
$InstalledDir = "$HelperDir\installed"

# Sets options in another program's settings: all of them on a first installation, on an update only those you did not
# change since the last one.
function Set-Options($Target, $Values, [string]$Program, [bool]$All) {
    $file = "$InstalledDir\options.json"
    $record = New-Object PSObject
    if (Test-Path $file) { try { $record = Read-Json $file } catch { } }
    $last = if ($record.PSObject.Properties[$Program]) { $record.$Program } else { New-Object PSObject }
    $text = { param($v) ConvertTo-Json $v -Depth 20 -Compress }
    foreach ($key in @($Values.Keys)) {
        $had = $Target.PSObject.Properties[$key]
        $wrote = $last.PSObject.Properties[$key]
        $same = [bool]$had -and [bool]$wrote -and (& $text $had.Value) -eq (& $text $wrote.Value)
        if ($All -or $same -or (-not $had -and -not $wrote)) { Set-Prop $Target $key $Values[$key] }
        Set-Prop $last $key $Values[$key]
    }
    Set-Prop $record $Program $last
    Write-Json $file $record
}

# MadomakaseHelper's settings.json (the running helper applies a change at once)
function Get-HelperSetting([string]$Name, $Default = $null) {
    $file = "$HelperDir\settings.json"
    if (Test-Path $file) { try { $s = Read-Json $file; if ($s.PSObject.Properties[$Name]) { return $s.$Name } } catch { } }
    return $Default
}

# The setup failed: written down where Settings > Feedback shows it (tools\ErrorLog.cs has the format and what is left out).
# The text only where it is one of our own; what Windows says can hold names.
function Write-SetupError($Failed, [string]$Root) {
    try {
        if (-not (Test-Path $HelperDir) -or (Get-HelperSetting 'error_log') -eq $false) { return }
        if (Test-Path "$HelperDir\settings.json") { [void](Read-Json "$HelperDir\settings.json") }      # not readable: it may say no
        $version = try { (Read-Text "$Root\VERSION").Trim() } catch { '?' }
        $e = $Failed.Exception
        $said = if ($Failed.FullyQualifiedErrorId -eq $e.Message) { ': ' + ($e.Message -replace [regex]::Escape($HOME), '~' -replace '\s+', ' ') } else { " $($Failed.FullyQualifiedErrorId -replace '[^\w.,]', '')" }
        $lines = @("$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss' )  $version  setup  failed", ('  {0} (0x{1:X8}){2}' -f $e.GetType().FullName, $e.HResult, $said))
        # the functions it went through; the scripts are read as text and have no file names
        foreach ($l in @($Failed.ScriptStackTrace -split "`r?`n" | Select-Object -First 14)) { if ($l -match '^\S+ ([\w-]+|<ScriptBlock>).*?(\d+)\s*$') { $lines += "    at $($Matches[1]), line $($Matches[2])" } }
        [IO.File]::AppendAllText("$HelperDir\errors.log", ($lines -join "`r`n") + "`r`n", (New-Object Text.UTF8Encoding($false)))
    } catch { }
}

# In turn with the programs, which may run (InTurn in tools\Json.cs). In use: it waits, and then fails, as an empty answer would be
# saved over all settings. Damaged: that one stays next to it, as with Repair-Files, for the setup has to go on
function Set-HelperSetting([string]$Name, $Value) {
    $file = "$HelperDir\settings.json"
    if (-not (Test-Path $HelperDir)) { New-Item -ItemType Directory -Force -Path $HelperDir | Out-Null }
    $turn = New-Object Threading.Mutex $false, 'Local\MadomakaseHelper.Settings'
    $mine = $false
    try {
        try { $mine = $turn.WaitOne(5000) } catch [Threading.AbandonedMutexException] { $mine = $true }
        if (-not $mine) { throw 'another program is writing to settings.json.' }
        $s = $null
        if (Test-Path $file) {
            for ($i = 0; ; $i++) { try { $text = [IO.File]::ReadAllText($file); break } catch [IO.IOException] { if ($i -ge 40) { throw }; Start-Sleep -Milliseconds 50 } }
            try { $s = $text | ConvertFrom-Json } catch { }
            if ($s -isnot [Management.Automation.PSCustomObject]) { $s = $null; Copy-Item -LiteralPath $file "$file.broken" -Force }
        }
        if ($null -eq $s) { $s = New-Object PSObject }
        Set-Prop $s $Name $Value
        $new = "$file.$([guid]::NewGuid().ToString('N').Substring(0, 12)).tmp"
        Write-Json $new $s
        for ($i = 0; ; $i++) {
            try { if (Test-Path $file) { [IO.File]::Replace($new, $file, [NullString]::Value) } else { [IO.File]::Move($new, $file) }; break }
            catch [IO.IOException] { if ($i -ge 40) { Remove-Item -LiteralPath $new -Force; throw }; Start-Sleep -Milliseconds 50 }
        }
    } finally { if ($mine) { $turn.ReleaseMutex() }; $turn.Dispose() }
}

function Update-SessionPath {
    $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' +
                [Environment]::GetEnvironmentVariable('Path', 'User') + ';' +
                "$env:LOCALAPPDATA\Microsoft\WindowsApps"
}

# The folder of the command mado (tools\Mado.cs) in the user's own Path, or out of it. The other entries stay as they are written,
# also those with %names% in them. Programs that start from now on see it
$PathKey = 'Environment'
function Set-CommandPath([bool]$On) {
    $dir = "$HelperDir\bin"
    $k = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($PathKey)
    try {
        $was = [string]$k.GetValue('Path', '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
        $kind = if ($k.GetValueNames() -contains 'Path') { $k.GetValueKind('Path') } else { [Microsoft.Win32.RegistryValueKind]::ExpandString }
        $ours = { [Environment]::ExpandEnvironmentVariables($_).Trim('" ').TrimEnd('\') -eq $dir }
        if ([bool]($was -split ';' | Where-Object $ours) -eq $On) { return }
        $now = if ($On) { ($was.TrimEnd(';') + ";$dir").TrimStart(';') } else { @($was -split ';' | Where-Object { -not (& $ours) }) -join ';' }
        if ($now) { $k.SetValue('Path', $now, $kind) } else { $k.DeleteValue('Path', $false) }
    } finally { $k.Close() }
    [Environment]::SetEnvironmentVariable('madomakase_path', $null, 'User')          # there is none: this only tells the running programs to look again
}

# PowerShell 7 sends usage data to Microsoft unless this is set. Once, and only where nothing is set yet: whoever takes it out again is left
# alone. The uninstaller takes out what came from here
$PwshQuiet = 'POWERSHELL_TELEMETRY_OPTOUT'
function Set-PwshQuiet([bool]$On) {
    $user = [Environment]::GetEnvironmentVariable($PwshQuiet, 'User')
    if ($On) {
        if ($null -ne (Get-HelperSetting 'pwsh_quiet')) { return }
        $free = -not $user -and -not [Environment]::GetEnvironmentVariable($PwshQuiet, 'Machine')
        if ($free) { [Environment]::SetEnvironmentVariable($PwshQuiet, '1', 'User') }
        Set-HelperSetting 'pwsh_quiet' $free
    } elseif ($user -eq '1' -and (Get-HelperSetting 'pwsh_quiet') -eq $true) { [Environment]::SetEnvironmentVariable($PwshQuiet, $null, 'User') }
}

function Backup-Files([string]$To, [string[]]$Files) {
    $dir = Join-Path $To (Get-Date -Format 'yyyyMMdd-HHmmss')
    $copied = 0
    foreach ($f in $Files) {
        if (-not $f -or -not (Test-Path $f)) { continue }
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $leaf = Split-Path $f -Leaf
        if ($f -like '*WindowsTerminal*') { $leaf = 'WindowsTerminal.settings.json' }
        elseif ($f -like '*FlowLauncher*') { $leaf = 'FlowLauncher.Settings.json' }
        elseif ($f -like "$BarDir\*") { $leaf = 'yasb.' + $leaf }
        elseif ($f -like "$HelperDir\*") { $leaf = "$HelperName.$leaf" }
        Copy-Item $f (Join-Path $dir $leaf)
        $copied++
    }
    if ($copied) { Write-Ok "backed up $copied existing file(s) to $dir" }
}

# ----------------------------------------------------------------- installed programs
# The entry in Windows' list of installed apps whose name matches, or nothing
function Find-App([string]$Match) {
    foreach ($root in 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall', 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall',
                      'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall') {
        foreach ($k in Get-ChildItem $root -ErrorAction SilentlyContinue) {
            if ([string]$k.GetValue('DisplayName') -match $Match -and $k.GetValue('SystemComponent') -ne 1) { return $k }
        }
    }
}

# What is there to remove: winget id, name, and the product code of an MSI
function Find-Removable([object[]]$Programs) {
    foreach ($p in $Programs) {
        $k = Find-App $p.match
        if (-not $k) { continue }
        $r = @{ id = $p.id; name = $p.name }
        if ($k.GetValue('WindowsInstaller') -eq 1 -and $k.PSChildName -match '^\{[0-9A-Fa-f-]{36}\}$') { $r.guid = $k.PSChildName }
        $r
    }
}

# "a, b and c"
function Join-Words([string[]]$Words) {
    if ($Words.Count -lt 2) { return [string]$Words }
    ($Words[0..($Words.Count - 2)] -join ', ') + " $(Tr 'and') " + $Words[-1]
}

# ----------------------------------------------------------------- everything that needs admin rights, with one UAC prompt
# Runs setup\Admin.ps1 elevated; $Plan says what to do (see there). Files it uses are passed with their checksum, and
# the elevated side runs only what matches. Its messages come back through a pipe. Returns @{ Declined; Failed }.
function Get-Sha256([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }

function Get-SetupFile([string]$Root, [string]$Name) {
    foreach ($d in "$Root\setup", "$Root\tools", $Root) { if (Test-Path "$d\$Name") { return "$d\$Name" } }
    throw "$Name is missing."
}

# text between single quotes: PowerShell takes the curly ones for the same (tools/Trusted.cs)
function Get-Quoted([string]$Text) { "'" + ($Text -replace "['$([char]0x2018)$([char]0x2019)$([char]0x201A)$([char]0x201B)]", '$0$0') + "'" }

function Get-AdminCommand([string]$Script, [string]$Hash, [string]$PlanText) {
    # commands only from Windows' own modules: PowerShell would look in a folder of the user first
    $cmd = '$env:PSModulePath = $PSHOME + ''\Modules''; $b = [IO.File]::ReadAllBytes(' + (Get-Quoted $Script) + '); ' +
           'if (([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($b)) -replace ''-'') -ne ''' + $Hash + ''') { exit 3 }; ' +
           '& ([scriptblock]::Create([Text.Encoding]::UTF8.GetString($b))) ''' + $PlanText + ''''
    [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($cmd))
}

function Start-Admin([string]$Encoded) {
    # with the window in front: without one, Windows may leave its question behind the others, blinking on the taskbar
    Add-NativeHelpers
    $s = New-Object Diagnostics.ProcessStartInfo "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe", "-NoProfile -ExecutionPolicy Bypass -EncodedCommand $Encoded"
    $s.UseShellExecute = $true; $s.Verb = 'runas'; $s.WindowStyle = 'Hidden'
    $s.ErrorDialog = $true; $s.ErrorDialogParentHandle = [MadoNative]::GetForegroundWindow()
    [Diagnostics.Process]::Start($s)
}

function Invoke-Admin([string]$Root, [hashtable]$Plan) {
    $file = Get-SetupFile $Root 'Admin.ps1'
    $Plan.pipe = 'madomakase-' + [guid]::NewGuid().ToString('N')
    $Plan.sid = $UserSid
    $Plan.files = @{}
    foreach ($f in 'Set-LockKey.ps1', 'Set-VpnAccess.ps1', 'Set-PortGuard.ps1', 'Set-WindowsUpdate.ps1', 'Set-SandboxFeature.ps1', 'Set-Hypervisor.ps1', 'Set-TaskServer.ps1', 'Set-PhoneDoor.ps1', 'Grant-BrowserPolicyAccess.ps1') { $path = Get-SetupFile $Root $f; $Plan.files[$f] = @{ path = $path; sha256 = Get-Sha256 $path } }
    $text = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes(($Plan | ConvertTo-Json -Depth 10 -Compress)))
    $server = New-Object IO.Pipes.NamedPipeServerStream($Plan.pipe, [IO.Pipes.PipeDirection]::In, 1, [IO.Pipes.PipeTransmissionMode]::Byte, [IO.Pipes.PipeOptions]::Asynchronous)
    try {
        $wait = $server.BeginWaitForConnection($null, $null)
        try { $p = Start-Admin (Get-AdminCommand $file (Get-Sha256 $file) $text) } catch { return @{ Declined = $true; Failed = @() } }
        while (-not $wait.AsyncWaitHandle.WaitOne(300)) { if ($p.HasExited) { throw "the step with admin rights did not start (exit code $($p.ExitCode))." } }
        $server.EndWaitForConnection($wait)
        $reader = New-Object IO.StreamReader($server, $Utf8NoBom)
        $failed = $null
        while ($null -ne ($line = $reader.ReadLine())) {
            $kind, $rest = $line -split '\|', 2
            if ($kind -eq 'ok') { Write-Ok $rest } elseif ($kind -eq 'note') { Write-Note $rest }
            elseif ($kind -eq 'failed') { $failed = @($rest -split ',' | Where-Object { $_ }) }
        }
        if ($null -eq $failed) { throw 'the step with admin rights ended early.' }
        return @{ Declined = $false; Failed = $failed }
    } finally { $server.Dispose() }
}

# ----------------------------------------------------------------- Windows settings
function Add-NativeHelpers {
    if ('MadoNative' -as [type]) { return }
    Add-Type -TypeDefinition @'
using System; using System.Diagnostics; using System.Runtime.InteropServices;
public static class MadoNative {
  [DllImport("user32.dll")] static extern short VkKeyScan(char c);
  public static int QuestionKey() { return VkKeyScan('?'); }      // the key that types "?" here: low byte the key, high byte 1 = Shift
  [StructLayout(LayoutKind.Sequential)] struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint cb; public uint edge; public int l, t, r, b; public IntPtr lParam; }
  [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
  [StructLayout(LayoutKind.Sequential)] struct ANIMATIONINFO { public uint cbSize; public int iMinAnimate; }
  [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool SpiAnim(uint action, uint param, ref ANIMATIONINFO info, uint flags);
  [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool SpiPtr(uint action, uint param, IntPtr value, uint flags);
  [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool SpiGet(uint action, uint param, ref int value, uint flags);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] public static extern bool RemoveFontResource(string file);
  [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int AddFontResource(string file);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SendNotifyMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  public static void AddFonts(string[] files) { foreach (string f in files) AddFontResource(f); SendNotifyMessage(new IntPtr(0xFFFF), 0x1D, IntPtr.Zero, IntPtr.Zero); }   // WM_FONTCHANGE
  // the mouse pointer of the user's scheme, in case MadomakaseHelper had it hidden
  public static void ShowPointer() { SpiPtr(0x57, 0, IntPtr.Zero, 0); }
  [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
  const uint Save = 3;   // SPIF_UPDATEINIFILE | SPIF_SENDCHANGE

  public static void DpiAware() { SetProcessDPIAware(); }
  public static void DarkTitle(IntPtr h) { int on = 1; DwmSetWindowAttribute(h, 20, ref on, 4); }

  // "Animate windows when minimizing and maximizing", and Settings > Accessibility > Visual effects > Animation effects
  public static bool MinAnimate() { var a = new ANIMATIONINFO(); a.cbSize = (uint)Marshal.SizeOf(a); SpiAnim(0x0048, a.cbSize, ref a, 0); return a.iMinAnimate != 0; }
  public static bool ClientAnimate() { int v = 0; SpiGet(0x1042, 0, ref v, 0); return v != 0; }
  public static void Animations(bool min, bool client) {
    var a = new ANIMATIONINFO(); a.cbSize = (uint)Marshal.SizeOf(a); a.iMinAnimate = min ? 1 : 0;
    SpiAnim(0x0049, a.cbSize, ref a, Save);
    SpiPtr(0x1043, 0, (IntPtr)(client ? 1 : 0), Save);
  }
  // Settings > Accessibility > Mouse: "Activate a window by hovering over it": on, bring to front, delay in ms
  public static int[] Hover() { int on = 0, raise = 0, ms = 0; SpiGet(0x1000, 0, ref on, 0); SpiGet(0x100C, 0, ref raise, 0); SpiGet(0x2002, 0, ref ms, 0); return new[] { on, raise, ms }; }
  public static void SetHover(bool on, bool raise, int ms) {
    SpiPtr(0x1001, 0, (IntPtr)(on ? 1 : 0), Save);
    SpiPtr(0x100D, 0, (IntPtr)(raise ? 1 : 0), Save);
    SpiPtr(0x2003, 0, (IntPtr)ms, Save);
  }
  // focus only (no raise), 150 ms so that crossing a gap does nothing
  public static void HoverFocus(bool on) { if (on) SetHover(true, false, 150); else SpiPtr(0x1001, 0, IntPtr.Zero, Save); }

  public static bool IsTaskbarAutoHide() { var d = new APPBARDATA(); d.cbSize = Marshal.SizeOf(d); return (SHAppBarMessage(4, ref d).ToInt64() & 1) != 0; }
  public static void TaskbarAutoHide(bool on) { var d = new APPBARDATA(); d.cbSize = Marshal.SizeOf(d); d.lParam = (IntPtr)(on ? 1 : 2); SHAppBarMessage(10, ref d); }
  // Explorer's taskbars, in case MadomakaseHelper had them hidden
  public static void ShowTaskbars() {
    foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
      for (IntPtr h = IntPtr.Zero; (h = FindWindowEx(IntPtr.Zero, h, cls, null)) != IntPtr.Zero; ) {
        uint pid; GetWindowThreadProcessId(h, out pid);
        try { using (var p = Process.GetProcessById((int)pid)) if (p.ProcessName.ToLowerInvariant() == "explorer" && !IsWindowVisible(h)) ShowWindowAsync(h, 8); } catch { }
      }
  }
}
'@
}

# The wallpaper of each monitor, and Windows told of new colours. Apart from MadoNative: only the look needs it.
function Add-LookHelpers {
    if ('MadoLook' -as [type]) { return }
    Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class MadoLook {
  [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IDesktopWallpaper {
    void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string file);
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor);
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
    uint GetMonitorDevicePathCount();
    void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out long rect);
    void SetBackgroundColor(uint color);
    uint GetBackgroundColor();
    void SetPosition(int position);
    int GetPosition();
  }
  [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] class DesktopWallpaperClass { }
  static IDesktopWallpaper New() { return (IDesktopWallpaper)new DesktopWallpaperClass(); }
  [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SystemParametersInfoW")] static extern bool Spi(uint action, uint param, string value, uint flags);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);

  // monitor, file, monitor, file ...; files are empty where there is only a colour
  public static string[] Pictures() {
    var w = New(); var list = new List<string>();
    for (uint i = 0; i < w.GetMonitorDevicePathCount(); i++) { string m = w.GetMonitorDevicePathAt(i); if (string.IsNullOrEmpty(m)) continue; string f = ""; try { f = w.GetWallpaper(m) ?? ""; } catch { } list.Add(m); list.Add(f); }
    return list.ToArray();
  }
  public static int Position() { return New().GetPosition(); }
  public static uint Colour() { return New().GetBackgroundColor(); }
  public static void Set(string monitor, string file) { New().SetWallpaper(monitor, file); }
  public static void Style(int position, uint colour) { var w = New(); w.SetBackgroundColor(colour); w.SetPosition(position); }
  public static void Plain() { Spi(0x14, 0, "", 3); }
  public static void ColoursChanged() { IntPtr r; SendMessageTimeout((IntPtr)0xffff, 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 1000, out r); }
}
'@
}

$AdvancedKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
$PolicyKey = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'
$BeforeFile = "$HelperDir\windows-before.json"

function Get-RegValue([string]$Key, [string]$Name) {
    $k = Get-Item $Key -ErrorAction SilentlyContinue
    if ($k) { $k.GetValue($Name, $null) } else { $null }          # said outright: "nothing" would become {} in a JSON file
}

# What the installer changes, as it was before the first installation; the uninstaller puts it back. Read before
# anything is changed (the step with admin rights comes early), written once the installation goes ahead.
function Read-WindowsState {
    if ((Test-Path $BeforeFile) -or (Test-Path "$HelperDir\$HelperName.exe")) { return }   # installed before: no longer the original
    [pscustomobject]@{
        taskbar_autohide   = [MadoNative]::IsTaskbarAutoHide()
        animate_minimize   = [MadoNative]::MinAnimate()
        animate_client     = [MadoNative]::ClientAnimate()
        hover              = [MadoNative]::Hover()
        disabled_hotkeys   = Get-RegValue $AdvancedKey 'DisabledHotkeys'
        cursor_suppression = Get-RegValue $PolicyKey 'EnableCursorSuppression'
        programs           = Read-FirstPrograms                   # with it, before\ holds your configuration from then (Before.ps1)
        look               = $(try { Read-Look } catch { $null })
    }
}

# ---- what the themes change: light or dark, the accent colour, the wallpaper
# What a theme writes (Set-MadomakaseTheme.ps1), with Windows 11's own values, for a PC whose colours from before are not known
$LookKeys = @(
    @{ key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'; name = 'AppsUseLightTheme'; type = 'DWord'; standard = 1 }
    @{ key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'; name = 'SystemUsesLightTheme'; type = 'DWord'; standard = 1 }
    @{ key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent'; name = 'AccentPalette'; type = 'Binary'; standard = 'mev/AEzC/wAAkfgAAHjUAABnwAAAPpIAABpoAPdjDAA=' }
    @{ key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent'; name = 'AccentColorMenu'; type = 'DWord'; standard = -2852864 }
    @{ key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent'; name = 'StartColorMenu'; type = 'DWord'; standard = -4167936 }
    @{ key = 'HKCU:\Software\Microsoft\Windows\DWM'; name = 'AccentColor'; type = 'DWord'; standard = -2852864 }
    @{ key = 'HKCU:\Software\Microsoft\Windows\DWM'; name = 'ColorizationColor'; type = 'DWord'; standard = -1006602028 }
    @{ key = 'HKCU:\Software\Microsoft\Windows\DWM'; name = 'ColorizationAfterglow'; type = 'DWord'; standard = -1006602028 }
    @{ key = 'HKCU:\Control Panel\Desktop'; name = 'AutoColorization'; type = 'DWord'; standard = 0 }
)
$KeptPicture = "$HelperDir\wallpaper-before"                    # .jpg, .png or .bmp: the one from before may be deleted by then

function Read-Look {
    Add-LookHelpers
    $values = [ordered]@{}
    foreach ($k in $LookKeys) { $v = Get-RegValue $k.key $k.name; $values[$k.name] = if ($k.type -eq 'Binary' -and $v) { [Convert]::ToBase64String([byte[]]$v) } else { $v } }
    $p = [MadoLook]::Pictures()
    [pscustomobject]@{
        values   = [pscustomobject]$values
        pictures = @(for ($i = 0; $i -lt $p.Count; $i += 2) { [pscustomobject]@{ monitor = $p[$i]; file = $p[$i + 1] } })
        position = [MadoLook]::Position()
        colour   = [MadoLook]::Colour()
        # 2: a slide show, 3: Windows spotlight. Those cannot be switched on again from here
        kind     = Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers' 'BackgroundType'
    }
}

# Windows' own copy of the picture on the desktop, kept until madomakase is removed
function Save-Picture {
    $f = "$env:APPDATA\Microsoft\Windows\Themes\TranscodedWallpaper"
    if (-not (Test-Path -LiteralPath $f)) { return }
    $b = New-Object byte[] 4
    $s = [IO.File]::Open($f, 'Open', 'Read', 'ReadWrite'); try { [void]$s.Read($b, 0, 4) } finally { $s.Dispose() }
    $ext = if ($b[0] -eq 0x89 -and $b[1] -eq 0x50) { 'png' } elseif ($b[0] -eq 0x42 -and $b[1] -eq 0x4D) { 'bmp' } else { 'jpg' }
    New-Item -ItemType Directory -Force -Path $HelperDir | Out-Null
    Copy-Item -LiteralPath $f "$KeptPicture.$ext" -Force
}

# Alacritty's own file imports two of madomakase's (Terminals.cs): that goes, what the user wrote stays
function Remove-AlacrittyImport {
    $f = "$env:APPDATA\alacritty\alacritty.toml"
    if (-not (Test-Path -LiteralPath $f)) { return }
    $text = [IO.File]::ReadAllText($f)
    $new = [regex]::Replace($text, '"[^"\r\n]*\\\\(Omarchy|Madomakase)Theme\\\\alacritty\.toml",\s*"[^"\r\n]*\\\\(Omarchy|Madomakase)Helper\\\\alacritty\.toml"(,\s*)?', '')
    if ($new -eq $text) { return }
    $rest = [regex]::Replace($new, '(?m)^\s*(#.*|\[general\]\s*|import\s*=\s*\[\s*\]\s*)$', '').Trim()
    if ($rest) { [IO.File]::WriteAllText($f, $new, (New-Object Text.UTF8Encoding $false)) } else { Remove-Item -LiteralPath $f }
}

function Restore-Look($Look) {
    Add-LookHelpers
    foreach ($k in $LookKeys) {
        $v = if ($Look) { $Look.values.($k.name) } else { $k.standard }
        if ($null -eq $v) { Remove-ItemProperty $k.key -Name $k.name -ErrorAction SilentlyContinue; continue }
        if ($k.type -eq 'Binary') { $v = [Convert]::FromBase64String($v) }
        if (-not (Test-Path $k.key)) { New-Item $k.key -Force | Out-Null }
        Set-ItemProperty $k.key -Name $k.name -Value $v -Type $k.type
    }
    [MadoLook]::ColoursChanged()

    if (-not $Look) {
        # not known: Windows' own picture, but only in place of one of ours
        $now = [string](Get-RegValue 'HKCU:\Control Panel\Desktop' 'WallPaper')
        $own = "$env:SystemRoot\Web\Wallpaper\Windows\img0.jpg"
        if (($now -like '*\Wallpapers\*' -or -not $now) -and (Test-Path $own)) { [MadoLook]::Style(4, 0); [MadoLook]::Set($null, $own) }
        return
    }
    [MadoLook]::Style([int]$Look.position, [uint32]$Look.colour)
    $files = @($Look.pictures | ForEach-Object { $_.file } | Sort-Object -Unique)
    if (-not ($files | Where-Object { $_ })) { [MadoLook]::Plain(); return }
    $kept = Get-Item "$KeptPicture.*" -ErrorAction SilentlyContinue | Select-Object -First 1
    $stands = $null
    $find = {
        param($f)
        if ($f -and (Test-Path -LiteralPath $f)) { return $f }
        if (-not $kept) { return '' }
        # the picture itself is gone: the copy, in a place where it can stay
        $to = Join-Path ([Environment]::GetFolderPath('MyPictures')) "Wallpaper before madomakase$($kept.Extension)"
        if (-not (Test-Path -LiteralPath $to)) { Copy-Item -LiteralPath $kept.FullName $to }
        $to
    }
    if ($files.Count -eq 1) { $stands = & $find $files[0]; if ($stands) { [MadoLook]::Set($null, $stands) } }
    else {
        foreach ($p in $Look.pictures) { $f = & $find $p.file; if ($f) { try { [MadoLook]::Set($p.monitor, $f) } catch { } } }      # a monitor that is not there now
    }
    if ($Look.kind -in 2, 3) { Write-Ok "the wallpaper was $(if ($Look.kind -eq 3) { 'Windows spotlight' } else { 'a slide show' }): its last picture is back, Windows Settings > Personalisation switches it on again" }
}

# Without a record (first installed by an earlier version): Windows' defaults
function Get-WindowsState {
    if (Test-Path $BeforeFile) {
        try {
            $b = Read-Json $BeforeFile
            # up to 0.8.6 a value whose key did not exist was written as {}
            foreach ($o in $b, $(if ($b.PSObject.Properties['look'] -and $b.look) { $b.look; $b.look.values })) {
                foreach ($p in @($o.PSObject.Properties)) { if ($p.Value -is [Management.Automation.PSCustomObject] -and -not @($p.Value.PSObject.Properties).Count) { $p.Value = $null } }
            }
            return $b
        } catch { }
    }
    $keys = ([string](Get-RegValue $AdvancedKey 'DisabledHotkeys')) -replace '[QSKONA]', ''
    [pscustomobject]@{
        taskbar_autohide = $false; animate_minimize = $true; animate_client = $true; hover = @(0, 0, 500)
        disabled_hotkeys = $(if ($keys) { $keys } else { $null }); cursor_suppression = 1
    }
}

function Restore-Hotkeys($b) {
    if ($b.disabled_hotkeys) { Set-ItemProperty $AdvancedKey -Name DisabledHotkeys -Value $b.disabled_hotkeys -Type String }
    else { Remove-ItemProperty $AdvancedKey -Name DisabledHotkeys -ErrorAction SilentlyContinue }
}

function Restore-WindowsState {
    $b = Get-WindowsState
    [MadoNative]::Animations([bool]$b.animate_minimize, [bool]$b.animate_client)
    [MadoNative]::SetHover([bool]$b.hover[0], [bool]$b.hover[1], [int]$b.hover[2])
    Restore-Hotkeys $b
    [MadoNative]::TaskbarAutoHide([bool]$b.taskbar_autohide)
    try { Restore-Look $(if ($b.PSObject.Properties['look']) { $b.look }) ; Write-Ok 'taskbar, wallpaper, accent colour and light or dark mode' }
    catch { Write-Note "the wallpaper or the colours could not be put back: $($_.Exception.Message)" }
}

# Windows' own swipes on the touchpad: the running helper puts them back itself (Touchpad.cs), this is for one that did not run
function Restore-Touchpad {
    $was = Get-HelperSetting 'touchpad_windows'
    if (-not $was) { return }
    $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad'
    foreach ($n in 'ThreeFingerSlideEnabled', 'FourFingerSlideEnabled') {
        if ($was.$n -is [ValueType] -and [int]$was.$n -ge 0) { Set-ItemProperty $key -Name $n -Value ([int]$was.$n) -Type DWord -ErrorAction SilentlyContinue } else { Remove-ItemProperty $key -Name $n -ErrorAction SilentlyContinue }
    }
}

# for Invoke-Admin: the value EnableCursorSuppression gets back
function Get-CursorBefore { $v = (Get-WindowsState).cursor_suppression; if ($null -eq $v) { 'remove' } else { [int]$v } }

function Test-LockKeyFree { (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\System' 'DisableLockWorkstation') -eq 1 }
# earlier versions freed the key without the task that lets the power menu lock
# $Any: also what an installation with the old name left (up to 0.8.4), which Set-LockKey.ps1 and the others replace or take away
function Test-Task([string]$Kind, [switch]$Any) { [bool](Get-ScheduledTask -TaskName "madomakase-$Kind-$UserSid" -ErrorAction SilentlyContinue) -or ($Any -and (Test-OldTask $Kind)) }
function Test-OldTask([string]$Kind) { [bool](Get-ScheduledTask -TaskName "winomarchy-$Kind-$UserSid" -ErrorAction SilentlyContinue) }        # old name
function Test-LockTask([switch]$Any) { Test-Task 'lock' -Any:$Any }
function Test-VpnTask([switch]$Any) { Test-Task 'vpn' -Any:$Any }
# Set-PortGuard.ps1 keeps this list; it finds the browsers in the same way
function Get-GuardedBrowsers([switch]$Any) {
    @(Get-RegValue 'HKLM:\SOFTWARE\madomakase' 'PortGuard' | Where-Object { $_ })
    if ($Any) { @(Get-RegValue 'HKLM:\SOFTWARE\winomarchy' 'PortGuard' | Where-Object { $_ }) }        # old name
}
function Test-PortGuard {
    $guarded = @(Get-GuardedBrowsers)
    foreach ($k in Get-ChildItem 'HKLM:\SOFTWARE\Clients\StartMenuInternet', 'HKCU:\SOFTWARE\Clients\StartMenuInternet' -ErrorAction SilentlyContinue) {
        $c = [string](Get-RegValue "$($k.PSPath)\shell\open\command" '')
        if ($c -match '^"?([A-Za-z]:\\[^"<>|*?]+?\.exe)' -and (Test-Path -LiteralPath $Matches[1] -PathType Leaf) -and $Matches[1] -notin $guarded) { return $false }
    }
    return $true
}
# System protection of the drive with Windows: only then can there be a restore point
function Test-RestoreOn {
    if ((Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore' 'DisableSR') -eq 1) { return $false }
    (Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore' 'RPSessionInterval') -eq 1
}
function Test-CursorKept { (Get-RegValue $PolicyKey 'EnableCursorSuppression') -eq 0 }

function Test-BrowserKeysOpen {
    try {
        $k = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Policies\Google\Chrome', [Microsoft.Win32.RegistryKeyPermissionCheck]::ReadWriteSubTree, [System.Security.AccessControl.RegistryRights]'SetValue')
        if ($k) { $k.Close(); return $true }
    } catch { }
    return $false
}

# ----------------------------------------------------------------- Windows' list of installed apps
function Register-Uninstaller([string]$Root, [string]$Name) {
    $dir = "$HelperDir\setup"
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    foreach ($f in 'uninstall.ps1', 'Common.ps1', 'Edition.ps1', 'Before.ps1', 'Admin.ps1', 'Set-LockKey.ps1', 'Set-VpnAccess.ps1', 'Set-PortGuard.ps1', 'Set-WindowsUpdate.ps1', 'Set-SandboxFeature.ps1', 'Set-Hypervisor.ps1', 'Set-TaskServer.ps1', 'Set-PhoneDoor.ps1', 'Set-ShellProfile.ps1', 'Grant-BrowserPolicyAccess.ps1', 'Rollback.ps1', 'Repair.ps1') { Copy-Item (Get-SetupFile $Root $f) $dir -Force }
    $version = (Read-Text "$Root\VERSION").Trim()
    Write-Utf8File "$HelperDir\VERSION" $version                # for Settings > Madomakase Updates
    $key = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$Name"
    New-Item $key -Force | Out-Null
    $values = [ordered]@{
        DisplayName = $Name; DisplayVersion = $version; Publisher = 'badger2k'
        DisplayIcon = "$HelperDir\madomakase.ico"; InstallLocation = $HelperDir; URLInfoAbout = "https://github.com/badger2k/$Name"
        UninstallString = "`"$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe`" -NoProfile -ExecutionPolicy Bypass -File `"$dir\uninstall.ps1`" -Pause"
    }
    foreach ($v in $values.Keys) { Set-ItemProperty $key -Name $v -Value $values[$v] -Type String }
    foreach ($v in 'NoModify', 'NoRepair') { Set-ItemProperty $key -Name $v -Value 1 -Type DWord }
}

# ----------------------------------------------------------------- language
# Tr: a text of the setup window in German where that is chosen there, from tools\lang-de.txt ("English = German")
$script:German = $null
function Set-SetupLanguage([string]$Language, [string]$File) {
    $script:German = $null
    if ($Language -ne 'de' -or -not $File -or -not (Test-Path $File)) { return }
    $script:German = New-Object 'Collections.Generic.Dictionary[string,string]'      # unlike @{}: "All" and "all" are two
    foreach ($line in [IO.File]::ReadAllLines($File, [Text.Encoding]::UTF8)) {
        $i = $line.IndexOf(' = ')
        if ($i -gt 0 -and $line[0] -ne '#') { $script:German[$line.Substring(0, $i)] = $line.Substring($i + 3) }
    }
}
function Tr([string]$Text) {
    if (-not $script:German -or -not $Text) { return $Text }
    if ($script:German.ContainsKey($Text)) { return $script:German[$Text] }
    foreach ($k in 'Remove {0}', 'A backup goes to {0}', 'Sets up {0}, the YASB bar, Flow Launcher, the themes and the shortcuts. Theme, layout, mouse and taskbar are up to you in the quick start guide afterwards. Or just the bar and its tools: Just features and bar.') {
        if ($script:German.ContainsKey($k) -and $Text -match ('^' + [regex]::Escape($k).Replace('\{0}', '(.+)') + '$')) { return $script:German[$k].Replace('{0}', $Matches[1]) }
    }
    $Text
}

# ----------------------------------------------------------------- the setup window
# $Columns: lists of items, from left to right. An item is a heading (@{ Heading }), small text (@{ Note }), a web page
# (@{ Link; Text }), a check box (@{ Key; Text; Hint;
# Value = $true/$false }) or a choice (@{ Key; Text; Hint; Value; Choices = ordered value -> text }). $Footer gets the
# current answers and returns the line above the buttons. Returns the answers, or $null for Cancel.
function Px([double]$n) { [int][Math]::Round($n * $script:Ui.Scale) }
function New-Colour([string]$Hex) { [Drawing.ColorTranslator]::FromHtml($Hex) }
function New-Face([double]$Size, [string]$Style = 'Regular') {
    New-Object Drawing.Font('Segoe UI', ([single]($Size * $script:Ui.Scale)), ([Drawing.FontStyle]$Style), ([Drawing.GraphicsUnit]::Pixel))
}
function New-Space([double]$Left, [double]$Top, [double]$Right, [double]$Bottom) { New-Object Windows.Forms.Padding((Px $Left), (Px $Top), (Px $Right), (Px $Bottom)) }
function New-Text([string]$Text, [double]$Width, $Font, [string]$Colour, $Margin) {
    $l = New-Object Windows.Forms.Label
    $l.AutoSize = $true; $l.UseMnemonic = $false; $l.MaximumSize = New-Object Drawing.Size((Px $Width), 0)
    $l.Font = $Font; $l.ForeColor = New-Colour $Colour; $l.Margin = $Margin; $l.Text = $Text
    $l
}
function New-Flow([string]$Direction) {
    $p = New-Object Windows.Forms.FlowLayoutPanel
    $p.FlowDirection = $Direction; $p.WrapContents = $false; $p.AutoSize = $true; $p.AutoSizeMode = 'GrowAndShrink'; $p.Margin = New-Space 0 0 0 0
    $p
}

function New-SetupForm([string]$Title, [string]$Intro, [object[]]$Columns, [string]$Button, [scriptblock]$Footer, [double]$Scale) {
    $script:Ui = @{ Scale = $Scale; Controls = [ordered]@{}; Not = @{}; Footer = $Footer; Ready = $false }
    $bg = '#15171c'; $fg = '#e8e8e8'; $dim = '#9aa0a8'; $accent = '#f0a830'; $field = '#252932'
    $wide = 380; $between = 32
    $total = $wide * $Columns.Count + $between * ($Columns.Count - 1)

    $f = New-Object Windows.Forms.Form
    $Title = Tr $Title
    $icon = "$Root\tools\madomakase.ico", "$HelperDir\madomakase.ico" | Where-Object { Test-Path $_ } | Select-Object -First 1
    if ($icon) { try { $f.Icon = New-Object Drawing.Icon $icon } catch { } }
    $f.Text = $Title; $f.BackColor = New-Colour $bg; $f.ForeColor = New-Colour $fg; $f.Font = New-Face 14
    $f.AutoScaleMode = 'None'; $f.FormBorderStyle = 'FixedDialog'; $f.MaximizeBox = $false; $f.MinimizeBox = $false
    $f.StartPosition = 'CenterScreen'; $f.AutoSize = $true; $f.AutoSizeMode = 'GrowAndShrink'; $f.Padding = New-Space 0 0 24 18

    $all = New-Flow 'TopDown'
    $all.Location = New-Object Drawing.Point((Px 24), (Px 18))
    $all.Controls.Add((New-Text $Title $total (New-Face 22 'Bold') $fg (New-Space 0 0 0 4)))
    $all.Controls.Add((New-Text (Tr $Intro) $total (New-Face 14) $dim (New-Space 0 0 0 4)))
    $row = New-Flow 'LeftToRight'
    for ($n = 0; $n -lt $Columns.Count; $n++) {
        $col = New-Flow 'TopDown'
        $col.MinimumSize = New-Object Drawing.Size((Px $wide), 0)
        if ($n -lt $Columns.Count - 1) { $col.Margin = New-Space 0 0 $between 0 }
        foreach ($i in $Columns[$n]) {
            if ($i.Heading) { $col.Controls.Add((New-Text (Tr $i.Heading) $wide (New-Face 14 'Bold') $accent (New-Space 0 14 0 4))); continue }
            if ($i.Note) { $col.Controls.Add((New-Text (Tr $i.Note) $wide (New-Face 12) $dim (New-Space 0 0 0 4))); continue }
            if ($i.Link) {
                $l = New-Object Windows.Forms.LinkLabel
                $l.AutoSize = $true; $l.UseMnemonic = $false; $l.Text = Tr $i.Text; $l.Font = New-Face 13; $l.Tag = $i.Link; $l.Margin = New-Space 0 2 0 2
                $l.LinkColor = New-Colour $accent; $l.ActiveLinkColor = New-Colour $fg; $l.LinkBehavior = 'HoverUnderline'
                $l.Add_LinkClicked({ try { Start-Process $this.Tag } catch { } })
                $col.Controls.Add($l); continue
            }
            if ($i.Choices) {
                $col.Controls.Add((New-Text (Tr $i.Text) $wide (New-Face 14) $fg (New-Space 0 5 0 2)))
                $c = New-Object Windows.Forms.ComboBox
                $c.DropDownStyle = 'DropDownList'; $c.FlatStyle = 'Flat'; $c.BackColor = New-Colour $field; $c.ForeColor = New-Colour $fg
                $c.Font = New-Face 14; $c.Width = Px 300; $c.Margin = New-Space 3 0 0 2
                foreach ($k in $i.Choices.Keys) { [void]$c.Items.Add((Tr $i.Choices[$k])) }
                $c.Tag = @($i.Choices.Keys)
                $c.SelectedIndex = [Math]::Max(0, [Array]::IndexOf($c.Tag, $i.Value))
                # another language: the window is built anew with what is chosen so far (Show-Setup)
                if ($i.Key -eq 'language') { $c.Add_SelectedIndexChanged({ $this.FindForm().DialogResult = 'Retry' }) }
                else { $c.Add_SelectedIndexChanged({ Update-SetupFooter }) }
                $indent = 0
            } else {
                $c = New-Object Windows.Forms.CheckBox
                $c.AutoSize = $true; $c.UseMnemonic = $false; $c.Text = (Tr $i.Text); $c.Font = New-Face 14; $c.ForeColor = New-Colour $fg
                $c.Checked = [bool]$i.Value; $c.Margin = New-Space 3 5 0 0
                $c.Add_CheckedChanged({ Update-SetupFooter })
                $indent = 18
            }
            $c.AccessibleName = Tr $i.Text; $c.AccessibleDescription = Tr $i.Hint
            $col.Controls.Add($c)
            $script:Ui.Controls[$i.Key] = $c
            if ($i.Not) { $script:Ui.Not[$i.Key] = $i.Not }        # of no use while the choice "arrange" has this value
            if ($i.Hint) { $col.Controls.Add((New-Text (Tr $i.Hint) ($wide - $indent) (New-Face 12) $dim (New-Space $indent 0 0 2))) }
        }
        $row.Controls.Add($col)
    }
    $all.Controls.Add($row)
    $script:Ui.Line = New-Text ' ' $total (New-Face 13) $fg (New-Space 0 16 0 10)
    $all.Controls.Add($script:Ui.Line)

    $buttons = New-Flow 'RightToLeft'
    $buttons.AutoSize = $false; $buttons.Size = New-Object Drawing.Size((Px $total), (Px 36))
    $at = 0
    foreach ($spec in @($Button, 'OK'), @('Cancel', 'Cancel')) {
        $main = $spec[1] -eq 'OK'
        $b = New-Object Windows.Forms.Button
        $b.Text = Tr $spec[0]; $b.DialogResult = $spec[1]; $b.Size = New-Object Drawing.Size((Px 120), (Px 34)); $b.FlatStyle = 'Flat'; $b.FlatAppearance.BorderSize = 0
        $b.Margin = New-Space 10 0 0 0; $b.TabIndex = $at++
        $b.Font = New-Face 14 $(if ($main) { 'Bold' } else { 'Regular' })
        $b.BackColor = New-Colour $(if ($main) { $accent } else { $field }); $b.ForeColor = New-Colour $(if ($main) { $bg } else { $fg })
        $buttons.Controls.Add($b)
        if ($main) { $f.AcceptButton = $b; $script:Ui.Main = $b } else { $f.CancelButton = $b }
    }
    $all.Controls.Add($buttons)
    $f.Controls.Add($all)
    $f.Add_HandleCreated({ [MadoNative]::DarkTitle($this.Handle) })
    $f.Add_Shown({ $this.Activate(); [void]$script:Ui.Main.Focus() })
    $script:Ui.Ready = $true
    Update-SetupFooter
    return $f
}

function Get-SetupAnswers {
    $r = @{}
    foreach ($k in $script:Ui.Controls.Keys) {
        $c = $script:Ui.Controls[$k]
        $r[$k] = if ($c -is [Windows.Forms.ComboBox]) { $c.Tag[$c.SelectedIndex] } else { $c.Checked }
    }
    $r
}

function Update-SetupFooter {
    if (-not $script:Ui.Ready) { return }
    $a = Get-SetupAnswers
    foreach ($k in $script:Ui.Not.Keys) { $script:Ui.Controls[$k].Enabled = $a.arrange -ne $script:Ui.Not[$k] }
    $script:Ui.Line.Text = [string](& $script:Ui.Footer $a)
}

function Show-Setup([string]$Title, [string]$Intro, [object[]]$Columns, [string]$Button, [scriptblock]$Footer) {
    Add-NativeHelpers
    [MadoNative]::DpiAware()
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    [Windows.Forms.Application]::EnableVisualStyles()
    $words = @("$Root\tools\lang-de.txt", "$HelperDir\lang-de.txt") | Where-Object { Test-Path $_ } | Select-Object -First 1
    $language = Get-HelperSetting 'language'
    foreach ($i in $Columns | ForEach-Object { $_ }) { if ($i.Key -eq 'language') { $language = $i.Value } }
    Set-SetupLanguage $language $words
    $g = [Drawing.Graphics]::FromHwnd([IntPtr]::Zero); $scale = $g.DpiX / 96; $g.Dispose()
    $f = New-SetupForm $Title $Intro $Columns $Button $Footer $scale
    # a small screen at a high scaling: smaller, so that the buttons stay on it
    $room = [Windows.Forms.Screen]::PrimaryScreen.WorkingArea.Height
    for ($i = 0; $i -lt 5 -and $f.Height -gt $room; $i++) {       # text does not shrink evenly: look again
        $scale *= ($room - 10) / $f.Height
        $f.Dispose()
        $f = New-SetupForm $Title $Intro $Columns $Button $Footer $scale
    }
    $said = 'Cancel'; $answers = $null
    try { $said = $f.ShowDialog(); if ($said -in 'OK', 'Retry') { $answers = Get-SetupAnswers } } finally { $f.Dispose() }
    if ($said -eq 'Retry') {
        foreach ($i in $Columns | ForEach-Object { $_ }) { if ($i.Key) { $i.Value = $answers[$i.Key] } }
        return Show-Setup $Title $Intro $Columns $Button $Footer
    }
    return $answers
}
