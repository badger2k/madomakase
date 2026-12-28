# Set-TaskServer.ps1 - run elevated (Settings > Sync Devices does this with a UAC prompt, after a click on "Install"; TaskServer.cs).
#
# A small server on this PC for the lists of tasks: Radicale (free, open source) with a Python of its own, over https on port 5232.
#   -Install   puts it there, or a newer version over an older one; lists, password and certificate of an older one stay
#              -Folder: where the files below were fetched to, -Login: the line for its list of users, with the password as a hash,
#              -Names: addresses of this PC for the certificate
#   -Password  only another password (-Login)
#   -Restart   ends it and starts it again
#   -Remove    takes everything away again, also the lists on it. The devices keep theirs
#
# - Only administrators can change the program (Program Files) and its settings (ProgramData). It runs as LocalService: an account
#   of Windows with few rights, which cannot see the user's files.
# - The files come from a folder of the user, so each is read once and compared with its checksum below, which came with
#   madomakase, and unpacked from memory. This list is the only one: TaskServer.cs reads the addresses here, too.
# - The key of the certificate is made here and stays here. The certificate cannot sign others.
# - The firewall lets in the home network and a VPN only, and only where Windows calls the network private.
# HKLM\SOFTWARE\madomakase: TaskServer = the version that is here, TaskServerCert = the SHA-256 of its certificate, TaskServerError = what
# went wrong the last time. Radicale that somebody installed himself has other folders and is never touched.
param([Parameter(Mandatory = $true)][ValidatePattern('^S-1-[0-9-]+$')][string]$Sid,
    [switch]$Install, [switch]$Password, [switch]$Restart, [switch]$Remove, [string]$Folder, [string]$Login, [string]$Names)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$env:PSModulePath = "$PSHOME\Modules"                            # Windows' own commands, none from a folder of the user

