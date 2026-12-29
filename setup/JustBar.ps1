# JustBar.ps1 - "Just features and bar", the small installation: the bar with its widgets on a Windows that stays as it is. No GlazeWM, no
# Flow Launcher, no themes and wallpapers, no arranging of windows. What the programs leave out then is in tools\JustBar.cs.
#
# Chosen on a PC that has all of madomakase, the rest is removed (Remove-Rest) and Windows looks as before the first installation again. What
# belongs to it and is the user's own waits in "full" in the helper's folder, and is put back when another way is chosen again (Restore-Rest).
# Settings, tasks, answers, the calendar and passwords are the same in both.
# Used by install.ps1 after Common.ps1, Edition.ps1, Before.ps1 and Steps.ps1. Windows PowerShell 5.1.

$FullDir = "$HelperDir\full"

# the bar of a new installation: these are on, all others are in Settings > Bar to switch on
$BarWidgets = 'remind', 'time', 'date', 'notifications', 'ai', 'contacts'
function Get-BarLayout($Layout) {
    foreach ($slot in 'left', 'center', 'right') { $Layout.$slot = @($Layout.$slot | Where-Object { $_ -notin 'launcher', 'workspaces' }) }
    $Layout.hidden = @(@($Layout.left) + @($Layout.center) + @($Layout.right) | Where-Object { $_ -notin $BarWidgets -and $_ -notlike 'spacer*' })
    $Layout
}

# Its font (tools\Fonts.cs, ForBar), for this user only, as Settings fetches others (Before.ps1 removes both). One that is on this PC already is left alone
function Install-BarFont([string]$Root) {
    Add-NativeHelpers; Add-Type -AssemblyName System.Drawing
    $there = { param($f) try { (New-Object Drawing.FontFamily $f).Dispose(); $true } catch { $false } }
    if ((& $there 'Arimo Nerd Font') -and (& $there 'Arimo Nerd Font Propo')) { return }
    $dir = "$env:LOCALAPPDATA\Microsoft\Windows\Fonts"; $key = 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\Fonts'
    $temp = "$env:TEMP\madomakase-font-$([guid]::NewGuid().ToString('N'))"
    $id = 'ryanoasis.Arimo'
    try {
        $p = Find-Package $id $script:Offline
        if (-not $p) {
            New-Item -ItemType Directory -Force -Path $temp | Out-Null
            Copy-Item -LiteralPath "$Root\setup\packages.json" $temp
            $a = (Read-Json "$temp\packages.json").packages | Where-Object { $_.id -eq $id }
            Write-Ok "fetching $($a.name) ..."
            Invoke-WebRequest $a.url -OutFile "$temp\$($a.file)" -UseBasicParsing
            $p = Find-Package $id $temp
            if (-not $p) { throw 'the download is damaged.' }
        }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        if (-not (Test-Path $key)) { New-Item $key -Force | Out-Null }
        $files = @()
        $zip = [IO.Compression.ZipFile]::OpenRead($p.path)
        try {
            foreach ($e in $zip.Entries) {
                if ($e.FullName -cnotmatch '^ArimoNerdFont(Propo)?-(Regular|Bold|Italic|BoldItalic)\.ttf$') { continue }
                $to = "$dir\$($e.FullName)"
                if (-not (Test-Path -LiteralPath $to)) { [IO.Compression.ZipFileExtensions]::ExtractToFile($e, "$to.part", $true); Move-Item -LiteralPath "$to.part" $to }
                Set-ItemProperty $key -Name "$([IO.Path]::GetFileNameWithoutExtension($to)) (TrueType)" -Value $to -Type String       # from the next sign-in on
                $files += $to
            }
        } finally { $zip.Dispose() }
        if ($files.Count -ne 8) { throw 'the download is damaged.' }
        [MadoNative]::AddFonts($files)                             # and until then
        Write-Ok "$($p.name) is installed"
    } catch { Write-Note "Arimo, the font of the bar, could not be installed: $($_.Exception.Message) Until the next update the bar has Windows' own font" }
    finally { Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue }
}

