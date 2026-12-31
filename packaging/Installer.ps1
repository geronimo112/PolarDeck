# Shared by the release build and the isolated lifecycle test.
function Get-PolarDeckCompiler([string]$Path) {
    if ($Path) { return (Get-Item -LiteralPath $Path -ErrorAction Stop).FullName }
    $found=Get-Command -Name 'makensis.exe' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($found) {return $found.Source}
    foreach ($root in @([Environment]::GetFolderPath('ProgramFilesX86'),[Environment]::GetFolderPath('ProgramFiles'))) {
        if ($root -and (Test-Path -LiteralPath "$root\NSIS\makensis.exe" -PathType Leaf)) {return "$root\NSIS\makensis.exe"}
    }
    throw 'NSIS 3 is required to package PolarDeck. Pass -MakeNSIS with the path to makensis.exe.'
}

function New-PolarDeckWindow([string]$Source,[string]$Destination,[switch]$Check) {
    $fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $window=@('/nologo','/optimize+','/platform:x64','/codepage:65001','/utf8output','/warnaserror+',
        "/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll",
        "/r:$fx\WPF\UIAutomationTypes.dll","/r:$fx\System.Xaml.dll",
        "/resource:$Source\packaging\SetupWindow.xaml,SetupWindow.xaml","/resource:$Source\src\Aurora.png,Aurora.png",
        "/win32manifest:$Source\src\app.manifest","/win32icon:$Source\src\PolarDeck.ico","/out:$Destination",
        '/target:winexe')
    if ($Check) {$window+=@('/main:SetupWindowTests',"$Source\packaging\Test-SetupWindow.cs")}
    $window+=@("$Source\src\Artwork.cs","$Source\packaging\SetupWindow.cs")
    & "$fx\csc.exe" @window
    if ($LASTEXITCODE -ne 0) {throw 'Could not compile the setup window.'}
}

function New-PolarDeckInstaller {
    param(
        [Parameter(Mandatory)][string]$Compiler,
        [Parameter(Mandatory)][string]$Source,
        [Parameter(Mandatory)][string]$Payload,
        [Parameter(Mandatory)][string]$Destination,
        [string]$FixtureId,
        [switch]$CheckWindow
    )
    $program=Join-Path $Payload 'PolarDeck.exe'
    $info=[Diagnostics.FileVersionInfo]::GetVersionInfo($program)
    if ($info.ProductName -cne 'PolarDeck' -or $info.FileDescription -cne 'PolarDeck · 安装版') {
        throw 'The installer requires the installed build.'
    }
    $releaseFile=[IO.File]::ReadAllText((Join-Path $Source 'src\ReleaseInfo.cs'))
    $display=[regex]::Match($releaseFile,'const string DisplayVersion\s*=\s*"([^"]+)"').Groups[1].Value
    if (!$display -or !$info.CompanyName -or !$info.ProductVersion) {throw 'Missing release metadata.'}
    $payloadBytes=(Get-ChildItem -LiteralPath $Payload -File | Measure-Object Length -Sum).Sum
    $flags=@('/V2','/WX','/INPUTCHARSET','UTF8',"/DOUT_FILE=$Destination","/DART_DIR=$Source",
        "/DPAYLOAD=$Payload","/DDISPLAY_VERSION=$display","/DOWNER=$($info.CompanyName)",
        "/DAPP_VERSION=$($info.FileVersion)","/DRELEASE=$($info.ProductVersion)",
        "/DCOPYRIGHT=$($info.LegalCopyright)")
    if ($FixtureId) {
        if ($FixtureId -cnotmatch '^[0-9a-f]{32}$') {throw 'Bad fixture ID.'}
        $sandbox=Join-Path ([IO.Path]::GetTempPath()) "PolarDeck-QA-$FixtureId"
        if (!(Test-Path -LiteralPath $sandbox -PathType Container) -or
            [IO.Path]::GetFullPath($Destination) -ne (Join-Path $sandbox 'Fixture.exe')) {throw 'Invalid fixture location.'}
        $flags+=@("/DQA_ID=$FixtureId","/DQA_ROOT=$sandbox")
        if ($CheckWindow) {$flags+='/DQA_WINDOW'}
    } elseif ($CheckWindow) {throw 'UI tests require an isolated fixture.'}
    $windowFile=Join-Path ([IO.Path]::GetTempPath()) ('PolarDeck-Window-'+[guid]::NewGuid().ToString('N')+'.exe')
    try {
        New-PolarDeckWindow $Source $windowFile -Check:$CheckWindow
        # The uninstaller also contains the window and its image. Account for
        # those bytes before compression plus the native stub and shortcuts.
        $size=[Math]::Ceiling(($payloadBytes+(Get-Item -LiteralPath $windowFile).Length)/1024)+248
        $flags+=@("/DUI_FILE=$windowFile","/DSIZE_KB=$size")
        & $Compiler @flags "$Source\packaging\PolarDeck.nsi"
        if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $Destination -PathType Leaf)) {throw "NSIS failed ($LASTEXITCODE)."}
    } finally {
        if (Test-Path -LiteralPath $windowFile) {Remove-Item -LiteralPath $windowFile}
    }
    $setup=[Diagnostics.FileVersionInfo]::GetVersionInfo($Destination)
    foreach ($key in @('CompanyName','ProductName','FileVersion','ProductVersion','LegalCopyright')) {
        if ($setup.$key -cne $info.$key) {throw "Unexpected installer metadata for $key."}
    }
}
