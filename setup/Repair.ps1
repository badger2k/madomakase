# Repair.ps1 - an installation or update that was cut off (no power, a crash, the window closed) can be done again.
#
# Before the installer changes anything it keeps a copy of itself in ~\.madomakase-backup\installer (each file with its
# checksum) and leaves unfinished.json next to it; at the end that file goes. Is it still there at the next sign-in, Windows
# starts this script (RunOnce), which asks and then installs again from the copy: also without the internet, and when nothing of
# the desktop starts any more. Settings > Madomakase Updates > Install again and Settings > Health look at the same file.
#
#   Repair.ps1 -RepairMode signin | ask | now
#
# install.ps1 and Rollback.ps1 read this file for the functions. Windows PowerShell 5.1.
param([string]$RepairMode)

$RunOnceKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce'
function Get-KeptInstaller { "$($Edition.BackupDir)\installer" }
function Get-AttemptFile { "$($Edition.BackupDir)\unfinished.json" }

# on the disk before it goes on: what Windows still has in memory is gone without power
function Write-Safely([string]$Path, [byte[]]$Bytes) {
    New-Item -ItemType Directory -Force -Path (Split-Path $Path -Parent) | Out-Null
    $f = New-Object IO.FileStream($Path, [IO.FileMode]::Create, [IO.FileAccess]::Write)
    try { $f.Write($Bytes, 0, $Bytes.Length); $f.Flush($true) } finally { $f.Dispose() }
}

# whole, and as it was kept
function Test-KeptInstaller([string]$Dir) {
    try {
        $lines = @([IO.File]::ReadAllLines("$Dir\files.txt") | Where-Object { $_ })
        if (-not ($lines -match '  install\.ps1$')) { return $false }
        foreach ($l in $lines) {
            $hash, $name = $l -split '  ', 2
            if ($name -match '\.\.' -or (Get-Sha256 "$Dir\$name") -ne $hash) { return $false }
        }
        $true
    } catch { $false }
}

function Save-Installer([string]$Root) {
    $kept = Get-KeptInstaller
    $Root = [IO.Path]::GetFullPath($Root).TrimEnd('\')
    if ($Root -eq [IO.Path]::GetFullPath($kept)) { return }                  # it runs from there
    $new = "$kept.new"
    if (Test-Path -LiteralPath $new) { Remove-Item -LiteralPath $new -Recurse -Force }
    $list = foreach ($part in 'config', 'firefox', 'flowlauncher', 'setup', 'terminal', 'themes', 'tools', 'yasb', 'install.ps1', 'uninstall.ps1', 'VERSION', 'LICENSE') {
        if (-not (Test-Path -LiteralPath "$Root\$part")) { continue }
        foreach ($f in Get-ChildItem -LiteralPath "$Root\$part" -Recurse -File -Force) {
            $name = $f.FullName.Substring($Root.Length + 1)
            Write-Safely "$new\$name" ([IO.File]::ReadAllBytes($f.FullName))
            "$(Get-Sha256 "$new\$name")  $name"
        }
    }
    Write-Safely "$new\files.txt" $Utf8NoBom.GetBytes(($list -join "`r`n"))
    if (Test-Path -LiteralPath $kept) { Remove-Item -LiteralPath $kept -Recurse -Force }
    Move-Item -LiteralPath $new $kept
}

# What was not finished: version, again (it was installed before), saved (Save-Version has the one from before), renaming (Rename.ps1), just_bar (what was chosen), fresh (the parts of the full version came just now). Nothing: all is well.
function Read-Attempt {
    $f = Get-AttemptFile
    if (-not (Test-Path -LiteralPath $f)) { return }
    try { $a = Read-Json $f } catch { $a = $null }
    if ($a) { $a } else { New-Object PSObject }
}

function Start-Attempt([string]$Version, [bool]$Again, [bool]$Saved = $false, [bool]$Renaming = $false) {
    $a = [pscustomobject]@{ version = $Version; again = $Again; saved = $Saved; renaming = $Renaming; just_bar = [bool]$(if ($null -ne $script:WantBar) { $script:WantBar } else { Test-JustBar }); fresh = [bool]$script:Fresh; started = [DateTime]::UtcNow.ToString('o') }
    Write-Safely (Get-AttemptFile) $Utf8NoBom.GetBytes(($a | ConvertTo-Json))
    $script = "$(Get-KeptInstaller)\setup\Repair.ps1"
    if (-not (Test-Path -LiteralPath $script)) { return }
    if (-not (Test-Path $RunOnceKey)) { New-Item $RunOnceKey -Force | Out-Null }
    Set-ItemProperty $RunOnceKey -Name $Edition.Name -Type String -Value "`"$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe`" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$script`" -RepairMode signin"
}

function Complete-Attempt {
    Remove-Item -LiteralPath (Get-AttemptFile) -Force -ErrorAction SilentlyContinue
    Remove-ItemProperty $RunOnceKey -Name $Edition.Name -ErrorAction SilentlyContinue
}

# without power a file that was being written is often empty or full of zeros
function Test-Damaged([string]$File) {
    if (-not (Test-Path -LiteralPath $File)) { return $false }
    $b = [IO.File]::ReadAllBytes($File)
    if ($b.Length -eq 0 -or [Array]::IndexOf($b, [byte]0) -ge 0) { return $true }
    if ($File -like '*.json') { try { if ($null -eq (Read-Json $File)) { return $true } } catch { return $true } }
    $false
}

# Damaged files of the desktop come from the newest version or backup that has them whole; else they go, and the installer
# writes them anew. The damaged one stays next to it (.broken).
function Repair-Files {
    $versions = @(Get-ChildItem "$($Edition.BackupDir)\versions" -Directory -ErrorAction SilentlyContinue | Where-Object { Test-Path "$($_.FullName)\version.json" } |
        Sort-Object { $_.Name.Substring([Math]::Max(0, $_.Name.Length - 15)) } -Descending | ForEach-Object FullName)
    $backups = @(Get-ChildItem $Edition.BackupDir -Directory -ErrorAction SilentlyContinue | Where-Object Name -match '^\d{8}-\d{6}$' | Sort-Object Name -Descending | ForEach-Object FullName)
    # base: what the installer wrote last, to tell the user's changes from ours. It has to be of the same version as the file
    $todo = @(@{ file = "$HelperDir\settings.json"; from = @($versions | ForEach-Object { "$_\helper\settings.json" }) + @($backups | ForEach-Object { "$_\$HelperName.settings.json" }) }
              @{ file = $BarFile; from = @($versions | ForEach-Object { "$_\bar\$(Split-Path $BarFile -Leaf)" }) + @($backups | ForEach-Object { "$_\yasb.$(Split-Path $BarFile -Leaf)" }) })
    foreach ($f in $Edition.Files) { $todo += @{ file = $f; from = @($versions | ForEach-Object { "$_\config\$(Split-Path $f -Leaf)" }); base = $(if (Test-JustBar) { 'installed\keys.yaml' } else { 'installed\glazewm.yaml' }) } }
    foreach ($w in Get-ChildItem "$BarDir\widgets" -Directory -Filter "$WidgetName*" -ErrorAction SilentlyContinue) {
        $n = "widgets\$($w.Name)\$($w.Name).qml"
        $todo += @{ file = "$BarDir\$n"; from = @($versions | ForEach-Object { "$_\bar\$n" }); base = "installed\$n" }
    }
    foreach ($t in $todo) {
        if (-not (Test-Damaged $t.file)) { continue }
        Move-Item -LiteralPath $t.file "$($t.file).broken" -Force
        if ($t.base) { Remove-Item -LiteralPath "$HelperDir\$($t.base)" -Force -ErrorAction SilentlyContinue }
        $good = $t.from | Where-Object { (Test-Path -LiteralPath $_) -and -not (Test-Damaged $_) } | Select-Object -First 1
        if (-not $good) { Write-Note "$($t.file) was damaged and is written anew"; continue }
        Copy-Item -LiteralPath $good $t.file
        if ($t.base -and $good -match '^(.*\\versions\\[^\\]+)\\') {
            $base = "$($Matches[1])\helper\$($t.base)"
            if (Test-Path -LiteralPath $base) { New-Item -ItemType Directory -Force (Split-Path "$HelperDir\$($t.base)" -Parent) | Out-Null; Copy-Item -LiteralPath $base "$HelperDir\$($t.base)" }
        }
        Write-Note "$($t.file) was damaged: the one from $((Get-Item -LiteralPath $good).LastWriteTime.ToString('g')) is back"
    }
    # flow-plugin (Install-FlowPlugin) is empty as it should be: gone, a plugin that was taken out would come back with each update
    Get-ChildItem $InstalledDir -Recurse -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'flow-plugin' -and (Test-Damaged $_.FullName) } | Remove-Item -Force
}

