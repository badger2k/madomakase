# Set-VpnAccess.ps1 - run elevated (the bar's network popup does this with a UAC prompt, after a click on "Allow").
#
# WireGuard's tunnels can only be read and switched by administrators. So that the bar can do it without asking each
# time, this creates the task "madomakase-vpn-<SID>". The user may start it but not change it. It runs, as SYSTEM, the
# script below from "Program Files\madomakase", which only administrators can change, and which can do no more than this:
#   list            write the names of the tunnels (nothing else of them) to vpn-<SID>.json next to it
#   on / off        switch a tunnel that WireGuard already has, the way "wireguard.exe /installtunnelservice" does
# This also means: any program you run can switch these tunnels.
#
#   powershell -ExecutionPolicy Bypass -File Set-VpnAccess.ps1 -Sid S-1-5-21-...            allow
#   powershell -ExecutionPolicy Bypass -File Set-VpnAccess.ps1 -Sid S-1-5-21-... -Restore   take it back
# -Check only validates the task, without admin rights.
param([Parameter(Mandatory = $true)][ValidatePattern('^S-1-[0-9-]+$')][string]$Sid, [switch]$Restore, [switch]$Check)
$ErrorActionPreference = 'Stop'
$programs = [Environment]::GetFolderPath('ProgramFiles')         # not the variable: a user can have one of that name
$dir = Join-Path $programs 'madomakase'
$script = Join-Path $dir 'Switch-Tunnel.ps1'
$service = New-Object -ComObject Schedule.Service
$service.Connect()
$folder = $service.GetFolder('\')
$name = "madomakase-vpn-$Sid"
function Remove-Access([string]$Task, [string]$From) {
    try { $folder.DeleteTask($Task, 0) } catch { }          # not there
    Remove-Item -LiteralPath (Join-Path $From "vpn-$Sid.json") -Force -ErrorAction SilentlyContinue
    if (-not (Get-ChildItem $From -Filter 'vpn-*.json' -ErrorAction SilentlyContinue)) {       # nobody else uses it
        Remove-Item -LiteralPath (Join-Path $From 'Switch-Tunnel.ps1') -Force -ErrorAction SilentlyContinue
        if ((Test-Path $From) -and -not (Get-ChildItem $From -Force)) { Remove-Item -LiteralPath $From -Force }
    }
}
if (-not $Check) { Remove-Access "winomarchy-vpn-$Sid" (Join-Path $programs 'winomarchy') }      # old name
if ($Restore) { Remove-Access $name $dir; return }
$text = @'
# Switch-Tunnel.ps1 - lists and switches WireGuard's tunnels for madomakase's bar. Started as SYSTEM by the task
# "madomakase-vpn-<SID>"; created by Set-VpnAccess.ps1, which says more about it.
# What: list.<id>, on.<name>.<id> or off.<name>.<id>, the name in Base64 (URL style); the id comes back in the answer.
param([string]$Sid, [string]$What)
$ErrorActionPreference = 'Stop'
if ($Sid -notmatch '^S-1-[0-9-]+$' -or $What -cnotmatch '^(?:list|(on|off)\.([A-Za-z0-9_-]{2,44}))\.([0-9]{1,20})$') { exit 2 }
$do, $code, $id = $Matches[1], $Matches[2], $Matches[3]
$wireguard = Join-Path $env:ProgramFiles 'WireGuard\wireguard.exe'
$configurations = Join-Path $env:ProgramFiles 'WireGuard\Data\Configurations'
$prefix = 'WireGuardTunnel$'

function Get-Tunnels {
    $found = @{}
    foreach ($f in Get-ChildItem -LiteralPath $configurations -File -ErrorAction SilentlyContinue) {
        if ($f.Name -match '^([a-zA-Z0-9_=+.-]{1,32}?)\.conf(\.dpapi)?$') { $found[$Matches[1]] = $f.FullName }
    }
    $found
}
function Get-Active { Get-Service | Where-Object { $_.Name.StartsWith($prefix) } | ForEach-Object { $_.Name.Substring($prefix.Length) } }
function Invoke-WireGuard([string]$Command, [string]$Argument) {
    $p = Start-Process $wireguard -ArgumentList $Command, "`"$Argument`"" -Wait -PassThru -WindowStyle Hidden
    if ($p.ExitCode -ne 0) { throw "WireGuard: exit code $($p.ExitCode)" }
}
function Stop-Tunnel([string]$Name) {
    Invoke-WireGuard '/uninstalltunnelservice' $Name
    for ($i = 0; $i -lt 50 -and (Get-Active) -contains $Name; $i++) { Start-Sleep -Milliseconds 100 }
}

$problem = ''
try {
    if (-not (Test-Path -LiteralPath $wireguard)) { throw 'WireGuard is not installed' }
    if ($do) {
        $code = $code.Replace('-', '+').Replace('_', '/')
        $name = [Text.Encoding]::ASCII.GetString([Convert]::FromBase64String($code + '=' * ((4 - $code.Length % 4) % 4)))
        if ($name -notmatch '^[a-zA-Z0-9_=+.-]{1,32}$') { throw 'not a tunnel name' }
        $active = @(Get-Active)
        if ($do -eq 'off') { if ($active -contains $name) { Stop-Tunnel $name } }
        elseif ($active -notcontains $name) {
            $file = (Get-Tunnels)[$name]
            if (-not $file) { throw 'WireGuard has no such tunnel' }
            # one at a time, as in WireGuard's own window, unless it is set to allow several
            $several = (Get-ItemProperty 'HKLM:\Software\WireGuard' -ErrorAction SilentlyContinue).MultipleSimultaneousTunnels
            if ($several -ne 1) { foreach ($other in $active) { Stop-Tunnel $other } }
            Invoke-WireGuard '/installtunnelservice' $file
            for ($i = 0; $i -lt 50; $i++) {
                $s = Get-Service -Name ($prefix + $name) -ErrorAction SilentlyContinue
                if ($s -and $s.Status -eq 'Running') { break }
                Start-Sleep -Milliseconds 100
            }
            if (-not $s) { throw 'the tunnel did not start' }
        }
    }
} catch { $problem = $_.Exception.Message }
$answer = ConvertTo-Json -Compress @{ id = $id; error = $problem; tunnels = @((Get-Tunnels).Keys | Sort-Object) }
$to = Join-Path $PSScriptRoot "vpn-$Sid.json"
[IO.File]::WriteAllText("$to.new", $answer)
Move-Item -LiteralPath "$to.new" $to -Force
'@
if (-not $Check) {
    New-Item -ItemType Directory -Force $dir | Out-Null
    [IO.File]::WriteAllText($script, $text)
    $to = Join-Path $dir "vpn-$Sid.json"
    [IO.File]::WriteAllText($to, '{"id":"","error":"","tunnels":[]}')
}
$task = $service.NewTask(0)
$task.RegistrationInfo.Description = 'madomakase: lets the bar list and switch WireGuard tunnels without asking for admin rights. Uninstalling madomakase removes it.'
$task.Settings.DisallowStartIfOnBatteries = $false
$task.Settings.StopIfGoingOnBatteries = $false
$task.Settings.ExecutionTimeLimit = 'PT1M'
$task.Settings.Priority = 4
$task.Settings.Hidden = $true
$task.Settings.MultipleInstances = 1                        # one after the other
$action = $task.Actions.Create(0)
$action.Path = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
$action.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$script`" -Sid $Sid -What `"`$(Arg0)`""
$task.Principal.UserId = 'S-1-5-18'
$task.Principal.LogonType = 5
# SYSTEM and administrators: everything; the user: read and start
$flags = if ($Check) { 1 } else { 6 }
[void]$folder.RegisterTaskDefinition($name, $task, $flags, 'S-1-5-18', $null, 5, "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;$Sid)")
