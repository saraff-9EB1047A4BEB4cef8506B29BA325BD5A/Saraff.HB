# HomeBuh 2.0 — обзор проекта и отчёт о миграции

Документ фиксирует подробные сведения о проекте «Домашняя бухгалтерия HB 2.0»:

- legacy-решение (технологии, структура, модель данных, компоненты);
- целевую архитектуру и выполненную миграцию;
- структуру БД «до» и «после»;
- состав нового решения и ключевые доменные соглашения;
- процедуру миграции и способы проверки.

Связанные материалы: `docs/adr/0001..0018` (журнал архитектурных решений).

---

## 0. Краткое резюме

| Параметр | Legacy | Целевое (миграция) |
|---|---|---|
| Версия | `2.0.0.<svn-revision>` | `3.0.0` |
| Стек | .NET Framework 2.0, WinForms, COM+ | .NET 8 (`net8.0` / `net8.0-windows`), Saraff.IoC |
| Сервер | COM+ `ServicedComponent`, `ApplicationActivation.Server` | in-proc (по умолчанию) + опциональный ASP.NET Core HTTP |
| СУБД | MS Access / Jet OLEDB (`.mdb`) | MSSQL LocalDB |
| ORM | ручные SQL-строки | linq2db |
| DI | COM+/фабрика `IHBFactory` | Saraff.IoC (root + nested per-session) |
| Администрирование | MMC 3.0 snap-in | ветка «Администрирование» в дереве-клиенте, HTTP admin API |
| Пароли | MD5 | PBKDF2 |
| Контроль версий | SVN | SVN (продолжен) |
| Решения | `HomeBuh_2.0.sln` (legacy) | `HB.Migration.sln` (новое, рядом; legacy не изменяется) |

Подход к миграции — **greenfield-strangler**: legacy-проекты не модифицируются, новое ядро строится рядом отдельными SDK-style проектами, функциональность переносится вертикальными срезами.

---

## 1. Legacy-решение «Домашняя бухгалтерия HB 2.0»

### 1.1 Общая характеристика

| Параметр | Значение |
|---|---|
| Назначение | Настольная домашняя бухгалтерия: расходы/доходы, валюты, депозиты, обязательства, отчёты |
| Автор/лицензия | SARAFF SOFTWARE, GNU GPL v3 |
| Стек | C#, .NET Framework 2.0, Windows Forms |
| Серверная модель | COM+ (`System.EnterpriseServices`, `ServicedComponent`), MMC 3.0 snap-in |
| СУБД | MS Access (`.mdb`, провайдер Jet/ACE OLEDB) |
| Версия | `2.0.0.<svn-revision>` |
| VCS | Subversion (`.svn/`) |

### 1.2 Структура решения (`HomeBuh_2.0.sln`, VS2010)

```
HomeBuh_2.0/
├── HB.ServerSideComponents/   # COM+ сервер (ядро)
├── HB.Client.Common/          # общие клиентские абстракции
├── HB.Client/                 # WinForms-приложение
├── HB.Management/             # оснастка MMC 3.0
├── HB.CurrencyRatesProvider/  # провайдеры курсов (RU/BY)
├── MyCurrencyRatesProvider/   # шаблон внешнего провайдера
├── HB.Ssc.Install/            # консольный инсталлятор ядра
├── HB.TestApp/                # консольный тестовый харнесс
├── HB.Database/               # DDL-скрипты и проект БД
├── HbInstall/                 # MSI-проекты (x86/x64)
├── HB.Help.shfbproj           # Sandcastle → Help/Documentation.chm
└── hb_proj.EAP / COMAdmin.dll / Setup_PostBuildEvent_x64.vbs
```

### 1.3 Компоненты legacy

**HB.ServerSideComponents (ядро, COM+):**

- `Connection/HBConnection.cs` — `ServicedComponent`, реализует `IHBConnection`/`IHBFactory`; два соединения: `_sys_connect` (системная БД `hb_dbms.mdb`) и `_app_connect` (текущее «табличное пространство»).
- Аутентификация по таблице `USERS`, членство в группе `ROOT` через `[AdministratorPrivileges]`.
- Предметные компоненты (пара «интерфейс + реализация»): `HBExpenses/IHBExpenses`, `HBProfits/IHBProfits`, `HBCurrency/IHBCurrency`, `HBDeposits/IHBDeposits`, `HBLiabilities/IHBLiabilities`.
- Безопасность (`Security/`): `HBUser`, `HBGroup`, `HBTablespace` и их коллекции; ACL в стиле Oracle (`SYSACL`, `SYSAUTHS`).
- Отчёты (`Reports/`): `IHBReporter`/`IHBReporterBase` (деревовидные), конкретные репортёры; OLAP: `IHBOlapReport*`, `HBOlapDeposits*`, `HBOlapExpensesReport`, `HBOlapProfitsReport`, `HBOlapRatioOfExpensesToProfits`, `HBOlapCurrencyRemainder`.
- Инсталляция: `HBInstaller.cs` (`RegistrationHelper`, identity `NT AUTHORITY\NetworkService`, ACL каталога данных, лог `C:\HB 2.0 install.log`).

**Факты о COM+ (по инвентаризации кода):**

| Фактура | Значение |
|---|---|
| `ServicedComponent` | 17 классов |
| `[Transaction(TransactionOption.NotSupported)]` | все 25 вхождений (распределённых транзакций нет) |
| `[Synchronization]` | 5 доменных компонентов (единственная реально используемая услуга COM+) |
| COM+-роли, `[ObjectPooling]`, `JustInTimeActivation`, очереди, события | не используются |
| `[AutoComplete(true)]` | ~30 методов |
| `ApplicationActivation(ActivationOption.Server)` | сервер вне процесса клиента — главная причина существования COM+ |
| `new HBConnection()` | `HB.Client/Forms/MainWindow.cs`, `HBSnapIn.cs`, `HB.Ssc.Install/Program.cs`, `HB.TestApp` |
| Пароли | MD5 (`HBUser.GetPasswHash`) |

Вывод: COM+ в legacy — тяжёлая обёртка ради выноса сервера из процесса и сериализации; транзакции, пулинг, роли и очереди не задействованы.

**Прочие проекты:**

- `HB.Client.Common` — базовые контролы (`HbControl`, `HbReportViewer`), контракты провайдеров курсов (`ICurrencyRatesProvider`, `CurrencyRatesProviderAttribute`).
- `HB.Client` — формы (`MainWindow`, `Login`, `Options`, `SelectTablespace`, `CheckUpdateForm`), вкладки (`HbCurrency`, `HbDeposit`, `HbExpenses`, `HbProfits`, `HbLiability`, `HbReport`), диалоги (`AddExpense`, `AddCurrencyOperation`, ...), типизированный `DataSet`, COM-интероп с Excel.
- `HB.Management` — MMC 3.0 snap-in: узлы «Базы данных», «Пользователи», «Группы», страницы свойств.
- `HB.CurrencyRatesProvider` — ЦБ РФ (`cbr.ru/DailyInfoWebServ/DailyInfo.asmx`) и НБ РБ (`nbrb.by/Services/ExRates.asmx`), БВФБ.
- `HB.Ssc.Install` — регистрация COM+, создание БД (`admin`/`00000000`, `work_database`).
- `HB.TestApp` — ручной консольный «playground» (не автотесты).

### 1.4 Модель данных legacy

**Системная БД `hb_dbms.mdb`:**

| Таблица | Колонки |
|---|---|
| `USERS` | `USER_ID` (COUNTER PK), `NAME` Text(30) UNIQUE, `TYPE` Integer (0=пользователь, 1=группа), `PASSW` Text(32) (MD5), `CTIME` DateTime |
| `SYSAUTHS` | `SYSAUTHS_ID` PK, `GRANTEE_ID` → USERS, `PRIVILEGE_ID` → USERS (группа) |
| `SYSACL` | `SYSACL_ID` PK, `USER_ID` → USERS, `TABLESPACE_ID` → TABLESPACES, `PERMISSION` YesNo |
| `TABLESPACES` | `TABLESPACE_ID` PK, `NAME` Text(30) UNIQUE, `DATAFILE` Text(255) UNIQUE |

