# План: резервное копирование и восстановление данных HB 3.0

## Цель

Настроить штатное резервное копирование каталога `C:\ProgramData\SARAFF\HB 3.0\`:
согласованные копии баз LocalDB (службы и in-proc пользователей), `installation.json`
и конфигурации сервера, с расписанием, хранением (retention), проверкой целостности
и восстановлением.

Требования:

- копия SQL-баз снимается штатным `BACKUP DATABASE`, а не копированием «живых» MDF/LDF;
- охват: серверная БД `(localdb)\HomeBuhServer` (`Data\Service`), пользовательские
  in-proc БД `(localdb)\MSSQLLocalDB` (`Data\Users\<SID>`), `installation.json`,
  `Server\appsettings.Production.json` (без секретов по умолчанию);
- каталог назначения задаётся явно и не находится внутри `%ProgramData%\SARAFF\HB 3.0`;
- расписание — раз в сутки, retention — последние N архивов;
- архивы проверяются (SHA-256 + `RESTORE VERIFYONLY`), ошибки не ломают службу/клиент;
- восстановление — одной командой, с предварительной страховочной копией;
- серверный бэкап работает в контексте службы (`NETWORK SERVICE`), пользовательский —
  от имени пользователя Windows (LocalDB per-user, см. ADR-0037).

## Что бэкапим

| Путь / данные | Источник | Как попадает в архив |
|---|---|---|
| `Data\Service\HB_*.mdf/.ldf` | экземпляр `(localdb)\HomeBuhServer` (служба `HBSvc`) | `BACKUP DATABASE` в контексте `NETWORK SERVICE` → `databases/<db>.bak` |
| `Data\Users\<SID>\HB_*.mdf/.ldf` | экземпляр `(localdb)\MSSQLLocalDB` пользователя | `BACKUP DATABASE` от имени этого пользователя → `databases/<db>.bak` |
| `installation.json` | корень `%ProgramData%\SARAFF\HB 3.0` | `config/installation.json` |
| `Server\appsettings.Production.json` | `C:\Program Files\SARAFF\HB 3.0\Server` | `config/appsettings.Production.json` без `Jwt:Key` (по умолчанию) |
| `logs\*` | корень `%ProgramData%\SARAFF\HB 3.0` | не бэкапятся (не критичны, растут) |
| `Temp\*` | корень `%ProgramData%\SARAFF\HB 3.0` | **не бэкапятся**: там могут оставаться `init.json`/`cleanup.json` с паролем администратора |
| `%APPDATA%\SARAFF\HB 3.0\*` | профиль пользователя | вне области (тема/язык/настройки валют) |

Имена БД определяются как `HB[_]%` в `sys.databases` целевого экземпляра, плюс
сверка с `database.systemDatabase`/`tenantDatabase` из `installation.json` и
зарегистрированными табличными пространствами (`dbo.Tablespaces`, каталоги `HB_<name>`).
`master`/`model`/`msdb`/`tempdb` не бэкапятся.

## Текущее состояние (диагностика)

| Слой | Факт | Файл |
|---|---|---|
| Документация | Раздел 10.2 предлагает вручную остановить клиент/службу и скопировать каталоги; команд, расписания и проверки нет | `docs/USER-GUIDE.md:654-666` |
| HB.Setup | Есть `init`, `verify`, `init-tablespace`, `prepare`, `configure*`, `run-service-init`, `run-service-cleanup`, `firewall-*`, `service-*`; команд `backup`/`restore` нет | `src/HB.Setup/Program.cs:21-106`, `src/HB.Setup/SetupOperations.cs:159-312` |
| HB.Setup | `LocalDb` умеет `EnsureStarted`/`InstanceExists`/`StopAndDelete`; `RunOneShotService` создаёт временную службу от `NETWORK SERVICE` для `HomeBuhInit`/`HomeBuhCleanup` — этот механизм переиспользуем для серверного бэкапа/восстановления из CLI | `src/HB.Setup/SetupOperations.cs:31-149, 625-686, 930-985` |
| Данные | Пути: `Data\Service` (служба), `Data\Users\<SID>` (in-proc); ACL задаёт `prepare`; `Temp` — только админы/SYSTEM/`NETWORK SERVICE` | `src/HB.Setup/SetupOperations.cs:314-354` |
| Сервер | Конфигурация: `SystemConnectionString`, `DataDirectory`, `LogDirectory`, `Server:ListenUrls`, `Jwt`, `Cors`; фоновых служб нет, только `LocalDbWarmup` при старте | `src/HB.Server/Program.cs:21, 37-60`, `src/HB.Setup/SetupOperations.cs:521-531` |
| Клиент | `installation.json` читает `InstallationSettingsService`; к `database.dataDirectory` добавляется `<SID>` текущего пользователя; `database.instance` = `(localdb)\MSSQLLocalDB` | `src/HB.Client.Tree/InstallationSettings.cs:38-48, 89-91, 134-166` |
| Установщик | Свойства `TRANSPORT`, `SERVER_HOST`, `SERVER_PORT`, `WEB_PORT`, `ADMIN_USER`, `ADMIN_PASSWORD`, `ADDLOCAL`, `REMOVE_DATA`; custom actions `prepare`/`configure*`/`run-service-init`; свойств и действий для бэкапа нет | `installer/HomeBuh.Setup/Product.wxs:20-31, 94-182` |
| Изоляция LocalDB | Экземпляры per-user: `HomeBuhServer` живёт в профиле `NETWORK SERVICE`, `MSSQLLocalDB` — в профиле пользователя; служба и in-proc раздельны | `docs/adr/0037-installer.md`, `docs/plans/installer-plan.md` |

## Область изменений (scope)

**Входит:**

- новая библиотека `src/HB.Backup` (net10.0): SQL-бэкап/restore, архив, манифест,
  проверка, retention, настройки;
- `HB.Setup`: команды `backup`, `verify-backup`, `restore`, `configure-backup`,
  внутренние `service-backup` / `service-restore` (временная служба от `NETWORK SERVICE`);
- `HB.Server`: секция `Backup` в конфигурации, фоновая служба расписания, HTTP-эндпоинты
  ручного запуска/списка (только `root`);
- `HB.Client.Tree`: автоматический бэкап пользовательской БД при запуске (если включён и
  срок), без блокировки UI;
- инсталлятор: свойства и поле `BACKUP_DIR`, `BACKUP_TIME`, `BACKUP_KEEP`, custom action
  `configure-backup`, ACL каталога резервных копий;
- документация: новый ADR, `USER-GUIDE` (10.2/10.3, ru/en), `PROJECT-OVERVIEW`, `README`.

**Не входит:**

- инкрементальные/дифференциальные бэкапы и point-in-time restore;
- собственное шифрование и загрузка в облако (полагаемся на ACL/BitLocker и внешний диск);
- UI-меню бэкапов в клиенте и веб-интерфейсе (ручной запуск — CLI/HTTP);
- резервное копирование `%APPDATA%`, логов, Web UI, `Temp`;
- несколько каталогов назначения и ротация «дед-отец-сын»;
- бэкап на уровне VSS.

## Ключевые решения

### 1. Снятие копии — только через `BACKUP DATABASE`

- Для каждой БД: `BACKUP DATABASE [db] TO DISK = @stagingFile WITH COPY_ONLY, CHECKSUM, INIT, STATS = 25`
  (`COPY_ONLY` не влияет на цепочку восстановления; `CHECKSUM` проверяется при проверке).
- Сразу после — `RESTORE VERIFYONLY FROM DISK = @stagingFile WITH CHECKSUM`.
- Бэкап онлайн: службу/клиент останавливать не нужно, активные пользователи не мешают.
- Копирование `.mdf/.ldf` на живую запрещено — только как аварийный ручной обход из
  USER-GUIDE 10.2 с полной остановкой.
- In-proc: команда запускается от имени пользователя (его `MSSQLLocalDB` и его папка
  `Data\Users\<SID>`); администратор не может подключиться к чужому пользовательскому
  экземпляру LocalDB — это осознанное ограничение, а не баг.
- Сервер: из `HB.Server` (фоновая служба работает от `NETWORK SERVICE` и уже имеет доступ
  к `(localdb)\HomeBuhServer`). При ручном запуске из CLI `--scope service` требуется
  администратор: используется временная одноразовая служба `HomeBuhBackup` по образцу
  `HomeBuhInit`/`service-init` (`RunOneShotService`), затем она удаляется.
- Временные файлы: `%ProgramData%\SARAFF\HB 3.0\Temp\backup-<guid>\` с ACL как у `Temp`,
  удаляются в `finally` (внутри лежат `.bak`).

### 2. Формат архива

- Имя: `HB-backup-<scope>-<yyyyMMdd-HHmmss>.zip`, где `scope` = `service` или `user-<SID>`.
- Содержимое:

```
manifest.json
databases/<db>.bak
config/installation.json
config/appsettings.Production.json   (без Jwt:Key, если не включён includeSecrets)
```

- `manifest.json`: `schemaVersion` = 1, `productVersion`, `createdAtUtc`, `scope`,
  `machineName`, `sourceDataRoot`, `databases` (`name`, `backupFile`, `sizeBytes`, `sha256`),
  `files` (`relativePath`, `sha256`), `secretsIncluded`.
- Атомарность: zip пишется как `<final>.tmp`, затем переименовывается; при ошибке
  временный файл удаляется, финальный архив не остаётся недописанным.
- Защита от path traversal при распаковке: только ожидаемые относительные пути без `..`
  и абсолютных корней.
- Конкурентность: `Mutex` на scope (служба/пользователь), второй параллельный запуск
  завершается сообщением «бэкап уже выполняется»/пропуском.

### 3. Настройки, каталог назначения, retention

Секция `backup` в `installation.json`:

```json
{
  "backup": {
    "enabled": true,
    "directory": "D:\\Backups\\SARAFF\\HB 3.0",
    "dailyTime": "02:00",
    "keep": 14,
    "includeSecrets": false,
    "includeLogs": false
  }
}
```

- По умолчанию `directory` пуст → бэкап не настроен (поведение существующих установок
  не меняется). Каталог задаётся в мастере (`BACKUP_DIR`) или `configure-backup`.
- Валидация: абсолютный локальный путь или UNC; каталог не внутри
  `%ProgramData%\SARAFF\HB 3.0` (иначе ошибка настройки); проверка записи; при
  недоступности сетевой папки во время работы — ошибка в лог, служба не падает.
- `Backup` в `appsettings.Production.json` (`Backup:Directory`, `DailyTime`, `Keep`,
  `IncludeSecrets`) пишется `configure`/`configure-server` и сохраняется при upgrade
  (`--preserve-existing`).
- Retention: после успешного создания архива удаляются старые архивы только своего
  префикса (`HB-backup-service-*.zip` / `HB-backup-user-<SID>-*.zip`) сверх `keep`
  последних; последний архив не удаляется; ошибки удаления — warning в лог.
- Расписание:
  - служба: `BackupScheduler : BackgroundService` в `HB.Server` — ежедневно в `dailyTime`
    по локальному времени (инжектируемый `TimeProvider` для тестов), догоняющий запуск при
    старте службы, если с последнего успешного бэкапа прошло больше суток; логи в файловый
    логгер; ручной запуск — `POST /api/admin/backup` (роль `root`);
  - in-proc: фоновый запуск в `HB.Client.Tree` при старте (после загрузки настроек, без
    блокировки UI и без модальных ошибок), если `enabled`, каталог задан и сегодняшнего
    бэкапа ещё нет; ошибки — в `%LOCALAPPDATA%\SARAFF\HB 3.0\logs`; ручной запуск —
    `HB.Setup backup --scope user`. Если пользователь не запускает клиент, задачу
    планировщика при логоне можно добавить отдельно (необязательно, вне базового scope).

### 4. Восстановление

`HB.Setup restore --archive <zip> --scope service|user [--installation-json <path>] [--data-dir <dir>] [--no-safety-backup]`:

1. Проверить zip: схема манифеста, все файлы на месте, SHA-256 сходится, для каждого
   `.bak` — `RESTORE VERIFYONLY WITH CHECKSUM`. При ошибке — отказ без изменений.
2. Сделать страховочную копию текущего состояния (тем же `Create` в каталог бэкапов),
   если не указан `--no-safety-backup` и есть что сохранять.
3. Обеспечить offline: для `service` остановить `HBSvc` (и не поднимать до конца restore;
   восстановление выполняется временной службой `HomeBuhRestore` от `NETWORK SERVICE`);
   для `user` — убедиться, что клиент не запущен (restore из процесса клиента запрещён).
4. Для каждой БД из архива: `RESTORE FILELISTONLY` → сопоставить logical data/log файлы с
   `<DataDir>\<db>.mdf` / `<DataDir>\<db>_log.ldf`; если БД существует —
   `ALTER DATABASE [db] SET SINGLE_USER WITH ROLLBACK IMMEDIATE`; выполнить
   `RESTORE DATABASE [db] FROM DISK = @bak WITH REPLACE, RECOVERY, MOVE ...`.
   БД экземпляра, отсутствующие в архиве, не трогать (предупреждение в выводе).
5. Восстановить `installation.json` (текущий сохранить как
   `installation.json.pre-restore-<ts>`); `appsettings.Production.json` не перезаписывать,
   `Jwt:Key` остаётся текущим.
6. Проверка: `HB.Setup verify` в соответствующем контексте (user — от пользователя;
   service — внутри временной службы), запуск `HBSvc` и проверка `/api/health`.
7. Перенос на другой компьютер: установка той же версии → `restore` → при необходимости
   правка путей/портов в `installation.json` (как в USER-GUIDE 10.3).

### 5. Права и безопасность

- Каталог резервных копий создаётся/проверяется `configure-backup`: наследование
  отключено, `Administrators`/`SYSTEM` — Full, `NETWORK SERVICE` — Modify (если установлен
  сервер). Для пользовательских in-proc бэкапов право записи в каталог должно быть у
  `BUILTIN\Users` (либо пользовательские архивы пишутся в подпапку с отдельным ACL) —
  выбрать при реализации; в документации отметить, что архивы содержат финансовые данные
  и каталог должен быть на защищённом носителе (BitLocker/EFS).
- `Jwt:Key` по умолчанию вырезается из копии серверного конфига; `includeSecrets` —
  только явным флагом/настройкой.
- `Temp` не бэкапится (там `init.json` с паролем администратора).
- Пароли, ключи и строки подключения не пишутся в лог.
- `service-backup`/`service-restore` используют временные `config.json`/`status.json` в
  `Temp` с ACL администраторы/SYSTEM/`NETWORK SERVICE` и удаляют их после завершения
  (как `service-init`).

### 6. Команды и конфигурация

```
HB.Setup backup [--scope user|service|all] [--installation-json <path>]
                [--backup-dir <dir>] [--keep <n>] [--include-secrets] [--include-logs]
