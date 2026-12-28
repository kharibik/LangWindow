# LangWindow 3.0.0 · Third-party notices

[0BSD](LICENSE) covers the original LangWindow source code. Third-party components retain their own licenses. The distribution includes the following documents.

* Windows App SDK / WinUI 2.7.2 — [license](licenses/WindowsAppSDK-2.7.2-LICENSE.txt), [Windows App SDK notices](licenses/WindowsAppSDK-2.7.2-NOTICE.txt) and [WinUI notices](licenses/WinUI-2.7.2-NOTICE.txt). The installers present the [third-party conditions](licenses/Third-Party-Terms.ru.txt) and Microsoft license before installation. See section 3 of the license for distribution requirements.
* Windows SDK — [terms](licenses/Windows-SDK-LICENSE.rtf). Visual C++ 2022 x64 runtime — [Visual Studio 2022 Community terms](licenses/VS-2022-Community-LICENSE.docx) and [Microsoft redistribution list](https://learn.microsoft.com/visualstudio/releases/2022/redistribution). Only the pinned VC143.CRT runtime files in distribution.json are included. A separate distribution must meet the applicable Microsoft developer and redistribution conditions.
* The installed licenses/rust directory contains COPYRIGHT-library.html and the corresponding license texts for Rust's standard library. The installed licenses/cargo directory contains the original licenses for windows-link, windows-sys, quick-xml and memchr. Exact versions are in Cargo.lock.
* WiX [5.0.2](licenses/WiX-5.0.2-LICENSE.txt) creates the MSI. The optional EXE wrapper is built with [Inno Setup 6.7.4](licenses/Inno-Setup-6.7.4-LICENSE.txt). Their compilers are not bundled.
* The C++/WinRT projection generator reads Microsoft.Web.WebView2.Core 1.0.3537.50 metadata to resolve WinUI types at build time. The app does not use a WebView. No browser engine, WebView2 loader, managed application code or .NET runtime is shipped.

The LangWindow artwork, third-party logos, trademarks and system fonts are outside the 0BSD code license. Installed application icons and system fonts are supplied by Windows and the user's applications.
