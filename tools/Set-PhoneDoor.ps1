# Set-PhoneDoor.ps1 - run elevated (Settings > AI > Phones does this with a UAC prompt, when it is switched on for the first time; Phones.cs).
#
# The user's phones may ask the AI in the sandbox of this PC, over https on port 5235. Who answers there is MadomakaseHelper, with the user's
# normal rights and only while that is switched on (PhoneDoor.cs). This only prepares the way.
#   -Install   the certificate, the address and the rule for the firewall; a certificate that is here already stays, so that the phones stay
#              connected.  -Names: addresses of this PC for the certificate
#   -Remove    takes all of it away again
#
# - Windows itself (http.sys) does the network and the encryption. Only this user's programs may listen at that address.
# - The key of the certificate is made here and cannot be taken out of Windows' store. The certificate cannot sign others.
# - The firewall lets in the home network and a VPN only, and only where Windows calls the network private.
# HKLM\SOFTWARE\madomakase: PhoneDoor = the version that is here, PhoneDoorCert = the SHA-256 of its certificate, PhoneDoorError = what went
# wrong the last time.
param([Parameter(Mandatory = $true)][ValidatePattern('^S-1-[0-9-]+$')][string]$Sid, [switch]$Install, [switch]$Remove, [string]$Names)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$env:PSModulePath = "$PSHOME\Modules"                            # Windows' own commands, none from a folder of the user
Import-Module Microsoft.PowerShell.Security                      # the drive Cert:

$Version = '1'
$rule = 'Madomakase phones (home network and VPN)'
$subject = 'CN=Madomakase phones'
$port = 5235
$url = "https://+:$port/"
$app = '{5b0f2c0e-6d0c-4a7e-9a53-2f1c7a1f5235}'
$state = 'HKLM:\SOFTWARE\madomakase'
$netsh = "$([Environment]::GetFolderPath('System'))\netsh.exe"

function Set-State([string]$Name, [string]$Value) {
    if (-not (Test-Path $state)) { New-Item $state | Out-Null }
    Set-ItemProperty $state -Name $Name -Value $Value -Type String
}
function Clear-State([string[]]$Name) {
    if (-not (Test-Path $state)) { return }
    foreach ($n in $Name) { Remove-ItemProperty $state -Name $n -ErrorAction SilentlyContinue }
    $k = Get-Item $state
    if (-not $k.ValueCount -and -not $k.SubKeyCount) { Remove-Item $state }
}
function Get-Hash($Certificate) { ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($Certificate.RawData)) -replace '-').ToLowerInvariant() }
function Get-Ours([int]$Days = 30) {
    $was = (Get-ItemProperty $state -ErrorAction SilentlyContinue).PhoneDoorCert
    Get-ChildItem Cert:\LocalMachine\My | Where-Object { $was -and $_.Subject -eq $subject -and (Get-Hash $_) -eq $was -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date).AddDays($Days) } | Select-Object -First 1
}
function Clear-Address {
    # nothing there: netsh says so and nobody needs to know
    & $netsh http delete sslcert "ipport=0.0.0.0:$port" | Out-Null
    & $netsh http delete urlacl "url=$url" | Out-Null
}

function Install-Door {
    $address = @('127.0.0.1') + @($Names -split ',' | Where-Object { $_ })
    foreach ($a in $address) { if ($a -notmatch '\A\d{1,3}(\.\d{1,3}){3}\z') { throw 'That is no address.' } }
    $was = [bool](Get-ItemProperty $state -ErrorAction SilentlyContinue).PhoneDoor
    if (-not $was -and (Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue)) { throw "Another program on this PC already uses port $port." }
    try {
        $c = Get-Ours
        if (-not $c) {
            $more = @($address | Select-Object -Unique | ForEach-Object { "IPAddress=$_" }) + 'DNS=localhost'
            if ([Environment]::MachineName -match '^[A-Za-z0-9-]+$') { $more += "DNS=$([Environment]::MachineName)" }
            $c = New-SelfSignedCertificate -Subject $subject -CertStoreLocation Cert:\LocalMachine\My -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 -KeyExportPolicy NonExportable `
                -KeyUsage DigitalSignature, KeyEncipherment -NotAfter (Get-Date).AddYears(10) -TextExtension @("2.5.29.17={text}$($more -join '&')", '2.5.29.37={text}1.3.6.1.5.5.7.3.1', '2.5.29.19={text}CA=FALSE')
        }
        Set-State 'PhoneDoorCert' (Get-Hash $c)
        Clear-Address
        # TLS 1.2 and newer only. A Windows that does not know the switch yet (before 1809) takes it without
        $bind = 'http', 'add', 'sslcert', "ipport=0.0.0.0:$port", "certhash=$($c.Thumbprint)", "appid=$app", 'certstorename=MY'
        & $netsh $bind 'disablelegacytls=enable' | Out-Null
        if ($LASTEXITCODE) { & $netsh $bind | Out-Null }
        if ($LASTEXITCODE) { throw 'Windows did not take the certificate.' }
        & $netsh http add urlacl "url=$url" "sddl=D:(A;;GX;;;$Sid)" | Out-Null
        if ($LASTEXITCODE) { throw 'Windows did not reserve the address.' }
        # 100.64.0.0/10 is what Tailscale uses, only where it is on this PC. The program is Windows' own (http.sys)
        $from = @('10.0.0.0/8', '172.16.0.0/12', '192.168.0.0/16')
        if ($address -match '^100\.(6[4-9]|[7-9]\d|1[01]\d|12[0-7])\.') { $from += '100.64.0.0/10' }
        Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue | Remove-NetFirewallRule
        New-NetFirewallRule -DisplayName $rule -Direction Inbound -Action Allow -Protocol TCP -LocalPort $port -Program System -Profile Private, Domain -RemoteAddress $from | Out-Null
    }
    catch { $why = $_; if (-not $was) { Remove-Door }; throw $why }
    Set-State 'PhoneDoor' $Version
}

function Remove-Door {
    Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue | Remove-NetFirewallRule
    Clear-Address
    $c = Get-Ours -Days -100000
    if ($c) { Remove-Item -LiteralPath "Cert:\LocalMachine\My\$($c.Thumbprint)" -DeleteKey }
    Clear-State 'PhoneDoor', 'PhoneDoorCert', 'PhoneDoorError'
}

try {
    if ($Remove) { Remove-Door; return }
    if ($Install) { Install-Door }
    Clear-State 'PhoneDoorError'
}
catch { try { Set-State 'PhoneDoorError' $_.Exception.Message } catch { }; throw }
