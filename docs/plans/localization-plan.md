# План: поддержка нескольких языков (русский и английский)

## Цель

Добавить в новый стек HomeBuh полноценную поддержку двух языков интерфейса — **русского и английского**:

- пользователь выбирает язык в клиенте (`HB.Client.Tree` и новый `HB.Client`: «Вид → Язык», как «Вид → Тема»), выбор сохраняется между запусками и **применяется после перезапуска**; по умолчанию — язык системы с откатом на русский;
- все пользовательские строки `HB.Client.Tree`, `HB.Client`, а также сообщения об ошибках/валидации Application/Bootstrap/Server/Remote и встроенные подписи отчётов и OLAP переводятся по ресурсам;
- сервер (`HB.Server`) локализует ответы по `Accept-Language`; в in-proc режиме используется язык интерфейса клиента; remote-клиент автоматически передаёт язык во всех запросах;
- данные пользователя (названия счетов, статей, контрагентов, комментарии) не переводятся; стабильные ключи путей отчётов и идентификаторы не меняются;
- решение покрывается тестами, `--selftest`, ADR и обновлением `PROJECT-OVERVIEW`.

Legacy-решение (`HB.Client` в корне, `HB.ServerSideComponents`, MMC и т. д.) не изменяется (greenfield-strangler, ADR-0003).

## Текущее состояние (диагностика)

| Место | Факт |
|---|---|
| Ресурсы | В решении нет ни одного `.resx`/файла локализации; вся локализация отсутствует. |
| `HB.Client.Tree` | Около 490 строковых литералов с русским текстом в 30 файлах: узлы дерева (`Nodes/Nodes.cs` — 48, `Nodes/AccountPropertiesNodes.cs` — 4), команды (`Commands/AdminCommands.cs` — 56, `AccountPropertiesCommands.cs` — 43, `Commands.cs` — 24 и др.), формы/диалоги (`CurrencyOperationForm.cs` — 35, `AddExpenseForm.cs` — 33, `LiabilityOperationForm.cs` — 24, `DepositOperationForm.cs` — 22, `ExpensePropertyDialogs.cs` — 19, `AddProfitForm.cs` — 17, `ChangePasswordDialog.cs` — 13, `Dialogs.cs`, `AclGrantDialog.cs`, `MembershipDialog.cs`, `CurrencyPropertyDialog.cs`, `HbPeriodDialog.cs`, `HbPeriod.cs`), `TreeMainForm.cs`/`TreeLoginForm.cs`/`Program.cs` (заголовки, сообщения), `OlapReportView.cs`/`OlapExcel.cs`, колонки и контекстное меню `HbTreeControl.cs:674-676,914-918`. |
| `HB.Client.Tree` | Имена узлов и команд вычисляются в свойствах (`Name => "..."`) при обращении; язык применяется при старте процесса — перерисовка открытого дерева на лету не требуется. |
| Настройки | `UiSettings` (`Theming/UiSettings.cs:3-6`) хранит только `Theme`; `UiSettingsService` (`Theming/UiSettingsService.cs:29-73`) читает/пишет только тему в `%APPDATA%\SARAFF\HB 3.0\ui-settings.json`. `Program.cs:33,82-87` поддерживает только `--theme`. |
| Меню | `TreeMainForm` строит меню в конструкторе (`TreeMainForm.cs:33-59`): «Файл → Изменить пароль…», «Вид → Тема»; `SelectTheme` сохраняет `new UiSettings { Theme = preference }` (`:95-110`). |
| `HB.Client` | Простой срез (`LoginForm`, `MainForm`), ~18 русских строк, меню языка и настроек нет; `HB.Client.csproj` связывает файлы `HbPeriod.cs`/`HbPeriodDialog.cs` из `HB.Client.Tree` (паттерн linked compile). |
| Заголовки | `HbProductInfo.Name/LoginTitle/TreeTitle` — русские константы/свойства (`HB.Bootstrap/HbProductInfo.cs:7,38-42`). |
| Бэкенд | Русские сообщения в `HB.Application` (`AccountsService.cs:45-218`, `AuthenticationService.cs:29-63`), `HB.Bootstrap` (`HbAdminService.cs:74-250`, `HbListener.cs:30`, `HbSessionFactory.cs:60`), `HB.Infrastructure.Reports` (подписи дерева `TransactionsReporter.cs:77-98,116`, OLAP `TransactionsOlapReport.cs:9-38`, `OlapLedger.cs:31,39`, `TransactionsReportProvider.cs:28`), `HB.Server` (`Program.cs:387,399,417,435,582`), `HB.Infrastructure.Remote` (`HbRemoteSessionFactory.cs:109`, `RemoteAuthenticationService.cs:37,75`), `HB.Infrastructure.Currency` (названия провайдеров). |
| Отчёты | `TransactionsReporter` уже разделяет стабильный ключ и подпись: `root.Child("expenses", "Расходы")` (`TransactionsReporter.cs:77-98`), `Child("ungrouped", "Без группы", ...)` (`:116`) — ключи `path` ASCII и не зависят от языка. Имена узлов возвращаются сервером/провайдером в `ReportNodeDto.Name`. |
| OLAP | `IHbOlapReport.DimensionName`, `RowFields`, `ColumnFields`, `DataField` — русские строки (`TransactionsOlapReport.cs:9-38`), при этом `/api/olap?name=...` ищет отчёт сравнением с `DimensionName` (`HB.Server/Program.cs:327`), а `RemoteOlapReportProvider` отправляет `name=DimensionName` (`RemoteOlapReportProvider.cs:22-23`). Локализованное имя как идентификатор — хрупкое место. |
| HTTP | `HB.Server` не устанавливает культуру запроса; ошибки возвращаются как `{ error = ex.Message }`. `RemoteClientBase`/`HbTokenProvider.RemoteHttp` (`HbTokenProvider.cs:129-158`) и `HbRemoteSessionFactory.PostLogin` (`:104-120`) не передают `Accept-Language`. |
| Форматы | Смешаны `CurrentCulture` и `InvariantCulture`: `AddExpenseForm.cs:91,381,432` парсит/форматирует по текущей культуре ОС, `DepositOperationForm.cs:209-211` и `LiabilityOperationForm.cs:253-254` — через `Replace(',', '.')` и `InvariantCulture`; `N2`/`:d`/`CurrentCultureIgnoreCase` в дереве, отчётах, сортировках. |
| Тесты | Около 194 русских строковых литералов в `tests/HB.Client.Tree.Tests` (ожидания UI: `ThemeSmokeTests`, `ChangePasswordTests`, `AccountPropertiesNodeTests`, `CurrencyOperationFormTests`, `ContextMenuTests` и др.) и ~40 в `HB.Server.Tests`/`HB.Bootstrap.Tests`/`tests/Shared/OlapRegression.cs`; культура в тестах не фиксируется. |
| Планы | `docs/plans/web-ui-plan.md` не изменяется до реализации `HB.Web`; серверный контракт (`Accept-Language`, стабильный OLAP `Code`) проектируется так, чтобы веб-клиент мог им воспользоваться позже. |

