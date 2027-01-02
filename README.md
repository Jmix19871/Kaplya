# 💧 Kaplya | Liquid Glass taskbar for Windows 11

**A customizable Windows 11 taskbar and desktop with translucent glass islands, fluid animations and quick access to your favorite apps.**

> [!IMPORTANT]
> **🚀 Development announcement | Kaplya's next chapter**
>
> I'm preparing to migrate Kaplya's core code to Rust. My goal is to build a more responsive, flexible and customizable desktop experience while preserving the signature Liquid Glass style.
>
> I plan to expand personalization: more control over individual islands, their appearance, placement, behavior and available features.
>
> **🇷🇺 Новости разработки | Следующий этап Капли**
>
> Я готовлю переход кода Капли на язык программирования Rust. Моя цель — сделать Каплю более отзывчивой и гибкой, сохранив её фирменный стиль жидкого стекла.
>
> Планирую расширить возможности индивидуальной настройки: больше свободы в выборе островков, их внешнего вида, расположения, поведения и функций.
>
> Это планы дальнейшего развития, а не уже выпущенное обновление. Сроки перехода пока не объявлены. / This is a development roadmap, not a released update. No release date has been announced.
>
> 💬 [Предложить идеи и настройки / Share your ideas](https://github.com/Jmix19871/Kaplya/issues)

[🇷🇺 Русская версия и документация](#русская-версия) • [Features](#features) • [Installation](#installation) • [Build from source](#build-from-source)

[![Download Windows 11 x64](https://img.shields.io/badge/Download-Windows%2011%20x64-087EA4?style=for-the-badge)](https://github.com/Jmix19871/Kaplya/releases/tag/v4.7.24) [![Version](https://img.shields.io/badge/Version-4.7.24%20beta-5169A0?style=for-the-badge)](https://github.com/Jmix19871/Kaplya/releases/tag/v4.7.24)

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
| 🔍 **App launcher** | Categorized app library, search installed apps, switch between running windows, preview windows, custom context menus. |
| 🎵 **Music** | Live spectrum, play/pause, previous/next, volume and available track information and seeking in compatible players. |
| 📂 **Desktop folders** | Categorized glass folders that open on hover. |
| ⚙️ **Quick settings** | Network status, Bluetooth, audio, keyboard layout, system tray and calendar controls. |
| 📊 **Hardware monitoring** | CPU, RAM and GPU metrics; double-click to open Task Manager. CPU sensor and device battery readings depend on available hardware data. |
| 🔔 **Notifications** | Notification island and Windows Security shortcut; availability of counts depends on Windows and app support. |
| 🤖 **ChatGPT shortcut** | Optional assistant island with desktop-app or web access. |
| 🌐 **Personalization** | English and Russian UI, six 4K mood wallpapers and animation modes at 60/120/180 FPS. |
| 🔄 **Updates** | Built-in update checks and MSI installation from the official GitHub release feed (4.7.20+); RSA-PSS verification from 4.7.23. |

## Installation

1. Download [Kaplya-Setup-4.7.24-x64.msi](https://github.com/Jmix19871/Kaplya/releases/download/v4.7.24/Kaplya-Setup-4.7.24-x64.msi) from the official [release page](https://github.com/Jmix19871/Kaplya/releases/tag/v4.7.24).
2. Compare the SHA-256 checksum with the published checksum. Run the MSI and confirm the Windows installer prompt.
3. Press **Alt + K** to launch or close the installed taskbar. Startup can be disabled in Kaplya settings.
4. To uninstall, use Windows **Settings → Apps → Installed apps**.

> **Public beta:** Windows 11 x64. The MSI has no Authenticode signature; Windows may display an unknown-publisher warning. Its separate application release signature does not establish a Windows publisher. Download only from this repository and do not disable Windows security. Windows 10 compatibility has not been verified.

### Updating

From 4.7.20 onward, check for updates in Kaplya settings. Keep the official feed address exactly as written:

`https://raw.githubusercontent.com/Jmix19871/Kaplya/main/update.txt`

Confirm the download and installation. From version 4.7.23, the client verifies the additional release signature. Older clients do not verify it. Older versions require manual installation of a newer MSI from the release page. A custom feed opens the release page rather than installing automatically.

## What's new in 4.7.24

- Categorized App Library with search across all categories, Start menu shortcuts, supported Steam links, pinned apps and registered Microsoft Store apps.
- Six embedded 4K Mood Collection wallpapers with previews and explicit user selection.
- Release integrity: SHA-256, RSA-PSS verification against the existing public release key, MSI identity/version and all six embedded wallpaper resources checked. Windows runtime, installation and Defender were not independently retested in the cloud for this release.

### Changes introduced in 4.7.23

- Improved legibility in light and dark themes, while preserving Liquid Glass motion and three glass densities.
- Track seeking for compatible players, a Windows network-status indicator and Task Manager on double-click of CPU/RAM/GPU.
- New Wi-Fi networks now connect through the native Windows interface; Kaplya does not request or construct a Wi-Fi password profile.
- Screen refraction, audio analysis and notification counters are opt-in for new profiles. Existing preferences are retained.
- Custom assistant/update addresses are protected for the current Windows user using DPAPI.
- Built-in updates on 4.7.23 and later use RSA-PSS/SHA-256 release signatures in addition to package integrity and identity checks.

The 4.7.23 Windows verification report records 15 CHECK runs, clean installation/uninstallation and an upgrade from 4.7.22 in Windows Sandbox. Microsoft Defender found no threats in the six tested files with security intelligence version 1.469.20.0. These are test results, not a guarantee or a Microsoft certification. The installer still has no Authenticode publisher signature. Live in-app installation of the new release and real-world Wi-Fi/media compatibility have not been fully tested.

Version 4.7.21 previously improved search responsiveness in measured tests. [4.7.21 release notes](https://github.com/Jmix19871/Kaplya/releases/tag/v4.7.21). Version 4.7.22 was not publicly released.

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

### Капля (Kaplya) 4.7.24

Панель для Windows 11 x64 с эффектом стекла. Поддерживает закреплённые приложения, поиск, переключение окон, управление музыкой, календарь и быстрые настройки. В 4.7.23 добавлены перемотка для совместимых проигрывателей, индикатор сети и запуск Диспетчера задач двойным нажатием на CPU/RAM/GPU. Температура и мощность CPU отображаются при наличии доступного локального датчика. В версии 4.7.20 появилась встроенная установка обновлений с GitHub Releases.

В 4.7.24 добавлены библиотека приложений с автоматическими категориями и поиском, шесть встроенных обоев Mood Collection в 4K, а также их предварительный просмотр. Обои меняются только по выбору пользователя.

В настройках откройте «Панель Капли» → «Вид островков». Выберите «Один общий» для непрерывного контура или «Раздельные» для отдельных островков. Выбор сохраняется в профиле. Порядок блоков и возможность перетаскивания сохраняются в обоих режимах.

[**Скачать Каплю 4.7.24 для Windows 11 x64**](https://github.com/Jmix19871/Kaplya/releases/tag/v4.7.24)

### Демонстрационные визуализации

Иллюстрации по мотивам реальных снимков интерфейса с нейтральными данными и фоном (режим раздельных островков).

![Рабочий стол Капли](https://github.com/Jmix19871/Kaplya/releases/download/v4.7.18/Kaplya_Desktop_Demo.png)

![Обзор возможностей](https://github.com/Jmix19871/Kaplya/releases/download/v4.7.18/Kaplya_Features_Demo.png)

## Требования для сборки

- Windows 11 x64 с .NET Framework 4.8 или новее и WPF.
- PowerShell 7 x64 и .NET SDK 8 или новее. Скрипты ищут компилятор Roslyn в стандартной папке SDK под Program Files. Команда dotnet должна быть доступна в PATH.
- Для MSI используются встроенные Windows Installer (COM), makecab.exe и System.Drawing. Для перекомпиляции шейдера нужна системная d3dcompiler_47.dll.

Предыдущая версия проверялась на Windows 11 x64 с PowerShell 7.6.9 и .NET SDK 9.0.320. Сборка не скачивает пакеты. Выполняйте команды из корня распакованного проекта в папке с правом записи.

## Сборка приложения

~~~powershell
$ErrorActionPreference = 'Stop'
& .\work\src\build.ps1 -Destination .\outputs
(Get-Item .\outputs\Kaplya.exe).VersionInfo.FileVersion
~~~

Ожидаемая версия EXE — 4.7.24.0. Скрипт использует ресурс work/src/Refract.ps. Если меняли исходник Refract.hlsl, перед сборкой приложения выполните следующую команду.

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
Get-FileHash .\outputs\Kaplya-Setup-4.7.24-x64.msi -Algorithm SHA256
~~~

Отдельные сборки MSI имеют собственные идентификаторы пакетов. Проверяйте опубликованный контрольный хеш на соответствующем готовом файле. Для нового выпуска измените первые три компонента AssemblyVersion в work/src/Kaplya.cs, оставив четвёртый равным нулю. Сохраните UpgradeCode для обновления ранее установленных версий.

## Установка и использование

Запустите Kaplya-Setup-4.7.24-x64.msi с подтверждением прав администратора. Установка выполняется для всех пользователей. Чтобы обновить приложение, запустите более новый MSI из той же серии. Для удаления используйте раздел «Установленные приложения» в параметрах Windows.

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

При успехе выводятся HTTP 200 и версия из манифеста. В файле манифеста должны быть отдельные строки version= и url= с номером версии и HTTPS-ссылкой; для встроенной установки с 4.7.23 обязательны также msi_url, sha256 и signature. Меняйте опубликованный манифест только после публикации соответствующего релиза.

## Установка обновлений

Откройте настройки и нажмите «Проверить». При наличии новой версии нажмите «Обновить». Для встроенной установки требуется подтвердить загрузку. Капля показывает прогресс и проверяет пакет. До конца проверки можно закрыть меню для отмены. Затем Капля закрывается, возвращает системную панель задач и запускает Windows Installer через запрос повышения прав. После установки откройте Каплю сочетанием Alt + K.

Старый манифест с двумя полями version и url открывает страницу выпуска. Пользовательский канал также работает только как ссылка. Установка доступна для встроенного официального источника с пятью полями (version, url, msi_url, sha256, signature). Некорректный или неполный набор параметров загрузки отклоняется.

Загружается только пакет Jmix19871/Kaplya по точному пути версии. Допустимо одно HTTPS-перенаправление от GitHub к release-assets.githubusercontent.com. Лимит загрузки составляет 64 МиБ. Windows Attachment Services проверяет загрузку. Затем проверяются SHA-256, версия пакета, версия Kaplya.exe, название, производитель, коды продукта и семейства MSI. Для встроенной установки с версии 4.7.23 обязательна подпись RSA-PSS с SHA-256. И приложение, и помощник перед запуском Windows Installer проверяют подпись, хеш, версию и идентификаторы. Без подписи новая версия с полями MSI отвергается. Двухполевая ссылка не разрешает установку.

## Конфиденциальность

В новом профиле анализ системного звука, счётчики уведомлений и преломление участка экрана отключены. При обновлении сохраняется выбор пользователя. Для переключения окон используются их названия и значки. Пароль новой сети вводится в системном интерфейсе Windows. Пользовательские адреса Dot и ленты в настройках и их рабочей резервной копии защищены Windows DPAPI текущего пользователя. Это не защищает от процессов с теми же правами. Не помещайте токены в адреса. Старые внешние копии настроек не меняются.

## Подготовка выпуска

Сборка EXE и MSI и обычные тесты не требуют закрытого ключа. Следующая команда доступна только владельцу ключа Kaplya.Release.v1 в профиле Windows. Скрипт не публикует файлы. Он создаёт .sha256, .sig и локальный манифест с полем signature. Подписывается ASCII-строка из трёх строк Kaplya/MSI/x64/v1, версии x.y.z и SHA-256 в верхнем регистре, разделитель LF без завершающего перевода строки. Открытый ключ ReleaseKey.b64 встроен в обе программы. При потере ключа потребуется вручную установить сборку с новым открытым ключом.

~~~powershell
$msi = '.\outputs\Kaplya-Setup-4.7.24-x64.msi'
& .\work\setup\New-ReleaseDraft.ps1 -MsiPath $msi
& .\outputs\tests\Check.exe msi-test $msi (Get-FileHash $msi).Hash
& .\outputs\tests\Check.exe update-test .\outputs\update-4.7.24.candidate.txt $msi
~~~

Проверка update-test работает без сети и установки. Для ручной установки сверяйте SHA-256 с полученным независимо значением. Отдельная подпись обновлений не подтверждает издателя в Windows. Без Authenticode возможны предупреждения. Не отключайте защиту.
