# MapNow 벤치마크: 탐색기(Windows 셸 복사 엔진) · robocopy(기본) · FastCopy · MapNow 를 같은 PC 에서 비교
#   powershell -ExecutionPolicy Bypass -File bench.ps1 -Src F:\mapbench -Out "F:\mapbench\out;G:\mapbench\out;E:\mapbench\out" -Tools explorer,robocopy,fastcopy,mapnow
# 원본: <Src>\big (8 GB 파일 1개), <Src>\small (작은 파일 3만 개) — gen.py 로 만듦
# 큰 파일은 도구마다 MapNow 무버퍼 복사로 '캐시에 없는' 새 원본을 만들어 씀 (버퍼를 쓰는 도구가 캐시 덕을 보지 않게).
# 시간 두 가지: 도구가 끝난 시각 · 대상 파일을 모두 디스크에 기록(FlushFileBuffers)한 시각.
param(
  [string]$Src = "F:\mapbench",
  [string]$Out = "G:\mapbench\out",
  [string[]]$Tools = @("explorer", "robocopy", "fastcopy", "mapnow"),
  [string[]]$Sets = @("big", "small"),
  [string]$MapNow = "$PSScriptRoot\..\bin\Release\SwiftHaul.exe",
  [string]$FastCopy = "$env:USERPROFILE\FastCopy\fcp.exe",
  [string]$Csv = "$PSScriptRoot\results.csv"
)
$ErrorActionPreference = "Stop"
$Tools = @($Tools | ForEach-Object { $_ -split "," }); $Sets = @($Sets | ForEach-Object { $_ -split "," })
Add-Type -TypeDefinition @"
using System; using System.IO; using System.Runtime.InteropServices; using Microsoft.Win32.SafeHandles;
public static class B {
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
  struct SHFILEOPSTRUCT { public IntPtr hwnd; public uint wFunc; public string pFrom; public string pTo; public ushort fFlags; public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string lpszProgressTitle; }
  [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref SHFILEOPSTRUCT op);
  // 탐색기와 같은 셸 복사 엔진 (Vista 이후 SHFileOperation 은 IFileOperation 위에서 돎)
  public static int ShellCopy(string from, string to) {
    var op = new SHFILEOPSTRUCT { wFunc = 2, pFrom = from + "\0\0", pTo = to + "\0\0", fFlags = 0x0614 };
    return SHFileOperationW(ref op);
  }
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr sa, uint d, uint f, IntPtr t);
  [DllImport("kernel32.dll")] static extern bool FlushFileBuffers(SafeFileHandle h);
  public static int FlushTree(string dir) {
    int n = 0;
    foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
      using (var h = CreateFileW(f, 0x40000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) if (!h.IsInvalid && FlushFileBuffers(h)) n++;
    return n;
  }
}
"@

function Clean($p) { if (Test-Path $p) { cmd /c "rd /s /q `"$p`"" | Out-Null } }

function Run-Tool($tool, $from, $toDir) {
  New-Item -ItemType Directory -Force $toDir | Out-Null
  $name = Split-Path $from -Leaf
  switch ($tool) {
    "explorer" { [B]::ShellCopy($from, $toDir) | Out-Null }
    "robocopy" { robocopy $from (Join-Path $toDir $name) /E /NFL /NDL /NJH /NJS /NP | Out-Null }
    "robocopy-mt" { robocopy $from (Join-Path $toDir $name) /E /MT:16 /NFL /NDL /NJH /NJS /NP | Out-Null }
    "fastcopy" { & $FastCopy /cmd=force_copy /no_ui /auto_close /no_confirm_stop $from /to="$toDir\" | Out-Null }
    "mapnow" { & $MapNow copy $from $toDir -q -y | Out-Null }
    "mapnow-cf" { $env:MAPNOW_COPYFILE = "1"; & $MapNow copy $from $toDir -q -y | Out-Null; $env:MAPNOW_COPYFILE = $null }
  }
}

$rows = @()
foreach ($o in $Out.Split(";")) {
  $drive = (Split-Path $o -Qualifier)
  foreach ($set in $Sets) {
    foreach ($tool in $Tools) {
      $dst = Join-Path $o ("r-" + $set + "-" + $tool)
      Clean $dst
      $from = Join-Path $Src $set
      if ($set -eq "big") {
        # 캐시에 없는 새 원본 (MapNow 무버퍼 쓰기 = 페이지 캐시에 남지 않음)
        $cold = Join-Path $Src ("cold-" + $tool)
        Clean $cold
        & $MapNow copy (Join-Path $Src "big\big.bin") $cold -q -y --unbuffered | Out-Null
        $from = $cold
      }
      [GC]::Collect(); Start-Sleep -Seconds 3
      $sw = [Diagnostics.Stopwatch]::StartNew()
      Run-Tool $tool $from $dst
      $t1 = $sw.Elapsed.TotalSeconds
      if ($set -eq "big") { [B]::FlushTree($dst) | Out-Null }   # 작은 파일 3만 개를 하나씩 flush 하면 그것만 수십 초라 큰 파일만
      $t2 = $sw.Elapsed.TotalSeconds
      $files = (Get-ChildItem $dst -Recurse -File | Measure-Object -Property Length -Sum)
      $row = [pscustomobject]@{ set = $set; dest = $drive; src = (Split-Path $Src -Qualifier); tool = $tool; seconds = [math]::Round($t1, 2); flushed = [math]::Round($t2, 2); files = $files.Count; bytes = $files.Sum; mbps = [math]::Round($files.Sum / 1MB / $t2, 0) }
      $row | Format-Table -HideTableHeaders | Out-String | Write-Host -NoNewline
      $rows += $row
      Clean $dst
      if ($set -eq "big") { Clean $cold }
    }
  }
}
$rows | Export-Csv -NoTypeInformation -Encoding UTF8 -Append $Csv
$rows | Format-Table -AutoSize
