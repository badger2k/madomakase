# Set-SandboxFeature.ps1 - run elevated (Settings > Docker Sandbox does this with a UAC prompt, after a click on "Switch on").
#
# Docker Sandbox runs each agent in a small virtual machine and needs a feature of Windows for that, "Windows Hypervisor
# Platform". This switches it on, nothing else. It works after the next restart, which this does not do.
param([Parameter(Mandatory = $true)][ValidatePattern('^S-1-[0-9-]+$')][string]$Sid)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Enable-WindowsOptionalFeature -Online -FeatureName HypervisorPlatform -All -NoRestart | Out-Null
