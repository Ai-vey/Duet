# Проверка первой ревизии на двух телефонах

## Утренний старт (готовое окружение)

Подставьте свои значения вместо `<...>`; секреты и адреса не хранятся в репозитории.

- Сервер: `https://<адрес-ПК>:7266` (LAN/Tailscale), `https://localhost:7266` (ПК).
- Owner создаётся при первом запуске через режим «Настройка»; инвайт-код на 24 ч
  создаётся на телефоне A («Ещё» → «Создать инвайт») или через `POST /api/v1/invites`.
- APK: `src\Duet.App\bin\Debug\net10.0-android\com.duet.app-Signed.apk`
  (сборка с `-p:EmbedAssembliesIntoApk=true`).
- WPF-админка: `src\Duet.Admin\bin\Debug\net10.0-windows\Duet.Admin.exe`
  (вход owner, 7 разделов, светлая/тёмная тема).
- Smoke-тест сервера: задайте `DUET_SMOKE_LOGIN` / `DUET_SMOKE_PASSWORD` и запустите
  `powershell -NoProfile -ExecutionPolicy Bypass -File infra\smoke-test.ps1`.

Готовы **Фазы 0–7** (29 таблиц PostgreSQL, все модули подключены в `Program.cs`,
`infra/smoke-test.ps1` — 58 проверок, 67 xUnit-тестов). Клиент покрывает:
авторизация и пара по инвайту, нижняя навигация **Чат / Задачи / Календарь / Бюджет / Ещё**,
чат с превью и полноэкранным просмотром фото/реакциями/поиском, задачи и календарь,
журнал трат в рублях, полоска хранилища, замок и дисклеймер цикла, оффлайн-outbox,
экран «Наша пара» (общие списки, годовщины, стрики, объятия, дайджест, «капсула года»).
E2E-экран записей цикла и реальный FCM в UI ещё не выведены —
серверные контракты и крипто проверены тестами. Ниже — чек-лист для телефонов.

## 0. Безопасность до начала

Проверку проводите на тестовых данных, без реальных фото и реального пароля.
Для продакшна используйте отдельный CMR HDD (не SMR) и `RequireSmartCheck: true`,
см. `docs/DEPLOY.md` и `docs/STORAGE.md`.

## 1. Что понадобится

- Windows-хост с .NET 10 SDK, PostgreSQL 18, Android workload и Android SDK (platform-tools).
- Два Android-телефона (Android 8+, API 26+) с включённой **отладкой по USB** и разрешением
  «Установка из неизвестных источников» для APK.
- Обе телефона и ПК в **одной Wi-Fi сети** (без гостевой изоляции; при VPN отключить VPN на телефонах).

Проверка инструментов:

```powershell
dotnet --version                                   # 10.x
dotnet workload list                               # android должен быть установлен
& "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe" devices
```

Если `android` отсутствует: `dotnet workload install android`.

## 2. База данных и секреты

Создайте роль и БД (через pgAdmin или `psql`; пароль придумайте свой, не используйте `E:`):

```sql
CREATE ROLE duet LOGIN PASSWORD '<сильный_пароль_БД>';
CREATE DATABASE duet_dev OWNER duet;
```

Задайте секреты сервера **без записи в репозиторий**:

```powershell
Set-Location "<путь-к-клону>\Duet"
dotnet user-secrets init --project src/Duet.Server
dotnet user-secrets set "ConnectionStrings:Duet" "Host=localhost;Port=5432;Database=duet_dev;Username=duet;Password=<сильный_пароль_БД>" --project src/Duet.Server
$key = -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 48 | ForEach-Object {[char]$_})
dotnet user-secrets set "Duet:JwtSigningKey" $key --project src/Duet.Server
```

Локальный конфиг (скопировать `infra/config.template.json` → `src/Duet.Server/appsettings.Local.json`)
с путями на SSD и отключённым SMART-гейтом только для тестовой ревизии:

```json
{
  "Kestrel": { "Endpoints": { "Https": { "Url": "https://0.0.0.0:7266" } } },
  "Storage": {
    "OriginalsPath": "C:\\DuetDev\\Storage\\Originals",
    "ThumbsPath": "C:\\DuetDev\\Storage\\Thumbs",
    "TempPath": "C:\\DuetDev\\Storage\\Temp",
    "RequireSmartCheck": false
  },
  "Serilog": { "LogPath": "C:\\DuetDev\\Logs\\duet-.log" }
}
```

