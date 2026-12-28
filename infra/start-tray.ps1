# Build and launch the Duet tray indicator detached from the current console.
# Usage (from the Duet repo root):
#   powershell -NoProfile -ExecutionPolicy Bypass -File infra\start-tray.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File infra\start-tray.ps1 -Status
#   powershell -NoProfile -ExecutionPolicy Bypass -File infra\start-tray.ps1 -Url "https://127.0.0.1:7266"
param(
    [switch]$Status,
    [string]$Url = ''
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $repoRoot 'src\Duet.Tray\Duet.Tray.csproj'
$exe = Join-Path $repoRoot 'src\Duet.Tray\bin\Release\net10.0-windows\Duet.Tray.exe'

Push-Location $repoRoot
try {
    & dotnet build $project -c Release -v q --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Duet.Tray build failed' }
} finally {
    Pop-Location
}

$existing = Get-Process -Name 'Duet.Tray' -ErrorAction SilentlyContinue
if ($existing) {
    Write-Host 'Duet.Tray is already running.'
    exit 0
}

$argsList = @()
if ($Status) { $argsList += '--status' }
if ($Url) { $argsList += "--url=$Url" }

if ($argsList.Count -gt 0) {
    $p = Start-Process -FilePath $exe -ArgumentList $argsList -WorkingDirectory (Split-Path $exe) -PassThru
} else {
    $p = Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -PassThru
}
Write-Host "Duet.Tray started (PID $($p.Id))."
