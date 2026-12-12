; Microtay's Publisher - Windows installer (Inno Setup 6.3 or later).
; Build:  iscc /DAppVersion=0.6.0 /DSourceDir=..\artifacts\MicrotayPublisher installer\MicrotayPublisher.iss
; SourceDir is the output of:
;   dotnet publish src/Microtay.App -c Release -r win-x64 --self-contained -o artifacts/MicrotayPublisher
; plus pubbridge.dll and its DLLs (see .github/workflows/ci.yml).
;
; Rules this script follows:
;  - Installs for the current user only: no administrator rights, nothing outside the user's profile.
;  - File types are the user's choice (Tasks page). .pub is never taken over from Microsoft Publisher:
;    the option only adds Microtay to the "Open with" list for .pub files.
;  - Uninstalling removes only what this installer wrote. The user's publications, settings and
;    AutoRecover copies are left alone.

#ifndef AppVersion
  #define AppVersion "0.6.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\MicrotayPublisher"
#endif
#define AppName "Microtay's Publisher"
#define AppNameHe "המוציא לאור של מיקרוטיי"
#define ExeName "MicrotayPublisher.exe"
#define ProgIdMtp "Microtay.Publication.1"
#define ProgIdPub "Microtay.PublisherFile.1"

[Setup]
AppId={{CE150165-EEF0-4AF7-9FD2-6BA9E1D42335}
AppName={#AppName}
AppVerName={#AppName} {#AppVersion}
AppVersion={#AppVersion}
AppPublisher=Microtay
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\Microtay Publisher
DefaultGroupName={#AppNameHe}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\artifacts\installer
OutputBaseFilename=MicrotayPublisher-{#AppVersion}-setup-x64
SetupIconFile=..\src\Microtay.App\Assets\microtay.ico
UninstallDisplayIcon={app}\{#ExeName}
UninstallDisplayName={#AppNameHe}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ChangesAssociations=yes
CloseApplications=yes
RestartApplications=no
ShowLanguageDialog=auto

[Languages]
; Hebrew first: the wizard is right-to-left. English is offered for systems without Hebrew.
Name: "hebrew"; MessagesFile: "compiler:Languages\Hebrew.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
hebrew.AssocMtp=פתיחת פרסומי Microtay (.mtp) בלחיצה כפולה
english.AssocMtp=Open Microtay publications (.mtp) with a double-click
hebrew.AssocPub=הוספת Microtay לרשימת "פתח באמצעות" של קובצי Publisher (.pub)
english.AssocPub=Add Microtay to "Open with" for Publisher files (.pub)
hebrew.FileTypes=סוגי קבצים:
english.FileTypes=File types:
hebrew.MtpType=פרסום Microtay
english.MtpType=Microtay publication
hebrew.PubType=פרסום Microsoft Publisher (ייבוא ל-Microtay)
english.PubType=Microsoft Publisher file (import into Microtay)
hebrew.LaunchApp=הפעלת המוציא לאור של מיקרוטיי
english.LaunchApp=Start Microtay's Publisher

[Tasks]
Name: "assocmtp"; Description: "{cm:AssocMtp}"; GroupDescription: "{cm:FileTypes}"
Name: "assocpub"; Description: "{cm:AssocPub}"; GroupDescription: "{cm:FileTypes}"; Flags: unchecked
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; The portable marker is never installed: an installed copy keeps its data in the user's profile.
Source: "{#SourceDir}\*"; Excludes: "portable.txt,Data\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
Type: files; Name: "{app}\portable.txt"

[Icons]
Name: "{autoprograms}\{#AppNameHe}"; Filename: "{app}\{#ExeName}"
Name: "{autodesktop}\{#AppNameHe}"; Filename: "{app}\{#ExeName}"; Tasks: desktopicon

[Registry]
; HKA is HKCU\Software\Classes for a per-user install (HKLM for an all-users install).
; .mtp: our own format.
Root: HKA; Subkey: "Software\Classes\.mtp"; ValueType: string; ValueName: ""; ValueData: "{#ProgIdMtp}"; Flags: uninsdeletevalue; Tasks: assocmtp
Root: HKA; Subkey: "Software\Classes\.mtp\OpenWithProgids"; ValueType: string; ValueName: "{#ProgIdMtp}"; ValueData: ""; Flags: uninsdeletevalue; Tasks: assocmtp
Root: HKA; Subkey: "Software\Classes\{#ProgIdMtp}"; ValueType: string; ValueName: ""; ValueData: "{cm:MtpType}"; Flags: uninsdeletekey; Tasks: assocmtp
Root: HKA; Subkey: "Software\Classes\{#ProgIdMtp}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#ExeName},0"; Tasks: assocmtp
Root: HKA; Subkey: "Software\Classes\{#ProgIdMtp}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#ExeName}"" ""%1"""; Tasks: assocmtp
; .pub: only an entry in "Open with". The default program for .pub is not changed
; (and on Windows 10/11 only the user can change it, in Settings or the "Open with" dialog).
Root: HKA; Subkey: "Software\Classes\.pub\OpenWithProgids"; ValueType: string; ValueName: "{#ProgIdPub}"; ValueData: ""; Flags: uninsdeletevalue; Tasks: assocpub
Root: HKA; Subkey: "Software\Classes\{#ProgIdPub}"; ValueType: string; ValueName: ""; ValueData: "{cm:PubType}"; Flags: uninsdeletekey; Tasks: assocpub
Root: HKA; Subkey: "Software\Classes\{#ProgIdPub}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#ExeName},0"; Tasks: assocpub
Root: HKA; Subkey: "Software\Classes\{#ProgIdPub}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#ExeName}"" ""%1"""; Tasks: assocpub
; "Open with" also lists programs registered under Applications.
Root: HKA; Subkey: "Software\Classes\Applications\{#ExeName}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#AppNameHe}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Applications\{#ExeName}\SupportedTypes"; ValueType: string; ValueName: ".mtp"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#ExeName}\SupportedTypes"; ValueType: string; ValueName: ".pub"; ValueData: ""
Root: HKA; Subkey: "Software\Classes\Applications\{#ExeName}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#ExeName}"" ""%1"""

[Run]
Filename: "{app}\{#ExeName}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent
