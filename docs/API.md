# Контракты API (Ф0–Ф7)

Все DTO, перечисления и константы путей находятся в `src/Duet.Shared/Contracts/`.
Базовый префикс `/api/v1`, ошибки — `ProblemDetails` (`ApiProblem` с полем `code`),
пагинация cursor-based (`PagedResult<T>`), все метки времени UTC
(входные `DateTimeOffset` должны иметь смещение `TimeSpan.Zero`).

| Модуль | Эндпоинты |
|---|---|
| Auth | `POST /auth/setup`, `/auth/login`, `/auth/refresh`, `/auth/logout`, `GET /auth/me`, `POST /auth/change-password` (атомарный rewrap), `/auth/fcm-token` |
| Pairing | `POST/GET /invites`, `DELETE /invites/{id}`, `GET /pairing/preview`, `POST /pairing/accept` |
| Tasks | `GET/POST /tasks`, `GET/PATCH /tasks/{id}`, `POST /tasks/{id}/complete`, `/reopen`, `PATCH /tasks/{id}/reminders`, `DELETE /tasks/{id}` |
| Events | `GET/POST /events`, `GET/PATCH/DELETE /events/{id}` |
| Chat | `GET/POST /messages`, `GET /messages/search`, `GET/PATCH/DELETE /messages/{id}`, `PUT /messages/{id}/reactions`, `POST /messages/{id}/pin`, `POST /chat/read` |
| Media | `POST /media/uploads`, `GET /media/uploads/{id}`, `PUT /media/uploads/{id}/parts/{part:int}`, `POST /media/uploads/{id}/complete`, `GET /media/quota`, `GET /media/{id}`, `GET /media/{id}/content` (Range → 206), `GET /media/{id}/thumbnail`, `DELETE /media/{id}` |
| Cycle | `GET/POST /cycle/profile`, `GET/POST /cycle/entries`, `DELETE /cycle/entries/{id}`, `GET/PUT /cycle/share` |
| Lists (Ф7) | `GET/POST /lists`, `PATCH/DELETE /lists/{id}`, `GET/POST /lists/{id}/items`, `PATCH/DELETE /lists/{id}/items/{itemId}` |
| Anniversaries (Ф7) | `GET /anniversaries/countdown` (из событий с `FREQ=YEARLY`) |
| Hugs (Ф7) | `POST /hugs`, `GET /hugs/stats` |
| Streaks (Ф7) | `GET /streaks` (`hugs`, `messages`, `joint_tasks`: current/best) |
| Digest (Ф7) | `GET /digest/current`, `GET /digest/history` (только счётчики) |
| Capsules (Ф7) | `GET/POST /capsules`, `GET /capsules/{id}`, `POST /capsules/{id}/purge-hot` (`{confirm:true}`) |
| Budget | `GET/POST /expenses`, `GET /expenses/summary?year=&month=`, `DELETE /expenses/{id}` (суммы в ₽, `numeric(14,2)`) |
| Sync | `GET /sync?since={cursor}&limit=` → `SyncEnvelope` |
| Admin (`role=owner`) | `GET /admin/dashboard`, `/admin/users`, `/admin/sessions`, `DELETE /admin/sessions/{id}`, `GET /admin/quotas`, `PUT /admin/quotas/{coupleId}`, `GET /admin/storage`, `GET /admin/backups/schedule`, `PUT /admin/backups/schedule`, `POST /admin/backups/now`, `GET /admin/logs`, `POST /admin/broadcast-push`, `POST /admin/users/{id}/reset-password` |

## SignalR `/hubs/duet`

Авторизация через `?access_token=`, группа `couple:{coupleId}`.
События: `MessageReceived`, `MessageEdited`, `MessageDeleted`, `ReactionChanged`, `Typing`,
`PresenceChanged`, `ReadReceipt`, `TaskChanged`, `EventChanged`, `CycleShareUpdated`, `QuotaWarning`,
`ListChanged`, `AnniversaryChanged`, `HugReceived`, `StreakChanged`, `DigestReady`, `CapsuleChanged`,
`ExpenseChanged` (последние несут `CoupleFeatureChangedEvent` — только тикл, данные клиент тянет через API).

## Коды ошибок (`ApiProblem.code`)

`validation_failed`, `unauthorized`, `forbidden`, `not_found`, `conflict_version`,
`quota_blocked`, `smart_check_required`, `rate_limited`, `locked`, `invalid_invite`, `internal`.

## Инварианты приватности

- Admin API возвращает **только метаданные**: ни `messages.body`, ни `enc_payload`, ни превью файлов.
- Аудит и `change_log` не содержат содержимого сообщений и данных цикла.
- FCM — **data-only tickle** без контента, включая `admin/broadcast-push`.
- Шаринг цикла: дефолт `none`, уровни `none / hints / dates`, управление только у владелицы
  и только для спаренной пары (ровно 2 участника).
- В клиенте отображается дисклеймер: прогнозы цикла не являются контрацепцией.
