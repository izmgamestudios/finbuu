// public/js/native.js
// Capacitor glue: runs only inside the iOS/Android app (FINBUU.native). Plugins are reached through
// window.Capacitor.Plugins, so the web client needs no bundler and the web build is unaffected.
//  - Android back button: closes the top dialog/drawer, otherwise minimises (never kills a running game)
//  - status bar + splash screen
//  - external links open in the system browser (in-app WebView must stay on the game)
//  - blob downloads (CSV, pitch .md, board PNG/PDF) become a native share sheet: WebViews ignore <a download>
const F = window.FINBUU;
if (F?.native) {
  const P = window.Capacitor.Plugins;
  const { App, StatusBar, SplashScreen, Browser, Filesystem, Share } = P;

  // ---------- back button ----------
  App?.addListener('backButton', () => {
    if (typeof window.finbuuBack === 'function' && window.finbuuBack()) return;
    App.minimizeApp();
  });

  // ---------- status bar / splash ----------
  // applyTheme() in app.js keeps <meta name="theme-color"> in sync with the theme; the status bar follows it (always a dark tone -> light icons)
  const meta = document.querySelector('meta[name="theme-color"]');
  const paintBar = () => {
    StatusBar?.setStyle({ style: 'DARK' }).catch(() => {});
    if (F.platform === 'android') StatusBar?.setBackgroundColor({ color: meta?.getAttribute('content') || '#1d2b53' }).catch(() => {});
  };
  paintBar();
  if (meta) new MutationObserver(paintBar).observe(meta, { attributes: true, attributeFilter: ['content'] });
  // hide the splash once the first frame of the game shell is painted
  requestAnimationFrame(() => requestAnimationFrame(() => SplashScreen?.hide({ fadeOutDuration: 250 }).catch(() => {})));

  // ---------- links & downloads ----------
  const toBase64 = blob => new Promise((ok, fail) => {
    const r = new FileReader();
    r.onload = () => ok(String(r.result).split(',')[1] || '');
    r.onerror = () => fail(r.error);
    r.readAsDataURL(blob);
  });
  const safeName = n => (String(n || 'finbuu').replace(/[^\p{L}\p{N}._-]+/gu, '-').slice(0, 80) || 'finbuu');

  async function shareBlob(href, name) {
    const blob = await fetch(href).then(r => r.blob());
    const path = `exports/${Date.now()}-${safeName(name)}`;
    const { uri } = await Filesystem.writeFile({ path, data: await toBase64(blob), directory: 'CACHE', recursive: true });
    await Share.share({ title: name, files: [uri], dialogTitle: name });
  }

  // capture phase: runs before the page's own handlers and before the WebView tries to navigate
  document.addEventListener('click', e => {
    const a = e.target.closest?.('a[href]');
    if (!a) return;
    const href = a.getAttribute('href') || '';
    if (a.hasAttribute('download') && /^(blob:|data:)/.test(href)) {
      e.preventDefault();
      shareBlob(a.href, a.getAttribute('download')).catch(err => console.warn('share failed', err));
      return;
    }
    if (/^https?:\/\//i.test(href) && (a.target === '_blank' || new URL(href).host !== location.host)) {
      e.preventDefault();
      Browser?.open({ url: href }).catch(() => window.open(href, '_blank'));
    }
  }, true);

  // programmatic a.click() on detached anchors never reaches the document: patch it for blob downloads
  const nativeClick = HTMLAnchorElement.prototype.click;
  HTMLAnchorElement.prototype.click = function () {
    const href = this.getAttribute('href') || '';
    if (this.hasAttribute('download') && /^(blob:|data:)/.test(href)) {
      shareBlob(this.href, this.getAttribute('download')).catch(err => console.warn('share failed', err));
      return;
    }
    return nativeClick.call(this);
  };

  document.documentElement.classList.add('native', `native-${F.platform}`);
}
