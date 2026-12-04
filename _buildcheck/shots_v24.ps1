# v2.4 截圖：直式 720×1280 與橫式 1920×1080 各跑一次 -shot，把每一頁都拍下來。
# 這台機器只有 Windows PowerShell 5.1（沒有 pwsh、沒有三元的 ?: 運算子）。
# 注意：被遮住的視窗會被 Unity 節流到 1–2 fps，ScreenCapture 就會拍到舊畫面，
#       所以啟動後一定要把視窗叫到前景（曾拍到「_urgent_shop 其實是賣單」）。
$ErrorActionPreference = "Stop"
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class WinFg {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
}
"@
$exe = "D:\UnityGames\WarOfTheArmsDealers\Build\Profiteer.exe"
$dir = "D:\UnityGames\WarOfTheArmsDealers\_buildcheck\shots"
New-Item -ItemType Directory -Force -Path $dir | Out-Null

function Run-Shots($prefix, $w, $h) {
    Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 800
    $log = "$dir\..\demo_$prefix.log"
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
        [WinFg]::ShowWindow($hd, 9) | Out-Null
        for ($k = 0; $k -lt 8; $k++) {
            [WinFg]::BringWindowToTop($hd) | Out-Null
            [WinFg]::SetForegroundWindow($hd) | Out-Null
            Start-Sleep -Milliseconds 250
        }
        Write-Host "   視窗已叫到前景"
    } else {
        Write-Host "   拿不到視窗代碼（可能已結束），照樣等它跑完"
    }
    for ($i = 0; $i -lt 300; $i++) {
        Start-Sleep -Seconds 2
        $p.Refresh()
        if ($p.HasExited) { break }
    }
    if (-not $p.HasExited) { Write-Host "   超時，強制結束"; $p.Kill() }
    Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
    Write-Host ("   " + (Select-String -Path $log -Pattern "\[Demo\] 完成|\[Demo\] 急需狀態" -ErrorAction SilentlyContinue | ForEach-Object { $_.Line }))
}

Run-Shots "p8" 720 1280
Run-Shots "l8" 1920 1080

Write-Host "== 產出的截圖 =="
Get-ChildItem $dir -Filter "p8_*.png" | Select-Object Name, Length | Format-Table -AutoSize
Get-ChildItem $dir -Filter "l8_*.png" | Select-Object Name, Length | Format-Table -AutoSize
Write-Host "SHOTS_DONE"
