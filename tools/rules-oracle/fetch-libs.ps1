<#
Copies the game's rules assemblies and your own ModdingExport next to this tool, and builds the Unity stand-in.
Nothing here is committed: libs/ and export/ are git-ignored.

  .\fetch-libs.ps1 -Managed '\REALITYWARP-GAM\GH_Data\Managed' -Export '\REALITYWARP-GAM\Gloomhaven\ModdingExport'
#>
param(
    [Parameter(Mandatory)] [string] $Managed,
    [Parameter(Mandatory)] [string] $Export
)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$libs = Join-Path $here 'libs'
New-Item -ItemType Directory -Force -Path $libs | Out-Null

foreach ($name in 'ScenarioRuleLibrary', 'MapRuleLibrary', 'SharedLibrary', 'Utilities', 'SM.Utils', 'Newtonsoft.Json') {
    Copy-Item (Join-Path $Managed "$name.dll") (Join-Path $libs "$name.dll") -Force
}

# The real UnityEngine.CoreModule needs the Unity player; the rules assemblies use only 22 members of it, so a plain managed stand-in is enough.
dotnet build (Join-Path $here 'stub\UnityEngine.CoreModule.csproj') -c Release -nologo -v q
Copy-Item (Join-Path $here 'stub\bin\Release\net10.0\UnityEngine.CoreModule.dll') (Join-Path $libs 'UnityEngine.CoreModule.dll') -Force

$target = Join-Path $here 'export'
if (-not (Test-Path $target)) { Copy-Item $Export $target -Recurse }
Write-Host "Ready. Run: dotnet run --project `"$here`""
