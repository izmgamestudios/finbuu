# 📲 Mobil Mağaza Yayın Planı (Sprint U4)

Strateji: Unity U2–U3 yerine mevcut web istemcisini **PWA + Capacitor** ile paketlemek. Aynı kod tabanından web, PWA, Android ve iOS çıkar. Unity istemcisi (`unity/`) U1 seviyesinde bekletiliyor.

## Sprint kırılımı

| # | İş | Durum | Done tanımı |
|---|---|---|---|
| M1 | `env.js` / `native.js`, CORS, PWA (manifest + service worker) | ✅ | Native simülasyonunda cross-origin socket ile solo oyun oynanır; web'de SW kayıtlı |
| M2 | Capacitor 9 projesi, Android + iOS, ikon/splash, imzalama, CI APK/AAB | ✅ | `mobile-android.yml` artifact üretir |
| M3 | Gizlilik politikası (`/privacy.html`) + menüde bağlantı, uygulama içi hesap silme | ✅ taslak | Hukuki inceleme, köşeli parantezlerin doldurulması |
| M4 | **Play iç test** (Internal testing) | ⏳ | 5–10 testçi, kritik hata yok |
| M5 | Mağaza görselleri ve metinleri | ⏳ | Aşağıdaki liste tamam |
| M6 | Play kapalı test → üretim | ⏳ | Kişisel geliştirici hesabıysa **12 testçi × 14 gün** kapalı test zorunlu |
| M7 | iOS TestFlight → App Store | ⏳ | Apple Developer hesabı ve macOS gerekli |
| M8 | Büyüme: oda davet linki ile App Links / Universal Links, push bildirimleri (günlük sandık, seri hatırlatma) | 🔜 | Davet linki uygulamayı açar, D1 retention ölçülür |

## Google Play kontrol listesi

- [ ] Play Console geliştirici hesabı (kuruluş hesabı önerilir: 12×14 kapalı test şartı yok, "IZM Game Studios" adıyla görünür; D-U-N-S numarası gerekir)
- [ ] Upload keystore oluşturuldu, GitHub secret'ları girildi, Play App Signing açık
- [ ] Uygulama adı: **Finbuu: Girişimcilik Oyunu** (≤30 karakter)
- [ ] Kısa açıklama (≤80): "Sokakta yürü, şirket kur, ekibini büyüt: çok oyunculu girişimcilik oyunu."
- [ ] Uzun açıklama (≤4000), TR + EN
- [ ] Yüksek çözünürlüklü ikon 512×512 → `mobile/assets/icon-only.png` (1024 px) küçültülerek
- [ ] Öne çıkan görsel 1024×500
- [ ] En az 4 telefon ekran görüntüsü (yatay 1920×1080 önerilir) + 7"/10" tablet
- [ ] Kategori: Oyun › Simülasyon (alternatif: Eğitim)
- [ ] İçerik derecelendirmesi anketi (IARC): sohbet var → "kullanıcı etkileşimi" işaretlenir
- [ ] Hedef kitle: 13+ (eğitim modu öğretmen kontrollü; 13 yaş altı hedeflenirse Families politikası devreye girer, ek yük)
- [ ] **Veri güvenliği formu**: e-posta (isteğe bağlı hesap), kullanıcı içeriği (sohbet, fikirler), uygulama etkileşimi; şifrelenmiş aktarım ✓; silme talebi ✓; üçüncü taraf paylaşımı ✗; reklam ✗
- [ ] Gizlilik politikası URL'si: `https://finbuu.ortakofis.org/privacy.html`
- [ ] Hesap silme URL'si: `https://finbuu.ortakofis.org/privacy.html#delete`
- [ ] Reklam içeriyor mu: **Hayır** (oyun içi billboardlar oyuncu tasarımı, reklam SDK'sı yok)
- [ ] Sunucu tarafı: production `.env` → `CORS_ORIGINS=capacitor://localhost,https://localhost`

## App Store ek notlar

- **4.2 Minimum işlevsellik:** istemci uygulamaya gömülü, native geri/paylaşım/durum çubuğu entegrasyonu var. İnceleme notuna "çok oyunculu, gerçek zamanlı oyun; demo için Solo mod" yaz.
- **5.1.1(v) Hesap silme:** uygulama içi ✓ (Menü › Hesap › Hesabı sil).
- **Sign in with Apple** gerekmez: yalnızca kendi e-posta hesabımız var, üçüncü taraf giriş yok.
- **Şifreleme:** `ITSAppUsesNonExemptEncryption = false` (yalnızca HTTPS) Info.plist'te tanımlı.
- **Kullanıcı içeriği (1.2):** sohbet için raporlama/engelleme mekanizması **gerekli**. Şu an admin mesaj silme/susturma var; oyuncu tarafında "bildir" düğmesi M7 öncesi eklenmeli.

## Riskler ve kararlar

| Risk | Etki | Önlem |
|---|---|---|
| Sunucu tek bölge, bellek içi state | Mağaza trafiğinde yeniden başlatma odaları siler | `data/rooms.json` geri yükleme var; kalıcı DB (Supabase/Postgres) M8 sonrası öncelik |
| Sohbet moderasyonu | Apple reddi, topluluk riski | M7 öncesi "bildir/engelle" + küfür filtresi |
| WebView performansı (düşük uç Android) | FPS düşüşü | Mevcut otomatik kalite + düşük veri modu; iç testte Android 8–9 cihazla ölç |
| Uygulama kimliği `org.ortakofis.finbuu` | İlk yüklemeden sonra değişmez | Yayından önce onayla |

## Büyüme döngüsü (M8 önerisi)

- **Davet → kurulum:** Oda linki (`/?room=…`) App Links ile uygulamayı açar, uygulama yoksa web'de oynatır. Sürtünmesiz viral döngü sağlar.
- **Push bildirimleri:** günlük sandık hazır, seri bozulmak üzere, şirketine yatırım teklifi geldi. Mevcut streak/chest/season mekaniklerinin retention etkisini katlar.
- **Sınıf modu:** öğretmen QR ile oda paylaşır, öğrenciler uygulamadan katılır. B2B (okul/kuluçka merkezi) satış kanalı açar.
