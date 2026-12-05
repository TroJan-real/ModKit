# ModKit

Basit, ücretsiz oyun mod yöneticisi. Oyun klasörünü verirsin, oyunu tanır, modu kurar, istersen tek komutla geri alır.

## Özellikler (v0.3)

### Temel İşlevler
- **Klasörden oyun tanıma** — `.exe` ve karakteristiğe göre otomatik tespit.
- **Zip modu doğru klasöre kurma** — Ezilen dosyalar yedeklenir, geri alma garantisi.
- **Tek komutla kaldırma ve orijinali geri yükleme** (`modkit purge`).

### Akıllı yerleşim (v0.2)
Zip'in iç yapısına ve oyunun gerçek klasör ağacına bakarak modun nereye gideceğine karar verir:
- Wrapper klasörü atlar (`MyMod-1.2/Data/...` → `Data/...`)
- Eksik üst klasörü bulur (`Meshes/...` → `Data/Meshes/...`)
- Klasörsüz dosyaları uzantı kurallarıyla yönlendirir (`.esp` → `Data`, `.dll` → `Data/SKSE/Plugins`)
- readme, ekran görüntüsü ve çöp dosyalar atlar
- FOMOD ve seçenekli modlarda durup sorar (`--force` ile zorlanır)
- Her karar için güven yüzdesi verir

### Staging + Deploy (v0.3)
Vortex benzeri model:
1. Mod, `.modkit/staging/<mod>/` içine açılır (oyun klasörüne dokunulmaz).
2. `deploy` ile etkin modlar öncelik sırasına göre oyuna yansıtılır (önce hardlink, olmazsa kopya).
3. Çakışmada **sonraki mod kazanır**; kaybeden dosyalar staging'de bozulmadan durur.
4. Oyundaki orijinal dosya ezilmeden önce `.modkit/originals/` içine alınır. `purge` hepsini geri koyar.

> Hardlink notu: Dağıtılan dosya ile staging dosyası aynı veridir. Oyun ya da başka bir program dağıtılan dosyayı değiştirirse staging kopyası da değişir. Bu istemiyorsan `--copy` kullan.

## Hızlı başlangıç (menü)
1. `publish.bat` dosyasına çift tıkla (.NET 8 SDK kurulu olmalı). Bitince `publish\modkit.exe` oluşur.
2. `modkit.exe`'ye çift tıkla, numaralı menü açılır. Oyun klasörünü ve mod zip'ini pencereye **sürükleyip bırakabilirsin**.

## Komut satırı
```
cd src/ModKit
dotnet build -c Release
modkit detect    "D:\Oyunlar\Skyrim"        # hangi oyun olduğunu söyler
modkit plan      "D:\Oyunlar\Skyrim" mod.zip           # kurmadan nereye gideceğini gösterir
modkit install   "D:\Oyunlar\Skyrim" mod.zip [ad] [--force] [--copy] [--no-deploy]
modkit list      "D:\Oyunlar\Skyrim"
modkit conflicts "D:\Oyunlar\Skyrim"
modkit priority  "D:\Oyunlar\Skyrim" ad 3
modkit disable   "D:\Oyunlar\Skyrim" ad
modkit enable    "D:\Oyunlar\Skyrim" ad
modkit deploy    "D:\Oyunlar\Skyrim"
modkit purge     "D:\Oyunlar\Skyrim"
modkit uninstall "D:\Oyunlar\Skyrim" ad
```

## Yeni oyun eklemek
`src/ModKit/profiles/` içine bir JSON ekle:
```json
{
  "name": "Oyun Adı",
  "exe": ["oyun.exe"],
  "files": ["Data/dosya.esm"],
  "rootOffset": ".",
  "modFolder": "Mods",
  "note": "İsteğe bağlı not",
  "rules": [
    { "ext": [".esp", ".esm"], "target": "Data" },
    { "ext": [".dll"], "target": "Data/SKSE/Plugins" }
  ]
}
```

## Desteklenen oyunlar
- The Elder Scrolls V: Skyrim SE
- The Witcher 3
- Stardew Valley

## Yol haritası
- [x] Staging + deploy/purge, öncelik ve çakışma yönetimi
- [x] Akıllı yerleşim (LayoutAnalyzer)
- [ ] `modkit scan`: Steam kütüphanelerinden kurulu oyunları otomatik bul
- [ ] Dışarıdan değiştirilen dosyaları algıla (import/revert)
- [ ] Popüler oyun profilleri (doğrulanmamış işaretiyle)
- [ ] Seçenekli modlarda klasör seçimi (`--select`) ve FOMOD desteği
- [ ] Sürükle-bırak arayüz geliştirme
- [ ] Daha çok oyun profili
- [ ] Mod kütüphanesi sitesi (hesap, yükleme, tarama)

## Lisans
MIT

Made with 💖