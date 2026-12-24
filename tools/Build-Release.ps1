# Builds dist\madomakase-setup.exe (see Setup.cs) from the last commit, with the number in the file VERSION.
# Needs git and Windows' own C# compiler.
$ErrorActionPreference = 'Stop'
$Root = Split-Path $PSScriptRoot -Parent
& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\Test-Project.ps1"
if ($LASTEXITCODE -ne 0) { throw 'Test-Project.ps1 found problems: no release' }
$dist = "$Root\dist"
New-Item -ItemType Directory -Force $dist | Out-Null
$version = [version][IO.File]::ReadAllText("$Root\VERSION").Trim()
$number = '{0}.{1}.{2}.0' -f $version.Major, $version.Minor, [Math]::Max(0, $version.Build)

git -C $Root archive --format=zip -o "$dist\madomakase.zip" HEAD -- . ':(exclude)screenshot.png'
if ($LASTEXITCODE -ne 0) { throw 'git archive failed' }
[IO.File]::WriteAllText("$dist\version.cs", "[assembly: System.Reflection.AssemblyVersion(`"$number`")] [assembly: System.Reflection.AssemblyFileVersion(`"$number`")]")
# without a manifest Windows would take a program called "setup" for one that needs admin rights
[IO.File]::WriteAllText("$dist\setup.manifest", @'
<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<assembly xmlns="urn:schemas-microsoft-com:asm.v1" manifestVersion="1.0">
  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v3"><security><requestedPrivileges>
    <requestedExecutionLevel level="asInvoker" uiAccess="false"/>
  </requestedPrivileges></security></trustInfo>
  <compatibility xmlns="urn:schemas-microsoft-com:compatibility.v1"><application>
    <supportedOS Id="{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}"/>
  </application></compatibility>
</assembly>
'@)
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /optimize+ /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Core.dll `
    "/resource:$dist\madomakase.zip,madomakase.zip" "/win32manifest:$dist\setup.manifest" "/out:$dist\madomakase-setup.exe" "$PSScriptRoot\Setup.cs" "$dist\version.cs"
if ($LASTEXITCODE -ne 0) { throw 'the compiler failed' }
# versions until the first 0.8.5 look for the setup program under the old name: every release needs it, too, or they get no more updates
Copy-Item "$dist\madomakase-setup.exe" "$dist\winomarchy-setup.exe" -Force        # old name
Remove-Item "$dist\madomakase.zip", "$dist\version.cs", "$dist\setup.manifest"
Get-Item "$dist\madomakase-setup.exe" | Select-Object Name, Length, @{ n = 'Version'; e = { $_.VersionInfo.FileVersion } }, @{ n = 'SHA256'; e = { [BitConverter]::ToString([Security.Cryptography.SHA256]::Create().ComputeHash([IO.File]::ReadAllBytes($_.FullName))).Replace("-", "") } } | Format-List
