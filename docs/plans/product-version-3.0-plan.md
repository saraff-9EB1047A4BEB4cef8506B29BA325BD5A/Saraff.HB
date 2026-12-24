# План: продуктовая версия **3.0** (всё решение `HB.Migration.sln`)

## Цель

Версия **3.0** — версия всего продукта (не только `HB.Client.Tree`): все проекты
нового решения должны иметь версию 3.0.0, а пользовательское название продукта —
«Домашняя бухгалтерия HB 3.0». Legacy-решение `HomeBuh_2.0` остаётся 2.0 и не
модифицируется (ADR-0003).

Это уточняет ADR-0022 (там 3.0 было объявлено только для клиента-дерева).

## Текущее состояние (диагностика)

| Место | Факт | Файл |
|---|---|---|
| Общие props | только `LangVersion`/`Nullable`/`ImplicitUsings`/`Deterministic`/`TreatWarningsAsErrors`; версии нет | `Directory.Build.props:2` |
| Версии сборок | `<Version>3.0.0</Version>` задан **только** у клиента-дерева; остальные 15 проектов — MSBuild-дефолт `1.0.0.0` / `1.0.0` | `src/HB.Client.Tree/HB.Client.Tree.csproj:9` |
| UI `HB.Client` | заголовки «Домашняя бухгалтерия HB **2.0**» и «Вход — Домашняя бухгалтерия HB **2.0**» | `src/HB.Client/MainForm.cs:23`, `src/HB.Client/LoginForm.cs:24` |
| UI `HB.Client.Tree` | уже «HB 3.0» через собственный `HbProductInfo` | `src/HB.Client.Tree/HbProductInfo.cs`, `TreeMainForm.cs:10`, `TreeLoginForm.cs:27` |
| Настройки | путь `%APPDATA%\SARAFF\HB 2.0\currency-settings.json` (общий с сервером) | `src/HB.Infrastructure.Currency/CurrencySettingsService.cs:14` |
| `HB.Server` | dev-ключ JWT `Hb2.0-…`; `/api/health` не отдаёт версию | `src/HB.Server/Program.cs:26`, `src/HB.Server/Program.cs:48` |
| Legacy | «2.0» в legacy-проектах, `.sln`, артефактах (`hb-2.0.0.381_x86_x64/`, zip), док-ах, `C:\HB 2.0 install.log` | `HomeBuh_2.0.sln`, root-артефакты |

Проекты нового решения — 16: `src/*` (13) + `tests/*` (3). Legacy-проекты
(`HB.ServerSideComponents`, `HB.Client.Common`, `HB.Management`, …) лежат в корне,
**вне** `src/`/`tests/`; эксперименты — в `spikes/` (в решение не входят).

## Область изменений (scope)

**Входит:** метаданные версии всех 16 проектов `HB.Migration.sln`, единый источник
названия/версии для хостов, пользовательские заголовки клиентов, продуктовая
идентичность сервера (dev-ключ, `/api/health`), путь настроек, документация.

**Не входит:**
- legacy-проекты и их артефакты (`HomeBuh_2.0.sln`, `hb-2.0.0.*`, `spikes/`);
- переименование решений/файлов (`HomeBuh_2.0.sln`, `HB.Migration.sln`);
- переименование БД, таблиц, пространств имён (`HB.*`) — версия не в имени кода.

---

## Этап 1. Централизованная версия для нового решения

Версия задаётся один раз — и не задевает legacy.

1. Создать `src/Directory.Build.props`, импортирующий корневой файл и задающий
   продуктовые метаданные:
   ```xml
   <Project>
     <Import Project="$([MSBuild]::GetPathOfFileAbove('Directory.Build.props', '$(MSBuildThisFileDirectory)..'))" />
     <PropertyGroup>
       <Version>3.0.0</Version>
       <Product>Домашняя бухгалтерия HB</Product>
       <Company>SARAFF SOFTWARE</Company>
       <Copyright>Copyright © SARAFF SOFTWARE</Copyright>
     </PropertyGroup>
   </Project>
   ```
   `<Version>3.0.0</Version>` даёт `AssemblyVersion`/`FileVersion` = 3.0.0.0 и
   `InformationalVersion`/`ProductVersion` = 3.0.0.

2. Создать `tests/Directory.Build.props`, наследующий `src`-версию (единый
   источник):
   ```xml
   <Project>
     <Import Project="..\src\Directory.Build.props" />
   </Project>
   ```
   Это сохраняет и корневой `Directory.Build.props` (он импортируется из `src`).

