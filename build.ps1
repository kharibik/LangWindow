#requires -Version 5.1
[CmdletBinding()]
param(
    [ValidatePattern('^\d{1,3}\.\d{1,3}\.\d{1,5}$')][string]$Version = '2.0.3',
    [string]$WixPath, [string]$IsccPath, [string]$CrtPath
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$project = $PSScriptRoot
. "$project\Installers\Distribution.ps1"
$work = [IO.Path]::GetFullPath((Join-Path $project '..\..\work'))
$local = Join-Path $work 'dotnet'
$oldPath = $env:PATH
$priorRoot = $env:DOTNET_ROOT
$priorHome = $env:DOTNET_CLI_HOME
$priorNu = $env:NUGET_PACKAGES
$priorOpt = $env:DOTNET_CLI_TELEMETRY_OPTOUT
function Find-Compiler([string]$Path, [string]$FileName, [string]$Portable) {
    if ($Path) { return (Resolve-Path -LiteralPath $Path).Path }
    if (Test-Path -LiteralPath $Portable) { return $Portable }
    $cmd = Get-Command $FileName -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd) {return $cmd.Source}
    throw "Не найден $FileName. Укажите полный путь к инструменту."
}
function Confirm-Step([string]$Name) {
    if ($LASTEXITCODE -ne 0) {throw "$Name завершился с кодом $LASTEXITCODE"}
}
function Xml-Text([string]$value) { [Security.SecurityElement]::Escape($value) }

