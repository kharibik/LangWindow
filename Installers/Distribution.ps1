# Вызывается как из сборки, так и из отдельной проверки каталога публикации.
function Test-ReleaseMaterials([string]$ProjectDir, [string]$PublishDir) {
    $pins = Get-Content -LiteralPath "$ProjectDir\Installers\distribution.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($entry in $pins.Licenses.PSObject.Properties) {
        $file = Join-Path "$PublishDir\licenses" $entry.Name
        if (!(Test-Path -LiteralPath $file -PathType Leaf) -or (Get-FileHash -LiteralPath $file).Hash -ne $entry.Value) {
            throw "Missing or changed license: $file"
        }
    }
    foreach ($entry in $pins.Crt.PSObject.Properties) {
        $file = Join-Path $PublishDir $entry.Name
        if ((Get-FileHash -LiteralPath $file).Hash -ne $entry.Value) {throw "Unexpected CRT file: $file"}
    }
    foreach ($name in 'LICENSE','THIRD-PARTY-NOTICES.md') {
        $target = Join-Path $PublishDir $name
        if (!(Test-Path -LiteralPath $target) -or (Get-Item -LiteralPath $target).Length -lt 100 -or
            (Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath (Join-Path $ProjectDir $name)).Hash) {
            throw "Missing release document or wrong content: $name"
        }
    }
    $deps = Get-Content "$PublishDir\LangWindow.Native.deps.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $libraries = $deps.libraries.PSObject.Properties.Name
    foreach ($item in @('runtimepack.Microsoft.NETCore.App.Runtime.win-x64/10.0.16',
        'runtimepack.Microsoft.Windows.SDK.NET.Ref/10.0.26100.57',
        'Microsoft.WindowsAppSDK.Foundation/2.7.2','Microsoft.WindowsAppSDK.InteractiveExperiences/2.7.2')) {
        if ($libraries -notcontains $item) {throw "Review dependency licenses. Expected $item"}
    }
}

function Copy-ReleaseMaterials([string]$ProjectDir, [string]$PublishDir, [string]$CrtDir) {
    $pins = Get-Content -LiteralPath "$ProjectDir\Installers\distribution.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $crt = (Resolve-Path -LiteralPath $CrtDir).Path.TrimEnd('\')
    if ($crt -match 'debug_nonredist' -or $crt -notmatch '\\VC\\Redist\\MSVC\\14\.44\.35112\\x64\\Microsoft\.VC143\.CRT$') {
        throw 'Expected VC/Redist/MSVC/14.44.35112/x64/Microsoft.VC143.CRT'
    }
    # Разрешены только неизменённые файлы из проверенной версии Redist.
    foreach ($entry in $pins.Crt.PSObject.Properties) {
        $file = Join-Path $crt $entry.Name
        if ((Get-FileHash -LiteralPath $file).Hash -ne $entry.Value) {throw "Review Visual C++ runtime: $file"}
        Copy-Item -LiteralPath $file -Destination $PublishDir -Force
    }
    foreach ($item in 'LICENSE','THIRD-PARTY-NOTICES.md') {
        Copy-Item -LiteralPath (Join-Path $ProjectDir $item) -Destination $PublishDir -Force
    }
    $outDir = Join-Path $PublishDir 'licenses'
    [void][IO.Directory]::CreateDirectory($outDir)
    $actual = @(Get-ChildItem "$ProjectDir\licenses" -Force -File | ForEach-Object Name)
    if (Compare-Object @($pins.Licenses.PSObject.Properties.Name) $actual) {throw 'Review licenses/ and distribution.json'}
    foreach ($name in $actual) {
        Copy-Item -LiteralPath (Join-Path "$ProjectDir\licenses" $name) -Destination $outDir -Force
    }
    $assets = Get-Content "$ProjectDir\obj\project.assets.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    $nu = @($assets.packageFolders.PSObject.Properties.Name)[0]
    foreach($part in 'base','foundation','interactiveexperiences','runtime','winui') {
        $package = "microsoft.windowsappsdk.$part"
        if ($assets.libraries.PSObject.Properties.Name -notcontains "$package/2.7.2" -and $part -ne 'winui') {
            throw "Check Windows App SDK packages: $part"
        }
        $src = "$nu\$package\2.7.2"
        if ((Get-FileHash "$src\license.txt").Hash -ne $pins.Licenses.'WindowsAppSDK-2.7.2-LICENSE.txt') {throw "SDK license: $part"}
        if (Test-Path "$src\NOTICE.txt") {
            $key = if ($part -eq 'winui') {'WinUI-2.7.2-NOTICE.txt'} else {'WindowsAppSDK-2.7.2-NOTICE.txt'}
            if ((Get-FileHash "$src\NOTICE.txt").Hash -ne $pins.Licenses.$key) {throw "SDK NOTICE: $part"}
        }
    }
    $originals = @{
        'Microsoft.WinUI.dll'='microsoft.windowsappsdk.winui\2.7.2\lib\net6.0-windows10.0.17763.0'
        'WinRT.Runtime.dll'='microsoft.windows.sdk.net.ref\10.0.26100.57\lib\net8.0'
        'Microsoft.Windows.SDK.NET.dll'='microsoft.windows.sdk.net.ref\10.0.26100.57\lib\net8.0'
    }
    foreach($name in $originals.Keys) {
        $src = Join-Path (Join-Path $nu $originals[$name]) $name
        if ((Get-FileHash $src).Hash -ne (Get-FileHash (Join-Path $PublishDir $name)).Hash) {throw "Check binary version: $name"}
    }
    Test-ReleaseMaterials $ProjectDir $PublishDir
}

# Один и тот же прокручиваемый документ для Inno и Windows Installer.
# ASCII RTF с кодами Unicode не зависит от языка системы сборки.
function Write-TermsRtf([string]$Dir, [string]$OutputFile) {
    $body = [IO.File]::ReadAllText("$Dir\Third-Party-Terms.ru.txt") + ([Environment]::NewLine * 2) +
        [IO.File]::ReadAllText("$Dir\WindowsAppSDK-2.7.2-LICENSE.txt")
    $buf = [Text.StringBuilder]::new('{\rtf1\ansi\ansicpg1251\deff0{\fonttbl{\f0\fnil Segoe UI;}}\uc1\f0\fs19 ')
    foreach($char in $body.ToCharArray()){
        $n = [int]$char
        if($n -eq 13){continue}
        if($n -eq 10){[void]$buf.Append('\par '); continue}
        if($n -gt 126){if($n -gt 32767){$n -= 65536};[void]$buf.Append(('\u{0}?' -f $n));continue}
        if($char -in '\','{','}'){[void]$buf.Append('\')}
        [void]$buf.Append($char)
    }
    [void]$buf.Append('}')
    [IO.File]::WriteAllText($OutputFile,$buf.ToString(),[Text.Encoding]::ASCII)
}