# Windows' animations and round corners belong to it here. All of madomakase switches both off, and they may still be off: after an
# installation from before ($Before), or one that has changed to the bar. Put back once; from then on they are as you set them in Windows
function Restore-Moves([bool]$Before) {
    if (Get-HelperSetting 'bar_moves') { return }
    if ($Before) {
        [MadoNative]::Animations($true, $true)
        $p = Start-Process "$HelperDir\$HelperName.exe" '--let-go' -PassThru      # the windows that are open now
        if (-not $p.WaitForExit(15000)) { $p | Stop-Process -Force }
        Write-Ok "Windows' animations and round corners are on"
    }
    Set-HelperSetting 'bar_moves' $true
}

# As Install-GlazeConfig: an update keeps the shortcuts that were changed, and brings new ones
function Install-Keys([string]$Root, [hashtable]$o) {
    Write-Step 'Writing the shortcuts'
    $file = "$HelperDir\keys.yaml"; $last = "$InstalledDir\keys.yaml"
    $fresh = (Read-Text (Join-Path $Root 'config\keys.yaml')).Replace('{{HELPKEY}}', (Get-HelpKey))
    $yaml = $fresh
    if ((Test-Path $file) -and -not $o.reset) {
        $notes = New-Object 'Collections.Generic.List[string]'
        $mine = Read-Text $file
        # kept by the uninstaller, without the one it began as: every difference is yours
        $yaml = [ConfigMerge]::Yaml($(if (Test-Path $last) { Read-Text $last } else { $fresh }), $mine, $fresh, $notes)
        if ($yaml) { Write-Ok 'your shortcuts are kept, new ones were added' }
        else { $yaml = $mine; Write-Note 'your shortcuts could not be combined with the new ones and stay as they are' }
        foreach ($n in $notes) { Write-Ok $n }
    }
    Write-Utf8File $file $yaml
    Write-Utf8File $last $fresh
    Write-Ok $file
}

# Windows' own Win+A and Win+K (Cast) make room at the next sign-in; until then the helper takes the keys before Windows does
function Set-BarHotkeys {
    $current = [string](Get-RegValue $AdvancedKey 'DisabledHotkeys')
    $keys = $current
    foreach ($letter in 'A', 'K') { if ($keys -notmatch $letter) { $keys += $letter } }
    if ($keys -ne $current) { Set-ItemProperty $AdvancedKey -Name DisabledHotkeys -Value $keys -Type String }
}

# What goes with admin rights when all of madomakase was here. Programs that were there before it stay
function Get-RestPlan {
    $plan = @{ remove = @(@(if ((Test-Before 'glazewm') -ne $true) { Find-Removable $AllPrograms }) + @(if ((Test-Before 'zebar') -ne $true) { Find-Removable @{ id = 'glzr-io.zebar'; name = 'Zebar'; match = '^Zebar$' } }) | Where-Object { $_ }) }
    $cursor = Get-CursorBefore
    if ((Test-CursorKept) -and "$cursor" -ne '0') { $plan.cursor = $cursor }
    if (Test-BrowserKeysOpen) { $plan.browser = 'revoke' }
    if (Get-GuardedBrowsers -Any) { $plan.guard = 'remove' }
    $plan
}

