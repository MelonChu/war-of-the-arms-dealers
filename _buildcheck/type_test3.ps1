# 實測 v3：只針對名字欄位，分兩段確認 (A) ASCII 打字 (B) 中文輸入法組字提交
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class W32 {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, int extra);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int ht, bool repaint);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
}
"@

$exe = "D:\UnityGames\WarOfTheArmsDealers\Build\Profiteer.exe"
$outDir = "D:\UnityGames\WarOfTheArmsDealers\_buildcheck"
Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

$p = Start-Process -FilePath $exe -ArgumentList "-screen-fullscreen","0","-screen-width","1280","-screen-height","720","-logFile","$outDir\type_test3.log" -PassThru
Start-Sleep -Seconds 6
$p.Refresh()
$h = $p.MainWindowHandle
[W32]::ShowWindow($h, 9) | Out-Null
[W32]::MoveWindow($h, 60, 60, 1300, 780, $true) | Out-Null
Start-Sleep -Milliseconds 900
[W32]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 700

$cr = New-Object W32+RECT; [W32]::GetClientRect($h, [ref]$cr) | Out-Null
$pt = New-Object W32+POINT; [W32]::ClientToScreen($h, [ref]$pt) | Out-Null
$cw = $cr.R - $cr.L; $ch = $cr.B - $cr.T
$scale = [Math]::Min($cw / 1920.0, $ch / 1080.0)
$ox = ($cw - 1920 * $scale) / 2.0
$oy = ($ch - 1080 * $scale) / 2.0
$sx = [int]($pt.X + $ox + (690 + 360) * $scale)
$sy = [int]($pt.Y + $oy + (279.6 + 32) * $scale)
Write-Host "name-field screen=($sx,$sy) scale=$([Math]::Round($scale,3))"

function Shot($name) {
  $bmp = New-Object System.Drawing.Bitmap $cw, $ch
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($pt.X, $pt.Y, 0, 0, (New-Object System.Drawing.Size $cw, $ch))
  $g.Dispose()
  # 只留名字欄位那一塊，方便看字
  $crop = New-Object System.Drawing.Rectangle ([int](($ox + 480 * $scale))), ([int](($oy + 260 * $scale))), ([int](900 * $scale)), ([int](90 * $scale))
  $b2 = $bmp.Clone($crop, $bmp.PixelFormat)
  $b2.Save("$outDir\$name.png", [System.Drawing.Imaging.ImageFormat]::Png)
  $b2.Dispose()
  $bmp.Dispose()
  Write-Host "shot $name.png"
}

[W32]::SetCursorPos($sx, $sy) | Out-Null
Start-Sleep -Milliseconds 350
[W32]::mouse_event(0x0002, 0, 0, 0, 0); Start-Sleep -Milliseconds 80; [W32]::mouse_event(0x0004, 0, 0, 0, 0)
Start-Sleep -Milliseconds 700
Shot "v0_clicked"

# --- A: ASCII ---
[System.Windows.Forms.SendKeys]::SendWait("^a")
Start-Sleep -Milliseconds 250
[System.Windows.Forms.SendKeys]::SendWait("{DEL}")
Start-Sleep -Milliseconds 250
[System.Windows.Forms.SendKeys]::SendWait("ABC")
Start-Sleep -Milliseconds 600
Shot "v1_ascii"

# --- B: 注音組字 + 空白提交 ---
[System.Windows.Forms.SendKeys]::SendWait("^a")
Start-Sleep -Milliseconds 200
[System.Windows.Forms.SendKeys]::SendWait("{DEL}")
Start-Sleep -Milliseconds 200
[System.Windows.Forms.SendKeys]::SendWait("su3 ")
Start-Sleep -Milliseconds 900
Shot "v2_ime_space"

# --- C: 注音組字 + Enter 提交 ---
[System.Windows.Forms.SendKeys]::SendWait("^a")
Start-Sleep -Milliseconds 200
[System.Windows.Forms.SendKeys]::SendWait("{DEL}")
Start-Sleep -Milliseconds 200
[System.Windows.Forms.SendKeys]::SendWait("ji3{ENTER}")
Start-Sleep -Milliseconds 900
Shot "v3_ime_enter"

Write-Host "still running=$(-not $p.HasExited)"
Start-Sleep -Milliseconds 300
Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
