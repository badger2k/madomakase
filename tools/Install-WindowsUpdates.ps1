# Install-WindowsUpdates.ps1 - run elevated (mado update does this with a UAC prompt).
#
# Installs those updates of Windows that somebody chose by hand, and nothing else, one after the other, through Windows' own
# Windows Update agent. It never restarts the PC. -Ids: ID and revision of each, as mado showed them: 36 letters, a dot, a number.
#
# HKLM\SOFTWARE\madomakase, for everyone to read: UpdatesWork says how far it is, as this window is not seen: a time, then
#   load <id> | install <id> | done <id>=ok <id>=0x80070005 restart=1
# Exit codes: 0, 1 not all of them went in, 4 Windows did not answer.
param([Parameter(Mandatory = $true)][ValidatePattern('^S-1-[0-9-]+$')][string]$Sid, [Parameter(Mandatory = $true)][ValidatePattern('^[0-9a-fA-F-]{36}\.[0-9]+(,[0-9a-fA-F-]{36}\.[0-9]+)*$')][string]$Ids)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$env:PSModulePath = "$PSHOME\Modules"                            # Windows' own commands, none from a folder of the user
$state = 'HKLM:\SOFTWARE\madomakase'
function Say([string]$Text) {
    if (-not (Test-Path -LiteralPath $state)) { New-Item -Path $state -Force | Out-Null }
    Set-ItemProperty -LiteralPath $state -Name UpdatesWork -Value "$([DateTime]::UtcNow.Ticks) $Text" -Type String
}
function Get-Code($Fault) {
    $e = $Fault.Exception
    while ($e.InnerException) { $e = $e.InnerException }
    '0x{0:X8}' -f $e.HResult
}
function Get-One($Update) { $c = New-Object -ComObject Microsoft.Update.UpdateColl; $null = $c.Add($Update); , $c }

$wanted = $Ids.ToLowerInvariant().Split(',')
$said = @()
$restart = $false
try {
    $session = New-Object -ComObject Microsoft.Update.Session
    $session.ClientApplicationID = 'madomakase'
    $found = $session.CreateUpdateSearcher().Search('IsInstalled=0 and IsHidden=0').Updates
} catch { Say "done error=$(Get-Code $_)"; exit 4 }
foreach ($id in $wanted) {
    $update = $found | Where-Object { "$($_.Identity.UpdateID).$($_.Identity.RevisionNumber)" -eq $id } | Select-Object -First 1
    if (-not $update) { continue }                               # mado says so: Windows no longer offers it
    try {
        if (-not $update.EulaAccepted) { $update.AcceptEula() }
        Say "load $id"
        $load = $session.CreateUpdateDownloader()
        $load.Updates = Get-One $update
        $r = $load.Download()
        # 2 done, 3 done with errors
        if ($r.ResultCode -notin 2, 3) { $said += "$id=0x{0:X8}" -f $r.GetUpdateResult(0).HResult; continue }
        Say "install $id"
        $put = $session.CreateUpdateInstaller()
        $put.Updates = Get-One $update
        $r = $put.Install()
        if ($r.RebootRequired) { $restart = $true }
        $said += if ($r.ResultCode -in 2, 3) { "$id=ok" } else { "$id=0x{0:X8}" -f $r.GetUpdateResult(0).HResult }
    } catch { $said += "$id=$(Get-Code $_)" }
}
Say ("done " + (($said + @(if ($restart) { 'restart=1' })) -join ' '))
exit $(if (@($said -like '*=ok').Count -eq $wanted.Count) { 0 } else { 1 })
