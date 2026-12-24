# План: инсталлятор HomeBuh 3.0 (транспорт и выбор компонентов)

> Статус: реализовано (2026-12-24; ADR-0037). Дата: 2026-12-24. Связанные документы: ADR-0003 (greenfield, legacy не меняется), ADR-0007/0010 (WinForms-клиент), ADR-0008/0009/0034 (HTTP-сервер, JWT), ADR-0035 (веб-клиент в Docker), ADR-0037 (инсталлятор), `docs/PROJECT-OVERVIEW.md`.
>
> Фактическая реализация: `installer/HomeBuh.Setup`, `build/installer.ps1`, `src/HB.Setup`, конфигурация установки в `HB.Client.Tree`/`HB.Server`/`HB.Bootstrap`, тесты `HB.Setup.Tests`, `HB.Client.Tree.Tests` (`InstallationSettingsTests`), `HB.Server.Tests` (`ServerOptionsTests`), `HB.Bootstrap.Tests` (каталог данных ТП). Сознательные отличия от плана: мастер — один диалог `OptionsDlg` (компоненты, транспорт, хост/порт, администратор), без отдельной страницы сводки/прогресса WixUI; проверки Docker/LocalDB до копирования файлов не выполняются (ошибки обрабатываются на этапах инициализации/развёртывания Web UI); `REMOVE_DATA` управляется свойством MSI, отдельного флажка в мастере нет.

## Цель

Добавить установщик продукта **HomeBuh 3.0** для нового решения `HB.Migration.sln` (legacy `HomeBuh_2.0` / `HbInstall.vdproj` не затрагиваются), который:

- устанавливает выбранные компоненты: **Клиент** (`HB.Client.Tree`), **Сервер** (`HB.Server`), **Web UI (Docker)** (`HB.Web`);
- устанавливает сервер как **службу Windows** `HomeBuhServer` от учётной записи `NT AUTHORITY\NETWORK SERVICE` (автозапуск до входа пользователя);
- в процессе установки позволяет выбрать транспорт клиента: **in-proc** или **HTTP**; при HTTP — имя хоста (`localhost` по умолчанию или введённое пользователем) и порт;
- записывает конфигурацию, достаточную для запуска без ручного редактирования файлов и аргументов командной строки;
- корректно работает при обновлении (major upgrade) и удалении, не теряя пользовательские данные по умолчанию;
- поддерживает тихую установку (`msiexec /qn`) с теми же параметрами.

## Текущее состояние (диагностика)

| Место | Факт |
|---|---|
| `HomeBuh_2.0.sln`, `HbInstall/HbInstall.vdproj`, `HB.Ssc.Install` | Инсталлятор и консольная установка ядра существуют только для legacy 2.0 (COM+, `vdproj`, MSI x86/x64). К новому решению не применимы; `vdproj` в современных VS не поддерживается. |
| `HB.Migration.sln` | 19 .NET-проектов; инсталлятора и упаковки нет. `HB.Web` — отдельный Node/Docker-проект вне решения. |
| `src/HB.Client.Tree/Program.cs:26-52` | Параметры клиента жёстко зашиты в коде (`transport = inproc`, `serverUrl = http://localhost:5000`, `HB_Primary_System`, `dataDir = %TEMP%\kilo\hb-tree`, `admin/admin123`) и переопределяются только аргументами `--transport`, `--server`, `--master`, `--system-db`, `--tenant-db`, `--tablespace`, `--data-dir`. Файла конфигурации нет. |
| `src/HB.Client.Tree/Theming/UiSettingsService.cs` | Пользовательские настройки (`%APPDATA%\SARAFF\HB 3.0\ui-settings.json`) хранят только тему и язык; туда не следует смешивать транспорт/подключение. |
| `src/HB.Server/Program.cs:24-28` | `HB.Server` читает `SystemConnectionString` (fallback `(localdb)\MSSQLLocalDB;Database=HB_Primary_System`), `Jwt:Key` (обязателен, ≥ 32 байт, `JwtOptions`), `Cors:AllowedOrigins` (`CorsOptions`). `appsettings.json` этих ключей не содержит, кроме `Jwt`/`Cors`. |
| `src/HB.Server/Properties/launchSettings.json` | Dev-профиль слушает `https://localhost:60437;http://localhost:60438`; прод-адрес/порт нигде не зафиксирован. |
| `src/HB.Server/Program.cs`, `src/HB.Infrastructure.Data/Migration/*` | Сервер не инициализирует БД при старте. `SystemDbInitializer.Initialize()` **пересоздаёт** системные таблицы (`DROP TABLE` в `HB_System.sql`), `DbMigrator.Migrate()` применяет `template.sql` — повторный запуск на существующей БД недопустим. |
| `src/HB.Bootstrap/HbAdminService.cs:200-209` | Создание нового табличного пространства кладёт файлы БД в `%TEMP%\kilo\hb-tablespaces` (жёстко зашито), а не в каталог данных. |
| Локальный хостинг `HB.Server` | Windows Service-хостинга нет; пакет `Microsoft.Extensions.Hosting.WindowsServices` не подключён. LocalDB — **per-user**: экземпляр и его метаданные живут в профиле пользователя, под которым запущен процесс. Выбранный вариант — служба от `NETWORK SERVICE` с отдельным экземпляром LocalDB `HomeBuhServer` в профиле службы и файлами БД в `%ProgramData%\SARAFF\HB 3.0\Data\Service` (п. 5); in-proc клиент остаётся на пользовательском экземпляре `MSSQLLocalDB`, но его файлы БД размещаются в `%ProgramData%\SARAFF\HB 3.0\Data\Users\<SID>` (вариант 1, п. 4); БД службы и in-proc раздельны. |
| `src/HB.Web/Dockerfile`, `docker-compose.yml`, `README.md` | Web UI собирается в образ `hb-web:3.0`; адрес API задаётся рантайм-переменной `HB_API_BASE_URL` (браузерный URL), origin фронтенда должен быть в `Cors:AllowedOrigins` у `HB.Server`. Сам по себе `HB.Web` без доступного API бесполезен. |
| Предпосылки | Для in-proc клиента и локального сервера (LocalDB под службой `NETWORK SERVICE`) нужен SQL Server LocalDB (`sqllocaldb`). Для Web UI нужен установленный и запущенный Docker (Desktop/Engine с `docker compose`). |
| Проверки | `dotnet build/test HB.Migration.sln`, `--selftest`, Vitest, Docker-смоук `hb-web:3.0`; сценариев установки/обновления/удаления и тестов конфигурации установки нет. |

