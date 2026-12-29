#requires -Version 7.0
param(
  [Parameter(Mandatory)][string]$Payload,
  [switch]$MsiOnly,
  [string]$IsccPath = 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
. "$pwd\Installers\Terms.ps1"
function Xml-Text([string]$value) { [Security.SecurityElement]::Escape($value) }
$inputRoot=(Resolve-Path -LiteralPath $Payload).Path
if(!(Split-Path $inputRoot -Leaf).StartsWith('publish-') -or (Split-Path $inputRoot) -ne "$pwd\build"){throw 'Expected isolated build\publish-* directory'}
$job=[IO.Directory]::CreateDirectory("$pwd\build\installer-$([guid]::NewGuid().ToString('N'))").FullName
$publish="$job\payload"
$dest=[IO.Directory]::CreateDirectory("$pwd\dist").FullName
$Version='3.0.1'
$v=[version]$Version
$id='B2BF43D1-77EA-42C5-91C0-{0:D3}{1:D3}{2:D6}' -f $v.Major,$v.Minor,$v.Build
foreach($file in 'LangWindow.exe','lang_engine.dll','LangWindow.pri','Microsoft.UI.Xaml.dll','Microsoft.WindowsAppRuntime.dll','vcruntime140.dll','assets\LangWindow.png','assets\LangWindow.ico','LICENSE','THIRD-PARTY-NOTICES.md','licenses\rust\COPYRIGHT-library.html'){
  if(!(Test-Path -LiteralPath "$inputRoot\$file" -PathType Leaf)){throw "Missing $file"}
}
if([Diagnostics.FileVersionInfo]::GetVersionInfo("$inputRoot\LangWindow.exe").ProductVersion -ne $Version){throw 'Version mismatch'}
$pins=Get-Content distribution.json -Raw|ConvertFrom-Json
foreach($pin in $pins.Licenses.psobject.Properties){
  if((Get-FileHash -LiteralPath "$inputRoot\licenses\$($pin.Name)").Hash -ne $pin.Value){throw "License mismatch: $($pin.Name)"}
}
foreach($entry in Get-ChildItem -LiteralPath $inputRoot -Force -Recurse){
  if($entry.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Reparse point in payload'}
  if($entry.PSIsContainer){continue}
  if($entry.Name -match '(?i)webview|libcef|electron|tauri|hostfxr|coreclr|clrjit|\.(ini|bak|first-run|log|raw|json|pdb|cs|winmd|js|css|tmp|zip)$'){throw "Unexpected file: $($entry.Name)"}
  if($entry.DirectoryName -eq $inputRoot -and $entry.Extension -notin '.dll','.pri' -and $entry.Name -notin 'LICENSE','THIRD-PARTY-NOTICES.md','LangWindow.exe','RestartAgent.exe'){throw "Unexpected root file: $($entry.Name)"}
  if($entry.Name -in 'LangWindow.exe','lang_engine.dll'){
    $data=[IO.File]::ReadAllBytes($entry.FullName)
    foreach($encoding in [Text.Encoding]::UTF8,[Text.Encoding]::Unicode){
      if($encoding.GetString($data).Contains($env:USERPROFILE)){throw "Personal path: $($entry.Name)"}
    }
  }
}
Copy-Item -LiteralPath $inputRoot -Destination $publish -Recurse
Rename-Item -LiteralPath "$publish\LangWindow.exe" -NewName 'LangWindow.Native.exe'
# При загрузке темы WinUI ищет PRI по базовому имени исполняемого файла.
Rename-Item -LiteralPath "$publish\LangWindow.pri" -NewName 'LangWindow.Native.pri'
# Тест запускает именно подготовленное дерево установки с временным INI.
& "$PSScriptRoot\verify.ps1" -Output $publish -InstalledLayout -Settings "$job\fixture.ini"
$files=@(Get-ChildItem -LiteralPath $publish -Recurse -File|Sort-Object FullName)
$terms="$job\ThirdPartyTerms.rtf"
Write-TermsRtf "$publish\licenses" $terms
$toolPath=[IO.Directory]::CreateDirectory("$pwd\build\tools").FullName
$pkg="$toolPath\wix.nupkg"
if(!(Test-Path -LiteralPath $pkg)){
  Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/wix/5.0.2/wix.5.0.2.nupkg' -OutFile $pkg
}
if((Get-FileHash -LiteralPath $pkg).Hash -ne 'F30EF0C74E2A986126539C5780BE93AC24E8136EAF723B1937B26272703AE173'){throw 'WiX package mismatch'}
[IO.Compression.ZipFile]::ExtractToDirectory($pkg,"$job\tools")
$wix="$job\tools\tools\net6.0\any\wix.dll"
$env:DOTNET_ROLL_FORWARD='Major'
if((& dotnet $wix --version) -notmatch '^5\.0\.2(\+|$)'){throw 'Expected WiX 5.0.2'}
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
    & dotnet $wix build -arch x64 -d "Version=$Version" -d "Product=$id" -d "TermsRtf=$terms" -pdbtype none -intermediatefolder "$job\wix" -o $msi 'Installers\LangWindow.wxs' $harvest
if($LASTEXITCODE){throw 'WiX build failed'}
if(!$MsiOnly){
  & $IsccPath /Qp "/DReleaseVersion=$Version" "/DDistPath=$job" "/DMsiPath=$msi" "/DTermsRtf=$terms" 'Installers\LangWindow.iss'
  if($LASTEXITCODE){throw 'Inno Setup build failed'}
}
& "$pwd\tests\Verify-Installers.ps1" -Dist $job -MsiOnly:$MsiOnly
Copy-Item -LiteralPath $msi -Destination $dest -Force
if(!$MsiOnly){Copy-Item -LiteralPath $exe -Destination $dest -Force}
Get-FileHash -LiteralPath $msi
