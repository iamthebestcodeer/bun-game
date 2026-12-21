[Setup]
AppId={{25CD06C5-2D84-4AED-A848-79F4138A9B46}
AppName=Run Bun Bun Run
AppVersion={#GameVersion}
VersionInfoVersion={#GameVersion}.0
AppPublisher=iamthebestcodeer
AppPublisherURL=https://github.com/iamthebestcodeer/bun-game
DefaultDirName={localappdata}\Programs\BunRun
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
OutputDir=..
OutputBaseFilename=BunRun-win-x64-Setup
SetupIconFile=bunrun.ico
UninstallDisplayIcon={app}\bunrun.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\dist\BunRun\BunRun.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\BunRun\raylib.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\BunRun\assets\*"; DestDir: "{app}\assets"; Flags: ignoreversion recursesubdirs
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "bunrun.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Run Bun Bun Run"; Filename: "{app}\BunRun.exe"; IconFilename: "{app}\bunrun.ico"
Name: "{userdesktop}\Run Bun Bun Run"; Filename: "{app}\BunRun.exe"; IconFilename: "{app}\bunrun.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\BunRun.exe"; Description: "Play Run Bun Bun Run"; Flags: nowait postinstall skipifsilent
