# Edition.ps1 - what is particular to this edition (GlazeWM). The other files in setup\ are the same in both.
$GlzrDir = Join-Path $HOME '.glzr'
$Edition = @{
    Name      = 'winomarchy'
    Manager   = 'GlazeWM'
    BackupDir = Join-Path $HOME '.winomarchy-backup'
    # installed for all users, with the versions this configuration was tested with
    Programs  = @(
        @{ id = 'glzr-io.glazewm'; name = 'GlazeWM'; match = '^GlazeWM\b'; version = '3.10.1' }
    )
    Hover     = [ordered]@{ windows = "Windows' own (every window)"; glazewm = "GlazeWM's (tiled windows only)"; off = 'Off' }
    Startup   = @('GlazeWM.lnk')
    # its own configuration files: backed up by the installer, deleted by the uninstaller
    Files     = @("$GlzrDir\glazewm\config.yaml")
}

function Stop-Desktop {
    $ErrorActionPreference = 'Continue'
    if (Get-Process glazewm -ErrorAction SilentlyContinue) {
        $exe = "$env:ProgramFiles\glzr.io\GlazeWM\cli\glazewm.exe", "$env:ProgramFiles\glzr.io\GlazeWM\glazewm.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
        if ($exe) { & $exe command wm-exit 2>$null | Out-Null }
        Start-Sleep -Seconds 1
    }
    # zebar: the bar of earlier versions, which would otherwise stay on the screen next to YASB
    Get-Process glazewm, yasb, zebar, Flow.Launcher, OmarchyHelper, OmarchySettings, OmarchyThemes, VirtToggle -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 2
}

# the options OmarchyHelper is started with now
function Get-InstalledHelperArgs {
    $file = "$GlzrDir\glazewm\config.yaml"
    if ((Test-Path $file) -and (Get-Content $file -Raw) -match '(?m)^\s*- "shell-exec [^"]*OmarchyHelper\.exe( --[a-z -]+)?"\s*$') { ([string]$Matches[1]).Trim() } else { '' }
}
