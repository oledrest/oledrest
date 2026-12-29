# Installs the Store version on a test machine, checks that it takes over what the zip version saved, removes it again and runs Microsoft's certification kit.
# It trusts a certificate of its own to do that, so run it only on a machine that is thrown away afterwards. Start it from the main folder.
$bad = 0; function Check([string]$what, [bool]$ok) { $(if ($ok) { 'ok    ' } else { 'FAIL  ' }) + $what; if (-not $ok) { $script:bad++ } }
if (-not $env:GITHUB_ACTIONS) { 'Only for GitHub''s test machine.'; exit 1 }
$kit = 'C:\Program Files (x86)\Windows Kits\10'; $bin = Get-ChildItem "$kit\bin\10.*\x64\makeappx.exe" | Sort-Object FullName | Select-Object -Last 1 | ForEach-Object { $_.DirectoryName }
./build.ps1 -Store $bin; $msix = (Get-ChildItem release\*.msix)[0].FullName; $who = ([xml](Get-Content store\AppxManifest.xml)).Package.Identity.Publisher
$c = New-SelfSignedCertificate -Type Custom -Subject $who -KeyUsage DigitalSignature -CertStoreLocation Cert:\CurrentUser\My -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}')
Export-Certificate -Cert $c -FilePath "$PWD\c.cer" | Out-Null; 'TrustedPeople', 'Root' | ForEach-Object { Import-Certificate -FilePath "$PWD\c.cer" -CertStoreLocation "Cert:\LocalMachine\$_" | Out-Null }; & "$bin\signtool.exe" sign /fd SHA256 /sha1 $c.Thumbprint $msix | Out-Null

$old = "$env:LOCALAPPDATA\OLEDRest"; New-Item -ItemType Directory -Force $old | Out-Null
"strength=2`r`nblack=1`r`nversion=4" | Out-File "$old\OLEDRest.settings.ini" -Encoding ascii; "screenoff=1500`r`ntaskbar=2" | Out-File "$old\OLEDRest.undo.ini" -Encoding ascii
Add-AppxPackage $msix; $p = Get-AppxPackage PlainlyUseful.OLEDRest; Check "installed: $($p.PackageFullName)" ($null -ne $p)
Start-Process "shell:AppsFolder\$($p.PackageFamilyName)!$((Get-AppxPackageManifest $p).Package.Applications.Application.Id)"; Start-Sleep 8
$r = Get-Process OLEDRest -ErrorAction SilentlyContinue; Check "it runs, with its window" ($r.Path -like '*WindowsApps*' -and $r.MainWindowTitle -eq 'OLEDRest')
$own = "$env:LOCALAPPDATA\Packages\$($p.PackageFamilyName)\LocalState"; Check 'the choices of the zip version came along' ((Get-Content "$own\OLEDRest.settings.ini") -contains 'strength=2'); Check 'and what Undo needs' ((Get-Content "$own\OLEDRest.undo.ini") -contains 'screenoff=1500')
$r | Stop-Process -Force; Start-Sleep 1; Remove-AppxPackage $p.PackageFullName; Check 'removed: its folder is gone' (-not (Test-Path $own))

$cert = "$kit\App Certification Kit\appcert.exe"; & $cert reset | Out-Null; & $cert test -appxpackagepath $msix -reportoutputpath "$PWD\report.xml" | Out-Null
[xml]$x = Get-Content report.xml; Check "Microsoft's certification kit: $($x.REPORT.OVERALL_RESULT)" ($x.REPORT.OVERALL_RESULT -eq 'PASS')
$x.SelectNodes('//TEST') | Where-Object { $_.RESULT.InnerText -ne 'PASS' } | ForEach-Object { "      $($_.RESULT.InnerText), $($_.NAME): " + (($_.SelectNodes('.//MESSAGE') | ForEach-Object { $_.TEXT }) -join '; ') }
if ($bad -eq 0) { 'ALL PASSED' } else { "$bad FAILED" }; exit $bad
