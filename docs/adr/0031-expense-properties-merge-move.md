# ADR-0031: Слияние наименований расходов и перемещение статей между группами

- Статус: принято
- Дата: 2026-12-22
- Расширяет: ADR-0030

## Контекст

В дереве свойств ветви «Расходы» (`ExpensePropertiesRootNode`) были доступны добавление, переименование, скрытие и удаление групп/статей, но отсутствовали две операции:

- перенос legacy-функции `IHBExpenses.MergeExpensesName` / формы `MergeExpensesNames` — слияние наименований расходов;
- перемещение статьи между группами (в новой иерархии `ParentAccountId`/`Code`).

Операции расходов ссылаются на статьи по `Id` (`Transactions.CreditAccountId`), а код статьи имеет иерархический вид `<group.Code>.<N>`. Схема БД не требует изменений.

## Решения

### 1. Слияние статей расходов

- `IAccountsService.MergeExpenseArticlesAsync(sourceAccountId, destinationAccountId) -> int` (число переназначенных операций).
- Выбор выполняется по `Account.Id`, а не по имени: одинаковые имена статей в разных группах допустимы.
- Обе стороны должны быть `Domain=Expense, Kind=Article`; слияние с самим собой запрещено.
- Переназначается `Transactions.CreditAccountId` с `sourceId` на `destinationId` (расходная статья в операциях расхода — кредит). Запрещается слияние, если источник:
  - имеет дочерние счета;
  - используется в `Transactions.DebitAccountId`;
  - используется в `DepositProfits`;
  - образует пару с целью `DebitAccountId == destinationId && CreditAccountId == sourceId` (иначе получилась бы операция с дебетом == кредитом).
- Слияние допускается при 0 операций у источника (в отличие от legacy): источник просто удаляется. Это позволяет безопасно убирать неиспользуемые дубли.
- `IAccountsRepository.MergeExpenseArticleAsync` выполняет переназначение `CreditAccountId` и удаление `Accounts` в одной транзакции `BeginTransaction`/`Commit`/`Rollback`; при ошибке изменения не фиксируются.
- После коммита уведомляются `HbDataChangeKind.Accounts` и `HbDataChangeKind.Transactions`.

### 2. Перемещение статьи между группами

- `IAccountsService.MoveExpenseArticleAsync(articleAccountId, targetGroupId)`.
- Цель — существующая группа `Domain=Expense, Kind=Group`; запрещены та же группа, не-группа и цикл (цель — потомок статьи).
- Уникальность имени в целевой группе проверяется среди статей `ParentAccountId == targetGroupId` (`Trim`, `OrdinalIgnoreCase`); при дубликате — `HbException`.
- `Code` перегенерируется под целевую группу по правилу `ExpenseAccountCodes.NextArticleCode` (`targetGroup.Code + "." + следующий свободный числовой суффикс`), вынесенному в `HB.Domain`; `ExpenseCommandHelper.NextArticleCode` делегирует туда же. `Name` (включая скрытое имя с ведущей точкой), `Description`, `CurrencyCode`, `Id` сохраняются.
- Изменяются только `ParentAccountId` и `Code`; уникальность кода обеспечивает `UQ_Accounts_Code`. После обновления уведомляется `HbDataChangeKind.Accounts`.

### 3. UI дерева свойств

- У `ExpenseArticlePropertyNode` добавлены команды «Переместить в группу…» (`MoveExpenseArticlePropertyCommand`, `HbIcons.Move`/`FolderArrowRight`) и «Объединить…» (`MergeExpenseArticlePropertyCommand`, `HbIcons.Merge`/`BranchForkLink`). У групп, корня и других доменов команд нет.
- Code-only диалоги `ExpenseMoveDialog` и `ExpenseMergeDialog` (`ExpensePropertyDialogs.cs`) с `AccessibleName` и `AcceptButton`:
  - цели слияния — все видимые статьи расходов, кроме исходной, с отображением `Name — GroupPath`, с поиском по вводу (`HbComboBoxSearch.Attach`, как в формах операций); скрытые статьи исключены; ОК недоступна до выбора;
  - цели перемещения — все видимые группы расходов, кроме текущей, с поиском по вводу (`HbComboBoxSearch.Attach`); скрытые группы исключены; ОК недоступна до выбора;
  - слияние дополнительно подтверждается `MessageBox` с предупреждением об удалении исходной статьи.
- После успешной операции дерево свойств обновляется и восстанавливает раскрытие/выделение по пути цели (`AccountPropertyCommandHelper.BuildAccountPath` + `RestoreGroupExpansion`).

### 4. HTTP и remote

- DTO `MergeExpenseArticleRequest { DestinationId }`, `MoveExpenseArticleRequest { GroupId }` в `HB.Contracts`.
- `POST /api/accounts/{id:int}/merge` → `Ok(updatedTransactions)`; `POST /api/accounts/{id:int}/move` → `Ok(id)`; `HbException` → `400 { error }`.
- `RemoteAccountsService` реализует новые методы `IAccountsService`; в `RemoteClientBase` добавлена void-перегрузка `PostAsync`.
- Контракт `Account` и схема БД не менялись; миграции не требуются.

## Проверка

- `HB.Infrastructure.Data.Tests`: `Accounts_UsageAndMergeReassignsCredits`, `Accounts_MergeRollsBackWhenDeleteFails`.
- `HB.Bootstrap.Tests`: `Accounts_MoveAndMergeExpenseArticles_Validates` (перемещение/дубликат/скрытость/код, слияние/проверки/атомарность/уведомления).
- `HB.Server.Tests`: `RemoteSession_MoveAndMergeExpenseArticles`.
- `HB.Client.Tree.Tests`: команды/иконки статей расходов, `ExpenseTargetsAndDialogs_FilterAndValidate` (STA-тесты диалогов и фильтрация целей).
- `--selftest`: `CheckExpensePropertiesOperations` → `SELFTEST expense merge/move: OK`.
