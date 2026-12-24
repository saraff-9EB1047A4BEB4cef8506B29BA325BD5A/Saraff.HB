# План: реализация узла «Администрирование / Права доступа (ACL)»

## Цель

Сделать узел дерева `Администрирование → Права доступа (ACL)` полнофункциональным:

- просмотр записей ACL с понятными именами субъектов (пользователь/группа) и табличных пространств;
- выдача доступа пользователю или группе к табличному пространству;
- отзыв доступа;
- сохранение изменений в системной БД `HB_System` (`dbo.Acl`);
- работа как в локальном режиме (`inproc`), так и через HTTP-сервер;
- немедленное влияние на вход в табличное пространство через существующий `TablespaceService`;
- покрытие тестами и расширение `--selftest`.

## Текущее состояние (диагностика)

| Слой | Факт | Файл |
|---|---|---|
| Клиент | `AdminAclNode` только читает `GetAclAsync()` и строит дочерние `AdminAclEntryNode`. Команд у узла нет вообще (даже «Обновить»), у записи — тоже. | `src/HB.Client.Tree/Nodes/Nodes.cs:950-1000` |
| Клиент | `AdminAclEntryNode` не хранит `Id`, `SubjectId`, `ObjectId` и тип субъекта; показывает `субъект → табличное пространство` и `разрешено`/`запрещено` по `Permissions != 0`. Пользователи и группы объединены в один словарь имён. | `src/HB.Client.Tree/Nodes/Nodes.cs:968-999` |
| Клиент | В `AdminCommands.cs` есть команды пользователей, групп, табличных пространств, но нет команд ACL. | `src/HB.Client.Tree/Commands/AdminCommands.cs` |
| Application | `IHbAdminService` содержит только `GetAclAsync()`; мутаций ACL нет. | `src/HB.Application/IHbAdminService.cs:15` |
| Bootstrap | `HbAdminService.GetAclAsync()` только читает репозиторий. `RemoveSubjectAsync` удаляет членства и субъекта, но не ACL. | `src/HB.Bootstrap/HbAdminService.cs:62-66`, `:80-84` |
| Data | `IAclRepository` умеет только `GetAllAsync()`; `AclRepository` — только чтение. | `src/HB.Application/IAclRepository.cs:5-7`, `src/HB.Infrastructure.Data/Repositories/AclRepository.cs:21-26` |
| Схема | `dbo.Acl(Id, SubjectId, ObjectId, Permissions)`: есть только FK `SubjectId → Subjects`, без каскада; нет FK `ObjectId → Tablespaces`; нет уникальности `(SubjectId, ObjectId)`. | `src/HB.Infrastructure.Data/db/system/HB_System.sql:38-44` |
| Дефект | При наличии ACL-записей у субъекта `RemoveSubjectAsync` может упасть на `FK_Acl_Subject` (записи ACL не удаляются). | `HbAdminService.cs:80-84`, `HB_System.sql:44` |
| Проверка доступа | `TablespaceService.GetAvailableAsync`: `root` видит все ТП; остальные — через транзитивное членство в группах; разрешает любая запись с `Permissions != 0`. | `src/HB.Application/TablespaceService.cs:24-71` (строка 64) |
| Семантика | ADR-0004 фиксирует: для доступа к ТП `ObjectId = Tablespaces.Id`, `Permissions != 0` = разрешено. | `docs/adr/0004-system-catalog-auth.md` |
| HTTP | Сервер отдаёт только `GET /api/admin/acl` с гейтом `role: root`; `POST`/`DELETE` отсутствуют. `RemoteAdminService` умеет только `GetAclAsync()`. | `src/HB.Server/Program.cs:280-285`, `src/HB.Infrastructure.Remote/RemoteAdminService.cs:30` |
| Selftest | `--selftest` только считает количество записей ACL. | `src/HB.Client.Tree/Program.cs:222-224` |
| Legacy | В `SYSACL` хранились только разрешающие строки (`PERMISSION` — логическое «да»), отзыв = удаление строки. UI Management позволял выдавать/отзывать ТП пользователям и группам, уровне́й прав не было. | `HB.Database/SystemObjects/Tables/SYSACL.sql`, `HB.ServerSideComponents/Security/HBTablespaceCollection.cs`, `HB.Management/Internal/TablespacesOf*PropertyPage.cs` |
| Ограничение | `SystemDbInitializer.Initialize()` выполняет `HB_System.sql` с `DROP TABLE`, т.е. пересоздаёт системные таблицы; инкрементальных миграций системной БД нет. | `src/HB.Infrastructure.Data/db/system/HB_System.sql:1-7`, `SystemDbInitializer.cs` |
| Ограничение | ADR-0012 прямо фиксирует: «ACL-мутации не реализованы». | `docs/adr/0012-admin-branch.md:39` |

