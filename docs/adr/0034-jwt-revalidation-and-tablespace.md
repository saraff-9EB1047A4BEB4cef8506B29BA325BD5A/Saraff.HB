# ADR-0034: Усиление JWT-аутентификации и проверки табличного пространства

- Статус: принято
- Дата: 2026-12-22
- Дополняет/уточняет: ADR-0004, ADR-0009, ADR-0012, ADR-0033

## Контекст

HTTP-адаптер (`HB.Server`) использовал самописный JWT с dev-ключом по умолчанию (`Jwt:Key` с fallback-строкой в `Program.cs`), сроком жизни 12 часов и без возможности отзыва. Роли брались из claims токена: `IsRoot(ctx)` проверял claim `role == "root"`, а админ-эндпоинты получали `IHbAdminService` через `GetSystemService` без перепроверки пользователя в БД. После смены пароля, удаления пользователя или снятия членства в группе `root` ранее выданный токен продолжал действовать до истечения срока.

Табличное пространство из заголовка `X-Hb-Tablespace` фактически уже проверялось в `HbSessionFactory.OpenCore` через `ITablespaceService.GetAvailableAsync` (root видит все, остальные — по ACL с учётом групп), но отказ бросал общий `HbException`, который эндпоинты превращали в `401`, пустой заголовок не валидировался, а при пустом `ConnectionString` в fallback-строку подключения подставлялся сырой заголовок вместо канонического имени табличного пространства.

## Решения

### 1. Конфигурация JWT

- Добавлен `JwtOptions` (`src/HB.Server/JwtOptions.cs`): ключ `Jwt:Key` обязателен, проверяется на непустоту и минимальную длину 32 байта (HS256); при нарушении `BuildApp` падает с `InvalidOperationException` (fail-fast).
- Dev-значение по умолчанию удалено. Ключ задаётся через env `Jwt__Key`, `dotnet user-secrets` (в `HB.Server.csproj` добавлен `<UserSecretsId>homebuh-server</UserSecretsId>`) или аргументы командной строки; в `appsettings.json` хранятся только несекретные параметры:
  - `Jwt:AccessTokenLifetime` — `00:15:00` (15 минут);
  - `Jwt:RefreshTokenLifetime` — `7.00:00:00` (7 дней);
  - `Jwt:ClockSkew` — `00:00:30`.
- Refresh lifetime должен быть больше access lifetime; в тестах `ClockSkew` можно задать `00:00:00` для проверки истечения токена.

### 2. Access- и refresh-токены

- `JwtTokenService` выпускает пару токенов: access и refresh (HS256, `nbf`/`exp`, `sub`, `role` только в access, `token_type = access|refresh`, `stamp`).
- `stamp` — `HEX(SHA256(PasswordHash))` субъекта, вычисляется в `AuthenticationService.ResolvePrincipalAsync` и доступен через `IHbPrincipal.SecurityStamp`; `HbSessionFactory.Login` возвращает каноническое `LoginInfo.UserName` и `SecurityStamp`. Схема БД не меняется: при смене/сбросе пароля `PasswordHash` меняется, а вместе с ним и `stamp`.
- `POST /api/auth/login` возвращает `{ token, refreshToken, roles, tablespaces }`.
- `POST /api/auth/refresh` принимает `{ refreshToken }`, проверяет подпись, срок и `token_type = refresh`, затем перечитывает пользователя и сверяет `stamp`. При успехе выдаёт новую пару с актуальными ролями; иначе `401`.
- `POST /api/auth/change-password` после успешной смены пароля возвращает новую пару токенов (с новым `stamp`), чтобы текущий клиент продолжил работу, а старые токены стали недействительными.

### 3. Перепроверка пользователя и ролей по БД

- В `JwtBearerEvents.OnTokenValidated` на каждом запросе:
  - требуется `token_type = access` (refresh-токен нельзя использовать как Bearer);
  - пользователь перечитывается через `IAuthenticationService.ResolveAsync(sub)`;
  - `stamp` сравнивается с текущим `SecurityStamp` за постоянное время (`CryptographicOperations.FixedTimeEquals`);
  - `ClaimsPrincipal` пересобирается с `sub` и **свежими** ролями из БД (`nameType = "sub"`, `roleType = "role"`).
