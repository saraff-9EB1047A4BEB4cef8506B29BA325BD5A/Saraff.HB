# План: математические выражения в суммах форм доходов, валютных операций, депозитов и обязательств (desktop + web)

## Цель

Повторить уже реализованную в настольной форме расходов возможность ввода простых арифметических выражений (`123*2`, `12+56-5`, `(10+5)*2` и т. п.) для полей суммы:

- desktop `HB.Client.Tree`: формы доходов (`AddProfitForm`), валютных операций (`CurrencyOperationForm`, оба поля сумм), операций по депозитам (`DepositOperationForm`), обязательств (`LiabilityOperationForm`);
- web `HB.Web`: модальные формы расходов (`ExpenseFormModal`), доходов (`ProfitFormModal`), валютных операций (`CurrencyOperationModal`), депозитов и обязательств (`GuidedOperationModal`).

В веб-клиенте поддержки выражений сейчас нет ни в одной форме (включая расходы), поэтому для паритета выражение добавляется и в веб-форму расходов. Общая форма проводок `TransactionsPage` в объём не входит.

Правила вычисления должны совпадать с desktop-реализацией `HbAmountExpression`/`HbNumber.TryEvaluateAmount`:

- числа: целые/дробные, разделитель `.` или `,`;
- операторы `+`, `-`, `*`, `/`, скобки, унарные `+`/`-`, пробелы игнорируются;
- приоритет `*`/`/` выше `+`/`-`, вычисление слева направо, вложенные скобки;
- результат выражения округляется до 4 знаков (`MidpointRounding.AwayFromZero`), должен быть `> 0` и `< 100 000 000 000 000`;
- обычное число без операции проверяется по прежним правилам (до 4 знаков после запятой);
- ограничения: длина строки до 256 символов, глубина рекурсии до 32; при ошибке (синтаксис, деление на ноль, переполнение, неположительный/слишком большой итог) поле невалидно, кнопки сохранения неактивны/сохранение блокируется; исключения наружу не выходят;
- без `eval`/`Function`/динамического кода — только рекурсивный спуск.

---

## Текущее состояние

### Desktop (`src/HB.Client.Tree`)

| Место | Факт |
|---|---|
| `HbAmountExpression.cs` | Готовый безопасный парсер выражений; возвращает значение и признак наличия операции. |
| `HbNumber.cs:9-64` | `TryParseAmount` (строгое число), `TryEvaluateAmount` (число или выражение + округление/проверки), `ParseAmountOrZero`, `FormatAmount`. |
| `AddExpenseForm.cs:94,432-456` | Образец интеграции: `Amount` через `TryEvaluateAmount`, `NormalizeAmount()` по `Leave` (валидное выражение заменяется отформатированным итогом, обычное число не трогается), `UpdateButtons()` через `TryEvaluateAmount`. |
| `AddProfitForm.cs:19,51,90,160-167` | `TryAmount` использует `TryParseAmount`; нормализации по `Leave` нет; в `AddRow` не задаётся `AccessibleName` поля. |
| `DepositOperationForm.cs:56,90,103-141,211` | Одно поле суммы; `TryAmount` → `TryParseAmount`; `UpdateSave`/`Save` используют `TryAmount`; `Leave` не обрабатывается. |
| `LiabilityOperationForm.cs:68,162,182-226,255` | Одно поле суммы; `TryAmount` → `TryParseAmount`; `UpdateSave`/`Save` используют `TryAmount`; `Leave` не обрабатывается. |
| `CurrencyOperationForm.cs:22-23,70-71,122-123,296-310` | Два поля сумм (`_sourceAmount`, `_destinationAmount`); `ValidateInput` проверяет оба через `TryAmount` → `TryParseAmount`; `Leave` не обрабатывается. |

`HbNumber.TryEvaluateAmount` и `HbAmountExpression` уже покрыты тестами `tests/HB.Client.Tree.Tests/AmountExpressionTests.cs`; сам вычислитель менять не требуется.

### Web (`src/HB.Web`)

