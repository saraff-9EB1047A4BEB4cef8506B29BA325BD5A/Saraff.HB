# ADR-0017: Вкладки, период и настройки провайдеров валют

- Статус: принято
- Дата: 2026-09-20

## Контекст

Доработка `HB.Client.Tree`: закрытие вкладок, подменю периода, настройки провайдеров валют.

## Решения

### 1. Закрытие вкладок

`CloseableTabControl : TabControl` (owner-draw «×» на вкладках, событие `TabCloseRequested`). Главная вкладка «Дерево» незакрываемая (`IsClosable(index) => index > 0`). Закрытие — в `TreeMainForm` (удаление вкладки + dispose контрола).

### 2. Подменю «Период…»

`HbTreeNodeCommand` дополнен `Items` (вложенные пункты) и виртуальным `Invoke`; `HbTreeControl` строит вложенные `ToolStripMenuItem`. Периоды: «Текущий/Прошлый/Позапрошлый» → «Месяц/Квартал/Год» + «Произвольный…» (форма). `HbPeriod.Kind` дополнен `QuarterBeforeLast`, `YearBeforeLast`; расчёт кварталов через `AddMonths` (исправлен отрицательный индекс квартала).

### 3. Настройки провайдеров валют

- `CurrencySettings { EnabledProviders[], Currencies[] }` (Contracts) + `ICurrencySettingsService` (Load/Save) + `CurrencySettingsService` (JSON `%APPDATA%\SARAFF\HB 2.0\currency-settings.json`), root-привязка в Bootstrap.
- Админ-узел «Провайдеры валют»: провайдеры (вкл/выкл), валюты (вкл/выкл, порядок «Вверх/Вниз»). По умолчанию — все включены (пустые списки = всё).
- Корневой узел «Валюты» показывает включённые провайдеры и выбранные валюты в порядке, группируя по провайдеру.

## Проверка

Сборка 0 предупреждений, тесты 7/7, selftest `balances=2, activeBase=BYN`; GUI запускается.
