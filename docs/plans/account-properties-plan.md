# План: пункт «Свойства» у ветвей дерева и управление типами (группами) сущностей

## Цель

Перенести в `HB.Client.Tree` возможность legacy-клиента управлять справочниками типов/групп сущностей из вкладок «Расходы», «Доходы», «Валюта», «Депозиты», «Обязательства»:

- в контекстном меню узлов `Расходы`, `Доходы`, `Валютные операции`, `Депозиты`, `Обязательства` появить пункт **«Свойства»**;
- пункт открывает в отдельной закрываемой вкладке док-панели отдельное дерево (`HbTreeControl`) управления соответствующими группами/статьями/контрагентами;
- в этом дереве можно добавлять, переименовывать (для валют — менять название и код) и удалять элементы с проверками целостности;
- все изменения сохраняются в существующие счета (`dbo.Accounts`) через `IAccountsService`, работают в локальном режиме (`inproc`) и через HTTP, сразу отражаются в основном дереве и других открытых вкладках;
- покрытие тестами и расширение `--selftest`, документация.

## Что было в legacy (эталон поведения)

| Вкладка legacy | Кнопка «Свойства» | Окно | Модель |
|---|---|---|---|
| Расходы | `HbExpenses` → `propToolStripButton_Click` | `EditExpenses` | Дерево: типы расходов (группы) → наименования (статьи). Добавление группы/статьи, правка, удаление. Дополнительно было слияние наименований (`MergeExpensesNames`). |
| Доходы | `HbProfits` → `propToolStripButton_Click` | `EditPropertiesForm` | Плоский список наименований доходов: добавить/править/удалить. |
| Валюта | `HbCurrency` → `propToolStripButton_Click` | `EditPropertiesForm` | Плоский список наименований валют (`1` базовая и `2.%` иностранные): добавить/править/удалить. Базовая валюта не удалялась, но переименовывалась. |
| Депозиты | `HbDeposit` → `propToolStripButton_Click` | `EditPropertiesForm` | Плоский список наименований депозитов: добавить/править/удалить. |
| Обязательства | `HbLiability` → `propertiesToolStripButton_Click` | `LiabilityProperties` | Дерево с двумя фиксированными корнями «Должники»/«Кредиторы» и контрагентами под ними: добавить/править/удалить (корни не редактируются). |

Legacy-удаление расходной группы удаляло и вложенные наименования; в новой модели из-за FK на `dbo.Transactions`/`dbo.DepositProfits` безопасно только удаление неиспользуемых элементов (см. решения).

## Текущее состояние (диагностика)

