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
function Invoke-FixtureProcess([string]$path,[int]$expected,[string]$folder) {
    if ($path -ne $setup -and $path -ne $uninstall) {throw 'Unexpected executable path.'}
    Assert-Installation (([Diagnostics.FileVersionInfo]::GetVersionInfo($path)).Comments -ceq $key) 'fixture-only executable'
    # An NSIS uninstaller normally hands off to a temporary copy. Only for the refusal
    # test, execute in place so the guarded worker's error code reaches this process.
    $params=if ($path -eq $uninstall -and $expected -ne 0) {"/S _?=$dest"} else {'/S'}
    if ($folder) {
        if ($path -ne $setup -or ![IO.Path]::GetFullPath($folder).StartsWith($fixture+'\',[StringComparison]::OrdinalIgnoreCase)) {
            throw 'Unsafe test destination.'
        }
        # NSIS requires /D to be the last argument, without quotation marks.
        $params+=" /D=$folder"
    }
    $proc=Start-Process -FilePath $path -ArgumentList $params -WindowStyle Hidden -PassThru -Wait
    if (Test-Path -LiteralPath "$fixture\window-result.txt") {
        $output=[IO.File]::ReadAllText("$fixture\window-result.txt")
        Assert-Installation ($output -ceq [IO.File]::ReadAllText("$fixture\scenario.txt")) "setup UI $output"
    }
    Assert-Installation ($proc.ExitCode -eq $expected) "$path $params exited $($proc.ExitCode), expected $expected"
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
    $bytes=(Get-ChildItem -LiteralPath $dest -File | Measure-Object Length -Sum).Sum
    Assert-Installation ($entry.EstimatedSize*1024 -ge $bytes -and $entry.EstimatedSize*1024 -lt $bytes+1MB) 'disk estimate includes uninstaller and artwork'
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

    Remove-Item -LiteralPath $desktop
    $dest=Join-Path $fixture '应用 程序\自定义路径'
    $program=Join-Path $dest 'PolarDeck.exe'
    $uninstall=Join-Path $dest 'Uninstall.exe'
    $other=Join-Path $fixture '其他 位置\外设工具'
    [void][IO.Directory]::CreateDirectory($dest)
    [IO.File]::WriteAllText("$dest\使用指南.txt",'preserve')
    Invoke-FixtureProcess $setup 80 $dest
    Assert-Installation ([IO.File]::ReadAllText("$dest\使用指南.txt") -eq 'preserve' -and !(Test-Path -LiteralPath $reg)) 'collision at custom path'
    Remove-Item -LiteralPath "$dest\使用指南.txt"
    $blocked=Join-Path $fixture '不能用作目录'
    [IO.File]::WriteAllText($blocked,'keep')
    Invoke-FixtureProcess $setup 1603 "$blocked\another"
    Assert-Installation ([IO.File]::ReadAllText($blocked) -eq 'keep') 'file in path preserved'
    Invoke-FixtureProcess $setup 0 $dest
    Compare-Payload
    Invoke-FixtureProcess $setup 0
    Compare-Payload
    Assert-Installation ((Get-ItemProperty -LiteralPath $reg).InstallLocation -ceq $dest) 'silent upgrade remembered the Unicode path'
    $personal=Join-Path $dest '我的文件.txt'
    [IO.File]::WriteAllText($personal,'keep')
    [void][IO.Directory]::CreateDirectory($other)
    [IO.File]::WriteAllText("$other\PolarDeck.Test.exe",'test copy')
    Invoke-FixtureProcess $setup 80 $other
    Assert-Installation ([IO.File]::ReadAllText("$other\PolarDeck.Test.exe") -ceq 'test copy') 'no migration into a preview folder'
    Remove-Item -LiteralPath "$other\PolarDeck.Test.exe"
    $testRun=Join-Path $reg 'TestRun'
    [void](New-Item -Path $testRun)
    Set-ItemProperty -LiteralPath $testRun -Name 'PolarDeck' -Value ('"'+$program+'" --login')
    $locked=[IO.File]::Open("$dest\THIRD-PARTY.txt",'Open','Read','Read')
    try {Invoke-FixtureProcess $setup 1603 $other} finally {$locked.Dispose()}
    Compare-Payload
    Assert-Installation ((Get-ChildItem -LiteralPath $other -Force).Count -eq 0 -and
        (Get-ItemProperty -LiteralPath $reg).InstallLocation -ceq $dest -and
        $shell.CreateShortcut($menu).TargetPath -eq $program -and [IO.File]::Exists($uninstall)) 'location rollback'
    $prior=$dest
    Invoke-FixtureProcess $setup 0 $other
    $dest=$other
    $program=Join-Path $dest 'PolarDeck.exe'
    $uninstall=Join-Path $dest 'Uninstall.exe'
    Compare-Payload
    Assert-Installation ((Get-ChildItem -LiteralPath $prior -Force).Count -eq 1 -and
        [IO.File]::ReadAllText($personal) -eq 'keep') 'moving retained unrelated files in the original directory'
    $entry=Get-ItemProperty -LiteralPath $reg
    Assert-Installation ($entry.InstallLocation -ceq $dest -and $entry.UninstallString -ceq ('"'+$uninstall+'"') -and
        $entry.DisplayIcon -eq "$program,0" -and (Get-ItemProperty -LiteralPath $testRun).PolarDeck -ceq ('"'+$program+'" --login')) 'moved registration and owned login command'
    foreach ($link in @($desktop,$menu)) {
        Assert-Installation ($shell.CreateShortcut($link).TargetPath -eq $program) "moved shortcut $link"
    }
    Invoke-FixtureProcess $setup 0
    Compare-Payload
    $foreign=$shell.CreateShortcut($desktop)
    $foreign.TargetPath=$setup
    $foreign.Save()
    $copy=Join-Path $prior 'Uninstall.exe'
    [IO.File]::Copy($uninstall,$copy)
    $registered=$dest
    $dest=$prior
    $uninstall=$copy
    Invoke-FixtureProcess $copy 1603
    $dest=$registered
    $uninstall=Join-Path $dest 'Uninstall.exe'
    Compare-Payload
    Invoke-FixtureProcess $uninstall 0
    Assert-Installation (!(Test-Path -LiteralPath $reg) -and !(Test-Path -LiteralPath $program) -and
        !(Test-Path -LiteralPath $menu) -and $shell.CreateShortcut($desktop).TargetPath -eq $setup) 'custom uninstall preserves retargeted shortcuts'
    Write-Host 'PASS Chinese and spaced paths, collisions, in-place upgrade, move, rollback, registration, login, shortcut ownership and custom uninstall'

    Remove-Item -LiteralPath $desktop
    New-PolarDeckInstaller -Compiler $Compiler -Source $Source -Payload $Payload -Destination $setup -FixtureId $id -CheckWindow
    foreach ($scene in @('cancel','install','move','update','remove')) {
        [IO.File]::WriteAllText("$fixture\scenario.txt",$scene)
        if (Test-Path -LiteralPath "$fixture\window-result.txt") {Remove-Item -LiteralPath "$fixture\window-result.txt"}
        if ($scene -eq 'cancel') {Invoke-FixtureProcess $setup 1602}
        elseif ($scene -eq 'remove') {Invoke-FixtureProcess $uninstall 0}
        else {Invoke-FixtureProcess $setup 0}
        Assert-Installation (Test-Path -LiteralPath "$fixture\window-result.txt") "window reply for $scene"
        if ($scene -in 'cancel','remove') {
            Assert-Installation (!(Test-Path -LiteralPath $reg) -and !(Test-Path -LiteralPath $desktop) -and
                !(Test-Path -LiteralPath $menu)) "no registration after $scene"
            continue
        }
        $dest=if ($scene -eq 'install') {"$fixture\水冷 测试\应用"} else {"$fixture\更新 目录\PolarDeck"}
        $uninstall=Join-Path $dest 'Uninstall.exe'
        Compare-Payload
        Assert-Installation ((Get-ItemProperty -LiteralPath $reg).InstallLocation -ceq $dest -and
            $shell.CreateShortcut($menu).TargetPath -eq "$dest\PolarDeck.exe") "chosen path after $scene"
        $login=(Get-ItemProperty -LiteralPath $testRun).PolarDeck
        if ($scene -eq 'update') {
            Assert-Installation (!$login -and !(Test-Path -LiteralPath $desktop)) 'options switched off'
        } else {
            Assert-Installation ($login -ceq ('"'+$dest+'\PolarDeck.exe" --login') -and
                $shell.CreateShortcut($desktop).TargetPath -eq "$dest\PolarDeck.exe") "chosen options after $scene"
        }
    }
    Write-Host 'PASS offline WPF layout, cancellation, retry, install, move confirmation, updated options and removal'
} finally {
    if (Test-Path -LiteralPath $reg) {Remove-Item -LiteralPath $reg -Force}
    $resolved=(Get-Item -LiteralPath $fixture).FullName
    if ([IO.Path]::GetDirectoryName($resolved).TrimEnd('\') -eq $temp.TrimEnd('\') -and
        [IO.Path]::GetFileName($resolved) -ceq "PolarDeck-QA-$id" -and
        !((Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
