# Before.ps1 - the PC as it was before the first installation, apart from Windows' own settings (those: Common.ps1): which programs
# were there, and your own configuration of the programs that madomakase sets up. install.ps1 keeps it in the helper's folder
# (before\, and "programs" in windows-before.json), uninstall.ps1 puts it back.
#
# Installations from before 0.8.7 have no such record. For them the oldest backup counts: the first installation made it before it
# changed anything. What has our mark in it is not from before. Windows PowerShell 5.1.

# file in the record and in the backups -> where it belongs
function Get-TerminalFiles {
    [ordered]@{
        'WindowsTerminal.settings.json'         = "$env:LOCALAPPDATA\Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json"
        'WindowsTerminalPreview.settings.json'  = "$env:LOCALAPPDATA\Packages\Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe\LocalState\settings.json"
        'WindowsTerminalPortable.settings.json' = "$env:LOCALAPPDATA\Microsoft\Windows Terminal\settings.json"
    }
}
$FlowSettings = "$env:APPDATA\FlowLauncher\Settings\Settings.json"
$OurMark = '(?i)madomakase|winomarchy|Mechanoonna|OmarchyHelper|OmarchyTheme|"(colorScheme|Theme)":\s*"Omarchy"'        # old names too
function Test-Ours([string]$File) { [IO.File]::ReadAllText($File) -match $OurMark }

# which of the programs are there now; read before anything is installed
function Read-Programs {
    [pscustomobject]@{
        glazewm = [bool](Find-App '^GlazeWM\b'); yasb = [bool](Find-App '^YASB'); zebar = [bool](Find-App '^Zebar$'); flow = [bool](Find-App '^Flow Launcher')
        font = [bool](Find-App '^JetBrainsMono Nerd Font'); pwsh = [bool](Get-Command pwsh -ErrorAction SilentlyContinue)
    }
}

# An installation that failed half way may have brought some of them: what was read before it counts for a week
function Read-FirstPrograms {
    $file = "$HelperDir\programs-before.json"
    $now = Read-Programs
    if ((Test-Path $file) -and (Get-Item $file).LastWriteTime -gt (Get-Date).AddDays(-7)) {
        try { $was = Read-Json $file; foreach ($p in $was.PSObject.Properties) { if ($p.Value -eq $false) { Set-Prop $now $p.Name $false } } } catch { }
    }
    Write-Json $file $now
    $now
}

# Once, at the first installation, while everything is still as it was. $Programs: Read-Programs
function Save-Before($Programs) {
    $to = "$HelperDir\before"
    $keep = {
        param($file, $name)
        if (-not (Test-Path -LiteralPath $file -PathType Leaf) -or (Test-Ours $file)) { return }
        New-Item -ItemType Directory -Force -Path $to | Out-Null
        Copy-Item -LiteralPath $file "$to\$name" -Force
    }
    $t = Get-TerminalFiles
    foreach ($n in $t.Keys) { & $keep $t[$n] $n }
    & $keep $GlazeFile 'config.yaml'
    if ($Programs.flow) { & $keep $FlowSettings 'FlowLauncher.Settings.json' }           # else its own setup has just made them
    # the whole folder: YASB's configuration has further files (styles.css), and the bar takes their place
    if ((Test-Path "$BarDir\config.yaml") -and -not (Test-Ours "$BarDir\config.yaml")) {
        New-Item -ItemType Directory -Force -Path "$to\yasb" | Out-Null
        Get-ChildItem -LiteralPath $BarDir -Force | Where-Object { $_.Extension -ne '.log' } | Copy-Item -Destination "$to\yasb" -Recurse -Force
    }
    $link = Join-Path ([Environment]::GetFolderPath('Startup')) $GlazeLink
    if (Test-Path -LiteralPath $link) { New-Item -ItemType Directory -Force -Path $to | Out-Null; Copy-Item -LiteralPath $link $to -Force }
}

