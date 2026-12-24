# План: слияние наименований расходов и перемещение статей между группами в дереве свойств

## Цель

Расширить дерево свойств ветви «Расходы» (`ExpensePropertiesRootNode`) двумя операциями, которые были в legacy-клиенте или нужны для управления справочником расходов:

- **Слияние наименований расходов** — аналог legacy `IHBExpenses.MergeExpensesName` / формы `MergeExpensesNames`: выбранная статья-источник объединяется со статьёй-целью, все операции источника переназначаются на цель, источник удаляется;
- **Перемещение статей между группами** — перенос статьи расходов в другую существующую группу (включая вложенные группы) с обновлением `ParentAccountId` и иерархического кода статьи.

Обе операции должны работать в локальном режиме (`inproc`) и через HTTP, быть атомарными на уровне БД, сразу отражаться в основном дереве и всех открытых вкладках свойств, покрываться тестами и `--selftest`.

## Эталон legacy

| Механизм | Факт | Файл |
|---|---|---|
| Меню свойств расходов | Кнопка «Слияние» активна только для узла статьи (`Level == 1`), открывает `MergeExpensesNames(expenses, selectedName)`. | `HB.Client/Controls/Inside/EditExpenses.cs:149-158,161-166` |
| Форма слияния | Два поля: исходное наименование (фиксированное из выбранной статьи) и результирующее (выбор из всех наименований расходов). | `HB.Client/Controls/Inside/MergeExpensesNames.cs:30-57`, `MergeExpensesNames.Designer.cs:91,104,193` |
| Серверное слияние | `MergeExpensesName(source, dest)`: запрет слияния с самим собой; `UPDATE transactions_log INNER JOIN accounts ON credit = source SET credit = dest`; при 0 изменённых строк — ошибка «Не удалось объединить записи»; затем `RemoveExpensesName(source)` удаляет исходный счёт. | `HB.ServerSideComponents/HBExpenses.cs:409-457` |
| Перемещение статей | В legacy отдельной операции/формы не было. | — |

В новой модели расходная статья — это `dbo.Accounts` с `Domain=Expense, Kind=Article`; код имеет вид `<group.Code>.<N>`, `ParentAccountId` указывает на группу (включая вложенные группы с кодом `N.X`/`N.X.Y`); операции ссылаются на счёт по `Id` через `Transactions.DebitAccountId`/`CreditAccountId` и `DepositProfits`. Изменение схемы БД не требуется.

## Текущее состояние (диагностика)

