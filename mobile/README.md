# 📱 Finbuu Mobile (Capacitor 9)

`public/` altındaki web istemcisini iOS ve Android uygulaması olarak paketler. Oyun kodu **tek kaynak**: web'e yapılan her değişiklik `npm run sync` ile uygulamaya girer. Sunucu (`server.js`) değişmez; uygulama barındırılan sunucuya (`https://finbuu.ortakofis.org`) bağlanır.

## Nasıl çalışır

| Parça | Görev |
|---|---|
| `scripts/build-www.mjs` | `public/` → `www/` (admin/board/PWA hariç), `/vendor/*` ve `socket.io.js` kütüphanelerini root `node_modules`'tan kopyalar, `js/runtime-config.js` dosyasına sunucu adresini yazar |
| `public/js/env.js` | `window.FINBUU`: native ise socket.io, `/api` ve `/data` uzak sunucuya gider; web'de davranış aynı kalır |
| `public/js/native.js` | Android geri tuşu (önce modal/menü, sonra küçült), durum çubuğu, splash, harici linkler sistem tarayıcısında, blob indirmeler (CSV, pitch, pano PNG/PDF) paylaşım menüsünde |
| `server.js` CORS | Yalnızca `capacitor://localhost` (iOS) ve `https://localhost` (Android); `CORS_ORIGINS` ile değiştirilir. Admin rotalarına CORS yok |
| `scripts/make-icon-sources.mjs` + `npm run assets` | Finbuu logosundan uygulama ikonu, adaptive ikon ve splash (açık/koyu) |

Neden "uzak URL açan WebView" değil de paketlenmiş istemci: daha hızlı açılış ve offline kabuk sağlar, ayrıca Apple'ın 4.2 (minimum işlevsellik) reddi riski düşer.

## Geliştirme

Gereksinimler: Node 24+, Android Studio (Android), Xcode 16+ / macOS (iOS).

```bash
npm ci
```
```bash
cd mobile && npm ci
```
```bash
npm run android
```
```bash
npm run ios
```

Yerel sunucuya karşı cihazda test (aynı Wi‑Fi, bilgisayarın IP'si):

```bash
FINBUU_SERVER=http://192.168.1.20:3000 FINBUU_ALLOW_HTTP=1 npm run sync
```

Bu modda sunucuyu da `CORS_ORIGINS=capacitor://localhost,https://localhost` ile çalıştır. Android'de `http` için `capacitor.config.json` → `server.cleartext: true` geçici olarak gerekir; mağaza derlemesinde **asla** açık bırakma.

## Derleme

| Hedef | Komut | Çıktı |
|---|---|---|
| Android debug APK | `npm run android:debug` | `android/app/build/outputs/apk/debug/` |
| Android release AAB | `npm run android:release` (imza için aşağıya bak) | `android/app/build/outputs/bundle/release/` |
| iOS | `npm run ios` → Xcode → Product › Archive | App Store Connect |

**CI:** `.github/workflows/mobile-android.yml` her push'ta debug APK üretir (Actions → artifact). Aşağıdaki secret'lar tanımlıysa imzalı AAB de üretir.

### Android imzalama (bir kez)

```bash
keytool -genkeypair -v -keystore finbuu-upload.jks -alias finbuu -keyalg RSA -keysize 4096 -validity 10000
```

- Yerel: `android/keystore.properties` (git dışı) → `storeFile=/tam/yol/finbuu-upload.jks`, `storePassword=…`, `keyAlias=finbuu`, `keyPassword=…`
- CI secret'ları: `ANDROID_KEYSTORE_BASE64` (`base64 -w0 finbuu-upload.jks`), `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`, `ANDROID_KEY_PASSWORD`
- Play Console'da **Play App Signing** açık olsun: bu anahtar yalnızca *upload key* olur; kaybolursa Google'dan sıfırlanabilir.
- `versionCode` = CI çalışma numarası (her yüklemede artar), `versionName` = `1.0.<run>` ya da elle girilen değer.

## Kimlikler

| Alan | Değer |
|---|---|
| App ID / bundle ID | `org.ortakofis.finbuu` (mağazaya ilk yüklemeden sonra **değiştirilemez**) |
| Ad | Finbuu |
| Min Android | 8.0 (API 26), target API 37 |

Mağaza yayın kontrol listesi: [docs/MOBIL-YAYIN.md](../docs/MOBIL-YAYIN.md)
