# ADR-0029: Saraff.IoC 2.0.0 и возврат перехвата через IListener

- Статус: принято
- Дата: 2026-12-21
- Уточняет: ADR-0001, ADR-0003

## Контекст

В Saraff.IoC 1.0.15.745 перехват `[ProxyRequired]`/`IListener` не работал на .NET 8
(`GetGenericTypeDefinition` для не-обобщённого интерфейса и неоднозначность
`DispatchProxy.Create`); из-за этого ADR-0003 отказывался от перехвата.
В версии 2.0.0 эти дефекты исправлены: `DispatchProxy` создаётся корректно, listener
получает вызовы `OnInvoking`/`OnInvoked`/`OnCatch` и может управлять результатом через
`InvocationResult` (`NotHandled` или `FromResult`).

## Решения

### 1. Обновление пакета

- `Saraff.IoC` обновлён до `2.0.0` в `Directory.Packages.props` и в проверочном проекте
  `spikes/SaraffIoCSpike` (26 проверок PASS).
- Legacy API (`Bind<TService,T>`, `Load(assembly)`, `CreateNestedContainer`,
  `IServiceProvider.GetService`) и `Component`-требование сохранены; `IConfiguration`
  разделён на функциональные группы, но `HbIoCConfiguration` реализует нужные свойства
  без изменений структуры.

### 2. Адаптация контракта listener

- В `HB.Abstracts` добавлен `HbInvocationResult` (`Handled`/`Value`, `NotHandled`,
  `FromResult`), `IHbListener` возвращает его вместо прежних `object`/`Exception`.
- `HbIoCConfiguration` преобразует `HbInvocationResult` в `Saraff.IoC.InvocationResult`;
  контрактные сборки (`HB.Abstracts`) не получают зависимости от пакета IoC.

### 3. `HbListener` (HB.Bootstrap)

- Реализован `HbListener : Component, IHbListener`.
- `OnInvoking` проверяет `[HbRequiresRole]` на методе интерфейса/реализации и на типе
  реализации. Проверка выполняется только при наличии `IHbSessionContext` (сессионный
  контейнер); корневой контейнер считается доверенным composition root. При нехватке роли
  возвращается `HbException` (для `Task`/`Task<T>` — faulted task).
- `OnCatch` разворачивает `TargetInvocationException`, чтобы через прокси сохранялся
  исходный тип исключения (`HbException`, `SqlException` и т. п.).
- В корневом контейнере привязан `HbListener()` без контекста, в сессионном nested-
  контейнере — `HbListener(IHbSessionContext)`.

### 4. Где включён перехват

- `[HbProxyRequired]` включён на сервисах Application: `AccountsService`,
  `TransactionsService`, `CurrencyBalanceService`, `BaseCurrencyService`.
- `HbAdminService` помечен `[HbProxyRequired]` и `[HbRequiresRole("root")]`.
  - В nested-контейнере сессии зарегистрирован собственный `IHbAdminService`; поэтому
    `session.GetService<IHbAdminService>()` проверяет роль `root` через listener.
  - Корневой `IHbAdminService` (`GetSystemService`) остаётся доступен доверенным
    потребителям (сервер уже проверяет `IsRoot`, HTTP-гейт `role: root`); дерево
    `AdminNode` предпочитает сессионный административный сервис.

## Проверка

- `dotnet build HB.Migration.sln` — 0 предупреждений / 0 ошибок.
- `dotnet test HB.Migration.sln --no-restore` — 53/53 (Bootstrap 16, Server 10,
  Client.Tree 25, Data 2), включая новые тесты `HbListenerTests` (роль, доверенный
  listener, сохранение типа исключения) и `SessionScopedAdminService_RequiresRootRole`.
- `dotnet run --project spikes/SaraffIoCSpike` — 26 PASS / 0 FAIL: перехват, generic-
  proxy, short-circuit, исключение через прокси.
- `--selftest` на изолированной паре LocalDB: `SELFTEST acl/membership/deposit/liability/
  denomination: OK`, `edit/delete: True`.

## Последствия

- Перехват снова доступен для сквозных задач (ролевая авторизация, логирование,
  преобразование исключений), но решение ADR-0003 о явных проверках в HTTP-гейте,
  транзакциях `IUnitOfWork` и синхронизации сохраняется.
- Проксированные сервисы не должны полагаться на приведение прокси к `Component`/
  `IComponent` (прокси — сгенерированный `DispatchProxy`); экземпляры по-прежнему
  отслеживаются контейнером по исходному `Component`.
