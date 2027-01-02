Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"
!ifndef VERSION
  !define VERSION "0.0.0"
!endif
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\L2Hub"
Name "L2 Hub"
OutFile "L2Hub-Setup.exe"
RequestExecutionLevel admin
InstallDir "$PROGRAMFILES64\L2 Hub"
InstallDirRegKey HKLM "${KEY}" "InstallLocation"
SetCompressor /SOLID lzma
VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1036 "ProductName" "L2 Hub"
VIAddVersionKey /LANG=1036 "FileDescription" "Installation de L2 Hub"
VIAddVersionKey /LANG=1036 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1036 "LegalCopyright" ""
!define MUI_ABORTWARNING
!define MUI_ICON "..\assets\icon.ico"
!define MUI_UNICON "..\assets\icon.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "..\assets\installateur.bmp"
!define MUI_WELCOMEPAGE_TITLE "Bienvenue dans L2 Hub"
!define MUI_WELCOMEPAGE_TEXT "Toutes tes box Lineage 2 dans une seule fenêtre.$\r$\n$\r$\nFerme L2 Hub s'il est ouvert, puis clique sur Suivant."
!define MUI_FINISHPAGE_TITLE "L2 Hub est installé"
!insertmacro MUI_PAGE_WELCOME
!define MUI_FINISHPAGE_RUN "$INSTDIR\L2Hub.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Lancer L2 Hub"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "French"

Section
  SetOutPath "$INSTDIR"
  ; attend que L2 Hub soit ferme (mise a jour) avant de remplacer le programme
  StrCpy $1 0
  wait:
  IfFileExists "$INSTDIR\L2Hub.exe" 0 free
  ClearErrors
  Delete "$INSTDIR\L2Hub.exe"
  IfErrors 0 free
  IntOp $1 $1 + 1
  IntCmp $1 40 locked 0 locked
  Sleep 500
  Goto wait
  locked:
  MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "L2 Hub est encore ouvert. Ferme-le puis clique sur Réessayer." /SD IDCANCEL IDRETRY retry
  Abort
  retry:
  StrCpy $1 0
  Goto wait
  free:
  File "L2Hub.exe"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  SetShellVarContext all
  CreateShortCut "$SMPROGRAMS\L2 Hub.lnk" "$INSTDIR\L2Hub.exe"
  ; pas de raccourci bureau recree a chaque mise a jour si le joueur l'a supprime
  ReadRegStr $2 HKLM "${KEY}" "DisplayVersion"
  StrCmp $2 "" 0 +2
  CreateShortCut "$DESKTOP\L2 Hub.lnk" "$INSTDIR\L2Hub.exe"
  WriteRegStr HKLM "${KEY}" "DisplayName" "L2 Hub"
  WriteRegStr HKLM "${KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "${KEY}" "DisplayIcon" "$INSTDIR\L2Hub.exe"
  WriteRegStr HKLM "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKLM "${KEY}" "NoModify" 1
  WriteRegDWORD HKLM "${KEY}" "NoRepair" 1
  ${GetParameters} $3
  ${GetOptions} $3 "/RELAUNCH=" $4
  StrCmp $4 "1" 0 +2
  Exec '"$INSTDIR\L2Hub.exe"'
SectionEnd

Section "Uninstall"
  SetShellVarContext all
  Delete "$INSTDIR\L2Hub.exe"
  Delete "$INSTDIR\update\L2Hub-Setup.exe"
  RMDir "$INSTDIR\update"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\L2 Hub.lnk"
  Delete "$DESKTOP\L2 Hub.lnk"
  DeleteRegKey HKLM "${KEY}"
  MessageBox MB_YESNO "Supprimer aussi tes réglages (chemin du jeu, noms des box, comptes enregistrés) ?" /SD IDNO IDNO keep
  SetShellVarContext current
  Delete "$APPDATA\L2Hub\config.ini"
  Delete "$APPDATA\L2Hub\comptes.dat"
  RMDir /r "$APPDATA\L2Hub\ecrans"
  RMDir /r "$APPDATA\L2Hub\persos"
  RMDir "$APPDATA\L2Hub"
  keep:
SectionEnd
