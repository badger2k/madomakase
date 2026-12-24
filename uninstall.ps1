<#
    Removes madomakase. A window asks what to remove; Windows asks for admin rights once, if they are needed.

    Windows Settings > Apps > Installed apps > madomakase, or .\uninstall.cmd in a clone, or:
        irm https://raw.githubusercontent.com/badger2k/madomakase/main/uninstall.ps1 | iex

    With any of these switches the window is skipped:
#>
param(
    # Remove everything without asking.
    [switch]$Quiet,
    # Keep GlazeWM / YASB / Flow Launcher installed.
    [switch]$KeepManager,
    [switch]$KeepYasb,
    [switch]$KeepFlowLauncher,
    # Keep Chris Titus Tech's PowerShell profile, if it was set up in Settings.
    [switch]$KeepShellProfile,
    # Leave the taskbar, shortcuts, mouse, animations and browser colours as they are.
    [switch]$KeepWindowsSettings,
    # Keep the configuration files and themes.
    [switch]$KeepFiles,
    # Wait for a key at the end (for the entry in Installed apps).
    [switch]$Pause
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
# started from PowerShell 7, Windows PowerShell would look for its own commands among that one's modules
if ($PSVersionTable.PSVersion.Major -lt 6) { $env:PSModulePath = ($env:PSModulePath -split ';' | Where-Object { $_ -notmatch '\\PowerShell\\|Microsoft\.PowerShell_' }) -join ';' }
# Windows' default policy for scripts also keeps some of its own commands from loading: lifted for this process only
try { Set-ExecutionPolicy Bypass -Scope Process -Force } catch { }
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$Repo = 'badger2k/madomakase'

# the folder with Common.ps1: a clone, the installed copy, or downloaded
function Get-SetupRoot {
    foreach ($d in $PSScriptRoot, "$env:LOCALAPPDATA\MadomakaseHelper\setup") {
        # (installations of 2026-12-18 lack Edition.ps1 in their copy: downloaded then)
        if ($d -and ((Test-Path "$d\setup\Edition.ps1") -or (Test-Path "$d\Edition.ps1"))) { return $d }
    }
    Write-Host "Downloading $Repo ..."
    $tmp = Join-Path $env:TEMP ('madomakase-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tmp | Out-Null
    $script:Download = $tmp                                 # deleted at the end
    Invoke-WebRequest "https://github.com/$Repo/archive/refs/heads/main.zip" -OutFile "$tmp\repo.zip" -UseBasicParsing
    Expand-Archive -Path "$tmp\repo.zip" -DestinationPath $tmp
    return (Get-ChildItem $tmp -Directory | Select-Object -First 1).FullName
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

# Chris Titus Tech's profile, only if it was set up here (tools\Set-ShellProfile.ps1): its record, or the file with our mark
$ProfileDir = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'PowerShell'
function Test-ShellProfile {
    $custom = "$ProfileDir\CTTcustom.ps1"
    (Test-Path "$HelperDir\shell-profile.json") -or ((Test-Path $custom) -and (Get-Content $custom -TotalCount 1) -match '^# written by (madomakase|winomarchy)')        # the second is the old name
}

function Get-RemovePlan([hashtable]$a) {
    $plan = @{ remove = @(@(if ($a.manager) { $script:Managers }) + @(if ($a.yasb) { $script:Bars }) + @(if ($a.zebar) { $script:Zebar }) | Where-Object { $_ }) }
    if ($a.windows) {
        if ((Test-LockKeyFree) -or (Test-LockTask -Any)) { $plan.lockkey = 'restore' }
        $before = Get-CursorBefore
        if ((Test-CursorKept) -and "$before" -ne '0') { $plan.cursor = $before }
        if (Test-BrowserKeysOpen) { $plan.browser = 'revoke' }
        if (Get-RegValue 'HKLM:\SOFTWARE\madomakase' 'UpdatesBefore') { $plan.updates = 'restore' }
    }
    if (Test-VpnTask -Any) { $plan.vpn = 'remove' }                 # of no use without the bar
    if (Get-GuardedBrowsers -Any) { $plan.guard = 'remove' }
    $plan
}

function Test-PlanEmpty([hashtable]$Plan) { -not ($Plan.remove.Count -or $Plan.lockkey -or $Plan.vpn -or $Plan.guard -or $Plan.updates -or $null -ne $Plan.cursor -or $Plan.browser) }

function Read-Choices {
    $names = Join-Words @($Edition.Programs | ForEach-Object { $_.name })
    $items = @(
        @{ Heading = 'Programs' }
        if ($script:Managers) { @{ Key = 'manager'; Text = $names; Value = $true } }
        if ($script:Bars) { @{ Key = 'yasb'; Text = 'YASB, the bar'; Value = $true } }
        if ($script:Zebar) { @{ Key = 'zebar'; Text = 'Zebar'; Value = $true; Hint = 'A bar that GlazeWM installed along' } }
        if ($script:Flow) { @{ Key = 'flow'; Text = 'Flow Launcher'; Value = $true; Hint = 'Keep it if you used it before' } }
        if ($script:Profile7) { @{ Key = 'profile'; Text = 'PowerShell profile (Chris Titus Tech)'; Value = $true; Hint = 'The one from before comes back; zoxide and oh-my-posh stay' } }
        @{ Heading = 'Windows' }
        @{ Key = 'windows'; Text = 'Put Windows back as it was'; Value = $true; Hint = 'Taskbar, wallpaper, accent colour, Win+L, Win+Q, Win+K, focus follows mouse, animations, mouse pointer, browser colours, Windows Update' }
        @{ Heading = 'Files' }
        @{ Key = 'files'; Text = 'Delete settings and themes'; Value = $true; Hint = "A backup goes to $($Edition.BackupDir)" }
    )
    $a = Show-Setup "Remove $($Edition.Name)" 'The desktop stops and no longer starts at sign-in. PowerShell 7, Windows Terminal, the font and your wallpapers stay.' @(, $items) 'Remove' {
        param($a) if (Test-PlanEmpty (Get-RemovePlan $a)) { Tr 'No admin rights needed.' } else { Tr 'Windows will ask for admin rights once.' }
    }
    return $a
}

# Our one line in YASB's .env (Settings > Bar > Draw without the graphics card); the rest of that file is the user's
function Remove-EnvLine([string]$File) {
    if (-not (Test-Path -LiteralPath $File)) { return }
    $text = [IO.File]::ReadAllText($File)
    $now = $text -replace '(?m)^QSG_RHI_PREFER_SOFTWARE_RENDERER=1 # madomakase:no_graphics_card\r?(\n|\z)', ''
    if ($now -eq $text) { return }
    if ($now) { [IO.File]::WriteAllText($File, $now, (New-Object Text.UTF8Encoding $false)) } else { Remove-Item -LiteralPath $File -Force }
}

# Deletes exactly what the installer put there
function Remove-Files {
    $list = @($Edition.Files) + "$env:LOCALAPPDATA\YASB", $ThemeDir
    if ($env:YASB_CONFIG_HOME) { $list += "$BarDir\config.yaml", $BarFile; Remove-EnvLine "$BarDir\.env"; Write-Ok "the rest of $BarDir stays" } else { $list += $BarDir }
    foreach ($f in $list) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Recurse -Force -ErrorAction SilentlyContinue; if (Test-Path -LiteralPath $f) { Write-Note "could not delete all of $f" } } }
}

function Invoke-Uninstall([string]$Root) {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    if ((New-Object Security.Principal.WindowsPrincipal $id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Please run this from a normal (non-administrator) window; Windows asks for admin rights once where they are needed.'
    }
    Add-NativeHelpers
    $script:Managers = @(Find-Removable $Edition.Programs)
    $script:Bars = @(Find-Removable @{ id = 'AmN.yasb'; name = 'YASB'; match = '^YASB' })
    $script:Zebar = @(Find-Removable @{ id = 'glzr-io.zebar'; name = 'Zebar'; match = '^Zebar$' })
    $script:Flow = Find-App '^Flow Launcher'
    $script:Profile7 = Test-ShellProfile
    if ($script:Unattended) { $a = @{ manager = -not $KeepManager; yasb = -not $KeepYasb; zebar = -not $KeepManager; flow = -not $KeepFlowLauncher; profile = -not $KeepShellProfile; windows = -not $KeepWindowsSettings; files = -not $KeepFiles } }
    else { $a = Read-Choices }
    if (-not $a) { Write-Host 'Cancelled, nothing was changed.'; return }
    $plan = Get-RemovePlan $a

    $left = $false
    $wt = "$env:LOCALAPPDATA\Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json"
    Write-Step 'Backing up the settings'
    Backup-Files $Edition.BackupDir (@($Edition.Files) + "$BarDir\config.yaml", $BarFile, "$HelperDir\settings.json", "$ProfileDir\Microsoft.PowerShell_profile.ps1", "$ProfileDir\CTTcustom.ps1", $wt, "$env:APPDATA\FlowLauncher\Settings\Settings.json")

    if ($a.windows -and (Test-Path "$ThemeDir\Set-$ThemeName.ps1") -and (Get-HelperSetting 'browser_theme' $false)) {
        Write-Step 'Taking the theme out of the web browsers'
        $pwsh = Get-Command pwsh -ErrorAction SilentlyContinue | Select-Object -First 1
        Set-HelperSetting 'browser_theme' $false
        if ($pwsh) { & $pwsh.Source -NoProfile -ExecutionPolicy Bypass -File "$ThemeDir\Set-$ThemeName.ps1" -Reapply -NoWallpaper | Where-Object { $_ -match 'browsers' } | ForEach-Object { Write-Ok ([string]$_).Trim() } }
        else { Write-Note 'PowerShell 7 is missing: the theme stays in Firefox-based browsers (chrome\userChrome.css in the profile)' }
    }

    Write-Step "Stopping $($Edition.Manager), the bar and the helper"
    # the running helper puts the taskbar and the touchpad's swipes back itself
    Set-HelperSetting 'taskbar' $(if ($a.windows -and -not (Get-WindowsState).taskbar_autohide) { 'shown' } else { 'autohide' })
    if ($a.windows) { Set-HelperSetting 'touchpad_swipes' $false }
    if (Get-Mine $HelperName) { Start-Sleep -Seconds 3 }
    Stop-Desktop
    [MadoNative]::ShowTaskbars()
    $startup = [Environment]::GetFolderPath('Startup')
    foreach ($l in $Edition.Startup) { Remove-Item (Join-Path $startup $l) -ErrorAction SilentlyContinue }

    if (-not (Test-PlanEmpty $plan)) {
        Write-Step 'Removing what needs admin rights'
        $r = Invoke-Admin $Root $plan
        if ($r.Declined) { Write-Note 'Admin rights were declined: those parts stay. Run this again to remove them.' }
        $left = $r.Declined -or $r.Failed.Count
    }
    if ($a.flow -and $script:Flow) {
        Write-Step 'Removing Flow Launcher'
        & { $ErrorActionPreference = 'Continue'; winget uninstall --id Flow-Launcher.Flow-Launcher -e --silent --accept-source-agreements --disable-interactivity | Out-Host }
        if ($LASTEXITCODE -ne 0) { Write-Note "winget: exit code $LASTEXITCODE; Flow Launcher is also in Windows Settings > Apps" }
    }
    if ($a.profile -and $script:Profile7) {
        Write-Step 'Removing the PowerShell profile'
        & { $ErrorActionPreference = 'Continue'
            & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Get-SetupFile $Root 'Set-ShellProfile.ps1') -Restore 2>&1 | ForEach-Object { Write-Ok "$_" } }
        if ($LASTEXITCODE -ne 0) { Write-Note "the PowerShell profile could not be removed; it is in $ProfileDir" }
    }
    if ($a.windows) { Write-Step 'Putting Windows settings back'; Restore-WindowsState
        # Windows shows its notifications again
        if (Test-Path "$HelperDir\$HelperName.exe") { Start-Process "$HelperDir\$HelperName.exe" '--notifications', 'restore' -Wait }
        Write-Ok 'Win+Q and Win+K at the next sign-in' }
    if ($a.files) {
        Write-Step 'Deleting settings and themes'
        # the calendars' passwords, in Windows Credential Manager
        if (Test-Path "$HelperDir\$HelperName.exe") { Start-Process "$HelperDir\$HelperName.exe" '--calendar', 'forget' -Wait }
        # the sandboxes for secure answers in the AI popup (tools\AiSandbox.cs); your own ones stay
        if ($null -ne (Get-HelperSetting 'ai_sandbox') -and (Test-Path "$HelperDir\$HelperName.exe")) { Start-Process "$HelperDir\$HelperName.exe" '--ai', 'sandbox-forget' -Wait }
        Remove-Files; Remove-AlacrittyImport
    }

    # the helper itself, and its entry in Installed apps, unless something is left to do
    $keep = @()
    if ($left) { $keep = 'setup', 'windows-before.json' } elseif (-not $a.files) { $keep = @('settings.json') }
    if (-not $a.windows) { $keep += 'windows-before.json', 'wallpaper-before.jpg', 'wallpaper-before.png', 'wallpaper-before.bmp' }
    if (-not $a.profile) { $keep += 'shell-profile.json' }     # what was there before it, for a later installation
    Set-Location $HOME
    # the kept installer, and that it was not finished (setup\Repair.ps1)
    Remove-Item "$($Edition.BackupDir)\installer", "$($Edition.BackupDir)\installer.new", "$($Edition.BackupDir)\unfinished.json" -Recurse -Force -ErrorAction SilentlyContinue
    Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce' -Name $Edition.Name -ErrorAction SilentlyContinue
    Remove-Item "HKCU:\Software\$($Edition.Name)-session" -Recurse -ErrorAction SilentlyContinue      # "the guide was shown in this sign-in"
    # Moonlight's own setting, if it was switched on here (tools\MoonlightKeys.cs)
    if ((Get-HelperSetting 'moonlight_keys_done') -eq $true -and (Get-RegValue 'HKCU:\Software\Moonlight Game Streaming Project\Moonlight' 'capturesyskeys') -eq 2) { Set-ItemProperty 'HKCU:\Software\Moonlight Game Streaming Project\Moonlight' -Name 'capturesyskeys' -Value 0 -ErrorAction SilentlyContinue }
    Get-ChildItem $HelperDir -Force -ErrorAction SilentlyContinue | Where-Object Name -notin $keep | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    if (-not (Get-ChildItem $HelperDir -Force -ErrorAction SilentlyContinue)) { Remove-Item $HelperDir -Force -ErrorAction SilentlyContinue }
    if (-not $left) { Remove-Item "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$($Edition.Name)" -Recurse -ErrorAction SilentlyContinue }

    if ($left) { Write-Host "`nAlmost done: some parts are still there (see above)." -ForegroundColor Yellow }
    else { Write-Host "`nDone. Sign out and back in once so that every change takes effect." -ForegroundColor Green }
}

$script:Download = $null
try {
    $script:Unattended = [bool]($Quiet -or $KeepShellProfile -or $KeepManager -or $KeepYasb -or $KeepFlowLauncher -or $KeepWindowsSettings -or $KeepFiles)
    $Root = Get-SetupRoot
    # read as text: a script file would be blocked by Windows' default execution policy when run via `irm | iex`
    foreach ($f in 'Common.ps1', 'Edition.ps1', 'Rename.ps1') {
        if ($f -eq 'Rename.ps1' -and -not (Test-Path "$Root\setup\$f")) { continue }        # the installed copy: nothing old there
        $path = if (Test-Path "$Root\setup\$f") { "$Root\setup\$f" } else { "$Root\$f" }
        . ([scriptblock]::Create([IO.File]::ReadAllText($path)))
    }
    if ((Get-Command Test-OldDesktop -ErrorAction SilentlyContinue) -and (Test-OldDesktop)) { Use-OldPlaces; $Edition.Name = $OldPlaces.Name }        # never updated since the new name
    Invoke-Uninstall $Root
}
catch {
    Write-Host "`nUninstall failed: $($_.Exception.Message)" -ForegroundColor Red
    if ($_.InvocationInfo) { Write-Host "  at line $($_.InvocationInfo.ScriptLineNumber): $($_.InvocationInfo.Line.Trim())" -ForegroundColor DarkGray }
}
finally {
    if ($script:Download) { Remove-Item -LiteralPath $script:Download -Recurse -Force -ErrorAction SilentlyContinue; $script:Download = $null }
}
if ($Pause) { Write-Host ''; Read-Host 'Press Enter to close' | Out-Null }
