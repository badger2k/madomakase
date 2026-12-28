# Build-Offline.ps1 - makes madomakase-setup-offline.exe: the setup program (-Bare, built by Build-Release.ps1) with everything
# attached that the setup otherwise fetches, so that an installation works when one of those addresses, or the internet, is gone.
#   the programs       setup\packages.json, with their checksums; YASB 3 as its newest build is today
#   the font           of "Just features and bar"
#   the task server    Radicale and its Python, see tools\Set-TaskServer.ps1
#   the wallpapers     of all themes in themes\themes.json
#   licences, source   of all of them; GlazeWM and Zebar are GPL-3.0, so their source code comes along
# What was fetched once stays in dist\packages, so that a release can still be built when an address is gone. Do not delete that folder.
param([Parameter(Mandatory)][string]$Bare, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.IO.Compression.FileSystem
$Root = Split-Path $PSScriptRoot -Parent
$cache = "$Root\dist\packages"
New-Item -ItemType Directory -Force -Path $cache | Out-Null
foreach ($f in 'Common.ps1', 'Steps.ps1') { . ([scriptblock]::Create([IO.File]::ReadAllText("$Root\setup\$f"))) }        # Get-YasbInstaller, Get-Sha256
$sha = [Security.Cryptography.SHA256]::Create()
function Get-Key([string]$Text) { [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text))).Replace('-', '').Substring(0, 32).ToLowerInvariant() }        # as Get-StoredPicture in Set-MadomakaseTheme.ps1

