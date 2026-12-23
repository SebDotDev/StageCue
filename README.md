# StageCue

**Live video cues for Windows x64 · Version 0.4**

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
3. To reorder, drag a thumbnail to the left or right edge of a tile and drop at the mint insertion line. Drop at the right edge of the last tile to move it to the end. Reordering preserves the playing clip and its bindings, and updates the preloaded successor. Use **···** to rename, remove or change looping.
4. Set **Crossfade** or **Through black** and a duration of **0–8 seconds**. For a timed cue, wait for **READY**. A direct take can take up to three seconds to load. A failed load leaves the current picture in place. Wait for a mix to finish before requesting the next one.

**Crossfade** brings the next scene up underneath the outgoing scene as it fades away. Both keep playing throughout the transition. **Through black** fades the current scene to black before revealing the next one. The mint button shows the selected mode. Set a duration above zero to see the fade.

### Stack layers in a scene

Drag a clip over the **center** of another thumbnail. When **+ Add overlay** appears, release to add the dragged video at 50% opacity. Both clips stay in their original positions. Move to an edge to reorder instead, or press **Esc** to cancel. To add a video from a different song, right-click the destination tile and choose a song and clip.

![Laser Garden over Sun Circuit with the add overlay target highlighted](docs/images/overlay.png)

Each clip tile is a scene. Click **Layers** on its thumbnail to open a private, muted preview. The original clip stays at the bottom. Add up to three overlays from other clips in the show or use **+ From file** for H.264 video, transparent PNG or JPEG. Choosing a clip uses its original video. Its own layers stay separate.

Choose a layer to move it up or down, set opacity, resize it or adjust its position. The first row is in front. Try **Screen** to blend bright lines over a dark background, **Add** for stronger highlights or **Normal** for a logo. The stack uses the base video's aspect ratio. Each video can loop independently.

Click **Apply layers** and save the show. If the clip is live, take it again to show the new stack. Transitions and blackout affect the whole picture. Rehearse layered transitions on the show computer because every video needs its own decoder.

### Keyboard, MIDI and audio

In **Key & MIDI mapper**, select a MIDI device if needed. Choose **New binding → action → Learn input**, press a single key, MIDI note or momentary CC button, then **Apply binding → Done** and save. Keep the console in focus. **Next in song** stays inside its assigned song. A CC fires at 64 or above and rearms below 64.

### Backing tracks

Select a song and use **+ Track** to attach an optional WAV or MP3. Use **Replace** to change the file or the song's **···** menu to detach it. Video audio stays muted. Browsing songs and taking video cues leave the backing alone.

To start a specific song from a pad, open **Key & MIDI mapper → New binding → Start backing / [song] → Learn input**. Press a note or momentary CC button, choose **Apply binding → Done** and save the show. Only songs with tracks appear in this action list. Each press starts that song from the beginning and replaces any current backing, even while another song is selected. Replacing a file keeps the binding. Detaching a track removes its start bindings. Use **Play / pause backing** to pause or resume, or **Stop backing** to stop.

### Audio reaction

Open **Audio reaction → Effects…** to preview a mix of glow, brightness, zoom, hue shift, RGB split and ripple. Set each effect's amount and choose **Full**, **Bass**, **Mids** or **Highs**. For example, try the **Bass pulse** preset, then add a little RGB split on the highs. Lower **Release** for snappier changes or raise it for a slower fade. **Classic** restores the original glow and brightness response.

![Private audio reaction preview with six independent band selectors and a silent test beat](docs/images/audio-effects.png)

Preview against the playing backing track, or choose **Live mixer** under **Audio & screens** and enable capture for the session. Mixer input feeds analysis only. **Test beat** works silently in the preview without a track or input device. Choose **Apply & enable** to use the settings throughout the show, adjust **Sensitivity** against the meter and save. The **Toggle audio reaction** binding switches the whole effect mix on or off.

## Find and preview clips

Open **Clip Library** beside **+ Clips**. Click a result to watch a silent preview on the console. The current mix and backing continue while grid takes and mapped triggers are paused. **Blackout** stays available.

![Offline Clip Library previewing Solar Drift privately while Ion Bloom stays live](docs/images/clip-library.png)

- **Try it offline.** The screenshot shows the included original demo clips. On page 2, [drag Solar Drift between tiles](docs/images/drag-to-song.png), drop it on a song to append, or use **Add to**. Importing never takes a clip live.
- **Search online.** In **API keys**, save a [Pixabay key](https://pixabay.com/api/docs/) or an existing [Pexels key](https://www.pexels.com/api/). Either provider works independently. Choose a source, enter keywords, set orientation, resolution and duration filters, then click **Search**.
- **Without a Pexels key**, type a query and choose **Search Pexels on web**. Download a clip you have permission to use, then drag it from Explorer. Browser imports lack the automatic creator and source credits of API imports.
- **Keep a clip offline.** A star bookmarks a result on this PC. To keep the video, add it to a song, wait for **Added offline**, then **Save show**. Click **Back to console** to resume cueing.

## Take the show to a venue

**Move the whole show folder**, including `show.json` and `Media\`. Clip paths are relative. Keyboard and MIDI mappings travel with the show. Device selections, favorites and Windows-protected API keys stay on the local PC. To open a saved show directly with playback stopped, run `StageCue.exe --show "C:\Shows\My show\show.json"`.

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