# version of the whole, then file | SHA-256 | size | address
$Version = '3.9.4-1'
$Parts = @'
python-3.14.11-embed-amd64.zip | 52b9775fe08eb7344068fb2ea161482cd78fdccbbe921603271cd60aaaec5964 | 12663205 | https://www.python.org/ftp/python/3.14.11/python-3.14.11-embed-amd64.zip
radicale-3.9.4-py3-none-any.whl | 876d71495ce62b0ec87a547285a95571b814d5b3f693eb1c341dfdfc3878b36d | 357211 | https://files.pythonhosted.org/packages/9c/43/45eafb3a58b7243f42c48025b62c48b733bef5fef0a8c9e66dd620ff15d1/radicale-3.9.4-py3-none-any.whl
cheroot-11.1.2-py3-none-any.whl | 0f6c0ba05c00fbc869fb46b1de4ec2384e1d85418ae963d3bc10ae83b688dbfa | 109248 | https://files.pythonhosted.org/packages/41/99/af65511a10c4212438ac52bc5e45e486e7a04d292201ad84dfd9208fe9a8/cheroot-11.1.2-py3-none-any.whl
defusedxml-0.7.1-py2.py3-none-any.whl | a352e7e428770286cc899e2542b6cdaedb2b4953ff269a210103ec58f6198a61 | 25604 | https://files.pythonhosted.org/packages/07/6c/aa3f2f849e01cb6a001cd8554a88d4c77c5c1a31c95bdf1cf9301e6d9ef4/defusedxml-0.7.1-py2.py3-none-any.whl
jaraco_functools-4.6.0-py3-none-any.whl | 99e3dc0060c5cbe8fcd1cdb36258e2a65ca40f1566b2033b12abb1bb44dd3c30 | 11677 | https://files.pythonhosted.org/packages/02/36/ecc85bc96c273dc8a11273ed4782272975e6338d4a3e9228621175edf0e3/jaraco_functools-4.6.0-py3-none-any.whl
more_itertools-11.2.1-py3-none-any.whl | 35a7377edd1dd6608dcb2cdf534ded55ea32d49448875ad042cd3f879fb1ded0 | 74405 | https://files.pythonhosted.org/packages/5d/57/3c4b1c6f2e0cc29ba023802458ea3d2a996f87085559e4a5f2192d549532/more_itertools-11.2.1-py3-none-any.whl
passlib-1.9.6-py3-none-any.whl | 6eb8d453f04020d45c0e3c8004e9a9d3ee3a95a20a4f228cd0ad4ef8f4f04084 | 307305 | https://files.pythonhosted.org/packages/58/ad/cf298368ab5746a49777b1e398010302fd9f360cd542ac74f4ed7e7fedcd/passlib-1.9.6-py3-none-any.whl
python_dateutil-4.0.0-py3-none-any.whl | a5e246f79eb80475e691bf93862cead98decd8a498cf53ba0516fcdc0f50dc1c | 92853 | https://files.pythonhosted.org/packages/2f/a9/52b89563d154433d79b51ed1eb4842bf7334cb2696891a7fe135618853d7/python_dateutil-4.0.0-py3-none-any.whl
pytz-2026.6-py2.py3-none-any.whl | 7fed3fee8fd6bd4a2b7b75a8d56021d0624127bf69bd5691f115db929ac570b3 | 506321 | https://files.pythonhosted.org/packages/b6/25/564f3fc5b70c1398d706c51f2b1470d0ea0b1b2f96fee67877b6f5bdf3b6/pytz-2026.6-py2.py3-none-any.whl
six-1.17.0-py2.py3-none-any.whl | 4721f391ed90541fddacab5acf947aa0d3dc7d27b2e1e8eda2be8970586c3274 | 11050 | https://files.pythonhosted.org/packages/b7/ce/149a00dd41f10bc29e5921b496af8b574d8413afcd5e30dfa0ed46c2cc5e/six-1.17.0-py2.py3-none-any.whl
tzdata-2026.6-py2.py3-none-any.whl | 0a10eec6e13ef16b627fabed9a5f2ba61a62b1c67f327305f4e7e412a70b4aec | 348210 | https://files.pythonhosted.org/packages/0a/66/9a06c2227fedfd4919f0eaaa8b94377d9730882a7e4f95823c9a331ab5e1/tzdata-2026.6-py2.py3-none-any.whl
vobject-0.9.13-py2.py3-none-any.whl | 63cf3d8ff8b8b59ade359006009e9de40b8bc8cc622b2187f4f08e0909b7ddde | 56504 | https://files.pythonhosted.org/packages/d2/61/3157f8881e8508f7254d45cc373907b369fda25e302e5a26b61da0494b9f/vobject-0.9.13-py2.py3-none-any.whl
'@

