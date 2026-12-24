# План: команда «Удалить» для узлов табличных пространств

## Цель

Добавить в контекстное меню узлов табличных пространств команду «Удалить»:

- основной целевой путь по постановке: `Домашняя бухгалтерия — <пользователь> / Табличные пространства / <имя>` — узел `TablespaceNode` в ветке `TablespacesNode`;
- симметрично — в админ-ветке `Домашняя бухгалтерия — <пользователь> / Администрирование / Табличные пространства / <имя>` (`AdminTablespaceInfoNode`), где уже есть «Создать табличное пространство»;
- команда доступна только `root` (в верхней ветке скрыта для остальных пользователей);
- удаление убирает табличное пространство из системного каталога `dbo.Tablespaces`, очищает его ACL и удаляет физическую базу данных (LocalDB/SQL Server), чтобы не оставлять осиротевшие БД;
- работает в `inproc` и через HTTP (`DELETE /api/admin/tablespaces/{id}`), покрывается тестами и `--selftest`.

## Текущее состояние (диагностика)

| Слой | Факт | Файл |
|---|---|---|
| Клиент | `TablespacesNode` строит дочерние `TablespaceNode` только по именам из `Context.Tablespaces` (`LoginInfo.Tablespaces`). Команд у `TablespaceNode` нет. | `src/HB.Client.Tree/Nodes/Nodes.cs:31-76` |
| Клиент | `AdminTablespacesNode` показывает `AdminTablespaceInfoNode(t.Name, t.ConnectionString)`; команд у элемента нет (только у контейнера: «Создать табличное пространство», «Обновить»). | `src/HB.Client.Tree/Nodes/Nodes.cs:1117-1165` |
| Клиент | Админ-узел `AdminNode` виден только при `Context.IsRoot`; узел «Администрирование» резолвит `IHbAdminService` через сессию первого ТП или `Factory.GetSystemService`. | `src/HB.Client.Tree/Nodes/Nodes.cs:18-27, 792-845` |
| Клиент | Команды админ-узлов и обработка ошибок `MessageBox` находятся в `AdminCommands.cs`; `CreateTablespaceCommand` есть, удаления нет. | `src/HB.Client.Tree/Commands/AdminCommands.cs:359-377` |
| Контекст | `HbTreeContext.Tablespaces` возвращает `Login.Tablespaces`; сессии кешируются в `TablespaceSessionRegistry` без удаления. | `src/HB.Client.Tree/ComponentModel/TreeContracts.cs:50-104` |
| Application | `IHbAdminService` не содержит удаления ТП. | `src/HB.Application/IHbAdminService.cs:13,33` |
| Bootstrap | `HbAdminService` умеет читать и создавать ТП (`CreateTablespaceAsync` создаёт каталог `HB_<name>` через `DbMigrator`), но не удалять. | `src/HB.Bootstrap/HbAdminService.cs:58-62, 198-210` |
| Data | `ITablespaceRepository` не имеет `RemoveAsync`/`DeleteAsync`. | `src/HB.Application/ITablespaceRepository.cs:5-14`, `src/HB.Infrastructure.Data/Repositories/TablespaceRepository.cs:42-50` |
| Data | `IAclRepository` умеет `RemoveBySubjectAsync`, но не `RemoveByObjectAsync`. | `src/HB.Application/IAclRepository.cs:5-18`, `src/HB.Infrastructure.Data/Repositories/AclRepository.cs:60-66` |
| Схема | `dbo.Acl.ObjectId → dbo.Tablespaces(Id) ON DELETE CASCADE`; в старых системных БД ограничения может не быть, поэтому нужна явная очистка ACL. | `src/HB.Infrastructure.Data/db/system/HB_System.sql:39-48` |
| HTTP | `GET/POST /api/admin/tablespaces` с гейтом `IsRoot`; `DELETE` отсутствует. `RemoteAdminService` умеет только `GetTablespacesAsync`/`CreateTablespaceAsync`. | `src/HB.Server/Program.cs:368-373, 434-439`, `src/HB.Infrastructure.Remote/RemoteAdminService.cs:28,59` |
| Legacy | `RemoveTablespace` удалял файл БД и запись `TABLESPACES`; UI Management подтверждал удаление `Yes/No`. | `HB.ServerSideComponents/Security/HBTablespaceCollection.cs:106-120`, `HB.Management/Internal/TablespacesListView.cs:137-148` |
| Ограничение | `SystemDbInitializer.Initialize()` пересоздаёт системные таблицы (`DROP TABLE`), инкрементальных миграций системной БД нет. | `src/HB.Infrastructure.Data/Migration/SystemDbInitializer.cs` |
| Ограничение | В `LoginInfo.Tablespaces` нет идентификаторов — верхний узел знает только имя ТП. | `src/HB.Contracts/LoginInfo.cs:7`, `src/HB.Client.Tree/ComponentModel/TreeContracts.cs:69` |

