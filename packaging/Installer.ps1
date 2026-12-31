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

function New-PolarDeckInstaller {
    param(
        [Parameter(Mandatory)][string]$Compiler,
        [Parameter(Mandatory)][string]$Source,
        [Parameter(Mandatory)][string]$Payload,
        [Parameter(Mandatory)][string]$Destination,
        [string]$FixtureId
    )
    $program=Join-Path $Payload 'PolarDeck.exe'
    $info=[Diagnostics.FileVersionInfo]::GetVersionInfo($program)
    if ($info.ProductName -cne 'PolarDeck' -or $info.FileDescription -cne 'PolarDeck · 安装版') {
        throw 'The installer requires the installed build.'
    }
    $releaseFile=[IO.File]::ReadAllText((Join-Path $Source 'src\ReleaseInfo.cs'))
    $display=[regex]::Match($releaseFile,'const string DisplayVersion\s*=\s*"([^"]+)"').Groups[1].Value
    if (!$display -or !$info.CompanyName -or !$info.ProductVersion) {throw 'Missing release metadata.'}
    $size=[Math]::Ceiling((Get-ChildItem -LiteralPath $Payload -File | Measure-Object Length -Sum).Sum/1024)+248
    $flags=@('/V2','/WX','/INPUTCHARSET','UTF8',"/DOUT_FILE=$Destination","/DART_DIR=$Source",
        "/DPAYLOAD=$Payload","/DDISPLAY_VERSION=$display","/DOWNER=$($info.CompanyName)",
        "/DAPP_VERSION=$($info.FileVersion)","/DRELEASE=$($info.ProductVersion)","/DSIZE_KB=$size",
        "/DCOPYRIGHT=$($info.LegalCopyright)")
    if ($FixtureId) {
        if ($FixtureId -cnotmatch '^[0-9a-f]{32}$') {throw 'Bad fixture ID.'}
        $sandbox=Join-Path ([IO.Path]::GetTempPath()) "PolarDeck-QA-$FixtureId"
        if (!(Test-Path -LiteralPath $sandbox -PathType Container) -or
            [IO.Path]::GetFullPath($Destination) -ne (Join-Path $sandbox 'Fixture.exe')) {throw 'Invalid fixture location.'}
        $flags+=@("/DQA_ID=$FixtureId","/DQA_ROOT=$sandbox")
    }
    & $Compiler @flags "$Source\packaging\PolarDeck.nsi"
    if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $Destination -PathType Leaf)) {throw "NSIS failed ($LASTEXITCODE)."}
    $setup=[Diagnostics.FileVersionInfo]::GetVersionInfo($Destination)
    foreach ($key in @('CompanyName','ProductName','FileVersion','ProductVersion','LegalCopyright')) {
        if ($setup.$key -cne $info.$key) {throw "Unexpected installer metadata for $key."}
    }
}
