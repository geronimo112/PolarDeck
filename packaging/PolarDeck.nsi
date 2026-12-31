; Build through package.ps1. All paths, version strings and payload files come from its staging area.
Unicode true
RequestExecutionLevel user
ManifestDPIAware true
ManifestSupportedOS all
; Individual zlib blocks also let release tooling inspect the actual payload off-line.
SetCompressor zlib
SetDatablockOptimize on
CRCCheck force
ShowInstDetails nevershow
ShowUninstDetails nevershow
SetOverwrite on
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "WordFunc.nsh"

!ifdef QA_ID
    ; A separately compiled fixture. The public installer has no alternate install switches.
    !define APPDIR "${QA_ROOT}\Programs\PolarDeck"
    !define REGKEY "Software\PolarDeck-InstallerTest-${QA_ID}"
    !define STARTDIR "${QA_ROOT}\Start Menu"
    !define DESKDIR "${QA_ROOT}\Desktop"
    !define GUARD "Local\PolarDeck.Test.${QA_ID}"
!else
    !define APPDIR "$LOCALAPPDATA\Programs\PolarDeck"
    !define REGKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\PolarDeck"
    !define STARTDIR "$SMPROGRAMS"
    !define DESKDIR "$DESKTOP"
    !define GUARD "Local\DeviceDesk.Native.2"
!endif

Name "PolarDeck"
Caption "安装 PolarDeck ${DISPLAY_VERSION}"
UninstallCaption "卸载 PolarDeck"
OutFile "${OUT_FILE}"
InstallDir "${APPDIR}"
BrandingText "PolarDeck  ·  ${OWNER}"
VIProductVersion "${APP_VERSION}"
VIFileVersion "${APP_VERSION}"
VIAddVersionKey /LANG=2052 "ProductName" "PolarDeck"
!ifdef QA_ID
    VIAddVersionKey /LANG=2052 "Comments" "${REGKEY}"
!endif
VIAddVersionKey /LANG=2052 "CompanyName" "${OWNER}"
VIAddVersionKey /LANG=2052 "FileDescription" "PolarDeck ${DISPLAY_VERSION} · 安装程序"
VIAddVersionKey /LANG=2052 "FileVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=2052 "ProductVersion" "${RELEASE}"
VIAddVersionKey /LANG=2052 "LegalCopyright" "${COPYRIGHT}"
!define MUI_ICON "${ART_DIR}\src\PolarDeck.ico"
!define MUI_UNICON "${ART_DIR}\src\PolarDeck.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "${ART_DIR}\packaging\Welcome.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "${ART_DIR}\packaging\Welcome.bmp"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "安装 PolarDeck"
!define MUI_WELCOMEPAGE_TEXT "${DISPLAY_VERSION}    ·    x64    ·    ${OWNER}$\r$\n$\r$\n在一处管理键盘、鼠标、耳机、麦克风和 Myth.Cool 水冷屏。$\r$\n$\r$\n仅为当前用户安装并创建开始菜单快捷方式。升级会保留个人预设和备份。水冷屏使用已安装的 MS USB Display 驱动。$\r$\n$\r$\n安装位置$\r$\n$INSTDIR"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_TITLE "PolarDeck 已安装"
!define MUI_FINISHPAGE_TEXT "从开始菜单打开 PolarDeck。接上设备后，首页会自动显示可设置的外设。$\r$\n$\r$\n操作说明见安装目录中的《使用指南》。"
!define MUI_FINISHPAGE_RUN "$INSTDIR\PolarDeck.exe"
!define MUI_FINISHPAGE_RUN_TEXT "打开 PolarDeck"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!define MUI_FINISHPAGE_SHOWREADME
!define MUI_FINISHPAGE_SHOWREADME_TEXT "创建桌面快捷方式"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION CreateDesktopLink
!insertmacro MUI_PAGE_FINISH
!define MUI_UNCONFIRMPAGE_TEXT_TOP "将移除 PolarDeck 和它创建的快捷方式。个人预设、备份与设备上的设置都会保留。"
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH
!insertmacro MUI_LANGUAGE "SimpChinese"

Var SetupMutex
Var Stage
Var PreviousInstall

!macro Fail code msg
    MessageBox MB_OK|MB_ICONEXCLAMATION "${msg}" /SD IDOK
    SetErrorLevel ${code}
    Quit
!macroend

