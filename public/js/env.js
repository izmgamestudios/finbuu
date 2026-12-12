// public/js/env.js
// Runtime environment, loaded before every other script. On the web nothing changes (same-origin, relative URLs).
// Inside the Capacitor app the page is served from https://localhost / capacitor://localhost, so dynamic
// endpoints (socket.io, /api, admin-editable /data) must point at the hosted server instead.
(function () {
  var cfg = window.FINBUU_CONFIG || {};
  var cap = window.Capacitor;
  var native = !!(cap && typeof cap.isNativePlatform === 'function' && cap.isNativePlatform());
  var trim = function (s) { return String(s || '').replace(/\/+$/, ''); };
  var server = native ? trim(cfg.server || 'https://finbuu.ortakofis.org') : '';
  window.FINBUU = Object.freeze({
    native: native,
    platform: native ? cap.getPlatform() : 'web',
    api: server,                                              // '' = same origin
    publicUrl: native ? trim(cfg.publicUrl || server) : location.origin,   // for share links (room invite, boards)
    apiUrl: function (p) { return server + p; }
  });
})();