| Слой | Факт | Файл |
|---|---|---|
| Клиент, узлы | Пять ветвей наследуют `OperationsBranchNode`: `ExpensesNode`, `ProfitsNode`, `CurrencyOperationsNode`, `DepositsNode`, `LiabilitiesNode`. Команды ветви: `Обновить`, `Добавить …`, у расходов дополнительно `AddAccountGroupCommand`. Пункта «Свойства» нет. | `src/HB.Client.Tree/Nodes/Nodes.cs:93-177,205-346` |
| Клиент, контекстное меню | `HbTreeControl.BuildContextMenu` строит пункты по `node.Commands`, добавляет разделитель и фиксированные «Копировать полный путь», «Открыть в новом окне». | `src/HB.Client.Tree/HbTreeControl.cs:619-675` |
| Клиент, вкладки | `IHbDockService.OpenNode(node, context)` уже создаёт новую closable-вкладку `TreeDockContent` с отдельным `HbTreeControl` и загружает в неё переданный корневой узел. Используется пунктом «Открыть в новом окне». | `src/HB.Client.Tree/HbDockService.cs:15-21`, `TreeDockContent.cs`, `TreeMainForm.cs:104-108` |
| Клиент, дерево | Команда получает только `IHbTree`; метода открытия вкладки в интерфейсе нет, доступ к `_dockService` есть только внутри `HbTreeControl`. | `src/HB.Client.Tree/ComponentModel/TreeContracts.cs:19-32`, `HbTreeControl.cs:19` |
| Клиент, уведомления | `HbTreeControl.OnDataChanged` при `Accounts`/`Transactions` обновляет только `OperationsBranchNode`/`BalancesNode`; подписка на `IHbDataChangeNotifier` появляется у раскрытых `TablespaceChildNode`. | `src/HB.Client.Tree/HbTreeControl.cs:238-252,289-307` |
| Клиент, формы | Формы операций используют счета-статьи: расходы — `Expense`/`Article` с `ParentAccountId` группы; доходы — `Profit`/`Article`; валюта — `Currency`/`Article` с `CurrencyCode`; депозиты — `Deposit`/`Article`; обязательства — `Liability`/`Article` с кодом `6.*`/`7.*`. | `AddExpenseForm.cs`, `AddProfitForm.cs`, `CurrencyOperationForm.cs`, `DepositOperationForm.cs`, `LiabilityOperationForm.cs`, `Nodes.cs` |
| Клиент, помощники | `ExpenseCommandHelper.CreateGroup/CreateArticle/NextArticleCode` уже создают группы/статьи расходов с проверками; `OperationAccounts.Create` создаёт статьи Profit/Deposit/Currency/Liability с кодами `30.N`/`3.N`/`2.N`/`6.N`/`7.N`. | `src/HB.Client.Tree/Commands/Commands.cs:138-223`, `Commands/ProfitCommands.cs:132-186` |
| Клиент, диалоги | Есть текстовый промпт с начальным значением `HbTextPromptDialog.Prompt(title, owner, initialValue)`. Отдельного диалога для валюты (название + код) нет. | `src/HB.Client.Tree/Dialogs.cs:5-50` |
| Application | `IAccountsService`: только `GetAccountsAsync`, `AddAccountAsync`, `GetAccountAsync`. Мутаций обновления/удаления нет. `AccountsService.AddAccountAsync` уведомляет `HbDataChangeKind.Accounts`. | `src/HB.Application/IAccountsService.cs`, `AccountsService.cs` |
| Data | `IAccountsRepository`/`AccountsRepository`: только чтение, добавление, поиск по Id/Code. `ToRecord` не переносит `Id` (для insert это не нужно, для update потребуется). | `src/HB.Application/IAccountsRepository.cs`, `src/HB.Infrastructure.Data/Repositories/AccountsRepository.cs` |
| Схема | `dbo.Accounts(Id, Code UNIQUE, Name, Description, Kind, ParentAccountId FK→Accounts, Domain, CurrencyCode)`. `dbo.Transactions.DebitAccountId/CreditAccountId` и `dbo.DepositProfits.DepositAccountId/CurrencyAccountId` — FK на `Accounts` без каскадов. Изменений схемы не требуется. | `src/HB.Infrastructure.Data/db/tenant/template.sql:10-45` |
| HTTP/Remote | Сервер: `GET /api/accounts`, `GET /api/accounts/{id}`, `POST /api/accounts`; `PUT`/`DELETE` отсутствуют. `RemoteAccountsService` умеет только чтение/добавление; `RemoteClientBase` имеет `PutAsync<T>`, возвращающий тело ответа. | `src/HB.Server/Program.cs:64-115`, `src/HB.Infrastructure.Remote/RemoteAccountsService.cs`, `RemoteClientBase.cs` |
| Тесты/проверка | Есть `ContextMenuTests` (проверка пунктов и иконок), STA-тесты узлов/диалогов, интеграционные тесты LocalDB, `--selftest` с проверками операций. | `tests/HB.Client.Tree.Tests/ContextMenuTests.cs`, `src/HB.Client.Tree/Program.cs` |

## Область изменений (scope)

**Входит:**

- пункт контекстного меню «Свойства» у пяти ветвей дерева и открытие отдельной вкладки с деревом свойств;
- деревья свойств по ветвям (структура и команды — в таблице ниже);
- добавление/переименование/изменение кода валюты/удаление соответствующих счетов;
- серверные операции обновления и удаления счетов с проверками целостности и уведомлением об изменениях;
- HTTP `PUT/DELETE /api/accounts` и методы `RemoteAccountsService`;
- диалог валюты (название + трёхбуквенный код);
- обновление основного дерева и открытых вкладок свойств после изменений;
- тесты (`Data`, `Bootstrap`, `Server`, `Client.Tree`), расширение `--selftest`;
- ADR и обновление `docs/PROJECT-OVERVIEW.md`.

**Не входит:**

- изменение схемы БД и миграции: используются существующие `dbo.Accounts` и FK;
- слияние наименований расходов (`MergeExpensesNames`) — отдельная задача;
- перемещение статей между группами, изменение порядка, массовые операции;
- изменение кода/домена/вида/родителя счёта из UI свойств (коды генерируются автоматически; редактируются только `Name` и, для валют, `CurrencyCode`);
- управление провайдерами валют, базовой валютой (остаётся в «Администрировании») и группами-контейнерами `1`/`2`/`3`/`30`/`6`/`7`;
- изменение legacy-клиента `HB.Client` и импорта `HB.Import`;
- новые роли/права: используются существующие проверки доступа к табличному пространству и `IAccountsService`.

