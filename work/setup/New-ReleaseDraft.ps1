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
$draft=Join-Path $package.DirectoryName "update-$version.candidate.txt"
@("version=$version","url=$base/tag/v$version","msi_url=$base/download/v$version/$($package.Name)","sha256=$hash")|Set-Content -LiteralPath $draft -Encoding ascii
"$hash  $($package.Name)"|Set-Content -LiteralPath ($package.FullName+'.sha256') -Encoding ascii
$draft
