# ADR-0013: Многоколоночное дерево и докинг

- Статус: уточнено ADR-0024 (докинг переведён на `Saraff.DockPanelSuite` 4.0.0)
- Дата: 2026-09-19

## Контекст

Иконки операций в отдельной колонке и докинг (замена `ObjectListView.TreeListView` и `DockPanelSuite` из `Saraff.App`).

## Решения

### 1. Иконка операции в колонке «Значение»

- `IHbTreeNode.ValueImageKey` (второй слот иконки, как в `Saraff.App`). Узел операции: `ImageKey` = сущность (`Operation`), `ValueImageKey` = тип операции (`HbIcons.For(OperationKind)`).
- `HbTreeControl` переписан с `TreeView` на `ListView` (Details, 3 колонки: Имя/Значение/Примечание) с **owner-draw** колонки «Значение» (иконка + текст). Иерархия — `IndentCount` + глифы `▸`/`▾`; раскрытие/сворачивание — вставка/удаление дочерних элементов.

### 2. Докинг (уточнено ADR-0024)

- `IHbDockService.OpenNode(node, context)` + `HbDockService` (TabControl): «Открыть в новом окне» в контекстном меню добавляет вкладку с поддеревом узла.
- `TreeMainForm` — `TabControl` с корневым деревом; каждая вкладка — независимый `HbTreeControl`.
- Заменено полноценным докингом на `Saraff.DockPanelSuite` 4.0.0 (`DockPanel` + `TreeDockContent`), см. ADR-0024.

## Ограничения

- ~~Полноценный DockPanelSuite (docking left/right/top/bottom, float, autohide) заменён упрощённым tabbed-докингом.~~ Снято в ADR-0024: используется `Saraff.DockPanelSuite` 4.0.0.
- Владелец-рисует только колонка «Значение»; «Примечание» — стандартно.
