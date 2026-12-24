# План: поддержка тёмной темы в `HB.Client.Tree`

## Цель

Добавить продуктовому WinForms-клиенту `HB.Client.Tree` (версия 3.0) поддержку светлой, тёмной и системной темы:

- окно входа, главное окно с `DockPanelSuite`, дерево, все формы операций и диалоги;
- переключение темы из UI с сохранением выбора между запусками;
- корректный выбор темы до создания первого окна;
- минимальные изменения за пределами `HB.Client.Tree`.

## Текущее состояние (диагностика)

| Место | Факт |
|---|---|
| `src/HB.Client.Tree/HB.Client.Tree.csproj` | `TargetFramework` = `net8.0-windows`, `UseWindowsForms=true`. В среде установлены SDK 8 и 10, рантаймы .NET 8 и .NET 10; проекты исполняются на .NET 10 через `<RollForward>Major</RollForward>` (ADR-0003). |
| `.NET 8 WinForms` | Нет API тёмной темы: в `System.Windows.Forms.dll` 8.0.34 нет `Application.SetColorMode`/`SystemColorMode`. |
| `.NET 10 WinForms` | В `Microsoft.WindowsDesktop.App.Ref` 10.0.11 подтверждены `Application.SetColorMode(SystemColorMode)`, `Application.SystemColorMode`, `Application.IsDarkModeEnabled`, `SystemColorMode { Classic, Dark, System }`, `ControlStyles.ApplyThemingImplicitly`. |
| `src/HB.Client.Tree/TreeMainForm.cs:19` | Тема DockPanelSuite захардкожена: `new VS2026LightTheme()`. |
| `Saraff.DockPanelSuite.ThemeVS2026` 4.0.0 | Подтверждены классы `VS2026LightTheme` и `VS2026DarkTheme` (ADR-0024). |
| `src/HB.Client.Tree/*.cs` | Все формы code-only, без Designer; явных цветов почти нет — стандартные `Label`, `TextBox`, `ComboBox`, `DateTimePicker`, `Button`, `ListView` наследуют системную отрисовку. |
| `src/HB.Client.Tree/HbTreeControl.cs:362-381` | `ListView` (`View.Details`), `ToolTip`, контекстное меню создаются без настройки цветов; `ContextMenuStrip` — динамически в `OnMouseUp` (`:524`). |
| `src/HB.Client.Tree/ComponentModel/HbImageProvider.cs:66-107` | Иконки — цветные квадраты с белой буквой; цвета `DarkSlateBlue`, `Indigo`, `Firebrick`, `DarkMagenta` и др. имеют низкий контраст на тёмном фоне. `ImageList` строится один раз (`:110`, `HbTreeControl.cs:369`). |
| `src/HB.Client.Tree/TreeLoginForm.cs`, `AddExpenseForm.cs`, `AddProfitForm.cs`, `CurrencyOperationForm.cs`, `DepositOperationForm.cs`, `LiabilityOperationForm.cs`, `Dialogs.cs`, `HbPeriodDialog.cs` | Формы и диалоги, которые должны одинаково выглядеть в обеих темах. |
| `src/HB.Client/HB.Client.csproj:12-13` | Второй клиент `HB.Client` линкует `HbPeriod.cs` и `HbPeriodDialog.cs` из `HB.Client.Tree`; изменения в общем файле не должны ломать его сборку. |
| Настройки | UI-настройки не хранятся. Есть только общий с сервером `%APPDATA%\SARAFF\HB 3.0\currency-settings.json` (`CurrencySettingsService`), смешивать с ним тему не нужно. |
| `MessageBox.Show` | ~17 вызовов в формах и диалогах; стандартный Win32 `MessageBox` может не поддерживать тёмное оформление. |

## Область изменений (scope)

**Входит:**

- `HB.Client.Tree`: тема, настройки, главное окно, дерево, иконки, формы, диалоги;
- новая инфраструктура темы внутри `HB.Client.Tree`;
- точечные правки общей документации (`docs/adr`, `docs/PROJECT-OVERVIEW.md`).

