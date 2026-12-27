# Смок-тест всех подключённых API против работающего сервера.
# Запуск: powershell -NoProfile -ExecutionPolicy Bypass -File infra\smoke-test.ps1
$ErrorActionPreference = 'Stop'
$base = if ($env:DUET_SMOKE_URL) { $env:DUET_SMOKE_URL } else { 'https://127.0.0.1:7266' }
$tmp = Join-Path $env:TEMP 'duet-smoke'
New-Item -ItemType Directory -Force -Path $tmp | Out-Null
$script:failures = 0
$script:token = ''

function Api {
    param(
        [Parameter(Mandatory)][string]$Method,
        [Parameter(Mandatory)][string]$Path,
        [int[]]$Expected = @(200),
        [string]$Label = '',
        [object]$Body,
        [byte[]]$RawBody
    )
    $args = @('-k', '-s', '-X', $Method, "$base$Path", '-o', "$tmp\resp.txt", '-w', '%{http_code}')
    if ($script:token) { $args += @('-H', "Authorization: Bearer $script:token") }
    $contentType = $null
    if ($null -ne $RawBody) {
        [IO.File]::WriteAllBytes("$tmp\body.bin", $RawBody)
        $args += @('--data-binary', "@$tmp\body.bin")
        $contentType = 'application/octet-stream'
    } elseif ($null -ne $Body) {
        $json = $Body | ConvertTo-Json -Depth 12 -Compress
        [IO.File]::WriteAllText("$tmp\body.json", $json, (New-Object System.Text.UTF8Encoding($false)))
        $args += @('--data-binary', "@$tmp\body.json")
        $contentType = 'application/json'
    }
    if ($contentType) { $args += @('-H', "Content-Type: $contentType") }
    $code = (& curl.exe @args) -join ''
    $text = [IO.File]::ReadAllText("$tmp\resp.txt")
    $ok = $Expected -contains [int]$code
    if (-not $ok) { $script:failures++ }
    $short = if ($text.Length -gt 160) { $text.Substring(0, 160) + '...' } else { $text }
    Write-Host ("{0} {1,-6} {2,-52} -> {3} ({4}) {5}" -f $(if ($ok) { 'OK  ' } else { 'FAIL' }), $Method, $Path, $code, $Label, $short)
    return $text
}

$loginUser = $env:DUET_SMOKE_LOGIN
$loginPass = $env:DUET_SMOKE_PASSWORD
if (-not $loginUser -or -not $loginPass) {
    throw 'Задайте DUET_SMOKE_LOGIN и DUET_SMOKE_PASSWORD (учётные данные не хранятся в репозитории).'
}
$login = Api 'POST' '/api/v1/auth/login' 200 'login' -Body @{
    login = $loginUser; password = $loginPass
    deviceId = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa'
}
$script:token = ($login | ConvertFrom-Json).accessToken
if (-not $script:token) { throw 'Нет accessToken — смок-тест прерван.' }

Api 'GET' '/api/v1/auth/me' 200 'me' | Out-Null
Api 'GET' '/api/v1/sync?limit=20' 200 'sync' | Out-Null

$msg = Api 'POST' '/api/v1/messages' 201 'message-create' -Body @{
    clientGuid = [guid]::NewGuid().ToString(); kind = 'Text'; body = 'Смок-тест чата'
    attachmentId = $null; replyToId = $null
} | ConvertFrom-Json
if ($msg.id) {
    Api 'GET' '/api/v1/messages?limit=20' 200 'message-list' | Out-Null
    Api 'GET' '/api/v1/messages/search?q=%D1%81%D0%BC%D0%BE%D0%BA' 200 'message-search' | Out-Null
    Api 'PATCH' "/api/v1/messages/$($msg.id)" 200 'message-edit' -Body @{ body = 'Смок-тест, отредактировано'; baseVersion = $msg.version } | Out-Null
    Api 'PUT' "/api/v1/messages/$($msg.id)/reactions" 200 'message-reaction' -Body @{ emoji = '💗' } | Out-Null
    Api 'POST' "/api/v1/messages/$($msg.id)/pin" 204 'message-pin' -Body @{ messageId = $msg.id; isPinned = $true } | Out-Null
    Api 'POST' '/api/v1/chat/read' 200 'chat-read' -Body @{ lastReadMessageId = $msg.id } | Out-Null
}

