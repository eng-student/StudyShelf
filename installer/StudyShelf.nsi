; StudyShelf installer (per-user, no admin rights needed)
Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"

!define APP      "StudyShelf"
!define VERSION  "3.2.1"
!define EXE      "StudyShelf.exe"
!define PROGID   "StudyShelf.Document"
!define UNINST   "Software\Microsoft\Windows\CurrentVersion\Uninstall\StudyShelf"

Name "${APP}"
OutFile "StudyShelf-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\${APP}"
InstallDirRegKey HKCU "Software\${APP}" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma
SetCompressorDictSize 64
BrandingText "${APP} ${VERSION}"
ShowInstDetails nevershow
ShowUninstDetails nevershow

VIProductVersion "3.2.1.0"
VIAddVersionKey "ProductName" "${APP}"
VIAddVersionKey "FileDescription" "${APP} Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "CompanyName" "${APP}"
VIAddVersionKey "LegalCopyright" "${APP}"

!define MUI_ICON "app.ico"
!define MUI_UNICON "app.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEFINISHPAGE_BITMAP "welcome.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "welcome.bmp"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "header.bmp"
!define MUI_HEADERIMAGE_UNBITMAP "header.bmp"
!define MUI_COMPONENTSPAGE_NODESC

!define MUI_WELCOMEPAGE_TITLE "$(S_WTITLE)"
!define MUI_WELCOMEPAGE_TEXT "$(S_WTEXT)"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES

!define MUI_FINISHPAGE_TITLE "$(S_FTITLE)"
!define MUI_FINISHPAGE_TEXT "$(S_FTEXT)"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "$(S_RUN)"
!define MUI_FINISHPAGE_SHOWREADME ""
!define MUI_FINISHPAGE_SHOWREADME_TEXT "$(S_DEFAULT)"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION OpenDefaultApps
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!define MUI_LANGDLL_ALLLANGUAGES
!define MUI_LANGDLL_REGISTRY_ROOT "HKCU"
!define MUI_LANGDLL_REGISTRY_KEY "Software\${APP}"
!define MUI_LANGDLL_REGISTRY_VALUENAME "InstallerLanguage"
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "Arabic"
!insertmacro MUI_LANGUAGE "French"
!insertmacro MUI_LANGUAGE "Spanish"
!insertmacro MUI_LANGUAGE "German"
!insertmacro MUI_LANGUAGE "Turkish"
LangString S_LANG ${LANG_ENGLISH} "en"
LangString S_WTITLE ${LANG_ENGLISH} "Install StudyShelf"
LangString S_WTEXT ${LANG_ENGLISH} "StudyShelf is a light PDF reader that sorts your school files into subject tabs and turns Word and PowerPoint files into PDFs with its own built-in converter. You don't need Office or any other app.$\r$\n$\r$\nIt installs just for you, with no administrator password needed.$\r$\n$\r$\nClick Next to continue."
LangString S_FTITLE ${LANG_ENGLISH} "StudyShelf is ready"
LangString S_FTEXT ${LANG_ENGLISH} "You'll find StudyShelf in the Start menu.$\r$\n$\r$\nTip: right-click any folder in File Explorer and choose “Add to StudyShelf”."
LangString S_RUN ${LANG_ENGLISH} "Start StudyShelf now"
LangString S_DEFAULT ${LANG_ENGLISH} "Choose StudyShelf as my PDF app (opens Windows Settings)"
LangString S_OPEN ${LANG_ENGLISH} "StudyShelf is still open.$\r$\nPlease close it, then click Retry."
LangString S_FOLDER ${LANG_ENGLISH} "Add to StudyShelf"
LangString S_DELSET ${LANG_ENGLISH} "Also delete your StudyShelf settings, notes and converted PDFs?$\r$\n(Your own school files are never touched.)"
LangString S_DESKTOP ${LANG_ENGLISH} "Desktop shortcut"
LangString S_DESC ${LANG_ENGLISH} "Your school files, sorted by subject"
LangString S_LANG ${LANG_ARABIC} "ar"
LangString S_WTITLE ${LANG_ARABIC} "تثبيت StudyShelf"
LangString S_WTEXT ${LANG_ARABIC} "‏StudyShelf قارئ PDF خفيف يرتب ملفات دراستك في تبويبات حسب المادة، ويحول ملفات Word و PowerPoint إلى PDF بمحول مدمج. لا تحتاج إلى Office ولا إلى أي برنامج آخر.$\r$\n$\r$\nيثبت لحسابك فقط، دون كلمة مرور المسؤول.$\r$\n$\r$\nانقر «التالي» للمتابعة."
LangString S_FTITLE ${LANG_ARABIC} "أصبح StudyShelf جاهزا"
LangString S_FTEXT ${LANG_ARABIC} "ستجد StudyShelf في قائمة ابدأ.$\r$\n$\r$\nنصيحة: انقر بالزر الأيمن على أي مجلد في مستكشف الملفات واختر «إضافة إلى StudyShelf»."
LangString S_RUN ${LANG_ARABIC} "تشغيل StudyShelf الآن"
LangString S_DEFAULT ${LANG_ARABIC} "اختيار StudyShelf لفتح ملفات PDF (يفتح إعدادات Windows)"
LangString S_OPEN ${LANG_ARABIC} "ما زال StudyShelf مفتوحا.$\r$\nأغلقه ثم انقر «إعادة المحاولة»."
LangString S_FOLDER ${LANG_ARABIC} "إضافة إلى StudyShelf"
LangString S_DELSET ${LANG_ARABIC} "هل تريد أيضا حذف إعدادات StudyShelf والملاحظات وملفات PDF المحولة؟$\r$\n(لن تتغير ملفات دراستك.)"
LangString S_DESKTOP ${LANG_ARABIC} "اختصار على سطح المكتب"
LangString S_DESC ${LANG_ARABIC} "ملفات دراستك مرتبة حسب المادة"
LangString S_LANG ${LANG_FRENCH} "fr"
LangString S_WTITLE ${LANG_FRENCH} "Installer StudyShelf"
LangString S_WTEXT ${LANG_FRENCH} "StudyShelf est un lecteur PDF léger qui range vos fichiers d’école par matière et transforme les fichiers Word et PowerPoint en PDF grâce à son convertisseur intégré. Vous n’avez besoin ni d’Office ni d’une autre application.$\r$\n$\r$\nIl s’installe uniquement pour vous, sans mot de passe administrateur.$\r$\n$\r$\nCliquez sur Suivant pour continuer."
LangString S_FTITLE ${LANG_FRENCH} "StudyShelf est prêt"
LangString S_FTEXT ${LANG_FRENCH} "Vous trouverez StudyShelf dans le menu Démarrer.$\r$\n$\r$\nAstuce : faites un clic droit sur un dossier dans l’Explorateur et choisissez « Ajouter à StudyShelf »."
LangString S_RUN ${LANG_FRENCH} "Démarrer StudyShelf maintenant"
LangString S_DEFAULT ${LANG_FRENCH} "Choisir StudyShelf pour mes PDF (ouvre les Paramètres Windows)"
LangString S_OPEN ${LANG_FRENCH} "StudyShelf est encore ouvert.$\r$\nFermez-le, puis cliquez sur Réessayer."
LangString S_FOLDER ${LANG_FRENCH} "Ajouter à StudyShelf"
LangString S_DELSET ${LANG_FRENCH} "Supprimer aussi vos réglages, vos notes et les PDF convertis de StudyShelf ?$\r$\n(Vos fichiers d’école ne sont jamais touchés.)"
LangString S_DESKTOP ${LANG_FRENCH} "Raccourci sur le Bureau"
LangString S_DESC ${LANG_FRENCH} "Vos fichiers d’école, rangés par matière"
LangString S_LANG ${LANG_SPANISH} "es"
LangString S_WTITLE ${LANG_SPANISH} "Instalar StudyShelf"
LangString S_WTEXT ${LANG_SPANISH} "StudyShelf es un lector de PDF ligero que ordena tus archivos de estudio por asignatura y convierte los archivos de Word y PowerPoint en PDF con su propio conversor. No necesitas Office ni ninguna otra aplicación.$\r$\n$\r$\nSe instala solo para ti, sin contraseña de administrador.$\r$\n$\r$\nHaz clic en Siguiente para continuar."
LangString S_FTITLE ${LANG_SPANISH} "StudyShelf está listo"
LangString S_FTEXT ${LANG_SPANISH} "Encontrarás StudyShelf en el menú Inicio.$\r$\n$\r$\nConsejo: haz clic derecho en una carpeta del Explorador de archivos y elige «Añadir a StudyShelf»."
LangString S_RUN ${LANG_SPANISH} "Abrir StudyShelf ahora"
LangString S_DEFAULT ${LANG_SPANISH} "Elegir StudyShelf para mis PDF (abre la Configuración de Windows)"
LangString S_OPEN ${LANG_SPANISH} "StudyShelf sigue abierto.$\r$\nCiérralo y haz clic en Reintentar."
LangString S_FOLDER ${LANG_SPANISH} "Añadir a StudyShelf"
LangString S_DELSET ${LANG_SPANISH} "¿Eliminar también los ajustes, las notas y los PDF convertidos de StudyShelf?$\r$\n(Tus archivos de estudio no se tocan.)"
LangString S_DESKTOP ${LANG_SPANISH} "Acceso directo en el escritorio"
LangString S_DESC ${LANG_SPANISH} "Tus archivos de estudio, ordenados por asignatura"
LangString S_LANG ${LANG_GERMAN} "de"
LangString S_WTITLE ${LANG_GERMAN} "StudyShelf installieren"
LangString S_WTEXT ${LANG_GERMAN} "StudyShelf ist ein schlanker PDF-Reader, der deine Schuldateien nach Fächern sortiert und Word- und PowerPoint-Dateien mit einem eingebauten Konverter in PDFs umwandelt. Du brauchst weder Office noch eine andere App.$\r$\n$\r$\nDie Installation gilt nur für dich und braucht kein Administratorpasswort.$\r$\n$\r$\nKlicke auf Weiter, um fortzufahren."
LangString S_FTITLE ${LANG_GERMAN} "StudyShelf ist bereit"
LangString S_FTEXT ${LANG_GERMAN} "Du findest StudyShelf im Startmenü.$\r$\n$\r$\nTipp: Klicke im Explorer mit der rechten Maustaste auf einen Ordner und wähle „Zu StudyShelf hinzufügen“."
LangString S_RUN ${LANG_GERMAN} "StudyShelf jetzt starten"
LangString S_DEFAULT ${LANG_GERMAN} "StudyShelf für meine PDFs wählen (öffnet die Windows-Einstellungen)"
LangString S_OPEN ${LANG_GERMAN} "StudyShelf ist noch geöffnet.$\r$\nBitte schließe es und klicke auf Wiederholen."
LangString S_FOLDER ${LANG_GERMAN} "Zu StudyShelf hinzufügen"
LangString S_DELSET ${LANG_GERMAN} "Auch Einstellungen, Notizen und umgewandelte PDFs von StudyShelf löschen?$\r$\n(Deine Schuldateien bleiben unberührt.)"
LangString S_DESKTOP ${LANG_GERMAN} "Desktop-Verknüpfung"
LangString S_DESC ${LANG_GERMAN} "Deine Schuldateien, nach Fächern sortiert"
LangString S_LANG ${LANG_TURKISH} "tr"
LangString S_WTITLE ${LANG_TURKISH} "StudyShelf’i yükle"
LangString S_WTEXT ${LANG_TURKISH} "StudyShelf, okul dosyalarını derslere göre sekmelere ayıran ve Word ile PowerPoint dosyalarını yerleşik dönüştürücüsüyle PDF yapan hafif bir PDF okuyucudur. Office’e veya başka bir uygulamaya ihtiyacın yok.$\r$\n$\r$\nYalnızca senin için yüklenir, yönetici parolası gerekmez.$\r$\n$\r$\nDevam etmek için İleri’ye tıkla."
LangString S_FTITLE ${LANG_TURKISH} "StudyShelf hazır"
LangString S_FTEXT ${LANG_TURKISH} "StudyShelf’i Başlat menüsünde bulabilirsin.$\r$\n$\r$\nİpucu: Dosya Gezgini’nde bir klasöre sağ tıkla ve “StudyShelf’e ekle”yi seç."
LangString S_RUN ${LANG_TURKISH} "StudyShelf’i şimdi başlat"
LangString S_DEFAULT ${LANG_TURKISH} "PDF’lerim için StudyShelf’i seç (Windows Ayarları’nı açar)"
LangString S_OPEN ${LANG_TURKISH} "StudyShelf hâlâ açık.$\r$\nLütfen kapat ve Yeniden Dene’ye tıkla."
LangString S_FOLDER ${LANG_TURKISH} "StudyShelf’e ekle"
LangString S_DELSET ${LANG_TURKISH} "StudyShelf ayarların, notların ve dönüştürülen PDF’ler de silinsin mi?$\r$\n(Okul dosyalarına dokunulmaz.)"
LangString S_DESKTOP ${LANG_TURKISH} "Masaüstü kısayolu"
LangString S_DESC ${LANG_TURKISH} "Okul dosyaların, derslere göre düzenli"
!insertmacro MUI_RESERVEFILE_LANGDLL

