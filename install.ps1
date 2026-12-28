<#
    madomakase: Omarchy-style tiling desktop for Windows 11, on GlazeWM
    ===================================================================
    GlazeWM (tiling WM + hotkeys) + YASB 3 (bar) + MadomakaseHelper + Flow Launcher, with all Omarchy themes
    (picker on Win+Ctrl+Shift+Space); default "Starship".

    Run from a clone:      .\install.cmd            (or: powershell -ExecutionPolicy Bypass -File .\install.ps1)
    Run straight from GH:  irm https://raw.githubusercontent.com/badger2k/madomakase/main/install.ps1 | iex

    Run as your NORMAL user (not "Run as administrator"). A window asks for the options; Windows then asks for admin
    rights once. Safe to re-run: your choices are filled in and existing configs are backed up first.

    The steps are in setup\. Written for Windows PowerShell 5.1 (preinstalled), because PowerShell 7 is one of the
    things this script installs.
#>
param(
    # GitHub "owner/repo" to download the config files from when run via `irm | iex`.
    [string]$Repo = $(if ($env:MADOMAKASE_REPO) { $env:MADOMAKASE_REPO } else { 'badger2k/madomakase' }),
    [string]$Branch = 'main',
    # ---- With any of the switches below the window is skipped. What they do not mention stays as it is, or gets the
    # ---- default on a fresh PC.
    # No window, nothing else.
    [switch]$Quiet,
    # Install the newest program versions instead of the tested ones.
    [switch]$Latest,
    # Theme to start with (see themes/themes.json), e.g. tokyo-night.
    [string]$Theme,
    [switch]$SkipWallpaper,
    # Start over with the default GlazeWM configuration, bar widgets, Terminal and Flow Launcher options. Without it an
    # update keeps what you changed there.
    [switch]$Reset,
    # No automatic tiling: windows float, maximised ones stay clear of the bar, everything else works (Win+Alt+T).
    [switch]$NoTiling,
    # Window scrolling mode (niri): every workspace starts in the Scrolling layout (Win+Shift+L, Settings > Workspaces).
    [switch]$Scrolling,
    # Mac Mode: no tiling, and the dock instead of Windows' taskbar (Settings > Modes, Settings > Dock).
    [switch]$MacMode,
    # Windows Mode: that, and the dock as a taskbar: always visible, edge to edge, with the app menu at its left.
    [switch]$WindowsMode,
    # Just features and bar: the bar with its widgets on a Windows that stays as it is. No GlazeWM, Flow Launcher, themes and wallpapers;
    # where they came with madomakase, they are removed. Updates keep it so.
    [switch]$JustBar,
    # From that back to all of madomakase (as the four switches before it do, too).
    [switch]$Full,
    # Web browsers follow the theme, or not (the default on a new PC; an update keeps what is chosen).
    [switch]$BrowserTheme,
    [switch]$SkipBrowserTheme,
    [switch]$SkipTaskbar,
    [switch]$SkipSquareCorners,
    # Keep GlazeWM's default of opening new windows on the focused monitor.
    [switch]$SkipSpawnAtCursor,
    # Keep Windows' default of opening Start when the Windows key is pressed on its own.
    [switch]$KeepStartMenuKey,
    # Do not keep web browsers away from the port that controls GlazeWM.
    [switch]$SkipPortGuard,
    # First installation: no restore point of Windows before it (where Windows has them switched on).
    [switch]$SkipRestorePoint,
    # Leave it to Windows to hide the mouse pointer for touch and pen.
    [switch]$KeepCursorSuppression,
    # Keep Windows' own window animations (open/close fade, minimize/maximize).
    [switch]$KeepWindowsAnimations,
    # No focus follows mouse.
    [switch]$NoFocusFollowsMouse,
    # Experimental, for a team with a server of its own (docs/bar.md, "A team"): calendar, tasks and contacts open on the side "With others".
    # The window is still shown. The code of the team is pasted in Settings > Sync Devices afterwards.
    [switch]$WithOthers,
    # Configure everything but don't start GlazeWM & co. at the end.
    [switch]$NoStart
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # makes Invoke-WebRequest much faster on 5.1
# started from PowerShell 7, Windows PowerShell would look for its own commands among that one's modules
if ($PSVersionTable.PSVersion.Major -lt 6) { $env:PSModulePath = ($env:PSModulePath -split ';' | Where-Object { $_ -notmatch '\\PowerShell\\|Microsoft\.PowerShell_' }) -join ';' }
# Windows' default policy for scripts also keeps some of its own commands from loading: lifted for this process only
try { Set-ExecutionPolicy Bypass -Scope Process -Force } catch { }
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$Switches = if ($PSBoundParameters) { @($PSBoundParameters.Keys | Where-Object { $_ -notin 'Repo', 'Branch', 'WithOthers' }) } else { @() }

function Get-RepoRoot {
    if ($PSScriptRoot -and (Test-Path (Join-Path $PSScriptRoot 'setup\Common.ps1'))) { return $PSScriptRoot }

    # Running via `irm | iex`: fetch the rest of the repository.
    Write-Host "Downloading $Repo ($Branch) ..."
    $tmp = Join-Path $env:TEMP ('madomakase-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tmp | Out-Null
    $script:Download = $tmp                                 # deleted at the end
    $zip = Join-Path $tmp 'repo.zip'
    Invoke-WebRequest "https://github.com/$Repo/archive/refs/heads/$Branch.zip" -OutFile $zip -UseBasicParsing
    Expand-Archive -Path $zip -DestinationPath $tmp
    $root = Get-ChildItem $tmp -Directory | Select-Object -First 1
    if (-not $root -or -not (Test-Path (Join-Path $root.FullName 'setup\Common.ps1'))) { throw "Downloaded archive doesn't look like this repository." }
    return $root.FullName
}

# a path inside a double-quoted YAML string
function ConvertTo-YamlText([string]$Text) { $Text.Replace('\', '\\').Replace('"', '\"') }

# Win+?: the key that types "?" on this keyboard, in GlazeWM's names (US: Shift and the slash key, German: Shift and the sharp s)
function Get-HelpKey {
    $names = @{ 0xBA = 'oem_semicolon'; 0xBB = 'oem_plus'; 0xBC = 'oem_comma'; 0xBD = 'oem_minus'; 0xBE = 'oem_period'; 0xBF = 'oem_question'
                0xC0 = 'oem_tilde'; 0xDB = 'oem_open_brackets'; 0xDC = 'oem_pipe'; 0xDD = 'oem_close_brackets'; 0xDE = 'oem_quotes'; 0xE2 = 'oem_102' }
    $k = [int][MadoNative]::QuestionKey()
    $vk = $k -band 0xFF; $mods = ($k -shr 8) -band 0xFF
    if ($k -eq -1 -or ($mods -band 6) -or -not $names.ContainsKey($vk)) { return 'lwin+shift+oem_question' }     # with AltGr, or not one key
    'lwin+' + $(if ($mods -band 1) { 'shift+' }) + $names[$vk]
}

# a template with this PC's paths and the room for the bar
function Expand-GlazeConfig([string]$yaml) {
    # Spotify: the desktop app if it is installed, else the Store app / web player via its URL
    $spotify = if (Test-Path "$env:APPDATA\Spotify\Spotify.exe") { ConvertTo-YamlText "$env:APPDATA\Spotify\Spotify.exe" } else { 'explorer spotify:' }
    $yaml = $yaml.Replace('{{SPOTIFY}}', $spotify)
    $yaml = $yaml.Replace('{{HELPKEY}}', (Get-HelpKey))
    # YASB is started by its full path (its folder need not be on PATH in GlazeWM's environment)
    $yaml = $yaml.Replace('"shell-exec yasb"', '"shell-exec ' + (ConvertTo-YamlText $script:Yasb) + '"')
    # the bar's height and edge chosen in Settings stay on a re-run: room for it at that edge
    $bar = $BarFile
    if (Test-Path $bar) {
        try {
            $b = Read-Json $bar
            $h = if ($b.PSObject.Properties['height']) { [int]$b.height } else { 30 }
            $bottom = $b.PSObject.Properties['edge'] -and $b.edge -eq 'bottom'
            $yaml = $yaml.Replace('"38px" # madomakase:outer_gap_top', ('"{0}px" # madomakase:outer_gap_top' -f (8 + $(if ($bottom) { 0 } else { $h }))))
            $yaml = $yaml.Replace('"8px" # madomakase:outer_gap_bottom', ('"{0}px" # madomakase:outer_gap_bottom' -f (8 + $(if ($bottom) { $h } else { 0 }))))
        } catch { Write-Note "couldn't read the bar's settings: $($_.Exception.Message)" }
    }
    $yaml
}

function Install-GlazeConfig([string]$Root, [hashtable]$o) {
    Write-Step 'Writing the GlazeWM configuration (keys, gaps, borders, window rules)'
    $file = "$GlzrDir\glazewm\config.yaml"
    $fresh = Expand-GlazeConfig (Read-Text (Join-Path $Root 'config\glazewm.yaml'))
    $yaml = $fresh
    $mine = if ((Test-Path $file) -and -not $o.reset) { Read-Text $file } else { '' }
    if ($mine -match 'MadomakaseHelper\.exe') {                   # ours from an earlier installation, not somebody else's
        $last = if (Test-Path "$InstalledDir\glazewm.yaml") { Read-Text "$InstalledDir\glazewm.yaml" }
                else { Find-Origin $Root 'glazewm-*.yaml' $mine $fresh { param($t) Expand-GlazeConfig $t } }
        $notes = New-Object 'Collections.Generic.List[string]'
        # the helper's options are set below: not a change of yours
        $flags = '(MadomakaseHelper\\\\MadomakaseHelper\.exe)( --(no|keep)-[a-z-]+)+"'
        $yaml = [ConfigMerge]::Yaml($last, ($mine -replace $flags, '$1"'), $fresh, $notes)
        if ($yaml) { Write-Ok 'your settings, shortcuts and rules are kept, new ones were added' }
        else {
            $yaml = $mine
            Write-Utf8File "$GlzrDir\glazewm\config.new.yaml" $fresh
            Write-Note "your configuration could not be combined with the new one and stays as it is; the new one is next to it (config.new.yaml)"
        }
        foreach ($n in $notes) { Write-Ok $n }
    }
    # the options chosen now
    $helperArgs = Get-HelperArgs $o
    $yaml = $yaml -replace '(?m)^(\s*- "shell-exec [^"]*MadomakaseHelper\\\\MadomakaseHelper\.exe)((?: --(?:no|keep)-[a-z-]+)*)("\s*)$', ('$1' + $(if ($helperArgs) { " $helperArgs" }) + '$3')
    # focus follows mouse: Windows' own (default, kept on by MadomakaseHelper), GlazeWM's, or off (Settings > Windows)
    $yaml = $yaml -replace '(focus_follows_cursor:\s*)\w+(\s*# madomakase:focus_follows_cursor)', ('${1}' + $(if ($o.hover -eq 'glazewm') { 'true' } else { 'false' }) + '$2')
    Write-Utf8File $file $yaml
    Write-Utf8File "$InstalledDir\glazewm.yaml" $fresh
    Write-Ok $file
}

function Start-Desktop([hashtable]$o) {
    Write-Step 'Enabling autostart'
    $startup = [Environment]::GetFolderPath('Startup')
    New-Shortcut (Join-Path $startup 'GlazeWM.lnk') "$HelperDir\MadomakaseHelper.exe" '--start'     # see UserSwitch.cs
    Write-Ok 'GlazeWM starts at login (and starts the bar and MadomakaseHelper itself)'

    if (-not $o.start) { return }
    Write-Step 'Starting the desktop'
    Start-Process "$HelperDir\MadomakaseHelper.exe" -ArgumentList '--start'
    Start-Process "$env:LOCALAPPDATA\FlowLauncher\Flow.Launcher.exe"
    for ($i = 0; $i -lt 20 -and -not (Get-Mine yasb); $i++) { Start-Sleep -Milliseconds 500 }
    $running = (Get-Mine glazewm, yasb, MadomakaseHelper, Flow.Launcher | Select-Object -ExpandProperty Name | Sort-Object -Unique) -join ', '
    Write-Ok "running: $running"
}

function Find-Terminal { $script:WtSettings = "$env:LOCALAPPDATA\Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json" }

# ----------------------------------------------------------------- main
function Invoke-Install([string]$Root) {
    Assert-Environment
    Add-NativeHelpers
    $script:Attempt = Read-Attempt                             # one that was cut off (setup\Repair.ps1)
    # until the first 0.8.5 all this had another name (setup\Rename.ps1)
    $old = Test-OldDesktop
    if ($old) {
        Use-OldPlaces
        if ($script:Attempt -and $script:Attempt.PSObject.Properties['renaming'] -and $script:Attempt.renaming) {
            Stop-Desktop                                        # cut off while it was moved: first that
            Find-Terminal
            Move-OldDesktop
            Use-NewPlaces
            $old = $false
        } else { $script:Attempt = Read-Attempt }
    }
    if ($script:Attempt) { Write-Note 'the last installation was not finished: it is done again' }
    if (Test-JustBar) { Use-JustBar }
    Repair-Files
    if (Test-JustBar) { Use-JustBar }                          # its settings may have been among the damaged files
    Find-State
    $o = Get-Options
    if ($Switches) {
        $o.zebar = $false                                      # nobody was asked
        if ($Latest) { $o.latest = $true }
        if ($Theme) { $o.theme = $Theme }
        if ($SkipWallpaper) { $o.wallpaper = $false }
        if ($Reset) { $o.reset = $true }
        if ($Scrolling) { $o.scrolling = $true }
        if ($NoTiling) { $o.floating = $true }
        if ($MacMode) { $o.mac = $true }
        if ($WindowsMode) { $o.windows = $true }
        if ($Full -or $Scrolling -or $NoTiling -or $MacMode -or $WindowsMode) { $o.bar = $false }
        if ($JustBar) { $o.bar = $true }
        if ($BrowserTheme) { $o.browsers = $true }
        if ($SkipBrowserTheme) { $o.browsers = $false }
        if ($SkipTaskbar) { $o.taskbar = 'leave' }
        if ($SkipSquareCorners) { $o.corners = $false }
        if ($SkipSpawnAtCursor) { $o.spawn = $false }
        if ($KeepStartMenuKey) { $o.startkey = $false }
        if ($SkipPortGuard) { $o.guard = $false }
        if ($SkipRestorePoint) { $o.restore = $false }
        if ($KeepCursorSuppression) { $o.cursor = $false }
        if ($KeepWindowsAnimations) { $o.animations = $false }
        if ($NoFocusFollowsMouse) { $o.hover = 'off' }
        if ($NoStart) { $o.start = $false }
    } else {
        $o = Read-Options $Root $o
        if (-not $o) { Write-Host 'Cancelled, nothing was changed.'; return }
    }
    $was = Test-JustBar
    $toBar = $o.bar -and $o.again -and -not $was; $toFull = $was -and -not $o.bar
    $script:WantBar = [bool]$o.bar
    $hadOne = $o.again -or (Test-Path $Edition.BackupDir)      # madomakase was on this PC before
    # the parts that were not here for a while are set up as for the first time, also after that was cut off
    $script:Fresh = $toFull -or (-not $o.bar -and $script:Attempt -and $script:Attempt.PSObject.Properties['fresh'] -and $script:Attempt.fresh)
    $script:HadPrograms = Read-Programs
    $before = Read-WindowsState
    Open-Packages $Root $o
    Install-Winget
    Install-Programs $Root $o

    if (-not $o.bar) { $script:Glaze = Resolve-Exe 'glazewm' @("$env:ProgramFiles\glzr.io\GlazeWM\glazewm.exe") }
    $script:Yasb = Resolve-Exe 'yasb' @("$env:ProgramFiles\YASB\yasb.exe")
    $script:Pwsh = Resolve-Exe 'pwsh' @("$env:ProgramFiles\PowerShell\7\pwsh.exe")
    Find-Terminal

    # from here on it has to come to its end, or be done again
    $version = (Read-Text "$Root\VERSION").Trim()
    if ($old) { Use-NewPlaces }                                # the kept installer is the new one's
    try { Save-Installer $Root } catch { Write-Note "the installer could not be kept: $($_.Exception.Message)" }
    # the version from before was kept by the one that was cut off; what is there now is half of each
    $saved = [bool]($script:Attempt -and $script:Attempt.PSObject.Properties['saved'] -and $script:Attempt.saved)
    Start-Attempt $version $o.again $saved $old

    Write-Step 'Stopping running instances (if any)'
    if ($o.bar -and -not $o.again) { Use-JustBar }             # GlazeWM and Flow Launcher are your own then: they are left alone
    Stop-Desktop
    if ($old) { Use-OldPlaces }                                # backed up and kept as it was, then moved
    Backup-Files $Edition.BackupDir (@($Edition.Files) + "$BarDir\config.yaml", $BarFile, "$HelperDir\settings.json", $script:WtSettings, "$env:APPDATA\FlowLauncher\Settings\Settings.json")
    # the same version once more is none to go back to
    $had = if (Test-Path "$HelperDir\VERSION") { (Read-Text "$HelperDir\VERSION").Trim() } else { '' }
    if ($o.again -and -not $saved -and ($old -or $had -ne $version)) {        # for Settings > Madomakase Updates > Go back
        try { $kept = Save-Version; if ($kept) { Write-Ok "the version from before is kept: $kept" } } catch { Write-Note "the version from before could not be kept: $($_.Exception.Message)" }
        if ($old) { Use-NewPlaces }
        Start-Attempt $version $o.again $true $old
    }
    if ($old) { Use-NewPlaces; Move-OldDesktop }
    if ($before) { Save-Before $before.programs; Write-Json $BeforeFile $before; Remove-Item "$HelperDir\programs-before.json" -ErrorAction SilentlyContinue; try { Save-Picture } catch { } }
    Add-Type -TypeDefinition (Read-Text "$Root\tools\ConfigMerge.cs")
    if ($toBar) { Remove-Rest $Root }
    if ($toFull) { Restore-Rest; Use-AllParts; Stop-Desktop }  # a GlazeWM or Flow Launcher of your own may run
    $new = $o.Clone(); if ($script:Fresh) { $new.again = $false }
    if ($o.bar) { Use-JustBar; Set-HelperSetting 'just_bar' $true; Install-Keys $Root $o }
    else { Set-WindowCorners $o; Install-GlazeConfig $Root $o }
    Set-HelperSetting 'language' $(if ($o.language -eq 'de') { 'de' } else { $null })
    Install-Bar $Root $o
    if (-not $o.bar) { Install-TerminalTheme $Root $new; Install-FlowLauncher $Root $new }
    Install-Helper $Root `
        ('MadomakaseHelper.cs', 'Corners.cs', 'Frames.cs', 'OnTop.cs', 'GlazeIpc.cs', 'WinKeyMask.cs', 'WinDrag.cs', 'DragFit.cs', 'CursorHider.cs', 'HoverFocus.cs', 'FloatingWorkspaces.cs', 'BarState.cs', 'BarConfig.cs', 'JustBar.cs', 'BarKeys.cs', 'OwnNotices.cs', 'MonitorLayout.cs', 'LauncherFocus.cs', 'AdminPrompt.cs', 'Launcher.cs', 'WorkArea.cs', 'DesktopIcons.cs', 'TerminalFont.cs', 'Terminals.cs', 'TerminalSize.cs', 'AiSandbox.cs', 'AiServer.cs', 'Calendar.cs', 'CalendarEdit.cs', 'Contacts.cs', 'CalendarBackup.cs', 'CalendarFind.cs', 'Ics.cs', 'TilingKeys.cs', 'Fullscreen.cs', 'Touchpad.cs', 'Taskbar.cs', 'Dock.cs', 'DockApps.cs', 'DockConfig.cs', 'LayoutToast.cs', 'Cover.cs', 'NightLight.cs', 'Mic.cs', 'Caffeine.cs', 'LockPower.cs', 'Wake.cs', 'MouseRules.cs', 'Vpn.cs', 'PowerActions.cs', 'SeeThrough.cs', 'Fader.cs', 'GitHubRelease.cs', 'Updates.cs', 'LocalSend.cs', 'WelcomeStart.cs', 'Wallpaper.cs', 'WallpaperFade.cs', 'SignIn.cs', 'UserSwitch.cs', 'NetTools.cs', 'Ai.cs', 'AiModels.cs', 'Plop.cs', 'AiHistory.cs', 'AiLaunch.cs', 'Remote.cs', 'Messages.cs', 'Messengers.cs', 'Shells.cs', 'Remind.cs', 'RemindSync.cs', 'EventNotice.cs', 'TaskSync.cs', 'Team.cs', 'Shot.cs', 'ShotShare.cs', 'Notices.cs', 'WindowsPopup.cs', 'Own.cs', 'Keybinds.cs', 'Shortcuts.cs', 'WindowRules.cs', 'Fonts.cs', 'Elevated.cs', 'Layouts.cs', 'LayoutNames.cs', 'Scroller.cs', 'ScrollingGlaze.cs', 'Json.cs', 'Trusted.cs', 'Lang.cs', 'ErrorLog.cs', 'Problem.cs') `
        ('MadomakaseSettings.cs', 'Corners.cs', 'Navigation.cs', 'BarOrder.cs', 'Picker.cs', 'Notes.cs', 'Finder.cs', 'Features.cs', 'Wallpaper.cs', 'WallpaperFade.cs', 'SignIn.cs', 'WallpaperPage.cs', 'BarConfig.cs', 'JustBar.cs', 'OwnNotices.cs', 'GlazeIpc.cs', 'Json.cs', 'Trusted.cs', 'Lang.cs', 'SystemApis.cs', 'PowerActions.cs', 'LayoutNames.cs', 'SeeThrough.cs', 'GitHubRelease.cs', 'Updates.cs', 'Welcome.cs', 'Cheatsheet.cs', 'Ai.cs', 'Plop.cs', 'AiHistory.cs', 'AiModels.cs', 'Elevated.cs', 'Health.cs', 'Extras.cs', 'Messengers.cs', 'WindowsUpdates.cs', 'SoftwarePage.cs', 'FileSearch.cs', 'DockConfig.cs', 'DockPage.cs', 'Fonts.cs', 'TerminalFont.cs', 'Terminals.cs', 'TerminalPage.cs', 'AiSandbox.cs', 'AiServer.cs', 'AiPage.cs', 'FeedbackPage.cs', 'Calendar.cs', 'CalendarEdit.cs', 'Contacts.cs', 'CalendarBackup.cs', 'CalendarExport.cs', 'CalendarFind.cs', 'TaskSync.cs', 'Team.cs', 'Ics.cs', 'CalendarPage.cs', 'SyncPage.cs', 'QrCode.cs', 'TaskServer.cs', 'Notices.cs', 'WindowsPopup.cs', 'NoticesPage.cs', 'Own.cs', 'Keybinds.cs', 'Shortcuts.cs', 'WindowRules.cs', 'OwnPage.cs', 'ErrorLog.cs', 'Problem.cs')
    if (-not $o.bar) { Install-FlowPlugin $Root $new }
    if ($WithOthers) { Set-WithOthers }
    Update-ShellProfile $Root
    Register-Uninstaller $Root $Edition.Name
    if (-not $o.bar) {
        if (-not $o.windows) { Set-DockMode 'windows' $false $o }          # it was on, and something else was chosen now
        if (-not $o.mac) { Set-DockMode 'mac' $false $o }
        Set-ScrollingMode $o.scrolling
        Set-HelperSetting 'tiling' (-not $o.floating)          # the helper reads it when it starts
    }
    if (-not $o.again) {
        Set-NoAi
        Set-HelperSetting 'welcome' $true                       # new here: the quick start guide at every sign-in, until "I am ready"
        # "shown in this sign-in already" (WelcomeStart.cs): not true for this installation, if there was one before it
        Remove-Item 'HKCU:\Software\madomakase-session' -Recurse -ErrorAction SilentlyContinue
        Set-HelperSetting 'seen_version' (Read-Text "$Root\VERSION").Trim()      # and no "What's new" for this version
    }
    if (-not $o.bar) { Install-Themes $Root $o }
    # in any case before YASB starts: without a config.yaml it would open its own first-run setup
    $p = Start-Process "$HelperDir\MadomakaseHelper.exe" -ArgumentList '--bar-config' -Wait -PassThru
    if ($p.ExitCode -ne 0 -or -not (Test-Path "$BarDir\config.yaml")) { throw "the bar's configuration could not be written (is $BarFile valid?)." }
    if ($o.bar) { Set-BarHotkeys; Restore-Moves $hadOne } else { Set-WindowsOptions $o }
    if ($o.bar) { } elseif ($o.windows) { Set-DockMode 'windows' $true $o }        # after the taskbar, which it hides
    elseif ($o.mac) { Set-DockMode 'mac' $true $o }
    # Flow Launcher's own setup adds a desktop icon, maybe later than this one is done: MadomakaseHelper takes that away (DesktopIcons.cs)
    if ($script:NewFlow -and -not $o.bar) { Set-HelperSetting 'no_flow_icon_until' ([DateTime]::UtcNow.AddMinutes(10).ToFileTimeUtc()) }
    Complete-Attempt
    if ($o.bar) { Start-Bar $o } else { Start-Desktop $o }
    Remove-NewIcons

    Write-Host "`nDone." -ForegroundColor Green
    if ($o.bar) {
        Write-Host '  Win+A  AI   Win+Shift+D  tasks   Win+Shift+C  calendar   Win+Alt+Space  settings   Win+K  all shortcuts'
        Write-Host '  Settings > Bar switches on more widgets. This setup, run again, also brings all of madomakase.'
    } else {
    Write-Host '  Win+Space  launcher        Win+Enter  terminal       Win+Q  close window'
    Write-Host '  Win+1..0   workspaces      Win+Arrows focus          Win+Shift+Arrows  move'
    Write-Host '  Win+Ctrl+Shift+Space  themes   Win+Ctrl+Space  next wallpaper'
    Write-Host '  Win+Alt+Space  settings    Win+Ctrl+A  sound   Win+Ctrl+W  network   Win+K  keybindings   Win+Esc  power   Win+A  AI   Win+Ctrl+C  other PCs'
    Write-Host '  Win+Ctrl+Shift+R  reload GlazeWM config   Win+Ctrl+Shift+E  quit GlazeWM'
    }
    if ($WithOthers) { Write-Host '  Calendar, tasks and contacts are set to "With others". Next: Settings > Sync Devices > Connect this PC, and paste the code of your team.' }
    Write-Host '  Sign out and back in once so every app picks up the new font.'
    Write-Host "  To remove it: Windows Settings > Apps > Installed apps > $($Edition.Name)"
    # the setup program's window closes now: what did not go as planned is said in one that stays
    if ($script:Notes.Count -and -not $Switches -and $PSCommandPath) { Show-Notes $Edition.Name }
}

$script:Download = $null
$failed = $false
try {
    $Root = Get-RepoRoot
    # read as text: a script file would be blocked by Windows' default execution policy when run via `irm | iex`
    foreach ($f in 'Common.ps1', 'Edition.ps1', 'Before.ps1', 'Packages.ps1', 'Steps.ps1', 'JustBar.ps1', 'Rollback.ps1', 'Repair.ps1', 'Rename.ps1') { . ([scriptblock]::Create([IO.File]::ReadAllText("$Root\setup\$f"))) }
    Invoke-Install $Root
}
catch {
    $failed = $true
    Write-Host "`nInstall failed: $($_.Exception.Message)" -ForegroundColor Red
    if (Get-Command Write-SetupError -ErrorAction SilentlyContinue) { Write-SetupError $_ "$Root" }
    if ($_.InvocationInfo) { Write-Host "  at line $($_.InvocationInfo.ScriptLineNumber): $($_.InvocationInfo.Line.Trim())" -ForegroundColor DarkGray }
}
finally {
    if ($script:Download) { Remove-Item -LiteralPath $script:Download -Recurse -Force -ErrorAction SilentlyContinue; $script:Download = $null }
    if ($script:CameFrom) { Set-Location $script:CameFrom -ErrorAction SilentlyContinue }       # Common.ps1 went to $HOME
}
# for the setup program; run with "irm | iex" this would close the window
if ($failed -and $PSCommandPath) { exit 1 }
