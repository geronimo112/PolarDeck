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
!include "LogicLib.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!include "WordFunc.nsh"

!include "FileFunc.nsh"
!include "Win\COM.nsh"
!include "StrFunc.nsh"
${StrStr}

!ifdef QA_ID
    ; Fixture-only locations and mutex. Custom paths are confined to QA_ROOT too.
    !define APPDIR "${QA_ROOT}\Programs\PolarDeck"
    !define REGKEY "Software\PolarDeck-InstallerTest-${QA_ID}"
    !define RUNKEY "${REGKEY}\TestRun"
    !define STARTDIR "${QA_ROOT}\Start Menu"
    !define DESKDIR "${QA_ROOT}\Desktop"
    !define GUARD "Local\PolarDeck.Test.${QA_ID}"
!else
    !ifdef QA_WINDOW
        !error "The headless UI entry point requires a QA fixture."
    !endif
    !define APPDIR "$LOCALAPPDATA\Programs\PolarDeck"
    !define REGKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\PolarDeck"
    !define RUNKEY "Software\Microsoft\Windows\CurrentVersion\Run"
    !define STARTDIR "$SMPROGRAMS"
    !define DESKDIR "$DESKTOP"
    !define GUARD "Local\DeviceDesk.Native.2"
!endif

Name "PolarDeck"
Caption "安装 PolarDeck"
UninstallCaption "卸载 PolarDeck"
OutFile "${OUT_FILE}"
InstallDir "${APPDIR}"
BrandingText "PolarDeck  ${RELEASE}"
SetFont /LANG=2052 "Microsoft YaHei UI" 9
LoadLanguageFile "${NSISDIR}\Contrib\Language files\SimpChinese.nlf"
Icon "${ART_DIR}\src\PolarDeck.ico"
UninstallIcon "${ART_DIR}\src\PolarDeck.ico"
AutoCloseWindow true
; Interactive requests are handled in .onInit. No stock wizard is displayed.
Page instfiles
UninstPage instfiles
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

Var SetupMutex
Var Stage
Var Backup
Var PreviousInstall
Var PreviousVersion
Var PreviousDisplay
Var PreviousSize
Var Requested
Var PathError
Var PathCode
Var Moving
Var UiProcess
Var DesktopChoice
Var LoginChoice
Var UiExitCode

; A short-lived child draws the WPF window. The installer holds the only
; installation mutex, validates requests and owns every write and rollback.
; Silent upgrades never extract or launch this window.
!macro ReportResult message
    ClearErrors
    FileOpen $9 "$PLUGINSDIR\reply.tmp" w
    FileWriteUTF16LE $9 "${message}"
    FileClose $9
    Rename "$PLUGINSDIR\reply.tmp" "$PLUGINSDIR\result.txt"
    ${If} ${Errors}
        SetErrorLevel 1603
        Quit
    ${EndIf}
!macroend

!macro WaitForClose
    System::Call 'kernel32::WaitForSingleObject(p $UiProcess, i -1)'
    System::Call 'kernel32::GetExitCodeProcess(p $UiProcess, *i .r9)'
    StrCpy $UiExitCode $9
    System::Call 'kernel32::CloseHandle(p $UiProcess)'
!macroend

!macro Fail code msg
    ${If} $UiProcess != ""
        !insertmacro ReportResult "${msg}"
        !insertmacro WaitForClose
    ${Else}
        MessageBox MB_OK|MB_ICONEXCLAMATION "${msg}" /SD IDOK
    ${EndIf}
    SetErrorLevel ${code}
    Quit
!macroend

!macro Step n
    ${If} $UiProcess != ""
        FileOpen $9 "$PLUGINSDIR\step${n}" w
        FileClose $9
        ClearErrors
    ${EndIf}
!macroend

!macro FinishWindow
    ${If} $UiProcess != ""
        !insertmacro ReportResult "OK"
        !insertmacro WaitForClose
    ${EndIf}
!macroend

