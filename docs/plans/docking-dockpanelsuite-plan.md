# План: докинг в `HB.Client.Tree` на `Saraff.DockPanelSuite` 4.0.0

## Цель

Заменить упрощённый tabbed-докинг (`CloseableTabControl` + `HbDockService` над `TabControl`)
в `HB.Client.Tree` на полноценный докинг через `Saraff.DockPanelSuite` 4.0.0:
вкладки, перетаскивание, причаливание к левому/правому/верхнему/нижнему краю,
плавающие окна, auto-hide и закрытие вкладок.

## Текущее состояние (диагностика)

| Место | Факт |
|---|---|
| `src/HB.Client.Tree/TreeMainForm.cs:15-26` | Главное окно — `CloseableTabControl`; корневая вкладка «Дерево» (`TabPages[0]`), остальные добавляет `HbDockService` |
| `src/HB.Client.Tree/HbDockService.cs:5-22` | `OpenNode` создаёт `TabPage` + `HbTreeControl`, добавляет вкладку и вызывает `LoadTree` |
| `src/HB.Client.Tree/CloseableTabControl.cs:5-69` | Самописный `TabControl` с owner-draw крестиком; вкладка с индексом 0 незакрываемая |
| `src/HB.Client.Tree/ComponentModel/TreeContracts.cs:43-46` | Контракт `IHbDockService.OpenNode(node, context)` — менять не требуется |
| `src/HB.Client.Tree/HbTreeControl.cs:519` | Пункт контекстного меню «Открыть в новом окне» вызывает `_dockService.OpenNode` |
| `src/HB.Client.Tree/HbTreeControl.cs:14,205-207,367-368` | `_pollTimer` (5 с) и подписка на `IHbDataChangeNotifier` не освобождаются: `Dispose` не переопределён |
| `Directory.Packages.props:1-15` | Централизованные версии пакетов; пакетов DockPanelSuite пока нет |
| `src/HB.Client.Tree/HB.Client.Tree.csproj:1-19` | `net8.0-windows`, `UseWindowsForms=true`; `PackageReference` пока нет |
| `docs/adr/0013-tree-columns-docking.md:17-24` | Зафиксирован упрощённый tabbed-докинг вместо полноценного DockPanelSuite |

## Ключевые факты о пакете (проверено)

- `Saraff.DockPanelSuite` 4.0.0 содержит `lib/net8.0-windows7.0/WeifenLuo.WinFormsUI.Docking.dll`
  (имена сборки и пространства имён `WeifenLuo.WinFormsUI.Docking` сохранены). Совместим с TFM клиента.
- На `net8.0-windows7.0` пакет тянет транзитивно `System.Configuration.ConfigurationManager` 10.0.0
  (а он — `System.Diagnostics.EventLog` 10.0.0 и `System.Security.Cryptography.ProtectedData` 10.0.0).
  Пакет темы `Saraff.DockPanelSuite.ThemeVS2026` 4.0.0 также доступен в NuGet (зависит от базового 4.0.0).
- В базовом пакете есть только абстрактный `ThemeBase`, конкретных тем нет. Без установленной темы
  `DockContent.Show(...)` бросает `ArgumentException: DockPanel.Theme must be set to a valid theme.`
  → нужен пакет темы `Saraff.DockPanelSuite.ThemeVS2026` 4.0.0. В нём есть `VS2026LightTheme` и
  `VS2026DarkTheme`; класса `VS2026BlueTheme` в пакете 4.0.0 **нет**. Выбрана `VS2026LightTheme`
  (ближе к текущему светлому UI), `VS2026DarkTheme` доступна для замены одной строкой.
- В прототипе подтверждено: `DockPanel` + `VS2026LightTheme` + `DocumentStyle.DockingWindow`,
  `Show(dockPanel, DockState.Document)`, `Show(dockPanel, DockState.DockRight)`,
  `Show(dockPanel, DockState.Float)`, `DockContent.Close()` с вызовом `FormClosed`/`Dispose`.

## Область изменений (scope)

