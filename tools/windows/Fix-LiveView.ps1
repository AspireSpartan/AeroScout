# Fix-LiveView.ps1 - one-click repair for "Waiting for LiveView" on DJI Goggles 3 over USB.
# Fixes the two problems found on 2026-12-17:
#   1. Goggles USB adapter has no 192.168.60.1 address (Prepare-MultiUsb.ps1 GUID-brace bug).
#      -> runs the app's own Prepare-Usb.ps1, which only touches the DJI adapter (VID 2CA3 / PID 0020).
#   2. Windows Firewall "Query User" rules set to BLOCK for FPV Studio.exe (first-run popup cancelled).
#      -> switches those rules to Allow, or adds a Private-profile Allow rule if none exist.
# Undo the address: .\Prepare-Usb.ps1 -Restore   Undo the firewall: set the "FPV Studio" inbound rules back to Block.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe  = Join-Path $here 'FPV Studio.exe'
$ok = $true

Write-Host "`n[1/3] Goggles USB address" -ForegroundColor Cyan
& (Join-Path $here 'Prepare-Usb.ps1')
if ($LASTEXITCODE -ne 0) { Write-Host "  USB setup failed (see message above). Is the goggles cable plugged in?" -ForegroundColor Red; $ok = $false }
else { Write-Host "  192.168.60.1/24 is set on the goggles adapter." -ForegroundColor Green }

Write-Host "`n[2/3] Windows Firewall" -ForegroundColor Cyan
$rules = @(Get-NetFirewallApplicationFilter | Where-Object { $_.Program -and ($_.Program -ieq $exe) } | Get-NetFirewallRule)
$blocked = @($rules | Where-Object Action -eq 'Block')
foreach ($r in $blocked) { Set-NetFirewallRule -Name $r.Name -Action Allow; Write-Host "  Changed '$($r.DisplayName)' ($($r.Profile)) from Block to Allow." -ForegroundColor Green }
if (-not ($rules | Where-Object { $_.Direction -eq 'Inbound' })) {
    New-NetFirewallRule -DisplayName 'FPV Studio' -Direction Inbound -Program $exe -Action Allow -Profile Private | Out-Null
    Write-Host "  Added an inbound Allow rule for FPV Studio (Private networks)." -ForegroundColor Green
} elseif (-not $blocked) { Write-Host "  Already allowed." -ForegroundColor Green }

Write-Host "`n[3/3] Check" -ForegroundColor Cyan
if (Test-Connection 192.168.60.2 -Count 2 -Quiet) { Write-Host "  Goggles answer at 192.168.60.2." -ForegroundColor Green }
else { Write-Host "  Goggles do not answer at 192.168.60.2. Reconnect the USB cable and run this again." -ForegroundColor Yellow; $ok = $false }

Write-Host ""
if ($ok) {
  Write-Host "Done. Now on the goggles: Settings > About > OTG Wired Connection, push the 5D button backward and turn on liveview sharing." -ForegroundColor Green
  Write-Host "No drone linked? Also turn on Settings > Camera > Advanced Camera Settings > Camera View Recording."
  Write-Host "Then in FPV Studio click Disconnect, then Connect."
}
if ($ok) { exit 0 } else { exit 1 }