!macro EnterSetup
    SetShellVarContext current
    SetRegView 64
    System::Call 'kernel32::CreateMutexW(p 0, i 0, w "${GUARD}") p .r0 ?e'
    Pop $1
    ${If} $0 == 0
    ${OrIf} $1 == 183
        !insertmacro Fail 32 "PolarDeck 或安装程序正在运行。请在主窗口按 Ctrl+Q 完全退出，关闭其他安装窗口后重试。"
    ${EndIf}
    StrCpy $SetupMutex $0
!macroend

; Both interactive and silent installs pass through the same checks. Never
; substitute another folder when a typed or registered path is invalid.
!macro CheckFolder prefix
Function ${prefix}CheckFolder
    StrCpy $PathError "请选择有效的安装文件夹，例如 D:\Apps\PolarDeck。"
    StrCpy $1 $0 2 1
    ${If} $1 != ":\"
        Return
    ${EndIf}
    StrCpy $1 $0 1 -1
    ${If} $1 == "\"
        StrCpy $0 $0 -1
    ${EndIf}
    StrLen $1 $0
    ${If} $1 < 4
        Return
    ${EndIf}
    System::Call 'kernel32::GetFullPathNameW(w r0, i ${NSIS_MAX_STRLEN}, w .r1, p 0) i.r2'
    ${If} $2 == 0
    ${OrIf} $2 >= ${NSIS_MAX_STRLEN}
    ${OrIf} $1 != $0
        Return
    ${EndIf}
    !ifdef QA_ID
        StrLen $1 "${QA_ROOT}\"
        StrCpy $2 $0 $1
        ${If} $2 != "${QA_ROOT}\"
            Return
        ${EndIf}
    !endif
    ; Leave room for the installed updater's private staging directory.
    StrLen $1 "$0\.PolarDeck-Update-00000000000000000000000000000000\PolarDeck-${RELEASE}-Setup-x64.exe"
    ${If} $1 >= 260
        StrCpy $PathError "路径太长，无法存放更新文件。请换一个层级较少的文件夹。"
        Return
    ${EndIf}
    StrCpy $1 $0
    StrCpy $4 ""
    loop:
        StrCpy $2 $1 1 -1
        ${If} $2 == "."
        ${OrIf} $2 == " "
            Return
        ${EndIf}
        System::Call 'kernel32::GetFileAttributesW(w r1) i.r2 ?e'
        Pop $3
        ${If} $2 == -1
            ${If} $3 != 2
            ${AndIf} $3 != 3
                StrCpy $PathError "无法访问此位置。请检查磁盘和文件夹权限。"
                Return
            ${EndIf}
        ${Else}
            IntOp $3 $2 & 0x410
            ${If} $3 <> 0x10
                StrCpy $PathError "请选择普通文件夹，路径中不能包含文件或目录链接。"
                Return
            ${EndIf}
            ${If} $4 == ""
                StrCpy $4 $1
            ${EndIf}
        ${EndIf}
        StrLen $2 $1
        ${If} $2 > 3
            ${GetParent} "$1" $1
            StrLen $2 $1
            ${If} $2 == 2
                StrCpy $1 "$1\"
            ${EndIf}
            ${If} $2 > 1
                Goto loop
            ${EndIf}
        ${EndIf}
    ${If} $4 != ""
        StrCpy $PathError ""
    ${EndIf}
FunctionEnd
!macroend
!insertmacro CheckFolder ""
!insertmacro CheckFolder "un."

Function CheckDestination
    StrCpy $PathCode 1603
    StrCpy $Moving 0
    StrCpy $0 $INSTDIR
    Call CheckFolder
    ${If} $PathError != ""
        Return
    ${EndIf}
    StrCpy $INSTDIR $0
    ${If} $PreviousInstall != $INSTDIR
        ${If} ${FileExists} "$INSTDIR\PolarDeck.exe"
        ${OrIf} ${FileExists} "$INSTDIR\PolarDeck.Test.exe"
        ${OrIf} ${FileExists} "$INSTDIR\Uninstall.exe"
        ${OrIf} ${FileExists} "$INSTDIR\使用指南.txt"
        ${OrIf} ${FileExists} "$INSTDIR\THIRD-PARTY.txt"
            StrCpy $PathCode 80
            StrCpy $PathError "此文件夹已有同名文件。为避免覆盖，请另选一个文件夹。"
            Return
        ${EndIf}
        ${If} $PreviousInstall != ""
            StrCpy $Moving 1
        ${EndIf}
    ${EndIf}
