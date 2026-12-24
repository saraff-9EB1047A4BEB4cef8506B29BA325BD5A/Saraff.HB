# ADR-0032: Удаление табличного пространства из дерева

- Статус: принято
- Дата: 2026-12-22
- Расширяет: ADR-0012

## Контекст

В контекстном меню узлов табличных пространств не было команды «Удалить»:

- верхний узел `Домашняя бухгалтерия — <пользователь> / Табличные пространства / <имя>` (`TablespaceNode`) — только чтение;
- узел админ-ветки `Администрирование / Табличные пространства / <имя>` (`AdminTablespaceInfoNode`) — без команд;
- `IHbAdminService` не имел удаления ТП, `ITablespaceRepository` — удаления записи, `IAclRepository` — очистки по `ObjectId`, а HTTP — `DELETE /api/admin/tablespaces/{id}`.

Legacy `RemoveTablespace` удалял файл БД и запись `TABLESPACES`, а UI подтверждал удаление.

## Решения

### 1. Семантика удаления

- Команда «Удалить» (`DeleteTablespaceCommand`, `HbIcons.Delete`) добавляется на `TablespaceNode` (только при `Context.IsRoot == true`) и `AdminTablespaceInfoNode`.
- Перед удалением показывается подтверждение `Yes/No` с именем ТП и предупреждением о безвозвратном удалении базы данных и всех её данных.
- `IHbAdminService.DeleteTablespaceAsync(int id)`:
  1. Ищет запись `Tablespaces`; при отсутствии — идемпотентный выход.
  2. Определяет строку подключения (пустая — соглашение `HbSessionFactory`: LocalDB, `Database=<Name>`).
  3. Запрещает удаление системной БД (`_systemConnection`) и `master`/`model`/`msdb`/`tempdb` — `HbException`.
  4. Удаляет БД, если она существует: `ALTER DATABASE [name] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [name]`. Ошибка SQL → `HbException`; запись каталога не удаляется, чтобы можно было повторить.
  5. Выполняет `IAclRepository.RemoveByObjectAsync(id)` (явно, не полагаясь на каскад в старых системных БД).
  6. Удаляет запись `ITablespaceRepository.RemoveAsync(id)`.
- Порядок «сначала БД, затем каталог» обеспечивает повторяемость при сбоях: повторный вызов пропускает отсутствующую БД и завершает удаление записи.
- Альтернатива «снять только регистрацию, БД оставить» отклонена: оставляет осиротевшие LocalDB-базы и не соответствует смыслу команды.

### 2. HTTP и remote

- `DELETE /api/admin/tablespaces/{id:int}` с гейтом `role: root` (без токена 401, не-root 403); `HbException` → `400 { error }`; без тела запроса.
- `RemoteAdminService.DeleteTablespaceAsync(int id)` → `DELETE /api/admin/tablespaces/{id}`.

### 3. Клиент дерева

- `AdminTablespaceInfoNode` хранит `IHbAdminService`, `Id`, имя и строку подключения; `AdminTablespacesNode` передаёт `Id` из DTO.
- `DeleteTablespaceCommand` для `TablespaceNode` резолвит `IHbAdminService` (сессия первого ТП или `Factory.GetSystemService`) и ищет `Id` по имени в `GetTablespacesAsync()`; если ТП уже удалено — обновляет дерево без ошибки.
- После успеха `HbTreeContext.RemoveTablespace(name)` удаляет кешированную сессию (`TablespaceSessionRegistry.Remove`) и имя из `Login.Tablespaces`, затем обновляются видимые секции `TablespacesNode`, `AdminTablespacesNode`, `AdminAclNode`.
- Ошибки показываются `MessageBox` без падения приложения.

### 4. Проверка

- `HB.Bootstrap.Tests`: `Admin_DeleteTablespace_RemovesCatalogAclAndDatabase`, `Admin_DeleteTablespace_ProtectsSystemDatabase`, `Admin_DeleteTablespace_MissingId_IsIdempotent`.
- `HB.Server.Tests`: `Admin_OverHttp_DeletesTablespace`, проверки 401/403 в `Admin_AclEndpoints_RequireRoot`.
- `HB.Client.Tree.Tests`: `TablespaceDeleteNodeTests` (команда только для root, идентичность админ-узла, очистка `HbTreeContext`).
- `--selftest`: `SELFTEST tablespace delete: OK`.
- В `HttpAdapterIntegrationTests.DisposeAsync` добавлен `SqlConnection.ClearAllPools()` после удаления тестовых БД: переиспользуемый пул соединений к пересоздаваемой БД мог исчерпываться при последовательных тестах.

## Ограничения

- `DROP DATABASE` уничтожает данные безвозвратно и разрывает активные соединения (`ROLLBACK IMMEDIATE`).
- Открытые вкладки DockPanel удалённого ТП остаются с прежним контекстом и получают ошибки БД; закрытие таких вкладок автоматически не выполняется.
- Инкрементальных миграций системной БД нет; явная очистка ACL не зависит от наличия FK в старой БД.
