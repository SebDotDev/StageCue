# StageCue

**Live video cues for Windows x64 · Version 0.4.4**

**[Download StageCue for Windows x64](https://github.com/SebDotDev/StageCue/releases/latest/download/StageCue-Setup-x64.exe)** · [Release notes and SHA-256](https://github.com/SebDotDev/StageCue/releases/latest)

Run **StageCue-Setup-x64.exe** to install for your Windows account. Setup adds desktop and Start menu shortcuts and opens the demo. The installer includes the .NET runtime, hand tracking models and 24 gold astronaut and space loops. Windows may show an unknown publisher warning because the installer is unsigned. Keep personal shows outside the installation folder.

StageCue lets one operator run concert visuals from a laptop. Pick a song, see its clips in running order, and take a video live with a click, a key or a MIDI pad. The console shows **Live** and **Next** side by side. A separate projector window shows only the mixed picture.

![StageCue console with Ion Bloom live, Tidal Ring ready and eight numbered clips in First Light](docs/images/console.png)

## Count to midnight

Click **Count to midnight** in the top bar at any time. The countdown targets the next midnight in Mauritius (UTC+4) using the PC clock. It sits above every scene on **Live** and the projector. Keep switching cues, drawing or running autoplay. Your backing audio and private previews stay unchanged.

The final ten seconds fill the center of the picture. At zero, fireworks, confetti and **Happy New Year!** with the year continue until you click **End party**. Click **Stop countdown** to cancel early. **Blackout** hides all visuals while the clock keeps running. The overlay lasts for this session and is independent of saved shows.

## Open your downloaded clips

1. Download the **[Windows installer](https://github.com/SebDotDev/StageCue/releases/latest/download/StageCue-Setup-x64.exe)** and run it once. If you're updating, close StageCue first. GitHub's **Code → Download ZIP** contains the source code.
2. In StageCue choose **File → Open ZIP…**. Pick a zipped show, a clip bank, or a ZIP of videos and images. You can select several with **Ctrl**. StageCue extracts the media automatically. A show opens in rehearsal. A bank adds clips without switching your show.
3. Open **Clip Bank** and search if needed. **Select all → Add to song…** includes all matching clips, even those below the visible rows. Choose the destination and check the count before adding. Duplicate files and unavailable clips are skipped.
4. Select a song and click **Autoplay** beside **Edit scenes**. Enter 1–3,600 seconds per scene and choose whether to repeat the song or hold its final scene. **Start autoplay** plays now. **Enable on cue** arms a different song for later. Save with **Ctrl+S**.

Use **File → Imported shows** to reopen a local copy even after the ZIP is gone. Opening the same archive again keeps your saved edits. StageCue stores the working folders in `%LOCALAPPDATA%\StageCue\Imports` and keeps the original ZIP untouched. To transfer an edited show, use **Save copy** and zip the whole resulting folder, including `show.json` and `Media`. Each ZIP supports one show, up to 10,000 entries and 32 GiB of extracted media.

## Run from source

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

Click any heading on the left to expand or collapse it. Each show opens with **Setlist** expanded and **Clip Bank** and **Backing Track** folded. Collapse Setlist to bring the other headings up to the top.

Open **Clip Bank** to browse the current show, your other installed collections and the demo. Use **Clip Library** to import more media.

**Auto 12s** overrides individual song timers and repeats the whole setlist. Uncheck it to return to the song settings. Blackout pauses the timer. To stop a song's timer, choose **Autoplay → Turn off**.

Open **File** for **New show**, **Open show**, **Open ZIP**, **Imported shows**, **Save**, **Save copy** and **Load demo**. Open **Setup** for **Key & MIDI mapper** and **Audio & screens**. **Project** stays on the top bar.

| Demo control | What happens |
| --- | --- |
| **Space** | Take the next cue, crossing into the next song when needed. |
| **1** / **2** | Enter or advance within **First Light** / **Equinox**. The last clip holds. |
| **A** | Take **Afterglow** directly. |
| **B** | Fade to black or restore the picture. Backing audio continues. |
| **P** | Play or pause backing. Select **First Light** for the demo track and start with low volume. |
| **Ctrl+S** | Save the show. The demo prompts for a working copy. |
| **Esc** | Cancel a drag. On the console outside a drag, stop projection. |

## Play the gold astronaut loops

Open **Clip Library**, choose **♫ Plus près des étoiles · Or solaire** in the source list and click **Add full song**. Click a scene to start its video. Try **Le passage** for the first chorus and **Visière d’or** for a close-up of Earth reflected in the helmet. Each of the 24 silent MP4s plays for 16 seconds and repeats until you take another cue. Use **Space** to advance with the default next-cue binding.

The moving camera, reflections and drifting dust are rendered into the videos. For an extra live layer, click **Draw** in the Live header, choose **Dust** and **Trail**, and drag on the black pad. The next cue clears the temporary trail. Attach your own rehearsal recording with **+ Track** if needed.

The collection includes four animated adaptations of Webb observations. Keep the [credits and cue notes](Loops/Gold%20-%20Or%20solaire.txt) with your visuals. See the [scene overview](docs/images/or-solaire.jpg).

## Build a set

1. Choose **File → New show** to create a show folder or **File → Save copy** to adapt the demo. Add songs with **+ Song**.
2. Select a song. Use **+ Clips** or drop files from Explorer into the two-row grid. Start with H.264 MP4 files at 1080p or below. StageCue copies imports into the show's `Media` folder.
3. To reorder, drag a thumbnail to the left or right edge of a tile and drop at the mint insertion line. Drop at the right edge of the last tile to move it to the end. Reordering preserves the playing clip and its bindings, and updates the preloaded successor. Use **···** to rename, remove or change looping.
4. Set **Crossfade** or **Through black** and a duration of **0–8 seconds**. For a timed cue, wait for **READY**. A direct take can take up to three seconds to load. A failed load leaves the current picture in place. Wait for a mix to finish before requesting the next one.

**Crossfade** brings the next scene up underneath the outgoing scene as it fades away. Both keep playing throughout the transition. **Through black** fades the current scene to black before revealing the next one. The mint button shows the selected mode. Set a duration above zero to see the fade.

### Stack layers in a scene

Drag a clip over the **center** of another thumbnail. When **+ Add overlay** appears, release to add the dragged video at 50% opacity. Both clips stay in their original positions. Move to an edge to reorder instead, or press **Esc** to cancel. To add a video from a different song, right-click the destination tile and choose a song and clip.

![Laser Garden over Sun Circuit with the add overlay target highlighted](docs/images/overlay.png)

Click **Layers** on a thumbnail. Every layer has an opacity slider and a percentage. Drag the sliders while watching the preview. The top row sits in front. Reducing its opacity reveals the layers below it. The base fades to black.

![Independent opacity controls for the videos, drawing, effects and base](docs/images/layers.png)

Pick a clip below the preview and click **+ Add layer**, or select one or more files with **+ From file**. A scene can hold three videos or images above its base. Click **Remove** on the added layer’s row to remove it from the scene. The source file stays in place. Removing the last overlay restores a fully hidden base. Open **More controls** to reorder, resize, position, blend or loop media. **Picture FX** affects the layers below it. Move a transparent logo above Picture FX to keep it sharp while the background pulses.

Under **More controls**, **+ Drawing** appends another scene's paths in one undo step. **Copy picture FX** replaces the picture settings. Both preserve the scene’s audio levels and particle reaction. Click **Apply changes** and save. Opacity changes alone take effect without restarting playback. Take a live scene again after changing the stack. Rehearse on the show laptop because each video uses a decoder.

### Keyboard, MIDI and audio

In **Key & MIDI mapper**, select a MIDI device if needed. Choose **New binding → action → Learn input**, press a single key, MIDI note or momentary CC button, then **Apply binding → Done** and save. Keep the console in focus. **Next in song** stays inside its assigned song. A CC fires at 64 or above and rearms below 64.

### Backing tracks

Select a song and use **+ Track** to attach an optional WAV or MP3. Use **Replace** to change the file or the song's **···** menu to detach it. Video audio stays muted. Browsing songs leaves playback alone. Taking a scene can change the backing level while the same track keeps playing.

To start a specific song from a pad, open **Key & MIDI mapper → New binding → Start backing / [song] → Learn input**. Press a note or momentary CC button, choose **Apply binding → Done** and save the show. Only songs with tracks appear in this action list. Each press starts that song from the beginning and replaces any current backing, even while another song is selected. Replacing a file keeps the binding. Detaching a track removes its start bindings. Use **Play / pause backing** to pause or resume, or **Stop backing** to stop.

### Draw from the console

Click **Draw** in the **Live** header or beside **Song FX**. Drag across the black pad that replaces the Next preview and cue controls. The pad shows your strokes alone. Watch the Live picture to see the result over the video. **Trail** fades naturally, **Follow** lifts immediately and **Keep** adds an editable path to the scene.

![Drawing ink on a black pad beside the live scene](docs/images/draw-pad.png)

**Ink** and **Dust** spread around your gesture, then drift in changing currents. Increase **Spread** for wider, looser movement. Raise **Closeness** to bring it back toward your path. **Neon** follows your hand exactly. The black-and-white ring marks the brush position on the operator display only.

Click **Hex** beside the swatches to type or paste a color such as `#FFDC45` or `FC3`. Check the preview, then press Enter or click **Apply**. **Opacity** ranges from 0% (invisible) to 100%. It changes the brush for new strokes. To adjust an existing path, use **Edit stroke** in the scene editor.

Draw and the scene editor share the last brush, color, mode, fade time and sliders on this PC. Closing the pad or editor remembers these settings across restarts. Each tile also has a **Draw** button. The live tile draws on air. Other tiles open a **Private** pad. Use **Keep** to save paths there. **Take live** switches to that scene with its kept paths. Click **File → Save** to store kept paths with the show. **Done** restores Next.

**Neon** is a solid line. Use **Size** to set its width. Switch to **Ink** or **Dust** to see the particle controls, including **Density** and **Closeness**.

Click or double-click a scene thumbnail to take it once. StageCue closes the pad, clears temporary ink and restores Next before the transition. **Next cue**, keyboard and MIDI cue changes do the same. Paths drawn in **Keep** stay with their scene.

### Draw in the scene editor

Select a song and click **Edit scenes** above the grid. The numbered list on the left shows the whole song. Choose a scene by name or use **Page Up** and **Page Down**. Switching scenes keeps your drafts and leaves live playback alone.

![Fading ink trail over Ion Bloom in the private scene editor](docs/images/drawing.png)

1. In **Draw & particles**, drag to draw with **Ink**. **Trail** lets the pigment drift and fade over 2.4 seconds. Set **Fade time** from 0.3 to 5 seconds. Try **Dust** for fine grains. **Follow** clears the effect immediately as the brush moves. Choose **Keep strokes** for paths you can edit and save.
2. Use **Neon** for a solid line. Try **Sparks**, **Fireflies**, **Confetti**, **Stars** or **Ripples** for continuous animation. Choose the rainbow swatch to mix colors. Adjust the sliders before drawing or click **Edit stroke** to adjust the last stroke. Click another path to select it. **Done editing** restores your settings for the next stroke.
3. Use **Erase stroke** and click near a path to remove it. Choose a brush to resume painting. **Undo** and **Redo** work per scene, including after **Clear**. Their shortcuts are **Ctrl+Z** and **Ctrl+Y**.
4. Edit more scenes, then click **Apply changes** to keep all drafts or **Cancel** to discard them. Applying updates any live scene immediately. Press **Ctrl+S** on the console to save the show. Painted paths stay with the scene and animate each time it plays.

**Density** changes the particle count. **Closeness** pulls more particles toward the path as you raise it. **Spread** sets their outer reach. For a bright trail with a few sparks flying farther out, try 1.5× density, 2× closeness and 1× spread. **Size** changes the width of the marks. **Speed** sets the animation rate. **Reset** returns opacity to 100% and the other sliders to 1×. The renderer caps particle counts in busy scenes. Lower density first if your laptop struggles.

**To draw during a performance**, select the scene marked **LIVE** and click **Draw live**. The current drawing draft, new strokes and edits appear on the program output. Hover stays private. **Stop live**, changing tabs or selecting another scene returns the output to the previously applied drawing. **Blackout** controls the actual output even in private preview. The editor pauses mapped triggers while open.

### Make particles move to the beat

**Audio spread** starts off in every scene. In **Draw & particles**, enable it only where you want movement. Choose **Bass** for kicks, or try **Mids**, **Highs** or **Full**. Start with **Push** at 100% and **Return** at 240 ms. A full-strength hit doubles the travel distance at 100%. Lower Return for a quicker recovery. **Test beat** simulates sound privately. Neon lines stay still.

The scene uses the backing track or live mixer selected in **Audio & screens**. Turn on **React to audio** in **Audio & FX**, leave the show’s reaction master on and raise **Input gain** above zero. Silence lets particles settle back into their usual motion. Mouse drawing works with or without audio.

### Draw with a webcam

Choose **Edit scenes → Webcam**. Select a webcam, click **Start camera** and hold one hand in view with the palm facing the camera. The circles show what the camera is tracking. Try **Index only** or **All fingers**. **Mirror** reverses horizontal movement.

![Simulated five-finger gesture in the private Webcam preview](docs/images/webcam.png)

Choose a brush and color, then click **Start drawing**. In **Trail**, each extended fingertip leaves its own fading path. Close your hand to lift the brushes or click **Pause** to clear the trails immediately. Choose **Keep strokes** for permanent paths. **Undo** removes one saved gesture at a time. For projection, select **Draw live** before **Start drawing**. The camera image and fingertip markers stay private. **Stop camera**, switching scenes or tabs, or leaving the editor stops tracking. Apply and save to keep the paths.

The CPU tracker runs locally with bundled models. It follows one hand at a time. Use even lighting and a clear background. If the camera is blocked, check desktop camera access in Windows Settings and close other camera apps. Performance depends on the laptop, media and number of layers.

### Set audio and visuals per scene

Click **Edit** on a thumbnail to open **Audio & FX** for that scene. Clicking the picture still takes it live. Try editing **Tidal Ring** while **Ion Bloom** is playing. Turn on **Test beat**, choose **Bass pulse**, set **Input gain** to 2.5× and **Backing level** to 60%. Choose **Apply changes**, then press **Space** to see the transition. Press **Ctrl+S** to keep the changes.

![Tidal Ring with private test beat, input gain, backing level and independent visual controls](docs/images/audio-effects.png)

| Open | What it changes |
| --- | --- |
| **Show FX** under Audio reaction | Defaults for the whole show. The console sliders also edit these defaults. |
| **Song FX** above the grid | Defaults for the selected song. Other songs keep their settings. |
| **Edit → Audio & FX** on a tile | Only the highlighted scene, including its layers. Switch scenes in the list to edit several together. |

Each row follows its parent until you change it. A mint **Edit** button marks a drawing or custom settings. Use **↶** to reset one row, or **Use song defaults** to clear the scene's audio and effect overrides while keeping its drawing. **Use show defaults** does the same for a song. Live and Next show which effect settings are in use.

- **Clip speed** ranges from 0.25× to 2×. Move the slider under **Show defaults** to change the live speed, or open **Song FX** or a scene's **Edit → Audio & FX** to preview a local speed before applying it. A scene setting takes priority over the song, which takes priority over the show. Use **↶** beside the speed slider to follow the parent again. All video layers share the speed. Backing audio, drawing trails and transitions keep their normal timing.
- **Input gain** controls how strongly the backing track or mixer drives the visuals. Choose **Audio & screens → Live mixer** and enable capture to analyze external sound. Mixer input stays silent. **Test beat** runs only in the private preview.
- **Backing level** scales the backing track against the **Master** volume on this PC. A 60% scene at 65% master gives 39% output. Once a scene is live, its level follows the visuals, even if a different song's backing is playing. The level moves smoothly between scenes and holds during blackout. Lowering it leaves the visual analysis intact.
- **Picture** sets glow, brightness and scanlines. **React to audio** adds glow, brightness, zoom, hue shift, RGB split and ripple. Each effect has a band and amount. Set the amount to zero to disable it. Lower **Release** for a faster decay. **Classic** restores the original reaction settings. The **Audio reaction** master and **Toggle audio reaction** binding can bypass all reactions together.

## Find and preview clips

### Browse the current show

Expand **Clip Bank** on the left. Search by clip, song or filename, with or without accents. **Square tiles** fits six thumbnails across. **This show only** filters out external sources. Hover over any clip for a larger private preview. Move away to close it.

Right-click a thumbnail and choose a song to append a cue. Repeat for another song to share the media with independent clip settings. Press **Ctrl+S** to save. The bank loads the optional **StageCue Bank** folder beside the program folder. Assigning an external clip copies its media into the open show.

Click to pin the private preview. For clips in the current show, **Show in song** returns to that clip's position without changing playback. **Take live** switches to the previewed clip using the current transition.

![Clip Bank with square tiles and a private hover preview of Tidal Ring](docs/images/clip-bank.png)

### Import clips

Open **Clip Library** beside **+ Clips**. Click a result to watch a silent preview on the console. The current mix and backing continue while grid takes and mapped triggers are paused. **Blackout** stays available.

When song collections are installed, choose a title marked **♫** in the source list. **Add full song** copies all its loops in order, even from a filtered page. If the title is already in the setlist, **Show in setlist** returns to it with your edits intact. Add your own recording with **+ Track**, then save. On this console you can also search **Installed loops** without typing accents.

![Offline Clip Library previewing Solar Drift privately while Ion Bloom stays live](docs/images/clip-library.png)

- **Try it offline.** The screenshot shows the included original demo clips. On page 2, [drag Solar Drift between tiles](docs/images/drag-to-song.png), drop it on a song to append, or use **Add to**. Importing never takes a clip live.
- **Use installed loops.** Where a local pack is installed, choose **Installed loops** in Clip Library. Search by name, creator or tag and drag a clip into your song. Preview and import work offline. The show keeps its own copy of each imported clip and its source credit.
- **Search online.** In **API keys**, save a [Pixabay key](https://pixabay.com/api/docs/) or an existing [Pexels key](https://www.pexels.com/api/). Either provider works independently. Choose a source, enter keywords, set orientation, resolution and duration filters, then click **Search**.
- **Without a Pexels key**, type a query and choose **Search Pexels on web**. Download a clip you have permission to use, then drag it from Explorer. Browser imports lack the automatic creator and source credits of API imports.
- **Keep a clip offline.** A star bookmarks a result on this PC. To keep the video, add it to a song, wait for **Added offline**, then **Save show**. Click **Back to console** to resume cueing.

## Take the show to a venue

**Move the whole show folder**, including `show.json` and `Media\`. Clip paths are relative. Keyboard and MIDI mappings travel with the show. Device selections, favorites and Windows-protected API keys stay on the local PC. To open a saved show directly with playback stopped, run `StageCue.exe --show "C:\Shows\My show\show.json"`.

To start with the first scene playing on the console, run `StageCue.exe --rehearse "C:\Shows\My show\show.json"`. Projection and sound stay off until you start them.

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
