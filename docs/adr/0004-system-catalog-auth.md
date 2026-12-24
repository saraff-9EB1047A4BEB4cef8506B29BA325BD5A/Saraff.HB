# ADR-0004: Системный каталог и аутентификация

- Статус: принято
- Дата: 2026-09-18

## Контекст

Реализуются системный каталог `HB_System`, аутентификация и разрешение «табличное пространство → LocalDB-каталог» в рамках миграции.

## Решения

### 1. Схема системного каталога

`HB_System` (скрипт `db/system/HB_System.sql`) содержит:
- `Subjects(Id, Name unique, Type tinyint, Description, PasswordHash)` — пользователи и группы в одной таблице (`Type`: 0 = User, 1 = Group), как в legacy `USERS`.
- `GroupMemberships(GroupId, SubjectId)` — M:N членство (legacy `SYSAUTHS`).
- `Tablespaces(Id, Name unique, ConnectionString)` — табличное пространство хранит **полную строку подключения** к своей LocalDB-БД.
- `Acl(SubjectId, ObjectId, Permissions int)` — обобщённый ACL; для доступа к табличному пространству `ObjectId` = `Tablespaces.Id`, `Permissions != 0` = разрешено.

### 2. Хранение пароля

Пароль хранится в `Subjects.PasswordHash` как самодостаточная строка:

```
PBKDF2$SHA256$<iterations>$<saltBase64>$<hashBase64>
```

Параметры: PBKDF2-HMAC-SHA256, 100 000 итераций, соль 16 байт, хеш 32 байта. Сравнение через `CryptographicOperations.FixedTimeEquals`. Legacy MD5 не переносится; перенос — через rehash-on-login при ETL (позже).

### 3. Разделение подключений «система» и «тенант»

- Системные репозитории (`SubjectRepository`, `GroupMembershipRepository`, `TablespaceRepository`, `AclRepository`) открывают короткоживущий `HbDbConnection` к `HB_System` на каждый вызов, используя строку из `IHbSystemConnectionStringProvider` (root-привязка).
- Тенантные репозитории используют per-session `IHbDbConnection` из nested-контейнера.

### 4. Разрешение табличного пространства

`HbSessionFactory.Open(user, password, tablespace)`:
1. аутентификация через `IAuthenticationService` (проверка `Subjects.PasswordHash`);
2. `ITablespaceService.GetAvailableAsync` — root видит все табличные пространства, прочие — через ACL и транзитивное членство в группах;
3. строка подключения тенанта берётся из `Tablespaces.ConnectionString` (fallback — `Database=<name>`);
4. создаётся nested-контейнер с реальным principal и тенантным подключением.

### 5. Принципал и роли

`HbPrincipal` (в `HB.Contracts`) — иммутабельный, роли разрешаются транзитивно по `GroupMemberships`. `IPermissionService` реализован как `PrincipalPermissionService` (per-session), читает `IHbSessionContext.Principal`. Компонент регистрируется через `[assembly: HbBindService]` в nested-контейнере.

### 6. Начальное заполнение

`SystemDbInitializer.SeedAdmin(userName, password)` идемпотентно создаёт группу `root` и пользователя `admin` (член `root`) с PBKDF2-хешем переданного пароля. Пароль не зашит в код.