FunctionEnd

; Respect a shortcut that the user replaced, even if it still has our name.
; Inspect the saved target without invoking or resolving the link.
!macro IsOwnedLink dir flag home
    StrCpy $7 0
    ReadRegDWORD $6 HKCU "${REGKEY}" "${flag}"
    ${If} $6 == 1
    ${AndIf} ${FileExists} "${dir}\PolarDeck.lnk"
        !insertmacro ComHlpr_CreateInProcInstance ${CLSID_ShellLink} ${IID_IShellLink} r0 ""
        ${If} $0 P<> 0
            ${IUnknown::QueryInterface} $0 '("${IID_IPersistFile}",.r1)'
            ${If} $1 P<> 0
                ${IPersistFile::Load} $1 '("${dir}\PolarDeck.lnk",${STGM_READ}).r2'
                ${If} $2 = 0
                    ${IShellLink::GetPath} $0 '(.r3,${NSIS_MAX_STRLEN},0,0).r2'
                    ${If} $2 = 0
                    ${AndIf} $3 == "${home}\PolarDeck.exe"
                        StrCpy $7 1
                    ${EndIf}
                ${EndIf}
                ${IUnknown::Release} $1 ""
            ${EndIf}
            ${IUnknown::Release} $0 ""
        ${EndIf}
    ${EndIf}
!macroend

