# ============================================================================
#  RunSubmission.ps1 - build + run ONE submission through the scoring runner.
#
#  Usage:
#     powershell -NoProfile -ExecutionPolicy Bypass -File _experiments\RunSubmission.ps1 `
#         -Code  _experiments\submissions\A.cs  -Label A
#
#  What it does:
#     1. copies the submission VERBATIM into _experiments\build\<Label>\<Label>.cs
#        (never edited - if it does not compile, it does not compile)
#     2. writes an isolated csproj for that one submission only
#     3. dotnet build  -> on failure writes results\<Label>.compile_failed.txt and exits 1
#     4. dotnet run    -> writes results\<Label>.json  (31 deterministic matches)
#
#  NOTE: this file is pure ASCII on purpose (PS 5.1 mis-parses non-ASCII .ps1
#        without a BOM - a trap this project already hit).
# ============================================================================
param(
    [Parameter(Mandatory = $true)][string]$Code,
    [Parameter(Mandatory = $true)][string]$Label,
    [string]$Config = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$build = Join-Path $root ('build\' + $Label)
$res = Join-Path $root 'results'
New-Item -ItemType Directory -Force -Path $build | Out-Null
New-Item -ItemType Directory -Force -Path $res | Out-Null

if (-not (Test-Path -LiteralPath $Code)) { throw "submission not found: $Code" }

$codeDst = Join-Path $build ($Label + '.cs')
Copy-Item -LiteralPath $Code -Destination $codeDst -Force

$proj = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>disable</Nullable>
    <LangVersion>9</LangVersion>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <AssemblyName>Run_$Label</AssemblyName>
    <RootNamespace>Profiteer.Experiment</RootNamespace>
    <InvariantGlobalization>true</InvariantGlobalization>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="$Label.cs" />
    <Compile Include="..\..\contract\AiDealer.cs" />
    <Compile Include="..\..\runner\Runner.cs" />
    <Compile Include="..\..\runner\StdBot.cs" />
    <Compile Include="..\..\..\Assets\_Project\Scripts\Sim\Types.cs" />
    <Compile Include="..\..\..\Assets\_Project\Scripts\Sim\MatchSim.cs" />
  </ItemGroup>
</Project>
"@
$projPath = Join-Path $build ($Label + '.csproj')
Set-Content -LiteralPath $projPath -Value $proj -Encoding utf8

$env:DOTNET_CLI_UI_LANGUAGE = 'en'
$env:DOTNET_NOLOGO = '1'

# ---- 1) build ----
$buildLog = Join-Path $res ($Label + '.build.log')
$buildOut = & dotnet build $projPath -c $Config --nologo -v q 2>&1
$buildOut | Set-Content -LiteralPath $buildLog -Encoding utf8
$buildCode = $LASTEXITCODE

if ($buildCode -ne 0) {
    $errLines = @($buildOut | Where-Object { $_ -match 'error' })
    $failPath = Join-Path $res ($Label + '.compile_failed.txt')
    $report = @()
    $report += "LABEL=$Label"
    $report += "COMPILE=FAILED exit=$buildCode"
    $report += "ERROR_COUNT=$($errLines.Count)"
    $report += ''
    $report += '--- errors ---'
    if ($errLines.Count -eq 0) { $report += '(no line matched "error"; see the build log)' }
    else { $report += $errLines }
    $report | Set-Content -LiteralPath $failPath -Encoding utf8
    Write-Output "COMPILE=FAILED label=$Label exit=$buildCode errors=$($errLines.Count)"
    Write-Output "see: $failPath"
    if ($errLines.Count -gt 0) { $errLines | Select-Object -First 8 | ForEach-Object { Write-Output ("  " + $_) } }
    exit 1
}

# ---- 2) run (no build: stdout must be JSON only) ----
$jsonPath = Join-Path $res ($Label + '.json')
$runOut = & dotnet run -c $Config --project $projPath --no-build 2>&1
$runCode = $LASTEXITCODE
$runOut | Set-Content -LiteralPath $jsonPath -Encoding utf8

if ($runCode -ne 0) {
    Write-Output "RUN=FAILED label=$Label exit=$runCode"
    $runOut | Select-Object -First 20 | ForEach-Object { Write-Output ("  " + $_) }
    exit 1
}

# ---- 3) sanity: is it JSON, and did it produce the expected sections? ----
try {
    $j = Get-Content -LiteralPath $jsonPath -Raw | ConvertFrom-Json
}
catch {
    Write-Output "JSON=UNPARSEABLE label=$Label -> $jsonPath"
    exit 1
}

$n1 = @($j.s1).Count
$n2 = @($j.s2).Count
$n0 = @($j.s0).Count
Write-Output ("COMPILE=OK label={0} JSON=OK s0={1} s1={2} s2={3}" -f $Label, $n0, $n1, $n2)
Write-Output ("  determinism = {0}" -f $j.determinism)
Write-Output ("  PRIMARY wealth med = {0:N0} G   (sum {1:N0}, min {2:N0})" -f $j.s1_wealthMed, $j.s1_wealthSum, $j.s1_wealthMin)
Write-Output ("  ratio med   = {0:N3}   min = {1:N3}   (secondary only)" -f $j.s1_ratioMed, $j.s1_ratioMin)
Write-Output ("  match len   = {0:N0} .. {1:N0} s" -f $j.s1_lenMin, $j.s1_lenMax)
Write-Output ("  exceptions  = {0}   overCeiling = {1:P1}" -f $j.exceptions, $j.overCeilingRatio)
Write-Output ("  exits: {0}" -f $jsonPath)
exit 0
