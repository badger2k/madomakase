# Set-LockKey.ps1 - run elevated (the installer and Settings > Windows do this with a UAC prompt).
#
# Windows keeps Win+L for itself: no program can take it, and the only way to free it is the per-user policy value
# DisableLockWorkstation, which only administrators can write. With it Windows refuses every request to lock ("Lock" in
# the Start menu and on Ctrl+Alt+Del too). The power menu (Win+Esc) still locks, see PowerActions.cs.
#
#   powershell -ExecutionPolicy Bypass -File Set-LockKey.ps1 -Sid S-1-5-21-...           Win+L free (next layout)
#   powershell -ExecutionPolicy Bypass -File Set-LockKey.ps1 -Sid S-1-5-21-... -Restore  Win+L locks again
param([Parameter(Mandatory = $true)][string]$Sid, [switch]$Restore)
$ErrorActionPreference = 'Stop'
$path = "$Sid\Software\Microsoft\Windows\CurrentVersion\Policies\System"
$users = [Microsoft.Win32.Registry]::Users
if ($Restore) {
    $key = $users.OpenSubKey($path, $true)
    if ($key) { $key.DeleteValue('DisableLockWorkstation', $false); $key.Close() }
} else {
    $key = $users.CreateSubKey($path)
    $key.SetValue('DisableLockWorkstation', 1, [Microsoft.Win32.RegistryValueKind]::DWord)
    $key.Close()
}
