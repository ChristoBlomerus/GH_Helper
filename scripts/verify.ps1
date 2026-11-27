<#
.SYNOPSIS
  Builds and tests everything: the .NET solution, then the overlay. Stops at the first failure.
.DESCRIPTION
  Run it from anywhere:  powershell -File scripts\verify.ps1
  Steps: dotnet build, dotnet test with coverage, then in overlay/ lint, typecheck, Vitest with coverage and the
  Playwright end-to-end tests. The e2e tests open the real overlay window, so they need a desktop session.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

# VS Code's extension host (and so Claude Code inside it) sets ELECTRON_RUN_AS_NODE=1. Electron then runs as plain Node,
# `require('electron').app` is undefined and the app dies at startup. Clear it for every step that may launch Electron.
Remove-Item Env:ELECTRON_RUN_AS_NODE -ErrorAction SilentlyContinue

# Vitest loads two copies of itself when the working directory's drive letter is lower case (c:\ instead of C:\),
# and then fails with "Vitest failed to find the current suite". Normalise it once, here.
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$root = $root.Substring(0, 1).ToUpperInvariant() + $root.Substring(1)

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

Invoke-Step 'dotnet build' $root { dotnet build GhCoach.slnx --nologo }
Invoke-Step 'dotnet test (coverage)' $root {
    dotnet test --solution GhCoach.slnx --no-build --coverage --coverage-settings tests/coverage.settings.xml --coverage-output-format cobertura
}

$overlay = Join-Path $root 'overlay'
Invoke-Step 'overlay: lint' $overlay { npm run lint }
Invoke-Step 'overlay: typecheck' $overlay { npm run typecheck }
Invoke-Step 'overlay: test (coverage)' $overlay { npm run test:coverage }
Invoke-Step 'overlay: e2e (builds, then launches the real app)' $overlay { npm run e2e }

Write-Host 'verify: all steps passed' -ForegroundColor Green