## Область изменений (scope)

**Входит:**

- новый общий проект локализации `src/HB.Localization` (ресурсы ru/en, API выбора языка, ключи, форматирование) и тесты к нему;
- локализация пользовательских сообщений и подписей в `HB.Application`, `HB.Bootstrap`, `HB.Infrastructure.Reports`, `HB.Infrastructure.Currency`, `HB.Infrastructure.Remote`, `HB.Server`;
- middleware выбора языка в `HB.Server` по `Accept-Language` и передача `Accept-Language` во всех HTTP-запросах remote-клиента (login, refresh, данные, админка, смена пароля);
- стабильный код отчёта OLAP (`Code` в `IHbOlapReport`/`OlapResultDto`, параметр `code` в `/api/olap` при сохранении `name` для совместимости);
- `HB.Client.Tree`: выбор языка в меню с сохранением в `ui-settings.json` и применением после перезапуска, `--lang`, локализация всех строк, заголовков, `AccessibleName`, подписей колонок/меню/диалогов/OLAP/Excel, единый разбор/форматирование сумм по региональным настройкам ОС, проверка вёрстки на английском;
- `HB.Client`: локализация строк, меню «Вид → Язык» с сохранением в общий `ui-settings.json` (тот же после-перезапускный механизм), `--lang`, применение языка при старте;
- тесты (`HB.Localization.Tests`, `HB.Client.Tree.Tests`, `HB.Bootstrap.Tests`, `HB.Server.Tests`), расширение `--selftest`, ADR, `PROJECT-OVERVIEW`.

**Не входит:**

- legacy-решение (`HomeBuh_2.0.sln`: `HB.Client` в корне, `HB.ServerSideComponents`, `HB.Management`, `HB.CurrencyRatesProvider` и др.);
- `HB.Import` (консольный ETL; служебные сообщения и эвристики по русским названиям валют не трогаем);
- перевод пользовательских данных, демо-данных `DemoSeeder`, названий счетов/статей из импорта Access;
- языки, кроме `ru` и `en`; сложные правила плюрализации (см. «Ключевые решения»);
- применение языка без перезапуска приложения (в т. ч. пересборка открытого дерева/докинга при смене языка);
- переключатель языка на экране входа;
- локализация developer-сообщений старта сервера (`JwtOptions`), внутренних `NotSupportedException`/`ArgumentException`, логов и консольного вывода `--selftest`/`--currency`;
- реализация `HB.Web`, новые эндпоинты, изменение схемы БД, модели аутентификации и формата `path` отчётов; правка `docs/plans/web-ui-plan.md`.

## Ключевые решения

### 1. Общий проект `HB.Localization` и ресурсы `.resx`

