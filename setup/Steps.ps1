# Steps.ps1 - the installer's steps. Used by install.ps1 after Common.ps1
# and Edition.ps1. $o holds the options: the answers from the setup window, or the switches.

function Assert-Environment {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    if ((New-Object Security.Principal.WindowsPrincipal $id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw "Please run this from a normal (non-administrator) PowerShell window. $($Edition.Manager) must run as your user; Windows asks for admin rights once where they are needed."
    }
    $build = [Environment]::OSVersion.Version.Build
    if ($build -lt 22000) { Write-Note "Windows build $build detected. This setup targets Windows 11; square window corners and some visuals won't apply on Windows 10." }
}

# ----------------------------------------------------------------- options
# What is set up now, or the defaults on a fresh PC
function Get-Options {
    $again = Test-Path "$HelperDir\$HelperName.exe"
    # cut off: what it was then, a half done one looks like either
    if ($script:Attempt -and $script:Attempt.PSObject.Properties['again']) { $again = [bool]$script:Attempt.again }
    $just = Test-JustBar
    $full = $again -and -not $just                             # what Windows is set to now is no choice made here, if only the bar is
    $a = if ($again) { Get-InstalledHelperArgs } else { '' }
    $bar = Get-HelperSetting 'taskbar'
    if (-not $bar) { $bar = if ($full -and -not [MadoNative]::IsTaskbarAutoHide()) { 'shown' } else { 'hidden' } }
    $hover = [string](Get-HelperSetting 'focus_follows_mouse')
    if (-not $Edition.Hover.Contains($hover)) { $hover = 'windows' }
    @{
        again      = $again
        # just features and bar (JustBar.ps1); after one that was cut off: what was chosen then
        bar        = $(if ($script:Attempt -and $script:Attempt.PSObject.Properties['just_bar']) { [bool]$script:Attempt.just_bar } else { $just })
        language   = $(if ((Get-HelperSetting 'language') -eq 'de') { 'de' } else { 'en' })
        theme      = $(if ((Test-Path "$ThemeDir\current.json") -or ($just -and (Test-Path "$FullDir\current.json"))) { 'keep' } else { 'starship' })
        # on an update a picture of your own stays
        wallpaper  = -not $full -or [string](Get-RegValue 'HKCU:\Control Panel\Desktop' 'WallPaper') -like '*\Wallpapers\*'
        reset      = $false
        zebar      = $again -and $script:Now.zebar
        browsers   = [bool](Get-HelperSetting 'browser_theme' $full)       # off on a new PC: Grant-BrowserPolicyAccess.ps1 says why. It was on without a note of it
        corners    = $(if (Get-HelperSetting 'corners') { (Get-HelperSetting 'corners') -ne 'rounded' } else { $a -notmatch '--no-square-corners' })
        animations = $(if ($full) { -not [MadoNative]::MinAnimate() } else { $true })      # switched off
        taskbar    = $bar
        scrolling  = (Get-HelperSetting 'default_layout') -eq 'scrolling'
        floating   = -not [bool](Get-HelperSetting 'tiling' $true)                          # no tiling at all
        mac        = (Get-DockMode) -eq 'mac'                                               # that, and the dock
        windows    = (Get-DockMode) -eq 'windows'                                           # that, and the dock as a taskbar
        spawn      = $a -notmatch '--no-spawn-at-cursor'
        hover      = $hover
        cursor     = [bool](Get-HelperSetting 'keep_cursor' $true)
        startkey   = $a -notmatch '--keep-start-menu-key'
        guard      = $true
        restore    = -not $again -and $script:Now.restore                                   # a restore point first
        latest     = $false
        start      = $true
    }
}

# What has to be done with admin rights for these options
function Get-AdminPlan([hashtable]$o) {
    $plan = @{ install = @($script:Missing | ForEach-Object { @{ id = $_.id; name = $_.name; version = $(if ($o.latest) { $null } else { $_.version }) } }) }
    $plan.yasb = $script:YasbMissing -or $o.latest
    # GlazeWM's installer brings the Zebar bar along, which is not used here: not there before, so it goes again at once
    if ($o.zebar -or (-not $script:Now.zebar -and @($plan.install | Where-Object { $_.id -eq 'glzr-io.glazewm' }))) { $plan.zebar = $true }
    $public = [Environment]::GetFolderPath('CommonDesktopDirectory')
    $plan.icons = @($IconNames | Where-Object { (Join-Path $public $_) -notin $script:Now.icons })
    if ($o.bar) {
        # what goes is removed later, when the desktop has stopped (Remove-Rest)
        $plan.install = @($plan.install | Where-Object { $_.id -notin $AllPrograms.id }); $plan.Remove('zebar')
        if ($o.restore) { $plan.restorepoint = $true }
        if (-not (Test-VpnTask) -and (Test-VpnTask -Any)) { $plan.vpn = 'set' }
        return $plan
    }
    # up to 0.8.7 Win+L switched the layouts, for which Windows was forbidden to lock: it may again. On a PC without madomakase
    # that rule is somebody else's
    if ($script:Now.lockTask -or ($o.again -and $script:Now.lockFree)) { $plan.lockkey = 'restore' }
    if ($o.restore) { $plan.restorepoint = $true }
    # one with the old name, updated since then, could switch tunnels: so may this one
    if (-not (Test-VpnTask) -and (Test-VpnTask -Any)) { $plan.vpn = 'set' }
    if ($o.guard -and -not $script:Now.guarded) { $plan.guard = 'set' }
    if ($o.cursor -and -not $script:Now.cursorKept) { $plan.cursor = 0 }
    elseif (-not $o.cursor -and $script:Now.cursorKept) { $plan.cursor = Get-CursorBefore }
    if ($o.browsers -and -not $script:Now.browsers) { $plan.browser = 'grant' }
    elseif (-not $o.browsers -and $script:Now.browsers) { $plan.browser = 'revoke' }
    $plan
}

# the desktop icons that the programs' own installers add: those that were not there before are deleted again
$IconNames = 'GlazeWM.lnk', 'Zebar.lnk', 'YASB.lnk', 'YASB Reborn.lnk', 'Flow Launcher.lnk'
function Get-Icons {
    foreach ($d in 'CommonDesktopDirectory', 'DesktopDirectory') { foreach ($n in $IconNames) { $f = Join-Path ([Environment]::GetFolderPath($d)) $n; if (Test-Path -LiteralPath $f) { $f } } }
}
function Remove-NewIcons {
    $own = [Environment]::GetFolderPath('DesktopDirectory')
    Get-Icons | Where-Object { $_ -notin $script:Now.icons -and (Split-Path $_) -eq $own } | Remove-Item -Force -ErrorAction SilentlyContinue
}

function Find-State {
    $font = @{ id = 'DEVCOM.JetBrainsMonoNerdFont'; name = 'the JetBrainsMono Nerd Font'; match = '^JetBrainsMono Nerd Font' }
    $script:Missing = @(@($font) + $AllPrograms | Where-Object { -not (Find-App $_.match) })
    $exe = "$env:ProgramFiles\YASB\yasb.exe"
    # YASB 2 cannot read this configuration
    $script:YasbMissing = -not (Test-Path $exe) -or (Get-Item $exe).VersionInfo.FileVersion -match '^[012]\.'
    $script:Now = @{ lockFree = Test-LockKeyFree; lockTask = Test-LockTask -Any; cursorKept = Test-CursorKept; guarded = Test-PortGuard; restore = Test-RestoreOn; browsers = Test-BrowserKeysOpen; zebar = [bool](Find-App '^Zebar$'); icons = @(Get-Icons) }
    # without Flow Launcher its icon is only a leftover, not one to keep
    $script:NewFlow = -not (Find-App '^Flow Launcher')
    if ($script:NewFlow) { $script:Now.icons = @($script:Now.icons | Where-Object { (Split-Path $_ -Leaf) -ne 'Flow Launcher.lnk' }) }
}

# the line above the buttons
function Get-AdminText([hashtable]$o) {
    $plan = Get-AdminPlan $o
    $what = @(if ($plan.restorepoint) { 'create a restore point' })
    if ($o.bar -and $o.again -and -not (Test-JustBar)) {
        if (-not $script:Rest) { $script:Rest = Get-RestPlan }
        if ($script:Rest.remove.Count) { $what += (Tr 'remove {0}').Replace('{0}', (Join-Words @($script:Rest.remove | ForEach-Object { $_.name }))) }
        elseif ($script:Rest.browser -or $script:Rest.guard -or $null -ne $script:Rest.cursor) { $what += 'put back what was set for GlazeWM and the themes' }
    }
    $names = @($plan.install | ForEach-Object { $_.name }) + @(if ($plan.yasb) { 'YASB' })
    if ($names) { $what += (Tr 'install {0}').Replace('{0}', (Join-Words @($names | ForEach-Object { Tr $_ }))) }
    if ($plan.zebar -and $o.zebar) { $what += 'remove Zebar' }
    if ($plan.lockkey) { $what += 'let Win+L lock the PC again' }
    if ($plan.vpn) { $what += 'let the bar switch WireGuard tunnels' }
    if ($plan.guard) { $what += "keep web browsers away from GlazeWM's port" }
    if ($null -ne $plan.cursor) { $what += 'set the mouse pointer option' }
    if ($plan.browser) { $what += 'change who may set browser colours' }
    if ($what) { (Tr 'Windows will ask for admin rights once, to {0}.').Replace('{0}', (Join-Words @($what | ForEach-Object { Tr $_ }))) } else { Tr 'No admin rights needed.' }
}

# How windows are arranged, as one choice. The layout of a workspace may be another one: that is "tiling" here
$Arrangements = [ordered]@{ tiling = 'Tiling: they arrange themselves'; scrolling = 'Scrolling: side by side, as in niri'; floating = 'Floating: as on plain Windows'; mac = 'Mac Mode: floating, with a dock'; windows = 'Windows Mode: with a taskbar'; bar = 'Just features and bar' }
function Get-Arrangement([hashtable]$o) { if ($o.bar) { 'bar' } elseif ($o.windows) { 'windows' } elseif ($o.mac) { 'mac' } elseif ($o.floating) { 'floating' } elseif ($o.scrolling) { 'scrolling' } else { 'tiling' } }
function Set-Arrangement([hashtable]$o, [string]$To) {
    if ($To -eq (Get-Arrangement $o)) { return }               # not touched: what is set stays, all of it
    $o.bar = $To -eq 'bar'
    if ($o.bar) { return }                                     # the arrangement stays in the settings, for the way back
    $o.mac = $To -eq 'mac'; $o.windows = $To -eq 'windows'; $o.floating = $To -eq 'floating'; $o.scrolling = $To -eq 'scrolling'
}

# Only what the quick start guide does not ask afterwards (Welcome.cs > Modes, First steps: theme, tiling, layout, focus follows
# mouse, taskbar), or what counts before it opens: the language, and whether the wallpaper may be replaced. How windows are arranged
# is in both: it is the first thing one sees (the user's wish). The other
# options stay as they are, or get their default; the switches of install.ps1 set them, too.
function Read-Options([string]$Root, [hashtable]$o) {
    $left = @(
        @{ Heading = 'Look and language' }
        @{ Key = 'language'; Text = 'Language'; Choices = [ordered]@{ en = 'English'; de = 'Deutsch' }; Value = $o.language }
        @{ Key = 'wallpaper'; Text = "Set the theme's wallpaper"; Not = 'bar'; Value = $o.wallpaper }
        @{ Key = 'browsers'; Text = 'Colour web browsers like the theme'; Not = 'bar'; Value = $o.browsers; Hint = 'Chrome, Brave, Helium, Firefox, LibreWolf and others' }
        @{ Key = 'corners'; Text = 'Square window corners'; Not = 'bar'; Value = $o.corners }
        @{ Key = 'animations'; Text = "Switch off Windows' own window animations"; Not = 'bar'; Value = $o.animations }
    )
    $right = @(
        @{ Heading = 'Windows on the desktop' }
        @{ Key = 'arrange'; Text = 'How they are arranged'; Choices = $Arrangements; Value = (Get-Arrangement $o); Hint = 'New to tiling? Windows Mode is the easiest start. Settings > Modes changes it at any time. Just features and bar: Windows stays as it is, only this setup changes that' }
        @{ Heading = 'Mouse' }
        @{ Key = 'spawn'; Text = 'New windows open on the monitor with the mouse'; Not = 'bar'; Value = $o.spawn }
        @{ Key = 'cursor'; Text = 'Never hide the mouse pointer for touch'; Not = 'bar'; Value = $o.cursor; Hint = 'Otherwise it can stay gone after Remote Desktop' }
        @{ Heading = 'Keys' }
        @{ Key = 'startkey'; Text = 'The Windows key alone does not open Start'; Not = 'bar'; Value = $o.startkey; Hint = 'Ctrl+Esc still does' }
        @{ Heading = 'Setup' }
        @{ Key = 'start'; Text = 'Start the desktop when done'; Value = $o.start }
        if (-not $o.again -and $script:Now.restore) { @{ Key = 'restore'; Text = 'Create a restore point of Windows first'; Value = $o.restore; Hint = 'Takes about a minute' } }
    )
    if (-not $o.again) {
        $left += @{ Heading = 'A new PC?' }
        $left += @{ Note = 'madomakase runs best on a lean Windows. Both of these need a new installation of Windows, so do them before this one, not after. They are projects of others: read what they change first.' }
        $left += @{ Link = 'https://winutil.christitus.com/guides/win11creator/'; Text = "Chris Titus Tech's WinUtil: a lean Windows ISO" }
        $left += @{ Link = 'https://atlasos.net/docs/install/'; Text = 'Atlas OS: a lean Windows for games' }
    }
    if ($script:Now.zebar) { $right += @{ Key = 'zebar'; Text = 'Remove Zebar'; Not = 'bar'; Value = $o.zebar; Hint = 'A bar that GlazeWM installs along; madomakase uses YASB' } }
    if ($o.again) { $right += @{ Key = 'reset'; Text = 'Start over with the default configuration'; Value = $false; Hint = 'Otherwise your shortcuts, gaps and rules are kept' } }
    $intro = if ($o.again) { 'It is installed already: this updates it. Your settings are kept, and backed up first.' }
             else { "Sets up $($Edition.Manager), the YASB bar, Flow Launcher, the themes and the shortcuts. Theme, layout, mouse and taskbar are up to you in the quick start guide afterwards. Or just the bar and its tools: Just features and bar." }
    $rest = { param($a) foreach ($k in $o.Keys) { if (-not $a.ContainsKey($k)) { $a[$k] = $o[$k] } }; $a }
    $a = Show-Setup $Edition.Name $intro @($left, $right) $(if ($o.again) { 'Update' } else { 'Install' }) {
        param($a)
        $a = & $rest $a; $a.bar = $a.arrange -eq 'bar'
        $says = if (-not $a.bar) { '' } elseif ($o.again -and -not (Test-JustBar)) { 'GlazeWM, Flow Launcher, the themes and their wallpapers go, and Windows looks as before madomakase. Your settings, tasks and calendar stay.' }
                else { 'Only the bar with tasks, calendar, notifications and AI, on your Windows as it is: no GlazeWM, no Flow Launcher, no themes.' }
        ((Tr $says) + ' ' + (Get-AdminText $a)).Trim()
    }
    if (-not $a) { return $null }
    $a = & $rest $a
    Set-Arrangement $a $a.arrange
    $a.latest = $false                                         # only with -Latest: untested versions may break something
    $a
}

# ----------------------------------------------------------------- programs
function Install-WingetPackage([string]$Id, [string]$Name, [string]$Version) {
    $ErrorActionPreference = 'Continue'   # 5.1: redirected native stderr would otherwise throw
    Write-Ok "installing $Name ..."
    $base = @('install', '--id', $Id, '-e', '--silent', '--accept-source-agreements', '--accept-package-agreements', '--disable-interactivity')
    if ($Version) {
        winget @base --version $Version | Out-Host
        if ($LASTEXITCODE -in 0, -1978335189) { return }
        Write-Note "$Name $Version not available (exit $LASTEXITCODE); trying the latest version instead."
    }
    winget @base | Out-Host
    # -1978335189 = APPINSTALLER_CLI_ERROR_UPDATE_NOT_APPLICABLE (already installed)
    if ($LASTEXITCODE -notin 0, -1978335189) { throw "winget could not install $Name (exit code $LASTEXITCODE)." }
}

# YASB 3 has no stable release yet (winget still installs YASB 2, which cannot read this configuration): its newest
# development build comes from YASB's GitHub releases, checked against the published checksum and its signature.
function Get-YasbInstaller([string]$To) {
    $name = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'yasb-dev-aarch64.msi' } else { 'yasb-dev-x64.msi' }
    Write-Ok "downloading YASB 3 (development build, $name) ..."
    $base = 'https://github.com/amnweb/yasb/releases/download/dev'
    $msi = Join-Path $To $name
    Invoke-WebRequest "$base/$name" -OutFile $msi -UseBasicParsing
    Invoke-WebRequest "$base/checksums.txt" -OutFile "$To\checksums.txt" -UseBasicParsing
    $hash = Get-Sha256 $msi
    $listed = Get-Content "$To\checksums.txt" | Where-Object { $_ -match ('^([0-9a-f]{64})\s+' + [regex]::Escape($name) + '\s*$') }
    if (-not $listed -or ($listed -split '\s+')[0] -ne $hash) { throw 'the YASB installer does not match its published checksum (a new build may be going up right now; try again in a few minutes).' }
    $sig = Get-AuthenticodeSignature $msi
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'SignPath Foundation') { throw "the YASB installer has no valid signature ($($sig.Status))." }
    @{ path = $msi; sha256 = $hash }
}

# the one that came with the setup; the newest; or, if that is gone, the one in the offline setup of madomakase's release
function Get-Yasb([string]$To) {
    $p = Find-Package 'amnweb.yasb' $script:Offline
    if ($p) { return @{ path = $p.path; sha256 = $p.sha256 } }
    try { return Get-YasbInstaller $To }
    catch {
        $why = $_.Exception.Message
        Write-Ok "that did not work: $why"
        $p = Get-Package 'amnweb.yasb' $To
        if (-not $p) { throw "YASB, the bar, could not be fetched: $why The offline setup has it with it and needs no internet." }
        @{ path = $p.path; sha256 = $p.sha256 }
    }
}

function Install-Programs([string]$Root, [hashtable]$o) {
    Write-Step 'Installing programs'
    $plan = Get-AdminPlan $o
    $script:NewFont = [bool]($plan.install | Where-Object { $_.id -eq 'DEVCOM.JetBrainsMonoNerdFont' })
    $needed = @($plan.install | ForEach-Object { $_.name }) + @(if ($script:YasbMissing) { 'YASB' })
    $tmp = Join-Path $env:TEMP ('madomakase-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tmp | Out-Null
    try {
        # with the files that came along, or (no winget) that are fetched now
        $plan.install = @(Add-PackageFiles $plan.install { param($id) if ($script:NoWinget) { Get-Package $id $tmp } else { Find-Package $id $script:Offline } })
        if ($plan.yasb) { $plan.msi = Get-Yasb $tmp }
        if ($plan.install.Count -or $plan.msi -or $plan.zebar -or $plan.lockkey -or $plan.vpn -or $plan.guard -or $plan.restorepoint -or $null -ne $plan.cursor -or $plan.browser) {
            Write-Ok 'Windows asks for admin rights now ...'
            $bar = if ($plan.msi) { Get-Mine yasb }
            if ($bar) { $bar | Stop-Process -Force }
            $r = Invoke-Admin $Root $plan
            if ($r.Declined) {
                if ($needed) { throw "admin rights were declined, and $(Join-Words $needed) can only be installed with them. Nothing was changed." }
                Write-Note 'Admin rights were declined: the options that need them stay as they were (run this again to set them).'
                if ($bar) { Start-Process "$env:ProgramFiles\YASB\yasb.exe" }
            }
            # an administrator account without winget: each program on its own, with its own prompt
            $rest = @()
            foreach ($f in $plan.install | Where-Object { $_.id -in $r.Failed }) {
                if ($f.path) { if ($f.id -like 'Microsoft.VCRedist*') { continue }; throw "$($f.name) could not be installed." }
                try { Install-WingetPackage $f.id $f.name $f.version } catch { Write-Ok $_.Exception.Message; $rest += $f }
            }
            # winget cannot get them: from their own address, or madomakase's copy (Packages.ps1). One more question for admin rights
            if ($rest) {
                $files = @(Add-PackageFiles $rest { param($id) Get-Package $id $tmp })
                $none = @($files | Where-Object { -not $_.path } | ForEach-Object { $_.name })
                if ($none) { throw "$(Join-Words $none) could not be installed. Is there an internet connection? The offline setup needs none." }
                $again = Invoke-Admin $Root @{ install = $files; icons = $plan.icons; zebar = $plan.zebar }
                $bad = @($files | Where-Object { $again.Declined -or $_.id -in $again.Failed } | Where-Object { $_.id -notlike 'Microsoft.VCRedist*' } | ForEach-Object { $_.name })
                if ($bad) { throw "$(Join-Words $bad) could not be installed." }
            }
            if ('yasb' -in $r.Failed -and $script:YasbMissing) { throw 'YASB, the bar, could not be installed.' }
        }

        # these install for the user alone, without admin rights
        Update-SessionPath
        if (Get-Command pwsh -ErrorAction SilentlyContinue) { Write-Ok 'PowerShell 7 already installed' } else { Install-ForUser 'Microsoft.PowerShell' 'PowerShell 7' '' $tmp }
        if (Get-AppxPackage -Name Microsoft.WindowsTerminal -ErrorAction SilentlyContinue) { Write-Ok 'Windows Terminal already installed' } else { Install-ForUser 'Microsoft.WindowsTerminal' 'Windows Terminal' '' $tmp }
        if ($o.bar) { } elseif (Find-App '^Flow Launcher') { Write-Ok 'Flow Launcher already installed' } else { Install-ForUser 'Flow-Launcher.Flow-Launcher' 'Flow Launcher' $(if (-not $o.latest) { '2.1.4' }) $tmp }
    } finally { Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue }
    Update-SessionPath
    Remove-NewIcons
}

# A new installation starts with no AI chosen, neither for Win+Shift+A nor for the widget (tools\Ai.cs). What was kept from an
# installation before stays
function Set-NoAi { if ($null -eq (Get-HelperSetting 'ai')) { Set-HelperSetting 'ai' ([pscustomobject]@{ picks = @(); answer = 'none' }) } }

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

# ----------------------------------------------------------------- the helper
# Chosen in the setup: from then on it is in settings.json, as with Settings > Windows (tools\Corners.cs)
function Set-WindowCorners([hashtable]$o) {
    $now = Get-HelperSetting 'corners'
    $square = if ($now) { $now -ne 'rounded' } else { -not $o.again -or (Get-InstalledHelperArgs) -notmatch '--no-square-corners' }
    if ([bool]$o.corners -eq $square) { return }
    New-Item -ItemType Directory -Force -Path $HelperDir | Out-Null
    Set-HelperSetting 'corners' $(if ($o.corners) { 'square' } else { 'rounded' })
}

function Get-HelperArgs([hashtable]$o) {
    $a = @()
    # from before there was a choice in Settings: only the windows GlazeWM does not manage were rounded, and stay so
    if (-not $o.corners -and -not (Get-HelperSetting 'corners')) { $a += '--no-square-corners' }
    if (-not $o.spawn) { $a += '--no-spawn-at-cursor' }
    if (-not $o.startkey) { $a += '--keep-start-menu-key' }
    return ($a -join ' ')
}

$CommandFiles = 'Mado.cs', 'MadoSettings.cs', 'AllUpdates.cs'         # with those of Settings: the command mado
function Install-Helper([string]$Root, [string[]]$Helper, [string[]]$Settings) {
    Write-Step 'Building MadomakaseHelper (square corners, windows open at the cursor, Win key, launcher) and Madomakase Settings'
    Remove-Item "$HelperDir\*.cs", "$HelperDir\*.old*.exe" -ErrorAction SilentlyContinue   # sources of earlier versions, exes left over from updates
    New-Item -ItemType Directory -Force -Path $HelperDir | Out-Null
    foreach ($f in $Helper + $Settings + $CommandFiles + @('lang-de.txt', 'own-guide.md', 'problem-guide.md', 'VirtToggle.cs', 'FlowPlugin.cs', 'FlowDock.cs', 'madomakase.ico', 'Set-LockKey.ps1', 'Set-VpnAccess.ps1', 'Set-PortGuard.ps1', 'Set-SandboxFeature.ps1', 'Set-Hypervisor.ps1', 'Set-TaskServer.ps1', 'Set-PhoneDoor.ps1', 'Set-WindowsUpdate.ps1', 'Install-WindowsUpdates.ps1', 'Set-ShellProfile.ps1', 'ctt-profile.txt', 'cobalt2-theme.txt', 'ctt-licences.txt', 'MadomakaseHelper.exe.config', 'Open-DefaultBrowser.ps1') | Sort-Object -Unique) {
        Copy-Item (Join-Path $Root "tools\$f") $HelperDir -Force
    }
    # the sounds for notifications (Plop.cs)
    Remove-Item "$HelperDir\sounds" -Recurse -Force -ErrorAction SilentlyContinue
    Copy-Item "$Root\tools\sounds" $HelperDir -Recurse -Force
    # the guide in the user's own folder, for an agent that is opened there by hand (Own.cs writes it anew too)
    if (Test-Path "$HOME\madomakase-own\AGENTS.md") { try { Copy-Item "$HelperDir\own-guide.md" "$HOME\madomakase-own\AGENTS.md" -Force } catch { Write-Note "the guide in madomakase-own stays as it was: $($_.Exception.Message)" } }
    Unblock-File "$HelperDir\Open-DefaultBrowser.ps1" -ErrorAction SilentlyContinue   # run by the browser hotkeys
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (-not (Test-Path $csc)) { throw 'the .NET Framework C# compiler, a part of Windows, was not found.' }
    $refs = '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Web.Extensions.dll', '/r:System.Core.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll', '/r:System.ServiceProcess.dll', '/r:System.Management.dll'
    $icon = "/win32icon:$HelperDir\madomakase.ico"
    & $csc /nologo /target:winexe /optimize+ $icon @refs /out:"$HelperDir\MadomakaseHelper.exe" ($Helper | ForEach-Object { "$HelperDir\$_" }) | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'MadomakaseHelper failed to compile.' }
    & $csc /nologo /target:winexe /optimize+ /nowarn:108,114 $icon @refs /r:Microsoft.CSharp.dll /out:"$HelperDir\MadomakaseSettings.exe" ($Settings | ForEach-Object { "$HelperDir\$_" }) | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Note 'Madomakase Settings failed to compile.' }
    & $csc /nologo /target:winexe /optimize+ $icon @refs /out:"$HelperDir\VirtToggle.exe" "$HelperDir\VirtToggle.cs" "$HelperDir\Elevated.cs" "$HelperDir\Trusted.cs" | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Note 'VirtToggle (Settings > Software and Tools > Virtualization) failed to compile.' }
    # the command mado: the files of Settings as a program for the console
    New-Item -ItemType Directory -Force -Path "$HelperDir\bin" | Out-Null
    & $csc /nologo /target:exe /main:Mado /optimize+ /nowarn:108,114 $icon @refs /r:Microsoft.CSharp.dll /out:"$HelperDir\bin\mado.exe" ($Settings + $CommandFiles | ForEach-Object { "$HelperDir\$_" }) | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Note 'the command mado failed to compile.'; return }
    try { Set-CommandPath $true; Update-SessionPath; Write-Ok 'mado in a new terminal: all settings from the keyboard. "mado help" lists what it can do' }
    catch { Write-Note "the command mado could not be added to your Path: $($_.Exception.Message)" }
    try { Set-PwshQuiet $true } catch { Write-Note "PowerShell's usage data could not be switched off: $($_.Exception.Message)" }
}

# the folder of the Flow Launcher that is installed, the newest by its version: 2.1.10 comes after 2.1.9
function Get-FlowApp {
    Get-ChildItem "$env:LOCALAPPDATA\FlowLauncher" -Directory -Filter 'app-*' -ErrorAction SilentlyContinue | Sort-Object { try { [version]($_.Name -replace '^app-|-.*$', '') } catch { [version]'0.0' } } | Select-Object -Last 1
}

# the pages of Settings among the results of Flow Launcher (FlowPlugin.cs). After Install-Helper. It is built against the Flow Launcher
# that is installed, which brings all of .NET along; Flow Launcher does not run now (Stop-Desktop), or it would hold the file
function Install-FlowPlugin([string]$Root, [hashtable]$o) {
    $dir = "$env:APPDATA\FlowLauncher\Plugins\madomakase"
    $mark = "$InstalledDir\flow-plugin"
    # taken out in Flow Launcher's settings since then: it stays out
    if ($o.again -and -not $o.reset -and (Test-Path $mark) -and -not (Test-Path "$dir\plugin.json")) { return }
    New-Item -ItemType Directory -Force -Path $dir, $InstalledDir | Out-Null
    $app = Get-FlowApp
    $refs = 'System.Private.CoreLib', 'System.Runtime', 'System.Collections', 'System.Linq', 'System.Diagnostics.Process', 'System.ComponentModel', 'System.ComponentModel.Primitives', 'System.Text.Json', 'System.Memory', 'System.ObjectModel', 'WindowsBase', 'PresentationCore', 'PresentationFramework', 'System.Xaml', 'Flow.Launcher.Plugin' | ForEach-Object { "/r:$($app.FullName)\$_.dll" }
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /noconfig /nostdlib /target:library /optimize+ $refs /out:"$dir\Madomakase.Pages.dll" "$HelperDir\FlowPlugin.cs" "$HelperDir\FlowDock.cs" | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Note "Flow Launcher's plugin for the pages of Settings failed to compile."; return }
    Copy-Item "$Root\flowlauncher\plugin\*" $dir -Force
    [IO.File]::WriteAllText($mark, '')
    Write-Ok 'Flow Launcher finds the pages of Settings; "mado" lists all of them'
}