## Область изменений (scope)

**Входит:**

- новый проект инсталлятора `installer/HomeBuh.Setup/` (WiX Toolset v6, MSI, сборка `HomeBuh-3.0-x64.msi`) и скрипт сборки `build/installer.ps1`;
- конфигурация установки и её чтение:
  - `HB.Client.Tree`: чтение установочной конфигурации (транспорт, адрес сервера, параметры локальной БД) с сохранением приоритета CLI;
  - `HB.Server`: чтение устанавливаемых параметров (`SystemConnectionString`, `Jwt:Key`, `Cors:AllowedOrigins`, адрес прослушивания, `DataDirectory`) из конфигурации рядом с исполняемым файлом; хостинг Windows Service (`UseWindowsService`), запуск/прогрев LocalDB, файловые логи в `%ProgramData%`;
  - `HB.Setup` — консольная утилита инициализации/проверки БД, используемая инсталлятором и вручную, с режимом одноразовой службы для выполнения инициализации в контексте `NETWORK SERVICE`;
  - перенос каталога данных в `HbAdminService`/bootstrap из `%TEMP%` в настраиваемый каталог (значение по умолчанию для dev/тестов сохраняется); для in-proc клиента — размещение файлов БД в `%ProgramData%\SARAFF\HB 3.0\Data\Users\<SID>` (изолированная подпапка на пользователя), для службы — в `%ProgramData%\SARAFF\HB 3.0\Data\Service`;
- мастер установки: страница выбора компонентов, страница транспорта и адреса сервера (in-proc / HTTP; хост `localhost` или пользовательский; порт), страница учётной записи администратора БД (только когда требуется инициализация БД), сводка, прогресс, финиш;
- постинсталляционные действия: запись конфигурации, установка службы `HomeBuhServer` от `NETWORK SERVICE`, инициализация БД службы одноразовой службой под `NETWORK SERVICE`, инициализация пользовательской БД для in-proc клиента, правило брандмауэра для не-loopback адреса, загрузка Docker-образа и `docker compose up -d` для Web UI, ярлыки меню «Пуск»;
- корректное удаление/обновление (сохранение данных по умолчанию), настраиваемая раскладка файлов;
- тесты конфигурации/инициализации и сценарий ручного/автоматизированного smoke-теста установки;
- документация: `docs/adr/0037-installer.md`, обновление `docs/PROJECT-OVERVIEW.md`.

**Не входит:**

- legacy `HomeBuh_2.0`, `HbInstall`, `HB.Ssc.Install`, `HB.Client` (второй WinForms-клиент), `HB.Import`, `HB.Management` — не устанавливаются и не изменяются;
- контейнеризация `HB.Server`, установка/настройка SQL Server Express (вместо LocalDB), HTTPS/TLS-терминация, развёртывание на нескольких серверах, выделенные доменные/gMSA учётные записи служб;
- автоматическая загрузка предпосылок из интернета (LocalDB/Docker/.NET) — только обнаружение и понятная ошибка (плюс запуск локально приложенного `redist\SqlLocalDB.msi`, если он есть в payload);
- перенос legacy-данных (ETL `HB.Import` запускается отдельно);
- установка per-user без прав администратора (только per-machine в `Program Files` в v1);
- новые бизнес-функции приложения, изменения контрактов API и схемы БД.

## Ключевые решения

### 1. Технология инсталлятора: WiX Toolset v6 (MSI)

- Проект `installer/HomeBuh.Setup/HomeBuh.Setup.wixproj` на `WixToolset.Sdk` (NuGet, сборка через `dotnet build`, без отдельной установки Visual Studio-расширений). Альтернатива Inno Setup отклонена: MSI даёт штатные feature-выбор, repair, major upgrade, `msiexec /qn` и корпоративное развёртывание; legacy-проект также был MSI.
- Только **x64** (`win-x64`): клиент — WinForms `net10.0-windows`, сервер и LocalDB — x64. Имя артефакта: `HomeBuh-3.0-x64.msi` (версия — из общего источника версии продукта `HbProductInfo`/`Directory.Build.props`, синхронно с MSI `ProductVersion`).
- UI: `WixToolset.UI.wixext` + собственные диалоги (страница компонентов — feature tree, страница транспорта — radio + host/port). Строки UI в WiX-локализациях `ru-RU.wxl` и `en-US.wxl`; язык выбирается по языку ОС (русский по умолчанию), бренд — как в ADR-0036.
- Свойства MSI (публичные, пригодные для `msiexec`):
  - `TRANSPORT=inproc|http` (по умолчанию `inproc`);
  - `SERVER_HOST=localhost` (по умолчанию), `SERVER_PORT=5000`;
  - `WEB_PORT=8080`;
  - feature-состояния `ADDLOCAL=Client,Server,WebUI`;
  - `ADMIN_USER=admin`, `ADMIN_PASSWORD` (для инициализации БД; при пустом пароле интерактивный мастер требует ввод, тихая установка без пароля завершается ошибкой);
  - служебные: `INSTALLDIR`, `DATA_DIR` (корень данных, по умолчанию `%ProgramData%\SARAFF\HB 3.0\Data`; служба использует `%DATA_DIR%\Service`, in-proc клиент — `%DATA_DIR%\Users\<SID>`).
- Тихой установке не нужен UI: `msiexec /i HomeBuh-3.0-x64.msi /qn ADDLOCAL=Client,Server TRANSPORT=http SERVER_HOST=localhost SERVER_PORT=5000 ADMIN_PASSWORD=...`.
- Custom actions — deferred, с записью в MSI-лог:
  - административные (брандмауэр, ACL, запись `ProgramData`/конфигурации) — от `SYSTEM`;
  - инициализация БД службы и удаление экземпляра службы (при удалении данных) — через одноразовую службу `HomeBuhInit`/`HomeBuhCleanup` от `NT AUTHORITY\NETWORK SERVICE` (см. п. 4–5);
  - пользовательские (in-proc БД установившего пользователя, `docker`) — `Impersonate="yes"`.
- Ошибка любого шага откатывает установку и показывает путь к логу.

### 2. Мастер установки и семантика выбора

Порядок страниц:

1. **Приветствие** (бренд, версия, лицензия GPLv3 — ссылка/текст).
2. **Компоненты** — три независимых флажка:
   - «Клиент (настольное приложение)» — по умолчанию включён;
   - «Сервер (HTTP API, служба Windows)» — по умолчанию выключен;
   - «Web UI (Docker)» — по умолчанию выключен.
   Хотя бы один компонент обязателен. Подписи поясняют зависимости (см. матрицу ниже) и сразу показывают предупреждения предусловий.
