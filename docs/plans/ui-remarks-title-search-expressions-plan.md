# План доработок UI: заголовок окна, форма поиска, выражения в «Затратах»

Замечания к `HB.Client.Tree`:

1. В заголовке главного окна убрать приписку «— дерево» (сейчас: «Домашняя бухгалтерия HB 3.0 — дерево»).
2. На форме поиска (`Поиск`) поле «Фильтр» сделать read-only; фокус ввода по умолчанию размещать в поле «Наименование».
3. На форме добавления расхода в поле «Затраты» поддержать простые математические выражения (`123*2`, `12+56-5` и т. п.) для вычисления суммы.

---

## Замечание 1. Заголовок окна без «— дерево»

### Текущее состояние

- `src/HB.Client.Tree/TreeMainForm.cs:37` — `Text = HbProductInfo.TreeTitle;`.
- `src/HB.Bootstrap/HbProductInfo.cs:43` — `TreeTitle => HbText.Format(HbKeys.Product.TreeTitle, Name, VersionShort)`.
- `src/HB.Localization/Resources/Strings.resx:37-39` — `Product.TreeTitle = "{0} {1} — дерево"`.
- `src/HB.Localization/Resources/Strings.en.resx:37-39` — `Product.TreeTitle = "{0} {1} — tree"`.
- `src/HB.Client.Tree/HB.Client.Tree.csproj:9` — `<AssemblyTitle>Домашняя бухгалтерия HB — дерево</AssemblyTitle>`.
- Уже существующая строка `Product.MainTitle` в обоих ресурсах имеет нужный формат `"{0} {1}"`.
- Ожидания в проверках:
  - `src/HB.Client.Tree/Program.cs:459-460` (`--selftest`, ru/en title);
  - `tests/HB.Localization.Tests/LocalizationResourcesTests.cs:107-108`;
  - `tests/HB.Client.Tree.Tests/LocalizationTests.cs:423`.

### Изменения

1. В `Strings.resx` и `Strings.en.resx` изменить `Product.TreeTitle` на `"{0} {1}"` (без суффикса «— дерево» / «— tree»). Ключ и свойство `HbProductInfo.TreeTitle` сохранить для совместимости; фактически значение совпадёт с `MainTitle`.
2. В `src/HB.Client.Tree/HB.Client.Tree.csproj` заменить `AssemblyTitle` на `Домашняя бухгалтерия HB` (без «— дерево»).
3. Обновить проверки:
   - `Program.cs:459-460` — ожидать `"Домашняя бухгалтерия HB " + HbProductInfo.VersionShort` и `"HomeBuh " + HbProductInfo.VersionShort`;
   - `LocalizationResourcesTests.cs:108` — `"HomeBuh 3.0"`;
   - `LocalizationTests.cs:423` — `"HomeBuh 3.0"`.
4. Дополнительно проверить актуальные ожидания заголовка в остальных тестах/документации (grep по `— tree`, `TreeTitle`). Исторические ADR/планы не переписывать.

### Проверка

- RU: заголовок окна — `Домашняя бухгалтерия HB 3.0`; EN: `HomeBuh 3.0`.
- `--selftest` (ru/en) и локализационные тесты проходят.

---

## Замечание 2. Форма поиска: «Фильтр» read-only, фокус в «Наименование»

### Текущее состояние

`src/HB.Client.Tree/Dialogs.cs:54-160` (`HbExpenseFindDialog`):

- `_filter` — редактируемый `TextBox`, в него вводится поисковая подстрока; `_filter.TextChanged += ApplyFilter` (`Dialogs.cs:122`).
- `_type` — read-only `TextBox`, показывает группу выбранной статьи.
- `_article` — `ComboBoxStyle.DropDownList` со списком `Entry` (отображение `"Name — Group"`), выбор обязателен для активации «ОК».
- Явного выбора активного контрола нет: фокус по умолчанию получает первый в `Controls` элемент — `_filter`.
- По ADR-0020 поиск должен оставаться «живым» фильтром по подстроке по всем видам.