Вьюхи: `ALL_USERS` (TYPE=0), `ALL_GROUPS` (TYPE=1), `DBA_ROLE_PRIVS` (GRANTEE → GRANTED_ROLE).

**Рабочая БД (отдельный `.mdb` на «табличное пространство»):**

| Таблица | Колонки |
|---|---|
| `accounts` | `account_id` COUNTER PK, `name_` Text(10) UNIQUE, `describe_` Text(50) UNIQUE, `is_group` YesNo (группа = `-1`, статья = `0`) |
| `transactions_log` | `log_id` COUNTER PK, `date_` DateTime, `debit` Text(10) → `accounts.name_`, `credit` Text(10) → `accounts.name_`, `sum_` Double, `count_` Double (количество) |
| `profits_of_deposits` | `log_id` PK, `date_`, `deposit_id` → `accounts.name_`, `currency_id` → `accounts.name_`, `sum_` Double |

Особенности legacy-модели:

- Проводки ссылаются на счёт **по имени** (`name_`), а не по идентификатору.
- «Табличное пространство» = отдельный файл `.mdb`.
- Есть check-констрейнты: `debit <> credit`, счета проводки не могут быть группами (`is_group = -1`).

### 1.5 Схема счетов и конвенция проводок (legacy)

Схема кодов (восстановлена по `transactions_log` и `accounts` в `hb_work.mdb`):

- `1` — базовая валюта (BYR), счёт-статья; `2` — группа «валюта»; `2.1` = USD, `2.2` = WMR, `2.3` = WMB.
- `20` — группа «расходы»; `20.10` — группа «продукты питания»; `20.10.x` — статьи расходов.
- `30.x` — счета, дебетуемые при поступлениях (доходы).

Конвенция проводок (подтверждена данными):

| Операция | Дебет | Кредит | Пример |
|---|---|---|---|
| Расход | валютный счёт `1` / `2.x` | статья расхода `20.x.x` | `debit=1, credit=20.10.73` |
| Доход | статья дохода `30.x` | валютный счёт `1` / `2.x` | `credit=1` (145 операций) |

Статистика: `debit='1'` — 3933; `credit LIKE '20.%'` — 3861; `debit LIKE '20.%'` — 0; `credit='1'` — 145.

**Модель остатка валюты (legacy):**

```
balance(валюта) = Σ(кредит валютных счетов этой валюты) − Σ(дебет валютных счетов этой валюты)
```

- расход (дебет валютного счёта) → остаток уменьшается;
- доход (кредит валютного счёта) → остаток увеличивается;
- обмен валюты — между валютными счетами (дебет BYR / кредит USD → BYR −, USD +).

### 1.6 Ограничения legacy

1. Не собирается в текущем окружении: доступен только .NET SDK 10, нет `msbuild.exe` и целевых пакетов .NET Framework.
2. Jet/Access + разрядность (отдельные UDL x86/x64, патч MSI 64-битным `InstallUtilLib.dll`).
3. Самописная модель доступа в Access; пароли — MD5.
4. Смешение слоёв в клиенте (COM+, типизированный `DataSet`, COM-интероп Excel).
5. Автотестов нет (`HB.TestApp` — ручные проверки).
6. Устаревшие платформы: .NET Framework 2.0, COM+, MMC, Sandcastle, MSI `vdproj`.

---

## 2. Целевая архитектура и подход к миграции

### 2.1 Выбранный вариант — «Вариант C» (гексагональная архитектура)

- Контракты вынесены в `HB.Contracts`; есть **две адаптерные реализации** одного порта: локальная (in-process) и удалённая (HTTP-клиент).
- По умолчанию клиент работает in-proc; HTTP-адаптер включается по конфигурации/транспорту.
- Хранилище — MSSQL LocalDB; ORM — linq2db; DI — Saraff.IoC.

### 2.2 Технологические решения (по ADR)

- **ADR-0003.** Greenfield-strangler; legacy не модифицируется. Политика TFM:
  - `HB.Contracts`, `HB.Abstracts`, `HB.Localization` — `netstandard2.0`;
  - `HB.Domain`, `HB.Application`, `HB.Infrastructure.*`, `HB.Bootstrap`, тесты — `net8.0`; `HB.Client.Tree` — `net10.0-windows` (ADR-0025);
  - исполняемые/тестовые проекты — `<RollForward>Major</RollForward>` (на машине только рантайм .NET 10);
  - дата в домене/контрактах — `DateTime` (совместимость с netstandard2.0).
- **Перехват Saraff.IoC (ADR-0029)**: пакет обновлён до 2.0.0, `IListener`/`[ProxyRequired]` работает; `HbListener` проверяет `[HbRequiresRole]` в сессионном контейнере и разворачивает `TargetInvocationException`. Проксированы сервисы Application и `IHbAdminService`; HTTP-гейт `role: root`, явные транзакции `IUnitOfWork` и синхронизация сохраняются (ADR-0003 в части отказа от перехвата уточнён).
- **ADR-0001** — конфигурация и lifetime Saraff.IoC (`IConfiguration`, `Component`, `HbBindServiceAttribute`, `HbServiceRequiredAttribute`).
- **ADR-0002** — LocalDB, мультиарендность, linq2db (`SqlServerVersion.v2025` + `Microsoft.Data.SqlClient`).
- **ADR-0004** — системный каталог и аутентификация (Subjects/GroupMemberships/Acl, PBKDF2).
- **ADR-0005** — отчёты (дерево + OLAP).
- **ADR-0006** — ETL из Access (`.mdb` → LocalDB).
- **ADR-0007** — WinForms-клиент.
- **ADR-0008** — HTTP-адаптер (ASP.NET Core).
- **ADR-0009** — JWT-аутентификация HTTP-адаптера.
- **ADR-0010** — дерево-клиент `HB.Client.Tree`.
- **ADR-0011** — восстановление домена (иерархия счетов, типы операций).
- **ADR-0012** — админ-ветка в дереве.
- **ADR-0013** — многоколоночное дерево и докинг вкладок (уточнён ADR-0024: докинг на `Saraff.DockPanelSuite` 4.0.0).
- **ADR-0014** — провайдеры курсов валют.
- **ADR-0015** — валюта, остатки и UX дерева.
- **ADR-0016** — остатки по HTTP и бэкфилл `CurrencyCode` в ETL.
- **ADR-0017** — вкладки, период и настройки провайдеров валют.
- **ADR-0018** — валютные настройки по провайдерам и иерархия операций.
- **ADR-0030** — «Свойства» ветвей дерева: управление типами (группами) сущностей на `dbo.Accounts` в отдельной вкладке, CRUD счетов с проверками ссылок и HTTP `PUT/DELETE /api/accounts/{id}`.
- **ADR-0031** — слияние наименований расходов и перемещение статей между группами в дереве свойств: `MergeExpenseArticlesAsync`, `MoveExpenseArticleAsync`, HTTP `POST /api/accounts/{id}/merge|move`.
- **ADR-0033** — смена собственного пароля пользователем: пункт «Файл → Изменить пароль…» в `TreeMainForm`, `IAuthenticationService.ChangePasswordAsync`, HTTP `POST /api/auth/change-password` с именем из JWT, `RemoteAuthenticationService`, обновление пароля в `HbTreeContext`.
- **ADR-0034** — усиление JWT и проверки табличного пространства: обязательный `Jwt:Key` без dev-fallback, access-токен 15 минут + refresh-токен, `stamp` по `PasswordHash`, перепроверка пользователя/ролей по БД на каждом запросе, политика `root` для `/api/admin`, `X-Hb-Tablespace` → 400/403 и каноническое имя табличного пространства.
- **ADR-0035** — тонкий веб-клиент `HB.Web`: React 19 + TypeScript + Vite + Ant Design (React-аналог NG-ZORRO), отдельный Docker-хостинг (nginx non-root, рантайм-конфигурация `HB_API_BASE_URL`/`config.js`, CSP), CORS-политика `hb-web` в `HB.Server`, JWT в памяти + refresh в `sessionStorage` с single-flight refresh, мультиязычность ru/en (i18next, `Accept-Language`, мгновенное переключение).
- **ADR-0036** — локализация (русский/английский): общий `HB.Localization` (`.resx`, нейтральный русский + `en`-саттелит), разделение языка UI (`CurrentUICulture`) и форматов ОС (`CurrentCulture`), меню «Вид → Язык» с применением после перезапуска и `--lang`, серверный middleware `Accept-Language`, `Accept-Language` в remote-запросах, локализованные подписи отчётов при стабильных `Path` и OLAP `Code`/`code`, бренд `HomeBuh` в английском UI.