HB.Setup verify-backup --archive <zip>
HB.Setup restore --archive <zip> --scope user|service [--installation-json <path>]
                 [--data-dir <dir>] [--no-safety-backup]
HB.Setup configure-backup --installation-json <path> [--server-config <path>]
                          --backup-dir <dir> [--daily-time HH:mm] [--keep <n>]
                          [--enabled|--disabled] [--preserve-existing]
HB.Setup service-backup --config <json> --status <json>     (внутренняя)
HB.Setup service-restore --config <json> --status <json>    (внутренняя)
```

- `--scope all` от администратора: серверная БД — через временную службу, пользовательская —
  только текущего пользователя; чужие `Data\Users\<SID>` каждый пользователь бэкапит сам.
- Вывод: `BACKUP OK: archive=..., scope=..., databases=..., size=...`,
  `VERIFY BACKUP OK`, `RESTORE OK: ...`; ошибки — в stderr и код возврата 1.
- HTTP: `POST /api/admin/backup` (запуск, только `root`), `GET /api/admin/backups`
  (список имён/размеров/дат из каталога, только `root`); возможно расширить
  `IHbAdminService`/`RemoteAdminService` позже, в базовый scope не входит.

## Пошаговый план реализации

### Этап 1. Библиотека `HB.Backup`

1. Создать `src/HB.Backup` (net10.0, ссылка на `Microsoft.Data.SqlClient`), добавить в
   `Saraff.HB.sln`.
2. Перенести helper работы с LocalDB (`NormalizeInstance`, `EnsureStarted`,
   `InstanceExists`, строки подключения) из `HB.Setup` в общий класс библиотеки; `HB.Setup`
   переключить на него без изменения поведения.
3. Реализовать: `BackupSettings`, `BackupManifest`, `BackupPaths` (валидация каталога,
   именование, безопасные пути), `SqlDatabaseBackup` (перечисление БД, `BACKUP DATABASE`,
   `RESTORE VERIFYONLY`, `RESTORE FILELISTONLY`, `RESTORE DATABASE`), `BackupArchive`
   (zip + SHA-256 + манифест), `BackupService.Create`, `RestoreService.Restore`,
   `BackupRetention`, `Mutex`-блокировку, `TimeProvider`-совместимость.

### Этап 2. `HB.Setup`

1. Добавить команды `backup`, `verify-backup`, `restore`, `configure-backup` в
   `Program.cs`/`SetupOperations.cs`, обновить `--help`.
2. Добавить внутренние `service-backup`/`service-restore` и обёртки
   `RunServiceBackup`/`RunServiceRestore` (временные службы `HomeBuhBackup`/
   `HomeBuhRestore` через `RunOneShotService`).
3. `configure-backup`: создать каталог и ACL, записать секцию `backup` в
   `installation.json` и `Backup` в `appsettings.Production.json` (с `--preserve-existing`
   и без затирания существующих архивов).

### Этап 3. `HB.Server`

1. `BackupOptions.FromConfiguration` (по образцу `ServerOptions`/`JwtOptions`), регистрация
   только при непустом `Backup:Directory`.
2. `BackupScheduler : BackgroundService`: расчёт следующего запуска по `dailyTime`,
   догоняющий запуск при старте, логирование результата, отмена по остановке службы.
3. Эндпоинты `POST /api/admin/backup`, `GET /api/admin/backups` с политикой `root`.
4. Убедиться, что без секции `Backup` поведение сервера не меняется.

### Этап 4. `HB.Client.Tree`

1. В `Program.cs` после резолва `EffectiveClientSettings`: если транспорт `inproc` и
   бэкап включён, запустить фоновую проверку «бэкап за сегодня уже есть?» и при
   необходимости `BackupService.Create` для текущего SID; ошибки — в лог клиента.
2. Не блокировать старт и не показывать модальные окна; при активном restore/бэкапе —
   пропускать.

### Этап 5. Инсталлятор и скрипт сборки

1. `Product.wxs`: свойства `BACKUP_DIR`, `BACKUP_TIME` (02:00), `BACKUP_KEEP` (14), поле
   в `OptionsDlg`, подсказка; custom action `configure-backup` после `ConfigureServer`/
   `ConfigureBase` (deferred, `Impersonate="no"`), условие `NOT (REMOVE = "ALL")`.
2. Сохранение настроек при upgrade/repair (`--preserve-existing`; пустой `BACKUP_DIR` не
   затирает существующую секцию `backup`).
3. Убедиться, что `build/installer.ps1` публикует новую библиотеку в составе
   `HB.Setup`/`HB.Server`/`HB.Client.Tree` (проектные ссылки).

### Этап 6. Документация

1. Новый `docs/adr/0038-backup.md`: выбор `BACKUP DATABASE`, per-user LocalDB,
   формат архива, расписание, retention, restore, ограничения.
2. Обновить `docs/USER-GUIDE.md` и `docs/USER-GUIDE.en.md` (разделы 10.2/10.3),
   `docs/PROJECT-OVERVIEW.md`, `README.md`/`README.en.md` (возможности/команды).
3. После проверки — записать durable-факты в Relate (`ProjectMemory`).

## Тестирование и проверка

### Модульные тесты (без LocalDB)

- манифест: сериализация/десериализация, `schemaVersion`, обязательные поля;
- архив: SHA-256, обнаружение подмены/усечения, запрет path traversal;
- retention: удаляются только свои архивы сверх `keep`, чужие файлы не трогаются,
  последний архив не удаляется, ошибка удаления не фатальна;
- настройки: чтение/запись секции `backup`, `--preserve-existing`, валидация каталога
  (внутри `ProgramData` — ошибка, UNC — допустим);
- санитизация `appsettings.Production.json`: `Jwt:Key` вырезан, если `includeSecrets=false`;
- расписание: расчёт следующего запуска и догоняющего запуска (fake `TimeProvider`).

### Интеграционные тесты (LocalDB, изолированные имена)

- `HB.Setup.Tests` / `HB.Bootstrap.Tests`: создать тестовые БД с уникальными именами в
  свежем каталоге → `backup` → zip содержит `manifest.json` и `.bak` → `verify-backup` OK;
- `restore` в чистый экземпляр/каталог: сравнить наличие таблиц, логин `admin`, количество
  строк; проверить, что страховочная копия создана;
- `restore` поверх существующей БД (`REPLACE`) и повторный restore;
- битый/чужой архив отклоняется без изменения БД;
- ошибка недоступного каталога/нехватки места: финальный архив не создаётся, временные
  файлы очищаются.

### Ручная проверка

- установка MSI с `BACKUP_DIR` (и без него — бэкап выключен);
- сервер: дождаться расписания или `POST /api/admin/backup`, проверить архив, лог,
  retention; запуск при остановленной службе не требуется;
- in-proc: запуск клиента создаёт один архив в сутки; повторный запуск в тот же день
  архив не создаёт; `HB.Setup backup --scope user` работает без прав администратора;
- `HB.Setup restore --scope service` с остановкой/запуском `HBSvc` и проверкой
  `/api/health`; `restore --scope user` при закрытом клиенте;
- недоступный сетевой каталог: ошибка в лог, служба/клиент продолжают работу;
- архив не содержит `Temp`, паролей и `Jwt:Key` (по умолчанию).

### Команды проверки

```powershell
dotnet build Saraff.HB.sln -c Release
dotnet test Saraff.HB.sln -c Release --no-build --filter "FullyQualifiedName!~IntegrationTests"
dotnet test tests\HB.Setup.Tests\HB.Setup.Tests.csproj -c Release
```

Учесть: интеграционные тесты требуют запущенный `MSSQLLocalDB`, используют уникальные
имена БД/каталогов и не должны запускаться параллельно; `--selftest` не затрагивать.

## Риски и краевые случаи

- **Per-user LocalDB**: администратор не подключится к `MSSQLLocalDB` другого пользователя,
  а `(localdb)\HomeBuhServer` доступен только в контексте `NETWORK SERVICE` (через службу
  или временную одноразовую службу). Прямое копирование файлов «на живую» запрещено.
- **Права администратора** для `--scope service`: создание/запуск временной службы требует
  прав; без них — понятная ошибка с подсказкой запустить от администратора.
- **Restore только offline**: работающая служба/клиент блокируют файлы; обязательны
  остановка `HBSvc`/закрытие клиента, `SINGLE_USER WITH ROLLBACK IMMEDIATE` и
  `WITH REPLACE`; при занятости файлов — ошибка, данные не меняются.
- **Каталог на том же диске**: не защищает от отказа диска/шифровальщика; в мастере и
  документации требовать внешний носитель/сетевую папку, отклонять путь внутри
  `%ProgramData%\SARAFF\HB 3.0`.
- **Рост журналов БД**: регулярный полный бэкап не усекает журнал в модели `FULL`;
  следить за размером `.ldf` (при необходимости отдельно перевести БД в `SIMPLE` — вне
  scope). Бэкап с `COPY_ONLY` не вмешивается в цепочку восстановления.
- **Секреты**: `Jwt:Key`, `init.json` в `Temp`; исключить `Temp`, санитизировать конфиг,
  ограничить ACL на каталог бэкапов и `Temp`, логи не содержат паролей/ключей.
- **Конкурентные запуски**: расписание + ручной запуск + старт клиента — `Mutex` на scope;
  второй запуск пропускается/сообщает «уже выполняется».
- **Retention**: удалять только файлы, соответствующие префиксу своего scope, только после
  успешного создания нового архива; ошибки удаления — warning.
- **Расписание/часовой пояс**: в манифесте — UTC, расписание — локальное время; учитывать
  переход на летнее время, пропуск окна (догоняющий запуск), недоступность каталога.
- **Upgrade/repair**: не затирать секцию `backup` и не удалять существующие архивы;
  новые свойства MSI по умолчанию пустые.
- **Несколько пользователей**: автобэкап при запуске клиента — только для SID текущего
  пользователя; чужие каталоги бэкапятся при их входе; отразить в документации.
- **Место на диске**: при нехватке места временный `.tmp`/staging удаляются, финальный
  архив не появляется; понятная ошибка в лог/CLI.

## Критерии готовности

- `HB.Setup backup`/`verify-backup`/`restore`/`configure-backup` реализованы, покрыты
  тестами; сборка и тесты зелёные; `--help` обновлён.
- Служба `HB.Server` выполняет ежедневный бэкап по расписанию из `Backup:*` и по
  `POST /api/admin/backup`, пишет логи, соблюдает retention; без настройки поведение не
  меняется.
- In-proc клиент создаёт не более одного пользовательского бэкапа в сутки при запуске;
  ручной запуск работает без прав администратора.
- Восстановление из архива возвращает БД и `installation.json`, предварительно создаёт
  страховочную копию, проверяется `verify`/`/api/health`.
- MSI принимает `BACKUP_DIR`/`BACKUP_TIME`/`BACKUP_KEEP`, создаёт каталог с ACL, сохраняет
  настройки при upgrade; `configure-backup` идемпотентен.
- Документация (`ADR-0038`, USER-GUIDE 10.2/10.3 ru/en, PROJECT-OVERVIEW, README)
  актуализирована; ручная проверка на серверной и in-proc установках пройдена.