## Область изменений (scope)

**Входит:**

- выдача и отзыв доступа субъект (пользователь или группа) → табличное пространство;
- защита от дублей `(SubjectId, ObjectId)`, идемпотентная выдача;
- отображение типа субъекта и названий в узле, сортировка, команды узла и записи;
- диалог выбора субъекта и табличного пространства;
- сервисный и репозиторный CRUD, HTTP-эндпоинты, remote-клиент;
- очистка ACL при удалении субъекта;
- ограничения целостности в `HB_System.sql` (уникальность пары, FK на табличное пространство);
- тесты (Bootstrap, Server/HTTP, Client.Tree), расширение `--selftest`, документация.

**Не входит:**

- модель запретов (`deny`) и разные уровни прав (чтение/запись/администрирование): сохраняется grant-only модель «есть разрешающая запись или нет»;
- управление членством в группах (в админ-ветке нет API/команд добавления участников; это отдельная задача, см. риски);
- удаление табличных пространств и его UI (в плане только закладывается каскадная очистка ACL);
- импорт `SYSACL` из legacy Access (`HB.Import` ACL не переносит; модель совместима, но это отдельная задача);
- изменение аутентификации, ролей и обхода ACL для `root`;
- матрица эффективных прав (вынесена в опциональный этап 6).

## Ключевые решения

### 1. Модель прав: grant-only

- В `HB.Domain` добавить перечисление:
  ```csharp
  [Flags]
  public enum AclPermission
  {
      None = 0,
      Use = 1
  }
  ```
- `AclEntry.Permissions`, `AdminAclDto.Permissions` и колонка `dbo.Acl.Permissions` остаются `int` — это сохраняет совместимость с существующими БД, DTO и legacy-значением `-1`.
- Семантика сохраняется как в ADR-0004: любое `Permissions != 0` означает «разрешено», `0` — «прав нет». Записи с `0` не являются явным запретом и не перекрывают разрешения, полученные через группу; это просто отсутствие прав (возможны из legacy/ручных данных).
- Выдача записывает `(int)AclPermission.Use` (`1`) в новую или существующую запись с `0`; повторная выдача для уже разрешённой пары — идемпотентна (обновляет маску при отличии, иначе возвращает существующую запись).
- Отзыв = удаление строки ACL (как в legacy `DELETE FROM SYSACL`). UI не предлагает «Запретить».
- `root` по-прежнему видит все табличные пространства через `TablespaceService`; выдача/отзыв прав на `root` не блокирует администратора.
- Логика `TablespaceService` по эффективным правам не меняется (можно вынести общий helper проверки `Permissions != 0`, но поведение прежнее).

### 2. Репозиторий и сервис

`IAclRepository` (`src/HB.Application/IAclRepository.cs`) расширить:

```csharp
Task<IReadOnlyList<AclEntry>> GetAllAsync();
Task<AclEntry?> FindAsync(int subjectId, int objectId);
Task<int> AddAsync(AclEntry entry);
Task UpdateAsync(AclEntry entry);
Task DeleteAsync(int id);
Task RemoveBySubjectAsync(int subjectId);
```

`AclRepository` (`src/HB.Infrastructure.Data/Repositories/AclRepository.cs`):

- каждая операция — короткоживущий `HbDbConnection` к системной БД, как в остальных системных репозиториях;
- `FindAsync` — `Where(r => r.SubjectId == subjectId && r.ObjectId == objectId).FirstOrDefaultAsync()`;
- `AddAsync` — вставка, возврат нового `Id`;
- `UpdateAsync` — обновление `Permissions` по `Id`;
- `DeleteAsync` — удаление по `Id`;
- `RemoveBySubjectAsync` — удаление всех строк `SubjectId == subjectId`.

