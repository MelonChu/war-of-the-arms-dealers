# 只建 Windows 播放器（驗證用，比 build_v24.ps1 快一倍以上，不含 Android）。
# 同 build_v24.ps1 的兩個坑：Unity 啟動器會提早返回 → 要輪詢 log 的 BUILD_RESULT；
# 且 -quit 之後行程還會活幾秒 → 不等它結束，下一個 batchmode 會直接「another instance」退出。
$ErrorActionPreference = "Stop"
$src = "D:\UnityGames\WarOfTheArmsDealers"
$dst = "D:\UnityGames\_wotad_build"
$unity = "C:\Program Files\Unity\Hub\Editor\6000.4.3f1\Editor\Unity.exe"
$log = "$src\_buildcheck\build_winonly.log"

function Wait-UnityExit() {
    for ($i = 0; $i -lt 180; $i++) {
        if (-not (Get-Process Unity -ErrorAction SilentlyContinue)) { break }
        Start-Sleep -Seconds 2
    }
    Start-Sleep -Seconds 3
}

Wait-UnityExit
robocopy "$src\Assets" "$dst\Assets" /MIR /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
robocopy "$src\ProjectSettings" "$dst\ProjectSettings" /MIR /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
Write-Host "   同步完成"

if (Test-Path $log) { Remove-Item $log -Force }
& $unity -batchmode -quit -projectPath $dst -executeMethod BuildScript.BuildWindows -logFile $log
$hit = $null
for ($i = 0; $i -lt 600; $i++) {
    if (Test-Path $log) {
        $hit = Select-String -Path $log -Pattern "BUILD_RESULT=" -ErrorAction SilentlyContinue | Select-Object -Last 1
        if ($hit) { break }
    }
    Start-Sleep -Seconds 2
}
Wait-UnityExit
if ($hit) { Write-Host ("   " + $hit.Line) } else { Write-Host "   找不到 BUILD_RESULT" }

robocopy "$dst\Build" "$src\Build" /MIR /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
$dll = "$src\Build\Profiteer_Data\Managed\Assembly-CSharp.dll"
if (Test-Path $dll) { $f = Get-Item $dll; Write-Host ("   Assembly-CSharp.dll {0} bytes @ {1}" -f $f.Length, $f.LastWriteTime) }
Write-Host "WINBUILD_DONE"
