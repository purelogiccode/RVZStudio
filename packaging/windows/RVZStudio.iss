; RVZStudio Inno Setup script.
; The release workflow passes the version, source directory, output directory,
; architecture and output file name with /D defines.

#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\publish\win-x64"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\RVZStudio\bin\Release"
#endif
#ifndef MyArch
  #define MyArch "x64compatible"
#endif
#ifndef OutputBaseFilename
  #define OutputBaseFilename "RVZStudio_Setup"
#endif

[Setup]
AppId={{9A5F2B7C-4E3D-4A1B-9C2D-7E8F6A5B4C3D}
AppName=RVZStudio
AppVersion={#MyAppVersion}
AppVerName=RVZStudio {#MyAppVersion}
AppPublisher=PureLogicCode.com
AppPublisherURL=https://github.com/purelogiccode/RVZStudio
AppSupportURL=https://github.com/purelogiccode/RVZStudio/issues
AppUpdatesURL=https://github.com/purelogiccode/RVZStudio/releases
DefaultDirName={autopf}\RVZStudio
DefaultGroupName=RVZStudio
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename={#OutputBaseFilename}
SetupIconFile=..\..\RVZStudio\icon\icon.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed={#MyArch}
UninstallDisplayIcon={app}\RVZStudio.exe
VersionInfoVersion={#MyAppVersion}
VersionInfoCompany=PureLogicCode.com
VersionInfoDescription=RVZStudio Setup
VersionInfoProductName=RVZStudio
VersionInfoProductVersion={#MyAppVersion}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional icons:"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\RVZStudio"; Filename: "{app}\RVZStudio.exe"
Name: "{group}\Uninstall RVZStudio"; Filename: "{uninstallexe}"
Name: "{autodesktop}\RVZStudio"; Filename: "{app}\RVZStudio.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\RVZStudio.exe"; Description: "Launch RVZStudio"; Flags: nowait postinstall skipifsilent
