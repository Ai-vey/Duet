# Развёртывание Duet (Ф6–Ф7)

## 0. ГATE по диску

- **Реальные данные — только на новом CMR HDD (не SMR)** с фиксированной буквой и SMART без дефектов.
- Для быстрого старта на домашнем ПК достаточно `infra\setup.ps1`, который создаёт отдельный
  локальный кластер PostgreSQL в `%LOCALAPPDATA%\Duet\pgdata` (UTC, только `127.0.0.1`).

## 1. PostgreSQL

```powershell
# Пример отдельного кластера на целевом диске
& 'C:\Program Files\PostgreSQL\18\bin\initdb.exe' -D D:\Duet\pgdata -U postgres --auth-host=scram-sha-256 --encoding=UTF8
# postgresql.conf: timezone = 'UTC', log_timezone = 'UTC'
& 'C:\Program Files\PostgreSQL\18\bin\pg_ctl.exe' -D D:\Duet\pgdata -o "-p 5432 -h 127.0.0.1" -l D:\Duet\pgdata\server.log start
dotnet ef database update --project src/Duet.Server --startup-project src/Duet.Server
```

Секреты — **только user-secrets / env**, не в репо:
`ConnectionStrings:Duet` (или `DUET_DB_CONNECTION`), `Duet:JwtSigningKey` (или `DUET_JWT_SIGNING_KEY`, ≥32 байт).

## 2. Сеть и HTTPS (без проброса портов)

1. Tailscale на ПК и обоих телефонах, MagicDNS-имя сервера `<host>.tailnet.ts.net`.
2. Сертификат: `tailscale cert <magicdns>` → PFX, импорт в `LocalMachine\My`,
   выдать `NT AUTHORITY\NETWORK SERVICE` доступ к приватному ключу
   (`certutil -store My` → `icacls`), указать thumbprint в `Kestrel:Certificates:Default:Thumbprint`
   через user-secrets/env. Автообновление: задача Планировщика раз в 30 дней
   `tailscale cert <magicdns>` + обновление PFX.
3. `powercfg /change disk-timeout-ac 0` (запрет spin-down).
4. Windows-служба:
   ```powershell
   dotnet publish src/Duet.Server -c Release -o C:\Duet\Server
   .\infra\install-service.ps1 -ExePath C:\Duet\Server\Duet.Server.exe
   Start-Service Duet.Server
   ```
5. Проверка: `https://<magicdns>:7266/health` → `200 Healthy`,
   `powershell -NoProfile -ExecutionPolicy Bypass -File infra\smoke-test.ps1`.

## 3. SMART-затвор

`Storage:RequireSmartCheck = true` в проде. До первой записи на диск запускать
`infra/smart-check.ps1` (smartctl); при `Reallocated/Pending/Uncorrectable > 0` или отсутствии
отчёта сервер откажет в записи с кодом `smart_check_required`. WPF-админка показывает
текущие 05/C5/C6 и парковки на дашборде.

## 4. Бэкапы и восстановление

- Quartz: ночная очистка (03:15 UTC), бэкап в настраиваемый час, недельный дайджест (пн 09:00 UTC).
- `BackupService`: `pg_dump -Fc` + `.sha256` + инкрементальная копия `media/`
  + при заданном `Storage:BackupSecondCopyPath` вторая копия с обязательной проверкой SHA-256
  (удалений на second-copy нет).
- Инструкция и проверенная процедура: `docs/RESTORE.md`.
- `autovacuum` — дефолтный; `VACUUM FULL` / `pg_repack` по расписанию запрещены.

## 5. Безопасность

- Kestrel + HTTPS/HSTS, заголовки `X-Content-Type-Options`, `X-Frame-Options`, `CSP`,
  `Referrer-Policy`, `Permissions-Policy`.
- Argon2id, JWT access 15 мин / refresh 30 дней с ротацией и привязкой к устройству,
  rate limit и lockout; SignalR авторизуется `?access_token=`.
- Admin API (`role=owner`) возвращает только метаданные; FCM — data-only tickle.
- Цикл и «капсула года» шифруются на клиенте (AES-256-GCM, KEK = Argon2id).
