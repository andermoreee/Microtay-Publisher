; Microtay's Publisher - Windows installer built with NSIS (runs on Linux or Windows).
; Same rules as MicrotayPublisher.iss (Inno Setup, used by Windows CI):
;  - per-user install, no administrator rights;
;  - Hebrew wizard (English also offered);
;  - .mtp opens with Microtay (ticked by default); .pub is only added to "Open with" (not ticked),
;    never made the default program;
;  - uninstalling removes only what this installer wrote: publications, settings and AutoRecover copies stay.
; Build: makensis -DAPPVERSION=0.6.0 -DSOURCEDIR=<published app folder> -DOUTFILE=<setup.exe> installer/MicrotayPublisher.nsi

Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"

!ifndef APPVERSION
  !define APPVERSION "0.6.0"
!endif
!ifndef SOURCEDIR
  !define SOURCEDIR "..\artifacts\MicrotayPublisher"
!endif
!ifndef OUTFILE
  !define OUTFILE "..\artifacts\installer\MicrotayPublisher-${APPVERSION}-setup-x64.exe"
!endif
!define APPNAME "Microtay's Publisher"
!define APPNAMEHE "המוציא לאור של מיקרוטיי"
!define EXE "MicrotayPublisher.exe"
!define PROGID_MTP "Microtay.Publication.1"
!define PROGID_PUB "Microtay.PublisherFile.1"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\MicrotayPublisher"

Name "${APPNAMEHE}"
OutFile "${OUTFILE}"
InstallDir "$LOCALAPPDATA\Programs\Microtay Publisher"
InstallDirRegKey HKCU "Software\Microtay\Publisher" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma
ManifestDPIAware true
VIProductVersion "${APPVERSION}.0"
VIAddVersionKey /LANG=0 "ProductName" "${APPNAME}"
VIAddVersionKey /LANG=0 "FileVersion" "${APPVERSION}"
VIAddVersionKey /LANG=0 "ProductVersion" "${APPVERSION}"
VIAddVersionKey /LANG=0 "FileDescription" "${APPNAME} installer"
VIAddVersionKey /LANG=0 "LegalCopyright" "Microtay"

!define MUI_ICON "..\src\Microtay.App\Assets\microtay.ico"
!define MUI_UNICON "..\src\Microtay.App\Assets\microtay.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_COMPONENTSPAGE_NODESC

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "Hebrew"
!insertmacro MUI_LANGUAGE "English"

LangString SecApp ${LANG_HEBREW} "התוכנה (חובה)"
LangString SecApp ${LANG_ENGLISH} "The program (required)"
LangString SecMtp ${LANG_HEBREW} "פתיחת פרסומי Microtay (.mtp) בלחיצה כפולה"
LangString SecMtp ${LANG_ENGLISH} "Open Microtay publications (.mtp) with a double-click"
LangString SecPub ${LANG_HEBREW} "הוספה לרשימת 'פתח באמצעות' של קובצי Publisher (.pub)"
LangString SecPub ${LANG_ENGLISH} "Add to 'Open with' for Publisher files (.pub)"
LangString SecDesk ${LANG_HEBREW} "סמל בשולחן העבודה"
LangString SecDesk ${LANG_ENGLISH} "Desktop shortcut"
LangString MtpType ${LANG_HEBREW} "פרסום Microtay"
LangString MtpType ${LANG_ENGLISH} "Microtay publication"
LangString PubType ${LANG_HEBREW} "פרסום Microsoft Publisher (ייבוא ל-Microtay)"
LangString PubType ${LANG_ENGLISH} "Microsoft Publisher file (import into Microtay)"

