# Set-LockKey.ps1 - run elevated (the installer and Settings do this with a UAC prompt).
#
# Windows keeps Win+L for itself: no program can take it, and the only way to free it is the per-user policy value
# DisableLockWorkstation, which only administrators can write. With it Windows refuses every request to lock ("Lock" in
# the Start menu and on Ctrl+Alt+Del too). So that the power menu (Win+Esc) can still lock, see PowerActions.cs, this
# also creates the task "madomakase-lock-<SID>": it takes the value away and sets it again about five seconds later.
# The user may start it but not change it, and it runs nothing but reg.exe and ping.exe (as a pause) from System32.
#
#   powershell -ExecutionPolicy Bypass -File Set-LockKey.ps1 -Sid S-1-5-21-...           Win+L free (next layout)
#   powershell -ExecutionPolicy Bypass -File Set-LockKey.ps1 -Sid S-1-5-21-... -Restore  Win+L locks again
# -Check only validates the task, without admin rights.
param([Parameter(Mandatory = $true)][ValidatePattern('^S-1-[0-9-]+$')][string]$Sid, [switch]$Restore, [switch]$Check)
$ErrorActionPreference = 'Stop'
$path = "$Sid\Software\Microsoft\Windows\CurrentVersion\Policies\System"
$users = [Microsoft.Win32.Registry]::Users
$service = New-Object -ComObject Schedule.Service
$service.Connect()
$folder = $service.GetFolder('\')
$name = "madomakase-lock-$Sid"
if (-not $Check) { try { $folder.DeleteTask("winomarchy-lock-$Sid", 0) } catch { } }      # old name
if ($Restore) {
    try { $folder.DeleteTask($name, 0) } catch { }          # not there
    $key = $users.OpenSubKey($path, $true)
    if ($key) { $key.DeleteValue('DisableLockWorkstation', $false); $key.Close() }
    return
}
if (-not $Check) {
    $key = $users.CreateSubKey($path)
    $key.SetValue('DisableLockWorkstation', 1, [Microsoft.Win32.RegistryValueKind]::DWord)
    $key.Close()
}
$task = $service.NewTask(0)
$task.RegistrationInfo.Description = 'madomakase: lets the power menu (Win+Esc) lock the PC while Win+L switches layouts. Win+L switches layouts in Settings removes it.'
$task.Settings.DisallowStartIfOnBatteries = $false
$task.Settings.StopIfGoingOnBatteries = $false
$task.Settings.ExecutionTimeLimit = 'PT1M'
$task.Settings.Priority = 4
$task.Settings.Hidden = $true
$value = "`"HKU\$path`" /v DisableLockWorkstation"
foreach ($step in @('reg.exe', "delete $value /f"), @('ping.exe', '-n 6 127.0.0.1'), @('reg.exe', "add $value /t REG_DWORD /d 1 /f")) {
    $action = $task.Actions.Create(0)
    $action.Path = Join-Path ([Environment]::SystemDirectory) $step[0]
    $action.Arguments = $step[1]
}
$task.Principal.UserId = 'S-1-5-18'
$task.Principal.LogonType = 5
# SYSTEM and administrators: everything; the user: read and start
$flags = if ($Check) { 1 } else { 6 }
[void]$folder.RegisterTaskDefinition($name, $task, $flags, 'S-1-5-18', $null, 5, "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;$Sid)")
