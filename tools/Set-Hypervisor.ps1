# Set-Hypervisor.ps1 - run elevated (VirtToggle does this with a UAC prompt).
#
# Whether Windows starts its hypervisor, from the next start on:  bcdedit /set {current} hypervisorlaunchtype Auto | Off
#   -On, -Off
#   -Restore   as it was before the first change (for the uninstaller)
# A changed boot setting can make BitLocker ask for its recovery key, so its protection waits for one restart and goes on by itself.
#
# HKLM\SOFTWARE\madomakase, for everyone to read: HypervisorBefore (for the way back; "none": it was not set). And below it the key
# Hypervisor, which Windows forgets at the next start: Next (the setting from then on, as bcdedit only answers administrators), BitLocker
# (waits, failed, or nothing) and Error. The end is a return, not an exit: the uninstaller's Admin.ps1 runs this in its own process.
param([Parameter(Mandatory = $true)][ValidatePattern('^S-1-[0-9-]+$')][string]$Sid, [switch]$On, [switch]$Off, [switch]$Restore)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$env:PSModulePath = "$PSHOME\Modules"                            # Windows' own commands, none from a folder of the user
$state = 'HKLM:\SOFTWARE\madomakase'
$boot = "$([Environment]::SystemDirectory)\bcdedit.exe"

function Invoke-Boot([string[]]$Arguments) {
    $ErrorActionPreference = 'Continue'                          # 5.1: what a program writes to stderr would throw
    $said = @(& $boot @Arguments 2>&1 | ForEach-Object { "$_" }) -join "`n"
    if ($LASTEXITCODE) { throw "bcdedit: $(($said -replace '\s+', ' ').Trim())" }
    $said
}
function Read-Start { if ((Invoke-Boot '/enum', '{current}') -match '(?m)^\s*hypervisorlaunchtype\s+(\S+)') { $Matches[1] } else { 'none' } }

# BitLocker on Windows' drive, for one restart
function Suspend-Protection {
    $drive = [Environment]::SystemDirectory.Substring(0, 2)
    try { $v = Get-CimInstance -Namespace 'root\CIMV2\Security\MicrosoftVolumeEncryption' -ClassName Win32_EncryptableVolume -Filter "DriveLetter = '$drive'" } catch { return '' }
    if (-not $v -or $v.ProtectionStatus -ne 1) { return '' }
    try { if ((Invoke-CimMethod -InputObject $v -MethodName DisableKeyProtectors -Arguments @{ DisableCount = [uint32]1 }).ReturnValue -eq 0) { return 'waits' } } catch { }
    'failed'
}
# what became of BitLocker; nothing where it was set like that already
function Set-Start([string]$To) {
    if ((Read-Start) -eq $To) { return '' }
    if ($To -eq 'none') { Invoke-Boot '/deletevalue', '{current}', 'hypervisorlaunchtype' | Out-Null } else { Invoke-Boot '/set', '{current}', 'hypervisorlaunchtype', $To | Out-Null }
    Suspend-Protection
}
function Write-Until([hashtable]$Values) {
    $k = [Microsoft.Win32.Registry]::LocalMachine.CreateSubKey('SOFTWARE\madomakase\Hypervisor', [Microsoft.Win32.RegistryKeyPermissionCheck]::ReadWriteSubTree, [Microsoft.Win32.RegistryOptions]::Volatile)
    try { foreach ($n in $Values.Keys) { $k.SetValue($n, $Values[$n]) } } finally { $k.Close() }
}

if ($Restore) {
    $was = [string](Get-ItemProperty $state -ErrorAction SilentlyContinue).HypervisorBefore
    if ($was -notmatch '^[A-Za-z]{2,10}$') { return }
    switch (Set-Start $was) {
        'waits' { Write-Warning 'BitLocker waits for one restart and goes on by itself after it' }
        'failed' { Write-Warning 'BitLocker could not be told to wait for one restart: keep your recovery key at hand' }
    }
    Remove-Item "$state\Hypervisor" -ErrorAction SilentlyContinue
    Remove-ItemProperty $state -Name HypervisorBefore
    $k = Get-Item $state
    if (-not $k.ValueCount -and -not $k.SubKeyCount) { Remove-Item $state }
    return
}
if ($On -eq $Off) { throw 'either -On or -Off' }
if (-not (Test-Path $state)) { New-Item $state | Out-Null }      # first, else Windows would forget this one, too
try {
    if ($null -eq (Get-Item $state).GetValue('HypervisorBefore')) { Set-ItemProperty $state -Name HypervisorBefore -Value (Read-Start) -Type String }
    $to = if ($On) { 'Auto' } else { 'Off' }
    $lock = Set-Start $to
    Write-Until @{ Next = $to; BitLocker = "$lock"; Error = '' }
} catch { Write-Until @{ Error = $_.Exception.Message }; throw }
