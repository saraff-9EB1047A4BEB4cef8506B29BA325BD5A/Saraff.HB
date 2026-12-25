# Домашняя бухгалтерия HB (HomeBuh 3.0)

[![Актуальная версия](https://img.shields.io/github/v/release/saraff-9EB1047A4BEB4cef8506B29BA325BD5A/Saraff.HB?label=release&color=blue)](https://github.com/saraff-9EB1047A4BEB4cef8506B29BA325BD5A/Saraff.HB/releases/latest)
[![CI](https://github.com/saraff-9EB1047A4BEB4cef8506B29BA325BD5A/Saraff.HB/actions/workflows/ci.yml/badge.svg)](https://github.com/saraff-9EB1047A4BEB4cef8506B29BA325BD5A/Saraff.HB/actions/workflows/ci.yml)
[![License: GPL v3](https://img.shields.io/badge/license-GPLv3-blue.svg)](license.txt)

🇷🇺 Русский | 🇬🇧 [English](README.en.md)

**HomeBuh HB** — настольная и веб-система для ведения домашней бухгалтерии: счета и статьи, доходы и расходы, валюты и курсы (ЦБ РФ, НБ РБ), депозиты, обязательства, периоды, отчёты и OLAP-аналитика.

Проект представляет собой переписанную с нуля версию 3.0 (эволюция legacy-решения «Домашняя бухгалтерия HB 2.0»): ядро на .NET 10, WinForms-клиент с деревом навигации, HTTP-сервер (ASP.NET Core), тонкий веб-клиент на React и установщик MSI (WiX Toolset v6).

## Скриншоты

![Домашняя бухгалтерия HB — русский интерфейс](docs/images/hb.ru.png)

## Возможности

- Учёт счетов, статей, групп и операций (доходы, расходы, переводы, валютные операции, депозиты, обязательства).
- Многопользовательская работа: роли и ACL, разграничение доступа по узлам дерева, пространства таблиц (tablespaces), смена пароля.
- Мультивалютность: справочник валют, номиналы, курсы ЦБ РФ и НБ РБ, пересчёт балансов.
- Отчёты и OLAP-отчёты с экспортом в Excel и CSV.
- Два транспорта одного порта сервисов: локальный in-process (LocalDB) и удалённый HTTP (JWT + refresh, revalidation).
- WinForms-клиент `HB.Client.Tree` с докингом (`Saraff.DockPanelSuite`), тёмной темой и древовидной навигацией.
- Тонкий веб-клиент `HB.Web` (React 19 + TypeScript + Vite + Ant Design) для развёртывания в Docker.
- Локализация интерфейса и серверных сообщений: русский (основной) и английский языки.
- Инсталлятор MSI (x64) с выбором компонентов (клиент, сервер, Web UI), транспорта и тихой установкой `msiexec /qn`.
- Резервное копирование и восстановление (`HB.Backup`, `HB.Setup backup/restore/configure-backup`): ежедневный согласованный бэкап `BACKUP DATABASE` для БД службы и in-proc пользователей в ZIP с манифестом SHA-256, retention, проверка и восстановление.
- ETL-утилита `HB.Import` для переноса данных из legacy-баз MS Access.

## Структура репозитория

| Каталог | Назначение |
|---|---|
| `src/HB.Contracts`, `src/HB.Abstracts`, `src/HB.Localization` | Контракты/DTO, атрибуты IoC, локализация (`netstandard2.0`) |
| `src/HB.Domain`, `src/HB.Application` | Доменные сущности и бизнес-логика (`net10.0`) |
| `src/HB.Infrastructure.Data` | Доступ к данным: linq2db, репозитории, миграции, LocalDB |
| `src/HB.Infrastructure.Reports` | Отчёты, OLAP-отчёты, экспорт |
| `src/HB.Infrastructure.Currency` | Провайдеры курсов валют (ЦБ РФ, НБ РБ) |
| `src/HB.Infrastructure.Remote` | HTTP-клиент к `HB.Server` |
| `src/HB.Bootstrap` | Composition root, IoC-контейнер (`Saraff.IoC`), сессии |
| `src/HB.Server` | ASP.NET Core Minimal API, Windows Service, JWT, CORS, локализация |
| `src/HB.Client.Tree` | Основной WinForms-клиент (дерево, докинг, темы) |
| `src/HB.Client` | Ранний WinForms-клиент (оставлен в решении) |
| `src/HB.Setup` | Утилита настройки/инициализации установки (`init`, `configure`, `verify`, …) |
| `src/HB.Import` | ETL из legacy MS Access (`.mdb`) |
| `src/HB.Web` | Веб-клиент React/TypeScript (отдельный Node/Docker-проект) |
| `installer/HomeBuh.Setup` | WiX Toolset v6 проект MSI |
| `tests/` | xUnit-тесты (модульные и интеграционные) |
| `build/installer.ps1` | Скрипт сборки payload и MSI |
| `docs/` | ADR (`docs/adr`), планы (`docs/plans`), обзор проекта |
| `.github/workflows` | CI и публикация GitHub Release |

## Требования

- Windows 10/11 x64 (клиент, сервер-служба, инсталлятор).
- [.NET SDK 10.0](https://dotnet.microsoft.com/download) (проверено на 10.0.400).
- SQL Server Express LocalDB (для локального in-proc режима и сервера).
- [Node.js 24](https://nodejs.org/) и npm — для сборки `HB.Web`.
- [Docker](https://www.docker.com/) — для сборки Docker-образа Web UI (опционально; для установщика Web UI).

## Сборка и проверки

### .NET-решение

```powershell
dotnet restore Saraff.HB.sln
dotnet build Saraff.HB.sln -c Release --no-restore
```

Модульные тесты (без интеграционных, которым нужны локальный LocalDB и локальные пути):

```powershell
dotnet test Saraff.HB.sln -c Release --no-build --filter "FullyQualifiedName!~IntegrationTests"
```

Интеграционные тесты (`HB.Bootstrap.Tests`, `HB.Infrastructure.Data.Tests`, `HB.Server.Tests`) используют LocalDB и локальные каталоги данных, заданные в тестах; запускайте их на машине, подготовленной для LocalDB.

### Веб-клиент

```powershell
cd src\HB.Web
npm ci
npm run lint
npm run typecheck
npm run test
npm run build
```

Подробнее о веб-клиенте, dev-режиме и Docker — в [`src/HB.Web/README.md`](src/HB.Web/README.md).

## Локальный запуск

```powershell
# 1) Инициализировать локальные базы LocalDB и сиды (admin / admin123, ТП primary)
dotnet run --project src\HB.Client.Tree -- --selftest

# 2) Запустить HTTP-сервер (для веб-клиента и режима transport=http)
$env:Jwt__Key = "<секрет не короче 32 байт>"
dotnet run --project src\HB.Server --urls http://localhost:60438

# 3) Запустить веб-клиент в dev-режиме (http://localhost:5173)
cd src\HB.Web
npm run dev
```

WinForms-клиент по умолчанию работает в in-proc режиме; параметры можно переопределить аргументами `--transport http --server http://localhost:60438`, `--config`, `--data-dir`, `--theme`, `--lang` и др.

## Сборка инсталлятора

Скрипт публикует self-contained `win-x64` компоненты, собирает Docker-образ Web UI (`docker save`), генерирует `Payload.wxs` и собирает MSI в `artifacts/`:

```powershell
pwsh build\installer.ps1 -Version 3.0.0
```

Параметры:

- `-Version` — версия продукта (передаётся в сборку и `ProductVersion` MSI);
- `-SkipWeb` — не собирать Docker-образ Web UI;
- `-WebImageTar <path>` — подставить заранее подготовленный `homebuh-web-3.0.tar` (используется в CI);
- `-SkipPublish` — пропустить `dotnet publish`/Docker и только пересобрать MSI из готового payload.

Результат: `artifacts/HomeBuh-<версия>-x64.msi`. Установка поддерживает `/qn` и публичные свойства MSI: `TRANSPORT`, `SERVER_HOST`, `SERVER_PORT`, `WEB_PORT`, `ADMIN_USER`, `ADMIN_PASSWORD`, `ADDLOCAL`, `REMOVE_DATA`.

## CI и релизы

- **CI** (`.github/workflows/ci.yml`) — на push в `main`, теги `v*`, pull request и вручную: сборка решения и модульные тесты на `windows-latest`, а также lint/typecheck/test/build веб-клиента на `ubuntu-latest`.
- **Release** (`.github/workflows/release.yml`) — публикация релиза по тегу вида `v3.0.1` или вручную через Actions → Release → Run workflow (параметр `version`). Workflow собирает Docker-образ Web UI, MSI, контрольную сумму `SHA256SUMS.txt` и создаёт GitHub Release с этими файлами.

Ручной выпуск версии:

```powershell
git tag v3.0.1
git push origin v3.0.1
```

## Документация

- [Страница продукта на сайте](https://saraff-9eb1047a4beb4cef8506b29ba325bd5a.github.io/hb/) — описание, возможности, установка, FAQ и ограничения (русский).
- [Руководство пользователя](docs/USER-GUIDE.md) — установка, работа в настольном и веб-клиенте, администрирование, резервное копирование и устранение неполадок ([English version](docs/USER-GUIDE.en.md)).
- [`docs/PROJECT-OVERVIEW.md`](docs/PROJECT-OVERVIEW.md) — обзор проекта и миграции.
- [`docs/adr/`](docs/adr) — архитектурные решения (ADR-0001 … ADR-0037).
- [`docs/plans/`](docs/plans) — планы реализации функциональности и инсталлятора.
- [`src/HB.Web/README.md`](src/HB.Web/README.md) — веб-клиент.

## Лицензия

Проект распространяется под лицензией GNU General Public License v3.0 — см. [`license.txt`](license.txt).
