# Rollback.ps1 - goes back to the version from before an update (Settings > Madomakase Updates > Go back).
#
# Each update keeps the version it replaces (Save-Version): its programs, themes, widgets and configuration as they were, in
# ~\.madomakase-backup\versions, the last three. Going back puts exactly those files in place again, without the internet
# and without admin rights; the version that is left is kept in the same way, so it is one step forward again, too.
# GlazeWM, YASB and the other programs stay as they are, and so does what is known about Windows from before the installation.
#
#   Rollback.ps1 -To <folder in versions>
#
# install.ps1 reads this file for Save-Version; -To is for Settings. Windows PowerShell 5.1.
param([string]$To)

# not part of a version: what Windows was like before the first installation, what belongs to today, what is private
$NotKept = 'voice.txt', 'windows-before.json', 'before', 'wallpaper-before.*', 'signin-before.*', 'shell-profile.json', 'ai-answer.json', 'ai-seen.json', 'ai-question.txt', 'ai-history', 'ai-history.json', 'ai-picture.*', 'calendar.json', 'calendar-ask.json', 'calendar-said.json', 'calendar-find.json', 'calendar-found.json', 'calendar-backup.json', 'contacts.json', 'contacts-ask.json', 'contacts-said.json', 'contacts-open.txt', 'calendar-draft.txt', 'messages.json', 'messages-book.json', 'messages-ask.json', 'remote-book.json', 'reminders.json', 'reminders-ask.json', 'reminders-draft.txt', 'timers.json', 'phones.json', 'timers-ask.json', 'tasks-sync.json', 'tasks-sync-ai.json', 'tasks-sync-work-*.json', 'team.json', 'team-looked.txt', 'calendar-veiled.json', 'others.json', 'task-answers', 'own-notices.json', 'alacritty-size.json', 'update.json', 'shells.json', '*.log', '*.old*.exe', 'madomakase-start.exe'

function Copy-Part([string]$From, [string]$Into, [string[]]$Except = @()) {
    if (-not (Test-Path -LiteralPath $From)) { return }
    New-Item -ItemType Directory -Force -Path $Into | Out-Null
    foreach ($i in Get-ChildItem -LiteralPath $From -Force) {
        $n = $i.Name
        if ($Except | Where-Object { $n -like $_ }) { continue }
        Copy-Item -LiteralPath $i.FullName $Into -Recurse -Force
    }
}

# Returns the folder's name, or nothing where there is no version to keep
function Save-Version {
    if (-not (Test-Path "$HelperDir\$HelperName.exe") -or -not (Test-Path "$HelperDir\VERSION")) { return }
    $version = (Read-Text "$HelperDir\VERSION").Trim()
    if ($version -notmatch '^[\w.-]{1,40}$') { return }
    $all = "$($Edition.BackupDir)\versions"
    $name = "$version-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
    $dir = "$all\$name"
    Copy-Part $HelperDir "$dir\helper" ($NotKept + @('previews', 'localsend'))
    Copy-Part $ThemeDir "$dir\theme"
    Copy-Part $BarDir "$dir\bar" @('*.log')
    foreach ($f in $Edition.Files) { if (Test-Path $f) { New-Item -ItemType Directory -Force "$dir\config" | Out-Null; Copy-Item -LiteralPath $f "$dir\config" } }
    # last: a folder without it was not finished
    Write-Json "$dir\version.json" ([pscustomobject]@{ version = $version; saved = [DateTime]::UtcNow.ToString('o'); just_bar = Test-JustBar })
    Get-ChildItem $all -Directory | Where-Object { $_.Name -match '-\d{8}-\d{6}$' } | Sort-Object { $_.Name.Substring($_.Name.Length - 15) } -Descending | Select-Object -Skip 3 | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    $name
}

