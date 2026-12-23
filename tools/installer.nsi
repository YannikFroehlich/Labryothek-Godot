; Per-user Windows installer, no admin rights. Built by .github/workflows/ci.yml:
; makensis -DVERSION=... -DGAME=... -DICON=... -DOUT_FILE=...
; YFAppCenter runs it with --silent; NSIS itself only knows /S.
Unicode true
!include MUI2.nsh
!include FileFunc.nsh

!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Labryothek"
; Fixed folder: only the game lies in it. Settings and best times are in %APPDATA%\Godot and stay, own mazes are in Documents.
!define APP_DIR "$LOCALAPPDATA\Programs\Labryothek"

Name "Labryothek"
OutFile "${OUT_FILE}"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "Labryothek ${VERSION}"

!define MUI_ICON "${ICON}"
!define MUI_UNICON "${ICON}"
!define MUI_FINISHPAGE_RUN "$INSTDIR\Labryothek.exe"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English" ; first: used for every other language
!insertmacro MUI_LANGUAGE "German"

LangString RUNNING ${LANG_ENGLISH} "Labryothek is still running. Please close the game first."
LangString RUNNING ${LANG_GERMAN} "Labryothek läuft noch. Bitte beende das Spiel zuerst."

; A running game locks its file, and nobody wants to lose a maze to an update: ask, and give up when silent
!macro NotRunning
  ${If} ${FileExists} "$INSTDIR\Labryothek.exe"
    try:
    ClearErrors
    FileOpen $0 "$INSTDIR\Labryothek.exe" a
    ${If} ${Errors}
      MessageBox MB_ICONEXCLAMATION|MB_RETRYCANCEL "$(RUNNING)" /SD IDCANCEL IDRETRY try
      SetErrorLevel 2
      Quit
    ${EndIf}
    FileClose $0
  ${EndIf}
!macroend

Function .onInit
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "--silent" $1
  ${IfNot} ${Errors}
    SetSilent silent
  ${EndIf}
  StrCpy $INSTDIR "${APP_DIR}"
FunctionEnd

Section
  !insertmacro NotRunning
  SetOutPath "$INSTDIR"
  File "/oname=Labryothek.exe" "${GAME}"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Labryothek.lnk" "$INSTDIR\Labryothek.exe"

  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "Labryothek"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\Labryothek.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "Yannik Fröhlich"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "EstimatedSize" $0
SectionEnd

Function un.onInit
  StrCpy $INSTDIR "${APP_DIR}"
FunctionEnd

Section Uninstall
  !insertmacro NotRunning
  Delete "$SMPROGRAMS\Labryothek.lnk"
  Delete "$INSTDIR\Labryothek.exe"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
SectionEnd
