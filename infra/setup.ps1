# One-command Duet server setup on a Windows PC.
# Creates a dedicated local PostgreSQL cluster, generates secrets outside the repo,
# applies migrations, publishes the server and installs it as a Windows service.
# Usage (from the Duet repo root):
#   powershell -NoProfile -ExecutionPolicy Bypass -File infra\setup.ps1
# All messages are ASCII-only so the script works under Windows PowerShell 5.1 without a BOM.
param(
    [string]$DuetRoot = "$env:LOCALAPPDATA\Duet",
    [int]$PgPort = 5432,
    [int]$HttpsPort = 7266,
    [string]$PgBin = '',
    [string]$PgData = '',
    [string]$PgSuperuserPassword = '',
    [switch]$RequireSmartCheck,
    [switch]$NoService,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$env:PATH = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' + [Environment]::GetEnvironmentVariable('Path', 'User') + ';' + $env:PATH

function New-RandomSecret([int]$Length) {
    $alphabet = 'abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789'
    $bytes = New-Object byte[] $Length
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $chars = for ($i = 0; $i -lt $Length; $i++) { $alphabet[$bytes[$i] % $alphabet.Length] }
    return -join $chars
}

function Test-Command([string]$Name) {
    return [bool](Get-Command $Name -ErrorAction SilentlyContinue)
}

function Invoke-Checked([string]$Exe, [string[]]$Arguments, [switch]$Quiet) {
    if (-not $Quiet) { Write-Host "  $Exe $($Arguments -join ' ')" }
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Exe failed with exit code $LASTEXITCODE" }
}

function Test-IsAdmin {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

Write-Host '== Duet PC setup =='
if (-not (Test-Command 'dotnet')) { throw '.NET 10 SDK not found. Run infra\install-dependencies.ps1 first.' }
if (-not (Test-Command 'dotnet-ef')) { throw 'dotnet-ef not found. Run: dotnet tool install --global dotnet-ef' }

if (-not $PgBin) {
    foreach ($candidate in @('C:\Program Files\PostgreSQL\18\bin', 'C:\Program Files\PostgreSQL\17\bin')) {
        if (Test-Path (Join-Path $candidate 'initdb.exe')) { $PgBin = $candidate; break }
    }
}
if (-not $PgBin) {
    $initdb = Get-Command 'initdb.exe' -ErrorAction SilentlyContinue
    if ($initdb) { $PgBin = Split-Path $initdb.Source }
}
if (-not $PgBin -or -not (Test-Path (Join-Path $PgBin 'initdb.exe'))) {
    throw 'PostgreSQL 17/18 binaries not found. Install PostgreSQL or pass -PgBin "C:\Program Files\PostgreSQL\18\bin".'
}
if (-not $PgData) { $PgData = Join-Path $DuetRoot 'pgdata' }

$initdb = Join-Path $PgBin 'initdb.exe'
$pgCtl = Join-Path $PgBin 'pg_ctl.exe'
$psql = Join-Path $PgBin 'psql.exe'
$pgDump = Join-Path $PgBin 'pg_dump.exe'

New-Item -ItemType Directory -Force -Path $DuetRoot | Out-Null
$superPwFile = Join-Path $DuetRoot 'pg-super.txt'

if (-not (Test-Path (Join-Path $PgData 'PG_VERSION'))) {
    Write-Host "== Creating local PostgreSQL cluster at $PgData =="
    $superPass = if ($PgSuperuserPassword) { $PgSuperuserPassword } else { New-RandomSecret 32 }
    [IO.File]::WriteAllText($superPwFile, $superPass, (New-Object System.Text.UTF8Encoding($false)))
    Invoke-Checked $initdb @('-D', $PgData, '-U', 'postgres', "--pwfile=$superPwFile", '--auth-host=scram-sha-256', '--auth-local=trust', '--encoding=UTF8')
    $conf = Join-Path $PgData 'postgresql.conf'
    Add-Content -LiteralPath $conf -Value "`ntimezone = 'UTC'`nlog_timezone = 'UTC'`nlisten_addresses = '127.0.0.1'`nport = $PgPort`n"
} else {
    Write-Host "== Using existing PostgreSQL cluster at $PgData =="
    if (-not $PgSuperuserPassword -and (Test-Path $superPwFile)) {
        $superPass = [IO.File]::ReadAllText($superPwFile).Trim()
    } elseif ($PgSuperuserPassword) {
        $superPass = $PgSuperuserPassword
    } else {
        throw 'Existing cluster: pass -PgSuperuserPassword for the postgres role (or keep pg-super.txt from a previous setup run).'
    }
}

$pgLog = Join-Path $DuetRoot 'pg.log'
$status = (& $pgCtl -D $PgData status 2>&1) -join ''
if ($LASTEXITCODE -ne 0) {
    Write-Host '== Starting PostgreSQL =='
    Invoke-Checked $pgCtl @('-D', $PgData, '-o', "-p $PgPort -h 127.0.0.1", '-l', $pgLog, 'start')
}

$env:PGPASSWORD = $superPass
try {
    $dbPass = New-RandomSecret 32
    $sqlRole = "DO `$`$ BEGIN IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'duet') THEN CREATE ROLE duet LOGIN PASSWORD '$dbPass'; ELSE ALTER ROLE duet PASSWORD '$dbPass'; END IF; END `$`$;"
    Invoke-Checked $psql @('-v', 'ON_ERROR_STOP=1', '-h', '127.0.0.1', '-p', "$PgPort", '-U', 'postgres', '-d', 'postgres', '-c', $sqlRole) -Quiet
    $dbExists = (& $psql -tAc "SELECT 1 FROM pg_database WHERE datname = 'duet'" -h 127.0.0.1 -p $PgPort -U postgres -d postgres) -join ''
    if ($dbExists -ne '1') {
        Invoke-Checked (Join-Path $PgBin 'createdb.exe') @('-h', '127.0.0.1', '-p', "$PgPort", '-U', 'postgres', '-O', 'duet', 'duet')
    }
} finally {
    Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
}

$conn = "Host=127.0.0.1;Port=$PgPort;Database=duet;Username=duet;Password=$dbPass"
$jwtKey = New-RandomSecret 48
$serverDir = Join-Path $DuetRoot 'Server'
$localConfig = [ordered]@{
    Kestrel = [ordered]@{
        Endpoints = [ordered]@{
            Https = [ordered]@{ Url = "https://0.0.0.0:$HttpsPort" }
        }
    }
    Storage = [ordered]@{
        OriginalsPath = Join-Path $DuetRoot 'Storage\Originals'
        ThumbsPath = Join-Path $DuetRoot 'Storage\Thumbs'
        TempPath = Join-Path $DuetRoot 'Storage\Temp'
        PreviewCacheMb = 1024
        SmartStatusJsonPath = Join-Path $DuetRoot 'smart-check.json'
        RequireSmartCheck = [bool]$RequireSmartCheck
        BackupPath = Join-Path $DuetRoot 'Backups'
        PgDumpPath = $pgDump
    }
    Serilog = [ordered]@{ LogPath = Join-Path $DuetRoot 'Logs\duet-.log' }
    Duet = [ordered]@{ EnableSwagger = $false }
}

Write-Host '== Writing user-secrets (outside the repository) =='
Push-Location $repoRoot
try {
    Invoke-Checked 'dotnet' @('user-secrets', 'init', '--project', 'src/Duet.Server')
    & dotnet user-secrets set 'ConnectionStrings:Duet' $conn --project src/Duet.Server | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'dotnet user-secrets set ConnectionStrings:Duet failed' }
    & dotnet user-secrets set 'Duet:JwtSigningKey' $jwtKey --project src/Duet.Server | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'dotnet user-secrets set Duet:JwtSigningKey failed' }

    $json = $localConfig | ConvertTo-Json -Depth 8
    $devConfig = Join-Path $repoRoot 'src\Duet.Server\appsettings.Local.json'
    if ((Test-Path $devConfig) -and -not $Force) {
        Write-Host "  [skip] $devConfig already exists (use -Force to overwrite)"
    } else {
        [IO.File]::WriteAllText($devConfig, $json, (New-Object System.Text.UTF8Encoding($false)))
        Write-Host "  wrote $devConfig"
    }

    Write-Host '== Trusting HTTPS development certificate =='
    & dotnet dev-certs https --trust
    if ($LASTEXITCODE -ne 0) { Write-Host '  [warn] dev certificate not trusted; for phones use a Tailscale certificate' }

    Write-Host '== Building, migrating and publishing =='
    Invoke-Checked 'dotnet' @('build', 'src/Duet.Server/Duet.Server.csproj', '-c', 'Release', '-v', 'q')
    Invoke-Checked 'dotnet' @('ef', 'database', 'update', '--project', 'src/Duet.Server', '--startup-project', 'src/Duet.Server', '--no-build')
    Invoke-Checked 'dotnet' @('publish', 'src/Duet.Server/Duet.Server.csproj', '-c', 'Release', '-o', $serverDir, '-v', 'q')
} finally {
    Pop-Location
}