**Не входит:**

- `HB.Client` (второй WinForms-клиент) и legacy-решение `HomeBuh_2.0` — остаются без изменений;
- сервер, контракты, домен, инфраструктура данных;
- изменение поведения команд, данных и раскладки докинга;
- сохранение/восстановление раскладки `DockPanelSuite` (по-прежнему отсутствует, ADR-0024);
- полноценная поддержка режима высокой контрастности (не должна ломаться, но отдельная проверка/этап).

## Ключевые решения

### 1. Перевести `HB.Client.Tree` на `net10.0-windows` и использовать встроенную тёмную тему WinForms

- Изменить TFM только у `HB.Client.Tree` (`net10.0-windows`). Остальные проекты решения остаются на `net8.0`/`netstandard2.0` и совместимы как зависимости.
- `Saraff.DockPanelSuite` 4.0.0 уже содержит цель `net10.0-windows`, `ThemeVS2026` — тоже.
- В `Program.Main` до создания любых форм вызвать:
  - `ApplicationConfiguration.Initialize()`;
  - `Application.SetColorMode(SystemColorMode.Dark | Classic | System)` по выбранной теме.
- Это даёт штатное тёмное оформление `Button`, `TextBox`, `ComboBox`, `DateTimePicker`, `ListView`, меню, тултипов и системных скроллбаров без ручной раскраски каждого контрола и без набора P/Invoke.
- Требуется новый ADR (предлагается `0025-dark-theme.md`), уточняющий/заменяющий пункт ADR-0003 о `net8.0-windows` для клиента.

**Альтернатива, если повышение TFM неприемлемо:** остаться на `net8.0-windows` и делать всё вручную — собственная палитра, `DwmSetWindowAttribute` для заголовка, `SetWindowTheme`/uxtheme для скроллбаров, owner-draw для заголовков `ListView`. Кода больше, качество ниже (календарь `DateTimePicker`, выпадающие списки `ComboBox`, `MessageBox`), поэтому не рекомендуется.

### 2. Модель темы

Новый тип `HbThemePreference` / `HbThemeMode`: `System`, `Light`, `Dark`.

- `System` разрешается при старте через системную настройку (`Application.SystemColorMode`; при необходимости fallback — реестр `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme`).
- Начальное значение по умолчанию — `System`.
- Разрешение темы выполняется один раз в `Program` до создания форм; тема передаётся в главное окно и доступна через менеджер темы.

### 3. Единая палитра для собственных поверхностей

Ввести `HbThemePalette` с токенами (пример):

- `WindowBack`, `Surface`, `SurfaceAlt`, `Border`;
- `TextPrimary`, `TextSecondary`, `DisabledText`;
- `SelectionBack`, `SelectionText`, `Accent`;
- `InputBack`, `InputText`.

Светлая палитра — текущие системные цвета; тёмная — согласованная с `VS2026DarkTheme` (нейтральные тёмно-серые поверхности, светлый текст, синий акцент). Палитра применяется только к тому, что не покрывается встроенной тёмной темой WinForms: иконки, при необходимости — `ListView`, `ToolTip`, `ContextMenuStrip`, собственные подписи/панели. Не дублировать цвета по формам.

### 4. Тема DockPanelSuite

- Светлая — `VS2026LightTheme`, тёмная — `VS2026DarkTheme`.
- Тема назначается `DockPanel.Theme` **до** первого `Show` контента (требование ADR-0024).
- При переключении темы пересобрать докинг-область главной формы: корректно освободить `DockContent` из `DockPanel.Contents`, старую тему, сам `DockPanel`, создать заново с новой темой и заново открыть корневое дерево «Дерево». Открытые дочерние вкладки при этом закрываются — это допустимо, так как раскладка между запусками не сохраняется; ограничение зафиксировать в ADR.

### 5. Хранение настройки

Новый клиентский сервис `UiSettingsService` в `HB.Client.Tree`:

