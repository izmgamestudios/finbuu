# 🎮 Finbuu Unity Client

> **Durum: U1'de bekletiliyor.** Mobil mağaza dağıtımı Capacitor ile web istemcisinden yapılıyor ([docs/MOBIL-YAYIN.md](../docs/MOBIL-YAYIN.md)). Unity, native performans ya da 3D ihtiyacı doğarsa U2'den devam eder.

Mevcut Node/socket.io sunucusuna (`server.js`) bağlanan **Unity 6 (2D, URP)** istemcisi. Sunucu tek doğruluk kaynağı olarak kalır (ekonomi, NPC, odalar, admin). Web istemcisi de çalışmaya devam eder: **aynı odada web ve Unity oyuncuları birlikte oynar**.

## Mimari

```
unity/
├── FinbuuClient/                      # Unity projesi (Assets + Packages; ProjectSettings ilk açılışta oluşur)
│   └── Assets/Finbuu/
│       ├── Core/      (Finbuu.Core.asmdef, noEngineReferences)   ← Unity'siz derlenir ve test edilir
│       │   ├── Net/SocketIoPacket.cs     Engine.IO v4 + Socket.IO v5 codec
│       │   ├── Net/SocketIoClient.cs     ClientWebSocket transport, ping/pong, ack, dispatch hook
│       │   ├── Model/GameModels.cs       seed / joined / state payload'larının typed karşılığı
│       │   ├── Model/StreetLayout.cs     public/js/world.js layout() portu
│       │   ├── Model/Locale.cs           public/locales/*.json (sunucudan çekilir), {{var}}, *Key çevirisi
│       │   └── Model/GameSession.cs      olay → state, aksiyonlar (startSolo, move, click, found, work…)
│       └── Runtime/   (Finbuu.Runtime.asmdef)
│           ├── FinbuuGame.cs             composition root, her sahnede otomatik başlar, reconnect + resume
│           ├── StreetView.cs             sokak, binalar (kasaya göre kat, animasyonlu), tabelalar, paralaks
│           ├── Characters.cs             avatar (web ile aynı lookFor paleti), oyuncu kontrolü, uzak oyuncular, kamera
│           ├── Hud.cs                    uGUI + TextMeshPro: lobi, üst bar, bağlam aksiyonu, dokunmatik ◀ ▶, toast
│           ├── Fonts.cs                  TMP Essentials yoksa runtime dynamic SDF font
│           └── Infra.cs                  main-thread dispatcher, procedural sprite, px↔unit, ₺ formatı
└── tests/Finbuu.Core.Tests/           # Core'u canlı sunucuya karşı uçtan uca test eden .NET 8 konsolu
```

| Karar | Gerekçe |
|---|---|
| Sunucu aynen kalır | 37 sprintlik ekonomi/NPC/admin mantığı tekrar yazılmaz; web + Unity aynı odada |
| Kendi Socket.IO istemcimiz (~250 satır) | 3. parti paket bağımlılığı yok, Core Unity dışında test edilebilir |
| Core `noEngineReferences` | Protokol ve state hataları Unity açmadan CI'da yakalanır |
| Sahne/prefab yok, kod ile kurulum | YAML merge çatışması yok; herhangi boş sahnede Play'e basmak yeterli |
| Metinler sunucudan (`/locales/tr.json`) | Web ve Unity çevirileri tek kaynaktan, kayma olmaz |
| 1 unit = 100 web px, zemin y=0 | Sunucu koordinatları (move x, busStops, lotsX) dönüşümsüz kullanılır |

## Kurulum (Unity 6)

1. Sunucuyu başlat (repo kökünde):
   ```bash
   ADMIN_TOKEN=uzun-rastgele-bir-sifre npm start
   ```
2. **Önerilen:** Unity Hub → *New project* → **Universal 2D** (Unity 6000.x) şablonu → oluşan projeye `unity/FinbuuClient/Assets/Finbuu` klasörünü kopyala (ya da symlink).
   *Window → Package Manager → + → Add package by name* → `com.unity.nuget.newtonsoft-json`.
   **Alternatif:** `unity/FinbuuClient` klasörünü doğrudan Unity Hub ile aç (`Packages/manifest.json` gerekli paketleri içerir; URP pipeline asset'i atanmamışsa Built-in ile çizer).
3. Herhangi bir sahnede **Play**. Lobi açılır → **Solo** ya da Oda kodu + PIN ile **Katıl**.
4. İlk açılıştan sonra Unity'nin ürettiği `.meta` dosyalarını ve `ProjectSettings/` klasörünü commit'le.

Sunucu adresi lobideki *Sunucu* alanından değişir (varsayılan `http://localhost:3000`; mobil cihazda bilgisayarın LAN IP'sini yaz).

## Kontroller

| Eylem | Masaüstü | Mobil |
|---|---|---|
| Yürü | A/D, ←/→, gamepad sol çubuk | ◀ ▶ düğmeleri |
| Koş | Shift | — |
| Bağlam aksiyonu (Satış yap / İşe gir / Şirket kur) | E, W, ↑ | sağ alttaki büyük düğme |

## Test

```bash
ADMIN_TOKEN=test-token-123456 PORT=3917 node server.js
```
```bash
dotnet run --project unity/tests/Finbuu.Core.Tests -- http://localhost:3917
```

Kapsam: packet codec, Engine.IO handshake, seed, ack round trip, oda kurma + PIN ile katılma, sokak yerleşimi (çakışma yok, `lotsX` uyumu), şirket kurma + satış, yerelleştirme, ikinci istemciden `posBatch`, kopma sonrası `resume`.

## Bilinen sınırlar (Sprint U1)

- **WebGL yok:** `ClientWebSocket` tarayıcıda çalışmaz; web için mevcut canvas istemcisi var. Gerekirse U5'te `.jslib` transport.
- Bina içleri, departmanlar, sohbet, Demo Day, rehber, taksi/otobüs, admin: henüz web istemcisinde. Unity'de o binalarda bilgi notu gösterilir.
- Unity Editor bu bulut oturumunda kurulu değildi: Core `dotnet` ile derlenip canlı sunucuya karşı test edildi; Runtime yalnızca sözdizimi kontrolünden geçti. İlk açılışta derleme uyarısı çıkarsa bildir.

## Sprint planı

| Sprint | Kapsam | Done tanımı |
|---|---|---|
| **U1** ✅ | Core ağ katmanı, sokak, karakter, uzak oyuncular, kamera, HUD, satış/işe gir/şirket kur, reconnect + resume | Web ve Unity oyuncusu aynı odada birbirini görür, Unity'den satış yapılır |
| U2 | Şirket kurma sihirbazı (şablon, ad, ürün/fiyat), şirket paneli (kasa, kâr payı çek, yatırım), günlük görevler + rozet paneli | Web'deki ilk 10 dakikalık akış Unity'de tamamlanır |
| U3 | Bina içi sahne (katlar, departman aksiyonları), NPC diyalogları, sohbet + emoji | `enterBuilding` / `innerBatch` Unity'de çalışır |
| U4 | Juice: sprite art (Aseprite/Blender render), animasyon, ses (`public/js/audio.js` eşleniği), gece/gündüz, partikül; mobil build (Android) | Play Store iç test sürümü |
| U5 | Demo Day, rehber, ulaşım; opsiyonel WebGL transport; UGS Analytics | Web ile özellik paritesi kararı |