!macro EnterSetup
    SetShellVarContext current
    SetRegView 64
    System::Call 'kernel32::CreateMutexW(p 0, i 0, w "${GUARD}") p .r0 ?e'
    Pop $1
    ${If} $0 == 0
    ${OrIf} $1 == 183
        !insertmacro Fail 32 "请先按 Ctrl+Q 完全退出 PolarDeck 或 Device Desk，并关闭其他安装窗口，然后重试。"
    ${EndIf}
    StrCpy $SetupMutex $0
!macroend

Function .onInit
    ${IfNot} ${RunningX64}
    ${OrIfNot} ${AtLeastWin10}
        !insertmacro Fail 1633 "需要 Windows 10 或 Windows 11 的 x64 系统。"
    ${EndIf}
    !insertmacro EnterSetup
    ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
    ${If} $0 < 528040
        !insertmacro Fail 1603 "需要 .NET Framework 4.8 或更高版本。请先安装该组件，再重新运行安装程序。"
    ${EndIf}
    ; Fixed per-user location, including silent installations.
    StrCpy $INSTDIR "${APPDIR}"
    ReadRegStr $PreviousInstall HKCU "${REGKEY}" "InstallLocation"
    ${If} $PreviousInstall != ""
        ${If} $PreviousInstall != $INSTDIR
            !insertmacro Fail 1603 "安装记录与目标目录不符。请检查原有安装。"
        ${EndIf}
        ReadRegStr $0 HKCU "${REGKEY}" "BinaryVersion"
        ${If} $0 != ""
            ${VersionCompare} "$0" "${APP_VERSION}" $1
            ${If} $1 == 1
                !insertmacro Fail 1638 "本机已安装更新版本的 PolarDeck。"
            ${EndIf}
        ${EndIf}
    ${Else}
        ${If} ${FileExists} "$INSTDIR\PolarDeck.exe"
        ${OrIf} ${FileExists} "$INSTDIR\Uninstall.exe"
        ${OrIf} ${FileExists} "$INSTDIR\使用指南.txt"
        ${OrIf} ${FileExists} "$INSTDIR\THIRD-PARTY.txt"
            !insertmacro Fail 80 "目标文件夹中已有同名文件。请将原文件移至其他位置后重试。$\r$\n$INSTDIR"
        ${EndIf}
    ${EndIf}
FunctionEnd

Function un.onInit
    !insertmacro EnterSetup
    ReadRegStr $0 HKCU "${REGKEY}" "InstallLocation"
    ${If} $INSTDIR != "${APPDIR}"
    ${OrIf} $0 != $INSTDIR
        !insertmacro Fail 1603 "卸载程序与安装记录不符。请在 Windows 已安装的应用中选择 PolarDeck。"
    ${EndIf}
FunctionEnd

!macro MakeLink dir owned
    ${IfNot} ${FileExists} "${dir}\PolarDeck.lnk"
        CreateDirectory "${dir}"
        SetOutPath "$INSTDIR"
        ClearErrors
        CreateShortCut "${dir}\PolarDeck.lnk" "$INSTDIR\PolarDeck.exe" "" "$INSTDIR\PolarDeck.exe" 0 SW_SHOWNORMAL "" "PolarDeck · 本地外设控制台"
        ${IfNot} ${Errors}
            WriteRegDWORD HKCU "${REGKEY}" "${owned}" 1
        ${EndIf}
    ${EndIf}
!macroend

Function CreateDesktopLink
    !insertmacro MakeLink "${DESKDIR}" "DesktopLink"
FunctionEnd

; The new payload is fully extracted on the destination volume before replacing any file.
!macro CommitFile item
    ClearErrors
    ${If} ${FileExists} "$INSTDIR\${item}"
        ${If} $PreviousInstall == ""
            Goto rollback
        ${EndIf}
        Rename "$INSTDIR\${item}" "$Stage\old\${item}"
        IfErrors rollback
    ${EndIf}
    Rename "$Stage\${item}" "$INSTDIR\${item}"
    IfErrors rollback
!macroend

!macro RestoreFile item
    ${IfNot} ${FileExists} "$Stage\${item}"
        Delete "$INSTDIR\${item}"
    ${EndIf}
    ${If} ${FileExists} "$Stage\old\${item}"
        Rename "$Stage\old\${item}" "$INSTDIR\${item}"
    ${EndIf}
!macroend

!macro CleanStage
    Delete "$Stage\PolarDeck.exe"
    Delete "$Stage\使用指南.txt"
    Delete "$Stage\THIRD-PARTY.txt"
    Delete "$Stage\Uninstall.exe"
    RMDir "$Stage\old"
    RMDir "$Stage"
!macroend

