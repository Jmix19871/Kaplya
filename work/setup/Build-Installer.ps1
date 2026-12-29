# Windows 11 x64. No downloaded tools or external package sources.
[CmdletBinding()]
param([switch]$TestPackage)
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$app=Join-Path $root 'outputs\Kaplya.exe'
$icon=Join-Path $root 'work\src\Kaplya.ico'
$v=[version](Get-Item -LiteralPath $app).VersionInfo.FileVersion
$version=$v.ToString(3)
if($v.Revision -ne 0 -or $v.Major -gt 255 -or $v.Minor -gt 255 -or $v.Build -gt 65535){throw "Invalid MSI version $v"}
$tag=if($TestPackage){'qa'}else{'release'}
$dir=Join-Path $PSScriptRoot ("build-"+$tag+"-"+[Guid]::NewGuid().ToString("N").Substring(0,8))
New-Item -ItemType Directory -Path $dir |Out-Null
$out=Join-Path $dir "Kaplya-Setup-$version-x64.msi"
$wi=New-Object -ComObject WindowsInstaller.Installer
function Invoke-MsiMethod($instance,[string]$method,[object[]]$arguments=@()){
    for($k=0;$k -lt $arguments.Count;$k++){if($null -ne $arguments[$k]){$arguments[$k]=$arguments[$k].PSObject.BaseObject}}
    try{$instance.GetType().InvokeMember($method,'InvokeMethod',$null,$instance,$arguments)}
    catch{
        $last=$wi.GetType().InvokeMember('LastErrorRecord','GetProperty',$null,$wi,$null)
        if($last){Write-Warning ($last.GetType().InvokeMember('FormatText','InvokeMethod',$null,$last,$null))}
        throw
    }
}
function Set-MsiProperty($instance,[string]$name,[object[]]$arguments){
    for($k=0;$k -lt $arguments.Count;$k++){$arguments[$k]=$arguments[$k].PSObject.BaseObject}
    [void]$instance.GetType().InvokeMember($name,'SetProperty',$null,$instance,$arguments)
}
$db=Invoke-MsiMethod $wi OpenDatabase @($out,3)
function Import-MsiTable([string]$name,[string]$cols,[string]$types,[string]$keys,[string[]]$data){
    $count=$cols.Split(' ').Count
    $lines=@($cols.Replace(" ","`t"),$types.Replace(" ","`t"),($name+" "+$keys).Replace(" ","`t"))
    foreach($row in $data){
        if($row.Split('|').Count -ne $count){throw "Invalid $name row ($count) $row"}
        $lines+=$row.Replace('|',"`t")
    }
    $filename=$name+'.idt'
    [IO.File]::WriteAllLines((Join-Path $dir $filename),[string[]]$lines,[Text.Encoding]::GetEncoding(1251))
    [void](Invoke-MsiMethod $db Import @($dir,$filename))
}
function Add-MsiStream([string]$table,[string]$name,[string]$path){
    $view=Invoke-MsiMethod $db OpenView @("INSERT INTO $table (Name,Data) VALUES (?,?)")
    $record=Invoke-MsiMethod $wi CreateRecord @(2)
    Set-MsiProperty $record StringData @(1,$name)
    [void](Invoke-MsiMethod $record SetStream @(2,$path))
    [void](Invoke-MsiMethod $view Execute @($record))
    [void](Invoke-MsiMethod $view Close)
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($record)
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($view)
}
[IO.File]::WriteAllText((Join-Path $dir 'codepage.idt'),"`r`n`r`n1251`t_ForceCodepage`r`n",[Text.Encoding]::ASCII)
[void](Invoke-MsiMethod $db Import @($dir,'codepage.idt'))
$summary=$db.GetType().InvokeMember('SummaryInformation','GetProperty',$null,$db,@(20))
$upgrade='{040B589C-B13A-4805-9395-5A041C686D30}'
$component='{27B50B94-6939-4376-811A-AC0EC8B716AE}'
$name='Капля'
$flags=2
$props=@('ALLUSERS|1')
$layout=@('ProgramFiles64Folder|TARGETDIR|.','INSTALLFOLDER|ProgramFiles64Folder|Kaplya','ProgramMenuFolder|TARGETDIR|.','StartupFolder|TARGETDIR|.')
$regRoot=2
$verb='Software\Classes\DesktopBackground\Shell\KaplyaGlassFolder'
$menu='ProgramMenuFolder'
$login='StartupFolder'
if($TestPackage){
    $component='{E3F16B71-45AE-4CE8-897F-08F8D26297DC}'
    $upgrade='{B52781BE-52E1-423E-B3D2-9512AB9BE278}'
    $name='Капля QA'
    $flags=10
    $props=@()
    $layout=@('INSTALLFOLDER|TARGETDIR|Sample','TestMenu|TARGETDIR|Menu','TestLogin|TARGETDIR|Login')
    $regRoot=1
    $menu='TestMenu'
    $login='TestLogin'
    $verb='Software\KaplyaSetupTest_35D1A4AB\Verb'
}
# Stable per release, different for QA. Keep the family UpgradeCode unchanged.
$namespace=if($TestPackage){'B52781BE-52E1-423E-B3D2'}else{'040B589C-B13A-4805-9395'}
$product='{' + $namespace + '-' + ('{0:X4}{1:X4}{2:X4}' -f $v.Major,$v.Minor,$v.Build) + '}'
$meta=@{1=1251;2='Installation Database';3=$name;4='Kaplya';5='Installer';7='x64;1049';9=[guid]::NewGuid().ToString('B').ToUpperInvariant();14=500;15=$flags;18='Kaplya Setup';19=2}
foreach($entry in $meta.GetEnumerator()){Set-MsiProperty $summary Property @([int]$entry.Key,$entry.Value)}
[void](Invoke-MsiMethod $summary Persist)
$props+=@("ProductCode|$product","ProductVersion|$version","ProductName|$name","UpgradeCode|$upgrade",'ProductLanguage|1049','Manufacturer|Kaplya','INSTALLLEVEL|1','ARPPRODUCTICON|Drop.ico','ARPNOMODIFY|1','DefaultUIFont|Normal','MSIFASTINSTALL|0','DiskPrompt|Капля','SecureCustomProperties|OLDPRODUCTS;NEWPRODUCTS')
Import-MsiTable Property 'Property Value' 's72 l0' Property $props
Import-MsiTable Directory 'Directory Directory_Parent DefaultDir' 's72 S72 l255' Directory (@('TARGETDIR||SourceDir')+$layout)
Import-MsiTable Component 'Component ComponentId Directory_ Attributes Condition KeyPath' 's72 S38 s72 i2 S255 S72' Component @("Main|$component|INSTALLFOLDER|256||Kaplya.exe")
Import-MsiTable Feature 'Feature Feature_Parent Title Description Display Level Directory_ Attributes' 's38 S38 L64 L255 I2 i2 S72 i2' Feature @('App||Капля|Панель для Windows 11|1|1|INSTALLFOLDER|0')
Import-MsiTable FeatureComponents 'Feature_ Component_' 's38 s72' 'Feature_ Component_' @('App|Main')
Import-MsiTable File 'File Component_ FileName FileSize Version Language Attributes Sequence' 's72 s72 l255 i4 S72 S20 I2 i2' File @("Kaplya.exe|Main|Kaplya.exe|$((Get-Item $app).Length)|$v||512|1")
Import-MsiTable Media 'DiskId LastSequence DiskPrompt Cabinet VolumeLabel Source' 'i2 i4 L64 S255 S32 S72' DiskId @('1|1||#Kaplya.cab||')
Import-MsiTable Shortcut 'Shortcut Directory_ Name Component_ Target Arguments Description Hotkey Icon_ IconIndex ShowCmd WkDir' 's72 s72 l128 s72 s72 S255 L255 I2 S72 I2 I2 S72' Shortcut @(
    "MenuLink|$menu|Капля|Main|[#Kaplya.exe]|--toggle|Запустить или закрыть Каплю (Alt+K)|1099|||1|INSTALLFOLDER",
    "AutoLink|$login|Капля|Main|[#Kaplya.exe]|--startup|Запуск Капли при входе в Windows||||1|INSTALLFOLDER")
