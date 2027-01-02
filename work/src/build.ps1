param([string]$Destination = "$PSScriptRoot\bin", [switch]$Test)
$ErrorActionPreference = 'Stop'
$fw = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$compiler = Get-ChildItem "$env:ProgramFiles\dotnet\sdk\*\Roslyn\bincore\csc.dll" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if(!$compiler){throw 'Install .NET SDK 8 or newer'}
$libs = @('mscorlib','Accessibility','System','System.Core','System.Net.Http','System.Security','System.Xml','System.Drawing','System.Management','System.Windows.Forms','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework','WPF\UIAutomationTypes','WPF\UIAutomationProvider','WPF\UIAutomationClient','System.Xaml') | ForEach-Object {"/r:$fw\$_.dll"}
New-Item -Path $Destination -ItemType Directory -Force | Out-Null
$keyResource="/resource:$PSScriptRoot\ReleaseKey.b64,Kaplya.ReleaseKey"
$common=@($keyResource,"/resource:$PSScriptRoot\Refract.ps,Refract.ps",'/nologo','/noconfig','/nostdlib+','/platform:x64','/optimize+','/deterministic+','/langversion:latest',"/win32manifest:$PSScriptRoot\app.manifest")
$images=@(Get-ChildItem "$PSScriptRoot\Wallpapers" -Filter '*_4K.jpg' -File|Sort-Object Name)
if($images.Count -ne 6){throw 'Six Mood Collection wallpapers required'}
foreach($image in $images){$common+="/resource:$($image.FullName),Kaplya.Wall.$($image.Name)"}
$feedFile=Join-Path $PSScriptRoot 'ReleaseFeed.txt'
if(Test-Path -LiteralPath $feedFile){
  $feed=(Get-Content -LiteralPath $feedFile -Raw).Trim()
  $uri=$null
  if(!$feed -or $feed.Length -gt 600 -or ![Uri]::TryCreate($feed,[UriKind]::Absolute,[ref]$uri) -or $uri.Scheme -ne 'https' -or $uri.UserInfo -or $uri.Query -or $uri.Fragment){throw 'ReleaseFeed.txt must contain one public direct HTTPS manifest URL'}
  $common+=("/resource:$feedFile,Kaplya.ReleaseFeed.txt")
}
$versionSource=Join-Path $Destination 'LauncherVersion.cs'
$attr=(Select-String -LiteralPath "$PSScriptRoot\Kaplya.cs" -Pattern '^\[assembly: AssemblyVersion\(').Line
if(!$attr){throw 'Missing AssemblyVersion'}
"using System.Reflection; $attr"|Set-Content $versionSource -Encoding ascii
$launcher=Join-Path $Destination 'KaplyaUpdate.exe'
& dotnet $compiler.FullName $keyResource /nologo /noconfig /nostdlib+ /platform:x64 /target:winexe /optimize+ /deterministic+ "/win32manifest:$PSScriptRoot\app.manifest" "/r:$fw\mscorlib.dll" "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "$versionSource" "/r:$fw\System.Windows.Forms.dll" "/out:$launcher" "$PSScriptRoot\UpdatePackage.cs" "$PSScriptRoot\UpdateLauncher.cs"
if($LASTEXITCODE -ne 0){throw 'Update launcher compilation failed'}
$common+=("/resource:$launcher,Kaplya.UpdateLauncher.exe")
$files=@('Kaplya.cs','AppLibrary.cs','ReleaseUpdate.cs','UpdatePackage.cs','KaplyaShortcut.cs','SystemGlass.cs','Overflow.cs','Water.cs','LocalLens.cs','TaskbarSession.cs','MusicSpectrum.cs','AutoHide.cs','PinMenus.cs','PinOrder.cs','MusicControls.cs','SettingsWide.cs','QuickGlass.cs','MediaSessionAssist.cs','GlassFolders.cs','DotIsland.cs','HardwareIsland.cs','NotificationIsland.cs','IslandDrag.cs','ConnectivityIsland.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
if ($Test) {
  & dotnet $compiler.FullName @common @libs /target:exe /define:CHECK "/out:$Destination\Check.exe" @files "$PSScriptRoot\Check.cs"
} else {
  & dotnet $compiler.FullName @common @libs /target:winexe "/win32icon:$PSScriptRoot\Kaplya.ico" "/out:$Destination\Kaplya.exe" @files
}
if($LASTEXITCODE -ne 0){throw 'Compilation failed'}











