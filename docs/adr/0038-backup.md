# ADR-0038: Резервное копирование и восстановление данных HB 3.0

- Статус: принято
- Дата: 2026-12-25
- Связано: ADR-0002 (LocalDB, системная БД), ADR-0037 (инсталлятор, служба `HBSvc`, ACL `ProgramData`), план `docs/plans/backup-plan.md`

## Контекст

Данные HB 3.0 хранятся в `%ProgramData%\SARAFF\HB 3.0\`: базы LocalDB службы (`Data\Service`, экземпляр `(localdb)\HomeBuhServer`, пользователь `NETWORK SERVICE`) и пользовательские in-proc базы (`Data\Users\<SID>`, экземпляр `(localdb)\MSSQLLocalDB`, per-user), а также `installation.json` и конфигурация сервера `appsettings.Production.json` (с `Jwt:Key`). Ранее USER-GUIDE 10.2 предлагал только ручную остановку и копирование каталогов; согласованность копий, расписание, проверка и восстановление не были реализованы.

LocalDB — per-user: администратор не может подключиться к пользовательскому экземпляру `MSSQLLocalDB` другого пользователя, а `HomeBuhServer` доступен только в контексте `NETWORK SERVICE`. Поэтому серверный и пользовательский бэкапы должны выполняться в разных контекстах.

## Решения

### 1. Библиотека `HB.Backup`

- Новый проект `src/HB.Backup` (`net10.0`, `Microsoft.Data.SqlClient`) с `LocalDbInstance` (общий helper LocalDB, перенесённый из `HB.Setup`), `BackupSchedule`, `BackupSettings`, `BackupPaths`, `BackupArchive`, `SqlDatabaseBackup`, `BackupRetention`, `BackupService`, `RestoreService`. Ссылается из `HB.Setup`, `HB.Server`, `HB.Client.Tree`.
- Копия БД снимается только через `BACKUP DATABASE [db] TO DISK = @path WITH COPY_ONLY, CHECKSUM, INIT, STATS = 25` и сразу проверяется `RESTORE VERIFYONLY FROM DISK = @path WITH CHECKSUM`. Копирование живых `.mdf/.ldf` запрещено. Перечисляются БД `HB_*` в состоянии `ONLINE` на целевом экземпляре.
- Архив: ZIP `HB-backup-<scope>-<yyyyMMdd-HHmmss>.zip` (`scope` = `service` или `user-<SID>`) с `manifest.json` (`schemaVersion=1`, `productVersion`, `createdAtUtc`, `scope`, `machineName`, `sourceDataRoot`, `secretsIncluded`, `databases[]` и `files[]` с SHA-256 и размерами), `databases/<db>.bak`, `config/installation.json`, `config/appsettings.Production.json` (без `Jwt:Key`, если не включён `includeSecrets`), опционально `logs/*`. `Temp` не бэкапится (там могут находиться `init.json` с паролем). Запись атомарная: `<tmp>` → `File.Move`; при ошибке временные файлы и staging удаляются.
- Проверка архива валидирует записи (запрет `..`, абсолютных путей, повторов, записей не из манифеста), размеры и SHA-256; имена БД в манифесте обязаны начинаться с `HB_`. `Extract` проверяет хеши и распаковывает за один проход и возвращает манифест; распаковка выполняется только в безопасные пути. Санитизация серверного конфига регистронезависимо удаляет `Jwt:Key` и другие секретные свойства (`Password`, `Secret`, `Token` и т.п.).
- Конкурентность — `Mutex` `Global\SARAFF.HB.Backup.<scope>`; параллельный запуск того же scope отклоняется.
- Retention: после успешного создания удаляются архивы только своего префикса сверх `keep` последних; чужие файлы и последний архив не удаляются; ошибки удаления — warning.
- Каталог резервных копий не может находиться внутри `%ProgramData%\SARAFF\HB 3.0` (проверка в `BackupPaths.ValidateBackupDirectory`).

### 2. `HB.Setup`

- Команды `backup`, `verify-backup`, `restore`, `configure-backup`; внутренние `service-backup`/`service-restore` (временные одноразовые службы `HomeBuhBackup`/`HomeBuhRestore` от `NETWORK SERVICE` через существующий `RunOneShotService`, по образцу `service-init`/`service-cleanup`).
- `backup --scope user` работает от текущего пользователя (без администратора); `--scope service` требует прав администратора и выполняет бэкап через временную службу; `--scope all` — оба. В архиве сохраняются `installation.json`, серверный конфиг (санитизированный) и логи (по флагу).
- `configure-backup` создаёт каталог и выставляет ACL (`Administrators`/`SYSTEM` Full, текущий пользователь-владелец Full, `NETWORK SERVICE` Modify в корне для службы и страховочных копий, `BUILTIN\Users` — только traverse в корне), создаёт подкаталог `users` (`Administrators`/`SYSTEM` Full, `CREATOR OWNER` Full, `Users` — список и создание собственной папки), пишет секцию `backup` в `installation.json` и секцию `Backup` в `appsettings.Production.json`. Пользовательские архивы хранятся в `<backup-dir>\users\<SID>`. С `--preserve-existing` пустой `--backup-dir` без существующей секции `backup` завершается успешно без настройки (чистая установка с пустым полем), а при существующей секции сохраняет настройки и синхронизирует секцию `Backup` серверного конфига (upgrade/repair).
- `restore`: проверяет архив (контрольные суммы и `RESTORE VERIFYONLY` для `.bak`) до создания страховочной копии, проверяет совпадение `scope` манифеста с запросом, делает страховочный бэкап `HB-backup-pre-restore-<scope>-...`, восстанавливает БД через `RESTORE DATABASE ... WITH REPLACE, RECOVERY, MOVE` (предварительно `SINGLE_USER WITH ROLLBACK IMMEDIATE`, `MULTI_USER` восстанавливается в `finally` при любой ошибке) в `Data\Service` или `Data\Users\<SID>`, серверный конфиг и `Jwt:Key` не перезаписывает. `installation.json` восстанавливается только для `--scope service` и только из поднятого процесса `HB.Setup` (от администратора; старый сохраняется как `installation.json.pre-restore-<ts>`), так как у `NETWORK SERVICE` и обычного пользователя нет прав записи в `%ProgramData%\SARAFF\HB 3.0`; пользовательское восстановление общий `installation.json` не перезаписывает. Для `--scope service`: останавливает `HBSvc` (если она была запущена), копирует архив во временный каталог, восстанавливает временной службой от `NETWORK SERVICE`, затем запускает `HBSvc` в исходном состоянии. Для `--scope user` требует, чтобы процесс `HB.Client.Tree` не был запущен.
- Таймаут ожидания временной службы `service-backup`/`service-restore` увеличен до 60 минут (операции с БД имеют `CommandTimeout` 600 с).

### 3. Служба `HB.Server`

- Секция конфигурации `Backup` (`Enabled`, `Directory`, `DailyTime` по умолчанию `02:00`, `Keep` по умолчанию 14, `IncludeSecrets`, `IncludeLogs`), читается `BackupOptions.FromConfiguration`. При пустом/отключённом `Directory` фоновый планировщик не регистрируется.
- `BackupScheduler : BackgroundService` работает от `NETWORK SERVICE`, при старте выполняет догоняющий бэкап, если архива нет или последнему больше 24 часов, затем запускает бэкап ежедневно в `DailyTime`; если догоняющий бэкап попал в окно менее 5 минут до `DailyTime`, следующий плановый запуск переносится на сутки. Ошибки логируются, служба не падает.
- HTTP (группа `/api/admin`, политика `root`): `POST /api/admin/backup` — ручной запуск в фоне через `ManualBackupRunner` (400, если бэкап не настроен; 409, если копия уже выполняется; `202 Accepted` при старте), `GET /api/admin/backup` — статус ручного запуска (`running`, `lastArchive`, `lastError`, `lastFinishedUtc`), `GET /api/admin/backups` — список архивов `HB-backup-service-*.zip` (имя, размер, время изменения).

### 4. In-proc клиент `HB.Client.Tree`

- `InstallationSettings` читает секцию `backup` (`BackupSettings`) и нормализует её.
- `UserBackup.Schedule` при запуске клиента (кроме `--selftest`/`--demo`/`--currency`), если транспорт `inproc` и бэкап настроен, в фоне проверяет, был ли уже архив `HB-backup-user-<SID>-...` за сегодня в `<backup-dir>\users\<SID>`, и при необходимости вызывает `BackupService.Create` от текущего пользователя. Ошибки пишутся в `%LOCALAPPDATA%\SARAFF\HB 3.0\logs\backup-ГГГГММДД.log`, UI не блокируется.

### 5. Инсталлятор

- Свойства MSI `BACKUP_DIR` (пусто — бэкап не настраивается), `BACKUP_TIME` (`02:00`), `BACKUP_KEEP` (`14`), поля в диалоге `OptionsDlg`.
- Custom action `ConfigureBackup` (deferred, `Impersonate="no"`, `Return="check"`, после `DeployWeb`, условие `NOT (REMOVE = "ALL") AND BACKUP_DIR <> ""`) вызывает `configure-backup` с `--preserve-existing`; при пустом `BACKUP_DIR` действие пропускается. `SetupOperations.Configure` сохраняет существующие секции `backup` в `installation.json` и `Backup` в `appsettings.Production.json` при upgrade/repair.

## Последствия

- Бэкап серверных БД выполняется онлайн, без остановки службы; `COPY_ONLY` не ломает цепочку восстановления. Регулярный бэкап не усекает журнал в модели `FULL` — размер `.ldf` нужно контролировать отдельно.
- Каталог на том же диске не защищает от отказа диска; мастер и документация требуют внешний носитель/сетевую папку вне `ProgramData`.
- Архивы содержат финансовые данные; доступ к каталогу ограничен ACL, `Jwt:Key` и другие секреты по умолчанию не включаются. Серверные архивы и страховочные копии доступны на изменение только `Administrators`/`SYSTEM`/`NETWORK SERVICE`; пользовательские архивы изолированы в `users\<SID>` (полный доступ у создателя, список у `Users`). Каталог должен быть на защищённом носителе (BitLocker/EFS).
- Восстановление требует закрытого клиента/остановленной службы; `HB.Setup restore` делает это сам для `service`, для `user` проверяет отсутствие процесса клиента.
- Ограничения: нет инкрементальных/дифференциальных копий, собственного шифрования, облачных хранилищ, UI-меню бэкапов и бэкапа `Temp`/`%APPDATA%`.