# ----------------------------------------------------------------- themes
# themes you added to the installed themes.json, or changed there since the last installation
function Get-OwnThemes([string]$Installed, [string]$New) {
    if (-not (Test-Path $Installed)) { return }
    try { $mine = (Read-Json $Installed).themes } catch { return }
    $fresh = (Read-Json $New).themes
    $last = if (Test-Path "$InstalledDir\themes.json") { (Read-Json "$InstalledDir\themes.json").themes }
    foreach ($t in $mine.PSObject.Properties) {
        if ($last -and $last.PSObject.Properties[$t.Name]) {
            if ((ConvertTo-Json $t.Value -Depth 20 -Compress) -ne (ConvertTo-Json $last.($t.Name) -Depth 20 -Compress)) { $t }
        } elseif (-not $fresh.PSObject.Properties[$t.Name]) { $t }
    }
}

function Install-Themes([string]$Root, [hashtable]$o) {
    Write-Step 'Installing the Omarchy themes (Win+Ctrl+Shift+Space)'
    New-Item -ItemType Directory -Force -Path $ThemeDir | Out-Null
    $own = @(Get-OwnThemes "$ThemeDir\themes.json" "$Root\themes\themes.json")
    Copy-Item "$Root\themes\themes.json", "$Root\tools\Set-MadomakaseTheme.ps1", "$Root\tools\Grant-BrowserPolicyAccess.ps1", "$Root\flowlauncher\Madomakase.xaml.tpl",
              "$Root\firefox\madomakase-theme.css.tpl", "$Root\tools\MadomakaseThemes.cs" $ThemeDir -Force
    Write-Utf8File "$InstalledDir\themes.json" (Read-Text "$Root\themes\themes.json")
    if ($own) {
        $list = Read-Json "$ThemeDir\themes.json"
        foreach ($t in $own) { Set-Prop $list.themes $t.Name $t.Value }
        Write-Json "$ThemeDir\themes.json" $list
        Write-Ok "your own themes are kept: $($own.Name -join ', ')"
    }
    Unblock-File "$ThemeDir\Set-MadomakaseTheme.ps1" -ErrorAction SilentlyContinue
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    & $csc /nologo /target:winexe /optimize+ "/win32icon:$Root\tools\madomakase.ico" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Core.dll `
        /out:"$ThemeDir\MadomakaseThemes.exe" "$ThemeDir\MadomakaseThemes.cs" | Out-Host
    if ($LASTEXITCODE -ne 0) { Write-Note 'theme picker failed to compile; themes still work via Set-MadomakaseTheme.ps1' } else { Write-Ok "theme picker: $ThemeDir\MadomakaseThemes.exe" }
    Install-Pictures

    # Web browsers follow the theme (Settings > Themes > "Theme web browsers"). Chromium-based ones take the colour from
    # a policy key that only admins can open up; see Grant-BrowserPolicyAccess.ps1 for what that allows.
    Set-HelperSetting 'browser_theme' $o.browsers
    $a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "$ThemeDir\Set-MadomakaseTheme.ps1")
    if ($o.theme -eq 'keep') { $a += '-Reapply' } else { $a += @('-Theme', $o.theme) }
    if (-not $o.wallpaper) { $a += '-NoWallpaper' }
    & $script:Pwsh @a | ForEach-Object { Write-Ok $_ }
    if ($LASTEXITCODE -ne 0) { Write-Note 'applying the theme failed; run Set-MadomakaseTheme.ps1 again to see the error' }
}

# ----------------------------------------------------------------- Windows settings
# Mac Mode: no tiling, and the dock instead of the taskbar; Windows Mode: that dock always visible and edge to edge. The helper switches
# them (DockConfig.SetMac, SetWindows), so it is the same everywhere
function Get-DockMode {
    $d = Get-HelperSetting 'dock'
    if (-not ($d -and $d.PSObject.Properties['on'] -and $d.on) -or [bool](Get-HelperSetting 'tiling' $true)) { return '' }
    if ($d.PSObject.Properties['mode'] -and $d.mode -eq 'always' -and $d.PSObject.Properties['width'] -and $d.width -eq 'edge') { 'windows' } else { 'mac' }
}
function Set-DockMode([string]$Which, [bool]$On, [hashtable]$o) {
    if ($On -eq ((Get-DockMode) -eq $Which)) { return }
    $p = Start-Process "$HelperDir\MadomakaseHelper.exe" -ArgumentList "--$Which-mode", $(if ($On) { 'on' } else { 'off' }) -Wait -PassThru
    if ($p.ExitCode -ne 0) { Write-Note 'The mode could not be switched; Settings > Modes does it, too' }
    $bar = Get-HelperSetting 'taskbar'
    if ($bar) { $o.taskbar = $bar }
}

# "Window scrolling mode": the Scrolling layout is the default of every workspace. Nothing changes when it is as chosen
# already, so layouts set for single workspaces survive an update.
function Set-ScrollingMode([bool]$On) {
    if ($On -eq ((Get-HelperSetting 'default_layout') -eq 'scrolling')) { return }
    Set-HelperSetting 'default_layout' $(if ($On) { 'scrolling' } else { $null })
    if ($On) { Set-HelperSetting 'layouts' (New-Object PSObject) }
}

function Set-WindowsOptions([hashtable]$o) {
    Write-Step 'Adjusting Windows (taskbar, mouse, animations)'
    if ($o.taskbar -ne 'leave') {
        Set-HelperSetting 'taskbar' $o.taskbar                 # MadomakaseHelper does the rest
        [MadoNative]::TaskbarAutoHide($o.taskbar -ne 'shown')
    }
    else { Set-HelperSetting 'taskbar_default' $true }         # left alone: also by the helper, which moves the old default (Taskbar.cs)
    Set-HelperSetting 'focus_follows_mouse' $o.hover           # MadomakaseHelper does it; Windows' own would also move the mouse
    [MadoNative]::HoverFocus($false)
    Set-HelperSetting 'keep_cursor' $o.cursor
    if ($o.animations) { [MadoNative]::Animations($false, $false) }
    elseif ($o.again -and -not [MadoNative]::MinAnimate()) { $b = Get-WindowsState; [MadoNative]::Animations([bool]$b.animate_minimize, [bool]$b.animate_client) }
    # Win+Q and Win+S are Windows' own Search shortcuts and Win+K is Cast; Explorer sometimes catches them first (Win+Q = close
    # window, Win+K = keybindings); Win+O (see-through windows) locks the screen's rotation, Win+N is Windows' list of notifications. DisabledHotkeys turns single Win+letter shortcuts off; Explorer reads it when it starts.
    $current = [string](Get-RegValue $AdvancedKey 'DisabledHotkeys')
    $keys = $current
    foreach ($letter in 'Q', 'S', 'K', 'O', 'N') { if ($keys -notmatch $letter) { $keys += $letter } }
    if ($keys -ne $current) {
        Set-ItemProperty $AdvancedKey -Name DisabledHotkeys -Value $keys -Type String
        Write-Ok "Windows' own Win+Q and Win+S (Search), Win+K (Cast), Win+O (rotation lock) and Win+N (notifications) go away at the next sign-in"
    }
}

# ----------------------------------------------------------------- winget, bar, terminal, launcher
function Install-Winget {
    Update-SessionPath
    if (Get-Command winget -ErrorAction SilentlyContinue) { return }
    Write-Step 'Setting up winget (App Installer)'
    # On a fresh Windows 11 install, App Installer is present but registers only after first login/Store update.
    try { Add-AppxPackage -RegisterByFamilyName -MainPackage Microsoft.DesktopAppInstaller_8wekyb3d8bbwe } catch { }
    Update-SessionPath
    if (Get-Command winget -ErrorAction SilentlyContinue) { return }
    # the programs came along: winget is only needed later, for more programs in Settings
    if ($script:Offline) { $script:NoWinget = $true; return }
    try { Get-Winget } catch {
        $script:NoWinget = $true
        Write-Note "winget could not be set up: $($_.Exception.Message) The programs are fetched without it. Settings needs it to install more: it is `"App Installer`" in the Microsoft Store."
    }
}