`ITablespaceRepository` (`src/HB.Application/ITablespaceRepository.cs`): добавить `Task<Tablespace?> FindByIdAsync(int id);` и реализовать в `TablespaceRepository` (для валидации `ObjectId`).
`ISubjectRepository` уже имеет `FindByIdAsync(int id)`.

`IHbAdminService` (`src/HB.Application/IHbAdminService.cs`) расширить:

```csharp
Task<AdminAclDto> GrantAclAsync(int subjectId, int objectId, int permissions);
Task RevokeAclAsync(int id);
```

`HbAdminService` (`src/HB.Bootstrap/HbAdminService.cs`):

- `GrantAclAsync`:
  1. `permissions <= 0` → `throw new HbException("Укажите права доступа.")` (вызовы из UI/HTTP по умолчанию передают `1`).
  2. Проверить субъект: `_subjects.FindByIdAsync(subjectId)`; если `null` → `HbException("Субъект не найден.")`.
  3. Проверить табличное пространство: `_tablespaces.FindByIdAsync(objectId)`; если `null` → `HbException("Табличное пространство не найдено.")`.
  4. `var existing = await _acl.FindAsync(subjectId, objectId)`: если есть — при отличии `Permissions` вызвать `UpdateAsync`, вернуть DTO с `existing.Id`; если нет — `AddAsync(new AclEntry { SubjectId = ..., ObjectId = ..., Permissions = permissions })` и вернуть DTO.
  5. Гонка/дубль при вставке: при нарушении уникальности перечитать `FindAsync` и обновить (страховка на случай нового ограничения в БД); при отсутствии ограничения в старой БД сервис всё равно не создаёт дубль, т.к. предварительно ищет пару.
- `RevokeAclAsync(int id)` — `await _acl.DeleteAsync(id)`; идемпотентно, отсутствие записи не ошибка (в духе существующих `DELETE` админ-эндпоинтов).
- `RemoveSubjectAsync(int id)` — порядок: `_memberships.RemoveBySubjectAsync(id)`, затем `_acl.RemoveBySubjectAsync(id)`, затем `_subjects.RemoveAsync(id)`. Это устраняет падение на `FK_Acl_Subject`. (Общей транзакции у root-репозиториев сейчас нет — каждый открывает своё соединение; для текущей задачи последовательной очистки достаточно, при необходимости атомарности — отдельный системный UoW.)

### 3. Схема системной БД

В `src/HB.Infrastructure.Data/db/system/HB_System.sql` заменить описание `dbo.Acl`:

```sql
CREATE TABLE dbo.Acl
(
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Acl PRIMARY KEY,
    SubjectId int NOT NULL,
    ObjectId int NOT NULL,
    Permissions int NOT NULL,
    CONSTRAINT FK_Acl_Subject FOREIGN KEY (SubjectId) REFERENCES dbo.Subjects (Id) ON DELETE CASCADE,
    CONSTRAINT FK_Acl_Tablespace FOREIGN KEY (ObjectId) REFERENCES dbo.Tablespaces (Id) ON DELETE CASCADE,
    CONSTRAINT UQ_Acl_Subject_Object UNIQUE (SubjectId, ObjectId)
);
```

- Уникальность пары `(SubjectId, ObjectId)` исключает дубли на уровне БД.
- FK на `Tablespaces` с `ON DELETE CASCADE` не оставляет «сирот» при будущем удалении ТП; `ON DELETE CASCADE` для `SubjectId` дублирует явную очистку в `RemoveSubjectAsync`.
- Скрипт пересоздаёт таблицы (`DROP TABLE` в начале), поэтому новая схема применяется при `SystemDbInitializer.Initialize()` (свежие демо/тестовые БД).
- **Существующие системные БД** (например, `HB_Client_Demo`) без пересоздания ограничений не получат. Код не должен полагаться на ограничения для корректности (дубли предотвращаются в `GrantAclAsync`). Для перевода существующей БД в план добавить примечание/скрипт: удалить дубли и сироты, затем `ALTER TABLE`/`CREATE UNIQUE INDEX` идемпотентно; либо пересоздать системную БД (разрушительно — только на стендах). Инкрементального мигратора системной БД нет; расширять `SystemDbInitializer` так, чтобы `Initialize()` не стал ещё более разрушительным без явной команды, не требуется.

### 4. HTTP-сервер и remote-клиент

`src/HB.Server/Program.cs`, `MapAdminEndpoints`:

