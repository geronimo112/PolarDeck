# Sign only the two distributable archives from a reviewed local build.
# Uses the current user's CNG key. No secret is read from source files.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ReleaseDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$KeyName='PolarDeck.Update.Manifest.v1'
)
$ErrorActionPreference='Stop'
$source=Split-Path -Parent $PSScriptRoot
$tag=[regex]::Match([IO.File]::ReadAllText("$source\src\ReleaseInfo.cs"),'const string Version\s*=\s*"([^"]+)"').Groups[1].Value
if ($tag -cnotmatch '^\d+\.\d+\.\d+(-(beta|rc)\.\d+)?$') {throw 'Unknown release version.'}
$expected=[regex]::Match([IO.File]::ReadAllText("$source\src\SignedUpdate.cs"),'const string PublicModulus\s*=\s*"([^"]+)"').Groups[1].Value
$root=(Get-Item -LiteralPath $ReleaseDirectory).FullName
$out=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if ($root -eq $out -or (Test-Path -LiteralPath $out)) {throw 'Choose a new empty output path, separate from the local archives.'}
$provider=[Security.Cryptography.CngProvider]::MicrosoftSoftwareKeyStorageProvider
if (![Security.Cryptography.CngKey]::Exists($KeyName,$provider)) {throw 'Publishing key is unavailable. Do not substitute a new key for existing installations.'}
$key=[Security.Cryptography.CngKey]::Open($KeyName,$provider)
try {
    $rsa=[Security.Cryptography.RSACng]::new($key)
    $pub=$rsa.ExportParameters($false)
    if ($rsa.KeySize -ne 3072 -or [Convert]::ToBase64String($pub.Modulus) -cne $expected -or [Convert]::ToBase64String($pub.Exponent) -cne 'AQAB') {throw 'Wrong signing key.'}
    $files=@("PolarDeck-$tag-Portable-x64.zip","PolarDeck-$tag-Setup-x64.exe")
    $existing=[IO.File]::ReadAllLines("$root\SHA256.txt")
    $lines=foreach ($file in $files) {
        $item=Get-Item -LiteralPath "$root\$file"
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Length -gt 64MB) {throw 'Unexpected release input.'}
        $hash=(Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        $line="$hash  $file"
        if ($line -cnotin $existing) {throw "Archive does not match package.ps1 output: $file"}
        $line
    }
    $bytes=[Text.Encoding]::ASCII.GetBytes(($lines -join [char]10)+[char]10)
    $sha=[Security.Cryptography.HashAlgorithmName]::SHA256
    $pad=[Security.Cryptography.RSASignaturePadding]::Pkcs1
    $signature=$rsa.SignData($bytes,$sha,$pad)
    if (!$rsa.VerifyData($bytes,$signature,$sha,$pad)) {throw 'Signing self-test failed.'}
    [void][IO.Directory]::CreateDirectory($out)
    foreach ($file in $files) {
        [IO.File]::Copy("$root\$file","$out\$file",$false)
        $hash=(Get-FileHash -LiteralPath "$out\$file" -Algorithm SHA256).Hash.ToLowerInvariant()
        if ("$hash  $file" -cnotin $lines) {throw 'Staged payload changed during signing.'}
    }
    [IO.File]::WriteAllBytes("$out\SHA256.txt",$bytes)
    [IO.File]::WriteAllBytes("$out\SHA256.txt.sig",$signature)
    Write-Host "PASS signed manifest, verified RSA signature and staged four assets for v$tag"
} finally {
    if ($rsa) {$rsa.Dispose()}
    $key.Dispose()
}