## Ключевые решения

### 1. Открытие свойств в отдельной вкладке

- Расширить `IHbTree` (`src/HB.Client.Tree/ComponentModel/TreeContracts.cs`):
  ```csharp
  bool CanOpenInNewTab { get; }
  void OpenInNewTab(IHbTreeNode node);
  ```
- В `HbTreeControl`:
  - `CanOpenInNewTab => _dockService is not null && _context is not null`;
  - `OpenInNewTab(node)` вызывает `_dockService.OpenNode(node, _context)` (если сервис/контекст недоступны — no-op).
  - Существующий пункт «Открыть в новом окне» можно перевести на этот же метод, поведение не меняется.
- Новая команда `OpenPropertiesCommand` (Name «Свойства», иконка — новый ключ `HbIcons.Properties`, например доступная в `FluentIcons.Common.Icon` иконка `DocumentSettings`/`Options`; проверить наличие в версии пакета и добавить в `Specs`/`Tones`, тест `ThemeSmokeTests` покроет автоматически):
  - в `OperationsBranchNode` добавить виртуальное свойство `protected virtual AccountDomain? PropertiesDomain => null;` и включать команду в `Commands` после `ExtraCommands`, если домен задан;
  - переопределить в пяти ветвях: `Expense`, `Profit`, `Currency`, `Deposit`, `Liability`;
  - при вызове получить `IAccountsService` из `Session` ветви (ветвь — `TablespaceChildNode`) и вызвать `tree.OpenInNewTab(new <Domain>PropertiesRootNode(Tablespace, accountsService))`; если `CanOpenInNewTab == false` — ничего не делать.
- Корневой узел дерева свойств и заголовок вкладки повторяют `Name` исходного узла, для которого открыты свойства: «Расходы», «Доходы», «Валютные операции», «Депозиты», «Обязательства» (без суффиксов «— свойства»). `OpenPropertiesCommand` передаёт имя исходного узла в корневой узел свойств, чтобы заголовок и корень всегда совпадали с открытым узлом. Вкладка closable, при закрытии существующий механизм `HbTreeControl.Dispose` отписывается от уведомлений и освобождает узлы.
- Каждое нажатие открывает новую вкладку (как «Открыть в новом окне»); повторное открытие существующей вкладки не требуется. Переключение темы по-прежнему пересоздаёт док-панель (известное поведение).

### 2. Модель деревьев свойств

Новые узлы — в `src/HB.Client.Tree/Nodes/AccountPropertiesNodes.cs`. Корень наследует `TablespaceChildNode` (чтобы `HbTreeControl.Expand(root)` подписал вкладку на `IHbDataChangeNotifier`), получает `IAccountsService` в конструкторе и загружает снимок `GetAccountsAsync()` в `GetChildren()`. Дочерние узлы хранят сервис и снимок `Account`, поэтому их легко тестировать с fake-сервисом без `Context`.

Общее:

- групповые узлы — иконка `HbIcons.Group`, статьи — профильные иконки (`ExpenseItem`, `ProfitItem`, `Rate`, `Deposits`, `Liabilities`), команды — `Add`/`Edit`/`Delete`/`Refresh`;
- `Value` статьи: код счёта; для валюты — `CurrencyCode` и/или название (см. ниже); `Comment` — пояснение (например, группа/код);
- сортировка: группы по коду (натурально) и имени, статьи по имени (CurrentCultureIgnoreCase), затем по коду;
- пустой список — узел без детей (можно добавить `PlaceholderNode` «Нет элементов»);
- все ошибки команд показываются `MessageBox` с владельцем `tree as IWin32Window`, без падения; после успешной мутации дерево обновляется (корень/группа).