## Область изменений (scope)

**Входит:**

- команда «Удалить» в контекстном меню `TablespaceNode` и `AdminTablespaceInfoNode`;
- подтверждение удаления с именем ТП и предупреждением о безвозвратном удалении данных;
- сервисный метод `IHbAdminService.DeleteTablespaceAsync(int id)`, репозиторные методы удаления записи ТП и ACL по `ObjectId`;
- удаление физической БД (если она существует) с защитой от удаления системной/служебной БД;
- HTTP-эндпоинт `DELETE /api/admin/tablespaces/{id}` и его remote-реализация;
- обновление `HbTreeContext` (сброс кеша сессии и списка ТП) и обновление дерева после удаления;
- тесты `HB.Bootstrap.Tests`, `HB.Server.Tests`, `HB.Client.Tree.Tests`, расширение `--selftest`, документация.

**Не входит:**

- переименование ТП и редактирование строки подключения;
- удаление записей/сущностей внутри рабочей БД;
- управление правами и членством (используется существующий ACL-механизм);
- закрытие уже открытых вкладок DockPanel удалённого ТП (см. риски);
- миграция существующих системных БД к новым ограничениям схемы.

## Ключевые решения

### 1. Семантика «Удалить»: каталог + ACL + физическая БД

- Удаление считается окончательным: после удаления табличное пространство исчезает из `dbo.Tablespaces` и недоступно для `Login`/`Open` всем пользователям, включая `root`.
- `DeleteTablespaceAsync(int id)`:
  1. `var tablespace = await _tablespaces.FindByIdAsync(id)`; если `null` — идемпотентный выход без ошибки (повторный/устаревший вызов безопасен).
  2. Определить эффективную строку подключения: если `ConnectionString` пустая — использовать то же соглашение, что `HbSessionFactory.OpenCore`: `Server=(localdb)\MSSQLLocalDB;Database=<Name>;Integrated Security=true;TrustServerCertificate=true`.
  3. Защита: разобрать строку через `SqlConnectionStringBuilder`; запретить удаление БД, имя которой совпадает с именем системной БД (`_systemConnection.GetSystemConnectionString()`) или с `master`/`model`/`msdb`/`tempdb` (case-insensitive) — бросать `HbException("Нельзя удалить системную базу данных.")`.
  4. Удалить БД, если она существует: подключиться к `master` на том же сервере (из строки подключения, `InitialCatalog = ""`), проверить `DB_ID(@name)`; при наличии выполнить `ALTER DATABASE [<name>] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [<name>];`, экранируя `]` в имени. Если БД нет (`DB_ID` = NULL) — шаг пропустить (повтор после сбоя). Ошибки SQL обернуть в `HbException("Не удалось удалить базу данных «...»: ...")`; запись каталога при этом не удалять, чтобы можно было повторить.
  5. Удалить ACL: `_acl.RemoveByObjectAsync(id)` (явно, не полагаясь только на `ON DELETE CASCADE` старой системной БД).
  6. Удалить запись: `_tablespaces.RemoveAsync(id)`.
- Порядок «сначала БД, затем каталог» выбран так, чтобы при ошибке `DROP DATABASE` пользователь видел ошибку, а ТП оставалось в списке для повтора; при успехе БД, но сбое удаления записи повторный вызов увидит отсутствующую БД и добьёт запись.
- Альтернатива «только снять регистрацию, БД оставить» отклонена: она оставляет осиротевшие LocalDB-базы и не соответствует legacy-удалению и смыслу команды «Удалить».

### 2. Репозитории и сервис

`ITablespaceRepository` (`src/HB.Application/ITablespaceRepository.cs`) добавить:

```csharp
Task RemoveAsync(int id);
```