Import-MsiTable Registry 'Registry Root Key Name Value Component_' 's72 i2 l255 L255 L0 s72' Registry @(
    "Verb|$regRoot|$verb|MUIVerb|Создать папку Капли|Main",
    "VerbIcon|$regRoot|$verb|Icon|[#Kaplya.exe],0|Main",
    ("Command|$regRoot|$verb\command|"+'|"[#Kaplya.exe]" --choose-glass-folder --desktop-context|Main'))
Import-MsiTable Upgrade 'UpgradeCode VersionMin VersionMax Language Attributes Remove ActionProperty' 's38 S20 S20 S255 i4 S255 s72' 'UpgradeCode VersionMin VersionMax Language Attributes' @(
    "$upgrade||$version||1||OLDPRODUCTS","$upgrade|$version|||2||NEWPRODUCTS")
Import-MsiTable LaunchCondition 'Condition Description' 's255 l255' Condition @('Installed OR NOT RollbackDisabled|Для обновления требуется поддержка отката Windows Installer.','Installed OR VersionNT64|Для установки нужна 64-разрядная Windows.','Installed OR NOT NEWPRODUCTS|На компьютере уже установлена более новая версия Капли.')
Import-MsiTable Icon 'Name Data' 's72 v0' Name @()
Add-MsiStream Icon Drop.ico $icon
Copy-Item -LiteralPath $app -Destination $dir
Push-Location $dir
try{
    & "$env:windir\System32\makecab.exe" /D CompressionType=MSZIP Kaplya.exe Kaplya.cab | Out-Null
    if($LASTEXITCODE){throw 'Cabinet creation failed'}
}finally{Pop-Location}
Add-MsiStream _Streams Kaplya.cab (Join-Path $dir 'Kaplya.cab')

