<#
  Open-DefaultBrowser.ps1 - start whatever browser is currently set as default in Windows.
  Used by the browser hotkeys (Win+Shift+B, Win+Shift+Enter, Win+Shift+Alt+B = -Private).

  The default is read on every call (the https handler chosen in Settings > Apps > Default apps),
  so changing the default browser needs no reinstall. In this order:
    1. the program Windows itself names for https (AssocQueryString), as it would open a link;
    2. the open command of the chosen ProgId;
    3. a browser from the Microsoft Store: started by its app ID, as the Start menu does;
  and only when none of that works, Edge. -Show prints what was found instead of starting it.
#>
param([switch]$Private, [switch]$Show)

$assoc = 'HKCU:\Software\Microsoft\Windows\Shell\Associations\UrlAssociations'
$progId = $null
foreach ($p in 'https\UserChoiceLatest', 'https\UserChoice', 'http\UserChoiceLatest', 'http\UserChoice') {
    $v = (Get-ItemProperty "$assoc\$p" -ErrorAction SilentlyContinue).ProgId
    if ($v) { $progId = $v; break }
}

# the program in a command line: "C:\path with spaces\x.exe" -args, or C:\path with spaces\x.exe -args
function Get-Program([string]$cmd) {
    if (-not $cmd) { return $null }
    $cmd = [Environment]::ExpandEnvironmentVariables($cmd)
    if ($cmd -match '^\s*"([^"]+)"') { return $Matches[1] }
    if ($cmd -match '^\s*(.+?\.exe)\b') { return $Matches[1] }
    $null
}

Add-Type -Namespace Wino -Name Assoc -MemberDefinition @'
[DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int AssocQueryString(int flags, int str, string assoc, string extra, System.Text.StringBuilder outText, ref int size);
public static string Executable(string protocol) {
    var s = new System.Text.StringBuilder(1024); int n = s.Capacity;
    return AssocQueryString(0x1000 /* ASSOCF_IS_PROTOCOL */, 2 /* ASSOCSTR_EXECUTABLE */, protocol, "open", s, ref n) == 0 ? s.ToString() : null;
}
'@ -ErrorAction SilentlyContinue

$found = @()                                          # what was looked at, for -Show
$exe = $null
try { $e = [Wino.Assoc]::Executable('https'); $found += "Windows says: $e"; if ($e -and $e -notmatch '\\(LaunchWinApp|OpenWith)\.exe$' -and (Test-Path -LiteralPath $e)) { $exe = $e } } catch { $found += "Windows says nothing ($($_.Exception.Message))" }
$found += "ProgId: $progId"
if (-not $exe -and $progId) {
    $cmd = (Get-ItemProperty "Registry::HKEY_CLASSES_ROOT\$progId\shell\open\command" -ErrorAction SilentlyContinue).'(default)'
    $found += "its command: $cmd"
    $e = Get-Program $cmd
    if ($e -and (Test-Path -LiteralPath $e)) { $exe = $e }
}
# a Store app: its app ID, started through the shell (also when its program cannot be started directly)
$app = $null
if ($progId) {
    $app = (Get-ItemProperty "Registry::HKEY_CLASSES_ROOT\$progId\Application" -ErrorAction SilentlyContinue).AppUserModelId
    $found += "app ID: $app"
}

$name = if ($exe) { [IO.Path]::GetFileNameWithoutExtension($exe).ToLower() } else { "$app".ToLower() }
$firefoxLike = $name -match 'firefox|librewolf|zen|floorp|waterfox|mullvadbrowser'
$arguments = @()
if ($Private) {
    $arguments = switch -Regex ($name) {
        'firefox|librewolf|zen|floorp|waterfox|mullvadbrowser' { '-private-window' }
        'msedge|microsoftedge' { '--inprivate' }
        '^(opera|opera_gx|launcher)$' { '--private' }
        default { '--incognito' }                # Chrome, Brave, Chromium, Helium, Vivaldi, ...
    }
}

if ($Show) {
    $found
    if ($exe) { "starts: $exe $arguments" } elseif ($app) { "starts the app: $app" } else { 'starts: Edge (nothing usable found)' }
    return
}

if ($firefoxLike) {
    # The hotkeys hold Shift, and Firefox-based browsers open "Troubleshoot Mode?" when Shift is down at start.
    $env:MOZ_DISABLE_SAFE_MODE_KEY = '1'
}
if ($exe) { try { if ($arguments) { Start-Process $exe -ArgumentList $arguments -ErrorAction Stop } else { Start-Process $exe -ErrorAction Stop }; return } catch { } }
if ($app) { try { Start-Process "shell:AppsFolder\$app" -ErrorAction Stop; return } catch { } }      # no private window this way
Start-Process 'microsoft-edge:'          # no usable default found: Edge ships with Windows