[IO.File]::WriteAllText((Join-Path $serverDir 'appsettings.Local.json'), $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "  wrote $(Join-Path $serverDir 'appsettings.Local.json')"

# The Windows service runs under LocalSystem and cannot read the current user's
# dotnet user-secrets. Store generated secrets next to the published exe with a
# restricted ACL (outside the repository) so both manual and service runs work.
$secretsPath = Join-Path $serverDir 'appsettings.Secrets.json'
$secretsJson = [ordered]@{
    ConnectionStrings = [ordered]@{ Duet = $conn }
    Duet              = [ordered]@{ JwtSigningKey = $jwtKey }
} | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText($secretsPath, $secretsJson, (New-Object System.Text.UTF8Encoding($false)))
try {
    $acl = Get-Acl -LiteralPath $secretsPath
    $acl.SetAccessRuleProtection($true, $false)
    foreach ($oldRule in @($acl.Access)) { $acl.RemoveAccessRule($oldRule) | Out-Null }
    foreach ($identity in @("$env:USERDOMAIN\$env:USERNAME", 'NT AUTHORITY\SYSTEM', 'BUILTIN\Administrators')) {
        $acl.AddAccessRule((New-Object System.Security.AccessControl.FileSystemAccessRule($identity, 'FullControl', 'Allow')))
    }
    Set-Acl -LiteralPath $secretsPath -AclObject $acl
} catch {
    Write-Host "  [warn] could not restrict ACL on $secretsPath : $($_.Exception.Message)"
}
Write-Host "  wrote $secretsPath (restricted ACL)"

$serviceStarted = $false
if (Test-IsAdmin) {
    $ruleName = "Duet HTTPS ($HttpsPort)"
    if (-not (Get-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue)) {
        New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -LocalPort $HttpsPort -Protocol TCP -Action Allow | Out-Null
        Write-Host "  firewall rule created: $ruleName"
    }
    if (-not $NoService) {
        $existing = Get-Service -Name 'Duet.Server' -ErrorAction SilentlyContinue
        if ($existing) {
            Write-Host '  [skip] service Duet.Server already exists'
        } else {
            $exe = Join-Path $serverDir 'Duet.Server.exe'
            $binPath = "`"$exe`""
            & sc.exe create Duet.Server binPath= $binPath start= auto displayname= 'Duet Server' | Out-Null
            if ($LASTEXITCODE -ne 0) { throw 'sc.exe create Duet.Server failed' }
            & sc.exe description Duet.Server 'Duet - private pair planner, ASP.NET Core Windows Service' | Out-Null
            Write-Host '  service Duet.Server created'
        }
        Start-Service 'Duet.Server'
        $serviceStarted = $true
    }
} else {
    Write-Host '  [skip] firewall/service require Administrator.'
}

if (-not $serviceStarted) {
    $exe = Join-Path $serverDir 'Duet.Server.exe'
    Write-Host "  starting published server: $exe"
    Start-Process -FilePath $exe -WorkingDirectory $serverDir -WindowStyle Hidden `
        -RedirectStandardOutput (Join-Path $DuetRoot 'server-stdout.log') `
        -RedirectStandardError (Join-Path $DuetRoot 'server-stderr.log') | Out-Null
}

Write-Host '== Health check =='
$healthy = $false
for ($i = 0; $i -lt 20; $i++) {
    $code = (& curl.exe -k -s -o NUL -w '%{http_code}' "https://127.0.0.1:$HttpsPort/health") -join ''
    if ($code -eq '200') { $healthy = $true; break }
    Start-Sleep -Seconds 1
}
if (-not $healthy) { throw "Server did not answer https://127.0.0.1:$HttpsPort/health. Check $serverDir\Logs and pg.log" }

$lanIps = (Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
    Where-Object { $_.IPAddress -like '192.168.*' -or $_.IPAddress -like '10.*' } |
    Select-Object -ExpandProperty IPAddress) -join ', '

Write-Host ''
Write-Host '== Duet is ready =='
Write-Host "  PC URL       : https://localhost:$HttpsPort"
Write-Host "  LAN URL      : https://$lanIps`:$HttpsPort"
Write-Host "  Server dir   : $serverDir"
Write-Host "  Data dir     : $DuetRoot"
Write-Host '  Secrets      : .NET user-secrets + pg-super.txt (outside the repo)'
Write-Host ''
Write-Host '  First phone: open Duet -> "Настройка" -> create owner account.'
Write-Host '  Second phone: owner -> "Ещё" -> "Создать инвайт" -> phone B -> "По коду".'
Write-Host '  Build APK:'
Write-Host '    dotnet build src\Duet.App\Duet.App.csproj -c Debug -p:EmbedAssembliesIntoApk=true'
