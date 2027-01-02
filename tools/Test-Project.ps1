# Test-Project.ps1 - checks the project itself: does everything build, is every file where it belongs, are the rules kept?
# Run it before a commit; Build-Release.ps1 runs it too and stops when something is wrong. Changes nothing, starts nothing.
#
#   powershell -ExecutionPolicy Bypass -File tools\Test-Project.ps1
#
# Whether an installation works is checked elsewhere: Settings > Health.
$ErrorActionPreference = 'Stop'
$Root = Split-Path $PSScriptRoot -Parent
$script:Problems = 0
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('madomakase-test-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $tmp | Out-Null

# $Check returns a line for each problem
function Test([string]$Name, [scriptblock]$Check) {
    try { $found = @(& $Check | Where-Object { $_ }) } catch { $found = @("the check itself failed: $($_.Exception.Message)") }
    if (-not $found) { Write-Host "ok       $Name" -ForegroundColor DarkGray; return }
    $script:Problems += $found.Count
    Write-Host "PROBLEM  $Name" -ForegroundColor Red
    $found | ForEach-Object { Write-Host "           $_" }
}
function Read-File([string]$Path) { [IO.File]::ReadAllText((Join-Path $Root $Path), [Text.Encoding]::UTF8) }

# files of the repository, also new ones that are not committed yet
$files = @(git -C $Root ls-files --cached --others --exclude-standard | Where-Object { Test-Path (Join-Path $Root $_) })
$texts = @($files | Where-Object { $_ -match '\.(cs|ps1|cmd|qml|json|yaml|tpl|txt|md|css)$' -and $_ -notmatch '^backlog\.md$' })
$source = @($files | Where-Object { $_ -match '^tools/.*\.cs$' })
$scripts = @($files | Where-Object { $_ -match '\.ps1$' })

# the lists in install.ps1: what the helper and the settings are built from
$install = Read-File 'install.ps1'
$lists = @([regex]::Matches($install.Substring($install.IndexOf('Install-Helper $Root')), "\(('[^)]*\.cs'[^)]*)\)") | Select-Object -First 2 |
    ForEach-Object { , @([regex]::Matches($_.Groups[1].Value, "'([^']+)'") | ForEach-Object { $_.Groups[1].Value }) })

# all compilers at once; their results are read below
$script:Builds = @{}
function Start-Build([string]$Name, [string[]]$Files, [string]$Main, [string]$More) {
    $refs = 'System.Windows.Forms', 'System.Drawing', 'System.Web.Extensions', 'System.Core', 'Microsoft.CSharp', 'System.Management', 'System.IO.Compression', 'System.IO.Compression.FileSystem', 'System.ServiceProcess' | ForEach-Object { "/r:$_.dll" }
    @('/nologo', '/target:winexe', '/optimize+', '/nowarn:108,114') + @(if ($Main) { $Main }) + $refs + "`"/out:$tmp\$Name.exe`"" + @($Files | ForEach-Object { "`"$Root\tools\$_`"" }) + @(if ($More) { "`"$More`"" }) | Set-Content "$tmp\$Name.rsp" -Encoding UTF8
    $p = Start-Process "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" "`"@$tmp\$Name.rsp`"" -PassThru -WindowStyle Hidden -RedirectStandardOutput "$tmp\$Name.txt"
    [void]$p.Handle                                                            # else its exit code is not known afterwards
    $script:Builds[$Name] = $p
}
function Get-Build([string]$Name) {
    $script:Builds[$Name].WaitForExit()
    if ($script:Builds[$Name].ExitCode) { @("$Name does not build") + @(Get-Content "$tmp\$Name.txt" | Where-Object { $_ -match 'error' } | Select-Object -First 5) }
}
if ($lists.Count -eq 2) { Start-Build 'MadomakaseHelper' $lists[0]; Start-Build 'MadomakaseSettings' $lists[1] }
$command = @([regex]::Matches([regex]::Match((Read-File 'setup/Steps.ps1'), '(?m)^\$CommandFiles = .*').Value, "'([^']+)'") | ForEach-Object { $_.Groups[1].Value })          # mado: with those of Settings
if ($lists.Count -eq 2) { Start-Build 'mado' ($lists[1] + $command) '/main:Mado' }
foreach ($one in 'MadomakaseThemes', 'Setup') { Start-Build $one "$one.cs" }
Start-Build 'VirtToggle' 'VirtToggle.cs', 'Elevated.cs', 'Trusted.cs'
# what the code does (tests/Behaviour.cs): all of the helper, but its settings are in the folder for the test
if ($lists.Count -eq 2) {
    $real = 'Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MadomakaseHelper", "settings.json"'
    $json = Read-File 'tools/Json.cs'
    if ($json.Contains($real)) {
        [IO.File]::WriteAllText("$tmp\Json.cs", $json.Replace($real, 'Environment.GetEnvironmentVariable("MADO_TEST"), "MadomakaseHelper", "settings.json"'))
        Start-Build 'Behaviour' (@($lists[0] | Where-Object { $_ -ne 'Json.cs' }) + '..\tests\Behaviour.cs') '/main:Behaviour' "$tmp\Json.cs"
        # and the pages of Settings, filled without showing them (tests/Pages.cs)
        Start-Build 'Pages' (@($lists[1] + $command | Where-Object { $_ -ne 'Json.cs' }) + '..\tests\Pages.cs') '/main:Pages' "$tmp\Json.cs"
    }
}
# built with the files of Flow Launcher, as in Install-FlowPlugin: only where that is installed
$flowApp = Get-ChildItem "$env:LOCALAPPDATA\FlowLauncher" -Directory -Filter 'app-*' -ErrorAction SilentlyContinue | Sort-Object { try { [version]($_.Name -replace '^app-|-.*$', '') } catch { [version]'0.0' } } | Select-Object -Last 1
$flowRefs = @([regex]::Match((Read-File 'setup/Steps.ps1'), "'System\.Private\.CoreLib'[^|]*").Value -split ',' | ForEach-Object { $_.Trim(" '") })
Test 'The lists in install.ps1 are found' { if ($lists.Count -ne 2) { 'not found' } }
foreach ($one in @($script:Builds.Keys)) { Test "$one builds" { Get-Build $one } }

if ($flowApp) {
    Test 'FlowPlugin builds' {
        $out = & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /noconfig /nostdlib /target:library ($flowRefs | ForEach-Object { "/r:$($flowApp.FullName)\$_.dll" }) "/out:$tmp\FlowPlugin.dll" "$Root\tools\FlowPlugin.cs" "$Root\tools\FlowDock.cs"
        if ($LASTEXITCODE) { 'FlowPlugin does not build'; $out | Select-Object -First 5 }
    }
} else { Write-Host 'skipped  FlowPlugin builds: Flow Launcher is not installed here' -ForegroundColor Yellow }

Test 'C# files: ASCII only, all of them used' {
    $used = $install + (Read-File 'setup/Steps.ps1') + (Read-File 'tools/Build-Release.ps1')
    foreach ($f in $source) {
        if ((Read-File $f) -match '[^\x00-\x7F]') { "$f has other characters than ASCII" }
        if ($used -notmatch "(?<![\w])$([regex]::Escape((Split-Path $f -Leaf)))") { "$f is not in the lists in install.ps1" }
    }
}
# What is not public yet is not advertised either (the switch: mado phone on), and nothing here may count what people do
Test 'the documents say nothing about the app for phones, and nothing collects usage data' {
    foreach ($f in @('README.md') + @($files | Where-Object { $_ -like 'docs/*.md' })) {
        if ((Read-File $f) -match 'madomakase-app|madomakase for Android|app of madomakase|mado phone|port 5235') { "$f mentions it: $($Matches[0])" }
    }
    foreach ($f in $files | Where-Object { $_ -match '\.(cs|ps1|qml|js|py|json|yaml|bat)$' -and $_ -ne 'tools/Test-Project.ps1' }) {
        if ((Read-File $f) -match '(?i)google-analytics|googletagmanager|applicationinsights|sentry\.io|segment\.(io|com)|mixpanel|posthog|statsig|amplitude\.com|matomo|plausible\.io|bugsnag|datadoghq|crashlytics') { "$f knows a service that collects data: $($Matches[0])" }
    }
}

# What tools/Trusted.cs is for. A program without its folder is looked for in the current folder first; PowerShell takes curly quotes for
# straight ones; the encryption and the places that go online are few, and are to stay so.
. ([scriptblock]::Create([regex]::Match((Read-File 'setup/Common.ps1'), '(?m)^function Get-Quoted.*$').Value))
Test 'Programs with their folder, quoting and encryption in one place' {
    foreach ($f in $source | Where-Object { $_ -ne 'tools/Trusted.cs' }) {
        $n = 0
        foreach ($l in (Read-File $f) -split '\n') {
            $n++
            if ($l -match '^\s*//') { continue }
            if ($f -eq "tools/Own.cs" -and $l -match "^\s+new\[\] \{ @") { continue }      # its list of what others may not do
            # wt.exe: Terminals.Run, which always starts in the user's folder
            if ($l -match '(ProcessStartInfo|Process\.Start|\bRun|RunProgram)\("(?!wt\.exe)([\w-]+\.exe|powershell|pwsh|explorer|notepad|cmd|netsh|glazewm)"' -or $l -match '\bOpen\([^,]+, \w+, "[\w-]+\.exe"') { "${f}:$n starts a program without its folder" }
            if ($l -match "Replace\(`"'`", `"''`"\)") { "${f}:$n quotes for PowerShell by itself: Trusted.Quoted" }
            if ($l -match 'SecurityProtocol') { "${f}:$n sets the encryption by itself: Trusted.Encrypt" }
            if ($l -match 'ServerCertificateValidationCallback|ServerCertificateCustomValidation' -and $l.Trim() -cne 'q.ServerCertificateValidationCallback = (o, c, chain, wrong) => Known(at, c, wrong);') { "${f}:$n decides itself which certificates are good" }
            if ($l -match '\b(TcpListener|HttpListener|UdpClient|NamedPipeServerStream)\b' -and $f -ne 'tools/AiDoor.cs') { "${f}:$n waits for connections from outside" }
            if ($l -match '\b(WebClient|HttpClient)\b|WebRequest\.Create' -and $f -notin 'tools/GitHubRelease.cs', 'tools/Calendar.cs', 'tools/NetTools.cs') { "${f}:$n goes online in a new place: https only, docs/privacy.md, then add it here" }
        }
    }
    foreach ($f in 'tools/MadomakaseThemes.cs', 'tools/FlowPlugin.cs', 'tools/Trusted.cs') { if (-not (Read-File $f).Contains('[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]')) { "$f takes Windows' libraries from other folders, too" } }
    foreach ($f in 'tools/MadomakaseHelper.cs', 'tools/MadomakaseSettings.cs', 'tools/Mado.cs') { if (-not (Read-File $f).Contains('Trusted.Home();')) { "$f works in whatever folder it was started from" } }
    foreach ($f in $scripts) {
        $text = Read-File $f
        if ($f -ne 'tools/Test-Project.ps1' -and $text -match "Replace\(`"'`", `"''`"\)|-replace `"'`", `"''`"") { "$f quotes for PowerShell by itself: Get-Quoted" }
        if ($text -match '(?m)^[^#\r\n]*(Start-Process|&)\s+(powershell|explorer|notepad|cmd)(\.exe)?\s') { "$f starts a program of Windows without its folder" }
    }
}
# issue 1: started by something that Flow Launcher opened, the setup found the System.dll of .NET 9 in the current folder
if ($flowApp) {
    Test 'The setup compiles in the folder of Flow Launcher, too' {
        $try = "`$env:PSModulePath = `"`$PSHOME\Modules`"; `$ErrorActionPreference = 'Stop'; . ([scriptblock]::Create([IO.File]::ReadAllText($(Get-Quoted "$Root\setup\Common.ps1")))); Add-NativeHelpers; 'fine'"
        $s = New-Object Diagnostics.ProcessStartInfo "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe", "-NoProfile -NonInteractive -EncodedCommand $([Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($try)))"
        $s.WorkingDirectory = $flowApp.FullName; $s.UseShellExecute = $false; $s.CreateNoWindow = $true; $s.RedirectStandardOutput = $true; $s.RedirectStandardError = $true
        $p = [Diagnostics.Process]::Start($s); $rest = $p.StandardError.ReadToEndAsync(); $said = $p.StandardOutput.ReadToEnd(); $p.WaitForExit()
        if ($said.Trim() -ne 'fine') { 'it does not: see the top of setup\Common.ps1' }
    }
}