### 2.3 Слои и зависимости нового решения

```mermaid
graph TD
    Contracts["HB.Contracts<br/>(DTO, порты, netstandard2.0)"]
    Abstracts["HB.Abstracts<br/>(атрибуты IoC, netstandard2.0)"]
    Domain["HB.Domain<br/>(сущности)"]
    Application["HB.Application<br/>(use-cases, сервисы)"]
    Data["HB.Infrastructure.Data<br/>(linq2db, репозитории)"]
    Reports["HB.Infrastructure.Reports<br/>(дерево, OLAP)"]
    Currency["HB.Infrastructure.Currency<br/>(ЦБ РФ, НБ РБ)"]
    Remote["HB.Infrastructure.Remote<br/>(HTTP-клиент)"]
    Bootstrap["HB.Bootstrap<br/>(DI, сессии, composition root)"]
    Server["HB.Server<br/>(ASP.NET Core Minimal API)"]
    Tree["HB.Client.Tree (WinForms дерево)"]
    Import["HB.Import (ETL)"]

    Application --> Contracts
    Application --> Domain
    Application --> Abstracts
    Data --> Application
    Data --> Domain
    Reports --> Contracts
    Reports --> Abstracts
    Currency --> Contracts
    Currency --> Abstracts
    Remote --> Contracts
    Remote --> Application
    Bootstrap --> Application
    Bootstrap --> Data
    Bootstrap --> Reports
    Bootstrap --> Currency
    Bootstrap --> Contracts
    Server --> Bootstrap
    Server --> Application
    Tree --> Bootstrap
    Tree --> Application
    Tree --> Data
    Tree --> Remote
    Tree --> Contracts
    Tree --> Domain
    Import --> Data
    Import --> Domain
```

Композиция (Saraff.IoC):

- Корневой `ServiceContainer` — синглтоны уровня приложения: `IAuthenticationService`, `ITablespaceService`, `IHbAdminService`, `ICurrencyProviderCatalog`, `ICurrencySettingsService`, репозитории системной БД, `IHbSessionFactory`.
- **Nested-контейнер на сессию** (`HbSessionFactory.OpenCore`): `IHbSessionContext`, `IHbDbConnection` (строка подключения табличного пространства), затем `nested.Load(...)` подгружает per-session сервисы из `HB.Application`, `HB.Infrastructure.Data`, `HB.Infrastructure.Reports`.
- Per-session регистрации объявляются атрибутами сборки `[assembly: HbBindService(...)]` (см. `HB.Application/Registrations.cs`, `HB.Infrastructure.Reports/Registrations.cs`).
- `HbSession`/`HbSessionFactory`: `Open` (аутентификация по паролю), `OpenTrusted` (после JWT), `Login` (список доступных табличных пространств), `GetSystemService`.

API `IHbSession` — единый порт: `object GetService(Type)`; generic-расширение `GetService<T>()` — в `HB.Bootstrap`.

---

## 3. Структура БД нового решения

ORM — linq2db; схема создаётся встроенными SQL-скриптами (`db/system/HB_System.sql`, `db/tenant/template.sql`), применяемыми через `SystemDbInitializer`/`DbMigrator`. База создаётся на LocalDB с явными путями `.mdf`/`.ldf`.

### 3.1 Системная БД `HB_System`

```mermaid
erDiagram
    Subjects ||--o{ GroupMemberships : "GroupId"
    Subjects ||--o{ GroupMemberships : "SubjectId"
    Subjects ||--o{ Acl : "SubjectId"
    Tablespaces ||--o{ Acl : "ObjectId"
```

`Acl` ссылается на `Subjects` и `Tablespaces` с `ON DELETE CASCADE`; пара `(SubjectId, ObjectId)`
уникальна.

| Таблица | Колонки |
|---|---|
| `Subjects` | `Id` int IDENTITY PK; `Name` nvarchar(128) UNIQUE; `Type` tinyint (0=пользователь, 1=группа); `Description` nvarchar(256); `PasswordHash` nvarchar(1024) |
| `Tablespaces` | `Id` int IDENTITY PK; `Name` nvarchar(128) UNIQUE; `ConnectionString` nvarchar(512) |
| `GroupMemberships` | `Id` PK; `GroupId` → Subjects; `SubjectId` → Subjects |
| `Acl` | `Id` PK; `SubjectId` → Subjects; `ObjectId` → Tablespaces; `Permissions` int (`!= 0` — доступ, `AclPermission.Use = 1`); UNIQUE (`SubjectId`, `ObjectId`) |

### 3.2 Рабочая БД (табличное пространство)

| Таблица | Колонки |
|---|---|
| `Accounts` | `Id` int IDENTITY PK; `Code` nvarchar(32) UNIQUE; `Name` nvarchar(256); `Description` nvarchar(256); `Kind` tinyint; `ParentAccountId` int NULL → Accounts; `Domain` tinyint (default 0); `CurrencyCode` nvarchar(8) NULL |
| `Transactions` | `Id` bigint IDENTITY PK; `Date` datetime2; `DebitAccountId` int → Accounts; `CreditAccountId` int → Accounts; `Amount` decimal(18,4); `Quantity` decimal(18,4); `Comment` nvarchar(256); `OperationKind` tinyint (default 0); `CounterpartyName` nvarchar(256) |
| `DepositProfits` | `Id` bigint PK; `Date` datetime2; `DepositAccountId` int → Accounts; `CurrencyAccountId` int → Accounts; `Amount` decimal(18,4) |

Отличия от legacy:

- Проводки ссылаются на счета **по идентификатору** (`Id`), а не по имени; имена больше не уникальный ключ.
- Введена иерархия счетов (`ParentAccountId`) и типизация (`Kind`, `Domain`, `CurrencyCode`).
- Введён тип операции (`OperationKind`) и контрагент (`CounterpartyName`) — вместо неявных соглашений.
- Хранение — SQL Server (decimal/datetime2/identity), а не Access (Double/DateTime/COUNTER).

Маппинг сущностей linq2db — `HB.Infrastructure.Data/Entities/*Record.cs` (`AccountRecord`, `TransactionRecord`, `DepositProfitRecord`, `SubjectRecord`, `GroupMembershipRecord`, `TablespaceRecord`, `AclRecord`).

---

## 4. Компоненты нового решения

### 4.1 `HB.Contracts` (`netstandard2.0`)

