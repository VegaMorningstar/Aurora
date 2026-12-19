# Aurora

A quiet northern-lights visualizer and music player for the Windows desktop.

Waves of blue, purple, teal and orange move behind your windows in time with whatever the computer is playing, with the Summer Triangle overhead. A small see-through player sits in the corner, and a treble clef button opens your playlists.

![Aurora on a Windows desktop, with the player and the playlist window](docs/desktop-playlists.jpg)

## What it does

**The sky**

- Reacts to any sound the computer plays, not only songs from Aurora.
- Sits just above the wallpaper, so it never covers a window.
- Draws the Lyra, Cygnus and Aquila constellations, with a soft twinkle on Vega, Deneb and Altair.
- Types a quote of your own in the bottom right corner as it starts, and changes it with a button on the player.
- Rests when there is no sound, or when a full-screen or maximised window hides the desktop.

**The player**

- Play, previous, next, loop, song position and volume, all on one round control with no frame.
- An orange slider sets how strongly the aurora responds to the music.
- The sun button switches between light and dark with a small eclipse.
- The moon shows tonight's phase of the moon, worked out from the date.
- One button starts and stops the sky.
- A speaker button mutes the whole computer, and a thin pink band sets its volume.
- The sun slides down its orbit to dim a laptop's screen, and back up to brighten it.

**The playlists**

- Every folder of songs becomes a playlist, named with emojis taken from the folder's name.
- Cover art, titles and artists are read from the MP3 files.
- Search, shuffle, and a light and dark look that follows Windows.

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
| Minimise or close | The dash and the red cross, the two ears on the start/stop button, or right-click the player |
| Mute or unmute the computer | The speaker, the left ear on the treble clef button |
| Change the quote on the desktop | The violet arrow, the right ear on the treble clef button |
| Change the computer's volume | The pink band round the treble clef button |
| Change the screen's brightness | Drag the sun down or up its orbit, on a laptop's own screen |
| Open the playlists | The treble clef button |

## Making it fit your wallpaper

The aurora is shaped around one particular mountain wallpaper on a 1920 × 1080 screen. The wallpaper is not included. For a different picture, change the mountain ridge in `src/Renderer.cs` and the star positions in `src/Constellations.cs`. Other screen sizes scale from the same layout.

To check the look against a picture without starting anything:

```powershell
.\AuroraVisualizer.exe --preview out.png loud my-wallpaper.jpg
```

## Changing the code

[DEVELOPING.md](DEVELOPING.md) explains how the code is laid out and where to make common changes.

## Licence

[MIT](LICENSE)