### Принятая трактовка

«Фильтр» становится read-only **индикатором** текущего поискового значения, а ввод поисковой подстроки переносится в поле «Наименование», которое становится редактируемым комбобоксом с живой фильтрацией списка. Это сохраняет функциональность сквозного поиска (ADR-0020) и выполняет оба требования замечания.

### Изменения (`Dialogs.cs`, класс `HbExpenseFindDialog`)

1. **Поле «Фильтр»**:
   - `_filter.ReadOnly = true;` и `_filter.TabStop = false;` (не получает фокус по Tab и не редактируется мышью/клавиатурой);
   - убрать подписку `_filter.TextChanged += ApplyFilter`; вместо этого `_filter` — только отображение текущей поисковой подстроки/значения поля «Наименование»;
   - задать `AccessibleName` для полей («Фильтр», «Вид расхода», «Наименование») — для тестируемости и доступности.
2. **Поле «Наименование»**:
   - перевести `_article` в `ComboBoxStyle.DropDown` (редактируемый ввод с выпадающим списком), сохранить `DisplayMember = nameof(Entry.Display)`;
   - обрабатывать `_article.TextChanged`: при вводе пользователем фильтровать `_entries` по подстроке (по `Entry.Display`, без учёта регистра), заполнять `_article.Items` найденными элементами, **не подменять введённый текст** первым совпадением; сохранять текст и позицию каретки (флаг подавления событий + `BeginUpdate/EndUpdate`);
   - при изменении текста сбрасывать `SelectedIndex = -1` и `_ok.Enabled = false`, чтобы «ОК» активировался только после явного выбора статьи из списка (как сейчас); список раскрывать при вводе;
   - `_article.SelectedIndexChanged` по-прежнему обновляет `_type.Text` (группа выбранной статьи) и `_ok.Enabled`;
   - `_filter.Text` обновлять из текущего текста `_article` (read-only зеркало), не позволяя вводить в него напрямую.
3. **Фокус по умолчанию**:
   - выставить порядок обхода так, чтобы первым был `_article` (либо полагаться на `TabStop = false` у `_filter` и управляемый `TabIndex`);
   - в `OnShown`/обработчике `Shown` явно вызывать `_article.Focus()`/`Select()` (после создания handle), чтобы курсор сразу стоял в «Наименование» и можно было печатать.
4. Сохранить поведение `AcceptButton = _ok`, `CancelButton = cancel`, `SelectedArticle`, `Close`/`Esc`.

### Тесты

Добавить STA-тесты (новый `tests/HB.Client.Tree.Tests/ExpenseFindDialogTests.cs` или дополнение `LocalizationTests`):

- `_filter` — `ReadOnly == true` и `TabStop == false`;
- после `Show()` + `Application.DoEvents()` `ActiveControl` — комбобокс «Наименование»;
- ввод подстроки в «Наименование» (например, `"Bre"`) фильтрует `Items` до подходящих статей, не затирает введённый текст; выбор элемента заполняет «Вид расхода» и включает «ОК»; `SelectedArticle` корректен;
- пустой список статей не ломает диалог (используется в `ThemeSmokeTests`);
- существующие проверки локализации и `Forms_LayoutFitsInEnglish` продолжают проходить.

---

## Замечание 3. Математические выражения в поле «Затраты»

### Текущее состояние

- Форма: `src/HB.Client.Tree/AddExpenseForm.cs`.
  - `_amount` — `TextBox` для поля «Затраты» (`AddExpenseForm.cs:31,167-170`).
  - `Amount => HbNumber.ParseAmountOrZero(_amount.Text)` (`:93`).
  - `UpdateButtons()` проверяет `HbNumber.TryParseAmount(_amount.Text, out _)` (`:430-438`) — из-за этого при выражении кнопки «Сохранить»/«Еще» неактивны.
  - `TrySave`/`OnOk`/`OnMore` используют `Draft` → `Amount`; отдельной валидации суммы при сохранении нет.