Порты, DTO и перечисления, без зависимостей от инфраструктуры: `IHbSession`, `IHbSessionFactory`, `IHbSessionContext`, `IHbServiceFactory`, `IHbReportProvider`, `IHbReporter`, `IHbOlapReport`, `IHbOlapReportProvider`, `ICurrencyRatesProvider`, `ICurrencyEntity`, `ICurrencyProviderCatalog`, `LoginInfo`, `CurrencyBalance`, `CurrencySettings`, `CurrencyRate`, `HbException`, `HbPrincipal`, `HbRequiresRoleAttribute`, DTO отчётов (`Dtos.cs`, `AdminDto.cs`), `Enums.cs` (`LiabilityOperation`, `HbOlapDetailLevel`, `HbOlapConsolidationFunction`).

### 4.2 `HB.Abstracts` (`netstandard2.0`)

Инфраструктура IoC-конфигурации: `HbBindServiceAttribute`, `HbContextBinder`, `HbServiceRequiredAttribute`, `HbProxyRequiredAttribute`, `IHbListener`, `HbInvocationResult`.

### 4.3 `HB.Domain` (`net8.0`)

Сущности и правила: `Account` (+`AccountKind`, `AccountDomain`), `Transaction` (+`OperationKind`), `Subject` (+`SubjectType`), `GroupMembership`, `AclEntry` (+`AclPermission`), `Tablespace`, `ExpenseAccountCodes` (генерация кода статьи `<group.Code>.<N>`). Валидация — статические `Validate(...)` (например, `Amount > 0`, `DebitAccountId <> CreditAccountId`).

### 4.4 `HB.Application` (`net8.0`)

Use-cases и сервисы (per-session, регистрируются через `[assembly: HbBindService]`):

- `AccountsService` (`IAccountsService`) — чтение/создание/обновление/удаление счетов, слияние статей расходов (`MergeExpenseArticlesAsync`: атомарное переназначение `Transactions.CreditAccountId` и удаление источника) и перемещение статьи между группами (`MoveExpenseArticleAsync`: смена `ParentAccountId` и перегенерация `Code`), уведомления `Accounts`/`Transactions`.
- `TransactionsService` (`ITransactionsService`) — чтение/добавление/изменение/удаление проводок.
- `CurrencyBalanceService` (`ICurrencyBalanceService`) — остатки по **валютным счетам**: `Σ(credit) − Σ(debit)` по каждому валютному счёту (`Domain == Currency`), с фильтром по дате.
- `BaseCurrencyService` (`IBaseCurrencyService`) — активная базовая валюта: последний субсчёт счёта `1` по **естественному** порядку кодов (`NaturalCodeComparer`).
- `AuthenticationService` (`IAuthenticationService`) — вход и смена собственного пароля (`ChangePasswordAsync`: проверка текущего пароля и обновление PBKDF2-хеша), `TablespaceService`, `PrincipalPermissionService`, `Pbkdf2PasswordHasher`, `HbDataChangeNotifier`.
- Репозиторные порты: `IAccountsRepository`, `ITransactionsRepository`, `ISubjectRepository`, `IGroupMembershipRepository`, `ITablespaceRepository`, `IAclRepository`, `IUnitOfWork`.

### 4.5 `HB.Infrastructure.Data` (`net8.0`)

- `HbDbConnection` (`IHbDbConnection`) — обёртка linq2db (`SqlServerTools.GetDataProvider(SqlServerVersion.v2025, SqlServerProvider.MicrosoftDataSqlClient)`).
- `Linq2DbUnitOfWork`, `Linq2DbTransactionScope`.
- Репозитории: `AccountsRepository`, `TransactionsRepository`, `SubjectRepository`, `GroupMembershipRepository`, `TablespaceRepository`, `AclRepository`.
- Миграции: `SystemDbInitializer` (системная БД + seed `root`/пользователя), `DbMigrator` (рабочая БД из `template.sql`).
- Сущности linq2db: `*Record.cs`.

### 4.6 `HB.Infrastructure.Reports` (`net8.0`)

`TransactionsReportProvider` реализует оба порта — `IHbReportProvider` (дерево отчёта) и `IHbOlapReportProvider` (`TransactionsOlapReport`): группировки по месяцам/статьям, DTO `OlapRowDto`.

### 4.7 `HB.Infrastructure.Currency` (`net8.0`)

`CurrencyProviderCatalog` (список провайдеров), `CbrRatesProvider` (ЦБ РФ), `NbrbRatesProvider` (НБ РБ), `CurrencySettingsService` (включение/отключение провайдеров и валют).

### 4.8 `HB.Infrastructure.Remote` (`net8.0`)

HTTP-адаптеры тех же портов: `HbRemoteSessionFactory` + `RemoteAccountsService`, `RemoteTransactionsService`, `RemoteCurrencyBalanceService`, `RemoteBaseCurrencyService`, `RemoteReportProvider`, `RemoteOlapReportProvider`, `RemoteAdminService`, `RemoteAuthenticationService`, `RemoteClientBase`; `HbTokenProvider` хранит пару access/refresh в памяти и при `401` однократно обновляет токен через `/api/auth/refresh` и повторяет запрос (ADR-0034).

### 4.9 `HB.Bootstrap` (`net8.0`)

Composition root и сессии: `HbBootstrap.CreateSessionFactory`, `HbSessionFactory`, `HbSession`, `HbSessionContext`, `HbIoCConfiguration`, `HbListener`, `HbAdminService`, `HbSystemConnectionStringProvider`, `HbSessionExtensions`, `HbProductInfo`. Перехват `IListener`: ролевая авторизация `[HbRequiresRole]` в сессиях и разворачивание `TargetInvocationException` (ADR-0029).

### 4.10 `HB.Server` (`net8.0`, ASP.NET Core Minimal API)

JWT-аутентификация (`JwtOptions`, `JwtTokenService`), эндпоинты:

- `/api/health`, `/api/auth/login` (возвращает `{ token, refreshToken, roles, tablespaces }`), `/api/auth/refresh`, `/api/auth/change-password` (аутентифицированный пользователь меняет свой пароль; имя из JWT; возвращает новую пару токенов);
- `/api/accounts` (GET/POST), `/api/accounts/{id}` (GET/PUT/DELETE), `/api/accounts/{id}/merge` и `/api/accounts/{id}/move` (POST);
- `/api/transactions` (GET/POST), `/api/transactions/{id}` (PUT/DELETE);
- `/api/report`, `/api/olap`;
- `/api/balances`, `/api/base-currency`;
- `/api/admin/*` (users, groups, memberships, tablespaces, acl — только роль `root`; членство: `GET/POST /api/admin/memberships`, `DELETE /api/admin/memberships/{id}`; ACL: `GET/POST /api/admin/acl`, `DELETE /api/admin/acl/{id}`).

Табличное пространство передаётся заголовком `X-Hb-Tablespace` (обязателен один непустой заголовок, иначе `400`; недоступное/несуществующее ТП — `403`); сервер открывает `OpenTrusted`-сессию под именем из JWT и с каноническим именем ТП. `Jwt:Key` обязателен (минимум 32 байта; env `Jwt__Key`, user-secrets `homebuh-server` или аргументы), access-токен живёт 15 минут, refresh — 7 дней; `OnTokenValidated` перечитывает пользователя и роли из БД и сверяет `stamp` по `PasswordHash`, поэтому смена/сброс пароля, удаление пользователя и изменение членства действуют сразу; `/api/admin/*` закрыт политикой `root` (`RequireRole("root")`).

### 4.11 `HB.Client.Tree` (`net10.0-windows`, WinForms)

- `HB.Client.Tree` — дерево-клиент (ADR-0010/0013/0024/0025), продуктовая версия — **3.0** (ADR-0022): модель узлов, команды, контекстные меню, докинг на `Saraff.DockPanelSuite` 4.0.0 (`DockPanel` + `TreeDockContent`), светлая/тёмная/системная тема, демо-сидер и headless `--selftest`/`--currency`. Заголовки окон и метаданные сборки берутся из `HbProductInfo` (`HB.Bootstrap`).

Основные элементы `HB.Client.Tree`:

| Файл | Назначение |
|---|---|
| `ComponentModel/HbTreeNode.cs` | базовый узел (`Name`, `Value`, `Comment`, `ImageKey`, `Commands`, `GetChildren`) |
| `ComponentModel/HbTreeNodeCommand.cs` | базовый класс команды (`Name`, `ImageKey`, `Items`, `Invoke(tree, node)`) |
| `ComponentModel/TreeContracts.cs` | `IHbTreeNode`, `IHbTree`, `IHbTreeContext`, `HbTreeContext`, реестр сессий |
| `ComponentModel/HbImageProvider.cs` | `HbIcons` (ключи) и генерация иконок 16×16 (отдельные цвета для светлой/тёмной темы) |
| `Nodes/Nodes.cs` | узлы дерева (см. ниже) |
| `Commands/Commands.cs`, `Commands/AdminCommands.cs` | команды (обновить, период, добавить/редактировать/удалить расход, добавить группу, админ-операции, базовая валюта) |
| `Nodes/AccountPropertiesNodes.cs`, `Commands/AccountPropertiesCommands.cs`, `CurrencyPropertyDialog.cs`, `ExpensePropertyDialogs.cs` | пункт «Свойства» у пяти ветвей: дерево управления группами/типами сущностей в отдельной вкладке (ADR-0030); для расходов — слияние статей и перемещение между группами (ADR-0031) |
| `HbTreeControl.cs` | `ListView`-дерево (3 колонки, owner-draw, tooltip, контекстные меню, подписка на изменения, палитра темы) |
| `TreeMainForm.cs` | главное окно: `DockPanel` с темой `VS2026LightTheme`/`VS2026DarkTheme`, меню «Файл → Изменить пароль…» и «Вид → Тема», пересборка докинга при смене темы |
| `Theming/HbThemePreference.cs`, `HbThemePalette.cs`, `HbThemeManager.cs` | модель темы (System/Light/Dark), палитра Light/Dark, применение `Application.SetColorMode` и выбор темы DockPanelSuite |
| `Theming/UiSettings.cs`, `UiSettingsService.cs` | клиентские настройки `%APPDATA%\SARAFF\HB 3.0\ui-settings.json` (выбранная тема) |
| `HbDockService.cs` | открывает узел в документ-панели `DockPanel` (`IHbDockService`) |
| `TreeDockContent.cs` | `DockContent`-обёртка над `HbTreeControl` (корень без закрытия, дочерние панели с полным докингом) |
| `AddExpenseForm.cs` | форма расхода (Дата/Группа/Наименование/Сумма/Валюта; ОК/Отмена/Ещё; поиск по группам; режим редактирования существующего расхода) |
| `HbAmountInput.cs`, `HbAmountExpression.cs`, `HbNumber.cs` | разбор и вычисление простых арифметических выражений в полях сумм (`TryEvaluateAmount`), нормализация выражения по `Leave` (`HbAmountInput.Attach`/`Normalize`) |
| `ChangePasswordDialog.cs` | диалог «Изменить пароль» (текущий/новый пароль, подтверждение; ADR-0033) |
| `Dialogs.cs` | диалоги периода и ввода текста/пароля |
| `MembershipDialog.cs` | диалог выбора группы/участника для управления членством в группах |
| `DemoSeeder.cs` | демо-данные и `--selftest` |
| `Program.cs` | точка входа, режимы `--demo`/`--selftest`/`--currency`/`--transport http`, `--theme system|light|dark` и применение темы до создания форм |

### 4.12 `HB.Import` (`net8.0`) — ETL

Консольный мигратор Access → LocalDB: `AccessReader` (ACE OLEDB 12.0), `LegacyModels`, `Program`.

### 4.13 `HB.Web` (React 19 + TypeScript + Vite + Ant Design) — тонкий веб-клиент

Отдельный Node-проект `src/HB.Web/` (не входит в `HB.Migration.sln`), работающий с `HB.Server` по HTTP (ADR-0035):
- `api/` — `types.ts` (camelCase + числовые enum, `OlapResultDto.code`), `labels.ts` (ключи i18n для enum), `tokenStore.ts`, `http.ts` (`Authorization`, `X-Hb-Tablespace` только для данных, `Accept-Language`, single-flight refresh и повтор на `401`, без разлогина на доменный `401`), `endpoints.ts`, `errors.ts`;
- `i18n/` — `i18next` + `react-i18next`, ресурсы `ru.json`/`en.json` (паритет ключей и подстановок), `hb.lang` (`system|ru|en`), мгновенное переключение (antd locale, dayjs, `html lang`, `title`), серверные подписи перезапрашиваются при смене языка;
- `auth/`, `app/`, `components/`, `pages/` — вход/выбор ТП, оболочка с выбором ТП/языка/темы, расходы/доходы, операции, счета (CRUD, merge/move), валюта/остатки, отчёты, OLAP (по `code`), администрирование (`root`), смена пароля, ленивые маршруты; поля сумм в формах операций принимают числа и простые арифметические выражения (`components/AmountExpressionInput.tsx`, `utils/amountExpression.ts`);
- отдельный хостинг: `Dockerfile` (node LTS → `nginxinc/nginx-unprivileged`, порт 8080), `nginx/default.conf.template` (SPA-fallback, кэш, `/healthz`), `docker/40-hb-config.sh` (генерация `config.js` и CSP `connect-src` из `HB_API_BASE_URL`), `docker-compose.yml`; `HB.Server` статику не раздаёт, добавлена только CORS-политика `hb-web` (`CorsOptions`, `Cors:AllowedOrigins`);
- скрипты `scripts/run-vite.mjs` обходят ограничение Vite на путь с `#` (на Windows — `subst` + `resolve.preserveSymlinks`).

---

## 5. Домен и соглашения (новое решение)

### 5.1 Иерархия и типы счетов

- `Account.Kind` (`AccountKind`): `Group` / `Article`.
- `Account.Domain` (`AccountDomain`): `None`, `Currency`, `Expense`, `Profit`, `Deposit`, `Liability`.
- `Account.ParentAccountId` — иерархия; `Account.CurrencyCode` — валюта валютного счёта (у статей расхода/дохода не задаётся).
- Базовая валюта: счёт `Code = "1"` (группа) + субсчета `1.1`, `1.2`, … (каждый со своим `CurrencyCode`); **активная** — последняя по естественному порядку кодов.

### 5.2 Типы операций (`OperationKind`)

`None` (обычный расход/доход), `Purchase`, `Sale`, `Conversion` (конверсия иностранных валют, `2.x → 2.x`), `Denomination` (обмен старых базовых денег на новые, `1.x → 1.x`, ADR-0028), `DepositTopUp`, `DepositInterest`, `DepositWithdrawal`, `Payable`, `PayableRepayment`, `Receivable`, `ReceivableRepayment`.

### 5.3 Конвенция проводок (восстановлена по legacy)

| Операция | Дебет | Кредит |
|---|---|---|
| Расход | валютный счёт (`1.x` — базовая, `2.x` — иностранная) | статья расхода (`20.x.x`) |
| Доход | статья дохода | валютный счёт (`1.x`/`2.x`) |
| Покупка валюты | валютный счёт базовой валюты | валютный счёт иностранной валюты |
| Продажа валюты | валютный счёт иностранной валюты | валютный счёт базовой валюты |
| Деноминация (1.x → 1.x) | валютный счёт старой базовой валюты (1.x) | валютный счёт новой базовой валюты (1.x) |
| Депозит/обязательства | нейтральный счёт (касса/расчётный) | по правилу операции |

Для `Purchase`, `Conversion` и `Denomination` `Amount` — списанная сумма, `Quantity` — зачисленная; для `Sale` наоборот. Для `Denomination` оба счёта — субсчета `1.x` с разными `CurrencyCode`, пара в форме фиксируется как предыдущий → активный и заблокирована; в отчёте «Валюта» есть ветка «Деноминация» («Отдано»/«Получено»), не входящая в «Покупку»/«Продажу».

