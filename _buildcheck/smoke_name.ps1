# 冒煙測試（不是完整驗收）：只驗「名字欄位現在收得到字」這一件使用者回報的事。
#  1) 開 Windows 播放器
#  2) 用真實滑鼠點名字欄位（座標由虛擬解析度換算，自動適應螢幕大小）
#  3) 用 SendKeys 打 ASCII 與中文（WM_CHAR，不經 IME）→ 證明「收字 → 同步 → 重畫」整條路通
#  4) 截圖 + 檢查 Player.log 有沒有例外
# 注意：SendKeys 送的是已提交的字元，所以這個測試不驗 IME；IME 要在實機用注音/拼音手打。
$ErrorActionPreference = "Continue"
$root = "D:\UnityGames\WarOfTheArmsDealers"
$exe = Join-Path $root "Build\Profiteer.exe"
$shot = Join-Path $root "_buildcheck\shots\smoke_name.png"
$log = Join-Path $env:USERPROFILE "AppData\LocalLow\MelonCompany\黑心軍火商：兩頭賺\Player.log"
if (-not (Test-Path $log)) {
    $hit = Get-ChildItem (Join-Path $env:USERPROFILE "AppData\LocalLow") -Recurse -Filter "Player.log" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($hit) { $log = $hit.FullName }
}

if (-not (Test-Path $exe)) { Write-Output "找不到 $exe"; exit 1 }
if (Test-Path $log) { Remove-Item $log -Force -ErrorAction SilentlyContinue }

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class W32 {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
}
"@

$p = Start-Process -FilePath $exe -PassThru
Start-Sleep -Seconds 7
[void][W32]::SetForegroundWindow($p.MainWindowHandle)
Start-Sleep -Milliseconds 700

# ---- 視窗客戶區 → 虛擬座標換算（播放器可能是視窗模式，不能假設全螢幕）----
$rc = New-Object W32+RECT
[void][W32]::GetClientRect($p.MainWindowHandle, [ref]$rc)
$origin = New-Object W32+POINT
[void][W32]::ClientToScreen($p.MainWindowHandle, [ref]$origin)

$cw = $rc.R - $rc.L
$ch = $rc.B - $rc.T
$scale = [Math]::Min($cw / 1920.0, $ch / 1080.0)
$ox = ($cw - 1920 * $scale) / 2.0
$oy = ($ch - 1080 * $scale) / 2.0
# 名字欄位：x = 510+180 = 690、y = 279.6、w = 720、h = 64 → 中心 (1050, 311.6)
$vx = 1050.0
$vy = 311.6
$sx = [int]($origin.X + $ox + $vx * $scale)
$sy = [int]($origin.Y + $ch - ($oy + (1080 - $vy) * $scale))
Write-Output "client ${cw}x${ch} at ($($origin.X),$($origin.Y)) / scale=$([Math]::Round($scale,3)) / click ($sx,$sy)"

[void][W32]::SetCursorPos($sx, $sy)
Start-Sleep -Milliseconds 250
[W32]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
[W32]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 900

# 全選 + 刪除，再打 ASCII 與中文（SendKeys 送 WM_CHAR，不經過 IME）
[System.Windows.Forms.SendKeys]::SendWait("^a")
Start-Sleep -Milliseconds 200
[System.Windows.Forms.SendKeys]::SendWait("{DELETE}")
Start-Sleep -Milliseconds 200
[System.Windows.Forms.SendKeys]::SendWait("AAA")
Start-Sleep -Milliseconds 400
[System.Windows.Forms.SendKeys]::SendWait("測")
Start-Sleep -Milliseconds 700

# ---- 截圖 ----
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$W = $b.Width; $H = $b.Height
$bmp = New-Object System.Drawing.Bitmap $W, $H
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($b.X, $b.Y, 0, 0, $bmp.Size)
$bmp.Save($shot, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Output "截圖 $shot"

Start-Sleep -Milliseconds 500
Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 800

Write-Output "==== Player.log 例外檢查 ===="
if (Test-Path $log) {
    $hits = Select-String -Path $log -Pattern "Exception|NullReference|CanvasEdit|error CS|Error:" -ErrorAction SilentlyContinue
    if ($hits) { $hits | Select-Object -First 20 | ForEach-Object { $_.Line } } else { Write-Output "（沒有例外）" }
} else { Write-Output "（沒有 Player.log：$log）" }