$evt = Api 'POST' '/api/v1/events' 201 'event-create' -Body @{
    clientGuid = [guid]::NewGuid().ToString(); title = 'Свидание (смок)'
    description = ''; startAt = '2026-12-28T15:00:00Z'; endAt = '2026-12-28T17:00:00Z'
    isAllDay = $false; location = 'Дом'; rrule = 'FREQ=WEEKLY;BYDAY=SU'; recurrenceExdates = $null
} | ConvertFrom-Json
if ($evt.id) { Api 'GET' '/api/v1/events?limit=20' 200 'event-list' | Out-Null }

$enc = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes('smoke-encrypted'))
$salt = [Convert]::ToBase64String([byte[]](1..16))
$wrap = [Convert]::ToBase64String([byte[]](1..32))
$profile = Api 'GET' '/api/v1/cycle/profile' @(200,404) 'cycle-profile-get' | ConvertFrom-Json
$profileVersion = if ($profile.version) { [int]$profile.version } else { 0 }
Api 'POST' '/api/v1/cycle/profile' 200 'cycle-profile-upsert' -Body @{
    encPayload = $enc; salt = $salt; wrappedDek = $wrap
    recoverySalt = $null; recoveryWrappedDek = $null; keyVersion = 1; baseVersion = $profileVersion
} | Out-Null
Api 'GET' '/api/v1/cycle/profile' 200 'cycle-profile-get' | Out-Null
$entry = Api 'POST' '/api/v1/cycle/entries' 200 'cycle-entry-create' -Body @{
    clientGuid = [guid]::NewGuid().ToString(); encPayload = $enc; baseVersion = $null
} | ConvertFrom-Json
if ($entry.id) {
    Api 'GET' '/api/v1/cycle/entries?limit=20' 200 'cycle-entry-list' | Out-Null
    Api 'DELETE' "/api/v1/cycle/entries/$($entry.id)" 200 'cycle-entry-delete' | Out-Null
}
$share = Api 'GET' '/api/v1/cycle/share' 200 'cycle-share-get' | ConvertFrom-Json
# Шаринг цикла доступен только после формирования пары (2 участника);
# с актуальной версией ожидаем 200, в одиночку — 400.
Api 'PUT' '/api/v1/cycle/share' @(200, 400) 'cycle-share-set-none' -Body @{ level = 'None'; encPayload = $null; baseVersion = [long]$share.version } | Out-Null

Api 'GET' '/api/v1/media/quota' 200 'media-quota' | Out-Null
$bytes = [Text.Encoding]::UTF8.GetBytes('duet-smoke-image-bytes')
$hasher = [Security.Cryptography.SHA256]::Create()
$sha = [Convert]::ToBase64String($hasher.ComputeHash($bytes))
$hasher.Dispose()
$up = Api 'POST' '/api/v1/media/uploads' 201 'upload-init' -Body @{
    kind = 'Image'; mime = 'image/jpeg'; sizeBytes = $bytes.Length
    fileName = 'smoke.jpg'; expectedSha256 = $sha
} | ConvertFrom-Json
if ($up.uploadId) {
    Api 'GET' "/api/v1/media/uploads/$($up.uploadId)" 200 'upload-status' | Out-Null
    Api 'PUT' "/api/v1/media/uploads/$($up.uploadId)/parts/0" 200 'upload-part' -RawBody $bytes | Out-Null
    $att = Api 'POST' "/api/v1/media/uploads/$($up.uploadId)/complete" 200 'upload-complete' | ConvertFrom-Json
    if ($att.id) {
        Api 'GET' "/api/v1/media/$($att.id)" 200 'attachment-meta' | Out-Null
        Api 'GET' "/api/v1/media/$($att.id)/content" 200 'attachment-content' | Out-Null
    }
}

# Ф7: общие списки, годовщины, стрики, объятия, дайджест, капсула года
$list = Api 'POST' '/api/v1/lists' 201 'list-create' -Body @{ title = 'Список покупок'; emoji = '🛒'; color = '#A5B4FC' } | ConvertFrom-Json
if ($list.id) {
    Api 'GET' '/api/v1/lists' 200 'list-get' | Out-Null
    $li = Api 'POST' "/api/v1/lists/$($list.id)/items" 201 'list-item-create' -Body @{
        clientGuid = [guid]::NewGuid().ToString(); text = 'Молоко'; position = 0
    } | ConvertFrom-Json
    if ($li.id) {
        Api 'GET' "/api/v1/lists/$($list.id)/items" 200 'list-item-list' | Out-Null
        Api 'PATCH' "/api/v1/lists/$($list.id)/items/$($li.id)" 200 'list-item-toggle' -Body @{
            text = $null; checked = $true; position = $null; baseVersion = $li.version
        } | Out-Null
        Api 'DELETE' "/api/v1/lists/$($list.id)/items/$($li.id)" 200 'list-item-delete' | Out-Null
    }
    Api 'PATCH' "/api/v1/lists/$($list.id)" 200 'list-update' -Body @{
        title = 'Покупки'; emoji = '🛒'; color = '#A5B4FC'; baseVersion = $list.version
    } | Out-Null
    Api 'DELETE' "/api/v1/lists/$($list.id)" 200 'list-delete' | Out-Null
}

