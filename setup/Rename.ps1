# Rename.ps1 - madomakase was called "winomarchy" until the first 0.8.5. An update moves what an installation from then has over to the
# new names: settings, themes, the bar, shortcuts, backups and what users made themselves. Nothing gets lost: what is not
# known stays or moves along, and the version from before is kept as it was in the backup folder (versions).
#
# Cut off in the middle, it goes on where it was: every step looks at what is still under the old name, and the old helper,
# by which an old installation is recognised, goes last. Used by install.ps1 and uninstall.ps1. This is the one file that
# has to know the old names; the few other places say "old name" next to them. Windows PowerShell 5.1.
$OldPlaces = @{
    Name = 'winomarchy'; Helper = "$env:LOCALAPPDATA\OmarchyHelper"; Theme = "$env:LOCALAPPDATA\OmarchyTheme"; Backup = Join-Path $HOME '.winomarchy-backup'
}

function Test-OldDesktop { (Test-Path "$($OldPlaces.Helper)\OmarchyHelper.exe") -and -not (Test-Path "$env:LOCALAPPDATA\MadomakaseHelper\MadomakaseHelper.exe") }

# Until it is moved the old installation is read, and stopped, where it is
function Use-OldPlaces {
    $script:NewPlaces = @{ HelperDir = $HelperDir; ThemeDir = $ThemeDir; Backup = $Edition.BackupDir }
    Set-Places $OldPlaces.Helper $OldPlaces.Theme $OldPlaces.Backup 'OmarchyHelper' 'OmarchyTheme' 'winomarchy.json' 'Wino'
}
function Use-NewPlaces { Set-Places $script:NewPlaces.HelperDir $script:NewPlaces.ThemeDir $script:NewPlaces.Backup 'MadomakaseHelper' 'MadomakaseTheme' 'madomakase.json' 'Mado' }
function Set-Places([string]$Helper, [string]$Theme, [string]$Backup, [string]$HelperIs, [string]$ThemeIs, [string]$Bar, [string]$Widgets) {
    $script:HelperDir = $Helper; $script:ThemeDir = $Theme; $script:Edition.BackupDir = $Backup
    $script:HelperName = $HelperIs; $script:ThemeName = $ThemeIs; $script:BarFile = "$BarDir\$Bar"; $script:WidgetName = $Widgets
    $script:InstalledDir = "$Helper\installed"; $script:BeforeFile = "$Helper\windows-before.json"; $script:KeptPicture = "$Helper\wallpaper-before"
}

# The old names in a text that is the user's too (configuration, widgets). Only names that were ours: not "Omarchy" itself, not
# a folder or an address of the user's that happens to have the name, such as a clone of the repository.
function Convert-OldText([string]$Text) {
    $Text = $Text -creplace '(?<![\w-])winomarchy-(?=(own|start\.exe)\b)', 'madomakase-'
    $Text = $Text -creplace '(?<=\.)winomarchy-(?=backup\b)', 'madomakase-'
    $Text = $Text -creplace '\bwinomarchy(?=\.(json|qml)\b)', 'madomakase'
    $Text = $Text -creplace '(?<![\w\\/.-])winomarchy(?![\w\\/]|-(sandboxes|own)\b)', 'madomakase'
    $Text = $Text -creplace '(?<![\w\\/.-])Winomarchy(?![\w\\/])', 'Madomakase'
    $Text = $Text -creplace 'Omarchy(?=(Helper|Settings|Themes?)\b)', 'Madomakase'
    $Text = $Text -creplace '(?<=#\s?)omarchy:', 'madomakase:'
    $Text -creplace '(?:\b|(?<=\\[nrt]))Wino(?=[A-Z])', 'Mado'
}

function Convert-OldFile([string]$Path, [scriptblock]$How = { param($t) Convert-OldText $t }) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf) -or (Get-Item -LiteralPath $Path).Length -gt 4MB) { return }
    $bytes = [IO.File]::ReadAllBytes($Path)
    $mark = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
    $text = $Utf8NoBom.GetString($bytes, $(if ($mark) { 3 } else { 0 }), $bytes.Length - $(if ($mark) { 3 } else { 0 }))
    if ($text.IndexOf([char]0xFFFD) -ge 0) { return }           # not UTF-8: better left alone
    $new = [string](& $How $text)
    if ($new -cne $text) { Write-Safely $Path ((New-Object Text.UTF8Encoding $mark).GetPreamble() + $Utf8NoBom.GetBytes($new)) }
}

# What is in a folder goes into another one, which may be there already. $Except stays where it is; so does what is there twice.
function Move-Content([string]$From, [string]$To, [string[]]$Except = @()) {
    if (-not (Test-Path -LiteralPath $From)) { return }
    New-Item -ItemType Directory -Force -Path $To | Out-Null
    foreach ($i in Get-ChildItem -LiteralPath $From -Force) {
        $n = $i.Name
        if ($Except | Where-Object { $n -like $_ }) { continue }
        $there = Join-Path $To $n
        if (-not (Test-Path -LiteralPath $there)) { Move-Item -LiteralPath $i.FullName $there -Force }
        elseif ($i.PSIsContainer -and (Test-Path -LiteralPath $there -PathType Container)) { Move-Content $i.FullName $there }
    }
    if (-not (Get-ChildItem -LiteralPath $From -Force)) { Remove-Item -LiteralPath $From -Force }
}

