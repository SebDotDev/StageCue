# Working on StageCue

Run commands from the repository root in PowerShell. The [main guide](../README.md) covers setup and the demo. The [project](../StageCue/StageCue.csproj) targets WPF on .NET 10 for `win-x64`. [global.json](../global.json) prefers SDK 10.0.405. The [lock file](../StageCue/packages.lock.json) includes the SDK's linker tooling. If locked restore reports a version mismatch, check `dotnet --version` in the checkout and install the matching SDK.

## Windows installer

Use PowerShell 7, the .NET SDK and [NSIS 3](https://nsis.sourceforge.io/Download) on a Windows x64 machine. Run the diagnostics before packaging. From the repository root, build with the compiler on PATH or pass its full path.

```powershell
.\scripts\Build-Installer.ps1 -MakeNSIS 'C:\Program Files (x86)\NSIS\makensis.exe'
```

The script publishes into a fresh staging directory and produces `artifacts\release\StageCue-Setup-x64.exe` and its SHA-256 checksum. It includes the demo, licenses, hand models, quick guide and the 24 files listed in `Loops/concert.json`. Keep local show directories and custom library catalogs separate.

Run setup to install under `%LOCALAPPDATA%\Programs\StageCue`. Close StageCue first when upgrading. Setup creates shortcuts and launches the app. For unattended tests use `/S` to suppress the interface and launch. To test another install path on a clean account, place `/D=F:\Test Folder\StageCue` last without enclosing quotes. Uninstall from Windows Installed apps or run `Uninstall.exe` in that folder.

## Diagnostics

[The test script](../scripts/Test-StageCue.ps1) performs a locked restore, builds Release and waits for both diagnostic processes to finish. Use an interactive Windows desktop with a writable checkout. The application is a GUI executable. Its exit code and log file report each result.

| Mode | Coverage |
| --- | --- |
| `--self-test` | The legacy show fixture, stable cue IDs, mappings, missing and damaged files, display policy, backing analysis, Media Foundation decoding, loop seeks and GPU readback. |
| `--ui-test` | Off-screen console and output windows, thumbnail layout, simulated WPF input, drag cancellation and reordering, mapper actions, library transfers, key removal and offline relocation. |

The UI test writes PNGs beside the log. It combines the WPF visual tree with GPU readbacks at the native preview positions. The library screenshots use the original local demo. [LibraryFixture.cs](../StageCue/LibraryFixture.cs) supplies synthetic provider metadata, generated test credentials and playable demo content in memory. The diagnostics do not require external accounts, audio playback, live capture, MIDI devices or a projector.

For an additional 1080p check, put an MP4 named `full hd test.mp4` in `artifacts\checks` before running the script. This optional example uses FFmpeg with libx264 and the bundled media. The `-n` flag preserves an existing file.

```powershell
New-Item -ItemType Directory -Force -Path .\artifacts\checks | Out-Null
ffmpeg -n -i ".\Demo\Media\Tidal Ring.mp4" -i ".\Demo\Media\Night Signal.wav" -t 3 -vf scale=1920:1080 -c:v libx264 -preset ultrafast -pix_fmt yuv420p -c:a aac ".\artifacts\checks\full hd test.mp4"
.\scripts\Test-StageCue.ps1
```

Before a performance, separately check the physical mouse and Explorer drop, monitor placement and hot unplug, speaker routing, MIDI, mixer input and sustained playback on the venue PC.

## Where to make changes

| Area | Entry points |
| --- | --- |
| Console and display safety | [Desk.xaml](../StageCue/Desk.xaml), [Desk.xaml.cs](../StageCue/Desk.xaml.cs), [Displays.cs](../StageCue/Displays.cs) |
| Portable shows and editing | [Show.cs](../StageCue/Show.cs), [Editor.cs](../StageCue/Editor.cs), [demo manifest](../Demo/show.json) |
| Grid and gestures | [ClipBoardView.cs](../StageCue/ClipBoardView.cs), [ClipGestures.cs](../StageCue/ClipGestures.cs), [Thumbnails.cs](../StageCue/Thumbnails.cs) |
| Decoding and transitions | [Deck.cs](../StageCue/Deck.cs), [Transport.cs](../StageCue/Transport.cs), [Mixer.cs](../StageCue/Mixer.cs), [Mix.hlsl](../StageCue/Mix.hlsl) |
| Sound and remote controls | [Audio.cs](../StageCue/Audio.cs), [Input.cs](../StageCue/Input.cs), [Dialogs.cs](../StageCue/Dialogs.cs) |
| Show, song and scene settings | [SceneMix.cs](../StageCue/SceneMix.cs), [ReactionEditor.cs](../StageCue/ReactionEditor.cs), [Show.cs](../StageCue/Show.cs) |
| Scene editor and drawing | [SceneStudio.cs](../StageCue/SceneStudio.cs), [QuickDraw.cs](../StageCue/QuickDraw.cs), [PaintPanel.cs](../StageCue/PaintPanel.cs), [Drawing.cs](../StageCue/Drawing.cs), [TrailBuffer.cs](../StageCue/TrailBuffer.cs), [CanvasInput.cs](../StageCue/CanvasInput.cs), [ParticleRenderer.cs](../StageCue/ParticleRenderer.cs), [PaintChecks.cs](../StageCue/PaintChecks.cs) |
| Library and imports | [StockApi.cs](../StageCue/StockApi.cs), [LibraryData.cs](../StageCue/LibraryData.cs), [LibraryMedia.cs](../StageCue/LibraryMedia.cs), [LibraryDrag.cs](../StageCue/LibraryDrag.cs) |

Each playback slot holds a [scene](../StageCue/Scene.cs). Its decks decode video into pooled RGB32 buffers and stills into premultiplied BGRA. The mixer uploads frames to Direct3D 11 through Vortice. The optional `Layout` places the drawing and picture effects among up to three media overlays, indexed back to front above the fixed base. HLSL first composites the lower layers. Each side of a transition applies picture effects and adds its own foreground before the fade and blackout. The [layer editor](../StageCue/LayerEditor.cs) replaces the cue's layer list on apply. Opacity-only edits reuse running decoders and refresh the composite on the next frame. Other layer changes invalidate preloaded scenes and keep the live stack until the next take. The base fades against black before the overlay pass. A separate low-priority reader prepares thumbnails. NAudio handles WASAPI and a 1,024-point FFT on the first channel.

Songs and clips can store a sparse `Mix` object in version 1 shows. Missing rows inherit from the next level up. The original show settings remain at the root and `BackingLevel` defaults to 1. Each scene follows the same pre-volume spectrum with its own input gain and release. The show reaction switch gates both scenes. Backing level interpolates with transition progress independently of the picture weights and blackout. The audio callback ramps between gain targets to avoid abrupt steps.

The editor receives mouse messages at the native video surface because WPF input skips the hosted window. [WPF and Win32 interoperation](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/wpf-and-win32-interoperation) explains the window boundary. The optional `Drawing` array stores brush settings and coordinates normalized to the fitted picture. Each cue supports 128 strokes and 8,192 points. History stays in the editor. Draw live temporarily attaches the draft to the live playback slot and detaches it on exit.

Each stroke stores `Density` and `Closeness` from 0.25 to 3. Both default to 1 for older shows. Density scales the requested count before the renderer applies its per-scene limits. Closeness biases the distribution toward the path while preserving maximum reach. A slider drag replaces the stroke record, shares its point list and uses one undo entry.

Trail mode keeps up to 2,048 temporary samples across all fingertips. It resamples fast gestures in picture-height units and computes drag, drift and fade from the desk clock shared by the editor and live deck. The trail is cleared before going live. It stays out of history and saved shows.

Follow mode renders the current mouse or fingertip positions alongside existing artwork in `DrawingDraft.Visible`. Each update replaces those temporary positions. The show, layer transfers and undo history only use `Strokes`. Keep strokes records paths for later editing.

The renderer evaluates particle positions from elapsed time and submits up to 1,024 oriented quads per [Direct3D 11 instanced draw](https://learn.microsoft.com/en-us/windows/win32/api/d3d11/nf-d3d11-id3d11devicecontext-drawinstanced). Each slot has its own transparent texture. The drawing starts above Picture FX. Move it below to include it in zoom, ripple and other picture effects. Optional scene-only `ParticleAudio` uses its own band and return time to scale displacement around the original paths. It uses the scene input gain and both reaction switches.

### Hand drawing

[HandCamera.cs](../StageCue/HandCamera.cs) opens a [Media Foundation video capture source](https://learn.microsoft.com/en-us/windows/win32/medfound/audio-video-capture-in-media-foundation) on request. A worker samples at most 20 frames per second and publishes only the most recent set of hand coordinates. [HandModel.cs](../StageCue/HandModel.cs) uses [ONNX Runtime for C#](https://onnxruntime.ai/docs/get-started/with-csharp.html) with one CPU inference thread, a 192-pixel palm detector and a 224-pixel landmark model. [Fingertips.cs](../StageCue/Fingertips.cs) tests extension in camera space, filters jitter and rejects discontinuities. The editor stores ordinary paths with a shared undo step per gesture. Camera frames and device identifiers stay out of the show.

The two unmodified February 2023 MediaPipe models come from [OpenCV Zoo](https://github.com/opencv/opencv_zoo/tree/48b10fa505aeb51fbd127fc60a5c660040e823b7/models) under the [Apache 2.0 license](../Licenses/OpenCV-Zoo.txt). Their SHA-256 digests match the Git LFS pointers. The [palm model](../StageCue/Models/palm_detection_mediapipe_2023feb.onnx) starts with `78ff51c3` and the [hand pose model](../StageCue/Models/handpose_estimation_mediapipe_2023feb.onnx) with `db0898ae`. Both are embedded. Diagnostics run inference on a blank frame and feed simulated landmarks to the editor without starting a camera. Rehearse camera selection, motion and disconnects on the target hardware.

Show format version 1 uses stable GUIDs and relative paths. The library writes public credit data alongside imported cues. Device preferences and the library store live under `%LOCALAPPDATA%\StageCue`. Keep that directory out of the repository.

The library uses the [Pixabay video API](https://pixabay.com/api/docs/) and [Pexels video search](https://www.pexels.com/api/documentation/). It caches successful searches for 24 hours, applies filters per result page and fetches video only on preview or import. Imports check the container header, available length information and opening frames. Rehearse the full clip to catch problems later in the file.

## Demo media

[DemoMaker](../DemoMaker/Program.cs) generates the original ten animations and backing track. Playback uses Windows Media Foundation. Only regenerating the demo or making the optional test clip needs FFmpeg.

To render a separate copy without editing the checked-in media, install FFmpeg with libx264 on your PATH and run the command below. The generator overwrites matching filenames in its destination.

```powershell
dotnet run --project .\DemoMaker\DemoMaker.csproj -c Release -- ffmpeg .\artifacts\generated-demo
```