3. В `src/HB.Client.Tree/HB.Client.Tree.csproj` убрать ставшие избыточными
   `<Version>` и `<Product>` (остаются общие); `<AssemblyTitle>` оставить —
   он специфичен для приложения.

4. Добавить `<AssemblyTitle>Домашняя бухгалтерия HB</AssemblyTitle>` в
   `src/HB.Client/HB.Client.csproj` (по образцу клиента-дерева).

**Почему не в корневом `Directory.Build.props`:** корневой файл применяется и к
legacy-проектам, и к `spikes/`; чтобы гарантированно не трогать legacy (ADR-0003),
версия задаётся в `src/` + `tests/`.

Результат: все 16 сборок нового решения — 3.0.0; legacy не затронут.

## Этап 2. Единый источник названия/версии для хостов

Сейчас логика версии есть только у клиента-дерева; для продуктовой версии её
нужно разделить между `HB.Client`, `HB.Client.Tree` и `HB.Server`.

1. Перенести `HbProductInfo` в общий для хостов проект `HB.Bootstrap`
   (`src/HB.Bootstrap/HbProductInfo.cs`, `public static class` в namespace
   `HB.Bootstrap`):
   - `Name` = «Домашняя бухгалтерия HB»;
   - `VersionShort` — из `AssemblyInformationalVersionAttribute` **своей** сборки
     (`HB.Bootstrap` тоже 3.0.0, поэтому значение продуктовое; чтение своей
     сборки устойчиво и в тестах, где entry-assembly — testhost);
   - `MainTitle` → «Домашняя бухгалтерия HB 3.0»;
   - `LoginTitle` → «Вход — Домашняя бухгалтерия HB 3.0»;
   - `TreeTitle` → «Домашняя бухгалтерия HB 3.0 — дерево».
2. Удалить `src/HB.Client.Tree/HbProductInfo.cs`; в `TreeMainForm.cs:10` и
   `TreeLoginForm.cs:27` оставить вызовы, добавив `using HB.Bootstrap;`.
3. `src/HB.Client/MainForm.cs:23` → `Text = HbProductInfo.MainTitle;`,
   `src/HB.Client/LoginForm.cs:24` → `Text = HbProductInfo.LoginTitle;`
   (+ `using HB.Bootstrap;`).

`HB.Client` и `HB.Client.Tree` уже ссылаются на `HB.Bootstrap` — новые
ProjectReference не нужны.

Результат: у всех хостов одна версия и одно название; UI и метаданные не
расходятся. Альтернатива (если перенос нежелателен) — продублировать хелпер в
`HB.Client`; рекомендован общий вариант.

## Этап 3. Продуктовая идентичность сервера (и утилит)

1. `src/HB.Server/Program.cs:26` — dev-ключ JWT переименовать
   `Hb2.0-Development-Signing-Key-…` → `Hb3.0-Development-Signing-Key-…`.
   Влияние: ранее выданные dev-токены станут недействительны (только dev).
2. `src/HB.Server/Program.cs:48` — `/api/health` отдаёт версию:
   `Results.Ok(new { status = "ok", version = HbProductInfo.VersionShort })`
   (+ `using HB.Bootstrap;`, если ещё нет).
3. Опционально: печать версии в `HB.Client.Tree --selftest`
   (`SELFTEST version: 3.0`) и в `HB.Import` — для контроля в CI.

## Этап 4. Путь пользовательских настроек: `HB 2.0` → `HB 3.0`