**Входит:** пакеты и настройка `DockPanel` в `HB.Client.Tree`, обёртка `TreeDockContent`,
переписывание `HbDockService`, корректное освобождение ресурсов дерева/формы,
удаление `CloseableTabControl`, документация (ADR и обзор).

**Не входит:**
- `HB.Client` (второй WinForms-клиент) и legacy-решение `HomeBuh_2.0`;
- сохранение/восстановление раскладки докинга (`SaveAsXml`/`LoadFromXml`) — возможный следующий этап;
- изменение поведения `HbTreeControl`, команд и контекстных меню (кроме источника докинга);
- дедупликация повторно открываемых узлов (сохраняем текущее поведение: каждый вызов открывает новую панель).

---

## Этап 1. Подключение пакетов

1. В `Directory.Packages.props` добавить версии:
   ```xml
   <PackageVersion Include="Saraff.DockPanelSuite" Version="4.0.0" />
   <PackageVersion Include="Saraff.DockPanelSuite.ThemeVS2026" Version="4.0.0" />
   ```
2. В `src/HB.Client.Tree/HB.Client.Tree.csproj` добавить `PackageReference` без версии
   (централизованное управление версиями):
   ```xml
   <ItemGroup>
     <PackageReference Include="Saraff.DockPanelSuite" />
     <PackageReference Include="Saraff.DockPanelSuite.ThemeVS2026" />
   </ItemGroup>
   ```
3. `System.Configuration.ConfigurationManager` отдельно не подключать — приходит транзитивно.
4. Выполнить `dotnet restore HB.Migration.sln`; убедиться, что restore проходит без `NU*`-предупреждений.

## Этап 2. Контейнер докинга в `TreeMainForm`

- Хранить в форме ссылки на `DockPanel` и тему (тема — `Component`, её нужно освобождать).
- В конструкторе вместо `CloseableTabControl`:
  ```csharp
  _theme = new VS2026LightTheme();
  _dockPanel = new DockPanel
  {
      Dock = DockStyle.Fill,
      Theme = _theme,
      DocumentStyle = DocumentStyle.DockingWindow,
      DefaultFloatWindowSize = new Size(800, 600)
  };
  Controls.Add(_dockPanel);

  var dockService = new HbDockService(_dockPanel);
  var rootTree = new HbTreeControl(dockService);
  var rootContent = new TreeDockContent("Дерево", rootTree, closable: false);
  rootContent.Show(_dockPanel, DockState.Document);
  rootTree.LoadTree(context, new RootNode());
  ```
- Тему назначать **до** первого `Show` контента.
- Удалить из `TreeMainForm` логику `CloseTab` и `TabCloseRequested`.
- Удалить `src/HB.Client.Tree/CloseableTabControl.cs` и запись `Compile Update="CloseableTabControl.cs"`
  из `src/HB.Client.Tree/HB.Client.Tree.csproj.user`.

## Этап 3. `TreeDockContent` — обёртка над `DockContent`

Новый файл `src/HB.Client.Tree/TreeDockContent.cs`:

```csharp
using WeifenLuo.WinFormsUI.Docking;

namespace HB.Client.Tree
{
    public sealed class TreeDockContent : DockContent
    {
        private readonly bool _closable;

        public TreeDockContent(string title, HbTreeControl tree, bool closable)
        {
            _closable = closable;
            Text = title;
            TabText = title;
            ToolTipText = title;
            CloseButton = closable;
            AllowEndUserDocking = closable;
            DockAreas = closable
                ? DockAreas.Float | DockAreas.DockLeft | DockAreas.DockRight
                  | DockAreas.DockTop | DockAreas.DockBottom | DockAreas.Document
                : DockAreas.Document;
            ShowHint = DockState.Document;
            tree.Dock = DockStyle.Fill;
            Controls.Add(tree);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_closable)
            {
                e.Cancel = true;
                return;
            }

            base.OnFormClosing(e);
        }
    }
}
```

- Корень «Дерево»: `closable: false` — без кнопки закрытия, без перетаскивания, только `Document`.
- Дочерние узлы: `closable: true` — закрытие, перетаскивание, все стороны докинга, `Float`, auto-hide.
- Возвращать пользовательские данные для возможного будущего сохранения раскладки не требуется,
  пока раскладка не персистится (см. «Открытые решения»).