# Known: whether we know what was there; File: it, or nothing where there was none
function Find-Before([string]$Name) {
    $file = "$HelperDir\before\$Name"
    if (Test-Path -LiteralPath $file) { return @{ Known = $true; File = $file } }
    if ((Get-WindowsState).PSObject.Properties['programs']) { return @{ Known = $true; File = $null } }
    $old = if ($Name -eq 'yasb') { 'yasb.config.yaml' } else { $Name }
    foreach ($d in Get-ChildItem $Edition.BackupDir -Directory -ErrorAction SilentlyContinue | Where-Object Name -match '^\d{8}-\d{6}$' | Sort-Object Name) {
        $f = "$($d.FullName)\$old"
        if (-not (Test-Path -LiteralPath $f)) { continue }
        if (Test-Ours $f) { return @{ Known = $true; File = $null } }          # none at the first installation: it would be in an older one
        return @{ Known = $true; File = $f }
    }
    @{ Known = $false; File = $null }
}

# $true: it was there before madomakase, $false: it came with it, nothing: not known
function Test-Before([string]$Program) {
    $p = (Get-WindowsState).PSObject.Properties['programs']
    if ($p -and $p.Value.PSObject.Properties[$Program]) { return [bool]$p.Value.$Program }
    # its settings from before are in the oldest backup: then it was
    $name = @{ glazewm = 'config.yaml'; yasb = 'yasb'; flow = 'FlowLauncher.Settings.json' }[$Program]
    if (-not $name) { return }
    $was = Find-Before $name
    if ($was.File) { return $true }
    if ($Program -eq 'flow' -and $was.Known) { return $false }              # it writes its settings at its first start
}

# ---- Windows Terminal: what the setup, the themes and Settings > Terminal write there. Your profiles, keys and everything else stay as they are now
$TerminalValues = 'colorScheme', 'font', 'padding', 'opacity', 'useAcrylic', 'cursorShape', 'historySize', 'scrollbarState'
$TerminalGlobals = 'theme', 'showTabsInTitlebar', 'alwaysShowTabs', 'launchMode', 'copyOnSelect'
$TerminalKeys = @{ 'ctrl+shift+c' = 'Terminal.CopyToClipboard'; 'ctrl+shift+v' = 'Terminal.PasteFromClipboard'; 'ctrl+shift+x' = 'User.madomakase.cut' }

