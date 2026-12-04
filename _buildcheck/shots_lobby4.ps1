# v2.5.1: 4-player lobby screenshot (verifies the "Start the war" button stays on screen).
# ASCII-only on purpose: Windows PowerShell 5.1 mis-parses UTF-8 without BOM.
$ErrorActionPreference = "Stop"
$exe = "D:\UnityGames\WarOfTheArmsDealers\Build\Profiteer.exe"
$dir = "D:\UnityGames\WarOfTheArmsDealers\_buildcheck\shots"
New-Item -ItemType Directory -Force -Path $dir | Out-Null
if (-not (Test-Path $exe)) { Write-Output "MISSING $exe"; exit 1 }

function Run-Lobby4($prefix, $w, $h) {
    Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 800
    $log = "$dir\..\lobby4_$prefix.log"
    if (Test-Path $log) { Remove-Item $log -Force -ErrorAction SilentlyContinue }
    Write-Host "== run $prefix ($w x $h) =="
    $p = Start-Process -FilePath $exe -PassThru -ArgumentList @(
        "-screen-fullscreen", "0",
        "-screen-width", "$w", "-screen-height", "$h",
        "-logFile", $log,
        "-shot", "$dir\$prefix.png",
        "-lobbydemo"
    )
    for ($i = 0; $i -lt 90; $i++) {
        Start-Sleep -Milliseconds 500
        $p.Refresh()
        if ($p.HasExited) { break }
    }
    if (-not $p.HasExited) { Write-Host "   timeout, killing"; $p.Kill() }
    Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
    if (Test-Path $log) {
        $lines = Select-String -Path $log -Pattern "\[Demo\]" -ErrorAction SilentlyContinue
        if ($lines) { $lines | ForEach-Object { Write-Host ("   " + $_.Line) } }
        $errs = Select-String -Path $log -Pattern "Exception|NullReference" -ErrorAction SilentlyContinue
        if ($errs) { Write-Host "   !! exception:"; $errs | Select-Object -First 5 | ForEach-Object { Write-Host ("   " + $_.Line) } } else { Write-Host "   (no exception)" }
    }
}

Run-Lobby4 "lobby4_l" 1920 1080
Run-Lobby4 "lobby4_p" 720 1280

Write-Host "== results =="
Get-ChildItem $dir -Filter "lobby4_*.png" | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize
Write-Output "SHOTS_DONE"