- файл `%APPDATA%\SARAFF\HB 3.0\ui-settings.json` (рядом с общими настройками, но отдельно от `currency-settings.json`);
- содержимое: `{ "theme": "System" | "Light" | "Dark" }`;
- чтение — устойчивое к отсутствию/битому JSON, fallback `System`;
- запись — с созданием каталога и `try/catch`, ошибки не должны ронять приложение;
- путь можно переопределить параметром запуска/для тестов (например, `--settings-dir`) или внедрением зависимости.

### 6. UI переключения

- В `TreeMainForm` добавить `MenuStrip` с пунктом «Вид → Тема» и тремя radio-пунктами: «Как в системе», «Светлая», «Тёмная». Сейчас меню в главной форме нет; при добавлении сохранить `DockPanel` с `Dock = Fill`.
- Выбор сохраняется в `ui-settings.json` и применяется сразу (пересозданием докинг-области/формы, см. п. 4 и этап 6) либо, если проверка покажет, что смена `Application.SetColorMode` в процессе не работает для новых окон, — перезапуском главной формы/приложения с сообщением пользователю.
- `TreeLoginForm` применяет уже сохранённую/системную тему при запуске; отдельный селектор на окне входа не обязателен.
- Для проверки и запуска в нужной теме добавить аргумент `--theme system|light|dark` (переопределяет настройку на сессию, в файл не пишется).

### 7. Формы и диалоги

- Все формы `HB.Client.Tree` получают тему автоматически за счёт `Application.SetColorMode`; дополнительно применить `HbThemePalette` к нестандартным/собственным элементам, если они появятся.
- `HbTreeControl` и `HbDockService` создают дерево уже в текущей теме; контракт `IHbDockService` не меняется.
- `HbPeriodDialog` линкуется в `HB.Client`; не добавлять в него зависимости от типов `HB.Client.Tree` без необходимости. Если понадобится ручная раскраска, применять её на стороне вызова в `HB.Client.Tree` либо вынести общий помощник так, чтобы `HB.Client` продолжал собираться.

## Этапы реализации

### Этап 0. Спайк: проверить .NET 10 dark mode и `VS2026DarkTheme`

Небольшая временная проверка (можно в отдельном scratch-проекте или локальной ветке, не коммитить):

1. `Application.SetColorMode(SystemColorMode.Dark)` на `net10.0-windows`.
2. Проверить, как выглядят: `Form`, `Label`, `TextBox`, `ComboBox` (список), `DateTimePicker` (календарь), `Button`, `ListView` (заголовки, выделение, скроллбар), `ToolTip`, `ContextMenuStrip`, `MessageBox`.
3. `DockPanel` с `VS2026DarkTheme`: вкладки, документы, `DockState.DockRight`, `Float`, auto-hide, заголовок плавающего окна.
4. Проверить, можно ли менять `Application.SetColorMode`/тему в рантайме и как это влияет на уже созданные и новые окна.

Результат определяет объём ручных правок палитры и способ live-переключения.

### Этап 1. TFM и инфраструктура темы

- `src/HB.Client.Tree/HB.Client.Tree.csproj`: `net10.0-windows`; проверить, что `RollForward` не мешает.
- Новые файлы (например, `src/HB.Client.Tree/Theming/`):
  - `HbThemePreference.cs` / `HbThemeMode.cs`;
  - `HbThemePalette.cs` (Light/Dark + текущая);
  - `HbThemeManager.cs` (текущая тема, разрешение системной, `ApplyColorMode`, `ApplyTo(Control)` при необходимости);
  - `UiSettings.cs`, `UiSettingsService.cs`.
- `Program.cs`:
  - разбор `--theme`;
  - загрузка `ui-settings.json`;
  - `ApplicationConfiguration.Initialize()`;
  - `Application.SetColorMode(...)` до создания `TreeLoginForm`/`TreeMainForm`;
  - передача темы в формы; при live-переключении — цикл пересоздания главной формы, если выбран этот вариант.

### Этап 2. Главное окно и DockPanelSuite