# Fetches all that is not there yet, twelve at a time. The name of a file in the cache comes from its address
function Get-All([string[]]$Urls) {
    $lines = foreach ($u in $Urls | Select-Object -Unique) {
        if ($u -notmatch '^https://[^\s"]+$') { throw "not an https address: $u" }
        if (-not (Test-Path -LiteralPath "$cache\$(Get-Key $u)")) { "url = `"$u`"", "output = `"$("$cache\$(Get-Key $u).part".Replace('\', '/'))`"" }
    }
    if ($lines) {
        Write-Host "fetching $($lines.Count / 2) files ..."
        [IO.File]::WriteAllLines("$cache\list.txt", [string[]]$lines)
        & "$env:SystemRoot\System32\curl.exe" --parallel --parallel-max 12 --fail --location --proto '=https' --proto-redir '=https' --retry 2 --silent --show-error --config "$cache\list.txt"
        $code = $LASTEXITCODE
        Remove-Item "$cache\list.txt"
        # a part that was cut off must not count as fetched
        if ($code) { Remove-Item "$cache\*.part"; throw "not everything could be fetched (curl: $code). What is gone for good needs another address, or its file from the last offline setup (--extract)." }
        Get-ChildItem "$cache\*.part" | ForEach-Object { Move-Item $_.FullName ($_.FullName -replace '\.part$', '') -Force }
    }
}
function Get-Cached([string]$Url) { "$cache\$(Get-Key $Url)" }

$packages = @((Read-Json "$Root\setup\packages.json").packages)
$font = (Read-Json "$Root\setup\packages.json").font
$themes = (Read-Json "$Root\themes\themes.json").themes
$pictures = @($themes.PSObject.Properties | ForEach-Object { $_.Value.backgrounds } | Where-Object { $_ } | Select-Object -Unique)
$licences = [ordered]@{ 'YASB.txt' = 'https://raw.githubusercontent.com/amnweb/yasb/main/LICENSE'; 'Zebar.txt' = 'https://raw.githubusercontent.com/glzr-io/zebar/v3.3.1/LICENSE.md' }
$licences['Meslo.txt'] = $font.licence
foreach ($p in $packages | Where-Object { $_.licence }) { $licences["$($p.id).txt"] = $p.licence }
foreach ($u in $pictures) { if ($u -match '^(https://raw\.githubusercontent\.com/([\w.-]+)/([\w.-]+)/[0-9a-f]{40})/') { $licences["pictures $($Matches[2]) $($Matches[3]).txt"] = "$($Matches[1])/LICENSE" } else { throw "a picture without a fixed commit: $u" } }
# the server for the lists of tasks: its files are in that script, with their checksums; TaskServer.cs looks for them here if an address is gone
$parts = @([regex]::Matches([IO.File]::ReadAllText("$Root\tools\Set-TaskServer.ps1"), '(?m)^([\w.-]+) \| ([0-9a-f]{64}) \| \d+ \| (https://\S+?)\r?$') | ForEach-Object { @{ file = $_.Groups[1].Value; sha256 = $_.Groups[2].Value; url = $_.Groups[3].Value } })
if (-not $parts) { throw 'Set-TaskServer.ps1 has no files' }
Get-All (@($packages.url) + @($font.files | ForEach-Object { $font.from + $_.file }) + @($parts.url) + @($packages.source | Where-Object { $_ }) + $pictures + @($licences.Values))

$files = New-Object 'Collections.Generic.List[object]'                       # name in the folder "offline", path
$list = @()
foreach ($p in $packages) {
    $f = Get-Cached $p.url
    if ((Get-Sha256 $f) -ne $p.sha256) { Remove-Item $f; throw "$($p.name): another file than the one in packages.json" }
    $name = $p.file; $hash = $p.sha256
    if ($p.part) {                                                           # only the one for x64; it is signed by itself
        $name = $p.part; $one = "$cache\$name"
        $zip = [IO.Compression.ZipFile]::OpenRead($f)
        try { [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry($p.part), $one, $true) } finally { $zip.Dispose() }
        $sig = Get-AuthenticodeSignature $one
        if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Microsoft Corporation') { throw "${name}: no valid signature ($($sig.Status))" }
        $f = $one; $hash = (Get-Sha256 $one).ToLowerInvariant()
    }
    $files.Add(@($name, $f))
    $e = [ordered]@{ id = $p.id; name = $p.name; version = $p.version; how = $p.how; file = $name; url = $p.url; sha256 = $hash }
    if ($p.needs) { $e.needs = $p.needs }
    $list += $e
    foreach ($u in $p.source | Where-Object { $_ }) { $files.Add(@("source\$(($u -split '/')[4])-$(($u -split '/')[-1])", (Get-Cached $u))) }
}
foreach ($p in $font.files) {
    $f = Get-Cached ($font.from + $p.file)
    if ((Get-Sha256 $f) -ne $p.sha256) { Remove-Item $f; throw "$($p.file): another file than the one in packages.json" }
    $files.Add(@("fonts\$($p.file)", $f))
}
foreach ($p in $parts) {
    $f = Get-Cached $p.url
    if ((Get-Sha256 $f) -ne $p.sha256) { Remove-Item $f; throw "$($p.file): another file than the one in Set-TaskServer.ps1" }
    $files.Add(@($p.file, $f))
}
# YASB 3: today's build, checked as in the setup. Without its address the one from the last time
$yasb = "$cache\yasb.msi"
$tmp = New-Item -ItemType Directory (Join-Path ([IO.Path]::GetTempPath()) ('madomakase-' + [guid]::NewGuid().ToString('N')))
try { Copy-Item (Get-YasbInstaller $tmp.FullName).path $yasb -Force }
catch { if (-not (Test-Path $yasb)) { throw }; Write-Warning "YASB: $($_.Exception.Message) The one from $((Get-Item $yasb).LastWriteTime.ToString('d')) is used." }
finally { Remove-Item $tmp -Recurse -Force }
$files.Add(@('yasb.msi', $yasb))
$list += [ordered]@{ id = 'amnweb.yasb'; name = 'YASB'; version = '3, development build'; how = 'msi'; file = 'yasb.msi'; url = 'https://github.com/amnweb/yasb/releases/tag/dev'; sha256 = (Get-Sha256 $yasb).ToLowerInvariant() }

$shown = foreach ($u in $pictures) { $f = Get-Cached $u; $files.Add(@("pictures\$(Get-Key $u)", $f)); [ordered]@{ file = Get-Key $u; url = $u; sha256 = (Get-Sha256 $f).ToLowerInvariant() } }
foreach ($n in $licences.Keys) { $files.Add(@("licences\$n", (Get-Cached $licences[$n]))) }
$json = "$cache\packages.json"
Write-Json $json ([ordered]@{ about = 'What the offline setup of madomakase brings along, with checksums (SHA-256). Licences and source code: the folders next to this file.'; packages = $list; pictures = @($shown) })
$files.Insert(0, @('packages.json', $json))

# attached behind the program, as Setup.cs reads it
Copy-Item $Bare $Out -Force
$to = New-Object IO.FileStream($Out, [IO.FileMode]::Append)
$w = New-Object IO.BinaryWriter($to)
try {
    $start = $to.Position
    foreach ($f in $files) {
        $name = [Text.Encoding]::UTF8.GetBytes($f[0])
        $from = [IO.File]::OpenRead($f[1])
        try { $w.Write([int]$name.Length); $w.Write($name); $w.Write([long]$from.Length); $w.Flush(); $from.CopyTo($to, 1MB) } finally { $from.Dispose() }
    }
    $w.Write([long]$start)
    $w.Write([Text.Encoding]::ASCII.GetBytes('MADOMAKASE-OFFLINE-1'))
} finally { $w.Dispose() }

# once back: a setup that cannot be unpacked must not go out
$test = Join-Path ([IO.Path]::GetTempPath()) ('madomakase-' + [guid]::NewGuid().ToString('N'))
try {
    & $Out --extract $test | Out-Null
    if ($LASTEXITCODE) { throw 'the offline setup cannot be unpacked' }
    $back = Read-Json "$test\offline\packages.json"
    foreach ($p in $back.packages) { if ((Get-Sha256 "$test\offline\$($p.file)") -ne $p.sha256) { throw "$($p.file) came out damaged" } }
    foreach ($p in $back.pictures) { if ((Get-Sha256 "$test\offline\pictures\$($p.file)") -ne $p.sha256) { throw "a picture came out damaged: $($p.url)" } }
} finally { Remove-Item $test -Recurse -Force -ErrorAction SilentlyContinue }
Write-Host "offline setup: $($list.Count) programs, $(@($shown).Count) wallpapers, $([int]((Get-Item $Out).Length / 1MB)) MB"
if ((Get-Item $Out).Length -ge 2GB) { throw 'GitHub takes files up to 2 GB' }