function Read-Terminal([string]$File) { [regex]::Replace([IO.File]::ReadAllText($File), '(?m)^\s*//.*$', '') | ConvertFrom-Json }
function Copy-Prop($From, $To, [string]$Name) {
    if ($From -and $From.PSObject.Properties[$Name]) { Set-Prop $To $Name $From.$Name } else { $To.PSObject.Properties.Remove($Name) }
}
# $Was: the file from before; without one Windows Terminal's own defaults count again. $Start: also what it starts with
function Restore-Terminal([string]$File, [string]$Was, [bool]$Start) {
    if (-not (Test-Path -LiteralPath $File)) { return $false }
    $t = Read-Terminal $File
    $b = if ($Was) { Read-Terminal $Was } else { New-Object PSObject }
    $had = if ($b.profiles -and $b.profiles -isnot [array]) { $b.profiles.defaults }
    if ($t.profiles -and $t.profiles -isnot [array]) {
        if ($t.profiles.defaults) { foreach ($n in $TerminalValues) { Copy-Prop $had $t.profiles.defaults $n } }
        $list = @($t.profiles.list | Where-Object { $_ })
        foreach ($p in $list) { if ($p.colorScheme -in 'Madomakase', 'Omarchy', 'Mechanoonna' -and $p.colorScheme -notin @($b.schemes | ForEach-Object { $_.name })) { $p.PSObject.Properties.Remove('colorScheme') } }        # old name
        if ($Start -and $b.defaultProfile -and $b.defaultProfile -in @($list | ForEach-Object { $_.guid })) { Set-Prop $t 'defaultProfile' $b.defaultProfile }
    }
    foreach ($n in $TerminalGlobals) { Copy-Prop $b $t $n }
    if ($t.PSObject.Properties['schemes']) {
        $mine = @($b.schemes | Where-Object { $_ } | ForEach-Object { $_.name })
        $t.schemes = @($t.schemes | Where-Object { $_ -and ($_.name -notin 'Madomakase', 'Omarchy', 'Mechanoonna' -or $_.name -in $mine) })        # old name
    }
    if ($t.PSObject.Properties['actions']) { $t.actions = @($t.actions | Where-Object { $_ -and $_.id -notin 'User.madomakase.cut', 'User.winomarchy.cut' }) }        # old name
    if ($t.PSObject.Properties['keybindings']) {
        $own = @($b.keybindings | Where-Object { $_ } | ForEach-Object { "$($_.keys)=$($_.id)" })
        $t.keybindings = @($t.keybindings | Where-Object { $_ -and ("$($_.keys)=$($_.id)" -in $own -or ($_.id -ne $TerminalKeys["$($_.keys)"] -and $_.id -notin 'User.madomakase.cut', 'User.winomarchy.cut')) })        # old name
    }
    Write-Json $File $t
    return $true
}
# PowerShell 7 goes: Windows Terminal must not go on starting it
function Clear-PwshStart {
    foreach ($f in (Get-TerminalFiles).Values) {
        if (-not (Test-Path -LiteralPath $f)) { continue }
        try {
            $t = Read-Terminal $f
            $p = @($t.profiles.list | Where-Object { $_ -and $_.guid -eq $t.defaultProfile })
            if ($t.defaultProfile -and $p.Count -and "$($p[0].source)" -eq 'Windows.Terminal.PowershellCore') { $t.PSObject.Properties.Remove('defaultProfile'); Write-Json $f $t }
        } catch { }
    }
}
function Restore-Terminals([bool]$Start) {
    $files = Get-TerminalFiles
    foreach ($n in $files.Keys) {
        try { if (Restore-Terminal $files[$n] (Find-Before $n).File $Start) { Write-Ok "$($n -replace '\..*'): colours, font and keys as before" } }
        catch { Write-Note "$($n -replace '\..*'): its settings could not be put back ($($_.Exception.Message))" }
    }
}