| Место | Факт |
|---|---|
| `src/components/ExpenseFormModal.tsx:235-244` | Поле `amount` — AntD `InputNumber` (`min=0`, `precision=4`), правило `type: 'number'`; выражения ввести нельзя. |
| `src/components/ProfitFormModal.tsx:170-179` | То же для доходов. |
| `src/components/GuidedOperationModal.tsx:157-162` | То же для депозитов и обязательств; `submit` проверяет `!values.amount`. |
| `src/components/CurrencyOperationModal.tsx:54-55,109-128,170-190` | Два поля сумм на `InputNumber`, состояние `give`/`receive` — `number | null`; `validAmount` проверяет число. |
| `src/utils/format.ts` | Форматирование сумм для отображения (`formatAmount` с группировкой), хелпера для значения в поле ввода нет. |
| `src/i18n/locales/ru.json`, `en.json` | Есть `transactions.amountRequired`/`amountPositive` и `currency.amountRequired`/`amountPositive`; сообщения о некорректном выражении нет. |
| `src/i18n/i18n.test.ts` | Проверяет совпадение наборов ключей ru/en. |
| Тесты модалок | `LedgerFormModals.test.tsx`, `GuidedOperationModal.test.tsx`, `CurrencyOperationModal.test.tsx` ищут поля как `spinbutton` и проверяют отображение `'30.0000'` и т. п. |

---

## Изменения: desktop

### 1. Общий хелпер нормализации (убрать дублирование)

Добавить `src/HB.Client.Tree/HbAmountInput.cs` (internal static) рядом с `HbNumber`:

- `bool TryNormalize(string? text, out string formatted)` — если `HbNumber.TryParseAmount(text, out _)` истинно, возвращает `false` (обычное число не трогаем); иначе при `HbNumber.TryEvaluateAmount(text, out var amount)` возвращает `true` и `formatted = HbNumber.FormatAmount(amount)`.
- `void Attach(TextBox box)` — подписывает `box.Leave += (_, _) => Normalize(box)` и `Normalize(TextBox)` заменяет текст только для валидного выражения, ставит курсор в конец; для невалидного оставляет текст как есть.
- `AddExpenseForm.NormalizeAmount()` перевести на общий хелпер (поведение сохраняется), либо оставить как есть — важна единая логика; предпочтительно переиспользовать helper в `AddExpenseForm`.

### 2. `AddProfitForm`

- `TryAmount` заменить на `HbNumber.TryEvaluateAmount(_amount.Text, out amount)` (`TryAmount` используется в `Save` и `UpdateSave`, отдельной правки логики не требуется).
- В конструкторе подключить `HbAmountInput.Attach(_amount)` (нормализация по `Leave`).
- В `AddRow` задать `field.AccessibleName = label` для поля суммы (и остальных полей — как в других формах), чтобы STA-тесты и доступность работали предсказуемо; вёрстку/размеры не менять.
- «Еще» по-прежнему сохраняет вычисленную сумму и очищает поле.

### 3. `DepositOperationForm`

- `TryAmount` (строка 211) заменить на `HbNumber.TryEvaluateAmount`.
- Подключить `HbAmountInput.Attach(_amount)`.
- `UpdateSave`/`Save` уже используют `TryAmount`, поэтому кнопки и сохранение автоматически учитывают выражения; при невалидном выражении кнопки неактивны.
- При редактировании исходное число форматируется `FormatAmount` — обычное число валидно без изменений.

### 4. `LiabilityOperationForm`

- `TryAmount` (строка 255) заменить на `HbNumber.TryEvaluateAmount`.
- Подключить `HbAmountInput.Attach(_amount)`.
- `UpdateSave`/`Save` уже используют `TryAmount`; логика кнопок/«Еще» сохраняется.

### 5. `CurrencyOperationForm`

- `TryAmount` (строка 310) заменить на `HbNumber.TryEvaluateAmount`.
- Подключить нормализацию по `Leave` для обоих полей: `HbAmountInput.Attach(_sourceAmount)` и `HbAmountInput.Attach(_destinationAmount)`.
- `ValidateInput` уже проверяет обе суммы через `TryAmount`; при невалидном выражении `Draft == null`, кнопки сохранения неактивны, подсказка остаётся текущей (`CurrencyHintTwoPositiveAmounts`).
- Сохранение/«Еще»/редактирование/маппинг `SourceAmount`/`DestinationAmount` не меняются — значения уже берутся из `TryAmount`.

### 6. Документация desktop

- `docs/USER-GUIDE.md`, `docs/USER-GUIDE.en.md`: добавить описание выражений для полей сумм в разделах доходов, валютных операций, депозитов, обязательств (по аналогии со строкой «Затраты»).
- `docs/PROJECT-OVERVIEW.md`: обновить разделы форм доходов/валюты/депозитов/обязательств (если там перечислены правила ввода суммы).

---

## Изменения: web UI

### 1. Вычислитель выражений `src/HB.Web/src/utils/amountExpression.ts`

Новый модуль по образцу `HbAmountExpression`/`HbNumber`:

- `parseAmountExpression(text: string | null | undefined): { value: number; hasOperation: boolean } | null` (или `evaluateAmountExpression` с кодом ошибки — см. ниже).
- `trim`, проверка пустоты и длины (`<= 256`); рекурсивный спуск `expression → term (('+'|'-') term)*`, `term → factor (('*'|'/') factor)*`, `factor → ('+'|'-') factor | number | '(' expression ')'`, лимит глубины `32`.
- Числовой токен: цифры и необязательная дробная часть с `.` или `,`, за которой следует цифра (как в desktop; thousands-разделители не поддерживаются). Для обычного числа без операции (`!hasOperation`) требовать не более 4 знаков после запятой (как `TryParseAmount`).
- Арифметика в `number` с проверками: деление на ноль, `Number.isFinite`, отсутствие переполнения; итог выражения округляется до 4 знаков (`Math.round((value + Number.EPSILON) * 10000) / 10000` либо эквивалент, дающий `10/3 → 3.3333`); итог должен быть `> 0` и `< 100000000000000`.
- Возвращать причину ошибки для UI: `'empty' | 'invalid' | 'positive'` либо `null`; синтаксические ошибки/деление на ноль/переполнение/превышение лимита — `invalid`, `<= 0` — `positive` (число `0` и отрицательный результат), пусто — `empty`. Ошибки не бросать.
- Хелпер `formatAmountInput(value: number, locale?)` (в `format.ts` или рядом): число без группировки разделителей, до 4 знаков после запятой (например, `12.5`, `10`), с десятичным разделителем по локали браузера; парсер принимает оба разделителя.
- Никаких `eval`, `Function`, `new Function` или сторонних вычислителей выражений.

### 2. Общий компонент поля суммы `src/HB.Web/src/components/AmountExpressionInput.tsx`

- Обёртка над AntD `Input` (не `InputNumber`): `inputMode="decimal"`, `autoComplete="off"`, выравнивание по правому краю (класс `hb-amount-input` + стиль в существующих CSS или inline `style={{ textAlign: 'right' }}`), проброс `id`, `ref`, `placeholder`, `onBlur`, `aria-*`; принимает/отдаёт строку (`value?: string | null`, `onChange?: (value: string) => void`).
- По `blur`: если `parseAmountExpression(text)` вернул `{ hasOperation: true }`, заменять текст на `formatAmountInput(value)` (пользователь видит итог до сохранения); обычное число и невалидное выражение не менять, чтобы можно было исправить.
- Компонент используется во всех пяти формах; значения формы/локального состояния — строки, преобразование в число выполняется при валидации/отправке.

### 3. Валидация и отправка в формах

Общий подход для `ExpenseFormModal`, `ProfitFormModal`, `GuidedOperationModal`:

- Тип поля `amount` в значениях формы — `string | null` (или `string`); при редактировании подставлять `formatAmountInput(editing.amount)`.
- `Form.Item` для `amount`: `rules`:
  1. `required` с `message: t('transactions.amountRequired')` (пустое значение);
  2. кастомный валидатор: `parseAmountExpression(value)`:
     - ошибка `empty` → `transactions.amountRequired`;
     - ошибка `positive` → `transactions.amountPositive`;
     - ошибка `invalid` → новый ключ `transactions.amountInvalid`.
- Контрол — `<AmountExpressionInput />`; `Form.Item` сам передаёт `id`, поэтому связь label/поле и доступность сохраняются.
- В `submit`: после `validateFields` брать `const parsed = parseAmountExpression(values.amount);` и передавать `parsed.value` в `api.createTransaction`/`api.updateTransaction`/`toGuidedTransaction`; при отсутствии значения (защита) выходить. Не отправлять строку выражения в API.
- «Сохранить и ещё»: очищать поле установкой `null`/`''` и сохранять прежний фокус (`focusField('amount')` / `focusNext`).
- `GuidedOperationModal`: убрать проверку `!values.amount` (строка `'0'`/выражение не должны отсекаться до парсинга), заменить на парсинг/валидацию; `initialValues.amount` для редактирования — строка.

`CurrencyOperationModal` (локальное состояние):

- `give`/`receive` перевести с `number | null` на `string` (или `string | null`), инициализировать при редактировании через `formatAmountInput(...)` с сохранением текущего маппинга `amount`/`quantity` для Sale.
- Валидность поля: `const parsed = parseAmountExpression(text)`; ошибки:
  - пусто → `currency.amountRequired`;
  - `invalid` (не число/невалидное выражение) → новый ключ `currency.amountInvalid`;
  - `positive` (`<= 0`) → `currency.amountPositive` (существующий тест на `'0'` продолжает ожидать `amountPositive`).
