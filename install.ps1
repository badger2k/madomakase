<#
    winomarchy: Omarchy-style tiling desktop for Windows 11, on GlazeWM
    ===========================================================================
    GlazeWM (tiling WM + hotkeys) + YASB 3 (bar) + OmarchyHelper + Flow Launcher, with all Omarchy themes
    (picker on Win+Ctrl+Shift+Space); default "Starship".

    Run from a clone:      .\install.cmd            (or: powershell -ExecutionPolicy Bypass -File .\install.ps1)
    Run straight from GH:  irm https://raw.githubusercontent.com/badger2k/winomarchy/main/install.ps1 | iex

    Run as your NORMAL user (not "Run as administrator"); winget asks for UAC itself
    where an installer needs it. Safe to re-run: existing configs are backed up first.


    Written for Windows PowerShell 5.1 (preinstalled), because PowerShell 7 is one of
    the things this script installs.
#>
param(
    # GitHub "owner/repo" to download the config files from when run via `irm | iex`.
    [string]$Repo = $(if ($env:WINOMARCHY_REPO) { $env:WINOMARCHY_REPO } else { 'badger2k/winomarchy' }),
    [string]$Branch = 'main',
    # Install the newest package versions instead of the tested, pinned ones.
    [switch]$Latest,
    [switch]$SkipWallpaper,
    [switch]$SkipTaskbar,
    [switch]$SkipSquareCorners,
    # Keep GlazeWM's default of opening new windows on the focused monitor.
    [switch]$SkipSpawnAtCursor,
    # Theme to start with (see themes/themes.json), e.g. tokyo-night. Default: keep the current one, else starship.
    [string]$Theme = 'starship',
    # Web browsers follow the theme by default (one UAC prompt for Chromium-based ones). -SkipBrowserTheme switches that
    # off, -BrowserTheme on; without either a re-run keeps the choice made in Settings > Themes.
    [switch]$BrowserTheme,
    [switch]$SkipBrowserTheme,
    # Let the Windows key pressed on its own open Start (GlazeWM's Win+... shortcuts still never do).
    [switch]$KeepStartMenuKey,
    # Keep Win+L as Windows' lock shortcut instead of "next tiling layout" (no UAC prompt for it then).
    [switch]$KeepLockKey,
    # Leave it to Windows to hide the mouse pointer for touch and pen (no UAC prompt for it then).
    [switch]$KeepCursorSuppression,
    # Keep Windows' own window animations (open/close fade, minimize/maximize).
    [switch]$KeepWindowsAnimations,
    # No focus follows mouse.
    [switch]$NoFocusFollowsMouse,
    # Configure everything but don't start GlazeWM & co. at the end.
    [switch]$NoStart
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # makes Invoke-WebRequest much faster on 5.1
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

# Versions this config was tested with (GlazeWM's config changes between releases).
$Pinned = @{
    'glzr-io.glazewm'             = '3.10.1'
    'Flow-Launcher.Flow-Launcher' = '2.1.4'
}

$script:ThemeChosen = [bool]($PSBoundParameters -and $PSBoundParameters.ContainsKey('Theme'))
$Utf8NoBom = New-Object System.Text.UTF8Encoding $false
$GlzrDir = Join-Path $HOME '.glzr'
$BarDir = if ($env:YASB_CONFIG_HOME) { $env:YASB_CONFIG_HOME } else { Join-Path $HOME '.config\yasb' }

# ----------------------------------------------------------------- helpers
function Write-Step($msg) { Write-Host "`n==> $msg" -ForegroundColor Yellow }
function Write-Ok($msg)   { Write-Host "    $msg" -ForegroundColor DarkGray }
function Write-Note($msg) { Write-Host "    ! $msg" -ForegroundColor Magenta }

function Write-Utf8File([string]$Path, [string]$Text) {
    $dir = Split-Path $Path -Parent
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    [IO.File]::WriteAllText($Path, $Text, $Utf8NoBom)
}

function Read-Json([string]$Path) { Get-Content $Path -Raw -Encoding UTF8 | ConvertFrom-Json }
function Write-Json([string]$Path, $Object) { Write-Utf8File $Path ($Object | ConvertTo-Json -Depth 50) }

function Set-Prop($Object, [string]$Name, $Value) {
    if ($Object.PSObject.Properties[$Name]) { $Object.$Name = $Value }
    else { $Object | Add-Member -NotePropertyName $Name -NotePropertyValue $Value }
}

function Update-SessionPath {
    $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' +
                [Environment]::GetEnvironmentVariable('Path', 'User') + ';' +
                "$env:LOCALAPPDATA\Microsoft\WindowsApps"
}

function Resolve-Exe([string]$Name, [string[]]$Candidates) {
    foreach ($c in $Candidates) { if (Test-Path $c) { return $c } }
    $cmd = Get-Command $Name -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd) { return $cmd.Source }
    throw "Could not find $Name after installation."
}

function New-Shortcut([string]$Path, [string]$Target, [string]$Arguments = '') {
    $ws = New-Object -ComObject WScript.Shell
    $lnk = $ws.CreateShortcut($Path)
    $lnk.TargetPath = $Target
    if ($Arguments) { $lnk.Arguments = $Arguments }
    $lnk.Save()
}