| Слой | Факт | Файл |
|---|---|---|
| Узел статьи расходов | `ExpenseArticlePropertyNode.Commands` — только `Rename`, `ToggleHidden`, `Delete`. Команды слияния/перемещения отсутствуют. | `src/HB.Client.Tree/Nodes/AccountPropertiesNodes.cs:266-276` |
| Корень/группы расходов | Дерево строится рекурсивно по `ParentAccountId`, статьи без группы — под `UngroupedExpensesPropertyNode`. | `src/HB.Client.Tree/Nodes/AccountPropertiesNodes.cs:75-108,221-301` |
| Команды свойств | Есть помощники `PromptName`, `Clone`, `FindRoot`, `RefreshTree`, `GroupPath`, `RestoreGroupExpansion`; после мутации дерево обновляется и восстанавливает раскрытие/выделение по пути групп. | `src/HB.Client.Tree/Commands/AccountPropertiesCommands.cs:516-690` |
| Формы и диалоги | Есть code-only диалоги `CurrencyPropertyDialog`, `HbTextPromptDialog`, `HbExpenseFindDialog` (пример списка статей с группой). | `src/HB.Client.Tree/CurrencyPropertyDialog.cs`, `Dialogs.cs:52-158` |
| Сервис счетов | `UpdateAccountAsync` запрещает изменение `Code`/`Kind`/`Domain`/`ParentAccountId`; `DeleteAccountAsync` запрещает удаление непустой группы и ссылочного счёта. Специальных методов merge/move нет. | `src/HB.Application/AccountsService.cs:39-122` |
| Репозиторий счетов | `UpdateAsync`, `DeleteAsync`, `IsReferencedAsync` (проверяет `Transactions` и `DepositProfits`). Массового переназначения ссылок и транзакционного объединения нет. | `src/HB.Infrastructure.Data/Repositories/AccountsRepository.cs:54-81` |
| Транзакционность | Есть `IUnitOfWork`/`Linq2DbUnitOfWork`; сервис транзакций использует `using var scope = _unitOfWork.Begin()` + `Commit/Rollback` и уведомляет `HbDataChangeKind.Transactions`. | `src/HB.Application/TransactionsService.cs:27-78`, `src/HB.Infrastructure.Data/Linq2DbUnitOfWork.cs` |
| Генерация кода статьи | `ExpenseCommandHelper.NextArticleCode` считает максимальный числовой суффикс среди счетов с `ParentAccountId == group.Id` и кодом `group.Code + "."`. Логика находится в клиенте. | `src/HB.Client.Tree/Commands/Commands.cs:138-157` |
| Уведомления | `AccountsService` уведомляет `HbDataChangeKind.Accounts`; `HbTreeControl.OnDataChanged` обновляет `OperationsBranchNode` и `AccountPropertiesRootNode` при `Accounts`, а при `Transactions` — `BalancesNode`/`OperationsBranchNode`. | `src/HB.Application/AccountsService.cs:26-32,101-103,120-121`, `src/HB.Client.Tree/HbTreeControl.cs:411-429` |
| Иконки | Все иконки — в `HbIcons` и словарях `Specs`/`Tones` `HbImageProvider`; ключей для merge/move нет. | `src/HB.Client.Tree/ComponentModel/HbImageProvider.cs:14-72,106-167` |
| HTTP/Remote | Есть `GET/POST /api/accounts`, `PUT/DELETE /api/accounts/{id}`; `RemoteAccountsService` реализует `IAccountsService`, в `RemoteClientBase` есть `PostAsync<T>`, `PutAsync`, `DeleteAsync`. | `src/HB.Server/Program.cs:64-138`, `src/HB.Infrastructure.Remote/RemoteAccountsService.cs`, `RemoteClientBase.cs:39-86` |
| Тесты | `FakeAccountsService` в тестах реализует текущий `IAccountsService` (при расширении интерфейса потребуется обновить). Есть `CheckAccountProperties` в `--selftest`. | `tests/HB.Client.Tree.Tests/AccountPropertiesNodeTests.cs:385-432`, `src/HB.Client.Tree/Program.cs:664-761` |

## Область изменений (scope)

**Входит:**

- команда «Объединить…» у статьи расходов и диалог выбора целевой статьи;
- команда «Переместить в группу…» у статьи расходов (включая статьи из «Без группы») и диалог выбора целевой группы;
- сервисные операции `MergeExpenseArticlesAsync` и `MoveExpenseArticleAsync` с валидациями;
- атомарное переназначение ссылок и удаление источника при слиянии;
- перегенерация кода статьи при перемещении;
- HTTP-эндпоинты и методы `RemoteAccountsService`;
- обновление дерева свойств/основного дерева через уведомления и явный refresh;
- тесты (`Data`, `Bootstrap`, `Server`, `Client.Tree`), расширение `--selftest`;
- ADR-0031 и обновление `docs/PROJECT-OVERVIEW.md`.

**Не входит:**

- изменение схемы БД и миграции;
- drag-and-drop в `HbTreeControl` (перемещение реализуется командой контекстного меню и диалогом; DnD — отдельная задача, так как в контроле нет поддержки DragDrop);
- слияние/перемещение доходов, валют, депозитов, обязательств;
- перемещение групп и изменение иерархии групп;
- перемещение статьи в виртуальную группу «Без группы» (обратное направление — «Без группы» → реальная группа — поддерживается);
- массовое слияние/перемещение нескольких статей;
- изменение legacy-клиента `HB.Client` и импорта `HB.Import`;
- смена наименования/кода цели при слиянии (целевая статья не изменяется).