function Get-Winget {
    $tmp = Join-Path $env:TEMP "madomakase-$([guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory -Path $tmp | Out-Null
    try { Get-WingetFrom $tmp } finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
    Update-SessionPath
    if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
        throw 'it is not there after its installation.'
    }
}

# signed packages: Windows checks who made them
function Get-WingetFrom([string]$tmp) {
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

# Widgets that came with a newer version, next to the same neighbour as in the default bar. Settings lists every widget
# it knows in the file, also those switched off ("hidden"): one that is not there at all is new.
function Add-NewWidgets([string]$File, $Default) {
    try { $now = Read-Json $File } catch { Write-Note "couldn't read $File, the bar stays as it is."; return }
    $slots = 'left', 'center', 'right'
    $have = @($slots | ForEach-Object { $now.$_ })
    $added = @()
    foreach ($slot in $slots) {
        $before = $null
        foreach ($id in $Default.$slot) {
            if ($have -notcontains $id -and $id -notlike 'spacer*') {
                $to = $slot
                $last = $id -eq @($Default.$slot)[-1]                  # at the very end stays there, wherever the others are now
                foreach ($s in $slots) { if (-not $last -and $before -and @($now.$s) -contains $before) { $to = $s } }
                $list = [Collections.ArrayList]@($now.$to | Where-Object { $_ })
                if ($last) { [void]$list.Add($id) } else { $list.Insert($list.IndexOf($before) + 1, $id) }
                Set-Prop $now $to @($list)
                if (@($Default.hidden) -contains $id) { Set-Prop $now 'hidden' @(@($now.hidden | Where-Object { $_ }) + $id) }
                $added += $id
            }
            $before = $id
        }
    }
    if ($added) { Write-Json $File $now; Write-Ok "new on the bar: $($added -join ', ') (Settings > Bar)" }
}

function Show-AiWidget([string]$File) {
    try { $now = Read-Json $File } catch { return }
    if (@($now.hidden) -notcontains 'ai') { return }
    Set-Prop $now 'hidden' @($now.hidden | Where-Object { $_ -and $_ -ne 'ai' })
    Write-Json $File $now
    Write-Ok 'the AI widget is on the bar now, with Win+A (Settings > Bar switches it off)'
}

# The widget for messages was in madomakase until 0.9.3. The contacts somebody wrote into it go to the backups, not away
function Remove-Messages {
    $book = "$HelperDir\messages-book.json"
    if (Test-Path -LiteralPath $book) { Backup-Files $Edition.BackupDir @($book); Write-Note 'The Messages widget is no longer part of madomakase; its contacts are in that backup' }
    foreach ($f in $book, "$HelperDir\messages.json", "$HelperDir\messages-ask.json", "$BarDir\widgets\MadoMessages", "$InstalledDir\widgets\MadoMessages") { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Recurse -Force -ErrorAction SilentlyContinue } }
    $file = "$BarDir\madomakase.json"
    if (-not (Test-Path $file)) { return }
    try { $layout = Read-Json $file } catch { return }         # Add-NewWidgets says so
    $was = $false
    foreach ($slot in 'left', 'center', 'right', 'hidden') { if ($layout.PSObject.Properties[$slot] -and @($layout.$slot) -contains 'messages') { $layout.$slot = @($layout.$slot | Where-Object { $_ -ne 'messages' }); $was = $true } }
    if ($was) { Write-Json $file $layout }
}

