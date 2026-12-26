# Ф0 ПРИОРИТЕТ: спасение незаменимых свадебных фото с E: (ST500LT012).
# Запуск ТОЛЬКО с явным подтверждением владельца. Никаких удалений или записей на E: не производит.

param(
    [Parameter(Mandatory = $true)][switch]$ConfirmOwner,
    [string]$Source = 'E:\',
    [string]$Target = 'C:\Rescue'
)

$ErrorActionPreference = 'Stop'
if (-not $ConfirmOwner) {
    throw 'Требуется явное подтверждение владельца: -ConfirmOwner'
}

$free = (Get-PSDrive -Name ($Target.Substring(0, 1))).Free
Write-Host "Свободно на целевом томе: $([math]::Round($free / 1GB, 2)) ГБ"
$answer = Read-Host 'Продолжить копирование? (YES/NO)'
if ($answer -ne 'YES') { throw 'Операция отменена владельцем.' }

New-Item -ItemType Directory -Force -Path $Target | Out-Null
$log = Join-Path $Target 'robocopy.log'

# Точная команда из Ф0-чеклиста; E: открывается только на чтение.
$robocopyArgs = @($Source, $Target, '/E', '/R:1', '/W:1', "/LOG:$log")
& robocopy @robocopyArgs
$code = $LASTEXITCODE
Write-Host "robocopy exit code: $code (0..7 = успех, >=8 = ошибка)"

# Верификация: количество файлов и сумма байтов
$srcFiles = Get-ChildItem -Path $Source -Recurse -File -Force -ErrorAction SilentlyContinue
$dstFiles = Get-ChildItem -Path $Target -Recurse -File -Force -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'robocopy.log' }
$srcBytes = ($srcFiles | Measure-Object Length -Sum).Sum
$dstBytes = ($dstFiles | Measure-Object Length -Sum).Sum
Write-Host "Файлов: источник=$($srcFiles.Count), копия=$($dstFiles.Count)"
Write-Host "Байт:   источник=$srcBytes, копия=$dstBytes"

# Нечитаемые файлы из лога robocopy -> владельцу
$unreadable = Select-String -Path $log -Pattern 'ERROR\s+\d+|ПОВТОР|ERROR' | ForEach-Object { $_.Line }
$report = Join-Path $Target 'verification-report.txt'
@(
    "CheckedAtUtc: $([DateTimeOffset]::UtcNow.ToString('O'))",
    "RobocopyExitCode: $code",
    "SourceFiles: $($srcFiles.Count), TargetFiles: $($dstFiles.Count)",
    "SourceBytes: $srcBytes, TargetBytes: $dstBytes",
    '',
    'Нечитаемые файлы (передать владельцу):',
    ($unreadable -join [Environment]::NewLine)
) | Out-File -FilePath $report -Encoding utf8

# SHA-256 сверка по всем прочитанным файлам (отчёт в тот же каталог, НЕ на E:)
$hashReport = Join-Path $Target 'sha256-verification.csv'
$rows = foreach ($f in $srcFiles) {
    $relative = $f.FullName.Substring($Source.Length)
    $copy = Join-Path $Target $relative
    if (Test-Path -LiteralPath $copy) {
        $h1 = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256 -ErrorAction SilentlyContinue).Hash
        $h2 = (Get-FileHash -LiteralPath $copy -Algorithm SHA256 -ErrorAction SilentlyContinue).Hash
        [pscustomobject]@{ RelativePath = $relative; Match = ($h1 -eq $h2); SourceSha256 = $h1; CopySha256 = $h2 }
    }
    else {
        [pscustomobject]@{ RelativePath = $relative; Match = $false; SourceSha256 = ''; CopySha256 = 'MISSING' }
    }
}
$rows | Export-Csv -Path $hashReport -NoTypeInformation -Encoding UTF8

$mismatches = @($rows | Where-Object { -not $_.Match }).Count
Write-Host "Расхождений SHA-256: $mismatches"
Write-Host "Отчёты: $report ; $hashReport"
Write-Host 'ДАЛЕЕ (вручную): минимум 2 копии на живых носителях + шифрованный облачный архив 7z AES-256 (-mhe=on).'
if ($code -ge 8 -or $mismatches -gt 0) { exit 1 }
