# Builds OLEDRest.exe with the compiler that is already part of Windows. Nothing is downloaded.
#   -Pack            also makes release\OLEDRest-<version>.zip with only the files people need
#   -Store <folder>  also makes release\OLEDRest-<version>.msix for the Microsoft Store. The folder holds makeappx.exe and makepri.exe
#                    (part of the Windows SDK, or of the package Microsoft.Windows.SDK.BuildTools)
#   -Icon            draws src\app.ico again
#   -Tests           builds the test programs into release\tests instead of the app
param([string]$Out = "$PSScriptRoot\OLEDRest.exe", [switch]$Pack, [string]$Store, [switch]$Icon, [switch]$Tests)
$ErrorActionPreference = 'Stop'
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $meta = "$env:WINDIR\System32\WinMetadata"
$src = Get-ChildItem "$PSScriptRoot\src\*.cs" | ForEach-Object { $_.FullName }
$refs = 'System.Windows.Forms.dll', 'System.Drawing.dll', "$net\System.Runtime.dll", "$net\System.Runtime.InteropServices.WindowsRuntime.dll", "$meta\Windows.Foundation.winmd", "$meta\Windows.ApplicationModel.winmd" | ForEach-Object { "/r:$_" }

function Build([string]$to, [string[]]$with) {
    & "$net\csc.exe" /nologo /platform:x64 /optimize /warn:4 "/out:$to" "/win32manifest:$PSScriptRoot\src\app.manifest" $refs $with $src
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
}
function Draw([string]$what, [string]$to) {
    $tool = Join-Path ([IO.Path]::GetTempPath()) 'OLEDRest-Icons.exe'
    Build $tool @('/target:exe', '/main:Icons', "$PSScriptRoot\store\Icons.cs"); & $tool $what $to; if ($LASTEXITCODE -ne 0) { throw 'Drawing failed' }; Remove-Item $tool
}
# Nothing personal may leave this PC: look for the user name in every file that goes in.
function Test-Private([IO.FileInfo[]]$files) {
    foreach ($f in $files) {
        $b = [IO.File]::ReadAllBytes($f.FullName); $all = [Text.Encoding]::ASCII.GetString($b) + [Text.Encoding]::Unicode.GetString($b) + [Text.Encoding]::Unicode.GetString($b, 1, $b.Length - 1)
        if ($all.IndexOf("\$env:USERNAME\", [StringComparison]::OrdinalIgnoreCase) -ge 0) { throw "$($f.Name) contains your user name" }
    }
}

if ($Tests) {
    New-Item -ItemType Directory -Force "$PSScriptRoot\release\tests" | Out-Null; $all = Get-ChildItem "$PSScriptRoot\tests\*.cs"
    foreach ($t in $all) { Build "$PSScriptRoot\release\tests\$($t.BaseName).exe" (@('/target:exe', '/warn:0', "/main:$($t.BaseName)") + $all.FullName); "Built $($t.BaseName)" }
    return
}
if ($Icon) { Draw 'ico' "$PSScriptRoot\src\app.ico" }
$app = @('/target:winexe', "/win32icon:$PSScriptRoot\src\app.ico")
$box = "$PSScriptRoot\release\OLEDRest"
if ($Pack -or $Store) { New-Item -ItemType Directory -Force $box | Out-Null; $Out = "$box\OLEDRest.exe" }
Build $Out $app
"Built $Out"
$full = (Get-Item $Out).VersionInfo.FileVersion; $version = $full -replace '\.0$'

if ($Pack) {
    $text = @{ 'README.txt' = 'README.txt'; 'LICENSE' = 'LICENSE.txt'; 'PRIVACY.md' = 'PRIVACY.txt' }
    foreach ($f in $text.Keys) { (Get-Content "$PSScriptRoot\$f" -Encoding UTF8) | Out-File "$box\$($text[$f])" -Encoding utf8 }
    $files = @('OLEDRest.exe') + $text.Values | ForEach-Object { Get-Item "$box\$_" }; Test-Private $files
    $zip = "$PSScriptRoot\release\OLEDRest-$version.zip"; Compress-Archive -Path $files.FullName -DestinationPath $zip -Force
    "Packed $zip"; "SHA256 $((Get-FileHash $zip).Hash)"
}

if ($Store) {
    $lay = "$PSScriptRoot\release\store"; if (Test-Path $lay) { Remove-Item $lay -Recurse -Force }; New-Item -ItemType Directory -Force $lay | Out-Null
    Copy-Item $Out $lay; Draw 'store' "$lay\Assets"
    $m = [IO.File]::ReadAllText("$PSScriptRoot\store\AppxManifest.xml") -replace '(<Identity [^>]*Version=")[^"]*', "`${1}$full"; [IO.File]::WriteAllText("$lay\AppxManifest.xml", $m)
    $conf = "$PSScriptRoot\release\priconfig.xml"
    & "$Store\makepri.exe" createconfig /cf $conf /dq en-US /o | Out-Null; if ($LASTEXITCODE -ne 0) { throw 'makepri createconfig failed' }
    [IO.File]::WriteAllText($conf, ([IO.File]::ReadAllText($conf) -replace '(?s)<packaging>.*?</packaging>', ''))      # one package for all screen sizes
    & "$Store\makepri.exe" new /pr $lay /cf $conf /mn "$lay\AppxManifest.xml" /of "$lay\resources.pri" /o | Out-Null; if ($LASTEXITCODE -ne 0) { throw 'makepri new failed' }
    Remove-Item $conf; Test-Private (Get-ChildItem $lay -Recurse -File)
    $msix = "$PSScriptRoot\release\OLEDRest-$version.msix"
    & "$Store\makeappx.exe" pack /d $lay /p $msix /o | Out-Null; if ($LASTEXITCODE -ne 0) { throw 'makeappx failed' }
    "Packed $msix"; "SHA256 $((Get-FileHash $msix).Hash)"
}
