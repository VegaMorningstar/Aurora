// Reads title, artist, cover and length out of an MP3 (a port of Aurora's Songs.cs).

const big = (b, at, bytes, bits) => {
  let value = 0;
  for (let i = 0; i < bytes; i++) value = value * 2 ** bits + b[at + i];
  return value;
};

// File name without its extension and the leading "001 - ".
export const songName = file => file.replace(/\.[^.]+$/, '').replace(/^\d+ - /, '');

function words(b) {
  const kind = b[0];
  let encoding = ['windows-1252', 'utf-16le', 'utf-16be', 'utf-8'][kind] || 'windows-1252', from = 1;
  if (kind === 1 && b.length >= 3) {
    if (b[1] === 0xFE) encoding = 'utf-16be';
    from = 3;
  }
  return new TextDecoder(encoding).decode(b.subarray(from)).split('\0')[0].trim();
}

// The picture starts at the first JPEG or PNG signature in the frame.
function picture(b) {
  for (let i = 0; i + 4 < b.length && i < 300; i++) {
    const jpeg = b[i] === 0xFF && b[i + 1] === 0xD8 && b[i + 2] === 0xFF;
    const png = b[i] === 0x89 && b[i + 1] === 0x50 && b[i + 2] === 0x4E && b[i + 3] === 0x47;
    if (jpeg || png) return { type: jpeg ? 'image/jpeg' : 'image/png', bytes: b.slice(i) };
  }
  return null;
}

// Seconds, from the first MP3 frame: the frame count if it is written there, else size over bit rate.
function length(b, from) {
  const one = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
  const two = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];
  for (let i = from; i + 4 < Math.min(b.length, from + 4096); i++) {
    if (b[i] !== 0xFF || (b[i + 1] & 0xE0) !== 0xE0) continue;
    const version = (b[i + 1] >> 3) & 3, layer = (b[i + 1] >> 1) & 3, bits = b[i + 2] >> 4, rate = (b[i + 2] >> 2) & 3;
    if (version === 1 || layer !== 1 || bits === 0 || bits === 15 || rate === 3) continue;
    const full = version === 3, mono = (b[i + 3] >> 6) === 3;
    const hertz = [44100, 48000, 32000][rate] / (full ? 1 : version === 2 ? 2 : 4);
    const xing = i + 4 + (full ? (mono ? 17 : 32) : (mono ? 9 : 17));
    const mark = String.fromCharCode(...b.subarray(xing, xing + 4));
    if ((mark === 'Xing' || mark === 'Info') && (b[xing + 7] & 1))
      return big(b, xing + 8, 4, 8) * (full ? 1152 : 576) / hertz;
    return (b.length - i) * 8 / ((full ? one : two)[bits] * 1000);
  }
  return 0;
}

export function readTags(b, file) {
  const info = { title: songName(file), artist: '', seconds: 0, cover: null };
  let audio = 0;
  if (b[0] === 0x49 && b[1] === 0x44 && b[2] === 0x33) {
    const version = b[3], size = big(b, 6, 4, 7), old = version === 2;
    if (size > 0 && size + 10 <= b.length) {
      const tag = b.subarray(10, 10 + size), head = old ? 6 : 10;
      for (let at = 0; at + head <= size && tag[at];) {
        const id = String.fromCharCode(...tag.subarray(at, at + (old ? 3 : 4)));
        const long = old ? big(tag, at + 3, 3, 8) : big(tag, at + 4, 4, version === 4 ? 7 : 8);
        const data = tag.subarray(at + head, at + head + long);
        if (long <= 0 || at + head + long > size) break;
        if (id === 'TIT2' || id === 'TT2') info.title = words(data) || info.title;
        else if (id === 'TPE1' || id === 'TP1') info.artist = words(data);
        else if ((id === 'APIC' || id === 'PIC') && !info.cover) info.cover = picture(data);
        at += head + long;
      }
      audio = 10 + size;
    }
  }
  info.seconds = length(b, audio);
  return info;
}
