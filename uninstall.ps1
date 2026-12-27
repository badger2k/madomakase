<#
    Removes madomakase. A window asks what to remove; Windows asks for admin rights once, if they are needed.

    Windows Settings > Apps > Installed apps > madomakase, or .\uninstall.cmd in a clone, or:
        irm https://raw.githubusercontent.com/badger2k/madomakase/main/uninstall.ps1 | iex

    With any of these switches the window is skipped:
#>
param(
    # Remove without asking what the window suggests: everything that came with madomakase, not what was there before it.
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

$OurKey = 'HKLM:\SOFTWARE\madomakase'
# What is ticked in the window, and what counts without it: what was there before madomakase stays. Where that is not known, what
# madomakase needs goes, and what other programs may use stays.
function Get-Suggested {
    @{
        manager = [bool]$script:Managers -and (Test-Before 'glazewm') -ne $true
        yasb    = [bool]$script:Bars -and (Test-Before 'yasb') -ne $true
        zebar   = [bool]$script:Zebar -and (Test-Before 'zebar') -ne $true
        flow    = [bool]$script:Flow -and (Test-Before 'flow') -ne $true
        font    = [bool]$script:Font -and (Test-Before 'font') -eq $false
        pwsh    = [bool]($script:Pwsh7 -or $script:PwshStore) -and (Test-Before 'pwsh') -eq $false
        profile = [bool]$script:Profile7
        # Docker Sandbox does not run without it
        sandbox = (Get-RegValue $OurKey 'SandboxFeature') -eq 1 -and -not (Get-Command sbx -ErrorAction SilentlyContinue)
        tasks   = [bool](Get-RegValue $OurKey 'TaskServer')
        windows = $true; files = $true; pictures = $true
    }
}

function Get-RemovePlan([hashtable]$a) {
    $plan = @{ remove = @(@(if ($a.manager) { $script:Managers }) + @(if ($a.yasb) { $script:Bars }) + @(if ($a.zebar) { $script:Zebar }) + @(if ($a.font) { $script:Font }) + @(if ($a.pwsh) { $script:Pwsh7 }) | Where-Object { $_ }) }
    if ($a.windows) {
        if ((Test-LockKeyFree) -or (Test-LockTask -Any)) { $plan.lockkey = 'restore' }
        $before = Get-CursorBefore
        if ((Test-CursorKept) -and "$before" -ne '0') { $plan.cursor = $before }
        if (Test-BrowserKeysOpen) { $plan.browser = 'revoke' }
        if ((Get-RegValue $OurKey 'UpdatesBefore') -or (Get-RegValue $OurKey 'DriversBefore')) { $plan.updates = 'restore' }
        if (Get-RegValue $OurKey 'HypervisorBefore') { $plan.hypervisor = 'restore' }
    }
    if ($a.sandbox) { $plan.sandbox = 'restore' }
    if ($a.tasks) { $plan.tasks = 'remove' }
    if (Test-VpnTask -Any) { $plan.vpn = 'remove' }                 # of no use without the bar
    if (Get-GuardedBrowsers -Any) { $plan.guard = 'remove' }
    $plan
}

function Test-PlanEmpty([hashtable]$Plan) { -not ($Plan.remove.Count -or $Plan.lockkey -or $Plan.vpn -or $Plan.guard -or $Plan.updates -or $Plan.sandbox -or $Plan.tasks -or $Plan.hypervisor -or $null -ne $Plan.cursor -or $Plan.browser) }

function Read-Choices {
    $names = Join-Words @($Edition.Programs | ForEach-Object { $_.name })
    $v = Get-Suggested
    $there = 'It was there before madomakase'
    $shared = 'Other programs may use it by now'
    $left = @(
        @{ Heading = 'Programs' }
        if ($script:Managers) { @{ Key = 'manager'; Text = $names; Value = $v.manager; Hint = $(if (Test-Before 'glazewm') { $there }) } }
        if ($script:Bars) { @{ Key = 'yasb'; Text = 'YASB, the bar'; Value = $v.yasb; Hint = $(if (Test-Before 'yasb') { $there }) } }
        if ($script:Zebar) { @{ Key = 'zebar'; Text = 'Zebar'; Value = $v.zebar; Hint = $(if (Test-Before 'zebar') { $there } else { 'A bar that GlazeWM installed along' }) } }
        if ($script:Flow) { @{ Key = 'flow'; Text = 'Flow Launcher'; Value = $v.flow; Hint = $(if (Test-Before 'flow') { $there } elseif ($null -eq (Test-Before 'flow')) { 'Keep it if you used it before' }) } }
        if ($script:Profile7) { @{ Key = 'profile'; Text = 'PowerShell profile (Chris Titus Tech)'; Value = $v.profile; Hint = 'The one from before comes back; zoxide and oh-my-posh stay' } }
        if ($script:Pwsh7 -or $script:PwshStore) { @{ Key = 'pwsh'; Text = 'PowerShell 7'; Value = $v.pwsh; Hint = $(if (Test-Before 'pwsh') { $there } else { $shared }) } }
        if ($script:Font) { @{ Key = 'font'; Text = 'JetBrainsMono Nerd Font'; Value = $v.font; Hint = $(if (Test-Before 'font') { $there } else { $shared }) } }
    )
    if (Get-RegValue $OurKey 'TaskServer') { $left += @{ Key = 'tasks'; Text = 'The server for your tasks'; Value = $v.tasks; Hint = 'With its lists and the calendar. A last copy goes to the folder madomakase-backup' } }
    $right = @(
        @{ Heading = 'Windows settings' }
        @{ Key = 'windows'; Text = 'Put Windows back as it was'; Value = $true; Hint = 'Taskbar, wallpaper, accent colour, Win+L, Win+Q, Win+S, Win+K, focus follows mouse, animations, mouse pointer, touchpad, notifications, browser colours, Windows Terminal, Windows Update and drivers' }
        if ((Get-RegValue $OurKey 'SandboxFeature') -eq 1) { @{ Key = 'sandbox'; Text = 'Switch off Windows Hypervisor Platform'; Value = $v.sandbox; Hint = 'Switched on for Docker Sandbox, which does not run without it. Emulators may use it, too' } }
        @{ Heading = 'Files' }
        @{ Key = 'files'; Text = 'Delete settings and themes'; Value = $true; Hint = "A backup goes to $($Edition.BackupDir)" }
        @{ Key = 'pictures'; Text = "Delete the themes' wallpapers"; Value = $true; Hint = 'In Pictures\Wallpapers. Your own pictures stay' }
    )
    $a = Show-Setup "Remove $($Edition.Name)" 'The desktop stops and no longer starts at sign-in. Windows Terminal stays, and so do programs that you installed from Settings.' @($left, $right) 'Remove' {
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

# Deletes what the installer and the programs put there, then puts back what stood in its place before
function Remove-Files {
    $list = @($Edition.Files) + "$GlzrDir\glazewm\config.new.yaml", "$GlzrDir\glazewm\config.yaml.bak", $ThemeDir, "$env:LOCALAPPDATA\madomakase-pictures"
    if (-not (Find-App '^GlazeWM\b')) { $list += "$GlzrDir\glazewm\errors.log" }
    # not known what else was there: a style from YASB 2 is not ours
    $style = "$BarDir\styles.css"
    $kept = if (-not (Find-Before 'yasb').Known -or (Find-Before 'yasb').File -like '*.yaml') { if (Test-Path -LiteralPath $style) { [IO.File]::ReadAllBytes($style) } }
    if ($env:YASB_CONFIG_HOME) { $list += "$BarDir\config.yaml", $BarFile; Remove-EnvLine "$BarDir\.env"; Write-Ok "the rest of $BarDir stays" }
    else { $list += $BarDir; if ((Test-Before 'yasb') -ne $true) { $list += "$env:LOCALAPPDATA\YASB" } }
    foreach ($f in $list) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Recurse -Force -ErrorAction SilentlyContinue; if (Test-Path -LiteralPath $f) { Write-Note "could not delete all of $f" } } }
    if ($kept -and -not (Test-Path -LiteralPath $style)) { New-Item -ItemType Directory -Force -Path $BarDir | Out-Null; [IO.File]::WriteAllBytes($style, $kept) }
    Restore-Configs
    foreach ($d in "$GlzrDir\glazewm", $GlzrDir, $BarDir, (Split-Path $BarDir)) { if ($d -like "$HOME\*") { Remove-EmptyFolder $d } }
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
    $script:Font = @(Find-Removable @{ id = 'DEVCOM.JetBrainsMonoNerdFont'; name = 'the JetBrainsMono Nerd Font'; match = '^JetBrainsMono Nerd Font' })
    $script:Pwsh7 = @(Find-Removable @{ id = 'Microsoft.PowerShell'; name = 'PowerShell 7'; match = '^PowerShell 7' })
    $script:PwshStore = Get-AppxPackage Microsoft.PowerShell -ErrorAction SilentlyContinue         # winget installs it for the user alone, without an entry of its own
    if ($script:Unattended) { 
        $a = Get-Suggested
        foreach ($k in @{ manager = $KeepManager; zebar = $KeepManager; yasb = $KeepYasb; flow = $KeepFlowLauncher; profile = $KeepShellProfile; windows = $KeepWindowsSettings; sandbox = $KeepWindowsSettings; tasks = $KeepFiles; files = $KeepFiles; pictures = $KeepFiles }.GetEnumerator()) { if ($k.Value) { $a[$k.Key] = $false } }
    }
    else { $a = Read-Choices }
    if (-not $a) { Write-Host 'Cancelled, nothing was changed.'; return }
    $plan = Get-RemovePlan $a

    $left = $false
    $wt = (Get-TerminalFiles)['WindowsTerminal.settings.json']
    $deaf = (Test-Path "$HelperDir\mic.json") -and (Read-Text "$HelperDir\mic.json") -match '"muted":\s*true'
    Write-Step 'Backing up the settings'
    Backup-Files $Edition.BackupDir (@($Edition.Files) + "$BarDir\config.yaml", $BarFile, "$HelperDir\settings.json", "$ProfileDir\Microsoft.PowerShell_profile.ps1", "$ProfileDir\CTTcustom.ps1", $wt, $FlowSettings)
    $again = $a.windows -and $script:Flow -and (Get-Mine Flow.Launcher)

    if ($a.windows -and (Test-Path "$ThemeDir\Set-$ThemeName.ps1") -and (Get-HelperSetting 'browser_theme' $false)) {
        Write-Step 'Taking the theme out of the web browsers'
        $pwsh = Get-Command pwsh -ErrorAction SilentlyContinue | Select-Object -First 1
        Set-HelperSetting 'browser_theme' $false
        if ($pwsh) { & $pwsh.Source -NoProfile -ExecutionPolicy Bypass -File "$ThemeDir\Set-$ThemeName.ps1" -Reapply -NoWallpaper | Where-Object { $_ -match 'browsers' } | ForEach-Object { Write-Ok ([string]$_).Trim() } }
        else { Write-Note 'PowerShell 7 is missing: the theme stays in Firefox-based browsers (chrome\userChrome.css in the profile)' }
    }

    # the lists and the calendar on the server of this PC go with it: a last copy, while everything still runs
    if ($a.tasks -and (Test-Path "$HelperDir\$HelperName.exe") -and (Test-Path "$HelperDir\CalendarBackup.cs")) {
        $p = Start-Process "$HelperDir\$HelperName.exe" '--calendar keep' -PassThru; $null = $p.Handle
        if (-not $p.WaitForExit(120000)) { $p | Stop-Process -Force; $null = $p.WaitForExit(5000) }
        if ($p.ExitCode -ne 0) {
            Write-Note 'The tasks and the calendar on your server could not be copied, so the server stays. Run this again to remove it without a copy.'
            $plan.Remove('tasks'); $left = $true
        }
    }

    Write-Step "Stopping $($Edition.Manager), the bar and the helper"
    # the running helper puts the taskbar and the touchpad's swipes back itself
    Set-HelperSetting 'taskbar' $(if ($a.windows -and -not (Get-WindowsState).taskbar_autohide) { 'shown' } else { 'autohide' })
    if ($a.windows) { Set-HelperSetting 'touchpad_swipes' $false }
    if (Get-Mine $HelperName) { Start-Sleep -Seconds 3 }
    Stop-Desktop
    [MadoNative]::ShowTaskbars(); [MadoNative]::ShowPointer()
    # open windows look as Windows draws them again. An older helper does not know this and would start as usual
    if ((Test-Path "$HelperDir\$HelperName.exe") -and (Test-Path "$HelperDir\$HelperName.cs") -and (Read-Text "$HelperDir\$HelperName.cs").Contains('"--let-go"')) {
        $p = Start-Process "$HelperDir\$HelperName.exe" '--let-go' -PassThru
        if (-not $p.WaitForExit(15000)) { $p | Stop-Process -Force }
        # the picture of the sign-in screen, if one was chosen in Settings > Wallpaper and is still there
        if ($a.windows -and (Get-HelperSetting 'signin') -and (Read-Text "$HelperDir\$HelperName.cs").Contains('"--sign-in"')) {
            $p = Start-Process "$HelperDir\$HelperName.exe" '--sign-in restore' -PassThru
            if (-not $p.WaitForExit(30000)) { $p | Stop-Process -Force }
        }
    }
    $startup = [Environment]::GetFolderPath('Startup')
    foreach ($l in $Edition.Startup) {
        Remove-Item (Join-Path $startup $l) -ErrorAction SilentlyContinue
        Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder' -Name $l -ErrorAction SilentlyContinue      # Task Manager's note about it
    }

    if (-not (Test-PlanEmpty $plan)) {
        Write-Step 'Removing what needs admin rights'
        $r = Invoke-Admin $Root $plan
        if ($r.Declined) { Write-Note 'Admin rights were declined: those parts stay. Run this again to remove them.' }
        $left = $left -or $r.Declined -or $r.Failed.Count
    }
    if ($a.flow -and $script:Flow) {
        Write-Step 'Removing Flow Launcher'
        if (Get-Command winget -ErrorAction SilentlyContinue) { & { $ErrorActionPreference = 'Continue'; winget uninstall --id Flow-Launcher.Flow-Launcher -e --silent --accept-source-agreements --disable-interactivity | Out-Host } }
        # winget wants the internet even for this: then Flow Launcher's own uninstaller
        $own = "$env:LOCALAPPDATA\FlowLauncher\Update.exe"
        if ((Find-App '^Flow Launcher') -and (Test-Path -LiteralPath $own)) { $p = Start-Process $own '--uninstall -s' -PassThru; if (-not $p.WaitForExit(120000)) { $p | Stop-Process -Force } }
        if (Find-App '^Flow Launcher') { Write-Note 'Flow Launcher could not be removed; it is also in Windows Settings > Apps' }
    }
    Remove-LauncherPlugin
    if ($script:Flow -and $a.flow) { Remove-LauncherRest ($a.files -and (Test-Before 'flow') -eq $false) }
    elseif ($script:Flow -and $a.windows) {
        try { Restore-Launcher; Write-Ok 'Flow Launcher: look and options as before' } catch { Write-Note "Flow Launcher's settings could not be put back: $($_.Exception.Message)" }
    }
    if ($a.profile -and $script:Profile7) {
        Write-Step 'Removing the PowerShell profile'
        & { $ErrorActionPreference = 'Continue'
            & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Get-SetupFile $Root 'Set-ShellProfile.ps1') -Restore 2>&1 | ForEach-Object { Write-Ok "$_" } }
        if ($LASTEXITCODE -ne 0) { Write-Note "the PowerShell profile could not be removed; it is in $ProfileDir" }
    }
    # Windows shows its notifications again, whatever else stays: nobody else would
    if (Test-Path "$HelperDir\$HelperName.exe") { Start-Process "$HelperDir\$HelperName.exe" '--notifications', 'restore' -Wait }
    if ($a.windows) { Write-Step 'Putting Windows settings back'; Restore-WindowsState; Restore-Touchpad
        Restore-Terminals ($a.profile -or -not $script:Profile7)
        Write-Ok 'Win+Q, Win+S, Win+K and Win+O at the next sign-in' }
    if ($a.pictures) { Write-Step "Deleting the themes' wallpapers"; Remove-ThemePictures }              # they are named in a file of the themes
    if ($a.files) {
        Write-Step 'Deleting settings and themes'
        # the passwords of calendars and of the list of tasks, in Windows Credential Manager
        if (Test-Path "$HelperDir\$HelperName.exe") { Start-Process "$HelperDir\$HelperName.exe" '--calendar', 'forget' -Wait }
        # the sandboxes for secure answers in the AI popup (tools\AiSandbox.cs); your own ones stay
        if ($null -ne (Get-HelperSetting 'ai_sandbox') -and (Test-Path "$HelperDir\$HelperName.exe")) { Start-Process "$HelperDir\$HelperName.exe" '--ai', 'sandbox-forget' -Wait }
        Remove-Files; Remove-AlacrittyImport; Remove-LoadedFonts
        Remove-Item "$($Edition.BackupDir)\versions" -Recurse -Force -ErrorAction SilentlyContinue          # earlier versions, for Settings > Madomakase Updates > Go back
    }
    if ($a.pwsh) { Clear-PwshStart }
    if ($a.pwsh -and $script:PwshStore) {
        Write-Step 'Removing PowerShell 7'
        try { $script:PwshStore | Remove-AppxPackage -ErrorAction Stop } catch { Write-Note "PowerShell 7 could not be removed: $($_.Exception.Message). It is also in Windows Settings > Apps" }
    }
    if ($a.windows -and $again -and -not $a.flow) { Start-Process "$env:LOCALAPPDATA\FlowLauncher\Flow.Launcher.exe" }

    try { Set-CommandPath $false } catch { Write-Note "mado is still in your Path: $($_.Exception.Message)" }
    # the helper itself, and its entry in Installed apps, unless something is left to do
    $keep = @()
    if ($left) { $keep = 'setup', 'windows-before.json', 'before' } elseif (-not $a.files) { $keep = 'settings.json', 'before', 'reminders.json', 'tasks-sync.json', 'tasks-sync-ai.json', 'task-answers', 'remote-book.json', 'messages-book.json' }     # your configuration from before is put back when these go
    if (-not $a.windows) { $keep += 'windows-before.json', 'before', 'wallpaper-before.jpg', 'wallpaper-before.png', 'wallpaper-before.bmp', 'signin-before.jpg', 'signin-before.png', 'signin-before.bmp' }
    if (-not $a.profile) { $keep += 'shell-profile.json' }     # what was there before it, for a later installation
    Set-Location $HOME
    # the kept installer, and that it was not finished (setup\Repair.ps1)
    Remove-Item "$($Edition.BackupDir)\installer", "$($Edition.BackupDir)\installer.new", "$($Edition.BackupDir)\unfinished.json" -Recurse -Force -ErrorAction SilentlyContinue
    Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce' -Name $Edition.Name -ErrorAction SilentlyContinue
    Remove-Item "HKCU:\Software\$($Edition.Name)-session" -Recurse -ErrorAction SilentlyContinue      # "the guide was shown in this sign-in"
    # Moonlight's own setting, if madomakase 0.8.6 or 0.8.7 switched it on; later ones leave it alone
    if ((Get-HelperSetting 'moonlight_keys_done') -eq $true -and (Get-RegValue 'HKCU:\Software\Moonlight Game Streaming Project\Moonlight' 'capturesyskeys') -eq 2) { Set-ItemProperty 'HKCU:\Software\Moonlight Game Streaming Project\Moonlight' -Name 'capturesyskeys' -Value 0 -ErrorAction SilentlyContinue }
    Get-ChildItem $HelperDir -Force -ErrorAction SilentlyContinue | Where-Object Name -notin $keep | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    if (-not (Get-ChildItem $HelperDir -Force -ErrorAction SilentlyContinue)) { Remove-Item $HelperDir -Force -ErrorAction SilentlyContinue }
    if (-not $left) { Remove-Item "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$($Edition.Name)" -Recurse -ErrorAction SilentlyContinue }

    Remove-Temporary $Root
    if ($deaf) { Write-Note "all microphones are switched off, as you left them. Windows Settings > System > Sound switches them on" }
    if ($left) { Write-Host "`nAlmost done: some parts are still there (see above)." -ForegroundColor Yellow }
    else { Write-Host "`nDone. Sign out and back in once so that every change takes effect." -ForegroundColor Green }
}

$script:Download = $null
try {
    $script:Unattended = [bool]($Quiet -or $KeepShellProfile -or $KeepManager -or $KeepYasb -or $KeepFlowLauncher -or $KeepWindowsSettings -or $KeepFiles)
    $Root = Get-SetupRoot
    # read as text: a script file would be blocked by Windows' default execution policy when run via `irm | iex`
    foreach ($f in 'Common.ps1', 'Edition.ps1', 'Before.ps1', 'Rename.ps1') {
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
