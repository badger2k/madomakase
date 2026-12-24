# Grant-BrowserPolicyAccess.ps1 - run elevated (the installer does this with a UAC prompt, only with -BrowserTheme).
#
# Chromium-based browsers read their theme colour from the BrowserThemeColor policy, like Omarchy does on Linux.
# Windows only lets administrators write policy keys, even the per-user ones under HKCU\Software\Policies: that is
# a protection, because policies can also force-install extensions, set a proxy or switch off Safe Browsing.
#
# Theming needs the user to write one value there, so this gives the user the narrowest access that allows it:
# read the key and set values in it. No new subkeys (list policies such as ExtensionInstallForcelist are subkeys),
# no permission changes, nothing inherited. A program running as the user could still set value policies in these
# keys; that is the price of browser theming, which is why it is opt-in.
#
#   powershell -ExecutionPolicy Bypass -File Grant-BrowserPolicyAccess.ps1 -Sid S-1-5-21-...           grant
#   powershell -ExecutionPolicy Bypass -File Grant-BrowserPolicyAccess.ps1 -Sid S-1-5-21-... -Revoke   undo: the
#       user's access is removed (admin-only again) and the BrowserThemeColor value deleted
param([Parameter(Mandatory = $true)][string]$Sid, [switch]$Revoke)
$ErrorActionPreference = 'Stop'

# vendor policy keys: Chrome, Brave + Brave Origin (shared key), Chromium builds (Helium reads this
# too), Helium's own branding
$keys = 'Google\Chrome', 'BraveSoftware\Brave', 'Chromium', 'imput\Helium'

$account = New-Object System.Security.Principal.SecurityIdentifier $Sid
$users = [Microsoft.Win32.Registry]::Users
foreach ($k in $keys) {
    $path = "$Sid\Software\Policies\$k"
    if ($Revoke) {
        $key = $users.OpenSubKey($path, $true)
        if (-not $key) { continue }
        $acl = $key.GetAccessControl()
        $acl.PurgeAccessRules($account)                       # every rule for this user, also the old FullControl one
        $key.SetAccessControl($acl)
        if ($key.GetValue('BrowserThemeColor') -ne $null) { $key.DeleteValue('BrowserThemeColor') }
        $empty = -not $key.ValueCount -and -not $key.SubKeyCount
        $key.Close()
        # made for this and empty now: away with it, and with the maker's key above it
        foreach ($e in $path, (Split-Path $path)) {
            if (-not $empty -or $e -eq "$Sid\Software\Policies") { break }
            $users.DeleteSubKey($e, $false)
            $above = $users.OpenSubKey((Split-Path $e))
            if (-not $above) { break }
            $empty = -not $above.ValueCount -and -not $above.SubKeyCount
            $above.Close()
        }
        Write-Host "  admin-only again: HKCU\Software\Policies\$k"
        continue
    }
    $key = $users.CreateSubKey($path)
    $acl = $key.GetAccessControl()
    $acl.PurgeAccessRules($account)                           # replaces a broader grant from an older version
    $rights = [System.Security.AccessControl.RegistryRights]'ReadKey, SetValue'
    $rule = New-Object System.Security.AccessControl.RegistryAccessRule($account, $rights, 'None', 'None', 'Allow')
    $acl.AddAccessRule($rule)
    $key.SetAccessControl($acl)
    $key.Close()
    Write-Host "  theme colour may be set: HKCU\Software\Policies\$k"
}