3. **Транспорт и адрес сервера**:
   - radio «Локальный режим (in-proc)» / «HTTP-сервер»; radio активен только если выбран Клиент (для Web UI транспорт всегда HTTP);
   - при HTTP (или при выбранном Сервере/Web UI) — поле «Имя хоста» (`localhost` по умолчанию) и «Порт» (`5000` по умолчанию);
   - хост: только имя/DNS/IP без схемы, пути, порта и `*` (нормализуется в нижний регистр); пустое значение запрещено; `localhost`, `127.0.0.1`, `::1` трактуются как loopback;
   - порт: 1..65535; при локальной установке сервера проверяется занятость порта (попытка bind) — занятый порт блокирует «Далее» с сообщением;
   - поле пароля администратора БД (если требуется инициализация: выбран Сервер или Клиент в in-proc) + подтверждение; логин `admin` по умолчанию можно изменить; пароль не пустой; в БД пишется только PBKDF2-хеш, в конфиг/логи не попадает; при выборе и Сервера, и Клиента(in-proc) введённые учётные данные используются для обеих БД;
   - если HTTP выбран с `localhost`, а Сервер не отмечен — установка блокируется, кроме случая, когда обнаружена ранее установленная копия `HB.Server` (служба/запись в реестре): тогда используется её конфигурация, а страница показывает предупреждение о переиспользовании;
   - если HTTP с пользовательским хостом: Сервер не обязателен (клиент подключается к удалённому); если Сервер отмечен — он устанавливается локально и будет слушать все интерфейсы (см. п. 5), а страница предупреждает, что хост должен указывать на эту машину;
   - при выборе Сервера показывается пояснение, что служба работает от `NETWORK SERVICE` и использует отдельную БД (не общую с in-proc клиентом).
4. **Сводка** — компоненты, транспорт, итоговый URL сервера (`http://<host>:<port>`), путь установки, предупреждения (в т.ч. раздельные БД in-proc и службы).
5. **Установка** — прогресс и статус шагов.
6. **Завершение** — флажки «Запустить клиент», «Открыть Web UI» (только для установленных компонентов), статус службы сервера (запущена/ошибка), ссылка на лог.

Матрица компонентов и предпосылок:

| Набор | LocalDB | Docker | Что делает установщик |
|---|---|---|---|
| Клиент + in-proc | нужен | нет | Файлы клиента; конфиг `transport=inproc`; создание `%ProgramData%\SARAFF\HB 3.0\Data\Users\<SID>` для установившего пользователя и инициализация пользовательской системной БД и ТП `primary` там же от его имени; ярлык «Домашняя бухгалтерия HB 3.0». |
| Клиент + HTTP, хост `localhost` | нужен | нет | Клиент + обязательный Сервер (служба `HomeBuhServer` от `NETWORK SERVICE`, автозапуск); конфиг клиента `transport=http`, `http://localhost:<port>`; серверный `appsettings.Production.json` (loopback bind, JWT, CORS); инициализация БД службы в экземпляре `HomeBuhServer` под `NETWORK SERVICE`; пользовательская LocalDB клиента не инициализируется. |
| Клиент + HTTP, свой хост (сервер не выбран) | не нужен | нет | Только файлы клиента и конфиг `transport=http`, `http://<host>:<port>`; LocalDB/Docker не проверяются; БД не инициализируется. |
| Клиент + HTTP, свой хост + Сервер | нужен | нет | Клиент + локальная служба сервера с привязкой `0.0.0.0:<port>`, правилом брандмауэра и конфигом, указывающим на указанный хост; инициализация БД службы; предупреждение, если хост не резолвится в локальный адрес. |
| Сервер (с любым транспортом клиента) | нужен | нет | Файлы сервера, конфиг, служба `HomeBuhServer` (`NETWORK SERVICE`, автозапуск, recovery), брандмауэр при не-loopback, инициализация БД службы в `%ProgramData%\SARAFF\HB 3.0\Data\Service`. Клиент, если установлен в in-proc, использует собственную пользовательскую БД в `Data\Users\<SID>`. |
| Web UI | нет (если сервер удалённый) | обязателен | Файлы `Web` (compose + tar образа), проверка Docker, `docker load` + `docker compose up -d`; `HB_API_BASE_URL=http://<host>:<port>`; если локальный сервер выбран — добавить `http://<web-host>:<web-port>` в `Cors:AllowedOrigins`; иначе показать в сводке/финише origin, который нужно разрешить на удалённом сервере. Если Docker недоступен — блокировка выбора Web UI в мастере (в тихом режиме — ошибка до копирования файлов). |

Значения по умолчанию: `Client=on`, `Server=off`, `WebUI=off`, `TRANSPORT=inproc`, `SERVER_HOST=localhost`, `SERVER_PORT=5000`, `WEB_PORT=8080`.

### 3. Конфигурация установки и её чтение

Единый машинный файл `%ProgramData%\SARAFF\HB 3.0\installation.json` (создаёт инсталлятор; ACL: чтение `Users`, изменение `Administrators`/`SYSTEM`):

```json
{
  "transport": "http",
  "server": { "host": "localhost", "port": 5000, "url": "http://localhost:5000" },
  "database": {
    "instance": "(localdb)\\MSSQLLocalDB",
    "master": "Server=(localdb)\\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true",
    "systemDatabase": "HB_Primary_System",
    "tenantDatabase": "HB_Primary_Work",
    "tablespace": "primary",
    "dataDirectory": "%ProgramData%\\SARAFF\\HB 3.0\\Data\\Users"
  },
  "web": { "port": 8080, "origin": "http://localhost:8080" }
}
```

`database` в `installation.json` описывает **пользовательскую** LocalDB для in-proc клиента: `dataDirectory` — корень `...\Data\Users`, к которому клиент во время выполнения добавляет подпапку текущего пользователя `<SID>` (`WindowsIdentity.GetCurrent().User.Value`); `%ProgramData%` раскрывается при чтении конфигурации. Служба сервера использует отдельную БД: экземпляр `(localdb)\HomeBuhServer` и файлы в `%ProgramData%\SARAFF\HB 3.0\Data\Service`; эти параметры хранятся в серверном `appsettings.Production.json`, а не в `installation.json`. Секретов в `installation.json` нет.

**Клиент (`HB.Client.Tree`):**

