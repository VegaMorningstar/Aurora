# Aurora for the phone

Aurora's player and playlists as a web app for the Home Screen, laid out for an iPhone 16 (393 × 852). It keeps the round control, the emoji playlists, search, shuffle, loop, the default song and the light and dark look. The sky, the moon and the globe stay on the desktop.

The songs are kept on the phone, inside the app. They are never uploaded, and nothing of them is in this repository.

## Putting it on an iPhone

The app has to come from an `https` address: GitHub Pages will do. In the repository's **Settings > Pages**, choose **GitHub Actions** as the source. `.github/workflows/pages.yml` then publishes the app after every push that changes it, at `https://<name>.github.io/Aurora/phone/`.

1. Open that address in Safari, tap **Share**, then **Add to Home Screen**.
2. On the computer, run `node phone/serve.mjs --lan`. It prints an address ending in `/get`. Open it in Safari on the same Wi-Fi, and tap each playlist to save its zip to Files.
3. Open Aurora **from its new icon**, press **+**, and choose the zips.
4. Delete the zips from Files, and stop `serve.mjs` with Ctrl+C.

While `serve.mjs --lan` runs, anyone on the same Wi-Fi can reach the songs. Removing the app from the phone removes its songs too.

## Trying it on the computer

```powershell
node phone/serve.mjs
```

Then open http://localhost:8720. It plays the folders named in `songs-folder.txt`, and needs only Node 22 or later.

## The files

| File | What is in it |
|---|---|
| `index.html`, `app.css` | The layout and the look |
| `app.js` | The playlists, the player, the Lock Screen buttons |
| `store.js` | Keeps songs on the phone, and reads zips |
| `tags.js` | Titles, artists, covers and lengths from MP3s |
| `sw.js` | Opens the app with no connection. **Raise `VERSION` after any change**, or phones keep the old files |
| `serve.mjs` | Runs it on the computer, and offers the playlists as zips |

The sound goes straight to the speaker, not through Web Audio, because an iPhone silences Web Audio when it locks.
