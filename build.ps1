#requires -Version 5.1
<#
    TouchCraft build script: build -> tests -> action smoke -> publish.

    Usage:
      powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 [-SkipSmoke] [-SkipTests]

    Uses the workspace-local .NET SDK (dotnet\) when present; otherwise falls back to dotnet on PATH.
    All CLI caches live inside this folder so the build also works in restricted shells.
#>
param(
    [switch]$SkipTests,
    [switch]$SkipSmoke,
    [switch]$SkipInstall
)

$ErrorActionPreference = 'Stop'
$Lab = Split-Path -Parent $MyInvocation.MyCommand.Path
$Dotnet = Join-Path $Lab 'dotnet\dotnet.exe'
if (-not (Test-Path $Dotnet)) {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $cmd) { throw 'dotnet not found. Run tools\dotnet-install.ps1 or install the .NET 10 SDK.' }
    $Dotnet = $cmd.Source
}

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_HOME = Join-Path $Lab '.dotnet-home'
$env:NUGET_PACKAGES = Join-Path $Lab '.nuget-packages'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $Lab '.nuget-http'
$env:TMP = Join-Path $Lab '.tmp'
$env:TEMP = $env:TMP
foreach ($d in $env:DOTNET_CLI_HOME, $env:NUGET_PACKAGES, $env:NUGET_HTTP_CACHE_PATH, $env:TMP) {
    New-Item -ItemType Directory -Force -Path $d | Out-Null
}

function Step([string]$name) { Write-Host ""; Write-Host "== $name" -ForegroundColor Cyan }

Step 'Build TouchCraft (Release)'
& $Dotnet build (Join-Path $Lab 'TouchCraft\TouchCraft.csproj') -c Release -v minimal
if ($LASTEXITCODE -ne 0) { throw 'TouchCraft build failed' }

if (-not $SkipTests) {
    Step 'Build + run synthetic-frame tests'
    & $Dotnet build (Join-Path $Lab 'TouchCraft.Tests\TouchCraft.Tests.csproj') -c Release -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'Tests build failed' }
    & (Join-Path $Lab 'TouchCraft.Tests\bin\Release\net10.0\TouchCraft.Tests.exe')
    if ($LASTEXITCODE -ne 0) { throw 'TouchCraft.Tests failed' }

    if (-not $SkipSmoke) {
        # IMPORTANT: executables under this workspace inherit a Low integrity label, which makes
        # WMI brightness writes fail. Copying the test binaries to %LOCALAPPDATA%\Programs first
        # lets them run at Medium integrity, exactly like the installed app does.
        Step 'Action smoke test from %LOCALAPPDATA% (real WMI brightness +-4%, volume up/down x2)'
        & $Dotnet build (Join-Path $Lab 'TouchCraft.Smoke\TouchCraft.Smoke.csproj') -c Release -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'Smoke build failed' }
        $smokeRun = Join-Path $env:LOCALAPPDATA 'Programs\TouchCraftBuildSmoke'
        New-Item -ItemType Directory -Force -Path $smokeRun | Out-Null
        Copy-Item (Join-Path $Lab 'TouchCraft.Smoke\bin\Release\net10.0-windows\*') $smokeRun -Recurse -Force
        & (Join-Path $smokeRun 'TouchCraft.Smoke.exe')
        if ($LASTEXITCODE -ne 0) { throw 'TouchCraft.Smoke failed' }

        Step 'System gesture takeover integration test (real HKCU + SPI + Explorer COM; restored afterwards)'
        & $Dotnet build (Join-Path $Lab 'TouchCraft.TakeoverTest\TouchCraft.TakeoverTest.csproj') -c Release -v quiet
        if ($LASTEXITCODE -ne 0) { throw 'TakeoverTest build failed' }
        $takeoverRun = Join-Path $env:LOCALAPPDATA 'Programs\TouchCraftBuildTakeoverTest'
        New-Item -ItemType Directory -Force -Path $takeoverRun | Out-Null
        Copy-Item (Join-Path $Lab 'TouchCraft.TakeoverTest\bin\Release\net10.0-windows\*') $takeoverRun -Recurse -Force
        & (Join-Path $takeoverRun 'TouchCraft.TakeoverTest.exe')
        if ($LASTEXITCODE -ne 0) { throw 'TouchCraft.TakeoverTest failed' }
    }
}

Step 'Publish framework-dependent build to dist\TouchCraft'
$dist = Join-Path $Lab 'dist\TouchCraft'
# A running copy locks TouchCraft.dll; stop it before replacing the build output.
Get-Process TouchCraft -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "stopping running TouchCraft pid=$($_.Id)"; Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
Start-Sleep -Milliseconds 500
& $Dotnet publish (Join-Path $Lab 'TouchCraft\TouchCraft.csproj') -c Release -o $dist --no-self-contained -v minimal
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }

New-Item -ItemType Directory -Force -Path (Join-Path $dist 'docs') | Out-Null
foreach ($f in 'README.md', 'THIRD_PARTY_NOTICES.md', 'LICENSE', 'config.example.json') {
    $src = Join-Path $Lab $f
    if (Test-Path $src) { Copy-Item $src (Join-Path $dist $f) -Force }
}
$shot = Join-Path $Lab 'docs\ui-settings.png'
if (Test-Path $shot) { Copy-Item $shot (Join-Path $dist 'docs\ui-settings.png') -Force }

Write-Host ""
if (-not $SkipInstall) {
    Step 'Install to %LOCALAPPDATA%\Programs\TouchCraft + shortcuts'
    & (Join-Path $Lab 'install.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'install.ps1 failed' }
}

Write-Host ""
Write-Host "Done -> $dist\TouchCraft.exe (source build) / $env:LOCALAPPDATA\Programs\TouchCraft\TouchCraft.exe (installed)" -ForegroundColor Green
exit 0
