# 驗證手機那條路（桌機 -forcetouch 用硬體鍵盤模擬）：欄位、編輯橫幅、完成鍵、字有沒有進來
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
$outDir = "D:\UnityGames\WarOfTheArmsDealers\_buildcheck\shots"
Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
$p = Start-Process -FilePath $exe -ArgumentList "-screen-fullscreen","0","-screen-width","1280","-screen-height","720","-forcetouch","-logFile","$outDir\..\run_touch.log" -PassThru
Start-Sleep -Seconds 6
$p.Refresh(); $h = $p.MainWindowHandle
[W32]::ShowWindow($h, 9) | Out-Null
[W32]::MoveWindow($h, 40, 40, 1300, 780, $true) | Out-Null
Start-Sleep -Milliseconds 900
[W32]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 700
$cr = New-Object W32+RECT; [W32]::GetClientRect($h, [ref]$cr) | Out-Null
$pt = New-Object W32+POINT; [W32]::ClientToScreen($h, [ref]$pt) | Out-Null
$cw = $cr.R - $cr.L; $ch = $cr.B - $cr.T
$scale = [Math]::Min($cw / 1920.0, $ch / 1080.0)
$ox = ($cw - 1920 * $scale) / 2.0; $oy = ($ch - 1080 * $scale) / 2.0
Write-Host "client ${cw}x${ch} scale=$([Math]::Round($scale,3))"

function Shot($name) {
  $bmp = New-Object System.Drawing.Bitmap $cw, $ch
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($pt.X, $pt.Y, 0, 0, (New-Object System.Drawing.Size $cw, $ch))
  $g.Dispose(); $bmp.Save("$outDir\$name.png", [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
  Write-Host "shot $name.png"
}
function Click($vx, $vy) {
  $sx = [int]($pt.X + $ox + $vx * $scale); $sy = [int]($pt.Y + $oy + $vy * $scale)
  [W32]::SetCursorPos($sx, $sy) | Out-Null
  Start-Sleep -Milliseconds 280
  [W32]::mouse_event(0x0002, 0, 0, 0, 0); Start-Sleep -Milliseconds 90; [W32]::mouse_event(0x0004, 0, 0, 0, 0)
  Start-Sleep -Milliseconds 600
}

Shot "g0_touch_lobby"
Click 1050 311.6                 # 點名字欄位 -> 應該開編輯（橫幅出現）
Shot "g1_editing"
# 清空再打：Backspace x8 + TEST
1..8 | ForEach-Object { [System.Windows.Forms.SendKeys]::SendWait("{BACKSPACE}"); Start-Sleep -Milliseconds 60 }
[System.Windows.Forms.SendKeys]::SendWait("TEST"); Start-Sleep -Milliseconds 400
Shot "g2_typed"
Click 1772 44                    # 頂部橫幅的「完成」
Shot "g3_done"
Click 656.7 441.6                # 名字芯片 1
Shot "g4_chip"
Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
Write-Host "DONE"
