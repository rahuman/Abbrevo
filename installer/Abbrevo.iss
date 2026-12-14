; Abbrevo installer (Inno Setup 6). Built by CI: iscc /DAppVersion=1.2.3 /DSourceExe=path\to\Abbrevo.exe installer\Abbrevo.iss
;
; - Asks: install for me only (no admin, %LOCALAPPDATA%\Programs) or for everyone (Program Files, admin).
; - Shortcuts and "start with Windows" follow that choice (per user or all users).
; - Running a newer setup upgrades in place: same folder, same choices, Abbrevo is closed first and restarted after.
; - Snippets and settings live in each user's %APPDATA%\Abbrevo and are never touched by setup or uninstall.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\out\standalone\Abbrevo.exe"
#endif

[Setup]
; Never change AppId: it is how upgrades find the existing install.
AppId={{6E607A83-9091-4599-B8EA-6C02EA28BC83}
AppName=Abbrevo
AppVersion={#AppVersion}
AppVerName=Abbrevo {#AppVersion}
AppPublisher=Abbrevo contributors
AppPublisherURL=https://github.com/rahuman/Abbrevo
AppSupportURL=https://github.com/rahuman/Abbrevo/issues
DefaultDirName={autopf}\Abbrevo
DefaultGroupName=Abbrevo
DisableProgramGroupPage=yes
DisableDirPage=no
UsePreviousAppDir=yes
UsePreviousTasks=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
LicenseFile=..\LICENSE.md
SetupIconFile=..\assets\abbrevo.ico
UninstallDisplayIcon={app}\Abbrevo.exe
UninstallDisplayName=Abbrevo
OutputDir=..\dist
OutputBaseFilename=Abbrevo-{#AppVersion}-setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Close a running Abbrevo (every session, for all-users installs) before replacing it; restart it afterwards.
CloseApplications=force
CloseApplicationsFilter=Abbrevo.exe
RestartApplications=yes
VersionInfoVersion={#AppVersion}

[Tasks]
Name: "desktopicon"; Description: "Desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked
Name: "startup"; Description: "Start Abbrevo when Windows starts"; GroupDescription: "Startup:"

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\COMMERCIAL.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
; {autoprograms} / {autodesktop} = this user's or everyone's, matching the install choice.
Name: "{autoprograms}\Abbrevo"; Filename: "{app}\Abbrevo.exe"
Name: "{autodesktop}\Abbrevo"; Filename: "{app}\Abbrevo.exe"; Tasks: desktopicon

[Registry]
; HKA = HKCU for "just me", HKLM for "everyone".
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Abbrevo"; \
  ValueData: """{app}\Abbrevo.exe"""; Tasks: startup; Flags: uninsdeletevalue
; Turning the task off on upgrade removes the value.
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "Abbrevo"; ValueType: none; \
  Tasks: not startup; Flags: deletevalue

[Run]
Filename: "{app}\Abbrevo.exe"; Description: "Start Abbrevo now"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM Abbrevo.exe /F"; Flags: runhidden; RunOnceId: "StopAbbrevo"

[Messages]
PrivilegesRequiredOverrideTitle=Install for whom?
PrivilegesRequiredOverrideInstruction=Who should be able to use Abbrevo?
PrivilegesRequiredOverrideText1=Everyone who signs in to this PC (needs administrator rights), or just you. Each person always keeps their own snippets and settings.
PrivilegesRequiredOverrideText2=Just you (no administrator rights needed), or everyone who signs in to this PC. Each person always keeps their own snippets and settings.
PrivilegesRequiredOverrideAllUsers=&Everyone on this PC (Program Files)
PrivilegesRequiredOverrideAllUsersRecommended=&Everyone on this PC (Program Files, recommended)
PrivilegesRequiredOverrideCurrentUser=Just &me (no administrator rights)
PrivilegesRequiredOverrideCurrentUserRecommended=Just &me (no administrator rights, recommended)