$cost=@('FindRelatedProducts||25','LaunchConditions||100','CostInitialize||800','FileCost||900','CostFinalize||1000')
function Set-MsiSequence([string]$table,[string[]]$rows){
    Import-MsiTable $table 'Action Condition Sequence' 's72 S255 I2' Action $rows
}
Set-MsiSequence InstallExecuteSequence ($cost+@(
    'StopKaplya|Installed OR OLDPRODUCTS|1350','InstallValidate||1400','InstallInitialize||1500','RemoveExistingProducts|OLDPRODUCTS|1510',
    'ProcessComponents||1600','UnpublishFeatures||1800','RemoveRegistryValues||2600',
    'RemoveShortcuts||3200','RemoveFiles||3500','RemoveFolders||3600',
    'InstallFiles||4000','CreateShortcuts||4500','WriteRegistryValues||5000',
    'RegisterUser||6000','RegisterProduct||6100','PublishFeatures||6300','PublishProduct||6400','InstallFinalize||6600','RefreshKaplyaLink|NOT UPGRADINGPRODUCTCODE|6700'))
Set-MsiSequence AdminExecuteSequence @('CostInitialize||800','FileCost||900','CostFinalize||1000','InstallValidate||1400','InstallInitialize||1500','InstallAdminPackage||3900','InstallFiles||4000','InstallFinalize||6600')
Set-MsiSequence AdminUISequence @('CostInitialize||800','FileCost||900','CostFinalize||1000','ExecuteAction||1300')
Set-MsiSequence InstallUISequence ($cost+@(
    'Welcome|NOT Installed|1230','Maintenance|Installed AND NOT REMOVE AND NOT REINSTALL|1240','StopKaplya|Installed OR OLDPRODUCTS|1260',
    'Working||1280','ExecuteAction||1300','RefreshKaplyaLink||1390','Complete|NOT REMOVE|1400','Removed|REMOVE|1410',
    'Failed||-3','Cancelled||-2'))
Import-MsiTable TextStyle 'TextStyle FaceName Size Color StyleBits' 's72 s32 i2 I4 I2' TextStyle @(
    'Normal|Segoe UI|9||0','Title|Segoe UI|15|6048542|1','Key|Segoe UI|10|9064730|1','Caption|Segoe UI|9|7889745|0')
