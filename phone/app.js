import { allSongs, addSongs, removeSongs } from './store.js';

const $ = (query, from = document) => from.querySelector(query);
const saved = (key, or) => { try { return JSON.parse(localStorage.getItem(`aurora.${key}`)) ?? or; } catch { return or; } };
const save = (key, value) => localStorage.setItem(`aurora.${key}`, JSON.stringify(value));
const clock = s => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, '0')}`;
const audio = $('#audio');
const BLANK = 'data:image/svg+xml,' + encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48"><rect width="48" height="48" fill="#4a3f78"/><path d="M20 33a4.5 4.5 0 1 1-3-4.200V15l15-3v17a4.5 4.5 0 1 1-3-4.200v-7.300l-9 1.800z" fill="#c9b8ff"/></svg>');

// Words in a playlist's name and the emoji each stands for, as in Aurora's Library.cs.
const EMOJI = { Autumn: '🍂', Halloween: '🎃', Christmas: '🎄', Butterfly: '🦋', Cheers: '🥂', Cocktail: '🍸', Devil: '😈',
  Heart: '❤️', Snowflake: '❄️', Songs: '🎵', Sparkles: '✨', Moon: '🌙', Zindagi: '🤿🪂🐂' };
const emojis = name => Object.entries(EMOJI).filter(([word]) => name.toLowerCase().includes(word.toLowerCase())).map(e => e[1]).join('') || '🎵';
const first = text => [...new Intl.Segmenter().segment(text)][0].segment;

let songs = [], lists = new Map(), shown = saved('list'), ready = false;
let queue = [], at = -1, shuffled = saved('shuffle', false), loop = saved('loop', 'off');
const song = () => queue[at];

// ---- the songs ----

async function load() {
  let start;
  songs = await allSongs();
  // On the computer, or over the home Wi-Fi, serve.mjs plays the real folders with nothing added.
  if (!songs.length && /^(localhost|127\.|10\.|192\.168\.|172\.)/.test(location.hostname)) {
    const demo = await fetch('demo/library.json').then(r => r.ok ? r.json() : null).catch(() => null);
    if (demo) ({ songs, start } = demo);
  }
  for (const s of songs) s.picture = s.cover ? (typeof s.cover === 'string' ? s.cover : URL.createObjectURL(s.cover)) : BLANK;
  const order = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' });
  songs.sort((a, b) => order.compare(a.list, b.list) || order.compare(a.file, b.file));
  lists = Map.groupBy ? Map.groupBy(songs, s => s.list) : songs.reduce((m, s) => m.set(s.list, [...m.get(s.list) || [], s]), new Map());
  if (!lists.has(shown)) shown = [...lists.keys()][0];
  if (!song()) {
    const last = saved('last'), begin = songs.find(s => s.id === saved('default', start)) || songs.find(s => s.id === last?.id);
    if (begin) {
      shown = begin.list;
      line(lists.get(begin.list), begin);
      cue(begin.id === last?.id ? last.at : 0);
    }
  }
  ready = true;
  draw();
}

// ---- playing ----

// Addresses for the song playing and the next one are made ahead, so a locked phone goes on without a gap.
const addresses = new Map();
function address(s) {
  if (s.url) return s.url;
  if (!addresses.has(s.id)) addresses.set(s.id, URL.createObjectURL(s.audio));
  return addresses.get(s.id);
}
function tidy() {
  const keep = [song(), queue[at + 1] || queue[0]].map(s => s?.id);
  for (const [id, url] of addresses) if (!keep.includes(id)) { URL.revokeObjectURL(url); addresses.delete(id); }
  if (queue[at + 1]) address(queue[at + 1]);
}

const mixed = all => {
  all = [...all];
  for (let i = all.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [all[i], all[j]] = [all[j], all[i]]; }
  return all;
};
// Lines up a list of songs, beginning at one of them.
function line(all, begin) {
  queue = shuffled ? [begin, ...mixed(all.filter(s => s !== begin))] : [...all];
  at = queue.indexOf(begin);
}

let resumeAt = 0;
function cue(from = 0) {
  resumeAt = from;
  audio.src = address(song());
  tidy();
  showSong();
}
function play() { audio.play().catch(error => { if (error.name !== 'AbortError') toast('This song could not be played.'); }); }
const toggle = () => audio.paused ? play() : audio.pause();
function start(all, s) { line(all, s); cue(); play(); }
function step(by, ended) {
  if (!song()) return;
  if (ended && loop === 'one') { audio.currentTime = 0; return play(); }
  if (by < 0 && audio.currentTime > 4) { audio.currentTime = 0; return; }
  const to = at + by;
  if (ended && to >= queue.length && loop !== 'all') { at = 0; return cue(); }      // the end: back to the first, at rest
  at = (to + queue.length) % queue.length;
  cue();
  play();
}

audio.addEventListener('loadedmetadata', () => { if (resumeAt) audio.currentTime = resumeAt; resumeAt = 0; showTime(); });
audio.addEventListener('ended', () => step(1, true));
audio.addEventListener('timeupdate', () => { showTime(); });
for (const type of ['play', 'pause']) audio.addEventListener(type, () => { showState(); remember(); });
audio.addEventListener('seeked', () => showTime());
const remember = () => { if (song()) save('last', { id: song().id, at: resumeAt || audio.currentTime }); };
addEventListener('pagehide', remember);
document.addEventListener('visibilitychange', () => { if (document.hidden) remember(); });

// The Lock Screen, Control Centre and headphones.
if (navigator.audioSession) navigator.audioSession.type = 'playback';
const media = navigator.mediaSession;
const buttons = {
  play, pause: () => audio.pause(), seekto: e => { audio.currentTime = e.seekTime; },
  seekbackward: null, seekforward: null, previoustrack: () => step(-1), nexttrack: () => step(1)
};
// An iPhone can forget these when the song changes, and then shows its own "10 seconds" buttons in place of previous
// and next. So they are taken off and put back each time a song starts to sound.
function lockScreen() {
  if (media) for (const [name, act] of Object.entries(buttons))
    for (const to of [null, act]) try { media.setActionHandler(name, to); } catch { /* this browser has no such button */ }
}
lockScreen();
audio.addEventListener('playing', lockScreen);

// ---- what is on screen ----

const icon = (node, name) => $('use', node).setAttribute('href', `#i-${name}`);
const length = () => Number.isFinite(audio.duration) ? audio.duration : song()?.seconds || 0;