Остаток валюты считается по **валютным счетам** (не по статьям):

```
balance(валюта) = Σ кредит валютных счетов этой валюты − Σ дебет валютных счетов этой валюты
```

Это реализовано в `CurrencyBalanceService`; статьи валюту не хранят.

### 5.4 Значения узлов дерева

- Узлы месяца/даты значения не показывают.
- Лист операции показывает сумму с кодом валюты (`200 BYN`), валюту берут у валютного счёта соответствующей стороны (для расхода — дебет).
- Узел «Остатки» — по каждому ненулевому остатку (`Name` = код валюты, `Value` = остаток), активная базовая валюта — первой.

### 5.5 Ветка «Администрирование»

Пользователи, группы, табличные пространства (включая команду «Удалить» на узлах ТП — в верхней ветке только для `root` и в админ-ветке; удаляет запись каталога, ACL и физическую БД, ADR-0032), ACL (просмотр, «Выдать доступ…» и «Отозвать доступ» для пользователя/группы и ТП, ADR-0026), провайдеры валют и «Базовая валюта» (субсчета `1.x`; команда «Установить новую базовую валюту» создаёт новый субсчёт `1.N` с вводимым кодом и кодом валюты — модель деноминации).

### 5.6 Команда «Добавить расход»

Доступна на `Расходы`, узлах месяца и даты. Форма: Дата / Вид расхода / Название расхода / Затраты / Валюта; кнопки ОК / Отмена / Ещё. В списке «Вид расхода» отображаются только группы расходов с кодом `20.xx` (корневой счёт `20` скрыт); в режиме правки группа существующей проводки сохраняется в списке принудительно. Новые группы создаются с кодом `20.N` под счетом `20`. Поле «Затраты» принимает число или простое арифметическое выражение (`+`, `-`, `*`, `/`, скобки). Та же возможность реализована в формах доходов (`AddProfitForm`), валютных операций (`CurrencyOperationForm`, оба поля сумм), депозитов (`DepositOperationForm`) и обязательств (`LiabilityOperationForm`), а также в веб-клиенте (`AmountExpressionInput`/`parseAmountExpression` в формах расходов, доходов, валюты, депозитов и обязательств). Перечень названий ограничен выбранным видом расхода (autocomplete в пределах вида); быстрый сквозной поиск названия по видам `20.xx` — кнопка «Найти…» / `Ctrl+F` (диалог с read-only «Фильтром» и вводом в поле «Наименование», выбор переключает вид и подставляет название). Кнопки ОК/Ещё активны только при выбранном виде расхода, непустом названии и положительной сумме. «Ещё» сохраняет проводку, очищает «Затраты» и переводит фокус на «Название расхода», оставляя форму открытой (save-and-continue); ОК сохраняет и закрывает. Дата предзаполняется: Расходы → сегодня, месяц → последний день месяца, дата → дата узла. Сохранение ищет статью в выбранном виде (создаёт при необходимости) и проводку: **дебет = валютный счёт выбранной валюты, кредит = статья расхода**, `OperationKind = None`, `Quantity = 1`.

### 5.7 Команды «Редактировать расход» и «Удалить расход»

Доступны на листовом узле расхода (`OperationNode`, только `OperationKind.None` с кредитом-статьёй `AccountDomain.Expense`). «Редактировать расход…» открывает ту же форму в режиме правки (предзаполнены дата/вид/название/сумма/валюта, кнопка «Ещё» скрыта); сохранение вызывает `UpdateTransactionAsync`, сохраняя `OperationKind`/`Quantity`. «Удалить расход…» запрашивает подтверждение и вызывает `DeleteTransactionAsync`. Обе команды после успеха обновляют ветку «Расходы» (узлы месяца/даты кэшируют снимок), изменения поддерживаются и через HTTP-адаптер.

---

## 6. Как выполнялась миграция

### 6.1 Подход

- **Greenfield-strangler.** Legacy не модифицируется; новое ядро — новые SDK-style проекты рядом; `HomeBuh_2.0.sln` (legacy) и `HB.Migration.sln` (новое) сосуществуют.
- **ADR-ориентированность.** Каждый значимый выбор зафиксирован в `docs/adr/0001..0018`.
- **Вертикальные срезы.** Функциональность переносится порциями, каждая порция собирается и проверяется.

### 6.2 Фазы

**Фаза 0 — контракты.**
Выделены `HB.Contracts` и `HB.Abstracts`; перенесены порты (`IHb*`), DTO, `HbException`; убраны COM-атрибуты (`Guid`, `ComVisible`, `InterfaceIsIDispatch`). Спайки Saraff.IoC + LocalDB + linq2db (ADR-0001, ADR-0002).

**Фаза 1 — снятие COM+.**
`ServicedComponent` заменены обычными классами; добавлен DI и composition root (`HB.Bootstrap`); хостинг in-proc. Клиент работает без регистрации COM+.

**Фаза 2 — данные.**
Введены репозитории и linq2db; реализован ETL Access → LocalDB (`HB.Import`); MD5 заменён на PBKDF2.

**Фаза 3 — отчёты и плагины валют.**
Отчёты (дерево + OLAP) и провайдеры валют (ЦБ РФ, НБ РБ) вынесены в отдельные инфраструктурные проекты; настройки провайдеров вынесены в `CurrencySettings`.

**Фаза 4 — сервер (опционально).**
Application-слой обёрнут в ASP.NET Core Minimal API (`HB.Server`, JWT); в клиенте добавлен HTTP-адаптер (`HB.Infrastructure.Remote`), выбираемый по транспорту.

### 6.3 ETL из Access (`HB.Import`)

Источники:

- системная БД `HB.ServerSideComponents/Data/hb_dbms.mdb` → таблицы `USERS`, `SYSAUTHS`;
- рабочая БД `hb_work.mdb` → `accounts`, `transactions_log`, `profits_of_deposits`.

Порядок:

1. `SystemDbInitializer.Initialize()` создаёт `HB_System`; `SeedAdmin` создаёт `root` и пользователя.
2. `USERS` → `Subjects` (Type 0/1); `SYSAUTHS` → `GroupMemberships` (с пересчётом id). MD5-пароли **не переносятся** (выводится предупреждение «password reset is required»).
3. `DbMigrator.Migrate()` создаёт рабочую БД из `template.sql`.
4. `accounts` → `Accounts` (с `Kind` по `is_group`, `CurrencyCode` по эвристике `ResolveCurrencyCode`);
5. `transactions_log` → `Transactions` (проводки по имени → id; несопоставленные пропускаются со счётчиком);
6. `profits_of_deposits` → `DepositProfits`;
7. регистрируется табличное пространство (`Tablespaces`) со строкой подключения;
8. выводится сводка ETL и контрольные счётчики.

Эвристика `CurrencyCode`: `1.x` → `BYR`; `2.x` → ISO-код по трёхбуквенному имени или словарю названий (`Доллар США` → `USD`, `Евро` → `EUR`, и т. д.); статьи/группы доходов/расходов → `BYR` по умолчанию. Позже (ADR-0016) добавлен бэкфилл `CurrencyCode`.

### 6.4 Постмиграционные уточнения (после основных фаз)

Выполнены отдельными срезами и зафиксированы в ADR-0017/0018 и последующих изменениях:

- вкладки фиксированной ширины, исправление tooltip в дереве (индекс колонки, анти-мигание, учёт иконки);
- валюта НБ РБ — устойчивый разбор `Cur_DateEnd`;
- валюты отображаются прямо в узле провайдера, «Включить/Отключить все» — на провайдере;
- переход модели остатков на **валютные счета** + приведение демо-сидера к legacy-конвенции;
- узлы месяца/даты без значения; значение листа с кодом валюты;
- команда и форма «Добавить расход»;
- узел «Базовая валюта» и создание субсчёта `1.N`.

