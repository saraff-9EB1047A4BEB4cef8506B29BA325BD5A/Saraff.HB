# ADR-0030: «Свойства» ветвей дерева — управление типами (группами) сущностей

- Статус: принято
- Дата: 2026-12-22

## Контекст

В legacy-клиенте на вкладках «Расходы», «Доходы», «Валюта», «Депозиты», «Обязательства»
кнопка «Свойства» открывала окно со справочником типов/групп: расходы — дерево групп и
статей (`EditExpenses`), доходы/валюта/депозиты — плоские списки наименований
(`EditPropertiesForm`), обязательства — два фиксированных корня «Должники»/«Кредиторы» с
контрагентами (`LiabilityProperties`). В `HB.Client.Tree` соответствующие ветви контекстного
меню такой команды не имели, а `IAccountsService`/`IAccountsRepository` умели только читать и
добавлять счета.

## Решения

### 1. Команда и вкладка

- У узлов `Расходы`, `Доходы`, `Валютные операции`, `Депозиты`, `Обязательства` в
  контекстное меню добавлен пункт «Свойства» (`OpenPropertiesCommand`, иконка
  `HbIcons.Properties`/`FluentIconKind.DocumentEdit`).
- `IHbTree` расширен `CanOpenInNewTab`/`OpenInNewTab(IHbTreeNode)`; `HbTreeControl` реализует
  их через существующий `IHbDockService.OpenNode`, поэтому свойства открываются в отдельной
  closable-вкладке `TreeDockContent` с собственным `HbTreeControl`.
- Корневой узел дерева свойств и заголовок вкладки повторяют `Name` исходного узла
  («Расходы», «Доходы», «Валютные операции», «Депозиты», «Обязательства») — без суффиксов.

### 2. Маппинг на `dbo.Accounts`

| Ветка | Дерево свойств | Правила |
|---|---|---|
| Расходы | Рекурсивная иерархия групп (`Expense/Group`) → подгруппы и статьи (`Expense/Article`, `ParentAccountId`) | Добавление группы (`G{N}`), статьи (`group.Code.N`), переименование/удаление; статьи без группы — под read-only узлом «Без группы». |
| Доходы | Статьи (`Profit/Article`) | Группы-контейнеры — read-only; добавление `30.N` через `OperationAccounts.Create`. |
| Валютные операции | Группы `1`/`2` (read-only) → статьи (`Currency/Article`) | Добавление иностранной валюты `2.N` с кодом; изменение названия/кода (`CurrencyPropertyDialog`), удаление. Базовая валюта (`1.*`) не удаляется. |
| Депозиты | Статьи (`Deposit/Article`, иконка `DepositItem`/Money) | Группы-контейнеры — read-only; добавление `3.N` через `OperationAccounts.Create`. |
| Обязательства | Фиксированные read-only корни «Должники» (`6.*`, `Receivable`) и «Кредиторы» (`7.*`, `Payable`) | Контрагенты через `OperationAccounts.Create` с префиксом `6`/`7`, переименование/удаление; иконки различаются и цветные: `Debtor` (`PersonArrowRight`, Positive) и `Creditor` (`PersonArrowLeft`, Critical). |

- Все узлы на каждом уровне сортируются по `Name` (`CurrentCultureIgnoreCase`).
- Для вложенных счетов (код содержит `.`, т.е. `N.X`/`N.X.Y`) доступна команда
  «Скрыть»/«Показать» (`ToggleHiddenAccountPropertyCommand`): добавляет или снимает точку в
  начале `Name`. Формы операций фильтруют скрытые значения по ведущей точке в `Name`, а для
  валют — в `Name` или `CurrencyCode`; при обновлении дерева свойств
  (`RefreshAccountProperties`) сохраняются раскрытие групп и выделенный узел.
- Коды счетов из UI свойств не редактируются (генерируются существующими хелперами);
  редактируются `Name` и для валют `CurrencyCode`.

### 3. Сервис и целостность

- `IAccountsRepository` дополнен `UpdateAsync`, `DeleteAsync`, `IsReferencedAsync`
  (ссылки из `Transactions` и `DepositProfits`); `ToRecord` переносит `Id` для update.
- `IAccountsService` дополнен `UpdateAccountAsync`, `DeleteAccountAsync`; сервис проверяет:
  существование счёта, неизменяемость `Code`/`Kind`/`Domain`/`ParentAccountId`, уникальность
  имени (при изменении; в пределах группы/домена/префикса обязательств; для валют — по домену),
  формат/уникальность `CurrencyCode`, запрет смены кода используемой валюты, запрет удаления
  непустой группы и ссылочного счёта. Ошибки — `HbException`; после мутаций уведомляется
  `HbDataChangeKind.Accounts`.
- `HbTreeControl.OnDataChanged` при изменении счетов обновляет также
  `AccountPropertiesRootNode`, поэтому открытые вкладки свойств синхронизируются с формами
  операций и другими вкладками.

### 4. HTTP и remote

- `PUT /api/accounts/{id:int}` и `DELETE /api/accounts/{id:int}`; валидационные `HbException`
  возвращаются как `400 BadRequest` с `{ error }`.
- `RemoteAccountsService` реализует новые методы; в `RemoteClientBase` добавлена void-перегрузка
  `PutAsync` (без разбора тела ответа).
- Схема БД и контракт `Account` не менялись; миграции не требуются.

## Проверка

- `HB.Bootstrap.Tests`: `Accounts_UpdateDelete_ValidatesReferencesAndNotifies`.
- `HB.Server.Tests`: `RemoteSession_AccountsUpdateDeleteValidatesReferences`.
- `HB.Infrastructure.Data.Tests`: `Accounts_UpdateDeleteAndReferenceCheck`.
- `HB.Client.Tree.Tests`: маппинг деревьев свойств, команды/иконки/пункт меню, открытие корня
  с совпадающим именем, валидация `CurrencyPropertyDialog`.
- `--selftest`: `CheckAccountProperties` на временных счетах (создание/переименование/запрет
  удаления непустой группы и используемого счёта/удаление/очистка).