- `TreeMainForm.cs`:
  - выбрать `VS2026LightTheme`/`VS2026DarkTheme` по текущей теме (фабрика темы);
  - вынести сборку докинг-области в метод, чтобы можно было пересобрать её при смене темы;
  - добавить `MenuStrip` «Вид → Тема»;
  - сохранить корректное освобождение ресурсов по ADR-0024 (`DockContent`, `DockPanel`, `ThemeBase`).
- `HbDockService.cs`: новые `HbTreeControl` создаются в текущей теме; при необходимости передать текущую палитру.
- `TreeDockContent.cs`: проверить цвета фона/вкладок с `VS2026DarkTheme`; правки только при визуальных дефектах.

### Этап 3. Дерево и иконки

- `HbTreeControl.cs`:
  - применить палитру к `_list` (`BackColor`, `ForeColor`; выделение — штатное .NET 10, проверить и при необходимости настроить);
  - `ToolTip` и динамически создаваемый `ContextMenuStrip` — привести к теме (или убедиться, что .NET 10 делает это сам);
  - при смене темы пересоздавать `ImageList` (не забыть освободить старый) или строить его от палитры.
- `HbImageProvider.cs`:
  - `Build(HbThemePalette)` или отдельная тёмная палитра иконок: осветлить тёмные цвета (`DarkSlateBlue`, `Indigo`, `Firebrick`, `DarkMagenta`, `Teal` и т. п.), сохранить различимость и белый контур/букву;
  - при необходимости кэшировать `ImageList` по теме.

### Этап 4. Формы и диалоги

Проверить и при необходимости применить палитру к:

- `TreeLoginForm.cs`;
- `AddExpenseForm.cs` (включая контекстное меню `_article` и `HbExpenseFindDialog`);
- `AddProfitForm.cs`;
- `CurrencyOperationForm.cs`;
- `DepositOperationForm.cs`;
- `LiabilityOperationForm.cs`;
- `Dialogs.cs` (`HbTextPromptDialog.Prompt`, `PromptPassword`, `HbExpenseFindDialog`);
- `HbPeriodDialog.cs` (с учётом линковки в `HB.Client`).

Особое внимание: disabled/read-only поля, подсказки (`_hint`), `ComboBoxStyle.DropDownList`, `DateTimePicker`, `GroupBox` (если появятся).

`MessageBox.Show`: в первой итерации оставить штатный (проверить в спайке, темнеет ли он в .NET 10). Если остаётся светлым и это неприемлемо — отдельным этапом заменить на собственный `HbMessageBox`/`HbMessageDialog` с поддержкой темы; решение зафиксировать.

### Этап 5. Настройки и системная тема

- Сохранение/загрузка `ui-settings.json` как в п. 5.
- Пункты меню «Вид → Тема» с отметкой текущего выбора.
- Опционально: подписка на `Microsoft.Win32.SystemEvents.UserPreferenceChanged` для режима `System` — при смене темы ОС пересобирать тему/показывать уведомление; если не делать в первой итерации, зафиксировать как ограничение.

### Этап 6. Проверка

Автоматически:

1. `dotnet restore HB.Migration.sln`.
2. `dotnet build HB.Migration.sln -v minimal` — 0 ошибок, 0 новых предупреждений; отдельно убедиться, что `HB.Client` (со связанным `HbPeriodDialog.cs`) собирается.
3. `dotnet test HB.Migration.sln --no-build --no-restore -v minimal` — существующие тесты зелёные.
4. `dotnet run --project src/HB.Client.Tree --no-build -- --selftest` и `--currency` — без регрессий.
5. Тесты темы:
   - юнит-тесты `UiSettingsService` (round-trip, отсутствующий/битый файл → `System`, неизвестное значение → `System`);
   - offscreen STA smoke (тестовый проект `net10.0-windows` или режим `--themecheck`): создание `TreeLoginForm`, `TreeMainForm`, всех форм операций и диалогов в Light и Dark, проверка отсутствия исключений, корректной темы `DockPanel`, освобождения ресурсов;
   - при наличии тестового проекта — в решение/ADR.

Вручную (GUI):

