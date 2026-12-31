# Compile an isolated pair of tiny applications with the actual update code.
# The test neither contacts GitHub nor uses the publishing key, live app or HID.
param([Parameter(Mandatory)][string]$Compiler,[Parameter(Mandatory)][string]$Source)
$ErrorActionPreference='Stop'
. "$PSScriptRoot\Installer.ps1"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$id=[guid]::NewGuid().ToString('N')
$temp=[IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$fixture=Join-Path $temp "PolarDeck-QA-$id"
$key="Software\PolarDeck-InstallerTest-$id"
$reg="HKCU:\$key"
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$dest=Join-Path $fixture '应用 程序\极地外设'
$setup=Join-Path $fixture 'Fixture.exe'
$hostCode=@'
using System;
using System.IO;
using System.Threading;
using NT1Desk;

namespace NT1Desk
{
    internal static class ReleaseSources
    {
        internal static byte[] Fetch(string url,string json,int limit,CancellationToken token)
        {throw new InvalidOperationException("Fixture never uses HTTP");}
    }
}
internal static class UpgradeFixture
{
    static string Home {get{return Path.GetDirectoryName(typeof(UpgradeFixture).Assembly.Location);}}
    static string Root {get{return Path.Combine(Path.GetTempPath(),"PolarDeck-QA-TESTID");}}
    public static void Report(string message,string title,object buttons,object icon)
    {
        File.WriteAllText(Path.Combine(Root,"problem.txt"),message);
    }
    static byte[] Asset(string url,int limit,CancellationToken token,Action<int> progress)
    {
        var path=Path.Combine(Root,"feed",Path.GetFileName(new Uri(url).AbsolutePath));
        using(var input=File.OpenRead(path))
            return SignedUpdate.ReadLimited(input,input.Length,limit,token,progress);
    }
    public static int Main(string[] args)
    {
        try
        {
            if(args.Length>0&&args[0]==UpdateInstaller.Flag)return UpdateInstaller.Run(args);
            if(args.Length==0)
            {
                File.WriteAllText(Path.Combine(Home,"reopened.txt"),ReleaseInfo.Version);return 0;
            }
            using(var guard=new Mutex(true,ReleaseInfo.MutexName))
            {
                string feed="<feed xmlns='http://www.w3.org/2005/Atom'><entry><link rel='alternate' href='"+
                    SoftwareRelease.Releases+"/tag/v0.0.2'/></entry></feed>";
                var update=SignedUpdate.Fetch(SoftwareRelease.FromFeed(feed,SoftwareRelease.Current),CancellationToken.None,null,Asset);
                UpdateInstaller.Start(update,args[0]=="restart");
            }
            return 0;
        }
        catch(Exception e){File.WriteAllText(Path.Combine(Root,"problem.txt"),e.ToString());return 10;}
    }
}
'@
function Test-UpgradeCondition([bool]$ok,[string]$reason) {
    if ([IO.File]::Exists("$fixture\problem.txt")) {throw [IO.File]::ReadAllText("$fixture\problem.txt")}
    if (!$ok) {throw "Isolated updater: $reason"}
}
function New-FixtureBuild([int]$number,[bool]$portable,[string]$place) {
    [void][IO.Directory]::CreateDirectory($place)
    $build=[IO.File]::ReadAllText("$Source\src\ReleaseInfo.cs")
    $build=$build -creplace 'const string Version="[^"]+";',('const string Version="0.0.'+$number+'";')
    $build=$build -creplace 'const string FileVersion="[^"]+";',('const string FileVersion="0.0.0.'+$number+'";')
    $build=$build.Replace('Local\DeviceDesk.Native.2',"Local\PolarDeck.Test.$id")
    Test-UpgradeCondition ($build.Contains("Local\PolarDeck.Test.$id")) 'isolation guard'
    [IO.File]::WriteAllText("$fixture\Build.cs",$build,[Text.Encoding]::UTF8)
    $options=@('/nologo','/target:winexe','/codepage:65001','/utf8output','/platform:x64',"/out:$place\PolarDeck.exe",
        "/r:$fx\System.IO.Compression.dll","/r:$fx\System.Web.Extensions.dll","/r:$fx\WPF\PresentationFramework.dll")
    if ($portable) {$options+='/define:PORTABLE'}
    & "$fx\csc.exe" @options "$fixture\*.cs" "$Source\src\SoftwareReleases.cs" "$Source\src\PortableUpdate.cs"
    Test-UpgradeCondition ($LASTEXITCODE -eq 0) 'fixture compile failed'
    foreach ($name in @('使用指南.txt','THIRD-PARTY.txt')) {[IO.File]::WriteAllText("$place\$name","Fixture $number")}
}
function Invoke-UpgradeFixture([string]$path,[string]$action) {
    $process=Start-Process -FilePath $path -ArgumentList $action -WindowStyle Hidden -PassThru -Wait
    Test-UpgradeCondition ($process.ExitCode -eq 0) "exit code $($process.ExitCode)"
}
if ((Test-Path -LiteralPath $fixture) -or (Test-Path -LiteralPath $reg)) {throw 'Occupied test location.'}
[void][IO.Directory]::CreateDirectory($fixture)
$signer=[Security.Cryptography.RSACng]::new(3072)
try {
    $public=[Convert]::ToBase64String($signer.ExportParameters($false).Modulus)
    $signed=[IO.File]::ReadAllText("$Source\src\SignedUpdate.cs")
    $signed=$signed -creplace 'const string PublicModulus="[^"]+";',('const string PublicModulus="'+$public+'";')
    Test-UpgradeCondition ($signed.Contains($public)) 'ephemeral verification key'
    [IO.File]::WriteAllText("$fixture\Signed.cs",$signed,[Text.Encoding]::UTF8)
    [IO.File]::WriteAllText("$fixture\Fixture.cs",$hostCode.Replace('TESTID',$id),[Text.Encoding]::UTF8)
    $worker=[IO.File]::ReadAllText("$Source\src\UpdateInstaller.cs")
    $worker=$worker.Replace('Software\Microsoft\Windows\CurrentVersion\Uninstall\PolarDeck',$key)
    $worker=$worker.Replace('MessageBox.Show(','UpgradeFixture.Report(')
    Test-UpgradeCondition ($worker.Contains($key) -and !$worker.Contains('CurrentVersion\Uninstall\PolarDeck') -and
        $dest.StartsWith($fixture+'\',[StringComparison]::OrdinalIgnoreCase)) 'isolated destination'
    [IO.File]::WriteAllText("$fixture\Worker.cs",$worker,[Text.Encoding]::UTF8)
    [void][IO.Directory]::CreateDirectory("$fixture\feed")
    foreach ($portable in @($true,$false)) {
        $kind=if ($portable) {'Portable'} else {'Setup'}
        $old="$fixture\$kind-previous"
        $new="$fixture\$kind-next"
        New-FixtureBuild 1 $portable $old
        New-FixtureBuild 2 $portable $new
        if ($portable) {
            $target=$old
            $name='PolarDeck-0.0.2-Portable-x64.zip'
            [IO.Compression.ZipFile]::CreateFromDirectory($new,"$fixture\feed\$name",[IO.Compression.CompressionLevel]::Optimal,$false,[Text.Encoding]::UTF8)
        } else {
            $target=$dest
            $name='PolarDeck-0.0.2-Setup-x64.exe'
            New-PolarDeckInstaller -Compiler $Compiler -Source $Source -Payload $old -Destination $setup -FixtureId $id
            Test-UpgradeCondition (([Diagnostics.FileVersionInfo]::GetVersionInfo($setup)).Comments -ceq $key) 'old setup isolation'
            Invoke-UpgradeFixture $setup ("/S /D="+$dest)
            Test-UpgradeCondition ((Get-ItemProperty -LiteralPath $reg).InstallLocation -ceq $dest) 'custom install path'
            New-PolarDeckInstaller -Compiler $Compiler -Source $Source -Payload $new -Destination $setup -FixtureId $id
            Test-UpgradeCondition (([Diagnostics.FileVersionInfo]::GetVersionInfo($setup)).Comments -ceq $key) 'new setup isolation'
            [IO.File]::Copy($setup,"$fixture\feed\$name")
        }
        [void][IO.Directory]::CreateDirectory("$target\Data")
        [IO.File]::WriteAllText("$target\Data\keep.txt",'preserve')
        $hash=(Get-FileHash -LiteralPath "$fixture\feed\$name" -Algorithm SHA256).Hash.ToLowerInvariant()
        $bytes=[Text.Encoding]::ASCII.GetBytes("$hash  $name"+[char]10)
        [IO.File]::WriteAllBytes("$fixture\feed\SHA256.txt",$bytes)
        $signature=$signer.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
        [IO.File]::WriteAllBytes("$fixture\feed\SHA256.txt.sig",$signature)
        $action=if ($portable) {'restart'} else {'exit'}
        Invoke-UpgradeFixture "$target\PolarDeck.exe" $action
        foreach ($file in @('PolarDeck.exe','使用指南.txt','THIRD-PARTY.txt')) {
            Test-UpgradeCondition ((Get-FileHash -LiteralPath "$target\$file").Hash -ceq (Get-FileHash -LiteralPath "$new\$file").Hash) "$kind data mismatch $file"
        }
        Test-UpgradeCondition ([IO.File]::ReadAllText("$target\Data\keep.txt") -ceq 'preserve') 'user file changed'
        if ($portable) {
            Test-UpgradeCondition ([IO.File]::ReadAllText("$target\reopened.txt") -ceq '0.0.2') 'restart'
        } else {
            Test-UpgradeCondition (!(Test-Path -LiteralPath "$target\reopened.txt")) 'unexpected relaunch'
            Test-UpgradeCondition ((Get-ItemProperty -LiteralPath $reg).BinaryVersion -ceq '0.0.0.2') 'upgrade registration'
            Test-UpgradeCondition ((Get-ItemProperty -LiteralPath $reg).InstallLocation -ceq $dest -and
                !(Test-Path -LiteralPath "$fixture\Programs\PolarDeck")) 'signed update stayed in custom folder'
            Test-UpgradeCondition (([Diagnostics.FileVersionInfo]::GetVersionInfo("$target\Uninstall.exe")).Comments -ceq $key) 'uninstall isolation'
            Invoke-UpgradeFixture "$target\Uninstall.exe" '/S'
            Test-UpgradeCondition (!(Test-Path -LiteralPath $reg)) 'uninstall'
        }
        Write-Host "PASS isolated $kind signed upgrade, worker hand-off, payload, user data and $action"
    }
} finally {
    $signer.Dispose()
    if (Test-Path -LiteralPath $reg) {Remove-Item -LiteralPath $reg -Force}
    $resolved=(Get-Item -LiteralPath $fixture).FullName
    if ([IO.Path]::GetDirectoryName($resolved).TrimEnd('\') -eq $temp.TrimEnd('\') -and
        [IO.Path]::GetFileName($resolved) -ceq "PolarDeck-QA-$id" -and
        !((Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
