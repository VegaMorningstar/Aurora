// Runs Aurora for the phone from this computer. Needs only Node; nothing to install.
//   node serve.mjs          http://localhost:8720, this computer only, with your real playlists
//   node serve.mjs --lan    also for devices on the same Wi-Fi; /get offers each playlist as a zip
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { crc32 } from 'node:zlib';
import { pipeline } from 'node:stream';
import { fileURLToPath } from 'node:url';
import { readTags } from './tags.js';

const here = path.dirname(fileURLToPath(import.meta.url)), PORT = 8720;
const lan = process.argv.includes('--lan');

// The songs folder, skipped songs and default song are the ones the desktop Aurora uses.
const aurora = path.join(here, '..');
let root = '', wanted = '';
const skipped = [];
for (const raw of fs.readFileSync(path.join(aurora, 'songs-folder.txt'), 'utf8').replace(/^\uFEFF/, '').split(/\r?\n/)) {
  const line = raw.trim().replace(/^"|"$/g, '');
  if (!line || line.startsWith('#')) continue;
  if (/^skip:/i.test(line)) skipped.push(line.slice(5).trim().toLowerCase());
  else if (/^default:/i.test(line)) wanted = line.slice(8).trim().replaceAll('\\', '/');
  else root ||= path.resolve(aurora, line);
}

const songs = [];
for (const list of fs.readdirSync(root, { withFileTypes: true }).filter(d => d.isDirectory()).map(d => d.name))
  for (const file of fs.readdirSync(path.join(root, list)))
    if (/\.mp3$/i.test(file) && !skipped.some(s => s && file.toLowerCase().includes(s))) songs.push({ list, file, at: path.join(root, list, file) });
const lists = [...new Set(songs.map(s => s.list))];

let library;
const readLibrary = () => library ||= songs.map((s, i) => {
  const info = readTags(fs.readFileSync(s.at), s.file);
  s.cover = info.cover;
  return { id: `${s.list}/${s.file}`, list: s.list, file: s.file, title: info.title, artist: info.artist, seconds: info.seconds,
    url: `demo/audio/${i}`, cover: info.cover ? `demo/cover/${i}` : null };
});

// One playlist as a zip, sent as it is read. MP3s do not shrink, so they are stored as they are.
function zip(list, res, headOnly) {
  const files = songs.filter(s => s.list === list).map(s => ({ ...s, name: Buffer.from(`${list}/${s.file}`), size: fs.statSync(s.at).size }));
  const total = files.reduce((n, f) => n + f.size + 76 + f.name.length * 2, 22);
  res.writeHead(200, { 'Content-Type': 'application/zip', 'Content-Length': total,
    'Content-Disposition': `attachment; filename*=UTF-8''${encodeURIComponent(list)}.zip` });
  if (headOnly) return res.end();
  const fields = (f, crc) => {
    const b = Buffer.alloc(26);
    b.writeUInt16LE(20, 0); b.writeUInt16LE(0x800, 2); b.writeUInt16LE(0x21, 8);      // UTF-8 names; dated 1980
    b.writeUInt32LE(crc, 10); b.writeUInt32LE(f.size, 14); b.writeUInt32LE(f.size, 18); b.writeUInt16LE(f.name.length, 22);
    return b;
  };
  async function* parts() {
    const index = [];
    let at = 0;
    for (const f of files) {
      const data = await fs.promises.readFile(f.at), same = fields(f, crc32(data)), rest = Buffer.alloc(14);
      rest.writeUInt32LE(at, 10);
      index.push(Buffer.concat([Buffer.from('PK\x01\x02\x14\0', 'latin1'), same, rest.subarray(0, 14), f.name]));
      const head = Buffer.concat([Buffer.from('PK\x03\x04', 'latin1'), same, f.name]);
      at += head.length + data.length;
      yield head;
      yield data;
    }
    const all = Buffer.concat(index), end = Buffer.alloc(22);
    end.write('PK\x05\x06', 'latin1');
    end.writeUInt16LE(files.length, 8); end.writeUInt16LE(files.length, 10); end.writeUInt32LE(all.length, 12); end.writeUInt32LE(at, 16);
    yield all;
    yield end;
  }
  pipeline(parts, res, () => {});       // a cancelled download is not an error
}