- новый `InstallationSettingsService` читает `%ProgramData%\SARAFF\HB 3.0\installation.json` (путь можно переопределить аргументом `--config` и переменной окружения для тестов), отсутствие/битый файл — не ошибка, используются текущие значения по умолчанию;
- приоритет: аргументы CLI (`--transport`, `--server`, `--master`, ...) > `installation.json` > текущие константы `Program.cs`. Существующие dev-сценарии, `--selftest`, `--currency`, `--demo`, `--theme`, `--lang` не меняют поведение;
- `--server` при HTTP по-прежнему принимает полный URL и имеет приоритет над `server.host`/`server.port`; если задан `server.url`, используется он;
- из `installation.json` берутся: `transport`, `server.url` (или `http://host:port`), параметры локальной БД (`instance`, `master`, `systemDatabase`, `tenantDatabase`, `tablespace`, `dataDirectory` — корень `...\Data\Users`); итоговый каталог пользователя = `dataDirectory\<SID>`; явный `--data-dir` в CLI задаёт полный путь и имеет приоритет (не добавляет SID), что сохраняет dev/тесты;
- пароль администратора не хранится в конфиге (вводится в форме входа); `--demo`-пароль остаётся только для dev;
- первый запуск in-proc клиента после установки: БД уже инициализирована установщиком для установившего пользователя в `...\Data\Users\<SID>`; если папка/БД отсутствует (другой пользователь), клиент показывает понятную ошибку с командой инициализации (`HB.Setup init --instance MSSQLLocalDB --data-dir "%ProgramData%\SARAFF\HB 3.0\Data\Users\<SID>" ...`) — автоматическая инициализация с паролем по умолчанию не делается; пользователь может создать свою подпапку без прав администратора благодаря ACL `Data\Users` (см. п. 4, 7); для in-proc клиент не использует экземпляр службы `HomeBuhServer`.

**Сервер (`HB.Server`):**

- инсталлятор пишет `appsettings.Production.json` в каталог сервера (ACL: чтение `NETWORK SERVICE`, `Administrators`, `SYSTEM`; файл содержит JWT-ключ):
  - `"SystemConnectionString"` — строка подключения БД службы: `Server=(localdb)\HomeBuhServer;Database=HB_Primary_System;Integrated Security=true;TrustServerCertificate=true`;
  - `"DataDirectory"` — `C:\ProgramData\SARAFF\HB 3.0\Data\Service` (передаётся в bootstrap/`HbAdminService` для новых ТП);
  - `"Jwt": { "Key": "<base64 32 случайных байта>" }` — генерируется при установке (`RandomNumberGenerator`), при обновлении существующий ключ сохраняется (иначе инвалидируются все токены);
  - `"Cors": { "AllowedOrigins": ["http://<web-host>:<web-port>"] }` — только если установлен Web UI; иначе пустой массив;
  - адрес прослушивания — новый ключ `"Server": { "ListenUrls": "http://localhost:5000" }` (или `http://0.0.0.0:5000` для не-loopback), который `HB.Server/Program.cs` применяет через `builder.WebHost.UseUrls(...)`; явный `--urls`/`ASPNETCORE_URLS` имеет приоритет. Добавить тесты приоритета и валидации;
- стандартный `appsettings.json` остаётся dev-дефолтом; `appsettings.Production.json` создаётся/обновляется инсталлятором и не перезаписывается приложением;
- сервер запускается как служба с `ASPNETCORE_ENVIRONMENT=Production`, content root = каталог сервера (`AppContext.BaseDirectory`), логи — файлы в `%ProgramData%\SARAFF\HB 3.0\logs` (ACL: запись `NETWORK SERVICE`, полный доступ `Administrators`/`SYSTEM`).

### 4. Инициализация БД и утилита `HB.Setup`

- Новый проект `src/HB.Setup` (`net10.0`, publish self-contained `win-x64`, ссылается на `HB.Infrastructure.Data`) с режимами:
  - `init --instance <name> --data-dir <dir> [--system-db HB_Primary_System] [--tenant-db HB_Primary_Work] [--tablespace primary] [--admin admin --password <pwd>]` — создаёт/запускает LocalDB-экземпляр (`sqllocaldb create`/`start`, для in-proc по умолчанию `MSSQLLocalDB`, для службы — `HomeBuhServer`); если системной БД нет — `SystemDbInitializer.Initialize()`, иначе **не** запускать `HB_System.sql` (он делает `DROP TABLE`); идемпотентно создать отсутствующих `root`/администратора (PBKDF2 через `SeedAdmin`), запись ТП `primary` и её БД (`DbMigrator.Migrate()` только если БД ещё нет); при существующих данных ничего не пересоздаётся;
  - `service-init --config <init.json> --status <status.json>` (и симметричный `service-cleanup` для удаления экземпляра/данных службы) — хост Windows Service (`UseWindowsService`/`ServiceBase`): одноразовая служба выполняет `init`/очистку, записывает результат в `status.json` и завершает работу; нужна, потому что `NETWORK SERVICE` создаёт собственный LocalDB-экземпляр и файлы только из своего контекста, а MSI custom action выполняется от `SYSTEM`/пользователя;
  - `init-tablespace --name ...` — то же для нового ТП (на случай ручного добавления);
  - `verify` — проверка LocalDB (указанного экземпляра), наличия системной БД/таблиц, возможности входа администратора; возвращает ненулевой код при ошибке;
  - пароль принимается аргументом/через stdin (CLI) или из временного защищённого `init.json` (service-режим), в логи не пишется.
- **Подготовка каталогов и ACL**: установщик создаёт `%ProgramData%\SARAFF\HB 3.0\Data`, `Data\Service`, `Data\Users` и отключает наследование на `Data`:
  - `Data` — `Administrators`/`SYSTEM` Full; `Users` — только обход/просмотр без листинга (`Traverse Folder`), без изменения;
  - `Data\Service` — `NETWORK SERVICE` Modify, `Administrators`/`SYSTEM` Full, `Users` — нет доступа;
  - `Data\Users` — `Administrators`/`SYSTEM` Full; `Users` — `Create Folders / Append Data` только на эту папку; `CREATOR OWNER` — Full Control на подпапки/файлы; `Users` не имеют доступа к чужим подпапкам;
  - `Data\Users\<SID>` создаётся установщиком для установившего пользователя (и наследует ACL «создатель Full + администраторы/SYSTEM Full»); для остальных пользователей подпапка создаётся при первом `HB.Setup init`/первом запуске.
