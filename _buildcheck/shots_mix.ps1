# v2.6: mixed room proof -- host fills the room with 3 computer dealers FIRST,
# then a real guest joins. Expected: the extra computer dealer gets evicted so the
# lobby never shows 5 seats, and the match starts with 2 humans + 2 computers.
# ASCII-only on purpose: Windows PowerShell 5.1 mis-parses UTF-8 without BOM.
$ErrorActionPreference = "Stop"
$exe = "D:\UnityGames\WarOfTheArmsDealers\Build\Profiteer.exe"
$dir = "D:\UnityGames\WarOfTheArmsDealers\_buildcheck\shots"
New-Item -ItemType Directory -Force -Path $dir | Out-Null
if (-not (Test-Path $exe)) { Write-Output "MISSING $exe"; exit 1 }

Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 900

$hlog = "D:\UnityGames\WarOfTheArmsDealers\_buildcheck\mix_host.log"
$glog = "D:\UnityGames\WarOfTheArmsDealers\_buildcheck\mix_guest.log"
foreach ($f in @($hlog, $glog)) { if (Test-Path $f) { Remove-Item $f -Force } }
Get-ChildItem $dir -Filter "ai_mix*" -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue

Write-Host "== host (1920x1080, 3 computer dealers then wait for a real guest) =="
$hproc = Start-Process -FilePath $exe -PassThru -ArgumentList @(
    "-screen-fullscreen", "0",
    "-screen-width", "1920", "-screen-height", "1080",
    "-logFile", $hlog,
    "-shot", "$dir\ai_mix.png",
    "-aimixdemo"
)
Start-Sleep -Seconds 4

Write-Host "== guest (720x1280, portrait) joins 127.0.0.1:7777 =="
$gproc = Start-Process -FilePath $exe -PassThru -ArgumentList @(
    "-screen-fullscreen", "0",
    "-screen-width", "720", "-screen-height", "1280",
    "-logFile", $glog,
    "-shot", "$dir\ai_mix_guest.png",
    "-autojoin", "127.0.0.1:7777",
    "-joinhold", "45"
)

for ($i = 0; $i -lt 240; $i++) {
    Start-Sleep -Milliseconds 500
    $hproc.Refresh()
    if ($hproc.HasExited) { break }
}
if (-not $hproc.HasExited) { Write-Host "   host timeout, killing"; $hproc.Kill() }

for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep -Milliseconds 500
    $gproc.Refresh()
    if ($gproc.HasExited) { break }
}
if (-not $gproc.HasExited) { $gproc.Kill() }
Start-Sleep -Milliseconds 800
Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force

Write-Host "== host log (AiMix) =="
if (Test-Path $hlog) { Select-String -Path $hlog -Pattern "\[AiMix\]" | ForEach-Object { "   " + $_.Line } }
Write-Host "== guest log (JoinHold) =="
if (Test-Path $glog) { Select-String -Path $glog -Pattern "\[JoinHold\]" | ForEach-Object { "   " + $_.Line } }

Write-Host "== errors =="
foreach ($f in @($hlog, $glog)) {
    if (Test-Path $f) {
        $e = Select-String -Path $f -Pattern "Exception|NullReference" -ErrorAction SilentlyContinue
        if ($e) { Write-Host ("   " + (Split-Path $f -Leaf) + " -> " + $e.Count + " ???") } else { Write-Host ("   " + (Split-Path $f -Leaf) + " -> 0 ???") }
    }
}

Write-Host "== shots =="
Get-ChildItem $dir -Filter "ai_mix*" | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize
Write-Host "MIXDONE"

