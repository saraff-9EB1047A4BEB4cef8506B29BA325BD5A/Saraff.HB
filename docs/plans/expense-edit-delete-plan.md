# План устранения замечаний: команды удаления и редактирования расхода в `HB.Client.Tree`

## Замечание

В клиенте `HB.Client.Tree` нет команд «Удалить расход» и «Редактировать расход»
для листовых узлов операций. Есть только «Добавить расход» (`AddExpenseCommand`),
доступная на узлах «Расходы», месяца и даты.

## Текущее состояние (диагностика)

| Слой | Факт | Файл |
|---|---|---|
| Клиент | `OperationNode` не имеет команд; `BranchOp` хранит `Transaction Tx`, но узел его не отдаёт | `src/HB.Client.Tree/Nodes/Nodes.cs:91`, `Nodes.cs:329` |
| Клиент | Меню строится из `node.Commands`; изображения команд сейчас не используются | `src/HB.Client.Tree/HbTreeControl.cs:436` |
| Клиент | Узлы месяца/даты кэшируют снимок `_operations`, перечитывают данные только ветки (`OperationsBranchNode.GetChildren`) | `Nodes.cs:249`, `Nodes.cs:297` |
| Клиент | Форма расхода умеет только добавление | `src/HB.Client.Tree/AddExpenseForm.cs` |
| Application | `ITransactionsService` / `TransactionsService` — только `Get`/`Add` | `src/HB.Application/ITransactionsService.cs`, `TransactionsService.cs` |
| Domain/Data | `ITransactionsRepository` / `TransactionsRepository` — только `Add`/`GetAll`; схема БД поддерживает `Id` (PK) без изменений | `src/HB.Application/ITransactionsRepository.cs`, `src/HB.Infrastructure.Data/Repositories/TransactionsRepository.cs` |
| HTTP | Сервер и remote-клиент — только `GET`/`POST /api/transactions` | `src/HB.Server/Program.cs:109`, `src/HB.Infrastructure.Remote/RemoteTransactionsService.cs` |

Схема БД не меняется: `Transactions.Id` — `bigint IDENTITY PK`, обновление/удаление по `Id` уже возможно.

## Область изменений (scope)

- Итерация покрывает **расходные проводки** (`OperationKind.None`, кредит — статья `AccountDomain.Expense`) — как в замечании.
- Правка/удаление других веток (доходы, валюта, депозиты, обязательства) в этой итерации не делается, но контракты репозитория/сервиса проектируются общими, чтобы расширить позже без переделки.
- Удаление «осиротевшей» статьи/группы расходов не входит в итерацию (проводка удаляется, счета остаются).

---

## Этап 1. Application + Data: поддержка изменения и удаления проводки

1. `HB.Application/ITransactionsRepository.cs`
   - `Task UpdateAsync(Transaction transaction);`
   - `Task DeleteAsync(long id);`
2. `HB.Infrastructure.Data/Repositories/TransactionsRepository.cs`
   - `UpdateAsync`: `Transaction.Validate`, `ToRecord` (с `Id`), `_connection.DataConnection.UpdateAsync(record)`;
   - `DeleteAsync`: `_connection.GetTable<TransactionRecord>().Where(r => r.Id == id).DeleteAsync()`.
   - Проверить, что `ToRecord` умеет проставлять `Id` (добавить `Id = transaction.Id`).
3. `HB.Application/ITransactionsService.cs`
   - `Task UpdateTransactionAsync(Transaction transaction);`
   - `Task DeleteTransactionAsync(long id);`
4. `HB.Application/TransactionsService.cs`
   - обе операции: валидация (для update), `_unitOfWork.Begin()`, `Commit`/`Rollback`, `_notifier.Notify(HbDataChangeKind.Transactions)` — по образцу `AddTransactionAsync`.

Результат: ядро умеет править/удалять проводку; существующий `HbDataChangeNotifier` обновит дерево.

## Этап 2. HTTP-адаптер

1. `HB.Server/Program.cs`
   - `app.MapPut("/api/transactions/{id:long}", ...)` — `id` из маршрута переопределяет `transaction.Id`, вызывает `UpdateTransactionAsync`;
   - `app.MapDelete("/api/transactions/{id:long}", ...)` — `DeleteTransactionAsync`; `404`, если записи нет.
   - Обработка `HbException` — как у существующих эндпоинтов.
2. `HB.Infrastructure.Remote/RemoteClientBase.cs`
   - добавить `PutAsync<T>(url, body)` и `DeleteAsync(url)` по образцу `PostAsync` (та же авторизация и `X-Hb-Tablespace`).
3. `HB.Infrastructure.Remote/RemoteTransactionsService.cs`
   - реализовать `UpdateTransactionAsync`/`DeleteTransactionAsync` через новые хелперы.

Результат: команды работают и в `--transport http`.

## Этап 3. Клиент дерева: команды правки и удаления

1. `Nodes.cs`
   - В `BranchOp` добавить признак, что операция — расход (например, `bool IsEditableExpense`), заполнять его в `ExpensesNode.Resolve`; остальные ветки — `false`.
   - `OperationNode`: хранить/отдавать исходную проводку (`public Transaction Transaction`) и признак, а `Commands` возвращать `EditExpenseCommand`/`DeleteExpenseCommand` **только** для расходных узлов (иначе — пусто).