`CurrencySettingsService` (`src/HB.Infrastructure.Currency/CurrencySettingsService.cs:14`)
хранит `currency-settings.json` в `%APPDATA%\SARAFF\HB 2.0\`. Для продуктовой
версии путь должен стать `HB 3.0`, но без потери существующих настроек:

1. Ввести `NewPath` = `…\SARAFF\HB 3.0\currency-settings.json` и
   `LegacyPath` = `…\SARAFF\HB 2.0\currency-settings.json`.
2. `Load()`: читать `NewPath`; если файла нет — читать `LegacyPath` (обратная
   совместимость).
3. `Save()`: писать только в `NewPath` (старый файл оставляем как есть).

Сервер использует тот же сервис — поведение согласовано. Если решено не менять
путь, этап 4 исключается целиком (см. «Решения, требующие подтверждения», п. 1).

## Этап 5. Проверка

1. `dotnet build HB.Migration.sln` — 0 предупреждений / 0 ошибок.
2. Версии всех сборок нового решения:
   ```powershell
   Get-ChildItem src,tests -Recurse -Filter *.dll |
     Where-Object { $_.FullName -match 'bin\\Debug' } |
     ForEach-Object { [System.Reflection.AssemblyName]::GetAssemblyName($_.FullName) } |
     Group-Object Version | Format-Table Count, Name
   ```
   Ожидается одна группа `3.0.0.0` (16 сборок).
3. Метаданные exe:
   `(Get-Item src\HB.Client\bin\Debug\net8.0-windows\HB.Client.exe).VersionInfo` и
   то же для `HB.Client.Tree.exe` — `ProductVersion 3.0.0`,
   `FileVersion 3.0.0.0`, `ProductName «Домашняя бухгалтерия HB»`.
4. `dotnet test HB.Migration.sln` — 9/9.
5. `dotnet run --project src/HB.Client.Tree --no-build -- --selftest` и
   `--currency` — без регрессий; при реализации п. 3 этапа 3 — строка с версией.
6. `/api/health` (запущенный `HB.Server`) отдаёт `version = "3.0"`.
7. Grep по `src`+`tests`: не осталось «HB 2.0»/«Hb2.0», кроме намеренного
   `LegacyPath` в `CurrencySettingsService` и legacy-путей в `HB.Import`.
8. Legacy не затронут: `git`/SVN-диффа нет — проверить, что корневой
   `Directory.Build.props` не изменён и legacy-csproj не менялись.

## Этап 6. Документация

1. Новый `docs/adr/0023-product-version-3.0.md`: 3.0 — версия всего продукта;
   централизация `<Version>` в `src/Directory.Build.props` (+`tests/`); общий
   `HbProductInfo` в `HB.Bootstrap`; продуктовые метаданные сервера; путь
   настроек с fallback; границы (legacy/spikes не трогаем).
2. `docs/adr/0022-client-tree-version-3.0.md`: пометить статус —
   «уточнено ADR-0023 (версия распространена на всё решение)».
3. `docs/PROJECT-OVERVIEW.md`:
   - §0 — зафиксировать версию нового продукта — 3.0 (legacy — 2.0);
   - §4.9 — упомянуть `HbProductInfo` в `HB.Bootstrap`;
   - §4.11 — заголовки `HB.Client` берутся из `HbProductInfo`;
   - §7 — числа проверок и версия;
   - §9 — строка `| 0023 | Продуктовая версия 3.0 |`.
4. `docs/plans/client-tree-version-3.0-plan.md` — добавить пометку, что план
   расширен настоящим документом (3.0 — версия продукта).

## Критерии приёмки

- Все 16 проектов `HB.Migration.sln` имеют версию 3.0.0 (AssemblyVersion 3.0.0.0).
- Заголовки `HB.Client` и `HB.Client.Tree` показывают «Домашняя бухгалтерия HB 3.0…».
- Название/версия берутся из единого `HbProductInfo`; `/api/health` отдаёт версию.
- Настройки валют сохраняются: новые пишутся в `HB 3.0`, старые читаются из `HB 2.0`.
- Сборка 0/0, тесты 9/9, `--selftest`/`--currency` без регрессий.
- Legacy-решение и `spikes/` не изменены.

## Риски и решения

- **Импорт props-цепочки.** `src/Directory.Build.props` обязан импортировать
  корневой файл, иначе `LangVersion`/`Nullable`/`ImplicitUsings` потеряются для
  всех проектов `src`/`tests`; проверяется сборкой 0/0.
- **Разъезд версии и UI.** Единый источник — `<Version>` + `HbProductInfo`;
  fallback `«3.0»` при нестандартном `InformationalVersion`.
- **Перенос `HbProductInfo`.** Возможны забытые `using`/`internal`→`public`;
  ловится сборкой.
- **Dev-ключ JWT.** Смена строки инвалидирует ранее выданные dev-токены —
  допустимо (dev), но упомянуть в ADR.
- **Настройки.** Без fallback на `HB 2.0` пользователи потеряют настройки валют —
  поэтому чтение старого пути сохраняется.
- **Случайный захват legacy.** Версия задаётся в `src/`+`tests/`, а не в корневом
  `Directory.Build.props`; legacy-проекты вне этих папок.

## Решения, требующие подтверждения

1. **Путь настроек.** Рекомендация: `HB 3.0` с fallback-чтением `HB 2.0`
   (этап 4). Альтернатива — оставить `HB 2.0` и исключить этап.
2. **Расположение `HbProductInfo`.** Рекомендация: `HB.Bootstrap` (общий для
   `HB.Client`, `HB.Client.Tree`, `HB.Server`). Альтернативы — дублирование в
   каждом клиенте или отдельный микропроект.
3. **`/api/health`.** Рекомендация: добавить поле `version` (не ломает формат,
   т.к. ответ — анонимный объект); при необходимости — не добавлять.