## Ключевые решения

### 1. Семантика слияния статей расходов

Новый аналог legacy `MergeExpensesName` — `IAccountsService.MergeExpenseArticlesAsync(int sourceAccountId, int destinationAccountId) -> int` (возвращает число переназначенных операций).

Правила:

1. Обе статьи должны существовать; обе — `Domain == AccountDomain.Expense && Kind == AccountKind.Article`; `sourceAccountId != destinationAccountId` (иначе `HbException("Невозможно объединить статью с самой собой.")`). Слияние работает по `Id`, а не по имени: в новой модели допустимы одинаковые имена статей в разных группах, поэтому выбор цели всегда однозначен.
2. Источник не должен иметь дочерних счетов (`ParentAccountId == sourceId`) — для корректных данных их нет, проверка защищает от повреждённого справочника.
3. Источник должен использоваться только как расход (кредит операции):
   - переназначается `Transactions.CreditAccountId` с `sourceId` на `destinationId`;
   - если у источника есть ссылки в `Transactions.DebitAccountId` (нетипичное/повреждённое использование) — слияние запрещается с понятным сообщением, чтобы не менять семантику операции;
   - если у источника есть ссылки в `DepositProfits` — слияние запрещается;
   - если существует операция с `DebitAccountId == destinationId && CreditAccountId == sourceId` (после переноса кредита получилась бы операция с одинаковым дебетом и кредитом) — слияние запрещается.
4. Разрешено слияние статей из разных групп: целевая статья остаётся в своей группе и со своим именем/кодом, источник удаляется; пустая группа источника не удаляется автоматически.
5. Разрешено слияние статьи без операций (0 переназначенных строк): источник просто удаляется. Это осознанное отличие от legacy (там 0 обновлённых строк считалось ошибкой), потому что в новой модели объединение — это «перенести ссылки, если они есть, и удалить дубль»; UI предупреждает об удалении источника.
6. Операция выполняется атомарно в одной транзакции БД: переназначение ссылок + удаление исходного счёта. При любой ошибке — откат, данные и ссылки остаются прежними. После успешного коммита уведомляются `HbDataChangeKind.Accounts` и `HbDataChangeKind.Transactions`.
7. Скрытые статьи (`Name` начинается с `.`): источник может быть скрытым (команда доступна в дереве свойств); целевая статья выбирается только среди **видимых** статей (`!HbComboBoxSearch.IsHiddenValue`), чтобы объединённые операции не «исчезли» из форм расходов. Если целевых статей нет — команда показывает сообщение/диалог с недоступной кнопкой ОК.

Репозиторий:

```csharp
// HB.Application/IAccountsRepository.cs
public sealed record AccountUsage(int DebitTransactions, int CreditTransactions, int DepositProfits);

Task<AccountUsage> GetUsageAsync(int id);
Task<bool> HasTransactionPairAsync(int debitAccountId, int creditAccountId);
Task<int> MergeExpenseArticleAsync(int sourceId, int destinationId); // UPDATE CreditAccountId + DELETE Accounts в одной транзакции
```

- `GetUsageAsync` считает ссылки по `Transactions.DebitAccountId`, `Transactions.CreditAccountId`, `DepositProfits`; существующий `IsReferencedAsync` можно перевести на него (без изменения поведения).
- `MergeExpenseArticleAsync` открывает транзакцию на `_connection.DataConnection`, обновляет `Transactions.CreditAccountId` (только `sourceId -> destinationId`), удаляет запись `Accounts` по `sourceId`, коммитит; при исключении откатывает и пробрасывает ошибку. Возвращает число обновлённых операций.
- Валидации домена/существования/категорий/детей/ссылок выполняются в `AccountsService` через `GetAccountAsync`, `GetAccountsAsync`, `GetUsageAsync`, `HasTransactionPairAsync`. Если между проверкой и записью появилась ссылка, FK/транзакция не оставят частичных изменений; UI/HTTP показывают ошибку без падения.

