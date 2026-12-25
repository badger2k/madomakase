# Packages.ps1 - where the setup gets the programs from, so that it does not depend on one address on the internet.
#   1. the offline setup has them with it: the folder "offline" next to install.ps1 (tools\Build-Offline.ps1). Nothing is fetched
#   2. winget, as always (YASB: its own releases on GitHub)
#   3. that did not work: the address in packages.json, with the version madomakase was tested with
#   4. that is gone, too: the offline setup of madomakase's newest release, fetched once for all that is missing
# A file is only used if its checksum is the one in the list; the step with admin rights checks it once more. The list of the
# offline setup is part of that program, whose own checksum GitHub has.
# The files are for Windows on x64. With ARM only 2 is there.
$ProjectApi = 'https://api.github.com/repositories/1492704375/'       # by its number, as tools\Updates.cs: a new name changes nothing
$OfflineSetup = 'madomakase-setup-offline.exe'
$PictureDir = "$env:LOCALAPPDATA\madomakase-pictures"                 # the wallpapers of all themes (Set-MadomakaseTheme.ps1 looks there first)

function Open-Packages([string]$Root, [hashtable]$o) {
    $script:NoWinget = $false
    $script:PackageRoot = $Root
    $script:Fetched = $null                                            # the unpacked offline setup of the release, or '' if that did not work
    $script:Offline = $null
    if (-not (Test-Path -LiteralPath "$Root\offline\packages.json")) { return }
    if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { Write-Note 'The programs that came with this setup are for x64, not for ARM: they are fetched from the internet.'; return }
    if ($o.latest) { return }                                          # the newest versions: those are not in there
    $script:Offline = "$Root\offline"
    Write-Ok 'the programs came with this setup: nothing is fetched from the internet'
}

# a program from a folder with a list, checked: what it is, and path. Nothing: not there, or damaged
function Find-Package([string]$Id, [string]$Dir) {
    if (-not $Dir) { return }
    $p = @((Read-Json "$Dir\packages.json").packages | Where-Object { $_.id -eq $Id })
    if ($p.Count -ne 1) { return }
    $p = $p[0]
    if ($p.file -notmatch '^\w[\w.-]*$') { throw "not a file name: $($p.file)" }
    $f = Join-Path $Dir $p.file
    if (-not (Test-Path -LiteralPath $f)) { return }
    if ((Get-Sha256 $f) -ne $p.sha256) { Write-Note "The file for $($p.name) is damaged and was not used."; return }
    $r = @{ id = $p.id; name = $p.name; version = $p.version; how = $p.how; sha256 = $p.sha256; path = $f }
    if ($p.PSObject.Properties['needs']) { $r.needs = $p.needs }
    $r
}

# 3 and 4
function Get-Package([string]$Id, [string]$To) {
    if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { return }
    $p = Find-Package $Id $script:Offline
    if ($p) { return $p }
    $list = @((Read-Json "$script:PackageRoot\setup\packages.json").packages | Where-Object { $_.id -eq $Id })
    if ($list) {
        $dir = Join-Path $To 'packages'
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        Copy-Item -LiteralPath "$script:PackageRoot\setup\packages.json" $dir -Force
        Write-Ok "fetching $($list[0].name) $($list[0].version) from its own address ..."
        try { Invoke-WebRequest $list[0].url -OutFile (Join-Path $dir $list[0].file) -UseBasicParsing; $p = Find-Package $Id $dir } catch { Write-Ok "that did not work: $($_.Exception.Message)" }
        if ($p) { return $p }
    }
    if ($null -eq $script:Fetched) {
        $script:Fetched = ''
        try { $script:Fetched = Get-OfflineSetup $To } catch { Write-Ok "madomakase's own copy could not be used: $($_.Exception.Message)" }
    }
    Find-Package $Id $script:Fetched
}

