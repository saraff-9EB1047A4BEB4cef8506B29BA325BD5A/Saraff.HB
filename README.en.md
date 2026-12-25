# HomeBuh HB (Домашняя бухгалтерия HB 3.0)

[![Latest release](https://img.shields.io/github/v/release/saraff-9EB1047A4BEB4cef8506B29BA325BD5A/Saraff.HB?label=release&color=blue)](https://github.com/saraff-9EB1047A4BEB4cef8506B29BA325BD5A/Saraff.HB/releases/latest)
[![CI](https://github.com/saraff-9EB1047A4BEB4cef8506B29BA325BD5A/Saraff.HB/actions/workflows/ci.yml/badge.svg)](https://github.com/saraff-9EB1047A4BEB4cef8506B29BA325BD5A/Saraff.HB/actions/workflows/ci.yml)
[![License: GPL v3](https://img.shields.io/badge/license-GPLv3-blue.svg)](license.txt)

🇷🇺 [Русский](README.md) | 🇬🇧 English

**HomeBuh HB** is a desktop and web personal accounting system: accounts and categories, income and expenses, currencies and exchange rates (Bank of Russia, National Bank of Belarus), deposits, liabilities, periods, reports, and OLAP analytics.

This is a from-scratch 3.0 rewrite (evolution of the legacy "HomeBuh 2.0" solution): a .NET 10 core, a WinForms tree client, an ASP.NET Core HTTP server, a thin React web client, and an MSI installer built with WiX Toolset v6.

## Screenshots

![HomeBuh HB — English UI](docs/images/hb.en.png)

## Features

- Accounts, categories, groups, and operations (income, expenses, transfers, currency operations, deposits, liabilities).
- Multi-user support: roles and ACL, per-node access control, tablespaces, self-service password change.
- Multi-currency: currency catalog, denominations, CBR RF and NBRB rates, balance conversion.
- Reports and OLAP reports with Excel and CSV export.
- Two transports over the same service port: local in-process (LocalDB) and remote HTTP (JWT + refresh, revalidation).
- `HB.Client.Tree` WinForms client with docking (`Saraff.DockPanelSuite`), dark theme, and tree navigation.
- `HB.Web` thin web client (React 19 + TypeScript + Vite + Ant Design) packaged for Docker.
- UI and server message localization: Russian (default) and English.
- x64 MSI installer with component selection (client, server, Web UI), transport selection, and silent install via `msiexec /qn`.
- Backup and restore (`HB.Backup`, `HB.Setup backup/restore/configure-backup`): daily consistent `BACKUP DATABASE` for service and in-proc user databases into a ZIP with a SHA-256 manifest, retention, verification and restore.
- `HB.Import` ETL utility for migrating data from legacy MS Access databases.

## Repository layout

| Path | Purpose |
|---|---|
| `src/HB.Contracts`, `src/HB.Abstracts`, `src/HB.Localization` | Contracts/DTOs, IoC attributes, localization (`netstandard2.0`) |
| `src/HB.Domain`, `src/HB.Application` | Domain entities and business logic (`net10.0`) |
| `src/HB.Infrastructure.Data` | Data access: linq2db, repositories, migrations, LocalDB |
| `src/HB.Infrastructure.Reports` | Reports, OLAP reports, export |
| `src/HB.Infrastructure.Currency` | Exchange rate providers (CBR RF, NBRB) |
| `src/HB.Infrastructure.Remote` | HTTP client for `HB.Server` |
| `src/HB.Bootstrap` | Composition root, IoC container (`Saraff.IoC`), sessions |
| `src/HB.Server` | ASP.NET Core Minimal API, Windows Service, JWT, CORS, localization |
| `src/HB.Client.Tree` | Main WinForms client (tree, docking, themes) |
| `src/HB.Client` | Early WinForms client (kept in the solution) |
| `src/HB.Setup` | Setup/configuration utility (`init`, `configure`, `verify`, …) |
| `src/HB.Import` | Legacy MS Access (`.mdb`) ETL |
| `src/HB.Web` | React/TypeScript web client (separate Node/Docker project) |
| `installer/HomeBuh.Setup` | WiX Toolset v6 MSI project |
| `tests/` | xUnit tests (unit and integration) |
| `build/installer.ps1` | Payload and MSI build script |
| `docs/` | ADRs (`docs/adr`), plans (`docs/plans`), project overview |
| `.github/workflows` | CI and GitHub Release publishing |

## Requirements

- Windows 10/11 x64 (client, server service, installer).
- [.NET SDK 10.0](https://dotnet.microsoft.com/download) (verified with 10.0.400).
- SQL Server Express LocalDB (for local in-proc mode and the server).
- [Node.js 24](https://nodejs.org/) and npm for building `HB.Web`.
- [Docker](https://www.docker.com/) to build the Web UI Docker image (optional; required for the Web UI component).

## Build and checks

### .NET solution

```powershell
dotnet restore Saraff.HB.sln
dotnet build Saraff.HB.sln -c Release --no-restore
```

Unit tests (excluding integration tests that require a local LocalDB instance and local paths):

```powershell
dotnet test Saraff.HB.sln -c Release --no-build --filter "FullyQualifiedName!~IntegrationTests"
```

Integration tests (`HB.Bootstrap.Tests`, `HB.Infrastructure.Data.Tests`, `HB.Server.Tests`) rely on LocalDB and data directories configured in the test code; run them on a machine prepared for LocalDB.

### Web client

```powershell
cd src\HB.Web
npm ci
npm run lint
npm run typecheck
npm run test
npm run build
```

See [`src/HB.Web/README.md`](src/HB.Web/README.md) for dev mode, Docker usage, and configuration.

## Local run

```powershell
# 1) Initialize local LocalDB databases and seed data (admin / admin123, tablespace primary)
dotnet run --project src\HB.Client.Tree -- --selftest

# 2) Start the HTTP server (for the web client and transport=http mode)
$env:Jwt__Key = "<secret of at least 32 bytes>"
dotnet run --project src\HB.Server --urls http://localhost:60438

# 3) Start the web client in dev mode (http://localhost:5173)
cd src\HB.Web
npm run dev
```

The WinForms client runs in in-proc mode by default; options can be overridden with `--transport http --server http://localhost:60438`, `--config`, `--data-dir`, `--theme`, `--lang`, and others.

## Building the installer

The script publishes self-contained `win-x64` components, builds the Web UI Docker image (`docker save`), generates `Payload.wxs`, and builds the MSI into `artifacts/`:

```powershell
pwsh build\installer.ps1 -Version 3.0.0
```

Parameters:

- `-Version` — product version (passed to the build and MSI `ProductVersion`);
- `-SkipWeb` — skip building the Web UI Docker image;
- `-WebImageTar <path>` — use a prebuilt `homebuh-web-3.0.tar` (used in CI);
- `-SkipPublish` — skip `dotnet publish`/Docker and rebuild the MSI from the existing payload.

Output: `artifacts/HomeBuh-<version>-x64.msi`. Installation supports `/qn` and public MSI properties: `TRANSPORT`, `SERVER_HOST`, `SERVER_PORT`, `WEB_PORT`, `ADMIN_USER`, `ADMIN_PASSWORD`, `ADDLOCAL`, `REMOVE_DATA`.

## CI and releases

- **CI** (`.github/workflows/ci.yml`) — on pushes to `main`, `v*` tags, pull requests, and manual runs: solution build and unit tests on `windows-latest`, plus web client lint/typecheck/test/build on `ubuntu-latest`.
- **Release** (`.github/workflows/release.yml`) — publishes a release on `v3.0.1`-style tags or manually via Actions → Release → Run workflow (`version` input). It builds the Web UI Docker image and the MSI, generates `SHA256SUMS.txt`, and creates a GitHub Release with those assets.

Manual release:

```powershell
git tag v3.0.1
git push origin v3.0.1
```

## Documentation

- [Product page on the website](https://saraff-9eb1047a4beb4cef8506b29ba325bd5a.github.io/hb/en/) — overview, features, installation, FAQ and limitations (English).
- [User guide](docs/USER-GUIDE.en.md) — installation, desktop and web client workflows, administration, backup and troubleshooting ([Русская версия](docs/USER-GUIDE.md)).
- [`docs/PROJECT-OVERVIEW.md`](docs/PROJECT-OVERVIEW.md) — project overview and migration notes (Russian).
- [`docs/adr/`](docs/adr) — architecture decision records (ADR-0001 … ADR-0037).
- [`docs/plans/`](docs/plans) — feature and installer implementation plans.
- [`src/HB.Web/README.md`](src/HB.Web/README.md) — web client guide.

## License

Licensed under the GNU General Public License v3.0 — see [`license.txt`](license.txt).