Import-MsiTable Binary 'Name Data' 's72 v0' Name @()
$helperCode=Join-Path $PSScriptRoot "MsiLifecycle.cs"
$shortcutCode=Join-Path $root "work\src\KaplyaShortcut.cs"
$helperExe=Join-Path $dir 'MsiLifecycle.exe'
$fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$compiler=Get-ChildItem "$env:ProgramFiles\dotnet\sdk\*\Roslyn\bincore\csc.dll" | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if(!$compiler){throw 'Install .NET SDK 8 or newer'}
& dotnet $compiler.FullName /nologo /noconfig /nostdlib+ /platform:x64 /target:winexe /optimize+ "/r:$fw\mscorlib.dll" "/r:$fw\System.dll" "/out:$helperExe" $helperCode $shortcutCode
if($LASTEXITCODE -ne 0){throw 'MSI lifecycle helper failed to compile.'}
$helperTest=Start-Process -WindowStyle Hidden -FilePath $helperExe -ArgumentList ('--stop "{0}"' -f (Join-Path $dir 'NotInstalled\Kaplya.exe')) -Wait -PassThru
if($helperTest.ExitCode -ne 0){throw "MSI lifecycle helper probe failed: $($helperTest.ExitCode)"}
Add-MsiStream Binary StopHelper $helperExe
Import-MsiTable CustomAction 'Action Type Source Target' 's72 i2 S72 L0' Action @(
    'StopKaplya|2|StopHelper|--stop "[INSTALLFOLDER]Kaplya.exe"',
    ('RefreshKaplyaLink|66|StopHelper|--refresh "['+$menu+']Капля.lnk"'))

