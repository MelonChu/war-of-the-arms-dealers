# 驗收：名字欄位（點名字芯片 / 打字 / 開房後名字是否帶進去）+ 直式版面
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
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

function Run-Lobby([int]$vw, [int]$vh, [string]$tag) {
  Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
  Start-Sleep -Milliseconds 500
  $p = Start-Process -FilePath $exe -ArgumentList "-screen-fullscreen","0","-screen-width","$vw","-screen-height","$vh","-logFile","$outDir\..\run_$tag.log" -PassThru
  Start-Sleep -Seconds 6
  $p.Refresh()
  $h = $p.MainWindowHandle
  [W32]::ShowWindow($h, 9) | Out-Null
  [W32]::MoveWindow($h, 40, 40, [Math]::Min($vw + 20, 1500), [Math]::Min($vh + 60, 1000), $true) | Out-Null
  Start-Sleep -Milliseconds 900
  [W32]::SetForegroundWindow($h) | Out-Null
  Start-Sleep -Milliseconds 700
  $cr = New-Object W32+RECT; [W32]::GetClientRect($h, [ref]$cr) | Out-Null
  $pt = New-Object W32+POINT; [W32]::ClientToScreen($h, [ref]$pt) | Out-Null
  return @{ p = $p; h = $h; cw = ($cr.R - $cr.L); ch = ($cr.B - $cr.T); ox0 = $pt.X; oy0 = $pt.Y }
}

function ToScreen($ctx, [double]$vx, [double]$vy, [double]$virtW, [double]$virtH) {
  $scale = [Math]::Min($ctx.cw / $virtW, $ctx.ch / $virtH)
  $ox = ($ctx.cw - $virtW * $scale) / 2.0
  $oy = ($ctx.ch - $virtH * $scale) / 2.0
  return @([int]($ctx.ox0 + $ox + $vx * $scale), [int]($ctx.oy0 + $oy + $vy * $scale), $scale)
}

function Shot($ctx, $name) {
  $bmp = New-Object System.Drawing.Bitmap $ctx.cw, $ctx.ch
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($ctx.ox0, $ctx.oy0, 0, 0, (New-Object System.Drawing.Size $ctx.cw, $ctx.ch))
  $g.Dispose(); $bmp.Save("$outDir\$name.png", [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
  Write-Host "shot $name.png ($($ctx.cw)x$($ctx.ch))"
}

function ClickAt($sx, $sy) {
  [W32]::SetCursorPos($sx, $sy) | Out-Null
  Start-Sleep -Milliseconds 280
  [W32]::mouse_event(0x0002, 0, 0, 0, 0); Start-Sleep -Milliseconds 90; [W32]::mouse_event(0x0004, 0, 0, 0, 0)
  Start-Sleep -Milliseconds 500
}

# ================= 橫式 1280x720 =================
$c = Run-Lobby 1280 720 "land"
Shot $c "n0_lobby"

# 名字芯片 row1 col0 -> 虛擬 (510+146.7, 409.6+32)
$pt1 = ToScreen $c 656.7 441.6 1920 1080
Write-Host "chip0 screen=($($pt1[0]),$($pt1[1]))"
ClickAt $pt1[0] $pt1[1]
Shot $c "n1_chip_clicked"

# 點名字欄位 + 打 ASCII
$pt2 = ToScreen $c 1050 311.6 1920 1080
ClickAt $pt2[0] $pt2[1]
[System.Windows.Forms.SendKeys]::SendWait("^a"); Start-Sleep -Milliseconds 200
[System.Windows.Forms.SendKeys]::SendWait("{DEL}"); Start-Sleep -Milliseconds 200
[System.Windows.Forms.SendKeys]::SendWait("BOSS"); Start-Sleep -Milliseconds 500
Shot $c "n2_typed"

# 開房間，看名字有沒有帶進房間
$pt3 = ToScreen $c 960 622.6 1920 1080
ClickAt $pt3[0] $pt3[1]
Start-Sleep -Milliseconds 1200
Shot $c "n3_room"

Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 600

# ================= 直式 720x1280 =================
$c2 = Run-Lobby 720 1280 "port"
Shot $c2 "n4_lobby_portrait"
Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
Write-Host "DONE"
