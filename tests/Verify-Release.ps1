#requires -Version 5.1
# Локальная проверка исходников, графа NuGet и опубликованного каталога. Ничего не устанавливает.
param([Parameter(Mandatory=$true)][string]$Published, [int]$ProcessIdToCheck = 0)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$directory = (Resolve-Path -LiteralPath $Published).Path
. "$root\Installers\Distribution.ps1"
Test-ReleaseMaterials $root $directory
$files = @(Get-ChildItem -LiteralPath $directory -Recurse -File)
$required = @('LangWindow.Native.exe','LangWindow.Native.dll','LangWindow.Native.pri','LangWindow.Native.deps.json',
    'LangWindow.Native.runtimeconfig.json','MainWindow.xbf','App.xbf','Microsoft.WinUI.dll','Microsoft.UI.Xaml.dll',
    'Microsoft.WindowsAppRuntime.dll','coreclr.dll','hostfxr.dll','vcruntime140.dll')
foreach ($name in $required) {
    if (!(Test-Path -LiteralPath (Join-Path $directory $name))) {throw "Required file missing: $name"}
}
$bad = 'WebView|libcef|CefSharp|Electron|Tauri|msedgewebview|Chromium|\.html?$|\.css$|\.js$'
# В собственных PE проверяем также встроенный манифест регистрации WinRT.
foreach ($name in 'LangWindow.Native.exe','LangWindow.Native.dll') {
    $bytes = [IO.File]::ReadAllBytes((Join-Path $directory $name))
    if ([Text.Encoding]::ASCII.GetString($bytes) -match $bad -or
        [Text.Encoding]::Unicode.GetString($bytes) -match $bad -or
        [Text.Encoding]::Unicode.GetString($bytes,1,$bytes.Length-1) -match $bad) {
        throw "Unexpected browser reference in $name"
    }
}
$matchesInFiles = @($files | Where-Object Name -Match $bad)
if ($matchesInFiles.Count) {throw "Unexpected file: $($matchesInFiles.FullName)"}
$inputs = @(Get-ChildItem -Path "$root\*.cs","$root\*.xaml","$root\Core\*.cs","$root\*.csproj","$root\packages.lock.json","$root\obj\project.assets.json","$directory\LangWindow.Native.deps.json")
$badSource = @($inputs | Select-String -Pattern $bad)
if ($badSource.Count) {throw "Unexpected dependency or code: $($badSource.Path)"}
$network = @($inputs | Where-Object Extension -in '.cs','.xaml' | Select-String -Pattern 'HttpClient|WebRequest|TcpClient|WebSocket|UdpClient|System\.Net|SetWindowsHookEx|GetAsyncKeyState|GetKeyboardState|SendInput')
if ($network.Count) {throw "Review native or network API: $($network.Path)"}
if ($ProcessIdToCheck) {
    $proc = Get-Process -Id $ProcessIdToCheck
    if ($proc.Path -ne (Join-Path $directory 'LangWindow.Native.exe')) {throw 'Unexpected process path'}
    $modules = @($proc.Modules)
    if (@($modules | Where-Object ModuleName -Match $bad).Count) {throw 'Browser module loaded'}
    foreach ($dll in @('coreclr.dll','Microsoft.UI.Xaml.dll','Microsoft.WinUI.dll')) {
        if (!($modules.FileName -contains (Join-Path $directory $dll))) {throw "No local module $dll"}
    }
    "Runtime modules checked: $($modules.Count)"
}
"OK: $($inputs.Count) source and dependency files, $($files.Count) deployed files."
