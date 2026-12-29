<img src="../Assets/LangWindow.png" width="104" alt="LangWindow">

# LangWindow

[Русский](../README.md#ru) · [English](../README.md#en) · [Deutsch](README.de.md) · [Español](README.es.md) · [简体中文](README.zh-CN.md)

## Una distribución de teclado para cada aplicación

¿Programas con el teclado en inglés y escribes mensajes en ruso? Al pasar del editor al chat, LangWindow activa la distribución que hayas elegido para cada programa. Si luego la cambias a mano, se respeta tu elección hasta que cambies de aplicación.

**[Descargar para Windows 10 y 11](https://github.com/kharibik/LangWindow/releases/latest)** · x64, desde Windows 10 versión 1809

### Instalación y actualización

1. Si ya usas LangWindow, ciérralo desde el icono del área de notificación. Antes de actualizar, guarda una copia de `%LOCALAPPDATA%\Programs\LangWindow\LangWindow.ini`.
2. Elige **EXE o MSI**. Ambos contienen el mismo paquete y se instalan para el usuario actual. Puedes actualizar directamente la versión 2.0.3. Los instaladores no tienen firma digital. Encontrarás las sumas de verificación en `SHA256SUMS.txt`.
3. Abre LangWindow desde Inicio. La interfaz está disponible en inglés y ruso. Puedes cambiar el idioma al instante en **Settings → Display language** o **Настройки → Язык интерфейса**. Esto no afecta a las reglas del teclado.

### Primeras reglas

La primera vez que abras la ventana, **Yes** añadirá las reglas que falten para las aplicaciones reconocidas. Asignará ruso a los navegadores y aplicaciones de mensajería, e inglés a los editores de código, terminales y juegos. **No** deja intacta la configuración.

Busca un programa en **Apps** o añádelo con **Add EXE**. Marca una o varias filas y elige **EN**, **RU** o **Keep current** para mantener la distribución actual. Revisa las excepciones en **My rules**. **Default layout** se aplica a los programas sin regla propia.

Al cerrar la ventana, LangWindow sigue funcionando en el área de notificación. Desde allí puedes pausar el cambio de idioma, activar el inicio automático o salir.

### Limitaciones y privacidad

Las distribuciones que quieras usar deben estar instaladas en Windows. Las reglas identifican el nombre del archivo EXE y no distinguen entre pestañas ni páginas web. El cambio puede fallar en ventanas protegidas, programas con permisos de administrador, consolas con un proceso compartido y algunas aplicaciones de Microsoft Store.

La interfaz utiliza C++/WinRT y WinUI 3. El motor está escrito en Rust. LangWindow funciona en el equipo, sin registrar pulsaciones de teclas, enviar telemetría ni acceder a la red. Antes de sobrescribir el archivo INI, guarda una copia de seguridad.

[Versión anterior en C#](https://github.com/kharibik/LangWindow/releases/tag/v2.0.3) · [Compilación en ruso](Build.md) · [Pruebas en ruso](Verification.md)

El código propio se distribuye bajo la licencia [0BSD](../LICENSE). Las [bibliotecas de terceros](../THIRD-PARTY-NOTICES.md), las marcas, los logotipos y las fuentes del sistema conservan sus propias condiciones.
