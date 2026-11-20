@echo off
chcp 65001 >nul
echo ModKit derleniyor, ilk seferde internet gerekir ve 1-2 dakika surebilir...
dotnet publish src\ModKit -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
echo.
echo Hazir: publish\modkit.exe  (cift tikla, menu acilir)
pause