# All files of each widget's folder: some have a second one (MadoIcon has MadoBeside.qml), and without it the widgets that use it do not load
function Copy-Widgets([string]$Root, [hashtable]$o) {
    foreach ($w in Get-ChildItem (Join-Path $Root 'yasb\widgets\*\*.qml')) {
        $name = "$($w.Directory.Name)\$($w.Name)"
        $to = "$BarDir\widgets\$name"
        $fresh = Read-Text $w.FullName
        $text = $fresh
        if ((Test-Path $to) -and -not $o.reset) {              # a widget you edited keeps your changes
            $mine = Read-Text $to
            $last = if (Test-Path "$InstalledDir\widgets\$name") { Read-Text "$InstalledDir\widgets\$name" } else { $fresh }
            if ([ConfigMerge]::Twice($mine)) { Write-Note "$($w.BaseName): did not work any more and is written anew" }
            else {
                $text = [ConfigMerge]::Plain($last, $mine, $fresh)
                # what it began as stays, too: the next update compares with that again
                if (-not $text) { Write-Note "$($w.BaseName): your version stays, the update changes the same lines"; continue }
            }
        }
        Write-Utf8File $to $text
        Write-Utf8File "$InstalledDir\widgets\$name" $fresh
    }
}

function Install-Bar([string]$Root, [hashtable]$o) {
    Write-Step 'Installing the bar (YASB configuration)'
    Remove-Messages
    New-Item -ItemType Directory -Force -Path "$BarDir\widgets" | Out-Null
    Copy-Widgets $Root $o
    $file = "$BarDir\madomakase.json"
    $default = Read-Json (Join-Path $Root 'yasb\madomakase.json')
    if ($o.bar) { $default = Get-BarLayout $default }
    if (-not (Test-Path $file)) {                             # a re-run keeps the bar chosen in Settings
        $layout = $default
        # clock and date in Windows' regional format (Settings > Time & language > Region), e.g. de-DE: 14:05 and
        # "Freitag, 11.12.2026", en-US: 2:05 PM and "Friday, 12/11/2026"
        $c = Get-Culture
        Set-Prop $layout 'locale' $c.Name
        Set-Prop $layout 'time_format' (ConvertTo-QtFormat $c.DateTimeFormat.ShortTimePattern $c)
        Set-Prop $layout 'date_format' ('dddd, ' + (ConvertTo-QtFormat $c.DateTimeFormat.ShortDatePattern $c))
        Write-Json $file $layout
        Write-Ok ("clock in the Windows format of {0}: {1}, {2}" -f $c.Name, $layout.time_format, $layout.date_format)
    } else {
        Add-NewWidgets $file $default
        # off by default until 0.7.1: on once with the update; switched off after that it stays off
        if (-not (Get-HelperSetting 'ai_widget_default')) { Show-AiWidget $file }
    }
    Set-HelperSetting 'ai_widget_default' $true
    Write-Ok "$BarDir (one bar per monitor; MadomakaseHelper writes config.yaml, layout and theme)"
}

