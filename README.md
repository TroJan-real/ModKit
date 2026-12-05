# ModKit

Basit, ücretsiz oyun mod yöneticisi. Oyun klasörünü verirsin, oyunu tanır, modu kurar, istersen tek komutla geri alır.

## 📸 Ekran Görüntüleri ve Akış Şemaları

![Logo](./docs/modkit-logo.png)
*Basit, ücretsiz mod yöneticisi — Vortex benzeri mantık.*

### Menü Ekranı

![ModKit Menü](./docs/menu-screen.png)

Numaralı menü ile: Oyun seç → Mod kur → Sırala → Çakışma kontrolü.  
Sürükle-bırak ile `.zip` dosyasını pencereye atarak mod kurabilirsin.

### Staging + Deploy Akışı

![Staging/Deploy Model](./docs/staging-deploy-flow.png)

Vortex benzeri mantık:
- **Staging:** Mod, oyun klasörüne dokunmadan `.modkit/staging/<mod>/` içinde açılır.
- **Deploy:** Etkin modlar hardlink (aynı sürücü → disk alanı harcamaz) veya kopya ile oyuna yansıtılır.
- **Purge:** Oyundaki tüm mod dosyaları geri alınır, oyun orijinal haline döner.

### Akıllı Yerleşim

![Akıllı Yerleşim](./docs/layout-analyzer.png)

LayoutAnalyzer, zip'in iç yapısını ve oyunun gerçek klasör ağacını karşılaştırarak:
- Wrapper klasörleri atlar (`MyMod-1.2/Data/...` → `Data/...`)
- Eksik üst klasörleri bulur (`Meshes/...` → `Data/Meshes/...`)
- Uzantı kuralları uygular (`.esp/.esm` → `Data`, `.dll` → `Data/SKSE/Plugins`)
- Dokümantasyon, screenshot ve çöp dosyaları atlar

### Kullanım Akışı

![Kullanım Akışı](./docs/usage-flow.png)

```
[1] modkit.exe        → Numaralı menü açılır
[2] detect            → Hangi oyun olduğu tespit edilir
[3] plan              → Kurma öncesinde önizleme ( nereye gidecek, güven %)
[4] install           → Staging'e aç + deploy
[5] list / conflicts  → Durum kontrolü ve çakışma tespiti
[6] priority          → Öncelik sırasını değiştir
[7] purge             → Oyunu orijinal haline geri al
```

## 🛠️ Komut Satırı Kullanımı

```bash
cd src/ModKit
dotnet build -c Release

# Menü ile (en kolay)
modkit.exe "D:\Oyunlar\Skyrim"

# Komut satırı
modkit detect    "D:\Oyunlar\Skyrim"        # hangi oyun olduğunu söyler
modkit plan      "D:\Oyunlar\Skyrim" mod.zip           # kurmadan önizleme
modkit install   "D:\Oyunlar\Skyrim" mod.zip [ad] [--force] [--copy]
modkit list      "D:\Oyunlar\Skyrim"
modkit conflicts "D:\Oyunlar\Skyrim"
modkit priority  "D:\Oyunlar\Skyrim" ad 3
modkit disable   "D:\Oyunlar\Skyrim" ad
modkit enable    "D:\Oyunlar\Skyrim" ad
modkit deploy    "D:\Oyunlar\Skyrim"
modkit purge     "D:\Oyunlar\Skyrim"
modkit uninstall "D:\Oyunlar\Skyrim" ad
```

**Bayraklar:**
- `--force`   → FOMOD/opsiyonlu modlarda otomatik onayla (sormaz)
- `--copy`    → Hardlink yerine kopya ile dağıt (farklı sürücü için)
- `--no-deploy` → Sadece staging'e aç, oyuna yansıtma

## Yeni Oyun Eklemek

`src/ModKit/profiles/` klasörüne JSON profil ekle:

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

## Desteklenen Oyunlar

- The Elder Scrolls V: Skyrim SE
- The Witcher 3
- Stardew Valley

## Yol Haritası

| Durum | Özellik |
|--------|---------|
| ✅ | Staging + deploy/purge, öncelik ve çakışma yönetimi |
| ✅ | Akıllı yerleşim (LayoutAnalyzer) |
| 🔄 | `modkit scan`: Steam kütüphanelerinden otomatik tarama |
| 🔄 | Dışarıdan değiştirilen dosyaları algılama (import/revert) |
| 🔄 | Popüler oyun profilleri topluluk katkısı |
| 🔄 | Seçenekli modlarda klasör seçimi (`--select`) ve FOMOD desteği |
| 🔄 | Sürükle-bırak arayüz geliştirme |
| 🔄 | Mod kütüphanesi sitesi (hesap, yükleme, tarama) |

## Lisans

MIT License — Ücretsiz kullanım, dağıtım ve ticari projelerde kullanıma açıktır.

Made with 💖 by TroJan