# a path inside a double-quoted YAML string
function ConvertTo-YamlText([string]$Text) { $Text.Replace('\', '\\').Replace('"', '\"') }

# ----------------------------------------------------------------- steps
function Get-RepoRoot {
    if ($PSScriptRoot -and (Test-Path (Join-Path $PSScriptRoot 'config\glazewm.yaml'))) { return $PSScriptRoot }

    # Running via `irm | iex`: fetch the rest of the repository.
    Write-Step "Downloading $Repo ($Branch)"
    $tmp = Join-Path $env:TEMP ('winomarchy-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tmp | Out-Null
    $zip = Join-Path $tmp 'repo.zip'
    Invoke-WebRequest "https://github.com/$Repo/archive/refs/heads/$Branch.zip" -OutFile $zip -UseBasicParsing
    Expand-Archive -Path $zip -DestinationPath $tmp
    $root = Get-ChildItem $tmp -Directory | Select-Object -First 1
    if (-not $root -or -not (Test-Path (Join-Path $root.FullName 'config\glazewm.yaml'))) { throw "Downloaded archive doesn't look like this repository." }
    return $root.FullName
}

function Assert-Environment {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    if ((New-Object Security.Principal.WindowsPrincipal $id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Please run this from a normal (non-administrator) PowerShell window. GlazeWM must run as your user; winget will ask for UAC where needed.'
    }
    $build = [Environment]::OSVersion.Version.Build
    if ($build -lt 22000) { Write-Note "Windows build $build detected. This setup targets Windows 11; window borders and square corners won't apply on Windows 10." }
}

function Install-Winget {
    Update-SessionPath
    if (Get-Command winget -ErrorAction SilentlyContinue) { return }
    Write-Step 'Setting up winget (App Installer)'
    # On a fresh Windows 11 install, App Installer is present but registers only after first login/Store update.
    try { Add-AppxPackage -RegisterByFamilyName -MainPackage Microsoft.DesktopAppInstaller_8wekyb3d8bbwe } catch { }
    Update-SessionPath
    if (Get-Command winget -ErrorAction SilentlyContinue) { return }

    $tmp = Join-Path $env:TEMP 'winget-bootstrap'
    New-Item -ItemType Directory -Force -Path $tmp | Out-Null
    $deps = @(
        'https://aka.ms/Microsoft.VCLibs.x64.14.00.Desktop.appx',
        'https://github.com/microsoft/microsoft-ui-xaml/releases/download/v2.8.6/Microsoft.UI.Xaml.2.8.x64.appx'
    )
    foreach ($u in $deps) {
        $f = Join-Path $tmp (Split-Path $u -Leaf)
        try { Invoke-WebRequest $u -OutFile $f -UseBasicParsing; Add-AppxPackage $f } catch { Write-Ok "dependency $(Split-Path $u -Leaf): $($_.Exception.Message)" }
    }
    $bundle = Join-Path $tmp 'winget.msixbundle'
    Invoke-WebRequest 'https://aka.ms/getwinget' -OutFile $bundle -UseBasicParsing
    Add-AppxPackage $bundle
    Update-SessionPath
    if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
        throw 'winget is still unavailable. Install "App Installer" from the Microsoft Store, then re-run this script.'
    }
}

function Test-WingetInstalled([string]$Id) {
    $ErrorActionPreference = 'Continue'   # 5.1: redirected native stderr would otherwise throw
    $out = winget list --id $Id -e --accept-source-agreements --disable-interactivity 2>$null | Out-String
    return ($LASTEXITCODE -eq 0 -and $out -match [regex]::Escape($Id))
}

function Install-WingetPackage([string]$Id, [string]$Name) {
    if (Test-WingetInstalled $Id) { Write-Ok "$Name already installed"; return }
    $ErrorActionPreference = 'Continue'
    Write-Ok "installing $Name ..."
    $base = @('install', '--id', $Id, '-e', '--silent', '--accept-source-agreements', '--accept-package-agreements', '--disable-interactivity')
    $version = $Pinned[$Id]
    if ($version -and -not $Latest) {
        $pinnedArgs = $base + @('--version', $version)
        winget @pinnedArgs | Out-Host
        if ($LASTEXITCODE -eq 0) { return }
        Write-Note "$Name $version not available (exit $LASTEXITCODE); trying the latest version instead."
    }
    winget @base | Out-Host
    # -1978335189 = APPINSTALLER_CLI_ERROR_UPDATE_NOT_APPLICABLE (already installed)
    if ($LASTEXITCODE -ne 0 -and $LASTEXITCODE -ne -1978335189) { throw "winget could not install $Name (exit code $LASTEXITCODE)." }
}

# YASB 3 has no stable release yet (winget still installs YASB 2, which cannot read this configuration): its newest
# development build comes from YASB's GitHub releases, checked against the published checksum and its signature.
# -Latest fetches the newest build again; otherwise an installed YASB 3 is kept.
function Install-Yasb {
    $exe = "$env:ProgramFiles\YASB\yasb.exe"
    $have = if (Test-Path $exe) { (Get-Item $exe).VersionInfo.FileVersion } else { $null }
    if ($have -and $have -notmatch '^[012]\.' -and -not $Latest) { Write-Ok "YASB $have already installed"; return }
    $name = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'yasb-dev-aarch64.msi' } else { 'yasb-dev-x64.msi' }
    Write-Ok "installing YASB 3 (development build, $name) ..."
    $tmp = Join-Path $env:TEMP ('yasb-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tmp | Out-Null
    try {
        $base = 'https://github.com/amnweb/yasb/releases/download/dev'
        $msi = Join-Path $tmp $name
        Invoke-WebRequest "$base/$name" -OutFile $msi -UseBasicParsing
        Invoke-WebRequest "$base/checksums.txt" -OutFile "$tmp\checksums.txt" -UseBasicParsing
        $hash = (Get-FileHash $msi -Algorithm SHA256).Hash
        $listed = Get-Content "$tmp\checksums.txt" | Where-Object { $_ -match ('^([0-9a-f]{64})\s+' + [regex]::Escape($name) + '\s*$') }
        if (-not $listed -or ($listed -split '\s+')[0] -ne $hash) { throw 'the YASB installer does not match its published checksum (a new build may be going up right now; try again in a few minutes).' }
        $sig = Get-AuthenticodeSignature $msi
        if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'SignPath Foundation') { throw "the YASB installer has no valid signature ($($sig.Status))." }
        Get-Process yasb -ErrorAction SilentlyContinue | Stop-Process -Force
        $p = Start-Process msiexec.exe -Verb RunAs -Wait -PassThru -ArgumentList '/i', "`"$msi`"", '/qn', '/norestart'
        if ($p.ExitCode -ne 0 -and $p.ExitCode -ne 3010) { throw "the YASB installer failed (exit code $($p.ExitCode))." }
    } finally { Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue }
    if (-not (Test-Path $exe)) { throw "YASB was installed, but $exe is missing." }
}

function Install-Dependencies {
    Write-Step 'Installing dependencies with winget (UAC prompts may appear)'
    Install-WingetPackage 'Microsoft.PowerShell'          'PowerShell 7'
    if (-not (Get-AppxPackage -Name Microsoft.WindowsTerminal -ErrorAction SilentlyContinue)) {
        Install-WingetPackage 'Microsoft.WindowsTerminal' 'Windows Terminal'
    } else { Write-Ok 'Windows Terminal already installed' }
    Install-WingetPackage 'DEVCOM.JetBrainsMonoNerdFont' 'JetBrainsMono Nerd Font'
    Install-WingetPackage 'glzr-io.glazewm'              'GlazeWM'
    Install-WingetPackage 'Flow-Launcher.Flow-Launcher'  'Flow Launcher'
    Install-Yasb
    Update-SessionPath
}

function Stop-Desktop {
    Write-Step 'Stopping running instances (if any)'
    $ErrorActionPreference = 'Continue'
    if (Get-Process glazewm -ErrorAction SilentlyContinue) { & $script:GlazeCli command wm-exit 2>$null | Out-Null; Start-Sleep -Seconds 1 }
    # zebar: the bar of earlier versions, which would otherwise stay on the screen next to YASB
    Get-Process glazewm, yasb, zebar, Flow.Launcher, OmarchyHelper, OmarchySettings, OmarchyThemes, VirtToggle -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 2
}

function Backup-Existing {
    $script:BackupDir = Join-Path $HOME (".winomarchy-backup\" + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    $files = @("$GlzrDir\glazewm\config.yaml", "$BarDir\config.yaml", "$BarDir\winomarchy.json", $script:WtSettings, "$env:APPDATA\FlowLauncher\Settings\Settings.json")
    $copied = 0
    foreach ($f in $files) {
        if ($f -and (Test-Path $f)) {
            New-Item -ItemType Directory -Force -Path $script:BackupDir | Out-Null
            $leaf = Split-Path $f -Leaf
            if ($f -like '*WindowsTerminal*') { $leaf = 'WindowsTerminal.settings.json' }
            elseif ($f -like '*FlowLauncher*') { $leaf = 'FlowLauncher.Settings.json' }
            elseif ($f -like "$BarDir\*") { $leaf = 'yasb.' + $leaf }
            Copy-Item $f (Join-Path $script:BackupDir $leaf)
            $copied++
        }
    }
    if ($copied) { Write-Ok "backed up $copied existing file(s) to $script:BackupDir" }
}

function Get-HelperArgs {
    $a = @()
    if ($SkipSquareCorners) { $a += '--no-square-corners' }
    if ($SkipSpawnAtCursor) { $a += '--no-spawn-at-cursor' }
    if ($KeepStartMenuKey) { $a += '--keep-start-menu-key' }
    return ($a -join ' ')
}

function Select-FocusMode {
    # settings.json "focus_follows_mouse" (Settings > Windows): "windows" (default), "glazewm" or "off"; a re-run keeps it
    $file = "$env:LOCALAPPDATA\OmarchyHelper\settings.json"
    $s = $null
    if (Test-Path $file) { try { $s = Read-Json $file } catch { $s = $null } }
    if ($null -eq $s) { $s = [pscustomobject]@{} }
    $mode = if ($s.PSObject.Properties['focus_follows_mouse']) { [string]$s.focus_follows_mouse } else { '' }
    if ($mode -ne 'glazewm' -and $mode -ne 'off') { $mode = 'windows' }   # anything else: Windows' own
    if ($NoFocusFollowsMouse) { $mode = 'off' }
    Set-Prop $s 'focus_follows_mouse' $mode
    Write-Json $file $s
    $script:FocusMode = $mode
}

function Install-GlazeConfig([string]$Root) {
    Write-Step 'Writing the GlazeWM configuration (keys, gaps, borders, window rules)'
    $yaml = Get-Content (Join-Path $Root 'config\glazewm.yaml') -Raw -Encoding UTF8
    # Spotify: the desktop app if it is installed, else the Store app / web player via its URL
    $spotify = if (Test-Path "$env:APPDATA\Spotify\Spotify.exe") { ConvertTo-YamlText "$env:APPDATA\Spotify\Spotify.exe" } else { 'explorer spotify:' }
    $yaml = $yaml.Replace('{{SPOTIFY}}', $spotify)
    # YASB is started by its full path (its folder need not be on PATH in GlazeWM's environment)
    $yaml = $yaml.Replace('"shell-exec yasb"', '"shell-exec ' + (ConvertTo-YamlText $script:Yasb) + '"')
    $helperArgs = Get-HelperArgs
    if ($helperArgs) { $yaml = $yaml.Replace('OmarchyHelper\\OmarchyHelper.exe"', 'OmarchyHelper\\OmarchyHelper.exe ' + $helperArgs + '"') }
    # focus follows mouse: Windows' own (default, kept on by OmarchyHelper), GlazeWM's, or off (Settings > Windows)
    if ($script:FocusMode -eq 'glazewm') { $yaml = $yaml.Replace('focus_follows_cursor: false # omarchy:', 'focus_follows_cursor: true # omarchy:') }
    # the bar's height and edge chosen in Settings stay on a re-run: room for it at that edge
    $bar = "$BarDir\winomarchy.json"
    if (Test-Path $bar) {
        try {
            $b = Read-Json $bar
            $h = if ($b.PSObject.Properties['height']) { [int]$b.height } else { 30 }
            $bottom = $b.PSObject.Properties['edge'] -and $b.edge -eq 'bottom'
            $yaml = $yaml.Replace('"38px" # omarchy:outer_gap_top', ('"{0}px" # omarchy:outer_gap_top' -f (8 + $(if ($bottom) { 0 } else { $h }))))
            $yaml = $yaml.Replace('"8px" # omarchy:outer_gap_bottom', ('"{0}px" # omarchy:outer_gap_bottom' -f (8 + $(if ($bottom) { $h } else { 0 }))))
        } catch { Write-Note "couldn't read the bar's settings: $($_.Exception.Message)" }
    }
    Write-Utf8File "$GlzrDir\glazewm\config.yaml" $yaml
    Write-Ok "$GlzrDir\glazewm\config.yaml"
}

# .NET date / time pattern (Windows' regional format) -> Qt format (the bar's clock). Quoted text stays quoted,
# "/" and ":" become the culture's separators, tt -> AP (AM / PM), y -> yyyy; Qt has no era (g).
function ConvertTo-QtFormat([string]$Pattern, [Globalization.CultureInfo]$Culture) {
    $out = ''
    foreach ($m in [regex]::Matches($Pattern, "'[^']*'|""[^""]*""|\\.|([A-Za-z])\1*|.")) {
        $t = $m.Value
        switch -CaseSensitive -Regex ($t) {
            '^[''"]' { $out += "'" + $t.Substring(1, $t.Length - 2) + "'"; break }
            '^\\.'   { $out += "'" + $t.Substring(1) + "'"; break }
            '^/$'    { $out += $Culture.DateTimeFormat.DateSeparator; break }
            '^:$'    { $out += $Culture.DateTimeFormat.TimeSeparator; break }
            '^d{4,}$' { $out += 'dddd'; break }
            '^ddd$'  { $out += 'ddd'; break }
            '^t+$'   { $out += 'AP'; break }
            '^g+$'   { break }
            '^(y|y{3}|y{5,})$' { $out += 'yyyy'; break }
            '^(d{1,2}|M+|y+|H{1,2}|h{1,2}|m{1,2}|s{1,2})$' { $out += $t; break }
            '^[A-Za-z]+$' { $out += "'" + $t + "'"; break }
            default  { $out += $t }
        }
    }
    $out.Trim()
}

function Install-Bar([string]$Root) {
    Write-Step 'Installing the bar (YASB configuration)'
    New-Item -ItemType Directory -Force -Path "$BarDir\widgets" | Out-Null
    foreach ($w in Get-ChildItem (Join-Path $Root 'yasb\widgets') -Directory) {
        $to = Join-Path "$BarDir\widgets" $w.Name
        if (Test-Path $to) { Remove-Item $to -Recurse -Force }
        Copy-Item $w.FullName $to -Recurse -Force
    }
    $file = "$BarDir\winomarchy.json"
    if (-not (Test-Path $file)) {                             # a re-run keeps the bar chosen in Settings
        $layout = Read-Json (Join-Path $Root 'yasb\winomarchy.json')
        # clock and date in Windows' regional format (Settings > Time & language > Region), e.g. de-DE: 14:05 and
        # "Freitag, 11.12.2026", en-US: 2:05 PM and "Friday, 12/11/2026"
        $c = Get-Culture
        Set-Prop $layout 'locale' $c.Name
        Set-Prop $layout 'time_format' (ConvertTo-QtFormat $c.DateTimeFormat.ShortTimePattern $c)
        Set-Prop $layout 'date_format' ('dddd, ' + (ConvertTo-QtFormat $c.DateTimeFormat.ShortDatePattern $c))
        Write-Json $file $layout
        Write-Ok ("clock in the Windows format of {0}: {1}, {2}" -f $c.Name, $layout.time_format, $layout.date_format)
    }
    Write-Ok "$BarDir (one bar per monitor; OmarchyHelper writes config.yaml, layout and theme)"
}
function Install-TerminalTheme([string]$Root) {
    Write-Step 'Theming Windows Terminal'
    $theme = Read-Json (Join-Path $Root 'terminal\mechanoonna.json')
    $path = $script:WtSettings
    if (Test-Path $path) {
        $raw = Get-Content $path -Raw -Encoding UTF8
        $raw = [regex]::Replace($raw, '(?m)^\s*//.*$', '')          # older settings files contain // comments
        try { $wt = $raw | ConvertFrom-Json } catch { Write-Note "Couldn't parse $path; skipping the terminal theme."; return }
    } else {
        $wt = [pscustomobject]@{ profiles = [pscustomobject]@{ defaults = [pscustomobject]@{} }; schemes = @() }
    }
    if (-not $wt.PSObject.Properties['schemes']) { Set-Prop $wt 'schemes' @() }
    $wt.schemes = @(@($wt.schemes) | Where-Object { $_ -and $_.name -ne 'Mechanoonna' }) + @($theme.scheme)
    if (-not $wt.PSObject.Properties['profiles'] -or $wt.profiles -is [array]) {
        $list = if ($wt.PSObject.Properties['profiles']) { $wt.profiles } else { @() }
        Set-Prop $wt 'profiles' ([pscustomobject]@{ defaults = [pscustomobject]@{}; list = $list })
    }
    if (-not $wt.profiles.PSObject.Properties['defaults'] -or -not $wt.profiles.defaults) { Set-Prop $wt.profiles 'defaults' ([pscustomobject]@{}) }
    foreach ($p in $theme.defaults.PSObject.Properties) { Set-Prop $wt.profiles.defaults $p.Name $p.Value }
    Set-Prop $wt 'theme' 'dark'
    Write-Json $path $wt
    Write-Ok 'font, padding, opacity (colours follow the theme)'
}

function Install-FlowLauncher([string]$Root) {
    Write-Step 'Configuring Flow Launcher'
    $flowExe = "$env:LOCALAPPDATA\FlowLauncher\Flow.Launcher.exe"
    if (-not (Test-Path $flowExe)) { throw "Flow Launcher not found at $flowExe" }
    $settings = "$env:APPDATA\FlowLauncher\Settings\Settings.json"

    if (-not (Test-Path $settings)) {
        Write-Ok 'first launch to generate settings ...'
        Start-Process $flowExe
        $deadline = (Get-Date).AddSeconds(60)
        while (-not (Test-Path $settings) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
        Start-Sleep -Seconds 3
        Get-Process Flow.Launcher -ErrorAction SilentlyContinue | Stop-Process -Force
        Start-Sleep -Seconds 1
        if (-not (Test-Path $settings)) { Write-Note 'Flow Launcher did not create its settings; open it once and re-run this script.'; return }
    }

    $appDir = Get-ChildItem "$env:LOCALAPPDATA\FlowLauncher" -Directory -Filter 'app-*' | Sort-Object Name | Select-Object -Last 1
    try { $s = Read-Json $settings } catch { Write-Note "Couldn't parse Flow Launcher settings; skipping. ($($_.Exception.Message))"; return }
    $values = [ordered]@{
        Hotkey = 'Alt + Space'                 # Win+Space is reserved by Windows; GlazeWM maps it (see config.yaml)
        Theme = 'Omarchy'                      # written by Set-OmarchyTheme.ps1
        UseDropShadowEffect = $false; BackdropType = 0
        WindowSize = 720
        QueryBoxFont = 'JetBrainsMono NF'; ResultFont = 'JetBrainsMono NF'; ResultSubFont = 'JetBrainsMono NF'
        QueryBoxFontSize = 18; ResultItemFontSize = 15; ResultSubItemFontSize = 12; ItemHeightSize = 52
        UseSound = $false; UseAnimation = $true; AnimationSpeed = 'Fast'
        UseClock = $false; UseDate = $false
        ShowHomePage = $false; MaxResultsToShow = 8
        SearchWindowScreen = 'Cursor'; SearchWindowAlign = 'Center'   # open on the monitor under the mouse
        PlaceholderText = $(if ((Get-UICulture).TwoLetterISOLanguageName -eq 'de') { 'Suchen' } else { 'Search' }) + [char]0x2026
        HideNotifyIcon = $true; HideOnStartup = $true; HideWhenDeactivated = $true
        StartFlowLauncherOnSystemStartup = $true
        FirstLaunch = $false
    }
    if ($appDir) { $values['ReleaseNotesVersion'] = $appDir.Name -replace '^app-', '' }
    foreach ($key in $values.Keys) { Set-Prop $s $key $values[$key] }
    Write-Json $settings $s
    Write-Ok 'Win+Space / Alt+Space'
}

function Install-Helper([string]$Root) {
    Write-Step 'Building OmarchyHelper (square corners, windows open at the cursor, games, Win key) and Winomarchy Settings'
    $dir = "$env:LOCALAPPDATA\OmarchyHelper"
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    # exes left over from updates of running copies
    Remove-Item "$dir\*.old*.exe" -ErrorAction SilentlyContinue
    $helper = 'OmarchyHelper.cs', 'GlazeIpc.cs', 'WinKeyMask.cs', 'CursorHider.cs', 'HoverFocus.cs', 'FloatingWorkspaces.cs', 'BarState.cs', 'BarConfig.cs', 'MonitorLayout.cs', 'LauncherFocus.cs', 'Launcher.cs', 'WorkArea.cs', 'TilingKeys.cs', 'Fullscreen.cs', 'Touchpad.cs', 'Taskbar.cs', 'Layouts.cs', 'LayoutNames.cs', 'Scroller.cs', 'ScrollingGlaze.cs', 'Json.cs'
    $settings = 'OmarchySettings.cs', 'BarConfig.cs', 'GlazeIpc.cs', 'Json.cs', 'SystemApis.cs', 'PowerActions.cs', 'LayoutNames.cs'
    $files = @($helper) + $settings + @('VirtToggle.cs', 'Set-LockKey.ps1', 'OmarchyHelper.exe.config', 'Open-DefaultBrowser.ps1') | Sort-Object -Unique
    foreach ($f in $files) {
        Copy-Item (Join-Path $Root "tools\$f") $dir -Force
    }
    Unblock-File "$dir\Open-DefaultBrowser.ps1" -ErrorAction SilentlyContinue   # run by GlazeWM on the browser hotkeys
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (-not (Test-Path $csc)) { Write-Note '.NET Framework C# compiler not found; skipping.'; return }
    & $csc /nologo /target:winexe /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll `
        /out:"$dir\OmarchyHelper.exe" ($helper | ForEach-Object { "$dir\$_" }) | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Note 'OmarchyHelper failed to compile; skipping.'; return }
    & $csc /nologo /target:winexe /optimize+ /nowarn:108,114 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll /r:Microsoft.CSharp.dll `
        /out:"$dir\OmarchySettings.exe" ($settings | ForEach-Object { "$dir\$_" }) | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Note 'Winomarchy Settings failed to compile.' }
    & $csc /nologo /target:winexe /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll /r:System.Core.dll `
        /out:"$dir\VirtToggle.exe" "$dir\VirtToggle.cs" | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Note 'VirtToggle (Settings > System > Virtualization) failed to compile.' }
    Write-Ok 'started by GlazeWM (startup_commands in config.yaml)'
}

function Disable-WindowsWinKeys {
    # Win+Q is Windows' own Search shortcut and Win+K is Cast; Explorer sometimes catches them before GlazeWM
    # (Win+Q = close window, Win+K = keybindings). DisabledHotkeys turns single Win+letter shortcuts off
    # for this user; Explorer reads it when it starts.
    Write-Step 'Turning off the Windows Win+Q (Search) and Win+K (Cast) shortcuts'
    $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced'
    $current = [string](Get-ItemProperty $key -Name DisabledHotkeys -ErrorAction SilentlyContinue).DisabledHotkeys
    foreach ($letter in 'Q', 'K') { if ($current -notmatch $letter) { $current += $letter } }
    Set-ItemProperty $key -Name DisabledHotkeys -Value $current -Type String
    Write-Ok 'takes effect after signing out and back in (or restarting Explorer)'
}

function Set-LockKey {
    # Win+L = next tiling layout: only a policy value that administrators can write frees the key (see
    # tools\Set-LockKey.ps1). The power menu (Win+Esc) locks the PC instead.
    Write-Step 'Win+L: next tiling layout instead of locking (lock from the power menu, Win+Esc)'
    $now = (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\System' -Name DisableLockWorkstation -ErrorAction SilentlyContinue).DisableLockWorkstation
    $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    # earlier versions had no task for locking from the power menu
    if ($now -eq 1 -and (Get-ScheduledTask -TaskName "winomarchy-lock-$sid" -ErrorAction SilentlyContinue)) { Write-Ok 'already set'; return }
    try {
        $p = Start-Process powershell.exe -Verb RunAs -Wait -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass',
            '-File', "`"$env:LOCALAPPDATA\OmarchyHelper\Set-LockKey.ps1`"", '-Sid', $sid
        if ($p.ExitCode -eq 0) { Write-Ok 'done' } else { Write-Note "that step failed (exit $($p.ExitCode)); Settings can try again" }
    } catch { Write-Note 'UAC was declined: Win+L keeps locking the PC (Settings can change it later).' }
}

function Disable-CursorSuppression {
    # Windows hides the mouse pointer while touch or a pen is used. After a Remote Desktop connection it can get stuck
    # like that: no pointer at the PC until the next sign-in. This machine-wide value switches the hiding off.
    Write-Step 'Mouse pointer: never hidden for touch (it can stay gone after Remote Desktop)'
    $path = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'
    if ((Get-ItemProperty "HKLM:\$path" -Name EnableCursorSuppression -ErrorAction SilentlyContinue).EnableCursorSuppression -eq 0) { Write-Ok 'already set'; return }
    try {
        $p = Start-Process "$env:SystemRoot\System32\reg.exe" -Verb RunAs -Wait -PassThru -WindowStyle Hidden -ArgumentList 'add', "HKLM\$path", '/v', 'EnableCursorSuppression', '/t', 'REG_DWORD', '/d', '0', '/f'
        if ($p.ExitCode -eq 0) { Write-Ok 'done' } else { Write-Note "that step failed (exit $($p.ExitCode))" }
    } catch { Write-Note 'UAC was declined: left as it was (run the installer again to set it).' }
}

function Add-NativeHelpers {
    if ('OmarchyNative' -as [type]) { return }
    Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices; using System.Text;
public static class OmarchyNative {
  [StructLayout(LayoutKind.Sequential)] struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint cb; public uint edge; public int l, t, r, b; public IntPtr lParam; }
  [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA data);
  [StructLayout(LayoutKind.Sequential)] struct ANIMATIONINFO { public uint cbSize; public int iMinAnimate; }
  [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool SpiAnim(uint action, uint param, ref ANIMATIONINFO info, uint flags);
  [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool SpiPtr(uint action, uint param, IntPtr value, uint flags);
  // Same as Settings > Accessibility > Visual effects > Animation effects = Off,
  // plus "Animate windows when minimizing and maximizing" = Off. Persisted for the user.
  public static void DisableWindowsAnimations() {
    var ai = new ANIMATIONINFO(); ai.cbSize = (uint)Marshal.SizeOf(ai); ai.iMinAnimate = 0;
    SpiAnim(0x0049 /* SPI_SETANIMATION */, ai.cbSize, ref ai, 3 /* SPIF_UPDATEINIFILE | SPIF_SENDCHANGE */);
    SpiPtr(0x1043 /* SPI_SETCLIENTAREAANIMATION */, 0, IntPtr.Zero /* FALSE */, 3);
  }
  // Windows' own "activate a window by hovering over it": focus only (no raise), 150 ms so crossing a gap does nothing.
  public static void HoverFocus(bool on) {
    SpiPtr(0x1001 /* SPI_SETACTIVEWINDOWTRACKING */, 0, (IntPtr)(on ? 1 : 0), 3);
    if (!on) return;
    SpiPtr(0x100D /* SPI_SETACTIVEWNDTRKZORDER */, 0, IntPtr.Zero, 3);
    SpiPtr(0x2003 /* SPI_SETACTIVEWNDTRKTIMEOUT */, 0, (IntPtr)150, 3);
  }
  public static void TaskbarAutoHide(bool on) {
    var d = new APPBARDATA(); d.cbSize = Marshal.SizeOf(d); d.lParam = (IntPtr)(on ? 1 : 2);
    SHAppBarMessage(10 /* ABM_SETSTATE */, ref d);
  }
}
'@
}

function Install-Themes([string]$Root) {
    Write-Step 'Installing the Omarchy themes (Win+Ctrl+Shift+Space)'
    $dir = "$env:LOCALAPPDATA\OmarchyTheme"
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    Copy-Item (Join-Path $Root 'themes\themes.json'), (Join-Path $Root 'tools\Set-OmarchyTheme.ps1'),
              (Join-Path $Root 'tools\Grant-BrowserPolicyAccess.ps1'), (Join-Path $Root 'flowlauncher\Omarchy.xaml.tpl'),
              (Join-Path $Root 'firefox\omarchy-theme.css.tpl') $dir -Force
    Copy-Item (Join-Path $Root 'tools\OmarchyThemes.cs') $dir -Force
    Unblock-File "$dir\Set-OmarchyTheme.ps1" -ErrorAction SilentlyContinue
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    & $csc /nologo /target:winexe /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll `
        /out:"$dir\OmarchyThemes.exe" "$dir\OmarchyThemes.cs" | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Note 'theme picker failed to compile; themes still work via Set-OmarchyTheme.ps1' } else { Write-Ok "theme picker: $dir\OmarchyThemes.exe" }

    # Web browsers follow the theme (default on; Settings > Themes > "Theme web browsers" switches it, stored as
    # "browser_theme" in OmarchyHelper's settings.json; a re-run keeps that choice unless -BrowserTheme or
    # -SkipBrowserTheme says otherwise). Chromium-based browsers take the colour from a policy key that only admins can
    # open up: one UAC prompt lets this user set values in just those keys (see Grant-BrowserPolicyAccess.ps1 for what
    # that allows). Switched off, keys an earlier run opened up are made admin-only again.
    $settingsFile = "$env:LOCALAPPDATA\OmarchyHelper\settings.json"
    $hs = $null
    if (Test-Path $settingsFile) { try { $hs = Get-Content $settingsFile -Raw | ConvertFrom-Json } catch { } }
    if (-not $hs) { $hs = New-Object PSObject }
    $browserOn = if ($SkipBrowserTheme) { $false } elseif ($BrowserTheme) { $true }
                 elseif ($hs.PSObject.Properties['browser_theme']) { [bool]$hs.browser_theme } else { $true }
    $hs | Add-Member -NotePropertyName browser_theme -NotePropertyValue $browserOn -Force
    New-Item -ItemType Directory -Force (Split-Path $settingsFile) | Out-Null
    [IO.File]::WriteAllText($settingsFile, ($hs | ConvertTo-Json -Depth 10), (New-Object System.Text.UTF8Encoding $false))
    $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $writable = $false
    try { $k = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Policies\Google\Chrome', [Microsoft.Win32.RegistryKeyPermissionCheck]::ReadWriteSubTree, [System.Security.AccessControl.RegistryRights]'SetValue'); if ($k) { $writable = $true; $k.Close() } } catch { }
    $grant = $null
    if ($browserOn -and -not $writable) {
        Write-Ok 'asking for admin rights once (UAC) to let the theme colour Chrome / Brave / Chromium / Helium ...'
        $grant = @('-Sid', $sid)
    } elseif (-not $browserOn -and $writable) {
        Write-Ok 'browser theming is off: asking for admin rights (UAC) to make the browser policy keys admin-only again ...'
        $grant = @('-Sid', $sid, '-Revoke')
    } elseif ($browserOn) { Write-Ok 'web browsers follow the theme' }
    if ($grant) {
        try {
            $p = Start-Process powershell.exe -Verb RunAs -Wait -PassThru -ArgumentList (@('-NoProfile', '-ExecutionPolicy', 'Bypass',
                '-File', "`"$dir\Grant-BrowserPolicyAccess.ps1`"") + $grant)
            if ($p.ExitCode -eq 0) { Write-Ok 'browser policy keys done' } else { Write-Note "browser policy step failed (exit $($p.ExitCode))" }
        } catch { Write-Note 'UAC was declined: browser policy keys left as they were (Settings > Themes can try again).' }
    }
    # apply: the chosen -Theme, or on a re-run the theme that was active, or Starship
    $a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "$dir\Set-OmarchyTheme.ps1")
    if ($script:ThemeChosen) { $a += @('-Theme', $Theme) }
    elseif (Test-Path "$dir\current.json") { $a += '-Reapply' }
    else { $a += @('-Theme', $Theme) }
    if ($SkipWallpaper) { $a += '-NoWallpaper' }
    & $script:Pwsh @a | ForEach-Object { Write-Ok $_ }
    if ($LASTEXITCODE -ne 0) { Write-Note 'applying the theme failed; run Set-OmarchyTheme.ps1 again to see the error' }
}

function Start-Desktop {
    Write-Step 'Enabling autostart'
    $startup = [Environment]::GetFolderPath('Startup')
    New-Shortcut (Join-Path $startup 'GlazeWM.lnk') $script:Glaze 'start'
    Write-Ok 'GlazeWM starts at login (and starts the bar and OmarchyHelper itself)'

    if ($NoStart) { return }
    Write-Step 'Starting the desktop'
    Start-Process $script:Glaze -ArgumentList 'start'
    Start-Process "$env:LOCALAPPDATA\FlowLauncher\Flow.Launcher.exe"
    Start-Sleep -Seconds 4
    $running = (Get-Process glazewm, yasb, OmarchyHelper, Flow.Launcher -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Name | Sort-Object -Unique) -join ', '
    Write-Ok "running: $running"
}

# ----------------------------------------------------------------- main
function Invoke-Install {
    Assert-Environment
    $root = Get-RepoRoot
    Install-Winget
    Install-Dependencies

    $glzr = "$env:ProgramFiles\glzr.io"
    $script:Glaze = Resolve-Exe 'glazewm' @("$glzr\GlazeWM\glazewm.exe")
    $script:GlazeCli = Resolve-Exe 'glazewm' @("$glzr\GlazeWM\cli\glazewm.exe", "$glzr\GlazeWM\glazewm.exe")
    $script:Yasb = Resolve-Exe 'yasb' @("$env:ProgramFiles\YASB\yasb.exe")
    $script:Pwsh = Resolve-Exe 'pwsh' @("$env:ProgramFiles\PowerShell\7\pwsh.exe")
    $script:WtSettings = "$env:LOCALAPPDATA\Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json"

    Stop-Desktop
    Backup-Existing
    Select-FocusMode
    Install-GlazeConfig $root
    Install-Bar $root
    Install-TerminalTheme $root
    Install-FlowLauncher $root
    Install-Helper $root

    Disable-WindowsWinKeys
    if (-not $KeepLockKey) { Set-LockKey }
    if (-not $KeepCursorSuppression) { Disable-CursorSuppression }
    Add-NativeHelpers
    Install-Themes $root
    # in any case before YASB starts: without a config.yaml it would open its own first-run setup
    $p = Start-Process "$env:LOCALAPPDATA\OmarchyHelper\OmarchyHelper.exe" -ArgumentList '--bar-config' -Wait -PassThru
    if ($p.ExitCode -ne 0 -or -not (Test-Path "$BarDir\config.yaml")) { throw "the bar's configuration could not be written (is $BarDir\winomarchy.json valid?)." }
    if (-not $SkipTaskbar) { Write-Step 'Auto-hiding the Windows taskbar'; [OmarchyNative]::TaskbarAutoHide($true) }
    [OmarchyNative]::HoverFocus($script:FocusMode -eq 'windows')   # OmarchyHelper keeps it on in that mode
    if (-not $KeepWindowsAnimations) { Write-Step 'Turning off Windows window animations'; [OmarchyNative]::DisableWindowsAnimations() }

    Start-Desktop

    Write-Host "`nDone." -ForegroundColor Green
    Write-Host '  Win+Space  launcher        Win+Enter  terminal       Win+Q  close window'
    Write-Host '  Win+1..0   workspaces      Win+Arrows focus          Win+Shift+Arrows  move'
    Write-Host '  Win+Ctrl+Shift+Space  themes   Win+Ctrl+Space  next wallpaper'
    Write-Host '  Win+Alt+Space  settings    Win+Ctrl+A  sound   Win+Ctrl+W  network   Win+K  keybindings   Win+Esc  power'
    Write-Host '  Win+Ctrl+Shift+R  reload GlazeWM config   Win+Ctrl+Shift+E  quit GlazeWM'
    Write-Host '  Sign out and back in once so every app picks up the new font.'
}

try { Invoke-Install }
catch {
    Write-Host "`nInstall failed: $($_.Exception.Message)" -ForegroundColor Red
    if ($_.InvocationInfo) { Write-Host "  at line $($_.InvocationInfo.ScriptLineNumber): $($_.InvocationInfo.Line.Trim())" -ForegroundColor DarkGray }
}
