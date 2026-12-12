// public/sw.js
// PWA service worker. Strategy is deliberately simple and deploy-safe:
//  - network-first for the app shell and static files (a new deploy is always picked up when online),
//    with the last good copy as an offline fallback
//  - never touches realtime / private endpoints (socket.io, /api, /admin, /b/) or cross-origin requests
// Bump VERSION to drop old caches.
const VERSION = 'finbuu-v1';
const SHELL = ['/', '/index.html', '/css/game.css', '/css/fonts.css', '/js/app.js', '/js/env.js', '/js/runtime-config.js',
  '/vendor/i18next/i18next.min.js', '/vendor/chart.js/chart.umd.js', '/socket.io/socket.io.js', '/locales/tr.json', '/locales/en.json',
  '/img/finbuu-mark.svg', '/img/icon-192.png', '/manifest.webmanifest'];
const BYPASS = /^\/(socket\.io\/(?!socket\.io\.js)|api\/|admin|b\/)/;

self.addEventListener('install', e => {
  e.waitUntil(caches.open(VERSION).then(c => c.addAll(SHELL)).catch(() => { /* partial shell is fine; runtime caching fills it */ }));
  self.skipWaiting();
});

self.addEventListener('activate', e => {
  e.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(k => k !== VERSION).map(k => caches.delete(k)))).then(() => self.clients.claim()));
});

self.addEventListener('fetch', e => {
  const req = e.request;
  if (req.method !== 'GET') return;
  const url = new URL(req.url);
  if (url.origin !== self.location.origin || BYPASS.test(url.pathname) || url.pathname.endsWith('admin.html')) return;
  e.respondWith((async () => {
    const cache = await caches.open(VERSION);
    try {
      const res = await fetch(req);
      if (res.ok && res.type === 'basic') cache.put(req, res.clone());
      return res;
    } catch (err) {
      const hit = await cache.match(req, { ignoreSearch: req.mode === 'navigate' });
      if (hit) return hit;
      if (req.mode === 'navigate') return (await cache.match('/index.html')) || Response.error();
      throw err;
    }
  })());
});
