param([switch]$Prepare,[switch]$Stage,[switch]$Clean,[string]$source=$env:LANGWINDOW_SDK,[string]$Output="",[switch]$Installers)
$ErrorActionPreference='Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) {
    $env:PSModulePath="$PSHOME\Modules;$env:PSModulePath"
    [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
}
if(!$env:CARGO_HOME){$env:CARGO_HOME="$env:USERPROFILE\.cargo"}
$ProgressPreference='SilentlyContinue'
Set-Location -LiteralPath $PSScriptRoot
if($Clean){
  foreach($file in 'build\main.obj','build\pch.obj','build\pch.pch','build\icon.res','dist\LangWindow.exe','dist\lang_engine.dll'){
    if(Test-Path -LiteralPath $file -PathType Leaf){Remove-Item -LiteralPath $file}
  }
  exit 0
}
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
if(!(Get-Command cargo.exe -ErrorAction SilentlyContinue)){$env:PATH="$env:USERPROFILE\.cargo\bin;$env:PATH"}
$kits="C:\Program Files (x86)\Windows Kits\10"
$sdk="$kits\bin\10.0.26100.0\x64"
$cpp="$sdk\cppwinrt.exe"
$build="$pwd\build"
$dist=if($Output){[IO.Path]::GetFullPath($Output)}else{"$pwd\dist"}
if($Installers){
    if($Output -or $Prepare){throw 'Use -Installers on its own'}
    $dist="$build\publish-$([guid]::NewGuid().ToString('N'))"
    $Stage=$true
}
function Assert-Tool([string]$step){if($LASTEXITCODE){throw "$step failed ($LASTEXITCODE)"}}
foreach ($folder in $build,"$build\meta","$dist\assets") {[void][IO.Directory]::CreateDirectory($folder)}
if(!$source) {
    $bundle="$pwd\sdk-local\WinUI-2.7.2-x64.zip"
    if(Test-Path -LiteralPath $bundle){
        $expected=(Get-Content -LiteralPath sdk.sha256 -Raw).Trim()
        if((Get-FileHash -LiteralPath $bundle).Hash -ne $expected){throw 'Native SDK archive checksum mismatch'}
        $source="$build\sdk-$($expected.Substring(0,8))"
        if(!(Test-Path -LiteralPath "$source\.ready")){
            [IO.Compression.ZipFile]::ExtractToDirectory($bundle,$source)
            [IO.File]::WriteAllText("$source\.ready",$expected)
        }
    }else{
        $source="$env:LOCALAPPDATA\Programs\LangWindow"
    }
}
if(!(Test-Path -LiteralPath "$source\Microsoft.UI.Xaml.winmd")){throw 'Missing Windows App SDK. Supply sdk-local\WinUI-2.7.2-x64.zip or -source with the native files from v2.0.3.'}
if($Stage -or !(Test-Path "$dist\Microsoft.UI.Xaml.dll") -or !(Test-Path "$build\app.manifest") -or !(Test-Path "$dist\LangWindow.pri")){
  $manifest=Get-Content -LiteralPath ui\app.manifest -Raw -Encoding UTF8
  if($manifest -match 'WebView|Chromium|libcef'){throw 'Unexpected registration'}
  [IO.File]::WriteAllText("$build\app.manifest",$manifest)
  $native=@(([xml]$manifest).assembly.file.name)+@('dwmcorei.dll','DwmSceneI.dll','marshal.dll','Microsoft.DirectManipulation.dll','Microsoft.Internal.FrameworkUdk.dll','Microsoft.UI.Composition.OSSupport.dll','Microsoft.UI.Xaml.Internal.dll','Microsoft.ui.xaml.resources.19h1.dll','Microsoft.ui.xaml.resources.common.dll','MRM.dll','Microsoft.UI.pri','Microsoft.UI.Xaml.Controls.pri','Microsoft.WindowsAppRuntime.pri','Microsoft.WindowsAppRuntime.Bootstrap.dll','Microsoft.Windows.ApplicationModel.Background.UniversalBGTask.dll','PushNotificationsLongRunningTask.ProxyStub.dll','RestartAgent.exe')
  $pins=Get-Content .\distribution.json -Raw|ConvertFrom-Json
  foreach($entry in $pins.Crt.PSObject.Properties){
    if((Get-FileHash -LiteralPath "$source\$($entry.Name)").Hash -ne $entry.Value){throw 'CRT checksum'}
    $native+=$entry.Name
  }
  foreach($file in $native){Copy-Item -LiteralPath "$source\$file" -Destination $dist -Force}
  Copy-Item -LiteralPath "$source\Microsoft.InputStateManager.dll" -Destination $dist
[void][IO.Directory]::CreateDirectory("$build\resources")
Copy-Item "$source\Microsoft.*.pri" -Destination "$build\resources"
Copy-Item -LiteralPath "$source\Microsoft.UI.Xaml" -Destination $dist -Recurse -Force
& "$sdk\makepri.exe" createconfig /cf "$build\priconfig.xml" /dq en-US /o |Out-Null
$pc=[xml](Get-Content "$build\priconfig.xml" -Raw)
[void]$pc.resources.RemoveChild($pc.resources.packaging)
$pc.Save("$build\priconfig.xml")
& "$sdk\makepri.exe" new /pr "$build\resources" /cf "$build\priconfig.xml" /in LangWindow /of "$dist\LangWindow.pri" /o |Out-Null
if($LASTEXITCODE){throw 'makepri'}
  foreach($loc in Get-ChildItem $source -Directory){
    if(Test-Path "$($loc.FullName)\Microsoft.ui.xaml.dll.mui"){
      $to=[IO.Directory]::CreateDirectory("$dist\$($loc.Name)")
      Copy-Item -Path "$($loc.FullName)\Microsoft.ui.xaml*.mui" -Destination $to.FullName
    }
  }
  Copy-Item "$source\*.winmd" "$build\meta"
}
Copy-Item -LiteralPath 'LICENSE','THIRD-PARTY-NOTICES.md' -Destination $dist -Force
$pins=Get-Content .\distribution.json -Raw|ConvertFrom-Json
[void][IO.Directory]::CreateDirectory("$dist\licenses\rust\licenses")
foreach($entry in $pins.Licenses.PSObject.Properties) {
  $path="$pwd\licenses\$($entry.Name)"
  if((Get-FileHash -LiteralPath $path).Hash -ne $entry.Value){throw "License checksum $path"}
  Copy-Item -LiteralPath $path -Destination "$dist\licenses" -Force
}
$doc="$(& rustc --print sysroot)\share\doc\rust"
Copy-Item -LiteralPath "$doc\COPYRIGHT-library.html" -Destination "$dist\licenses\rust" -Force
Copy-Item "$doc\licenses\*.txt" -Destination "$dist\licenses\rust\licenses" -Force
$metadata = & cargo metadata --format-version 1 --locked --offline
if($LASTEXITCODE){
  & cargo fetch --locked
  Assert-Tool 'Cargo packages'
  $metadata = & cargo metadata --format-version 1 --locked --offline
  Assert-Tool 'Cargo metadata'
}
foreach ($lib in ($metadata|ConvertFrom-Json).packages){
  if($lib.name -eq 'lang_engine'){continue}
  $loc=[IO.Directory]::CreateDirectory("$dist\licenses\cargo\$($lib.name)-$($lib.version)")
  $terms=Get-ChildItem -LiteralPath (Split-Path $lib.manifest_path) -File | Where-Object Name -Match 'LICENSE|COPYING'
  if(!$terms){throw "Missing notice: $($lib.name)"}
  foreach($item in $terms){Copy-Item -LiteralPath $item.FullName -Destination $loc.FullName -Force}
}
if(!(Test-Path "$build\inc\winrt\Microsoft.UI.Xaml.Controls.h")){
$pkg='microsoft.web.webview2'
$version='1.0.3537.50'
$url="https://api.nuget.org/v3-flatcontainer/$pkg/$version/$pkg.$version.nupkg"
if(!(Test-Path "$build\meta\Microsoft.Web.WebView2.Core.winmd")){
  $zip=[IO.Compression.ZipArchive]::new([IO.MemoryStream]::new((Invoke-WebRequest $url -UseBasicParsing).Content))
  try {
  $entry=$zip.Entries|Where-Object Name -eq 'Microsoft.Web.WebView2.Core.winmd'|Select-Object -First 1
  [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,"$build\meta\Microsoft.Web.WebView2.Core.winmd")
  } finally { $zip.Dispose() }
}
if ((Get-FileHash "$build\meta\Microsoft.Web.WebView2.Core.winmd").Hash -ne '1057948CE96DA24934D723276ECF78871369C89ACC815F75CF67CAA61F6F43B9'){throw 'Metadata checksum'}
& $cpp -input "$build\meta" -input "$kits\UnionMetadata\10.0.26100.0\Windows.winmd" -output "$build\inc"
if($LASTEXITCODE){throw 'Projection'}
}
$vs=(& "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -prerelease -products * -version "[17.0,18.0)" -property installationPath)
if(!$vs){$vs="C:\Program Files\Microsoft Visual Studio\2022\Community"}
Import-Module "$vs\Common7\Tools\Microsoft.VisualStudio.DevShell.dll"
Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64'|Out-Null
Copy-Item -Path "assets\*" -Destination "$dist\assets" -Force
& "$sdk\rc.exe" /nologo /fo build\icon.res ui\icon.rc
Assert-Tool 'icon'
$options=@('/nologo','/std:c++20','/Ibuild\inc','/Iinclude','/EHsc','/bigobj','/MD','/utf-8','/permissive-','/Zc:__cplusplus','/DUNICODE','/D_UNICODE','/W3','/O1','/Gy','/Gw','/Fpbuild\pch.pch')
if(!(Test-Path build\pch.pch) -or (Get-Item ui\pch.h).LastWriteTime -gt (Get-Item build\pch.pch).LastWriteTime){
  & cl.exe @options /c /Ycpch.h ui\pch.cpp /Fobuild\pch.obj
  Assert-Tool 'PCH'
}
if($Prepare){ return }
$previousFlags=$env:CARGO_ENCODED_RUSTFLAGS
try {
  $argsRust=@()
  if($previousFlags){$argsRust+=$previousFlags}
  elseif($env:RUSTFLAGS){$argsRust+=($env:RUSTFLAGS -split ' ')}
  $argsRust+="--remap-path-prefix=$env:USERPROFILE=/build"
  $argsRust+="--remap-path-prefix=$pwd=/LangWindow"
  $env:CARGO_ENCODED_RUSTFLAGS=$argsRust -join [char]31
  & cargo build --offline --release --locked
  Assert-Tool 'rust'
}finally{$env:CARGO_ENCODED_RUSTFLAGS=$previousFlags}
Copy-Item -LiteralPath target\release\lang_engine.dll -Destination $dist -Force
$extra=@('target\release\lang_engine.dll.lib')
& cl.exe @options /Yupch.h /Fobuild\main.obj ui\main.cpp "/Fe$dist\LangWindow.exe" /link /INCREMENTAL:NO /OPT:REF /OPT:ICF /MANIFEST:EMBED /MANIFESTUAC:NO /MANIFESTINPUT:build\app.manifest /SUBSYSTEM:WINDOWS build\pch.obj build\icon.res @extra windowsapp.lib user32.lib shell32.lib advapi32.lib gdi32.lib ole32.lib oleaut32.lib comdlg32.lib comctl32.lib version.lib dwmapi.lib shlwapi.lib userenv.lib ws2_32.lib ntdll.lib bcrypt.lib runtimeobject.lib
Assert-Tool 'LangWindow'
$prohibited='(?i)(webview2|libcef|electron|coreclr|hostfxr|clrjit|mscoree|chrome_elf)'
if (Get-ChildItem -LiteralPath $dist -Recurse -File|Where-Object Name -match $prohibited){throw 'Unexpected runtime file'}
foreach ($binary in Get-ChildItem -LiteralPath $dist -File|Where-Object Extension -in '.exe','.dll') {
  $imports=& dumpbin.exe /nologo /dependents $binary.FullName
  Assert-Tool 'imports'
  if($imports -match "^\s+$prohibited"){throw "Unexpected runtime reference in $($binary.Name)"}
}
if($Installers){
  & "$PSScriptRoot\verify.ps1" -Output $dist
  & "$PSScriptRoot\package.ps1" -Payload $dist
}
