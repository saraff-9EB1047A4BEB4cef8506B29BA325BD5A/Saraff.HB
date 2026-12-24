# ADR-0012: Админ-ветка (полная)

- Статус: принято
- Дата: 2026-09-19

## Контекст

Встраивание администрирования в дерево с командами мутаций и поддержкой HTTP.

## Решения

### 1. Админ-сервис

- `IHbAdminService` (`HB.Application`) — чтение (пользователи/группы/членства/ТП/ACL, в DTO без пароля) и мутации (`CreateUserAsync`, `CreateGroupAsync`, `AddMembershipAsync`, `RemoveMembershipAsync`, `RemoveSubjectAsync`, `ResetPasswordAsync`, `CreateTablespaceAsync`, `DeleteTablespaceAsync`, `GrantAclAsync`, `RevokeAclAsync`).
- `HbAdminService` (`HB.Bootstrap`, root) — поверх репозиториев; пароли — PBKDF2; создание ТП — `DbMigrator` (каталог `HB_<name>`, файлы в temp); `RemoveSubjectAsync` очищает членства и ACL перед удалением субъекта; `DeleteTablespaceAsync` удаляет БД (`SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE`), ACL и запись каталога (ADR-0032).

### 2. ДТО и репозитории

- `AdminSubjectDto`/`AdminMembershipDto`/`AdminTablespaceDto`/`AdminAclDto` (`HB.Contracts`) — без хэша пароля.
- Мутации репозиториев: `ISubjectRepository.AddAsync/RemoveAsync/UpdatePasswordAsync`, `IGroupMembershipRepository.FindAsync/AddAsync/DeleteAsync/RemoveBySubjectAsync`, `ITablespaceRepository.AddAsync/FindByIdAsync/RemoveAsync`, `IAclRepository.FindAsync/AddAsync/UpdateAsync/DeleteAsync/RemoveBySubjectAsync/RemoveByObjectAsync`.

### 3. Авторизация и вход

- `IHbSessionFactory.Login(user, password)` → `LoginInfo { Roles, Tablespaces }` (заменил `GetAvailableTablespaces`).
- JWT теперь содержит `role`-claims; `POST /api/auth/login` возвращает `{ token, roles, tablespaces }`.
- Дерево: `IsRoot` = `Login.Roles.Contains("root")` (работает и in-proc, и HTTP).

### 4. HTTP-админка

- Сервер: `/api/admin/users|groups|memberships|tablespaces|acl` (GET/POST/DELETE), гейт `role: root` (403 иначе); ACL-мутации — `POST /api/admin/acl` (`{ subjectId, objectId, permissions }`, по умолчанию `permissions = 1`) и `DELETE /api/admin/acl/{id}`; членство — `POST /api/admin/memberships` (`{ groupId, subjectId }`) и `DELETE /api/admin/memberships/{id}` (ADR-0027); удаление ТП — `DELETE /api/admin/tablespaces/{id}` (ADR-0032).
- `RemoteAdminService` (`HB.Infrastructure.Remote`) — HTTP-клиент; `HbRemoteSessionFactory.GetSystemService(typeof(IHbAdminService))` возвращает его.

### 5. Команды дерева

Создать пользователя, Создать группу, Сбросить пароль, Удалить, Создать табличное пространство, Удалить (табличное пространство; также на верхнем узле `Домашняя бухгалтерия — <пользователь> / Табличные пространства / <имя>` для `root`), Выдать доступ…, Отозвать доступ, Добавить в группу…, Добавить участника…, Исключить из группы (контекстное меню узлов; `IHbTree.GetParent` для обновления родителя после удаления).

## Ограничения

- Массовое редактирование членства (несколько участников за один диалог) не реализовано; добавление и исключение выполняются по одной записи.
- `CreateTablespaceAsync` использует temp-каталог для файлов.
- Инкрементальных миграций системной БД нет: новые ограничения `dbo.Acl` и `dbo.GroupMemberships` применяются при пересоздании системной БД (`SystemDbInitializer.Initialize`).