> В проде `RequireSmartCheck` обязан быть `true`, а `infra/smart-check.ps1` — пройден до
> первой записи на целевой диск (см. `docs/STORAGE.md`).

Примените 28 таблиц, триггеры и GIN FTS:

```powershell
dotnet ef database update --project src/Duet.Server --startup-project src/Duet.Server
dotnet build Duet.slnx
dotnet test Duet.slnx          # 51 тест, 0 ошибок
```

## 3. Запуск сервера в локальной сети

Сертификат разработки и правило брандмауэра (правило требует права администратора):

```powershell
dotnet dev-certs https
New-NetFirewallRule -DisplayName "Duet Dev HTTPS" -Direction Inbound -LocalPort 7266 -Protocol TCP -Action Allow
```

Запуск с привязкой ко всем интерфейсам (важно: `https://localhost:7266` с телефона не доступен):

```powershell
Set-Location "<путь-к-клону>\Duet"
$env:ASPNETCORE_URLS = "https://0.0.0.0:7266"
dotnet run --project src/Duet.Server --no-launch-profile
```

Узнайте IP хоста в Wi-Fi:

```powershell
(Get-NetIPAddress -AddressFamily IPv4 | Where-Object { $_.IPAddress -like '192.168.*' -or $_.IPAddress -like '10.*' } | Select-Object -ExpandProperty IPAddress) -join ', '
```

Пусть это будет `<IP-ПК>`. Адрес сервера для телефонов: **`https://<IP-ПК>:7266`**.
Проверка с ПК: `Invoke-WebRequest https://localhost:7266/health` → `200 OK`.
Swagger: `https://localhost:7266/swagger`.

## 4. Сборка и установка APK на оба телефона

```powershell
Set-Location "<путь-к-клону>\Duet"
# EmbedAssembliesIntoApk=true обязателен для ручной установки APK без IDE/Fast Deployment
dotnet build src/Duet.App/Duet.App.csproj -c Debug -f net10.0-android -p:EmbedAssembliesIntoApk=true
$apk = (Get-ChildItem "src\Duet.App\bin\Debug\net10.0-android\*Signed.apk" | Select-Object -First 1).FullName
$adb = "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"
& $adb devices                       # два устройства в статусе device
& $adb -s <SERIAL_ТЕЛЕФОНА_A> install -r $apk
& $adb -s <SERIAL_ТЕЛЕФОНА_B> install -r $apk
```

На каждом телефоне при первом запуске разрешите установку из этого источника.
В DEBUG-сборке самоподписанный dev-сертификат Kestrel принимается и HTTP-клиентом, и SignalR;
для Release-APK нужен доверенный сертификат (например, Tailscale PFX из `infra/config.template.json`).

В поле **«Адрес сервера»** на экране входа обоих телефонов укажите `https://<IP-ПК>:7266`.

## 5. Сценарий проверки (по шагам)

