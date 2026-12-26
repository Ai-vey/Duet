# Publishes the local Duet HTTPS server through Tailscale Funnel (public trusted TLS).
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File infra\expose-funnel.ps1
# Requires Tailscale installed, logged in, and Funnel enabled for the node.
param([int]$LocalPort = 7266)

$ErrorActionPreference = 'Stop'
$ts = Get-Command 'tailscale.exe' -ErrorAction SilentlyContinue
if (-not $ts) { $ts = Get-Command 'tailscale' -ErrorAction SilentlyContinue }
if (-not $ts) { throw 'Tailscale not found. Install it or run infra\install-dependencies.ps1' }

$status = (& $ts.Source status --json | Out-String | ConvertFrom-Json)
if ($status.BackendState -ne 'Running') { throw 'Tailscale is not running. Start Tailscale and log in first.' }
$dns = $status.Self.DNSName.TrimEnd('.')

& $ts.Source funnel --bg --https=443 --yes "https+insecure://localhost:$LocalPort"
if ($LASTEXITCODE -ne 0) { throw 'tailscale funnel failed. Enable Funnel in the Tailscale admin console for this node.' }

Write-Host ''
Write-Host 'Duet public URL:'
Write-Host "  https://$dns"
Write-Host 'Enter this URL in Duet -> "Адрес сервера" on both phones.'
Write-Host 'To disable public access:'
Write-Host '  tailscale funnel --https=443 off'