# Use the original 48px artwork as a dialog bitmap for legacy MSI renderers.
Add-Type -AssemblyName System.Drawing
$picture=Join-Path $dir 'Dialog.bmp'
$raw=[IO.File]::ReadAllBytes($icon)
$entry=6+16*3
if($raw[$entry] -ne 48){throw "Missing 48px artwork"}
$stream=[IO.MemoryStream]::new($raw,[BitConverter]::ToInt32($raw,$entry+12),[BitConverter]::ToInt32($raw,$entry+8))
$bmp=[Drawing.Bitmap]::new($stream)
$surface=[Drawing.Bitmap]::new(48,48,[Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g=[Drawing.Graphics]::FromImage($surface)
try{
 $g.Clear([Drawing.SystemColors]::Control)
 $g.DrawImageUnscaled($bmp,0,0)
 $surface.Save($picture,[Drawing.Imaging.ImageFormat]::Bmp)
}finally{$g.Dispose();$surface.Dispose();$bmp.Dispose();$stream.Dispose()}
Add-MsiStream Binary Drop $picture
$dialogs=@()
$controls=@()
$events=@()
$dialogs+='Welcome|50|50|384|237|3|Капля    /    Установка|Go|Go|Cancel'
$controls+=@(
 'Welcome|Logo|Bitmap|12|9|42|40|1048579||Drop||',
 'Welcome|Headline|Text|58|12|314|23|3||{\Title}Капля   [ProductVersion]||',
 'Welcome|Intro|Text|59|36|304|15|3||{\Caption}Для всех пользователей Windows 11   /   x64||',
 'Welcome|TopLine|Line|0|57|384|1|3||||',
 'Welcome|Hotkey|Text|20|71|124|15|3||{\Key}Alt + K||',
 'Welcome|Toggle|Text|150|72|220|15|3||Запустить или закрыть панель||',
 'Welcome|MenuKey|Text|20|95|126|15|3||{\Key}Ctrl + Alt + Пробел||',
 'Welcome|Menu|Text|150|96|220|15|3||Открыть меню работающей панели||',
 'Welcome|Startup|Text|20|124|350|34|3||Капля будет запускаться при входе в Windows. Каждый пользователь может отключить автозагрузку в настройках панели.||',
 'Welcome|Dir|Text|20|166|350|22|3||{\Caption}Папка установки   [INSTALLFOLDER]||',
 'Welcome|Bottom|Line|0|194|384|1|3||||',
 'Welcome|Go|PushButton|182|204|102|23|3||Установить|Cancel|',
 'Welcome|Cancel|PushButton|290|204|78|23|3||Отмена|Go|')
$events+=@('Welcome|Go|EndDialog|Return|1|1','Welcome|Cancel|EndDialog|Exit|1|1')
$dialogs+='Maintenance|50|50|384|166|3|Капля    /    Обслуживание|Back|Back|Back'
$controls+=@(
 'Maintenance|Head|Text|18|16|350|26|3||{\Title}Капля уже установлена||',
 'Maintenance|Info|Text|18|55|346|49|3||Закройте панель сочетанием Alt + K перед восстановлением или удалением. Личные настройки останутся в вашем профиле.||',
 'Maintenance|Line|Line|0|119|384|1|3||||',
 'Maintenance|Repair|PushButton|76|130|110|23|3||Восстановить|RemoveApp|',
 'Maintenance|RemoveApp|PushButton|192|130|86|23|3||Удалить|Back|',
 'Maintenance|Back|PushButton|284|130|84|23|3||Отмена|Repair|')
$events+=@('Maintenance|Back|EndDialog|Exit|1|1','Maintenance|Repair|ReinstallMode|omus|1|1','Maintenance|Repair|Reinstall|ALL|1|2','Maintenance|Repair|EndDialog|Return|1|3','Maintenance|RemoveApp|Remove|ALL|1|1','Maintenance|RemoveApp|[REMOVE]|ALL|1|2','Maintenance|RemoveApp|EndDialog|Return|1|3')
$dialogs+='Working|50|50|384|112|1|Капля    /    [ProductVersion]|Head||'
$controls+=@('Working|Head|Text|18|16|350|26|3||{\Title}Применяем изменения||','Working|Bar|ProgressBar|18|61|348|14|65537||||')
Import-MsiTable EventMapping 'Dialog_ Control_ Event Attribute' 's72 s50 s50 s50' 'Dialog_ Control_ Event' @('Working|Bar|SetProgress|Progress')
foreach($spec in @(
 'Complete|Капля установлена|Нажмите Alt + K или выберите «Капля» в меню «Пуск». Если сочетание ещё не работает, повторите после следующего входа в Windows.',
 'Removed|Капля удалена|Программа и общие ярлыки удалены. Личные настройки сохранены.',
 'Failed|Не удалось завершить операцию|Закройте работающую Каплю и повторите попытку. Для общей установки нужны права администратора.',
 'Cancelled|Установка отменена|Закройте это окно. Установку можно запустить снова.')){
    $id,$heading,$message=$spec.Split('|')
    $dialogs+="$id|50|50|384|160|3|Капля    /    [ProductVersion]|Done|Done|Done"
    $controls+=@(
       "$id|Logo|Bitmap|12|10|42|40|1048579||Drop||",
       "$id|Head|Text|58|18|320|32|3||{\Title}$heading||",
       "$id|Info|Text|20|62|344|46|3||$message||",
       "$id|Line|Line|0|115|384|1|3||||",
       "$id|Done|PushButton|276|126|92|23|3||Готово|Done|")
    $events+="$id|Done|EndDialog|Return|1|1"
}
Import-MsiTable Dialog 'Dialog HCentering VCentering Width Height Attributes Title Control_First Control_Default Control_Cancel' 's72 i2 i2 i2 i2 I4 L128 s50 S50 S50' Dialog $dialogs
Import-MsiTable Control 'Dialog_ Control Type X Y Width Height Attributes Property Text Control_Next Help' 's72 s50 s20 i2 i2 i2 i2 I4 S50 L0 S50 L50' 'Dialog_ Control' $controls
Import-MsiTable ControlEvent 'Dialog_ Control_ Event Argument Condition Ordering' 's72 s50 s50 l255 S255 I2' 'Dialog_ Control_ Event Argument Condition' $events

[void](Invoke-MsiMethod $db Commit)
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($summary)
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($db)
    [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($wi)
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
$out