- `GET /api/admin/acl` — без изменений (гейт `IsRoot(ctx)`).
- `POST /api/admin/acl`:
  - гейт `IsRoot(ctx)` → `Results.Forbid()` для не-root;
  - тело `GrantAclRequest { SubjectId, ObjectId, Permissions = 1 }`;
  - вызвать `admin.GrantAclAsync(request.SubjectId, request.ObjectId, request.Permissions)`;
  - `HbException` (валидация) → `Results.BadRequest(new { error = ex.Message })`;
  - успех → `Results.Ok(dto)`.
- `DELETE /api/admin/acl/{id:int}`:
  - гейт `IsRoot(ctx)`;
  - `await admin.RevokeAclAsync(id)`; успех → `Results.Ok()`.

`src/HB.Server/Requests.cs`: добавить `GrantAclRequest` с `int SubjectId`, `int ObjectId`, `int Permissions = 1`.

`src/HB.Infrastructure.Remote/RemoteAdminService.cs`:

- `GrantAclAsync(int subjectId, int objectId, int permissions)` → `PostAsync<AdminAclDto>("/api/admin/acl", new { subjectId, objectId, permissions })`;
- `RevokeAclAsync(int id)` → `DeleteAsync("/api/admin/acl/" + id)`.

Авторизация: токен добавляется существующим `Apply`; без токена — 401, токен не-root — 403.

### 5. Узел дерева и команды

`src/HB.Client.Tree/Nodes/Nodes.cs`:

- `AdminAclNode`:
  - `public IHbAdminService Admin => _admin;`
  - `Commands` → `new GrantAclCommand()`, `new RefreshCommand()`;
  - `GetChildren`: загрузить `GetAclAsync`, `GetUsersAsync`, `GetGroupsAsync`, `GetTablespacesAsync`; собрать словарь имён субъектов и множество id групп для определения типа; словарь ТП;
  - передавать в `AdminAclEntryNode` сервис, `Id` записи, `SubjectId`, `ObjectId`, имя субъекта, `isGroup`, имя ТП, `Permissions`;
  - неизвестные id отображать как `#id` (как сейчас), не падать;
  - сортировать записи по имени субъекта, затем по имени ТП, затем по `Id` (стабильное отображение).
- `AdminAclEntryNode`:
  - хранит и отдаёт `Admin`, `EntryId`, `SubjectId`, `ObjectId`;
  - иконка: `HbIcons.Group` для группы, `HbIcons.User` для пользователя (иконки уже есть в `HbImageProvider`);
  - `Name` — `субъект → табличное пространство` (как сейчас);
  - `Value` — `permissions != 0 ? "разрешено" : "запрещено"` (для нестандартной маски можно показывать `разрешено (0x…)`, базово — как сейчас);
  - `Commands` → `new RevokeAclCommand()` (иконка `HbIcons.Delete`).

`src/HB.Client.Tree/Commands/AdminCommands.cs`:

- `GrantAclCommand` («Выдать доступ…», `HbIcons.Add`):
  - применима к `AdminAclNode`;
  - перед диалогом заново загрузить пользователей, группы, табличные пространства и ACL;
  - если нет субъектов или ТП — `MessageBox.Show` с пояснением и выход;
  - сформировать список субъектов (`Пользователь: имя`, `Группа: имя`, сортировка по типу/имени) и ТП (по имени);
  - показать `AclGrantDialog`;
  - если выбранная пара уже имеет `Permissions != 0` — сообщить «Доступ уже выдан» и не дублировать (или дать сервису вернуть существующую запись; лучше явное сообщение);
  - вызвать `admin.GrantAclAsync(subjectId, tablespaceId, (int)AclPermission.Use)`; исключения `HbException`/прочие → `MessageBox.Show(..., MessageBoxIcon.Error)` без падения;
  - после успеха `tree.Refresh(node)` и `tree.Expand(node)`.
- `RevokeAclCommand` («Отозвать доступ», `HbIcons.Delete`):
  - применима к `AdminAclEntryNode`;
  - подтверждение `MessageBox.Show` (YesNo) с субъектом и ТП;
  - вызвать `admin.RevokeAclAsync(node.EntryId)`; ошибки → `MessageBox.Show`;
  - после успеха `tree.Refresh(tree.GetParent(node) ?? node)` (при необходимости раскрыть родителя).