- Новый проект `src/HB.Localization` (`netstandard2.0`, чтобы его могли использовать все слои, включая `HB.Client.Tree`/`HB.Server`).
- Ресурсы: `Resources/Strings.resx` — **нейтральный русский** (`<NeutralLanguage>ru</NeutralLanguage>`), `Resources/Strings.en.resx` — английский. Английские строки попадают в саттелитную сборку `en/HB.Localization.resources.dll`, которая автоматически копируется в output всех проектов-ссылок. Русский остаётся фолбэком.
- Публичный API:
  - `enum HbLanguage { System, Russian, English }`;
  - `HbLocalization`: `CultureFor(HbLanguage)` (культура для поиска ресурсов: `ru-RU`/`en-US`), `Apply(HbLanguage)` (для клиента — выставляет **только** `CultureInfo.DefaultThreadCurrentUICulture` и `CurrentUICulture`), `ResolveTag(string? acceptLanguage)` (разбор `Accept-Language` с q-весами → `"ru"`/`"en"`), `TagForCurrent()`, `TryParse(string?, out HbLanguage)` (для `--lang`);
  - `HbText.Get(string key)`, `HbText.Format(string key, params object?[] args)` — читают `ResourceManager` по `CultureInfo.CurrentUICulture` в момент вызова; подстановки форматируются по `CultureInfo.CurrentCulture`; при отсутствии ключа бросают исключение (не показывают ключ пользователю);
  - `HbKeys` — вложенные классы констант по областям (`Common`, `Product`, `Tree.*`, `Admin.*`, `Reports.*`, `Olap.*`, `Currency.*`, `Errors.*`).
- Почему не `.resx` в каждой сборке: общие строки (OK/Отмена, ошибки, заголовки) переиспользуются слоями, один тест паритета покрывает все ключи, одна точка настройки языка. Почему не словари в C#: стандартные `.resx`/`ResourceManager` дают привычный инструментарий переводчикам, фолбэк и саттелиты без самописного загрузчика.
- Ключи именуются `<Область>.<Раздел>.<Имя>`; подстановки — только нумерованные (`{0}`, `{1}`), их набор в ru/en обязан совпадать. Правила плюрализации не вводим: формулировки подбираются нейтральными («Строк: {0}» → «Rows: {0}»), где нужно — отдельные ключи.
- Ссылку на `HB.Localization` добавляют `HB.Application`, `HB.Bootstrap`, `HB.Infrastructure.Reports`, `HB.Infrastructure.Currency`, `HB.Infrastructure.Remote`, `HB.Server`, `HB.Client.Tree`, `HB.Client`; `HB.Domain`/`HB.Contracts`/`HB.Infrastructure.Data` остаются без пользовательских строк и ссылки не получают. Учесть, что `HB.Client.csproj` компилирует связанные файлы `HB.Client.Tree/HbPeriod.cs` и `HbPeriodDialog.cs` — после локализации они требуют ссылки на `HB.Localization` в `HB.Client`.

### 2. Язык интерфейса и региональные форматы разделены

- **Язык интерфейса** (выбор строк) — только `CultureInfo.CurrentUICulture`: `ru-RU` или `en-US`; его выставляют `HbLocalization.Apply` (клиент, при старте) и middleware сервера (на время запроса). `ResourceManager`/`HbText` читают ресурсы именно по `CurrentUICulture`.
- **Форматы чисел/дат** следуют **региональным настройкам ОС** (`CultureInfo.CurrentCulture`, который .NET инициализирует из ОС) и **не зависят от выбранного языка UI**: при русском UI на английской Windows числа/даты могут отображаться в английском формате, и наоборот. `HbLocalization.Apply` и серверный middleware **не изменяют** `CurrentCulture`; сортировки `CurrentCultureIgnoreCase`, `N2`, `DateTimePicker`/`:d`, `ToString("0.####")` продолжают использовать культуру ОС.
- `HbLanguage.System` → по языку интерфейса ОС (`CultureInfo.InstalledUICulture`): `ru*` → русский, `en*` → английский, всё остальное (de, fr, uk и т. д.) → русский (продукт по умолчанию). Явные `Russian`/`English` переопределяют язык строк; на форматы это не влияет.
- В сервере язык задаётся **только на время запроса** через async-local `CultureInfo.CurrentUICulture` (никаких статических полей языка), чтобы параллельные запросы на разных языках не влияли друг на друга; `CurrentCulture` сервера не трогается.
- `HbText` и все локализуемые компоненты читают `CurrentUICulture` в момент вызова; статические/lazy-кэши локализованных строк не создаются (проверить `TransactionsReporter` — его `Lazy<Node>` живёт в экземпляре на запрос; `HbProductInfo.Name` из `const` превращается в свойство).

### 3. Выбор языка в `HB.Client.Tree` (применяется после перезапуска)

- `UiSettings` дополняется `HbLanguage Language` (по умолчанию `System`); `UiSettingsService.Load` валидирует enum и старые файлы без поля читает как `System`; `Save` пишет **оба** поля (тема + язык), чтобы переключение одного не сбрасывало другое.
- Главное меню: `Вид → Язык` (после «Тема»), пункты «Как в системе» / «Русский» / «English» с галочкой, по аналогии с темой (`Checked`, обновление при `DropDownOpening`). Названия языков показываются в собственной записи; в английском UI: `View → Language → System / Русский / English`.
- Смена языка **не применяется на лету**: выбор только сохраняется в `ui-settings.json` и отмечается галочкой; текущий интерфейс, заголовок и открытые вкладки не меняются. После сохранения показывается информационное сообщение на текущем языке UI: «Язык интерфейса изменится после перезапуска приложения.» (в en — `The interface language will change after restarting the application.`). Повторный выбор уже отмеченного языка — без сообщения.
- При следующем запуске `Program.Main` загружает `ui-settings.json`, учитывает `--lang system|ru|en` (отладочный override, аналог `--theme`) и вызывает `HbLocalization.Apply` **до** создания `TreeLoginForm`; форма входа и главное окно сразу создаются на новом языке. `TreeMainForm` хранит текущее значение языка только для галочек и сохранения; `SelectTheme`/`SelectLanguage` сохраняют оба поля. При заданном `--theme`/`--lang` настройки не сохраняются (как сейчас для `--theme`).
- `TreeLoginForm`, диалоги и формы операций читают строки при создании; смена языка не требует пересборки докинга, достаточно перезапуска.

