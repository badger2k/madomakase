# Set-WindowsUpdate.ps1 - run elevated (Settings > Windows Update does this with a UAC prompt).
#
# The three profiles for Windows Update of Chris Titus Tech's WinUtil (MIT licence, (c) CT Tech Group LLC,
# github.com/ChrisTitusTech/winutil, functions/public/Invoke-WPFUpdates*.ps1): the same policies, services and tasks.
#   -Default       as Windows has it: takes the policies of the other two away, services and tasks on
#   -Recommended   security updates 4 days later, new versions of Windows 365 days later, you start the installation
#   -Off           no updates at all: policies, services and tasks off, what was downloaded is deleted
# and, apart from them, the drivers that Windows Update brings (WinUtil has that in its Recommended):
#   -DriversOff    none, and Windows does not look there for a new device either
#   -DriversOn     as Windows has it
#   -Restore       all of it as before the first change (for the uninstaller), also what WinUtil or somebody else had set
# Different from WinUtil: what was there before is kept; services and tasks are only switched on where they were off; -Off
# deletes the downloads, not the list of installed updates; a PC whose updates come from a server of its own is left alone.
#
# HKLM\SOFTWARE\madomakase, for everyone to read: Updates (the profile), UpdatesBefore, UpdatesTasks and DriversBefore (for the way back).
# Exit codes: 0, 1 something failed, 2 no profile given, 5 an organisation's update server is set. The end is a return, not an
# exit: the uninstaller's Admin.ps1 runs this in its own process and goes on after it.
param([Parameter(Mandatory = $true)][ValidatePattern('^S-1-[0-9-]+$')][string]$Sid, [switch]$Default, [switch]$Recommended, [switch]$Off, [switch]$DriversOn, [switch]$DriversOff, [switch]$Restore)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$env:PSModulePath = "$PSHOME\Modules"                            # Windows' own commands, none from a folder of the user
$state = 'HKLM:\SOFTWARE\madomakase'
$wu = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate'
$au = "$wu\AU"
$meta = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Device Metadata'
$drivers = 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DriverSearching'
$devices = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\DriverSearching'       # "Device installation settings" in the Control Panel
$delivery = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Config'
$managed = [ordered]@{
    $au       = 'NoAutoUpdate', 'AUOptions', 'NoAutoRebootWithLoggedOnUsers', 'AUPowerManagement'
    $wu       = 'DeferFeatureUpdates', 'DeferFeatureUpdatesPeriodInDays', 'DeferQualityUpdates', 'DeferQualityUpdatesPeriodInDays', 'DisableWindowsUpdateAccess'
    'HKLM:\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings' = 'BranchReadinessLevel', 'DeferFeatureUpdatesPeriodInDays', 'DeferQualityUpdatesPeriodInDays'
    $delivery = @('DODownloadMode')
}
$driverValues = [ordered]@{
    $wu       = @('ExcludeWUDriversInQualityUpdate')
    $meta     = @('PreventDeviceMetadataFromNetwork')
    $drivers  = 'DontPromptForWindowsUpdate', 'DontSearchWindowsUpdate', 'DriverUpdateWizardWuSearchEnabled'
    $devices  = @('SearchOrderConfig')
}
# with the start WinUtil gives them back: 2 automatic, 3 manual
$services = [ordered]@{ BITS = 3; wuauserv = 3; UsoSvc = 2 }
$folders = '\Microsoft\Windows\InstallService\*', '\Microsoft\Windows\UpdateOrchestrator\*', '\Microsoft\Windows\UpdateAssistant\*',
    '\Microsoft\Windows\WaaSMedic\*', '\Microsoft\Windows\WindowsUpdate\*', '\Microsoft\WindowsUpdate\*'

