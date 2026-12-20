# Developing Aurora

How the code fits together and where to make a change. To install and use Aurora, see the [README](README.md).

## Build and run

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
.\AuroraVisualizer.exe
```

`build.ps1` compiles every `.cs` file in `src`, so a new file needs no extra step. It can be run while Aurora is open: the open copy keeps going, and the new build is used the next time Aurora starts.

The compiler is the one that comes with Windows and **only knows C# 5**. Newer syntax such as `$"..."`, `?.` and `nameof` will not build.

| Command | What it does |
|---|---|
| `AuroraVisualizer.exe` | Opens the player (`--control` does the same) |
| `AuroraVisualizer.exe --sky` | Starts the visualizer by itself |
| `AuroraVisualizer.exe --dashboard` | Shows the moon and the globe by themselves; add `vega` to begin at the Summer Triangle, or `deneb` to begin with the rulers |
| `AuroraVisualizer.exe --demo` | The visualizer with made-up sound, for measuring CPU; add `quiet` for silence |
| `AuroraVisualizer.exe --preview out.png loud photo.jpg` | Saves one picture of the sky over a photo, without opening anything |

## Three processes

The player, the visualizer and the dashboard (the moon and the globe) are the same `.exe` running up to three times. Each can be started and stopped without the others, and the dashboard costs nothing while it is off. The player's red cross closes all three. They share only these things, all by name:

| Shared | Where | Purpose |
|---|---|---|
| `AuroraVisualizer` mutex | `Program.cs` | Held while the visualizer runs, so the player knows |
| `AuroraVisualizer.Stop` event | `Program.cs` | The player sets it to ask the visualizer to fade out |
| `AuroraVisualizer.NextQuote` event | `Program.cs` | The player sets it to ask for the next quote |
| `AuroraVisualizer.Dashboard` mutex | `Program.cs` | Held while the dashboard runs |
| `AuroraVisualizer.Dashboard.Stop` event | `Program.cs` | The player sets it to put the dashboard away |
| `AuroraVisualizer.Dashboard.Vega` event | `Program.cs` | The visualizer sets it when Vega is pressed |
| `AuroraVisualizer.Dashboard.Deneb` event | `Program.cs` | The visualizer sets it when Deneb is pressed, for the rulers |
| `AuroraVisualizer.Dashboard.Up` event | `Program.cs` | Exists while the dashboard is in place: the visualizer moves its layers underneath and hides the quote |
| `AuroraVisualizer.Response` memory | `Response.cs` | The orange slider's value |

The visualizer is not connected to the songs. It listens to whatever the computer is playing.

## The files

**The sky**

| File in `src` | What is in it |
|---|---|
| `Overlay.cs` | The aurora's window: timing, fading in and out, resting when hidden or quiet |
| `Renderer.cs` | Draws the aurora; holds the mountain ridge and the colours of the curtains |
| `Audio.cs` | Listens to the sound and turns it into 32 levels |
| `Constellations.cs` | Draws the stars, once |
| `QuoteLayer.cs` | The quotes in the corner, and how they take turns |
| `Twinkle.cs` | The shimmer over Vega, Deneb and Altair |
| `StarButton.cs` | The places to press on Vega and Deneb |
| `DesktopLayer.cs` | Base for all of these windows and the dashboard's: just above the wallpaper, and click-through unless they say otherwise |

**The dashboard**

| File in `src` | What is in it |
|---|---|
| `Dashboard.cs` | Opens and closes it; the dark oval with its compass lines |
| `PlacedLayer.cs` | Base of the moon's window and the globe's: moving, resizing, and remembering both |
| `MoonLayer.cs` | The moon's window: turning it through its month |
| `GlobeLayer.cs` | The globe's window: turning it, moving it, and the views it goes back to |
| `GlobePicture.cs` | Draws the globe |
| `MoonPicture.cs` | Draws the moon and its dial |
| `Heavens.cs` | Where everything in the sky is, and the place it is seen from |
| `RulerLayer.cs` | The two rulers' windows: showing them, and dragging their markers |
| `Ruler.cs` | The marks of a ruler, and how large the screen really is |
| `Assets.cs` | Reads the files in `globe`, which the build puts inside the app |

`lib/astronomy.cs` is Astronomy Engine, with newer syntax rewritten for C# 5 and nothing else changed. `globe` holds the artwork, the stars, the moon's map and the typefaces.

**The player**

| File in `src` | What is in it |
|---|---|
| `ControlPanel.cs` | The player's window: mouse, keyboard, starting and stopping the sky |
| `Deck.cs` | What the player looks like, and its measurements |
| `Eclipse.cs` | The sun and moon buttons, and the eclipse between light and dark |
| `MoonPhase.cs` | The phase of the moon on its button |
| `Theme.cs` | The player's light and dark colours |
| `Player.cs` | Plays a list of songs |
| `SystemSound.cs` | The volume and mute of the whole computer |
| `Brightness.cs` | The brightness of a laptop's screen |
| `Songs.cs` | Finds playlists and songs, and reads `songs-folder.txt` and MP3 tags |
| `Library.cs`, `Library.xaml` | The playlist window: what it does, and its layout |

**Shared**

| File in `src` | What is in it |
|---|---|
| `Program.cs` | Reads the command line and starts one half or the other |
| `Surface.cs` | A see-through picture shown as a window |
| `Native.cs` | Windows functions and constants |
| `Response.cs` | The orange slider's value, shared by the two processes |

`make-icon.ps1` draws `icon.ico`.

## Common changes

- **Another wallpaper:** change `Ridge` in `Renderer.cs`, then `Deneb` and `Altair` in `Constellations.cs`. Both use a 1920 × 1080 screen and are scaled to the real one. Check the result with `--preview`.
- **The quotes in the corner:** the words are in `quotes.txt` beside the app (ignored by git; `quotes.example.txt` shows the layout). Their size, place and typing speed are in `QuoteLayer.cs`.
- **Where the moon and the globe stand at first, and their size:** `MoonAt`, `GlobeAt`, `MoonWidth` and `GlobeWidth` in `Dashboard.cs`.
- **How dark the edges are:** `Clear`, `Full` and `Darkest` in `VeilLayer`, in `Dashboard.cs`.
- **Aurora colours:** `Curtains` in `Renderer.cs`.
- **How lively it is:** `Gain` in `Response.cs` for the slider's range, and `Smooth` in `Audio.cs` for how fast it rises and falls.
- **Frame rate:** `ActiveMs` in `Overlay.cs`. This is the biggest single factor in CPU use.
- **A new playlist emoji:** add a PNG to `emoji`, then its word to the `Emoji` list in `Library.cs`.
- **A new button on the player:** draw it in `Deck.cs`, add its place to `Hit` in `ControlPanel.cs`, and act on it in `OnMouseDown`.

## Good to know

- The star window is one pixel row shorter than the screen. If it covered the whole screen, Windows would treat it as a full-screen app and turn on Do Not Disturb.
- The interfaces at the top of `Audio.cs` and `SystemSound.cs` must keep every method in order, including the unused ones.
- After changing anything that draws, check CPU use with `--demo`. The sky rests when a maximised window covers the desktop, except in `--demo`.

## Where settings are kept

| Setting | Place |
|---|---|
| Songs folder, skipped songs, default song | `songs-folder.txt` beside the app (ignored by git) |
| The quotes in the corner | `quotes.txt` beside the app (ignored by git) |
| Last playlist, light or dark, where the moon and the globe stand and their size | `%APPDATA%\Aurora` on each computer |