### 4. Язык на сервере и в HTTP-клиенте

- `HB.Server`: middleware выбора языка ставится **первым** (до обработчика ошибок, `UseAuthentication`/`UseAuthorization` и эндпоинтов), чтобы и `OnTokenValidated`, и `catch`-блоки, и эндпоинты работали с языком запроса:

  ```csharp
  app.Use(async (context, next) =>
  {
      var language = HbLocalization.ResolveTag(context.Request.Headers.AcceptLanguage.ToString());
      CultureInfo.CurrentUICulture = HbLocalization.CultureFor(HbLocalization.Parse(language));
      await next();
  });
  ```

  `CultureInfo.CurrentCulture` (форматы) не изменяется. Правила разбора общие с клиентом (`ResolveTag`): поддержка `ru`, `ru-RU`, `en`, `en-US`, `q`-весов; неподдерживаемые/пустые значения → русский (продукт по умолчанию), независимо от ОС сервера. `UseRequestLocalization` не используется, чтобы не зависеть от нюансов сопоставления родителей культур и иметь единые тестируемые правила.
- `HB.Infrastructure.Remote`: `RemoteHttp.SendAsync` добавляет `Accept-Language` (`ru`/`en` по `CultureInfo.CurrentUICulture`) в каждый создаваемый запрос (включая повтор после refresh); тот же заголовок добавляется в `HbRemoteSessionFactory.PostLogin` и в refresh-запрос `HbTokenProvider`. Иначе ошибки входа/обновления токена придут на языке сервера по умолчанию.
- В in-proc режиме remote-заголовки не участвуют: клиент выставил `CurrentUICulture`, и `HbText` в Application/Bootstrap/Reports сразу возвращает строки на языке клиента.
- Контракт: `ReportNodeDto.Path` уже стабилен; `Name` локализуется провайдером отчёта на языке запроса. Для OLAP вводится стабильный `Code` (например, `expenses`, `profits`, `ratio`, `cash-balance`, `deposits`, `deposit-movement`, `deposit-interest`) в `IHbOlapReport` и `OlapResultDto`; `/api/olap` принимает `code` (приоритетно) и по-прежнему `name` (совместимость); `RemoteOlapReportProvider` передаёт `code`, а `DimensionName` остаётся отображаемым названием.
- Встроенные подписи отчётов/OLAP (`Расходы`, `Без группы`, `Доходы`, `Затраты`, `Прибыль`, `Остаток`, `Итого`, поля `Год/Квартал/Месяц/День`, `Валюта`, `Вид расхода`, ...) переводятся в `HB.Infrastructure.Reports`; ключи `path` (`expenses`, `buy`, `denomination/out`, `ungrouped`, id счетов) и ISO-даты не трогаются. Названия провайдеров валют (`ЦБ РФ` → `Central Bank of Russia`, `НБ РБ` → `National Bank of the Republic of Belarus`) локализуются в `HB.Infrastructure.Currency`.

### 5. Форматы чисел, дат, Excel

- Форматирование и разбор сумм используют региональные настройки ОС (`CultureInfo.CurrentCulture`), не язык UI. В `HB.Client.Tree` вводится единый helper разбора/форматирования сумм (`TryParseAmount` — `NumberStyles`/`CurrentCulture`, с запасным разбором точки/запятой для совместимости ввода; `FormatAmount` — `0.####` по `CurrentCulture`), им заменяются разнородные `TryParse`/`Replace(',', '.')` в формах расхода/дохода/валюты/депозита/обязательств.
- Даты в ключах, путях отчётов, именах файлов и логах остаются ISO (`yyyy-MM-dd`); отображаемые даты/`DateTimePicker` (`:d`, `ToString("d")`) — по культуре ОС. `DataGridView`-формат `N2` в `OlapReportView` уже использует `CurrentCulture`.
- `OlapExcel`: имена листов `Данные`/`Сводная`, суффикс меры `(сводная)`, сообщения об ошибках переводятся по языку UI; ссылка `PivotCaches.Create` строится от того же локализованного имени листа. Служебное имя сводной таблицы `OlapReport` остаётся константой.
- Сортировки по отображаемым именам (`CurrentCultureIgnoreCase`) следуют региональным настройкам ОС; сортировка по ключам (ISO-даты, коды) от культуры не зависит.

### 6. Что не переводится

- Контент БД (названия счетов, статей, валют, депозитов, контрагентов, комментарии) и демо-данные `DemoSeeder`.
- Технические ошибки для разработчика (`JwtOptions` при старте, `NotSupportedException`, `NotImplementedException`, сообщения `HB.Import`, консоль `--selftest`/`--currency`, логи).
- Пользовательские исключения, которые могут попасть в `MessageBox` через общий `catch (Exception ex)`, обязаны быть локализованы через `HbText` (аудит всех `MessageBox.Show(ex.Message, ...)` и `HbException`).

