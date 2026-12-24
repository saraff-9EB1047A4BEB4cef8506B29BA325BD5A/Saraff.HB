> Уточнение: 3.0 — версия всего продукта; расширенный план — см. `docs/plans/product-version-3.0-plan.md`.

# План устранения замечания: версия программы `HB.Client.Tree` → 3.0

## Замечание

Клиент `HB.Client.Tree` заявляет версию **2.0** (в заголовках окон и в
метаданных сборки), тогда как это новое приложение — версию нужно поднять
до **3.0**.

## Текущее состояние (диагностика)

| Слой | Факт | Файл |
|---|---|---|
| Сборка | В `csproj` нет ни `<Version>`, ни `AssemblyVersion`/`FileVersion`/`InformationalVersion` → MSBuild подставляет `1.0.0.0` / `1.0.0` | `src/HB.Client.Tree/HB.Client.Tree.csproj:2` |
| Сборка (факт) | В сгенерированном `AssemblyInfo` — `AssemblyFileVersion("1.0.0.0")`, `AssemblyVersion("1.0.0.0")`, `InformationalVersion("1.0.0")`, `AssemblyTitle("HB.Client.Tree")` | `src/HB.Client.Tree/obj/Debug/net8.0-windows/HB.Client.Tree.AssemblyInfo.cs:15` |
| UI | Заголовок главного окна — «Домашняя бухгалтерия HB **2.0** — дерево» | `src/HB.Client.Tree/TreeMainForm.cs:10` |
| UI | Заголовок окна входа — «Вход — Домашняя бухгалтерия HB **2.0**» | `src/HB.Client.Tree/TreeLoginForm.cs:27` |
| UI | Отдельного «О программе»/показа версии нет; версия видна только в заголовках | — |
| Прочее | Литералы «2.0» встречаются ещё в `HB.Client` (не в scope), в пути настроек `%APPDATA%\SARAFF\HB 2.0\currency-settings.json` (общий с сервером) и в dev-ключе JWT сервера | `src/HB.Client/*`, `src/HB.Infrastructure.Currency/CurrencySettingsService.cs:14`, `src/HB.Server/Program.cs:26` |

Литералов «HB 2.0» внутри `HB.Client.Tree`, кроме двух заголовков, нет.

## Область изменений (scope)

**Входит:** версия приложения `HB.Client.Tree` (метаданные сборки + отображаемый
заголовок «HB 3.0»).

**Не входит (осознанно):**
- `HB.Client` (второй WinForms-клиент) — замечание только про `HB.Client.Tree`;
  см. «Решения, требующие подтверждения», п. 1.
- Путь общих настроек `%APPDATA%\SARAFF\HB 2.0\...` — меняется для сервера и уже
  сохранённых пользовательских настроек; см. п. 2.
- Legacy-решение `HomeBuh_2.0` — не модифицируется (ADR-0003).
- Версии остальных проектов решения (`HB.Server`, инфраструктура) — остаются
  `1.0.0.0` по умолчанию.

---

## Этап 1. Версия сборки в `HB.Client.Tree.csproj`

Добавить в `PropertyGroup` (`src/HB.Client.Tree/HB.Client.Tree.csproj`):

```xml
<Version>3.0.0</Version>
<Product>Домашняя бухгалтерия HB</Product>
<AssemblyTitle>Домашняя бухгалтерия HB — дерево</AssemblyTitle>
```

`<Version>` из MSBuild автоматически задаёт `AssemblyVersion=3.0.0.0`,
`FileVersion=3.0.0.0`, `InformationalVersion=3.0.0` и `ProductVersion=3.0.0`.
Отдельно дублировать `AssemblyVersion`/`FileVersion` не нужно (при необходимости
их можно переопределить).

Результат: `HB.Client.Tree.exe` имеет версию продукта/файла **3.0**.

## Этап 2. Единый источник версии в коде клиента

Чтобы заголовки не разъезжались с метаданными, добавить небольшой статический
класс `src/HB.Client.Tree/HbProductInfo.cs`:

- `Name = "Домашняя бухгалтерия HB"`;
- `VersionShort` — «3.0», вычисляется из `Application.ProductVersion`
  (отбрасывание третьего компонента и `+build`-суффикса), с fallback на
  инвариант при нестандартном значении;
