# Ф0: SMART-проверка ДО первой записи на целевой физический диск.
# Логирует 05/C5/C6/09 (и BB/C1 при наличии); при Reallocated/Pending/Uncorrectable > 0
# требует предупредить владельца и подтвердить бэкап-таргет перед любыми записями.

param(
    [Parameter(Mandatory = $true)][char]$DriveLetter,
    [string]$LogPath = (Join-Path $env:USERPROFILE 'duet-smart-check.txt')
)

$ErrorActionPreference = 'Stop'
$drive = "$($DriveLetter.ToString().ToUpper()):"

$partition = Get-Partition -DriveLetter $DriveLetter -ErrorAction Stop
$disk = $partition | Get-Disk -ErrorAction Stop
$diskNumber = $disk.Number
$smartctlDevice = "/dev/sd$([char]([int][char]'a' + $diskNumber))"

Write-Host "Том $drive -> физический диск #$diskNumber ($($disk.FriendlyName)), SMART: $smartctlDevice"

$smartOutput = & smartctl -a $smartctlDevice 2>&1
if ($LASTEXITCODE -ne 0) {
    $smartOutput | Out-File -FilePath $LogPath -Encoding utf8
    throw "smartctl завершился с кодом $LASTEXITCODE. Лог: $LogPath. Проверку до первой записи считай НЕ пройденной."
}

$smartOutput | Out-File -FilePath $LogPath -Encoding utf8

$wanted = @('05', 'C5', 'C6', '09', 'BB', 'C1')
$values = @{}
foreach ($line in $smartOutput) {
    foreach ($id in $wanted) {
        if ($line -match "^\s*$id\s+\S+\s+\d+\s+\d+\s+\d+\s+\d+\s+\d+\s+(\d+)") {
            $values[$id] = [long]$Matches[1]
        }
    }
}

$summary = [ordered]@{
    Drive       = $drive
    DiskNumber  = $diskNumber
    Model       = $disk.FriendlyName
    Serial      = $disk.SerialNumber
    CheckedAtUtc = [DateTimeOffset]::UtcNow.ToString('O')
    Attributes  = $values
    LogPath     = $LogPath
}
$summary | ConvertTo-Json -Depth 4 | Out-File -FilePath ($LogPath + '.json') -Encoding utf8
$summary | ConvertTo-Json -Depth 4

$reallocated = if ($values.ContainsKey('05')) { $values['05'] } else { 0 }
$pending = if ($values.ContainsKey('C5')) { $values['C5'] } else { 0 }
$uncorrectable = if ($values.ContainsKey('C6')) { $values['C6'] } else { 0 }

if ($reallocated -gt 0 -or $pending -gt 0 -or $uncorrectable -gt 0) {
    Write-Warning 'SMART: обнаружены переназначенные/ожидающие/неисправимые секторы.'
    Write-Warning 'ПРЕДУПРЕДИ ВЛАДЕЛЬЦА И ПОТРЕБУЙ ПОДТВЕРЖДЕНИЯ БЭКАП-ТАРГЕТА ДО ЗАПИСИ.'
    exit 2
}

Write-Host 'SMART-предпроверка пройдена: 05/C5/C6 = 0.'
