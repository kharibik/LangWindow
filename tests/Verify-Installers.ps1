#requires -Version 5.1
# Read-only checks for the published packages. No consent or installation performed.
param([string]$Dist = (Join-Path $PSScriptRoot '..\dist'), [string]$Version = '2.0.3')
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
. "$root\Installers\Distribution.ps1"
$msi = (Resolve-Path "$Dist\LangWindow-Setup-x64.msi").Path
$exe = (Resolve-Path "$Dist\LangWindow-Setup-x64.exe").Path
$installer = New-Object -ComObject WindowsInstaller.Installer
$db = $installer.OpenDatabase($msi,0)
function Get-MsiField([string]$Query,[int]$Field=1){
    $view=$db.OpenView($Query)
    try {
        [void]$view.Execute()
        $row=$view.Fetch()
        if ($row) {return $row.StringData($Field)}
    } finally { [void]$view.Close() }
}
function Assert-Installer([bool]$Success, [string]$Label) {
    if (!$Success) {throw $Label}
    Write-Host "OK $Label"
}
$release=Get-MsiField "SELECT * FROM Property WHERE Property='ProductVersion'" 2
Assert-Installer ($Version -eq $release -and [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion.Trim() -eq $Version) 'MSI and EXE versions'
Assert-Installer (!(Get-MsiField "SELECT * FROM Property WHERE Property='LW_ACCEPTTERMS'")) 'No default consent'
$cond=Get-MsiField "SELECT * FROM InstallExecuteSequence WHERE Action='RequireThirdPartyTerms'" 2
Assert-Installer ($cond -eq 'NOT Installed AND NOT (LW_ACCEPTTERMS = "1")') 'Explicit consent on new installs and upgrades'
$check=[int](Get-MsiField "SELECT * FROM InstallExecuteSequence WHERE Action='RequireThirdPartyTerms'" 3)
$init=[int](Get-MsiField "SELECT * FROM InstallExecuteSequence WHERE Action='InstallInitialize'" 3)
$remove=[int](Get-MsiField "SELECT * FROM InstallExecuteSequence WHERE Action='RemoveExistingProducts'" 3)
Assert-Installer ($check -gt 0 -and $check -lt $init -and $init -lt $remove) 'Consent before changes'
$tmp = [IO.Path]::GetTempFileName()
try {
    Write-TermsRtf "$root\licenses" $tmp
    $text=Get-MsiField "SELECT * FROM Control WHERE Dialog_='ThirdPartyTerms' AND Control='Terms'" 10
    Assert-Installer ($text -ceq [IO.File]::ReadAllText($tmp)) 'Full RTF text embedded in MSI'
} finally { [IO.File]::Delete($tmp) }
$files=@{}
$view=$db.OpenView('SELECT * FROM File')
try {
    [void]$view.Execute()
    while ($item=$view.Fetch()){
        $name=($item.StringData(3) -split '\|')[-1]
        $files[$name]=$item.IntegerData(4)
    }
} finally { [void]$view.Close() }
foreach($file in Get-Item "$root\LICENSE","$root\THIRD-PARTY-NOTICES.md","$root\licenses\*") {
    if ($files[$file.Name] -ne $file.Length){throw "Missing MSI material: $($file.Name)"}
}
Assert-Installer ($files.ContainsKey('LangWindow.Native.exe') -and !$files.ContainsKey('LangWindow.ini')) 'MSI files, notices and user data'
# Compression=none in the wrapper allows direct verification of the whole nested MSI.
$outer = [IO.File]::ReadAllBytes($exe)
$length = [int](Get-Item $msi).Length
$magic = [byte[]](208,207,17,224,161,177,26,225)
$pos=0
$found=$false
$hash = (Get-FileHash -LiteralPath $msi).Hash
$sha=[Security.Cryptography.SHA256]::Create()
try {
    while ($pos -le $outer.Length - $length) {
        $pos = [Array]::IndexOf($outer,$magic[0],$pos)
        if ($pos -lt 0 -or $pos -gt $outer.Length - $length) {break}
        $n=1
        while ($n -lt 8 -and $outer[$pos+$n] -eq $magic[$n]) {$n++}
        if ($n -eq 8 -and [BitConverter]::ToString($sha.ComputeHash($outer,$pos,$length)).Replace('-','') -eq $hash) {
            $found=$true
            break
        }
        $pos++
    }
} finally { $sha.Dispose() }
Assert-Installer $found 'Identical embedded MSI payload'