function row(s, act) {
  const li = document.createElement('li');
  li.className = 'song';
  li.dataset.id = s.id;
  li.innerHTML = '<button><img alt="" loading="lazy" decoding="async"><span><b></b><small></small></span><time></time></button>';
  $('img', li).src = s.picture;
  $('b', li).textContent = s.title;
  $('small', li).textContent = s.artist;
  $('time', li).textContent = s.seconds ? clock(s.seconds) : '';
  $('button', li).onclick = act;
  return li;
}
function mark() { document.querySelectorAll('.song').forEach(li => li.classList.toggle('on', li.dataset.id === song()?.id)); }

function draw() {
  const rail = [...lists.keys()].map(name => {
    const b = document.createElement('button');
    b.textContent = first(emojis(name));
    b.ariaLabel = name;
    b.setAttribute('aria-current', name === shown);
    b.onclick = () => { shown = name; save('list', name); $('#search').value = ''; $('#scroll').scrollTop = 0; draw(); };
    return b;
  });
  const add = document.createElement('button');
  add.className = 'add';
  add.ariaLabel = 'Add or remove songs';
  add.innerHTML = '<svg><use href="#i-add"/></svg>';
  add.onclick = () => { drawLists(); raise('add'); };
  $('#rail').replaceChildren(...rail, add);

  const wanted = $('#search').value.trim().toLowerCase(), all = lists.get(shown) || [];
  const list = wanted ? songs.filter(s => `${s.title} ${s.artist}`.toLowerCase().includes(wanted)) : all;
  $('#head').hidden = !!wanted || !all.length;
  $('#emoji').textContent = emojis(shown || '');
  $('#emoji').ariaLabel = shown || '';
  const minutes = Math.round(all.reduce((n, s) => n + s.seconds, 0) / 60);
  $('#count').textContent = `${all.length} ${all.length === 1 ? 'song' : 'songs'} · ${minutes < 60 ? `${minutes} min` : `${Math.floor(minutes / 60)} h ${minutes % 60} min`}`;
  const covers = [...new Set(all.filter(s => s.cover).map(s => s.picture))].slice(0, 4);
  $('#mosaic').replaceChildren(...(covers.length === 4 ? covers : [covers[0] || BLANK]).map(src => Object.assign(new Image(), { src, alt: '' })));
  // A song found by searching plays on through its own playlist.
  $('#songs').replaceChildren(...list.map(s => row(s, () => start(lists.get(s.list), s))));
  mark();
  empty(wanted, list.length);
}