### 7. `HB.Client` (простой срез)

- Строки `LoginForm`/`MainForm` переводятся минимально через `HbText`; `Program` применяет язык при старте так же, как `HB.Client.Tree` (настройки → `--lang` → `System`), до создания `LoginForm`.
- В `MainForm` добавляется минимальное меню `Вид → Язык` (System/Русский/English, галочки, сохранение и сообщение «после перезапуска») — тем же механизмом, что в `HB.Client.Tree`.
- Хранение настроек — общий `%APPDATA%\SARAFF\HB 3.0\ui-settings.json` без потери темы: в `HB.Client` подключаются связанные файлы `Theming/UiSettings.cs`, `Theming/UiSettingsService.cs`, `Theming/HbThemePreference.cs` из `HB.Client.Tree` (по образцу `HbPeriod.cs`), плюс `ProjectReference` на `HB.Localization`.

### 8. Вёрстка и документация

- Английские подписи отличаются по длине: кнопки и короткие подписи делаются `AutoSize` там, где это возможно; фиксированные `ClientSize`/ширины проверяются в обеих культурах (правило `client.tree-dialog-bottom-padding` сохраняется — размер по фактическим границам контента). Ширина колонок дерева при необходимости уточняется; длинные значения обрезаются с tooltip, как сейчас.
- ADR `docs/adr/0036-localization.md` (номер 0035 зарезервирован планом `web-ui-plan.md`): выбор `.resx` + `HB.Localization`, нейтральный русский, разделение языка UI (`CurrentUICulture`) и форматов ОС (`CurrentCulture`), серверная локализация по `Accept-Language`, стабильный OLAP `Code`, применение языка после перезапуска, бренд `HomeBuh`, ограничения.
- `docs/PROJECT-OVERVIEW.md`: проекты `HB.Localization`/тесты, раздел о локализации, команды проверки. `docs/plans/web-ui-plan.md` остаётся без изменений до реализации `HB.Web`.

## Глоссарий (единая терминология ru → en)

| Русский | English |
|---|---|
| Домашняя бухгалтерия HB | HomeBuh |
| Файл / Вид / Тема / Язык | File / View / Theme / Language |
| Как в системе / Светлая / Тёмная | System / Light / Dark |
| Дерево / Табличные пространства | Tree / Tablespaces |
| Расходы / Доходы / Валютные операции | Expenses / Income / Currency operations |
| Валюта / Депозиты / Обязательства | Currency / Deposits / Liabilities |
| Отчёты / OLAP Отчёты / Остатки / Валюты | Reports / OLAP Reports / Balances / Currencies |
| Администрирование / Пользователи / Группы | Administration / Users / Groups |
| Права доступа (ACL) / Провайдеры валют / Базовая валюта | Access rights (ACL) / Currency providers / Base currency |
| Покупка / Продажа / Конверсия / Деноминация | Purchase / Sale / Conversion / Denomination |
| Отдано / Получено (деноминация) | Given / Received |
| Перечислено на депозиты / Перечислено с депозитов | Transferred to deposits / Withdrawn from deposits |
| Сальдо по депозитам / Доходность депозитов / Остаток | Deposit balance / Deposit interest / Balance |
| Образование дебиторской задолженности / Возврат дебиторской задолженности | Receivable / Receivable repayment |
| Образование кредиторской задолженности / Возврат кредиторской задолженности | Payable / Payable repayment |
| Дебиторская / Кредиторская задолженность | Receivable / Payable |
| Должники / Кредиторы / Контрагент | Debtors / Creditors / Counterparty |
| Без группы | Ungrouped |
| Затраты / Прибыль (OLAP «Отношение…») | Expenses / Income |
| Вид расхода / Название расхода / Статья расхода | Expense category / Expense name / Expense item |
| Свойства / Переименовать… / Показать / Скрыть | Properties / Rename… / Show / Hide |
| Переместить в группу… / Объединить… | Move to group… / Merge… |
| Текущий… / Прошлый… / Позапрошлый… / Произвольный… | Current… / Previous… / Before last… / Custom… |
| Детализация / по годам / по кварталам / по месяцам | Detail level / by years / by quarters / by months |
| Имя / Значение / Примечание | Name / Value / Note |
| Копировать полный путь / Открыть в новом окне | Copy full path / Open in new window |
| участники / роли / группа / пользователь / включён / отключён | members / roles / group / user / enabled / disabled |
| Центральный Банк России / Национальный банк Республики Беларусь | Central Bank of Russia / National Bank of the Republic of Belarus |

## Этапы реализации

### Этап 1. Каркас `HB.Localization`

1. Создать `src/HB.Localization/HB.Localization.csproj` (`netstandard2.0`, `<NeutralLanguage>ru</NeutralLanguage>`), `Resources/Strings.resx` и `Resources/Strings.en.resx`.
2. Реализовать `HbLanguage`, `HbLocalization` (`ResolveTag`, `CultureFor`, `Parse`, `Apply` — только `CurrentUICulture`, `TagForCurrent`, `TryParse`), `HbText`, `HbKeys`.
3. Добавить проект в `HB.Migration.sln` и ссылки в перечисленные проекты; проверить, что в output появляется `en/HB.Localization.resources.dll`.
4. `tests/HB.Localization.Tests`: паритет ключей `HbKeys` и обоих ресурсных наборов (включая совпадение наборов `{N}`-подстановок, отсутствие пустых значений и дублей констант), разрешение `System` + ru/en/de, явные значения, `Accept-Language` с q-весами и мусором, `HbText.Get` в ru/en, загрузка английского саттелита через `ResourceManager` (значение отличается от русского), `HbProductInfo` в обоих языках (`HomeBuh`), **неизменность `CurrentCulture` при `Apply`**.
5. Проверка: `dotnet build HB.Migration.sln`, `dotnet test tests/HB.Localization.Tests`.

