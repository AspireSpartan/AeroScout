# AeroScout by SicckkVision

FPV drone tooling for search and rescue, built around the DJI Goggles 3 live feed on a Windows laptop.

> Status: early. Private for now; it will go public later.

## Plan

- **Live view on the laptop**: DJI Goggles 3 → USB → [FPV Studio](https://github.com/knpuma/goggle-3-liveview) (third-party, not part of this repo).
- **Live stabilization**: lightweight, image-based stabilization of the live feed, with lens profiles for the fisheye correction. Must run in a low-spec mode (8 GB RAM, Intel UHD graphics).
- **After the flight**: Gyroflow for full stabilization of recorded footage.
- Dropped for now: strong-wind warnings, unless we can read data from the drone itself.

## Tools

### `tools/windows/Fix-LiveView.cmd`

One-click fix for FPV Studio stuck on **"Waiting for LiveView"**. Copy `Fix-LiveView.cmd` and `Fix-LiveView.ps1` into the FPV Studio folder (next to `FPV Studio.exe` and `Prepare-Usb.ps1`), then double-click `Fix-LiveView.cmd` and accept the admin prompt. It:

1. Sets `192.168.60.1/24` on the goggles USB (RNDIS) adapter, using FPV Studio's own `Prepare-Usb.ps1`. This works around the adapter-ID brace bug in `Prepare-MultiUsb.ps1` (0.6.1).
2. Switches any Windows Firewall rule that blocks `FPV Studio.exe` to Allow, or adds a Private-profile Allow rule if none exists.
3. Pings the goggles at `192.168.60.2`.

You still need to turn on sharing on the goggles: **Settings → About → OTG Wired Connection**, push the 5D button backward, enable liveview sharing. With no drone linked, also enable **Settings → Camera → Advanced Camera Settings → Camera View Recording**. The video travels over USB; the laptop does not need Wi-Fi.

See [docs/liveview-troubleshooting.md](docs/liveview-troubleshooting.md).

## License

GNU Affero General Public License v3.0 (see [LICENSE](LICENSE)). AeroScout will build on [FPV Studio](https://github.com/knpuma/goggle-3-liveview), which is AGPL v3, so AeroScout uses the same license. AeroScout is an independent project, not affiliated with DJI or the FPV Studio author.