| # | Действие | Ожидаемый результат |
|---|---|---|
| 1 | Телефон A → режим **«Настройка»**, логин `<owner>`, имя, пароль ≥ 8 символов | Вход выполнен, открылись вкладки «Чат / Задачи / Календарь / Бюджет / Ещё», роль «Владелец», «Ожидание партнёра» |
| 2 | A → «Ещё» → «Создать инвайт» | Диалог с 12-символьным кодом (без `0/O/1/I/L`), TTL 24 ч, одноразовый |
| 3 | Телефон B → режим **«По коду»**, код, логин `<partner>`, имя, пароль ≥ 8 | Вход выполнен, роль «Партнёр»; у обоих после обновления «Пара активна»; в БД `couple_members` = 2 строки |
| 4 | A создаёт задачу с исполнителем **«Себе»** | Через 1–2 с задача появляется на B без нажатия «Обновить» (SignalR + дельта `change_log`) |
| 5 | B пытается отметить задачу A («Себе») | Сервер отклоняет (`forbidden`): чужую персональную задачу закрыть нельзя |
| 6 | A создаёт **совместную** задачу (`Joint`) | Оба видят задачу; после отметки «Готово» только на A статус остаётся открытым; после отметки на B → `Done`; повторное снятие отметки у одного открывает задачу снова |
| 7 | A создаёт задачу с подзадачей и напоминанием | Подзадача и напоминание сохраняются и приходят на B |
| 8 | A создаёт событие с `FREQ=DAILY;COUNT=3` | В «Календаре» у обоих событие повторяется 3 дня подряд; у событий нет чекбокса выполнения |
| 9 | На B включить авиарежим → открыть «Задачи» | Список читается из SQLite-кеша, без ошибки; выключить авиарежим → «Ещё» → «Синхронизировать» → подтягиваются пропущенные изменения |
| 10 | «Ещё» → тема светлая/тёмная/системная | Тема меняется сразу и сохраняется после перезапуска приложения |
| 11 | B → «Выйти» → снова «Вход» с `<partner>`/паролем | Старые refresh-токены отозваны, вход работает, данные на месте |
| 12 | Проверка БД: `SELECT entity_type, action, metadata FROM audit_log ORDER BY id DESC LIMIT 20;` | Только метаданные (ID, enum, длины), **нет** текста сообщений и нет данных цикла |
| 13 | «Чат» → отправить текст и фото, двойной тап ♥, поиск | Сообщения и реакции прилетают на второй телефон, поиск находит текст |
| 14 | «Ещё» → полоска хранилища, блок цикла 🔒 | Видны процент занятого места, замок и дисклеймер «прогнозы не являются контрацепцией» |
| 15 | «Ещё» → «Наша пара» → создать список, добавить и отметить пункт | Список и отметка появляются у партнёра (SignalR `ListChanged`) |
| 16 | «Наша пара» → нажать «Обнять партнёра ♡» | У партнёра тикл, счётчики объятий и стрик обновляются |
| 17 | «Наша пара» → создать «Капсулу года» с паролем | Архив зашифрован на устройстве; сервер хранит только ciphertext + SHA-256; «Открыть» с паролем отдаёт JSON |
| 18 | Создать событие с `FREQ=YEARLY` → «Наша пара» → «Годовщины» | Отображается «через N дн.» и число полных лет |

Дополнительно для проверки авто-refresh JWT: временно выставьте
`dotnet user-secrets set "Duet:AccessTokenMinutes" "1" --project src/Duet.Server`,
перезапустите сервер, оставьте приложение открытым на 2 минуты и создайте задачу —
запрос должен незаметно обновить пару токенов и выполниться без ошибки `401`.

## 6. Частые проблемы

| Симптом | Причина и решение |
|---|---|
| «Сервер недоступен» | Сервер слушает только `localhost` → запускать с `ASPNETCORE_URLS=https://0.0.0.0:7266`; проверить брандмауэр и что оба телефона в одной Wi-Fi |
| Вход работает, но изменения не прилетают сами | Нет SignalR: проверьте `RealtimeService` (в DEBUG bypass сертификата) и что адрес сервера указан без завершающего `/`; кнопка «Синхронизировать» всё равно подтянет дельту |
| `setup_already_completed` | Owner уже создан в `duet_dev`; используйте «Вход» или создайте новую чистую БД |
| `smart_check_required` | Включён `RequireSmartCheck` без отчёта SMART; для тестового контура выставьте `false`, для прода — пройдите `infra/smart-check.ps1` |
| `locked_out` | 5 неверных паролей → блокировка 15 мин (`Duet:LockoutMinutes`) |
| `conflict_version` | Устаревшая версия сущности (LWW); нажать «Синхронизировать» и повторить |
| `dotnet ef` не найден | `dotnet tool install --global dotnet-ef --version 10.*` |

## 7. Готовое состояние (Ф0–Ф7)

Серверные модули и клиент проверены: `infra/smoke-test.ps1` (58 проверок, 0 ошибок),
51 xUnit-тест, сборка 0 ошибок / 0 предупреждений. Работают чат и FTS-поиск,
зашифрованный цикл и opt-in шаринг, чанковая загрузка с квотой 80%/95%, Quartz-cleanup,
`pg_dump` + SHA-256, недельный дайджест, WPF-админка (`role=owner`), all six парных фич.
Следующий шаг после телефонного теста — E2E-экран записей цикла и подключение реального FCM.