### Этап 2. Локализация бэкенда, сервера и remote

1. Перевести строки на `HbText.Get/Format`: `AccountsService`, `AuthenticationService` (`HB.Application`); `HbAdminService`, `HbListener`, `HbSessionFactory`, `HbProductInfo` (`HB.Bootstrap`, бренд `HomeBuh` в en); `TransactionsReporter`, `TransactionsOlapReport`, `OlapLedger`, `TransactionsReportProvider` (`HB.Infrastructure.Reports`); `CbrRatesProvider`/`NbrbRatesProvider` (`HB.Infrastructure.Currency`); `HbRemoteSessionFactory`, `RemoteAuthenticationService` (`HB.Infrastructure.Remote`); `HB.Server/Program.cs` (`context.Fail`, refresh, табличное пространство).
2. Добавить `Code` в `IHbOlapReport`/`OlapResultDto` и параметр `code` в `/api/olap` (с фолбэком на `name`); `RemoteOlapReportProvider` перевести на `code`.
3. В `HB.Server` добавить middleware, устанавливающий только `CultureInfo.CurrentUICulture` по `Accept-Language`, первым в конвейере; проверить порядок с обработчиком `HbTablespace*Exception` и JWT-событиями.
4. В `RemoteHttp`, `PostLogin` и refresh-запросе `HbTokenProvider` добавить `Accept-Language`.
5. Тесты: `HB.Bootstrap.Tests` (ошибки сервисов, узлы дерева отчётов, в т.ч. одинаковые `Path` в ru/en, подписи OLAP, категории `OlapLedger`, независимость экземпляров от культуры друг друга); `HB.Server.Tests` (`Accept-Language` на ошибках и `/api/report`/`/api/olap`, `code` как идентификатор, отсутствие заголовка → ru, `fr` → ru, remote-клиент передаёт язык в login/refresh/данных).

### Этап 3. Настройки и переключатель языка в клиентах

1. `UiSettings.Language`, валидация/нормализация в `UiSettingsService.Load/Save` (оба поля сохраняются вместе), тесты в `UiSettingsServiceTests` (round-trip, старый JSON без поля, невалидное значение, сохранение темы при смене языка и наоборот).
2. `HB.Client.Tree/Program.cs`: `--lang system|ru|en`, применение `CurrentUICulture` до создания формы входа/главного окна; настройки не сохраняются при CLI-override.
3. `TreeMainForm`: меню «Вид → Язык» с пунктами и галочками; `SelectLanguage` только сохраняет `Theme + Language`, обновляет галочки и показывает сообщение о перезапуске (без вызова `HbLocalization.Apply`, без пересборки докинга и смены заголовка); `SelectTheme` сохраняет и язык.
4. `HbProductInfo`: локализованные `Name`/`LoginTitle`/`TreeTitle` (`Домашняя бухгалтерия HB` / `HomeBuh`).
5. `HB.Client`: ссылка на `HB.Localization`, связанные `UiSettings`/`UiSettingsService`/`HbThemePreference`, меню `Вид → Язык` в `MainForm` с тем же сохранением/сообщением, загрузка настроек и `--lang` в `Program`.
6. Тесты `HB.Client.Tree.Tests`: меню и переключение языка в `TreeMainForm` (галочка, запись в файл, сообщение, интерфейс до перезапуска не изменился; новый `TreeMainForm` с загруженными настройками — на новом языке), заголовки, `--lang`-парсер.

### Этап 4. Извлечение строк `HB.Client.Tree`

Идти по группам файлов, после каждой группы — сборка и тесты:

1. **Навигация и дерево:** `Nodes/Nodes.cs`, `Nodes/AccountPropertiesNodes.cs`, `HbTreeControl.cs` (колонки, «Копировать полный путь», «Открыть в новом окне», tooltip-ошибки), `TreeMainForm.cs` («Дерево», меню), `TreeLoginForm.cs`, `HbPeriod.cs`, `HbPeriodDialog.cs`.
2. **Команды:** `Commands/Commands.cs`, `Commands/AdminCommands.cs`, `Commands/AccountPropertiesCommands.cs`, `Commands/ProfitCommands.cs`, `Commands/CurrencyOperationCommands.cs`, `Commands/DepositOperationCommands.cs`, `Commands/LiabilityOperationCommands.cs`, `Commands/OlapCommands.cs` — названия, подтверждения, заголовки `MessageBox`, сообщения об ошибках.
3. **Формы и диалоги:** `AddExpenseForm.cs`, `AddProfitForm.cs`, `CurrencyOperationForm.cs`, `DepositOperationForm.cs`, `LiabilityOperationForm.cs`, `ExpensePropertyDialogs.cs`, `MembershipDialog.cs`, `AclGrantDialog.cs`, `CurrencyPropertyDialog.cs`, `ChangePasswordDialog.cs`, `Dialogs.cs` — подписи, кнопки, `AccessibleName`, подсказки валидации; статические `Validate` возвращают локализованные строки.
4. **OLAP/Excel и программа:** `OlapReportView.cs`, `OlapExcel.cs`, пользовательские `MessageBox` в `Program.cs` (логи и консоль не трогаем).
5. **Форматы и вёрстка:** helper парсинга/форматирования сумм по `CurrentCulture` (ОС), удаление разнобоя `InvariantCulture`; проверка `AutoSize`/границ контролов на английском (ширины меток, кнопок, подписей колонок).