# ---- Flow Launcher
# It stays: the options the setup changed, as they were
function Restore-Launcher {
    if (Test-Path $FlowSettings) {
        $s = Read-Json $FlowSettings
        $was = (Find-Before 'FlowLauncher.Settings.json').File
        $b = if ($was) { Read-Json $was }
        $names = @('Theme')
        if (Test-Path "$InstalledDir\options.json") { $o = Read-Json "$InstalledDir\options.json"; if ($o.flowlauncher) { $names += $o.flowlauncher.PSObject.Properties.Name } }
        foreach ($n in $names | Select-Object -Unique) { Copy-Prop $b $s $n }
        Write-Json $FlowSettings $s
    }
    # its file search, where Settings switched that to Everything (tools\FileSearch.cs)
    $was = Get-HelperSetting 'everything_before'
    $file = "$env:APPDATA\FlowLauncher\Settings\Plugins\Flow.Launcher.Plugin.Explorer\Settings.json"
    if ($was -and (Test-Path $file)) {
        $s = Read-Json $file
        foreach ($n in 'IndexSearchEngine', 'PathEnumerationEngine') { Copy-Prop $was $s $n }
        Write-Json $file $s
    }
    Remove-Item "$env:APPDATA\FlowLauncher\Themes\Madomakase.xaml" -Force -ErrorAction SilentlyContinue
}
function Remove-FlowLauncher {
    Write-Step 'Removing Flow Launcher'
    if (Get-Command winget -ErrorAction SilentlyContinue) { & { $ErrorActionPreference = 'Continue'; winget uninstall --id Flow-Launcher.Flow-Launcher -e --silent --accept-source-agreements --disable-interactivity | Out-Host } }
    # winget wants the internet even for this: then Flow Launcher's own uninstaller
    $own = "$env:LOCALAPPDATA\FlowLauncher\Update.exe"
    if ((Find-App '^Flow Launcher') -and (Test-Path -LiteralPath $own)) { $p = Start-Process $own '--uninstall -s' -PassThru; if (-not $p.WaitForExit(120000)) { $p | Stop-Process -Force } }
    if (Find-App '^Flow Launcher') { Write-Note 'Flow Launcher could not be removed; it is also in Windows Settings > Apps' }
}
# our plugin in it goes in any case: it opens Settings, which goes, too
function Remove-LauncherPlugin {
    $id = 'c4b7e1f2-93d5-4a68-8e0b-5f1d7a2c6e39'                 # flowlauncher\plugin\plugin.json
    foreach ($d in 'Plugins', 'Settings\Plugins', 'Cache\Plugins') { Remove-Item "$env:APPDATA\FlowLauncher\$d\madomakase" -Recurse -Force -ErrorAction SilentlyContinue }
    if (-not (Test-Path $FlowSettings)) { return }
    try {
        $s = Read-Json $FlowSettings
        $list = if ($s.PSObject.Properties['PluginSettings'] -and $s.PluginSettings.PSObject.Properties['Plugins']) { $s.PluginSettings.Plugins }
        if ($list -and $list.PSObject.Properties[$id]) { $list.PSObject.Properties.Remove($id); Write-Json $FlowSettings $s }
    } catch { }
}
# It went: what its own uninstaller leaves behind. Its data only where it came with madomakase
function Remove-LauncherRest([bool]$Data) {
    if (Test-Path "$env:LOCALAPPDATA\FlowLauncher\Flow.Launcher.exe") { return }
    foreach ($k in 'Run', 'Explorer\StartupApproved\Run') { Remove-ItemProperty "HKCU:\Software\Microsoft\Windows\CurrentVersion\$k" -Name 'Flow.Launcher' -ErrorAction SilentlyContinue }
    Remove-Item "$env:APPDATA\FlowLauncher\Themes\Madomakase.xaml" -Force -ErrorAction SilentlyContinue
    if ($Data) { Remove-Item "$env:APPDATA\FlowLauncher", "$env:LOCALAPPDATA\FlowLauncher" -Recurse -Force -ErrorAction SilentlyContinue }
}

# ---- your own configuration, in the places that are free again now
function Restore-GlazeConfig {
    $f = (Find-Before 'config.yaml').File
    if ($f) { New-Item -ItemType Directory -Force -Path (Split-Path $GlazeFile) | Out-Null; Copy-Item -LiteralPath $f $GlazeFile -Force; Write-Ok 'your GlazeWM configuration from before is back' }
    $link = "$HelperDir\before\$GlazeLink"
    if ((Test-Path -LiteralPath $link) -and (Find-App '^GlazeWM\b')) { Copy-Item -LiteralPath $link ([Environment]::GetFolderPath('Startup')) -Force }
}
function Restore-Configs {
    if (-not (Test-JustBar)) { Restore-GlazeConfig }           # with only the bar it was never touched, or is back already
    $y = (Find-Before 'yasb').File
    if ($y) {
        New-Item -ItemType Directory -Force -Path $BarDir | Out-Null
        if (Test-Path -LiteralPath $y -PathType Container) { Get-ChildItem -LiteralPath $y -Force | Copy-Item -Destination $BarDir -Recurse -Force } else { Copy-Item -LiteralPath $y "$BarDir\config.yaml" -Force }
        Write-Ok 'your YASB configuration from before is back'
    }
}