# folders of widgets: Wino<Name>\Wino<Name>.qml -> Mado<Name>\Mado<Name>.qml, with your changes in them
function Move-Widgets([string]$Dir) {
    foreach ($w in Get-ChildItem $Dir -Directory -ErrorAction SilentlyContinue | Where-Object Name -clike 'Wino*') {
        $new = 'Mado' + $w.Name.Substring(4)
        Move-Content $w.FullName "$Dir\$new"
        if ((Test-Path "$Dir\$new\$($w.Name).qml") -and -not (Test-Path "$Dir\$new\$new.qml")) { Move-Item "$Dir\$new\$($w.Name).qml" "$Dir\$new\$new.qml" }
    }
    # also those you made yourself: they use MadoIcon
    Convert-OldFolder $Dir
}
function Convert-OldFolder([string]$Dir) {
    foreach ($i in Get-ChildItem -LiteralPath $Dir -Force -ErrorAction SilentlyContinue) {
        if ($i.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
        if ($i.PSIsContainer) { if ($i.Name -notin '.git', 'node_modules') { Convert-OldFolder $i.FullName } }
        elseif ($i.Name -eq 'qmldir' -or $i.Extension -in '.qml', '.js', '.json', '.ps1', '.psm1', '.cmd', '.bat', '.py', '.css', '.yaml', '.toml', '.md', '.txt') { Convert-OldFile $i.FullName }
    }
}

# a folder of the user's. In use (a terminal is open in it): copied, and the old one stays
function Move-Own([string]$From, [string]$To) {
    if ((Test-Path -LiteralPath $From) -and -not (Test-Path -LiteralPath $To)) {
        try { [IO.Directory]::Move($From, $To) }
        catch {
            Copy-Item -LiteralPath $From $To -Recurse -Force
            Write-Note "$From is in use, so it was copied: from now on $To counts, and the old folder can be deleted"
        }
    }
    Convert-OldFolder $To
}

# The desktop is stopped, and there is an unfinished.json for the case that this is cut off (Repair.ps1).
function Move-OldDesktop {
    $new = $script:NewPlaces
    Write-Step 'winomarchy is called madomakase now: moving your settings to the new name'
    Move-Content $OldPlaces.Backup $new.Backup @('installer', 'installer.new', 'unfinished.json')
    foreach ($n in 'installer', 'installer.new', 'unfinished.json') { Remove-Item -LiteralPath "$($OldPlaces.Backup)\$n" -Recurse -Force -ErrorAction SilentlyContinue }
    if ((Test-Path $OldPlaces.Backup) -and -not (Get-ChildItem $OldPlaces.Backup -Force)) { Remove-Item $OldPlaces.Backup -Force }

    # not the programs and their parts: they are made anew
    $programs = '*.cs', '*.exe', '*.exe.config', '*.ps1', '*.tpl', 'setup', 'lang-de.txt', 'own-guide.md'
    Move-Content $OldPlaces.Theme $new.ThemeDir $programs
    Move-Content $OldPlaces.Helper $new.HelperDir $programs
    Convert-OldFile "$($new.HelperDir)\settings.json"
    # what the installer wrote last, to tell your changes from ours: under the new names it fits your files again
    $installed = "$($new.HelperDir)\installed"
    Convert-OldFile "$installed\glazewm.yaml"
    Move-Widgets "$installed\widgets"
    Convert-OldFile "$installed\options.json" { param($t) $t -creplace '("Theme":\s*)"Omarchy"', '$1"Madomakase"' }

    if ((Test-Path "$BarDir\winomarchy.json") -and -not (Test-Path "$BarDir\madomakase.json")) { Move-Item "$BarDir\winomarchy.json" "$BarDir\madomakase.json" }
    Move-Widgets "$BarDir\widgets"
    Remove-Item "$BarDir\layouts\winomarchy.qml", "$BarDir\themes\winomarchy.qml" -Force -ErrorAction SilentlyContinue      # written anew
    foreach ($f in $Edition.Files) { Convert-OldFile $f }

    Move-Own (Join-Path $HOME 'winomarchy-own') (Join-Path $HOME 'madomakase-own')
    Move-Own "$env:LOCALAPPDATA\winomarchy-own" "$env:LOCALAPPDATA\madomakase-own"

    # other programs; the colours for them (Windows Terminal, Flow Launcher, Firefox) are Set-MadomakaseTheme.ps1's
    Convert-OldFile $script:WtSettings { param($t) $t.Replace('User.winomarchy.cut', 'User.madomakase.cut') }
    Convert-OldFile "$env:APPDATA\alacritty\alacritty.toml" { param($t) $t.Replace('\\OmarchyTheme\\alacritty.toml', '\\MadomakaseTheme\\alacritty.toml').Replace('\\OmarchyHelper\\alacritty.toml', '\\MadomakaseHelper\\alacritty.toml') }
    Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce' -Name $OldPlaces.Name -ErrorAction SilentlyContinue
    Remove-Item "HKCU:\Software\$($OldPlaces.Name)-session" -Recurse -ErrorAction SilentlyContinue

    # last: from here on there is no old installation any more
    foreach ($d in $OldPlaces.Theme, $OldPlaces.Helper) {
        Get-ChildItem -LiteralPath $d -Force -ErrorAction SilentlyContinue | Where-Object { $n = $_.Name; $n -ne 'OmarchyHelper.exe' -and ($programs | Where-Object { $n -like $_ }) } | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    }
    Remove-Item "$($OldPlaces.Helper)\OmarchyHelper.exe" -Force
    foreach ($d in $OldPlaces.Theme, $OldPlaces.Helper) {
        if (-not (Test-Path -LiteralPath $d)) { continue }
        if (Get-ChildItem -LiteralPath $d -Force) { Write-Note "$d is not empty and stays" } else { Remove-Item -LiteralPath $d -Force }
    }
    Remove-Item "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$($OldPlaces.Name)" -Recurse -ErrorAction SilentlyContinue
    Write-Ok 'settings, bar, shortcuts, themes, backups and your own widgets'
}