- **Инициализация БД службы**: установщик создаёт временный каталог/файлы `init.json`, `status.json` с ACL только `SYSTEM`, `Administrators`, `NETWORK SERVICE`; регистрирует одноразовую службу `HomeBuhInit` (`binPath = HB.Setup.exe service-init --config ... --status ...`, `obj = NT AUTHORITY\NETWORK SERVICE`, `Start = demand`), запускает её, ждёт завершения (таймаут ~60 с) и статуса, затем удаляет службу и временные файлы. Одноразовая служба:
  - создаёт/запускает экземпляр `(localdb)\HomeBuhServer` в профиле `NETWORK SERVICE`;
  - создаёт/проверяет системную БД `HB_Primary_System` и ТП `primary` с файлами в `%ProgramData%\SARAFF\HB 3.0\Data\Service` (ACL: `NETWORK SERVICE` Modify, `Administrators`/`SYSTEM` Full);
  - сидит `root`/администратора и табличное пространство; идемпотентна, при обновлении существующие данные не пересоздаются.
- **Инициализация in-proc БД клиента** (если выбран Клиент + in-proc): установщик создаёт `Data\Users\<SID>` установившего пользователя и выполняет `HB.Setup init --instance MSSQLLocalDB --data-dir "%ProgramData%\SARAFF\HB 3.0\Data\Users\<SID>" ...` impersonated от его имени (обычный пользовательский LocalDB); файлы БД создаются в его подпапке. Для другого пользователя — отдельный запуск `HB.Setup init` с его `<SID>` (прав на `Data\Users` достаточно без администратора) либо переключение на HTTP.
- Каталог данных: служба — `%ProgramData%\SARAFF\HB 3.0\Data\Service`; in-proc клиент — `%ProgramData%\SARAFF\HB 3.0\Data\Users\<SID>`; корень `DATA_DIR` (`%ProgramData%\SARAFF\HB 3.0\Data`) можно изменить в мастере/свойстве MSI, тогда меняются оба подкаталога. В `HbAdminService.CreateTablespaceAsync` заменить зашитый `%TEMP%\kilo\hb-tablespaces` на настраиваемый каталог данных (новый параметр/опция конфигурации; дефолт для dev/тестов остаётся прежним): для службы — `Data\Service`, для in-proc — `Data\Users\<SID>` (клиент передаёт свой разрешённый каталог).
- Установщик не удаляет и не пересоздаёт существующие БД при обновлении; удаление БД — отдельное действие пользователя (или опция удаления данных, см. п. 7).

### 5. Хостинг сервера: Windows Service от `NETWORK SERVICE` с LocalDB

- Сервер устанавливается службой Windows:
  - имя службы `HomeBuhServer`, отображаемое имя «HomeBuh Server (HomeBuh 3.0)», `binPath = "<InstallDir>\Server\HB.Server.exe"`, рабочий каталог — каталог сервера, `obj = NT AUTHORITY\NETWORK SERVICE`, пароль не требуется;
  - тип запуска `Automatic` (допустим `DelayedAutoStart`), восстановление при сбое: перезапуск через 5 с / 30 с / 60 с, сброс счётчика сбоев через 1 день;
  - установка/удаление службы — штатными средствами MSI (WiX `ServiceInstall`/`ServiceControl`/`ServiceConfig`, Account = `NT AUTHORITY\NetworkService`), плюс custom action переводит службу в `Start` после успешной инициализации БД; при удалении служба останавливается и удаляется;
  - сервер должен работать под `NETWORK SERVICE`, поэтому хостинг: пакет `Microsoft.Extensions.Hosting.WindowsServices`, `builder.Host.UseWindowsService()`, content root = `AppContext.BaseDirectory`, `ASPNETCORE_ENVIRONMENT=Production` (переменная задаётся в конфигурации службы/окружении или через `appsettings.Production.json`); при запуске из консоли (dev) поведение `UseWindowsService` не мешает.
- **LocalDB под службой**:
  - используется отдельный именованный экземпляр `(localdb)\HomeBuhServer` (не общий `MSSQLLocalDB`), создаваемый и запускаемый в контексте `NETWORK SERVICE` одноразовой службой инициализации; его метаданные находятся в профиле `C:\Windows\ServiceProfiles\NetworkService`, а файлы БД — явно в `%ProgramData%\SARAFF\HB 3.0\Data\Service` с ACL (`NETWORK SERVICE` Modify, `Administrators`/`SYSTEM` Full);
  - при старте `HB.Server` перед поднятием HTTP выполняет прогрев LocalDB: `sqllocaldb start HomeBuhServer` (или подключение с ретраями, таймаут ~30 с); при неудаче пишет лог и завершает службу с ошибкой, чтобы SCM выполнил recovery; при необходимости перезапускает экземпляр;
  - `SystemConnectionString` службы указывает на `(localdb)\HomeBuhServer`; данные доступны только через HTTP API (in-proc клиент использует собственную пользовательскую БД `MSSQLLocalDB` с файлами в `Data\Users\<SID>`, см. ограничения).
- **Привязка Kestrel**:
  - `host` = loopback (`localhost`, `127.0.0.1`, `::1`) → `http://localhost:<port>` (только loopback, брандмауэр не трогаем);
  - пользовательский хост/`0.0.0.0` → `http://0.0.0.0:<port>`, создаётся правило входящего TCP для `<port>` в брандмауэре Windows (`HomeBuh Server (HTTP <port>)`), удаляется при удалении продукта; в мастере показывается, что сервер будет доступен в локальной сети по HTTP.
- **Логи и диагностика**: файловый логгер в `%ProgramData%\SARAFF\HB 3.0\logs` (запись от `NETWORK SERVICE`, полный доступ у администраторов), запись старта/остановки/ошибок, исключения ASP.NET Core; в мастере/финише — путь к логу; отдельного источника Event Log в v1 не требуется.
- После установки служба запускается (если инициализация успешна), установщик ждёт `/api/health` (таймаут ~30 с) и показывает статус на финише; при неудаче — понятное сообщение и путь к логу. Служба стартует до входа пользователя в систему, поэтому HTTP-клиенты и Web UI доступны без входа в Windows.
- HTTPS в v1 не настраивается (использование в локальной сети/за reverse-proxy — ответственность администратора, отмечается в UI).

### 6. Web UI (Docker)

