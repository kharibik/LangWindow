<img src="../Assets/LangWindow.png" width="104" alt="LangWindow">

# LangWindow

[Русский](../README.md#ru) · [English](../README.md#en) · [Deutsch](README.de.md) · [Español](README.es.md) · [简体中文](README.zh-CN.md)

## Für jedes Programm die passende Tastaturbelegung

Du schreibst Code mit englischer Tastaturbelegung und Nachrichten auf Russisch? Wenn du von deinem Editor zu einem Messenger wechselst, stellt LangWindow die gewünschte Belegung ein. Änderst du sie danach von Hand, bleibt deine Wahl erhalten, bis du zu einem anderen Programm wechselst.

**[Für Windows 10 und 11 herunterladen](https://github.com/kharibik/LangWindow/releases/latest)** · x64, ab Windows 10 Version 1809

### Installation und Update

1. Beende eine laufende Version über das Symbol im Infobereich. Sichere vor dem Update die Datei `%LOCALAPPDATA%\Programs\LangWindow\LangWindow.ini`.
2. Wähle **entweder EXE oder MSI**. Beide enthalten dasselbe Installationspaket für dein Benutzerkonto. Version 2.0.3 lässt sich direkt aktualisieren. Die Dateien sind nicht signiert. Die Prüfsummen findest du in `SHA256SUMS.txt`.
3. Öffne LangWindow über das Startmenü. Die Oberfläche ist auf Englisch und Russisch verfügbar. Unter **Settings → Display language** oder **Настройки → Язык интерфейса** kannst du die Sprache sofort ändern. Die Tastaturregeln bleiben dabei erhalten.

### Erste Regeln

Bei der ersten Einrichtung ergänzt **Yes** fehlende Regeln für bekannte Programme. Messenger und Browser erhalten Russisch, Code-Editoren, Terminals und Spiele Englisch. **No** lässt die Einstellungen unverändert.

Suche unter **Apps** nach einem Programm oder wähle **Add EXE**. Markiere eine oder mehrere Zeilen und wähle **EN**, **RU** oder **Keep current**. Unter **My rules** findest du alle Ausnahmen. **Default layout** gilt für Programme ohne Regel.

Beim Schließen des Fensters läuft LangWindow im Infobereich weiter. Dort kannst du die Umschaltung pausieren, den Autostart ändern oder das Programm beenden.

### Grenzen und Datenschutz

Die verwendeten Tastaturbelegungen müssen in Windows installiert sein. Regeln gelten für EXE-Namen. Einzelne Webseiten oder Tabs werden nicht unterschieden. Für geschützte Fenster, Programme mit Administratorrechten, gemeinsam gehostete Konsolen und manche Store-Apps gelten Einschränkungen.

Die Oberfläche nutzt C++/WinRT und WinUI 3, die Engine ist in Rust geschrieben. LangWindow arbeitet lokal, erfasst keine Tastenanschläge und sendet keine Telemetrie. Vor dem Überschreiben der INI-Datei legt es eine Sicherung an.

[Frühere C#-Version](https://github.com/kharibik/LangWindow/releases/tag/v2.0.3) · [Kompilieren (Russisch)](Build.md) · [Tests (Russisch)](Verification.md)

Für den eigenen Quellcode gilt die [0BSD-Lizenz](../LICENSE). Die [Bedingungen für Drittanbieterkomponenten](../THIRD-PARTY-NOTICES.md), Marken, Logos und Systemschriften gelten separat.
