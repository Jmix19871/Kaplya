# 💧 Kaplya | Liquid Glass taskbar for Windows 11

**A customizable Windows 11 taskbar and desktop with translucent glass islands, fluid animations and quick access to your favorite apps.**

[🇷🇺 Русская версия и документация](#русская-версия) • [Features](#features) • [Installation](#installation) • [Build from source](#build-from-source)

[![Download Windows 11 x64](https://img.shields.io/badge/Download-Windows%2011%20x64-087EA4?style=for-the-badge)](https://github.com/Jmix19871/Kaplya/releases/tag/v4.7.22) [![Version](https://img.shields.io/badge/Version-4.7.22%20beta-5169A0?style=for-the-badge)](https://github.com/Jmix19871/Kaplya/releases/tag/v4.7.22)

![Kaplya desktop concept](https://github.com/Jmix19871/Kaplya/releases/download/v4.7.18/Kaplya_Desktop_Demo.png)

*Illustration based on the Kaplya interface; neutral demo data.*

## See Kaplya in action

![Kaplya feature demo: music controls, glass settings and hover folders](kaplya-demo.gif)

*Short demonstration from earlier footage with neutral content and English captions.*

## Features

| | |
| --- | --- |
| 🫧 **Liquid Glass** | Translucent islands, adjustable appearance, light and dark themes; optional cursor effects. |
| 🧩 **Modular taskbar** | Separate or unified islands, drag to reorder, pin/unpin app shortcuts, auto-hide over windows. |
| 🔍 **App launcher** | Search installed apps, switch between running windows, preview windows, custom context menus. |
| 🎵 **Music** | Live spectrum, play/pause, previous/next, volume and available track information and seeking in compatible players. |
| 📂 **Desktop folders** | Categorized glass folders that open on hover. |
| ⚙️ **Quick settings** | Network status, Bluetooth, audio, keyboard layout, system tray and calendar controls. |
| 📊 **Hardware monitoring** | CPU, RAM and GPU metrics; double-click to open Task Manager. CPU sensor and device battery readings depend on available hardware data. |
| 🔔 **Notifications** | Notification island and Windows Security shortcut; availability of counts depends on Windows and app support. |
| 🤖 **ChatGPT shortcut** | Optional assistant island with desktop-app or web access. |
| 🌐 **Personalization** | English and Russian UI, wallpapers and animation modes at 60/120/180 FPS. |
| 🔄 **Updates** | Built-in update checks and MSI installation from the official GitHub release feed (4.7.20+). |

## Installation

1. Download [Kaplya-Setup-4.7.22-x64.msi](https://github.com/Jmix19871/Kaplya/releases/download/v4.7.22/Kaplya-Setup-4.7.22-x64.msi) from the official [release page](https://github.com/Jmix19871/Kaplya/releases/tag/v4.7.22).
2. Compare the SHA-256 checksum with the published checksum. Run the MSI and confirm the Windows installer prompt.
3. Press **Alt + K** to launch or close the installed taskbar. Startup can be disabled in Kaplya settings.
4. To uninstall, use Windows **Settings → Apps → Installed apps**.

> **Public beta:** Windows 11 x64. The MSI is currently unsigned; Windows may display an unknown-publisher warning. Download only from this repository and do not disable Windows security. Windows 10 compatibility has not been verified.

### Updating

From 4.7.20 onward, check for updates in Kaplya settings. Keep the official feed address exactly as written:

`https://raw.githubusercontent.com/Jmix19871/Kaplya/main/update.txt`

Confirm the download and installation. Older versions require manual installation of a newer MSI from the release page. A custom feed opens the release page rather than installing automatically.

## What's new in 4.7.22

- Frosted glass in both themes keeps menu text readable while retaining liquid animations and three density settings.
- Seek through supported media players; click, drag, or use the keyboard.
- Double-click CPU/RAM/GPU to open Windows Task Manager.
- Network status shows Ethernet, Wi-Fi and limited/offline connection states as reported by Windows.
- CPU temperature and power appear when local sensor data is available; otherwise the interface explains the missing data.

The Windows test report covers 19 CHECK runs, both themes and languages, WPF animation modes, system media session seeking and a local MSI upgrade from 4.7.21 with settings preserved. Actual third-party player compatibility, physical CPU sensor accuracy and live in-app upgrading to 4.7.22 have not been fully verified. See the [release notes](https://github.com/Jmix19871/Kaplya/releases/tag/v4.7.22).

Version 4.7.21 previously improved search responsiveness in measured tests. [4.7.21 release notes](https://github.com/Jmix19871/Kaplya/releases/tag/v4.7.21).

## Build from source

Requirements: Windows 11 x64, .NET Framework 4.8 with WPF, PowerShell 7 x64 and .NET SDK 8 or later. Run from a writable checkout directory.

~~~powershell
$ErrorActionPreference = 'Stop'
& .\work\src\build.ps1 -Destination .\outputs
(Get-Item .\outputs\Kaplya.exe).VersionInfo.FileVersion
~~~

For complete build, installer, test and release-feed instructions, see the [Russian technical documentation below](#требования-для-сборки). Source files are in `work/src`, installer scripts are in `work/setup`.

## Feedback

Enjoy Kaplya? A ⭐ helps other people discover the project. Please [report bugs and share feature requests](https://github.com/Jmix19871/Kaplya/issues); include your Kaplya and Windows versions and steps to reproduce the issue. Avoid sharing any private data in screenshots.

## Русская версия

### Капля (Kaplya) 4.7.22

Панель для Windows 11 x64 с эффектом стекла. Поддерживает закреплённые приложения, поиск, переключение окон, управление музыкой, календарь и быстрые настройки. В 4.7.22 добавлены перемотка для совместимых проигрывателей, индикатор сети и запуск Диспетчера задач двойным нажатием на CPU/RAM/GPU. Температура и мощность CPU отображаются при наличии доступного локального датчика. В версии 4.7.20 появилась встроенная установка обновлений с GitHub Releases.

В настройках откройте «Панель Капли» → «Вид островков». Выберите «Один общий» для непрерывного контура или «Раздельные» для отдельных островков. Выбор сохраняется в профиле. Порядок блоков и возможность перетаскивания сохраняются в обоих режимах.

[**Скачать Каплю 4.7.22 для Windows 11 x64**](https://github.com/Jmix19871/Kaplya/releases/tag/v4.7.22)

### Демонстрационные визуализации

Иллюстрации по мотивам реальных снимков интерфейса с нейтральными данными и фоном (режим раздельных островков).

![Рабочий стол Капли](https://github.com/Jmix19871/Kaplya/releases/download/v4.7.18/Kaplya_Desktop_Demo.png)

![Обзор возможностей](https://github.com/Jmix19871/Kaplya/releases/download/v4.7.18/Kaplya_Features_Demo.png)

## Требования для сборки

- Windows 11 x64 с .NET Framework 4.8 или новее и WPF.
- PowerShell 7 x64 и .NET SDK 8 или новее. Скрипты ищут компилятор Roslyn в стандартной папке SDK под Program Files. Команда dotnet должна быть доступна в PATH.
- Для MSI используются встроенные Windows Installer (COM), makecab.exe и System.Drawing. Для перекомпиляции шейдера нужна системная d3dcompiler_47.dll.

Проверено на Windows 11 x64 с PowerShell 7.6.9 и .NET SDK 9.0.320. Сборка не скачивает пакеты. Выполняйте команды из корня распакованного проекта в папке с правом записи.

## Сборка приложения

~~~powershell
$ErrorActionPreference = 'Stop'
& .\work\src\build.ps1 -Destination .\outputs
(Get-Item .\outputs\Kaplya.exe).VersionInfo.FileVersion
~~~

Ожидаемая версия EXE — 4.7.22.0. Скрипт использует ресурс work/src/Refract.ps. Если меняли исходник Refract.hlsl, перед сборкой приложения выполните следующую команду.

~~~powershell
& .\work\src\CompileShader.ps1
~~~

## Проверки

~~~powershell
& .\work\src\build.ps1 -Destination .\outputs\tests -Test
Push-Location .\outputs\tests
try {
    foreach ($case in 'light-glass-test','spectrum-test','running-apps-test','surfaces','preferences','tray-menu-test','feed-test') {
        & .\Check.exe $case
        if ($LASTEXITCODE -ne 0) { throw "Test failed - $case" }
    }
} finally { Pop-Location }
~~~

На интерактивном рабочем столе Windows можно проверить переключение режимов командой `.\outputs\tests\Check.exe island-layout-test`. Запускайте её из отдельной тестовой папки с соответствующим относительным путём к Check.exe. Тест использует свой профиль в текущей папке.

## Создание установщика

Сначала соберите приложение в outputs. Скрипт берёт версию из EXE, компилирует вспомогательную программу MsiLifecycle.cs и создаёт MSI в новой подпапке work/setup/build-release-*. Следующие команды копируют его в outputs и выводят SHA-256.

~~~powershell
$msi = & .\work\setup\Build-Installer.ps1
Copy-Item -LiteralPath $msi -Destination .\outputs -Force
Get-FileHash .\outputs\Kaplya-Setup-4.7.22-x64.msi -Algorithm SHA256
~~~

Отдельные сборки MSI имеют собственные идентификаторы пакетов. Проверяйте опубликованный контрольный хеш на соответствующем готовом файле. Для нового выпуска измените первые три компонента AssemblyVersion в work/src/Kaplya.cs, оставив четвёртый равным нулю. Сохраните UpgradeCode для обновления ранее установленных версий.

## Установка и использование

Запустите Kaplya-Setup-4.7.22-x64.msi с подтверждением прав администратора. Установка выполняется для всех пользователей. Чтобы обновить приложение, запустите более новый MSI из той же серии. Для удаления используйте раздел «Установленные приложения» в параметрах Windows.

- Alt + K запускает или закрывает установленную панель через ярлык в меню «Пуск». Простая сборка EXE этот ярлык не устанавливает.
- Автозагрузка по умолчанию включена. Каждый пользователь может отключить её в настройках панели.
- При включённом оптическом эффекте приложение обрабатывает участок экрана возле указателя. Параметры профиля хранятся локально.
- Адрес https://raw.githubusercontent.com/Jmix19871/Kaplya/main/update.txt встраивается из work/src/ReleaseFeed.txt. Собственный адрес пользователя или явно сохранённое пустое значение имеют приоритет. При проверке используется TLS 1.2 с системной проверкой сертификатов, без автоматических перенаправлений.

Исходники и графические ресурсы находятся в work/src, скрипт создания MSI и его вспомогательная программа — в work/setup. Установщик распространяется отдельно от архива исходников.

## Проверка встроенного источника

Для сетевого теста используйте готовый EXE. Команда выполняет тот же запрос и разбор ответа, что и кнопка проверки обновлений. Она использует только встроенный адрес, не читает сохранённые настройки и не запускает установку.

~~~powershell
& .\outputs\Kaplya.exe --check-default-feed 2>&1 | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Feed check failed' }
~~~

При успехе выводятся HTTP 200 и версия из манифеста. В файле манифеста должны быть отдельные строки version= и url= с номером версии и HTTPS-ссылкой. Меняйте опубликованный манифест только после публикации соответствующего релиза.

## Установка обновлений

Откройте настройки и нажмите «Проверить». При наличии новой версии нажмите «Обновить». Для встроенной установки требуется подтвердить загрузку. Капля показывает прогресс и проверяет пакет. До конца проверки можно закрыть меню для отмены. Затем Капля закрывается, возвращает системную панель задач и запускает Windows Installer через запрос повышения прав. После установки откройте Каплю сочетанием Alt + K.

Старый манифест с двумя полями version и url открывает страницу выпуска. Пользовательский канал также работает только как ссылка. Установка доступна для встроенного официального источника с четырьмя полями. Некорректный или неполный набор параметров загрузки отклоняется.

Загружается только пакет Jmix19871/Kaplya по точному пути версии. Допустимо одно HTTPS-перенаправление от GitHub к release-assets.githubusercontent.com. Лимит загрузки составляет 64 МиБ. Windows Attachment Services проверяет загрузку. Затем проверяются SHA-256, версия пакета, версия Kaplya.exe, название, производитель, коды продукта и семейства MSI. SHA-256 подтверждает соответствие манифесту. Защита репозитория важна, поскольку манифест и релиз имеют общий источник доверия.

Скрипт сборки встраивает в Kaplya.exe помощник из UpdateLauncher.cs и UpdatePackage.cs. Вспомогательный процесс ждёт завершения приложения и удерживает проверенный файл открытым только для чтения до конца установки. Файлы пакета размещаются в локальном профиле пользователя в KaplyaDock\Updates. Для замены используется штатная транзакция Windows Installer с откатом, без ручной перезаписи файлов программы.

## Подготовка выпуска

~~~powershell
& .\work\setup\New-ReleaseDraft.ps1 -MsiPath .\outputs\Kaplya-Setup-4.7.22-x64.msi
~~~

Команда создаёт рядом с готовым пакетом файл .sha256 и локальный черновик update-4.7.22.candidate.txt. Подписывать MSI при наличии сертификата нужно до расчёта хеша. Сначала опубликуйте релиз с тегом v4.7.22 и тем же MSI. Скачайте вложение из опубликованного релиза и сверьте хеш. Только после этого можно перенести содержимое черновика в update.txt основной ветки. Пользователи версий до 4.7.20 переходят на страницу релиза и запускают MSI вручную.

Локальная проверка MSI сверяет идентификатор продукта и версию с текущей сборкой CHECK. Передайте ожидаемый хеш из доверенного источника.

~~~powershell
& .\outputs\tests\Check.exe msi-test .\outputs\Kaplya-Setup-4.7.22-x64.msi $expectedSha256
~~~

Сетевой тест загрузки контрольного релиза 4.7.19 без запуска установщика выполняется в папке с тестовой сборкой. Он также проверяет отказ для подменённых URL, хеша и версии.

~~~powershell
& .\outputs\tests\Check.exe update-test 0945A1B623724C45A6A129D7F10416AB9BFB5BF1DB9BCE98BDC6B8276EB8EE2B
~~~
