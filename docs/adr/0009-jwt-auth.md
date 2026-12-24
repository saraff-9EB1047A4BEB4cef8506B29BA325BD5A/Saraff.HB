# ADR-0009: JWT-аутентификация HTTP-адаптера

- Статус: принято
- Дата: 2026-09-18

## Контекст

Замена передачи пароля в заголовках `X-Hb-*` на JWT.

## Решения

### 1. Логин

`POST /api/auth/login` (тело `{ user, password, tablespace }`): проверка через `IHbSessionFactory.Open` (с немедленным dispose), при успехе — выдача JWT `{ token }`. Ошибка → 401.

### 2. Токен

HS256, симметричный ключ из конфигурации `Jwt:Key` (dev-значение по умолчанию, подлежит замене). Claims: `sub` = имя пользователя, `tablespace` = табличное пространство. Срок — 12 ч. `MapInboundClaims = false`.

### 3. Защищённые endpoint'ы

JWT bearer + `.RequireAuthorization()`. Идентификация берётся из claims (`sub`, `tablespace`), сессия открывается через `IHbSessionFactory.OpenTrusted(user, tablespace)` — без пароля.

### 4. Доверенное открытие сессии

Добавлены `IHbSessionFactory.OpenTrusted(user, tablespace)` и `IAuthenticationService.ResolveAsync(user)` (резолв principal без проверки пароля). `HbSessionFactory` выносит общую логику в `OpenCore(principal, tablespace)`.

### 5. Remote-клиент

`HbRemoteSessionFactory.Open` → `POST /api/auth/login` → токен; последующие вызовы — `Authorization: Bearer <token>`. Неверный пароль → `HbException`.

## Последствия

- Пароль больше не передаётся на каждый запрос.
- `OpenTrusted` — доверительная граница (используется только после валидации подписи JWT).
- Dev-ключ подписи зашит как fallback; для production — секрет-менеджер/конфигурация.