if ($RepairMode) {
    $ErrorActionPreference = 'Stop'
    $self = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -RepairMode"
    # Windows may wait for what it starts at the sign-in
    if ($RepairMode -eq 'signin') { Start-Process "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" "-WindowStyle Hidden $self ask"; exit }
    try {
        if ($PSVersionTable.PSVersion.Major -lt 6) { $env:PSModulePath = ($env:PSModulePath -split ';' | Where-Object { $_ -notmatch '\\PowerShell\\|Microsoft\.PowerShell_' }) -join ';' }
        foreach ($f in 'Common.ps1', 'Edition.ps1') { . ([scriptblock]::Create([IO.File]::ReadAllText("$PSScriptRoot\$f"))) }
        $root = Split-Path $PSScriptRoot -Parent
        if ($RepairMode -eq 'ask') {
            if (-not (Read-Attempt)) { exit }
            Set-SetupLanguage (Get-HelperSetting 'language') "$root\tools\lang-de.txt"
            Add-Type -AssemblyName System.Windows.Forms
            $front = New-Object Windows.Forms.Form -Property @{ TopMost = $true }
            $a = [Windows.Forms.MessageBox]::Show($front, (Tr 'The last installation or update was not finished. Do it again now?') + "`n`n" + (Tr 'Your settings are kept. Later: Settings > Madomakase Updates > Install again.'), $Edition.Name, 'YesNo', 'Warning')
            if ($a -eq 'Yes') { Start-Process "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" "$self now" }
            exit
        }
        $host.UI.RawUI.WindowTitle = "$($Edition.Name): install again"
        if (-not (Test-KeptInstaller $root)) { throw "the kept installer is damaged, too. Download it: https://github.com/badger2k/$($Edition.Name)/releases/latest" }
        Set-Location $HOME
        & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "$root\install.ps1" -Quiet
        if ($LASTEXITCODE -ne 0) { throw 'see above.' }
    } catch {
        Write-Host "`nThat did not work: $($_.Exception.Message)" -ForegroundColor Red
        Read-Host 'Press Enter to close' | Out-Null
        exit 1
    }
}
