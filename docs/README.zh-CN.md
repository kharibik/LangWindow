<img src="../Assets/LangWindow.png" width="104" alt="LangWindow">

# LangWindow

[Русский](../README.md#ru) · [English](../README.md#en) · [Deutsch](README.de.md) · [Español](README.es.md) · [简体中文](README.zh-CN.md)

## 为每个应用设置键盘布局

写代码时用英文，在聊天软件里用俄文？从编辑器切换到聊天窗口时，LangWindow 会自动启用你为该应用选定的键盘布局。在同一个应用里手动切换后，LangWindow 会保留你的选择，直到你切换到其他应用。

**[下载 Windows 10 和 11 版](https://github.com/kharibik/LangWindow/releases/latest)** · 仅支持 x64，需要 Windows 10 1809 或更高版本。

### 安装与升级

1. 如果旧版正在运行，请从系统托盘菜单退出。升级前请备份 `%LOCALAPPDATA%\Programs\LangWindow\LangWindow.ini`。
2. **EXE 和 MSI 任选其一**。两者使用相同的安装包，仅为当前用户安装。可以直接从 2.0.3 升级。安装程序没有数字签名，可通过发布页的 `SHA256SUMS.txt` 核对文件。
3. 从“开始”菜单打开 LangWindow。应用界面目前支持英文和俄文。打开 **Settings → Display language** 或 **Настройки → Язык интерфейса** 即可切换界面语言，无需重启，也不会改变键盘布局规则。

### 设置规则

首次打开时，选择 **Yes** 会为识别出的应用补充缺失的规则。聊天软件和浏览器使用俄文，代码编辑器、终端和游戏使用英文。已有规则保持不变。选择 **No** 则保留当前配置。

在 **Apps** 中搜索应用，或点击 **Add EXE** 手动添加。勾选一行或多行，指定 **EN**、**RU**，或选择 **Keep current** 保持当前布局。在 **My rules** 中可以查看已有规则。**Default layout** 仅适用于没有单独规则的应用。

关闭窗口后，LangWindow 仍会在系统托盘中运行。通过托盘菜单可以暂停自动切换、设置开机启动或退出应用。

### 限制与隐私

请先在 Windows 中安装要使用的键盘布局。规则根据 EXE 文件名匹配，无法区分浏览器中的不同网页或标签页。受保护的窗口、以管理员身份运行的程序、共用宿主进程的控制台以及部分 Microsoft Store 应用可能无法正常切换布局。

界面采用 C++/WinRT 和 WinUI 3，引擎使用 Rust 编写。LangWindow 在本地运行，不记录按键，不收集遥测数据，也不访问网络。覆盖已有 INI 文件前会先创建备份。

[旧版 C# 程序](https://github.com/kharibik/LangWindow/releases/tag/v2.0.3) · [编译说明（俄文）](Build.md) · [测试说明（俄文）](Verification.md)

LangWindow 自有源代码采用 [0BSD 许可证](../LICENSE)。[第三方组件](../THIRD-PARTY-NOTICES.md)、商标、徽标和系统字体另有各自的使用条款。