Новый `src/HB.Client.Tree/AclGrantDialog.cs` (code-only WinForms, в стиле остальных форм, без Designer):

- два `ComboBox` со `DropDownStyle = DropDownList`: субъект и табличное пространство;
- записи: `SubjectOption(int Id, string Name, bool IsGroup)` с `Display`, `TablespaceOption(int Id, string Name)`;
- кнопки OK/Отмена, `AcceptButton`/`CancelButton`, OK недоступна до выбора обоих значений;
- `AccessibleName` для полей и кнопки (для STA-тестов);
- свойства `SelectedSubjectId`, `SelectedTablespaceId`;
- если когда-либо понадобится автодополнение, помнить о порядке: `AutoCompleteSource = ListItems` до `AutoCompleteMode = ...`; для `DropDownList` автодополнение не требуется.

### 6. `--selftest`

`src/HB.Client.Tree/Program.cs`, `RunSelftest`:

- после подсчёта `acl` получить `IHbAdminService` через `context.Factory.GetSystemService(typeof(IHbAdminService))` (работает и `inproc`, и `http`: к этому моменту `Program` уже вызвал `factory.Login(user, password)`, поэтому `RemoteAdminService` получает токен администратора);
- создать временного пользователя (`CreateUserAsync`), взять первое ТП из `GetTablespacesAsync`;
- выдать доступ, проверить, что `GetAclAsync` содержит пару с `Permissions != 0`;
- повторно выдать доступ — проверить, что для пары ровно одна запись (идемпотентность);
- отозвать по `Id` записи, проверить отсутствие записи;
- в `finally` удалить временного субъекта (`RemoveSubjectAsync`) и убедиться в отсутствии его ACL-записей;
- вывести `SELFTEST acl: OK`; при нарушении — исключение, как в проверках депозитов/обязательств (ненулевой код выхода);
- **не** переключать логин на временного пользователя в том же `HbRemoteSessionFactory` (это перезапишет `_token` админа и сломает последующие вызовы); проверка входа не-root пользователя выполняется в интеграционных тестах;
- для запуска использовать изолированные `--system-db`, `--tenant-db`, свежий `--data-dir`, не занятые имена (см. известные ограничения LocalDB-тестов).

## Пошаговый план реализации

### Этап 1. Domain + репозиторий + схема

1. Добавить `src/HB.Domain/AclPermission.cs` (`[Flags]`, `None = 0`, `Use = 1`).
2. Расширить `IAclRepository` и реализовать методы в `AclRepository`.
3. Добавить `FindByIdAsync` в `ITablespaceRepository`/`TablespaceRepository`.
4. Обновить `dbo.Acl` в `HB_System.sql`: `UNIQUE (SubjectId, ObjectId)`, FK `ObjectId → Tablespaces` с `ON DELETE CASCADE`, FK `SubjectId` с `ON DELETE CASCADE`.
5. Убедиться, что `SystemDbInitializer.Initialize()` на чистой БД создаёт схему без ошибок.

### Этап 2. Application/Bootstrap

1. Расширить `IHbAdminService` методами `GrantAclAsync`/`RevokeAclAsync`.
2. Реализовать их в `HbAdminService` с валидацией и идемпотентностью.
3. Исправить `RemoveSubjectAsync` — удалять ACL-записи субъекта до удаления субъекта.
4. Проверить, что `TablespaceService` по-прежнему использует `Permissions != 0` (поведение не меняется).

### Этап 3. HTTP + remote

1. Добавить `GrantAclRequest` в `HB.Server/Requests.cs`.
2. Добавить `POST /api/admin/acl` и `DELETE /api/admin/acl/{id:int}` в `MapAdminEndpoints` с гейтом `IsRoot` и обработкой `HbException` → 400.
3. Реализовать `GrantAclAsync`/`RevokeAclAsync` в `RemoteAdminService`.

### Этап 4. Клиент дерева

1. Обновить `AdminAclNode`/`AdminAclEntryNode` в `Nodes.cs` (идентификаторы, тип субъекта, сортировка, команды, иконки).
2. Добавить `GrantAclCommand`, `RevokeAclCommand` в `AdminCommands.cs` с обработкой ошибок и обновлением дерева.
3. Добавить `AclGrantDialog.cs`.

### Этап 5. Тесты и selftest

