@echo off
rem ModKit derleme: .NET kurulu OLMAYAN bilgisayarlarda da calisan tek dosyalik surum uretir.
echo ModKit derleniyor (.NET 8 SDK gerekli, cikti .NET gerektirmez)...
dotnet publish src\ModKit\ModKit.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true ^
  -o publish
if errorlevel 1 (
    echo.
    echo Derleme basarisiz oldu. .NET 8 SDK kurulu oldugundan emin ol.
    if /i not "%~1"=="nopause" pause
    exit /b 1
)
echo.
echo Tamamlandi! Calistirabilirsin: publish\modkit.exe
echo Kurulum sihirbazi icin build-installer.bat calistir.
if /i not "%~1"=="nopause" pause
