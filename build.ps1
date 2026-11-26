param([switch]$RunTests)
$ErrorActionPreference='Stop'
$projectRoot=$PSScriptRoot
$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if(-not (Test-Path -LiteralPath (Join-Path $framework 'csc.exe'))) {$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'}
$compiler=Join-Path $framework 'csc.exe'
if(-not (Test-Path -LiteralPath $compiler)) {throw '.NET Framework C# compiler not found'}
$buildDir=Join-Path $projectRoot 'bin'
New-Item -ItemType Directory -Path $buildDir -Force|Out-Null
$application=Join-Path $buildDir 'MyVpn.exe'
$arguments=@('/nologo','/target:winexe','/optimize+',('/out:'+$application),('/win32icon:'+(Join-Path $projectRoot 'myvpn.ico')),('/resource:'+(Join-Path $projectRoot 'myvpn.ico')+',MyVpn.Icon'),'/reference:System.Windows.Forms.dll','/reference:System.Drawing.dll','/reference:System.Web.Extensions.dll',(Join-Path $projectRoot 'VpnApp.cs'))
& $compiler @arguments
if($LASTEXITCODE -ne 0) {throw 'Build failed'}
if($RunTests) {
 $process=Start-Process -FilePath $application -ArgumentList '--selftest' -PassThru
 $processHandle=$process.Handle
 if(-not $process.WaitForExit(10000)) {$process.Kill();throw 'Selftest timed out'}
 if($process.ExitCode -ne 0) {throw 'Selftest failed'}
 Get-Content -LiteralPath (Join-Path $buildDir 'selftest-result.txt')
}
Write-Output ('Built '+$application)