function Read-Value([string]$Key, [string]$Name) { (Get-ItemProperty -LiteralPath $Key -Name $Name -ErrorAction SilentlyContinue).$Name }
# New-Item -Force on a key that is there would empty it
function Write-Value([string]$Key, [string]$Name, $Value, [string]$Type = 'DWord') {
    if (-not (Test-Path -LiteralPath $Key)) { New-Item -Path $Key -Force | Out-Null }
    Set-ItemProperty -LiteralPath $Key -Name $Name -Value $Value -Type $Type
}
function Clear-Values($Of) { foreach ($k in $Of.Keys) { foreach ($n in $Of[$k]) { Remove-ItemProperty -LiteralPath $k -Name $n -ErrorAction SilentlyContinue } } }
function Read-Values($Of) {
    foreach ($k in $Of.Keys) {
        $key = Get-Item -LiteralPath $k -ErrorAction SilentlyContinue
        if ($key) { foreach ($n in $Of[$k]) { if ($n -in $key.GetValueNames()) { @{ key = $k; name = $n; value = $key.GetValue($n); type = "$($key.GetValueKind($n))" } } } }
    }
}
# only what is on one of the lists above
function Restore-Values($Values) {
    foreach ($v in $Values) { foreach ($of in $managed, $driverValues) { if ($of.Contains($v.key) -and $v.name -in $of[$v.key]) { Write-Value $v.key $v.name $v.value $v.type } } }
}
function Get-Start([string]$Name) { Read-Value "HKLM:\SYSTEM\CurrentControlSet\Services\$Name" 'Start' }
function Set-Start([string]$Name, [int]$Start, [bool]$Late) {
    $how = if ($Start -eq 4) { 'disabled' } elseif ($Start -eq 3) { 'demand' } elseif ($Late) { 'delayed-auto' } else { 'auto' }
    & "$([Environment]::SystemDirectory)\sc.exe" config $Name start= $how | Out-Null
    if ($LASTEXITCODE) { throw "$Name`: sc.exe says $LASTEXITCODE" }
}
function Get-UpdateTasks { foreach ($f in $folders) { Get-ScheduledTask -TaskPath $f -ErrorAction SilentlyContinue } }
# some belong to Windows itself and cannot be changed by an administrator either: those stay as they are
function Enable-UpdateTasks([string[]]$Only) {
    foreach ($t in Get-UpdateTasks) {
        if ("$($t.State)" -ne 'Disabled' -or ($Only -and ($t.TaskPath + $t.TaskName) -notin $Only)) { continue }
        $t | Enable-ScheduledTask -ErrorAction SilentlyContinue | Out-Null
    }
}

$server = Read-Value $wu 'WUServer'
$block = $server -eq 'http://localhost:8080'                      # no server: WinUtil's Win11 Creator puts it there for the time of the setup
if ($server -and -not $block -and -not $Restore) { exit 5 }

$old = Read-Value $state 'UpdatesBefore'
if ($Restore) {
    $was = Read-Value $state 'DriversBefore'
    if (-not $old -and -not $was) { return }
    if ($was) { Clear-Values $driverValues; Restore-Values ($was | ConvertFrom-Json).values }
    if ($old) {
        $old = $old | ConvertFrom-Json
        if (-not $old.v -and -not $was) { Clear-Values $driverValues }       # from when the profiles changed the drivers, too
        Clear-Values $managed
        Restore-Values $old.values
        foreach ($s in $old.services) { if ($services.Contains($s.name) -and $s.start -in 2, 3, 4 -and (Get-Start $s.name) -ne $s.start) { Set-Start $s.name $s.start $s.late } }
        $mine = @(Read-Value $state 'UpdatesTasks' | Where-Object { $_ })
        if ($mine) { Enable-UpdateTasks $mine }
    }
    foreach ($n in 'Updates', 'UpdatesBefore', 'UpdatesTasks', 'DriversBefore') { Remove-ItemProperty $state -Name $n -ErrorAction SilentlyContinue }
    $k = Get-Item $state
    if (-not $k.ValueCount -and -not $k.SubKeyCount) { Remove-Item $state }
    return
}
if ($DriversOn -or $DriversOff) {
    if (-not (Read-Value $state 'DriversBefore')) { Write-Value $state 'DriversBefore' (@{ values = @(Read-Values $driverValues) } | ConvertTo-Json -Depth 5 -Compress) 'String' }
    if ($DriversOff) {
        Write-Value $meta 'PreventDeviceMetadataFromNetwork' 1
        Write-Value $drivers 'DontPromptForWindowsUpdate' 1
        Write-Value $drivers 'DontSearchWindowsUpdate' 1
        Write-Value $drivers 'DriverUpdateWizardWuSearchEnabled' 0
        Write-Value $devices 'SearchOrderConfig' 0
        Write-Value $wu 'ExcludeWUDriversInQualityUpdate' 1
        return
    }
    Clear-Values $driverValues
    Write-Value $devices 'SearchOrderConfig' 1                    # what Windows has
    return
}
$profile_ = if ($Off) { 'off' } elseif ($Recommended) { 'recommended' } elseif ($Default) { 'default' } else { exit 2 }

