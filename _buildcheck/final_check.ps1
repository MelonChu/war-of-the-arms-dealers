# 最終確認（桌機原生 TextField 路徑）：點欄位 -> 打字 -> 開房 -> 截圖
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
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int ht, bool repaint);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
}
"@
$exe = "D:\UnityGames\WarOfTheArmsDealers\Build\Profiteer.exe"
$outDir = "D:\UnityGames\WarOfTheArmsDealers\_buildcheck\shots"
Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 600
$p = Start-Process -FilePath $exe -ArgumentList "-screen-fullscreen","0","-screen-width","1280","-screen-height","720","-logFile","$outDir\..\final_desktop.log" -PassThru
Start-Sleep -Seconds 7
$p.Refresh(); $h = $p.MainWindowHandle
Write-Host "hwnd=$h"
[W32]::ShowWindow($h, 9) | Out-Null
[W32]::MoveWindow($h, 80, 80, 1300, 780, $true) | Out-Null
for ($i = 0; $i -lt 10; $i++) {
  [W32]::BringWindowToTop($h) | Out-Null
  [W32]::SetForegroundWindow($h) | Out-Null
  Start-Sleep -Milliseconds 400
  if ([W32]::GetForegroundWindow() -eq $h) { break }
}
Write-Host "foreground ok=$([W32]::GetForegroundWindow() -eq $h)"
Start-Sleep -Milliseconds 700
$cr = New-Object W32+RECT; [W32]::GetClientRect($h, [ref]$cr) | Out-Null
$pt = New-Object W32+POINT; [W32]::ClientToScreen($h, [ref]$pt) | Out-Null
$cw = $cr.R - $cr.L; $ch = $cr.B - $cr.T
$scale = [Math]::Min($cw / 1920.0, $ch / 1080.0)
$ox = ($cw - 1920 * $scale) / 2.0; $oy = ($ch - 1080 * $scale) / 2.0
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
  Start-Sleep -Milliseconds 300
  [W32]::mouse_event(0x0002, 0, 0, 0, 0); Start-Sleep -Milliseconds 100; [W32]::mouse_event(0x0004, 0, 0, 0, 0)
  Start-Sleep -Milliseconds 600
}
Shot "z0_lobby"
Click 300 900            # 先點一下空白處：吸收「啟動視窗的第一下」被作業系統吃掉的情況
Click 1050 311.6
[System.Windows.Forms.SendKeys]::SendWait("^a"); Start-Sleep -Milliseconds 250
[System.Windows.Forms.SendKeys]::SendWait("{DEL}"); Start-Sleep -Milliseconds 250
[System.Windows.Forms.SendKeys]::SendWait("KING"); Start-Sleep -Milliseconds 400
Shot "z1_typed"
Click 960 622.6
Start-Sleep -Milliseconds 1500
Shot "z2_room"
Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
Write-Host "DONE"