### 2. Семантика перемещения статьи между группами

`IAccountsService.MoveExpenseArticleAsync(int articleAccountId, int targetGroupId)`.

Правила:

1. Статья должна существовать и быть `Domain == Expense && Kind == Article`; целевая группа — существовать и быть `Domain == Expense && Kind == Group`.
2. Целевая группа не должна совпадать с текущей (`article.ParentAccountId == targetGroupId` → `HbException("Статья уже находится в этой группе.")`); для статьи из «Без группы» (`ParentAccountId == null`) можно выбрать любую реальную группу.
3. Проверка цикла: целевая группа не должна быть самим артикулом или его потомком (обход `ParentAccountId` вверх). Для корректных данных у статьи детей нет, проверка защищает от повреждённой иерархии.
4. Уникальность имени в целевой группе: среди статей `Domain == Expense, Kind == Article, ParentAccountId == targetGroupId` не должно быть другой статьи с тем же именем (`Trim`, `OrdinalIgnoreCase`). Иначе `HbException("Статья с таким наименованием уже существует в выбранной группе.")`. Автоматического слияния при перемещении нет — это отдельная команда.
5. Код статьи перегенерируется под целевую группу: `targetGroup.Code + "." + (max существующий числовой суффикс среди счетов с ParentAccountId == targetGroupId и кодом с префиксом targetGroup.Code + ".") + 1`. Алгоритм совпадает с текущим `ExpenseCommandHelper.NextArticleCode`; вынести его в общий доменный/сервисный помощник (например, `HB.Domain/ExpenseAccountCodes.cs` или `HB.Application`), а `ExpenseCommandHelper.NextArticleCode` перевести на делегирование, чтобы не было двух реализаций. Дополнительно проверить отсутствие нового кода среди всех кодов счетов; уникальность `Code` также гарантирует `UQ_Accounts_Code`.
6. Изменяются только `ParentAccountId` и `Code`; `Name` (включая скрытое имя с ведущей точкой), `Description`, `CurrencyCode`, `Id` сохраняются. Операции ссылаются на счёт по `Id`, поэтому перенос безопасен для истории; код в дереве свойств/отчётах отобразится новый.
7. После `_accounts.UpdateAsync(updated)` — уведомление `HbDataChangeKind.Accounts`. Гонка за уникальный код/параллельное изменение обрабатывается как ошибка с понятным сообщением (при желании — один повтор пересчёта кода при нарушении уникальности).

### 3. Диалоги и команды дерева свойств

Новые диалоги — code-only WinForms (без Designer), по стилю `CurrencyPropertyDialog`, с `AccessibleName` для STA-тестов и `ClientSize` по фактическим границам контента (без лишнего нижнего отступа). Разместить в новом файле `src/HB.Client.Tree/ExpensePropertyDialogs.cs`.

**`ExpenseMergeDialog`** (заголовок «Слияние наименований расходов»):

- исходная статья — read-only (имя и путь группы), чтобы пользователь видел, что именно удаляется;
- выпадающий список целевых статей (`DropDownList`): все статьи `Domain=Expense, Kind=Article`, кроме исходной и скрытых, с отображением `Name — GroupPath` (или `Name — (без группы)`); при совпадении отображаемых строк добавить код; сортировка по пути группы и имени;
- поясняющий текст: «Операции исходной статьи будут перенесены на выбранную статью. Исходная статья будет удалена.»;
- кнопки ОК/Отмена; ОК недоступна, пока цель не выбрана; свойства `SelectedDestination`, `IsValidInput`; без предвыбора цели.

**`ExpenseMoveDialog`** (заголовок «Перемещение статьи»):

