# Build a clean release from an explicit source set, then test an extraction of that source ZIP.
param(
    [string]$MakeNSIS,
    [string]$OutputDirectory,
    [switch]$VerifyInstaller
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
. "$PSScriptRoot\packaging\Installer.ps1"
$compiler=Get-PolarDeckCompiler $MakeNSIS
$releaseText=[IO.File]::ReadAllText("$PSScriptRoot\src\ReleaseInfo.cs")
$version=[regex]::Match($releaseText,'const string Version\s*=\s*"([^"]+)"').Groups[1].Value
if ($version -notmatch '^\d+\.\d+\.\d+(-[a-z0-9.]+)?$') {throw 'Invalid release version.'}
$name="PolarDeck-$version"
if (!$OutputDirectory) {$OutputDirectory=Join-Path $PSScriptRoot "发布\$name"}
$OutputDirectory=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if (Test-Path -LiteralPath $OutputDirectory) {throw 'The release directory exists. Use a new -OutputDirectory to preserve existing releases and portable data.'}

function Copy-ReleaseFiles([string]$from,[string]$to,[string[]]$files) {
    foreach ($relative in $files) {
        $sourcePath=Join-Path $from $relative
        $targetPath=Join-Path $to $relative
        $item=Get-Item -LiteralPath $sourcePath -Force
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw "Unexpected source item $relative"}
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($targetPath))
        Copy-Item -LiteralPath $sourcePath -Destination $targetPath
    }
}
function Test-SourceTree([string]$base,[string[]]$list) {
    foreach ($relative in $list) {
        if ($relative -notmatch '\.(md|cs|xaml|ps1|manifest|txt|json|nsi)$') {continue}
        $file=Join-Path $base $relative
        $body=[IO.File]::ReadAllText($file)
        if ($body -match '(?i)[a-z]:[\\/]users[\\/]|codex[-]clipboard-|-----BEGIN [A-Z ]*PRIVATE KEY-----') {
            throw "Review local paths or private content in $relative"
        }
        if ($relative -notmatch '\.md$') {continue}
        foreach ($m in [regex]::Matches($body,'\]\((?!https?://|#)([^)#]+)(?:#[^)]*)?\)')) {
            $path=[Uri]::UnescapeDataString($m.Groups[1].Value)
            $target=[IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetDirectoryName($file)) $path))
            if (!$target.StartsWith($base+'\',[StringComparison]::OrdinalIgnoreCase) -or !(Test-Path -LiteralPath $target -PathType Leaf)) {
                throw "Broken relative link in $relative -> $path"
            }
        }
    }
    foreach ($doc in @('README.md','使用指南.txt','AGENTS.md','docs/devices.json')) {
        if (![IO.File]::ReadAllText((Join-Path $base $doc)).Contains($version)) {throw "Update release version in $doc"}
    }
}
function Compress-VerifiedTree([string]$tree,[string[]]$list,[string]$zip,[string]$extract) {
    [IO.Compression.ZipFile]::CreateFromDirectory($tree,$zip,[IO.Compression.CompressionLevel]::Optimal,$false,[Text.Encoding]::UTF8)
    $reader=[IO.Compression.ZipFile]::OpenRead($zip)
    try {
        if ($reader.Entries.Count -ne $list.Count) {throw 'Archive file count mismatch.'}
        foreach ($entry in $reader.Entries) {
            $path=$entry.FullName.Replace('\','/')
            if ($path -cnotin $list -or $path -match '(^/|\.\.|:|\.nt1$|\.desk$|\.dll$|\.log$|(^|/)(Data|Components)/)') {
                throw "Unexpected archive entry $path"
            }
        }
    } finally {$reader.Dispose()}
    [IO.Compression.ZipFile]::ExtractToDirectory($zip,$extract)
    foreach ($file in $list) {
        if ((Get-FileHash -LiteralPath "$tree\$file").Hash -ne (Get-FileHash -LiteralPath "$extract\$file").Hash) {
            throw "ZIP round trip failed for $file"
        }
    }
    Write-Host "PASS $([IO.Path]::GetFileName($zip)) - $($list.Count) files, verified extraction and hashes"
}

$temp=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$tag="PolarDeck-Pack-"+[guid]::NewGuid().ToString('N')
$work=Join-Path $temp $tag
$archive="$work\delivery"
$source="$work\source"
$blueprint="$work\staged-source"
$portable="$work\portable"
$installed="$work\installed"
$binaryFiles=@('PolarDeck.exe','使用指南.txt','THIRD-PARTY.txt')
$zSource="$name-Source.zip"
$zPortable="$name-Portable-x64.zip"
$exeSetup="$name-Setup-x64.exe"
$files=@($zPortable,$exeSetup,$zSource)
[void][IO.Directory]::CreateDirectory($archive)
try {
    $sourceFiles=@(
        '.gitignore','.gitattributes','README.md','AGENTS.md','使用指南.txt','使用说明.md','麦克风使用说明.md','THIRD-PARTY.txt',
        'build.ps1','package.ps1','research/设备适配与验证.md','research/键盘产品图.md',
        'docs/devices.json','docs/开发指南.md','docs/本地测试指南.txt','docs/测试进度.md',
        'packaging/Installer.ps1','packaging/Test-Installer.ps1','packaging/Test-Update.ps1','packaging/Sign-Update.ps1',
        'packaging/PolarDeck.nsi','packaging/CheckBinary.cs',
        'packaging/SetupWindow.cs','packaging/SetupWindow.xaml','packaging/Test-SetupWindow.cs',
        'packaging/PolarDeck.png',
        'src/Theme.xaml','src/app.manifest','src/tables.txt','src/PolarDeck.ico','src/Aurora.png',
        'src/NT1-black.png','src/Duckbill.png','src/BlackShark.png','src/Made68.png','src/ClearBar.png'
    )
    foreach ($folder in @('src','tests','src/models','预览')) {
        $filter=if ($folder -in @('src','tests')) {'*.cs'} else {'*.png'}
        $sourceFiles+=@(Get-ChildItem -LiteralPath "$PSScriptRoot\$folder" -File -Filter $filter |
            Sort-Object Name | ForEach-Object {"$folder/$($_.Name)"})
    }
    Copy-ReleaseFiles $PSScriptRoot $blueprint $sourceFiles
    Test-SourceTree $blueprint $sourceFiles
    Compress-VerifiedTree $blueprint $sourceFiles "$archive\$zSource" $source
    & "$source\build.ps1" -Icon -Test -OutputDirectory $installed
    & "$source\build.ps1" -Portable -Test -OutputDirectory $portable
    foreach ($folder in @($installed,$portable)) {
        $meta=[Diagnostics.FileVersionInfo]::GetVersionInfo("$folder\PolarDeck.exe")
        if ($meta.ProductVersion -cne $version -or $meta.CompanyName -cne 'n0rTh') {throw 'Incorrect product metadata.'}
        Copy-ReleaseFiles $source $folder @('使用指南.txt','THIRD-PARTY.txt')
    }
    if ((Get-FileHash -LiteralPath "$portable\PolarDeck.exe").Hash -eq (Get-FileHash -LiteralPath "$installed\PolarDeck.exe").Hash) {
        throw 'Identical binaries for different storage modes.'
    }
    Compress-VerifiedTree $portable $binaryFiles "$archive\$zPortable" "$work\unpacked"
    $fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    & "$fx\csc.exe" /nologo /platform:x64 /codepage:65001 /utf8output "/r:$fx\System.Xaml.dll" "/r:$fx\WPF\WindowsBase.dll" "/r:$fx\WPF\PresentationCore.dll" "/out:$work\CheckBinary.exe" "$source\packaging\CheckBinary.cs"
    if ($LASTEXITCODE -ne 0) {throw 'Release checker failed to build.'}
    & "$work\CheckBinary.exe" "$work\unpacked\PolarDeck.exe" portable $version "$source\src\PolarDeck.ico"
    if ($LASTEXITCODE -ne 0) {throw 'Portable binary verification failed.'}
    & "$work\CheckBinary.exe" "$installed\PolarDeck.exe" installed $version "$source\src\PolarDeck.ico"
    if ($LASTEXITCODE -ne 0) {throw 'Installed binary verification failed.'}
    New-PolarDeckInstaller -Compiler $compiler -Source $source -Payload $installed -Destination "$archive\$exeSetup"
    if ($VerifyInstaller) {
        & "$source\packaging\Test-Installer.ps1" -Compiler $compiler -Source $source -Payload $installed -SetupFile "$archive\$exeSetup"
        & "$source\packaging\Test-Update.ps1" -Compiler $compiler -Source $source
    }
    $hashes=foreach ($file in $files) {
        $hash=(Get-FileHash -LiteralPath "$archive\$file" -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $file"
    }
    [IO.File]::WriteAllLines("$archive\SHA256.txt",[string[]]$hashes,[Text.Encoding]::ASCII)
    if (Test-Path -LiteralPath $OutputDirectory) {throw 'Refusing to replace an existing release.'}
    Copy-ReleaseFiles $archive $OutputDirectory ($files+@('SHA256.txt'))
    foreach ($file in $files) {
        if ((Get-FileHash -LiteralPath "$OutputDirectory\$file").Hash -ne (Get-FileHash -LiteralPath "$archive\$file").Hash) {
            throw "Published copy mismatch for $file"
        }
    }
    Write-Host "PASS $name -> $OutputDirectory"
} finally {
    $resolved=(Get-Item -LiteralPath $work).FullName
    if ([IO.Path]::GetDirectoryName($resolved).TrimEnd('\') -eq $temp.TrimEnd('\') -and
        [IO.Path]::GetFileName($resolved) -ceq $tag -and
        !((Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