1. Расширить `Program.RunSelftest` проверкой ACL.
2. Добавить интеграционные тесты в `tests/HB.Bootstrap.Tests`.
3. Добавить HTTP-тесты в `tests/HB.Server.Tests`.
4. Добавить тесты узла/диалога в `tests/HB.Client.Tree.Tests` (без LocalDB, с fake `IHbAdminService`).
5. Прогнать сборку/тесты/selftest (см. ниже).

### Этап 6 (опционально). Эффективные права

При необходимости добавить представление «кто реально имеет доступ»: `IHbAdminService.GetEffectiveAclAsync(subjectId)` или отдельный узел/команду, возвращающую ТП с учётом прямых и групповых (транзитивных) разрешений. Для этого вынести общий резолвер из `TablespaceService` (BFS по членству + `Permissions != 0`) и переиспользовать его. В обязательный объём задачи не входит.

### Этап 7. Документация

1. Обновить `docs/adr/0012-admin-branch.md`: убрать ограничение «ACL-мутации не реализованы», описать новые команды/эндпоинты.
2. Добавить ADR (например, `docs/adr/0026-acl-node.md`) с решениями: grant-only, `Use = 1`, уникальность пары, каскады, HTTP-контракт, поведение с `Permissions == 0`.
3. При необходимости обновить `docs/PROJECT-OVERVIEW.md` (раздел администрирования).
4. После реализации зафиксировать durable-факт в Relate (`ProjectMemory`).

## Тестирование и проверка

### Интеграционные тесты `HB.Bootstrap.Tests` (LocalDB, существующий fixture)

1. **`Admin_AclGrantRevoke_ControlsUserTablespaceAccess`**:
   - создать пользователя `reader` (не входит в `root`), проверить `Login` — ТП пуст, `Open` бросает `HbException`;
   - выдать доступ к существующему ТП через `GrantAclAsync(..., 1)`;
   - `Login("reader", ...)` возвращает ТП; `Open` создаёт сессию;
   - повторная выдача не создаёт дубль (в `GetAclAsync` одна запись пары);
   - отозвать по `Id` — `Login` снова без ТП, `Open` бросает, запись исчезла.
2. **`Admin_AclGroupGrant_AppliesThroughMembership`**:
   - создать группу и пользователя; вставить членство через SQL (`GroupMemberships`, т.к. API членства пока нет);
   - выдать доступ группе; пользователь видит ТП и открывает сессию;
   - проверить транзитивность (пользователь → группа1 → группа2; доступ выдан группе2);
   - отозвать — доступ пропадает.
3. **`Admin_RemoveSubject_CleansUpAcl`**:
   - выдать доступ пользователю (и группе), затем `RemoveSubjectAsync` — операция успешна, записей ACL субъекта нет.
4. **Валидация**:
   - неизвестный `SubjectId`/`ObjectId` → `HbException`;
   - `permissions <= 0` → `HbException`;
   - существующая запись с `Permissions = 0` (подготовить SQL) при выдаче обновляется до `1`, дубль не создаётся.
   - проверить, что `Permissions != 0` (например, `-1`) по-прежнему трактуется как разрешено.

### HTTP-тесты `HB.Server.Tests`

1. **`Admin_OverHttp_GrantsAndRevokesAcl`**:
   - администратор создаёт не-root пользователя; получает id ТП через `GetTablespacesAsync`;
   - `GrantAclAsync` через `RemoteAdminService`; `GetAclAsync` содержит запись;
   - новый `HbRemoteSessionFactory` логинит пользователя — `Tablespaces` содержит ТП, сессия открывается;
   - `RevokeAclAsync(entry.Id)` — у пользователя снова нет ТП, `Open` падает;
   - удалить пользователя в конце (cleanup).
2. **`Admin_AclEndpoints_RequireRoot`**:
   - сырой `POST /api/auth/login` не-root пользователем, получение токена;
   - `POST /api/admin/acl` и `DELETE /api/admin/acl/{id}` с его токеном → 403;
   - без токена → 401.

### Тесты `HB.Client.Tree.Tests` (без БД, STA для форм)

- fake `IHbAdminService` в памяти;
- `AdminAclNode`: маппинг имён, различение пользователя/группы (иконка), `Value` «разрешено»/«запрещено», сортировка, наличие команд `GrantAclCommand` и `RefreshCommand`;
- `AdminAclEntryNode`: наличие `RevokeAclCommand`, корректные `EntryId`/`SubjectId`/`ObjectId`;
- STA-конструктор `AclGrantDialog`: OK выключена до выбора обоих ComboBox, включается после выбора, `AcceptButton` корректен (по образцу smoke-тестов форм).

