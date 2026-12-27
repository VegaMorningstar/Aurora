// The songs kept on this device (IndexedDB), and putting new ones in.
import { readTags } from './tags.js';

let opening;
const open = () => opening ||= new Promise((yes, no) => {
  const ask = indexedDB.open('aurora', 1);
  ask.onupgradeneeded = () => ask.result.createObjectStore('songs', { keyPath: 'id' });
  ask.onsuccess = () => yes(ask.result);
  ask.onerror = () => { opening = null; no(ask.error); };
});

async function run(mode, work) {
  const db = await open();
  return new Promise((yes, no) => {
    const deal = db.transaction('songs', mode), ask = work(deal.objectStore('songs'));
    deal.oncomplete = () => yes(ask?.result);
    deal.onerror = deal.onabort = () => no(deal.error);
  });
}

// The audio in each record is a handle to a file on disk, so this does not load the music itself.
export const allSongs = () => run('readonly', s => s.getAll());
export const removeSongs = ids => run('readwrite', s => { ids.forEach(id => s.delete(id)); });

// Covers are kept small: they are only ever shown at up to a few hundred pixels.
async function smaller(cover) {
  if (!cover) return null;
  const whole = new Blob([cover.bytes], { type: cover.type });
  try {
    const image = await createImageBitmap(whole), side = Math.min(image.width, image.height), size = Math.min(480, side);
    const canvas = Object.assign(document.createElement('canvas'), { width: size, height: size });
    canvas.getContext('2d').drawImage(image, (image.width - side) / 2, (image.height - side) / 2, side, side, 0, 0, size, size);
    image.close();
    return await new Promise(done => canvas.toBlob(done, 'image/jpeg', .85)) || whole;
  } catch { return null; }      // a damaged picture: the song is still good
}

// Lists what is inside a zip without unpacking it.
async function* zipEntries(zip) {
  const bytes = async (from, to) => new DataView(await zip.slice(from, to).arrayBuffer());
  const start = Math.max(0, zip.size - 65557), tail = await bytes(start, zip.size);
  let end = tail.byteLength - 22;
  while (end >= 0 && tail.getUint32(end, true) !== 0x06054b50) end--;
  if (end < 0) throw new Error(`${zip.name} is not a complete zip`);
  const from = tail.getUint32(end + 16, true), list = await bytes(from, from + tail.getUint32(end + 12, true));
  for (let at = 0; at + 46 <= list.byteLength && list.getUint32(at, true) === 0x02014b50;) {
    const method = list.getUint16(at + 10, true), size = list.getUint32(at + 20, true);
    const name = list.getUint16(at + 28, true), more = list.getUint16(at + 30, true) + list.getUint16(at + 32, true);
    const path = new TextDecoder().decode(new Uint8Array(list.buffer, at + 46, name)), offset = list.getUint32(at + 42, true);
    at += 46 + name + more;
    yield {
      path, async read() {
        const head = await bytes(offset, offset + 30);
        const data = offset + 30 + head.getUint16(26, true) + head.getUint16(28, true), part = zip.slice(data, data + size);
        return method === 0 ? part.arrayBuffer()
          : new Response(part.stream().pipeThrough(new DecompressionStream('deflate-raw'))).arrayBuffer();
      }
    };
  }
}

const isSong = path => /\.mp3$/i.test(path) && !/(^|\/)(\.|__MACOSX)/.test(path);

// Every MP3 in the picked files: loose, in a folder, or in a zip.
async function findSongs(files, loose) {
  const found = [], failed = [];
  for (const file of files) {
    const path = file.webkitRelativePath || file.name;
    if (/\.zip$/i.test(file.name)) {
      try {
        for await (const entry of zipEntries(file)) if (isSong(entry.path)) {
          const parts = entry.path.split('/');
          found.push({ list: parts.at(-2) || file.name.replace(/( \(?\d+\)?)?\.zip$/i, ''), file: parts.at(-1), read: entry.read });
        }
      } catch (error) { failed.push(error.message); }
    } else if (isSong(path)) found.push({ list: path.split('/').at(-2) || loose, file: file.name, read: () => file.arrayBuffer() });
  }
  return { found, failed };
}

// Songs already here are replaced, never doubled. One at a time, so the memory of a phone is enough.
export async function addSongs(files, loose, progress) {
  const { found, failed } = await findSongs(files, loose);
  let added = 0;
  for (const [i, song] of found.entries()) {
    progress(i, found.length, song);
    try {
      const data = await song.read(), info = readTags(new Uint8Array(data), song.file);
      const record = {
        id: `${song.list}/${song.file}`, list: song.list, file: song.file, title: info.title, artist: info.artist,
        seconds: info.seconds, cover: await smaller(info.cover), audio: new Blob([data], { type: 'audio/mpeg' })
      };
      await run('readwrite', s => s.put(record));
      added++;
    } catch (error) {
      if (error?.name === 'QuotaExceededError') { failed.push('There is no more room on this device.'); break; }
      failed.push(song.file);
    }
  }
  return { added, failed };
}
