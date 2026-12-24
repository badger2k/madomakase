# Set-SandboxFeature.ps1 - run elevated (Settings > Docker Sandbox does this with a UAC prompt, after a click on "Switch on").
#
# Docker Sandbox runs each agent in a small virtual machine and needs a feature of Windows for that, "Windows Hypervisor
# Platform". This switches it on, nothing else. It works after the next restart, which this does not do.
# -Restore switches it off again, only where it was this that switched it on (HKLM\SOFTWARE\madomakase, SandboxFeature).
param([Parameter(Mandatory = $true)][ValidatePattern('^S-1-[0-9-]+$')][string]$Sid, [switch]$Restore)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$env:PSModulePath = "$PSHOME\Modules"                            # Windows' own commands, none from a folder of the user
$state = 'HKLM:\SOFTWARE\madomakase'
$name = 'HypervisorPlatform'
if ($Restore) {
    if ((Get-ItemProperty $state -ErrorAction SilentlyContinue).SandboxFeature -ne 1) { return }
    Disable-WindowsOptionalFeature -Online -FeatureName $name -NoRestart -WarningAction SilentlyContinue | Out-Null
    Remove-ItemProperty $state -Name SandboxFeature
    $k = Get-Item $state
    if (-not $k.ValueCount -and -not $k.SubKeyCount) { Remove-Item $state }
    return
}
$off = "$((Get-WindowsOptionalFeature -Online -FeatureName $name).State)" -like 'Disabled*'
Enable-WindowsOptionalFeature -Online -FeatureName $name -All -NoRestart -WarningAction SilentlyContinue | Out-Null
if ($off) {
    if (-not (Test-Path $state)) { New-Item $state | Out-Null }
    Set-ItemProperty $state -Name SandboxFeature -Value 1 -Type DWord
}
