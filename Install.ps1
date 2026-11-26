#Requires -RunAsAdministrator
param([string]$UserId=[Security.Principal.WindowsIdentity]::GetCurrent().Name)
$ErrorActionPreference='Stop'
$appRoot=Join-Path $env:ProgramData 'SG-VPN-App'
$binary=Join-Path $PSScriptRoot 'bin\MyVpn.exe'
if(-not (Test-Path -LiteralPath $binary)) {throw 'Build the application first using build.ps1'}
Get-ScheduledTask -TaskName 'SG-DirectVPN' -ErrorAction Stop|Out-Null
foreach($name in @('SG-VPN-OpenWindow','SG-VPN-MonthlyUsage')) {Stop-ScheduledTask -TaskName $name -ErrorAction SilentlyContinue}
Start-Sleep -Seconds 2
New-Item -ItemType Directory -Path $appRoot -Force|Out-Null
$app=Join-Path $appRoot 'MyVpn.exe'
Copy-Item -LiteralPath $binary -Destination $app -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'myvpn.ico') -Destination (Join-Path $appRoot 'myvpn.ico') -Force
if(-not (Test-Path -LiteralPath (Join-Path $appRoot 'client.json'))) {Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'client.example.json') -Destination (Join-Path $appRoot 'client.json')}
$taskSettings=New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -StartWhenAvailable
$collector=New-ScheduledTaskAction -Execute $app -Argument '--collector' -WorkingDirectory $appRoot
$system=New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
Register-ScheduledTask -TaskName 'SG-VPN-MonthlyUsage' -Action $collector -Trigger (New-ScheduledTaskTrigger -AtStartup) -Principal $system -Settings $taskSettings -Force|Out-Null
$window=New-ScheduledTaskAction -Execute $app -WorkingDirectory $appRoot
$interactive=New-ScheduledTaskPrincipal -UserId $UserId -LogonType Interactive -RunLevel Limited
$trigger=New-ScheduledTaskTrigger -AtLogOn -User $UserId
$trigger.Delay='PT5S'
Register-ScheduledTask -TaskName 'SG-VPN-OpenWindow' -Action $window -Trigger $trigger -Principal $interactive -Settings $taskSettings -Force|Out-Null
$shell=New-Object -ComObject WScript.Shell
$linkPath=Join-Path $appRoot 'MyVpn.lnk'
$link=$shell.CreateShortcut($linkPath)
$link.TargetPath=$app
$link.WorkingDirectory=$appRoot
$link.IconLocation=(Join-Path $appRoot 'myvpn.ico')+',0'
$link.Save()
Copy-Item -LiteralPath $linkPath -Destination (Join-Path ([Environment]::GetFolderPath('Desktop')) 'MyVpn.lnk') -Force
Start-ScheduledTask -TaskName 'SG-VPN-MonthlyUsage'
Start-ScheduledTask -TaskName 'SG-VPN-OpenWindow'
Write-Output 'Installed. Configure client.json and the local API settings before use.'