`TablespaceRepository` (`src/HB.Infrastructure.Data/Repositories/TablespaceRepository.cs`) — удаление по `Id` через короткоживущий `HbDbConnection`, по образцу `AclRepository`:

```csharp
using var db = new HbDbConnection(_provider.GetSystemConnectionString());
await db.GetTable<TablespaceRecord>().Where(r => r.Id == id).DeleteAsync().ConfigureAwait(false);
```

`IAclRepository` (`src/HB.Application/IAclRepository.cs`) добавить:

```csharp
Task RemoveByObjectAsync(int objectId);
```

`AclRepository` — `DeleteAsync`-подобное удаление строк с `ObjectId == objectId` (аналог `RemoveBySubjectAsync`).

`IHbAdminService` (`src/HB.Application/IHbAdminService.cs`) добавить:

```csharp
Task DeleteTablespaceAsync(int id);
```

`HbAdminService` (`src/HB.Bootstrap/HbAdminService.cs`) — реализовать по алгоритму раздела 1; для `DROP DATABASE` добавить приватный helper, переиспользующий `Sanitize`/`DeriveMaster`-подход и `Microsoft.Data.SqlClient` (уже подключён). Существующий `CreateTablespaceAsync` не меняется.

### 3. HTTP-сервер и remote-клиент

`src/HB.Server/Program.cs`, `MapAdminEndpoints`:

```csharp
app.MapDelete("/api/admin/tablespaces/{id:int}", async (IHbSessionFactory factory, HttpContext ctx, int id) =>
{
    if (!IsRoot(ctx)) return Results.Forbid();
    try
    {
        var admin = GetAdmin(factory);
        await admin.DeleteTablespaceAsync(id);
        return Results.Ok();
    }
    catch (HbException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
}).RequireAuthorization();
```

Гейт `IsRoot` сохраняет поведение остальных админ-эндпоинтов: без токена — 401, не-root — 403. Запросовое тело не требуется, `Requests.cs` не меняется.

`RemoteAdminService` (`src/HB.Infrastructure.Remote/RemoteAdminService.cs`):

```csharp
public Task DeleteTablespaceAsync(int id) => DeleteAsync("/api/admin/tablespaces/" + id);
```

### 4. Узлы дерева и команда

`src/HB.Client.Tree/Nodes/Nodes.cs`:

- `TablespaceNode`:
  - сохранить `public string TablespaceName => _tablespace;` (или уже используемое имя);
  - добавить `Commands`: команду `DeleteTablespaceCommand` возвращать только при `Context?.IsRoot == true`, иначе пустой набор;
  - в `Name`/`ImageKey`/`GetChildren` поведение не меняется.
- `AdminTablespacesNode.GetChildren`: передавать в `AdminTablespaceInfoNode` сервис, `t.Id`, имя, строку подключения:
  `Child(new AdminTablespaceInfoNode(_admin, t.Id, t.Name, t.ConnectionString))`.
- `AdminTablespaceInfoNode`:
  - поля `_admin`, `_id`, `_name`, `_connection`; свойства `Admin`, `TablespaceId`, `TablespaceName`;
  - `Commands => new HbTreeNodeCommand[] { new DeleteTablespaceCommand() }`.
- `AdminTablespacesNode`/`AdminNode` остаются без новых команд (у контейнера уже есть «Создать»/«Обновить»).

`src/HB.Client.Tree/Commands/AdminCommands.cs` — новый `DeleteTablespaceCommand`:

- `Name => "Удалить"`, `ImageKey => HbIcons.Delete` (иконка уже есть, контекстное меню подхватывает её через `HbTreeNodeCommand.ImageKey`).
- Поддерживает оба типа узла:
  - `AdminTablespaceInfoNode info` → `(admin, id, name) = (info.Admin, info.TablespaceId, info.TablespaceName)`;
  - `TablespaceNode ts` → имя `ts.TablespaceName`; админ-сервис получить через helper `ResolveAdminService(node.Context)` (аналог `AdminNode.ResolveAdmin`: сессионный `IHbAdminService` первого доступного ТП, иначе `Factory.GetSystemService(typeof(IHbAdminService))`); если сервис недоступен — сообщение об ошибке и выход; `id` найти через `admin.GetTablespacesAsync()` сопоставлением `Name` с именем узла (`StringComparison.OrdinalIgnoreCase`); если ТП уже нет — обновить дерево и выйти.
