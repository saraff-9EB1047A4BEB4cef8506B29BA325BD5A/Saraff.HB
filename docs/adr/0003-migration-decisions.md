# ADR-0003: Решения миграции (greenfield, TFM, отказ от перехвата)

- Статус: принято
- Дата: 2026-09-18

## Контекст

Проведены спайки Фазы 0 (Saraff.IoC, LocalDB + linq2db) и проверка окружения. Выявлены ограничения, требующие корректировки исходного плана.

## Решения

### 1. Greenfield-strangler вместо рефакторинга legacy на месте

Legacy-решение (.NET Framework 2.0, COM/Office-ссылки, `System.EnterpriseServices`) не собирается в текущем окружении (доступен только .NET SDK 10, нет `msbuild.exe` и целевых пакетов .NET Framework). Новое ядро строится как новые SDK-style проекты рядом; legacy-проекты не модифицируются. Перенос функциональности — через вертикальные срезы.

### 2. Политика Target Framework

- `HB.Contracts`, `HB.Abstracts` — `netstandard2.0` (стабильная контрактная поверхность, совместима с Saraff.IoC).
- `HB.Domain`, `HB.Application`, `HB.Infrastructure.*`, `HB.Bootstrap`, тесты — `net8.0` (`HB.Client` — `net8.0-windows`; `HB.Client.Tree` — `net10.0-windows`, см. ADR-0025).
- Исполняемые и тестовые проекты добавляют `<RollForward>Major</RollForward>` — на машине установлен только рантайм .NET 10.
- Дата в домене/контрактах — `DateTime` (не `DateOnly`, чтобы не ломать netstandard2.0-контракты).

### 3. Отказ от перехвата Saraff.IoC (proxy/listener)

> Уточнено ADR-0029: после обновления до Saraff.IoC 2.0.0 перехват `IListener`/`[ProxyRequired]` восстановлен и используется для ролевой авторизации (`[HbRequiresRole]`) и сохранения типов исключений; явные проверки в HTTP-гейте, транзакции и синхронизация остаются.

`IoC.IListener`/`[ProxyRequired]` в Saraff.IoC 1.0.15.745 не работает на .NET 8 (ошибки `DispatchProxy`). Следствия:

- Кастомные `HbBindServiceAttribute` и `HbServiceRequiredAttribute` через `IoC.IConfiguration` используются (проверены).
- `HbProxyRequiredAttribute` и `IHbListener` **не используются** для security/logging/транзакций.
- Авторизация — явные проверки ролей в Application-сервисах (`IPermissionService`).
- Логирование — явные вызовы, без method-interception.
- Транзакции — явный `ITransactionScope`/`IDbTransaction` в Application.
- Синхронизация — явный `SemaphoreSlim`/`lock` при необходимости.

### 4. Контроль версий — SVN

Продолжаем использовать SVN. В локальном окружении `svn` CLI отсутствует, поэтому агенты выполняют только файловые изменения; `svn add`/branch/commit/`svn:ignore` выполняются отдельно клиентом пользователя.

## Последствия

- Слой Application не может полагаться на перехват; его интерфейсы явно возвращают/принимают DTO из `HB.Contracts`.
- Дизайн сессии: корневой `ServiceContainer` + nested-контейнер на сессию; `Bind` даёт singleton, транзиентность — через `CreateInstance`.
- Необходим поздний шаг интеграции с пользовательским SVN-клиентом (ветка, теги, ignore).