- В `submit`: проверять оба `parsed`, передавать в транзакцию `parsed.value`; при `keepOpen` очищать обе строки и возвращать фокус в поле «Отдаю».
- Заменить `InputNumber` на `AmountExpressionInput` в `amountControl`, сохранить `id="currency-give-amount"`/`id="currency-receive-amount"`, `suffix` с кодом валюты (обёртка `Input` с `suffix`/`addonAfter` или внешний layout — визуально сохранить код валюты), `ref` для фокуса.

### 4. Локализация web

Добавить в оба файла `src/HB.Web/src/i18n/locales/ru.json` и `en.json` (одинаковый набор ключей, без пустых значений):

- `transactions.amountInvalid`: «Введите число или корректное выражение» / “Enter a number or a valid expression”;
- `currency.amountInvalid`: то же (по аналогии с дублированием `amountRequired`/`amountPositive` в секциях `transactions` и `currency`).

Проверить `src/i18n/i18n.test.ts` (паритет ключей и плейсхолдеров). При желании добавить подсказку с примерами выражений (`extra`/`placeholder`), но это не обязательно для функциональности.

### 5. Вне объёма web

- `TransactionsPage.tsx` (общая форма проводок, поля `amount`/`quantity`): не относится к перечисленным формам; при необходимости подключается позже тем же компонентом/парсером.

---

## Тесты

### Desktop (`tests/HB.Client.Tree.Tests`)

- `AmountExpressionTests.cs` — существующие тесты вычислителя остаются; при появлении `HbAmountInput` добавить юнит-тесты нормализации: обычное число не меняется, `123*2` → `246` (по `ru-RU` формат `246`), невалидное выражение не меняется.
- Новый `AddProfitFormTests.cs` (STA, по образцу `AddExpenseFormTests`):
  - `123*2`/`12+56-5` включают «Сохранить»/«Еще», форма сохраняет `ProfitDraft.Amount` = `246`/`63`;
  - `1/0`/`1+` — кнопки неактивны, сохранение не происходит;
  - «Еще» сохраняет вычисленную сумму и очищает поле;
  - нормализация по `Leave` для выражения (если проверяется через `Focus`/`DoEvents`).
- Новый `DepositOperationFormTests.cs` (STA): аналогично для одного поля суммы, проверка `DepositDraft.Amount`, блокировка при невалидном выражении, «Еще».
- Новый `LiabilityOperationFormTests.cs` (STA): аналогично для `LiabilityDraft.Amount`.
- Расширить `CurrencyOperationFormTests.cs` (STA):
  - для деноминации/покупки/конверсии ввести выражения в оба поля (например, `100*2` и `1`), проверить `Draft.SourceAmount`/`Draft.DestinationAmount` и сохранение в `CurrencyDraft`;
  - невалидное выражение хотя бы в одном поле → `Draft == null`, кнопка «Сохранить» неактивна, подсказка не пустая;
  - нормализация expression-поля по `Leave` (для обоих полей).
- Существующие `AddExpenseFormTests`, `AmountExpressionTests`, layout/локализационные тесты должны остаться зелёными.

### Web (`src/HB.Web`)

- Новый `src/utils/amountExpression.test.ts`:
  - валидные выражения: `123*2` → 246, `12+56-5` → 63, `(10+5)*2` → 30, `100/4` → 25, `10/3` → 3.3333, пробелы, унарный `+`/`-`, `1,5*2`, `1.5*2`;
  - обычные числа: `12`, `12.5`, `12,5` валидны (`hasOperation: false`), `12.34567` невалидно без операции, `12.34567*1` округляется до `12.3457`;
  - ошибки: пусто, `abc`, `1/0`, `1/(2-2)`, `1+`, `(1+2`, `-5`, `0`, `5-5`, превышение лимита, слишком длинная строка (257), глубокая вложенность (40 скобок);
  - `formatAmountInput` (если вынесен) — округление/локализация.