- исходная статья и текущая группа — read-only;
- выпадающий список целевых групп (`DropDownList`): все группы `Domain=Expense, Kind=Group`, кроме текущей и скрытых (`HbComboBoxSearch.IsHiddenValue`), с полным путём группы (`Родитель / Подгруппа`, при неоднозначности — с кодом); сортировка по пути и имени;
- ОК/Отмена; ОК недоступна до выбора другой группы; свойства `SelectedGroup`, `IsValidInput`.

Команды (`src/HB.Client.Tree/Commands/AccountPropertiesCommands.cs`):

- **`MoveExpenseArticlePropertyCommand`** (`Name = "Переместить в группу…"`, `ImageKey = HbIcons.Move`). Доступна на `ExpenseArticlePropertyNode` (в т.ч. для статей под «Без группы»). Загружает счета, строит список целевых групп; если групп нет — информационное сообщение без показа пустого диалога; иначе диалог, затем `MoveExpenseArticleAsync`.
- **`MergeExpenseArticlePropertyCommand`** (`Name = "Объединить…"`, `ImageKey = HbIcons.Merge`). Доступна только на `ExpenseArticlePropertyNode`. Загружает счета, строит цели; если целей нет — сообщение «Нет доступных статей для объединения.»; иначе диалог, затем подтверждение через `MessageBox` (Yes/No, предупреждение, кнопка по умолчанию «Нет»): «Объединить «{source}» с «{dest}»? Все операции будут перенесены, исходная статья будет удалена.», затем `MergeExpenseArticlesAsync`.
- В `ExpenseArticlePropertyNode.Commands` порядок: «Переименовать…», «Переместить в группу…», «Объединить…», «Скрыть/Показать» (если доступно), «Удалить…». У групп/корня/других доменов новых команд нет.
- Иконки: добавить `HbIcons.Move` и `HbIcons.Merge` в `HbImageProvider` (`Specs`/`Tones`), подобрав доступные в установленной версии FluentIcons иконки (например, `FolderArrowRight`/`ArrowMove` и `ArrowMerge`; проверить компиляцией/`ThemeSmokeTests`). Тона — нейтральные/акцентные, согласованные с существующими командами.
- Обработка ошибок — существующий `AccountPropertyCommandHelper.ShowError`; после успеха — `RefreshTree`, восстановление раскрытия и выделения:
  - при перемещении: раскрыть путь целевой группы и выделить перемещённую статью (расширить `RestoreGroupExpansion`/добавить помощник `BuildGroupPath(accounts, group)` и необязательный выбор счёта по `Id`; для статьи из «Без группы» путь определяется по новой группе);
  - при слиянии: раскрыть путь группы цели и выделить целевую статью; исходный узел исчезнет после refresh.

### 4. HTTP и remote-клиент

`src/HB.Contracts/Dtos.cs` (или рядом):

```csharp
public sealed record MergeExpenseArticleRequest(int DestinationId);
public sealed record MoveExpenseArticleRequest(int GroupId);
```

`src/HB.Server/Program.cs` (по образцу PUT/DELETE `/api/accounts/{id}`: `RequireAuthorization`, `ReadIdentity`, `OpenTrusted`, `HbException -> 400 { error }`):

- `POST /api/accounts/{id:int}/merge` с телом `MergeExpenseArticleRequest`: вызывает `MergeExpenseArticlesAsync(id, request.DestinationId)`, возвращает `Results.Ok(updatedTransactions)`.
- `POST /api/accounts/{id:int}/move` с телом `MoveExpenseArticleRequest`: вызывает `MoveExpenseArticleAsync(id, request.GroupId)`, возвращает `Results.Ok(id)`.

`src/HB.Infrastructure.Remote`:

- `RemoteAccountsService.MergeExpenseArticlesAsync(sourceId, destinationId)` → `PostAsync<int>("/api/accounts/{sourceId}/merge", new MergeExpenseArticleRequest(destinationId))`;
- `RemoteAccountsService.MoveExpenseArticleAsync(articleId, targetGroupId)` → новый void `PostAsync(string url, object body)` в `RemoteClientBase` (или `PostAsync<int>` с игнорированием результата) → `POST /api/accounts/{articleId}/move`.
- Контракт `Account` не меняется; пустое тело ответа не десериализуется.