Push-Location $project
try {
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    if (Test-Path -LiteralPath "$local\dotnet.exe") {
        $env:PATH="$local;$oldPath"
        $env:DOTNET_ROOT=$local
        $env:DOTNET_CLI_HOME=Join-Path $work 'home'
        $env:NUGET_PACKAGES=Join-Path $work 'nu'
    }
    $v=[version]$Version
    if ($v.Major -gt 255 -or $v.Minor -gt 255 -or $v.Build -gt 65535) {throw 'Недопустимый номер версии MSI.'}
    $Version = $v.ToString(3)
    # ProductCode одинаков для одной версии в обоих каналах. UpgradeCode постоянен.
    $id='B2BF43D1-77EA-42C5-91C0-{0:D3}{1:D3}{2:D6}' -f $v.Major,$v.Minor,$v.Build
    $wix = Find-Compiler $WixPath 'wix.exe' "$work\wix\wix.exe"
    if (!$IsccPath -and !(Test-Path "$work\inno\ISCC.exe")) {
        foreach ($candidate in @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe","${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe")) {
            if(Test-Path -LiteralPath $candidate) {$IsccPath=$candidate;break}
        }
    }
    $iscc = Find-Compiler $IsccPath 'iscc.exe' "$work\inno\ISCC.exe"
    if (!$CrtPath) {
        $crtDirs = @(Get-Item -Path "$env:ProgramFiles\Microsoft Visual Studio\2022\*\VC\Redist\MSVC\14.44.35112\x64\Microsoft.VC143.CRT" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending)
        if ($crtDirs.Count) {$CrtPath=$crtDirs[0].FullName}
    }
    if (!$CrtPath -or !(Test-Path "$CrtPath\vcruntime140.dll")) { throw 'Укажите -CrtPath для x64 Microsoft.VC143.CRT из Visual Studio Redist.' }

    $artifacts=Join-Path $project 'artifacts'
    $dist=Join-Path $project 'dist'
    # Отдельная временная папка исключает смешивание версий при повторной сборке.
    $job=Join-Path $artifacts ([Guid]::NewGuid().ToString('N').Substring(0,8))
    $publish=Join-Path $job 'pub'
    foreach ($dir in @($dist,$job,$publish)) {New-Item -Path $dir -ItemType Directory -Force | Out-Null}
    Write-Host "Release x64 $Version"
    & dotnet restore LangWindow.csproj --locked-mode --verbosity quiet
    Confirm-Step 'dotnet restore'
    & dotnet publish LangWindow.csproj --no-restore -c Release -r win-x64 --self-contained true "-p:Version=$Version" -p:InterfaceTest=false -p:DebugType=None -p:DebugSymbols=false -o $publish -v:minimal
    Confirm-Step 'dotnet publish'
    if ((& $wix --version) -notmatch '^5\.0\.2(\+|$)') {throw 'Expected WiX 5.0.2'}
    Copy-ReleaseMaterials $project $publish $CrtPath
    $terms = Join-Path $job 'ThirdPartyTerms.rtf'
    Write-TermsRtf "$publish\licenses" $terms
    foreach ($file in 'LangWindow.Native.exe','LangWindow.Native.dll','LangWindow.Native.pri','App.xbf','MainWindow.xbf','coreclr.dll','hostfxr.dll','Microsoft.WinUI.dll','Microsoft.ui.xaml.dll','Microsoft.WindowsAppRuntime.dll','Assets\LangWindow.ico','vcruntime140.dll') {
        if (!(Test-Path -LiteralPath (Join-Path $publish $file))) { throw "Отсутствует $file" }
    }
    $files = @(Get-ChildItem -LiteralPath $publish -Recurse -File | Sort-Object FullName)
    $deny='(?i)(WebView|libcef|cefsharp|electron|tauri|\.(html?|js|css|ini|bak|pdb)$)'
    if ($files.Name -match $deny) { throw "Лишние файлы в публикации $($files.Name -match $deny)" }
    if (Select-String -Path "$publish\*.deps.json","obj\project.assets.json" -Pattern 'Microsoft\.Web\.WebView2|CefSharp|Electron|Tauri' -Quiet) {
        throw 'Обнаружена запрещённая зависимость.'
    }

    & "$project\tests\Verify-Release.ps1" -Published $publish

    # Фрагмент WiX строится только по результату этой публикации. Реестровые ключи
    # компонентов HKCU стабильны по относительному пути, имена INI сюда не попадают.
    $xml=New-Object System.Text.StringBuilder
    [void]$xml.AppendLine('<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs"><Fragment>')
    $dirs=@{''='INSTALLFOLDER'}
    $directories=@(Get-ChildItem -LiteralPath $publish -Directory -Recurse | Sort-Object FullName)
    foreach ($dir in $directories) {
        $relative=$dir.FullName.Substring($publish.Length+1)
        $parent=[IO.Path]::GetDirectoryName($relative)
        $dirId='Dir'+$dirs.Count
        $dirs[$relative]=$dirId
        $parentId=$dirs[$parent]
        [void]$xml.AppendLine(('<DirectoryRef Id="{0}"><Directory Id="{1}" Name="{2}"/></DirectoryRef>' -f $parentId,$dirId,(Xml-Text $dir.Name)))
    }
    [void]$xml.AppendLine('<ComponentGroup Id="AppPayload">')
    $hash=[Security.Cryptography.SHA256]::Create()
    $index=0
    $clean=@{}
    foreach ($file in $files) {
        $index++
        $relative=$file.FullName.Substring($publish.Length+1)
        $dirId=$dirs[[IO.Path]::GetDirectoryName($relative)]
        $fileId=if ($relative -eq 'LangWindow.Native.exe') {'LangWindowBinary'} else {"File$index"}
        $bytes=$hash.ComputeHash([Text.Encoding]::UTF8.GetBytes('LangWindow.x64/'+$relative.ToLowerInvariant()))
        $component=[Guid]::new([byte[]]($bytes[0..15]))
        [void]$xml.AppendLine(('<Component Id="C{0}" Guid="{2}" Directory="{1}">' -f $index,$dirId,$component))
        [void]$xml.AppendLine(('<File Id="{0}" Source="{1}"/>' -f $fileId,(Xml-Text $file.FullName)))
        [void]$xml.AppendLine(('<RegistryValue Root="HKCU" Key="Software\LangWindow\Files" Name="{0}" Value="1" Type="integer" KeyPath="yes"/>' -f (Xml-Text $relative)))
        if (($dirId -ne 'INSTALLFOLDER') -and !$clean.ContainsKey($dirId)) {
            [void]$xml.AppendLine(('<RemoveFolder Id="Remove{0}" On="uninstall"/>' -f $dirId))
            $clean[$dirId]=$true
        }
        [void]$xml.AppendLine('</Component>')
    }
    $hash.Dispose()
    [void]$xml.AppendLine('</ComponentGroup></Fragment></Wix>')
    $harvest=Join-Path $job 'Payload.wxs'
    [IO.File]::WriteAllText($harvest,$xml.ToString(),[Text.UTF8Encoding]::new($false))
    $msi=Join-Path $job 'LangWindow-Setup-x64.msi'
    $exe=Join-Path $job 'LangWindow-Setup-x64.exe'
    & $wix build -arch x64 -d "Version=$Version" -d "Product=$id" -d "TermsRtf=$terms" -pdbtype none -intermediatefolder "$job\wix" -o $msi 'Installers\LangWindow.wxs' $harvest
    Confirm-Step 'WiX'
    & $iscc /Qp "/DReleaseVersion=$Version" "/DDistPath=$job" "/DMsiPath=$msi" "/DTermsRtf=$terms" 'Installers\LangWindow.iss'
    Confirm-Step 'Inno Setup'
    & "$project\tests\Verify-Installers.ps1" -Dist $job -Version $Version
    foreach ($result in $msi,$exe) {
        if ((Get-Item $result).Length -lt 1MB) {throw "Повреждён пакет $result"}
        Copy-Item -LiteralPath $result -Destination $dist -Force
    }
    Get-ChildItem -LiteralPath $dist -Filter 'LangWindow-Setup-x64.*' | Select-Object Name,Length
    Write-Host "Готово. $dist"
}
finally {
    Pop-Location
    $env:PATH=$oldPath
    $env:DOTNET_ROOT=$priorRoot
    $env:DOTNET_CLI_HOME=$priorHome
    $env:NUGET_PACKAGES=$priorNu
    $env:DOTNET_CLI_TELEMETRY_OPTOUT=$priorOpt
}