; The UI and backend use separate files for input, confirmation and result.
; Each request is written to a temporary file and renamed before processing.
!macro WindowHost prefix mode
Function ${prefix}ShowWindow
    InitPluginsDir
    ClearErrors
    File "/oname=$PLUGINSDIR\PolarDeck.SetupUI.exe" "${UI_FILE}"
    IfErrors unavailable
    StrCpy $5 0
    !if "${mode}" == "install"
        ${If} ${FileExists} "${DESKDIR}\PolarDeck.lnk"
            !insertmacro IsOwnedLink "${DESKDIR}" "DesktopLink" "$PreviousInstall"
            StrCpy $5 2
            ${If} $7 == 1
                StrCpy $5 1
            ${EndIf}
        ${EndIf}
    !endif
    ReadRegStr $6 HKCU "${RUNKEY}" "PolarDeck"
    ${If} $6 == ""
        StrCpy $6 0
    ${ElseIf} $6 == '$\"$PreviousInstall\PolarDeck.exe$\" --login'
        StrCpy $6 1
    ${Else}
        StrCpy $6 2
    ${EndIf}
    System::Call 'kernel32::GetCurrentProcessId() i.r0'
    ClearErrors
    FileOpen $8 "$PLUGINSDIR\info.txt" w
    FileWriteUTF16LE $8 "$0$\r$\n${mode}$\r$\n$INSTDIR$\r$\n${APPDIR}$\r$\n$PreviousInstall$\r$\n${SIZE_KB}$\r$\n${RELEASE}$\r$\n$5$\r$\n$6"
    FileClose $8
    IfErrors unavailable
    ; Native handle ownership lets Cancel or an abnormal UI exit release the
    ; mutex immediately. Never find a process by title, PID file or window.
    !if ${NSIS_PTR_SIZE} == 4
        StrCpy $5 68
    !else
        StrCpy $5 104
    !endif
    System::Call 'kernel32::GlobalAlloc(i 0x40, p r5) p.r0'
    ${If} $0 P= 0
        Goto unavailable
    ${EndIf}
    System::Call '*$0(i r5)'
    System::Call '*(p 0,p 0,i 0,i 0) p.r1'
    System::Call 'kernel32::CreateProcessW(w "$PLUGINSDIR\PolarDeck.SetupUI.exe", p 0, p 0, p 0, i 0, i 0, p 0, w "$PLUGINSDIR", p r0, p r1) i.r2'
    System::Call 'kernel32::GlobalFree(p r0)'
    System::Call '*$1(p .r3,p .r4)'
    System::Free $1
    ${If} $2 == 0
        Goto unavailable
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r4)'
    StrCpy $UiProcess $3

    waitForRequest:
        System::Call 'kernel32::WaitForSingleObject(p $UiProcess, i 90) i.r0'
        ${If} $0 != 258
            !insertmacro WaitForClose
            StrCpy $UiProcess ""
            ${If} $UiExitCode == 0
                SetErrorLevel 1602
                Quit
            ${EndIf}
            Goto unavailable
        ${EndIf}
        IfFileExists "$PLUGINSDIR\request.txt" 0 waitForRequest
        ClearErrors
        FileOpen $8 "$PLUGINSDIR\request.txt" r
        FileReadUTF16LE $8 $0
        FileClose $8
        IfErrors waitForRequest
        Delete "$PLUGINSDIR\request.txt"
        !if "${mode}" == "install"
            StrCpy $DesktopChoice $0 1
            StrCpy $LoginChoice $0 1 1
            StrCpy $1 $0 "" 2
            StrCpy $INSTDIR $1
            ${If} $INSTDIR != $1
                StrCpy $PathError "安装路径包含无效字符，请检查输入。"
            ${Else}
                Call CheckDestination
            ${EndIf}
            ${If} $PathError == ""
                ClearErrors
                GetTempFileName $0 "$4"
                ${If} ${Errors}
                    StrCpy $PathError "当前用户无法写入此位置。请选择有写入权限的文件夹。"
                ${Else}
                    Delete "$0"
                ${EndIf}
            ${EndIf}
            ${If} $PathError != ""
                !insertmacro ReportResult "?$PathError"
                Goto waitForRequest
            ${EndIf}
        !else
            ; Uninstall always uses the validated registered location.
            StrCpy $1 $0 "" 2
            ${If} $1 != $INSTDIR
                !insertmacro Fail 1603 "卸载位置与安装记录不符。"
            ${EndIf}
        !endif
        SetSilent silent
        Return
    unavailable:
    !insertmacro Fail 1603 "无法打开安装界面。请检查临时文件夹权限及 .NET Framework 4.8 后重试。"
FunctionEnd
!macroend
!insertmacro WindowHost "" "install"
!insertmacro WindowHost "un." "remove"

Function .onInit
    StrCpy $DesktopChoice "-"
    StrCpy $LoginChoice "-"
    ${IfNot} ${RunningX64}
    ${OrIfNot} ${AtLeastWin10}
        !insertmacro Fail 1633 "请在 64 位 Windows 10 或 Windows 11 上安装 PolarDeck。"
    ${EndIf}
    !insertmacro EnterSetup
    ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
    ${If} $0 < 528040
        !insertmacro Fail 1603 "请先安装 .NET Framework 4.8 或更高版本，再运行安装程序。"
    ${EndIf}
    ; NSIS may silently fall back to InstallDir for an invalid /D override.
    ; Check the original final argument independently before trusting the result.
    System::Call 'kernel32::GetCommandLineW() w.r0'
    ${StrStr} $Requested $0 " /D="
    ${If} $Requested != ""
        StrCpy $0 $Requested "" 4
        Call CheckFolder
        ${If} $PathError != ""
        ${OrIf} $0 != $INSTDIR
            !insertmacro Fail 1603 "安装路径无效。请输入完整的文件夹路径。"
        ${EndIf}
    ${EndIf}

    ReadRegStr $PreviousInstall HKCU "${REGKEY}" "InstallLocation"
    ${If} $PreviousInstall != ""
        StrCpy $0 $PreviousInstall
        Call CheckFolder
        ReadRegStr $1 HKCU "${REGKEY}" "UninstallString"
        ${If} $PathError != ""
        ${OrIf} $0 != $PreviousInstall
        ${OrIf} $1 != '$\"$PreviousInstall\Uninstall.exe$\"'
            !insertmacro Fail 1603 "原安装位置与记录不符。请先检查安装记录和磁盘连接。"
        ${EndIf}
        ReadRegStr $PreviousVersion HKCU "${REGKEY}" "BinaryVersion"
        ReadRegStr $PreviousDisplay HKCU "${REGKEY}" "DisplayVersion"
        ReadRegDWORD $PreviousSize HKCU "${REGKEY}" "EstimatedSize"
        ${If} $PreviousVersion != ""
            ${VersionCompare} "$PreviousVersion" "${APP_VERSION}" $1
            ${If} $1 == 1
                !insertmacro Fail 1638 "本机的 PolarDeck 版本更高，无需安装此版本。"
            ${EndIf}
        ${EndIf}
        ; The signed updater passes /S only, so it always stays in place.
        ${If} $Requested == ""
            StrCpy $INSTDIR $PreviousInstall
        ${EndIf}

    ${EndIf}
    !ifndef QA_WINDOW
        IfSilent +2
    !endif
    Call ShowWindow