# ---- what madomakase loaded
# The themes' pictures in Pictures\Wallpapers, by their names; yours stay, and so does one that is on the desktop
function Remove-ThemePictures {
    $themes = "$ThemeDir\themes.json"
    $all = Join-Path ([Environment]::GetFolderPath('MyPictures')) 'Wallpapers'
    if (-not (Test-Path $themes) -or -not (Test-Path $all)) { return }
    Add-LookHelpers
    $used = @([MadoLook]::Pictures())
    $was = Get-WindowsState
    if ($was.PSObject.Properties['look'] -and $was.look) { $used += @($was.look.pictures | ForEach-Object { $_.file }) }
    $gone = 0
    foreach ($t in (Read-Json $themes).themes.PSObject.Properties) {
        $title = [string]$t.Value.title
        if (-not $title -or $title -match '[\\/:*?"<>|]' -or $title -match '^\.+$') { continue }
        $dir = Join-Path $all $title
        foreach ($url in @($t.Value.backgrounds | Where-Object { $_ })) {
            $leaf = (([uri]::UnescapeDataString(($url -split '/')[-1])).Replace('\', '/') -split '/')[-1]
            foreach ($c in [IO.Path]::GetInvalidFileNameChars()) { $leaf = $leaf.Replace([string]$c, '_') }
            if (-not $leaf -or $leaf -match '^\.+$') { continue }
            foreach ($n in @($leaf) + $(if ($leaf -match '\.webp$') { [IO.Path]::ChangeExtension($leaf, '.jpg') })) {
                $f = Join-Path $dir $n
                if ((Test-Path -LiteralPath $f -PathType Leaf) -and $f -notin $used) { Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue; $gone++ }
            }
        }
        Remove-EmptyFolder $dir
    }
    Remove-EmptyFolder $all
    if ($gone) { Write-Ok "$gone wallpapers of the themes" }
}
function Remove-EmptyFolder([string]$Dir) { if ((Test-Path -LiteralPath $Dir -PathType Container) -and -not (Get-ChildItem -LiteralPath $Dir -Force | Select-Object -First 1)) { Remove-Item -LiteralPath $Dir -Force -ErrorAction SilentlyContinue } }

# Fonts from Settings > Themes (Fonts.cs) and that of the bar (JustBar.ps1): they are registered under the name of their file, unlike those that Windows installs
function Remove-LoadedFonts {
    $key = 'HKCU:\Software\Microsoft\Windows NT\CurrentVersion\Fonts'
    $dir = "$env:LOCALAPPDATA\Microsoft\Windows\Fonts"
    $k = Get-Item $key -ErrorAction SilentlyContinue
    if (-not $k) { return }
    $gone = 0
    foreach ($n in $k.GetValueNames()) {
        $f = [string]$k.GetValue($n)
        if ($n -cnotmatch '^\w+NerdFont(Propo)?-(Regular|Bold|Italic|BoldItalic) \(TrueType\)$' -or $f -ne "$dir\$($n -replace ' \(TrueType\)$').ttf") { continue }
        [void][MadoNative]::RemoveFontResource($f)
        Remove-ItemProperty $key -Name $n -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $f -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath $f) { Write-Note "$(Split-Path $f -Leaf) is in use: it can be deleted after the next sign-in, in $dir" }
        $gone++
    }
    if ($gone) { Write-Ok "$gone font files that madomakase had loaded" }
}

# Leftovers in the temporary folder; $Except: the folder this runs from
function Remove-Temporary([string]$Except) {
    Get-ChildItem $env:TEMP -Force -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -match '^(winget-bootstrap|madomakase-(ai|update|shortcuts\.html|winutil\.ps1|(setup-|back-|font-)?[0-9a-f]{32}(\.zip)?)|MadomakaseHelper\.(log|cursor-hidden))$' -and -not ($Except -and "$Except\".StartsWith("$($_.FullName)\", 'OrdinalIgnoreCase')) } |
        Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
}
