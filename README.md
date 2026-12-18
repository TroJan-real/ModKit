<div align="center">

<img src="docs/modkit-logo.svg" alt="ModKit" width="420">

**Basit, ücretsiz ve yerel çalışan oyun mod yöneticisi.**
Oyunu tanır, modu doğru yere kurar, gereken altyapıyı indirir, tek tıkla geri alır.

[![Sürüm](https://img.shields.io/badge/sürüm-0.8.0-orange)](CHANGELOG.md)
[![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![Platform](https://img.shields.io/badge/platform-Windows-0078D6)](#kurulum)
[![Oyun](https://img.shields.io/badge/desteklenen%20oyun-634-brightgreen)](src/ModKit/profiles/games/INDEX.md)
[![Lisans: MIT](https://img.shields.io/badge/lisans-MIT-yellow)](LICENSE)

</div>

---

## İçindekiler
- [Neden ModKit?](#neden-modkit)
- [Özellikler](#özellikler)
- [Kurulum](#kurulum)
- [Kullanım](#kullanım)
- [Nasıl çalışır](#nasıl-çalışır)
- [Mod altyapıları (BepInEx, UE4SS, SKSE...)](#mod-altyapıları)
- [Oyun profilleri](#oyun-profilleri)
- [Geliştirme](#geliştirme)
- [Yol haritası](#yol-haritası)
- [Lisans](#lisans)

## Neden ModKit?
- **Oyun dosyalarına dokunmadan kurar.** Modlar önce ayrı bir alana açılır, sen "dağıt" deyince oyuna yansır. Bozulan bir şey olursa **Purge** ile oyun ilk haline döner.
- **Zip'in içini anlar.** Gereksiz üst klasörleri atlar, eksik `Data/` gibi klasörleri tamamlar, dosyaları uzantısına göre doğru yere koyar.
- **Gereken altyapıyı kendisi getirir.** BepInEx, REFramework, UE4SS, SMAPI gibi mod yükleyicileri eksikse tek tıkla indirip kurar.
- **Tamamen yerel.** Hesap gerekmez, veri toplamaz. Sadece kapak görselleri, güncelleme kontrolü ve altyapı indirmeleri için internete çıkar ([gizlilik](PRIVACY.md)).

## Özellikler

| | |
|---|---|
| 🎮 **Oyun tanıma** | Steam kütüphanelerini ve diskleri tarar, 634 oyunu exe ve karakteristik dosyalardan tanır. Katalogda olmayan oyunlar genel profille eklenir. |
| 🧠 **Akıllı yerleşim** | Wrapper klasörü atlama (`MyMod-1.2/Data/...` → `Data/...`), eksik üst klasör (`Meshes/...` → `Data/Meshes/...`), uzantı kuralları (`.esp` → `Data`). Her karar için güven yüzdesi. |
| 👁️ **Kurulum planı** | Kurmadan önce her dosyanın nereye gideceğini gösterir. FOMOD veya seçenekli (Option A/B) modlarda durup sorar. |
| 📦 **Arşiv desteği** | `.zip`, `.7z`, `.rar`, `.tar`, `.gz`. Sürükle-bırak ile kurulum. |
| 🔌 **Yükleyici paketleri** | UE4SS, ASI loader, ENB gibi proxy DLL'li paketleri oyunun exe klasörüne (`Binaries/Win64` vb.), UE4SS script modlarını `ue4ss/Mods` altına kurar; aynı arşivdeki `.pak` dosyaları `~mods`'a gider. |
| 🩺 **Sağlık raporu** | Her oyun için ayrı sayfa: eksik mod altyapıları, modların istediği eksik gereksinimler, dosya çakışmaları ve elle kurulmuş modlar. Sorun sayısı menüde rozet olarak görünür. |
| ⚖️ **Öncelik ve çakışma** | Aynı dosyayı değiştiren modlar listelenir. Öncelik numarası büyük olan kazanır, sırayı değiştirmek yeter. |
| 🧰 **Mod altyapıları** | 33 altyapı, 289 oyun eşlemesi. Mono/IL2CPP ve x64/x86 otomatik seçilir. Kendi GitHub deponu kaynak olarak verebilirsin. |
| 🔍 **Mevcut mod taraması** | Elle kurulmuş modları bulur, ModKit'e aktarır. Unreal oyunlarında aynı adlı `.pak/.utoc/.ucas` dosyalarını tek mod olarak gruplar. Vortex modlarını (`vortex.deployment.json`) salt okunur gösterir. Steam Atölyesi modlarını adı ve görseliyle listeler. |
| 🖼️ **Poster kartlı arayüz** | Koyu tema, Steam kapak görselli oyun kartları, sanallaştırılmış liste (yüzlerce oyunda bile akıcı). |
| ▶️ **Oyunu başlat** | Steam oyunları `steam://rungameid` ile açılır, böylece BepInEx gibi yükleyiciler doğru çalışır. |
| 💬 **Rehber Kira** | İlk açılışta uygulamayı adım adım tanıtan rehber; ara sıra kısa ipuçları verir. Ayarlar'dan kapatılabilir, tur tekrar başlatılabilir. |
| 🔄 **Otomatik güncelleme** | Yeni sürümü uygulama içinden indirip kurar; kopan indirme kaldığı yerden devam eder. |
| 🛡️ **Güvenlik** | Zip-slip koruması, ezilen her dosyanın yedeği, yarım kalan kurulumu geri alma, yazma izni kontrolü. |

## Kurulum

### Hazır kurulum (kullanıcılar için)
`ModKit-Setup-0.8.0.exe` dosyasını ([Releases](https://github.com/TroJan-real/ModKit/releases) sayfasından ya da aşağıdaki `build-installer.bat` ile) çalıştır.
- Yönetici izni istemez.
- .NET kurulu olması **gerekmez**.
- Masaüstü ve Başlat menüsü kısayolu ekler, Windows'tan kaldırılabilir.

**Kod imzalama:** Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/). Ayrıntılar: [imza politikası](CODE_SIGNING_POLICY.md) · [gizlilik](PRIVACY.md).

### Kaynaktan derleme
Gereken: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

```bat
publish.bat
```
Tek dosyalık `publish\modkit.exe` oluşur. Kurulum sihirbazı da istersen [Inno Setup 6.3+](https://jrsoftware.org/isdl.php) kurup şunu çalıştır:

```bat
build-installer.bat
```
Çıktı: `dist\ModKit-Setup-0.8.0.exe`

## Kullanım

<div align="center"><img src="docs/usage-flow.svg" alt="Kullanım akışı" width="760"></div>

1. **Oyunu ekle.** Oyunlar sayfasında algılanan oyunun kartındaki **+ Ekle**'ye tıkla. Listede yoksa **↻ Diski Tara** yap veya klasörü elle seç.
2. **Altyapıyı onayla.** Oyun bir mod yükleyici istiyorsa ModKit "şu kütüphaneler indirilecek" penceresi açar. **Tamam** de.
3. **Modu sürükle.** Arşivi pencereye bırak, kurulum planına bak, onayla.
4. **Sırala.** Çakışma varsa **Çakışmalar** sekmesi görünür; öncelikleri ayarla.
5. **Oyna.** **Oyunu Başlat**'a bas.

## Nasıl çalışır

<div align="center"><img src="docs/staging-deploy-flow.svg" alt="Staging ve dağıtım akışı" width="760"></div>

1. **Staging:** Mod, `<oyun>/.modkit/staging/<mod>/` içine açılır. Oyun klasörüne henüz dokunulmaz.
2. **Dağıtım:** Etkin modlar öncelik sırasıyla oyun klasörüne kopyalanır (varsayılan) ya da hardlink ile yansıtılır.
3. **Çakışma:** Kaybeden modun dosyası staging'de bozulmadan durur; sıra değişince kazanan güncellenir.
4. **Yedek ve Purge:** Oyunun orijinal dosyası ezilmeden önce `.modkit/originals/` altına alınır. Modu kapatmak, silmek veya **Purge** orijinali geri koyar.

> **Hardlink notu:** Hardlink disk alanı harcamaz ama dağıtılan dosya ile staging dosyası aynı veridir; oyun dosyayı değiştirirse staging de değişir. Bu yüzden varsayılan mod **kopya**. Ayarlar'dan değiştirebilirsin.

Tüm durum `.modkit/state.json` dosyasında tutulur. Uygulama hataları `%APPDATA%\ModKit\error.log` dosyasına yazılır.

## Mod altyapıları
Bir oyun açıldığında ModKit gereken altyapının kurulu olup olmadığına bakar; eksikse indirip oyun klasörüne kurar. İsteğe bağlı olanlar (ör. UE4SS) işaretsiz gelir. Oyun ayarlarındaki **Kütüphaneleri Kontrol Et / Kur** düğmesiyle her zaman açılabilir.

- **Veri:** [`frameworks.json`](src/ModKit/profiles/frameworks/frameworks.json) (altyapı nereden iner, nereye kurulur, kurulu olduğu nasıl anlaşılır) ve [`game-frameworks.json`](src/ModKit/profiles/frameworks/game-frameworks.json) (hangi oyun neyi ister).
- **Motor tespiti:** Eşlemesi olmayan oyunlarda RE Engine, Unity ve Unreal otomatik tanınıp öneri sunulur.
- **Kendi deponu kullan:** GitHub'da resmi sürümü olmayan altyapılar (SKSE, F4SE, Script Hook V...) için kendi deponda `frameworks` etiketli bir release aç, `<id>.zip` olarak yükle ve **Ayarlar > Kütüphane Deposu**'na `kullanici/depo` yaz. Depodaki `frameworks/*.json` dosyaları listeyi uygulamayı güncellemeden yeniler.
- **Geri alma:** Ezilen dosyalar `.modkit/fw-backup`, kurulan dosyalar `.modkit/frameworks.json` içinde tutulur.

## Oyun profilleri
Her desteklenen oyunun `src/ModKit/profiles/games/` altında kendi JSON dosyası var ([liste](src/ModKit/profiles/games/INDEX.md)).

| Doğrulama seviyesi | Anlamı | Sayı |
|---|---|---|
| ayrıntılı | Oyuna özel kaynaklı tam `modding` bloğu (`profiles/` kökünde) | Skyrim SE, Valheim, Stardew Valley |
| `family` | Oyun ailesinin (BepInEx, Unreal pak...) kuralı kaynaklı, oyuna özel kısımlar `unverified` altında | 240 |
| `catalog` | Sadece katalog alanları, ileride doldurulacak | 393 |

**Kural:** kaynağı olmayan bilgi profile girmez; bilinmeyen her şey `unverified` listesine yazılır. Şema: [`SCHEMA.md`](src/ModKit/profiles/SCHEMA.md).

Basit bir profil:
```json
{
  "name": "Oyun Adı",
  "exe": ["oyun.exe"],
  "files": ["Data/dosya.esm"],
  "modFolder": "Data",
  "steamAppId": "123456",
  "rules": [
    { "ext": [".esp", ".esm"], "target": "Data" },
    { "ext": [".dll"], "target": "Data/SKSE/Plugins" }
  ]
}
```
Profiller ayrıca uygulama içinden **Ayarlar > Gelişmiş > Oyun Profilleri** altında düzenlenebilir.

## Geliştirme
```bat
dotnet run --project src\ModKit\ModKit.csproj
```

```
src/ModKit/
├─ Core/             # Oyun tanıma, yerleşim analizi, staging/dağıtım, altyapılar, tarayıcılar
├─ profiles/
│  ├─ games/         # Oyun başına profiller (634)
│  └─ frameworks/    # Mod altyapıları ve oyun eşlemeleri
├─ Styles/           # Koyu tema
└─ *.xaml            # Pencereler (ana pencere, açılış, kurulum planı, altyapı, profil editörü)
tests/ModKit.Tests/     # Tüm oyun profilleri + çekirdek testler
tools/
├─ gen_batch.py         # Katalogdan profil üretir (elle düzeltilmişleri ezmez)
└─ validate_profiles.py # Her kuralın kaynağı var mı kontrol eder
installer/ModKit.iss    # Inno Setup betiği
.github/workflows/      # Otomatik derleme ve release
```

Profil denetimi:
```bat
python tools\validate_profiles.py
```

### Test
```bat
dotnet run --project tests\ModKit.Tests -c Release
```
Her oyun profili için sahte bir Steam oyun klasörü kurar ve şunları dener: oyun doğru tanınıyor mu, gereken altyapı öneriliyor mu, örnek mod doğru klasöre kuruluyor mu, Purge ve kaldırma sonrası oyun klasörü birebir ilk haline dönüyor mu. Rapor: `tests\out\report.md`.

- `--net`: altyapıların indirme kaynaklarını da kontrol eder (GitHub saatte 60 istek sınırı koyar; `GITHUB_TOKEN` ortam değişkeni bunu kaldırır).
- `--only Skyrim`: sadece adında "Skyrim" geçen oyunlar.

Sahte klasörler ModKit'in kendi adımlarını doğrular; oyunun modu gerçekten yükleyip yüklemediğini sadece gerçek oyunda görebilirsin.

### Sürüm çıkarma
1. Sürümü 4 yerde artır: `src/ModKit/ModKit.csproj`, `installer/ModKit.iss`, `build-installer.bat`, `README.md`.
2. `CHANGELOG.md` başına `## vX.Y.Z - başlık` girdisi yaz.
3. `main`'e pushla.

GitHub Actions bu sürüm için release yoksa testleri çalıştırır, kurulum dosyasını derler ve release'i exe'siyle yayınlar (notlar CHANGELOG'dan). Testlerden biri kalırsa release çıkmaz. Sürüm değişmeyen push'larda bir şey yapmaz.

## Yol haritası
- [x] Staging, dağıtım/purge, öncelik ve çakışma yönetimi
- [x] Zip yapısı analizi ve akıllı yerleşim
- [x] Steam ve disk taramasıyla otomatik oyun bulma
- [x] Sürükle-bırak masaüstü arayüzü, 7z/RAR desteği
- [x] Vortex ve Steam Atölyesi taraması
- [x] Otomatik mod altyapısı kurulumu
- [x] 634 oyunun hepsine profil dosyası
- [x] Oyun başına sağlık raporu ve gereksinim kontrolü
- [x] Mod yükleyici paketlerini (UE4SS, proxy DLL) exe klasörüne kurma
- [x] Uygulama içi güncelleme ve otomatik release
- [x] İlk açılış rehberi (Kira)
- [ ] Kod imzalama (SignPath başvurusu yapıldı)
- [ ] `catalog` seviyesindeki profilleri kaynaklarla doldurmak
- [ ] Seçenekli modlarda klasör seçimi ve tam FOMOD desteği
- [ ] Dışarıdan değiştirilen dosyaları algılama (içe aktar / geri al)
- [ ] Mod kütüphanesi sitesi

Tüm değişiklikler: [CHANGELOG.md](CHANGELOG.md)

## Lisans
[MIT](LICENSE). Kod sıfırdan C# (.NET 8 WPF) ile yazılmıştır. Mimari, Vortex gibi mod yöneticilerinin genel çalışma mantığından (staging, dağıtım, öncelik) esinlenmiştir; onlardan kod alınmamıştır.