# -WithOthers: the side that the widgets of a team open on (MadoSides.qml). With the first connection the contacts come along (SyncPage.cs)
function Set-WithOthers {
    Write-Json "$HelperDir\others.json" ([pscustomobject]@{ calendar = $true; tasks = $true; contacts = $true })
    Set-HelperSetting 'server' $true                             # the parts for Madomakase Server (Unfinished.cs)
    Write-Ok 'calendar, tasks and contacts: with others'
}

# Ctrl+Shift+C, V, X in Windows Terminal: copy, paste, cut. (Alacritty: Terminals.cs.) A terminal cannot take text out of the
# line being typed, the shell can: cut copies what is marked with the mouse and passes Ctrl+X on, with which PowerShell cuts
# what is marked with Shift+arrows. A key that has a meaning of the user's own keeps it.
function Add-TerminalKeys($Wt) {
    foreach ($list in 'actions', 'keybindings') { if (-not $Wt.PSObject.Properties[$list]) { Set-Prop $Wt $list @() } }
    $used = @(@($Wt.actions) + @($Wt.keybindings) | Where-Object { $_ -and $_.PSObject.Properties['keys'] } | ForEach-Object { $_.keys } |
        ForEach-Object { (("$_".ToLower() -split '\+') | Sort-Object) -join '+' })
    $cut = [pscustomobject]@{ action = 'multipleActions'; actions = @(
        [pscustomobject]@{ action = 'copy'; singleLine = $false }, [pscustomobject]@{ action = 'sendInput'; input = [string][char]0x18 }) }
    foreach ($k in @('c', 'Terminal.CopyToClipboard'), @('v', 'Terminal.PasteFromClipboard'), @('x', 'User.madomakase.cut')) {
        if ($used -contains ((('ctrl', 'shift', $k[0]) | Sort-Object) -join '+')) { continue }
        if ($k[0] -eq 'x') { $Wt.actions = @(@($Wt.actions) | Where-Object { $_ -and $_.id -ne $k[1] }) + @([pscustomobject]@{ command = $cut; id = $k[1]; name = 'Cut' }) }
        $Wt.keybindings = @(@($Wt.keybindings) | Where-Object { $_ }) + @([pscustomobject]@{ id = $k[1]; keys = "ctrl+shift+$($k[0])" })
    }
}

