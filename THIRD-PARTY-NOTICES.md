# Сторонние компоненты «Языка окон» 2.0.3

[0BSD](LICENSE) относится к авторскому коду проекта. Она не заменяет условий для файлов других правообладателей. [Условия для пользователей и распространителей](licenses/Third-Party-Terms.ru.txt) показываются перед установкой. Полные документы хранятся локально. Установщики и программа не загружают их из Интернета.

## Что установлено вместе с программой

| Поставщик и компонент | Документы и происхождение |
|---|---|
| .NET Foundation и участники проекта, .NET Runtime win-x64 и apphost 10.0.16 | [MIT](licenses/DotNet-Runtime-10.0.16-LICENSE.txt) и [уведомления](licenses/DotNet-Runtime-10.0.16-THIRD-PARTY-NOTICES.txt). Пакеты [Runtime](https://www.nuget.org/packages/Microsoft.NETCore.App.Runtime.win-x64/10.0.16) и [Host](https://www.nuget.org/packages/Microsoft.NETCore.App.Host.win-x64/10.0.16). Хост входит в LangWindow.Native.exe. |
| Microsoft, Windows App SDK 2.7.2 | [Условия Microsoft](licenses/WindowsAppSDK-2.7.2-LICENSE.txt) одинаковы в Base, Foundation, InteractiveExperiences, Runtime и WinUI. Отдельные уведомления для [Runtime и Base](licenses/WindowsAppSDK-2.7.2-NOTICE.txt) и для [WinUI](licenses/WinUI-2.7.2-NOTICE.txt). [Официальные условия для двоичного пакета](https://www.nuget.org/packages/Microsoft.WindowsAppSDK.WinUI/2.7.2/License). |
| Microsoft, Windows SDK .NET Ref 10.0.26100.57 | Microsoft.Windows.SDK.NET.dll и WinRT.Runtime.dll из lib/net8.0. [Условия Windows SDK в RTF](licenses/Windows-SDK-LICENSE.rtf), [источник](https://aka.ms/WinSDKLicenseURL) и [разрешённые файлы](https://learn.microsoft.com/en-us/legal/windows-sdk/redist#microsoftwindowssdknetref). Используются для вызовов WinRT. |
| Microsoft, Visual C++ 2022 x64 | [Условия Visual Studio 2022 Community в DOCX](licenses/VS-2022-Community-LICENSE.docx), [источник](https://visualstudio.microsoft.com/license-terms/vs2022-ga-community/), [список REDIST](https://learn.microsoft.com/en-us/visualstudio/releases/2022/redistribution#visual-c-runtime-files). Папка VC/Redist/MSVC/14.44.35112/x64/Microsoft.VC143.CRT, версия файлов 14.44.35211.0. |

Приложение поставляет локальные копии concrt140.dll, msvcp140.dll, msvcp140_1.dll, msvcp140_2.dll, msvcp140_atomic_wait.dll, msvcp140_codecvt_ids.dll, vccorlib140.dll, vcruntime140.dll, vcruntime140_1.dll и vcruntime140_threads.dll. Установка не заменяет системные библиотеки и не устанавливает Visual Studio. Файлы из debug_nonredist не распространяются.

## Установщики и инструменты

- [Inno Setup 6.7.4](https://github.com/jrsoftware/issrc/releases/tag/is-6_7_4) от Jordan Russell и Martijn Laan формирует EXE. [Лицензия Inno Setup](licenses/Inno-Setup-6.7.4-LICENSE.txt). Сведения об авторах и адреса в движке сохранены.
- [WiX 5.0.2](https://www.nuget.org/packages/wix/5.0.2) формирует MSI. [Лицензия инструмента MS-RL](licenses/WiX-5.0.2-LICENSE.txt). Компиляторы WiX и Inno Setup в приложение не входят.
- .NET SDK 10.0.405, Windows SDK BuildTools 10.0.26100.9457 и BuildTools.MSIX 1.7.251221100 используются только при сборке. Дистрибутив не передаёт права на инструменты разработки или их установку.
- Имена продуктов, знаки, сторонние значки и системные шрифты принадлежат их правообладателям. Шрифты Windows не распространяются. На демонстрационных снимках использованы вымышленные записи без значков сторонних программ.

## Для тех, кто выпускает бинарные сборки

Право выпускать собственный код по 0BSD не заменяет прав на распространение двоичных компонентов. Проверьте применимость вашей лицензии Visual Studio к издателю и проекту. В частности, Community разрешает индивидуальную разработку собственных приложений и предусматривает отдельное основание для разработки открытых проектов под одобренными OSI лицензиями. У других сценариев использования организациями есть ограничения. Для копий CRT требуется соблюдение раздела 4 и списка REDIST. Передавайте только неизменённые разрешённые файлы.

Соблюдайте [раздел 3 условий Windows App SDK](licenses/WindowsAppSDK-2.7.2-LICENSE.txt), условия распространения Windows SDK и Visual Studio. Требуются существенная функциональность приложения, защита распространяемого кода и Microsoft в условиях для внешних пользователей и распространителей, сохранение уведомлений и выполнение иных обязанностей издателя. В частности, §3(b)(iii) Windows App SDK оговаривает защиту Microsoft от претензий и возмещение расходов с исключением для претензий, основанных исключительно на неизменённом распространяемом коде. У Windows SDK есть отдельные обязательства. Экран принятия условий не снимает с издателя эти обязанности.
