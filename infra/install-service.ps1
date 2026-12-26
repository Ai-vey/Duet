# Ф0: установка Duet.Server как Windows-службы (UseWindowsService).
# Сертификат Let's Encrypt получается через `tailscale cert <magicdns>`; пароль tf-пакета — только в user-secrets/env.

param(
    [Parameter(Mandatory = $true)][string]$ExePath,
    [string]$ServiceName = 'Duet.Server'
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $ExePath)) { throw "Не найден исполняемый файл: $ExePath" }

$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($existing) {
    throw "Служба $ServiceName уже существует. Используй sc.exe stop / config / delete вручную."
}

$binPath = "`"$ExePath`""
& sc.exe create $ServiceName binPath= $binPath start= auto displayname= 'Duet Server'
if ($LASTEXITCODE -ne 0) { throw "sc.exe create завершился с кодом $LASTEXITCODE" }

& sc.exe description $ServiceName 'Duet — парный планер, ASP.NET Core Windows Service'
Write-Host "Служба $ServiceName создана. Запуск: Start-Service $ServiceName"
Write-Host 'Сертификат: tailscale cert <magicdns>; HTTPS-конфиг и секреты задаются через user-secrets/env.'
