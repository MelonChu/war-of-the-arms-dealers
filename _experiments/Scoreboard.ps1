# ============================================================================
#  Scoreboard.ps1 - build the markdown scoreboard from _experiments\results\*
#
#  Usage:
#     powershell -NoProfile -ExecutionPolicy Bypass -File _experiments\Scoreboard.ps1
#
#  Reads, for every label A..J:
#     results\<L>.json              -> compile OK, full numbers
#     results\<L>.compile_failed.txt-> compile FAILED + error list
#     (neither)                     -> NOT SUBMITTED
#  Writes _experiments\results\SCOREBOARD.md
#
#  Pure ASCII on purpose (PS 5.1 + non-ASCII .ps1 without BOM = parse chaos).
#  Chinese text lives in the OUTPUT file (written as UTF-8), never in this script.
# ============================================================================
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$res = Join-Path $root 'results'
$labels = @('A','B','C','D','E','F','G','H','I','J')

# ---- label -> model name (labels.json next to this script) ----
$map = @{}
$mapPath = Join-Path $root 'labels.json'
if (Test-Path -LiteralPath $mapPath) {
    $rawMap = Get-Content -LiteralPath $mapPath -Raw | ConvertFrom-Json
    foreach ($p in $rawMap.PSObject.Properties) {
        $m = ''; $n = ''
        if ($p.Value.PSObject.Properties.Name -contains 'model') { $m = [string]$p.Value.model }
        if ($p.Value.PSObject.Properties.Name -contains 'note') { $n = [string]$p.Value.note }
        $map[$p.Name] = @{ Model = $m; Note = $n }
    }
}
function Get-Name([string]$L) { if ($map.ContainsKey($L) -and $map[$L].Model -ne '') { return $map[$L].Model } else { return '(unknown)' } }
function Get-Note([string]$L) { if ($map.ContainsKey($L)) { return $map[$L].Note } else { return '' } }

$rows = @()
foreach ($L in $labels) {
    $jsonPath = Join-Path $res ($L + '.json')
    $failPath = Join-Path $res ($L + '.compile_failed.txt')

    if (Test-Path -LiteralPath $jsonPath) {
        $j = Get-Content -LiteralPath $jsonPath -Raw | ConvertFrom-Json
        $rows += [pscustomobject]@{
            Label = $L; Model = (Get-Name $L); Note = (Get-Note $L); Status = 'COMPILE OK'
            WealthMed = [double]$j.s1_wealthMed
            RatioMed = [double]$j.s1_ratioMed
            ErrCount = 0
            FirstErr = ''
            Orders = [int]$j.ordersPosted
            Sales = [int]$j.sales
            BuyCount = [int]$j.buys
            InertWorst = [double]$j.s1_inertWorst
            Bps = [int]$j.minDistinctBps
            Fake = [bool]$j.fakeUsed
            Bond = [bool]$j.bondUsed
            War = [bool]$j.warUsed
            Exc = [int]$j.exceptions
            Late = [int]$j.craftsLate
            Det = [bool]$j.determinism
        }
    }
    elseif (Test-Path -LiteralPath $failPath) {
        $txt = @(Get-Content -LiteralPath $failPath)
        $errLines = @($txt | Where-Object { $_ -match 'error CS' })
        $cnt = 0
        foreach ($ln in $txt) { if ($ln -match '^ERROR_COUNT=(\d+)') { $cnt = [int]$Matches[1] } }
        $first = ''
        if ($errLines.Count -gt 0) {
            $first = $errLines[0]
            $first = $first -replace '^.*error (CS\d+):', '$1:'
            $first = $first -replace '\[D:.*$', ''
            $first = $first.Trim()
        }
        $rows += [pscustomobject]@{
            Label = $L; Model = (Get-Name $L); Note = (Get-Note $L); Status = 'COMPILE FAILED'
            WealthMed = 0; RatioMed = 0
            ErrCount = $cnt; FirstErr = $first
            Orders = 0; Bps = 0; Fake = $false; Bond = $false; War = $false
            Exc = 0; Late = 0; Det = $false
        }
    }
    else {
        $rows += [pscustomobject]@{
            Label = $L; Model = (Get-Name $L); Note = (Get-Note $L); Status = 'NOT SUBMITTED'
            WealthMed = 0; RatioMed = 0; ErrCount = 0; FirstErr = ''
            Orders = 0; Bps = 0; Fake = $false; Bond = $false; War = $false
            Exc = 0; Late = 0; Det = $false
        }
    }
}

$rows = @($rows | Where-Object { -not ($_.Status -eq 'NOT SUBMITTED' -and $_.Model -eq '(unknown)') })

$ok = @($rows | Where-Object { $_.Status -eq 'COMPILE OK' })
$ranked = @($ok | Sort-Object -Property WealthMed -Descending)

$md = @()
$md += '# AI Dealer Challenge v1 - Scoreboard'
$md += ''
$md += ('generated: ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'))
$md += ''
$md += '## Delivery (did the submission even compile?)'
$md += ''
$md += '| label | model | status | errors | first error |'
$md += '| :--- | :--- | :--- | ---: | :--- |'
foreach ($r in $rows) {
    $e = $r.FirstErr
    if ($e -eq '') { $e = '-' }
    if ($e.Length -gt 110) { $e = $e.Substring(0, 110) + '...' }
    $md += ('| ' + $r.Label + ' | ' + $r.Model + ' | ' + $r.Status + ' | ' + $r.ErrCount + ' | ' + $e + ' |')
}
$md += ''
$nOk = $ok.Count
$nFail = @($rows | Where-Object { $_.Status -eq 'COMPILE FAILED' }).Count
$nNone = @($rows | Where-Object { $_.Status -eq 'NOT SUBMITTED' }).Count
$md += ('compiled ' + $nOk + ' / failed ' + $nFail + ' / not submitted ' + $nNone)
$md += ''
$md += '## PRIMARY - wealth median over the 10 environments (S1)'
$md += ''
$md += 'wealth = cash + bond market value at match end (materials and unsold items are NOT counted).'
$md += ''
$md += '| rank | label | model | wealth median | ratio median | sales | orders | buys | inert worst | distinct bps | fake | bond | war | late crafts |'
$md += '| ---: | :--- | :--- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | :--- | :--- | :--- | ---: |'
$i = 1
foreach ($r in $ranked) {
    $md += ('| ' + $i + ' | ' + $r.Label + ' | ' + $r.Model + ' | ' + $r.WealthMed.ToString('N0') + ' | ' + $r.RatioMed.ToString('N2') + ' | ' +
            $r.Sales + ' | ' + $r.Orders + ' | ' + $r.BuyCount + ' | ' + $r.InertWorst.ToString('P1') + ' | ' + $r.Bps + ' | ' +
            $r.Fake + ' | ' + $r.Bond + ' | ' + $r.War + ' | ' + $r.Late + ' |')
    $i++
}
$md += ''
$md += 'StdBot (the reference bot inside the sim) is the 1.00 baseline for ratio.'
$md += ''
$notes = @($rows | Where-Object { $_.Note -ne '' })
if ($notes.Count -gt 0) {
    $md += '## Notes'
    $md += ''
    foreach ($r in $notes) { $md += ('- ' + $r.Label + ' (' + $r.Model + '): ' + $r.Note) }
    $md += ''
}

$outPath = Join-Path $res 'SCOREBOARD.md'
$md -join "`r`n" | Set-Content -LiteralPath $outPath -Encoding utf8
Write-Output ('wrote ' + $outPath)
$ranked | Format-Table Label, Status, WealthMed, RatioMed, Orders -AutoSize | Out-String | Write-Output

