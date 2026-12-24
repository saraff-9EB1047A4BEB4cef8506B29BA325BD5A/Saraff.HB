# ADR-0024: Докинг в `HB.Client.Tree` на `Saraff.DockPanelSuite` 4.0.0

- Статус: принято
- Дата: 2026-12-21

## Контекст

ADR-0013 заменил полноценный DockPanelSuite упрощённым tabbed-докингом:
`CloseableTabControl` (`TabControl` с owner-draw крестиками) и `HbDockService`,
добавлявший `TabPage` с независимым `HbTreeControl`. Требуется вернуть полноценный
докинг: перетаскивание, причаливание к сторонам, плавающие окна, auto-hide и закрытие
панелей.

## Решения

### 1. Пакеты и тема

- В `Directory.Packages.props` добавлены версии, в `src/HB.Client.Tree/HB.Client.Tree.csproj` —
  `PackageReference`:
  - `Saraff.DockPanelSuite` 4.0.0 (сборка `WeifenLuo.WinFormsUI.Docking.dll`, пространство имён
    `WeifenLuo.WinFormsUI.Docking` сохранено; есть цель `net8.0-windows7.0`);
  - `Saraff.DockPanelSuite.ThemeVS2026` 4.0.0 (зависит от базового 4.0.0).
- `System.Configuration.ConfigurationManager` 10.0.0 (и его транзитивные зависимости) приходят
  через `PackageReference`, отдельно не подключаются.
- Базовый пакет не содержит конкретной темы: без `DockPanel.Theme` вызов `DockContent.Show(...)`
  бросает `ArgumentException`. `DockPanel.Theme` назначается **до** первого `Show`.
- Используется тема `VS2026LightTheme` из `ThemeVS2026` 4.0.0. В пакете 4.0.0 доступны только
  `VS2026LightTheme` и `VS2026DarkTheme`; класса `VS2026BlueTheme` в нём нет. Уточнено ADR-0025:
  тема выбирается `HbThemeManager` по настройке пользователя (`VS2026LightTheme`/`VS2026DarkTheme`),
  а при переключении докинг-область пересобирается.

### 2. Компоновка главного окна

- `TreeMainForm` вместо `CloseableTabControl` содержит `DockPanel` (`Dock = Fill`,
  `Theme = VS2026LightTheme`/`VS2026DarkTheme` по ADR-0025, `DocumentStyle = DocumentStyle.DockingWindow`,
  `DefaultFloatWindowSize = 800×600`) и создаёт `HbDockService` над ним.
- Корневое дерево «Дерево» размещается в `TreeDockContent` с `closable: false`: без кнопки
  закрытия, `AllowEndUserDocking = false`, `DockAreas = Document`; закрытие дополнительно
  запрещается в `OnFormClosing`.
- Новый файл `TreeDockContent.cs` — наследник `DockContent`, обёртка над `HbTreeControl`:
  задаёт `Text`/`TabText`/`ToolTipText`, `CloseButton`, `AllowEndUserDocking`, `DockAreas`,
  `ShowHint = DockState.Document`. Дочерние панели открываются с
  `DockAreas = Float | DockLeft | DockRight | DockTop | DockBottom | Document`.
- `HbDockService.OpenNode(node, context)` сохраняет контракт `IHbDockService`: создаёт
  `HbTreeControl` и `TreeDockContent` с `closable: true`, вызывает
  `content.Show(_dockPanel, DockState.Document)`, затем `control.LoadTree(context, node)`.
  Каждый вызов открывает новую панель; «Открыть в новом окне» по-прежнему открывает
  документ-вкладку, которую пользователь может перетащить, причалить или сделать плавающей.

### 3. Жизненный цикл и освобождение ресурсов

- `HbTreeControl` переопределяет `Dispose(bool)`: останавливает и освобождает `_pollTimer`,
  отписывается от всех `IHbDataChangeNotifier`, очищает `_subscribed`, освобождает `_toolTip`.
- `TreeMainForm` переопределяет `Dispose(bool)`: освобождает все `DockContent` из снимка
  `DockPanel.Contents`, затем `DockPanel` и тему (`ThemeBase` — `Component`).
- `CloseableTabControl.cs` удалён вместе с записью в `HB.Client.Tree.csproj.user`.

## Последствия

- Докинг в `HB.Client.Tree` поддерживает вкладки, причаливание к четырём сторонам, плавающие окна,
  auto-hide и закрытие дочерних панелей; корневая панель «Дерево» не закрывается пользователем.
- Устранена существовавшая утечка таймера опроса и подписок на изменения данных при закрытии
  панели/приложения.
- Раскладка докинга не сохраняется и не восстанавливается между запусками (`SaveAsXml`/`LoadFromXml`
  не используются) — возможный следующий этап.
- Тема `VS2026BlueTheme` недоступна в `Saraff.DockPanelSuite.ThemeVS2026` 4.0.0; при необходимости
  синей темы потребуется отдельный пакет/тема.

## Проверка

- `dotnet restore HB.Migration.sln` — успешно, новые пакеты из NuGet.
- `dotnet build HB.Migration.sln --no-restore -v minimal` — 0 предупреждений, 0 ошибок.
- `dotnet test HB.Migration.sln --no-build --no-restore -v minimal` — 12/12 тестов пройдено.
- `HB.Client.Tree --selftest` на изолированной паре баз LocalDB — `SELFTEST OK`.
- Offscreen STA-смоук `TreeMainForm`: тема `VS2026LightTheme`, корень `Дерево` (`CloseButton=False`),
  открытие дочерней панели, докинг `DockRight`, закрытие с освобождением — без исключений.