Function .onInit
  !insertmacro MUI_LANGDLL_DISPLAY
FunctionEnd
Function un.onInit
  !insertmacro MUI_UNGETLANGUAGE
FunctionEnd

Function OpenDefaultApps
  ExecShell "open" "ms-settings:defaultapps?registeredAppUser=${APP}"
FunctionEnd

!macro CloseApp
  retry_close:
  ClearErrors
  IfFileExists "$INSTDIR\${EXE}" 0 closed_ok
  Delete "$INSTDIR\${EXE}"
  IfErrors 0 closed_ok
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(S_OPEN)" IDRETRY retry_close
    Abort
  closed_ok:
!macroend

!macro Assoc EXT
  WriteRegStr HKCU "Software\Classes\${EXT}\OpenWithProgids" "${PROGID}" ""
  WriteRegStr HKCU "Software\Classes\Applications\${EXE}\SupportedTypes" "${EXT}" ""
  WriteRegStr HKCU "Software\${APP}\Capabilities\FileAssociations" "${EXT}" "${PROGID}"
!macroend

!macro UnAssoc EXT
  DeleteRegValue HKCU "Software\Classes\${EXT}\OpenWithProgids" "${PROGID}"
!macroend

Section "StudyShelf" SecMain
  SectionIn RO
  SetOutPath "$INSTDIR"
  !insertmacro CloseApp
  File "${EXE}"
  File "pdfium.dll"
  File "README.txt"
  File "LICENSE.txt"
  File "THIRD-PARTY-NOTICES.txt"
  Delete "$INSTDIR\LICENSE-pdfium.txt"

  ; built-in Word / PowerPoint converter (LibreOffice engine, MPL 2.0) - no other app needed
  RMDir /r "$INSTDIR\converter"
  SetOutPath "$INSTDIR\converter"
  File /r "converter\*.*"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall StudyShelf.exe"
  WriteRegStr HKCU "Software\${APP}" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "Software\${APP}" "Language" "$(S_LANG)"

  ; Start menu
  CreateShortcut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0 SW_SHOWNORMAL "" "$(S_DESC)"

  ; Apps & features entry
  WriteRegStr HKCU "${UNINST}" "DisplayName" "${APP}"
  WriteRegStr HKCU "${UNINST}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINST}" "Publisher" "${APP}"
  WriteRegStr HKCU "${UNINST}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${UNINST}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINST}" "UninstallString" '"$INSTDIR\Uninstall StudyShelf.exe"'
  WriteRegStr HKCU "${UNINST}" "QuietUninstallString" '"$INSTDIR\Uninstall StudyShelf.exe" /S'
  WriteRegDWORD HKCU "${UNINST}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINST}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${UNINST}" "EstimatedSize" "$0"

  ; "Open with" for PDFs and Office files (does not take over your default app)
  WriteRegStr HKCU "Software\Classes\${PROGID}" "" "StudyShelf document"
  WriteRegStr HKCU "Software\Classes\${PROGID}\DefaultIcon" "" "$INSTDIR\${EXE},0"
  WriteRegStr HKCU "Software\Classes\${PROGID}\shell\open\command" "" '"$INSTDIR\${EXE}" "%1"'
  WriteRegStr HKCU "Software\Classes\Applications\${EXE}" "FriendlyAppName" "${APP}"
  WriteRegStr HKCU "Software\Classes\Applications\${EXE}\shell\open\command" "" '"$INSTDIR\${EXE}" "%1"'
  WriteRegStr HKCU "Software\${APP}\Capabilities" "ApplicationName" "${APP}"
  WriteRegStr HKCU "Software\${APP}\Capabilities" "ApplicationDescription" "Light PDF reader that sorts school files into subject tabs"
  WriteRegStr HKCU "Software\RegisteredApplications" "${APP}" "Software\${APP}\Capabilities"
  !insertmacro Assoc ".pdf"
  !insertmacro Assoc ".doc"
  !insertmacro Assoc ".docx"
  !insertmacro Assoc ".rtf"
  !insertmacro Assoc ".odt"
  !insertmacro Assoc ".ppt"
  !insertmacro Assoc ".pptx"
  !insertmacro Assoc ".pps"
  !insertmacro Assoc ".ppsx"
  !insertmacro Assoc ".odp"
  !insertmacro Assoc ".xls"
  !insertmacro Assoc ".xlsx"

  ; right-click a folder -> "Add to StudyShelf"
  WriteRegStr HKCU "Software\Classes\Directory\shell\${APP}" "" "$(S_FOLDER)"
  WriteRegStr HKCU "Software\Classes\Directory\shell\${APP}" "Icon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "Software\Classes\Directory\shell\${APP}\command" "" '"$INSTDIR\${EXE}" "%1"'

  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
