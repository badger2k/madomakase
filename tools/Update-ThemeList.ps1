#Requires -Version 7
<#
  Update-ThemeList.ps1 - regenerate themes/themes.json from Omarchy's themes (github.com/basecamp/omarchy).

  Reads every themes/<name>/colors.toml (+ chromium.theme, light.mode, backgrounds/) from Omarchy's branches, in this
  order: master (the release), dev, then the default branch (the next version). A theme comes from the first branch
  that has it, so released themes stay as released and newer ones (Solitude, Starship, ...) are picked up too. File
  links point at the branch's commit, so they never change or break when Omarchy moves on.

  colors.toml comes in two formats: the classic one (color0..color15, cursor, selection_*; light.mode marks a light
  theme) and the newer one (mode = "dark" | "light", named colours: red / bright_red ..., lighter_background,
  dark_foreground, ...). The newer one is converted to the classic keys; the mapping is the one Omarchy's own themes
  that exist in both formats use (e.g. Solitude):
    color0 lighter_background  color1-6 red green yellow blue magenta cyan  color7 light_foreground
    color8 dark_foreground     color9-14 bright_red ... bright_cyan          color15 bright_foreground
  Themes without backgrounds get a plain wallpaper in their background colour (Set-OmarchyTheme.ps1).
  Community themes already in themes.json that Omarchy doesn't ship (Mechanoonna) are kept as they are.
  Run it when Omarchy adds or changes themes, then commit themes/themes.json.
#>
param([string]$Out = "$PSScriptRoot\..\themes\themes.json")
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$api = 'https://api.github.com/repos/basecamp/omarchy'
$headers = @{ 'User-Agent' = 'winomarchy-theme-list' }

$default = (Invoke-RestMethod $api -Headers $headers).default_branch
$branches = @('master', 'dev', $default) | Select-Object -Unique
$existing = if (Test-Path $Out) { (Get-Content $Out -Raw | ConvertFrom-Json -AsHashtable).themes } else { @{} }

function Convert-NewColors($c) {
    # newer colors.toml (named colours) -> the classic keys the theme scripts use
    $map = [ordered]@{
        color0 = 'lighter_background'; color1 = 'red'; color2 = 'green'; color3 = 'yellow'; color4 = 'blue'
        color5 = 'magenta'; color6 = 'cyan'; color7 = 'light_foreground'; color8 = 'dark_foreground'
        color9 = 'bright_red'; color10 = 'bright_green'; color11 = 'bright_yellow'; color12 = 'bright_blue'
        color13 = 'bright_magenta'; color14 = 'bright_cyan'; color15 = 'bright_foreground'
    }
    $r = [ordered]@{ accent = $c.accent; cursor = $c.foreground; foreground = $c.foreground; background = $c.background
                     selection_foreground = $c.foreground; selection_background = $(if ($c.selection) { $c.selection } else { $c.accent }) }
    foreach ($k in $map.Keys) { $r[$k] = $c[$map[$k]] }
    return $r
}

$themes = [ordered]@{}
foreach ($branch in $branches) {
    $sha = (Invoke-RestMethod "$api/branches/$branch" -Headers $headers).commit.sha
    $raw = "https://raw.githubusercontent.com/basecamp/omarchy/$sha"
    $tree = (Invoke-RestMethod "$api/git/trees/${sha}?recursive=1" -Headers $headers).tree
    $paths = @($tree | Where-Object type -eq 'blob' | ForEach-Object path)
    foreach ($n in $paths | Where-Object { $_ -match '^themes/([^/]+)/colors\.toml$' } | ForEach-Object { $Matches[1] } | Sort-Object) {
        if ($themes.Contains($n)) { continue }                     # an earlier branch has it
        $toml = (Invoke-WebRequest "$raw/themes/$n/colors.toml" -UseBasicParsing).Content
        $c = [ordered]@{}; $mode = $null
        foreach ($line in $toml -split "`n") {
            if ($line -match '^\s*([a-z_0-9]+)\s*=\s*"(#[0-9a-fA-F]{6})"') { $c[$Matches[1]] = $Matches[2].ToLower() }
            elseif ($line -match '^\s*mode\s*=\s*"(dark|light)"') { $mode = $Matches[1] }
        }
        $newFormat = -not $c.Contains('color0') -and $c.Contains('red')
        if ($newFormat) { $c = Convert-NewColors $c }
        $missing = @('accent', 'foreground', 'background') + (0..15 | ForEach-Object { "color$_" }) | Where-Object { -not $c[$_] }
        if ($missing) { Write-Warning "$n ($branch) skipped: colors.toml lacks $($missing -join ', ')"; continue }

        $title = (Get-Culture).TextInfo.ToTitleCase(($n -replace '-', ' '))
        if ($existing[$n] -and $existing[$n].title) { $title = $existing[$n].title }
        $light = if ($mode) { $mode -eq 'light' } else { $paths -contains "themes/$n/light.mode" }
        $e = [ordered]@{ title = $title; light = $light; colors = $c }
        if ($paths -contains "themes/$n/chromium.theme") {
            $rgb = (Invoke-WebRequest "$raw/themes/$n/chromium.theme" -UseBasicParsing).Content.Trim() -split ','
            if ($rgb.Count -eq 3) { $e.browser = '#{0:x2}{1:x2}{2:x2}' -f [int]$rgb[0], [int]$rgb[1], [int]$rgb[2] }
        }
        $e.backgrounds = @($paths | Where-Object { $_ -like "themes/$n/backgrounds/*" -and $_ -notmatch '/omarchy\.png$' -and $_ -notmatch '/(intros|loops)/' } |
            ForEach-Object { "$raw/" + (($_ -split '/' | ForEach-Object { [uri]::EscapeDataString($_) }) -join '/') })
        $themes[$n] = $e
        Write-Host ("  {0,-20} {1}{2}{3}" -f $n, $branch, $(if ($newFormat) { ', new colour format' } else { '' }), $(if ($e.backgrounds.Count -eq 0) { ', no backgrounds (plain colour)' } else { '' }))
    }
}
foreach ($k in $existing.Keys) { if (-not $themes.Contains($k)) { $themes[$k] = $existing[$k]; Write-Host "  $k (kept)" } }

$doc = [ordered]@{
    '_comment' = 'Theme colours from Omarchy (github.com/basecamp/omarchy, MIT) themes/*/colors.toml; Mechanoonna from HANCORE-linux/omarchy-mechanoonna-theme. Regenerate with tools/Update-ThemeList.ps1.'
    themes = [ordered]@{}
}
foreach ($k in $themes.Keys | Sort-Object) { $doc.themes[$k] = $themes[$k] }
[IO.File]::WriteAllText((Resolve-Path (Split-Path $Out)).Path + '\' + (Split-Path $Out -Leaf), ($doc | ConvertTo-Json -Depth 10), (New-Object System.Text.UTF8Encoding $false))
Write-Host "$($doc.themes.Count) themes -> $Out"
