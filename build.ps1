param(
    [switch]$Test,[switch]$Icon,[switch]$Portable,[switch]$LocalTest,
    [switch]$CheckConnected,[switch]$CheckSilentMixer,
    [string]$OutputDirectory
)
$ErrorActionPreference='Stop'
if ($LocalTest) { $Portable=$true }
if (!$OutputDirectory) {
    $flavor=if ($LocalTest) {'preview'} elseif ($Portable) {'portable'} else {'installed'}
    $OutputDirectory=Join-Path $PSScriptRoot "out\$flavor"
}
$OutputDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
[void][IO.Directory]::CreateDirectory($OutputDirectory)
$binary=if ($LocalTest) {'PolarDeck.Test.exe'} else {'PolarDeck.exe'}
$program=Join-Path $OutputDirectory $binary
Push-Location -LiteralPath $PSScriptRoot
try {
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$csc = "$fx\csc.exe"
if (!(Test-Path -LiteralPath $csc)) {throw 'Windows x64 and .NET Framework 4.8 are required.'}
$updateRef=@("/r:$fx\System.Web.Extensions.dll","/r:$fx\System.IO.Compression.dll")
$ref=@("/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\UIAutomationTypes.dll","/r:$fx\WPF\UIAutomationProvider.dll","/r:$fx\System.Xaml.dll")
$opts=@('/nologo','/optimize+','/warn:4','/platform:x64','/unsafe+','/codepage:65001','/utf8output','/resource:src\tables.txt,tables.txt','/resource:src\Theme.xaml,Theme.xaml','/resource:src\NT1-black.png,NT1.png',
    '/resource:src\BlackShark.png,BlackShark.png','/resource:src\Duckbill.png,Duckbill.png','/resource:src\Made68.png,Made68.png',
    '/resource:src\ClearBar.png,ClearBar.png','/resource:src\Aurora.png,Aurora.png')
$opts+=$updateRef
$opts+='/resource:THIRD-PARTY.txt,THIRD-PARTY.txt'
if ($LocalTest) {$opts+='/resource:docs\本地测试指南.txt,guide.txt'}
else {$opts+='/resource:使用指南.txt,guide.txt'}
if ($Portable) {$opts+='/define:PORTABLE'}
if ($LocalTest) {$opts+='/define:LOCAL_TEST'}
$opts+=@(Get-ChildItem -LiteralPath src\models -File -Filter '*.png'|ForEach-Object {"/resource:src\models\$($_.Name),$($_.Name)"})

if ($Icon -or !(Test-Path -LiteralPath src\PolarDeck.ico)) {
    $iconTool = Join-Path $env:TEMP ("PolarDeck-Icon-"+[guid]::NewGuid().ToString('N')+".exe")
    try {
        & $csc @opts @ref /out:$iconTool src\Artwork.cs src\ReleaseInfo.cs tests\Icon.cs
        if ($LASTEXITCODE -ne 0) {throw 'Icon tool build failed'}
        [void][IO.Directory]::CreateDirectory("$PSScriptRoot\packaging")
        & $iconTool "$PSScriptRoot\src\PolarDeck.ico" "$PSScriptRoot\packaging\PolarDeck.png"
        if ($LASTEXITCODE -ne 0) {throw 'Icon build failed'}
    } finally {
        if (Test-Path -LiteralPath $iconTool) {Remove-Item -LiteralPath $iconTool}
    }
}
& $csc @opts @ref /target:winexe /win32manifest:src\app.manifest /win32icon:src\PolarDeck.ico "/out:$program" src\*.cs
if ($LASTEXITCODE -ne 0) {throw 'Build failed'}
$meta=[Diagnostics.FileVersionInfo]::GetVersionInfo($program)
$manifest=[xml][IO.File]::ReadAllText((Join-Path $PSScriptRoot 'src\app.manifest'))
if ($meta.FileVersion -ne $manifest.assembly.assemblyIdentity.version -or $meta.ProductName -ne $manifest.assembly.assemblyIdentity.name) {throw 'ReleaseInfo and app.manifest disagree.'}
Get-Item -LiteralPath $program | Select-Object FullName,Length
if ($Test) {
    $run = Join-Path $env:TEMP ("PolarDeck-Tests-"+[guid]::NewGuid().ToString('N')+".exe")
    try {
        & $csc @opts @ref /win32manifest:src\app.manifest /resource:docs\devices.json,device-index.json /main:Tests /out:$run src\*.cs tests\*Tests.cs tests\DeviceFakes.cs
        if ($LASTEXITCODE -ne 0) {throw 'Test build failed'}
        & $run
        if ($LASTEXITCODE -ne 0) {throw 'Tests failed'}
    } finally {
        if (Test-Path -LiteralPath $run) {Remove-Item -LiteralPath $run}
    }
}
if ($CheckSilentMixer) {
    $probe = Join-Path $env:TEMP ("PolarDeck-SilentMixer-"+[guid]::NewGuid().ToString('N')+".exe")
    try {
        & $csc @opts @ref /main:NT1Desk.SilentMixer /out:$probe src\*.cs tests\SilentMixer.cs
        if ($LASTEXITCODE -ne 0) {throw 'Silent mixer test build failed'}
        & $probe
        if ($LASTEXITCODE -ne 0) {throw 'Silent mixer test failed'}
    } finally {
        if (Test-Path -LiteralPath $probe) {Remove-Item -LiteralPath $probe}
    }
}
if ($CheckConnected) {
    $smoke = Join-Path $env:TEMP ("PolarDeck-ReadOnly-"+[guid]::NewGuid().ToString('N')+".exe")
    try {
        & $csc @opts @ref /main:HubSmoke /out:$smoke tests\Smoke.cs
        if ($LASTEXITCODE -ne 0) {throw 'Integration test build failed'}
        & $smoke $program
        if ($LASTEXITCODE -ne 0) {throw 'Connected device check failed'}
    } finally {
        if (Test-Path -LiteralPath $smoke) {Remove-Item -LiteralPath $smoke}
    }
}
} finally { Pop-Location }
