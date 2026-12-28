# Set-ShellProfile.ps1 - sets up PowerShell 7 with Chris Titus Tech's profile (github.com/ChrisTitusTech/powershell-profile, MIT; also in his
# WinUtil): zoxide ("z name" jumps to a folder you use), the oh-my-posh prompt, file icons, better history and short commands.
# Settings > System > PowerShell profile runs it. For this user only, without admin rights.
#
#   pwsh -File Set-ShellProfile.ps1              set it up, and make PowerShell 7 the default in Windows Terminal
#   pwsh -File Set-ShellProfile.ps1 -Restore     the profile and the Terminal's default from before
#   Set-ShellProfile.ps1 -Renew                  an update runs this: brings a profile set up by an older version to what this one makes of it
#
# Profile and theme are the versions of the two commits below, from the copies next to this script (ctt-profile.txt, cobalt2-theme.txt;
# licences: ctt-licences.txt), so that they are there when those addresses are not. Checked against their checksums: a profile is code that runs in
# every new terminal. For the same reason its own weekly update from the internet is switched off here (CTTcustom.ps1);
# "Update-Profile" in the terminal still fetches the newest one when you want it.
# It is made to start faster after that check ($Faster): 0.9 instead of 1.6 seconds until the prompt is there.
# Nothing is written above the prompt: PowerShell's version is switched off in Windows Terminal (-NoLogo), the hint in the profile.
# A profile that is there already is kept as a copy next to it.
param([switch]$Restore, [switch]$Renew)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$dir = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'PowerShell'
$file = Join-Path $dir 'Microsoft.PowerShell_profile.ps1'
$custom = Join-Path $dir 'CTTcustom.ps1'
$state = Join-Path $env:LOCALAPPDATA 'MadomakaseHelper\shell-profile.json'          # what was there before
$saved = Join-Path $env:LOCALAPPDATA 'madomakase-profile'                              # the saved start scripts, see $Faster
$mark = '# written by madomakase'
$sources = @(
    @{ To = $file; Copy = 'ctt-profile.txt'; Sha = 'E249C4F838B72FCAEA0742C1922B6542567B42AFCF11A9462D7BBC0F163E1ADE'
       Url = 'https://raw.githubusercontent.com/ChrisTitusTech/powershell-profile/daa7ba227573de2a97739f15762f2ec231817925/Microsoft.PowerShell_profile.ps1' }
    @{ To = Join-Path $dir 'cobalt2.omp.json'; Copy = 'cobalt2-theme.txt'; Sha = 'F960BDE6E846FE57BE5392FD5BD3BD7E167A33CF872F8E673FB1B1E93558AC51'
       Url = 'https://raw.githubusercontent.com/JanDeDobbeleer/oh-my-posh/e35405e7baf2c3a8e40b66aba10f3b407020132a/themes/cobalt2.omp.json' }
)