- В payload включается предварительно собранный образ `hb-web:3.0` в виде tar (`docker save`) + `docker-compose.yml` (генерируется установщиком) + скрипты `start-web.cmd`/`stop-web.cmd`.
- Установщик проверяет `docker version` и `docker compose version` (до копирования файлов, на этапе валидации). Если Docker не найден/не запущен — выбор Web UI блокируется с сообщением «Требуется Docker Desktop/Engine с плагином compose».
- Действия после копирования файлов (от имени пользователя): `docker load -i <tar>`, `docker compose -f <Web>\docker-compose.yml up -d`; compose задаёт `image: hb-web:3.0`, `ports: "<WEB_PORT>:8080"`, `environment: HB_API_BASE_URL=http://<host>:<server-port>`, `restart: unless-stopped`.
- Origin фронтенда для CORS: `http://<web-host>:<WEB_PORT>`, где `web-host` — `localhost` для локального хоста (или введённый хост). Если Сервер устанавливается вместе с Web UI — origin добавляется в его `appsettings.Production.json`; если сервер удалённый — origin показывается пользователю с инструкцией добавить его в `Cors:AllowedOrigins` на сервере.
- Если `docker load`/`compose up` не удался (например, Docker Desktop запущен под другим пользователем или установщик запущен с повышением, не видящим контекст пользователя): установка файлов Web UI не откатывается, выводится предупреждение и инструкция запустить `start-web.cmd` вручную; в лог пишется вывод команд. Успешный запуск проверяется по `http://localhost:<WEB_PORT>/healthz`.
- Ярлык «HomeBuh Web UI» открывает `http://localhost:<WEB_PORT>`.

### 7. Раскладка, сборка, обновление и удаление

Раскладка (per-machine, `[ProgramFiles64Folder]\SARAFF\HomeBuh 3.0` и `%ProgramData%\SARAFF\HB 3.0`):

```
%ProgramFiles%\SARAFF\HomeBuh 3.0\
  Client\               # self-contained publish HB.Client.Tree (win-x64)
  Server\               # self-contained publish HB.Server (win-x64) + HB.Setup + appsettings*.json
  Web\                  # docker-compose.yml, homebuh-web-3.0.tar, start-web.cmd, stop-web.cmd

%ProgramData%\SARAFF\HB 3.0\
  installation.json     # машинная конфигурация клиента (чтение Users)
  Data\                 # корень данных (наследование ACL отключено; Administrators/SYSTEM Full; Users — traverse без листинга)
    Service\            # файлы БД LocalDB службы (NETWORK SERVICE Modify, Administrators/SYSTEM Full; Users — нет доступа)
    Users\              # Users: Create Folders только на эту папку; CREATOR OWNER: Full на подпапки/файлы
      <SID>\            # файлы БД LocalDB MSSQLLocalDB пользователя (создатель — Full, Administrators/SYSTEM Full; чужие — нет доступа)
  logs\                 # логи службы (NETWORK SERVICE Modify, Administrators/SYSTEM Full)
```

