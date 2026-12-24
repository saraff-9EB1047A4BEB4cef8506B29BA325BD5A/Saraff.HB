# ADR-0016: Остатки по HTTP и бэкфилл CurrencyCode в ETL

- Статус: принято
- Дата: 2026-09-20

## Контекст

Завершение двух отложенных пунктов: авто-обновление остатков в HTTP-режиме и заполнение `CurrencyCode` при импорте legacy-данных.

## Решения

### 1. Остатки по HTTP

- Сервер: `GET /api/balances` и `GET /api/base-currency` (JWT + `X-Hb-Tablespace`), поверх `ICurrencyBalanceService`/`IBaseCurrencyService`.
- Remote: `RemoteCurrencyBalanceService`, `RemoteBaseCurrencyService`; `HbRemoteSession.GetService` возвращает их.
- Дерево: таймер `HbTreeControl` (5 с) периодически вызывает `Refresh` для загруженных `BalancesNode` — авто-обновление в HTTP-режиме (in-proc дополнительно уведомляется мгновенно через notifier). Параметр `asOf` у remote-сервиса не используется (сервер возвращает остатки «на сегодня»).

### 2. Бэкфилл CurrencyCode в ETL

- В `HB.Import` при импорте счетов заполняется `CurrencyCode` по legacy-конвенции кодов: `1`/`1.x` → `BYR` (базовая), `2.x` → ISO-код из наименования (3-буквенный код или словарь русских названий), прочие → `BYR`, группы → `null`.
- Результат на реальных данных: `BYR` — 323, `USD` — 1, `WMB`/`WMR` — 1, `null` (группы) — 20.

## Последствия

- Остатки доступны в обоих транспортах; в HTTP-режиме обновляются опросом (без push).
- Импортированные legacy-данные получают валюту счета, что делает узел «Остатки» рабочим и для ETL-БД.