| Ветка | Корень (совпадает с именем узла) | Уровень 1 | Уровень 2 | Команды |
|---|---|---|---|---|
| Расходы | «Расходы» | Рекурсивно: группы `Domain=Expense, Kind=Group` по `ParentAccountId` (подгруппы вложены в родительские группы); при наличии статей с отсутствующим/неизвестным `ParentAccountId` — виртуальный узел «Без группы» (только просмотр/правка/удаление статей, без добавления). | Подгруппы и статьи `Domain=Expense, Kind=Article` с `ParentAccountId == group.Id`, сортировка по имени. | Корень: «Добавить группу…», «Обновить». Группа: «Добавить статью…», «Переименовать…», для вложенных (код с `.`) — «Скрыть…»/«Показать…», «Удалить», «Обновить». Статья: «Переименовать…», для вложенных — «Скрыть…»/«Показать…», «Удалить». |
| Доходы | «Доходы» | Статьи `Domain=Profit, Kind=Article` (плоский список; группы-контейнеры, если есть, показываются как read-only узлы по `ParentAccountId`, статьи без группы — на корне). | — | Корень: «Добавить доход…», «Обновить». Статья: «Переименовать…», «Удалить». |
| Валютные операции | «Валютные операции» | Группы `Domain=Currency, Kind=Group` (1 «Базовая валюта», 2 «Иностранная валюта», …) как **read-only** узлы; статьи без группы — на корне. | Статьи `Domain=Currency, Kind=Article` (включая с пустым `CurrencyCode` — показывать «(нет кода)»), под своим `ParentAccountId`. | Корень: «Добавить валюту…», «Обновить». Статья: «Изменить…» (название + код), «Удалить» (если разрешено, см. ниже). Группы не переименовываются/не удаляются. |
| Депозиты | «Депозиты» | Статьи `Domain=Deposit, Kind=Article` (плоский список; группы-контейнеры — read-only по `ParentAccountId`). | — | Корень: «Добавить депозит…», «Обновить». Статья: «Переименовать…», для вложенных — «Скрыть…»/«Показать…», «Удалить». |
| Обязательства | «Обязательства» | Два фиксированных read-only узла: «Должники» (`Code` начинается с `6.`) и «Кредиторы» (`7.`), соответствующие `LiabilityOperation.Debt/Credit`. | Статьи `Domain=Liability, Kind=Article`, классифицируемые через `LiabilityDraft.IsCounterparty` (код `6.*`/`7.*`). | Корень: «Обновить». Фиксированная группа: «Добавить контрагента…», «Обновить». Статья: «Переименовать…», для вложенных — «Скрыть…»/«Показать…», «Удалить». |

Детали по ветвям:

- **Расходы.** Добавление группы — через `ExpenseCommandHelper.CreateGroup` (валидация длины/скрытого значения, код `G{N}`), с дополнительной проверкой уникальности имени группы. Добавление статьи — через `ExpenseCommandHelper.CreateArticle`/`NextArticleCode` (`group.Code.N`), но перед вызовом проверять дубликат по имени в группе и **не** молча возвращать существующую статью, а показывать ошибку «уже существует». «Без группы» — read-only группа без команды добавления; статьи в ней доступны для переименования/удаления.
- **Доходы.** Добавление — `OperationAccounts.Create(service, name, null, AccountDomain.Profit)` (код `30.N`, родитель — группа `30`, если есть); перед вызовом проверка дубликата имени среди статей Profit.
- **Валюты.**
  - Показ всех статей `Domain=Currency, Kind=Article`; базовые (`1.*`) не удаляются (как в legacy), переименование/смена кода разрешены.
  - Добавление — только иностранная валюта через `OperationAccounts.Create(service, name, code)` (код `2.N`, родитель — группа `2`, если есть), как `AddCurrencyName` в legacy.
  - Диалог валюты: новый `CurrencyPropertyDialog` (code-only WinForms, без Designer): поля «Название» и «Код валюты» (3 заглавные латинские буквы, авто-верхний регистр), кнопки ОК/Отмена, `AccessibleName` для STA-тестов, `ClientSize` по границам контента (см. известное правило отступов). Кнопка ОК недоступна/валидация до корректного ввода.
  - Проверка уникальности: название и `CurrencyCode` среди валютных статей (case-insensitive), исключая редактируемый счёт; при импортированных дублях проверка выполняется только при фактическом изменении поля.
  - Смена `CurrencyCode` у счёта, на который ссылаются `Transactions` или `DepositProfits`, запрещается с понятным сообщением (код участвует в группировке остатков и отчётов; для истории — деноминация/новая валюта). Для неиспользуемых валют код менять можно.
  - Базовая валюта (группа `1`) не удаляется через свойства; новые базовые валюты по-прежнему добавляются админ-командой «Установить новую базовую валюту».
- **Депозиты.** Добавление — `OperationAccounts.Create(service, name, null, AccountDomain.Deposit)` (код `3.N`, родитель — группа `3`, если есть), проверка дубликата имени.
- **Обязательства.** Контрагенты — статьи с кодом `6.N` (должники, `OperationKind.Receivable`) и `7.N` (кредиторы, `OperationKind.Payable`), см. `LiabilityDraft.GetGroupCode/IsCounterparty`. Добавление — `OperationAccounts.Create(service, name, null, AccountDomain.Liability, "6"|"7")`, проверка дубликата имени в пределах соответствующего корня.

### 3. CRUD счетов: сервис, репозиторий, валидация