# What is changed in the profile, as pairs of old and new text (measured on 25 December 2026). The commas keep the pairs together:
#   Terminal-Icons   600 ms   only at the first command that lists files, which takes that much longer once
#   oh-my-posh       140 ms   what the program prints is the same each time but for the number of the session, so it is kept
#   zoxide            45 ms   the same
#   PSReadLine        25 ms   it comes with PowerShell: no need to look through all modules for it
$Faster = @(
    , @('### Chris Titus Tech''s PowerShell profile
', '### Chris Titus Tech''s PowerShell profile
# Changed by madomakase to start faster (tools\Set-ShellProfile.ps1): look for "madomakase" in this file.
')
    , @('    if (Get-Module -ListAvailable -Name Terminal-Icons) {
        Import-Module -Name Terminal-Icons -ErrorAction SilentlyContinue
    } elseif ($isInteractiveShell) {
        Write-Warning ''Terminal-Icons module is not installed. Run setup.ps1 to install dependencies.''
    }
', '    # madomakase: the icons take over half a second to load, so they come with the first command that lists files
    $ExecutionContext.InvokeCommand.PreCommandLookupAction = {
        param($name, $lookup)
        if ($name -notin ''ls'', ''dir'', ''gci'', ''Get-ChildItem'', ''la'', ''ll'', ''gi'', ''Get-Item'' -or $lookup.CommandOrigin -ne ''Runspace'') { return }
        $ExecutionContext.InvokeCommand.PreCommandLookupAction = $null
        Import-Module -Name Terminal-Icons -Global -ErrorAction SilentlyContinue
        if (-not (Get-Module -Name Terminal-Icons)) { Write-Warning ''Terminal-Icons module is not installed: Install-Module Terminal-Icons -Scope CurrentUser'' }
    }
')
    , @(' -or -not (Get-Module -ListAvailable -Name PSReadLine)', '')
    , @('function Initialize-PromptTool {
', '# madomakase: the start script of a program from the last time, so that the program does not have to run for it. It is fetched
# anew when the program or its theme has changed, and once a week: oh-my-posh clears away its old files then.
function Get-SavedStart {
    param([string]$Name, [string]$Theme, [scriptblock]$Fetch, [string]$Good)
    $file = Join-Path $env:LOCALAPPDATA "madomakase-profile\$Name.ps1"
    $key = ''#''
    foreach ($path in @((Get-Command -Name $Name -CommandType Application)[0].Source, $Theme)) {
        if ($path) { $key += " $path $([IO.File]::GetLastWriteTimeUtc($path).Ticks)" }
    }
    try {
        if ([IO.File]::GetLastWriteTimeUtc($file) -gt [datetime]::UtcNow.AddDays(-7)) {
            $text = [IO.File]::ReadAllText($file)
            $script = if ($text -match "& ''([^'']+)''") { $Matches[1] }        # oh-my-posh: the rest is in a file of its own
            if ($text.StartsWith("$key`n") -and (-not $script -or [IO.File]::Exists($script))) { return $text }
        }
    } catch { Write-Verbose "No saved start of ${Name}: $_" }
    $text = "$key`n" + ((& $Fetch) -join "`n")
    if ($text -match $Good) {
        try {
            $null = [IO.Directory]::CreateDirectory((Split-Path $file))
            [IO.File]::WriteAllText("$file.$PID", $text)
            Move-Item -LiteralPath "$file.$PID" -Destination $file -Force
        } catch { Write-Verbose "Not saved: $_" }
    }
    return $text
}

function Initialize-PromptTool {
')
    , @('            oh-my-posh init pwsh --config $theme | Invoke-Expression
', '            $start = Get-SavedStart -Name ''oh-my-posh'' -Theme $theme -Fetch { oh-my-posh init pwsh --config $theme } -Good ''POSH_SESSION_ID = "[0-9a-f-]{36}"''
            # each terminal has a number of its own
            Invoke-Expression ($start -replace ''(POSH_SESSION_ID = ")[0-9a-f-]{36}"'', "`${1}$([guid]::NewGuid())`"")
')
    , @('        Invoke-Expression (& { (zoxide init --cmd z powershell | Out-String) })
', '        Invoke-Expression (Get-SavedStart -Name ''zoxide'' -Fetch { zoxide init --cmd z powershell } -Good ''function global:__zoxide_z\b'')
')
    , @('} elseif ($isInteractiveShell) {
    Write-Host "Use ''Show-Help'' to display help" -ForegroundColor Yellow
}
', '}        # madomakase: no line above the prompt. Show-Help lists the commands
')
)
# Older: a profile from here, by an earlier version: what is done in it already, or not to be found, is left out
function Get-Faster([string]$Path, [switch]$Older) {
    $text = [IO.File]::ReadAllText($Path) -replace "`r`n", "`n"
    if (@($Faster | Where-Object { $_.Count -ne 2 -or $_[0].Length -lt 20 }).Count) { throw "the list of changes is broken" }
    foreach ($f in $Faster) {
        $old = $f[0] -replace "`r`n", "`n"; $to = $f[1] -replace "`r`n", "`n"
        if ($Older -and $to -and $text.Contains($to)) { continue }
        $at = $text.IndexOf($old, [StringComparison]::Ordinal)
        if ($at -lt 0 -and $Older) { continue }
        if ($at -lt 0) { throw "the profile is not the one the changes were made for: $($old.Trim().Split("`n")[0])" }
        $text = $text.Remove($at, $old.Length).Insert($at, $to)
    }
    $wrong = $null
    $null = [Management.Automation.Language.Parser]::ParseInput($text, [ref]$null, [ref]$wrong)
    if ($wrong) { throw "the changed profile would not run: $($wrong[0].Message)" }
    $text
}
function Get-Sha([string]$Path) { if (Test-Path -LiteralPath $Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash } }
# "written" is the checksum of our profile: with another one, somebody has changed it since
function Save-State($was) { [IO.File]::WriteAllText($state, ($was | ConvertTo-Json -Depth 4)) }

# PowerShell 7's profile in Windows Terminal: its ID is the same everywhere. It is only in the file once Windows Terminal has
# started with PowerShell 7 installed, so on a new PC it can be missing there.
$pwshId = '{574e775e-4f2a-5b96-ac1e-a2962a402336}'
function Get-Terminals {
    "$env:LOCALAPPDATA\Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json", "$env:LOCALAPPDATA\Microsoft\Windows Terminal\settings.json" | Where-Object { Test-Path $_ }
}
# Only this one value, so that comments and order in the file stay as they are. Where it is missing (Windows Terminal takes
# Windows PowerShell then) it is added at the top; without an ID it is taken out again.
function Set-DefaultProfile([string]$Path, [string]$Guid) {
    $raw = [IO.File]::ReadAllText($Path)
    $new = if (-not $Guid) { [regex]::Replace($raw, '\s*"defaultProfile"\s*:\s*"[^"]*"\s*,?', '') }
           elseif ($raw -match '"defaultProfile"\s*:\s*"') { [regex]::Replace($raw, '("defaultProfile"\s*:\s*")[^"]*(")', { param($m) $m.Groups[1].Value + $Guid + $m.Groups[2].Value }) }
           else { ([regex]'(?m)^\s*\{').Replace($raw, "{`n    `"defaultProfile`": `"$Guid`"$(if ($raw -notmatch '\{\s*\}\s*$') { ',' })", 1) }
    if ($new -ne $raw) { [IO.File]::WriteAllText($Path, $new, (New-Object Text.UTF8Encoding $false)) }
}
# PowerShell 7 without the line with its version. Not where the profile has a command line already, and only once: who takes it out
# again wants the line. "nologo" in the record: the files it was put into. Text again, for the comments and the order in the file.
function Set-NoLogo($was) {
    $done = @($was.nologo | Where-Object { $_ })
    $added = foreach ($t in Get-Terminals) {
        if ($t -in $done) { continue }
        $p = @((Read-Terminal $t).profiles.list | Where-Object { $_.guid -eq $pwshId })
        if ($p.Count -ne 1 -or $p[0].commandline) { continue }
        $raw = [IO.File]::ReadAllText($t)
        $guid = [regex]('(?m)^([ \t]*)"guid"\s*:\s*"' + [regex]::Escape($pwshId) + '"')
        if ($guid.Matches($raw).Count -ne 1) { continue }
        $new = $guid.Replace($raw, { param($m) "$($m.Groups[1].Value)`"commandline`": `"pwsh.exe -NoLogo`",$(if ($raw.Contains("`r`n")) { "`r`n" } else { "`n" })$($m.Value)" })
        try { $null = $new -split "`r?`n" -notmatch '^\s*//' -join "`n" | ConvertFrom-Json } catch { continue }
        [IO.File]::WriteAllText($t, $new, (New-Object Text.UTF8Encoding $false))
        $t
    }
    if ($added) { $was | Add-Member nologo @($done + $added) -Force }
    [bool]$added
}
function Clear-NoLogo([string]$Path) {
    $raw = [IO.File]::ReadAllText($Path)
    $new = [regex]::Replace($raw, '"commandline"\s*:\s*"pwsh\.exe -NoLogo"\s*,\s*|,\s*"commandline"\s*:\s*"pwsh\.exe -NoLogo"', '')
    if ($new -ne $raw) { [IO.File]::WriteAllText($Path, $new, (New-Object Text.UTF8Encoding $false)) }
}
function Read-Terminal([string]$Path) { (([IO.File]::ReadAllText($Path) -split "`r?`n" | Where-Object { $_ -notmatch '^\s*//' }) -join "`n") | ConvertFrom-Json }

if ($Renew) {
    if (-not (Test-Path $state)) { return }                                                  # not from here
    $was = [IO.File]::ReadAllText($state) | ConvertFrom-Json
    $now = Get-Sha $file
    if (-not $now -or $now -notin $sources[0].Sha, $was.written) { return }                  # changed since
    $text = Get-Faster $file -Older:($now -ne $sources[0].Sha)
    $tmp = "$file.madomakase"
    [IO.File]::WriteAllText($tmp, $text)
    $new = Get-Sha $tmp
    $logo = Set-NoLogo $was
    if ($new -eq $now -and -not $logo) { Remove-Item -LiteralPath $tmp; return }
    $was | Add-Member written $new -Force
    Move-Item -LiteralPath $tmp $file -Force
    Save-State $was
    'The PowerShell profile is up to date: in the next terminal'
    return
}

if ($Restore) {
    # The uninstaller runs this too, with Windows PowerShell. Up to 0.8 it only deleted the record of what was there before:
    # the file with our mark shows that the profile is from here, and the newest copy next to it is the one from before.
    $ours = (Test-Path $custom) -and (Get-Content $custom -TotalCount 1) -match '^# written by (madomakase|winomarchy)'        # the second is the old name
    if (Test-Path $state) { $was = [IO.File]::ReadAllText($state) | ConvertFrom-Json }
    elseif ($ours) {
        $copy = Get-ChildItem $dir -Filter 'profile-before-*.ps1' | Where-Object Name -match '^profile-before-(madomakase|winomarchy)-' | Sort-Object { $_.Name -replace '^\D+' } | Select-Object -Last 1        # both, the old name too
        $was = @{ copy = $(if ($copy) { $copy.FullName }); terminals = @() }
    }
    else { throw 'nothing to take back.' }
    if ($was.copy -and (Test-Path -LiteralPath $was.copy)) { Copy-Item -LiteralPath $was.copy $file -Force }
    elseif (-not $was.copy -and (Test-Path $file)) { Remove-Item $file }
    if ($ours) { Remove-Item $custom, (Join-Path $dir 'LastExecutionTime.txt') -ErrorAction SilentlyContinue }
    $prompt = $sources[1]
    if (-not $was.theme -and (Get-Sha $prompt.To) -eq $prompt.Sha) { Remove-Item $prompt.To }
    foreach ($t in $was.terminals) { if (Test-Path $t.path) { Set-DefaultProfile $t.path $t.guid } }
    foreach ($t in @($was.nologo | Where-Object { $_ })) { if (Test-Path -LiteralPath $t) { Clear-NoLogo $t } }
    Remove-Item $state -ErrorAction SilentlyContinue
    Remove-Item $saved -Recurse -ErrorAction SilentlyContinue
    'Taken back. zoxide and oh-my-posh stay installed.'
    return
}

New-Item -ItemType Directory -Force $dir | Out-Null
# fetch and check everything before anything is changed
$new = foreach ($s in $sources) {
    $tmp = Join-Path $env:TEMP ('madomakase-' + [guid]::NewGuid().ToString('N'))
    $near = Join-Path $PSScriptRoot $s.Copy
    if ((Get-Sha $near) -eq $s.Sha) { Copy-Item -LiteralPath $near $tmp } else { Invoke-WebRequest $s.Url -OutFile $tmp -UseBasicParsing }
    if ((Get-FileHash $tmp -Algorithm SHA256).Hash -ne $s.Sha) { Remove-Item $tmp; throw "$(Split-Path $s.To -Leaf) is not the version that was checked." }
    @{ Tmp = $tmp; To = $s.To; Sha = $s.Sha }
}
[IO.File]::WriteAllText($new[0].Tmp, (Get-Faster $new[0].Tmp))
$written = Get-Sha $new[0].Tmp
$was = if (Test-Path $state) { [IO.File]::ReadAllText($state) | ConvertFrom-Json }
$copy = $null
# ours: set up from here and not changed since. The same profile fetched by hand is not, so -Restore has to bring it back
$ours = $(if ($was) { $sources[0].Sha, $was.written } elseif ((Test-Path $custom) -and (Get-Content $custom -TotalCount 1) -match '^# written by (madomakase|winomarchy)') { $sources[0].Sha })        # the second is the old name
if ((Test-Path $file) -and (Get-Sha $file) -notin $ours) {
    $copy = Join-Path $dir "profile-before-madomakase-$(Get-Date -Format yyyyMMdd-HHmmss).ps1"
    Copy-Item $file $copy
}
$terminals = @(foreach ($t in Get-Terminals) { @{ path = $t; guid = [string](Read-Terminal $t).defaultProfile } })
if (-not $was) { $was = [pscustomobject]@{ copy = $copy; terminals = $terminals; theme = (Get-Sha $sources[1].To) -eq $sources[1].Sha } }      # theme: it was there before
$was | Add-Member written $written -Force
Save-State $was
foreach ($n in $new) { Move-Item $n.Tmp $n.To -Force }
foreach ($t in $terminals) {
    $all = @((Read-Terminal $t.path).profiles.list | Where-Object { $_.source -eq 'Windows.Terminal.PowershellCore' -and -not $_.hidden })
    Set-DefaultProfile $t.path $(if ($all.Count -and $all.guid -notcontains $pwshId) { $all[0].guid } else { $pwshId })
}
if (Set-NoLogo $was) { Save-State $was }

$failed = @()
foreach ($p in @{ Id = 'ajeetdsouza.zoxide'; Exe = 'zoxide' }, @{ Id = 'JanDeDobbeleer.OhMyPosh'; Exe = 'oh-my-posh' }) {
    if (Get-Command $p.Exe -ErrorAction SilentlyContinue) { continue }
    winget install --id $p.Id --exact --source winget --silent --accept-source-agreements --accept-package-agreements --disable-interactivity | Out-Null
    if ($LASTEXITCODE -notin 0, -1978335189) { $failed += $p.Exe }                                          # -1978335189: nothing newer
}
if (-not (Get-Module -ListAvailable Terminal-Icons)) {
    try { Install-Module Terminal-Icons -RequiredVersion 0.11.0 -Repository PSGallery -Scope CurrentUser -Force } catch { $failed += 'Terminal-Icons' }
}
if (-not (Test-Path $custom)) {
    [IO.File]::WriteAllText($custom, "$mark (Settings > System > PowerShell profile). Your own additions can go in here.`r`n# No update from the internet by itself; Update-Profile does it when you want it.`r`n`$updateInterval_Override = 36500`r`n")
    [IO.File]::WriteAllText((Join-Path $dir 'LastExecutionTime.txt'), (Get-Date -Format 'yyyy-MM-dd'))      # without it the update would be due
}

if ($failed) { throw "the profile is set up, but this could not be installed: $($failed -join ', ')." }
'Set up. It is there in the next terminal you open.'