- главное окно: светлая/тёмная/системная тема, вкладка «Дерево», дочерние вкладки, причаливание к краям, плавающее окно, auto-hide, закрытие вкладок;
- дерево: обычные/выделенные/неактивные строки, заголовки колонок, скроллбар, tooltip, контекстное меню, команды;
- все формы операций и диалоги, сообщения об ошибках;
- переключение темы из меню без перезапуска (или с перезапуском — по принятому решению), сохранение выбора после перезапуска, `--theme`;
- режим `System` при светлой и тёмной теме ОС;
- корректное закрытие приложения без исключений/зависших ресурсов.

### Этап 7. Документация

1. Новый `docs/adr/0025-dark-theme.md`: контекст, TFM `net10.0-windows` и причина (встроенная тёмная тема WinForms, доступность в рантайме .NET 10), выбор `VS2026DarkTheme`, модель темы и палитра, путь `ui-settings.json`, поведение при live-переключении, ограничения (`MessageBox`, сброс открытых вкладок при пересборке докинга, системная тема без live-tracking и т. п.).
2. `docs/adr/0003-migration-decisions.md`: отметить уточнение по TFM для `HB.Client.Tree` (ссылка на ADR-0025).
3. `docs/adr/0024-docking-dockpanelsuite.md`: отметить, что тема DockPanel теперь выбирается по настройке (`VS2026LightTheme`/`VS2026DarkTheme`), а не захардкожена.
4. `docs/PROJECT-OVERVIEW.md`: §4.11 — тема, настройки, `--theme`; при необходимости §9 — строка ADR-0025.

## Риски и решения

| Риск | Решение |
|---|---|
| Повышение TFM `HB.Client.Tree` до `net10.0-windows` | SDK 10 и рантайм 10 уже используются; остальные проекты остаются `net8.0`; проверить сборку/тесты, зафиксировать в ADR |
| Смена `Application.SetColorMode` не обновляет уже созданные окна | Пересоздавать главную форму/докинг-область; при необходимости — перезапуск с уведомлением; проверить на этапе 0 |
| Пробелы тёмной темы WinForms (календарь `DateTimePicker`, выпадающий список `ComboBox`, заголовки `ListView`, `MessageBox`) | Выявить в спайке; точечно закрыть палитрой/кастомным рендерером; `MessageBox` — отдельное решение |
| Визуальное расхождение `VS2026DarkTheme` и палитры WinForms | Согласовать токены палитры с цветами темы DockPanelSuite; проверить на реальных окнах |
| Низкий контраст иконок на тёмном фоне | Отдельная тёмная палитра цветов в `HbImageProvider`, пересборка `ImageList` при смене темы |
| Линкованный `HbPeriodDialog.cs` ломает сборку `HB.Client` | Не тянуть типы `HB.Client.Tree` в общий файл без необходимости; применять тему на стороне вызова; проверять `HB.Client` в сборке |
| Утечки ресурсов при пересборке темы/докинга | Соблюдать порядок освобождения из ADR-0024: контенты → `DockPanel` → `ThemeBase`; освобождать старый `ImageList`/кисти |
| Системная тема ОС меняется при запущенном приложении | В первой итерации — применять при следующем запуске; live-реакция через `SystemEvents` — опционально |
| Режим высокой контрастности | Не ломать системные цвета; отдельная проверка, при необходимости — исключение из scope |

## Открытые решения (подтвердить до реализации)

1. **Scope:** только `HB.Client.Tree` (рекомендуется) или также `HB.Client`?
2. **TFM:** переводить `HB.Client.Tree` на `net10.0-windows` (рекомендуется) или остаться на `net8.0-windows` с ручной тёмной темой и P/Invoke?
3. **Переключение:** «Вид → Тема» в главном окне с немедленным применением через пересборку докинг-области (рекомендуется) или только с перезапуском? Нужен ли селектор темы на окне входа?
4. **MessageBox:** оставить штатный (рекомендуется для первой итерации) или делать собственный тематизированный диалог?
5. **Системная тема:** реагировать на смену темы ОС в рантайме сразу или отложить на следующий этап?
