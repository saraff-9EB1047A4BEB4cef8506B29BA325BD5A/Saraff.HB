# ADR-0026: Узел «Администрирование / Права доступа (ACL)»

- Статус: принято
- Дата: 2026-12-21

## Контекст

В админ-ветке `HB.Client.Tree` узел «Права доступа (ACL)» был доступен только для чтения:
`IHbAdminService.GetAclAsync()` возвращал записи `dbo.Acl`, а узел выводил их списком без
команд выдачи/отзыва. При этом `TablespaceService` уже проверял доступ по `Permissions != 0`
(ADR-0004), а legacy Management позволял выдавать/отзывать табличные пространства пользователям
и группам (запись в `SYSACL`, отзыв — удаление строки).

## Решения

### 1. Модель прав — grant-only

- `AclPermission` (`HB.Domain`): `[Flags]` `None = 0`, `Use = 1`.
- `Permissions` остаётся `int` в домене, DTO и БД. Любое `Permissions != 0` означает «разрешено»
  (совместимость с ADR-0004 и legacy `PERMISSION = -1`), `0` — «прав нет» (не `deny` и не
  перекрывает разрешения групп).
- Выдача записывает `AclPermission.Use` (`1`) в новую запись или обновляет существующую с `0`;
  повторная выдача идемпотентна. Отзыв удаляет строку ACL.
- Права `root` не ограничиваются ACL: `TablespaceService` по-прежнему отдаёт `root` все
  табличные пространства.

### 2. Репозиторий и сервис

- `IAclRepository`: `GetAllAsync`, `FindAsync(subjectId, objectId)`, `AddAsync`, `UpdateAsync`,
  `DeleteAsync(id)`, `RemoveBySubjectAsync(subjectId)`.
- `ITablespaceRepository`: добавлен `FindByIdAsync(id)` для валидации `ObjectId`.
- `IHbAdminService`: `GrantAclAsync(subjectId, objectId, permissions)` и `RevokeAclAsync(id)`.
- `HbAdminService.GrantAclAsync` валидирует `permissions > 0`, существование субъекта и
  табличного пространства, обновляет существующую пару вместо создания дубля; при гонке на
  уникальном индексе перечитывает запись и обновляет её.
- `RevokeAclAsync` идемпотентен (отсутствие записи не ошибка).
- `RemoveSubjectAsync` удаляет членства, затем ACL-записи субъекта, затем субъекта — устраняет
  падение на `FK_Acl_Subject`.

### 3. Схема системной БД

`dbo.Acl`:

- `UNIQUE (SubjectId, ObjectId)` — `UQ_Acl_Subject_Object`;
- `FK_Acl_Subject` → `Subjects(Id)` с `ON DELETE CASCADE`;
- `FK_Acl_Tablespace` → `Tablespaces(Id)` с `ON DELETE CASCADE`.

Скрипт `HB_System.sql` пересоздаёт системные таблицы, поэтому ограничения применяются при
`SystemDbInitializer.Initialize()`. Инкрементальной миграции системной БД нет; сервис не
полагается на ограничения для предотвращения дублей (предварительный `FindAsync`). Для
существующих системных БД при необходимости применяется ручной/идемпотентный DDL после
очистки дублей и сирот.

### 4. HTTP и remote

- `POST /api/admin/acl` — тело `GrantAclRequest { SubjectId, ObjectId, Permissions = 1 }`,
  гейт `role: root`, `HbException` → 400 `{ error }`.
- `DELETE /api/admin/acl/{id:int}` — гейт `role: root`.
- `RemoteAdminService` реализует `GrantAclAsync`/`RevokeAclAsync`; без токена — 401, не-root — 403.

### 5. Клиент дерева

- `AdminAclNode`: команды «Выдать доступ…» и «Обновить»; дочерние записи сортируются по имени
  субъекта, затем ТП, затем `Id`; неизвестные id показываются как `#id`.
- `AdminAclEntryNode` хранит `EntryId`, `SubjectId`, `ObjectId`, имя субъекта/ТП и признак
  группы; иконка `HbIcons.Group`/`HbIcons.User`; значение «разрешено»/«запрещено»; команда
  «Отозвать доступ».
- `AclGrantDialog`: выбор субъекта (пользователь/группа) и табличного пространства; OK
  доступна только после выбора обоих; выдача уже существующей разрешённой пары сопровождается
  сообщением «Доступ уже выдан».
- Ошибки админ-вызовов показываются через `MessageBox`, после успеха дерево обновляется.

## Последствия

- Администратор может управлять ACL из дерева в локальном и HTTP-режимах.
- Изменения сразу влияют на `Login` и `Open` для не-root пользователей (прямые и групповые
  разрешения, транзитивное членство).
- Остаются вне объёма: `deny`/уровни прав, импорт `SYSACL` из Access, матрица эффективных прав.
- Управление членством в группах реализовано отдельно в ADR-0027.