### 5. Обновление дерева, уведомления и согласованность

- Слияние: после коммита `_notifier.Notify(Accounts)` и `_notifier.Notify(Transactions)`. Открытые вкладки свойств обновляются по `Accounts`, основное дерево операций перестраивает расходы по обновлённым `CreditAccountId`/именам счетов; балансы/отчёты получают сигнал `Transactions`.
- Перемещение: после обновления `_notifier.Notify(Accounts)`; дерево операций при перестроении берёт новую группу из `article.ParentAccountId`, дерево свойств перестраивается.
- Команды дополнительно вызывают `RefreshTree`, чтобы не зависеть от подписки конкретного контрола; существующий `RefreshAccountProperties` в `HbTreeControl` сохраняет раскрытие и выделение для подписанных вкладок.
- Формы добавления/редактирования расходов используют счета по `Id` и фильтруют скрытые по имени; после слияния/перемещения изменений в них не требуется. Редактирование существующей операции сохраняет корректность, так как ссылки указывают на существующую целевую статью.

## Пошаговый план реализации

### Этап 1. Domain/Application/Data: контракты и бизнес-операции

1. Вынести генерацию кода статьи расходов в общий помощник (`HB.Domain`/`HB.Application`), перевести на него `ExpenseCommandHelper.NextArticleCode` без изменения поведения; покрыть тестом на вложенные группы/пропуски/нечисловые суффиксы.
2. Расширить `IAccountsRepository`/`AccountsRepository`: `AccountUsage`, `GetUsageAsync`, `HasTransactionPairAsync`, транзакционный `MergeExpenseArticleAsync` (обновление `CreditAccountId` + удаление `Accounts`, откат при ошибке); `IsReferencedAsync` перевести на `GetUsageAsync` (поведение сохранить).
3. Расширить `IAccountsService`/`AccountsService`:
   - `MergeExpenseArticlesAsync` с валидациями раздела 1 и уведомлениями `Accounts` + `Transactions`;
   - `MoveExpenseArticleAsync` с валидациями раздела 2, перегенерацией `Code`, обновлением и уведомлением `Accounts`;
   - бизнес-ошибки — `HbException` с понятными сообщениями.

### Этап 2. HTTP и remote

1. Добавить DTO запросов и маршруты `POST /api/accounts/{id}/merge` и `POST /api/accounts/{id}/move` в `Program.cs`.
2. Реализовать методы в `RemoteAccountsService`; при необходимости добавить void-перегрузку `PostAsync` в `RemoteClientBase`.

### Этап 3. Клиент дерева: диалоги, команды, иконки

1. Добавить `HbIcons.Move`, `HbIcons.Merge` и записи в `HbImageProvider` (`Specs`/`Tones`).
2. Добавить `ExpenseMergeDialog` и `ExpenseMoveDialog` в `ExpensePropertyDialogs.cs` (валидация, `AccessibleName`, `AcceptButton`, `ClientSize` по контенту).
3. Добавить `MoveExpenseArticlePropertyCommand` и `MergeExpenseArticlePropertyCommand` с построением целей, подтверждением слияния, вызовом сервиса, обработкой ошибок и восстановлением раскрытия/выделения; расширить `ExpenseArticlePropertyNode.Commands`; добавить помощники пути целевой группы/выбора счёта в `AccountPropertyCommandHelper`.
4. Проверить, что у групп/корня и других ветвей новых команд нет; при необходимости обновить подсказки/тултипы.

### Этап 4. Тесты и `--selftest`

