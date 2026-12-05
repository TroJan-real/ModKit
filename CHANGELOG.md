# Changelog

## v0.5.4 - poster kartlı oyun listesi
- **Oyunlar sayfası yenilendi:** Eklenen, algılanan ve desteklenen tüm oyunlar artık Steam kapak görseli (dikey poster) dolu kartlar olarak gösterilir; oyun adı altta, koyu geçişin üstünde. Pencere genişliğine göre sütun sayısı ve kart boyu otomatik ayarlanır.
- **Başlıklar:** "Desteklenen tüm oyunlar 633" gibi sayaçlı başlık, "Oyun algılanmadı mı?" açıklaması ve sağda **Ad A–Z / Z–A** sıralama düğmesi. Açılır-kapanır liste kaldırıldı, hepsi tek sayfada akıcı kayar.
- **Kartlar:** Eklenen oyuna tıkla = yönet (sağ üstte ✕ ile listeden çıkar); algılanan oyun kartında "+ Ekle" rozeti, tıklayınca ekler ve açar; desteklenen oyuna tıklayınca klasör seçtirir.
- **Performans:** Liste sanallaştırıldı (sadece ekrandaki kartlar çizilir), görseller ekrana gelince yüklenir; bellekte en fazla 160 poster tutulur. Posterler küçültülüp `images.pack` içinde saklanır (oyun başına ~30 KB). Kapak yoksa renkli monogram gösterilir.

## v0.5.3 - tarama ilerlemesi, marka renkleri, özel açılış sesi
- **Tarama çubuğu:** "↻ Diski Tara" (ve açılıştaki otomatik tarama) sırasında yüzdeli ilerleme çubuğu ve o an taranan klasör gösterilir; bitince "Tamamlandı: N oyun" yazıp kapanır.
- **Açılış yazısı:** ModKit yazısı marka renklerine ve uygulamanın yazı tipine (Segoe UI) geçti: "Mod" beyaz, "Kit" turuncu. Dönen halka ve arka plan lekeleri de turuncu/mor/mavi marka paletinde.
- **Açılış sesi:** Kendi yüklediğin ses (`Assets/startup.wav`, 16-bit'e çevrilip 5 sn'ye kısaltıldı) exe içine gömülür; yükleme biterken başlar, yükseliş uygulama açılırken zirve yapar.

## v0.5.2 - Steam ile başlatma, Cyberpunk taraması, izin kontrolü
- **Oyunu Başlat:** Steam kütüphanesindeki oyunlar artık Steam üzerinden başlatılır (`steam://rungameid`), böylece SteamAPI bağlantısı ve BepInEx gibi başlatma ayarları doğru çalışır. Steam dışı kurulumlar eskisi gibi doğrudan exe ile açılır.
- **Cyberpunk 2077 taraması:** `bin/x64/plugins`, `red4ext/plugins`, `r6/scripts`, `r6/tweaks`, `r6/inputs` klasörleri de taranır (önceden sadece `archive/pc/mod` bakılıyordu).
- **Yazma izni kontrolü:** Oyun klasörüne yazılamıyorsa (ör. Program Files) uyarı bandı çıkar; modlar yine listelenir, kurma/aktarma/silme için yönetici olarak çalıştırmak gerekir.