### Проверка вручную

- Запуск на изолированной свежей паре LocalDB (`--system-db`/`--tenant-db`/новый `--data-dir`), вход `admin`/`admin123`;
- раскрыть `Администрирование → Права доступа (ACL)`, ПКМ → «Выдать доступ…», выбрать пользователя и ТП, сохранить — появилась запись «разрешено»;
- повторная выдача того же — сообщение «Доступ уже выдан», дубля нет;
- ПКМ на записи → «Отозвать доступ» — запись исчезла после подтверждения;
- проверить отображение записи с `Permissions = 0` как «запрещено» и её удаление/выдачу;
- проверить, что после выдачи/отзыва не-root пользователь видит/не видит ТП при входе (если заведён пароль).

### Команды проверки

```powershell
dotnet build HB.Migration.sln
dotnet test HB.Migration.sln
dotnet run --project src/HB.Client.Tree -- --selftest --system-db <новое_имя> --tenant-db <новое_имя> --data-dir <свежий_каталог> --tablespace <новое_имя>
```

Учесть известные ограничения: интеграционные тесты требуют запущенный `MSSQLLocalDB`, используют фиксированные имена БД и удаляют их; не запускать параллельно с другими экземплярами тестов.

## Риски и краевые случаи

- **`root` обходит ACL**: изменения в узле не влияют на доступ администратора; тесты и ручная проверка прав должны использовать не-root пользователя.
- **Старые системные БД**: новые ограничения (`UNIQUE`, FK) не применятся автоматически; сервис не должен на них полагаться для предотвращения дублей. Дубли/сироты в старой БД могут помешать добавлению ограничений при миграции — нужен предварительный cleanup.
- **Записи с `Permissions = 0`**: не являются `deny`; показываются как «запрещено», удаляются отзывом, обновляются до `1` выдачей.
- **Членство в группах**: в админ-ветке нет команд/API добавления участников; групповые права можно настроить только если членство уже есть (импорт/БД). Для полноценного сценария с группами может понадобиться отдельная задача на управление членством.
- **`RemoveSubjectAsync`**: сейчас падает при наличии ACL; исправляется очисткой. Общей транзакции у root-репозиториев нет — при сбое между шагами возможна частичная очистка; при требовании строгой атомарности добавить системный UoW.
- **HTTP-ошибки**: валидационные `HbException` в новых админ-эндпоинтах возвращать как 400, а не 500; не раскрывать внутренние детали.
- **Selftest через HTTP**: не перелогиниваться другим пользователем на том же `HbRemoteSessionFactory` (перезапись `_token`); использовать отдельный экземпляр фабрики или ограничиться CRUD-проверкой через админ-токен.
- **WinForms-диалоги**: не блокировать юнит-тесты модальными окнами; вызывать `ShowDialog` только из команд, логику проверять через сервис и STA-конструктор диалога.
- **LocalDB-изоляция тестов**: фиксированные имена БД в существующих тестах; новые тесты добавлять в существующие fixture/имена, не создавая конфликтов.

## Критерии готовности

- В `inproc` и по HTTP: `root` может просматривать ACL, выдавать доступ пользователю и группе, отзывать его; повторная выдача идемпотентна; неверные id и `permissions <= 0` отклоняются с понятной ошибкой.
- Не-root пользователь получает/теряет доступ к табличному пространству сразу после выдачи/отзыва (проверяется `Login` и `Open`).
- `RemoveSubjectAsync` успешно удаляет субъект с ACL-записями и не оставляет их.
- В узле «Администрирование / Права доступа (ACL)» есть команды «Выдать доступ…», «Обновить» и «Отозвать доступ», работает диалог выбора субъекта и ТП, обновление дерева после операций, ошибки показываются без падения.
- Новые ограничения схемы описаны в `HB_System.sql`; сборка `HB.Migration.sln` без ошибок; все тесты зелёные; `--selftest` выводит `SELFTEST acl: OK`; ручная проверка на свежей изолированной паре LocalDB пройдена.
- Документация (`ADR-0012`, новый ADR/план) актуализирована.
