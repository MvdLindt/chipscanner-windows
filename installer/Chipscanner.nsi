; NSIS-installer voor Chipscanner.
; Bouwen: makensis -DSOURCEDIR=<map met Chipscanner.exe> installer/Chipscanner.nsi
; Installeert op een vaste plek: Program Files\Chipscanner.
; Keuzes in de installer: snelkoppeling op bureaublad, in startmenu,
; op taakbalk, en automatisch starten met Windows.
Unicode True
RequestExecutionLevel admin
Name "Chipscanner"
OutFile "Chipscanner-1.4.4-installer.exe"
InstallDir "$PROGRAMFILES64\Chipscanner"
InstallDirRegKey HKLM "Software\Chipscanner" "InstallDir"
SetCompressor /SOLID lzma
BrandingText "Chipscanner - gratis en vrij onder de GPL-licentie"

!include "MUI2.nsh"
!define MUI_ABORTWARNING
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\Chipscanner.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Chipscanner nu starten"
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Dutch"

Section "Chipscanner (verplicht)" SecProgramma
  SectionIn RO
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  File /r "${SOURCEDIR}\*.*"
  WriteUninstaller "$INSTDIR\Verwijder Chipscanner.exe"
  WriteRegStr HKLM "Software\Chipscanner" "InstallDir" "$INSTDIR"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\Chipscanner" "DisplayName" "Chipscanner"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\Chipscanner" "DisplayVersion" "1.4.4"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\Chipscanner" "Publisher" "Marcel van de Lindt"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\Chipscanner" "UninstallString" "$INSTDIR\Verwijder Chipscanner.exe"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\Chipscanner" "DisplayIcon" "$INSTDIR\Chipscanner.exe"
SectionEnd

Section "Snelkoppeling op bureaublad" SecBureaublad
  SetShellVarContext current
  CreateShortcut "$DESKTOP\Chipscanner.lnk" "$INSTDIR\Chipscanner.exe" "" "$INSTDIR\Chipscanner.exe" 0
SectionEnd

Section "Snelkoppeling in startmenu" SecStartmenu
  SetShellVarContext current
  CreateDirectory "$SMPROGRAMS\Chipscanner"
  CreateShortcut "$SMPROGRAMS\Chipscanner\Chipscanner.lnk" "$INSTDIR\Chipscanner.exe" "" "$INSTDIR\Chipscanner.exe" 0
  CreateShortcut "$SMPROGRAMS\Chipscanner\Handleiding en verwijderen.lnk" "$INSTDIR\Verwijder Chipscanner.exe"
SectionEnd

Section /o "Snelkoppeling op taakbalk" SecTaakbalk
  SetShellVarContext current
  ; Snelkoppeling in de map met vastgezette taakbalkitems zetten en daarna
  ; Windows vragen het programma aan de taakbalk vast te zetten. Windows 11
  ; staat dat niet altijd toe aan installers; lukt het niet, dan kan de
  ; gebruiker met rechts klikken op de bureaubladsnelkoppeling en kiezen
  ; voor Vastmaken aan taakbalk.
  CreateDirectory "$APPDATA\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"
  CreateShortcut "$APPDATA\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar\Chipscanner.lnk" "$INSTDIR\Chipscanner.exe" "" "$INSTDIR\Chipscanner.exe" 0
  nsExec::ExecToLog 'powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "$$s=(New-Object -ComObject Shell.Application).Namespace(\'$INSTDIR\'); $$i=$$s.ParseName(\'Chipscanner.exe\'); if ($$i) { $$i.InvokeVerb(\'taskbarpin\') }"'
SectionEnd

Section /o "Automatisch starten met Windows" SecAutostart
  ; Handig in een asiel of opvang: Chipscanner start vanzelf bij inloggen.
  ; Later aan- of uitzetten kan in Chipscanner zelf, menu Instellingen.
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Chipscanner" '"$INSTDIR\Chipscanner.exe"'
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecProgramma} "Het programma zelf, op de vaste plek Program Files\Chipscanner. Je dieren en gegevens blijven in je eigen AppData-map en blijven bij een update staan."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecBureaublad} "Zet een snelkoppeling Chipscanner op het bureaublad."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecStartmenu} "Zet Chipscanner in het startmenu, onder Alle apps."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecTaakbalk} "Zet Chipscanner op de taakbalk, zodat hij altijd met een klik of toets te starten is. Windows 11 staat dit niet altijd toe; lukt het niet, klik dan met rechts op de bureaubladsnelkoppeling en kies Vastmaken aan taakbalk."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecAutostart} "Chipscanner start vanzelf als je inlogt op Windows. Handig in een asiel of opvang. Later wijzigen kan in Chipscanner, menu Instellingen."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
  SetShellVarContext current
  Delete "$DESKTOP\Chipscanner.lnk"
  Delete "$SMPROGRAMS\Chipscanner\Chipscanner.lnk"
  Delete "$SMPROGRAMS\Chipscanner\Handleiding en verwijderen.lnk"
  RMDir "$SMPROGRAMS\Chipscanner"
  Delete "$APPDATA\Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar\Chipscanner.lnk"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "Chipscanner"
  RMDir /r "$INSTDIR"
  DeleteRegKey HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\Chipscanner"
  DeleteRegKey HKLM "Software\Chipscanner"
  ; Let op: dieren, logboeken en paspoorten in AppData\Chipscanner worden
  ; bewust NIET verwijderd, zodat gegevens een herinstallatie overleven.
SectionEnd
