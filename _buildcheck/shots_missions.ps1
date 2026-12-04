# v2.7: hidden mission cards - screenshots + in-game behaviour proof.
# ASCII-only on purpose: Windows PowerShell 5.1 mis-parses UTF-8 without BOM.
#   -aidemo : host a room, add 3 computer dealers, start, let them play the whole match
#             while seat 0 (the human) is given NO commands at all.
#           The demo also opens the "my missions" panel for one shot and logs every
#           seat's 3 cards + the final trade/mission/total breakdown.
$ErrorActionPreference = "Stop"
$exe = "D:\UnityGames\WarOfTheArmsDealers\Build\Profiteer.exe"
$dir = "D:\UnityGames\WarOfTheArmsDealers\_buildcheck\shots"
New-Item -ItemType Directory -Force -Path $dir | Out-Null
if (-not (Test-Path $exe)) { Write-Output "MISSING $exe"; exit 1 }

function Run-AiDemo($prefix, $w, $h, $level) {
    Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 800
    $log = "$dir\..\m27_$prefix.log"
    if (Test-Path $log) { Remove-Item $log -Force -ErrorAction SilentlyContinue }
    Write-Host "== run $prefix ($w x $h, level $level) =="
    $p = Start-Process -FilePath $exe -PassThru -ArgumentList @(
        "-screen-fullscreen", "0",
        "-screen-width", "$w", "-screen-height", "$h",
        "-logFile", $log,
        "-shot", "$dir\$prefix.png",
        "-aidemo",
        "-ailevel", "$level"
    )
    for ($i = 0; $i -lt 300; $i++) {
        Start-Sleep -Milliseconds 500
        $p.Refresh()
        if ($p.HasExited) { break }
    }
    if (-not $p.HasExited) { Write-Host "   timeout, killing"; $p.Kill() }
    Get-Process Profiteer -ErrorAction SilentlyContinue | Stop-Process -Force

    if (Test-Path $log) {
        $lines = Select-String -Path $log -Pattern "\[AiDemo\]" -ErrorAction SilentlyContinue
        if ($lines) { $lines | ForEach-Object { Write-Host ("   " + $_.Line) } }
        $verdicts = Select-String -Path $log -Pattern "\[AiDemo\] (PASS|FAIL)" -ErrorAction SilentlyContinue
        Write-Host ("   verdicts: " + $verdicts.Count + " (PASS " +
                    (Select-String -Path $log -Pattern "\[AiDemo\] PASS" -ErrorAction SilentlyContinue).Count + ")")
        $errs = Select-String -Path $log -Pattern "Exception|NullReference" -ErrorAction SilentlyContinue
        if ($errs) {
            Write-Host "   !! exception:"
            $errs | Select-Object -First 5 | ForEach-Object { Write-Host ("   " + $_.Line) }
        } else { Write-Host "   (no exception)" }
    } else { Write-Host "   !! no log file" }
}

# level: 0 Easy / 1 Normal / 2 Hard / 3 Champion
Run-AiDemo "m27_l" 1920 1080 1
Run-AiDemo "m27_p" 720 1280 1

Write-Host "== results =="
Get-ChildItem $dir -Filter "m27*.png" | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize
Write-Output "SHOTS_DONE"
