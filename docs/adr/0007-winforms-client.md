# ADR-0007: WinForms-клиент

- Статус: принято
- Дата: 2026-09-18

## Контекст

Создание клиентского приложения на новом стеке, демонстрирующего полный путь UI → ядро → LocalDB.

## Решения

### 1. Проект и TFM

`src/HB.Client` — `net8.0-windows`, `<UseWindowsForms>true</UseWindowsForms>`, `OutputType=Exe` (консоль + GUI, чтобы были наблюдаемы `--selftest`/`--demo`). Формы — code-only (без Designer), чтобы избежать переноса `.resx`.

### 2. Зависимости

`Contracts` + `Domain` + `Application` + `Infrastructure.Data` + `Bootstrap`. Композиция — `HbBootstrap.CreateSessionFactory(systemConnectionString)`; разрешение сервисов — `session.GetService<T>()` (расширение `HbSessionExtensions` в Bootstrap).

### 3. Состав

- `Program` — `[STAThread] Main`, парсинг аргументов, запуск `LoginForm`.
- `LoginForm` — имя пользователя/пароль/табличное пространство → `IHbSessionFactory.Open` → `MainForm`.
- `MainForm` — вкладка «Счета и операции» (два `DataGridView`), вкладка «Отчёт» (`TreeView` с ленивой загрузкой по `IHbReporter`).
- `DemoSeeder` — идемпотентное создание демо-БД (система + тенант + admin + примерные счета/операции).

### 4. Режимы

- `--demo` — сидирование демо-данных и запуск GUI.
- `--selftest` — headless-проверка полного пути (сидирование → вход → чтение счетов → печать количества).

### 5. Отложено

Полноценный перенос legacy-форм `HB.Client` (Designer, экспорт в Excel через COM, вкладки расходы/доходы/валюты/депозиты/обязательства) не выполняется 1:1. Экспорт в Excel заменить на OpenXML/ClosedXML. UI-паритет — отдельный этап.
