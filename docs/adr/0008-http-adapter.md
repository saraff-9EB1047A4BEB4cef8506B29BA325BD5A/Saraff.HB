# ADR-0008: HTTP-адаптер (ASP.NET Core)

- Статус: принято
- Дата: 2026-09-18

## Контекст

Реализация опционального HTTP-транспорта (Вариант C): in-proc по умолчанию, HTTP — альтернатива.

## Решения

### 1. Сервер (`src/HB.Server`, `Sdk.Web`, net8.0)

Minimal API: `GET /api/health`, `GET/POST /api/accounts`, `GET /api/accounts/{id}`, `GET/POST /api/transactions`, `GET /api/report?path=`. Идентификация — заголовки `X-Hb-User`/`X-Hb-Password`/`X-Hb-Tablespace`; каждый запрос открывает сессию (`HbBootstrap` → аутентификация + резолв табличного пространства) и освобождает её. `HbException` → 401.

### 2. Разделение DI

MS DI используется только для хостинга (singleton `IHbSessionFactory`); домен резолвится через Saraff.IoC (nested-контейнер на сессию). Полная замена MS DI не выполняется (Saraff.IoC не является реализацией `Microsoft.Extensions.DependencyInjection`).

### 3. Клиент (`src/HB.Infrastructure.Remote`, net8.0)

`HbRemoteSessionFactory`/`HbRemoteSession` реализуют `IHbSessionFactory`/`IHbSession`; `GetService(Type)` возвращает HTTP-прокси (`RemoteAccountsService`, `RemoteTransactionsService`, `RemoteReportProvider`). JSON — `System.Text.Json` (web-настройки, camelCase).

### 4. Проверка

Интеграционный тест поднимает Kestrel на эфемерном порту (`Program.BuildApp` + `StartAsync`), и через `HbRemoteSessionFactory` выполняет round-trip: счета, транзакции, отчёт.

### 5. Переключение транспорта в клиенте

WinForms-клиент поддерживает флаг `--transport http --server <url>` (по умолчанию `inproc`). Выбор фабрики: `HbBootstrap.CreateSessionFactory(cs)` (in-proc) или `new HbRemoteSessionFactory(url)` (HTTP). Проверено headless-режимом `--selftest` в обоих транспортах.
