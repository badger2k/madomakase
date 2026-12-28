# Edition.ps1 - names, programs and files of madomakase, for the installer and the uninstaller.
$GlzrDir = Join-Path $HOME '.glzr'
$GlazeFile = "$GlzrDir\glazewm\config.yaml"
$GlazeLink = 'GlazeWM.lnk'; $BarLink = 'madomakase.lnk'            # in the Startup folder
$Edition = @{
    Name      = 'madomakase'
    Manager   = 'GlazeWM'
    BackupDir = Join-Path $HOME '.madomakase-backup'
    # installed for all users, with the versions this configuration was tested with
    Programs  = @(
        @{ id = 'glzr-io.glazewm'; name = 'GlazeWM'; match = '^GlazeWM\b'; version = '3.10.1' }
    )
    Hover     = [ordered]@{ windows = 'All windows'; glazewm = "GlazeWM's own (those it manages)"; off = 'Off' }
    Startup   = @('GlazeWM.lnk')
    # its own configuration files: backed up by the installer, deleted by the uninstaller
    Files     = @("$GlzrDir\glazewm\config.yaml")
}

$AllPrograms = $Edition.Programs
# "Just features and bar" (JustBar.ps1): without GlazeWM and what belongs to it. A GlazeWM or Flow Launcher on such a PC is the user's own
function Test-JustBar { [bool](Get-HelperSetting 'just_bar' $false) }
function Use-JustBar { $Edition.Manager = 'madomakase'; $Edition.Programs = @(); $Edition.Startup = @($BarLink); $Edition.Files = @("$HelperDir\keys.yaml") }
function Use-AllParts { $Edition.Manager = 'GlazeWM'; $Edition.Programs = $AllPrograms; $Edition.Startup = @($GlazeLink); $Edition.Files = @($GlazeFile) }

# programs of this user only: other users of the PC may have madomakase running too (see UserSwitch.cs)
function Get-Mine([string[]]$Name) { $s = (Get-Process -Id $PID).SessionId; Get-Process $Name -ErrorAction SilentlyContinue | Where-Object SessionId -eq $s }

function Stop-Desktop {
    $ErrorActionPreference = 'Continue'
    if ((Test-JustBar) -or $Edition.Manager -ne 'GlazeWM') {
        Get-Mine yasb, MadomakaseHelper, MadomakaseSettings, VirtToggle | Stop-Process -Force -ErrorAction SilentlyContinue
        Get-Mine mado | Where-Object Path -eq "$HelperDir\bin\mado.exe" | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Seconds 2
        return
    }
    # GlazeWM runs with more rights than this script: it can be asked to quit, but not be stopped. That takes a moment.
    Get-Mine madomakase-start, winomarchy-start | Stop-Process -Force -ErrorAction SilentlyContinue      # would start GlazeWM again (the second is the old name)
    if (Get-Mine glazewm) {
        $exe = "$env:ProgramFiles\glzr.io\GlazeWM\cli\glazewm.exe", "$env:ProgramFiles\glzr.io\GlazeWM\glazewm.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
        for ($i = 0; $i -lt 40 -and (Get-Mine glazewm); $i++) {
            if ($exe -and $i % 20 -eq 0) { & $exe command wm-exit 2>$null | Out-Null }       # once more after five seconds
            Start-Sleep -Milliseconds 250
        }
        Get-Mine glazewm | Stop-Process -Force -ErrorAction SilentlyContinue
        if (Get-Mine glazewm) { Write-Note 'GlazeWM does not quit: sign out and back in afterwards, so that it starts anew.' }
    }
    # zebar: the bar of earlier versions, which would otherwise stay on the screen next to YASB
    Get-Mine yasb, zebar, Flow.Launcher, MadomakaseHelper, MadomakaseSettings, MadomakaseThemes, OmarchyHelper, OmarchySettings, OmarchyThemes, VirtToggle | Stop-Process -Force -ErrorAction SilentlyContinue        # old names
    Get-Mine mado | Where-Object Path -eq "$HelperDir\bin\mado.exe" | Stop-Process -Force -ErrorAction SilentlyContinue       # there are other programs with that name
    Start-Sleep -Seconds 2
}

# the options MadomakaseHelper is started with now (Omarchy...: the old name)
function Get-InstalledHelperArgs {
    $file = if (Test-JustBar) { "$HelperDir\full\config.yaml" } else { $GlazeFile }        # for the way back (JustBar.ps1)
    if ((Test-Path $file) -and (Get-Content $file -Raw) -match '(?m)^\s*- "shell-exec [^"]*(?:Madomakase|Omarchy)Helper\.exe( --[a-z -]+)?"\s*$') { ([string]$Matches[1]).Trim() } else { '' }
}
