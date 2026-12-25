# Set-LockKey.ps1 - run elevated (the installer, the uninstaller and Settings > Health do this with a UAC prompt).
#
# Gives Win+L back to Windows, which locks the PC with it. Up to 0.8.7 madomakase used Win+L for the next layout. The only
# way to free it was the per-user policy value DisableLockWorkstation, with which Windows refuses every request to lock, and
# a task "madomakase-lock-<SID>" let the power menu lock all the same. This takes both away.
#
#   powershell -ExecutionPolicy Bypass -File Set-LockKey.ps1 -Sid S-1-5-21-...
param([Parameter(Mandatory = $true)][ValidatePattern('^S-1-[0-9-]+$')][string]$Sid)
$ErrorActionPreference = 'Stop'
$service = New-Object -ComObject Schedule.Service
$service.Connect()
$folder = $service.GetFolder('\')
foreach ($name in "madomakase-lock-$Sid", "winomarchy-lock-$Sid") { try { $folder.DeleteTask($name, 0) } catch { } }      # not there; the second is the old name
$key = [Microsoft.Win32.Registry]::Users.OpenSubKey("$Sid\Software\Microsoft\Windows\CurrentVersion\Policies\System", $true)
if ($key) { $key.DeleteValue('DisableLockWorkstation', $false); $key.Close() }
