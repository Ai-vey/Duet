# Installs prerequisites and optional tooling for Duet on Windows 10/11.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File infra\install-dependencies.ps1
# All messages are ASCII-only so the script works under Windows PowerShell 5.1 without a BOM.
param(
    [switch]$SkipWinget,
    [switch]$SkipAndroid,
    [switch]$SkipTailscale,
    [switch]$SkipSmartctl
)

$ErrorActionPreference = 'Stop'

function Test-Command([string]$Name) {
    return [bool](Get-Command $Name -ErrorAction SilentlyContinue)
}

function Install-Winget([string]$Id) {
    if (-not (Test-Command 'winget')) {
        Write-Host "  [skip] winget not available; install manually: $Id"
        return $false
    }
    Write-Host "  winget install --id $Id"
    & winget install --id $Id --accept-source-agreements --accept-package-agreements --disable-interactivity --silent
    if ($LASTEXITCODE -ne 0) {
        Write-Host "  [warn] winget returned $LASTEXITCODE for $Id (already installed, no package, or admin required)"
        return $false
    }
    return $true
}

Write-Host '== Duet dependencies =='
$env:PATH = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User') + ';' + $env:PATH

if (-not $SkipWinget) {
    if (-not (Test-Command 'dotnet')) { [void](Install-Winget 'Microsoft.DotNet.SDK.10') }
    if (-not (Test-Command 'psql')) {
        if (-not (Install-Winget 'PostgreSQL.PostgreSQL.18')) { [void](Install-Winget 'PostgreSQL.PostgreSQL.17') }
    }
    if (-not (Test-Command 'git')) { [void](Install-Winget 'Git.Git') }
    if (-not $SkipTailscale -and -not (Test-Command 'tailscale')) { [void](Install-Winget 'Tailscale.Tailscale') }
    if (-not $SkipSmartctl -and -not (Test-Command 'smartctl')) { [void](Install-Winget 'smartmontools.smartmontools') }
}

if (-not (Test-Command 'dotnet')) { throw '.NET 10 SDK is required. Install https://dotnet.microsoft.com/download/dotnet/10.0' }
$dotnetVersion = (& dotnet --version) -join ''
Write-Host "  dotnet $dotnetVersion"
if ([version]$dotnetVersion -lt [version]'10.0.0') { throw ".NET 10 SDK required, found $dotnetVersion" }

if (-not (Test-Command 'dotnet-ef')) {
    Write-Host '  dotnet tool install --global dotnet-ef'
    & dotnet tool install --global dotnet-ef
    if ($LASTEXITCODE -ne 0) { Write-Host '  [warn] dotnet-ef install failed; run: dotnet tool install --global dotnet-ef' }
} else {
    Write-Host '  dotnet-ef: present'
}

if (-not $SkipAndroid) {
    Write-Host '  dotnet workload install android'
    & dotnet workload install android
    if ($LASTEXITCODE -ne 0) { Write-Host '  [warn] android workload install failed' }

    Write-Host '  Installing Android SDK dependencies via MAUI target'
    $manifest = Join-Path (Get-Location) 'src\Duet.App\Duet.App.csproj'
    if (Test-Path $manifest) {
        & dotnet build $manifest -t:InstallAndroidDependencies -f net10.0-android -p:AcceptAndroidSDKLicenses=true
        if ($LASTEXITCODE -ne 0) { Write-Host '  [warn] automatic Android SDK install failed; install Android SDK Platform 35 + Build Tools via Android Studio' }
    } else {
        Write-Host '  [warn] run this script from the Duet repository root to install Android SDK dependencies'
    }
    $adb = Join-Path $env:LOCALAPPDATA 'Android\Sdk\platform-tools\adb.exe'
    if (Test-Path $adb) { Write-Host "  adb: $adb" } else { Write-Host '  [warn] adb not found in default Android SDK path' }
}

Write-Host '  dotnet dev-certs https --trust'
& dotnet dev-certs https --trust
if ($LASTEXITCODE -ne 0) { Write-Host '  [warn] could not trust dev certificate; for phones use Tailscale HTTPS certificate' }

Write-Host ''
Write-Host '== Status =='
foreach ($tool in @('dotnet', 'psql', 'pg_ctl', 'pg_dump', 'dotnet-ef', 'tailscale', 'smartctl', 'winget')) {
    $cmd = Get-Command $tool -ErrorAction SilentlyContinue
    Write-Host ("  {0,-12} {1}" -f $tool, $(if ($cmd) { $cmd.Source } else { 'not found' }))
}
Write-Host ''
Write-Host 'Next: powershell -NoProfile -ExecutionPolicy Bypass -File infra\setup.ps1'
