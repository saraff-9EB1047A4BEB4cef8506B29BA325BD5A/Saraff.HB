# ADR-0005: Отчёты (дерево + OLAP)

- Статус: принято
- Дата: 2026-09-18

## Контекст

Перенос подсистемы отчётов из legacy `HB.ServerSideComponents.Reports` на новый стек.

## Решения

### 1. Контракты (HB.Contracts)

- `IHbReporter : IDisposable` — дерево отчёта: `IReadOnlyList<ReportNodeDto> GetReportNodes(string? path)` (вместо legacy `string[]` формата `"Имя: Сумма"`).
- `IHbReportProvider : IDisposable` — `IHbReporter GetReporter(DateTime? start, DateTime? end)`.
- `IHbOlapReport : IDisposable` — метаданные куба (`DimensionName`, `DetailLevel`, `RowFields`/`ColumnFields`/`PageFields`, `DataField`, `ConsolidationFunction`) + `IReadOnlyList<OlapRowDto> GetData()`.
- `IHbOlapReportProvider : IDisposable` — `IHbOlapReport[] GetOlapReports(level, start, end)`.
- DTO: `ReportNodeDto { Name, Sum, HasChildren }`, `OlapRowDto { RowHeaders[], Value }`.
- Перечисления: `HbOlapDetailLevel { Year, Quarter, Month }`, `HbOlapConsolidationFunction { Max, Min, Sum, Avg, Count }`.

### 2. Реализация (HB.Infrastructure.Reports)

`TransactionsReportProvider` (per-session, `Component`, регистрируется через `[assembly: HbBindService]`):
- `GetReporter(...)` → `TransactionsReporter` (дерево «оборот по счётам»): уровень 0 — счета с суммой операций (дебет или кредит); уровень 1 (путь = имя счёта) — даты с суммами. Path-lazy-loading, как в legacy.
- `GetOlapReports(...)` → `TransactionsOlapReport` («обороты по времени»): группировка транзакций по времени (Год/Квартал/Месяц), строки — временной период, значение — сумма.

### 3. Семантика суммы

Для счёта «оборот» = сумма `Amount` транзакций, где счёт выступает дебетом ИЛИ кредитом (активность по счёту). Для OLAP — сумма `Amount` всех транзакций за период.

### 4. Сборка и DI

`HB.Infrastructure.Reports` зависит от `Contracts`/`Domain`/`Application`/`Abstracts` (репозитории — порты из Application; linq2db-сущности не используются). Сборка регистрируется per-session: `HbSessionFactory.Open` дополнительно `Load`'ит сборку Reports в nested-контейнер.

### 5. Отложено

Точная семантика legacy-отчётов (магические префиксы счетов `'1'`, `'20.%'`, `'2.%'`, иерархия «валюта→вид→наименование») привязана к legacy-модели кодов счетов. Она будет воспроизведена на этапе восстановления доменных моделей (расходы/доходы/валюта/депозиты/обязательства) и ETL.

## Обновление: каталог OLAP (2026-12-22)

Вместо одного отчёта об оборотах провайдер предлагает семь представлений из старого клиента. В `OlapRowDto` значения измерений передаются отдельно: `RowHeaders`, `ColumnHeaders` и `PageHeaders` соответствуют полям одноимённых осей в метаданных отчёта. Денежные значения разных валют образуют отдельные серии.

HTTP-клиент запрашивает метаданные через `GET /api/olap?catalog=true`, а данные выбранного отчёта — через `GET /api/olap?code=...`, используя стабильный код из каталога, не зависящий от языка интерфейса. Оба запроса принимают `level`, `start` и `end`; перечисление каталога не требует расчёта строк. Без параметров выбора ответ по-прежнему содержит один объект отчёта.