SectionEnd

Section "$(S_DESKTOP)" SecDesktop
  CreateShortcut "$DESKTOP\${APP}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0
SectionEnd

Section "Uninstall"
  !insertmacro CloseApp
  Delete "$INSTDIR\pdfium.dll"
  Delete "$INSTDIR\README.txt"
  Delete "$INSTDIR\LICENSE-pdfium.txt"
  Delete "$INSTDIR\LICENSE.txt"
  Delete "$INSTDIR\THIRD-PARTY-NOTICES.txt"
  RMDir /r "$INSTDIR\converter"
  Delete "$INSTDIR\Uninstall StudyShelf.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\${APP}.lnk"
  Delete "$DESKTOP\${APP}.lnk"

  !insertmacro UnAssoc ".pdf"
  !insertmacro UnAssoc ".doc"
  !insertmacro UnAssoc ".docx"
  !insertmacro UnAssoc ".rtf"
  !insertmacro UnAssoc ".odt"
  !insertmacro UnAssoc ".ppt"
  !insertmacro UnAssoc ".pptx"
  !insertmacro UnAssoc ".pps"
  !insertmacro UnAssoc ".ppsx"
  !insertmacro UnAssoc ".odp"
  !insertmacro UnAssoc ".xls"
  !insertmacro UnAssoc ".xlsx"
  DeleteRegKey HKCU "Software\Classes\${PROGID}"
  DeleteRegKey HKCU "Software\Classes\Applications\${EXE}"
  DeleteRegKey HKCU "Software\Classes\Directory\shell\${APP}"
  DeleteRegValue HKCU "Software\RegisteredApplications" "${APP}"
  DeleteRegKey HKCU "Software\${APP}"
  DeleteRegKey HKCU "${UNINST}"
  System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'

  IfSilent done
  MessageBox MB_YESNO|MB_ICONQUESTION "$(S_DELSET)" IDNO done
    RMDir /r "$LOCALAPPDATA\${APP}"
  done:
SectionEnd