# From all of madomakase to the bar alone. The desktop is stopped, and its files are in the backup already
function Remove-Rest([string]$Root) {
    Write-Step 'Putting Windows back as it was, and keeping your settings'
    New-Item -ItemType Directory -Force -Path $FullDir | Out-Null
    # done again after it was cut off: what is there by now is no longer that of the full version
    foreach ($f in $GlazeFile, $BarFile, "$ThemeDir\themes.json", "$ThemeDir\current.json") { if ((Test-Path -LiteralPath $f) -and ($f -ne $GlazeFile -or (Test-Ours $f))) { Copy-Item -LiteralPath $f $FullDir -Force } }

    # the programs of the version from before still know how. Each may fail without stopping the rest
    $exe = "$HelperDir\$HelperName.exe"
    $ask = { param([string]$What, [int]$Seconds) if (Test-Path $exe) { $p = Start-Process $exe $What -PassThru; if (-not $p.WaitForExit($Seconds * 1000)) { $p | Stop-Process -Force } } }
    if ((Test-Path "$ThemeDir\Set-MadomakaseTheme.ps1") -and (Get-HelperSetting 'browser_theme' $false)) {
        Set-HelperSetting 'browser_theme' $false
        try { & $script:Pwsh -NoProfile -ExecutionPolicy Bypass -File "$ThemeDir\Set-MadomakaseTheme.ps1" -Reapply -NoWallpaper | Where-Object { $_ -match 'browsers' } | ForEach-Object { Write-Ok ([string]$_).Trim() } } catch { Write-Note "the theme could not be taken out of the web browsers: $($_.Exception.Message)" }
        Set-HelperSetting 'browser_theme' $true                # as it was, for the way back
    }
    & $ask '--let-go' 15
    if (Get-HelperSetting 'signin') { & $ask '--sign-in restore' 30 }
    & $ask '--notifications restore' 30
    [MadoNative]::ShowTaskbars(); [MadoNative]::ShowPointer()
    Restore-WindowsState
    Restore-Touchpad
    Restore-Terminals (-not (Test-Path "$HelperDir\shell-profile.json"))
    Set-HelperSetting 'terminal_keys' $null
    try { Remove-ThemePictures } catch { Write-Note "the wallpapers of the themes could not be deleted: $($_.Exception.Message)" }

    $startup = [Environment]::GetFolderPath('Startup')
    Remove-Item (Join-Path $startup $GlazeLink) -ErrorAction SilentlyContinue
    Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder' -Name $GlazeLink -ErrorAction SilentlyContinue

    $plan = Get-RestPlan
    if ($plan.remove.Count -or $plan.browser -or $plan.guard -or $null -ne $plan.cursor) {
        Write-Step 'Removing GlazeWM'
        Write-Ok 'Windows asks for admin rights now ...'
        $r = Invoke-Admin $Root $plan
        if ($r.Declined) { Write-Note 'Admin rights were declined: GlazeWM stays on the PC, but no longer starts. It is in Windows Settings > Apps' }
        elseif ($r.Failed.Count) { Write-Note 'GlazeWM could not be removed; it no longer starts. It is in Windows Settings > Apps' }
    }
    if (Find-App '^Flow Launcher') {
        if ((Test-Before 'flow') -eq $true) {
            Remove-LauncherPlugin
            try { Restore-Launcher; Write-Ok 'Flow Launcher was there before madomakase: it stays, and looks as before' } catch { Write-Note "Flow Launcher's settings could not be put back: $($_.Exception.Message)" }
        } else {
            Remove-FlowLauncher
            Remove-LauncherPlugin
            Remove-LauncherRest ((Test-Before 'flow') -eq $false)
        }
    }

    # still there, though it came with madomakase: not one of your own later (Restore-Rest)
    Write-Json "$FullDir\left.json" @(if (Find-App '^GlazeWM\b') { 'glazewm' }; if (Find-App '^Zebar$') { 'zebar' }; if (Find-App '^Flow Launcher') { 'flow' })

    # the files of the parts that went; the user's own GlazeWM configuration from before comes back
    foreach ($f in $GlazeFile, "$GlazeFile.bak", "$GlzrDir\glazewm\config.new.yaml", $ThemeDir, "$env:LOCALAPPDATA\madomakase-pictures", "$HelperDir\previews", $BarFile) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Recurse -Force -ErrorAction SilentlyContinue } }
    Restore-GlazeConfig
    foreach ($d in "$GlzrDir\glazewm", $GlzrDir) { Remove-EmptyFolder $d }
    # Alacritty's own file asks for the colours of the theme: empty, or it complains each time
    $own = "$env:APPDATA\alacritty\alacritty.toml"
    if ((Test-Path -LiteralPath $own) -and (Read-Text $own).Contains('MadomakaseTheme')) { Write-Utf8File "$ThemeDir\alacritty.toml" "# madomakase: the colours of the theme, none here`n" }
}

