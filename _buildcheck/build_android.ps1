# 只建 Android APK（不重跑 Windows）。與 build_v24.ps1 相同的兩個坑：輪詢 BUILD_RESULT、等 Unity 真的退出。
$ErrorActionPreference = "Stop"
$src = "D:\UnityGames\WarOfTheArmsDealers"
$dst = "D:\UnityGames\_wotad_build"
$unity = "C:\Program Files\Unity\Hub\Editor\6000.4.3f1\Editor\Unity.exe"
$log = "$src\_buildcheck\build_android_only.log"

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
& $unity -batchmode -quit -projectPath $dst -executeMethod BuildScript.BuildAndroid -logFile $log
$hit = $null
for ($i = 0; $i -lt 900; $i++) {
    if (Test-Path $log) {
        $hit = Select-String -Path $log -Pattern "BUILD_RESULT=" -ErrorAction SilentlyContinue | Select-Object -Last 1
        if ($hit) { break }
    }
    Start-Sleep -Seconds 2
}
Wait-UnityExit
if ($hit) { Write-Host ("   " + $hit.Line) } else { Write-Host "   找不到 BUILD_RESULT" }

Copy-Item "$dst\Build\Profiteer.apk" "$src\Build\Profiteer.apk" -Force
$f = Get-Item "$src\Build\Profiteer.apk"
Write-Host ("   Profiteer.apk {0} bytes @ {1}" -f $f.Length, $f.LastWriteTime)
Write-Host "ANDROIDBUILD_DONE"