`IAccountsRepository`:

```csharp
Task UpdateAsync(Account account);
Task DeleteAsync(int id);
Task<bool> IsReferencedAsync(int id); // ссылки Transactions + DepositProfits
```

`AccountsRepository`:

- `UpdateAsync` — обновление записи по `Id`. Для update `ToRecord` должен переносить `Id` (сейчас не переносит); проверить, что insert с `Id=0` продолжает работать или разделить мапперы insert/update.
- `DeleteAsync` — удаление по `Id`.
- `IsReferencedAsync` — linq2db-проверки: `Transactions` (`DebitAccountId == id || CreditAccountId == id`) и `DepositProfits` (`DepositAccountId == id || CurrencyAccountId == id`), возврат `true` при любой ссылке. Дочерние счета проверяются в сервисе по списку счетов (нужно отдельное сообщение для непустой группы).

`IAccountsService`:

```csharp
Task UpdateAccountAsync(Account account);
Task DeleteAccountAsync(int id);
```

`AccountsService`:

- `UpdateAccountAsync`:
  1. `Account.Validate(account)`; нормализовать `Name = account.Name.Trim()`, длина ≤ 256.
  2. Загрузить существующий счёт по `Id`; нет — `HbException("Счёт не найден.")`.
  3. Запретить изменение неизменяемых полей: `Code`, `Domain`, `Kind`, `ParentAccountId` должны совпадать с существующими; иначе `HbException("Нельзя изменить код, вид или группу счёта.")` (UI правит только `Name`/`CurrencyCode`/`Description`).
  4. Проверка уникальности при изменении `Name`: для статьи — в пределах `Domain` + `ParentAccountId` (для обязательств при отсутствии родителя — по префиксу кода `6.`/`7.`); для группы — среди групп того же `Domain`; исключить текущий `Id`. При неизменном имени проверку не выполнять (не ломать возможные legacy-дубли).
  5. Для валютной статьи при изменении `CurrencyCode`: проверить формат `^[A-Z]{3}$`, уникальность среди `Domain=Currency, Kind=Article` (исключая себя) и отсутствие ссылок (`IsReferencedAsync`) — используемый счёт нельзя перекодировать; при пустом коде разрешить только если пользователь задаёт корректный код (диалог требует код).
  6. `_accounts.UpdateAsync(account)`; `_notifier.Notify(HbDataChangeKind.Accounts)`.
- `DeleteAccountAsync`:
  1. Загрузить счёт; нет — идемпотентно завершить/или `HbException("Счёт не найден.")` (для UI приемлемо сообщение; для HTTP 404/400 — см. ниже).
  2. Проверить дочерние счета (`ParentAccountId == id`) → `HbException("Нельзя удалить группу: в ней есть вложенные элементы.")`.
  3. `IsReferencedAsync(id)` → `HbException("Нельзя удалить элемент: он используется в операциях или процентах по депозитам.")`.
  4. `_accounts.DeleteAsync(id)`; `_notifier.Notify(HbDataChangeKind.Accounts)`.
- Все бизнес-ошибки — `HbException` (используется в admin-эндпоинтах и удобен для HTTP 400); UI-команды ловят любое исключение и показывают сообщение.
- Гонка с FK: если между проверкой и удалением появилась ссылка, БД бросит SQL-исключение; UI-команда ловит и показывает ошибку (без падения). Для HTTP не раскрывать детали SQL.

### 4. HTTP и remote-клиент

`src/HB.Server/Program.cs`:

- `PUT /api/accounts/{id:int}`: авторизация как у остальных (`RequireAuthorization`, `ReadIdentity`, `OpenTrusted`), `account.Id = id`, вызов `UpdateAccountAsync`, успех `Results.Ok(id)`; `HbException` → `Results.BadRequest(new { error = ex.Message })`.
- `DELETE /api/accounts/{id:int}`: вызов `DeleteAccountAsync`, успех `Results.Ok()`; `HbException` → `Results.BadRequest(new { error = ex.Message })`.
- Порядок маршрутов не конфликтует с существующими `GET /api/accounts/{id:int}` и `POST /api/accounts`.

`src/HB.Infrastructure.Remote`:

- `RemoteAccountsService.UpdateAccountAsync(Account account)` → `PUT /api/accounts/{account.Id}`;
- `RemoteAccountsService.DeleteAccountAsync(int id)` → `DELETE /api/accounts/{id}`;
- в `RemoteClientBase` добавить void-перегрузку `PutAsync(string url, object body)` (без разбора тела) или использовать существующий generic с ответом-идентификатором; предпочтительно void-перегрузку, чтобы не зависеть от тела ответа.
- Контракт `Account` JSON не меняется.

