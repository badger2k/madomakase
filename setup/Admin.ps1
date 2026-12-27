# Admin.ps1 - everything of the installer and the uninstaller that needs admin rights, in one go (one UAC prompt).
# Started elevated by Invoke-Admin (Common.ps1), which checks this file's checksum first. $Plan is JSON in Base64:
#   pipe       where the messages go ("ok|text", "note|text", at the end "failed|step,step")
#   sid        the user the per-user steps are for (the administrator may be another account)
#   restorepoint  true: a restore point of Windows, before anything else
#   install    winget packages: id, name, version (or none); or a file: path, sha256, how (msi, setup), see Packages.ps1
#   msi        YASB's installer: path, sha256
#   remove     installed programs: id and name, and guid for one that came as an MSI
#   zebar      true: remove Zebar, the bar that GlazeWM's installer brings along
#   icons      names of new shortcuts on the desktop of all users, to delete
#   lockkey    restore             Win+L locks the PC again, see Set-LockKey.ps1
#   vpn        set / remove        the task for WireGuard tunnels, see Set-VpnAccess.ps1
#   guard      set / remove        web browsers and GlazeWM's port, see Set-PortGuard.ps1
#   updates    restore             Windows Update as before Settings > Windows Update changed it, see Set-WindowsUpdate.ps1
#   sandbox    restore             the Windows feature for Docker Sandbox, off again, see Set-SandboxFeature.ps1
#   tasks      remove              the server for the lists of tasks, see Set-TaskServer.ps1
#   hypervisor restore             the boot setting as it was before VirtToggle changed it
#   browser    grant / revoke      see Grant-BrowserPolicyAccess.ps1
#   cursor     0 / 1 / remove      EnableCursorSuppression
#   files      path and checksum of those scripts
param([string]$Plan)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
# started from PowerShell 7, Windows PowerShell would look for its own commands among that one's modules
if ($PSVersionTable.PSVersion.Major -lt 6) { $env:PSModulePath = ($env:PSModulePath -split ';' | Where-Object { $_ -notmatch '\\PowerShell\\|Microsoft\.PowerShell_' }) -join ';' }
$p = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($Plan)) | ConvertFrom-Json
$pipe = New-Object IO.Pipes.NamedPipeClientStream('.', $p.pipe, [IO.Pipes.PipeDirection]::Out)
$pipe.Connect(15000)
$out = New-Object IO.StreamWriter($pipe, (New-Object Text.UTF8Encoding $false))
$out.AutoFlush = $true
$failed = New-Object Collections.Generic.List[string]
$state = @{ Winget = $null; Why = '' }

function Say([string]$Kind, [string]$Text) { try { $out.WriteLine("$Kind|" + ($Text -replace '\s*[\r\n]+\s*', ' ')) } catch { } }
function Step([string]$Id, [string]$Text, [scriptblock]$Do) {
    Say 'ok' $Text
    try { & $Do } catch { $failed.Add($Id); Say 'note' "that failed: $($_.Exception.Message)" }
}
function Run([string]$Exe, [string[]]$Arguments) { (Start-Process $Exe -ArgumentList $Arguments -Wait -PassThru -WindowStyle Hidden).ExitCode }

# a script of the repository, read once, checked, and run from memory
function Invoke-Checked([string]$Name, [hashtable]$Arguments) {
    $f = $p.files.$Name
    $bytes = [IO.File]::ReadAllBytes($f.path)
    if (([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($bytes)) -replace '-') -ne $f.sha256) { throw "$Name was changed meanwhile." }
    & ([scriptblock]::Create([Text.Encoding]::UTF8.GetString($bytes))) @Arguments | Out-Null
}

# winget itself, not the alias in the user's own folder, which any program of the user could replace
function Find-Winget {
    $dir = (Get-AppxPackage Microsoft.DesktopAppInstaller | Sort-Object { [version]$_.Version } | Select-Object -Last 1).InstallLocation
    if ($dir -and (Test-Path "$dir\winget.exe")) { return "$dir\winget.exe" }
    throw 'winget is not available to this administrator account.'
}
function Invoke-Winget([string[]]$Arguments) {
    if (-not $state.Winget) { throw $state.Why }
    $ErrorActionPreference = 'Continue'                        # 5.1: what a program writes to stderr would throw
    & $state.Winget @Arguments 2>&1 | Out-Null
    $LASTEXITCODE
}