function empty(wanted, found) {
  const box = $('#empty');
  box.hidden = found > 0 || !ready;
  if (box.hidden) return;
  if (wanted) { box.innerHTML = '<p>No songs or artists match.</p>'; return; }
  const phone = /iPhone|iPad/.test(navigator.userAgent), home = installed || matchMedia('(display-mode: standalone)').matches;
  if (phone && !home) {
    box.innerHTML = `<h2>Put Aurora on your Home Screen</h2><ol><li>Tap Share in Safari.</li><li>Choose Add to Home Screen.</li>
      <li>Open Aurora from its new icon, and add your songs there.</li></ol><p>Songs added here in Safari would not be in the Home Screen app.</p>`;
    return;
  }
  box.innerHTML = '<h2>No songs yet</h2><p>Add a zip of each playlist, or MP3s, from Files.</p><button>Add songs</button>';
  $('button', box).onclick = () => { drawLists(); raise('add'); };
}

function showSong() {
  const s = song();
  $('#mini').hidden = !s;
  if (!s) return;
  $('#mini img').src = $('#cover').src = s.picture;
  $('#mini b').textContent = $('#title').textContent = s.title;
  $('#mini small').textContent = $('#artist').textContent = s.artist;
  $('#from').textContent = emojis(s.list);
  $('#from').ariaLabel = s.list;
  if (media) {
    const picture = s.cover && { src: new URL(s.picture, location.href).href, sizes: '480x480', type: s.cover.type || 'image/jpeg' };
    media.metadata = new MediaMetadata({ title: s.title, artist: s.artist, album: s.list, artwork: picture ? [picture] : [] });
  }
  mark(); showDefault(); showTime(); drawQueue();
}
function showState() {
  document.querySelectorAll('.toggle').forEach(b => { icon(b, audio.paused ? 'play' : 'pause'); b.ariaLabel = audio.paused ? 'Play' : 'Pause'; });
  if (media) media.playbackState = audio.paused ? 'paused' : 'playing';
}
function showDefault() {
  const on = saved('default') === song()?.id;
  $('#default').setAttribute('aria-pressed', on);
  $('#default span').textContent = on ? 'Default song' : 'Set as default';
}
function showModes() {
  $('#shuffle').setAttribute('aria-pressed', shuffled);
  document.querySelectorAll('.loop').forEach(b => {
    b.dataset.mode = loop;
    b.ariaLabel = { off: 'Loop: off', all: 'Loop: playlist', one: 'Loop: this song' }[loop];
  });
}
function drawQueue() {
  if (!$('#queue').classList.contains('up')) return;
  $('#queue ul').replaceChildren(...queue.slice(at).map((s, i) => row(s, () => { at += i; cue(); play(); })));
  mark();
}

// The ring: a circle with a gap at the top, where the loop button sits.
const GAP = 24, R = 100, point = deg => [110 + R * Math.sin(deg * Math.PI / 180), 110 - R * Math.cos(deg * Math.PI / 180)];
const arc = to => `M${point(GAP)}A${R} ${R} 0 ${to - GAP > 180 ? 1 : 0} 1 ${point(to)}`;
const ring = $('#ring');
$('.track', ring).setAttribute('d', arc(360 - GAP));
let dragging = null;
function showTime() {
  const all = length(), now = dragging ?? (resumeAt || audio.currentTime), part = all ? Math.min(1, now / all) : 0;
  $('#mini .done i').style.transform = `scaleX(${part})`;
  if (media?.setPositionState && Number.isFinite(audio.duration) && audio.currentTime <= audio.duration)
    media.setPositionState({ duration: audio.duration, position: audio.currentTime, playbackRate: 1 });
  if (!$('#now').classList.contains('up')) return;
  const deg = GAP + part * (360 - 2 * GAP), [x, y] = point(deg);
  $('.gone', ring).setAttribute('d', arc(Math.max(GAP + .01, deg)));
  $('circle', ring).setAttribute('cx', x);
  $('circle', ring).setAttribute('cy', y);
  $('#time').textContent = `${clock(now)} / ${clock(all)}`;
  ring.setAttribute('aria-valuemax', Math.round(all));
  ring.setAttribute('aria-valuenow', Math.round(now));
  ring.setAttribute('aria-valuetext', `${clock(now)} of ${clock(all)}`);
}
function drag(e) {
  const box = ring.getBoundingClientRect(), x = e.clientX - box.x - box.width / 2, y = e.clientY - box.y - box.height / 2;
  const deg = (Math.atan2(x, -y) * 180 / Math.PI + 360) % 360, to = Math.max(0, Math.min(1, (deg - GAP) / (360 - 2 * GAP))) * length();
  // Going past the gap stops at the end, rather than jumping to the other one.
  if (dragging === null || Math.abs(to - dragging) < length() / 2) dragging = to;
  showTime();
}
ring.onpointerdown = e => { if (!length()) return; e.preventDefault(); ring.setPointerCapture(e.pointerId); drag(e); };
ring.onpointermove = e => { if (dragging !== null) drag(e); };
ring.onpointerup = () => { if (dragging !== null) { audio.currentTime = dragging; dragging = null; showTime(); } };
ring.onpointercancel = () => { dragging = null; showTime(); };
ring.onkeydown = e => {
  const by = { ArrowRight: 5, ArrowUp: 5, ArrowLeft: -5, ArrowDown: -5 }[e.key];
  if (by) { e.preventDefault(); audio.currentTime = Math.max(0, Math.min(length(), audio.currentTime + by)); }
};

