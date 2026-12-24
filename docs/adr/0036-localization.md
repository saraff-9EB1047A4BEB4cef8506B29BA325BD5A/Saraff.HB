# ADR-0036: Локализация интерфейса и сообщений (русский и английский)

- Статус: принято
- Дата: 2026-12-22
- Связано: ADR-0003 (greenfield, legacy не меняется), ADR-0005 (отчёты), ADR-0007/0010 (клиенты), ADR-0025 (тема), план `docs/plans/localization-plan.md`

## Контекст

В новом стеке `HB.Migration.sln` все пользовательские строки были жёстко зашиты на русском: узлы и команды дерева, формы и диалоги `HB.Client.Tree`, `HB.Client`, сообщения Application/Bootstrap/Server/Remote, подписи встроенных отчётов, OLAP и Excel-экспорта, названия провайдеров валют. Требовалась поддержка русского и английского языков без изменения legacy-решения и без перевода пользовательских данных.

## Решения

### 1. Общий проект `HB.Localization`

- Новый проект `src/HB.Localization` (`netstandard2.0`) подключён к `HB.Application`, `HB.Bootstrap`, `HB.Infrastructure.Reports`, `HB.Infrastructure.Currency`, `HB.Infrastructure.Remote`, `HB.Server`, `HB.Client.Tree`, `HB.Client`. `HB.Domain`, `HB.Contracts`, `HB.Infrastructure.Data` остаются без пользовательских строк.
- Ресурсы — `.resx`: `Resources/Strings.resx` с нейтральным русским (`<NeutralLanguage>ru</NeutralLanguage>`) и `Resources/Strings.en.resx`; английские строки собираются в саттелитную сборку `en/HB.Localization.resources.dll`, которая копируется в output всех проектов-ссылок. Русский — язык по умолчанию и фолбэк.
- API: `HbLanguage { System, Russian, English }`; `HbLocalization` (`Resolve`, `CultureFor`, `Apply`, `TagFor`, `TagForCurrent`, `ResolveTag`, `Parse`, `TryParse`); `HbText.Get/Format` (читают `ResourceManager` по `CultureInfo.CurrentUICulture`, при отсутствии ключа бросают исключение); `HbKeys` — сгенерированные вложенные классы констант ключей.
- Ключи именуются `<Область>.<Раздел>.<Имя>`; подстановки — нумерованные `{0}`, `{1}` с одинаковым набором в обоих языках. Сложная плюрализация не применяется — формулировки нейтральные.
- Тесты `tests/HB.Localization.Tests` проверяют паритет ключей и подстановок, наличие обоих ресурсных наборов, загрузку английского саттелита (значения отличаются от русских), разрешение культур и `Accept-Language`, `TryParse`, а также что `Apply` не меняет `CurrentCulture`.

### 2. Язык интерфейса и региональные форматы разделены

- Язык строк задаёт только `CultureInfo.CurrentUICulture` (`ru-RU`/`en-US`). `HbLocalization.Apply` меняет `DefaultThreadCurrentUICulture`/`CurrentUICulture`; серверный middleware меняет только `CurrentUICulture` в рамках запроса (async-local, без статических полей).
- Форматы чисел и дат следуют региональным настройкам ОС: `CultureInfo.CurrentCulture` не изменяется ни `Apply`, ни сервером. `HbNumber` в `HB.Client.Tree` централизует разбор/форматирование сумм по `CurrentCulture` с запасным разбором точки/запятой и ограничениями (положительная сумма, до 4 знаков, верхняя граница).
- `HbLanguage.System` определяется по `CultureInfo.InstalledUICulture`: `en*` → английский, всё остальное (включая `ru*` и неподдерживаемые языки) → русский.
- Бренд: русский UI — «Домашняя бухгалтерия HB», английский — `HomeBuh`.

### 3. Клиенты: выбор языка применяется после перезапуска

- `UiSettings` дополнен `HbLanguage Language` (по умолчанию `System`), хранится в `%APPDATA%\SARAFF\HB 3.0\ui-settings.json` вместе с темой. `UiSettingsService.Load` устойчив к неизвестным значениям полей (неизвестный язык не сбрасывает тему и наоборот), `Save` пишет оба поля.
- `HB.Client.Tree`: меню «Вид → Язык» («Как в системе» / «Русский» / «English») с галочкой; выбор только сохраняется и показывает сообщение «Язык интерфейса изменится после перезапуска приложения.», текущий UI и докинг не пересобираются. При старте `Program.Main` применяет `HbLocalization.Apply` до создания формы входа; `--lang system|ru|en` — отладочный override (при `--theme`/`--lang` настройки не сохраняются).
- `HB.Client`: строки `LoginForm`/`MainForm` локализованы, добавлено меню «Вид → Язык» с тем же поведением; для общего `ui-settings.json` подключены связанные файлы `Theming/UiSettings.cs`, `UiSettingsService.cs`, `HbThemePreference.cs`; поддержан `--lang`.
- На форме входа переключатель языка отсутствует. `TreeMainForm` имеет внутренний тестовый хук `RestartNoticeHandler` для проверки уведомления без модального окна.

### 4. Сервер и HTTP-клиент