Section "!$(SecApp)" SecAppId
  SectionIn RO
  SetOutPath "$INSTDIR"
  ; The portable marker is never installed: an installed copy keeps its data in the user's profile.
  File /r /x portable.txt /x *.pdb "${SOURCEDIR}\*.*"
  Delete "$INSTDIR\portable.txt"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${APPNAMEHE}.lnk" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "Software\Microtay\Publisher" "InstallDir" "$INSTDIR"
  ; "Open with" lists programs registered under Applications.
  WriteRegStr HKCU "Software\Classes\Applications\${EXE}" "FriendlyAppName" "${APPNAMEHE}"
  WriteRegStr HKCU "Software\Classes\Applications\${EXE}\SupportedTypes" ".mtp" ""
  WriteRegStr HKCU "Software\Classes\Applications\${EXE}\SupportedTypes" ".pub" ""
  WriteRegStr HKCU "Software\Classes\Applications\${EXE}\shell\open\command" "" '"$INSTDIR\${EXE}" "%1"'
  ; Apps & features entry.
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "${APPNAMEHE}"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayVersion" "${APPVERSION}"
  WriteRegStr HKCU "${UNINSTKEY}" "Publisher" "Microtay"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  WriteRegDWORD HKCU "${UNINSTKEY}" "EstimatedSize" $0
SectionEnd

Section "$(SecMtp)" SecMtpId
  WriteRegStr HKCU "Software\Classes\.mtp" "" "${PROGID_MTP}"
  WriteRegStr HKCU "Software\Classes\.mtp\OpenWithProgids" "${PROGID_MTP}" ""
  WriteRegStr HKCU "Software\Classes\${PROGID_MTP}" "" "$(MtpType)"
  WriteRegStr HKCU "Software\Classes\${PROGID_MTP}\DefaultIcon" "" "$INSTDIR\${EXE},0"
  WriteRegStr HKCU "Software\Classes\${PROGID_MTP}\shell\open\command" "" '"$INSTDIR\${EXE}" "%1"'
  WriteRegStr HKCU "Software\Microtay\Publisher" "AssocMtp" "1"
SectionEnd

; Not ticked: .pub stays with Microsoft Publisher; this only adds an "Open with" entry.
Section /o "$(SecPub)" SecPubId
  WriteRegStr HKCU "Software\Classes\.pub\OpenWithProgids" "${PROGID_PUB}" ""
  WriteRegStr HKCU "Software\Classes\${PROGID_PUB}" "" "$(PubType)"
  WriteRegStr HKCU "Software\Classes\${PROGID_PUB}\DefaultIcon" "" "$INSTDIR\${EXE},0"
  WriteRegStr HKCU "Software\Classes\${PROGID_PUB}\shell\open\command" "" '"$INSTDIR\${EXE}" "%1"'
SectionEnd

Section /o "$(SecDesk)" SecDeskId
  CreateShortcut "$DESKTOP\${APPNAMEHE}.lnk" "$INSTDIR\${EXE}"
SectionEnd

Section "-refresh"
  ; Tell Explorer that file associations changed (SHCNE_ASSOCCHANGED).
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

Section "Uninstall"
  ; Only the program folder's own files; nothing the user made.
  RMDir /r "$INSTDIR"
  Delete "$SMPROGRAMS\${APPNAMEHE}.lnk"
  Delete "$DESKTOP\${APPNAMEHE}.lnk"
  ReadRegStr $0 HKCU "Software\Microtay\Publisher" "AssocMtp"
  StrCmp $0 "1" 0 +2
    DeleteRegValue HKCU "Software\Classes\.mtp" ""
  DeleteRegValue HKCU "Software\Classes\.mtp\OpenWithProgids" "${PROGID_MTP}"
  DeleteRegKey HKCU "Software\Classes\${PROGID_MTP}"
  DeleteRegValue HKCU "Software\Classes\.pub\OpenWithProgids" "${PROGID_PUB}"
  DeleteRegKey HKCU "Software\Classes\${PROGID_PUB}"
  DeleteRegKey HKCU "Software\Classes\Applications\${EXE}"
  DeleteRegKey HKCU "Software\Microtay\Publisher"
  DeleteRegKey /ifempty HKCU "Software\Microtay"
  DeleteRegKey HKCU "${UNINSTKEY}"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd
