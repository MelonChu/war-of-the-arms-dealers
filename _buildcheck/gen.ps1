# 產生離線編譯檢查用的 csproj（把 Unity 的所有 module DLL 展開成明確的 <Reference>）
# 用法：pwsh -File _buildcheck\gen.ps1  然後 dotnet build _buildcheck\CompileCheck.csproj
$ErrorActionPreference = "Stop"
$managed = "C:\Program Files\Unity\Hub\Editor\6000.4.3f1\Editor\Data\Managed"
$dlls = Get-ChildItem "$managed\UnityEngine\*.dll" | Sort-Object Name
$refs = foreach ($d in $dlls) {
    "    <Reference Include=`"$($d.BaseName)`"><HintPath>$($d.FullName)</HintPath><Private>false</Private></Reference>"
}
# 套件組件（uGUI / Input System）不在 Editor\Data\Managed 底下，要另外加，
# 否則 CanvasEdit.cs（InputField、InputSystemUIInputModule）在離線編譯檢查會被判成「找不到型別」。
$pkgs = @("UnityEngine.UI", "Unity.InputSystem", "Unity.TextMeshPro")
$pkgDir = Join-Path (Split-Path $PSScriptRoot -Parent) "Library\ScriptAssemblies"
foreach ($n in $pkgs) {
    $p = Join-Path $pkgDir "$n.dll"
    if (Test-Path $p) {
        $refs += "    <Reference Include=`"$n`"><HintPath>$p</HintPath><Private>false</Private></Reference>"
    }
}
$head = @'
<Project Sdk="Microsoft.NET.Sdk">
  <!-- 由 _buildcheck/gen.ps1 自動產生，請勿手改 -->
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <LangVersion>9</LangVersion>
    <Nullable>disable</Nullable>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <AssemblyName>CompileCheck</AssemblyName>
    <NoWarn>CS0649;CS0414;CS0169;CS0219</NoWarn>
    <DefineConstants>UNITY_STANDALONE_WIN;UNITY_6000_0_OR_NEWER</DefineConstants>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="..\Assets\_Project\Scripts\**\*.cs" />
  </ItemGroup>
  <ItemGroup>
'@
$tail = @'
  </ItemGroup>
</Project>
'@
$out = $head + ($refs -join "`r`n") + "`r`n" + $tail
Set-Content -Path (Join-Path $PSScriptRoot "CompileCheck.csproj") -Value $out -Encoding UTF8
Write-Output "已產生 CompileCheck.csproj，參考 $($dlls.Count) 個 Unity module DLL。"