- Сборка: `dotnet publish src/HB.Client.Tree -c Release -r win-x64 --self-contained true`; `dotnet publish src/HB.Server ... --self-contained true`; `dotnet publish src/HB.Setup ... --self-contained true`; `docker build -t hb-web:3.0 src/HB.Web && docker save -o homebuh-web-3.0.tar`; затем `dotnet build installer/HomeBuh.Setup -c Release` (WiX SDK), harvesting payload в `payload.wxs` на этапе сборки. Скрипт `build/installer.ps1` (параметры `-Version`, `-SkipWeb`) выполняет всё и кладёт MSI в `artifacts\`. Само решение `HB.Migration.sln` не требует установленных WiX/Docker/Node: инсталлятор — отдельный проект/скрипт (как `HB.Web` вне решения).
- Self-contained публикации снимают зависимость от .NET Runtime; обязательные внешние предпосылки — LocalDB (для Client in-proc / Server) и Docker (для Web UI), они проверяются с понятными сообщениями; при наличии `redist\SqlLocalDB.msi` в payload его можно запустить из мастера.
- **Обновление (major upgrade)**: новый MSI с тем же `UpgradeCode`; служба останавливается перед заменой файлов и запускается после; файлы обновляются, `installation.json` и `appsettings.Production.json` (включая `Jwt:Key`, CORS, `SystemConnectionString`, `ListenUrls`) сохраняются/сливаются, БД и данные не пересоздаются, одноразовая инициализация запускается идемпотентно (существующие БД не трогает), правило брандмауэра перерегистрируется; пользовательские `ui-settings.json`, пользовательская in-proc БД и БД службы не затрагиваются.
- **Удаление**: служба `HomeBuhServer` останавливается и удаляется, останавливается и (если установлен) контейнер `web`; удаляются файлы, ярлыки, правило брандмауэра, `installation.json`/серверный конфиг; **БД LocalDB (`Data\Service` и `Data\Users\<SID>`), Docker-образ и пользовательские данные по умолчанию сохраняются**. На странице удаления/в свойствах — опциональный флажок «Удалить базы данных и образ Web UI» (по умолчанию выключен; при включении — одноразовой службой `HomeBuhCleanup` под `NETWORK SERVICE` удаляются экземпляр `HomeBuhServer` и файлы `Data\Service`; администратором удаляются подпапки `Data\Users\<SID>` (или только установившего пользователя) с предварительным `DETACH DATABASE`/удалением файлов; **экземпляр `MSSQLLocalDB` не удаляется**, так как он общий пользовательский; `docker compose down --rmi local`). Если отмеченный компонент не был установлен, действия игнорируются.
- Repair (восстановление) переустанавливает файлы, перерегистрирует службу/конфиг и перезапускает её без пересоздания БД (инициализация идемпотентна).
- Установка требует прав администратора (per-machine); установка в `Program Files`, запись `ProgramData`, регистрация службы/брандмауэра и ACL выполняются elevated; инициализация БД службы — одноразовой службой от `NETWORK SERVICE`; инициализация in-proc БД и Docker-действия — impersonated от пользователя.

## Этапы реализации

### Этап 0. Контракты конфигурации, `HB.Setup` и service-хостинг

- `src/HB.Setup/HB.Setup.csproj`: `init`, `init-tablespace`, `verify`, `service-init`/`service-cleanup` (Windows Service host, `status.json`, идемпотентная инициализация с защитой от повторного `DROP TABLE`/миграции существующей БД, `SeedAdmin`, `SeedTablespace`, создание/запуск указанного LocalDB-экземпляра, создание каталога данных с нужными ACL при необходимости, логирование без паролей).
- `HB.Client.Tree`: модель `InstallationSettings`, `InstallationSettingsService` (чтение `%ProgramData%\SARAFF\HB 3.0\installation.json`, `--config`/env для тестов), приоритет CLI > файл > дефолты; разрешение пользовательского каталога данных: `dataDirectory` (корень `...\Data\Users`) + `<SID>` текущего пользователя (`WindowsIdentity.GetCurrent().User.Value`, для тестов — подменяемый провайдер SID; явный `--data-dir` — без добавления SID); использовать значения в `Program.cs` вместо жёстких констант, не ломая `--selftest`/`--demo`/`--currency`.
- `HB.Server`: `UseWindowsService`, привязка `Server:ListenUrls` (`UseUrls` с приоритетом `--urls`/`ASPNETCORE_URLS`), прогрев LocalDB `HomeBuhServer` при старте с ретраями, `DataDirectory` в конфигурации, файловый логгер в `ProgramData\logs`, `appsettings.Production.json`-контракт.
- `HB.Bootstrap/HbAdminService`: настраиваемый каталог данных для новых ТП (дефолт — прежний temp для тестов/dev).
- Тесты: приоритет источников конфигурации клиента, разрешение `dataDirectory\<SID>` и приоритет `--data-dir`, разбор хоста/порта/URL, валидация `Jwt:Key`/`Cors`/`ListenUrls`, идемпотентность `HB.Setup` на повторном запуске (не пересоздаёт таблицы и не теряет пользователя/ТП), создание ТП в настроенном каталоге, прогрев LocalDB/поведение при недоступном экземпляре.
- Проверка: `dotnet build HB.Migration.sln`, `dotnet test HB.Migration.sln`, `dotnet run --project src/HB.Client.Tree -- --selftest`; ручной запуск `HB.Server` как консоли и как службы от `NETWORK SERVICE` с экземпляром `HomeBuhServer`.

### Этап 1. Упаковка payload и скрипт сборки

- Публикации `win-x64` self-contained (Client, Server, Setup), сборка образа Web и `docker save`; структура `artifacts/payload/{client,server,web}`.
- `build/installer.ps1`: сборка всех артефактов, параметры версии/пропуска Web, проверка наличия выходов и запуск WiX-сборки.
- Проверка: скрипт создаёт payload и MSI; запуск `HB.Client.Tree.exe`/`HB.Server.exe` из распакованного payload на чистой машине/профиле; `HB.Setup verify --instance HomeBuhServer`.

### Этап 2. WiX MSI: features, UI, валидация, служба и конфигурация

- `installer/HomeBuh.Setup/HomeBuh.Setup.wixproj` + `Product.wxs`: компоненты `Client`, `Server`, `WebUI`, раскладка `Program Files`/`ProgramData`, ярлыки, локализации ru/en, `UpgradeCode`, `MajorUpgrade`, `ARPPRODUCTICON`, `ARPURLINFOABOUT`.
- Диалоги: компоненты (feature tree), транспорт/адрес сервера (radio in-proc/HTTP, host/port с валидацией и проверкой занятости порта, поля администратора), сводка, финиш; свойства `TRANSPORT`, `SERVER_HOST`, `SERVER_PORT`, `WEB_PORT`, `ADMIN_USER`, `ADMIN_PASSWORD`, `DATA_DIR`.
- Launch conditions / проверки предусловий: LocalDB (когда нужна), Docker (когда выбран Web UI), права администратора, ОС x64; проверка уже установленного локального сервера (службы/записи в реестре) для HTTP/localhost без компонента Server; проверка существующего `Jwt:Key` при обновлении.
- Запись `installation.json` (`dataDirectory` = корень `Data\Users`) и `appsettings.Production.json` (генерация JWT-ключа, CORS для Web UI, `ListenUrls` по loopback/non-loopback, `SystemConnectionString` на `HomeBuhServer`, `DataDirectory` = `Data\Service`), ACL на серверный конфиг (`NETWORK SERVICE`/`Administrators`/`SYSTEM`), ACL на `%ProgramData%\SARAFF\HB 3.0\Data` (наследование отключено), `Data\Service` (`NETWORK SERVICE` Modify), `Data\Users` (`Users` — Create Folders, `CREATOR OWNER` — Full на подпапки), `logs` (`NETWORK SERVICE` Modify), а также предварительное создание `Data\Users\<SID>` установившего пользователя.
- Регистрация службы `HomeBuhServer` (`ServiceInstall`/`ServiceConfig`, Account `NT AUTHORITY\NetworkService`, auto start, recovery), удаление службы при uninstall; старт службы после инициализации БД.
- Проверка: установка в каждой конфигурации из матрицы (интерактивно и `/qn`), проверка содержимого конфигов/ACL, откат при ошибке (например, занятый порт/неверный пароль), `msiexec /x` без потери данных; `msiexec /l*v` без ошибок custom actions.

### Этап 3. Постинсталляционные действия и Web UI

- Custom actions: установка временной одноразовой службы `HomeBuhInit` (`HB.Setup service-init`) под `NETWORK SERVICE` для инициализации экземпляра `HomeBuhServer` и БД в `ProgramData\Data\Service`, ожидание статуса и удаление временной службы/файлов; запуск и проверка `/api/health` службы `HomeBuhServer`; инициализация пользовательской LocalDB (`HB.Setup init --data-dir "%ProgramData%\SARAFF\HB 3.0\Data\Users\<SID>"`) impersonated только для Client+inproc; правило брандмауэра (SYSTEM); `docker load` + `docker compose up -d` + проверка `/healthz` (impersonated); ярлыки и открытие на финише.
- Скрипты `start-web.cmd`/`stop-web.cmd`, генерация compose с `HB_API_BASE_URL` и портом; обработка недоступности Docker (предупреждение + инструкция, без отката файлов).
- Проверка: клиент запускается в in-proc (пользовательская БД) и HTTP (localhost и пользовательский хост) из установки без аргументов; служба запускается до входа пользователя и отвечает `/api/health`; вход и работа с данными; Web UI открывается на `<WEB_PORT>`, вход работает, CORS preflight проходит; перезагрузка ОС — служба поднимается автоматически, БД готова, клиент подключается; перезапуск при сбое службы (recovery) работает.

### Этап 4. Обновление, удаление, документация и финальные проверки

- Сценарии upgrade (3.0.x → 3.0.y): остановка/запуск службы, сохранность `installation.json`/`Jwt:Key`/БД службы/пользовательской БД/CORS, без повторной инициализации; repair; удаление с сохранением данных и с опцией удаления данных/образа (одноразовая служба `HomeBuhCleanup`).
- Документация: `docs/adr/0037-installer.md` (WiX, свойства, матрица компонентов, служба `HomeBuhServer` от `NETWORK SERVICE` с LocalDB `HomeBuhServer`/файлами в `Data\Service`, in-proc LocalDB в `Data\Users\<SID>` с ACL по пользователям, раздельные БД in-proc и службы, формат конфигурации, ограничения); обновление `docs/PROJECT-OVERVIEW.md` (состав payload, команды сборки/проверки, ограничения).
- Проверка: `dotnet build HB.Migration.sln`, `dotnet test HB.Migration.sln`, `--selftest` (inproc и `--transport http --server http://localhost:5000`), Vitest `HB.Web`, `docker build/run hb-web:3.0`, ручной/автоматизированный smoke установки на чистом профиле Windows с LocalDB и Docker; проверка службы от `NETWORK SERVICE` (права, старт до входа, recovery); фиксация результата в ADR и проектной памяти.

