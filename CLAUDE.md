# ModKit — Claude için notlar

.NET 8 WPF oyun mod yöneticisi (Windows). Kullanıcıyla Türkçe, gündelik dille konuş; tasarımda sade/profesyonel tercih edilir.

## Kurallar
- Commit, push ve kurulum için kullanıcıdan açık onay al ("pushla" demeden push yok).
- Kullanıcının açık ModKit'ini kapatma; kapatmasını iste.
- Kullanıcı ayarlarına (`%APPDATA%\ModKit`) dokunan testlerde önce yedekle, sonra geri yükle.

## Yapı
- `src/ModKit/` uygulama; `Core/` iş mantığı (ModStore: staging → deploy/purge, `.modkit/state.json`).
- Uzun dosya işlemleri UI thread'inde çalışmaz: `MainWindow.RunModOp` ile arka plana al.
- `src/ModKit/profiles/` oyun profilleri (~640 json). Yeni oyun = `profiles/games/<oyun>.json`, şema `profiles/SCHEMA.md`.
- `tests/ModKit.Tests/` konsol test uygulaması (636 oyun + çekirdek testler).

## Derleme / test (yalnızca Windows)
- Test: `dotnet run --project tests\ModKit.Tests -c Release` → rapor `tests/out/report.md` (`- OK` / `- HATA` satırları).
- Sürüm 4 yerde: `src/ModKit/ModKit.csproj`, `installer/ModKit.iss`, `build-installer.bat`, `README.md`; ayrıca `CHANGELOG.md` girdisi.
- Kurulum paketi: `build-installer.bat` (publish + Inno Setup 6) → `dist/ModKit-Setup-x.y.z.exe`. ISCC antivirüs yüzünden ilk denemelerde 2/110 hatası verebilir, tekrar dene.
- Kurduktan sonra `%LOCALAPPDATA%\Programs\ModKit\profiles` içinde ~640 json olduğunu kontrol et.

## Bulut / telefon oturumu (Linux)
- Proje `net8.0-windows` + WPF: uygulama ve testler Linux'ta çalışmaz. Sadece derleme kontrolü: `dotnet build src/ModKit/ModKit.csproj -p:EnableWindowsTargeting=true`.
- Değişiklikleri ayrı bir dalda yap ve pushla; main'e kullanıcı Windows'ta test ettikten sonra alınır. Kullanıcıya neyin test edilemediğini söyle.
