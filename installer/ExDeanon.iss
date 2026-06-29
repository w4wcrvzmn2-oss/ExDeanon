; Установка (Windows): сначала publish.
; Из корня репозитория:  powershell -ExecutionPolicy Bypass -File installer\publish-windows.ps1 -SelfContained
; Затем откройте этот файл в Inno Setup Compiler (или iscc.exe) на Windows.

#define MyAppName "ExDeanon"
#define MyAppPublisher "Local"
#define MyAppExeName "ExDeanon.exe"
#define MyAppVersion "1.0.0"

; Путь к выходу `dotnet publish` (папка, не файл .exe отдельно).
#define PublishDir "..\publish\win-x64"

[Setup]
AppId={{F4C8AE12-7038-4025-9BD1-E8DEC0DEB001}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\{#MyAppName}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
Compression=lzma
SolidCompression=yes
OutputDir=output
OutputBaseFilename=ExDeanon-{#MyAppVersion}-Setup-x64
SetupIconFile=..\ExDeanon\Assets\app-logo.ico
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{userdesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
