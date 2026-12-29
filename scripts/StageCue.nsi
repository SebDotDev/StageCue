Unicode True
!include "LogicLib.nsh"
!include "x64.nsh"
!include "FileFunc.nsh"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\StageCue"
Name "StageCue"
OutFile "${WORK}\StageCue-Setup-x64.exe"
Icon "..\StageCue\StageCue.ico"
UninstallIcon "..\StageCue\StageCue.ico"
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\StageCue"
ShowInstDetails nevershow
AutoCloseWindow true
SetCompressor /FINAL zlib
VIProductVersion "${APPVER}.0"
VIAddVersionKey "ProductName" "StageCue"
VIAddVersionKey "FileDescription" "StageCue for Windows x64"
VIAddVersionKey "FileVersion" "${APPVER}"
VIAddVersionKey "LegalCopyright" "StageCue contributors"
Page instfiles
UninstPage uninstConfirm
UninstPage instfiles

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "StageCue needs 64-bit Windows." /SD IDOK
    Abort
  ${EndIf}
  SetRegView 64
  SetShellVarContext current
  ReadRegStr $0 HKCU "${KEY}" "InstallLocation"
  ${If} $0 != ""
    StrCpy $INSTDIR "$0"
  ${ElseIf} ${FileExists} "$INSTDIR\*.*"
    MessageBox MB_ICONSTOP "The StageCue folder already contains files. Move it aside before installing." /SD IDOK
    Abort
  ${EndIf}
  ${GetRoot} "$INSTDIR" $1
  ${DriveSpace} "$1" "/D=F /S=K" $2
  ${If} $2 < ${SIZEKB}
    MessageBox MB_ICONSTOP "There is not enough free space on $1 for StageCue." /SD IDOK
    Abort
  ${EndIf}
FunctionEnd

Section
  SetOverwrite on
  !include "${WORK}\payload.nsh"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$DESKTOP\StageCue.lnk" "$INSTDIR\StageCue.exe"
  CreateShortcut "$SMPROGRAMS\StageCue.lnk" "$INSTDIR\StageCue.exe"
  WriteRegStr HKCU "${KEY}" "DisplayName" "StageCue"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "${APPVER}"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\StageCue.exe"
  WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
  WriteRegDWORD HKCU "${KEY}" "EstimatedSize" ${SIZEKB}
  IfSilent +2
    Exec '"$INSTDIR\StageCue.exe"'
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  SetRegView 64
  ReadRegStr $0 HKCU "${KEY}" "InstallLocation"
  ${If} $0 != "$INSTDIR"
    Abort
  ${EndIf}
  !include "${WORK}\remove.nsh"
  Delete "$DESKTOP\StageCue.lnk"
  Delete "$SMPROGRAMS\StageCue.lnk"
  DeleteRegKey HKCU "${KEY}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR\Demo\Media"
  RMDir "$INSTDIR\Demo"
  RMDir "$INSTDIR\Licenses"
  RMDir "$INSTDIR\Loops"
  RMDir "$INSTDIR"
SectionEnd
