#ifndef Version
  #define Version "1.1.0-beta.1"
#endif
[Setup]
AppId={{8AAD1415-A229-4140-82F6-CE1B367512C0}
AppName=Mirror Deck
AppVersion=1.1.0.0
AppVerName=Mirror Deck {#Version}
AppPublisher=Krypt Technologies
AppPublisherURL=https://github.com/egkrypt
AppSupportURL=https://github.com/egkrypt/Mirror-Deck/issues
AppUpdatesURL=https://github.com/egkrypt/Mirror-Deck/releases
VersionInfoCompany=Krypt Technologies
VersionInfoDescription=Mirror Deck setup
VersionInfoVersion=1.1.0.0
VersionInfoProductName=Mirror Deck
VersionInfoProductVersion=1.1.0.0
VersionInfoProductTextVersion={#Version}
VersionInfoCopyright=Copyright (C) 2026 Krypt Technologies and contributors
DefaultDirName={localappdata}\Programs\Mirror Deck
DefaultGroupName=Mirror Deck
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
MinVersion=10.0.19041
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
OutputBaseFilename=MirrorDeck-{#Version}-Setup
OutputDir={#Output}
UninstallDisplayIcon={app}\MirrorDeck.App.exe
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
AppMutex=Local\MirrorDeck.KryptTechnologies.Running
SetupLogging=no
RestartApplications=no
CloseApplications=yes
DisableWelcomePage=no
[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
[Files]
Source: "{#Stage}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{userprograms}\Mirror Deck"; Filename: "{app}\MirrorDeck.App.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Mirror Deck"; Filename: "{app}\MirrorDeck.App.exe"; WorkingDir: "{app}"; Tasks: desktopicon
[Run]
Filename: "{app}\MirrorDeck.App.exe"; Description: "Open Mirror Deck"; Flags: postinstall nowait skipifsilent unchecked

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Entry: String;
begin
  if (CurUninstallStep = usUninstall) and
     RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'MirrorDeck', Entry) and
     (CompareText(Entry, '"' + ExpandConstant('{app}\MirrorDeck.App.exe') + '" --minimized') = 0) then
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'MirrorDeck');
end;
