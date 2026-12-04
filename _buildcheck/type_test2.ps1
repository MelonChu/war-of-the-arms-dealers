# 實測 v2：先把視窗搬到螢幕上看得到的位置，再點名字欄位打字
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
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int ht, bool repaint);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern IntPtr GetKeyState(int k);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
}
"@

$exe = "D:\UnityGames\WarOfTheArmsDealers\Build\Profiteer.exe"
$outDir = "D:\UnityGames\WarOfTheArmsDealers\_buildcheck"
Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

foreach ($s in [System.Windows.Forms.Screen]::AllScreens)
{ Write-Host "screen $($s.DeviceName) primary=$($s.Primary) bounds=$($s.Bounds)" }

$p = Start-Process -FilePath $exe -ArgumentList "-screen-fullscreen","0","-screen-width","1280","-screen-height","720","-logFile","$outDir\type_test.log" -PassThru
Start-Sleep -Seconds 6
$p.Refresh()
$h = $p.MainWindowHandle
Write-Host "pid=$($p.Id) hwnd=$h title='$($p.MainWindowTitle)'"

# 把視窗搬到主螢幕左上 (60,60) 並固定大小
[W32]::ShowWindow($h, 9) | Out-Null
[W32]::MoveWindow($h, 60, 60, 1300, 780, $true) | Out-Null
Start-Sleep -Milliseconds 900
[W32]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 700

$wr = New-Object W32+RECT; [W32]::GetWindowRect($h, [ref]$wr) | Out-Null
$cr = New-Object W32+RECT; [W32]::GetClientRect($h, [ref]$cr) | Out-Null
$pt = New-Object W32+POINT; [W32]::ClientToScreen($h, [ref]$pt) | Out-Null
$cw = $cr.R - $cr.L; $ch = $cr.B - $cr.T
Write-Host "window=($($wr.L),$($wr.T))-($($wr.R),$($wr.B)) client=$cw x $ch origin=($($pt.X),$($pt.Y))"

$scale = [Math]::Min($cw / 1920.0, $ch / 1080.0)
$ox = ($cw - 1920 * $scale) / 2.0
$oy = ($ch - 1080 * $scale) / 2.0
$vx = 690 + 360; $vy = 279.6 + 32
$sx = [int]($pt.X + $ox + $vx * $scale)
$sy = [int]($pt.Y + $oy + $vy * $scale)
Write-Host "scale=$([Math]::Round($scale,3)) name-field screen=($sx,$sy)"

function Shot($name) {
  $bmp = New-Object System.Drawing.Bitmap $cw, $ch
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($pt.X, $pt.Y, 0, 0, (New-Object System.Drawing.Size $cw, $ch))
  $g.Dispose()
  $bmp.Save("$outDir\$name.png", [System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
  Write-Host "shot $name.png"
}

Shot "u0_before"

[W32]::SetCursorPos($sx, $sy) | Out-Null
Start-Sleep -Milliseconds 400
Shot "u1_hover"
[W32]::mouse_event(0x0002, 0, 0, 0, 0)
Start-Sleep -Milliseconds 80
[W32]::mouse_event(0x0004, 0, 0, 0, 0)
Start-Sleep -Milliseconds 700
Shot "u2_clicked"

$fg = [W32]::GetForegroundWindow()
$sb = New-Object System.Text.StringBuilder 256
[W32]::GetWindowText($fg, $sb, 256) | Out-Null
Write-Host "foreground hwnd=$fg title='$($sb.ToString())' match=$($fg -eq $h)"

[System.Windows.Forms.SendKeys]::SendWait("^a")
Start-Sleep -Milliseconds 250
[System.Windows.Forms.SendKeys]::SendWait("QWERTY")
Start-Sleep -Milliseconds 500
Shot "u3_typed"

# 順便試 IP 欄位（同樣的 TextField 路徑）
$iy = 1080 * 0.07 + 116 + 64 + 24 + 88 + 150 + 46 + 36
$ix = (1920 - 900) / 2 + 200
$sx2 = [int]($pt.X + $ox + $ix * $scale); $sy2 = [int]($pt.Y + $oy + $iy * $scale)
Write-Host "ip-field screen=($sx2,$sy2)"
[W32]::SetCursorPos($sx2, $sy2) | Out-Null
Start-Sleep -Milliseconds 250
[W32]::mouse_event(0x0002, 0, 0, 0, 0); Start-Sleep -Milliseconds 80; [W32]::mouse_event(0x0004, 0, 0, 0, 0)
Start-Sleep -Milliseconds 600
[System.Windows.Forms.SendKeys]::SendWait("^a")
[System.Windows.Forms.SendKeys]::SendWait("1.2.3.4")
Start-Sleep -Milliseconds 500
Shot "u4_iptyped"

Write-Host "still running=$(-not $p.HasExited)"