- `src/HB.Client.Tree/HbNumber.cs`: `TryParseAmount` принимает только одно число (до 4 знаков после запятой, `> 0`, `< 100_000_000_000_000`), `ParseAmountOrZero`, `FormatAmount`.
- Это же поле используется в режиме редактирования расхода (та же форма `AddExpenseForm`).

### Границы изменения

Поддержку выражений добавить **только** в поле «Затраты» формы расхода (`AddExpenseForm`). `HbNumber.TryParseAmount` и формы доходов/валюты/депозитов/обязательств не менять, чтобы не менять их поведение.

### Синтаксис и правила вычисления

- Числа: целые и дробные, десятичный разделитель `.` или `,` (как в текущем `HbNumber.TryParseAmount`: сначала текущая культура, затем `InvariantCulture` с заменой `,` на `.`).
- Операторы: `+`, `-`, `*`, `/`; скобки `(` `)`; унарные `+`/`-`; пробелы игнорируются.
- Приоритет: `*` и `/` выше `+` и `-`; вычисление слева направо внутри одного приоритета; поддержка вложенных скобок.
- Примеры: `123*2` → `246`; `12+56-5` → `63`; `(10+5)*2` → `30`; `100/4` → `25`; `10/3` → `3.3333`.
- Результат приводится к денежной точности: округление до 4 знаков (`MidpointRounding.AwayFromZero` или согласованное с `HbNumber`), затем та же валидация, что и для суммы: `> 0`, `< MaxAmount`.
- Ошибки (некорректный синтаксис, деление на ноль, переполнение, отрицательный/нулевой итог, превышение лимита, слишком длинное/глубоко вложенное выражение) → выражение невалидно, «Сохранить»/«Еще» неактивны; исключения наружу не выходят.
- Защита от злоупотреблений: только арифметика (без функций/степеней/Eval/DataTable), ограничение длины строки (например, 256 символов) и глубины рекурсии (например, 32).

### Реализация

1. Новый внутренний тип (например, `src/HB.Client.Tree/HbAmountExpression.cs`) или методы в `HbNumber`:
   - рекурсивный спуск: `expression → term (('+'|'-') term)*`, `term → factor (('*'|'/') factor)*`, `factor → ('+'|'-') factor | number | '(' expression ')'`;
   - разбор литералов тем же способом, что и `HbNumber.TryParseAmount` (с учётом культуры);
   - арифметика в `decimal` с перехватом `OverflowException`/`DivideByZeroException`;
   - итоговая проверка суммы (позитивность, лимит, округление до 4 знаков).
2. В `HbNumber` добавить `TryEvaluateAmount(string? text, out decimal amount)`:
   - пустая строка/невалидный ввод → `false`;
   - одиночное число обрабатывается с прежними правилами (без регрессии для существующих тестов);
   - выражение вычисляется парсером и проходит итоговую валидацию.
3. В `AddExpenseForm`:
   - `Amount` заменить на `HbNumber.TryEvaluateAmount(_amount.Text, out var amount) ? amount : 0m`;
   - `UpdateButtons()` проверять `HbNumber.TryEvaluateAmount(_amount.Text, out _)`;
   - при потере фокуса (`Leave`/`Validated`) для валидного выражения заменять текст в поле на отформатированный результат `HbNumber.FormatAmount(amount)` (чтобы пользователь видел итог до сохранения); при невалидном — оставлять текст как есть для исправления;
   - «Еще» по-прежнему сохраняет сумму и очищает поле; при сохранении сумма вычисляется из выражения/числа.
4. Опционально: подсказка (ToolTip) на поле «Затраты» с примерами выражений; при добавлении строк — новые ключи в обоих `.resx` (ru/en).
5. Документация: обновить описание поля «Затраты» в `docs/USER-GUIDE.md` и `docs/USER-GUIDE.en.md` (и при необходимости `docs/PROJECT-OVERVIEW.md:456`).

