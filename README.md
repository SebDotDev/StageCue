# StageCue

**Live video cues for Windows x64 · Version 0.3**

StageCue lets one operator run concert visuals from a laptop. Pick a song, see its clips in running order, and take a video live with a click, a key or a MIDI pad. The console shows **Live** and **Next** side by side. A separate projector window shows only the mixed picture.

![StageCue console with Ion Bloom live, Tidal Ring ready and eight numbered clips in First Light](docs/images/console.png)

## Run the demo

Use a Windows x64 desktop with Media Foundation, H.264 support and Direct3D 11. Install Git and the **[.NET 10 SDK for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)**. SDK **10.0.405** matches the checked-in package lock. The first restore needs access to NuGet or a populated package cache.

In PowerShell, run these commands from a folder where you want to keep the project.

```powershell
git clone https://github.com/SebDotDev/StageCue.git
Set-Location .\StageCue
dotnet --version
dotnet restore .\StageCue\StageCue.csproj --locked-mode
dotnet run --project .\StageCue\StageCue.csproj -c Release --no-restore
```

**Night Signal** opens in single-screen rehearsal mode with ten original loops and a backing track. Projection and sound start off. No API keys, MIDI hardware or extra media are needed.

Try this first. Click **Equinox** to see its two clips while **Ion Bloom** keeps playing. Click **Solar Drift** to crossfade to it. Press **B**, choose another clip under black, then press **B** again to reveal it.

| Demo control | What happens |
| --- | --- |
| **Space** | Take the next cue, crossing into the next song when needed. |
| **1** / **2** | Enter or advance within **First Light** / **Equinox**. The last clip holds. |
| **A** | Take **Afterglow** directly. |
| **B** | Fade to black or restore the picture. Backing audio continues. |
| **P** | Play or pause backing. Select **First Light** for the demo track and start with low volume. |
| **Ctrl+S** | Save the show. The demo prompts for a working copy. |
| **Esc** | Cancel a drag. On the console outside a drag, stop projection. |

## Build a set

1. Choose **New** to create a show folder or **Save copy** to adapt the demo. Add songs with **+ Song**.
2. Select a song. Use **+ Clips** or drop files from Explorer into the two-row grid. Start with H.264 MP4 files at 1080p or below. StageCue copies imports into the show's `Media` folder.
3. Drag a thumbnail to the mint insertion line. Drop on the right half of the last tile to move it to the end. Scroll for more clips. Reordering preserves the playing clip and its bindings, and updates the preloaded successor. Use **···** to rename, remove or change looping.
4. Set **Crossfade** or **Through black** and a duration of **0–8 seconds**. For a timed cue, wait for **READY**. A direct take can take up to three seconds to load. A failed load leaves the current picture in place. Wait for a mix to finish before requesting the next one.

### Keyboard, MIDI and audio

In **Key & MIDI mapper**, select a MIDI device if needed. Choose **New binding → action → Learn input**, press a single key, MIDI note or momentary CC button, then **Apply binding → Done** and save. Keep the console in focus. **Next in song** stays inside its assigned song. A CC fires at 64 or above and rearms below 64.

Video audio is muted. Select a song and add a WAV or MP3 backing track with **+ Track**. Stop the current track before starting another. For reactive glow and brightness, use the backing track or select **Live mixer** under **Audio & screens**. Enable capture for that session and adjust sensitivity against the meter. Mixer input feeds analysis only.

## Find and preview clips

Open **Clip Library** beside **+ Clips**. Click a result to watch a silent preview on the console. The current mix and backing continue while grid takes and mapped triggers are paused. **Blackout** stays available.

![Offline Clip Library previewing Solar Drift privately while Ion Bloom stays live](docs/images/clip-library.png)

- **Try it offline.** The screenshot shows the included original demo clips. On page 2, [drag Solar Drift between tiles](docs/images/drag-to-song.png), drop it on a song to append, or use **Add to**. Importing never takes a clip live.
- **Search online.** In **API keys**, save a [Pixabay key](https://pixabay.com/api/docs/) or an existing [Pexels key](https://www.pexels.com/api/). Either provider works independently. Choose a source, enter keywords, set orientation, resolution and duration filters, then click **Search**.
- **Without a Pexels key**, type a query and choose **Search Pexels on web**. Download a clip you have permission to use, then drag it from Explorer. Browser imports lack the automatic creator and source credits of API imports.
- **Keep a clip offline.** A star bookmarks a result on this PC. To keep the video, add it to a song, wait for **Added offline**, then **Save show**. Click **Back to console** to resume cueing.

## Take the show to a venue

**Move the whole show folder**, including `show.json` and `Media\`. Clip paths are relative. Keyboard and MIDI mappings travel with the show. Device selections, favorites and Windows-protected API keys stay on the local PC.

1. Open `show.json` on the show computer. **Check media** checks file presence. Rehearse each clip, loop, transition and backing track offline.
2. Set Windows to **Extend**. In **Audio & screens**, choose the locked operator display and a different projector display. Apply, click **Project** and confirm the destination.
3. Test blackout and **Stop output** before the audience arrives. A display change can stop projection. Recheck both assignments before restarting. Run a full rehearsal with the actual hardware and keep a backup playback option.

## Test and publish

From the repository root, run the [diagnostic script](scripts/Test-StageCue.ps1) in a signed-in Windows desktop session. It builds the app and runs both diagnostic modes. Results and UI snapshots go to `artifacts\checks`. The library tests use simulated HTTP responses and local video. They do not test live accounts or venue equipment.

```powershell
.\scripts\Test-StageCue.ps1
```

To build a self-contained Windows x64 folder after the locked restore, run the following in PowerShell.

```powershell
dotnet publish .\StageCue\StageCue.csproj -c Release --no-restore -o .\artifacts\StageCue
Copy-Item .\docs\quick-start.txt .\artifacts\StageCue\
Copy-Item .\Licenses .\artifacts\StageCue\ -Recurse -Force
```

Distribute the entire `artifacts\StageCue` folder. Keep `Demo` next to `StageCue.exe`. The destination PC needs the Windows media and graphics components listed above and can run the app without a separate .NET installation.

[Operator quick guide](docs/quick-start.txt) · [Development and diagnostics](docs/development.md) · [Third-party notices](Licenses/)