// ---- sheets ----

const order = ['now', 'queue', 'add'];
function settle() {
  const top = order.filter(id => $(`#${id}`).classList.contains('up')).at(-1);
  for (const id of order) $(`#${id}`).inert = id !== top;
  $('#library').inert = !!top;
}
function raise(id) { $(`#${id}`).classList.add('up'); settle(); showTime(); $(`#${id} .close`).focus({ preventScroll: true }); }
function lower(id) { $(`#${id}`).classList.remove('up'); settle(); }
for (const id of order) {
  const sheet = $(`#${id}`);
  $('.close', sheet).onclick = () => lower(id);
  // A pull down from the top bar, or the cover, closes it.
  let from = null;
  sheet.addEventListener('touchstart', e => { from = e.target.closest('.bar, #cover') ? e.touches[0].clientY : null; }, { passive: true });
  sheet.addEventListener('touchend', e => { if (from !== null && e.changedTouches[0].clientY - from > 70) lower(id); });
}
addEventListener('keydown', e => {
  const top = order.filter(id => $(`#${id}`).classList.contains('up')).at(-1);
  if (e.key === 'Escape' && top) lower(top);
  if (e.key === ' ' && song() && !e.target.closest('button, input')) { e.preventDefault(); toggle(); }
});

let hush;
function toast(text) {
  $('#toast').textContent = text;
  $('#toast').classList.add('up');
  clearTimeout(hush);
  hush = setTimeout(() => $('#toast').classList.remove('up'), 3500);
}

// ---- adding and removing ----

async function drawLists() {
  const kept = [...lists].filter(([, all]) => all[0].audio);
  $('#lists').replaceChildren(...kept.map(([name, all]) => {
    const li = document.createElement('li');
    li.innerHTML = '<span><b></b><small></small></span><button class="icon"><svg><use href="#i-bin"/></svg></button>';
    $('b', li).textContent = name;
    $('small', li).textContent = `${all.length} ${all.length === 1 ? 'song' : 'songs'}, ${Math.round(all.reduce((n, s) => n + s.audio.size, 0) / 1e6)} MB`;
    $('button', li).ariaLabel = `Remove ${name}`;
    $('button', li).onclick = async () => {
      if (!confirm(`Remove ${name} from this phone?`)) return;
      if (song()?.list === name) { audio.pause(); audio.removeAttribute('src'); queue = []; at = -1; showSong(); }
      try { await removeSongs(all.map(s => s.id)); } catch { toast('It could not be removed.'); }
      await load();
      drawLists();
    };
    return li;
  }));
  const room = await navigator.storage?.estimate?.().catch(() => null);
  $('#room').textContent = room?.quota ? `${(room.usage / 1e9).toFixed(1)} GB used of about ${Math.round(room.quota / 1e9)} GB allowed.` : '';
  $('#room').append(document.createElement('br'), `Screen ${screen.width} × ${screen.height}, app ${innerWidth} × ${document.body.offsetHeight}.`);
}
$('#files').onchange = async e => {
  const files = [...e.target.files], sheet = $('#add'), says = $('#progress');
  if (!files.length) return;
  sheet.classList.add('busy');
  says.textContent = 'Reading…';
  let awake;
  try {
    navigator.storage?.persist?.();       // asks the phone not to clear the songs to make room
    awake = await navigator.wakeLock?.request('screen').catch(() => null);
    const { added, failed } = await addSongs(files, $('#loose').value.trim() || 'Songs',
      (i, all, s) => { says.textContent = `Adding ${i + 1} of ${all}. Keep Aurora open.\n${s.file}`; });
    says.textContent = `${added} ${added === 1 ? 'song' : 'songs'} added.` + (failed.length ? ` Not added: ${failed.join(', ')}` : '')
      + (!added && !failed.length ? ' There were no MP3s in what you chose.' : '');
  } catch (error) { says.textContent = `The songs could not be added: ${error.message}`; }
  awake?.release();
  sheet.classList.remove('busy');
  e.target.value = '';
  await load();
  drawLists();
};