- Подтверждение: `MessageBox.Show` (YesNo, Question) с текстом вида `Удалить табличное пространство «<name>»? База данных и все её данные будут удалены безвозвратно.`; при `No` — выход.
- Вызов `admin.DeleteTablespaceAsync(id).GetAwaiter().GetResult()` в `try/catch`: ошибки (`HbException`, SQL, сеть) показывать `MessageBox.Show(..., "Табличные пространства", MessageBoxButtons.OK, MessageBoxIcon.Error)` без падения приложения.
- После успеха:
  - `context.RemoveTablespace(name)` (см. раздел 5) — до обновления дерева;
  - обновить ветки дерева: родителя узла, а также видимые корневые секции `TablespacesNode`, `AdminTablespacesNode` и `AdminAclNode` (ACL-записи удалённого ТП могли отображаться). Для этого добавить helper, поднимающийся по `tree.GetParent` до корня и вызывающий `tree.Refresh` для найденных видимых секций (по образцу `MembershipCommandHelper.Refresh`); если секция свёрнута/не видна — обновить её при следующем раскрытии достаточно обновления родителя.
  - если удалённое ТП было единственным/текущим, дальнейшие попытки открыть его сессию должны давать штатную ошибку «Табличное пространство недоступно или не существует» (`HbSessionFactory.OpenCore`), а не использовать кеш.

### 5. Обновление `HbTreeContext` после удаления

`src/HB.Client.Tree/ComponentModel/TreeContracts.cs`:

- `TablespaceSessionRegistry`: добавить `public void Remove(string tablespace)` — если сессия есть, вызвать `Dispose()` и удалить из словаря.
- `HbTreeContext`: добавить `public void RemoveTablespace(string name)`:
  - `_registry.Remove(name)`;
  - обновить `Login.Tablespaces = Login.Tablespaces.Where(t => !string.Equals(t, name, StringComparison.OrdinalIgnoreCase)).ToList();` (`LoginInfo.Tablespaces` имеет сеттер).
- Это делает верхнюю ветку `TablespacesNode` согласованной после `Refresh`, а `AdminNode.ResolveAdmin` при отсутствии ТП переходит на fallback `Factory.GetSystemService`.

### 6. `--selftest`

`src/HB.Client.Tree/Program.cs`, `RunSelftest`:

- добавить `CheckTablespaceDelete(adminService)` рядом с `CheckAcl`/`CheckMemberships`;
- создать временное ТП с уникальным именем `del_selftest_<guid8>` через `CreateTablespaceAsync` (создаёт отдельную LocalDB-каталог), при необходимости выдать ему ACL;
- найти его `Id` в `GetTablespacesAsync`, вызвать `DeleteTablespaceAsync(id)`, проверить:
  - запись исчезла из `GetTablespacesAsync`;
  - ACL-записи с этим `ObjectId` отсутствуют;
  - повторный `DeleteTablespaceAsync(id)` не бросает (идемпотентность);
- в `finally` при ошибке попытаться удалить ТП повторно/очистить;
- вывести `SELFTEST tablespace delete: OK`; при нарушении — исключение (ненулевой код выхода), как в остальных проверках;
- запускать только на изолированной паре LocalDB с явными `--system-db`/`--tenant-db`/`--data-dir` (см. риски: проверка создаёт и удаляет БД).

## Пошаговый план реализации

### Этап 1. Data/Application

1. Добавить `RemoveAsync(int id)` в `ITablespaceRepository` и `TablespaceRepository`.
2. Добавить `RemoveByObjectAsync(int objectId)` в `IAclRepository` и `AclRepository`.
3. Добавить `DeleteTablespaceAsync(int id)` в `IHbAdminService`.
4. Реализовать `DeleteTablespaceAsync` в `HbAdminService`: поиск, guards, удаление БД, очистка ACL, удаление записи.

### Этап 2. HTTP + remote

1. Добавить `DELETE /api/admin/tablespaces/{id:int}` в `MapAdminEndpoints` с гейтом `IsRoot` и `HbException` → 400.
2. Реализовать `DeleteTablespaceAsync` в `RemoteAdminService`.

### Этап 3. Клиент дерева

1. Добавить удаление сессии/ТП в `HbTreeContext`/`TablespaceSessionRegistry`.
2. Обновить `TablespaceNode`, `AdminTablespacesNode`, `AdminTablespaceInfoNode` в `Nodes.cs`.
3. Добавить `DeleteTablespaceCommand` и helper обновления секций в `AdminCommands.cs`.

### Этап 4. Тесты и selftest

1. Расширить `Program.RunSelftest` проверкой удаления ТП.
2. Добавить интеграционные тесты в `tests/HB.Bootstrap.Tests`.
3. Добавить HTTP-тесты в `tests/HB.Server.Tests`.
4. Обновить fake `IHbAdminService` в существующих тестах `HB.Client.Tree.Tests` (добавить метод интерфейса) и добавить тесты узлов/команды.
5. Прогнать сборку/тесты/selftest.

### Этап 5. Документация

1. Обновить `docs/adr/0012-admin-branch.md`: в списке мутаций админ-сервиса появился `DeleteTablespaceAsync`, в HTTP-разделе — `DELETE /api/admin/tablespaces/{id}`.
2. Добавить ADR (например, `docs/adr/0032-tablespace-delete.md`): семантика удаления каталога/ACL/БД, guards от системных БД, идемпотентность, поведение с активными сессиями.
3. Обновить `docs/PROJECT-OVERVIEW.md` (раздел администрирования/табличных пространств).
4. После реализации зафиксировать durable-факт в Relate (`ProjectMemory`).

## Тестирование и проверка

### Интеграционные тесты `HB.Bootstrap.Tests` (LocalDB)

1. **`Admin_DeleteTablespace_RemovesCatalogAclAndDatabase`**:
   - создать временное ТП через `CreateTablespaceAsync("del_test_" + guid)`; получить его `Id`; выдать ACL временному пользователю (или проверить, что записей ACL нет);
   - вызвать `DeleteTablespaceAsync(id)`;
   - `GetTablespacesAsync()` не содержит ТП; `GetAclAsync()` не содержит записей с `ObjectId == id`; через `master` проверить `DB_ID` = NULL;
   - повторный вызов `DeleteTablespaceAsync(id)` не бросает;
   - в `finally` удалить временного пользователя и (если ещё существует) БД/запись.
2. **`Admin_DeleteTablespace_ProtectsSystemDatabase`**:
   - зарегистрировать через SQL строку `Tablespaces` с `ConnectionString` системной БД; `DeleteTablespaceAsync` → `HbException`; запись и системная БД остались;
   - удалить тестовую строку в `finally`.
3. **`Admin_DeleteTablespace_MissingId_IsIdempotent`**:
   - `DeleteTablespaceAsync(несуществующий id)` завершается без исключения.

### HTTP-тесты `HB.Server.Tests`

1. **`Admin_DeleteTablespace_OverHttp`**:
   - через `RemoteAdminService` создать временное ТП, затем `DeleteTablespaceAsync(id)`; `GetTablespacesAsync()` не содержит; повторный вызов успешен; БД удалена (проверка через `master`).
   - в `finally` — очистка.
2. **`Admin_DeleteTablespaceEndpoint_RequiresRoot`** (или расширить `Admin_AclEndpoints_RequireRoot`):
   - без токена → 401; токен не-root → 403; root → 200.

### Тесты `HB.Client.Tree.Tests` (без БД, fake `IHbAdminService`)

- Обновить fake-реализации `IHbAdminService` в `AdminAclNodeTests.cs` и `AdminMembershipNodeTests.cs` (добавить `DeleteTablespaceAsync` → `NotSupportedException`).
- Новый тест узлов:
  - `TablespaceNode` при `Context.IsRoot == true` содержит `DeleteTablespaceCommand` с `Name == "Удалить"` и `ImageKey == HbIcons.Delete`; при `IsRoot == false` команда отсутствует;
  - `AdminTablespaceInfoNode` содержит `DeleteTablespaceCommand`, хранит `Admin`/`TablespaceId`/`TablespaceName`;
  - `AdminTablespacesNode.GetChildren()` передаёт `Id` из DTO.
- Тест `HbTreeContext.RemoveTablespace`: имя удаляется из `Login.Tablespaces`, кешированная сессия удаляется из реестра (с fake `IHbSessionFactory`).

### Проверка вручную

