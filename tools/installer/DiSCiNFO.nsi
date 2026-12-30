; DiSCiNFO installer (NSIS 3). Built by tools/build.sh:
;   makensis -DVERSION=1.0.0 -DOUT=... -DFILELIST=files.nsh -DUNFILELIST=unfiles.nsh tools/installer/DiSCiNFO.nsi
; Installs the portable folder to Program Files; needs only the .NET Framework 4.8
; that Windows 10 and 11 already include.

Unicode true
!include "MUI2.nsh"
!include "x64.nsh"

!ifndef VERSION
  !error "VERSION not defined"
!endif

!ifndef PACKAGE_VERSION
  !define PACKAGE_VERSION "${VERSION}"
!endif
!define APP "DiSCiNFO"
!define UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP}"

Name "${APP} ${PACKAGE_VERSION}"
OutFile "${OUT}"
InstallDir "$PROGRAMFILES64\${APP}"
InstallDirRegKey HKLM "Software\${APP}" "InstallDir"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
BrandingText "${APP} ${PACKAGE_VERSION}"

VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${APP}"
VIAddVersionKey "FileDescription" "${APP} Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${PACKAGE_VERSION}"
VIAddVersionKey "LegalCopyright" "LGPL-2.1"

!define MUI_ICON "..\..\BDInfo\Resources\DiSCiNFO.ico"
!define MUI_UNICON "..\..\BDInfo\Resources\DiSCiNFO.ico"
!define MUI_FINISHPAGE_RUN "$INSTDIR\DiSCiNFO.exe"

!insertmacro MUI_PAGE_LICENSE "..\..\license.txt"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "German"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "${APP} needs 64-bit Windows."
    Abort
  ${EndIf}
  SetRegView 64
  SetShellVarContext all
  ; .NET Framework 4.8 (Release >= 528040) is part of Windows 10 1903+ and 11
  ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
  IntCmp $0 528040 dotnet_ok 0 dotnet_ok
    MessageBox MB_ICONEXCLAMATION|MB_OKCANCEL "${APP} needs the .NET Framework 4.8, which was not found.$\r$\nInstall anyway?" IDOK dotnet_ok
    Abort
  dotnet_ok:
FunctionEnd

Function un.onInit
  SetRegView 64
  SetShellVarContext all
FunctionEnd

Section "Install"
  ; files.nsh (written by tools/build.sh) holds the File lines of the package
  !include "${FILELIST}"
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  CreateShortcut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\DiSCiNFO.exe"

  WriteRegStr HKLM "Software\${APP}" "InstallDir" "$INSTDIR"
  WriteRegStr HKLM "${UNINST_KEY}" "DisplayName" "${APP}"
  WriteRegStr HKLM "${UNINST_KEY}" "DisplayVersion" "${PACKAGE_VERSION}"
  WriteRegStr HKLM "${UNINST_KEY}" "DisplayIcon" "$INSTDIR\DiSCiNFO.exe"
  WriteRegStr HKLM "${UNINST_KEY}" "Publisher" "DiSCiNFO contributors"
  WriteRegStr HKLM "${UNINST_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNINST_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKLM "${UNINST_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKLM "${UNINST_KEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINST_KEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  Delete "$SMPROGRAMS\${APP}.lnk"
  ; only what the installer put there, so a shared folder is never wiped
  !include "${UNFILELIST}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR\ffmpeg"
  RMDir "$INSTDIR"
  DeleteRegKey HKLM "${UNINST_KEY}"
  DeleteRegKey HKLM "Software\${APP}"
SectionEnd
