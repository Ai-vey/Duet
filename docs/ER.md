# ER-схема PostgreSQL (Ф0, 23 таблицы)

Все `id` — `uuid`, все временные метки — `timestamptz` в UTC, имена таблиц и колонок — `snake_case`
(`UseSnakeCaseNamingConvention`). Источник истины — `src/Duet.Server/Data/DuetDbContext.cs` и миграция
`src/Duet.Server/Data/Migrations/*_InitialCreate.cs`.

## Состав

| Группа | Таблицы |
|---|---|
| Идентификация и пара | `users`, `couples`, `couple_members`, `invites`, `devices`, `refresh_tokens` |
| Планер | `tasks`, `task_assignees`, `reminders`, `events` |
| Чат и медиа | `messages`, `chat_reads`, `reactions`, `pinned_messages`, `attachments`, `upload_sessions` |
| Цикл (E2E) | `cycle_profiles`, `cycle_entries`, `cycle_shared` |
| Служебные | `audit_log`, `settings`, `change_log` |

## Ключевые инварианты БД

1. **Ровно 2 участника в паре:** `couple_members.user_id UNIQUE` + триггер `trg_couple_members_max2`
   (отклоняет 3-го и вставку в `Active`); `trg_couples_active_two_members` требует ровно 2 записи для `Active`.
2. **Joint-completion:** `trg_tasks_all_assignees_completed` запрещает `status='Done'`, пока не все
   `task_assignees.completed_at` заполнены; `trg_task_assignees_done_guard` не даёт добавить невыполненного
   исполнителя в закрытую задачу. Доменная логика — `Domain/JointCompletionRules.cs`.
3. **Одноразовый инвайт:** `invites.code_hash UNIQUE` (SHA-256), TTL 24 ч проверяется в `Domain/PairingRules.cs`.
4. **LWW:** `version bigint` на синхронизируемых сущностях; порядок `(version, occurred_at_utc, origin_id)`
   в `Domain/LwwRules.cs`; курсор дельта-синхронизации — `change_log.id`.
5. **Идемпотентность:** уникальные `(couple_id, client_guid)` у `tasks`, `events`, `messages`, `cycle_entries`.
6. **Приватность цикла:** в `cycle_entries` нет ни одной plaintext-колонки с датами или содержимым —
   только `enc_payload bytea`; `cycle_shared.level` по умолчанию `None`, payload шифруется ECDH-ключом пары;
   `audit_log` не содержит `body` и `enc_payload`.
7. **Поиск по чату:** GIN `to_tsvector('simple', coalesce(body, ''))` на `messages`.
8. **Индексы на FK и `created_at`** созданы явно для всех таблиц.

## Жизненный цикл

`autovacuum` включён с дефолтными настройками; `VACUUM FULL` / `pg_repack` по расписанию **запрещены**.
Ночные Quartz-задачи (Ф5/Ф6): purge истёкших `refresh_tokens`/`invites`; hard-delete soft-deleted старше
30 дней + каскад файлов; `audit_log` retention 90 дней; очистка сирот медиа.
Порог пересмотра: `messages > 5M` → партиционирование по месяцам (`docs/SCALING.md`).
