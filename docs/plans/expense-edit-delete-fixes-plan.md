# План устранения замечаний (итерация 2): редактирование и удаление расхода

Замечания к `HB.Client.Tree`:

1. Команда «Редактировать расход…» падает с `System.ArgumentOutOfRangeException: value ('1') must be less than '0'. (Parameter 'value')`.
2. В подтверждении удаления не указана валюта: нужно «удалить … от &lt;дата&gt; на сумму &lt;величина&gt; &lt;валюта&gt;».

---

## Замечание 1. Исключение при открытии формы правки

### Диагностика (воспроизведено изолированно)

Собран временный STA-harness, который вызывает конструктор `AddExpenseForm(accounts, date, save, edit)` с разными комбинациями группы/валюты. Результат:

```
A: group=0 currency=0 -> ArgumentOutOfRangeException: value ('0') must be less than '0'. (Parameter 'value')
   at System.ArgumentOutOfRangeException.ThrowGreaterEqual[T](...)
   at HB.Client.Tree.AddExpenseForm.PresetForEdit(Transaction edit) ... AddExpenseForm.cs:line 195
   at HB.Client.Tree.AddExpenseForm..ctor(...) ... AddExpenseForm.cs:line 52
B: group=1 currency=0 -> value ('1') must be less than '0'
D: group=1 currency=1 -> value ('1') must be less than '0'
```

Исключение возникает ровно в `src/HB.Client.Tree/AddExpenseForm.cs:195`:

```csharp
_group.SelectedIndex = groupIndex;
```

«value &lt; 0» здесь означает, что `_group.Items.Count == 0` в момент выполнения конструктора: устанавливать `SelectedIndex` в data-bound `ComboBox` нельзя, пока не создан его binding-контекст (форма ещё не показана).

### Корневая причина

`_group` (в отличие от `_currency` и `_article`) заполняется через привязку к данным:

```csharp
_group.DataSource = _groups;
_group.DisplayMember = "Name";
```

У data-bound `ComboBox` коллекция `Items` не наполнена на этапе конструктора, поэтому `_group.Items.Count == 0`. `_currency`/`_article` заполняются напрямую через `Items.Add(...)`/`Items.AddRange(...)` и такой проблемы не имеют.

Режим **добавления** маскировал дефект: там предвыбор защищён условием

```csharp
else if (_group.Items.Count > 0) { _group.SelectedIndex = 0; }
```

то есть при пустом `Items` индекс просто не выставлялся (побочный эффект: первый вид расхода не предвыбирался). В режиме правки `PresetForEdit` выставляет индекс безусловно — и падает.

### Исправление

Привести `_group` к тому же способу заполнения, что `_currency`: список строк + параллельный `_groups`.

Файл `src/HB.Client.Tree/AddExpenseForm.cs`:

1. В `BuildLayout` заменить привязку на заполнение элементами (аналогично `_currency`):
   ```csharp
   _group.DropDownStyle = ComboBoxStyle.DropDownList;
   _group.Location = new Point(130, 49);
   _group.Width = 230;
   foreach (var group in _groups)
   {
       _group.Items.Add(group.Name);
   }
   ```
   (убрать `_group.DataSource = _groups;` и `_group.DisplayMember = "Name";`)

2. `SelectedGroupId` (строка 67) — маппинг индекса в `_groups`:
   ```csharp
   public int SelectedGroupId => _group.SelectedIndex >= 0 && _group.SelectedIndex < _groups.Count
       ? _groups[_group.SelectedIndex].Id
       : 0;
   ```

3. `UpdateButtons` (строка 250) — проверять индекс вместо типа элемента:
   ```csharp
   var valid = _group.SelectedIndex >= 0
       && !string.IsNullOrWhiteSpace(_article.Text)
       && decimal.TryParse(_amount.Text.Trim(), out var amount) && amount > 0
       && _currency.SelectedIndex >= 0;
   ```

Прочие места (`PresetForEdit`, `OpenSearch`, предвыбор в конструкторе) уже работают с `SelectedIndex` и после правки будут корректны; изменений не требуют. `_group.SelectedIndex = 0` в режиме добавления теперь реально предвыберет первый вид расхода.

### Проверка

- GUI: правка расхода, у которого вид — **вторая** группа, а валюта — **вторая** в списке валют (ранее именно это давало `value ('1')…`); форма открывается с предзаполненными видом/названием/суммой/валютой.
- GUI: добавление расхода — первый вид предвыбран, значения по умолчанию не сломаны.

---

## Замечание 2. Валюта в подтверждении удаления

### Причина

В `src/HB.Client.Tree/Commands/Commands.cs` (строка 238) сумма выводится без кода валюты:

```csharp
var text = $"Удалить расход «{op.Name}» от {tx.Date:yyyy-MM-dd} на сумму {tx.Amount:0.##}?";
```

### Исправление

Использовать уже сформированное отображаемое значение узла `BranchOp.Value`, которое содержит сумму с кодом валюты (формируется в `ExpensesNode.Resolve` через `FormatValue(t.Amount, map[t.DebitAccountId].CurrencyCode)`):

```csharp
var text = $"Удалить расход «{op.Name}» от {tx.Date:yyyy-MM-dd} на сумму {op.Value}?";
```

Пример результата: `Удалить расход «Макароны» от 2026-09-06 на сумму 120.5 BYN?`

Дополнительных запросов к счетам не требуется.

### Проверка

- GUI: диалог удаления расхода показывает сумму с кодом валюты (BYN/USD/EUR).

---

## Проверка итерации

1. Сборка и тесты: `dotnet build HB.Migration.sln`, `dotnet test HB.Migration.sln` — 0 ошибок/предупреждений, тесты 9/9.
2. `dotnet run --project src/HB.Client.Tree --no-build -- --selftest` — без регрессий (`SELFTEST edit/delete: True`).
3. Ручная GUI-проверка по двум сценариям выше (форма правки для не-первой группы/валюты; текст подтверждения удаления с валютой). Автотестами GUI не покрывается.

## Область изменений

- `src/HB.Client.Tree/AddExpenseForm.cs` — заполнение `_group` без `DataSource`, `SelectedGroupId`, `UpdateButtons`.
- `src/HB.Client.Tree/Commands/Commands.cs` — текст подтверждения удаления.
- Слои Domain/Application/Data/HTTP не затрагиваются.
