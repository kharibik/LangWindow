# Сборка LangWindow 3.0.1 в Visual Studio

## Инструменты

1. Установите [Visual Studio 2022](https://visualstudio.microsoft.com/vs/older-downloads/) с нагрузкой «Разработка классических приложений на C++», MSVC v143 x64 и [Windows SDK 10.0.26100.0](https://developer.microsoft.com/windows/downloads/sdk-archive/). В составе SDK нужны cppwinrt.exe, makepri.exe и rc.exe. Проверено на VS 17.14.
2. Установите [PowerShell 7](https://github.com/PowerShell/PowerShell/releases) и [Rust через rustup](https://rustup.rs/). Нужны цель x86_64-pc-windows-msvc, Cargo и документация стандартной библиотеки. При минимальной установке выполните `rustup component add rust-docs`.
3. Распакуйте исходники в короткий путь, например `C:\Dev\LangWindow`. Откройте PowerShell 7 в этой папке.

## Зависимости WinUI

Для точного совпадения с предыдущей версией сборка использует нативные файлы Windows App SDK / WinUI 2.7.2, метаданные winmd, ресурсы и VC143.CRT из [релиза 2.0.3](https://github.com/kharibik/LangWindow/releases/tag/v2.0.3). В репозитории этих библиотек нет. Сборка не использует C#-код или .NET-библиотеки предыдущей версии.

* Если 2.0.3 уже установлена в стандартный каталог, build.ps1 найдёт её автоматически. Сохраните копию файлов SDK перед обновлением.
* На чистом компьютере разработчика установите пакет 2.0.3 для текущего пользователя после ознакомления с его условиями. Если уже установлена более новая версия, используйте отдельное тестовое окружение с 2.0.3. Для сборки достаточно каталога со всеми файлами прежней установки, в том числе Microsoft.UI.Xaml.winmd. Исключите персональные INI и резервные копии. Путь к такой копии задаётся до запуска Visual Studio.

```powershell
$env:LANGWINDOW_SDK = 'C:\Dev\LangWindowSDK'
.\build.ps1 -Prepare
```

Первая команда нужна только при нестандартном размещении. Открывайте Visual Studio из этой же консоли, чтобы настройка передалась процессу. Для постоянного использования можно задать переменную среды LANGWINDOW_SDK для своего пользователя. Локальный кеш sdk-local необязателен. При первой сборке потребуются доступ к Cargo и NuGet для восстановления зависимостей. Генератор C++/WinRT использует метаданные WebView2 для разбора типов WinUI. В приложение они не включаются.

## Решение

1. Запустите Visual Studio, откройте `LangWindow.sln` и выберите **Release | x64**.
2. Нажмите Ctrl+Shift+B. Makefile-проект вызывает build.ps1. Скрипт создаёт проекции C++/WinRT, компилирует DLL Rust и приложение C++.
3. Проверьте папку `dist`. Запускайте `LangWindow.exe` вместе с библиотеками и ресурсами из этой папки. Прежде чем нажать Ctrl+F5, завершите другую запущенную версию через меню трея.
4. Для проверки без запуска обычного экземпляра выполните команды ниже. Проверка копирует INI в отдельную папку под build. Не публикуйте эту папку с локальными данными и снимками экрана.

```powershell
.\build.ps1
.\verify.ps1
```

## Установщики

Для сборки установщиков дополнительно нужны .NET Runtime 8 или 10 для запуска WiX и [Inno Setup 6.7.4](https://github.com/jrsoftware/issrc/releases/tag/is-6_7_4). [WiX 5.0.2](https://www.nuget.org/packages/wix/5.0.2) восстанавливается по SHA-256. Установите Inno Setup в стандартный каталог Program Files (x86). Затем выполните

```powershell
.\build.ps1 -Installers
.\tests\Verify-Installers.ps1
```

Сборка создаёт чистый каталог под build, тестирует его и формирует `dist\LangWindow-Setup-x64.msi` и `dist\LangWindow-Setup-x64.exe`. Для совместимости с автозапуском 2.0.3 программа устанавливается как LangWindow.Native.exe. В установочной папке ей соответствует индекс ресурсов LangWindow.Native.pri. Перед созданием MSI скрипт повторяет тесты с этой парой имён. Проверить установленную копию можно отдельно.

```powershell
.\verify.ps1 -Output "$env:LOCALAPPDATA\Programs\LangWindow" -InstalledLayout
```

Для отдельной сборки MSI без Inno Setup используйте

```powershell
$payload = "$PWD\build\publish-$([guid]::NewGuid().ToString('N'))"
.\build.ps1 -Output $payload -Stage
.\verify.ps1 -Output $payload
.\package.ps1 -Payload $payload -MsiOnly
```

В репозитории доступен ручной процесс GitHub Actions для сборки EXE из уже проверенного MSI в черновике релиза. Ему нужны номер черновика и SHA-256 MSI. Он проверяет вложенный пакет перед загрузкой EXE. Публикация релиза выполняется отдельно.