Test 'PowerShell scripts: no mistakes in the syntax, ASCII only' {
    foreach ($f in $scripts) {
        $t = $null; $e = $null
        [void][Management.Automation.Language.Parser]::ParseFile((Join-Path $Root $f), [ref]$t, [ref]$e)
        foreach ($x in $e) { "${f}:$($x.Extent.StartLineNumber) $($x.Message)" }
        if ((Read-File $f) -match '[^\x00-\x7F]') { "$f has other characters than ASCII (Windows PowerShell would misread them)" }
    }
}
# each stands for a bug or a hole that was there once
foreach ($one in @{ Name = 'Behaviour'; Title = 'What was fixed stays fixed (tests/Behaviour.cs)' }, @{ Name = 'Pages'; Title = 'Settings shows what counts now (tests/Pages.cs)' }) {
    Test $one.Title {
        $name = $one.Name
        if (-not $script:Builds.ContainsKey($name)) { 'not built: the line with the folder of settings.json in tools/Json.cs is another one' }
        elseif ($script:Builds[$name].ExitCode) { 'not built' }
        else {
            $before = $env:MADO_TEST
            try { $env:MADO_TEST = "$tmp\set-$name"; $env:MADO_ROOT = $root; $p = Start-Process "$tmp\$name.exe" "`"$tmp\set-$name`"" -PassThru -WindowStyle Hidden -RedirectStandardOutput "$tmp\said-$name.txt"; [void]$p.Handle; if (-not $p.WaitForExit(60000)) { $p.Kill(); 'not ready after a minute' } }
            finally { $env:MADO_TEST = $before; $env:MADO_ROOT = $null }
            if ($p.ExitCode) { Get-Content "$tmp\said-$name.txt" }
        }
    }
}
# the setup took one file of each folder: MadoBeside.qml never reached another PC, and sound, battery, media and Bluetooth were gone from its bar
Test 'The setup brings every file of the widgets' {
    $code = foreach ($f in 'Common', 'Steps') {
        $ast = [Management.Automation.Language.Parser]::ParseFile("$root\setup\$f.ps1", [ref]$null, [ref]$null)
        $ast.FindAll({ param($a) $a -is [Management.Automation.Language.FunctionDefinitionAst] -and $a.Name -in 'Read-Text', 'Write-Utf8File', 'Copy-Widgets' }, $false) | ForEach-Object { $_.Extent.Text }
    }
    if (-not ('ConfigMerge' -as [type])) { Add-Type -TypeDefinition (Read-File 'tools/ConfigMerge.cs') }
    & {
        function Write-Note($t) { $t }
        . ([scriptblock]::Create($code -join "`n"))
        $Utf8NoBom = New-Object Text.UTF8Encoding $false; $BarDir = "$tmp\bar"; $InstalledDir = "$tmp\installed"
        Copy-Widgets $root @{}                                # a new PC, then an update over an own change
        $own = "$BarDir\widgets\MadoIcon\MadoBeside.qml"
        if (Test-Path $own) { [IO.File]::AppendAllText($own, "// mine`n") }
        Copy-Widgets $root @{}
        if (-not (Test-Path $own) -or [IO.File]::ReadAllText($own) -notmatch '// mine') { 'a change of the user is gone after an update' }
        foreach ($q in $files -match '^yasb/widgets/') { foreach ($d in $BarDir, $InstalledDir) { if (-not (Test-Path "$d\$($q.Substring(5))")) { "$q is missing in $(Split-Path $d -Leaf)" } } }
    }
}
Test 'What was fixed stays fixed: scripts' {
    # the search path for modules begins with a folder that every program of the user can write to
    foreach ($f in 'setup/Admin.ps1', 'setup/Common.ps1', 'tools/Elevated.cs') { if ((Read-File $f) -notmatch "PSModulePath\s*=\s*\W*[`$]?PSHOME") { "$f does not keep the modules of a user away from admin rights" } }
    # "pause" ends with 0, also after a failure
    foreach ($f in $files -match '^[^/]+\.cmd$') { if ((Read-File $f) -notmatch '(?s)set code=%errorlevel%.*exit /b %code%') { "$f loses the exit code" } }
    foreach ($f in $scripts -ne 'tools/Test-Project.ps1') {
        $t = Read-File $f
        foreach ($m in [regex]::Matches($t, '(?m)^\s*(?:try \{ )?Install-Module(?![^\r\n]*-RequiredVersion)[^\r\n]*')) { "${f}: a module in whatever version is the newest" }
        if ($t -match '-LogonType\s+(S4U|Password)') { "${f}: a task of the user without their sign-in: Windows throws away their stored credentials" }
    }
    # without a terminal these modes of Gemini CLI allow everything
    foreach ($m in [regex]::Matches((Read-File 'tools/AiLaunch.cs'), 'case "gemini-cli": (?!args\.Add\("--approval-mode"\); args\.Add\("default"\);)[^\r\n]*')) { 'tools/AiLaunch.cs: Gemini CLI needs --approval-mode default' }
    if ($texts | Where-Object { $_ -match '\.manifest$|\.cs$' } | Where-Object { (Read-File $_) -match 'requireAdministrator' -and $_ -notmatch 'Setup' }) { 'a program that asks for admin rights as a whole: a checked script with Elevated.cs instead' }
}
Test 'JSON files are valid' { foreach ($f in $files -match '\.json$') { try { [void](Read-File $f | ConvertFrom-Json) } catch { "$f does not parse" } } }
Test 'The programs of the offline setup: versions, addresses, checksums' {
    $all = @((Read-File 'setup/packages.json' | ConvertFrom-Json).packages)
    $steps = Read-File 'setup/Steps.ps1'; $edition = Read-File 'setup/Edition.ps1'; $readme = Read-File 'README.md'
    foreach ($p in $all) {
        if ($p.url -notmatch '^https://' -or $p.sha256 -cnotmatch '^[0-9a-f]{64}$' -or $p.file -notmatch '^\w[\w.-]*$' -or $p.how -notin 'setup', 'msi', 'msix', 'silent', 'font') { "$($p.id): address, checksum, file or how" }
        if ($p.needs -and $all.id -notcontains $p.needs) { "$($p.id) needs $($p.needs), which is not there" }
    }
    # the setup and winget must mean the same versions
    $glaze = ($all | Where-Object { $_.id -eq 'glzr-io.glazewm' }).version; $flow = ($all | Where-Object { $_.id -eq 'Flow-Launcher.Flow-Launcher' }).version
    if (-not $edition.Contains("version = '$glaze'")) { "GlazeWM $glaze is not the version in setup/Edition.ps1" }
    if (-not $steps.Contains("{ '$flow' })")) { "Flow Launcher $flow is not the version in setup/Steps.ps1" }
    foreach ($v in $glaze, $flow) { if (-not $readme.Contains("| $v |")) { "README has another version than $v" } }
    foreach ($m in [regex]::Matches(($steps + (Read-File 'setup/Packages.ps1') + $edition), "'((?:Microsoft|DEVCOM|Flow-Launcher|glzr-io)\.[\w.+-]+)'")) {
        if ($m.Groups[1].Value -cin 'Microsoft.PowerShell', 'Microsoft.WindowsTerminal', 'DEVCOM.JetBrainsMonoNerdFont', 'Flow-Launcher.Flow-Launcher', 'glzr-io.glazewm' -and $all.id -notcontains $m.Groups[1].Value) { "$($m.Groups[1].Value) is missing in setup/packages.json" }
    }
    # a picture whose address can get another content cannot be checked later
    foreach ($m in [regex]::Matches((Read-File 'themes/themes.json'), '"(https://[^"]+)"')) { if ($m.Groups[1].Value -match '^https://raw\.' -and $m.Groups[1].Value -notmatch '^https://raw\.githubusercontent\.com/[^/]+/[^/]+/[0-9a-f]{40}/') { "no fixed commit: $($m.Groups[1].Value)" } }
}
Test 'Widgets: file, bar, Settings and default order belong together' {
    $known = @{}
    [regex]::Matches((Read-File 'tools/BarConfig.cs'), '\{ "(\w+)", "(Mado\w+)" \}') | ForEach-Object { $known[$_.Groups[1].Value] = $_.Groups[2].Value }
    $made = 'MadoTime', 'MadoDate', 'MadoTray'                                  # written by BarConfig.cs
    $folders = @(Get-ChildItem "$Root\yasb\widgets" -Directory | ForEach-Object Name)
    $layout = Read-File 'yasb/madomakase.json' | ConvertFrom-Json
    $order = @($layout.left) + @($layout.center) + @($layout.right)
    $settings = Read-File 'tools/MadomakaseSettings.cs'
    foreach ($id in $known.Keys) {
        if ($made -notcontains $known[$id] -and $folders -notcontains $known[$id]) { "$($known[$id]) has no folder in yasb/widgets" }
        if ($order -notcontains $id) { "$id is not in yasb/madomakase.json" }
        if ($settings -notmatch "new\[\] \{ `"$id`", ") { "$id is not in the list of Settings > Bar" }
    }
    foreach ($f in $folders) {
        if ($known.Values -notcontains $f -and 'MadoCalendar', 'MadoMenu', 'MadoIcon', 'MadoSharp', 'MadoPulse', 'MadoButton', 'MadoField', 'MadoSides', 'MadoVoice', 'MadoWords', 'MadoPick' -notcontains $f) {"$f is not in BarConfig.cs" }
        if (-not (Test-Path "$Root\yasb\widgets\$f\$f.qml")) { "$f\$f.qml is missing" }
        # the icon on the bar: all as large as each other and in line
        elseif ((Read-File "yasb/widgets/$f/$f.qml") -match '(?ms)^ {4}(Label|Text) \{\r?\n {8}id: icon\r?\n') { "$f draws its icon by itself: use MadoIcon" }
    }
    foreach ($id in @($layout.hidden) + $order) { if ($id -notlike 'spacer*' -and -not $known[$id]) { "yasb/madomakase.json: unknown widget $id" } }
}
# HTML in a name or a title from outside would be formatted, and could load a picture from the internet
Test 'Widgets: names and texts from outside are shown as they are' {
    foreach ($f in $files -match '\.qml$') {
        $t = Read-File $f
        foreach ($m in [regex]::Matches($t, '(?<![\w.])(?:Label|Text) \{(?>[^{}]+|\{(?<d>)|\}(?<-d>))*(?(d)(?!))\}')) {
            if ($m.Value -match 'textFormat' -or $m.Value -notmatch '(?<![\w.])text:[ \t]*([^;\r\n]*)') { continue }
            $from = $Matches[1] -replace '"(?:[^"\\]|\\.)*"' -replace '\bt\([^()]*\)'
            if ($from -match '\.(name|title|text|head|who|from|place|note|value|summary|sender|body|folder|file)\b(?!\s*(===|!==|\())') { "$(Split-Path $f -Leaf):$($t.Substring(0, $m.Index).Split("`n").Count) needs textFormat: Text.PlainText" }
        }
    }
}
# in QML an id wins over a property or function of the same name: then "name = ..." fails, and only when it is run
Test 'Widgets: no id hides a property' {
    foreach ($f in $files -match '\.qml$') {
        $t = Read-File $f
        $ids = @([regex]::Matches($t, '(?m)(?:^|[{;])[ \t]*id:[ \t]*(\w+)[ \t]*(?:;|\r?$)') | ForEach-Object { $_.Groups[1].Value })
        foreach ($m in [regex]::Matches($t, '(?m)^ {4}(?:(?:readonly|required|default) )*(?:property \S+|function|signal) (\w+)')) {
            if ($ids -ccontains $m.Groups[1].Value) { "$(Split-Path $f -Leaf): $($m.Groups[1].Value) is an id, too" }
        }
        # further in it is found only where the name stands alone: then it means the id, too
        $code = $t -replace '(?m)(?<!:)//.*$'
        foreach ($m in [regex]::Matches($t, '(?m)^ {5,}(?:(?:readonly|required|default) )*property \S+ (\w+)')) {
            $n = $m.Groups[1].Value
            if ($ids -ccontains $n -and $code -cmatch "(?m)^(?!\s*id:)[^`"\r\n]*(?<![\w.`"])$n(?![\w`"]|\s*:(?!:)|\.)") { "$(Split-Path $f -Leaf): $n is an id, too, and is used without its item" }
        }
    }
}
# Windows keeps these for itself while Win is held: a shortcut held a little longer would do nothing (Launcher.cs)
Test 'Widgets: no hotkey that Windows refuses' {
    foreach ($f in $files -match '\.(qml|cs)$') {
        if ((Read-File $f) -match '"[^"\r\n]*shift\+f(21|22|24)\b') { "$(Split-Path $f -Leaf): F$($Matches[1]) does not work while Win is held" }
    }
}
# YASB draws the sign of its own widgets as text: another size than ours, and at 125 % the number of the speaker touched it (MadoBeside.qml)
Test 'Bar: every number has the same distance to its icon' {
    foreach ($f in $files -match '^yasb/widgets/.+\.qml$') {
        $t = Read-File $f
        if ($t -cmatch '(?m)^(Battery|Memory|Language|Volume|Media|Bluetooth) \{' -and $t -cnotmatch '(?m)^ {4}MadoBeside \{ widget: ') { "$(Split-Path $f -Leaf): MadoBeside is missing" }
        if ($t -cmatch '(?m)^ {8}spacing: \d+\r?\n\s*MadoIcon \{') { "$(Split-Path $f -Leaf): spacing: icon.gap between the icon and its text" }
    }
    if ((Read-File 'tools/BarConfig.cs') -cnotmatch 'MadoSharp \{ bar: bar \}') { 'BarConfig.cs: the texts are not sharp without MadoSharp' }
    # at 125 % on a bar of 26 pixels the text stood 2 pixels above the icons
    if ((Read-File 'yasb/widgets/MadoSharp/MadoSharp.qml') -cnotmatch 'o\.transform = \[level\.createObject') { 'MadoSharp.qml: the texts are not in one line with the icons' }
}
# the helper wakes the widget with these keys
Test 'Voice: the widget on the bar hears the helper' {
    if ((Read-File 'tools/VoiceBar.cs') -cnotmatch 'keys\.Add\(0x7E\)' -or (Read-File 'yasb/widgets/MadoSpeak/MadoSpeak.qml') -cnotmatch '"ctrl\+alt\+shift\+f15"' -or (Read-File 'yasb/widgets/MadoPulse/MadoPulse.qml') -cnotmatch '"ctrl\+alt\+shift\+f15"') { 'VoiceBar.cs, MadoSpeak.qml and MadoPulse.qml have other keys' }
    # YASB looks for keys only in widgets that stand in config.yaml, not in the parts of the layout: the pulse was deaf there
    if ((Read-File 'tools/BarConfig.cs') -cnotmatch 'names\.Add\("MadoPulseBar"\)') { 'BarConfig.cs: MadoPulse hears no keys unless it is a widget' }
    # with a silent microphone the file never changed, and the bar stopped showing that it listens after 15 seconds
    if ((Read-File 'tools/VoiceBar.cs') -cnotmatch '(?m)^\s*if \(state != 3\) o\["at"\]') { 'VoiceBar.cs: nothing changes in the file while it listens to silence' }
}
# both read what somebody types: the widget shows it, mado and the helper take it
Test 'Timer: the widget understands the same as the helper' {
    $cs = Read-File 'tools/Timers.cs'; $qml = Read-File 'yasb/widgets/MadoTimer/MadoTimer.qml'
    foreach ($n in 'Span', 'Clock', 'Bare', 'In', 'Day', 'Every', 'At') {
        $a = [regex]::Match($cs, "(?m)const string $n = (.+);").Groups[1].Value; $b = [regex]::Match($qml, "(?m)property string $($n.ToLower())_: (.+?)\r?$").Groups[1].Value.Replace('day_', 'Day')
        if (-not $a -or $a -cne $b) { "$n is another one in MadoTimer.qml" }
    }
}
# its own window: the popup closes under it, and the field that it belongs to is gone (MadoField.qml)
Test 'Widgets: no menu of Qt on a right-click in a text field' {
    foreach ($f in $files -match '\.qml$') {
        $t = Read-File $f
        if ($t -match '\\p\{') { "$(Split-Path $f -Leaf): Qt knows no \p{..} in a pattern and finds nothing with it" }
        if ([regex]::Matches($t, '(?m)^\s*Text(?:Field|Area) \{').Count -gt [regex]::Matches($t, '(?m)^\s*ContextMenu\.menu: null').Count) { "$(Split-Path $f -Leaf): ContextMenu.menu: null is missing" }
    }
}
# the whole widget does not load then, and with it the clock of the bar was gone once
Test 'Widgets: no name twice' {
    foreach ($f in $files -match '\.qml$') {
        [regex]::Matches((Read-File $f), '(?m)^ {4}(?:(?:readonly|required|default) )*(?:property \S+|function|signal) (\w+)') | ForEach-Object { $_.Groups[1].Value } | Group-Object -CaseSensitive | Where-Object Count -gt 1 | ForEach-Object { "$(Split-Path $f -Leaf): $($_.Name) is there twice" }
    }
}
Test 'German: nothing twice, the widgets'' texts are there' {
    $have = New-Object 'Collections.Generic.Dictionary[string,string]'     # case counts
    foreach ($l in (Read-File 'tools/lang-de.txt') -split "`r?`n") {
        if (-not $l.Trim() -or $l.StartsWith('#')) { continue }
        $at = $l.IndexOf(' = ')
        if ($at -lt 1) { "no `" = `" in: $l"; continue }
        $en = $l.Substring(0, $at).Trim()
        if ($have.ContainsKey($en) -and $have[$en] -cne $l) { "twice, and not the same: $en" }
        $have[$en] = $l
    }
    # names of programs stay as they are: "Everything" was "Alles" once. Two words with a small second one are a description ("OpenCode app")
    foreach ($m in [regex]::Matches((Read-File 'tools/Extras.cs'), '(?m)Id = "[^"]+", Name = "([^"]+)"')) {
        $s = $m.Groups[1].Value
        if ($s -cnotmatch ' [a-z]' -and $have.ContainsKey($s) -and $have[$s] -cne "$s = $s") { "a name that is translated: $($have[$s])" }
    }
    foreach ($f in $files -match '^tools/.*\.cs$') {
        foreach ($m in [regex]::Matches((Read-File $f), '\b(?:new Btn|FileButton)\("([^"\\]+)"')) { $s = $m.Groups[1].Value; if ($s -match '[A-Za-z]{2}' -and -not $have.ContainsKey($s)) { "$(Split-Path $f -Leaf): the button $s" } }
    }
    foreach ($f in $files -match '\.qml$') {
        foreach ($m in [regex]::Matches((Read-File $f), '\bt\("((?:[^"\\]|\\.)+)"\)')) {
            $s = $m.Groups[1].Value.Replace('\"', '"').Trim()
            if ($s -match '[A-Za-z]{2}' -and $s -notmatch '\\' -and -not $have.ContainsKey($s)) { "$(Split-Path $f -Leaf): $s" }
        }
    }
}
# tools/Navigation.cs has the rules; what keyboard, wheel and scrolling do is written there and nowhere else
Test 'Settings: keys and scrolling only the shared way' {
    foreach ($f in $lists[1] | Where-Object { $_ -ne 'Navigation.cs' }) {
        $t = Read-File "tools/$f"
        if ($t -match 'new (Button|CheckBox|ComboBox|ListBox|ListView|TrackBar|NumericUpDown|RadioButton)\b') { "${f}: $($Matches[0]) has no place in Settings: use Btn, Toggle, Chooser, Picker, Slider or ItemList" }
        if ($t -match 'AutoScroll\b') { "${f}: AutoScroll: use Stack" }
        if ($f -ne 'MadomakaseSettings.cs' -and $t -match 'OnMouseWheel') { "${f}: the wheel belongs to Stack and ItemList" }
        if ($t -match 'Render\(\);[^\r\n]*\.Focus\(\)') { "${f}: Focus() after Render(): the keyboard comes back by itself" }
        if ($t -match 'Body\.Offset\s*=') { "${f}: Body.Offset after a page fills anew: its place comes back by itself, and in the middle of a glide this one is wrong" }
    }
}
# the pages stand twice: Settings takes too long to start for each letter that is typed in Flow Launcher
Test 'Flow Launcher''s plugin has the pages of Settings' {
    $all = ($lists[1] | ForEach-Object { Read-File "tools/$_" }) -join "`n"
    $menu = [regex]::Match($all, 'new List<Page> \{ (new ThemesPage.*?) \};').Groups[1].Value
    $want = foreach ($m in [regex]::Matches($menu, 'new (\w+)\(')) {
        # what a page says in Just features and bar does not count: there is no Flow Launcher there
        $said = [regex]::Match($all, "public $($m.Groups[1].Value)\([^)]*\) : base\((`"[^`"]+`", `"[^`"]+`", )(?:JustBar\.On \? `"[^`"]+`" : )?(`"[^`"]+`")\)"); $said.Groups[1].Value + $said.Groups[2].Value
    }
    $have = foreach ($m in [regex]::Matches((Read-File 'tools/FlowPlugin.cs'), 'new Item\(("[^"]+", "[^"]+", "[^"]+"), 0x')) { $m.Groups[1].Value }
    if (@($want).Count -lt 10) { 'the pages of Settings are not found' }
    elseif (($want -join "`n") -cne ($have -join "`n")) { Compare-Object @($want) @($have) | ForEach-Object { "$(if ($_.SideIndicator -eq '<=') { 'missing' } else { 'not in Settings' }): $($_.InputObject)" }; 'the list in tools/FlowPlugin.cs is not the one of Settings (names, texts, order)' }
}
# the short names of the settings go by the labels of the rows: a label that was changed would give its setting another name
Test 'mado: its short names fit the labels in Settings' {
    $all = ($lists[1] | ForEach-Object { Read-File "tools/$_" }) -join "`n"
    $names = [regex]::Match((Read-File 'tools/MadoSettings.cs'), '(?s) Names = .*?\n    \};').Value -replace '" \+\s*"', ''
    $pairs = foreach ($m in [regex]::Matches($names, '\{ "(\w+)", "([^"]+)" \}')) { $m.Groups[2].Value -split '\|' }
    if (@($pairs).Count -lt 60) { 'the table is not found' }
    foreach ($p in $pairs) { $label = $p.Substring(0, $p.LastIndexOf('=')); if ($label -ne '*' -and -not $all.Contains("`"$label`"")) { "no row has the label `"$label`"" } }
}
Test 'README and docs: the links between them lead somewhere' {
    $pages = @($files -match '^(README|docs/[\w-]+)\.md$'); $heads = @{}
    foreach ($f in $pages) { $heads[$f] = @([regex]::Matches((Read-File $f), '(?m)^#+ (.+?)\r?$') | ForEach-Object { ($_.Groups[1].Value.ToLowerInvariant() -replace '[^\w\- ]', '') -replace ' ', '-' }) }
    foreach ($f in $pages) {
        foreach ($m in [regex]::Matches((Read-File $f), '\]\((?!https:)([^)#]*)#?([^)]*)\)')) {
            $to = $m.Groups[1].Value; $at = $m.Groups[2].Value
            $file = if (-not $to) { $f } elseif ($to.StartsWith('../')) { $to.Substring(3) } elseif ($f -like 'docs/*') { "docs/$to" } else { $to }
            if (-not (Test-Path "$Root\$file") -or ($at -and $heads[$file] -notcontains $at)) { "${f}: $($m.Value)" }
        }
    }
}
Test 'docs/files.md names every file in tools' {
    $readme = Read-File 'docs/files.md'
    foreach ($f in $files -match '^tools/.*\.(cs|ps1)$') { if ($readme -notmatch "(?<![\w-])$([regex]::Escape((Split-Path $f -Leaf)))") { "$f is not in docs/files.md" } }
}
Test 'Security: scripts with admin rights ask Windows for its folders' {
    foreach ($f in $scripts -match '(setup/Admin|tools/(Set-(LockKey|VpnAccess|PortGuard|WindowsUpdate|SandboxFeature|Hypervisor|TaskServer|PhoneDoor)|Grant-BrowserPolicyAccess|Install-WindowsUpdates))\.ps1$') {
        # not what is written into a script of its own (Switch-Tunnel.ps1, which runs as SYSTEM)
        $t = (Read-File $f) -replace "(?s)@'\r?\n.*?\r?\n'@"
        foreach ($m in [regex]::Matches($t, '(?i)\$env:(SystemRoot|windir|ProgramFiles|ProgramData|SystemDrive)')) { "$f takes $($m.Value), which a user can set: [Environment]::GetFolderPath" }
    }
}
Test 'Security: admin rights only the checked way, https only' {
    # Elevated.cs and Start-Admin (setup/Common.ps1) check what they run
    foreach ($f in @($source) + $scripts) {
        $t = Read-File $f
        if ($f -notmatch 'Elevated\.cs$|setup/Common\.ps1$|Test-Project\.ps1$' -and $t -match '"runas"|-Verb\s+RunAs') { "$f asks for admin rights itself: use Elevated.Run" }
        if ($f -notmatch 'Test-Project\.ps1$') { foreach ($m in [regex]::Matches($t, 'http://[\w./-]+')) { if ($m.Value -notmatch 'microsoft\.com/|w3\.org/|^http://apple\.com/ns/|^http://calendarserver\.org/ns/|127\.0\.0\.1|localhost') { "$f uses $($m.Value)" } } }
    }
}
Test 'Privacy: no folders of a user, addresses or keys' {
    foreach ($f in $texts -notmatch 'Test-Project\.ps1$') {
        $t = Read-File $f
        foreach ($m in [regex]::Matches($t, '(?i)[A-Z]:\\+Users\\+(?!Public\b|<|%|\.\.\.)[\w.-]+|\bS-1-5-21-\d+-\d+|-----BEGIN [A-Z ]*PRIVATE KEY|\bgh[pousr]_[A-Za-z0-9]{30,}|\bsk-[A-Za-z0-9-]{30,}|\bmado(1|ai1)\.[A-Za-z0-9_-]{60,}')) { "${f}: $($m.Value.Substring(0, [Math]::Min(24, $m.Value.Length)))..." }
        foreach ($m in [regex]::Matches($t, '\b[\w.+-]+@[\w-]+\.(com|net|org|de|me|io)\b')) { if ($m.Value -notmatch 'example\.|noreply|^git@') { "${f}: an e-mail address" } }
    }
}
# "winomarchy" until the first 0.8.5: another project has that name. Omarchy itself is named where its work is used
Test 'The old name is only where something from then may be left' {
    foreach ($f in $texts -notmatch 'Test-Project\.ps1$') {
        $i = 0
        foreach ($l in (Read-File $f) -split "`r?`n") { $i++; if (($l -match 'winomarchy|Omarchy(Helper|Settings|Theme)' -or $l -cmatch 'Wino[A-Z]') -and $l -notmatch 'old name') { "${f}:$i $($l.Trim().Substring(0, [Math]::Min(80, $l.Trim().Length)))" } }
    }
}
Test 'VERSION is a number' {
    $v = (Read-File 'VERSION').Trim()
    if ($v -notmatch '^\d+\.\d+(\.\d+)?$') { "VERSION: $v" }
}

Remove-Item -LiteralPath $tmp -Recurse -Force
if ($script:Problems) { Write-Host "`n$script:Problems problem(s)" -ForegroundColor Red; exit 1 }
Write-Host "`nEverything is fine." -ForegroundColor Green
exit 0