# not the variables of these names: a user can have some of their own
$to = "$([Environment]::GetFolderPath('ProgramFiles'))\MadomakaseTasks"
$own = "$([Environment]::GetFolderPath('CommonApplicationData'))\MadomakaseTasks"
$task = 'Madomakase Tasks server'
$rule = 'Madomakase Tasks server (home network and VPN)'
$port = 5232
$state = 'HKLM:\SOFTWARE\madomakase'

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
function New-Acl([string]$Sddl) { $a = New-Object Security.AccessControl.DirectorySecurity; $a.SetSecurityDescriptorSddlForm($Sddl); $a }
function Get-Ours { Get-Process pythonw -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$to\*" -or $_.Path -like "$to.old\*" } }
function Stop-Server {
    Stop-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue
    Get-Ours | Stop-Process -Force -ErrorAction SilentlyContinue
    for ($i = 0; $i -lt 50 -and (Get-Ours); $i++) { Start-Sleep -Milliseconds 100 }
}
function Get-Listener { Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue | Select-Object -First 1 }
function Start-Server {
    Start-ScheduledTask -TaskName $task
    for ($i = 0; $i -lt 100 -and -not (Get-Listener); $i++) { Start-Sleep -Milliseconds 200 }
    if (-not (Get-Listener)) { throw 'The server does not start. What it says is in ' + "$own\log\log.txt" }
}

# ---------------------------------------------------------------- the certificate
# Windows PowerShell can make one, but not write its key as Python wants it (PKCS#1 in PEM): a few lines of DER
function Join-Der([byte]$Tag, [byte[]]$Body) {
    $n = $Body.Length
    [byte[]]$size = if ($n -lt 128) { $n } elseif ($n -lt 256) { 0x81, $n } else { 0x82, ($n -shr 8), ($n -band 255) }
    , [byte[]](@($Tag) + $size + $Body)
}
function Join-Number([byte[]]$b) {
    $i = 0; while ($i -lt $b.Length - 1 -and $b[$i] -eq 0) { $i++ }
    $b = [byte[]]$b[$i..($b.Length - 1)]
    if ($b[0] -ge 128) { $b = [byte[]](@(0) + $b) }
    , (Join-Der 2 $b)
}
function Get-Pem([string]$Kind, [byte[]]$b) { "-----BEGIN $Kind-----`n" + ([Convert]::ToBase64String($b) -replace '(.{64})(?=.)', "`$1`n") + "`n-----END $Kind-----`n" }
function New-Certificate([string[]]$Address) {
    $x = 'Security.Cryptography.X509Certificates'
    $rsa = New-Object Security.Cryptography.RSACng 3072
    $r = New-Object "$x.CertificateRequest" 'CN=Madomakase Tasks', $rsa, ([Security.Cryptography.HashAlgorithmName]::SHA256), ([Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $n = New-Object "$x.SubjectAlternativeNameBuilder"
    foreach ($a in $Address) { $n.AddIpAddress([Net.IPAddress]::Parse($a)) }
    $n.AddDnsName('localhost')
    if ($env:COMPUTERNAME -match '^[A-Za-z0-9-]+$') { $n.AddDnsName($env:COMPUTERNAME) }
    $use = New-Object Security.Cryptography.OidCollection
    [void]$use.Add((New-Object Security.Cryptography.Oid '1.3.6.1.5.5.7.3.1'))
    $r.CertificateExtensions.Add((New-Object "$x.X509BasicConstraintsExtension" $false, $false, 0, $true))
    $r.CertificateExtensions.Add((New-Object "$x.X509KeyUsageExtension" ([Security.Cryptography.X509Certificates.X509KeyUsageFlags]'DigitalSignature, KeyEncipherment'), $true))
    $r.CertificateExtensions.Add((New-Object "$x.X509EnhancedKeyUsageExtension" $use, $false))
    $r.CertificateExtensions.Add($n.Build())
    $now = [DateTimeOffset]::UtcNow
    $c = $r.CreateSelfSigned($now.AddDays(-1), $now.AddYears(10))
    $k = $rsa.ExportParameters($true)
    $der = Join-Der 0x30 ([byte[]]((Join-Number @(0)) + (Join-Number $k.Modulus) + (Join-Number $k.Exponent) + (Join-Number $k.D) + (Join-Number $k.P) + (Join-Number $k.Q) + (Join-Number $k.DP) + (Join-Number $k.DQ) + (Join-Number $k.InverseQ)))
    @{ cert = Get-Pem 'CERTIFICATE' $c.RawData; key = Get-Pem 'RSA PRIVATE KEY' $der }
}
function Get-CertHash {
    $b = [Convert]::FromBase64String(([IO.File]::ReadAllText("$own\cert.pem") -replace '-----[A-Z ]+-----|\s'))
    ([BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash($b)) -replace '-').ToLowerInvariant()
}

# ---------------------------------------------------------------- the files
function Read-Parts {
    $sha = [Security.Cryptography.SHA256]::Create()
    foreach ($l in $Parts -split "`r?`n" | Where-Object { $_.Trim() }) {
        $name, $hash, $null = $l -split '\s*\|\s*'
        $b = [IO.File]::ReadAllBytes((Join-Path $Folder $name))
        if (([BitConverter]::ToString($sha.ComputeHash($b)) -replace '-') -ne $hash) { throw "$name is damaged or was changed." }
        @{ name = $name; bytes = $b }
    }
}
function Expand-Part([byte[]]$Bytes, [string]$Dir) {
    $z = New-Object IO.Compression.ZipArchive (New-Object IO.MemoryStream (, $Bytes))
    try {
        foreach ($e in $z.Entries) {
            if ($e.Name -eq '' -or $e.FullName -match '(^|/)\.\.(/|$)|[:\\]|^/') { continue }
            $path = Join-Path $Dir ($e.FullName -replace '/', '\')
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
            $s = $e.Open(); $f = [IO.File]::Create($path)
            try { $s.CopyTo($f) } finally { $f.Dispose(); $s.Dispose() }
        }
    } finally { $z.Dispose() }
}

$Start = @'
# Starts Radicale without a window. What it says goes into log.txt next to its settings.
import os, sys
config = sys.argv[1]
log = os.path.join(os.path.dirname(config), "log", "log.txt")
if os.path.exists(log) and os.path.getsize(log) > 1000000:
    os.replace(log, log + ".old")
sys.stdout = sys.stderr = open(log, "a", encoding="utf-8", buffering=1)
sys.argv = ["radicale", "--config", config]
from radicale.__main__ import run
run()
'@

function Install-Server {
    $new = -not (Test-Path "$own\users")
    if ($new -and -not $Login) { throw 'There is no password for the server.' }
    if ($Login -and $Login -notmatch '\Atasks:\$6\$[./0-9A-Za-z]{1,16}\$[./0-9A-Za-z]{86}\z') { throw 'That is no line for the list of users.' }
    $address = @('127.0.0.1') + @($Names -split ',' | Where-Object { $_ })
    foreach ($a in $address) { if ($a -notmatch '\A\d{1,3}(\.\d{1,3}){3}\z') { throw 'That is no address.' } }
    $files = @(Read-Parts)
    Stop-Server
    if (Get-Listener) { throw 'Another program on this PC already uses port 5232.' }

    # Everybody may make folders in ProgramData: one that was there before us could belong to somebody else
    if (Test-Path -LiteralPath $own) {
        $who = (Get-Acl -LiteralPath $own).GetOwner([Security.Principal.SecurityIdentifier]).Value
        if ($who -notin 'S-1-5-32-544', 'S-1-5-18' -or (Get-Item -LiteralPath $own -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "$own is there already and is not madomakase's." }
    }
    else { [void][IO.Directory]::CreateDirectory($own, (New-Acl 'O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;LS)')) }
    foreach ($d in 'data', 'log') { if (-not (Test-Path "$own\$d")) { [void][IO.Directory]::CreateDirectory("$own\$d", (New-Acl 'O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1301bf;;;LS)')) } }

    # the program: beside the old one first, which comes back if something fails
    Remove-Item -LiteralPath "$to.old" -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $to) { Move-Item -LiteralPath $to "$to.old" }
    try {
        Add-Type -AssemblyName System.IO.Compression
        [void][IO.Directory]::CreateDirectory($to)
        foreach ($f in $files) { Expand-Part $f.bytes $(if ($f.name -like 'python-*.zip') { "$to\python" } else { "$to\site" }) }
        # its Python looks nowhere else: not in the folder of whoever starts it, not in the registry
        $pth = @(Get-ChildItem "$to\python\python*._pth")[0]
        [IO.File]::WriteAllText($pth.FullName, "$($pth.BaseName).zip`r`n.`r`n..\site`r`n")
        [IO.File]::WriteAllText("$to\run.py", $Start)
        $config = "[server]", "type = cheroot", "hosts = 0.0.0.0:$port", "ssl = True", "certificate = $own\cert.pem", "key = $own\key.pem", "max_connections = 20", "",
            "[auth]", "type = htpasswd", "htpasswd_filename = $own\users", "htpasswd_encryption = sha512", "delay = 2", "", "[rights]", "type = owner_only", "",
            "[storage]", "filesystem_folder = $own\data", "", "[web]", "type = none", "", "[logging]", "level = warning", ""
        [IO.File]::WriteAllText("$own\config", ($config -join "`n"))
        if ($Login) { [IO.File]::WriteAllText("$own\users", "$Login`n") }
        if (-not (Test-Path "$own\cert.pem") -or -not (Test-Path "$own\key.pem")) {
            $c = New-Certificate ($address | Select-Object -Unique)
            [IO.File]::WriteAllText("$own\key.pem", $c.key); [IO.File]::WriteAllText("$own\cert.pem", $c.cert)
        }

        $a = New-ScheduledTaskAction -Execute "$to\python\pythonw.exe" -Argument "`"$to\run.py`" `"$own\config`"" -WorkingDirectory $to
        $w = New-ScheduledTaskTrigger -AtStartup
        $p = New-ScheduledTaskPrincipal -UserId 'S-1-5-19' -LogonType ServiceAccount -RunLevel Limited
        $o = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -RestartCount 5 -RestartInterval (New-TimeSpan -Minutes 1) -MultipleInstances IgnoreNew
        Register-ScheduledTask -TaskName $task -Description 'The lists of tasks for your other devices (Settings > Sync Devices)' -Action $a -Trigger $w -Principal $p -Settings $o -Force | Out-Null

        # 100.64.0.0/10 is what Tailscale uses, only where it is on this PC
        $from = @('10.0.0.0/8', '172.16.0.0/12', '192.168.0.0/16')
        if ($address -match '^100\.(6[4-9]|[7-9]\d|1[01]\d|12[0-7])\.') { $from += '100.64.0.0/10' }
        Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue | Remove-NetFirewallRule
        New-NetFirewallRule -DisplayName $rule -Direction Inbound -Action Allow -Protocol TCP -LocalPort $port -Program "$to\python\pythonw.exe" -Profile Private, Domain -RemoteAddress $from | Out-Null
        Start-Server
    }
    catch {
        $why = $_
        Stop-Server
        Remove-Item -LiteralPath $to -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path -LiteralPath "$to.old") { Move-Item -LiteralPath "$to.old" $to; Start-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue }
        elseif ($new) { Remove-Server }
        throw $why
    }
    Remove-Item -LiteralPath "$to.old" -Recurse -Force -ErrorAction SilentlyContinue
    Set-State 'TaskServer' $Version
    Set-State 'TaskServerCert' (Get-CertHash)
}

function Remove-Server {
    Stop-Server
    Unregister-ScheduledTask -TaskName $task -Confirm:$false -ErrorAction SilentlyContinue
    Get-NetFirewallRule -DisplayName $rule -ErrorAction SilentlyContinue | Remove-NetFirewallRule
    foreach ($d in $to, "$to.old", $own) { if (Test-Path -LiteralPath $d) { Remove-Item -LiteralPath $d -Recurse -Force } }
    Clear-State 'TaskServer', 'TaskServerCert', 'TaskServerError'
}

try {
    if ($Remove) { Remove-Server; return }
    if ($Install) { Install-Server }
    elseif ($Password) {
        if (-not (Test-Path "$own\users") -or $Login -notmatch '\Atasks:\$6\$[./0-9A-Za-z]{1,16}\$[./0-9A-Za-z]{86}\z') { throw 'The password could not be changed.' }
        [IO.File]::WriteAllText("$own\users", "$Login`n")
        Stop-Server; Start-Server
    }
    elseif ($Restart) { Stop-Server; Start-Server }
    Clear-State 'TaskServerError'
}
catch { try { Set-State 'TaskServerError' $_.Exception.Message } catch { }; throw }
