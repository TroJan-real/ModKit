# ModKit

Basit, ücretsiz oyun mod yöneticisi. Oyun klasörünü verirsin, oyunu tanır, modu kurar, istersen tek komutla geri alır.

## Özellikler (v0.1 çekirdek)
- Klasörden oyun tanıma (exe + karakteristik dosyalar, alt klasörlere de bakar)
- Zip modu doğru klasöre kurma, ezilen dosyaları yedekleme
- Tek komutla kaldırma ve orijinali geri yükleme
- Zip-slip koruması, yarım kalan kurulumu geri alma
- **Akıllı yerleşim (v0.2):** Zip'in iç yapısına ve oyunun gerçek klasör ağacına bakıp modun nereye gideceğine karar verir
  - Wrapper klasörü atlar (`MyMod-1.2/Data/...` -> `Data/...`)
  - Eksik üst klasörü bulur (`Meshes/...` -> `Data/Meshes/...`)
  - Klasörsüz dosyaları uzantı kurallarıyla yönlendirir (`.esp` -> `Data`, `.dll` -> `Data/SKSE/Plugins`)
  - readme/ekran görüntüsü/çöp dosyaları atlar
  - FOMOD ve seçenekli (Option A/B) modlarda durup sorar (`--force` ile zorlanır)
  - Her karar için güven yüzdesi verir
- Oyun profilleri JSON: `src/ModKit/profiles/`
- **Mevcut mod taraması (v0.5):** Oyun klasöründeki önceden kurulu modları bulur; Vortex manifestlerini (`vortex.deployment.json`) okuyup Vortex modlarını salt okunur gösterir

## Gerekli kütüphaneler (v0.6)
Oyun seçilince eksik mod altyapısı (BepInEx, REFramework, SKSE, UE4SS, SMAPI...) tek tıkla indirilip kurulur. Veri: `src/ModKit/profiles/frameworks/`. Yeni kütüphane eklemek için `frameworks.json`'a bir kayıt, oyuna bağlamak için `game-frameworks.json`'a bir satır ekle. GitHub'da bulunmayan altyapılar (SKSE, F4SE, SFSE, Script Hook V vb.) için kendi depona `frameworks` etiketli bir release aç ve `<id>.zip` olarak yükle; Ayarlar'dan depoyu yaz.

## Kurulum paketi (başkalarına vermek için)
`build-installer.bat` çalıştır (.NET 8 SDK + [Inno Setup 6.3+](https://jrsoftware.org/isdl.php) gerekir). Çıkan `dist\ModKit-Setup-0.5.4.exe` normal bir Windows kurulum sihirbazıdır: çift tıkla, ileri ileri, kısayol oluşur. Kullanan kişide .NET kurulu olması gerekmez.

## Hızlı başlangıç (geliştirici, masaüstü arayüzü)
1. `publish.bat` dosyasına çift tıkla (.NET 8 SDK kurulu olmalı). Bitince `publish\modkit.exe` oluşur.
2. `modkit.exe`'ye çift tıkla, koyu temalı masaüstü arayüzü açılır (komut satırı gerekmez).
3. Sol menüden:
   - **Dashboard**: Başlangıç rehberi ve yüklü profiller
   - **Games**: Bilgisayardaki Steam/oyun klasörlerini otomatik tarama veya manuel klasör seçme
   - **Ayarlar > Gelişmiş > Oyun Profilleri**: `.json` oyun profillerini ekleme, düzenleme ve silme
   - **Settings**: Kopya / hardlink modu, otomatik dağıtım ve tarama klasörleri
   - **Oyun içi (Mods / Conflicts / Staging & Files / Play)**: `.zip` mod sürükle-bırak, kurulum planı önizleme, öncelik sırası, çakışma çözümü, tek tıkla dağıtım/purge ve oyunu başlatma

## Nasıl çalışır (staging + dağıtım)
1. **Mod Kur**: Mod, `.modkit/staging/<mod>/` içine açılır (oyun köküne göre yapıyı birebir yansıtır). Oyun klasörüne henüz dokunulmaz.
2. **Deploy (Dağıt)**: Etkin modlar, öncelik sırasına göre oyun klasörüne yansıtılır. Önce **hardlink** (disk alanı harcamaz, aynı sürücü gerekir), olmazsa kopya.
3. **Çakışma & Öncelik**: Listedeki sıra numarası büyük olan mod çakışmada kazanır. Kaybeden dosya staging'de bozulmadan durur, arayüzden sıra değiştirilince kazanan güncellenir.
4. **Orijinal Yedekleme & Purge**: Oyundaki orijinal dosya ezilmeden önce `.modkit/originals/` içine alınır. Mod kapatma, kaldırma veya **Purge** orijinalleri geri koyar.

> Hardlink notu: Dağıtılan dosya ile staging dosyası aynı veridir. Oyun ya da başka bir program dağıtılan dosyayı değiştirirse staging kopyası da değişir. Bunu istemiyorsan **Settings** altından "Sadece kopya kullan" seçeneğini aç.

## Tasarım notu ve lisans
Bu mimari, Vortex gibi mod yöneticilerinin **genel çalışma mantığından** (oyun tanıma, staging, deploy/purge, öncelik) esinlenmiştir. Kaynak kodu sıfırdan C# (.NET 8 WPF) ile yazılmıştır. Oyun profilleri (`src/ModKit/profiles/*.json`) kendi JSON dosyalarımızdır.

## Derleme
```bat
publish.bat
```
veya doğrudan çalıştırmak için:
```bat
dotnet run --project src\ModKit\ModKit.csproj
```

## Yeni oyun eklemek
`src/ModKit/profiles/` içine bir JSON ekle:
```json
{
  "name": "Oyun Adı",
  "exe": ["oyun.exe"],
  "files": ["Data/dosya.esm"],
  "rootOffset": ".",
  "modFolder": "Data",
  "note": "İsteğe bağlı not",
  "rules": [
    { "ext": [".esp", ".esm"], "target": "Data" },
    { "ext": [".dll"], "target": "Data/SKSE/Plugins" }
  ]
}
```

## Yol haritası
- [x] Staging + deploy/purge, öncelik ve çakışma yönetimi
- [ ] `modkit scan`: Steam kütüphanelerinden kurulu oyunları otomatik bul
- [ ] Dışarıdan değiştirilen dosyaları algıla (import/revert)
- [ ] Popüler oyun profilleri (doğrulanmamış işaretiyle)
- [x] Zip yapısı analizi (wrapper, eksik klasör, uzantı kuralları)
- [ ] Seçenekli modlarda klasör seçimi (`--select`) ve FOMOD desteği
- [ ] Sürükle-bırak arayüz
- [ ] Daha çok oyun profili
- [ ] Mod kütüphanesi sitesi (hesap, yükleme, tarama)

## Lisans
MIT