### 5. Обновление дерева и уведомления

- `AccountsService` уже уведомляет `HbDataChangeKind.Accounts`; новые update/delete также уведомляют.
- `HbTreeControl.OnDataChanged`: для `HbDataChangeKind.Accounts` обновлять не только `OperationsBranchNode`, но и `AccountPropertiesRootNode`:
  ```csharp
  e.Kind == HbDataChangeKind.Transactions
      ? n is BalancesNode || n is OperationsBranchNode
      : n is OperationsBranchNode || n is AccountPropertiesRootNode
  ```
  Это синхронизирует открытые вкладки свойств с изменениями из форм операций (создание валюты/депозита/контрагента/группы) и из других вкладок.
- Команды свойств после успешной мутации дополнительно вызывают `tree.Refresh(root)` (корень ищется подъёмом по `GetParent` до `AccountPropertiesRootNode`), чтобы не зависеть от того, подписан ли конкретный экземпляр контрола. После добавления статьи/контрагента раскрывать соответствующую группу.
- Основное дерево после переименования/удаления обновляется существующим механизмом `OnDataChanged` (перестраивает ветви операций) и явными `Refresh` команд свойств не затрагивается. Отчёты/OLAP читают счета при раскрытии/обновлении — достаточно существующего поведения; при необходимости пользователь нажимает «Обновить».

## Пошаговый план реализации

### Этап 1. Domain/Data/Application: обновление и удаление счетов

1. Расширить `IAccountsRepository` методами `UpdateAsync`, `DeleteAsync`, `IsReferencedAsync`; реализовать в `AccountsRepository` (исправить перенос `Id` в `ToRecord` для update; проверить insert).
2. Расширить `IAccountsService` методами `UpdateAccountAsync`, `DeleteAccountAsync`; реализовать в `AccountsService` с валидациями из раздела 3 и уведомлением `Accounts`.
3. Проверить, что существующие вызовы `AddAccountAsync` не затронуты (в том числе счета без `CurrencyCode`, которые создают тесты и импорт).

### Этап 2. HTTP и remote

1. Добавить `PUT`/`DELETE /api/accounts/{id:int}` в `Program.cs`.
2. Добавить `RemoteAccountsService.UpdateAccountAsync`/`DeleteAccountAsync` и при необходимости void-перегрузку `PutAsync` в `RemoteClientBase`.

### Этап 3. Открытие вкладки свойств в клиенте

1. Расширить `IHbTree` методами `CanOpenInNewTab`/`OpenInNewTab`, реализовать в `HbTreeControl` через `_dockService.OpenNode`.
2. Добавить иконку `HbIcons.Properties` (доступный FluentIcon + тон) в `HbImageProvider`.
3. В `OperationsBranchNode` добавить `PropertiesDomain` и включить `OpenPropertiesCommand` в `Commands`; переопределить в пяти ветвях.
4. Реализовать `OpenPropertiesCommand` в `Commands/AccountPropertiesCommands.cs`, который создаёт корневой узел свойств с `IAccountsService` из сессии, передаёт ему `Name` исходного узла (корень и заголовок вкладки совпадают с открытым узлом) и вызывает `tree.OpenInNewTab`.

### Этап 4. Узлы свойств, команды и диалог валюты

1. Добавить `Nodes/AccountPropertiesNodes.cs`: корни и узлы по таблице раздела 2 (группы/статьи/фиксированные корни обязательств, «Без группы»).
2. Добавить `CurrencyPropertyDialog.cs` (название + код валюты, `AccessibleName`, валидация, `ClientSize` по контенту).
3. Добавить команды в `Commands/AccountPropertiesCommands.cs`:
   - `AddExpenseGroupPropertyCommand`, `AddExpenseArticlePropertyCommand`, `AddProfitPropertyCommand`, `AddDepositPropertyCommand`, `AddCurrencyPropertyCommand`, `AddLiabilityCounterpartyPropertyCommand` (или единые команды с параметром типа узла — выбрать по месту, сохранив стиль существующих команд);
   - `RenamePropertyCommand`, `EditCurrencyPropertyCommand`, `DeletePropertyCommand`;
   - проверки имени/дубликатов/скрытых значений (`.` в начале), вызовы `IAccountsService`, обработка ошибок, обновление дерева.
4. Обновить `HbTreeControl.OnDataChanged` для обновления `AccountPropertiesRootNode`.
5. При необходимости вынести общие хелперы генерации кодов/валидации из `Commands.cs`/`ProfitCommands.cs` (не ломая существующие команды) и переиспользовать их.

