; ModKit kurulum sihirbazi (Inno Setup 6.3 veya uzeri)
; Derleme: build-installer.bat calistir, ya da bu dosyayi Inno Setup'ta ac ve Compile'a bas.
; Not: once publish.bat ile ..\publish klasoru olusturulmus olmali.

#define MyAppName "ModKit"
#define MyAppVersion "0.8.0"
#define MyAppExe "modkit.exe"

; Oyun profilleri olmadan paket cikmasin (uygulama hicbir oyunu tanimaz, hepsi "Bilinmeyen" gorunur)
#if !FileExists(AddBackslash(SourcePath) + "..\publish\profiles\catalog-games.json") || !FileExists(AddBackslash(SourcePath) + "..\publish\profiles\games\rimworld.json")
  #error publish\profiles eksik: once publish.bat calistir. Kurulum paketi profilsiz olusturulmadi.
#endif

[Setup]
AppId={{6997FE7A-9316-42C8-93CB-F861A4781938}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=ModKit
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
; Kullanici bazli kurulum: yonetici izni istemez, profiles klasoru yazilabilir kalir.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=ModKit-Setup-{#MyAppVersion}
SetupIconFile=..\src\ModKit\Assets\modkit.ico
UninstallDisplayIcon={app}\{#MyAppExe}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Registry]
; Sitedeki "ModKit ile kur" dugmesi: modkit://install?mod=..&file=.. (HKCU: yonetici izni gerekmez)
Root: HKA; Subkey: "Software\Classes\modkit"; ValueType: string; ValueName: ""; ValueData: "URL:ModKit"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\modkit"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\modkit\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExe},0"
Root: HKA; Subkey: "Software\Classes\modkit\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExe}"" ""%1"""

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[Code]
// Yeni surum kurulmadan once bilgisayardaki eski ModKit sessizce kaldirilir, boylece eski surumden dosya kalmaz.
// Kullanici verisi (%APPDATA%\ModKit, oyun klasorlerindeki .modkit) kaldiricinin kapsami disindadir, korunur.
const
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{6997FE7A-9316-42C8-93CB-F861A4781938}_is1';

function OldUninstaller(): String;
var
  S: String;
begin
  S := '';
  if not RegQueryStringValue(HKCU, UninstallKey, 'UninstallString', S) then
    RegQueryStringValue(HKLM, UninstallKey, 'UninstallString', S);
  Result := RemoveQuotes(S);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Uninstaller: String;
  Code, Waited: Integer;
begin
  Result := '';
  Uninstaller := OldUninstaller();
  if (Uninstaller = '') or not FileExists(Uninstaller) then Exit;

  if not Exec(Uninstaller, '/VERYSILENT /NORESTART /SUPPRESSMSGBOXES', '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
  begin
    Result := 'Eski ModKit sürümü kaldırılamadı. Denetim Masası > Programlar''dan kaldırıp kurulumu tekrar çalıştır.';
    Exit;
  end;

  // Kaldirici isi gecici bir kopyasina devredip hemen doner; o kopya bitmeden kurmaya baslarsak
  // yeni dosyalari silebilir. Kaydi ve kendi exe'si gidene kadar bekle (en fazla 60 sn).
  Waited := 0;
  while (RegKeyExists(HKCU, UninstallKey) or RegKeyExists(HKLM, UninstallKey) or FileExists(Uninstaller)) and (Waited < 60000) do
  begin
    Sleep(250);
    Waited := Waited + 250;
  end;
  if FileExists(Uninstaller) then
    Result := 'Eski ModKit sürümünün kaldırılması bitmedi. Biraz bekleyip kurulumu tekrar çalıştır.';
end;
