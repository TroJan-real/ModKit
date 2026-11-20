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

## Hızlı başlangıç (menü)
1. `publish.bat` dosyasına çift tıkla (.NET 8 SDK kurulu olmalı). Bitince `publish\modkit.exe` oluşur.
2. `modkit.exe`'ye çift tıkla, numaralı menü açılır. Oyun klasörünü ve mod zip'ini pencereye **sürükleyip bırakabilirsin**.
3. Komut satırı kullanmak istersen aşağıdaki komutlar da çalışır; argümansız açınca menü gelir.

## Nasıl çalışır (staging + dağıtım)
1. `install`: Mod, `.modkit/staging/<mod>/` içine açılır (oyun köküne göre yapıyı birebir yansıtır). Oyun klasörüne henüz dokunulmaz.
2. `deploy`: Etkin modlar, öncelik sırasına göre oyun klasörüne yansıtılır. Önce **hardlink** (disk alanı harcamaz, aynı sürücü gerekir), olmazsa kopya.
3. Çakışmada listede **sonraki mod kazanır**. Kaybeden dosya staging'de bozulmadan durur, `priority` ile sıra değişince kazanan değişir.
4. Oyundaki orijinal dosya ezilmeden önce `.modkit/originals/` içine alınır. `disable`/`uninstall`/`purge` onu geri koyar.
5. `purge`: Tüm mod dosyalarını oyundan çeker, oyun orijinal haline döner. Modlar staging'de kalır, `deploy` ile geri gelir.

> Hardlink notu: Dağıtılan dosya ile staging dosyası aynı veridir. Oyun ya da başka bir program dağıtılan dosyayı değiştirirse staging kopyası da değişir. Bu istemiyorsan `--copy` kullan.

## Tasarım notu ve lisans
Bu mimari, Vortex gibi mod yöneticilerinin **genel çalışma mantığından** (oyun tanıma, staging, deploy/purge, öncelik) esinlenmiştir. Vortex'in kaynak kodu GPL-3.0'dır ve bu projede **hiçbir kod kopyalanmamıştır**; her şey sıfırdan yazılmıştır. Oyun profilleri (klasör yolu, exe adı gibi olgusal bilgiler) kendi JSON dosyalarımızdır.

## Kullanım
```
cd src/ModKit
dotnet build -c Release
modkit detect    "D:\Oyunlar\Skyrim"
modkit plan      "D:\Oyunlar\Skyrim" mod.zip           # kurmadan nereye gideceğini gösterir
modkit install   "D:\Oyunlar\Skyrim" mod.zip [mod_adı] [--force] [--copy] [--no-deploy]
modkit list      "D:\Oyunlar\Skyrim"
modkit conflicts "D:\Oyunlar\Skyrim"
modkit priority  "D:\Oyunlar\Skyrim" mod_adı 3
modkit disable   "D:\Oyunlar\Skyrim" mod_adı
modkit enable    "D:\Oyunlar\Skyrim" mod_adı
modkit deploy    "D:\Oyunlar\Skyrim"
modkit purge     "D:\Oyunlar\Skyrim"
modkit uninstall "D:\Oyunlar\Skyrim" mod_adı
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