1. `tests/HB.Infrastructure.Data.Tests`: тест репозитория на `GetUsageAsync`/`HasTransactionPairAsync` и транзакционный `MergeExpenseArticleAsync` (ссылки перенесены, источник удалён, при ошибке/нарушении откат); существующие тесты update/delete не меняются.
2. `tests/HB.Bootstrap.Tests`: тесты `AccountsService`:
   - слияние: успешное (включая 0 операций, разные группы, скрытый источник), запрет self/не-статьи/не-расхода/с дочерними/со ссылками Debit/DepositProfits/парой `Debit=dest, Credit=source`; проверка уведомлений `Accounts` и `Transactions`; проверка, что при ошибке ссылки и счета не изменились;
   - перемещение: успешное (в группу, включая вложенную, из «Без группы»), новый код с префиксом целевой группы и сохранением имени/описания/скрытости, запрет дубликата имени в цели, запрет той же группы, не-группы/не-статьи/цикла, уведомление `Accounts`, проверка уникальности кода.
3. `tests/HB.Server.Tests`: HTTP round-trip через `RemoteAccountsService` для merge/move, включая ошибки `HbException` → 400 и проверку состояния счетов/операций после вызова.
4. `tests/HB.Client.Tree.Tests`:
   - обновить `FakeAccountsService` реализацией новых методов;
   - `AccountPropertiesNodeTests`: наличие/порядок/иконки команд «Переместить в группу…» и «Объединить…» у статьи расходов и в контекстном меню, отсутствие у групп/корня/других доменов; наличие команды перемещения у статьи из «Без группы»;
   - STA-тесты `ExpenseMergeDialog` и `ExpenseMoveDialog`: состав списка (исключение источника/текущей группы/скрытых, отображение пути группы), состояние ОК, `AcceptButton`, доступные имена;
   - тесты помощников (построение пути группы, выбор цели, перегенерация кода при перемещении) без показа модальных диалогов.
5. `src/HB.Client.Tree/Program.cs`: расширить/добавить проверку в `RunSelftest` — на временных счетах с уникальным суффиксом:
   - создать две группы и статьи, переместить статью в другую группу (проверить `ParentAccountId`, новый код, сохранение имени), проверить отказ при дубликате имени;
   - создать операцию расхода с исходной статьёй, объединить исходную статью с целевой (проверить перенос `CreditAccountId`, удаление исходного счёта, `DebitAccountId` не изменён), проверить запрет слияния с самим собой;
   - всё удалить в `finally`; вывести `SELFTEST expense merge/move: OK`.

### Этап 5. Документация и память