const page = () => `<!doctype html><meta name="viewport" content="width=device-width"><title>Playlists for the phone</title>
<style>body{font:17px system-ui;background:#2d2d31;color:#f0eef8;max-width:32rem;margin:auto;padding:24px}a{display:flex;justify-content:space-between;
padding:16px;margin:8px 0;border-radius:14px;background:#38373d;color:inherit;text-decoration:none}span,p{color:#a29cb4}</style>
<h1>Playlists</h1><p>Tap each one to save it to Files. Then open Aurora, press + and choose the zips.</p>` + lists.map((l, i) => {
  const mb = songs.filter(s => s.list === l).reduce((n, s) => n + fs.statSync(s.at).size, 0) / 1e6;
  return `<a href="/get/${i}.zip">${l.replaceAll('&', '&amp;').replaceAll('<', '&lt;')}<span>${Math.round(mb)} MB</span></a>`;
}).join('');

const TYPES = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.png': 'image/png', '.webmanifest': 'application/manifest+json' };

http.createServer((req, res) => {
  const send = (code, type, body) => res.writeHead(code, { 'Content-Type': type, 'Cache-Control': 'no-store' }).end(body);
  let url, part;
  try { url = decodeURIComponent(new URL(req.url, 'http://x').pathname); } catch { return send(400, 'text/plain', 'Bad address'); }
  if (url === '/demo/library.json') return send(200, 'application/json', JSON.stringify({ songs: readLibrary(), start: wanted }));
  if ((part = url.match(/^\/demo\/cover\/(\d+)$/))) {
    readLibrary();
    const cover = songs[part[1]]?.cover;
    return cover ? send(200, cover.type, cover.bytes) : send(404, 'text/plain', 'None');
  }
  if ((part = url.match(/^\/demo\/audio\/(\d+)$/)) && songs[part[1]]) {
    const { at } = songs[part[1]], { size } = fs.statSync(at), range = /^bytes=(\d*)-(\d*)$/.exec(req.headers.range || '');
    let from = 0, to = size - 1;
    if (range && (range[1] || range[2])) {
      if (range[1]) { from = +range[1]; if (range[2]) to = Math.min(to, +range[2]); } else from = Math.max(0, size - range[2]);
      if (from > to) return res.writeHead(416, { 'Content-Range': `bytes */${size}` }).end();
    }
    res.writeHead(range ? 206 : 200, { 'Content-Type': 'audio/mpeg', 'Accept-Ranges': 'bytes', 'Content-Length': to - from + 1,
      ...(range && { 'Content-Range': `bytes ${from}-${to}/${size}` }) });
    return pipeline(fs.createReadStream(at, { start: from, end: to }), res, () => {});
  }
  if (url === '/get') return send(200, TYPES['.html'], page());
  if ((part = url.match(/^\/get\/(\d+)\.zip$/)) && lists[part[1]]) return zip(lists[part[1]], res, req.method === 'HEAD');
  const file = path.join(here, url === '/' ? 'index.html' : url);
  if (!file.startsWith(here + path.sep)) return send(403, 'text/plain', 'No');
  fs.readFile(file, (error, body) => error ? send(404, 'text/plain', 'Not found') : send(200, TYPES[path.extname(file)] || 'application/octet-stream', body));
}).listen(PORT, lan ? '0.0.0.0' : '127.0.0.1', () => {
  console.log(`Aurora for the phone: http://localhost:${PORT}  (${songs.length} songs in ${lists.length} playlists)`);
  if (lan) for (const all of Object.values(os.networkInterfaces())) for (const a of all)
    if (a.family === 'IPv4' && !a.internal) console.log(`On the same Wi-Fi: http://${a.address}:${PORT}   songs to download: http://${a.address}:${PORT}/get`);
}).on('error', error => { console.error(error.code === 'EADDRINUSE' ? `Port ${PORT} is already in use: Aurora may be running already.` : error.message); process.exit(1); });
