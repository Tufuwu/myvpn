param([ValidateSet('Connect','Disconnect')][string]$Action)
$ErrorActionPreference='Stop'
$mutex=[Threading.Mutex]::new($false,'Local\SG-DirectVPN-Control')
$locked=$false
try {
 try { $locked=$mutex.WaitOne(30000) }
 catch [Threading.AbandonedMutexException] { $locked=$true }
 if (-not $locked) { throw 'Another VPN operation is still running.' }
 if ($Action -eq 'Disconnect') {
  Stop-ScheduledTask -TaskName SG-DirectVPN
  $deadline=[DateTime]::UtcNow.AddSeconds(20)
  while ((Get-ScheduledTask SG-DirectVPN).State -eq 'Running') {
   if ([DateTime]::UtcNow -gt $deadline) { throw 'The VPN client did not stop in time.' }
   Start-Sleep -Milliseconds 200
  }
  Start-Sleep -Seconds 3
 } elseif ((Get-ScheduledTask SG-DirectVPN).State -ne 'Running') {
  Start-ScheduledTask -TaskName SG-DirectVPN
 }
} catch {
 Add-Type -AssemblyName System.Windows.Forms
 [Windows.Forms.MessageBox]::Show($_.Exception.Message,'VPN') | Out-Null
 exit 1
} finally {
 if ($locked) { $mutex.ReleaseMutex() }
 $mutex.Dispose()
}