$anniv = Api 'POST' '/api/v1/events' 201 'anniversary-event-create' -Body @{
    clientGuid = [guid]::NewGuid().ToString(); title = 'Годовщина свадьбы'
    startAt = '2020-07-15T00:00:00Z'; isAllDay = $true; rrule = 'FREQ=YEARLY'
} | ConvertFrom-Json
Api 'GET' '/api/v1/anniversaries/countdown' 200 'anniversary-countdown' | Out-Null
if ($anniv.id) { Api 'DELETE' "/api/v1/events/$($anniv.id)" 204 'anniversary-event-delete' | Out-Null }

$smokeHug = Api 'POST' '/api/v1/hugs' 201 'hug-send' -Body @{
    clientGuid = [guid]::NewGuid().ToString(); note = 'Обнимаю'
} | ConvertFrom-Json
Api 'GET' '/api/v1/hugs/stats' 200 'hug-stats' | Out-Null
Api 'GET' '/api/v1/streaks' 200 'streaks' | Out-Null
Api 'GET' '/api/v1/digest/current' 200 'digest-current' | Out-Null
Api 'GET' '/api/v1/digest/history' 200 'digest-history' | Out-Null

$capsuleBlob = [byte[]](1..48)
$sha = [BitConverter]::ToString(([Security.Cryptography.SHA256]::Create()).ComputeHash($capsuleBlob)).Replace('-', '').ToLowerInvariant()
$archiveB64 = [Convert]::ToBase64String($capsuleBlob)
$capsule = Api 'POST' '/api/v1/capsules' 201 'capsule-create' -Body @{
    year = 2026; encryptedArchive = $archiveB64; sha256 = $sha
} | ConvertFrom-Json
if ($capsule.id) {
    Api 'GET' "/api/v1/capsules/$($capsule.id)" 200 'capsule-get' | Out-Null
    Api 'POST' "/api/v1/capsules/$($capsule.id)/purge-hot" 400 'capsule-purge-unconfirmed' -Body @{ confirm = $false } | Out-Null
    Api 'POST' "/api/v1/capsules/$($capsule.id)/purge-hot" 200 'capsule-purge-hot' -Body @{ confirm = $true } | Out-Null
}

Api 'GET' '/api/v1/admin/dashboard' 200 'admin-dashboard' | Out-Null
Api 'GET' '/api/v1/admin/users' 200 'admin-users' | Out-Null
Api 'GET' '/api/v1/admin/sessions' 200 'admin-sessions' | Out-Null
Api 'GET' '/api/v1/admin/quotas' 200 'admin-quotas' | Out-Null
Api 'GET' '/api/v1/admin/storage' 200 'admin-storage' | Out-Null
Api 'GET' '/api/v1/admin/logs?limit=20' 200 'admin-logs' | Out-Null
Api 'GET' '/api/v1/admin/backups/schedule' 200 'admin-backup-schedule' | Out-Null
Api 'PUT' '/api/v1/admin/backups/schedule' 204 'admin-set-schedule' -Body @{ enabled = $true; hourUtc = 3 } | Out-Null
Api 'POST' '/api/v1/admin/broadcast-push' 204 'admin-broadcast' -Body @{ reason = 'smoke' } | Out-Null
Api 'POST' '/api/v1/admin/backups/now' 200 'admin-backup-now' | Out-Null
Api 'POST' '/api/v1/admin/users/00000000-0000-0000-0000-000000000009/reset-password' 404 'admin-reset-404' | Out-Null

Write-Host ''
if ($script:failures -eq 0) { Write-Host 'SMOKE TEST: ВСЕ ЗАПРОСЫ ПРОШЛИ' } else { Write-Host "SMOKE TEST: ОШИБОК = $script:failures" }
exit $script:failures