// ---- fitting the screen ----

// In a Home Screen app iOS can report the whole screen (100vh) yet show less of it, by the height of the status bar
// (WebKit bug 313800). So the height comes from what is really shown, and the smallest answer wins.
const installed = navigator.standalone === true;
document.documentElement.classList.toggle('installed', installed);
const probe = document.createElement('div');
probe.style.cssText = 'position:fixed;top:0;bottom:0;width:0;visibility:hidden';
document.documentElement.append(probe);
function fit() {
  if (!installed || document.activeElement?.matches('input:not([type=file])')) return;      // the keyboard is up: leave it be
  const shown = Math.round(Math.min(innerHeight, document.documentElement.clientHeight, visualViewport?.height ?? Infinity, probe.offsetHeight));
  const root = document.documentElement.style;
  root.setProperty('--height', `${shown}px`);
  root.setProperty('--short', `${Math.max(0, screen.height - shown)}px`);
}
fit();
for (const type of ['resize', 'pageshow', 'focusout']) addEventListener(type, () => { fit(); setTimeout(fit, 400); });
visualViewport?.addEventListener('resize', fit);

// ---- buttons ----

document.querySelectorAll('.toggle').forEach(b => { b.onclick = toggle; });
document.querySelectorAll('.next').forEach(b => { b.onclick = () => step(1); });
document.querySelectorAll('.prev').forEach(b => { b.onclick = () => step(-1); });
function setRail(open) {
  $('#library').classList.toggle('wide', !open);
  $('#rail').inert = !open;
  $('#menu').ariaLabel = open ? 'Hide the playlists' : 'Show the playlists';
  $('#menu').ariaExpanded = open;
}
setRail(saved('rail', true));
$('#menu').onclick = () => { const open = !saved('rail', true); save('rail', open); setRail(open); };
$('#open').onclick = () => raise('now');
$('#queue-open').onclick = () => { raise('queue'); drawQueue(); $('#queue ul').scrollTop = 0; };
$('#search').oninput = () => { $('#scroll').scrollTop = 0; draw(); };
$('#search').onkeydown = e => { if (e.key === 'Enter') e.target.blur(); };
function setShuffle(on) { shuffled = on; save('shuffle', on); showModes(); }
$('#play-all').onclick = () => { setShuffle(false); start(lists.get(shown), lists.get(shown)[0]); };
$('#shuffle-all').onclick = () => { setShuffle(true); const all = lists.get(shown); start(all, all[Math.floor(Math.random() * all.length)]); };
$('#shuffle').onclick = () => { setShuffle(!shuffled); if (song()) { line(lists.get(song().list), song()); tidy(); } };
document.querySelectorAll('.loop').forEach(b => {
  b.onclick = () => { loop = { off: 'one', one: 'all', all: 'off' }[loop]; save('loop', loop); showModes(); toast(b.ariaLabel); };
});
$('#default').onclick = () => { save('default', saved('default') === song().id ? null : song().id); showDefault(); };

function paint(light) {
  document.documentElement.classList.toggle('light', light);
  $('meta[name=theme-color]').content = light ? '#34285C' : '#262629';
}
paint(saved('light', false));
$('#theme').onclick = () => { const light = !saved('light', false); save('light', light); paint(light); };

showModes();
load().catch(error => { ready = true; draw(); toast(`The songs could not be read: ${error.message}`); });
if ('serviceWorker' in navigator && isSecureContext) {
  // A new version takes over as soon as it has arrived, unless a song is playing.
  if (navigator.serviceWorker.controller) navigator.serviceWorker.addEventListener('controllerchange', () => { if (audio.paused) location.reload(); });
  navigator.serviceWorker.register('sw.js').catch(() => {});
}
