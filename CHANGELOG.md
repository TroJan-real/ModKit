# Changelog

## v0.8.1 - Vortex kaldırıldı, tar.gz düzeltmesi
- **Vortex taraması kaldırıldı:** Vortex ile kurulmuş modlar artık ayrıca tanınmıyor; oyun klasöründeki tüm dışarıdan kurulmuş modlar "Mevcut Modlar" listesinde aynı şekilde görünür ve ModKit'e aktarılabilir.
- **.tar.gz modlar kuruluyor:** `.tar.gz` arşivleri açılamıyordu, düzeltildi. Arşiv kütüphanesi (SharpCompress) güncellendi, bilinen bir güvenlik açığı kapandı.

## v0.8.0 - rehber asistan Kira
- **Rehber asistan (Kira):** ModKit ilk kez açılınca sağ alt köşede Kira belirir ve uygulamayı 10 adımda anlatır: oyun bulma, mod kurma, kurulum planı, Dağıt / Geri Al, Sağlık Raporu, işlem geçmişi ve ayarlar. Her adımda ilgili sayfayı açar, anlattığı düğmeyi parlayan bir çerçeveyle gösterir ve duruma göre yüz ifadesi değişir (11 ifade). Tur istenince geçilebilir, bir daha kendiliğinden açılmaz.
- **Kira konuşur:** Konuşmadığı zaman gizlidir; bir şey diyeceği zaman sağ alttan yükselir, birkaç saniye sonra iner (fare üstündeyse bekler, tıklayınca hemen kapanır). Açılışta saate göre hoş geldin der (sabah, öğlen, akşam, gece, hafta sonu). Oyun sayfası açılınca bazen oyuna özel bir laf eder (Skyrim, Stardew, Cyberpunk, Elden Ring ve 20'ye yakın oyun; diğerlerinde genel). "Oyunu Başlat"a basınca "açılıyor" der, gece geç saatte uyarır. Mod kurulunca, dağıtılınca, Geri Al'dan sonra ara sıra yorum yapar; kurulum hatasında üzülür. Ara sıra (7-14 dakikada bir, pencere öndeyken) saate göre bir şey söyler. Her seferinde konuşmaz: olaya göre şans ve bekleme süresi var, aynı cümleyi arka arkaya söylemez.
- Ayarlar › Genel › Rehber asistanı: Kira'yı kapatır/açar, "Turu başlat" turu tekrar açar. İşlem geçmişi paneli açıkken konuşmaz.
- Görseller `tools/guide_images.py` ile hazırlanır: hepsi aynı ölçek ve hizaya getirilir (saçın tepesi ile şortun alt kenarı arası sabit), alt kenar yumuşakça silinir.

- Kurulum planındaki iki yeni mesajın ("Mod yükleyici / DLL dosyaları…", "UE4SS script modu…") çevirisi eksikti; dört dilde eklendi.
## v0.7.9 - sağlık raporu, mod yükleyiciler doğru yere
- **Sağlık Raporu:** Her oyunun sol menüsünde yeni bölüm: mod altyapıları (kurulu / isteğe bağlı / eksik), eksik mod gereksinimleri, çakışmalar ve ModKit dışında kurulmuş modlar tek sayfada. Sorun varsa menüde sayı çıkar. Mod listesinin üstündeki sarı uyarı kutusu kaldırıldı.
- **Mod yükleyiciler doğru yere kuruluyor:** UE4SS (`dwmapi.dll`, `ue4ss/`), ASI yükleyici, ReShade/ENB gibi oyunun exe'sinin yanına giden dosyalar artık exe klasörüne kurulur (Unreal oyunlarında `<Proje>/Binaries/Win64`). Önceden hepsi profildeki mod klasörüne (ör. `Content/Paks/~mods`) düşük güvenle yığılıyordu. Tek başına UE4SS script modları (`<Ad>/Scripts/main.lua`) `ue4ss/Mods/<Ad>/` altına gider.
- **Elle konan Unreal modları:** Oyun klasöründe bulunan aynı adlı `.pak/.utoc/.ucas` dosyaları artık tek mod olarak listelenir (önceden üç ayrı mod görünüyordu).

## v0.7.8 - güncelleme indirme düzeltmesi
- **Güncelleme yarıda kalmıyor:** Bazı internet bağlantıları GitHub'dan indirilen dosyayı birkaç MB'ta kesiyor; güncelleme "Unable to read data from the transport connection" hatasıyla duruyordu. İndirme artık koptuğu yerden devam ediyor (ilerleme olduğu sürece tekrar dener).

## v0.7.7 - 5 dil, ModKit hesabı, yeni oyun
- **Yeni oyun: Drunken Goddess Reflux.** Steam'den kuruluysa otomatik bulunur. Pak modları (`.pak/.utoc/.ucas`) `Content/Paks/~mods` içine kurulur; hile menüsü gibi kod modları için UE4SS isteğe bağlı altyapı olarak sunulur.
- **Diller:** Arayüz artık Türkçe, English, Deutsch, Русский ve Español. Ayarlar → Görünüm → Dil; boşken Windows'un dili kullanılır (desteklenmiyorsa İngilizce). Dil değişince ModKit yeniden başlar.
- **ModKit hesabı:** Ayarlar → Hesap'tan sitedeki hesapla giriş yapılır. Şifre saklanmaz; sadece Windows (DPAPI) ile şifrelenmiş bir oturum anahtarı `%APPDATA%\ModKit\account.dat`'ta tutulur. Çıkışta sunucudaki oturum da kapanır. ModKit hesapsız da tam çalışır.
- **Topluluk modları:** Oyunun mod sayfasındaki yeni düğme, o oyunun sitedeki modlarını tarayıcıda açar.
- **ModKit ile kur:** Sitedeki "ModKit ile kur" düğmesi modu indirip doğrudan kurar (önce sorar; dosyanın SHA-256 özeti doğrulanır, açık ModKit varsa ona iletilir).
- **RimWorld mod kurulumu düzeltildi:** Zip'ten kurulan RimWorld modları `Mods/<mod>/` yerine oyunun `Data/Core` klasörüne kuruluyordu (oradaki `About`, `Defs`, `Textures` klasörleriyle eşleşiyordu). Kendi başına paket olan modlar (RimWorld `About/About.xml`, SMAPI `manifest.json`) artık doğrudan mod klasörüne kendi adıyla kurulur; tek zip'te birden fazla paket de desteklenir.

## v0.7.6 - güncelleme bildirimi
- **Güncelleme bildirimi:** ModKit açılışta ve açık kaldığı sürece 6 saatte bir GitHub'daki son sürüme bakar. Yeni sürüm varsa sağ altta "Yeni sürüm · Güncelle" düğmesi çıkar, zil simgesinde kırmızı nokta belirir. Düğme sürüm notlarını gösterir, onaylanınca kurulum dosyasını indirip kurar (modlar ve ayarlar korunur). Ön sürümler (prerelease) bildirilmez; internet yoksa hiçbir şey gösterilmez.

## v0.7.5 - donma ve hata düzeltmeleri
- **Donma giderildi:** Mod aç/kapa, sıralama, kaldırma, dağıtım, Geri Al, harici mod aktarma/silme ve profil değiştirme artık arka planda çalışır. Önceden dosya kopyalama bitene kadar pencere donuyordu (özellikle büyük modlarda ve "Sadece Kopya" açıkken). İşlem 250 ms'den uzun sürerse ilerleme paneli görünür; işlem sürerken mod listesi kilitlenir ve pencere kapatılamaz (oyun klasörü yarım kalmasın).
- **Altyapı indirirken takılma giderildi:** İndirme döngüsü artık arayüz iş parçacığına dönmüyor; ilerleme yalnızca yüzde değişince bildiriliyor.
- **Veri kaybı düzeltmeleri:** Dağıtım ya da Geri Al yarıda hata verirse (ör. oyun açık, dosya kilitli) o ana kadar yapılanlar kaydedilir; önceden yedeklenen orijinal oyun dosyaları kayıtsız kalıp geri yüklenemiyordu. Harici mod aktarımı yarıda kalırsa taşınan dosyalar artık kaybolmuyor.
- Kilitli dosya hatalarında "oyun açıksa kapatıp tekrar dene" ipucu gösterilir.
- `state.json` okunurken/yazılırken çakışma olursa kısa süre tekrar denenir (arka plan taraması ile aynı anda yazma).
- Erişim izni olmayan bir klasör (ör. `XboxGames`, `WindowsApps`) artık disk taramasını, oyun tanımayı ya da mod taramasını yarıda kesmiyor; o klasör atlanıyor.
- Oyun taraması ya da Steam Atölyesi taraması hata verirse panel "taranıyor"da takılı kalmıyor.
- Mod satırındaki Etkin/Devre Dışı düğmesi kilitliyken beyaza dönmüyor.
- **Kurulum paketi düzeltmesi:** Aynı `publish` klasörüne ikinci kez derleyince oyun profilleri siliniyor, kurulum paketi profilsiz çıkıyordu (tüm oyunlar "Bilinmeyen Unity oyunu", desteklenen oyun sayısı 0). Profiller artık her derlemede kopyalanıyor; Inno Setup profiller eksikse paketi oluşturmayı reddediyor.

## v0.7.4 - toplu mod kurma, eksik gereksinimler
- **Toplu kurulum:** "+ Mod Kur" ile ya da sürükle-bırak ile birden fazla arşiv seçilebilir. Modlar sırayla kurulur, ilerleme gösterilir; plan penceresi yalnızca emin olunamayan arşivlerde açılır. Bir arşiv hata verse de diğerleri kurulur, sonda kurulamayanlar listelenir. Dağıtım en sonda bir kez yapılır; aynı adda mod "Ad (2)" olarak kurulur.
- **Eksik gereksinimler:** Açık modların ihtiyaç duyduğu ama kurulu/açık olmayan modlar mod listesinin üstünde gösterilir, indirme sayfası tek tıkla açılır. Kaynaklar: Thunderstore `manifest.json`, RimWorld `About.xml`, Bethesda `.esp/.esm` master listesi.
- **Düzeltme:** Thunderstore paketleri artık kendi klasörüne kurulur (`BepInEx/plugins/<ModAdı>/`). Önceden her paketin `manifest.json` dosyası aynı yere yazılıp sahte çakışma çıkarıyordu (önceden kurulmuş paketler için modu yeniden kurmak gerekir).

## v0.7.3 - mod profilleri
- **Her oyun için mod profilleri:** Oyun sayfasında sol menüdeki PROFİL bölümünden yeni profil oluşturulur; her profil kendi açık mod seçimini tutar. Profil değişince oyun klasörü hemen o profilin modlarına göre yeniden dağıtılır, diğer profillerin modları oyunda kalmaz.
- Yeni profil boş başlar (tüm modlar kapalı). Bir profildeyken kurulan mod sadece o profilde açık olur. Kaldırılan mod tüm profillerden çıkar; profil silmek modları silmez.
- Mod sıralaması (öncelik) profiller arasında ortaktır.

## v0.7.2 - temalar, yeni açılış ekranı, bölümlü ayarlar, akıcı kaydırma
- **6 renk teması** (Ayarlar > Görünüm): Turuncu, Gece Mavisi, Orman, Ametist, Kızıl, Gece. Tüm menülere anında uygulanır; arayüzdeki tüm renkler artık temadan geliyor (`DynamicResource`).
- **Oyun taraması görünür oldu:** "Oyunu Tara" ve oyun açılışındaki tarama artık yüzdeli ilerleme çubuğu gösteriyor ve sonucu açıkça yazıyor ("4 mod zaten ModKit'te · ModKit dışından kurulmuş mod yok"). Önceden mod bulunamayınca hiçbir şey yazılmıyor, durum çubuğu "taranıyor…" diye kalıyordu.
- **Kaydırma düzeltildi:** Oyunlar sayfasında kaydırırken çıkan çizgi çizgi bozulma giderildi. Kartların köşeleri artık `OpacityMask`/`VisualBrush` yerine doğrudan yuvarlak `Border` + `ImageBrush` ile çiziliyor; pencere piksele hizalı çiziliyor (`UseLayoutRounding`).
- **Açılış ekranı yenilendi:** Büyük, hareketli renk lekeleri yerine geniş, sade bir kart: marka, başlık, gerçek yükleme durumu ("636 oyun profili yüklendi"), sürüm ve alt kenarda ince ilerleme çizgisi; renkleri seçili temadan gelir. Bekleme 2,6 sn'den ~1 sn'ye indi; Windows 11'de köşeler sistemce yuvarlatılır.
- **Ayarlar bölümlere ayrıldı** (Genel, Görünüm, Mod Yönetimi, Mod Altyapıları, Oyun Tarama, Depolama, Gelişmiş, Hakkında). Yeni ayarlar: açılış ekranı ve açılış sesi aç/kapa, açılışta otomatik tarama, oyun kartı boyutu (Küçük/Orta/Büyük), görsel önbelleğini temizleme, veri klasörü ve hata günlüğünü açma, ayarları sıfırlama.
- Arama kutusuna ikon ve "Oyun ara…" yazısı; ana sayfa açıklaması artık sola hizalı; açma/kapama anahtarları marka turuncusu.
- **Kurulum sihirbazı eski sürümü kaldırır:** Yeni sürüm kurulmadan önce bilgisayardaki eski ModKit sessizce kaldırılır ve kaldırma bitene kadar beklenir; eski sürümden dosya kalmaz. Ayarlar ve oyun klasörlerindeki modlar korunur.

## v0.7.1 - 636 oyunluk otomatik test ve bulunan hataların düzeltmesi
- **Derleme düzeltildi:** Repoda kalmış eski v0.1-0.3 kaynak dosyaları (`src/ModKit/*.cs`: Program, Menu, ConsoleUi, GameDetector, LayoutAnalyzer, ModStore, Models, FileLinker) yeni `Core/` koduyla çakışıp derlemeyi bozuyordu; silindi.
- **Unreal modları doğru klasöre:** Profildeki `Content/Paks/~mods` yolu, oyun kökünde `Content` yoksa proje klasörünün altına çözülür (`FSD/Content/Paks/~mods`). Önceden 129 Unreal oyununda modlar oyunun bakmadığı bir yere kuruluyordu. Mevcut mod taraması da aynı yolu kullanır.
- **İlk mod doğru klasöre:** Oyunda mod klasörü (`Mods`, `BepInEx/plugins`...) henüz yoksa mod, iç klasörüyle oyun köküne kuruluyordu (481 oyun). Profildeki mod klasörü artık henüz oluşturulmamış olsa da hedef sayılır.
- **Aynı exe'yi kullanan oyunlar:** `hl2.exe`, `GH.exe`, `game.exe` gibi ortak exe'lerde (12 oyun) yanlış oyun seçiliyordu. Artık Steam'in `appmanifest` kaydı, o yoksa klasör adı karar verir ("II" gibi Roma rakamları dahil).
- **Altyapı indirmeleri:** RED4ext yeni dosya adını kaçırıp eski 1.29.1'i kuruyordu; redscript macOS paketini, Codeware/ArchiveXL/TweakXL hata ayıklama (`-pdb`) paketini seçiyordu; BLSE artık `.7z` yayınlıyor. Desenler düzeltildi. HedgeModManager `hedge-dev` reposuna taşınıp sadece `.exe` yayınladığı için elle indirmeye çevrildi.
- Cataclysm: Dark Days Ahead ve Diablo II: Resurrected profillerine Steam ID eklendi.
- **Test:** `tests/ModKit.Tests` her profil için sahte bir Steam oyun klasörü kurup tanıma, altyapı önerisi, mod kurulumu ve geri almayı (Purge/kaldırma sonrası klasör birebir ilk hali) test eder; `--net` ile tüm altyapı indirme kaynaklarını kontrol eder.

## v0.7.0 - tüm katalog profilli (633 oyun)
- Parti 3-7 (katalog sırası 201-633): 433 oyunun profili `profiles/games/` altına eklendi. Her katalog oyununun artık kendi dosyası var. Aile seviyesi (Unreal pak/BepInEx) kaynaklı, kalanı katalog iskeleti.

## v0.6.4 - parti 2: katalog sırası 101-200
- `profiles/games/` altına 100 oyun daha (14 Unreal pak + 19 BepInEx aile seviyesinde kaynaklı, 67 katalog iskeleti). `INDEX.md` iki partiyi gösterir.
- `tools/gen_batch.py` elle düzeltilmiş profilleri (kural/kaynak eklenmiş) ezmez.

## v0.6.3 - NieR:Automata düz dosya modları, BepInEx yedek indirme
- Kütüphane indirme: GitHub API cevap vermezse BepInEx 5.4.23.2 doğrudan adresten indirilir (yedek kaynak). `url` kaynaklarında `{arch}` desteği.
- BepInEx Mono tespiti genişletildi: `Assembly-CSharp.dll` bulunamasa da `UnityPlayer.dll`, `MonoBleedingEdge` veya `*_Data/Managed` varsa (ve `GameAssembly.dll` yoksa) Mono sayılır (Content Warning).
- Karışık BepInEx zip'leri: bir klasör BepInEx/winhttp.dll/doorstop_config.ini içeriyorsa (ör. "THE NEEDED VERSION BEPINEX" klasörü) onun içeriği oyun köküne, kalan dosyalar `BepInEx/plugins`'e kurulur.
- Kütüphane hatası artık gerçek sebebi gösterir (bağlantı hatası, motor dosyası bulunamadı vb.).
- `profiles/games/nier-automata.json`: `.dat`/`.dtt` dosyaları artık `data/pl` klasörüne planlanır (önceden düz arşivlerde hedef oyun kökü çıkıyordu).
- Kurulum sihirbazı sürümü 0.6.0 yerine 0.6.3 oldu (dosya adı ve bat mesajı düzeltildi).

## v0.6.2 - parti 1: ilk 100 oyunun profili
- `profiles/games/` altında 100 oyun dosyası (26 Unreal pak + 14 BepInEx aile seviyesinde kaynaklı, 60 katalog iskeleti). `INDEX.md` listeyi gösterir.

## v0.6.1 - oyun başına kaynaklı "modding" profili
- `valheim.json`, `stardew-valley.json`, `skyrim-se.json` artık ayrıntılı `modding` bloğu taşır (loader, kurulum, kaldırma, doğrulanmamışlar). Şema: `profiles/SCHEMA.md`, denetim: `tools/validate_profiles.py`.
- Düzeltme: SMAPI otomatik kurulum parametreleri doğrulanamadığı için kaldırıldı (elle kurulum). Valheim için düz BepInEx yerine BepInExPack Valheim.

## v0.6.0 - gerekli kütüphaneler (BepInEx, REFramework, SKSE, UE4SS...)
- **Oyuna göre kütüphane:** Bir oyun açılınca ModKit, o oyunu modlamak için gereken mod altyapısı eksikse "şu kütüphaneler indirilecek" penceresi gösterir. **Tamam** denince indirilir, oyun klasörüne kurulur, ilerleme çubuğu ve durum görünür. İsteğe bağlılar (ör. UE4SS) işaretsiz gelir; oyun ayarlarındaki **Kütüphaneleri Kontrol Et / Kur** düğmesiyle her zaman açılır.
- **Veri:** `profiles/frameworks/frameworks.json` (32 kütüphane: nereden iner, nereye kurulur, kurulu mu nasıl anlaşılır) ve `game-frameworks.json` (288 oyun eşlemesi). Katalogda eşlemesi olmayan oyunlarda motor otomatik tespit edilip isteğe bağlı öneri çıkar (RE Engine, Unity, Unreal).
- **Kendi kütüphanemiz:** Ayarlar > Kütüphane Deposu'na `kullanici/depo` yaz. ModKit önce o depoda `frameworks` etiketli release'teki `<id>.zip` dosyasını arar, yoksa resmi GitHub sürümüne düşer. Depodaki `frameworks/*.json` dosyaları listeyi uygulamayı güncellemeden yeniler.
- **Akıllı seçim:** BepInEx için Mono/IL2CPP ve x64/x86 oyun klasöründen otomatik seçilir; UE4SS `*-Shipping.exe` klasörüne kurulur.
- **Güvenlik/geri alma:** Zip-slip koruması, ezilen dosyalar `.modkit/fw-backup` altına yedeklenir, kurulan dosyalar `.modkit/frameworks.json` içinde tutulur (kaldırma için hazır).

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