### Этап 5. Тесты и `--selftest`

1. `tests/HB.Infrastructure.Data.Tests`: тест `AccountsRepository` update/delete/IsReferencedAsync (children/transactions; отдельно DepositProfits при необходимости).
2. `tests/HB.Bootstrap.Tests`: `Accounts_UpdateDelete_ValidatesReferencesAndNotifies`: правка имени сохраняется; запрет изменения Code/Domain/Kind/ParentAccountId; дубликат имени/кода отклоняется; удаление группы с детьми и используемого счёта отклоняется; удаление неиспользуемых статьи/группы проходит.
3. `tests/HB.Server.Tests`: HTTP round-trip `RemoteAccountsService`: создать счета, переименовать, удалить неиспользуемый; удаление используемого/с детьми возвращает ошибку; проверить, что `Entity` после update читается с новым именем.
4. `tests/HB.Client.Tree.Tests`:
   - `ContextMenuTests`: у пяти ветвей в `Commands` есть «Свойства» с иконкой и в контекстном меню; порядок пунктов; `OpenPropertiesCommand` открывает корень нужного типа/домена через `IHbDockService` (stub фиксирует переданный узел), причём `Name` корня и заголовок вкладки совпадают с `Name` исходной ветви;
   - новый файл `AccountPropertiesNodeTests.cs` с fake `IAccountsService` в памяти: маппинг расходов (группы/статьи/без группы), доходов/депозитов (плоский список), валют (группы read-only + `CurrencyCode`), обязательств (должники/кредиторы по `6.*`/`7.*`), команды и их названия/иконки, сортировка, отсутствие команд удаления у read-only/фиксированных групп;
   - STA-тест `CurrencyPropertyDialog`: предзаполнение, валидация кода (3 заглавные буквы), состояние ОК, `AcceptButton`;
   - проверка валидаторов/генерации кодов (уникальность, скрытые значения, длина названия) без показа модальных диалогов.
5. `src/HB.Client.Tree/Program.cs`, `RunSelftest`: добавить `CheckAccountProperties(context)` — на временных счетах с уникальным суффиксом создать группу и статью расходов, переименовать, проверить запрет удаления группы с ребёнком и используемого счёта (с временной проводкой и последующей очисткой), удалить в обратном порядке; вывести `SELFTEST account properties: OK`; всё чистить в `finally`.
6. Прогнать тесты и selftest на изолированной паре LocalDB (см. ниже).

### Этап 6. Документация и память

1. Добавить ADR `docs/adr/0030-account-properties.md`: пункт «Свойства», маппинг legacy-справочников на счета, структура деревьев, правила CRUD/удаления, HTTP-контракт, отсутствие миграций.
2. Обновить `docs/PROJECT-OVERVIEW.md`: описание клиента дерева и новых endpoint'ов счетов.
3. После проверенной реализации зафиксировать факт в Relate (`ProjectMemory`) о принятых решениях и проверенных командах.

## Тестирование и проверка

### Команды

```powershell
dotnet build HB.Migration.sln
dotnet test HB.Migration.sln
dotnet run --project src/HB.Client.Tree -- --selftest --system-db <новое_имя> --tenant-db <новое_имя> --data-dir <свежий_каталог> --tablespace <новое_имя>
```

Учитывать известные ограничения: интеграционные тесты требуют `MSSQLLocalDB`, используют фиксированные имена БД и удаляют их; не запускать параллельно с другими экземплярами тестов. `--selftest` и `--demo` пересоздают таблицы — запускать только на свежей изолированной паре БД, не на `HB_Primary_*`.

### Ручная проверка

- Запустить клиент на свежей изолированной паре LocalDB, войти `admin`/`admin123`.
- ПКМ по каждому из узлов «Расходы», «Доходы», «Валютные операции», «Депозиты», «Обязательства» → «Свойства»: открывается отдельная вкладка с соответствующим деревом, корневой узел и заголовок вкладки имеют то же наименование, что и узел, для которого открыты свойства; вкладка закрывается, основное дерево не ломается.
- Расходы: добавить группу, добавить статью в группу, переименовать группу и статью, удалить пустую/неиспользуемую статью и группу; попытаться удалить группу со статьёй или используемую статью — понятная ошибка.
- Доходы/Депозиты: добавить/переименовать/удалить элемент; убедиться, что в формах добавления операций появились новые значения.
- Валюты: добавить валюту с кодом (например, `USD`/`Доллар США`), переименовать, изменить код у неиспользуемой валюты; у используемой валюты смена кода запрещена; базовая валюта не удаляется; в дереве и «Остатках» отображается корректно.
- Обязательства: в «Должниках» и «Кредиторах» добавить/переименовать/удалить контрагента; в форме операции контрагент появляется в нужной группе.
- Переименовать группу/статью при открытом основном дереве — названия в дереве операций и отчётах обновляются; изменения из формы операции (кнопка «Создать») появляются в уже открытой вкладке свойств.
- Проверить работу в `inproc` и через HTTP-сервер (CRUD свойств и ошибки валидации).