### Тесты

- Юнит-тесты вычислителя (новый `HbNumberTests.cs` или расширение существующих):
  - обычные числа (`12.5`, `12,5`, `0`, `-1`, `12.3456`, `12.34567`) — поведение как раньше;
  - выражения: `123*2`, `12+56-5`, `(10+5)*2`, `100/4`, `10/3`, пробелы, унарный минус;
  - ошибки: пусто, `1/0`, `1+`, `abc`, `12+`, `-5`, `0`, превышение лимита, переполнение, слишком длинное/глубокое выражение;
  - культуры `ru-RU`/`en-US` с `,` и `.`.
- STA-тесты формы расхода:
  - при вводе `123*2` и `12+56-5` кнопка «Сохранить» активна, `form.Amount` = `246` / `63`;
  - невалидное выражение (`1/0`, `1+`) — кнопка неактивна;
  - нажатие «Сохранить»/«Еще» передаёт в `ExpenseDraft` вычисленную сумму; «Еще» очищает поле.
- Существующие тесты `AmountFormatting_FollowsCurrentCultureNotUiLanguage`, локализация и layout-тесты остаются зелёными.

---

## Область изменений

| Файл | Изменение |
|---|---|
| `src/HB.Localization/Resources/Strings.resx`, `Strings.en.resx` | `Product.TreeTitle` → `"{0} {1}"` (ru/en) |
| `src/HB.Client.Tree/HB.Client.Tree.csproj` | `AssemblyTitle` без «— дерево» |
| `src/HB.Client.Tree/Program.cs` | ожидания заголовка в `--selftest` |
| `src/HB.Client.Tree/Dialogs.cs` | read-only «Фильтр», editable «Наименование» с живой фильтрацией, фокус по умолчанию, `AccessibleName` |
| `src/HB.Client.Tree/HbNumber.cs` (+ новый `HbAmountExpression.cs` при необходимости) | вычисление простых выражений, `TryEvaluateAmount` |
| `src/HB.Client.Tree/AddExpenseForm.cs` | использование `TryEvaluateAmount` в `Amount`/`UpdateButtons`, нормализация результата на `Leave` |
| `tests/HB.Localization.Tests/LocalizationResourcesTests.cs` | ожидаемый EN-заголовок |
| `tests/HB.Client.Tree.Tests/LocalizationTests.cs` | ожидаемый заголовок `TreeMainForm` |
| `tests/HB.Client.Tree.Tests/ExpenseFindDialogTests.cs` (новый) | read-only фильтр, фокус, фильтрация в «Наименование» |
| `tests/HB.Client.Tree.Tests/HbNumberTests.cs` / `AddExpenseFormTests.cs` (новые/расширение) | выражения и форма расхода |
| `docs/USER-GUIDE.md`, `docs/USER-GUIDE.en.md`, при необходимости `docs/PROJECT-OVERVIEW.md` | описание выражений в «Затратах» |

Слои Domain/Application/Data/HTTP/Web не затрагиваются.

---

## Проверка

1. Сборка: `dotnet build Saraff.HB.sln -c Release --no-restore` — 0 ошибок/предупреждений (при необходимости сначала `dotnet restore Saraff.HB.sln`).
2. Тесты: `dotnet test Saraff.HB.sln -c Release --no-build --filter "FullyQualifiedName!~IntegrationTests"`.
3. Headless: `dotnet run --project src\HB.Client.Tree -- --selftest` (и с `--lang en`) — без регрессий.
4. Ручная GUI-проверка:
   - заголовок главного окна без «— дерево»;
   - диалог «Поиск»: «Фильтр» не редактируется, курсор сразу в «Наименование», ввод фильтрует список, выбор заполняет «Вид расхода» и активирует «ОК»;
   - форма расхода: `123*2` → `246`, `12+56-5` → `63`, скобки/деление, невалидные выражения блокируют сохранение, «Еще» сохраняет вычисленную сумму и очищает поле.
