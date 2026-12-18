@echo off
rem Once uygulamayi derler, sonra Inno Setup ile ModKit-Setup-x.y.z.exe sihirbazini uretir.
call publish.bat nopause
if errorlevel 1 exit /b 1

set "ISCC="
if exist "%LocalAppData%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LocalAppData%\Programs\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not defined ISCC if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"

if not defined ISCC goto noinno

echo.
echo Kurulum sihirbazi olusturuluyor...
"%ISCC%" installer\ModKit.iss
if errorlevel 1 goto fail

echo.
echo Hazir: dist\ModKit-Setup-0.8.0.exe
pause
exit /b 0

:noinno
echo.
echo Inno Setup 6 bulunamadi. https://jrsoftware.org/isdl.php adresinden kur, sonra bu dosyayi tekrar calistir.
pause
exit /b 1

:fail
echo.
echo Kurulum paketi olusturulamadi.
pause
exit /b 1