# fetches and unpacks it: the folder with its list
function Get-OfflineSetup([string]$To) {
    $releases = @(Invoke-RestMethod "${ProjectApi}releases?per_page=20" -UseBasicParsing | ForEach-Object { $_ })     # 5.1 gives the list as one thing
    $a = $releases | Where-Object { -not $_.draft } | ForEach-Object { $_.assets } | Where-Object { $_.name -eq $OfflineSetup } | Select-Object -First 1
    if (-not $a) { throw 'there is none yet.' }
    if ($a.browser_download_url -notmatch '^https://github\.com/' -or $a.digest -notmatch '^sha256:([0-9a-f]{64})$') { throw 'GitHub has no checksum for it.' }
    $hash = $Matches[1]
    Write-Ok "fetching madomakase's own copy of the programs ($([int]($a.size / 1MB)) MB, this takes a while) ..."
    $exe = Join-Path $To $OfflineSetup
    Invoke-WebRequest $a.browser_download_url -OutFile $exe -UseBasicParsing
    if ((Get-Sha256 $exe) -ne $hash) { throw 'its checksum is wrong.' }
    $dir = Join-Path $To 'release'
    $p = Start-Process $exe "--extract `"$dir`"" -PassThru -WindowStyle Hidden
    $p.WaitForExit()
    if (-not (Test-Path -LiteralPath "$dir\offline\packages.json")) { throw 'it could not be unpacked.' }
    Remove-Item -LiteralPath $exe -Force
    "$dir\offline"
}

# what is missing for the step with admin rights, with the files for it. GlazeWM needs the Visual C++ runtime, which winget brings along
function Add-PackageFiles([object[]]$List, [scriptblock]$Find) {
    foreach ($a in $List) {
        $p = & $Find $a.id
        if (-not $p) { $a; continue }
        if ($a.id -eq 'glzr-io.glazewm' -and -not (Test-CppRuntime)) { $r = & $Find 'Microsoft.VCRedist.2015+.x64'; if ($r) { $r } }
        $p
    }
}
function Test-CppRuntime { try { (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\X64' -ErrorAction Stop).Installed -eq 1 } catch { $false } }

# a program for this user alone, without admin rights
function Install-ForUser([string]$Id, [string]$Name, [string]$Version, [string]$To) {
    $p = Find-Package $Id $script:Offline
    if (-not $p -and -not $script:NoWinget) {
        try { Install-WingetPackage $Id $Name $Version; return } catch { Write-Ok $_.Exception.Message }
    }
    if (-not $p) { $p = Get-Package $Id $To }
    if (-not $p) { throw "$Name could not be installed. Is there an internet connection? The offline setup needs none." }
    Write-Ok "installing $Name $($p.version) ..."
    if ($p.how -eq 'msix') {
        $with = @{}
        if ($p.needs) { $n = Get-Package $p.needs $To; if ($n) { $with.DependencyPath = $n.path } }
        Add-AppxPackage -Path $p.path @with
    } elseif ($p.how -eq 'silent') {
        $x = Start-Process $p.path '--silent' -PassThru                # not -Wait: that waits for what the program starts as well
        [void]$x.Handle
        if (-not $x.WaitForExit(600000)) { throw "the installer of $Name does not come to its end." }
        if ($x.ExitCode -ne 0) { throw "$Name could not be installed (exit code $($x.ExitCode))." }
    } else { throw "$Name needs admin rights." }
}

# the wallpapers of all themes, from the offline setup
function Install-Pictures {
    if (-not $script:Offline -or -not (Test-Path -LiteralPath "$script:Offline\pictures")) { return }
    New-Item -ItemType Directory -Force -Path $PictureDir | Out-Null
    $list = @((Read-Json "$script:Offline\packages.json").pictures)
    $bad = 0
    foreach ($p in $list) {
        if ($p.file -notmatch '^[0-9a-f]{32}$') { continue }
        $f = "$script:Offline\pictures\$($p.file)"
        if ((Test-Path -LiteralPath $f) -and (Get-Sha256 $f) -eq $p.sha256) { Copy-Item -LiteralPath $f $PictureDir -Force } else { $bad++ }
    }
    # those of themes that are not there any more
    Get-ChildItem -LiteralPath $PictureDir -File | Where-Object { $_.Name -notin $list.file } | Remove-Item -Force
    if ($bad) { Write-Note "$bad wallpapers that came with the setup are damaged; they are fetched when their theme is chosen." }
    Write-Ok "the wallpapers of all themes are on this PC now ($($list.Count - $bad))"
}