- запуск на изолированной паре LocalDB (`--system-db`/`--tenant-db`/свежий `--data-dir`), вход `ADMIN`;
- ПКМ по `Домашняя бухгалтерия — ADMIN / Табличные пространства / <новое ТП>` → «Удалить» → подтверждение → узел исчез, БД удалена, у не-root пользователя пропал доступ;
- то же из `Администрирование / Табличные пространства / <ТП>`;
- проверить, что для не-root пользователя в верхней ветке команды «Удалить» нет;
- проверить, что при ошибке удаления БД (например, нет прав) показывается сообщение, запись в каталоге остаётся;
- проверить, что узел ACL очистился от записей удалённого ТП.

### Команды проверки

```powershell
dotnet build HB.Migration.sln
dotnet test HB.Migration.sln
dotnet run --project src/HB.Client.Tree -- --selftest --system-db <новое_имя> --tenant-db <новое_имя> --data-dir <свежий_каталог> --tablespace <новое_имя>
```

Учесть известные ограничения: тесты требуют запущенный `MSSQLLocalDB`, используют фиксированные имена тестовых БД и удаляют их; не запускать параллельно; `--selftest`/`--demo` пересоздают таблицы в указанных БД, поэтому только изолированные имена.

## Риски и краевые случаи

- **Безвозвратное удаление данных**: `DROP DATABASE` уничтожает БД и все данные; обязательны явное подтверждение с именем ТП и предупреждением. Нельзя запускать тесты/selftest на рабочей БД (`HB_Primary_*`).
- **Активные подключения и вкладки**: `SET SINGLE_USER WITH ROLLBACK IMMEDIATE` разорвёт соединения других клиентов; открытые вкладки DockPanel удалённого ТП останутся с прежним узлом/контекстом и при операциях получат ошибку БД. В обязательный объём входит сброс кеша сессии в `HbTreeContext`; закрытие вкладок можно добавить отдельно через расширение `HbDockService`.
- **Удаление последнего/текущего ТП**: после удаления `Context.Tablespaces` может стать пустым; `AdminNode.ResolveAdmin` переходит на `Factory.GetSystemService`, верхняя ветка `TablespacesNode` пуста. Администратор может создать новое ТП.
- **Права и занятость БД**: `DROP DATABASE` может не выполниться из-за прав/блокировок; ошибка возвращается пользователю, запись каталога не удаляется (повтор возможен). В локальном LocalDB-контексте требуются права на `ALTER/DROP DATABASE`.
- **Старые системные БД**: явный `RemoveByObjectAsync` не зависит от наличия FK `FK_Acl_Tablespace` с каскадом; при отсутствии ограничения в старой БД ACL всё равно очищается.
- **Идентификация ТП на верхнем узле**: `TablespaceNode` знает только имя; сопоставление с `AdminTablespaceDto` идёт по имени (имена уникальны в `dbo.Tablespaces`). Если ТП уже удалён другим администратором, команда обновляет дерево и не падает.
- **Права доступа**: верхний узел `Табличные пространства` виден и не-root пользователям; команда «Удалить» показывается только при `IsRoot`, серверный эндпоинт дополнительно проверяет `role: root`.
- **Гонки/повтор**: удаление идемпотентно; при конкурентном удалении возможен `HbException`/SQL-ошибка — показывается пользователю, дерево обновляется.
- **Артефакты тестов**: `CreateTablespaceAsync` создаёт каталог `HB_<sanitized>` в `%TEMP%\kilo\hb-tablespaces`; уникальные имена и очистка в `finally` обязательны.

## Критерии готовности

- В контекстном меню узла `Домашняя бухгалтерия — <пользователь> / Табличные пространства / <имя>` (только для `root`) и узла админ-ветки `Администрирование / Табличные пространства / <имя>` есть пункт «Удалить» с иконкой `HbIcons.Delete`.
- По команде показывается подтверждение; после подтверждения ТП удаляется из `dbo.Tablespaces` и ACL, физическая БД удаляется (с защитой системных БД); дерево и `HbTreeContext` обновляются; ошибки показываются без падения.
- Работает в `inproc` и по HTTP: `DELETE /api/admin/tablespaces/{id}` с гейтом `root` (401/403/400/200); `RemoteAdminService.DeleteTablespaceAsync` реализован.
- Сборка `HB.Migration.sln` без ошибок; тесты зелёные; `--selftest` выводит `SELFTEST tablespace delete: OK`; ручная проверка на изолированной паре LocalDB пройдена.
- Документация (`ADR-0012`, новый ADR, `PROJECT-OVERVIEW`) актуализирована.
