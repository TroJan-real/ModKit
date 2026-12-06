# Oyun profili (`modding` bloğu) şeması

Her oyun için `profiles/<oyun>.json`. Üst alanlar (name, exe, files, modFolder, rules, steamAppId) eskisi gibi. `modding` bloğu ModKit'in okuyacağı ayrıntı:

- `sources`: kanıt kaynakları (id -> URL). Her kural `src` ile bunlara bağlanır.
- `loaders[]`: gerekli/isteğe bağlı mod altyapıları (nereden iner, nasıl kurulur, algılanır, nasıl başlatılır/kaldırılır). `autoInstallable:false` = otomatik indirilemez, elle/kendi depondan.
- `paths`: mod/config/kayıt klasörleri.
- `modTypes[]`: mod çeşitleri; `install` (nereye, nasıl), `remove`, `metadata` (manifest dosyası, sonraki faz), `loadOrder`, `requiresLoader`.
- `unverified[]`: KAYNAKLA DOĞRULANMAMIŞ konular. Boş bırakılmaz; bilinmeyen bilgi yazılmaz, buraya yazılır.

Kural: kaynağı olmayan bilgi dosyaya girmez.

## verifiedLevel
- `game`: oyuna özel kaynakla doğrulandı.
- `family`: sadece oyun ailesinin (BepInEx, Unreal pak...) kuralı kaynakla doğrulandı; oyuna özel kısımlar `unverified` içinde.
- `catalog`: kaynaklı araştırma yok, sadece katalogdan gelen alanlar. Sonraki partilerde doldurulur.

Oyun başına dosyalar `profiles/games/` içinde. Üretim: `python tools/gen_batch.py <başlangıç> <bitiş>`.
