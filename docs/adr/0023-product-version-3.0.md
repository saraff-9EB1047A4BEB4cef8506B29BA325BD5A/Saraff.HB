# ADR-0023: Продуктовая версия 3.0

- Статус: принято
- Дата: 2026-09-21

## Контекст

Ранее версия 3.0 была объявлена только для `HB.Client.Tree` (ADR-0022). Принято решение: 3.0 — это версия всего продукта (новое решение `HB.Migration.sln`), а legacy-решение `HomeBuh_2.0` остаётся версии 2.0.

## Решения

### 1. Централизация версии

`src/Directory.Build.props` (импортирует корневой `Directory.Build.props`) задаёт `<Version>3.0.0</Version>`, `<Product>Домашняя бухгалтерия HB</Product>`, `<Company>SARAFF SOFTWARE</Company>` и `<Copyright>`. `tests/Directory.Build.props` наследует `src`. Все 16 сборок получают `AssemblyVersion`/`FileVersion` = 3.0.0.0 и `InformationalVersion`/`ProductVersion` = 3.0.0.

### 2. Единый источник названия и версии — `HbProductInfo`

`HbProductInfo` перенесён из `HB.Client.Tree` в `HB.Bootstrap` (`public static`): `Name`, `VersionShort` (из `AssemblyInformationalVersion` своей сборки), `MainTitle`, `LoginTitle`, `TreeTitle`. Заголовки `HB.Client` (`MainForm`, `LoginForm`) и `HB.Client.Tree` берут текст из `HbProductInfo`.

### 3. Сервер

Dev-ключ JWT заменён на `Hb3.0-Development-Signing-Key-…` (старые dev-токены недействительны); `/api/health` отдаёт `version`.

### 4. Настройки

Путь настроек — `%APPDATA%\SARAFF\HB 3.0\currency-settings.json`; чтение с fallback на legacy `HB 2.0` (без потери настроек); запись — только в новый путь.

### 5. Границы изменения

Legacy-проекты и `spikes/` не изменяются; имена решений, БД и пространств имён не переименовываются.

## Последствия

- Одна версия 3.0 для всего решения `HB.Migration.sln`.
- UI и метаданные сборки не расходятся (единый источник `HbProductInfo`).
- Версия видна в `/api/health`.

## Известные ограничения

- Legacy-артефакты и документы legacy сохраняют «2.0».
- Dev-токены, выданные до смены ключа, недействительны.