function Install-TerminalTheme([string]$Root, [hashtable]$o) {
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
    $all = -not $o.again -or $o.reset
    $values = [ordered]@{}
    foreach ($p in $theme.defaults.PSObject.Properties) { $values[$p.Name] = $p.Value }
    Set-Options $wt.profiles.defaults $values 'terminal' $all
    if ($all) { Set-Prop $wt 'theme' 'dark' }
    # once: taken out after that, they stay out
    if ($o.reset -or -not (Get-HelperSetting 'terminal_keys')) { Add-TerminalKeys $wt; Set-HelperSetting 'terminal_keys' $true }
    # The font came with this setup: a Terminal that is open already, also the one this runs in, cannot find it and would
    # say so. MadomakaseHelper sets it when that one is closed (TerminalFont.cs).
    $font = $wt.profiles.defaults.PSObject.Properties['font']
    if ($script:NewFont -and $font -and $font.Value.face -eq $theme.defaults.font.face -and (Get-Mine WindowsTerminal)) {
        $rest = New-Object PSObject
        foreach ($p in $font.Value.PSObject.Properties) { if ($p.Name -ne 'face') { Set-Prop $rest $p.Name $p.Value } }
        Set-Prop $wt.profiles.defaults 'font' $rest
        Set-HelperSetting 'terminal_font' ([pscustomobject]@{ face = $theme.defaults.font.face; since = [DateTime]::UtcNow.ToFileTimeUtc(); tell = $false })
    }
    Write-Json $path $wt
    Write-Ok 'font, padding, opacity (colours follow the theme)'
}

# The PowerShell profile that Settings has set up, by an older version: it starts faster now. One that was changed since stays.
function Update-ShellProfile([string]$Root) {
    if (-not (Test-Path "$HelperDir\shell-profile.json")) { return }
    & { $ErrorActionPreference = 'Continue'
        & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "$Root\tools\Set-ShellProfile.ps1" -Renew 2>&1 | ForEach-Object { if ($_ -is [string]) { Write-Ok $_ } } }
    if ($LASTEXITCODE -ne 0) { Write-Note 'The PowerShell profile stays as it was. Settings > System > PowerShell profile sets it up anew' }
}

function Install-FlowLauncher([string]$Root, [hashtable]$o) {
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
        Get-Mine Flow.Launcher | Stop-Process -Force
        Start-Sleep -Seconds 1
        if (-not (Test-Path $settings)) { Write-Note 'Flow Launcher did not create its settings; open it once and re-run this script.'; return }
    }

    $appDir = Get-FlowApp
    try { $s = Read-Json $settings } catch { Write-Note "Couldn't parse Flow Launcher settings; skipping. ($($_.Exception.Message))"; return }
    $values = [ordered]@{
        Hotkey = 'Alt + Space'                 # Win+Space is reserved by Windows; the shortcuts map it
        Theme = 'Madomakase'                      # written by Set-MadomakaseTheme.ps1
        UseDropShadowEffect = $false; BackdropType = 0
        WindowSize = 720
        QueryBoxFont = 'JetBrainsMono NF'; ResultFont = 'JetBrainsMono NF'; ResultSubFont = 'JetBrainsMono NF'
        QueryBoxFontSize = 18; ResultItemFontSize = 15; ResultSubItemFontSize = 12; ItemHeightSize = 52
        UseSound = $false; UseAnimation = $true; AnimationSpeed = 'Fast'
        UseClock = $false; UseDate = $false
        ShowHomePage = $false; MaxResultsToShow = 8
        SearchWindowScreen = 'Cursor'; SearchWindowAlign = 'Center'   # open on the monitor under the mouse
        PlaceholderText = $(if ((Get-HelperSetting 'language') -eq 'de') { 'Suchen' } else { 'Search' }) + [char]0x2026
        HideNotifyIcon = $true; HideOnStartup = $true; HideWhenDeactivated = $true
        StartFlowLauncherOnSystemStartup = $true
        AutoUpdatePlugins = $false             # else it looks online for new versions of them every five hours; "pm update" in its box does it when wanted
    }
    Set-Options $s $values 'flowlauncher' (-not $o.again -or $o.reset)
    Set-Prop $s 'FirstLaunch' $false
    if ($appDir) { Set-Prop $s 'ReleaseNotesVersion' ($appDir.Name -replace '^app-', '') }
    Write-Json $settings $s
    Write-Ok 'Win+Space / Alt+Space'
}