1. Добавить `docs/adr/0031-expense-properties-merge-move.md` с решениями: слияние по `Id`, переназначение только `CreditAccountId`, атомарность/откат, запрет слияния при нетипичных ссылках, перегенерация кода при перемещении, запрет дубликата имени в целевой группе, UX через команды/диалоги, HTTP-контракт, отсутствие миграций.
2. Обновить `docs/PROJECT-OVERVIEW.md` (новые операции свойств расходов и endpoint'ы).
3. После проверенной реализации зафиксировать факт в Relate (`ProjectMemory`).

## Тестирование и проверка

### Команды

```powershell
dotnet build HB.Migration.sln
dotnet test HB.Migration.sln
dotnet run --project src/HB.Client.Tree -- --selftest --system-db <новое_имя> --tenant-db <новое_имя> --data-dir <свежий_каталог> --tablespace <новое_имя>
```

Учитывать ограничения: интеграционные тесты используют `MSSQLLocalDB` и фиксированные имена БД, не запускать параллельно; `--selftest` пересоздаёт таблицы — только на свежей изолированной паре БД.

### Ручная проверка

- Открыть «Расходы» → «Свойства» на изолированной паре LocalDB.
- Создать две группы `G1`, `G2` и статьи `A1` (в `G1`), `A2` (в `G2`), добавить расход с `A1`.
- «Переместить в группу…» у `A1`: выбрать `G2`; статья появилась в `G2`, код начинается с `<G2.Code>.`, в форме расхода/дереве операций `A1` отображается в новой группе; при попытке переместить статью с уже существующим именем в целевую группу — понятная ошибка.
- «Объединить…» у `A1`: выбрать `A2`, подтвердить; операция расхода теперь относится к `A2`, `A1` исчезла из дерева свойств и из форм, в основном дереве операций расход показан под `A2`; попытка объединить статью с самой собой/без целей/при нетипичной ссылке — понятная ошибка.
- Проверить работу в `inproc` и через HTTP-сервер (merge/move и ошибки валидации).
- Проверить, что после операций открытые вкладки свойств и основное дерево не «зависают» на старых узлах, выделение/раскрытие корректно.

## Риски и краевые случаи

- **Атомарность слияния.** Обновление `Transactions.CreditAccountId` и удаление `Accounts` должны быть в одной транзакции; иначе сбой оставит операции на удалённой статье или осиротевшие ссылки. При любом исключении — откат и понятная ошибка; UI не падает.
- **Ссылки, не являющиеся расходными.** Проверять `Transactions.DebitAccountId`, `DepositProfits` и пару `Debit=dest, Credit=source`; иначе можно создать некорректную операцию (дебет == кредит) или нарушить FK при удалении.
- **Дубли имён.** В разных группах допустимы одинаковые имена; слияние выбирает цель по `Id`, перемещение запрещает дубликат в целевой группе. Проверки не должны ломаться из-за уже существующих legacy-дублей (при перемещении проверяется только целевая группа; при слиянии имя не участвует в поиске).
- **Код статьи при перемещении.** Код меняется, поэтому важны проверка уникальности (`UQ_Accounts_Code`) и отсутствие внешних ссылок на код (в схеме ссылки по `Id`); при гонке — ошибка/повтор пересчёта, без частичного обновления. Вложенные группы (`Code` с `.`) и legacy-коды без числового суффикса должны обрабатываться корректно.
- **Legacy-данные.** Возможны статьи без группы, скрытые имена, валютные/структурные группы, нестандартные коды. Дерево свойств уже показывает «Без группы»; перемещение из неё должно работать, а целевой группой может быть любая реальная группа (кроме скрытых в UI). Слияние не должно пытаться удалять группу-источник.
- **Скрытые элементы.** Скрытые статьи исключаются из списка целей слияния; скрытые группы — из списка целей перемещения; при перемещении скрытой статьи её скрытость сохраняется.
- **HTTP-ошибки.** Валидационные `HbException` возвращать как 400 `{ error }`; не раскрывать текст SQL-исключений; remote-клиент не должен десериализовать пустое тело ответа.
- **WinForms-тесты.** Не вызывать `ShowDialog` в юнит-тестах; проверять диалоги через STA-конструктор и помощники, команды — через fake-сервис и stub-дерево. Соблюдать правило `ClientSize` по контенту.
- **Уведомления и несколько вкладок.** После слияния нужны оба сигнала (`Accounts`, `Transactions`); команды дополнительно обновляют свой корень. При переключении темы док-панель пересоздаётся — известное поведение.

## Критерии готовности

- У статьи расходов в дереве свойств есть команды «Переместить в группу…» и «Объединить…» с иконками; у групп/корня/других доменов их нет.
- Перемещение меняет группу (`ParentAccountId`) и генерирует корректный уникальный код целевой группы, сохраняет имя/описание/скрытость, отклоняет дубликат имени и некорректные цели.
- Слияние переназначает расходные операции (`CreditAccountId`) на целевую статью, атомарно удаляет исходную статью, запрещает self/нетипичные ссылки/пару дебет-кредит, корректно работает при 0 операций и уведомляет дерево/балансы.
- `IAccountsService`/`IAccountsRepository`, HTTP `POST /api/accounts/{id}/merge|move` и `RemoteAccountsService` работают в `inproc` и по HTTP.
- Изменения сразу видны в основном дереве, открытых вкладках свойств и формах операций.
- Сборка `HB.Migration.sln` без ошибок, все тесты зелёные, `--selftest` выводит `SELFTEST expense merge/move: OK` (на изолированной паре LocalDB).
- Добавлен ADR-0031, обновлён `docs/PROJECT-OVERVIEW.md`; после реализации зафиксирован факт в Relate.