FunctionEnd

Function un.onInit
    !insertmacro EnterSetup
    StrCpy $0 $INSTDIR
    Call un.CheckFolder
    ReadRegStr $1 HKCU "${REGKEY}" "InstallLocation"
    ReadRegStr $2 HKCU "${REGKEY}" "UninstallString"
    ${If} $PathError != ""
    ${OrIf} $0 != $INSTDIR
    ${OrIf} $1 != $INSTDIR
    ${OrIf} $2 != '$\"$INSTDIR\Uninstall.exe$\"'
        !insertmacro Fail 1603 "卸载程序的位置与安装记录不符。请在 Windows 的「已安装的应用」中卸载 PolarDeck。"
    ${EndIf}
    !ifndef QA_WINDOW
        IfSilent +2
    !endif
    Call un.ShowWindow
FunctionEnd

!macro MakeLink dir owned
    StrCpy $7 0
    ${If} $Moving == 1
        !insertmacro IsOwnedLink "${dir}" "${owned}" "$PreviousInstall"
    ${EndIf}
    ${If} $7 == 1
    ${OrIfNot} ${FileExists} "${dir}\PolarDeck.lnk"
        CreateDirectory "${dir}"
        SetOutPath "$INSTDIR"
        ClearErrors
        CreateShortCut "${dir}\PolarDeck.lnk" "$INSTDIR\PolarDeck.exe" "" "$INSTDIR\PolarDeck.exe" 0 SW_SHOWNORMAL "" "PolarDeck · 外设控制台"
        ${IfNot} ${Errors}
            WriteRegDWORD HKCU "${REGKEY}" "${owned}" 1
        ${EndIf}
    ${EndIf}
!macroend

Function CreateDesktopLink
    !insertmacro MakeLink "${DESKDIR}" "DesktopLink"
FunctionEnd

!macro RegisterApp folder display binary size
    WriteRegStr HKCU "${REGKEY}" "InstallLocation" "${folder}"
    WriteRegStr HKCU "${REGKEY}" "DisplayName" "PolarDeck"
    WriteRegStr HKCU "${REGKEY}" "DisplayVersion" "${display}"
    WriteRegStr HKCU "${REGKEY}" "BinaryVersion" "${binary}"
    WriteRegStr HKCU "${REGKEY}" "DisplayIcon" "${folder}\PolarDeck.exe,0"
    WriteRegStr HKCU "${REGKEY}" "Publisher" "${OWNER}"
    WriteRegStr HKCU "${REGKEY}" "UninstallString" '$\"${folder}\Uninstall.exe$\"'
    WriteRegStr HKCU "${REGKEY}" "QuietUninstallString" '$\"${folder}\Uninstall.exe$\" /S'
    WriteRegDWORD HKCU "${REGKEY}" "NoModify" 1
    WriteRegDWORD HKCU "${REGKEY}" "NoRepair" 1
    WriteRegDWORD HKCU "${REGKEY}" "EstimatedSize" ${size}
