# Working on StageCue

Run commands from the repository root in PowerShell. The [main guide](../README.md) covers setup and the demo. The [project](../StageCue/StageCue.csproj) targets WPF on .NET 10 for `win-x64`. [global.json](../global.json) prefers SDK 10.0.405. The [lock file](../StageCue/packages.lock.json) includes the SDK's linker tooling. If locked restore reports a version mismatch, check `dotnet --version` in the checkout and install the matching SDK.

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
| Library and imports | [StockApi.cs](../StageCue/StockApi.cs), [LibraryData.cs](../StageCue/LibraryData.cs), [LibraryMedia.cs](../StageCue/LibraryMedia.cs), [LibraryDrag.cs](../StageCue/LibraryDrag.cs) |

Each playback slot holds a [scene](../StageCue/Scene.cs). Its decks decode video into pooled RGB32 buffers and still layers into premultiplied BGRA. The mixer uploads frames to Direct3D 11 through Vortice. For layered cues, HLSL composites up to three overlays in back-to-front list order at the base resolution before the transition and global effects. The [layer editor](../StageCue/LayerEditor.cs) stages edits in a private scene and replaces the cue's layer list on apply. This invalidates preloaded scenes and leaves live playback intact. A separate low-priority reader prepares stills for the visible grid. The Clip Library uses its own muted preview deck. NAudio handles WASAPI and a 1,024-point FFT on the first channel.

Show format version 1 uses stable GUIDs and relative paths. The library writes public credit data alongside imported cues. Device preferences and the library store live under `%LOCALAPPDATA%\StageCue`. Keep that directory out of the repository.

The library uses the [Pixabay video API](https://pixabay.com/api/docs/) and [Pexels video search](https://www.pexels.com/api/documentation/). It caches successful searches for 24 hours, applies filters per result page and fetches video only on preview or import. Imports check the container header, available length information and opening frames. Rehearse the full clip to catch problems later in the file.

## Demo media

[DemoMaker](../DemoMaker/Program.cs) generates the original ten animations and backing track. Playback uses Windows Media Foundation. Only regenerating the demo or making the optional test clip needs FFmpeg.

To render a separate copy without editing the checked-in media, install FFmpeg with libx264 on your PATH and run the command below. The generator overwrites matching filenames in its destination.

```powershell
dotnet run --project .\DemoMaker\DemoMaker.csproj -c Release -- ffmpeg .\artifacts\generated-demo
```