## Этап 4. `HbDockService` на `DockPanel`

Заменить `TabControl` на `DockPanel`; контракт `IHbDockService` не меняется:

```csharp
public sealed class HbDockService : IHbDockService
{
    private readonly DockPanel _dockPanel;

    public HbDockService(DockPanel dockPanel)
    {
        _dockPanel = dockPanel;
    }

    public void OpenNode(IHbTreeNode node, IHbTreeContext context)
    {
        var control = new HbTreeControl(this);
        var content = new TreeDockContent(node.Name, control, closable: true);
        content.Show(_dockPanel, DockState.Document);
        control.LoadTree(context, node);
    }
}
```

- По умолчанию панель открывается вкладкой в области документов (как раньше), после чего её можно
  перетащить, причалить к любой стороне, сделать плавающей или свернуть в auto-hide.
- `HbTreeControl.cs:519` и пункт меню «Открыть в новом окне» остаются без изменений:
  текст команды сохраняется для совместимости, меняется только реализация докинга.

## Этап 5. Освобождение ресурсов

1. В `HbTreeControl` переопределить `Dispose(bool disposing)`:
   - остановить и освободить `_pollTimer`;
   - отписаться от всех `IHbDataChangeNotifier` из `_subscribed` (`notifier.Changed -= OnDataChanged`) и очистить набор;
   - освободить `_toolTip`;
   - вызвать `base.Dispose(disposing)`.
   
   Это устраняет существующую утечку таймера/подписок и гарантирует очистку при закрытии dock-панели.
2. В `TreeMainForm` переопределить `Dispose(bool disposing)`:
   - снять копию `_dockPanel.Contents` и освободить все `DockContent` (включая корень);
   - освободить `_theme` и `_dockPanel`;
   - вызвать `base.Dispose(disposing)`.
   
   Не полагаться на автоматическое закрытие контентов при закрытии главной формы.
3. Проверить, что закрытие дочерней `TreeDockContent` через крестик приводит к `FormClosed`/`Dispose`
   и остановке её `HbTreeControl` (в прототипе `Close()` освобождал контент).

## Этап 6. Поведение и UX (ожидаемый результат)

- Вкладка «Дерево» — фиксированная документ-панель без кнопки закрытия; остаётся первой вкладкой.
- Панель узла открывается вкладкой в области документов с кнопкой закрытия; доступны перетаскивание,
  докинг к четырём сторонам, плавающее окно, auto-hide и закрытие.
- Независимые `HbTreeControl` в разных панелях сохраняют команды, контекстные меню, опрос остатков
  и подписки на изменения данных.
- Крестики закрытия рисует тема DockPanelSuite; `CloseableTabControl` больше не используется.
- Тема по умолчанию — `VS2026LightTheme` (ближе всего к текущему светлому UI).

## Этап 7. Документация

1. Новый ADR `docs/adr/0024-docking-dockpanelsuite.md`:
   - контекст: замена упрощённого tabbed-докинга из ADR-0013;
   - решение: `Saraff.DockPanelSuite` 4.0.0 + `Saraff.DockPanelSuite.ThemeVS2026` 4.0.0, тема
     `VS2026LightTheme`, `TreeDockContent`, корень без закрытия, дочерние панели с полным докингом;
   - последствия и ограничения (раскладка не сохраняется; «Открыть в новом окне» = документ-вкладка).
2. `docs/adr/0013-tree-columns-docking.md`: статус «уточнено ADR-0024», пометка о замене п. 2
   и снятии ограничения «Полноценный DockPanelSuite ... заменён упрощённым tabbed-докингом».
3. `docs/PROJECT-OVERVIEW.md`:
   - §4.11: в таблице заменить `CloseableTabControl.cs` на `TreeDockContent.cs`, упомянуть
     DockPanelSuite в описании `HB.Client.Tree`;
   - §8: скорректировать формулировку про ручные GUI-проверки вкладок;
   - §9: добавить строку `0024 | Докинг на Saraff.DockPanelSuite 4.0.0`.

