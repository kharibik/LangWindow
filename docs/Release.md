## LangWindow 3.0.1 · Windows 10/11 x64

**Исправлен запуск установленной версии.** В 3.0.0 установщик менял имя EXE, а индекс ресурсов WinUI оставался под прежним именем. Из-за этого окно могло не открыться. Теперь оба файла имеют одинаковое базовое имя. Сборка проверяет запуск приложения в точной структуре установочного пакета и наличие индекса в MSI.

**Как обновиться с 2.0.3 или 3.0.0**

1. Если приложение запущено, выберите «Выход» в трее. Сохраните копию LangWindow.ini.
2. Установите один пакет, EXE или MSI. Предварительно удалять предыдущую версию не нужно. Установщики не подписаны, контрольные суммы опубликованы в SHA256SUMS.txt.
3. Откройте LangWindow через «Пуск». В разделе «Настройки → Язык интерфейса» доступны «Как в системе», «Русский» и «English».

Сохранились новый значок, автонастройка с приоритетом ручных правил, интерфейс на C++/WinUI 3 и движок на Rust.

**Fixed startup after installation.** The 3.0.0 installer renamed the executable without renaming its WinUI resource index. Both names now match. The build launches the staged executable and checks the resource index in the MSI.

**Upgrading from 2.0.3 or 3.0.0.** Exit LangWindow from the tray, back up LangWindow.ini and run either installer. You can upgrade in place. The installers are unsigned. See SHA256SUMS.txt for checksums. Choose **Settings → Display language → English** or **Настройки → Язык интерфейса → English**.

[Build instructions](https://github.com/kharibik/LangWindow/blob/v3.0.1/docs/Build.md) · [Test coverage](https://github.com/kharibik/LangWindow/blob/v3.0.1/docs/Verification.md) · [Previous C# release](https://github.com/kharibik/LangWindow/releases/tag/v2.0.3)