if (-not $old) {
    $starts = foreach ($s in $services.Keys) { @{ name = $s; start = Get-Start $s; late = (Read-Value "HKLM:\SYSTEM\CurrentControlSet\Services\$s" 'DelayedAutostart') -eq 1 } }
    Write-Value $state 'UpdatesBefore' (@{ v = 2; values = @(Read-Values $managed); services = @($starts) } | ConvertTo-Json -Depth 5 -Compress) 'String'
    $old = Read-Value $state 'UpdatesBefore'
}
$old = $old | ConvertFrom-Json

if ($Off) {
    Write-Value $au 'NoAutoUpdate' 1
    Write-Value $au 'AUOptions' 1
    Write-Value $delivery 'DODownloadMode' 0
    foreach ($s in $services.Keys) { Stop-Service -Name $s -Force -ErrorAction SilentlyContinue; Set-Start $s 4 $false }
    # Windows' folder as Windows says it, not as a variable does, which the user could have changed
    Remove-Item -Path "$([Environment]::GetFolderPath('Windows'))\SoftwareDistribution\Download\*" -Recurse -Force -ErrorAction SilentlyContinue
    $done = @(Read-Value $state 'UpdatesTasks' | Where-Object { $_ })
    foreach ($t in Get-UpdateTasks) {
        if ("$($t.State)" -eq 'Disabled') { continue }
        if ($t | Disable-ScheduledTask -ErrorAction SilentlyContinue) { $done += $t.TaskPath + $t.TaskName }
    }
    if ($done) { Write-Value $state 'UpdatesTasks' ([string[]]@($done | Select-Object -Unique)) 'MultiString' }
    Write-Value $state 'Updates' $profile_ 'String'
    return
}

$wasOff = (Read-Value $au 'NoAutoUpdate') -eq 1 -or @($services.Keys | Where-Object { (Get-Start $_) -eq 4 }).Count -gt 0
Clear-Values $managed
if ($block) {
    foreach ($n in 'WUServer', 'WUStatusServer') { Remove-ItemProperty $wu -Name $n -ErrorAction SilentlyContinue }
    Remove-ItemProperty $au -Name 'UseWUServer' -ErrorAction SilentlyContinue
}
# from WinUtil's earlier versions: they hid the page in Windows' Settings
$explorer = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer'
if ((Read-Value $explorer 'SettingsPageVisibility') -eq 'hide:windowsupdate') { Remove-ItemProperty $explorer -Name 'SettingsPageVisibility' }

foreach ($s in $services.Keys) {
    if ((Get-Start $s) -ne 4) { continue }
    $was = $old.services | Where-Object { $_.name -eq $s }
    if ($was -and $was.start -in 2, 3) { Set-Start $s $was.start $was.late } else { Set-Start $s $services[$s] ($s -eq 'UsoSvc') }
}
if ($wasOff) {
    $mine = @(Read-Value $state 'UpdatesTasks' | Where-Object { $_ })
    Enable-UpdateTasks $mine
    Remove-ItemProperty $state -Name 'UpdatesTasks' -ErrorAction SilentlyContinue
}
# Windows' repair service for updates is protected: only its value can be set, and not always
if ((Get-Start 'WaaSMedicSvc') -eq 4) { try { Write-Value 'HKLM:\SYSTEM\CurrentControlSet\Services\WaaSMedicSvc' 'Start' 3 } catch { } }

if ($Recommended) {
    Write-Value $wu 'DeferFeatureUpdates' 1
    Write-Value $wu 'DeferFeatureUpdatesPeriodInDays' 365
    Write-Value $wu 'DeferQualityUpdates' 1
    Write-Value $wu 'DeferQualityUpdatesPeriodInDays' 4
    Write-Value $au 'AUOptions' 3                                 # download, then say so
    Write-Value $au 'AUPowerManagement' 0
}
Start-Service -Name UsoSvc -ErrorAction SilentlyContinue
Write-Value $state 'Updates' $profile_ 'String'                  # last: a failed command at the end would be exit code 1

# The licence of WinUtil, whose profiles these are:
# MIT License
#
# Copyright (c) 2022 CT Tech Group LLC
#
# Permission is hereby granted, free of charge, to any person obtaining a copy
# of this software and associated documentation files (the "Software"), to deal
# in the Software without restriction, including without limitation the rights
# to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
# copies of the Software, and to permit persons to whom the Software is
# furnished to do so, subject to the following conditions:
#
# The above copyright notice and this permission notice shall be included in all
# copies or substantial portions of the Software.
#
# THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
# IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
# FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
# AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
# LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
# OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
# SOFTWARE.
