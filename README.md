# Aurora

A quiet northern-lights visualizer and music player for the Windows desktop.

Waves of blue, purple, teal and orange move behind your windows in time with whatever the computer is playing, with the Summer Triangle overhead. A small see-through player sits in the corner, and a treble clef button opens your playlists.

![Aurora on a Windows desktop, with the moon in its dial on the left, the celestial globe on the right and the player below](docs/moon-and-globe.jpg)

## What it does

**The sky**

- Reacts to any sound the computer plays, not only songs from Aurora.
- Sits just above the wallpaper, so it never covers a window.
- Draws the Lyra, Cygnus and Aquila constellations, with a soft twinkle on Vega, Deneb and Altair.
- Types a quote of your own in the bottom right corner as it starts, and changes it with a button on the player.
- Rests when there is no sound, or when a full-screen or maximised window hides the desktop.

**The moon and the globe**

- The moon button brings them in from the top corners of the desktop, with the edges darkened in an oval, and sends them out again.
- The moon is tonight's, lit from the true side and, while it is above the horizon in Abu Dhabi, tilted the way it stands in the sky there. Round it is the bezel of a diver's watch, marked with the days since the new moon: black for those that have gone, white for those to come. The Roman numeral is the date of the next full moon; the month is at nine o'clock and the year at three.
- The celestial globe carries the constellations as painted figures, with the stars, sun, moon and planets in their true places.
- It can show the sky over Abu Dhabi as it is now: overhead in the middle, and the horizon at the brass ring.
- Pressing Vega, the bright star at the top, turns the globe to the Summer Triangle.
- Pressing Deneb, the bright star on the left, calls up two rulers, with or without the moon and the globe, up the left edge and along the bottom, in true centimetres: the screen itself says how large it is. Each has two markers to drag, and the distances between them are written at the top left.
- The moon and the globe can be moved and resized, and are found where they were left.
- Everything is worked out from the date. Nothing is looked up online.

![The moon's dial at eight points of its month, from new moon to the last thin crescent](docs/moon-phases.png)

**The player**

- Play, previous, next, loop, song position and volume, all on one round control with no frame.
- An orange slider sets how strongly the aurora responds to the music.
- The sun button switches between light and dark with a small eclipse.
- The moon button shows tonight's phase, and opens the moon and the globe.
- One button starts and stops the sky.
- A speaker button mutes the whole computer, and a thin pink band sets its volume.
- The sun slides down its orbit to dim a laptop's screen, and back up to brighten it.

**The playlists**

- Every folder of songs becomes a playlist, named with emojis taken from the folder's name.
- Cover art, titles and artists are read from the MP3 files.
- Search, shuffle, and a light and dark look that follows Windows.

![The player and its playlist window on the desktop](docs/desktop-playlists.jpg)

![The playlist window: dark, with the playlist rail opened, and light](docs/playlists.png)

## Setting it up

You need Windows 10 or 11. Nothing else has to be installed: it builds with the C# compiler that comes with Windows.

1. Clone or download this repository.
2. Build it, from a PowerShell window in the folder:

   ```powershell
   powershell -ExecutionPolicy Bypass -File build.ps1
   ```

3. Open `songs-folder.txt`, which the build creates, and **put the path to your songs folder** in place of the placeholder:

   ```text
   D:\Music\Playlists
   ```

   A path starting with `..` is taken from Aurora's own folder. Keep Aurora beside your playlists, write `..\Playlists`, and you can move the two together.

4. Double-click `AuroraVisualizer.exe` to open the player. For a one-click start, make a desktop shortcut to it.

The quotes in the corner of the desktop are in `quotes.txt`, which the build also creates: write your own in place of the examples, with an empty line between quotes.

`songs-folder.txt` and `quotes.txt` stay on your computer and are never committed. To leave a song out, add a line such as `skip: part of the file name`. To have Aurora open on the same song every time, play it from the playlist window and press **Set as default**, which adds a line such as `default: Cocktail\001 - First song.mp3`; it plays until you pick something else with the treble clef button. Without that line, Aurora opens on the playlist you picked last.

## Arranging your songs

Each folder inside your songs folder is one playlist, holding MP3 files:

```text
Playlists/
  Cocktail/
    001 - First song.mp3
    002 - Second song.mp3
  Sparkles and Moon/
    ...
```

These words in a folder's name become its emojis:

| Word | Emoji | Word | Emoji |
|---|---|---|---|
| Autumn | 🍂 | Heart | ❤️ |
| Halloween | 🎃 | Snowflake | ❄️ |
| Christmas | 🎄 | Songs | 🎵 |
| Butterfly | 🦋 | Sparkles | ✨ |
| Cheers | 🥂 | Moon | 🌙 |
| Cocktail | 🍸 | Zindagi | 🤿🪂🐂 |
| Devil | 😈 | anything else | 🎵 |

## Controls

| Action | How |
|---|---|
| Play or pause | Click the centre button, or press Space |
| Move the player | Drag the centre button |
| Resize the player | Scroll over it |
| Previous and next | The side buttons, or the arrow keys |
| Loop the song | The top button, or press L |
| Minimise the player | The dash, the left ear on the start/stop button, or right-click the player |
| Close everything: the player, the sky, the moon and the globe | The red cross, the right ear on the start/stop button, or right-click the player |
| Mute or unmute the computer | The speaker, the left ear on the treble clef button |
| Change the quote on the desktop | The violet arrow, the right ear on the treble clef button |
| Change the computer's volume | The pink band round the treble clef button |
| Change the screen's brightness | Drag the sun down or up its orbit, on a laptop's own screen |
| Open the playlists | The treble clef button |
| Show or hide the moon and the globe | The moon button |
| See the moon at another time of its month | Drag the arrow round its dial; click the marker at the top, with the white dot, to return to now |
| Move the moon or the globe | Drag the moon itself, or the globe's brass ring; double-click there to put it back as it was at first |
| Resize the moon or the globe | Scroll over it |
| Turn the globe | Drag it; double-click to put it back |
| Show the sky overhead now | Double-click the globe while it is at rest; again to go back |
| Show or hide the rulers | Click Deneb, the bright star on the left |
| Measure something on the screen | Drag the two markers of either ruler; the distance is written at the top left |
| Show the Summer Triangle | Click Vega, the bright star at the top; click again to return |

## Making it fit your wallpaper

The aurora is shaped around one particular mountain wallpaper on a 1920 × 1080 screen. The wallpaper is not included. For a different picture, change the mountain ridge in `src/Renderer.cs` and the star positions in `src/Constellations.cs`. Other screen sizes scale from the same layout.

The sky overhead is the one over Abu Dhabi. For another place, change `Latitude` and `Longitude` in `src/Heavens.cs`; `Rest` there is the part of the sky the globe opens at.

To check the look against a picture without starting anything:

```powershell
.\AuroraVisualizer.exe --preview out.png loud my-wallpaper.jpg
```

## On an iPhone

The player and playlists also come as a web app for the Home Screen: see [phone](phone/README.md).

## Changing the code

[DEVELOPING.md](DEVELOPING.md) explains how the code is laid out and where to make common changes.

## Licence

[MIT](LICENSE) for Aurora's own code. The globe's artwork, star data, typefaces and calculations come from others, under their own licences: see [CREDITS.md](CREDITS.md).
