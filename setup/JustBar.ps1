# JustBar.ps1 - "Just features and bar", the small installation: the bar with its widgets on a Windows that stays as it is. No GlazeWM, no
# Flow Launcher, no themes and wallpapers, no arranging of windows. What the programs leave out then is in tools\JustBar.cs.
#
# Chosen on a PC that has all of madomakase, the rest is removed (Remove-Rest) and Windows looks as before the first installation again. What
# belongs to it and is the user's own waits in "full" in the helper's folder, and is put back when another way is chosen again (Restore-Rest).
# Settings, tasks, answers, the calendar and passwords are the same in both.
# Used by install.ps1 after Common.ps1, Edition.ps1, Before.ps1 and Steps.ps1. Windows PowerShell 5.1.

$FullDir = "$HelperDir\full"

# the bar of a new installation: these are on, all others are in Settings > Bar to switch on
$BarWidgets = 'remind', 'time', 'date', 'notifications', 'ai'
function Get-BarLayout($Layout) {
    foreach ($slot in 'left', 'center', 'right') { $Layout.$slot = @($Layout.$slot | Where-Object { $_ -notin 'launcher', 'workspaces' }) }
    $Layout.hidden = @(@($Layout.left) + @($Layout.center) + @($Layout.right) | Where-Object { $_ -notin $BarWidgets -and $_ -notlike 'spacer*' })
    $Layout
}

# Its font, Meslo, as Settings > Themes > Font loads one (Fonts.cs): for this user, without admin rights. The uninstaller takes it away
# (Remove-LoadedFonts). The icons stay JetBrainsMono's. Without it everything is in JetBrainsMono, so nothing of this stops the setup
function Install-BarFont([string]$Root) {
    $font = (Read-Json "$Root\setup\packages.json").font
    $dir = "$env:LOCALAPPDATA\Microsoft\Windows\Fonts"
    $key = 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\Fonts'
    $list = @($font.files | Where-Object { $_.file -match '^MesloLGSNerdFont(Propo)?-(Regular|Bold|Italic|BoldItalic)\.ttf$' })
    if (-not @($list | Where-Object { -not (Test-Path -LiteralPath "$dir\$($_.file)") })) { return }
    Write-Step 'Loading the font Meslo'
    $tmp = Join-Path $env:TEMP ('madomakase-' + [guid]::NewGuid().ToString('N'))
    try {
        foreach ($d in $tmp, $dir) { New-Item -ItemType Directory -Force -Path $d | Out-Null }
        if (-not (Test-Path $key)) { New-Item $key -Force | Out-Null }
        foreach ($f in $list) {
            $to = "$dir\$($f.file)"
            if (Test-Path -LiteralPath $to) { continue }
            $from = "$script:Offline\fonts\$($f.file)"
            if (-not $script:Offline -or -not (Test-Path -LiteralPath $from)) { $from = "$tmp\$($f.file)"; Invoke-WebRequest "$($font.from)$($f.file)" -OutFile $from -UseBasicParsing }
            if ((Get-Sha256 $from) -ne $f.sha256) { throw "$($f.file) is damaged." }
            Copy-Item -LiteralPath $from $to
            Set-ItemProperty $key -Name "$($f.file -replace '\.ttf$') (TrueType)" -Value $to -Type String      # from the next sign-in on
            [void][MadoNative]::AddFontResource($to)                                                             # and until then
        }
        Write-Ok 'the bar and its windows are in Meslo'
    } catch { Write-Note "The font Meslo could not be loaded: $($_.Exception.Message) JetBrainsMono is used; the next update tries it again." }
    finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}

# As Install-GlazeConfig: an update keeps the shortcuts that were changed, and brings new ones
function Install-Keys([string]$Root, [hashtable]$o) {
    Write-Step 'Writing the shortcuts'
    $file = "$HelperDir\keys.yaml"; $last = "$InstalledDir\keys.yaml"
    $fresh = (Read-Text (Join-Path $Root 'config\keys.yaml')).Replace('{{HELPKEY}}', (Get-HelpKey))
    $yaml = $fresh
    if ((Test-Path $file) -and (Test-Path $last) -and -not $o.reset) {
        $notes = New-Object 'Collections.Generic.List[string]'
        $mine = Read-Text $file
        $yaml = [ConfigMerge]::Yaml((Read-Text $last), $mine, $fresh, $notes)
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
    if ((Test-Path "$ThemeDir\Set-MadomakaseTheme.ps1") -and (Get-HelperSetting 'browser_theme' $true)) {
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