# From the bar alone to all of madomakase. A GlazeWM or Flow Launcher that is here now came from the user: the uninstaller leaves it
function Restore-Rest {
    Write-Step 'Bringing back your settings of the full version'
    $b = Get-WindowsState
    Restore-Hotkeys $b
    $left = if (Test-Path "$FullDir\left.json") { @(Read-Json "$FullDir\left.json") } else { @() }
    if (-not $b.PSObject.Properties['programs']) { Set-Prop $b 'programs' (New-Object PSObject) }
    foreach ($p in $script:HadPrograms.PSObject.Properties) { if ($p.Name -in 'glazewm', 'zebar', 'flow' -and $p.Value -and $p.Name -notin $left) { Set-Prop $b.programs $p.Name $true } }
    if (-not $b.PSObject.Properties['look']) { Set-Prop $b 'look' $null }
    try { $b.look = Read-Look; Save-Picture } catch { }        # the wallpaper and the colours may have changed since
    $b.taskbar_autohide = [MadoNative]::IsTaskbarAutoHide()
    Write-Json $BeforeFile $b
    New-Item -ItemType Directory -Force -Path "$HelperDir\before" | Out-Null
    if ((Test-Path $GlazeFile) -and -not (Test-Ours $GlazeFile)) { Copy-Item -LiteralPath $GlazeFile "$HelperDir\before\config.yaml" -Force; Remove-Item -LiteralPath $GlazeFile }
    if ($script:HadPrograms.flow -and (Test-Path $FlowSettings) -and -not (Test-Ours $FlowSettings)) { Copy-Item -LiteralPath $FlowSettings "$HelperDir\before\FlowLauncher.Settings.json" -Force }

    $link = Join-Path ([Environment]::GetFolderPath('Startup')) $GlazeLink
    if (Test-Path -LiteralPath $link) { Copy-Item -LiteralPath $link "$HelperDir\before" -Force }

    foreach ($f in @{ from = 'config.yaml'; to = $GlazeFile }, @{ from = (Split-Path $BarFile -Leaf); to = $BarFile }, @{ from = 'themes.json'; to = "$ThemeDir\themes.json" }, @{ from = 'current.json'; to = "$ThemeDir\current.json" }) {
        if (-not (Test-Path "$FullDir\$($f.from)")) { if ($f.to -eq $BarFile) { Remove-Item $BarFile -ErrorAction SilentlyContinue }; continue }       # the small bar is none for the full version
        New-Item -ItemType Directory -Force -Path (Split-Path $f.to) | Out-Null
        Copy-Item -LiteralPath "$FullDir\$($f.from)" $f.to -Force
    }
    Remove-Item (Join-Path ([Environment]::GetFolderPath('Startup')) $BarLink) -ErrorAction SilentlyContinue
    Set-HelperSetting 'just_bar' $null
    Set-HelperSetting 'bar_moves' $null
    Remove-Item -LiteralPath $FullDir -Recurse -Force -ErrorAction SilentlyContinue        # last: cut off before, all this is done again
}

function Start-Bar([hashtable]$o) {
    Write-Step 'Enabling autostart'
    New-Shortcut (Join-Path ([Environment]::GetFolderPath('Startup')) $BarLink) "$HelperDir\MadomakaseHelper.exe" '--start'
    Write-Ok 'the bar starts at login'
    if (-not $o.start) { return }
    Write-Step 'Starting the bar'
    Start-Process "$HelperDir\MadomakaseHelper.exe" -ArgumentList '--start'
    for ($i = 0; $i -lt 20 -and -not (Get-Mine yasb); $i++) { Start-Sleep -Milliseconds 500 }
    Write-Ok "running: $((Get-Mine yasb, MadomakaseHelper | Select-Object -ExpandProperty Name | Sort-Object -Unique) -join ', ')"
}