### Этап 5. Тесты, `--selftest`, документация

1. Ввести тестовый helper культуры (`tests/Shared/TestCulture.cs` или локальный в каждом проекте): отдельные методы для языка UI (`Ui("ru")`/`Ui("en")` — `CurrentUICulture`) и форматов (`Format("ru-RU")`/`Format("en-US")` — `CurrentCulture`) с восстановлением в `Dispose`; для STA-тестов культура ставится **внутри** STA-делегата. Существующие тесты, проверяющие русские строки, закрепить на ru по `CurrentUICulture`, не полагаясь на культуру машины; тесты форматов — на явной `CurrentCulture`.
2. Новые тесты `HB.Client.Tree.Tests`: строки меню/узлов/команд/диалогов в en (выборочно по ключам и литералам), `ChangePasswordDialog.Validate` в обеих культурах, `AddExpenseForm`/`CurrencyOperationForm`/`DepositOperationForm`/`LiabilityOperationForm` (подписи, валидация, разбор `12,5`/`12.5` в ru-RU и en-US), независимость форматов от языка UI, `HbPeriod`, `OlapReportView`/`OlapExcel` (заголовки, листы), smoke-создание всех форм в en с проверкой выхода контролов за границы формы.
3. `--selftest`: добавить `CheckLocalization` — в ru и en проверить `HbProductInfo.TreeTitle`, имена корневых узлов отчёта (при одинаковых `Path`), `DimensionName`/поля OLAP, сообщение валидации Application, неизменность форматов при смене языка; восстановить культуру по умолчанию; печатать `SELFTEST localization: OK`. Прогнать `--selftest` с `--lang ru` и `--lang en` на изолированной паре LocalDB.
4. Документация: `docs/adr/0036-localization.md`, `docs/PROJECT-OVERVIEW.md`.

## Проверка

Автоматически:

```powershell
dotnet build HB.Migration.sln
dotnet test HB.Migration.sln
dotnet run --project src/HB.Client.Tree -- --selftest --lang ru  --system-db <изолированная> --tenant-db <изолированная> --data-dir <каталог> --tablespace <имя>
dotnet run --project src/HB.Client.Tree -- --selftest --lang en  --system-db <изолированная> --tenant-db <изолированная> --data-dir <каталог> --tablespace <имя>
```

Дополнительно:

- проверить наличие `en/HB.Localization.resources.dll` в output `HB.Server`, `HB.Client.Tree`, `HB.Client` и тестовых проектов;
- HTTP-режим: `HB.Server` + `HB.Client.Tree --transport http --lang en` — ошибки входа/валидации, узлы отчётов и OLAP на английском, `Path`/`code` не зависят от языка; переключение ru↔en на одном сервере; параллельные запросы с разными `Accept-Language` не смешивают языки;
- ручной чек-лист: меню «Вид → Язык» в `HB.Client.Tree` и `HB.Client`, сообщение о перезапуске, `ui-settings.json` (тема и язык вместе), перезапуск применяет язык; вход/главное окно на выбранном языке; все ветки дерева, контекстные меню, колонки, формы операций, подтверждения удаления, админ-ветка, права доступа, членство, смена пароля, базовые валюты, провайдеры, отчёты/OLAP, Excel-экспорт; форматы чисел/дат следуют региональным настройкам Windows, а не языку UI (проверить ru-UI + en-формат и наоборот); длинные английские подписи не обрезаются при 100 % и 125/150 % масштабе; английский UI на русской ОС и наоборот.

## Риски и краевые случаи

