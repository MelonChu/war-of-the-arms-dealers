# v2.5 戰爭市場：建置後實跑播放器的 -shot 示範模式，把第 5 個頁籤（戰局）拍下來。
# 示範流程會在跑局途中注資紅國、炸藍國軍械庫，並等到獨家供應權開拍才截圖（Bootstrap.DemoRoutine）。
# 這台機器只有 Windows PowerShell 5.1（沒有 pwsh、沒有三元的 ?: 運算子）。
$ErrorActionPreference = "Stop"
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class WinFg25 {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
}
"@
$exe = "D:\UnityGames\WarOfTheArmsDealers\Build\Profiteer.exe"
$dir = "D:\UnityGames\WarOfTheArmsDealers\_buildcheck\shots"
New-Item -ItemType Directory -Force -Path $dir | Out-Null
if (-not (Test-Path $exe)) { Write-Output "找不到 $exe"; exit 1 }

function Run-Shots($prefix, $w, $h) {
    Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 800
    $log = "$dir\..\demo_$prefix.log"
    if (Test-Path $log) { Remove-Item $log -Force -ErrorAction SilentlyContinue }
    Write-Host "== 跑 $prefix（$w x $h）=="
    $p = Start-Process -FilePath $exe -PassThru -ArgumentList @(
        "-screen-fullscreen", "0",
        "-screen-width", "$w", "-screen-height", "$h",
        "-logFile", $log,
        "-shot", "$dir\$prefix.png"
    )
    for ($i = 0; $i -lt 40; $i++) {
        Start-Sleep -Milliseconds 500
        $p.Refresh()
        if ($p.HasExited) { break }
        if ($p.MainWindowHandle -ne [IntPtr]::Zero) { break }
    }
    $p.Refresh()
    $hd = $p.MainWindowHandle
    if ($hd -ne [IntPtr]::Zero) {
        [WinFg25]::ShowWindow($hd, 9) | Out-Null
        for ($k = 0; $k -lt 8; $k++) {
            [WinFg25]::BringWindowToTop($hd) | Out-Null
            [WinFg25]::SetForegroundWindow($hd) | Out-Null
            Start-Sleep -Milliseconds 250
        }
        Write-Host "   視窗已叫到前景"
    } else {
        Write-Host "   拿不到視窗代碼（可能已結束），照樣等它跑完"
    }
    for ($i = 0; $i -lt 420; $i++) {
        Start-Sleep -Seconds 2
        $p.Refresh()
        if ($p.HasExited) { break }
    }
    if (-not $p.HasExited) { Write-Host "   超時，強制結束"; $p.Kill() }
    Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
    if (Test-Path $log) {
        $lines = Select-String -Path $log -Pattern "\[Demo\] 戰爭市場|\[Demo\] 完成" -ErrorAction SilentlyContinue
        if ($lines) { $lines | ForEach-Object { Write-Host ("   " + $_.Line) } }
        $errs = Select-String -Path $log -Pattern "Exception|NullReference" -ErrorAction SilentlyContinue
        if ($errs) { Write-Host "   !! 有例外："; $errs | Select-Object -First 5 | ForEach-Object { Write-Host ("   " + $_.Line) } } else { Write-Host "   （沒有例外）" }
    }
}

Run-Shots "w25_l" 1920 1080
Run-Shots "w25_p" 720 1280

Write-Host "== 產出的戰爭市場截圖 =="
Get-ChildItem $dir -Filter "w25_*.png" | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize
Write-Output "SHOTS_DONE"
