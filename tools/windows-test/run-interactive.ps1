# Runs a PowerShell script in the interactive desktop session of the logged-on
# user (one-shot scheduled task, LogonType Interactive) and waits for it.
param([Parameter(Mandatory)][string]$Script, [string]$Arguments = "", [int]$TimeoutSec = 600)
$name = "DiSCiNFO-dev-" + [guid]::NewGuid().ToString("N").Substring(0,8)
$done = Join-Path $env:TEMP "$name.done"
$wrapper = Join-Path $env:TEMP "$name.ps1"
"try { & '$Script' $Arguments } finally { New-Item -ItemType File '$done' -Force | Out-Null }" | Set-Content -Encoding UTF8 $wrapper
$action = New-ScheduledTaskAction -Execute "powershell.exe" -Argument "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File `"$wrapper`""
$principal = New-ScheduledTaskPrincipal -UserId ([System.Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType Interactive
Register-ScheduledTask -TaskName $name -Action $action -Principal $principal -Force | Out-Null
Start-ScheduledTask -TaskName $name
$t = 0
while (-not (Test-Path $done) -and $t -lt $TimeoutSec) { Start-Sleep 1; $t++ }
Unregister-ScheduledTask -TaskName $name -Confirm:$false
Remove-Item $wrapper -ErrorAction SilentlyContinue
if (Test-Path $done) { Remove-Item $done; "OK" } else { "TIMEOUT" }
