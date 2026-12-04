# v2.7 build: sync to mirror project, then batchmode build Windows + Android, copy artifacts back.
# NOTE: keep this file ASCII-only (Windows PowerShell 5.1 reads BOM-less .ps1 as ANSI).
$ErrorActionPreference = "Stop"
$src = "D:\UnityGames\WarOfTheArmsDealers"
$dst = "D:\UnityGames\_wotad_build"
$unity = "C:\Program Files\Unity\Hub\Editor\6000.4.3f1\Editor\Unity.exe"

function Wait-UnityExit() {
    for ($i = 0; $i -lt 180; $i++) {
        if (-not (Get-Process Unity -ErrorAction SilentlyContinue)) { break }
        Start-Sleep -Seconds 2
    }
    Start-Sleep -Seconds 3
}

function Build-Target($method, $log, $label) {
    if (Test-Path $log) { Remove-Item $log -Force }
    Write-Host "== BUILD $label =="
    & $unity -batchmode -quit -projectPath $dst -executeMethod $method -logFile $log
    $hit = $null
    for ($i = 0; $i -lt 900; $i++) {
        if (Test-Path $log) {
            $hit = Select-String -Path $log -Pattern "BUILD_RESULT=" -ErrorAction SilentlyContinue | Select-Object -Last 1
            if ($hit) { break }
        }
        Start-Sleep -Seconds 2
    }
    Wait-UnityExit
    if ($hit) { Write-Host ("   " + $hit.Line); return $hit.Line }
    Write-Host ("   BUILD_RESULT not found (" + $log + ")")
    return $null
}

Write-Host "== 1) sync Assets -> mirror =="
Wait-UnityExit
robocopy "$src\Assets" "$dst\Assets" /MIR /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
robocopy "$src\ProjectSettings" "$dst\ProjectSettings" /MIR /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
Write-Host "   sync done"

$r1 = Build-Target "BuildScript.BuildWindows" "$src\_buildcheck\build27_win.log" "Windows player"
$r2 = Build-Target "BuildScript.BuildAndroid" "$src\_buildcheck\build27_android.log" "Android APK"

Write-Host "== 4) copy artifacts back =="
robocopy "$dst\Build" "$src\Build" /MIR /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
Get-ChildItem "$src\Build" -Filter "Profiteer.*" | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize
if ($r1 -and $r2) { Write-Host "BUILD_DONE OK" } else { Write-Host "BUILD_DONE FAILED" }