- Обновить существующие тесты модалок под текстовый ввод (вместо `spinbutton` использовать `getByRole('textbox', { name })` или `getByLabelText`) и новые значения отображения:
  - `LedgerFormModals.test.tsx`: существующие сценарии сохранения/повторов/ошибок; добавить проверки выражений для Expense и Profit (`123*2` → в API `amount: 246`; невалидное выражение не отправляет запрос, показывает ошибку);
  - `GuidedOperationModal.test.tsx`: сценарий депозита/обязательства с выражением (`12+56-5` → `63`), невалидное выражение блокирует сохранение, «Еще» очищает поле; существующие проверки retain/error/refocus адаптировать;
  - `CurrencyOperationModal.test.tsx`: оба поля принимают выражения (`100/4`, `1` → `amount`/`quantity` 25/1), невалидное выражение показывает `currency.amountInvalid` и не вызывает API, `'0'` по-прежнему даёт `currency.amountPositive`, «Сохранить и ещё» очищает оба поля и возвращает фокус; обновить проверки `toHaveDisplayValue` для редактирования.
- `i18n.test.ts` пройдёт после синхронного добавления ключей в ru/en.

---

## Область изменений

| Файл | Изменение |
|---|---|
| `src/HB.Client.Tree/HbAmountInput.cs` (новый) | Общая нормализация expression-поля по `Leave` (переиспользуется формами). |
| `src/HB.Client.Tree/AddExpenseForm.cs` | Опционально перевести `NormalizeAmount` на общий helper; поведение сохранить. |
| `src/HB.Client.Tree/AddProfitForm.cs` | `TryEvaluateAmount`, `Leave`-нормализация, `AccessibleName` в `AddRow`. |
| `src/HB.Client.Tree/DepositOperationForm.cs` | `TryEvaluateAmount`, `Leave`-нормализация. |
| `src/HB.Client.Tree/LiabilityOperationForm.cs` | `TryEvaluateAmount`, `Leave`-нормализация. |
| `src/HB.Client.Tree/CurrencyOperationForm.cs` | `TryEvaluateAmount`, `Leave`-нормализация обоих полей. |
| `tests/HB.Client.Tree.Tests/*` | Новые/расширенные STA-тесты форм и helper. |
| `src/HB.Web/src/utils/amountExpression.ts` (новый) | Безопасный вычислитель выражений + форматирование значения для поля. |
| `src/HB.Web/src/utils/format.ts` | `formatAmountInput` (если не размещён в `amountExpression.ts`). |
| `src/HB.Web/src/components/AmountExpressionInput.tsx` (новый) | Общий текстовый контрол суммы с нормализацией на blur. |
| `src/HB.Web/src/components/ExpenseFormModal.tsx` | Строковое поле суммы, валидатор выражений, парсинг при сохранении. |
| `src/HB.Web/src/components/ProfitFormModal.tsx` | То же. |
| `src/HB.Web/src/components/GuidedOperationModal.tsx` | То же для депозитов/обязательств. |
| `src/HB.Web/src/components/CurrencyOperationModal.tsx` | Оба поля на `AmountExpressionInput`, строковое состояние, парсинг при сохранении. |
| `src/HB.Web/src/i18n/locales/ru.json`, `en.json` | Ключи `transactions.amountInvalid`, `currency.amountInvalid`. |
| `src/HB.Web/src/utils/amountExpression.test.ts` (новый) + тесты модалок | Покрытие вычислителя и форм. |
| `docs/USER-GUIDE.md`, `docs/USER-GUIDE.en.md`, `docs/PROJECT-OVERVIEW.md` | Описание выражений для новых форм. |

Слои Domain/Application/Data/Contracts/Server не затрагиваются; API и DTO не меняются (всегда передаётся вычисленное `number`/`decimal`).

---

## Проверка

1. Desktop сборка и тесты:
   - `dotnet build Saraff.HB.sln -c Release --no-restore`
   - `dotnet test Saraff.HB.sln -c Release --no-build --filter "FullyQualifiedName!~IntegrationTests"`
   - при необходимости `dotnet run --project src\HB.Client.Tree -- --selftest` и с `--lang en`.
2. Web:
   - `npm test` (в `src/HB.Web`)
   - `npm run lint`
   - `npm run typecheck`
   - `npm run build`
3. Ручная проверка desktop:
   - доход: `123*2` → сохраняется 246, `12+56-5` → 63, `1/0`/`1+` блокируют кнопки, после ухода из поля выражение заменяется итогом;
   - валюта: выражения в обоих полях (покупка/продажа/конвертация/деноминация), невалидное выражение блокирует сохранение;
   - депозит/обязательство: выражение сохраняется как сумма, «Еще» очищает поле.
4. Ручная проверка web:
   - все пять форм принимают выражения в суммах, при уходе из поля валидное выражение показывается вычисленным значением;
   - невалидные выражения показывают локализованную ошибку и не отправляют запрос;
   - «Сохранить и ещё» очищает сумму, фокус возвращается в поле суммы;
   - переключение ru/en показывает корректные сообщения.
