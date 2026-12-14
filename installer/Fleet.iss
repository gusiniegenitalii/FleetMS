#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\stage"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

[Setup]
AppId={{B6D4B0A5-3C8E-4F59-9C55-6F2F7C1A9E01}
AppName=Fleet
AppVersion={#AppVersion}
AppPublisher=FleetMS
DefaultDirName={autopf}\Fleet
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename=Fleet-{#AppVersion}-setup
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
UninstallDisplayIcon={app}\Fleet.exe

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
russian.TaskDatabase=Установить PostgreSQL и создать базу на этом компьютере
russian.TaskNetwork=Разрешить другим компьютерам локальной сети подключаться к этой базе
russian.GroupDatabase=База данных:
russian.StatusDatabase=Установка PostgreSQL (откроется окно с ходом установки)...
english.TaskDatabase=Install PostgreSQL and create the database on this computer
english.TaskNetwork=Let other computers of the local network connect to this database
english.GroupDatabase=Database:
english.StatusDatabase=Installing PostgreSQL (a window shows the progress)...

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "database"; Description: "{cm:TaskDatabase}"; GroupDescription: "{cm:GroupDatabase}"
Name: "network"; Description: "{cm:TaskNetwork}"; GroupDescription: "{cm:GroupDatabase}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "settings.default.json"; DestDir: "{userappdata}\Fleet"; DestName: "settings.json"; Flags: onlyifdoesntexist uninsneveruninstall

[Icons]
Name: "{autoprograms}\Fleet"; Filename: "{app}\Fleet.exe"
Name: "{autodesktop}\Fleet"; Filename: "{app}\Fleet.exe"; Tasks: desktopicon

[Run]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\install-postgres.ps1"" -Pause"; StatusMsg: "{cm:StatusDatabase}"; Verb: "runas"; Tasks: database and not network; Flags: shellexec waituntilterminated
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\install-postgres.ps1"" -AllowNetwork -Pause"; StatusMsg: "{cm:StatusDatabase}"; Verb: "runas"; Tasks: database and network; Flags: shellexec waituntilterminated
Filename: "{app}\Fleet.exe"; Description: "{cm:LaunchProgram,Fleet}"; Flags: nowait postinstall skipifsilent
