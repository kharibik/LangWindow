## LangWindow 3.0.0 · Windows 10/11 x64

**Русский**

Теперь можно выбрать язык интерфейса в **Настройки → Язык интерфейса → English / Русский / Как в системе**. Выбор применяется сразу и не меняет правила раскладки. Новый значок виден в окне приложения, трее и ярлыках.

* Интерфейс на C++/WinRT и WinUI 3, движок на Rust. Раскладка меняется при переходе в другое приложение. Переключать её вручную внутри окна можно как раньше.
* При первом открытии можно принять или отклонить автонастройку. Она добавляет только отсутствующие правила для распознанных программ.
* Сохранены настройки из 2.0.3. Переходы между разделами больше не сдвигают страницу по горизонтали.

**Обновление.** Завершите предыдущую версию через значок в трее. Сохраните копию LangWindow.ini и запустите один из установщиков x64. Удалять 2.0.3 заранее не нужно. Установщики не подписаны. Суммы файлов находятся в SHA256SUMS.txt.

**English**

Select **Settings → Display language → English / Русский / Use system setting**. The language changes immediately without affecting keyboard layouts. This version includes new artwork, a native C++/WinUI 3 interface, a Rust engine and optional first-run setup. Existing rules take priority. Page changes no longer slide sideways.

**Upgrading.** Exit the previous version from the tray, keep a copy of LangWindow.ini and run one x64 installer. Setup upgrades 2.0.3 in place. The installers are unsigned. Check SHA256SUMS.txt before installing.

[Build instructions](https://github.com/kharibik/LangWindow/blob/v3.0.0/docs/Build.md) · [Test coverage and limitations](https://github.com/kharibik/LangWindow/blob/v3.0.0/docs/Verification.md) · [Previous C# release](https://github.com/kharibik/LangWindow/releases/tag/v2.0.3)