2. `Commands/Commands.cs`
   - `DeleteExpenseCommand`:
     - подтверждение `MessageBox` (дата, статья, сумма);
     - `session.GetService<ITransactionsService>().DeleteTransactionAsync(tx.Id)`;
     - обновление дерева (см. п. 3), показ ошибки при исключении.
   - `EditExpenseCommand`: чтение счетов, открытие формы расхода в режиме правки (этап 4), сохранение через `UpdateTransactionAsync`, обновление дерева.
3. Обновление дерева после правки/удаления
   - Добавить хелпер поиска ближайшего `OperationsBranchNode` через `IHbTree.GetParent(node)` и вызывать `tree.Refresh(branch)`: узлы месяца/даты держат кэш и сами данные не перечитывают.
4. `ComponentModel/HbImageProvider.cs`
   - добавить `HbIcons.Edit` и `HbIcons.Delete` + цвета в словарь (для консистентности; меню сейчас иконки не рисует, но ключи должны существовать).

Результат: на листе расхода в контекстном меню появляются «Редактировать расход…» и «Удалить расход…».

## Этап 4. Форма расхода в режиме редактирования

1. Обобщить `AddExpenseForm` без дублирования разметки:
   - необязательный предзаполняющий черновик (дата, `GroupId`, `ArticleName`, `Amount`, `CurrencyAccountId`);
   - заголовок «Редактировать расходную операцию», кнопки «ОК / Отмена» (кнопка «Еще» — только в режиме добавления);
   - `AcceptButton` = «ОК» в режиме правки.
2. Обратный маппинг существующей проводки расхода:
   - статья = кредитный счёт, группа = `article.ParentAccountId`;
   - валюта = дебетный счёт (валютный счёт, `CurrencyCode`).
3. Сохранение в режиме правки:
   - собрать `Transaction` с прежним `Id`, сохранив `OperationKind`/`Quantity`;
   - статья ищется по имени в выбранном виде, при отсутствии создаётся (логика как в `AddExpenseCommand`);
   - дебет = валютный счёт выбранной валюты, кредит = статья; вызов `UpdateTransactionAsync`.
4. Валидация — та же (вид, непустое название, положительная сумма, валюта).

## Этап 5. Тесты и проверки

1. `tests/HB.Infrastructure.Data.Tests` — расширить `AccountsAndTransactions_RoundTrip` (или отдельный тест): после `Add` вызвать `UpdateAsync` (изменить сумму/статью) и `DeleteAsync`, проверить результат `GetAllAsync`.
2. `tests/HB.Server.Tests` — в `RemoteSession_RoundTrips_...` добавить правку и удаление проводки через `ITransactionsService` (проверка `PUT`/`DELETE` и remote-клиента).
3. `src/HB.Client.Tree/Program.cs` (`--selftest`) — после подсчёта расходов выполнить правку и удаление одной расходной проводки через `ITransactionsService`, вывести контрольные счётчики; сидер пересоздаёт данные при каждом запуске, так что регрессии нет.
4. Прогон:
   - `dotnet build HB.Migration.sln` — 0 предупреждений / 0 ошибок;
   - `dotnet test HB.Migration.sln`;
   - `dotnet run --project src/HB.Client.Tree --no-build -- --selftest`;
   - `--selftest --transport http` при поднятом `HB.Server`.
5. GUI-проверка вручную (не покрывается `--selftest`): меню, подтверждение удаления, предзаполнение формы правки, обновление узлов.

## Этап 6. Документация

1. ADR-0021 «Редактирование и удаление расхода»: область (только расходы), обновление через `Update/Delete` репозитория, обновление ветки дерева вместо узла, форма в режиме правки.
2. `docs/PROJECT-OVERVIEW.md`: §4.4 (`ITransactionsService`), §4.11 (команды/форма), §5.6 (сценарии правки/удаления), перечень ADR.

## Критерии приёмки

- В контекстном меню листа расхода есть «Редактировать расход…» и «Удалить расход…»; у операций других веток этих команд нет.
- Правка предзаполняет форму текущими значениями и сохраняет изменения; удаление запрашивает подтверждение.
- После правки/удаления дерево обновляется (пересчитываются месяцы/даты и остатки).
- Работает и in-proc, и через HTTP-адаптер; сборка и все тесты зелёные; `--selftest` без регрессий.

## Риски и решения

- **Кэш узлов месяца/даты.** Обновлять именно ветку (`OperationsBranchNode`), иначе изменения не видны.
- **Новая статья при правке.** Смена названия на несуществующее создаёт статью (как при добавлении); старая статья не удаляется — согласовано с текущей логикой.
- **Устаревший узел.** Проводка могла быть удалена/изменена в другой сессии — обрабатывать исключения и обновлять ветку.
- **Права.** `TransactionsService` пока не использует `IPermissionService` для write-операций; добавлять проверки в этой итерации не планируется (паритет с `Add`).
