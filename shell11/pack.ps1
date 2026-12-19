# MapNow Windows 11 menu package: builds MapNowShell11.dll, makes MapNowShell.msix (sparse, signed) into <out>.
#   powershell -ExecutionPolicy Bypass -File shell11\pack.ps1 -Version 1.0.0 -Out <stage folder>
#   Puts into <Out>: shell11-<ver>\MapNowShell11.dll, MapNowShell.msix, MapNowShell.cer, MapNowShell.dll (drag-drop handler)
param([Parameter(Mandatory)][string]$Version, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot; $root = Split-Path $here
$sdk = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin' -Directory | Where-Object Name -like '10.*' | Sort-Object Name | Select-Object -Last 1
$makeappx = Join-Path $sdk.FullName 'x64\makeappx.exe'; $signtool = Join-Path $sdk.FullName 'x64\signtool.exe'
cmd /c "`"$here\build.cmd`"" | Out-Null
# 끌기 메뉴 · 끌어서 놓기 대체 DLL (탐색기 확장, 모든 Windows): 설치 폴더에 두고 앱이 버전별 사본을 등록
cmd /c "`"$root\shellext\build.cmd`"" | Out-Null
if (-not (Test-Path "$root\shellext\MapNowShell.dll")) { throw 'MapNowShell.dll build failed' }
Copy-Item "$root\shellext\MapNowShell.dll" "$Out\MapNowShell.dll" -Force
if (-not (Test-Path "$here\out\MapNowShell11.dll")) { throw 'MapNowShell11.dll build failed' }
$dllDir = "shell11-$Version"
New-Item -ItemType Directory -Force "$Out\$dllDir" | Out-Null
Copy-Item "$here\out\MapNowShell11.dll" "$Out\$dllDir\MapNowShell11.dll" -Force
$pkg = Join-Path $env:TEMP ("mapnow-pkg-" + [guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Force $pkg | Out-Null
(Get-Content "$here\AppxManifest.template.xml" -Raw).Replace('{VER}', "$Version.0").Replace('{DLL}', "$dllDir\MapNowShell11.dll") | Set-Content "$pkg\AppxManifest.xml" -Encoding UTF8
Copy-Item "$here\logo.png" "$pkg\logo.png"
& $makeappx pack /d $pkg /p "$Out\MapNowShell.msix" /nv /o | Out-Null
if ($LASTEXITCODE) { throw 'makeappx failed' }
$pw = Get-Content "$root\signing\win\password.txt" -Raw
& $signtool sign /q /fd SHA256 /f "$root\signing\win\mapnow-shell.pfx" /p $pw "$Out\MapNowShell.msix"
if ($LASTEXITCODE) { throw 'signtool failed' }
Copy-Item "$here\MapNowShell.cer" "$Out\MapNowShell.cer" -Force
Remove-Item -Recurse -Force $pkg
"ok: $Out\MapNowShell.msix ($dllDir)"
