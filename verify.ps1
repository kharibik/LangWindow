param(
    [string]$Settings="$env:LOCALAPPDATA\Programs\LangWindow\LangWindow.ini",
    [string]$Output="$PSScriptRoot\dist",
    [switch]$InstalledLayout
)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$session=[IO.Directory]::CreateDirectory("$pwd\build\qa-$([guid]::NewGuid().ToString('N').Substring(0,12))").FullName
$env:PATH="$env:USERPROFILE\.cargo\bin;$env:PATH"
$before=$env:LW_TEST_INI
$oldtemp=$env:TEMP
try {
    if(Test-Path -LiteralPath $Settings -PathType Leaf){
        $hash=(Get-FileHash -LiteralPath $Settings).Hash
        Copy-Item -LiteralPath $Settings -Destination "$session\original.ini"
    }else{
        [IO.File]::WriteAllLines("$session\original.ini",@('[General]','Default=KEEP','[Rules]','Telegram.exe=EN','Code.exe=KEEP','[Appearance]','Theme=DARK','Motion=NORMAL'))
    }
    $env:LW_TEST_INI="$session\original.ini"
    $env:TEMP=$session
    & cargo test --offline --locked --release -- --nocapture
    if($LASTEXITCODE){throw 'Rust tests failed'}
    $env:TEMP=$oldtemp
    $blocked='(?i)(webview2|libcef|electron|coreclr|hostfxr|clrjit|mscoree|chrome_elf)'
    $forbidden=Get-ChildItem -LiteralPath $Output -Recurse -File|Where-Object {$_.Name -match $blocked -or $_.Extension -in '.cs','.winmd'}
    if($forbidden){throw "Unexpected file: $($forbidden.Name)"}
    $stem=if($InstalledLayout){'LangWindow.Native'}else{'LangWindow'}
    $exe="$Output\$stem.exe"
    if(!(Test-Path -LiteralPath "$Output\$stem.pri" -PathType Leaf)){
        throw "WinUI resource index is missing for $stem.exe"
    }
    $p=Start-Process -FilePath $exe -WorkingDirectory $session -WindowStyle Hidden -ArgumentList '--self-test' -PassThru
    $seen=$false
    for ($i=0;$i -lt 160 -and !$p.HasExited;$i++){
        Start-Sleep -Milliseconds 110
        if(Test-Path -LiteralPath "$session\ui.log"){
            $p.Refresh()
            $names=$p.Modules|ForEach-Object {$_.ModuleName}
            if($names -match $blocked){throw 'Unexpected runtime detected'}
            if($names -contains 'lang_engine.dll' -and $names -contains 'Microsoft.UI.Xaml.dll'){
                $seen=$true
                $names|Sort-Object|Set-Content "$session\modules.txt" -Encoding UTF8
                break
            }
        }
    }
    if(!$p.WaitForExit(30000)){throw "UI test timed out, PID $($p.Id)"}
    $log=Get-Content -LiteralPath "$session\ui.log" -Encoding UTF8
    $log
    if(!$seen -or $p.ExitCode -or $log[-1] -ne 'PASS'){throw "UI test failed: $($p.ExitCode)"}
    if($hash -and (Get-FileHash -LiteralPath $Settings).Hash -ne $hash){throw 'Source settings changed'}
    if(Get-Command magick.exe -ErrorAction SilentlyContinue){
        foreach($file in Get-ChildItem -LiteralPath $session -Filter '*.raw'){
            $name,$size=$file.BaseName.Split('-')
            & magick.exe -size $size -depth 8 "BGRA:$($file.FullName)" "$session\$name.png"
            if($LASTEXITCODE){throw 'Screenshot conversion failed'}
        }
    }
    Write-Output "WinUI and native Rust DLL loaded. Checks passed. Local results in $session"
}finally{
    $env:LW_TEST_INI=$before
    $env:TEMP=$oldtemp
}
