# Changelog

## v0.3.1 - menü
- Argümansız açılınca numaralı konsol menüsü (oyun seç, mod kur, aç/kapat, sıra, çakışma, kaldır, purge)
- Son kullanılan oyun klasörleri hatırlanır, sürükle-bırak yolları temizlenir
- `publish.bat` ile tek tıkla derleme

## v0.3.0 - staging + deploy
- Vortex benzeri model (kod kopyalanmadan, sıfırdan): mod staging'e açılır, deploy ile oyuna hardlink/kopya yansıtılır
- Öncelik sırası, çakışma tespiti (`conflicts`), `enable`/`disable`/`priority`
- `purge`: oyunu orijinal haline döndürür; ezilen orijinal dosyalar `.modkit/originals` altında yedeklenir
- `.modkit/state.json` tek durum dosyası; v0.2'nin `.modkit/manifests` sistemi kaldırıldı (v0.2 ile kurulan modları kaldırıp yeniden kur)
- Profillere `steamAppId` / `gogAppId` alanları (otomatik tarama için hazırlık)

## v0.2.0 - akıllı yerleşim
- LayoutAnalyzer: zip yapısını ve oyun klasör ağacını puanlayarak hedef klasörü seçer
- `plan` komutu (kurmadan önizleme), `--force` bayrağı
- Profillere `rules` (uzantı -> hedef klasör)
- Zip yolu güvenlik kontrolü (.. ve sürücü yolu reddedilir), kurulumdan önce toplu doğrulama
- Düzeltme: kaldırırken oyunda önceden var olan boş klasörler silinmiyor, sadece kurulumun oluşturduğu klasörler siliniyor

## v0.1.0 - çekirdek
- Oyun tanıma, mod kurma/kaldırma/yedek, profiller (Skyrim SE, Witcher 3, Stardew Valley)