## Проверка (итоговая)

- Юнит-тесты: чтение и приоритет `installation.json`/CLI, разрешение `dataDirectory\<SID>` (подменяемый SID) и приоритет явного `--data-dir`, разбор и валидация host/port/URL, `Server:ListenUrls`, идемпотентный `HB.Setup init` (повторный запуск не пересоздаёт таблицы и не теряет данные), каталог данных новых ТП, генерация конфигурации Web UI/`HB_API_BASE_URL`/CORS, прогрев LocalDB при старте сервера.
- Смоук-матрица установки (чистый профиль/VM): Client in-proc; Client HTTP localhost + Server; Client HTTP remote (без Server); Server only; Web UI + Server; все компоненты; тихая установка; upgrade; repair; uninstall (с сохранением и с удалением данных).
- Проверки после установки: `HB.Client.Tree.exe` без аргументов выбирает нужный транспорт; служба `HomeBuhServer` зарегистрирована от `NT AUTHORITY\NETWORK SERVICE`, запускается автоматически до входа и после перезагрузки, перезапускается при сбое; `http://<host>:<port>/api/health` → `ok`; вход под созданным администратором; in-proc клиент работает с пользовательской LocalDB, файлы — в `%ProgramData%\SARAFF\HB 3.0\Data\Users\<SID>` (ACL: только владелец + администраторы/SYSTEM; второй пользователь не видит чужие файлы и создаёт свою подпапку), служба — с `(localdb)\HomeBuhServer` и файлами в `Data\Service`; `/healthz` Web UI → 200 и успешный вход из браузера; правило брандмауэра и служба корректно удаляются; логи установки/службы без секретов.

## Риски и ограничения

- **LocalDB в служебном профиле**: служба работает от `NETWORK SERVICE`, экземпляр `(localdb)\HomeBuhServer` и его метаданные находятся в профиле `C:\Windows\ServiceProfiles\NetworkService`, файлы БД — явно в `%ProgramData%\SARAFF\HB 3.0\Data\Service` с ACL `NETWORK SERVICE` Modify. LocalDB не является серверным продуктом (нет удалённых подключений, ограниченная диагностика/резервное копирование); вариант рассчитан на локальный/домашний сервер. Для полноценного многопользовательского режима в будущем — SQL Server Express/полноценный SQL Server.
- **Раздельные БД in-proc и службы**: in-proc клиент работает с пользовательским экземпляром `MSSQLLocalDB`, файлы — в `%ProgramData%\SARAFF\HB 3.0\Data\Users\<SID>`; служба — с `HomeBuhServer` и файлами в `Data\Service`; данные между ними автоматически не разделяются (перенос — backup/restore/detach-attach или ETL; при переключении клиента c in-proc на HTTP он увидит БД службы). Другому пользователю для in-proc нужна отдельная инициализация (`HB.Setup init` с его `<SID>`): папку он создаёт без администратора, но БД и учётная запись администратора у каждого пользователя свои.
- **Каталог `Data\Users` для in-proc**: папка находится в общем `ProgramData`, но каждый пользователь получает только свою подпапку `<SID>` (ACL `CREATOR OWNER` Full + `Administrators`/`SYSTEM` Full); чужие подпапки недоступны. Пользователь может напрямую изменять/удалять свои файлы БД, поэтому бэкап «на горячую» копированием `.mdf` некорректен — нужен `BACKUP DATABASE` или остановка экземпляра; администратор может делать бэкап всех БД, но для подключения к пользовательскому экземпляру `MSSQLLocalDB` нужен контекст этого пользователя. При удалении удаляются только наши файлы в `Data\Users\<SID>` и `Data\Service`; общий экземпляр `MSSQLLocalDB` не удаляется. Наследование ACL на `Data` отключено, права задаются установщиком явно; `DATA_DIR` меняет корень, но структура `Service`/`Users\<SID>` сохраняется.
- **Инициализация под `NETWORK SERVICE`**: MSI custom actions не выполняются от имени службы, поэтому инициализация/очистка экземпляра службы идёт через одноразовую службу `HomeBuhInit`/`HomeBuhCleanup`; пароль администратора передаётся через временный файл с ACL только для `SYSTEM`/`Administrators`/`NETWORK SERVICE`, файл удаляется сразу после инициализации и не попадает в логи. Ошибка инициализации или прогрева LocalDB приводит к ошибке установки/остановке службы; recovery перезапускает службу, но не исправляет отсутствующий экземпляр LocalDB.
- **`SystemDbInitializer`/`DbMigrator` не идемпотентны**: повторный запуск уничтожает системные таблицы/падает на существующих таблицах ТП. `HB.Setup init` обязан проверять существование БД/таблиц и не вызывать скрипты повторно; это ключевой тест.
- **Docker Desktop и повышение прав**: контекст Docker может быть недоступен из elevated-процесса; при ошибке `docker` файлы Web UI остаются, пользователю выдаётся инструкция запустить `start-web.cmd`; откат установки из-за Docker не выполняется.
- **HTTP без TLS**: в v1 сервер слушает HTTP (в т.ч. `0.0.0.0` для пользовательского хоста); для сети/интернета требуется reverse-proxy с TLS — документируется, не блокируется.
- **Порт по умолчанию 5000**: может быть занят другим приложением; мастер проверяет занятость и позволяет изменить порт; dev-профиль `60438` остаётся только для разработки.
- **JWT-ключ в файле**: `appsettings.Production.json` содержит секрет; ACL ограничивает доступ (`NETWORK SERVICE`/`Administrators`/`SYSTEM`), ключ не логируется и не попадает в `installation.json`; при обновлении сохраняется, при удалении удаляется вместе с конфигом.
- **Версия/сборка**: payload self-contained увеличивает размер MSI и требует Docker/Node только на машине сборки; в репозиторий бинарные payload/образ не коммитятся (собираются скриптом в `artifacts/`).
