<img src="Assets/LangWindow.png" width="104" alt="LangWindow">

# LangWindow · Язык окон

[Русский](#ru) · [English](#en) · [Deutsch](docs/README.de.md) · [Español](docs/README.es.md) · [简体中文](docs/README.zh-CN.md)

[Releases](https://github.com/kharibik/LangWindow/releases) · [C# 2.0.3](https://github.com/kharibik/LangWindow/tree/legacy/csharp)

**3.0.1** · Если установленная 3.0.0 не открывается, установите [исправленную версию](https://github.com/kharibik/LangWindow/releases/latest) поверх неё.

If 3.0.0 won't open after installation, [upgrade in place](https://github.com/kharibik/LangWindow/releases/latest) to 3.0.1 or later.

<a id="ru"></a>
## Русский

Перешли из редактора кода в Telegram и начали писать в английской раскладке? LangWindow выбирает язык ввода при переходе в другое приложение. Если вы вручную переключили раскладку, программа оставит её в покое до следующего перехода.

**[Скачать для Windows 10 и 11 x64](https://github.com/kharibik/LangWindow/releases/latest)** · Windows 10 версии 1809 или новее.

1. Если работает предыдущая версия, выберите «Выход» в трее. Сохраните копию `%LOCALAPPDATA%\Programs\LangWindow\LangWindow.ini`.
2. Установите один пакет из релиза. EXE и MSI используют одну установку для текущего пользователя. При обновлении с 2.0.3 путь к INI сохраняется. Установщики не подписаны, контрольные суммы приведены в SHA256SUMS.txt.
3. Откройте LangWindow через «Пуск». При первом открытии можно выбрать автонастройку. Она предложит русский для известных браузеров и мессенджеров, английский для редакторов кода, терминалов и игр. Выбор «Да» добавляет отсутствующие правила. «Нет» сохраняет текущую конфигурацию.
4. В «Приложениях» найдите программу или добавьте EXE. Назначьте EN, RU или «Не менять». Можно отметить несколько строк и применить правило сразу ко всем. Язык по умолчанию действует на программы без правила. «Мои правила» показывает исключения.
5. В **Настройки → Язык интерфейса** выберите «Русский», «English» или «Как в системе». Изменения видны сразу. Выбор языка меню независим от раскладки клавиатуры.

Закрытие окна скрывает его в трей. Там доступны пауза, автозапуск, настройки и выход. Для переключения нужны установленные раскладки. Окна с повышенными правами, защищённые приложения, общие хосты консолей и некоторые приложения Store могут не принимать переключение. Правила различают имена EXE, а не сайты или вкладки.

<a id="en"></a>
## English

LangWindow sets your keyboard layout when you switch apps. Use English in your code editor and Russian in a messenger. If you switch manually while typing, your choice stays in effect until you change apps.

**[Download for Windows 10 and 11 x64](https://github.com/kharibik/LangWindow/releases/latest)** · Requires Windows 10 version 1809 or later.

1. Exit the previous copy from the tray and back up `%LOCALAPPDATA%\Programs\LangWindow\LangWindow.ini`. Run one installer. The EXE and MSI share the same per-user installation. The setup files are unsigned. The release includes SHA256SUMS.txt.
2. Launch LangWindow from Start. Optional first-run setup adds Russian for recognized messaging apps and browsers, English for code editors, terminals and games. Your existing rules always win. Choose **No** to leave them unchanged.
3. Search **Apps** or choose **Add EXE**. Assign EN, RU or **Keep current**. Select multiple apps to edit them together. Set a default layout for apps without rules. Review exceptions in **My rules**.
4. Choose **Settings → Display language → English**. In Russian, select **Настройки → Язык интерфейса → English**. The system option selects Russian for a Russian Windows UI and English otherwise.

Closing the window hides it in the tray. Both keyboard layouts must be installed to use both. Elevated windows, protected applications, shared console hosts and some Store apps may limit switching. Rules match executable names, not individual websites or tabs.

## Privacy and implementation

LangWindow runs locally without keystroke capture, telemetry or network access. Windows foreground events trigger the Rust engine. The UI uses C++/WinRT and WinUI 3. No browser engine or .NET runtime is included. Settings are stored beside the executable. LangWindow writes a backup before replacing an existing INI. The separate `LangWindow.first-run` file records the first-run choice.

## Deployment

Read the [third-party conditions](licenses/Third-Party-Terms.ru.txt) and [Microsoft license](licenses/WindowsAppSDK-2.7.2-LICENSE.txt) before deployment. Only if you accept those terms, use **one** of these silent installation commands. Uninstalling via Windows leaves your INI in place.

```powershell
.\LangWindow-Setup-x64.exe /VERYSILENT /NORESTART /ACCEPTTERMS=1
msiexec.exe /i LangWindow-Setup-x64.msi /qn /norestart LW_ACCEPTTERMS=1
```

## Source and licenses

[Visual Studio build](docs/Build.md) · [Feature inventory](docs/Inventory.md) · [Tests and limitations](docs/Verification.md) · [Previous C# release](https://github.com/kharibik/LangWindow/releases/tag/v2.0.3)

Собственный код LangWindow распространяется по [0BSD](LICENSE). Сторонние компоненты сохраняют свои лицензии. Условия 0BSD не распространяются на логотипы, товарные знаки и системные шрифты.

Original LangWindow code is available under [0BSD](LICENSE). Third-party libraries, logos, trademarks and system fonts are excluded. See [Third-party notices](THIRD-PARTY-NOTICES.md).