- Удаление пользователя, смена/сброс пароля и изменение членства в группах действуют на уже выданные токены без перелогина.
- Админ-эндпоинты объединены в `MapGroup("/api/admin").RequireAuthorization("root")` с политикой `RequireRole("root")`; ручные проверки `IsRoot(ctx)` удалены.

### 4. Строгая проверка `X-Hb-Tablespace`

- `ReadIdentity` требует ровно один непустой заголовок `X-Hb-Tablespace`; иначе `HbTablespaceHeaderException` → `400 { error }` (обрабатывается middleware в `Program.BuildApp`). `ReadUser` используется в `change-password`, где табличное пространство не нужно.
- `HbSessionFactory.OpenCore` при недоступном/несуществующем табличном пространстве бросает `HbTablespaceAccessException : HbException`; серверное middleware отображает его в `403 { error }`. Эндпоинты данных пропускают это исключение мимо своих `catch (HbException)` через `when (ex is not HbTablespaceAccessException)`.
- В `HbSessionContext.Tablespace` и в fallback-строку подключения DefaultDatabase подставляется каноническое `tablespaceInfo.Name`, а не сырой заголовок.
- Локальный режим (`HbSessionFactory.Open`) сохраняет поведение, но для недоступного табличного пространства теперь бросает `HbTablespaceAccessException` (обновлены тесты `HB.Bootstrap.Tests`).

### 5. Клиент `HB.Infrastructure.Remote`

- Добавлен `HbTokenProvider`: хранит access/refresh в памяти, `TryRefreshAsync` под `SemaphoreSlim` вызывает `/api/auth/refresh` и обновляет пару; при неудаче очищает токены.
- `RemoteHttp.SendAsync` добавляет `Bearer` из провайдера; при `401` один раз обновляет токен и повторяет запрос. `RemoteClientBase`, `RemoteAdminService`, `RemoteAuthenticationService` и все `Remote*Service` принимают `HbTokenProvider` вместо строки токена; `HbRemoteSessionFactory` создаёт провайдер и заполняет его при `Login`; `RemoteAuthenticationService` обновляет пару из ответа `change-password`.

## Проверка

- `HB.Server.Tests` (25/25): новые `TablespaceHeader_IsValidatedWithProperStatusCodes`, `RefreshToken_RenewsAccessAndIsNotAcceptedAsAccess`, `ExpiredAccessToken_IsRejectedAndClientRefreshesIt`, `PasswordChange_InvalidatesExistingTokensAndIssuesNewPair`, `RoleChanges_ApplyToExistingTokenWithoutRelogin`, `RemovedUser_TokenIsRejected`, `BuildApp_RejectsMissingOrShortJwtKey`; `BuildApp` в тестах получает `Jwt:Key`.
- `HB.Bootstrap.Tests` (25/25) — обновлены ожидания `HbTablespaceAccessException`.
- `HB.Client.Tree.Tests` (58/58).
- `--selftest` inproc (изолированная LocalDB): все проверки OK, включая `SELFTEST change password: OK`.
- `--selftest --transport http`: `SELFTEST change password: OK`; далее падает на существующем `CheckAccountProperties` (400 вместо ожидаемого `HbException` в HTTP-адаптере — вне scope ADR).

## Последствия и ограничения

- Для запуска `HB.Server` теперь обязательно задан `Jwt:Key` (без него старт невозможен); ранее выданные токены без `stamp`/`token_type` недействительны.
- Refresh-токены не имеют серверного списка/отзыва по одному: отзыв происходит через смену/сброс пароля, удаление пользователя или смену ключа; logout-эндпоинта нет.
- Валидация на каждом запросе добавляет чтение пользователя/членств из системной БД; при необходимости — кэш с инвалидацией.
- Ротация ключа требует перезапуска сервера и инвалидирует все токены; для многоинстансного развёртывания потребуется общий секрет/JWKS.
- Пароль по-прежнему передаётся в теле `login`/`change-password` и требует HTTPS в продакшене.