| Риск | Решение |
|---|---|
| Пользователь не замечает, что язык применится только после перезапуска | Галочка в меню сразу показывает выбор, после смены выводится явное сообщение о перезапуске; поведение зафиксировано в ADR |
| Тесты зависят от культуры машины и параллельно меняют культуру | Явное закрепление `CurrentUICulture` (язык строк) и `CurrentCulture` (форматы) в каждом тесте через helper с восстановлением; для STA — установка внутри STA-потока; сервер по умолчанию всегда ru независимо от ОС |
| Смешение языка UI и форматов ОС | `HbLocalization.Apply`/серверный middleware меняют только `CurrentUICulture`; `CurrentCulture` не трогается; отдельные тесты «en UI + ru-RU форматы» и наоборот |
| Потеря английского саттелита при публикации/копировании | Тест загружает `en` через `ResourceManager` и сравнивает с ru; проверка `en/*.resources.dll` в output; в ADR отметить требование включать саттелиты в поставку |
| Гонка языков на сервере | Никаких статических полей языка; middleware на запрос (async-local `CurrentUICulture`); нет статических кэшей локализованных строк |
| Lazy-кэш `TransactionsReporter`/узлов дерева захватывает строки старой культуры | Язык применяется только при старте процесса; репортёр/узлы создаются после `Apply`, живут в рамках запроса/сессии |
| Локализованное имя OLAP как идентификатор между запросами | Ввести стабильный `Code`/`code` в контракт и использовать его в `RemoteOlapReportProvider`; `name` оставить только для совместимости |
| `Accept-Language` не добавлен в login/refresh | Централизовать установку заголовка в `RemoteHttp` и использовать его во всех HTTP-путях, включая `PostLogin` и refresh |
| Английский текст не помещается в фиксированные размеры форм | `AutoSize` для кнопок/подписей, проверка границ контролов в тестах и вручную в обеих культурах и при масштабировании |
| Разный парсинг сумм (`InvariantCulture` vs `CurrentCulture`) | Единый helper разбора/форматирования по `CurrentCulture` (ОС) с запасным разбором разделителя, тесты `12,5`/`12.5` в ru-RU и en-US |
| `UiSettingsService.Save` затирает язык при смене темы и наоборот | Сохранять оба поля из состояния `TreeMainForm`/`MainForm`, покрыть тестами |
| Два клиента (`HB.Client.Tree`, `HB.Client`) пишут один `ui-settings.json` | Общий `UiSettingsService` (связанные файлы), запись полного объекта с валидацией и сохранением чужих полей (тема для `HB.Client` — `System`) |
| Случайный перевод ключей `path`/`ungrouped` | Ключи и подписи уже разделены в `TransactionsReporter`; тесты проверяют неизменность `Path` в ru и en |
| Появление новых хардкод-строк в будущем | Чек-лист в `AGENTS.md`/ADR; опционально тест-сканер русских литералов в UI-проектах с белым списком (`DemoSeeder`, логи, `Program`) |
| Связанные файлы `HB.Client` (`HbPeriod.cs`, `HbPeriodDialog.cs`, `UiSettings*`) не найдут `HB.Localization` | Добавить `ProjectReference` на `HB.Localization` в `HB.Client.csproj`, проверить сборку обоих клиентов |
| Существующие русские ассерты тестов станут хрупкими | Закрепить ru-культуру (`CurrentUICulture`) в существующих тестах, новые проверки — по ключам/в двух языках |

## Подтверждённые решения

1. **Язык по умолчанию:** «Как в системе» с откатом на русский для остальных культур.
2. **Название продукта в английском UI:** `HomeBuh` (русский UI — «Домашняя бухгалтерия HB»).
3. **Способ хранения строк:** общий проект `HB.Localization` с `.resx` (ru — нейтральный, en — саттелит).
4. **Поведение смены языка:** применяется после перезапуска приложения (выбор сохраняется, показывается сообщение).
5. **Переключатель на экране входа:** не добавляется; язык берётся из настроек/системы, `--lang` — для отладки.
6. **Форматы чисел/дат:** следуют региональным настройкам ОС и не зависят от языка интерфейса.
7. **Стабильный код OLAP:** добавить `Code`/`code` в контракт и API (`/api/olap?code=...`), `name` сохраняется для совместимости.
8. **Объём `HB.Client`:** локализовать строки минимально и добавить меню языка/настройки.
9. **Демо-данные и провайдеры:** демо-данные не переводятся; названия провайдеров валют переводятся.
10. **Веб-клиент:** `docs/plans/web-ui-plan.md` не изменяется до реализации `HB.Web`; серверный контракт к нему готов.

## Критерии готовности

- В `HB.Client.Tree` и `HB.Client` есть «Вид → Язык» («Как в системе» / «Русский» / «English»); выбор сохраняется в `ui-settings.json` вместе с темой, показывает сообщение и применяется после перезапуска (включая форму входа); `--lang` работает.
- Все пользовательские строки `HB.Client.Tree` и `HB.Client` вынесены в `HB.Localization`; в UI-проектах не осталось хардкод-литералов пользовательского текста (кроме данных/логов/служебных исключений). В английском UI бренд — `HomeBuh`.
- Ошибки и подписи Application/Bootstrap/Reports/Currency/Remote/Server локализуются: в in-proc по языку интерфейса клиента, по HTTP — по `Accept-Language`; remote-клиент передаёт заголовок везде; OLAP использует стабильный `code`.
- Отчёты и OLAP отдают локализованные подписи при неизменных `Path`/`code`; ключи и пути не переводятся; демо-данные не переводятся; названия провайдеров валют локализованы.
- Форматы чисел/дат и разбор сумм следуют региональным настройкам ОС независимо от языка UI; формы корректно отображаются в ru и en без обрезки подписей.
- `HB.Migration.sln` собирается без ошибок/предупреждений; все тесты (включая новые `HB.Localization.Tests`, тесты культур, форматов и вёрстки) зелёные; `--selftest --lang ru` и `--lang en` выводят `SELFTEST localization: OK`; ручной чек-лист пройден.
- `docs/adr/0036-localization.md` и `docs/PROJECT-OVERVIEW.md` актуализированы; `docs/plans/web-ui-plan.md` не изменялся.