!macroend

; Each rename stays on one volume. A move keeps a backup in the previous
; directory until all four files and the new registration are committed.
!macro CommitFile item
    ClearErrors
    ${If} $PreviousInstall != ""
        ${If} ${FileExists} "$PreviousInstall\${item}"
            Rename "$PreviousInstall\${item}" "$Backup\${item}"
            IfErrors rollback
        ${EndIf}
    ${EndIf}
    Rename "$Stage\${item}" "$INSTDIR\${item}"
    IfErrors rollback
!macroend

!macro RestoreFile item
    ${IfNot} ${FileExists} "$Stage\${item}"
        Delete "$INSTDIR\${item}"
    ${EndIf}
    ${If} $PreviousInstall != ""
        ${If} ${FileExists} "$Backup\${item}"
            Rename "$Backup\${item}" "$PreviousInstall\${item}"
        ${EndIf}
    ${EndIf}
!macroend

!macro CleanStage
    Delete "$Stage\PolarDeck.exe"
    Delete "$Stage\使用指南.txt"
    Delete "$Stage\THIRD-PARTY.txt"
    Delete "$Stage\Uninstall.exe"
    RMDir "$Stage"
    ${If} $Backup != ""
        RMDir "$Backup"
    ${EndIf}
!macroend

Section "PolarDeck"
    ; Recheck after the interactive page, and also when /S skips all pages.
    Call CheckDestination
    ${If} $PathError != ""
        !insertmacro Fail $PathCode "$PathError$\r$\n$INSTDIR"
    ${EndIf}
    StrCpy $Backup ""
    !insertmacro Step 2
    ClearErrors
    CreateDirectory "$INSTDIR"
    IfErrors unavailable
    GetTempFileName $Stage "$INSTDIR"
    IfErrors unavailable
    Delete "$Stage"
    IfErrors unavailable
    CreateDirectory "$Stage"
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
    ${If} $PreviousInstall != ""
        GetTempFileName $Backup "$PreviousInstall"
        IfErrors failed
        Delete "$Backup"
        IfErrors failed
        CreateDirectory "$Backup"
        IfErrors failed
        WriteRegStr HKCU "${REGKEY}" "InstallLocation" "$PreviousInstall"
        IfErrors failed
    ${Else}
        WriteRegStr HKCU "${REGKEY}" "InstallLocation" "$INSTDIR"
        IfErrors failed
    ${EndIf}
    !insertmacro Step 3
    !insertmacro CommitFile "PolarDeck.exe"
    !insertmacro CommitFile "使用指南.txt"
    !insertmacro CommitFile "THIRD-PARTY.txt"
    !insertmacro CommitFile "Uninstall.exe"
    ClearErrors
    !insertmacro RegisterApp "$INSTDIR" "${DISPLAY_VERSION}" "${APP_VERSION}" "${SIZE_KB}"
    IfErrors rollback
    ; Preserve entries for other builds and only change the exact owned path.
    ReadRegStr $0 HKCU "${RUNKEY}" "PolarDeck"
    ClearErrors
    ${If} $PreviousInstall != ""
    ${AndIf} $0 == '$\"$PreviousInstall\PolarDeck.exe$\" --login'
        ${If} $LoginChoice == 0
            DeleteRegValue HKCU "${RUNKEY}" "PolarDeck"
        ${ElseIf} $Moving == 1
            WriteRegStr HKCU "${RUNKEY}" "PolarDeck" '$\"$INSTDIR\PolarDeck.exe$\" --login'
        ${EndIf}
    ${ElseIf} $0 == ""
    ${AndIf} $LoginChoice == 1
        WriteRegStr HKCU "${RUNKEY}" "PolarDeck" '$\"$INSTDIR\PolarDeck.exe$\" --login'
    ${EndIf}
    IfErrors rollback
    !insertmacro Step 4
    ${If} $Backup != ""
        Delete "$Backup\PolarDeck.exe"
        Delete "$Backup\使用指南.txt"
        Delete "$Backup\THIRD-PARTY.txt"
        Delete "$Backup\Uninstall.exe"
    ${EndIf}
    !insertmacro CleanStage
    !insertmacro MakeLink "${STARTDIR}" "StartLink"
    ${If} $DesktopChoice == 0
        !insertmacro IsOwnedLink "${DESKDIR}" "DesktopLink" "$PreviousInstall"
        ${If} $7 == 1
            Delete "${DESKDIR}\PolarDeck.lnk"
            DeleteRegValue HKCU "${REGKEY}" "DesktopLink"
        ${EndIf}
    ${ElseIf} $DesktopChoice == 1
        Call CreateDesktopLink
    ${ElseIf} $Moving == 1
        !insertmacro IsOwnedLink "${DESKDIR}" "DesktopLink" "$PreviousInstall"
        ${If} $7 == 1
            Call CreateDesktopLink
        ${EndIf}
    ${EndIf}
    ${If} $Moving == 1
        RMDir "$PreviousInstall"
    ${EndIf}
    !ifdef QA_ID
        ${If} $UiProcess == ""
            Call CreateDesktopLink
        ${EndIf}
    !endif
    !insertmacro FinishWindow
    System::Call 'kernel32::CloseHandle(p $SetupMutex)'
    !ifndef QA_ID
        ${If} $UiExitCode == 10
            SetOutPath "$INSTDIR"
            Exec '$\"$INSTDIR\PolarDeck.exe$\"'
        ${EndIf}
    !endif
    SetErrorLevel 0
    Goto done

