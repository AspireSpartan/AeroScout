# AeroScout v0.3.1: Scanning view

AeroScout is FPV Studio (DJI Goggles 3 live view on Windows) plus a **Scanning view** that marks people, vehicles and animals in the live feed and beeps when a person appears.

> Always fly with the goggles as your main display. The Scanning view is an aid for a spotter. It will miss people (small, far away, under trees, lying down, seen from straight above) and will sometimes mark things that are not people.

## Start

1. Unzip `AeroScout-v0.3.1-Windows-x64.zip`, for example to `C:\AeroScout`.
2. Connect the goggles with a USB data cable and turn on liveview sharing on the goggles (see the main README).
3. If the live view stays on "Waiting for LiveView", double-click `Fix-LiveView.cmd` once and accept the admin prompt.
4. Open `FPV Studio.exe` (the window title says AeroScout), choose single view and click Connect.

## Switch views

- Click **◎ Goggles view** at the top of the video to switch to **◉ Scanning view**. Click again to switch back.
- Keyboard: **S** switches the view, **T** turns tiled scanning on or off, **P** takes a picture, **M** saves the frame for training.
- In Scanning view you get:
  - **Red boxes**: people. Two rising beeps when a person appears, and a reminder beep every 8 seconds while people stay in view.
  - **Blue boxes**: vehicles (car, truck, bus, motorbike, bicycle, boat, train, plane).
  - **Orange boxes**: animals, labelled "animal" (the model often mixes up cat, dog and sheep).
  - **Solid boxes are confirmed**: seen in at least 3 of the last 4 scans, and for people a score of 50% or more. Only confirmed people are counted and beep.
  - **Dashed, faint boxes with "?" are unsure**: seen once or twice, or with a low score (for example a shirt on a washing line). They are shown so the spotter can judge, but do not beep.
  - A status line at the bottom: confirmed people (plus unsure ones), vehicles and animals, scans per second, GPU or CPU, and "tiles" when tiled scanning is on.

## Small and far objects: tiled scanning

The 1920-wide frame is shrunk to 416 pixels for the model, so a far person can shrink to a few pixels. With **tiled scanning** the frame is also scanned as four overlapping quarters, each shrunk about half as much, and the results are merged. It finds smaller, farther objects but runs the model five times per scan, so scans per second drop.

- Default: on when the GPU is used, off on CPU.
- Press **T** to switch it for the channel, or start with `set AEROSCOUT_TILES=on` (or `off`).

## Collecting mistakes for training (M)

Press **M** when the scanner is wrong (a missed person, a shirt marked as a person). AeroScout saves the frame as a PNG and the current boxes as a label file in `Videos\AeroScout\training\<date>\`. These become the dataset for training a better model: the boxes are corrected in a labelling tool, then the model is retrained.

## Recording and pictures

Under the **● Record** button is the record mode switch. Click it to choose what Record saves (it applies to the next recording and is remembered):

| Mode | Files |
|---|---|
| **⧉ Rec: both · 2 files** (default) | `Channel-1-<time>-<id>.mp4`, the clean goggles video, and `Channel-1-Scanning-<time>-<id>.mp4`, the Scanning view |
| **◉ Rec: scanning view** | Only the Scanning-view video |
| **◎ Rec: goggles view** | Only the clean video, as in FPV Studio |

- The Scanning-view video has the boxes, labels and status line drawn in, plus a time stamp, channel and pilot name at the top left. While Scanning view is off it still records, marked "scanning off", so turn on Scanning view (S) before or during the flight.
- It has a **sound track with the alerts**: the person beep is in the video at the moment it played on the laptop, so you hear it when you play the video back. The clean goggles video stays silent (the goggles feed has no sound).
- It is recorded at 30 FPS to save CPU on laptops; the clean video keeps the full frame rate. Both use the codec and quality from Video settings, and **Split every 5 / 10 min** splits both files.
- Files go to `Videos\Goggle 3 LiveView`. Stop recording and wait for "Saved" before closing.
- Recording two files writes about twice as much to disk. The disk estimate at the top counts both.
- **Pictures:** the PNG button (or **P**) saves the clean frame, and in Scanning view also `Channel-1-Scanning-….png` with the boxes drawn in.

## Voice lines (coming)

The person alert can be a recorded voice line instead of the beep. Put a WAV file at `sounds\person-found.wav` next to `FPV Studio.exe` (any rate, mono or stereo, 16-bit is safest) and restart: AeroScout plays it instead of the beep and puts it into the Scanning-view recording. The final voice lines will ship in a later version.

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

## Known limits of v0.3

- The models are general (COCO-trained), not yet trained on drone footage. They confuse similar animals and some objects with people, and miss very small people even with tiles. Fine-tuning on aerial search-and-rescue images (collected with M) is the next big step.
- No distance estimate yet, no voice yet (beeps only), no wire or water detection yet.
- Each channel that scans runs its own scanner. On a low-spec laptop, scan one channel at a time.
