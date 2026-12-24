# ADR-0025: Тёмная тема в `HB.Client.Tree`

- Статус: принято
- Дата: 2026-12-21

## Контекст

`HB.Client.Tree` (WinForms, `net8.0-windows`) поддерживал только светлую тему:
`TreeMainForm` жёстко создавал `VS2026LightTheme`, а UI-настройки не хранились.
В .NET 8 WinForms нет API тёмной темы. При этом в окружении установлены SDK и рантайм
.NET 10, а `HB.Client.Tree` и так исполнялся на .NET 10 через `<RollForward>Major</RollForward>`
(ADR-0003). В .NET 10 подтверждены `Application.SetColorMode(SystemColorMode)`,
`Application.SystemColorMode`, `Application.IsDarkModeEnabled` и
`ControlStyles.ApplyThemingImplicitly`; проверено, что `SetColorMode` меняет системные цвета
и обновляет уже созданные формы.

## Решения

### 1. TFM клиента — `net10.0-windows`

`src/HB.Client.Tree/HB.Client.Tree.csproj` переведён на `net10.0-windows`. Остальные проекты
решения остаются на `net8.0`/`netstandard2.0` и совместимы как зависимости. Это уточняет
политику TFM из ADR-0003 для `HB.Client.Tree`. Пакеты `Saraff.DockPanelSuite` 4.0.0 и
`Saraff.DockPanelSuite.ThemeVS2026` 4.0.0 содержат цель `net10.0-windows`.

### 2. Модель темы и применение

- `Theming/HbThemePreference.cs` — `System`, `Light`, `Dark` (по умолчанию `System`).
- `Theming/HbThemeManager.cs` — единая точка применения:
  - `Application.SetColorMode(SystemColorMode.System | Classic | Dark)`;
  - `IsDark = Application.IsDarkModeEnabled`;
  - `Palette` — текущая `HbThemePalette` (Light/Dark);
  - `CreateDockTheme()` — `VS2026LightTheme` или `VS2026DarkTheme`.
- В `Program.Main` тема применяется **до** создания `TreeLoginForm` и `TreeMainForm`.
  `TreeMainForm` дополнительно вызывает `HbThemeManager.Apply` для переданного предпочтения.
- Стандартные формы и контролы (`Label`, `TextBox`, `ComboBox`, `DateTimePicker`, `Button`,
  `ListView`, `ToolTip`, меню, `Form`) получают тёмное оформление штатно от .NET 10 и не
  раскрашиваются вручную.

### 3. Настройки

- `Theming/UiSettingsService.cs` хранит `{ "theme": "System" | "Light" | "Dark" }` в
  `%APPDATA%\SARAFF\HB 3.0\ui-settings.json` — отдельно от общих с сервером
  `currency-settings.json`.
- Отсутствующий, повреждённый или неизвестный theme трактуется как `System`; запись
  устойчива к ошибкам файловой системы.
- Аргумент запуска `--theme system|light|dark` переопределяет тему на сессию и не
  записывается в `ui-settings.json`.

### 4. DockPanelSuite и переключение в UI

- В `TreeMainForm` добавлено меню «Вид → Тема» с пунктами «Как в системе», «Светлая»,
  «Тёмная» и отметкой текущего выбора.
- Выбор сохраняется в `ui-settings.json` и применяется сразу: `HbThemeManager.Apply`
  переключает цветовой режим и системные цвета, после чего докинг-область пересобирается
  с новой темой (`VS2026LightTheme`/`VS2026DarkTheme`).
- При пересборке соблюдается порядок освобождения ADR-0024: контенты → `DockPanel` → `ThemeBase`.
  Открытые дочерние вкладки закрываются, корневое дерево «Дерево» открывается заново;
  раскладка докинга между запусками по-прежнему не сохраняется.
- Пункты меню и форма перекрашиваются штатно после смены цветового режима.

### 5. Палитра и иконки

- `Theming/HbThemePalette.cs` содержит токены Light/Dark для собственных поверхностей:
  `HbTreeControl` использует `Surface`/`TextPrimary` для `ListView` и `ToolTipBack`/`ToolTipText`
  для подсказок.
- `HbImageProvider.Build(HbThemePalette)` использует отдельный набор цветов для тёмной темы;
  для светлых заливок в тёмной теме текст и рамка иконки становятся тёмными для контраста.
- `HbTreeControl` владеет созданным `ImageList` и освобождает его в `Dispose` вместе с
  отпиской от уведомлений и таймером.

## Последствия и ограничения

- `HB.Client` (второй WinForms-клиент) и legacy-решение остаются светлыми: scope — только
  `HB.Client.Tree`. Общий `HbPeriodDialog.cs`, линкуемый в `HB.Client`, не получил зависимостей
  от типов темы `HB.Client.Tree`.
- Стандартный `MessageBox` остаётся системным и может не соответствовать тёмной теме; в первой
  итерации он не заменялся.
- В режиме `System` смена темы ОС при запущенном приложении не отслеживается через
  `SystemEvents`: новое значение применяется при следующем запуске или переключении темы.
- Высокая контрастность отдельно не настраивалась; системные цвета не переопределяются.
- Тёмная тема требует .NET 10 SDK/рантайм для сборки/запуска `HB.Client.Tree`.

## Проверка

- `dotnet build HB.Migration.sln -v minimal` — 0 предупреждений, 0 ошибок.
- `dotnet test HB.Migration.sln --no-build --no-restore -v minimal` — 26/26 тестов, включая
  новый `tests/HB.Client.Tree.Tests` (14 тестов: настройки темы, палитра/иконки, переключение
  темы и пересборка докинга, создание форм в тёмной теме).
- `HB.Client.Tree --selftest` на изолированной паре LocalDB — `SELFTEST OK`.
- Offscreen STA smoke проверяет `TreeMainForm` (меню, порядок `MenuStrip`/`DockPanel`,
  смена темы Light/Dark/System, сохранение настройки, тема DockPanel, цвета `ListView`).