# an installer that is a file of the user: checked again, on a copy that only administrators can change
function Install-File($f, [string]$How) {
    if ($How -notin 'msi', 'setup') { throw 'not an installer for all users.' }
    $dir = Join-Path "$env:SystemRoot\Temp" ('madomakase-' + [guid]::NewGuid().ToString('N'))
    # closed for everybody else from its first moment on
    $acl = New-Object Security.AccessControl.DirectorySecurity
    $acl.SetSecurityDescriptorSddlForm('O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)')
    [void][IO.Directory]::CreateDirectory($dir, $acl)
    try {
        $copy = "$dir\package." + $(if ($How -eq 'msi') { 'msi' } else { 'exe' })
        Copy-Item -LiteralPath $f.path $copy
        if ((Get-FileHash $copy -Algorithm SHA256).Hash -ne $f.sha256) { throw 'the file was changed meanwhile.' }
        $code = if ($How -eq 'msi') { Run "$env:SystemRoot\System32\msiexec.exe" '/i', "`"$copy`"", '/qn', '/norestart' } else { Run $copy '/install', '/quiet', '/norestart' }
        if ($code -notin 0, 3010, 1641, 1638) { throw "exit code $code." }          # done, done but restart later (two of them), a newer one is there
    } finally { Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue }
}

try {
    if (@($p.install | Where-Object { $_ -and -not $_.path }).Count -or @($p.remove | Where-Object { $_ -and -not $_.guid }).Count) {
        try { $state.Winget = Find-Winget } catch { $state.Why = $_.Exception.Message }
    }
    if ($p.restorepoint) {
        Step 'restorepoint' 'creating a restore point of Windows ...' {
            # Windows makes one a day at most, and says nothing when it leaves one out: that limit is off for a moment
            $key = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore'
            $was = (Get-Item $key).GetValue('SystemRestorePointCreationFrequency', $null)
            Set-ItemProperty $key -Name SystemRestorePointCreationFrequency -Value 0 -Type DWord
            try { Checkpoint-Computer -Description 'Before madomakase' -RestorePointType MODIFY_SETTINGS }
            finally {
                if ($null -eq $was) { Remove-ItemProperty $key -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue }
                else { Set-ItemProperty $key -Name SystemRestorePointCreationFrequency -Value $was -Type DWord }
            }
        }
    }
    foreach ($a in @($p.install | Where-Object { $_ })) {
        Step $a.id "installing $($a.name) ..." {
            if ($a.path) { Install-File $a $a.how; return }
            $fine = 0, 3010, -1978335189                       # done, done but restart later, already installed
            $base = 'install', '--id', $a.id, '-e', '--silent', '--accept-source-agreements', '--accept-package-agreements', '--disable-interactivity'
            $code = -1
            if ($a.version) {
                $code = Invoke-Winget ($base + @('--version', $a.version))
                if ($code -notin $fine) { Say 'note' "$($a.name) $($a.version) not available (exit code $code); trying the latest version instead" }
            }
            if ($code -notin $fine) { $code = Invoke-Winget $base }
            if ($code -notin $fine) { throw "winget could not install it (exit code $code)." }
        }
    }
    if ($p.msi) {
        Step 'yasb' 'installing YASB ...' { Install-File $p.msi 'msi' }
    }
    if ($p.zebar) {
        Step 'zebar' 'removing Zebar, the bar that comes with GlazeWM ...' {
            $key = Get-ChildItem 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall' | Where-Object { $_.GetValue('DisplayName') -eq 'Zebar' -and $_.GetValue('WindowsInstaller') -eq 1 -and $_.PSChildName -match '^\{[0-9A-Fa-f-]{36}\}$' } | Select-Object -First 1
            if ($key) {
                Get-Process zebar -ErrorAction SilentlyContinue | Stop-Process -Force
                $code = Run "$env:SystemRoot\System32\msiexec.exe" '/x', $key.PSChildName, '/qn', '/norestart'
                if ($code -notin 0, 3010, 1605) { throw "Windows Installer: exit code $code." }
            }
        }
    }
    foreach ($name in @($p.icons | Where-Object { $_ -match '^[\w -]+\.lnk$' })) {
        Remove-Item -LiteralPath (Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory')) $name) -Force -ErrorAction SilentlyContinue
    }
    foreach ($a in @($p.remove | Where-Object { $_ })) {
        Step $a.id "removing $($a.name) ..." {
            if ($a.guid) {
                if ($a.guid -notmatch '^\{[0-9A-Fa-f-]{36}\}$') { throw 'not a product code.' }
                $code = Run "$env:SystemRoot\System32\msiexec.exe" '/x', $a.guid, '/qn', '/norestart'
                if ($code -notin 0, 3010, 1605) { throw "Windows Installer: exit code $code." }       # 1605: not installed
            } else {
                $code = Invoke-Winget 'uninstall', '--id', $a.id, '-e', '--silent', '--accept-source-agreements', '--disable-interactivity'
                if ($code -notin 0, 3010, -1978335212) { throw "winget: exit code $code." }           # -1978335212: not installed
            }
        }
    }
    if ($p.lockkey) {
        Step 'lockkey' 'Win+L: locks the PC again' { Invoke-Checked 'Set-LockKey.ps1' @{ Sid = $p.sid } }
    }
    if ($p.vpn) {
        Step 'vpn' $(if ($p.vpn -eq 'set') { 'WireGuard: the bar may switch tunnels' } else { 'WireGuard: the bar may no longer switch tunnels' }) {
            $a = @{ Sid = $p.sid }
            if ($p.vpn -eq 'remove') { $a.Restore = $true }
            Invoke-Checked 'Set-VpnAccess.ps1' $a
        }
    }
    if ($p.guard) {
        Step 'guard' $(if ($p.guard -eq 'set') { 'web browsers: kept away from the port that controls GlazeWM' } else { "web browsers: no longer kept away from GlazeWM's port" }) {
            $a = @{ Sid = $p.sid }
            if ($p.guard -eq 'remove') { $a.Restore = $true }
            Invoke-Checked 'Set-PortGuard.ps1' $a
        }
    }
    if ($p.updates) {
        Step 'updates' 'Windows Update: as it was before' { Invoke-Checked 'Set-WindowsUpdate.ps1' @{ Sid = $p.sid; Restore = $true } }
    }
    if ($p.sandbox) {
        Step 'sandbox' 'Windows Hypervisor Platform: off again after the next restart ...' { Invoke-Checked 'Set-SandboxFeature.ps1' @{ Sid = $p.sid; Restore = $true } }
    }
    if ($p.tasks) {
        Step 'tasks' 'the server for your tasks, with its lists' { Invoke-Checked 'Set-TaskServer.ps1' @{ Sid = $p.sid; Remove = $true } }
    }
    if ($p.hypervisor) {
        Step 'hypervisor' 'virtualization: as it was before' {
            $key = 'HKLM:\SOFTWARE\madomakase'
            $was = [string](Get-ItemProperty $key -ErrorAction SilentlyContinue).HypervisorBefore
            if ($was -notmatch '^[A-Za-z]{2,10}$') { return }
            $boot = "$env:SystemRoot\System32\bcdedit.exe"
            $now = if ((& $boot /enum '{current}' | Out-String) -match '(?m)^\s*hypervisorlaunchtype\s+(\S+)') { $Matches[1] } else { 'none' }
            if ($now -ne $was) {
                # a changed boot setting makes BitLocker ask for its recovery key: it waits for one restart, as with VirtToggle
                try { if ("$((Get-BitLockerVolume -MountPoint $env:SystemDrive).ProtectionStatus)" -eq 'On') { Suspend-BitLocker -MountPoint $env:SystemDrive -RebootCount 1 | Out-Null; Say 'note' 'BitLocker waits for one restart and goes on by itself after it' } } catch { }
                if ($was -eq 'none') { & $boot /deletevalue '{current}' hypervisorlaunchtype | Out-Null } else { & $boot /set '{current}' hypervisorlaunchtype $was | Out-Null }
                if ($LASTEXITCODE) { throw "bcdedit: exit code $LASTEXITCODE." }
            }
            Remove-ItemProperty $key -Name HypervisorBefore
            $k = Get-Item $key
            if (-not $k.ValueCount -and -not $k.SubKeyCount) { Remove-Item $key }
        }
    }
    if ($null -ne $p.cursor) {
        Step 'cursor' $(if ("$($p.cursor)" -eq '0') { 'mouse pointer: never hidden for touch' } else { 'mouse pointer: hidden for touch, as Windows does it' }) {
            $key = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'
            if ("$($p.cursor)" -eq 'remove') { Remove-ItemProperty $key -Name EnableCursorSuppression -ErrorAction SilentlyContinue }
            else { Set-ItemProperty $key -Name EnableCursorSuppression -Value ([int]$p.cursor) -Type DWord }
        }
    }
    if ($p.browser) {
        Step 'browser' $(if ($p.browser -eq 'grant') { 'web browsers: the theme may set their colour' } else { 'web browsers: policy keys for administrators only again' }) {
            $a = @{ Sid = $p.sid }
            if ($p.browser -eq 'revoke') { $a.Revoke = $true }
            Invoke-Checked 'Grant-BrowserPolicyAccess.ps1' $a
        }
    }
} finally {
    Say 'failed' ($failed -join ',')
    $out.Dispose()
}
