# PcDeck

**Android telefonunuzu Windows bilgisayarınız için kablosuz bir Stream Deck'e çevirin.**

Telefon yatay tutulur; sağa sola kaydırarak üç sayfa arasında geçilir: uygulama ve tuş kısayolları,
medya ve ses kontrolü, canlı performans göstergeleri. Telefon ile bilgisayar aynı Wi-Fi ağı üzerinden
konuşur, kablo gerekmez.

[![Son sürüm](https://img.shields.io/github/v/release/byazici61/PcDeck?label=s%C3%BCr%C3%BCm)](https://github.com/byazici61/PcDeck/releases/latest)
[![Lisans: MIT](https://img.shields.io/github/license/byazici61/PcDeck?label=lisans)](LICENSE)

### ⬇️ İndir
| | Dosya | |
|---|---|---|
| 📱 Telefon | [**PcDeck-1.0.apk**](https://github.com/byazici61/PcDeck/releases/download/v1.0.0/PcDeck-1.0.apk) | 10,7 MB · Android 8.0+ |
| 💻 Bilgisayar | [**PcDeck-Server-1.0-win-x64.zip**](https://github.com/byazici61/PcDeck/releases/download/v1.0.0/PcDeck-Server-1.0-win-x64.zip) | 80 MB · Windows 10/11 x64 |

Tüm sürümler ve değişiklikler: [Sürümler sayfası](https://github.com/byazici61/PcDeck/releases) · Kurulum adımları: [Hızlı kurulum](#hızlı-kurulum-hazır-dosyalarla)

![Kısayollar](docs/screenshots/kisayollar.png)

| Medya ve ses | Performans |
|---|---|
| ![Medya](docs/screenshots/medya.png) | ![Performans](docs/screenshots/performans.png) |

---

## Özellikler

### 1. Kısayollar
- **Uygulama başlatma:** Başlat menüsündeki programlar, **Steam** ve **Epic** oyunları, Microsoft Store uygulamaları; ikonlarıyla birlikte.
- **Tuş kombinasyonu:** `ctrl+shift+m`, `alt+f4`, `win+d` gibi kısayolları bilgisayara gönderir.
- **Web sitesi:** Tek dokunuşla varsayılan tarayıcıda açar.
- Kareler, sayılarına göre ekranı **eşit parçalara bölerek** yerleşir.
- **Basılı tutup sürükleyerek** sıralanır; basılı tutup bırakınca silme seçeneği çıkar.

### 2. Medya ve ses
- Çalan parçanın kapağı, adı, sanatçısı; **oynat/duraklat, önceki/sonraki**.
- Sürüklenebilir **zaman çubuğu**, **±10 sn** atlama, **karıştır** ve **tekrarla**.
- Birden fazla uygulama çalıyorsa (ör. Spotify + YouTube) hangisinin kontrol edileceğini seçme.
- **Ana ses** ve **mikrofon** için büyük, tek dokunuşla açılıp kapanan düğmeler ve seviye kaydırıcıları.
- **Ses çıkış aygıtını değiştirme** (hoparlör / kulaklık / monitör) ve mikrofon seçimi.
- Uygulama bazında ses karıştırıcı (Chrome, oyun, Discord… her biri ayrı).

### 3. Performans
- **CPU** ve **GPU** kullanımı + sıcaklıkları, **RAM**, **VRAM**, **ağ** (indirme/yükleme), **disk**.
- Öndeki oyunun anlık **FPS**'i ve bulunduğu monitörün **yenileme hızı (Hz)**.
- Her gösterge için son 60 saniyelik grafik.

---

## Nasıl çalışır?

```
 ┌──────────────────────┐    Wi-Fi (aynı ağ)     ┌───────────────────────────┐
 │  Android uygulaması  │ ◄────────────────────► │  PcDeck (Windows tepsisi) │
 │  Kotlin + Compose    │   WebSocket 8765/tcp   │  C# / .NET 8              │
 │                      │   Keşif     8766/udp   │                           │
 └──────────────────────┘                        └───────────────────────────┘
```

- Bilgisayarda **PcDeck** adlı küçük bir tepsi uygulaması çalışır.
- Telefon, aynı ağdaki bilgisayarı **kendiliğinden bulur**. İlk bağlantıda bilgisayarın gösterdiği **6 haneli PIN** ile eşleşilir; sonrasında otomatik bağlanır.
- Bağlantı koparsa telefon kendini yeniden bağlar; bilgisayarın IP'si değişse bile adıyla tekrar bulur.

---

## Kurulum

### Gereksinimler

| | |
|---|---|
| Bilgisayar | Windows 10 (19041+) veya Windows 11, x64 |
| Telefon | Android 8.0 (API 26) ve üzeri |
| Ağ | Telefon ve bilgisayar aynı yerel ağda |

### Hızlı kurulum (hazır dosyalarla)

Derleme gerekmez; [son sürümden](https://github.com/byazici61/PcDeck/releases/latest) iki dosyayı indirmeniz yeterli.

**Bilgisayar**
1. [PcDeck-Server-1.0-win-x64.zip](https://github.com/byazici61/PcDeck/releases/download/v1.0.0/PcDeck-Server-1.0-win-x64.zip) dosyasını indirin ve kalıcı bir klasöre çıkarın (ör. `D:\PcDeck-Server`). .NET kurmanız gerekmez.
2. `PcDeck.exe`'yi çalıştırın; sağ alttaki tepside mor PcDeck simgesi belirir.
   Windows SmartScreen "tanınmayan uygulama" uyarısı verirse: *Ek bilgi → Yine de çalıştır* (program imzasızdır).
3. Windows Güvenlik Duvarı izin isterse **izin verin**. Ağınız *Ortak (Public)* görünüyorsa
   "Ortak ağlar" kutusunu da işaretleyin; aksi hâlde telefon bilgisayarı bulamaz.

**Telefon**
1. [PcDeck-1.0.apk](https://github.com/byazici61/PcDeck/releases/download/v1.0.0/PcDeck-1.0.apk) dosyasını telefonun tarayıcısıyla indirin
   (ya da bilgisayara indirip USB ile telefona kopyalayın).
2. Dosyayı açın. Android "bilinmeyen kaynaklardan yükleme" izni isterse, yalnızca bu kurulum için izin verin.
3. Kurulum bitince [Eşleştirme](#eşleştirme) adımına geçin.

### Kaynaktan derleme

#### 1. Bilgisayar tarafı (PcDeck sunucusu)

1. [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) kurun.
2. Depoyu indirin ve derleyin:
   ```powershell
   git clone https://github.com/byazici61/PcDeck.git
   cd PcDeck\pc-server
   .\deploy.ps1
   ```
   `deploy.ps1`; FPS ölçümü için Intel PresentMon'u resmi sürüm sayfasından indirir (imzasını doğrular),
   PcDeck'i derleyip `pc-server\dist\` klasörüne kurar ve başlatır.
   .NET başka bir yerdeyse önce `$env:DOTNET_ROOT` ayarlayın.
3. Sağ alttaki tepside mor PcDeck simgesi belirir.
4. Windows Güvenlik Duvarı izin isterse **izin verin**. Ağınız *Ortak (Public)* görünüyorsa
   "Ortak ağlar" kutusunu da işaretleyin; aksi hâlde telefon bilgisayarı bulamaz.

#### 2. Telefon tarafı

1. [Android Studio](https://developer.android.com/studio) ya da Android SDK + JDK 17 kurun.
2. Telefonda **Geliştirici seçenekleri → USB hata ayıklama**'yı açıp USB ile bağlayın.
3. Derleyip yükleyin:
   ```powershell
   cd PcDeck\android
   .\gradlew.bat assembleRelease
   adb install -r app\build\outputs\apk\release\app-release.apk
   ```
   (Android Studio'da `android` klasörünü açıp ▶ Run de yapabilirsiniz.)

### Eşleştirme

1. Telefonda PcDeck'i açın; bilgisayarınız listede görünür, dokunun.
   Görünmezse bilgisayarın IP adresini elle girebilirsiniz (tepsi menüsünde yazar).
2. Tepsi simgesine sağ tıklayıp menüde görünen **6 haneli PIN**'i telefona girin.
   Ardından bilgisayarda açılan **"yeni cihaz eşleşmesi"** penceresinde **İzin ver**'e basın
   (düğme yanlışlıkla tıklanmasın diye ilk 3 saniye kapalıdır; 60 saniye içinde yanıt verilmezse istek reddedilir).
3. Bitti. Bundan sonra telefon uygulamayı her açtığınızda kendiliğinden bağlanır.

---

## Kullanım kılavuzu

### Kısayol ekleme
**+ Ekle** karesine dokunun. Üç sekme vardır:

| Sekme | Ne yapar | Örnek |
|---|---|---|
| **Uygulama** | Bilgisayardaki programlardan birini seçin (arama kutusu var). Oyunlar en üstte. | PUBG, Chrome, Spotify |
| **Tuş kombinasyonu** | Ad ve tuşları yazın. Tuşlar `+` ile ayrılır. | `ctrl+shift+esc`, `win+shift+s`, `alt+tab` |
| **Web sitesi** | Ad ve adres yazın. | `youtube.com` |

### Kısayolları düzenleme
| Hareket | Sonuç |
|---|---|
| Dokun | Kısayolu çalıştırır |
| Basılı tut → sürükle | Sırasını değiştirir (sürüklerken sayfa kaydırma kapalıdır) |
| Basılı tut → kıpırdatmadan bırak | Silme penceresi açılır |

### Medya ve ses
- **Ses / Mikrofon** düğmeleri tek dokunuşla açar-kapatır. Kapalıyken düğme **kırmızı** olur ve "Kapalı" yazar.
- Kartın üstündeki **aygıt adına** dokunarak ses çıkışını değiştirin (ör. hoparlörden kulaklığa).
  Seçilen aygıt Windows'un varsayılanı olur (oyun, müzik ve iletişim uygulamaları dahil).
- Uygulama adının yanında **"2 kaynak"** gibi bir yazı görünüyorsa dokunup hangi uygulamanın kontrol edileceğini seçin.
- Çalan uygulamanın desteklemediği düğmeler (karıştır, tekrarla, sarma) soluk görünür.

### Tepsi menüsü (bilgisayarda)
| Seçenek | Açıklama |
|---|---|
| Adres / PIN | Telefonun bağlanacağı adres ve eşleşme PIN'i |
| Bağlı cihazlar | Şu an bağlı telefonlar |
| Yönetici olarak yeniden başlat | CPU sıcaklığı ve FPS için gereklidir |
| Windows ile başlat | Bilgisayar açılınca PcDeck'i başlatır (yönetici modundaysa yönetici olarak) |
| Eşleşmeleri sıfırla | Tüm telefonların bağlantısını keser, yeni PIN üretir |
| Veri klasörünü aç | Ayarlar ve günlük dosyası |

---

## CPU sıcaklığı ve FPS için ek adımlar

Bazı göstergeler Windows'ta özel izin ister:

| Gösterge | Ne gerekir |
|---|---|
| CPU sıcaklığı | PcDeck **yönetici olarak** çalışmalı ve [PawnIO](https://pawnio.eu/) sürücüsü kurulu olmalı (`winget install namazso.PawnIO`) |
| Oyun FPS'i | PcDeck **yönetici olarak** çalışmalı (Intel PresentMon ile ölçülür, oyuna hiçbir şey enjekte edilmez) |
| GPU sıcaklığı, diğerleri | Ek bir şey gerekmez |

Tepsi menüsünden **"Yönetici olarak yeniden başlat"**, ardından **"Windows ile başlat"**'ı işaretlerseniz
bilgisayar her açıldığında PcDeck yönetici olarak kendiliğinden başlar.

---

## Sorun giderme

| Sorun | Çözüm |
|---|---|
| Telefon bilgisayarı bulamıyor | Aynı Wi-Fi'da olduğunuzdan emin olun. Güvenlik Duvarı'nda PcDeck'e (Ortak ağlar dahil) izin verin. IP'yi elle girmeyi deneyin. |
| CPU sıcaklığı "—" | Yönetici olarak yeniden başlatın; PawnIO kurulu mu kontrol edin. |
| FPS görünmüyor | PcDeck yönetici olarak mı çalışıyor? Oyun penceresi önde mi? |
| Tuş kombinasyonu bir pencerede çalışmıyor | Yönetici olarak çalışan pencerelere (ör. Görev Yöneticisi) normal programlar tuş gönderemez; PcDeck'i yönetici olarak çalıştırın. |
| Yeniden derlenen PcDeck açılmıyor | Windows **Akıllı Uygulama Denetimi** imzasız programları engelleyebilir. *Windows Güvenliği → Uygulama ve tarayıcı denetimi* bölümünden kontrol edin. |
| Bir oyun/uygulama listede yok | Listede Başlat menüsü, masaüstü, Steam, Epic ve Store uygulamaları taranır. Programın Başlat menüsünde kısayolu yoksa masaüstüne bir kısayol koymanız yeterli. |

---

## Proje yapısı

```
PcDeck/
├─ pc-server/                 Windows tepsi uygulaması (C# / .NET 8, WinForms + ASP.NET Core)
│  ├─ DeckHub.cs              WebSocket protokolü, eşleşme, periyodik durum gönderimi
│  ├─ MediaService.cs         Medya oturumu (Windows SMTC): bilgi, kapak, kontrol
│  ├─ AudioService.cs         Ses, mikrofon, uygulama karıştırıcı, varsayılan aygıt (Core Audio)
│  ├─ PerfService.cs          CPU/GPU/RAM/ağ/disk (LibreHardwareMonitor + performans sayaçları)
│  ├─ FpsService.cs           Oyun FPS'i (PresentMon) ve monitör Hz
│  ├─ ShortcutService.cs      Program tarama (Başlat, Steam, Epic, Store) ve çalıştırma
│  ├─ InputSender.cs          Tuş kombinasyonu gönderimi (SendInput)
│  ├─ TrayContext.cs          Tepsi simgesi, menü, Windows ile başlat
│  ├─ deploy.ps1              Derle → çalışanı kapat → kur → başlat
│  └─ tools/get-presentmon.ps1
├─ android/                   Telefon uygulaması (Kotlin + Jetpack Compose)
│  └─ app/src/main/java/com/pcdeck/app/
│     ├─ net/DeckClient.kt    Keşif, WebSocket bağlantısı, yeniden bağlanma
│     └─ ui/                  ShortcutsPage, MediaPage, PerfPage, ConnectScreen
└─ docs/screenshots/
```

### Kullanılan kütüphaneler
- [NAudio](https://github.com/naudio/NAudio): Windows Core Audio erişimi
- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor): sıcaklık ve donanım sensörleri
- [Intel PresentMon](https://github.com/GameTechDev/PresentMon): oyun kare hızı ölçümü (derleme sırasında indirilir)
- [OkHttp](https://square.github.io/okhttp/): Android WebSocket istemcisi
- Jetpack Compose + Material 3

---

## Güvenlik notları
- PcDeck yalnızca **yerel ağda** çalışır; internete hiçbir şey göndermez.
- Komut kabul etmeden önce her telefon eşleşmek zorundadır. Eşleşme iki adımlıdır: doğru **PIN** + bilgisayarda **"İzin ver" onayı**. PIN bilinse bile bilgisayar başındaki kişi onaylamadan kimse eşleşemez.
- PIN denemeleri tüm bağlantılar için ortak sayılır ve sırayla, en az 1 saniye arayla işlenir. **5 hatalı denemede** eşleştirme 5 dakika kilitlenir (tekrarında süre 60 dakikaya kadar katlanır), **PIN kendiliğinden yenilenir** ve tepside uyarı çıkar.
- Telefon–bilgisayar trafiği yerel ağda şifrelenmeden (`ws://`) gider; PcDeck'i yalnızca güvendiğiniz, parolalı ağlarda kullanın.
- Eşleşme bilgileri ve PIN `pc-server\dist\data\config.json` içinde tutulur; bu klasör depoya **eklenmez**.

---

## Lisans

[MIT](LICENSE). Kullanılan kütüphaneler kendi lisanslarına tabidir
(NAudio: MIT, LibreHardwareMonitor: MPL-2.0, Intel PresentMon: MIT, OkHttp: Apache-2.0).
