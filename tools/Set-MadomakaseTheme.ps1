#Requires -Version 7
<#
  Set-MadomakaseTheme.ps1 - switch the whole desktop to one of the Omarchy themes.

    Set-MadomakaseTheme.ps1 -Theme tokyo-night     apply a theme
    Set-MadomakaseTheme.ps1 -NextBackground        cycle the wallpaper within the current theme
    Set-MadomakaseTheme.ps1 -List                  list the themes
    Set-MadomakaseTheme.ps1 -Reapply               apply the current theme again
    Set-MadomakaseTheme.ps1 -FetchBackgrounds      fetch all of its pictures, without changing anything

  Themes: GlazeWM window borders, the bar (YASB), Madomakase Settings, Windows Terminal, Flow Launcher,
  wallpaper, Windows light/dark mode, Chromium-based browsers (BrowserThemeColor policy, like
  Omarchy; opt-in: Settings > Themes or installer -BrowserTheme, see Grant-BrowserPolicyAccess.ps1) and Firefox/LibreWolf
  (userChrome.css, takes effect at the next browser start).
#>
param(
    [string]$Theme,
    [switch]$NextBackground,
    [switch]$List,
    [switch]$Reapply,
    [switch]$NoWallpaper,
    [switch]$FetchBackgrounds,
    # Font for Windows Terminal and Flow Launcher, only when one is chosen in Settings (Fonts.cs); else theirs stays as it is
    [string]$Font,
    # another one for Windows Terminal, where the letters of $Font are not equally wide
    [string]$TerminalFont,
    # Windows Terminal gets it later, from MadomakaseHelper (TerminalFont.cs)
    [switch]$NoTerminalFont
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# ------------------------------------------------------------------ files
function Find-File([string[]]$candidates) {
    foreach ($c in $candidates) { if (Test-Path $c) { return (Resolve-Path $c).Path } }
    throw "not found: $($candidates -join ' | ')"
}
# installed layout: everything next to this script; repo layout: themes/, flowlauncher/, firefox/
$ThemesFile = Find-File "$PSScriptRoot\themes.json", "$PSScriptRoot\..\themes\themes.json"
$FlowTpl    = Find-File "$PSScriptRoot\Madomakase.xaml.tpl", "$PSScriptRoot\..\flowlauncher\Madomakase.xaml.tpl"
$FoxTpl     = Find-File "$PSScriptRoot\madomakase-theme.css.tpl", "$PSScriptRoot\..\firefox\madomakase-theme.css.tpl"
$StateDir   = "$env:LOCALAPPDATA\MadomakaseTheme"
$StateFile  = "$StateDir\current.json"
$Utf8       = New-Object System.Text.UTF8Encoding $false

$all = (Get-Content $ThemesFile -Raw | ConvertFrom-Json -AsHashtable).themes

function Say([string]$m) { Write-Host "  $m" }
# a program whose file cannot be read or written does not keep the others from the theme. mado theme shows these lines (Mado.cs)
function Write-NotChanged([string]$what, $e) { Say "${what}: not changed, $($e.Exception.GetBaseException().Message)" }
function ConvertFrom-Settings([string]$text, [string]$file) {
    $s = try { $text | ConvertFrom-Json -AsHashtable } catch { throw "$file cannot be read: $($_.Exception.Message)" }
    if ($s -isnot [System.Collections.IDictionary]) { throw "$file has no settings in it" }
    $s
}

$state = $null
if (Test-Path $StateFile) { try { $state = ConvertFrom-Settings ([IO.File]::ReadAllText($StateFile)) $StateFile } catch { Say "current theme: written anew, $($_.Exception.Message)" } }
if (-not $state -or -not $state.theme) { $state = @{ theme = 'starship'; background = 0 } }

if ($List) {
    foreach ($k in $all.Keys | Sort-Object) {
        $mark = if ($k -eq $state.theme) { '*' } else { ' ' }
        '{0} {1,-18} {2}' -f $mark, $k, $all[$k].title
    }
    return
}

# ------------------------------------------------------------------ colours
function ConvertTo-Rgb([string]$hex) { $h = $hex.TrimStart('#'); @([Convert]::ToInt32($h.Substring(0, 2), 16), [Convert]::ToInt32($h.Substring(2, 2), 16), [Convert]::ToInt32($h.Substring(4, 2), 16)) }
function Mix([string]$a, [string]$b, [double]$t) {
    $x = ConvertTo-Rgb $a; $y = ConvertTo-Rgb $b
    '#{0:x2}{1:x2}{2:x2}' -f ([int][Math]::Round($x[0] + ($y[0] - $x[0]) * $t)), ([int][Math]::Round($x[1] + ($y[1] - $x[1]) * $t)), ([int][Math]::Round($x[2] + ($y[2] - $x[2]) * $t))
}

# Base16-style palette (bar, borders, Settings) + the named colours the templates use
function Get-Palette($t) {
    $c = $t.colors; $bg = $c.background; $fg = $c.foreground
    $far = if ($t.light) { '#000000' } else { '#ffffff' }
    $p = [ordered]@{
        base_00 = $bg;                 base_01 = Mix $bg $fg 0.06;    base_02 = Mix $bg $fg 0.16
        base_03 = Mix $bg $fg 0.38;    base_04 = Mix $bg $fg 0.68;    base_05 = $fg
        base_06 = Mix $fg $far 0.25;   base_07 = Mix $fg $far 0.5;    base_08 = $c.color1
        base_09 = $c.color11;          base_0a = $c.color3;           base_0b = $c.color2
        base_0c = $c.color6;           base_0d = $c.accent;           base_0e = $c.color5
        base_0f = $c.color9
    }
    if ($t.palette) { foreach ($k in @($t.palette.Keys)) { $p[$k] = $t.palette[$k] } }
    $n = [ordered]@{
        bg = $p.base_00; bg_alt = $p.base_01; selection = $p.base_02; muted = $p.base_03
        subtle = Mix $p.base_00 $p.base_05 0.5; fg_dim = $p.base_04; fg = $p.base_05; fg_bright = $p.base_06
        accent = $p.base_0d; query_selection = Mix $p.base_00 $p.base_05 0.3
        highlight = if ($t.highlight) { $t.highlight } else { $p.base_0d }
        border = if ($t.border) { $t.border } else { $p.base_0d }
    }
    @{ base = $p; named = $n }
}

function Expand-Template([string]$text, $named) {
    [regex]::Replace($text, '\{\{ (\w+) \}\}', { param($m) $v = $named[$m.Groups[1].Value]; if ($null -eq $v) { throw "unknown template key $($m.Value)" }; $v })
}

# ------------------------------------------------------------------ native helpers (wallpaper, light/dark broadcast)
if (-not ('MadomakaseThemeNative' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class MadomakaseThemeNative {
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint monitorIndex);
        uint GetMonitorDevicePathCount();
        void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorID, out long rect);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
        int GetPosition();
    }
    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")] class DesktopWallpaperClass { }

    public static void SetWallpaper(string path, uint colorref) {
        var w = (IDesktopWallpaper)new DesktopWallpaperClass();
        w.SetBackgroundColor(colorref);
        w.SetPosition(4);                       // DWPOS_FILL
        w.SetWallpaper(null, path);             // all monitors
    }

    // no picture, just the colour (a theme without backgrounds)
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(uint action, uint param, string value, uint flags);
    public static void SetSolid(uint colorref) {
        var w = (IDesktopWallpaper)new DesktopWallpaperClass();
        w.SetBackgroundColor(colorref);
        SystemParametersInfo(0x0014 /* SPI_SETDESKWALLPAPER */, 0, "", 3 /* save + broadcast */);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);
    public static void BroadcastColorSetChange() {
        IntPtr r; SendMessageTimeout((IntPtr)0xffff, 0x001A, IntPtr.Zero, "ImmersiveColorSet", 2, 1000, out r);
    }
}
'@
}

