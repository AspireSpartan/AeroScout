# Upstream: FPV Studio

`upstream/` holds a copy of [FPV Studio](https://github.com/knpuma/goggle-3-liveview) (DJI Goggles 3 live view), commit `52087a4` (version 0.6.1), licensed under the GNU AGPL v3. Only the Windows app, its assets and its license files were copied; the macOS app was left out.

AeroScout is a modified version of FPV Studio and is distributed under the same license (AGPL v3). Anyone who receives AeroScout, or uses it over a network, is entitled to its full source code.

## AeroScout changes to the upstream files

| File | Change |
|---|---|
| `Windows/Goggles3.Multi.Windows/Scanning.cs` | **New.** Goggles view / Scanning view switch (S), box overlay with confirmed/unsure boxes, status line, person beep, tiled scanning (T), save frame for training (M). |
| `Windows/Goggles3.Multi.Windows/Scanning.cs` (v0.3) | Record mode switch (both / scanning view / goggles view), Scanning-view recording with boxes drawn in, picture with boxes (PNG button or P). |
| `Windows/Goggles3.Multi.Windows/MainWindow.cs` | Window title (with version); hooks into the scanner (setup, frame hand-off, drawing, refresh, shutdown); Record starts and stops the recordings the record mode asks for. |
| `Windows/Goggles3.Multi.Core/AudioCues.cs` | **New** (v0.3.1). Sound track of the Scanning-view recording: alert sounds placed at the time they played. |
| `Windows/Goggles3.Multi.Core/Mp4Recorder.cs` | Optional sound track (v0.3.1): writes the audio for each stretch of video, also across 5/10-minute splits. |
| `Windows/Goggles3.Multi.Core/MediaFoundationSink.cs`, `MediaFoundation.cs` | Optional AAC sound track (mono 48 kHz, 96 kb/s); falls back to video only if Windows refuses it. |
| `Windows/Goggles3.Multi.Windows/StudioServices.cs` | The PNG button also saves the Scanning view picture when scanning; `SaveImage` takes a file name suffix. |
| `Windows/Goggles3.Multi.Windows/SessionTools.cs` | The disk estimate counts the second file when recording both views. |
| `Windows/Goggles3.Multi.Core/FrameRecording.cs` | **New.** Records a drawn-on copy of each frame (reused buffers, thinned to 30 FPS, drops instead of blocking) with the same encoder and splitting as the clean recording. |
| `Windows/Goggles3.Multi.Tests/RecordingTests.cs` | Test for `FrameRecording`. |
| `Windows/Studio.props` | References `src/AeroScout.Vision`, ONNX Runtime DirectML 1.24.4 and the `models/` folder. |
| `Windows/scripts/Prepare-MultiUsb.ps1` | Fix: the adapter lookup compared a braced GUID string with a `[Guid]` and never matched ("The USB RNDIS adapter is not available"). Both sides are now `[Guid]`. |
| `Windows/scripts/Publish.ps1` | Output name, scanner tests, model license, `Fix-LiveView` and `AeroScout-README.md` in the package. |
| `LICENSE-MIT-legacy.txt` | Copied from upstream because the publish script includes it. |

To see every change: `git log -p -- upstream/`.
