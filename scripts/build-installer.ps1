<#
.SYNOPSIS
  Builds the Windows installer: GhCoach-Setup-<version>.exe, which installs the app, the plugin and BepInEx (when the game has none).
.DESCRIPTION
  Run it from anywhere:  powershell -File scripts\build-installer.ps1
  One version drives everything: overlay/package.json. It is passed to the .NET builds, so the plugin, host and app agree.
  Steps: check the pinned BepInEx download (SHA-256), build the plugin, publish the host self-contained, stage overlay/resources/game-mod
  (BepInEx + plugin + licences), check the staged files against the allowlist, then package with electron-builder.
  -StageOnly stops after the allowlist check and does not package.
#>
[CmdletBinding()]
param(
    [switch]$StageOnly
)

$ErrorActionPreference = 'Stop'
Remove-Item Env:ELECTRON_RUN_AS_NODE -ErrorAction SilentlyContinue

# The BepInEx release the plugin is built and tested against (docs/gaming-pc-setup.md). Bumping it means a new hash here and a new file
# list in BundleAllowlist.cs; the allowlist check below fails until both are updated.
$BepInExVersion = '5.4.23.6'
$BepInExSha256 = '6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755'
$BepInExUrl = "https://github.com/BepInEx/BepInEx/releases/download/v$BepInExVersion/BepInEx_win_x64_$BepInExVersion.zip"

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$root = $root.Substring(0, 1).ToUpperInvariant() + $root.Substring(1) # vitest and electron-builder want an upper-case drive letter
$overlay = Join-Path $root 'overlay'
$resources = Join-Path $overlay 'resources'
$hostOut = Join-Path $resources 'host'
$modOut = Join-Path $resources 'game-mod'
$cache = Join-Path $root '.cache\bepinex'

function Invoke-Step {
    param([string]$Name, [string]$WorkingDirectory, [scriptblock]$Command)
    Write-Host "== $Name" -ForegroundColor Cyan
    Push-Location $WorkingDirectory
    try {
        & $Command
        if ($LASTEXITCODE -ne 0) { throw "Step failed (exit code $LASTEXITCODE): $Name" }
    }
    finally {
        Pop-Location
    }
}

# Only ever deletes a staging folder that sits directly in overlay/resources, so a wrong path can't take anything else with it.
function Reset-StagingFolder {
    param([string]$Path)
    $parent = Split-Path -Parent $Path
    if ($parent -ne $resources -or (Split-Path -Leaf $Path) -notin 'host', 'game-mod') { throw "Refusing to clear '$Path'." }
    if (Test-Path $Path) { Remove-Item $Path -Recurse -Force }
    New-Item -ItemType Directory -Path $Path | Out-Null
}

function Write-Utf8File {
    param([string]$Path, [string]$Text)
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding $false))
}

$version = (Get-Content (Join-Path $overlay 'package.json') -Raw | ConvertFrom-Json).version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "overlay/package.json version '$version' must be x.y.z (the plugin version has to parse as System.Version)." }
Write-Host "Building GhCoach $version (BepInEx $BepInExVersion)" -ForegroundColor Green

# 1. BepInEx: downloaded once, kept in the git-ignored .cache, and only used when its hash is the pinned one.
$zip = Join-Path $cache "BepInEx_win_x64_$BepInExVersion.zip"
if (-not (Test-Path $zip)) {
    Write-Host "== download BepInEx $BepInExVersion" -ForegroundColor Cyan
    New-Item -ItemType Directory -Path $cache -Force | Out-Null
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    Invoke-WebRequest -Uri $BepInExUrl -OutFile $zip -UseBasicParsing
}
$actual = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actual -ne $BepInExSha256) {
    Remove-Item $zip -Force
    throw "BepInEx download has SHA-256 $actual, expected $BepInExSha256. The file was deleted; nothing was built."
}

# 2. The plugin (net472) and the host (self-contained single file, so the gaming PC needs no .NET runtime).
Invoke-Step 'build plugin' $root { dotnet build src/GhCoach.Bridge -c Release --nologo "-p:Version=$version" }
Reset-StagingFolder $hostOut
Invoke-Step 'publish host' $root {
    dotnet publish src/GhCoach.Host -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:DebugType=None --nologo "-p:Version=$version" -o $hostOut
}

# 3. The bundle the host's `mod install` copies into the game folder.
Write-Host '== stage game-mod' -ForegroundColor Cyan
Reset-StagingFolder $modOut
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::ExtractToDirectory($zip, (Join-Path $modOut 'bepinex'))
$pluginOut = Join-Path $modOut 'plugin'
New-Item -ItemType Directory -Path $pluginOut | Out-Null
$built = Join-Path $root 'src\GhCoach.Bridge\bin\Release\net472'
foreach ($dll in 'GhCoach.Bridge.dll', 'GhCoach.Contracts.dll') { Copy-Item (Join-Path $built $dll) $pluginOut }
$licenses = Join-Path $modOut 'licenses'
New-Item -ItemType Directory -Path $licenses | Out-Null
Copy-Item (Join-Path $root 'third-party\*') $licenses
Write-Utf8File (Join-Path $modOut 'bundle.json') "{`"pluginVersion`":`"$version`",`"bepinexVersion`":`"$BepInExVersion`"}"

# 4. Nothing but our files and BepInEx's may be in the bundle: the game's own assemblies must never ship.
Invoke-Step 'check the bundle against the allowlist' $root {
    dotnet test --project tests/GhCoach.Setup.Tests --filter-method '*The_staged_bundle_passes_the_allowlist*'
}

if ($StageOnly) {
    Write-Host "Staged in $resources (host, game-mod). Not packaged (-StageOnly)." -ForegroundColor Yellow
    return
}

# 5. Package. `build:win` type-checks, builds the app and runs electron-builder, which adds the staged folders as extraResources.
Invoke-Step 'package with electron-builder' $overlay { npm run build:win }

$setup = Join-Path $overlay "dist\GhCoach-Setup-$version.exe"
if (-not (Test-Path $setup)) { throw "electron-builder did not produce $setup." }
$hash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "Built $setup" -ForegroundColor Green
Write-Host "SHA-256 $hash"