- `HB.Server` первым middleware устанавливает `CultureInfo.CurrentUICulture` по `Accept-Language` (правила `HbLocalization.ResolveTag`: `ru`/`en` с подтегами и q-весами; пустое/неподдерживаемое → русский). Это покрывает обработчик ошибок, JWT-события и эндпоинты; `UseRequestLocalization` не используется ради единых тестируемых правил.
- `RemoteHttp.ApplyLanguage` добавляет `Accept-Language` (`ru`/`en` по `CurrentUICulture`) во все запросы remote-клиента: данные, админку, `POST /api/auth/change-password`, `PostLogin` и refresh-запрос `HbTokenProvider`. В in-proc режиме язык берётся из `CurrentUICulture` клиента.
- Ошибки Application/Bootstrap/Server/Remote возвращаются локализованными (`HbException.Message` → `{ error }`). Серверные сообщения старта (`JwtOptions`) и технические исключения для разработчика не локализуются.

### 5. Отчёты и OLAP

- `TransactionsReporter` и `OlapLedger` формируют подписи через `HbText`; стабильные ключи `path` (`expenses`, `profits`, `currency`, `buy`, `deposit-...`, `ungrouped`, id счетов) и ISO-даты не переводятся. Имена узлов отчёта локализуются на языке запроса (in-proc — текущая культура, HTTP — `Accept-Language`).
- В `IHbOlapReport` и `OlapResultDto` добавлен стабильный `Code` (`expenses`, `profits`, `ratio`, `cash-balance`, `deposits`, `deposit-movement`, `deposit-interest`). `GET /api/olap` принимает `code` (приоритетно), сохраняя `name` для совместимости; `RemoteOlapReportProvider` использует `code`. `DimensionName`, поля строк/колонок и `DataField` локализуются, включая категории `OlapLedger` («Затраты»/«Прибыль» ↔ `Expenses`/`Income`).
- Названия провайдеров валют («Центральный Банк России», «Национальный банк Республики Беларусь») локализуются. Демо-данные `DemoSeeder`, пользовательские счета/статьи/контрагенты не переводятся.
- `OlapExcel` локализует имена листов (`Данные`/`Data`, `Сводная`/`Pivot`), суффикс меры ` (сводная)`/` (pivot)` и сообщения; ссылка `PivotCaches.Create` строится от локализованного имени листа; служебное имя сводной таблицы `OlapReport` остаётся константой.

### 6. UI и вёрстка

- Строки `HB.Client.Tree` (узлы, команды, формы, диалоги, `AccessibleName`, колонки, контекстные меню, периоды, OLAP/Excel) вынесены в `HbKeys`; в `Program.cs` остались только служебные консольные сообщения `--selftest`/`--currency`. `TreeMainForm` локализует меню, заголовок, вкладку «Дерево» и сообщения смены пароля.
- Для английских подписей: расширена подпись «Expense category» в `HbExpenseFindDialog`; тест `Forms_LayoutFitsInEnglish` создаёт все формы в `en-US`, проверяет границы контролов и отсутствие обрезки текста (Label — по переносу/высоте, Button — по ширине).

### 7. Тесты и проверка

- В тестовых проектах `TestDefaults` (module initializer) фиксирует `ru-RU` для `CurrentUICulture` и `CurrentCulture`, чтобы существующие тесты не зависели от ОС; тесты культур используют локальные `CultureScope` с восстановлением, `Apply` тестируется с восстановлением `DefaultThread*`.
- `HB.Localization.Tests` — 51 тест; `HB.Client.Tree.Tests` — 73 (включая `LocalizationTests`: ru/en строки, команды, формы, форматы, вёрстка, английский `TreeMainForm`; `ThemeSmokeTests.Language` — переключение языка и «перезапуск»; `UiSettingsServiceTests.Language` — сохранение/валидация).
- `HB.Bootstrap.Tests` — локализация ошибок, дерева отчётов и OLAP (совпадение `Path`/`Code` в ru/en, категории `OlapLedger`); `HB.Server.Tests` — `Accept-Language` для входа, заголовка табличного пространства, `/api/report`, `/api/olap`, стабильность `code`, язык ошибок remote-клиента и refresh.
- `--selftest`: `CheckLocalization` проверяет в ru и en заголовок продукта, локализованные ошибки, имена узлов отчёта при одинаковых `Path`, `DimensionName` OLAP; выводит `SELFTEST localization: OK`; прогон выполнен с `--lang ru` и `--lang en`.

## Ограничения

- Смена языка в `HB.Client.Tree`/`HB.Client` применяется только после перезапуска приложения; горячая смена без перезапуска не поддерживается.
- На форме входа нет переключателя языка: используется сохранённый язык/язык системы, `--lang` — для отладки.
- Пользовательские данные и демо-данные не переводятся; в отчётах переведены только встроенные подписи, ключи `path` и ISO-даты остаются неизменными.
- Форматы чисел/дат не следуют языку интерфейса, а следуют региональным настройкам ОС; при несовпадении язык UI и формат могут отличаться.
- Английская саттелитная сборка `en/HB.Localization.resources.dll` должна входить в поставку/публикацию вместе с приложением.
- Legacy-решение, `HB.Import` и `docs/plans/web-ui-plan.md` не изменялись; контракт (`Accept-Language`, OLAP `code`) готов для будущего веб-клиента.
