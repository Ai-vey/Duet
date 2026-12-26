# Клиент Duet (.NET MAUI, только Android)

## Архитектура

```
Pages/        LoginPage, ChatPage, TasksPage, TaskEditPage, CalendarPage, EventEditPage,
              SettingsPage («Ещё»), CoupleFeaturesPage
ViewModels/   CommunityToolkit.Mvvm ([ObservableProperty], [RelayCommand])
Services/     SessionStore, ApiClient, DuetApi, LocalCache, OutboxService, SyncService,
              RealtimeService, ThemeManager
Converters/   XAML-конвертеры (статус, сроки, исполнитель, приоритет, темы, выравнивание чата)
Resources/    Colors.xaml + Styles.xaml (AppThemeBinding: светлая/тёмная/системная)
```

- **Сессия**: access/refresh в `SecureStorage`, `Me`/курсор/настройки в `Preferences`,
  `DeviceId` генерируется один раз на устройство.
- **HTTP**: `ApiClient` подставляет `Bearer`, при `401` один раз обновляет пару токенов
  (`/api/v1/auth/refresh`, привязка к `DeviceId`) и повторяет запрос. `ApiProblem` разбирается
  в `ApiException(Status, Code, Detail)`. В DEBUG разрешён self-signed dev-сертификат Kestrel.
- **SQLite-кеш** (`FileSystem.AppDataDirectory/duet-cache.db3`): таблицы `tasks`, `events`
  с JSON DTO и флагом `deleted`, а также `outbox`. Чтение работает офлайн.
- **Оффлайн-outbox** (`OutboxService` + `Duet.Shared/Sync/OutboxQueue`): при сетевой ошибке
  запись (POST/PUT/PATCH/DELETE) сохраняется в SQLite, дедупликация по `client_guid`,
  повтор только при 0/408/429/5xx и лимите 20 попыток; перед `PullAsync` очередь сбрасывается
  на сервер. В «Ещё» показывается число ожидающих изменений.
- **Дельта-синхронизация**: `GET /api/v1/sync?since=<cursor>&limit=200` по монотонному
  `change_log.id`; при устаревшем курсоре (`validation_failed`) курсор сбрасывается.
- **SignalR**: `/hubs/duet`, `AccessTokenProvider` → `?access_token=`; события `TaskChanged`/
  `EventChanged` обновляют кеш и запускают подтягивание дельты; `ChatChanged`,
  `CycleOrQuotaChanged`, `CoupleFeaturesChanged` обновляют соответствующие экраны;
  `WithAutomaticReconnect`.
- **Темы**: `system | light | dark`, переключение в «Ещё» без перезапуска.
- **Нижняя навигация по договору**: **Чат / Задачи / Календарь / Ещё**.
  - *Чат*: текст, фото (чанковая загрузка), двойной тап — реакция ♥, закрепление, поиск,
    read receipts, пастельные «пузыри» своего и партнёрского сообщения.
  - *Задачи / Календарь*: LWW, joint-прогресс, события без статуса выполнения.
  - *Ещё*: полоска хранилища пары (80% предупреждение / 95% блок), приватный блок цикла с
    замком 🔒 и дисклеймером «прогнозы цикла не являются контрацепцией», тема, адрес сервера,
    инвайт, синхронизация, вход в «Наша пара».
  - *Наша пара*: общие списки, годовщины-countdown, стрики, hug-кнопка, недельный дайджест,
    «капсула года» (E2E-шифрование на клиенте через `Duet.Shared.Crypto.CapsuleCrypto`,
    пароль не отправляется на сервер; экспорт и опциональная очистка горячего хранилища).
- **Вход**: три режима — вход, первичная настройка owner, присоединение по инвайт-коду.
  Адрес сервера редактируется на экране входа; по умолчанию `https://10.0.2.2:7266`
  (эмулятор → хост), для реального телефона — `https://<LAN-IP>:7266` или MagicDNS Tailscale.
- **Визуальный стиль**: пастельная палитра для пар (пыльная роза `#C95D7D`, лаванда `#8A7CC8`,
  персик `#EBAF8B`), светлый фон `#FDF8F8`, тёмный `#1B1720`, карточки с мягкими скруглениями,
  переплетённые кольца и ♡ в оболочке, счётчики открытых задач и секции.

## Ограничения клиента

E2E-экран ввода записей цикла (профиль/записи/прогнозы/шаринг), FCM-обработчик и
сложные жесты (drag&drop календаря, swipe, Lottie-пустышки) пока не выведены в UI;
серверные контракты и крипто-правила готовы в `Duet.Shared` и проверены тестами.
Все даты и время отправляются на сервер в UTC.

## Сборка и установка

```powershell
dotnet build Duet.slnx
dotnet test Duet.slnx
dotnet build src/Duet.App/Duet.App.csproj -c Debug -f net10.0-android -p:EmbedAssembliesIntoApk=true
```

`-p:EmbedAssembliesIntoApk=true` обязателен для ручной установки APK: Debug Fast Deployment
без него падает с `No assemblies found` (см. `docs/TWO_PHONE_TEST.md`).
Развёртывание на устройстве требует Android SDK; сервер должен быть запущен по HTTPS
с самоподписанным dev-сертификатом (в DEBUG клиент принимает его).
