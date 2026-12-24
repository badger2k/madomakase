# Set-ShellProfile.ps1 - sets up PowerShell 7 with Chris Titus Tech's profile (github.com/ChrisTitusTech/powershell-profile, MIT; also in his
# WinUtil): zoxide ("z name" jumps to a folder you use), the oh-my-posh prompt, file icons, better history and short commands.
# Settings > System > PowerShell profile runs it. For this user only, without admin rights.
#
#   pwsh -File Set-ShellProfile.ps1              set it up, and make PowerShell 7 the default in Windows Terminal
#   pwsh -File Set-ShellProfile.ps1 -Restore     the profile and the Terminal's default from before
#
# Profile and theme are the versions of the two commits below, checked against their checksums: a profile is code that runs in
# every new terminal. For the same reason its own weekly update from the internet is switched off here (CTTcustom.ps1);
# "Update-Profile" in the terminal still fetches the newest one when you want it.
# A profile that is there already is kept as a copy next to it.
param([switch]$Restore)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$dir = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'PowerShell'
$file = Join-Path $dir 'Microsoft.PowerShell_profile.ps1'
$custom = Join-Path $dir 'CTTcustom.ps1'
$state = Join-Path $env:LOCALAPPDATA 'MadomakaseHelper\shell-profile.json'          # what was there before
$mark = '# written by madomakase'
$sources = @(
    @{ To = $file; Sha = 'E249C4F838B72FCAEA0742C1922B6542567B42AFCF11A9462D7BBC0F163E1ADE'
       Url = 'https://raw.githubusercontent.com/ChrisTitusTech/powershell-profile/daa7ba227573de2a97739f15762f2ec231817925/Microsoft.PowerShell_profile.ps1' }
    @{ To = Join-Path $dir 'cobalt2.omp.json'; Sha = 'F960BDE6E846FE57BE5392FD5BD3BD7E167A33CF872F8E673FB1B1E93558AC51'
       Url = 'https://raw.githubusercontent.com/JanDeDobbeleer/oh-my-posh/e35405e7baf2c3a8e40b66aba10f3b407020132a/themes/cobalt2.omp.json' }
)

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
function Read-Terminal([string]$Path) { (([IO.File]::ReadAllText($Path) -split "`r?`n" | Where-Object { $_ -notmatch '^\s*//' }) -join "`n") | ConvertFrom-Json }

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
    if ((Test-Path $prompt.To) -and (Get-FileHash $prompt.To -Algorithm SHA256).Hash -eq $prompt.Sha) { Remove-Item $prompt.To }
    foreach ($t in $was.terminals) { if (Test-Path $t.path) { Set-DefaultProfile $t.path $t.guid } }
    Remove-Item $state -ErrorAction SilentlyContinue
    'Taken back. zoxide and oh-my-posh stay installed.'
    return
}

New-Item -ItemType Directory -Force $dir | Out-Null
# fetch and check everything before anything is changed
$new = foreach ($s in $sources) {
    $tmp = Join-Path $env:TEMP ('madomakase-' + [guid]::NewGuid().ToString('N'))
    Invoke-WebRequest $s.Url -OutFile $tmp -UseBasicParsing
    if ((Get-FileHash $tmp -Algorithm SHA256).Hash -ne $s.Sha) { Remove-Item $tmp; throw "$(Split-Path $s.To -Leaf) is not the version that was checked." }
    @{ Tmp = $tmp; To = $s.To; Sha = $s.Sha }
}
$copy = $null
if ((Test-Path $file) -and (Get-FileHash $file -Algorithm SHA256).Hash -ne $sources[0].Sha) {
    $copy = Join-Path $dir "profile-before-madomakase-$(Get-Date -Format yyyyMMdd-HHmmss).ps1"
    Copy-Item $file $copy
}
$terminals = @(foreach ($t in Get-Terminals) { @{ path = $t; guid = [string](Read-Terminal $t).defaultProfile } })
if (-not (Test-Path $state)) { [IO.File]::WriteAllText($state, (@{ copy = $copy; terminals = $terminals } | ConvertTo-Json -Depth 4)) }
foreach ($n in $new) { Move-Item $n.Tmp $n.To -Force }
foreach ($t in $terminals) {
    $all = @((Read-Terminal $t.path).profiles.list | Where-Object { $_.source -eq 'Windows.Terminal.PowershellCore' -and -not $_.hidden })
    Set-DefaultProfile $t.path $(if ($all.Count -and $all.guid -notcontains $pwshId) { $all[0].guid } else { $pwshId })
}

$failed = @()
foreach ($p in @{ Id = 'ajeetdsouza.zoxide'; Exe = 'zoxide' }, @{ Id = 'JanDeDobbeleer.OhMyPosh'; Exe = 'oh-my-posh' }) {
    if (Get-Command $p.Exe -ErrorAction SilentlyContinue) { continue }
    winget install --id $p.Id --exact --source winget --silent --accept-source-agreements --accept-package-agreements --disable-interactivity | Out-Null
    if ($LASTEXITCODE -notin 0, -1978335189) { $failed += $p.Exe }                                          # -1978335189: nothing newer
}
if (-not (Get-Module -ListAvailable Terminal-Icons)) {
    try { Install-Module Terminal-Icons -Repository PSGallery -Scope CurrentUser -Force } catch { $failed += 'Terminal-Icons' }
}
if (-not (Test-Path $custom)) {
    [IO.File]::WriteAllText($custom, "$mark (Settings > System > PowerShell profile). Your own additions can go in here.`r`n# No update from the internet by itself; Update-Profile does it when you want it.`r`n`$updateInterval_Override = 36500`r`n")
    [IO.File]::WriteAllText((Join-Path $dir 'LastExecutionTime.txt'), (Get-Date -Format 'yyyy-MM-dd'))      # without it the update would be due
}

if ($failed) { throw "the profile is set up, but this could not be installed: $($failed -join ', ')." }
'Set up. It is there in the next terminal you open.'
