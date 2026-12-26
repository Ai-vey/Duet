# Восстановление Duet (проверенная инструкция)

Источник: `pg_dump -Fc` (custom compressed format) + копия `media/` + файл `.sha256`.
Основной приёмник: `Storage:BackupPath`, вторая копия: `Storage:BackupSecondCopyPath`.

## 1. Проверка целостности бэкапа

```powershell
$dump = 'C:\Duet\Backups\duet-YYYYMMDD-HHMMSS.dump'
$expected = (Get-Content "$dump.sha256" -Raw).Trim()
$actual = (Get-FileHash $dump -Algorithm SHA256).Hash
if ($actual -ne $expected) { throw 'Хэш бэкапа не совпадает — не восстанавливать.' }
& 'C:\Program Files\PostgreSQL\18\bin\pg_restore.exe' -l $dump | Select-Object -First 20
```

## 2. Восстановление в чистую БД (не трогая рабочую)

```powershell
$env:PGPASSWORD = '<пароль postgres>'
$pg = 'C:\Program Files\PostgreSQL\18\bin'
& "$pg\createdb.exe" -h 127.0.0.1 -p 5432 -U postgres duet_restore_check
& "$pg\pg_restore.exe" -h 127.0.0.1 -p 5432 -U postgres -d duet_restore_check --no-owner --no-privileges $dump
& "$pg\psql.exe" -h 127.0.0.1 -p 5432 -U postgres -d duet_restore_check `
    -c "SELECT count(*) FROM information_schema.tables WHERE table_schema='public';"
# Ожидается: количество таблиц = 29 (или больше после новых миграций)
```

## 3. Возврат медиа

Скопируйте содержимое `media/` из резервной копии в `Storage:OriginalsPath`
(и `Storage:ThumbsPath` для превью, либо дайте серверу перегенерировать превью).
NTFS-сжатие на медиа-папках не включать.

## 4. Переключение рабочей БД

1. Остановить сервер Duet (`Stop-Service Duet.Server` или остановить процесс).
2. Переименовать текущую БД в `duet_before_restore` (не удалять):
   ```sql
   ALTER DATABASE duet RENAME TO duet_before_restore;
   ```
3. Переименовать восстановленную: `ALTER DATABASE duet_restore_check RENAME TO duet;`
4. Проверить строку подключения в user-secrets/env (`DUET_DB_CONNECTION`), запустить сервер.
5. Прогнать `infra/smoke-test.ps1` и проверить дашборд WPF-админки.

## 5. Проверка процедуры

Процедура проверена реальным `pg_restore` в отдельную БД `duet_restore_check` с совпадением
SHA-256; после проверки тестовая БД удаляется.
