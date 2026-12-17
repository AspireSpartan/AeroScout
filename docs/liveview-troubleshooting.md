# LiveView troubleshooting (FPV Studio 0.6.1, Windows)

Found on 2026-12-17 on an 8 GB RAM, Intel UHD laptop with DJI Goggles 3 over USB.

| Symptom | Cause | Fix |
|---|---|---|
| "USB setup was not completed" / `Prepare-MultiUsb.ps1 : The USB RNDIS adapter is not available` | `Prepare-MultiUsb.ps1` compares the adapter ID with and without `{}` braces, so it never finds the adapter | Run `Prepare-Usb.ps1` instead (Fix-LiveView does this) |
| Goggles adapter shows `169.254.x.x` | No `192.168.60.1/24` on the RNDIS adapter | Same as above |
| Ping to `192.168.60.2` works, app listens on UDP 12346, still "Waiting for LiveView" | Windows Firewall "Query User" inbound rules for `FPV Studio.exe` set to **Block** (first-run popup cancelled) | Set the rules to Allow (Fix-LiveView does this) |
| Everything above OK, still no picture | Liveview sharing not on in the goggles | Settings → About → OTG Wired Connection → 5D backward → enable sharing; then Disconnect / Connect in FPV Studio |

## Quick checks (PowerShell)

```powershell
Get-NetIPAddress -InterfaceAlias "Ethernet 2" -AddressFamily IPv4
ping -n 3 192.168.60.2
Get-NetUDPEndpoint -LocalPort 12346
Get-NetFirewallApplicationFilter | Where Program -match 'FPV' | Get-NetFirewallRule | Select DisplayName,Direction,Action,Profile
```
