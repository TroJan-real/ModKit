; ModKit kurulum sihirbazi (Inno Setup 6.3 veya uzeri)
; Derleme: build-installer.bat calistir, ya da bu dosyayi Inno Setup'ta ac ve Compile'a bas.
; Not: once publish.bat ile ..\publish klasoru olusturulmus olmali.

#define MyAppName "ModKit"
#define MyAppVersion "0.5.4"
#define MyAppExe "modkit.exe"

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

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent
