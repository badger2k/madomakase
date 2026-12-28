# Builds the two files of a release from the last commit, with the number in the file VERSION (see Setup.cs):
#   dist\madomakase-setup.exe             what most people want: it fetches the programs from their makers
#   dist\madomakase-setup-offline.exe     the same with all programs and wallpapers in it, for the day one of them is gone (Build-Offline.ps1)
#   -Prerelease                           only the first: a prerelease has no offline setup
# Needs git, Windows' own C# compiler and, for the second, the internet: what was fetched once stays in dist\packages.
param([switch]$Prerelease)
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
$bare = "$dist\offline-bare.exe"
$kinds = @(, @("$dist\madomakase-setup.exe"))
if (-not $Prerelease) { $kinds += , @($bare, '/define:OFFLINE') }
foreach ($one in $kinds) {
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /optimize+ /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Core.dll `
        "/resource:$dist\madomakase.zip,madomakase.zip" "/win32manifest:$dist\setup.manifest" "/win32icon:$PSScriptRoot\madomakase.ico" "/out:$($one[0])" @($one | Select-Object -Skip 1) "$PSScriptRoot\Setup.cs" "$dist\version.cs"
    if ($LASTEXITCODE -ne 0) { throw 'the compiler failed' }
}
Remove-Item "$dist\madomakase.zip", "$dist\version.cs", "$dist\setup.manifest"
$made = @("$dist\madomakase-setup.exe")
if (-not $Prerelease) {
    $made += "$dist\madomakase-setup-offline.exe"
    & "$PSScriptRoot\Build-Offline.ps1" -Bare $bare -Out $made[1]
    Remove-Item $bare
}
Get-Item $made | Select-Object Name, Length, @{ n = 'Version'; e = { $_.VersionInfo.FileVersion } }, @{ n = 'SHA256'; e = { (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } } | Format-List