---

## 7. Проверка и текущий статус

Команды проверки:

```
dotnet build HB.Migration.sln
dotnet test  HB.Migration.sln
dotnet run --project src/HB.Client.Tree --no-build -- --selftest
dotnet run --project src/HB.Client.Tree --no-build -- --selftest --lang en
dotnet run --project src/HB.Client.Tree --no-build -- --currency

cd src/HB.Web
npm ci
npm run lint
npm run typecheck
npm run test
npm run build
cd ../..
docker build -t hb-web:3.0 src/HB.Web
powershell -ExecutionPolicy Bypass -File build/installer.ps1
```

Результат на момент фиксации:

- сборка `HB.Migration.sln` — 0 ошибок (предупреждения NU1902/NU1903 по транзитивному `System.Security.Cryptography.Pkcs`); `HB.Web` собирается отдельно (`tsc --noEmit && vite build`, 0 ошибок); инсталлятор собирается `build/installer.ps1` (WiX v6, `artifacts/HomeBuh-3.0.0-x64.msi`);
- тесты — 268 из 268:
  - `HB.Infrastructure.Data.Tests` — 5 тестов (`AccountsAndTransactions_RoundTrip`, `Transactions_UpdateAndDelete`, `Accounts_UpdateDeleteAndReferenceCheck`, `Accounts_UsageAndMergeReassignsCredits`, `Accounts_MergeRollsBackWhenDeleteFails`);
  - `HB.Localization.Tests` — 51 тест (паритет ключей и подстановок `.resx`, загрузка `en`-саттелита, разрешение `System`/`ru`/`en`, разбор `Accept-Language`, `TryParse`, неизменность `CurrentCulture` при `Apply`, `HbText.Get/Format`);
  - `HB.Bootstrap.Tests` — 30 тестов (открытие сессии, отчёты, неверный пароль, ACL grant/revoke, членство в группах и циклы, группы, очистка при удалении субъекта, валидация, CRUD счетов, слияние/перемещение статей расходов, удаление табличных пространств, смена пароля, локализация ошибок/отчётов/OLAP, каталог данных ТП);
  - `HB.Server.Tests` — 60 тестов (HTTP-адаптер, админ-операции, членство и ACL по HTTP, редактирование/удаление, гейт `root`, CRUD счетов и merge/move по HTTP, удаление табличных пространств, смена пароля по HTTP, коды 400/403 для `X-Hb-Tablespace`, refresh-токен и истечение access-токена, отзыв токенов при смене пароля/удалении пользователя/снятии роли, обязательный `Jwt:Key`, локализация по `Accept-Language`, стабильный OLAP `code`, 8 тестов CORS: preflight/разрешённый и запрещённый origin/пустой список/fail-fast, `ServerOptions`/`ListenUrls`, извлечение имени LocalDB, `BackupOptions`/`ServerBackup`);
  - `HB.Client.Tree.Tests` — 89 тестов (настройки темы и языка, палитра/иконки, переключение темы и пересборка докинга, создание форм в тёмной теме, узлы ACL и членства, диалоги, деревья «Свойств», команды/диалоги слияния и перемещения расходов, диалог смены пароля и обновление `HbTreeContext`, английские строки/формы/команды, форматы по культуре ОС, вёрстка английских форм, выбор языка с перезапуском, `installation.json`, секция `backup` и приоритет CLI);
  - `HB.Setup.Tests` — 31 модульный + 2 интеграционных теста (`configure`/`configure-server`/`configure-web`, сохранение `Jwt:Key` и секций `backup`/`Backup`, CORS/ListenUrls, compose/скрипты Web UI, отказ очистки `MSSQLLocalDB`, манифест/SHA-256/защита архива и записей, санитизация секретов, retention, расписание, `configure-backup` с пустым/сохраняемым каталогом, `backup`/`verify-backup`/`restore` и проверка scope/`RestoreInstallationJson` на изолированном экземпляре LocalDB);
  - `HB.Web` (Vitest) — 25 тестов (паритет ключей/подстановок ru/en и бренд, резолвер языка `system|ru|en`, мгновенное переключение и `hb.lang`, `http.ts`: заголовки `Authorization`/`X-Hb-Tablespace`/`Accept-Language`, single-flight refresh и повтор, отсутствие разлогина на доменный 401, локализованные fallback-ошибки; `tokenStore`/JWT; `nextArticleCode`; форматирование по региональным настройкам браузера независимо от языка UI);
  - Docker-смоук `hb-web:3.0`: `/healthz` → 200, `/config.js` из `HB_API_BASE_URL`, CSP `connect-src` с origin API, deep-link `/reports` и `immutable`-кэш ассетов; ручной Playwright-прогон против `HB.Server` (вход, выбор ТП, добавление расхода с новой статьёй, ru↔en, OLAP `code=expenses`, админка, тёмная тема);
- `--selftest`:

```
SELFTEST acl: OK
SELFTEST membership: OK
SELFTEST tablespace delete: OK
SELFTEST change password: OK
SELFTEST deposit: OK
SELFTEST liability: OK
SELFTEST denomination: OK
SELFTEST account properties: OK
SELFTEST expense merge/move: OK
SELFTEST edit/delete: True
SELFTEST localization: OK
SELFTEST OK: tablespaces=1, expenses=3, profits=1, currency=2, deposits=2, liabilities=2,
reports=5, olap=7, balances=1, activeBase=BYN,
admin: users=1, groups=1, tablespaces=1, acl=0, isRoot=True (transport=inproc)
```

Состав решения `Saraff.HB.sln` (21 проект; `HB.Web` — отдельный Node-проект вне решения):

```
src/HB.Contracts, src/HB.Abstracts, src/HB.Localization, src/HB.Domain, src/HB.Application,
src/HB.Infrastructure.Data, src/HB.Infrastructure.Reports, src/HB.Infrastructure.Currency,
src/HB.Infrastructure.Remote, src/HB.Bootstrap, src/HB.Backup, src/HB.Server,
src/HB.Client.Tree, src/HB.Import, src/HB.Setup,
tests/HB.Infrastructure.Data.Tests, tests/HB.Localization.Tests, tests/HB.Bootstrap.Tests,
tests/HB.Server.Tests, tests/HB.Client.Tree.Tests, tests/HB.Setup.Tests
```

Инсталлятор (ADR-0037): `installer/HomeBuh.Setup` (WiX Toolset v6, `HomeBuh-3.0-x64.msi`) собирается скриптом `build/installer.ps1`; `msiexec`-свойства `TRANSPORT`, `SERVER_HOST`, `SERVER_PORT`, `WEB_PORT`, `ADMIN_USER`, `ADMIN_PASSWORD`, `BACKUP_DIR`, `BACKUP_TIME`, `BACKUP_KEEP`, `ADDLOCAL`, `REMOVE_DATA`. Служба `HBSvc` (отображаемое имя `HB 3.0 Service`) работает от `NETWORK SERVICE` с LocalDB-экземпляром `HomeBuhServer` (файлы в `%ProgramData%\SARAFF\HB 3.0\Data\Service`); in-proc клиент хранит БД в `Data\Users\<SID>` (раздельные БД).

Резервное копирование (ADR-0038): библиотека `src/HB.Backup` выполняет `BACKUP DATABASE ... WITH COPY_ONLY, CHECKSUM` и `RESTORE VERIFYONLY`, упаковывает `databases/*.bak`, `installation.json`, санитизированный `appsettings.Production.json` и `manifest.json` (SHA-256) в `HB-backup-<scope>-<yyyyMMdd-HHmmss>.zip`; проверка и распаковка идут одним проходом с отклонением записей не из манифеста и имён БД не `HB_*`; `HB.Setup` — команды `configure-backup`, `backup`, `verify-backup`, `restore`, `service-backup`, `service-restore`, пользовательские архивы в `<backup-dir>\users\<SID>`, `installation.json` восстанавливается только для `service`; `HB.Server` — секция `Backup`, `BackupScheduler`, фоновый `ManualBackupRunner`, `POST /api/admin/backup` (202/409), `GET /api/admin/backup` и `GET /api/admin/backups`; `HB.Client.Tree` — фоновый бэкап in-proc при запуске (не более одного архива в сутки).