## Проверка

1. `dotnet restore HB.Migration.sln` — без новых предупреждений (пакеты есть в локальном кэше;
   при необходимости — доступ к nuget.org).
2. `dotnet build HB.Migration.sln -v minimal` — 0 ошибок, без новых предупреждений.
3. `dotnet test HB.Migration.sln --no-build --no-restore -v minimal` — без регрессий
   (на исходном срезе 9/9).
4. `HB.Client.Tree --selftest` на изолированной демо-паре баз — вывод без регрессий.
5. Ручная GUI-проверка:
   - при запуске есть вкладка «Дерево» без крестика;
   - «Открыть в новом окне» создаёт вкладку с деревом узла и крестиком;
   - перетаскивание вкладки к левому/правому/верхнему/нижнему краю причаливает панель;
   - отрыв вкладки создаёт плавающее окно; auto-hide и возврат работают;
   - закрытие вкладки узла освобождает её; повторное открытие узла работает;
   - команды/контекстные меню/обновление остатков в нескольких панелях работают;
   - закрытие главного окна завершает процесс без исключений и зависших таймеров.
6. (Опционально, не коммитить) STA-смоук-тест в отдельном временном проекте: создание формы с
   `DockPanel` и темой, показ корня и дочернего контента, `DockRight`, `Float`, `Close`,
   проверка вызовов `Dispose`.

## Критерии приёмки

- Пакеты подключены централизованно, изменения затрагивают только `HB.Client.Tree` и документацию.
- `TreeMainForm` использует `DockPanel` с темой; `CloseableTabControl` удалён.
- Корневая панель «Дерево» не закрывается пользователем; дочерние панели поддерживают полный
  докинг (вкладки, края, float, auto-hide) и корректно освобождают ресурсы при закрытии.
- Сборка и тесты зелёные, `--selftest` без регрессий.
- ADR-0024 создан, ADR-0013 и `PROJECT-OVERVIEW.md` обновлены.

## Риски и решения

| Риск | Решение |
|---|---|
| Базовый пакет без темы бросает `ArgumentException` при `Show` | Подключить `Saraff.DockPanelSuite.ThemeVS2026` 4.0.0 и назначать `DockPanel.Theme` до первого `Show` |
| Транзитивные зависимости `System.Configuration.ConfigurationManager` 10.0.0 и др. | Проверить `dotnet restore`; пакеты уже в локальном кэше NuGet |
| Утечка таймера/подписок при закрытии панели | Переопределить `HbTreeControl.Dispose(bool)` |
| Контенты не освобождаются при закрытии главной формы | Явно освобождать `DockPanel.Contents` и тему в `TreeMainForm.Dispose(bool)` |
| Программный `Close()` корня может скрыть его без удаления | Не вызывать `Close()` у корня; запретить закрытие через `OnFormClosing` и `CloseButton=false` |
| Визуальные отличия темы от текущего UI | Начать с `VS2026LightTheme`; при необходимости заменить на `VS2026DarkTheme` одной строкой (`VS2026BlueTheme` в пакете 4.0.0 отсутствует) |

## Открытые решения (подтвердить до реализации)

1. **Тема:** решено — `Saraff.DockPanelSuite.ThemeVS2026` 4.0.0, `VS2026LightTheme` по умолчанию.
   В пакете 4.0.0 есть только `VS2026LightTheme` и `VS2026DarkTheme`; `VS2026BlueTheme` отсутствует.
2. **Положение корня:** фиксированная вкладка «Дерево» в области документов (рекомендуется, паритет
   с текущим поведением) vs отдельная фиксированная панель слева (`DockState.DockLeft`).
3. **«Открыть в новом окне»:** открывать вкладкой в области документов (рекомендуется, паритет) vs
   сразу создавать плавающее окно (`DockState.Float`).
4. **Сохранение раскладки:** не входит в этот этап (рекомендуется) vs добавить `SaveAsXml`/`LoadFromXml`
   в `%APPDATA%` уже сейчас (потребует стабильного идентификатора содержимого и фабрики контентов).
