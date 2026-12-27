// Keeps the app itself on the phone, so it opens with no connection. The songs are in the app's own storage.
// Change VERSION whenever any of these files changes, or phones keep the old ones.
const VERSION = 'aurora-1';
const FILES = ['./', 'app.css', 'app.js', 'store.js', 'tags.js', 'manifest.webmanifest', 'icons/180.png', 'icons/192.png', 'icons/512.png'];

self.addEventListener('install', e => {
  e.waitUntil(caches.open(VERSION).then(c => c.addAll(FILES.map(f => new Request(f, { cache: 'reload' })))).then(() => self.skipWaiting()));
});
self.addEventListener('activate', e => {
  e.waitUntil(caches.keys().then(all => Promise.all(all.filter(k => k.startsWith('aurora-') && k !== VERSION).map(k => caches.delete(k)))).then(() => self.clients.claim()));
});
self.addEventListener('fetch', e => {
  if (e.request.method !== 'GET' || !e.request.url.startsWith(self.registration.scope) || /\/(demo|get)(\/|$)/.test(e.request.url)) return;
  e.respondWith(caches.match(e.request, { ignoreSearch: true }).then(kept => kept || fetch(e.request)));
});