# ------------------------------------------------------------------ wallpaper
# Settings > Wallpaper (settings.json "wallpaper", see Wallpaper.cs)
$wallpaper = try { (Get-Content "$env:LOCALAPPDATA\MadomakaseHelper\settings.json" -Raw -ErrorAction Stop | ConvertFrom-Json -AsHashtable).wallpaper } catch { $null }
if (-not $wallpaper) { $wallpaper = @{} }

# The offline setup puts the pictures of all themes there (Install-Pictures in setup\Packages.ps1), under a name made from their address
$pictureStore = Join-Path $env:LOCALAPPDATA 'madomakase-pictures'
function Get-StoredPicture([string]$url) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $n = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($url))).Replace('-', '').Substring(0, 32).ToLowerInvariant() } finally { $sha.Dispose() }
    Join-Path $pictureStore $n
}

function Set-PlainWallpaper($t) {
    $rgb = ConvertTo-Rgb $t.colors.background
    Start-WallpaperFade
    [MadomakaseThemeNative]::SetSolid([uint32]($rgb[0] + ($rgb[1] -shl 8) + ($rgb[2] -shl 16)))
    Say "wallpaper: plain $($t.colors.background)"
}

# -Local: only a picture that is on this PC; nothing is changed without one
function Set-ThemeWallpaper([string]$name, $t, [int]$index, [switch]$FetchOnly, [switch]$Local) {
    $urls = @($t.backgrounds)
    if ($urls.Count -eq 0) {
        if ($FetchOnly) { return }
        # like Omarchy, which draws a background from the theme's colours for themes without pictures: here a plain one
        Set-PlainWallpaper $t
        return 0
    }
    $index = (($index % $urls.Count) + $urls.Count) % $urls.Count
    # those removed in Settings are passed over
    for ($n = 0; $n -lt $urls.Count -and [IO.Path]::GetFileNameWithoutExtension([uri]::UnescapeDataString(($urls[$index] -split '/')[-1])) -in @($wallpaper.removed); $n++) { if ($FetchOnly) { return }; $index = ($index + 1) % $urls.Count }
    $url = $urls[$index]
    $dir = Join-Path ([Environment]::GetFolderPath('MyPictures')) "Wallpapers\$($t.title)"
    New-Item -ItemType Directory -Force $dir | Out-Null
    if ($url -notmatch '^https://') { Say "wallpaper: skipped, not an https address: $url"; return }
    # the file name only (a decoded "..\" or "/" must not lead out of the folder), without characters Windows refuses
    $leaf = [IO.Path]::GetFileName(([uri]::UnescapeDataString(($url -split '/')[-1])).Replace('\', '/').Split('/')[-1])
    foreach ($c in [IO.Path]::GetInvalidFileNameChars()) { $leaf = $leaf.Replace([string]$c, '_') }
    if (-not $leaf -or $leaf -match '^\.+$') { Say "wallpaper: skipped, no usable file name in $url"; return }
    $file = Join-Path $dir $leaf
    $webp = $leaf -match '\.webp$'
    if ($webp) { $file = [IO.Path]::ChangeExtension($file, '.jpg') }   # stored as JPEG (below)
    if (-not (Test-Path $file)) {
        $part = "$file.download"
        $stored = Get-StoredPicture $url
        if (Test-Path -LiteralPath $stored) { Copy-Item -LiteralPath $stored $part -Force }
        elseif ($Local) { return }
        else {
            try { Invoke-WebRequest $url -OutFile $part -UseBasicParsing }
            catch {
                Remove-Item -LiteralPath $part -Force -ErrorAction SilentlyContinue
                if ($FetchOnly) { throw }
                # no internet, or the picture is gone there: another one of the theme that is on this PC, else its colour
                Say "wallpaper: $leaf could not be fetched: $($_.Exception.Message)"
                for ($n = 1; $n -lt $urls.Count; $n++) { $other = Set-ThemeWallpaper $name $t ($index + $n) -Local; if ($null -ne $other) { return $other } }
                Set-PlainWallpaper $t
                return $index
            }
        }
        if (-not $webp) { Move-Item $part $file -Force }
        else {
            # newer Omarchy wallpapers are WebP, which not every Windows takes as a wallpaper: convert to JPEG with
            # Windows' own image decoder (WIC); if this Windows cannot read WebP, keep the WebP file as it is
            try {
                Add-Type -AssemblyName PresentationCore
                $in = [IO.File]::OpenRead($part)
                try {
                    $frame = [System.Windows.Media.Imaging.BitmapDecoder]::Create($in, 'PreservePixelFormat', 'OnLoad').Frames[0]
                    $enc = New-Object System.Windows.Media.Imaging.JpegBitmapEncoder
                    $enc.QualityLevel = 92
                    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($frame))
                    $out = [IO.File]::Create("$file.part")
                    try { $enc.Save($out) } finally { $out.Close() }
                } finally { $in.Close() }
                Move-Item "$file.part" $file -Force
                Remove-Item $part -Force
            } catch {
                Remove-Item "$file.part" -Force -ErrorAction SilentlyContinue
                $file = [IO.Path]::ChangeExtension($file, '.webp')
                Move-Item $part $file -Force
            }
        }
    }
    if ($FetchOnly) { return }
    $rgb = ConvertTo-Rgb $t.colors.background
    Start-WallpaperFade
    [MadomakaseThemeNative]::SetWallpaper($file, [uint32]($rgb[0] + ($rgb[1] -shl 8) + ($rgb[2] -shl 16)))
    Say "wallpaper: $(Split-Path $file -Leaf) ($($index + 1)/$($urls.Count))"
    return $index
}

$helperExe = "$env:LOCALAPPDATA\MadomakaseHelper\MadomakaseHelper.exe"

# The helper keeps the old wallpaper in view until the new one is there, and fades it out (WallpaperFade.cs). Only on a desktop
# that runs, so not during an installation, which replaces the helper.
function Start-WallpaperFade {
    if (-not (Test-Path $helperExe) -or -not (Get-Process MadomakaseHelper -ErrorAction SilentlyContinue | Where-Object SessionId -eq (Get-Process -Id $PID).SessionId)) { return }
    try {
        $covered = New-Object Threading.EventWaitHandle $false, 'ManualReset', 'Local\MadomakaseHelper.WallpaperCovered'
        try { [void]$covered.Reset(); Start-Process $helperExe '--wallpaper', 'cover'; [void]$covered.WaitOne(2000) } finally { $covered.Dispose() }
    } catch { }
}
if ($FetchBackgrounds) {
    $t = $all[$state.theme]
    for ($i = 0; $i -lt @($t.backgrounds).Count; $i++) { try { Set-ThemeWallpaper $state.theme $t $i -FetchOnly } catch { Say "wallpaper: $($_.Exception.Message)" } }
    return
}
if ($NextBackground -and ($wallpaper.from -in 'mine', 'all' -or $wallpaper.shuffle -or $wallpaper.each) -and (Test-Path $helperExe)) {
    if ((Start-Process $helperExe '--wallpaper', 'next' -Wait -PassThru).ExitCode -eq 0) { return }          # else: nothing there, the theme's
}
if ($NextBackground) {
    if ($wallpaper.file -and (Test-Path $helperExe)) { Start-Process $helperExe '--wallpaper', 'release' -Wait }
    $t = $all[$state.theme]
    $state.background = Set-ThemeWallpaper $state.theme $t ([int]$state.background + 1)
    New-Item -ItemType Directory -Force $StateDir | Out-Null
    [IO.File]::WriteAllText($StateFile, ($state | ConvertTo-Json), $Utf8)
    return
}

if ($Reapply -or -not $Theme) { $Theme = $state.theme }
$Theme = $Theme.Trim().ToLower() -replace '\s+', '-'
if (-not $all.Contains($Theme)) { throw "unknown theme '$Theme'. Available: $(($all.Keys | Sort-Object) -join ', ')" }
$t = $all[$Theme]
$pal = Get-Palette $t
Write-Host "Applying theme: $($t.title)"

# ------------------------------------------------------------------ palette, bar, GlazeWM
# palette.json: read by Madomakase Settings and the theme picker
New-Item -ItemType Directory -Force $StateDir | Out-Null
[IO.File]::WriteAllText("$StateDir\palette.json", ($pal.base | ConvertTo-Json), $Utf8)

# the bar: MadomakaseHelper writes YASB's theme file from palette.json (see BarConfig.cs); YASB applies it at once
$helper = "$env:LOCALAPPDATA\MadomakaseHelper\MadomakaseHelper.exe"
$barDir = if ($env:YASB_CONFIG_HOME) { $env:YASB_CONFIG_HOME } else { "$HOME\.config\yasb" }
if ((Test-Path $helper) -and (Test-Path "$barDir\madomakase.json")) {
    $p = Start-Process $helper -ArgumentList '--bar-config' -Wait -PassThru
    if ($p.ExitCode -eq 0) { Say 'bar: YASB' } else { Say 'bar: could not write the YASB theme' }
}
# GlazeWM: border colours on the lines marked "# madomakase:border_focused" / "# madomakase:border_other"
$glazeConfig = if ($env:GLAZEWM_CONFIG_PATH) { $env:GLAZEWM_CONFIG_PATH } else { "$HOME\.glzr\glazewm\config.yaml" }
if (Test-Path $glazeConfig) {
    # one at a time with the helper, Settings and mado (InTurn in Json.cs)
    $turn = [Threading.Mutex]::new($false, 'Local\MadomakaseHelper.Config')
    $mine = try { $turn.WaitOne(5000) } catch [Threading.AbandonedMutexException] { $true }
    try {
        $yaml = [IO.File]::ReadAllText($glazeConfig)
        $yaml = [regex]::Replace($yaml, '(?m)^(\s*color:\s*)"#[0-9a-fA-F]{6}"(\s*#\s*madomakase:border_focused)', '${1}"' + $pal.named.border + '"${2}')
        $yaml = [regex]::Replace($yaml, '(?m)^(\s*color:\s*)"#[0-9a-fA-F]{6}"(\s*#\s*madomakase:border_other)', '${1}"' + $pal.base.base_02 + '"${2}')
        # all of it in one step, as Json.WriteText; a link stays one
        if ((Get-Item -LiteralPath $glazeConfig).LinkType) { [IO.File]::WriteAllText($glazeConfig, $yaml, $Utf8) }
        else {
            [IO.File]::WriteAllText("$glazeConfig.$PID.tmp", $yaml, $Utf8)
            try { [IO.File]::Move("$glazeConfig.$PID.tmp", $glazeConfig, $true) } finally { Remove-Item -LiteralPath "$glazeConfig.$PID.tmp" -ErrorAction SilentlyContinue }
        }
        Say 'glazewm: borders'
    }
    catch { Write-NotChanged 'glazewm' $_ }
    finally { if ($mine) { $turn.ReleaseMutex() }; $turn.Dispose() }
    $session = (Get-Process -Id $PID).SessionId                         # other users of the PC may run their own
    $glaze = Get-Command glazewm -ErrorAction SilentlyContinue
    $glaze = if ($glaze) { $glaze.Source } else { @("$env:ProgramFiles\glzr.io\GlazeWM\glazewm.exe", "$env:ProgramFiles\glzr.io\GlazeWM\cli\glazewm.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1 }
    if ($glaze -and (Get-Process glazewm -ErrorAction SilentlyContinue | Where-Object SessionId -eq $session)) { & $glaze command wm-reload-config 2>$null | Out-Null }
}
# ------------------------------------------------------------------ Windows light / dark
# Never New-Item -Force on a key that is there: that deletes it with all its values. Running browsers then see light mode
# for a moment, lose their watch on the key and stay light until they are restarted.
$personalize = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
$lightValue = if ($t.light) { 1 } else { 0 }
if (-not (Test-Path $personalize)) { New-Item $personalize -Force | Out-Null }
Set-ItemProperty $personalize AppsUseLightTheme $lightValue -Type DWord
Set-ItemProperty $personalize SystemUsesLightTheme $lightValue -Type DWord

# Windows' own accent colour (Start, taskbar highlights, the focus colour of buttons and links, title bars when
# "Show accent colour on title bars" is on) from the theme's accent: the eight shades Windows keeps, from light to
# dark, with the accent itself at 4th place. "Automatic accent from the wallpaper" goes off, or Windows would
# choose its own again with the next wallpaper.
function Get-Shade([int[]]$c, [double]$f) {
    if ($f -ge 0) { return @($c | ForEach-Object { [int][Math]::Round($_ + (255 - $_) * $f) }) }
    return @($c | ForEach-Object { [int][Math]::Round($_ * (1 + $f)) })
}
function ConvertTo-Dword([int[]]$c, [int]$alpha, [switch]$Abgr) {
    $v = if ($Abgr) { ([uint32]$alpha -shl 24) + ([uint32]$c[2] -shl 16) + ([uint32]$c[1] -shl 8) + [uint32]$c[0] }
         else { ([uint32]$alpha -shl 24) + ([uint32]$c[0] -shl 16) + ([uint32]$c[1] -shl 8) + [uint32]$c[2] }
    return [BitConverter]::ToInt32([BitConverter]::GetBytes([uint32]$v), 0)   # registry DWORD (signed in .NET)
}
$accentRgb = ConvertTo-Rgb $t.colors.accent
$shades = @(0.6, 0.4, 0.2, 0, -0.2, -0.4, -0.6, -0.8 | ForEach-Object { , (Get-Shade $accentRgb $_) })
$palette = New-Object byte[] 32
for ($i = 0; $i -lt 8; $i++) { $palette[$i * 4] = $shades[$i][0]; $palette[$i * 4 + 1] = $shades[$i][1]; $palette[$i * 4 + 2] = $shades[$i][2]; $palette[$i * 4 + 3] = 255 }
$accentKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent'
if (-not (Test-Path $accentKey)) { New-Item $accentKey -Force | Out-Null }
Set-ItemProperty $accentKey AccentPalette $palette -Type Binary
Set-ItemProperty $accentKey AccentColorMenu (ConvertTo-Dword $shades[3] 255 -Abgr) -Type DWord
Set-ItemProperty $accentKey StartColorMenu (ConvertTo-Dword $shades[4] 255 -Abgr) -Type DWord
$dwmKey = 'HKCU:\Software\Microsoft\Windows\DWM'
if (-not (Test-Path $dwmKey)) { New-Item $dwmKey -Force | Out-Null }
Set-ItemProperty $dwmKey AccentColor (ConvertTo-Dword $shades[3] 255 -Abgr) -Type DWord
Set-ItemProperty $dwmKey ColorizationColor (ConvertTo-Dword $shades[3] 0xC4) -Type DWord
Set-ItemProperty $dwmKey ColorizationAfterglow (ConvertTo-Dword $shades[3] 0xC4) -Type DWord
Set-ItemProperty 'HKCU:\Control Panel\Desktop' AutoColorization 0 -Type DWord
[MadomakaseThemeNative]::BroadcastColorSetChange()
Say "windows: accent $($t.colors.accent)"
Say ("windows: {0} mode" -f $(if ($t.light) { 'light' } else { 'dark' }))

# ------------------------------------------------------------------ Windows Terminal
$wtFiles = @(
    "$env:LOCALAPPDATA\Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json",
    "$env:LOCALAPPDATA\Packages\Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe\LocalState\settings.json",
    "$env:LOCALAPPDATA\Microsoft\Windows Terminal\settings.json"
) | Where-Object { Test-Path $_ }
foreach ($wt in $wtFiles) {
    try {
        $raw = [IO.File]::ReadAllText($wt)
        $raw = ($raw -split "`r?`n" | Where-Object { $_ -notmatch '^\s*//' }) -join "`n"
        $s = ConvertFrom-Settings $raw $wt
        $c = $t.colors
        $scheme = [ordered]@{
            name = 'Madomakase'; background = $c.background; foreground = $c.foreground
            cursorColor = $(if ($c.cursor) { $c.cursor } else { $c.foreground })
            selectionBackground = $(if ($c.selection_background) { $c.selection_background } else { $pal.named.selection })
            black = $c.color0; red = $c.color1; green = $c.color2; yellow = $c.color3; blue = $c.color4; purple = $c.color5; cyan = $c.color6; white = $c.color7
            brightBlack = $c.color8; brightRed = $c.color9; brightGreen = $c.color10; brightYellow = $c.color11
            brightBlue = $c.color12; brightPurple = $c.color13; brightCyan = $c.color14; brightWhite = $c.color15
        }
        $s.schemes = @(@($s.schemes) | Where-Object { $_ -and $_.name -notin 'Madomakase', 'Omarchy' }) + @($scheme)        # the second is the old name
        if (-not $s.profiles) { $s.profiles = [ordered]@{} }
        if ($s.profiles -is [System.Collections.IDictionary]) {
            if (-not $s.profiles.defaults) { $s.profiles.defaults = [ordered]@{} }
            $s.profiles.defaults.colorScheme = 'Madomakase'
            if ($Font -and -not $NoTerminalFont) {
                if ($s.profiles.defaults.font -isnot [System.Collections.IDictionary]) { $s.profiles.defaults.font = [ordered]@{} }
                $s.profiles.defaults.font.face = if ($TerminalFont) { $TerminalFont } else { $Font }
            }
        }
        if ($s.profiles -is [System.Collections.IDictionary]) { foreach ($one in @($s.profiles.list)) { if ($one -and $one.colorScheme -eq 'Omarchy') { $one.colorScheme = 'Madomakase' } } }        # old name
        $s.theme = if ($t.light) { 'light' } else { 'dark' }
        [IO.File]::WriteAllText($wt, ($s | ConvertTo-Json -Depth 32), $Utf8)
        Say 'terminal: Windows Terminal'
    } catch { Write-NotChanged 'terminal' $_ }
}

# ------------------------------------------------------------------ Alacritty
# always written: Alacritty reads it once it is installed and set up in Settings > Terminal (Terminals.cs)
$c = $t.colors
$names = 'black', 'red', 'green', 'yellow', 'blue', 'magenta', 'cyan', 'white'
$toml = @(
    "# the colours of the theme, written by madomakase"
    "[window]"
    "decorations_theme_variant = `"$(if ($t.light) { 'Light' } else { 'Dark' })`""
    "[colors.primary]"
    "background = `"$($c.background)`""
    "foreground = `"$($c.foreground)`""
    "[colors.cursor]"
    "text = `"$($c.background)`""
    "cursor = `"$(if ($c.cursor) { $c.cursor } else { $c.foreground })`""
    "[colors.selection]"
    "text = `"CellForeground`""
    "background = `"$(if ($c.selection_background) { $c.selection_background } else { $pal.named.selection })`""
    "[colors.normal]"
    for ($i = 0; $i -lt 8; $i++) { "$($names[$i]) = `"$($c["color$i"])`"" }
    "[colors.bright]"
    for ($i = 0; $i -lt 8; $i++) { "$($names[$i]) = `"$($c["color$($i + 8)"])`"" }
)
if (Test-Path "$env:LOCALAPPDATA\MadomakaseTheme") { try { [IO.File]::WriteAllText("$env:LOCALAPPDATA\MadomakaseTheme\alacritty.toml", ($toml -join "`n") + "`n", $Utf8) } catch { Write-NotChanged 'alacritty' $_ } }

# ------------------------------------------------------------------ Flow Launcher
$flowExe = "$env:LOCALAPPDATA\FlowLauncher\Flow.Launcher.exe"
$flowData = "$env:APPDATA\FlowLauncher"
if (Test-Path $flowData) {
    $flow = $null
    try {
        New-Item -ItemType Directory -Force "$flowData\Themes" | Out-Null
        $xaml = Expand-Template ([IO.File]::ReadAllText($FlowTpl)) $pal.named
        [IO.File]::WriteAllText("$flowData\Themes\Madomakase.xaml", $xaml, $Utf8)
        $flow = Get-Process Flow.Launcher -ErrorAction SilentlyContinue | Where-Object SessionId -eq (Get-Process -Id $PID).SessionId
        if ($flow) { $flow | Stop-Process -Force; $flow | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue }
        $fs = "$flowData\Settings\Settings.json"
        if (Test-Path $fs) {
            $settings = ConvertFrom-Settings ([IO.File]::ReadAllText($fs)) $fs
            if ($settings.Theme -ne 'Madomakase' -or $Font) {
                $settings.Theme = 'Madomakase'
                if ($Font) { foreach ($k in 'QueryBoxFont', 'ResultFont', 'ResultSubFont') { $settings[$k] = $Font } }
                [IO.File]::WriteAllText($fs, ($settings | ConvertTo-Json -Depth 32), $Utf8)
            }
        }
        Remove-Item "$flowData\Themes\Omarchy.xaml" -Force -ErrorAction SilentlyContinue        # old name
        Say 'launcher: Flow Launcher'
    } catch { Write-NotChanged 'launcher' $_ }
    if ($flow -and (Test-Path $flowExe)) { Start-Process $flowExe }   # restart to load the new colours; stopped above, also when something failed
}

# ------------------------------------------------------------------ browsers on / off
# Settings > Themes > "Theme web browsers" (MadomakaseHelper settings.json "browser_theme", default off). Off: the colour
# policy value and the Firefox stylesheet imports this script added are removed again.
$browserTheme = $false
try {
    $hs = Get-Content "$env:LOCALAPPDATA\MadomakaseHelper\settings.json" -Raw -ErrorAction Stop | ConvertFrom-Json
    if ($hs.PSObject.Properties['browser_theme'] -and $hs.browser_theme -eq $true) { $browserTheme = $true }
} catch { }

# ------------------------------------------------------------------ Chromium-based browsers (policy)
$browserColour = if ($t.browser) { $t.browser } else { $t.colors.background }
$policyKeys = [ordered]@{
    'Google Chrome'          = 'Google\Chrome'
    'Brave / Brave Origin'   = 'BraveSoftware\Brave'
    'Chromium / Helium'      = 'Chromium'
    'Helium (imput)'         = 'imput\Helium'
}
$themed = @(); $locked = $false
foreach ($name in $policyKeys.Keys) {
    $path = "Software\Policies\$($policyKeys[$name])"
    $key = $null
    try { $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($path, [Microsoft.Win32.RegistryKeyPermissionCheck]::ReadWriteSubTree, [System.Security.AccessControl.RegistryRights]'SetValue, QueryValues') } catch { $locked = $true }   # just 'set values': all the grant allows
    if (-not $key) { if ($browserTheme -and -not [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($path)) { $locked = $true }; continue }
    if (-not $browserTheme) {
        if ($null -ne $key.GetValue('BrowserThemeColor')) { $key.DeleteValue('BrowserThemeColor'); $themed += $name }
        $key.Close(); continue
    }
    $key.SetValue('BrowserThemeColor', $browserColour, 'String')
    $key.Close()
    $themed += $name
}
if ($themed) { Say $(if ($browserTheme) { "browsers: $($themed -join ', ') -> $browserColour (live)" } else { "browsers: theming off, colour removed from $($themed -join ', ')" }) }
if ($locked) { Say 'browsers: Chromium-based ones not themed (their policy keys need admin rights once: switch "Theme web browsers" off and on in Settings > Themes)' }

# ------------------------------------------------------------------ Firefox family (userChrome.css)
$foxCss = Expand-Template ([IO.File]::ReadAllText($FoxTpl)) $pal.named
$contentCss = @"
/* Omarchy theme: new tab / home page background, generated by Set-MadomakaseTheme.ps1 */
@-moz-document url("about:newtab"), url("about:home"), url("about:privatebrowsing") {
  body { background-color: $($pal.named.bg) !important; color: $($pal.named.fg) !important; }
}
"@
$foxRoots = [ordered]@{ Firefox = 'Mozilla\Firefox'; LibreWolf = 'librewolf'; Zen = 'zen'; Floorp = 'Floorp'; Waterfox = 'Waterfox' }
function Remove-Import([string]$file, [string]$import) {
    if (-not (Test-Path $file)) { return }
    $existing = [IO.File]::ReadAllText($file)
    $kept = ($existing -split "`r?`n" | Where-Object { $_.Trim() -ne $import }) -join "`n"
    if ($kept -ne $existing) { [IO.File]::WriteAllText($file, $kept, $Utf8) }
}
function Add-Import([string]$file, [string]$import) {
    $existing = if (Test-Path $file) { [IO.File]::ReadAllText($file) } else { '' }
    if ($existing -notmatch [regex]::Escape($import)) { [IO.File]::WriteAllText($file, "$import`n$existing", $Utf8) }
}
$pref = 'user_pref("toolkit.legacyUserProfileCustomizations.stylesheets", true);'
$foxDone = @()
foreach ($fox in $foxRoots.Keys) {
    $root = "$env:APPDATA\$($foxRoots[$fox])"
    $ini = "$root\profiles.ini"
    if (-not (Test-Path $ini)) { continue }
    try {
        $profiles = @(); $rel = $true
        foreach ($line in Get-Content $ini) {
            if ($line -match '^\[') { $rel = $true }
            if ($line -match '^IsRelative=0') { $rel = $false }
            if ($line -match '^Path=(.+)$') { $profiles += , @($Matches[1], $rel) }
        }
        # IsRelative can come after Path within a section: resolve both ways
        $dirs = $profiles | ForEach-Object { $p = $_[0] -replace '/', '\'; if (Test-Path (Join-Path $root $p)) { Join-Path $root $p } elseif (Test-Path $p) { $p } } | Select-Object -Unique
        foreach ($d in $dirs) {
            # old name
            Remove-Import "$d\chrome\userChrome.css" '@import "omarchy-theme.css";'
            Remove-Import "$d\chrome\userContent.css" '@import "omarchy-content.css";'
            Remove-Item "$d\chrome\omarchy-theme.css", "$d\chrome\omarchy-content.css" -Force -ErrorAction SilentlyContinue
            if (-not $browserTheme) {
                Remove-Import "$d\chrome\userChrome.css" '@import "madomakase-theme.css";'
                Remove-Import "$d\chrome\userContent.css" '@import "madomakase-content.css";'
                Remove-Item "$d\chrome\madomakase-theme.css", "$d\chrome\madomakase-content.css" -Force -ErrorAction SilentlyContinue
                # nothing of the user's own in there: the empty files, the folder and the switch for them go, too
                $own = $false
                foreach ($f in "$d\chrome\userChrome.css", "$d\chrome\userContent.css") {
                    if (-not (Test-Path $f)) { continue }
                    if ([IO.File]::ReadAllText($f).Trim()) { $own = $true } else { Remove-Item $f -Force }
                }
                if ((Test-Path "$d\chrome") -and -not (Get-ChildItem "$d\chrome" -Force)) { Remove-Item "$d\chrome" -Force }
                if (-not $own -and (Test-Path "$d\user.js")) {
                    Remove-Import "$d\user.js" $pref
                    if (-not [IO.File]::ReadAllText("$d\user.js").Trim()) { Remove-Item "$d\user.js" -Force }
                }
                continue
            }
            New-Item -ItemType Directory -Force "$d\chrome" | Out-Null
            [IO.File]::WriteAllText("$d\chrome\madomakase-theme.css", $foxCss, $Utf8)
            [IO.File]::WriteAllText("$d\chrome\madomakase-content.css", $contentCss, $Utf8)
            Add-Import "$d\chrome\userChrome.css" '@import "madomakase-theme.css";'
            Add-Import "$d\chrome\userContent.css" '@import "madomakase-content.css";'
            $userJs = "$d\user.js"
            $js = if (Test-Path $userJs) { [IO.File]::ReadAllText($userJs) } else { '' }
            if ($js -notmatch [regex]::Escape($pref)) { [IO.File]::WriteAllText($userJs, ($js.TrimEnd() + "`n$pref`n").TrimStart(), $Utf8) }
        }
        if ($dirs) {
            $running = [bool](Get-Process ($fox.ToLower()) -ErrorAction SilentlyContinue | Where-Object SessionId -eq (Get-Process -Id $PID).SessionId)
            $foxDone += "$fox ($(@($dirs).Count) profile(s)$(if (-not $browserTheme) { ', theme removed' })$(if ($running) { ', restart it to apply' }))"
        }
    } catch { Write-NotChanged "browsers, $fox" $_ }
}
if ($foxDone) { Say "browsers: $($foxDone -join ', ')" }

# ------------------------------------------------------------------ wallpaper + state
$bgIndex = if ($Theme -eq $state.theme) { [int]$state.background } else { 0 }
# your own pictures stay with every theme, one you chose until the next theme
$new = $Theme -ne $state.theme
# another one on each monitor: they stay as they are too, and with a new theme each gets one of its own (below)
$spread = $wallpaper.each -and $new -and $wallpaper.from -ne 'mine' -and -not $NoWallpaper -and (Test-Path $helperExe)
if ($wallpaper.each -and -not $new) { $NoWallpaper = $true }
if ($wallpaper.from -eq 'mine' -or ($wallpaper.file -and -not $new -and (Test-Path -LiteralPath $wallpaper.file))) { $NoWallpaper = $true }
elseif ($wallpaper.file -and $new -and (Test-Path $helperExe)) { Start-Process $helperExe '--wallpaper', 'release' -Wait }
if (-not $NoWallpaper) { $bgIndex = Set-ThemeWallpaper $Theme $t $bgIndex }
New-Item -ItemType Directory -Force $StateDir | Out-Null
[IO.File]::WriteAllText($StateFile, (@{ theme = $Theme; background = $bgIndex } | ConvertTo-Json), $Utf8)
if ($spread) {
    for ($i = 0; $i -lt [Math]::Min(4, @($t.backgrounds).Count); $i++) { try { Set-ThemeWallpaper $Theme $t $i -FetchOnly } catch { } }
    Start-Process $helperExe '--wallpaper', 'next' -Wait
}
Write-Host "Done: $($t.title)"