Section "PolarDeck"
    StrCpy $INSTDIR "${APPDIR}"
    ClearErrors
    CreateDirectory "$INSTDIR"
    IfErrors unavailable
    GetTempFileName $Stage "$INSTDIR"
    IfErrors unavailable
    Delete "$Stage"
    CreateDirectory "$Stage\old"
    IfErrors unavailable
    SetOutPath "$Stage"
    IfErrors failed
    File "${PAYLOAD}\PolarDeck.exe"
    File "${PAYLOAD}\使用指南.txt"
    File "${PAYLOAD}\THIRD-PARTY.txt"
    WriteUninstaller "$Stage\Uninstall.exe"
    IfErrors failed
    SetOutPath "$INSTDIR"
    IfErrors failed

    ; Preflight registration before moving the previous payload.
    WriteRegStr HKCU "${REGKEY}" "InstallLocation" "$INSTDIR"
    IfErrors failed
    !insertmacro CommitFile "PolarDeck.exe"
    !insertmacro CommitFile "使用指南.txt"
    !insertmacro CommitFile "THIRD-PARTY.txt"
    !insertmacro CommitFile "Uninstall.exe"

    WriteRegStr HKCU "${REGKEY}" "DisplayName" "PolarDeck"
    WriteRegStr HKCU "${REGKEY}" "DisplayVersion" "${DISPLAY_VERSION}"
    WriteRegStr HKCU "${REGKEY}" "BinaryVersion" "${APP_VERSION}"
    WriteRegStr HKCU "${REGKEY}" "DisplayIcon" "$INSTDIR\PolarDeck.exe,0"
    WriteRegStr HKCU "${REGKEY}" "Publisher" "${OWNER}"
    WriteRegStr HKCU "${REGKEY}" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\"'
    WriteRegStr HKCU "${REGKEY}" "QuietUninstallString" '$\"$INSTDIR\Uninstall.exe$\" /S'
    WriteRegDWORD HKCU "${REGKEY}" "NoModify" 1
    WriteRegDWORD HKCU "${REGKEY}" "NoRepair" 1
    WriteRegDWORD HKCU "${REGKEY}" "EstimatedSize" ${SIZE_KB}
    IfErrors rollback
    Delete "$Stage\old\PolarDeck.exe"
    Delete "$Stage\old\使用指南.txt"
    Delete "$Stage\old\THIRD-PARTY.txt"
    Delete "$Stage\old\Uninstall.exe"
    !insertmacro CleanStage
    !insertmacro MakeLink "${STARTDIR}" "StartLink"
    !ifdef QA_ID
        Call CreateDesktopLink
    !endif
    ; The launch option on the Finish page needs to acquire the app's mutex.
    System::Call 'kernel32::CloseHandle(p $SetupMutex)'
    SetErrorLevel 0
    Goto done

rollback:
    !insertmacro RestoreFile "Uninstall.exe"
    !insertmacro RestoreFile "THIRD-PARTY.txt"
    !insertmacro RestoreFile "使用指南.txt"
    !insertmacro RestoreFile "PolarDeck.exe"
    ${If} $PreviousInstall == ""
        DeleteRegKey HKCU "${REGKEY}"
    ${EndIf}
failed:
    SetOutPath "$INSTDIR"
    !insertmacro CleanStage
unavailable:
    !insertmacro Fail 1603 "安装未完成。请检查文件是否被占用，并确认安装目录可写。$\r$\n$INSTDIR"
done:
SectionEnd

Section "Uninstall"
    ${If} ${FileExists} "$INSTDIR\PolarDeck.exe"
        ClearErrors
        Delete "$INSTDIR\PolarDeck.exe"
        ${If} ${Errors}
            !insertmacro Fail 32 "程序文件仍在使用中。请退出 PolarDeck 后重试。"
        ${EndIf}
    ${EndIf}
    ReadRegDWORD $0 HKCU "${REGKEY}" "StartLink"
    ${If} $0 == 1
        Delete "${STARTDIR}\PolarDeck.lnk"
    ${EndIf}
    ReadRegDWORD $0 HKCU "${REGKEY}" "DesktopLink"
    ${If} $0 == 1
        Delete "${DESKDIR}\PolarDeck.lnk"
    ${EndIf}
    Delete "$INSTDIR\使用指南.txt"
    Delete "$INSTDIR\THIRD-PARTY.txt"
    Delete "$INSTDIR\Uninstall.exe"
    DeleteRegKey HKCU "${REGKEY}"
    SetOutPath "$TEMP"
    ; Nonrecursive by design. Never touch the two data folders or other files.
    RMDir "$INSTDIR"
    SetErrorLevel 0
SectionEnd