---

## 8. Ограничения и дальнейшие шаги

- Ручные GUI-проверки (форма расхода, контекстные меню, узел «Базовая валюта», докинг) автоматически не покрываются `--selftest`.
- Тёмная тема `HB.Client.Tree` (ADR-0025): стандартный `MessageBox` остаётся системным; в режиме «Как в системе» смена темы ОС применяется при следующем запуске/переключении; legacy остаётся светлым.
- HTTP-адаптер: серверные изменения не push-уведомляют клиент — обновление по команде/опросу (отдельный этап).
- ACL (ADR-0026): модель grant-only (`Permissions != 0`, без `deny`/уровней прав); импорт `SYSACL` из Access не выполняется; новые ограничения `dbo.Acl` не мигрируются в существующие системные БД автоматически.
- Членство в группах (ADR-0027): управление доступно в админ-ветке (локально и по HTTP), циклы запрещены; массового редактирования состава нет; новый `UNIQUE (GroupId, SubjectId)` не мигрируется в существующие системные БД автоматически.
- В `HB.Client.Tree` семь OLAP-отчётов из старого клиента открываются сразу в настольном Microsoft Excel. Начальная детализация не ограничивает данные в книге. Уровень детализации депозитов переключается фильтром в одной сводной таблице: для каждого уровня показываются конечные остатки, а не сумма остатков за разные даты.
- Пароли legacy не переносятся — требуется сброс (reset) пользователям.
- Смена собственного пароля (ADR-0033, уточнено ADR-0034): проверяется только непустота нового пароля; смена/сброс пароля инвалидирует ранее выданные access- и refresh-токены благодаря `stamp`, текущий HTTP-клиент получает новую пару токенов; уже открытые сессии `inproc` продолжают работать, а для новых табличных пространств `HbTreeContext` использует обновлённый пароль.
- JWT (ADR-0034): `Jwt:Key` теперь обязателен для запуска `HB.Server`; отдельного отзыва refresh-токенов/логаута нет (только через смену пароля/удаление пользователя/смену ключа); перепроверка пользователя и ролей выполняется по БД на каждом HTTP-запросе.
- «Табличное пространство» = отдельная БД на LocalDB; серверный хостинг для многопользовательского режима — предмет дальнейших этапов (Вариант B/C). Установщик (ADR-0037) разворачивает `HB.Server` службой Windows от `NETWORK SERVICE` с отдельным экземпляром LocalDB `HomeBuhServer`; in-proc клиент использует пользовательский `MSSQLLocalDB` и отдельную БД в `%ProgramData%\SARAFF\HB 3.0\Data\Users\<SID>`. Проверки Docker/LocalDB до копирования файлов в мастере не выполняются; отсутствие Docker оставляет файлы Web UI с предупреждением (`Web\start-web.cmd`), отсутствие LocalDB приводит к ошибке инициализации с откатом установки.
- Локализация (ADR-0036): смена языка в `HB.Client.Tree` применяется после перезапуска (переключателя на форме входа нет, `--lang` — отладочный override); форматы чисел/дат следуют региональным настройкам ОС, а не языку UI; пользовательские и демо-данные не переводятся; английский саттелит `en/HB.Localization.resources.dll` должен попадать в публикацию. В `HB.Web` (ADR-0035) язык переключается мгновенно (i18next, `hb.lang`, переключатель на входе и в шапке), во всех запросах передаётся `Accept-Language`, серверные подписи отчётов/OLAP перезапрашиваются при смене языка.
- Веб-клиент `HB.Web` (ADR-0035): отдельный хостинг в Docker (nginx non-root, порт 8080); браузерный адрес API задаётся в рантайме `HB_API_BASE_URL` (попадает в `config.js` и CSP `connect-src`), origin фронтенда должен быть указан в `Cors:AllowedOrigins` у `HB.Server`; контейнеризация `HB.Server` не выполнялась; access-токен только в памяти, refresh — в `sessionStorage` (новая вкладка требует повторного входа), «Запомнить меня» и серверного logout нет; в форме расхода создаётся только новая статья в выбранной группе (группы/валюты — в разделе «Счета»), доходы выбирают существующие статьи; нет UI валютных провайдеров/новой базовой валюты, Excel-экспорта и серверного пейджинга; доменные `401` транзакций и `500` без `{ error }` в части админ-эндпоинтов обрабатываются как обычные ошибки; пути с `#` на Windows требуют запуска Vite/Vitest через `scripts/run-vite.mjs` (`subst` + `resolve.preserveSymlinks`).

---

## 9. Индекс ADR

| ADR | Тема |
|---|---|
| 0001 | Конфигурация, lifetime и перехват в Saraff.IoC 1.0.15.745 |
| 0002 | LocalDB, мультиарендность и linq2db |
| 0003 | Решения миграции (greenfield, TFM, отказ от перехвата) |
| 0004 | Системный каталог и аутентификация |
| 0005 | Отчёты (дерево + OLAP) |
| 0006 | ETL из Access (.mdb → LocalDB) |
| 0007 | WinForms-клиент |
| 0008 | HTTP-адаптер (ASP.NET Core) |
| 0009 | JWT-аутентификация HTTP-адаптера |
| 0010 | Дерево-клиент `HB.Client.Tree` |
| 0011 | Восстановление домена (иерархия счетов и типы операций) |
| 0012 | Админ-ветка (полная) |
| 0013 | Многоколоночное дерево и докинг |
| 0014 | Провайдеры курсов валют |
| 0015 | Валюта, остатки и UX дерева |
| 0016 | Остатки по HTTP и бэкфилл `CurrencyCode` в ETL |
| 0017 | Вкладки, период и настройки провайдеров валют |
| 0018 | Валютные настройки по провайдерам и иерархия операций |
| 0019 | Форма «Добавить расход»: «Ещё» сохраняет и продолжает, `Quantity = 1` |
| 0020 | Связь «Вид расхода» ↔ «Название расхода» и сквозной поиск названия |
| 0021 | Редактирование и удаление расхода |
| 0022 | Версия клиента HB.Client.Tree 3.0 |
| 0023 | Продуктовая версия 3.0 |
| 0024 | Докинг на Saraff.DockPanelSuite 4.0.0 |
| 0025 | Тёмная тема в HB.Client.Tree |
| 0026 | Узел «Администрирование / Права доступа (ACL)» |
| 0028 | Валютная операция «Деноминация» (1.x → 1.x) |
| 0029 | Saraff.IoC 2.0.0 и возврат перехвата через IListener |
| 0030 | «Свойства» ветвей дерева — управление типами (группами) сущностей |
| 0031 | Слияние наименований расходов и перемещение статей между группами |
| 0032 | Удаление табличного пространства из дерева |
| 0033 | Смена собственного пароля пользователем |
| 0034 | Усиление JWT-аутентификации и проверки табличного пространства |
| 0035 | Тонкий веб-клиент HB.Web (React + TypeScript + Vite + Ant Design, Docker, ru/en) |
| 0036 | Локализация интерфейса и сообщений (русский и английский) |
| 0037 | Инсталлятор HomeBuh 3.0 (WiX MSI, служба `HomeBuhServer`, выбор транспорта и компонентов) |
| 0038 | Резервное копирование и восстановление данных (`HB.Backup`, `HB.Setup`, расписание службы и клиента) |
