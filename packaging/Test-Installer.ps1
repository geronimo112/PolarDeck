param(
    [Parameter(Mandatory)][string]$Compiler,
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Payload,
    [string]$SetupFile
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\Installer.ps1"
$id=[guid]::NewGuid().ToString('N')
$temp=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$fixture=Join-Path $temp "PolarDeck-QA-$id"
$dest=Join-Path $fixture 'Programs\PolarDeck'
$setup=Join-Path $fixture 'Fixture.exe'
$uninstall=Join-Path $dest 'Uninstall.exe'
$key="Software\PolarDeck-InstallerTest-$id"
$reg="HKCU:\$key"
$desktop=Join-Path $fixture 'Desktop\PolarDeck.lnk'
$menu=Join-Path $fixture 'Start Menu\PolarDeck.lnk'
$files=@('PolarDeck.exe','使用指南.txt','THIRD-PARTY.txt')
function Assert-Installation($ok,[string]$message) {if (!$ok) {throw "Installer check failed: $message"}}
function Invoke-FixtureProcess([string]$path,[int]$expected) {
    if ($path -ne $setup -and $path -ne $uninstall) {throw 'Unexpected executable path.'}
    Assert-Installation (([Diagnostics.FileVersionInfo]::GetVersionInfo($path)).Comments -ceq $key) 'fixture-only executable'
    # An NSIS uninstaller normally hands off to a temporary copy. Only for the refusal
    # test, execute in place so the guarded worker's error code reaches this process.
    $params=if ($path -eq $uninstall -and $expected -ne 0) {"/S _?=$dest"} else {'/S'}
    $proc=Start-Process -FilePath $path -ArgumentList $params -WindowStyle Hidden -PassThru -Wait
    Assert-Installation ($proc.ExitCode -eq $expected) "$path exited $($proc.ExitCode), expected $expected"
}
function Compare-Payload {
    foreach ($file in $files) {
        Assert-Installation ((Get-FileHash -LiteralPath "$dest\$file").Hash -eq (Get-FileHash -LiteralPath "$Payload\$file").Hash) $file
    }
}
if ((Test-Path -LiteralPath $fixture) -or (Test-Path -LiteralPath $reg)) {throw 'Occupied fixture location.'}
[void][IO.Directory]::CreateDirectory($fixture)
try {
    $sevenZip=Join-Path ([Environment]::GetFolderPath('ProgramFiles')) '7-Zip\7z.exe'
    if ($SetupFile -and (Test-Path -LiteralPath $sevenZip -PathType Leaf)) {
        $extract=Join-Path $fixture 'release'
        & $sevenZip e -y -bd -r "-o$extract" $SetupFile @files | Out-Null
        if ($LASTEXITCODE -ne 0) {throw 'Release installer extraction failed.'}
        foreach ($file in $files) {
            Assert-Installation ((Get-FileHash -LiteralPath "$extract\$file").Hash -eq (Get-FileHash -LiteralPath "$Payload\$file").Hash) "packaged $file"
        }
        Write-Host 'PASS production installer extraction and byte comparison'
    }
    New-PolarDeckInstaller -Compiler $Compiler -Source $Source -Payload $Payload -Destination $setup -FixtureId $id
    $lock=[Threading.Mutex]::new($false,"Local\PolarDeck.Test.$id")
    try {Invoke-FixtureProcess $setup 32} finally {$lock.Dispose()}
    Assert-Installation (!(Test-Path -LiteralPath $dest) -and !(Test-Path -LiteralPath $reg)) 'running instance blocks installation'
    [void][IO.Directory]::CreateDirectory($dest)
    $program=Join-Path $dest 'PolarDeck.exe'
    [IO.File]::WriteAllText($program,'unrelated')
    Invoke-FixtureProcess $setup 80
    Assert-Installation ([IO.File]::ReadAllText($program) -ceq 'unrelated') 'pre-existing file preserved'
    Remove-Item -LiteralPath $program
    Invoke-FixtureProcess $setup 0
    Compare-Payload
    $entry=Get-ItemProperty -LiteralPath $reg
    $meta=[Diagnostics.FileVersionInfo]::GetVersionInfo($program)
    Assert-Installation ($entry.InstallLocation -eq $dest -and $entry.Publisher -ceq $meta.CompanyName -and
        $entry.DisplayName -ceq $meta.ProductName -and $entry.BinaryVersion -eq $meta.FileVersion -and
        $entry.QuietUninstallString -eq ('"'+$uninstall+'" /S')) 'uninstall registration'
    $shell=New-Object -ComObject WScript.Shell
    foreach ($link in @($desktop,$menu)) {
        Assert-Installation ((Test-Path -LiteralPath $link) -and $shell.CreateShortcut($link).TargetPath -eq $program) "shortcut $link"
    }
    $keep=Join-Path $dest '用户保留文件.txt'
    [IO.File]::WriteAllText($keep,'survive')
    # Use distinct old bytes to prove an interrupted upgrade restores the original.
    [IO.File]::WriteAllText($program,'previous application')
    $locked=[IO.File]::Open((Join-Path $dest 'THIRD-PARTY.txt'),'Open','Read','Read')
    try {Invoke-FixtureProcess $setup 1603} finally {$locked.Dispose()}
    Assert-Installation ([IO.File]::ReadAllText($program) -ceq 'previous application') 'partial upgrade rollback'
    Assert-Installation ((Get-ChildItem -LiteralPath $dest -Force).Count -eq 5) 'no abandoned staging area'
    Set-ItemProperty -LiteralPath $reg -Name BinaryVersion -Value '65535.0.0.0'
    Invoke-FixtureProcess $setup 1638
    Set-ItemProperty -LiteralPath $reg -Name BinaryVersion -Value '0.0.0.1'
    Invoke-FixtureProcess $setup 0
    Compare-Payload
    $lock=[Threading.Mutex]::new($false,"Local\PolarDeck.Test.$id")
    try {Invoke-FixtureProcess $uninstall 32} finally {$lock.Dispose()}
    Assert-Installation ((Test-Path -LiteralPath $program) -and (Test-Path -LiteralPath $reg)) 'running instance blocks removal'
    Compare-Payload
    Invoke-FixtureProcess $uninstall 0
    foreach ($path in @($reg,$desktop,$menu,$uninstall,$program)) {
        Assert-Installation (!(Test-Path -LiteralPath $path)) "removed $path"
    }
    Assert-Installation ((Get-ChildItem -LiteralPath $dest -Force).Count -eq 1 -and
        [IO.File]::ReadAllText($keep) -ceq 'survive') 'unrelated user file preserved'
    # The installer must not claim or delete a shortcut it did not create.
    [IO.File]::WriteAllText($desktop,'not ours')
    Invoke-FixtureProcess $setup 0
    Invoke-FixtureProcess $uninstall 0
    Assert-Installation ([IO.File]::ReadAllText($desktop) -ceq 'not ours') 'unrelated shortcut preserved'
    Write-Host 'PASS isolated setup, launch guards, registration, shortcuts, rollback, upgrade, downgrade protection and uninstall'
} finally {
    if (Test-Path -LiteralPath $reg) {Remove-Item -LiteralPath $reg -Force}
    $resolved=(Get-Item -LiteralPath $fixture).FullName
    if ([IO.Path]::GetDirectoryName($resolved).TrimEnd('\') -eq $temp.TrimEnd('\') -and
        [IO.Path]::GetFileName($resolved) -ceq "PolarDeck-QA-$id" -and
        !((Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