- `TreeTitle => $"{Name} {VersionShort} — дерево"`;
- `LoginTitle => $"Вход — {Name} {VersionShort}"`.

Альтернатива (проще, но допускает рассинхрон): держать `const string VersionShort
= "3.0"` и править вручную. Вычисление из сборки предпочтительнее: одна правка
(`<Version>`) меняет и метаданные, и UI.

## Этап 3. Заголовки окон

- `src/HB.Client.Tree/TreeMainForm.cs:10` — `Text = HbProductInfo.TreeTitle;`
- `src/HB.Client.Tree/TreeLoginForm.cs:27` — `Text = HbProductInfo.LoginTitle;`

Тексты сохраняют текущую формулировку, меняется только версия:
«Домашняя бухгалтерия HB 3.0 — дерево», «Вход — Домашняя бухгалтерия HB 3.0».

## Этап 4. Проверка

1. `dotnet build HB.Migration.sln` — 0 предупреждений / 0 ошибок.
2. Подтвердить метаданные собранного exe:
   ```powershell
   (Get-Item src\HB.Client.Tree\bin\Debug\net8.0-windows\HB.Client.Tree.exe).VersionInfo |
       Select-Object ProductVersion, FileVersion, ProductName, FileDescription
   ```
   Ожидаем `3.0.0` / `3.0.0.0` и `ProductName = «Домашняя бухгалтерия HB»`.
3. `dotnet test HB.Migration.sln` — без регрессий.
4. `dotnet run --project src/HB.Client.Tree --no-build -- --selftest` — вывод без
   изменений (версия на selftest не влияет).
5. (Опционально) добавить в `--selftest` строку `SELFTEST version: <ProductVersion>`
   для регрессионного контроля версии в CI.

## Этап 5. Документация

1. Новый `docs/adr/0022-client-tree-version-3.0.md`: новая версия продукта —
   3.0 (legacy 2.0 → новый клиент 3.0), единый источник версии (`<Version>` +
   `Application.ProductVersion`), сохранение пути настроек `HB 2.0`.
2. `docs/PROJECT-OVERVIEW.md`:
   - §4.11 — указать версию `HB.Client.Tree` = 3.0;
   - §9 — добавить строку ADR-0022 в индекс.
3. Обновить наименование/шапку обзора, если решено закрепить 3.0 как версию
   продукта (см. решения ниже).

## Критерии приёмки

- `HB.Client.Tree.exe`: `AssemblyVersion`/`FileVersion` = `3.0.0.0`,
  `ProductVersion`/`InformationalVersion` = `3.0.0`.
- Заголовки главного окна и окна входа показывают «… HB 3.0 …».
- Версия попадает и в метаданные, и в UI из одного источника.
- Сборка 0/0, тесты зелёные, `--selftest` без регрессий.

## Риски и решения

- **Рассинхрон заголовка и метаданных.** Одна правка `<Version>` + вычисление
  строки заголовка из `Application.ProductVersion` (этап 2).
- **Пустой/нестандартный `ProductVersion`.** Fallback-константа в `HbProductInfo`.
- **`<Version>` только в клиенте.** Заголовок «HB 3.0» будет контрастировать с
  версиями остальных сборок `1.0.0.0` — это ожидаемо (замечание про клиента);
  при решении сделать версию продуктовой — этап 1 повторить для `Directory.Build.props`.

## Решения, требующие подтверждения

1. **Scope версии.** Рекомендация: только `HB.Client.Tree` (как в замечании).
   Если 3.0 — версия всего продукта, распространить тот же `<Version> 3.0.0`
   на `HB.Client`/`HB.Server` и прочие исполняемые проекты (или вынести в
   `Directory.Build.props`) и обновить их заголовки.
2. **Путь настроек** `%APPDATA%\SARAFF\HB 2.0\currency-settings.json`
   (`CurrencySettingsService`). Рекомендация: **не менять** — путь общий с
   сервером, смена создаст новые настройки и осиротит существующие. Если нужно
   привести к 3.0 — делать отдельным этапом с миграцией файла настроек.
3. **Отображение версии в UI.** Рекомендация: ограничиться заголовками; при
   желании добавить «О программе»/версию на окне входа — отдельным этапом.
