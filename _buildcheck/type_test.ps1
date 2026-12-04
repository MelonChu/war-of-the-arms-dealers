# 實測：在打包後的 exe 裡點名字欄位並打字，看字有沒有進去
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
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
}
"@

$exe = "D:\UnityGames\WarOfTheArmsDealers\Build\Profiteer.exe"
$outDir = "D:\UnityGames\WarOfTheArmsDealers\_buildcheck"
Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

$p = Start-Process -FilePath $exe -ArgumentList "-screen-fullscreen","0","-screen-width","1280","-screen-height","720","-logFile","$outDir\type_test.log" -PassThru
Start-Sleep -Seconds 6
$p.Refresh()
$h = $p.MainWindowHandle
Write-Host "pid=$($p.Id) hwnd=$h title='$($p.MainWindowTitle)'"
if ($h -eq [IntPtr]::Zero) { Write-Host "NO_WINDOW"; exit 1 }

[W32]::ShowWindow($h, 9) | Out-Null      # SW_RESTORE
[W32]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 800

$cr = New-Object W32+RECT
[W32]::GetClientRect($h, [ref]$cr) | Out-Null
$pt = New-Object W32+POINT
[W32]::ClientToScreen($h, [ref]$pt) | Out-Null
$cw = $cr.R - $cr.L; $ch = $cr.B - $cr.T
Write-Host "client=$cw x $ch origin=($($pt.X),$($pt.Y))"

# 虛擬版面 1920x1080 -> 實際 client 的縮放與黑邊
$scale = [Math]::Min($cw / 1920.0, $ch / 1080.0)
$ox = ($cw - 1920 * $scale) / 2.0
$oy = ($ch - 1080 * $scale) / 2.0
# 名字欄位：虛擬 rect (510+180, 279.6, 720, 64)
$vx = 690 + 360; $vy = 279.6 + 32
$sx = [int]($pt.X + $ox + $vx * $scale)
$sy = [int]($pt.Y + $oy + $vy * $scale)
Write-Host "scale=$scale field screen=($sx,$sy)"

function Shot($name) {
  $bmp = New-Object System.Drawing.Bitmap $cw, $ch
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($pt.X, $pt.Y, 0, 0, (New-Object System.Drawing.Size $cw, $ch))
  $g.Dispose()
  $bmp.Save("$outDir\$name.png", [System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
  Write-Host "shot $outDir\$name.png"
}

Shot "t0_before"

[W32]::SetCursorPos($sx, $sy) | Out-Null
Start-Sleep -Milliseconds 300
[W32]::mouse_event(0x0002, 0, 0, 0, 0)   # LEFTDOWN
Start-Sleep -Milliseconds 80
[W32]::mouse_event(0x0004, 0, 0, 0, 0)   # LEFTUP
Start-Sleep -Milliseconds 600

Shot "t1_clicked"

# 清空：全選 + 退格，然後打 ASCII
[System.Windows.Forms.SendKeys]::SendWait("^a")
Start-Sleep -Milliseconds 200
[System.Windows.Forms.SendKeys]::SendWait("QQQ")
Start-Sleep -Milliseconds 400
[System.Windows.Forms.SendKeys]::SendWait("ABC123{ENTER}")
Start-Sleep -Milliseconds 600

Shot "t2_typed"

Write-Host "--- player log tail ---"
$log = Get-ChildItem "$env:USERPROFILE\AppData\LocalLow\MelonCompany" -Recurse -Filter "Player.log" -ErrorAction SilentlyContinue | Select-Object -First 1
if ($log) { Get-Content $log.FullName -Tail 30 }

Start-Sleep -Milliseconds 200
$p.Refresh()
Write-Host "still running=$(-not $p.HasExited)"
