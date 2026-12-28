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