function Restore-Version([string]$Name) {
    if ($Name -notmatch '^[\w.-]+$') { throw 'that is not the name of a version.' }
    $dir = "$($Edition.BackupDir)\versions\$Name"
    $just = Test-JustBar
    foreach ($f in @('version.json', 'helper\MadomakaseHelper.exe') + $(if (-not $just) { 'theme\Set-MadomakaseTheme.ps1' })) { if (-not (Test-Path "$dir\$f")) { throw "$dir is not complete." } }
    $that = Read-Json "$dir\version.json"
    $version = [string]$that.version
    # programs were installed or removed between the two: that is for the setup
    if ($just -ne [bool]($that.PSObject.Properties['just_bar'] -and $that.just_bar)) { throw "$version was $(if ($just) { 'all of madomakase, and now only its bar is' } else { 'only the bar, and now all of madomakase is' }) here. The setup changes between the two." }
    if ($just) { Use-JustBar }
    Write-Step "Going back to $($Edition.Name) $version"
    # kept aside first: Save-Version keeps three, and this could be the oldest one
    $from = Join-Path $env:TEMP ('madomakase-' + [guid]::NewGuid().ToString('N'))
    Copy-Item -LiteralPath $dir $from -Recurse
    try {
        Stop-Desktop
        $now = Save-Version
        if ($now) { Write-Ok "the version of now is kept: $now" }
        if (Get-Command Start-Attempt -ErrorAction SilentlyContinue) { Start-Attempt $version $true $true }      # cut off from here on: Repair.ps1
        # the programs and their parts; what each user of them has in other files is written over below
        Get-ChildItem $HelperDir -File -Force | Where-Object { $_.Extension -in '.cs', '.ps1', '.exe', '.config', '.txt', '.md', '.qml' -and $_.Name -ne 'madomakase-start.exe' } | Remove-Item -Force
        foreach ($d in 'setup', 'installed', 'bin') { Remove-Item "$HelperDir\$d" -Recurse -Force -ErrorAction SilentlyContinue }
        Copy-Part "$from\helper" $HelperDir $NotKept          # those up to 0.9.3 have the address book of the Remote widget in them
        Copy-Part "$from\theme" $ThemeDir
        Remove-Item "$BarDir\widgets\Mado*" -Recurse -Force -ErrorAction SilentlyContinue
        Copy-Part "$from\bar" $BarDir
        foreach ($f in $Edition.Files) { $kept = "$from\config\$(Split-Path $f -Leaf)"; if (Test-Path $kept) { Copy-Item -LiteralPath $kept $f -Force } }
        $key = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$($Edition.Name)"
        if (Test-Path $key) { Set-ItemProperty $key -Name DisplayVersion -Value $version -Type String }
        if (Get-Command Complete-Attempt -ErrorAction SilentlyContinue) { Complete-Attempt }
    } finally { Remove-Item -LiteralPath $from -Recurse -Force -ErrorAction SilentlyContinue }
    Write-Step 'Starting the desktop'
    Start-Process "$HelperDir\MadomakaseHelper.exe" '--start'
    Write-Host "`nDone: $($Edition.Name) $version" -ForegroundColor Green
}

if ($To) {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    try {
        if ($PSVersionTable.PSVersion.Major -lt 6) { $env:PSModulePath = ($env:PSModulePath -split ';' | Where-Object { $_ -notmatch '\\PowerShell\\|Microsoft\.PowerShell_' }) -join ';' }
        foreach ($f in 'Common.ps1', 'Edition.ps1', 'Repair.ps1') { if (-not (Test-Path "$PSScriptRoot\$f")) { continue }; . ([scriptblock]::Create([IO.File]::ReadAllText("$PSScriptRoot\$f"))) }
        Set-Location $HOME                                     # this folder is replaced
        Restore-Version $To
        Start-Sleep -Seconds 2
    } catch {
        Write-Host "`nThat did not work: $($_.Exception.Message)" -ForegroundColor Red
        if (-not (Get-Mine glazewm) -and (Test-Path "$HelperDir\MadomakaseHelper.exe")) { Start-Process "$HelperDir\MadomakaseHelper.exe" '--start' }
        Read-Host 'Press Enter to close' | Out-Null
        exit 1
    }
}