## v0.5.1 - hata düzeltmeleri, 7z/RAR, yeni açılış ekranı
- **Çökme düzeltildi:** ".modkit Klasörü" düğmesi klasör oluşturulamayınca ya da açılamayınca uygulamayı çökertiyordu; artık hata mesajı gösterir. `state.json` elle bozulursa/silinirse uygulama çökmez (bozuk dosya `.bozuk` olarak yedeklenir). Beklenmeyen hatalarda uygulama kapanmaz, `%APPDATA%\ModKit\error.log` dosyasına yazılır.
- **Arşiv desteği:** Mod kurarken `.zip` yanında `.7z`, `.rar`, `.tar`, `.gz` de seçilebilir ve sürükle-bırak yapılabilir (SharpCompress; arşiv geçici zip'e çevrilip aynı güvenli akıştan geçer).
- **Açılış ekranı yenilendi:** Büyük, hareketli renkli arka plan, ortada ModKit yazısı, altta dönen halka. Yükleme bitince halka kaybolur, ModKit yazısı yavaşça söner, uygulama açılır.
- **Açılış sesi:** Uygulama açılırken kısa bir ses çalar (dosya gerekmez, kodla üretilir).

## v0.5.0 - yeni görünüm, açılış ekranı, Vortex taraması
- **Açılış ekranı:** Uygulama açılırken animasyonlu yükleme ekranı (dönen halka, nefes alan logo, ilerleme çubuğu, durum yazısı) görünür; ana pencere hazır olunca yumuşakça belirir.
- **Vortex taraması:** Oyun klasöründeki `vortex.deployment*.json` manifestleri okunur; Vortex ile kurulan modlar adlarıyla ve dosya sayılarıyla "Vortex" rozetiyle listelenir. Bu modlar salt okunurdur (ModKit taşımaz/silmez), Vortex'in kurulumu bozulmaz. Elle kurulan modlar eskisi gibi "ModKit'e Aktar" ile yönetilir.
- **Kaydırma çubukları:** Windows'un kalın gri çubuğu yerine ince, yuvarlak, koyu temaya uygun çubuk (üzerine gelince belirginleşir, sürüklerken turuncu olur).
- **Oyunu Başlat butonu:** Yazı rengi zemin rengine karışıyordu (açık zemin üstüne açık yazı). Artık canlı yeşil gradyan, beyaz yazı, oynat ikonu ve parlama efekti var. Aynı hata diğer renkli butonlarda da düzeltildi.
- **Menüler:** Klasik liste yerine ikonlu, bölüm başlıklı yan menü; seçili öğede kayarak beliren turuncu çubuk ve yumuşak parlama. Üst çubukta ince renk şeridi, ana sayfada karşılama kartı ve gradyan hızlı işlem kartları.
- **Görseller:** Yüzlerce küçük `.img` dosyası yerine tek dosyada (`images.pack`) tutulur; eski önbellek ilk açılışta içe aktarılır ve silinir.

## v0.4.0 - sadeleştirme, logolar, Steam Atölyesi, kurulum sihirbazı
- **Kurulum sihirbazı:** `build-installer.bat` ile `dist\ModKit-Setup-0.4.0.exe` üretilir (Inno Setup). Yönetici izni istemez, .NET kurulu olması gerekmez (self-contained yayın), masaüstü/başlat menüsü kısayolu ve kaldırma kaydı ekler.
- **Oyun logoları:** Oyunlar sayfasındaki tüm kartlarda ve "Desteklenen Oyunlar" listesinde Steam logosu gösterilir (diske önbelleğe alınır; bulunamazsa exe ikonu/monogram).
- **Steam Atölyesi:** Steam'in indirdiği Atölye modları oyun içinde taranır, adları ve görselleri Steam'den çekilip listelenir; "Steam Atölyesi" düğmesi oyunun Atölye sayfasını Steam'de açar.
- **Sadeleşme:** Başlıktaki "750 Oyun" rozeti kaldırıldı, tüm sayılar gerçek profil sayısından hesaplanıyor. Profiller menüden ve ana sayfadan çıkarıldı (Ayarlar > Gelişmiş altında). "Çakışmalar" sekmesi sadece çakışma varsa görünür, "Dağıt" düğmesi sadece otomatik dağıtım kapalıysa görünür.
- **Katalog temizliği:** Mod desteği tanımlı olmayan 106 oyun ve mod kullanımı yasaklanabilecek 8 çevrimiçi oyun (Genshin, Tarkov, WoW vb.) listeden çıkarıldı (747 -> 633).
- **Her oyunla çalışma:** Katalogda olmayan bir oyun klasörü eklenince reddetmek yerine genel profille eklenir; kurulum yine zip yapısı analizine göre yapılır.
- Varsayılan dağıtım modu artık "kopya" (hardlink bazı oyunlarda dosyayı bozabiliyordu).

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