## Риски и краевые случаи

- **Удаление ссылочных счетов.** `Transactions` и `DepositProfits` ссылаются на `Accounts` по FK без каскада. Удаление используемой статьи/валюты/депозита/контрагента должно блокироваться до SQL с понятным сообщением; гонка/прямой вызов API всё равно не должны приводить к падению UI.
- **Удаление группы с детьми.** В legacy удалялись вместе с наименованиями; в новой модели это может удалить используемые счета. План запрещает удаление непустой группы — сначала удаляются/освобождаются дочерние статьи. Если продукту нужно каскадное удаление, это отдельное решение с явным подтверждением и проверкой ссылок.
- **Структурные группы.** Группы валют `1`/`2`, доходов `30`, депозитов `3`, обязательств `6`/`7` и виртуальная «Без группы» не должны иметь команд переименования/удаления/добавления не в свою ветку. Базовая валюта (`1.*`) не удаляется из свойств (как в legacy); для новых базовых валют остаётся админ-команда.
- **Смена `CurrencyCode`.** Код валюты участвует в группировке остатков (`CurrencyBalanceService`) и в отчётах; у счёта с проводками/процентами смена кода запрещена. Переименование названия безопасно и отражается в UI, так как операции ссылаются на `Id` счёта.
- **Импортированные/legacy-данные.** Возможны дубли имён, статьи без группы (`ParentAccountId = null`), валютные статьи без `CurrencyCode`, отсутствие групп `30`/`3`/`2`. Деревья должны показывать такие элементы без падения («Без группы», «(нет кода)»), а проверки уникальности при правке не должны ломаться из-за уже существующих дублей (проверять только изменяемое поле/исключая себя).
- **Код счёта.** Не редактируется из свойств; генерируется существующими хелперами (`G{N}`, `group.Code.N`, `30.N`, `3.N`, `2.N`, `6.N`, `7.N`) с проверкой занятости. Уникальность `Code` обеспечивается `UQ_Accounts_Code`.
- **Уведомления и несколько вкладок.** Один и тот же `IAccountsService`/нотификатор сессии используется всеми контролами; команды дополнительно обновляют свой корень, чтобы не зависеть от подписки. При переключении темы док-панель пересоздаётся и вкладки сбрасываются — известное поведение, не регрессия.
- **HTTP-ошибки.** Валидационные `HbException` в новых эндпоинтах возвращать как 400 с `{ error }` (не 401/500); не раскрывать текст SQL-исключений. `RemoteClientBase` не должен пытаться десериализовать пустое тело `DELETE`/`PUT`.
- **WinForms-диалоги в тестах.** Не вызывать `ShowDialog` в юнит-тестах; команды тестировать через stub-дерево/`IHbDockService` и fake-сервис, диалог валюты — STA-конструктором. Соблюдать правило `ClientSize` по контенту без лишнего нижнего отступа.

## Критерии готовности

- У узлов «Расходы», «Доходы», «Валютные операции», «Депозиты», «Обязательства» в контекстном меню есть пункт «Свойства» с иконкой; он открывает отдельную закрываемую вкладку с деревом управления соответствующей ветви, корневой узел и заголовок вкладки совпадают по наименованию с исходным узлом.
- В деревьях свойств работают добавление/переименование/удаление (для валют — изменение названия и кода) с проверками дубликатов, скрытых значений, ссылок и вложенности; read-only/фиксированные группы защищены от изменения.
- `IAccountsService`/`IAccountsRepository` поддерживают update/delete с валидацией и уведомлением; HTTP `PUT/DELETE /api/accounts/{id}` и `RemoteAccountsService` работают в обеих транспортах.
- Изменения сразу видны в основном дереве, в открытых вкладках свойств и в формах операций.
- Сборка `HB.Migration.sln` без ошибок, все тесты зелёные, `--selftest` выводит `SELFTEST account properties: OK` (на изолированной паре LocalDB).
- Добавлен ADR-0030, обновлён `docs/PROJECT-OVERVIEW.md`; после реализации зафиксирован факт в Relate.
