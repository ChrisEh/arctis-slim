# Builds ArctisSlim.exe with the C# compiler that ships with Windows. Nothing to install.
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$src = Join-Path $PSScriptRoot 'src'
$common = '/nologo', '/codepage:65001', '/optimize+', '/platform:anycpu', '/warn:4', '/r:System.dll', '/r:System.Core.dll', '/r:Microsoft.CSharp.dll', '/r:System.Runtime.Serialization.dll', '/r:System.Xml.dll', '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll'
if ($Test) {
    & $csc @common /target:exe "/out:$PSScriptRoot\tests\SelfTest.exe" "$src\Adjustable.cs" "$src\Headset.cs" "$src\Updates.cs" "$src\AppUpdate.cs" "$src\Version.cs" "$src\Dts.cs" "$src\Mic.cs" "$src\Mixer.cs" "$src\Options.cs" "$src\GgPackage.cs" "$src\Profiles.cs" "$src\GgConfigs.cs" "$src\Games.cs" "$src\Setup.cs" "$src\DtsDriver.cs" "$PSScriptRoot\tests\Loopback.cs" "$PSScriptRoot\tests\SelfTest.cs"
} else {
    & $csc @common /target:winexe /r:System.Drawing.dll /r:System.Windows.Forms.dll "/win32manifest:$src\app.manifest" "/win32icon:$src\app.ico" "/out:$PSScriptRoot\ArctisSlim.exe" "$src\*.cs"
}
exit $LASTEXITCODE