rollback:
    !insertmacro RestoreFile "Uninstall.exe"
    !insertmacro RestoreFile "THIRD-PARTY.txt"
    !insertmacro RestoreFile "使用指南.txt"
    !insertmacro RestoreFile "PolarDeck.exe"
    ${If} $PreviousInstall == ""
        DeleteRegKey HKCU "${REGKEY}"
    ${Else}
        !insertmacro RegisterApp "$PreviousInstall" "$PreviousDisplay" "$PreviousVersion" "$PreviousSize"
    ${EndIf}
failed:
    SetOutPath "$INSTDIR"
    !insertmacro CleanStage
unavailable:
    !insertmacro Fail 1603 "安装未完成。请关闭正在使用程序文件的应用，并检查文件夹的写入权限。$\r$\n$INSTDIR"
done:
SectionEnd

Section "Uninstall"
    !insertmacro Step 2
    ${If} ${FileExists} "$INSTDIR\PolarDeck.exe"
        ClearErrors
        Delete "$INSTDIR\PolarDeck.exe"
        ${If} ${Errors}
            !insertmacro Fail 32 "程序文件仍在使用中。请完全退出 PolarDeck 后重试。"
        ${EndIf}
    ${EndIf}
    !insertmacro IsOwnedLink "${STARTDIR}" "StartLink" "$INSTDIR"
    ${If} $7 == 1
        Delete "${STARTDIR}\PolarDeck.lnk"
    ${EndIf}
    !insertmacro IsOwnedLink "${DESKDIR}" "DesktopLink" "$INSTDIR"
    ${If} $7 == 1
        Delete "${DESKDIR}\PolarDeck.lnk"
    ${EndIf}
    Delete "$INSTDIR\使用指南.txt"
    Delete "$INSTDIR\THIRD-PARTY.txt"
    Delete "$INSTDIR\Uninstall.exe"
    ReadRegStr $0 HKCU "${RUNKEY}" "PolarDeck"
    ${If} $0 == '$\"$INSTDIR\PolarDeck.exe$\" --login'
        DeleteRegValue HKCU "${RUNKEY}" "PolarDeck"
    ${EndIf}
    DeleteRegKey HKCU "${REGKEY}"
    SetOutPath "$TEMP"
    ; Nonrecursive by design. Never touch the two data folders or other files.
    RMDir "$INSTDIR"
    !insertmacro FinishWindow
    SetErrorLevel 0
SectionEnd
