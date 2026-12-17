# AeroScout v0.1: Scanning view

AeroScout is FPV Studio (DJI Goggles 3 live view on Windows) plus a **Scanning view** that marks people, vehicles and animals in the live feed and beeps when a person appears.

> Always fly with the goggles as your main display. The Scanning view is an aid for a spotter. It will miss people (small, far away, under trees, lying down, seen from straight above) and will sometimes mark things that are not people.

## Start

1. Unzip `AeroScout-v0.1-Windows-x64.zip`, for example to `C:\AeroScout`.
2. Connect the goggles with a USB data cable and turn on liveview sharing on the goggles (see the main README).
3. If the live view stays on "Waiting for LiveView", double-click `Fix-LiveView.cmd` once and accept the admin prompt.
4. Open `FPV Studio.exe` (the window title says AeroScout), choose single view and click Connect.

## Switch views

- Click **◎ Goggles view** at the top of the video to switch to **◉ Scanning view**. Click again to switch back.
- Keyboard: press **S**.
- In Scanning view you get:
  - **Red boxes**: people. Two rising beeps when a person appears, and a reminder beep every 8 seconds while people stay in view.
  - **Blue boxes**: vehicles (car, truck, bus, motorbike, bicycle, boat, train, plane).
  - **Orange boxes**: animals.
  - A status line at the bottom: count of people, vehicles and animals, scans per second, and whether the GPU or CPU is used.

Recordings still save the clean goggles view. Recording the Scanning view (boxes burned in) comes in a later version.

## Low spec and high spec

| Mode | Model | Input | Max scans/s | For |
|---|---|---|---|---|
| Low spec (default) | YOLOX-Tiny (20 MB) | 416 px | 10 | Laptops, 4 GB GPUs, 8 GB RAM |
| High spec | YOLOX-S (36 MB) | 640 px | 30 | Desktops with 6 GB+ GPU memory |

To use high spec, start AeroScout from a command prompt:

```
set AEROSCOUT_TIER=high
"C:\AeroScout\FPV Studio.exe"
```

The scanner uses the graphics card through DirectML (works with NVIDIA, AMD and Intel on Windows 10/11). On a laptop with two GPUs, Windows may pick the Intel one: open **Settings → System → Display → Graphics**, add `FPV Studio.exe` and choose **High performance** (the NVIDIA card). If DirectML cannot start, the scanner falls back to the CPU and the status line says CPU.

## Test without the goggles

Play any video file through the app and scan it:

```
"C:\AeroScout\FPV Studio.exe" --replay "C:\Videos\some-flight.mp4"
```

A video with people walking, cars and a dog is a good first test.

## Known limits of v0.1

- The models are general (COCO-trained), not yet trained on drone footage. Small people seen from high up are often missed. Fine-tuning on aerial search-and-rescue images is the next big step.
- No distance estimate yet, no voice yet (beeps only), no wire or water detection yet.
- Each channel that scans runs its own scanner. On a low-spec laptop, scan one channel at a time.
