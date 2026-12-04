# v2.4 建置：先同步到鏡像專案（避免鎖住主專案），再用 batchmode 建 Windows + Android，最後把成品搬回來。
# 踩過的坑（這台機器只有 Windows PowerShell 5.1，沒有 pwsh、沒有三元的 ?:）：
#  1) `& $unity` 會在 Unity 啟動器把真正的工作行程拉起來之後就「提早返回」，
#     所以要「輪詢 log 等 BUILD_RESULT」＋「等 Unity 行程真的結束」，不能只看 & 的回傳。
#  2) Unity -quit 之後行程還會活幾秒；不等它結束，下一個 batchmode 會直接
#     「another Unity instance is running with this project open」然後什麼都不做就退出。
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
    Write-Host "== 建置 $label =="
    & $unity -batchmode -quit -projectPath $dst -executeMethod $method -logFile $log
    $hit = $null
    for ($i = 0; $i -lt 600; $i++) {
        if (Test-Path $log) {
            $hit = Select-String -Path $log -Pattern "BUILD_RESULT=" -ErrorAction SilentlyContinue | Select-Object -Last 1
            if ($hit) { break }
        }
        Start-Sleep -Seconds 2
    }
    Wait-UnityExit
    if ($hit) { Write-Host ("   " + $hit.Line); return $hit.Line }
    Write-Host "   找不到 BUILD_RESULT（$log）"
    return $null
}

Write-Host "== 1) 同步 Assets 到鏡像 =="
Wait-UnityExit
robocopy "$src\Assets" "$dst\Assets" /MIR /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
robocopy "$src\ProjectSettings" "$dst\ProjectSettings" /MIR /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
Write-Host "   同步完成"

$r1 = Build-Target "BuildScript.BuildWindows" "$src\_buildcheck\build15.log" "Windows 播放器"
$r2 = Build-Target "BuildScript.BuildAndroid" "$src\_buildcheck\android4.log" "Android APK"

Write-Host "== 4) 把成品搬回主專案 =="
robocopy "$dst\Build" "$src\Build" /MIR /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
Get-ChildItem "$src\Build" -Filter "Profiteer.*" | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize
if ($r1 -and $r2) { Write-Host "BUILD_DONE OK" } else { Write-Host "BUILD_DONE 有失敗項目" }
