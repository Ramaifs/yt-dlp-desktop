Unicode True
RequestExecutionLevel user
SetCompressor /SOLID zlib

!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "Sections.nsh"
Var Isolated

!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\yt-dlp-desktop"
Name "yt-dlp Desktop"
OutFile "${INSTALLER}"
InstallDir "$LOCALAPPDATA\Programs\yt-dlp-desktop"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"
VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1049 "ProductName" "yt-dlp Desktop"
VIAddVersionKey /LANG=1049 "FileDescription" "Установщик yt-dlp Desktop с выбором компонентов"
VIAddVersionKey /LANG=1049 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1049 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1049 "LegalCopyright" "yt-dlp Desktop contributors"

!define MUI_ABORTWARNING
!define MUI_ICON "..\src\Assets\App.ico"
!define MUI_UNICON "..\src\Assets\App.ico"
!define MUI_WELCOMEPAGE_TITLE "Установка yt-dlp Desktop"
!define MUI_WELCOMEPAGE_TEXT "Выбираем папку установки.$\r$\nОтмечаем нужные компоненты.$\r$\nВсе компоненты включены в установщик.$\r$\nПодключение к Интернету для установки не требуется."
!define MUI_COMPONENTSPAGE_TEXT_TOP "Выбираем компоненты для установки.$\r$\nДля полной работы оставляем все три утилиты."
!define MUI_COMPONENTSPAGE_SMALLDESC
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\yt-dlp-desktop.exe"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Russian"

Section "Приложение и среда .NET" SEC_APP
    SectionIn RO
    SetOverwrite on
    !include "${INCLUDES}\install-app.nsh"
    CreateDirectory "$INSTDIR\AppData"
    CreateDirectory "$INSTDIR\UserOutput\Music"
    CreateDirectory "$INSTDIR\UserOutput\Video"
    WriteINIStr "$INSTDIR\installed-components.ini" "Components" "app" "1"
    WriteINIStr "$INSTDIR\installed-components.ini" "Install" "Isolated" "$Isolated"
SectionEnd

Section "yt-dlp + EJS — загрузка видео" SEC_YTDLP
    !include "${INCLUDES}\install-ytdlp.nsh"
    WriteINIStr "$INSTDIR\installed-components.ini" "Components" "ytdlp" "1"
SectionEnd

Section "FFmpeg и ffprobe — обработка медиа" SEC_FFMPEG
    !include "${INCLUDES}\install-ffmpeg.nsh"
    WriteINIStr "$INSTDIR\installed-components.ini" "Components" "ffmpeg" "1"
SectionEnd

Section "Deno — поддержка YouTube" SEC_DENO
    !include "${INCLUDES}\install-deno.nsh"
    WriteINIStr "$INSTDIR\installed-components.ini" "Components" "deno" "1"
SectionEnd

Section "-Регистрация"
    SetOutPath "$INSTDIR"
    WriteUninstaller "$INSTDIR\Uninstall.exe"
    ${If} $Isolated == "1"
        Goto registration_done
    ${EndIf}
    CreateDirectory "$SMPROGRAMS\yt-dlp Desktop"
    CreateShortCut "$SMPROGRAMS\yt-dlp Desktop\yt-dlp Desktop.lnk" "$INSTDIR\yt-dlp-desktop.exe"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "yt-dlp Desktop"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\yt-dlp-desktop.exe"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\"'
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
    registration_done:
SectionEnd

Function .onInit
    ${IfNot} ${RunningX64}
        MessageBox MB_OK|MB_ICONSTOP "Требуется 64-разрядная Windows." /SD IDOK
        SetErrorLevel 1
        Quit
    ${EndIf}
    SetShellVarContext current
    StrCpy $Isolated "0"
    ${GetParameters} $0
    ClearErrors
    ${GetOptions} $0 "/ISOLATED" $1
    ${IfNot} ${Errors}
        StrCpy $Isolated "1"
    ${EndIf}
    ${GetOptions} $0 "/DEPENDENCIES=" $1
    ${If} $1 == "none"
        SectionSetFlags ${SEC_YTDLP} 0
        SectionSetFlags ${SEC_FFMPEG} 0
        SectionSetFlags ${SEC_DENO} 0
    ${EndIf}
FunctionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
    !insertmacro MUI_DESCRIPTION_TEXT ${SEC_APP} "Интерфейс и автономная среда .NET 10. Обязательный компонент."
    !insertmacro MUI_DESCRIPTION_TEXT ${SEC_YTDLP} "Загрузчик yt-dlp и встроенные скрипты EJS. Можно пропустить, если используется своя копия."
    !insertmacro MUI_DESCRIPTION_TEXT ${SEC_FFMPEG} "Склейка потоков, MP3, обложки, фрагменты и проверка файлов. FFmpeg и ffprobe устанавливаются вместе."
    !insertmacro MUI_DESCRIPTION_TEXT ${SEC_DENO} "JavaScript-движок для обработки проверок YouTube."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
    SetShellVarContext current
    ReadINIStr $Isolated "$INSTDIR\installed-components.ini" "Install" "Isolated"
    ClearErrors
    Delete "$INSTDIR\yt-dlp-desktop.exe"
    ${If} ${Errors}
        MessageBox MB_OK|MB_ICONSTOP "Закрываем «yt-dlp Desktop» и повторите удаление." /SD IDOK
        SetErrorLevel 1
        Abort
    ${EndIf}
    !include "${INCLUDES}\uninstall-app.nsh"
    ReadINIStr $0 "$INSTDIR\installed-components.ini" "Components" "ytdlp"
    ${If} $0 == "1"
        !include "${INCLUDES}\uninstall-ytdlp.nsh"
    ${EndIf}
    ReadINIStr $0 "$INSTDIR\installed-components.ini" "Components" "ffmpeg"
    ${If} $0 == "1"
        !include "${INCLUDES}\uninstall-ffmpeg.nsh"
    ${EndIf}
    ReadINIStr $0 "$INSTDIR\installed-components.ini" "Components" "deno"
    ${If} $0 == "1"
        !include "${INCLUDES}\uninstall-deno.nsh"
    ${EndIf}
    Delete "$INSTDIR\installed-components.ini"
    Delete "$INSTDIR\Uninstall.exe"
    ${If} $Isolated != "1"
        Delete "$SMPROGRAMS\yt-dlp Desktop\yt-dlp Desktop.lnk"
        RMDir "$SMPROGRAMS\yt-dlp Desktop"
        DeleteRegKey HKCU "${UNINSTALL_KEY}"
    ${EndIf}
    RMDir "$INSTDIR"
SectionEnd
