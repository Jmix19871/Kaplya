# Generate a local draft only. Never edit update.txt or contact GitHub.
[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$MsiPath)
$ErrorActionPreference='Stop'
$package=Get-Item -LiteralPath $MsiPath
$wi=New-Object -ComObject WindowsInstaller.Installer
$db=$wi.OpenDatabase($package.FullName,0)
function Get-KaplyaProperty([string]$key) {
    $query="SELECT " + [char]96+"Value"+[char]96+" FROM "+[char]96+"Property"+[char]96+" WHERE "+[char]96+"Property"+[char]96+"='$key'"
    $view=$db.OpenView($query)
    try { [void]$view.Execute(); $view.Fetch().StringData(1) } finally { [void]$view.Close() }
}
$version=Get-KaplyaProperty 'ProductVersion'
if($version -notmatch '^\d+\.\d+\.\d+$' -or
   (Get-KaplyaProperty 'UpgradeCode') -ne '{040B589C-B13A-4805-9395-5A041C686D30}' -or
   $package.Name -cne "Kaplya-Setup-$version-x64.msi"){throw 'Expected Kaplya x64 release MSI'}
$base='https://github.com/Jmix19871/Kaplya/releases'
$hash=(Get-FileHash -LiteralPath $package.FullName -Algorithm SHA256).Hash
$key=[Security.Cryptography.CngKey]::Open('Kaplya.Release.v1',[Security.Cryptography.CngProvider]::MicrosoftSoftwareKeyStorageProvider)
try {
    $public=[Convert]::ToBase64String($key.Export([Security.Cryptography.CngKeyBlobFormat]::GenericPublicBlob))
    if($public -cne (Get-Content -Raw "$PSScriptRoot\..\src\ReleaseKey.b64").Trim()){throw 'Wrong release key'}
    $rsa=[Security.Cryptography.RSACng]::new($key)
    try {
        $bytes=[Text.Encoding]::ASCII.GetBytes([string]::Join([char]10,[string[]]@('Kaplya/MSI/x64/v1',$version,$hash.ToUpperInvariant())))
        $sig=[Convert]::ToBase64String($rsa.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pss))
    } finally {$rsa.Dispose()}
} finally {$key.Dispose()}
$sig|Set-Content -LiteralPath ($package.FullName+'.sig') -Encoding ascii
$draft=Join-Path $package.DirectoryName "update-$version.candidate.txt"
@("version=$version","url=$base/tag/v$version","msi_url=$base/download/v$version/$($package.Name)","sha256=$hash","signature=$sig")|Set-Content -LiteralPath $draft -Encoding ascii
"$hash  $($package.Name)"|Set-Content -LiteralPath ($package.FullName+'.sha256') -Encoding ascii
$draft
