# HomeBuh HB 3.0 — User Guide

[Русская версия](USER-GUIDE.md) | [Project README](../README.en.md) | [Product page](https://saraff-9eb1047a4beb4cef8506b29ba325bd5a.github.io/hb/en/)

This guide covers installation, setup and everyday use of HomeBuh HB 3.0 in the
desktop client (WinForms) and the web client, as well as administration tasks.
Building from source, architecture and maintenance details are covered in the
[README](../README.en.md) and [PROJECT-OVERVIEW.md](PROJECT-OVERVIEW.md).

![HomeBuh HB desktop client main window](images/hb.en.png)

## Contents

1. Overview
2. Installation and first launch
3. Desktop client: interface and navigation
4. Operations in the desktop client
5. Catalogs and branch properties
6. Reports, OLAP and balances
7. Currencies and exchange rates
8. Administration in the desktop client
9. Web client
10. Maintenance, backup and migration
11. Troubleshooting
12. Useful links

## 1. Overview

**HomeBuh HB** is a personal accounting system: accounts and items, income and
expenses, currency operations, deposits, liabilities, reports and OLAP
analytics, multi-currency accounting with Bank of Russia and National Bank of
Belarus rates, and multi-user access with roles and ACL.

Data is stored in Microsoft SQL Server Express LocalDB databases. Two clients
work with the same data:

| Client | Capabilities |
|---|---|
| **Desktop** `HB.Client.Tree` (WinForms) | Full client: navigation tree, all operation kinds, catalogs and branch properties, currency providers, base currency, reports, OLAP in Microsoft Excel, balances, administration, themes, language selection |
| **Web client** `HB.Web` (React, Docker) | Thin client for the HTTP API: sign-in, tablespace selection, expenses, income, currency operations, deposits, liabilities, reports, OLAP (CSV), balances, administration for the `root` role, password change, themes, instant language switching |

A **tablespace** is a separate working database (default `primary`). In the
desktop client all available tablespaces are shown in the tree; in the web
client one is selected after sign-in and switched from the header.

Notation: "context menu → Command" means right-click a node or row and choose
the command from the menu.

## 2. Installation and first launch

### 2.1. Requirements

- Windows 10/11 x64;
- SQL Server Express LocalDB (for local mode and the server service);
- Docker for the Web UI component;
- desktop Microsoft Excel to open OLAP reports from the desktop client;
- the .NET runtime is not required separately: the MSI contains self-contained
  component builds.

### 2.2. Installing from the MSI

1. Download `HomeBuh-<version>-x64.msi` from the
   [latest release](https://github.com/saraff-9EB1047A4BEB4cef8506B29BA325BD5A/Saraff.HB/releases/latest).
2. Run the installer and specify the options:
   - **Components**: Client, Server, Web UI.
   - **Transport**: `inproc` (local, default) or `http` (through the server
     service).
   - **Server and ports**: `SERVER_HOST` (default `localhost`), `SERVER_PORT`
     (default 5000), `WEB_PORT` (default 8080).
   - **Administrator**: `ADMIN_USER` (default `admin`) and `ADMIN_PASSWORD`.
     The account is created during database initialization; remember the
     password — it is never stored in plain text.
3. After installation, launch **HomeBuh 3.0** from the Start menu or the
   desktop.
4. Sign in with the created administrator account.

Important notes:

- the `http` transport on `localhost` requires the Server component;
- for a non-loopback address the server listens on `0.0.0.0`, and the
  installer adds the `HomeBuh Server (HTTP)` and `HB 3.0 Web UI` firewall
  rules;
- the Web UI component requires a running Docker. If Docker is unavailable,
  the installer copies the files and shows a warning — run `Web\start-web.cmd`
  manually later;
- with the `inproc` transport the installer creates and initializes the
  database only for the installing Windows user. Another user on the same
  computer must run the following once from their own account (no
  administrator rights required):

  ```powershell
  & "C:\Program Files\SARAFF\HB 3.0\Tools\HB.Setup.exe" init `
    --data-root "$env:ProgramData\SARAFF\HB 3.0\Data" `
    --admin <name> --password <password> --tablespace primary
  ```

  `init` is idempotent: a repeated run does not recreate existing tables, and
  the password is only required on first initialization.

Silent installation:

```powershell
msiexec /i HomeBuh-<version>-x64.msi /qn `
  ADDLOCAL=Client,Server,WebUI `
  TRANSPORT=http SERVER_HOST=localhost SERVER_PORT=5000 WEB_PORT=8080 `
  ADMIN_USER=admin ADMIN_PASSWORD=<password>
```

Public MSI properties: `TRANSPORT`, `SERVER_HOST`, `SERVER_PORT`, `WEB_PORT`,
`ADMIN_USER`, `ADMIN_PASSWORD`, `ADDLOCAL`, `REMOVE_DATA`.

### 2.3. Where data and settings are stored

| Path | Purpose |
|---|---|
| `%ProgramData%\SARAFF\HB 3.0\installation.json` | Installation configuration: transport, addresses, ports, database settings |
| `%ProgramData%\SARAFF\HB 3.0\Data\Users\<SID>` | LocalDB databases of the local (in-proc) client for a Windows user |
| `%ProgramData%\SARAFF\HB 3.0\Data\Service` | Server service data (the `(localdb)\HomeBuhServer` instance) |
| `%ProgramData%\SARAFF\HB 3.0\logs` | Server logs |
| `%APPDATA%\SARAFF\HB 3.0\ui-settings.json` | Desktop client theme and language |
| `%LOCALAPPDATA%\SARAFF\HB 3.0\logs` | Desktop client error log (`errors-YYYYMMDD.log`) |
| `C:\Program Files\SARAFF\HB 3.0\Web` | Web UI files: `docker-compose.yml`, `start-web.cmd`, `stop-web.cmd` |

Desktop client settings precedence: command-line options →
`installation.json` → defaults. The configuration file can be overridden with
the `HB_INSTALLATION_CONFIG` environment variable or the `--config` option.

**Upgrade.** Install a newer (or the same) MSI version over the installed one
— configuration and the `Jwt:Key` are preserved.

**Uninstall.** "Settings → Apps → Installed apps → HomeBuh". Data under
`%ProgramData%\SARAFF\HB 3.0` is kept by default; pass `REMOVE_DATA=1` on
uninstall to remove it.

### 2.4. First sign-in

- **Desktop client.** Launch HomeBuh 3.0, enter the user name and password in
  the sign-in dialog, and click **Sign in**. If the credentials are invalid,
  a sign-in error is shown.
- **Web client.** Open `http://localhost:8080` (or your `WEB_PORT`; for a
  manually started Docker container — the address from `-p`). Sign in; if the
  user has several tablespaces, the **Select tablespace** screen appears.

## 3. Desktop client: interface and navigation

### 3.1. Main window and menus

- **File → Change password…** — change your own password: current password,
  new password and confirmation. On success the message "Password changed." is
  shown, and the client continues with the new password.
- **View → Theme** — System, Light, Dark. Applied immediately and saved to
  `ui-settings.json`.
- **View → Language** — System, Русский, English. The choice is saved
  immediately but applied after the client restarts (a notification is shown:
  "The interface language will change after restarting the application.").
- The workspace is docking-based: tabs can be moved, docked, grouped and
  closed, and extra windows can be opened (floating or docked). The "Tree" tab
  cannot be closed.

### 3.2. Navigation tree

The tree has three columns: **Name**, **Value**, **Note**.

- A left click on a node with children expands or collapses it.
- A double click on a leaf performs its default action; for an OLAP report it
  opens the report in Microsoft Excel.
- Hovering the pointer shows a tooltip with the node's name, value and note.
- The context menu contains the node commands (add, edit, delete, properties,
  period, etc.), followed by **Copy full path** and **Open in new window**
  (opens the branch or node in a separate tab).

Tree structure:

```text
HomeBuh — <user>
├── Tablespaces
│   └── <tablespace name>                      (primary by default)
│       ├── Expenses
│       ├── Income
│       ├── Currency operations
│       ├── Deposits
│       ├── Liabilities
│       ├── Reports
│       ├── OLAP Reports
│       └── Balances
├── Administration                             (root role only)
│   ├── Users
│   ├── Groups
│   ├── Tablespaces
│   ├── Access rights (ACL)
│   ├── Currency providers
│   └── Base currency
└── Currencies
    └── <rate providers and selected currencies>
```

On startup the client automatically expands the "Tablespaces" branch down to
the branch list and the "Balances" branch.

### 3.3. Operation branches

- **Expenses**, **Currency operations**, **Deposits**, **Liabilities** are
  grouped by month (`YYYY-MM`) → day (`YYYY-MM-DD`) → operations.
- **Income** is grouped by month → operations (no day level).
- Months older than the last 12 are grouped by year (`YYYY`).
- The "Value" column shows the amount with its currency code; "Note" shows
  supplementary information (for example, the expense category of an expense
  operation).

If a warning like "…the tree was not refreshed" appears after saving or
deleting an operation, run "Refresh" from the branch context menu.

## 4. Operations in the desktop client

Common rules for all operation forms:

- **Save** — saves the operation and closes the form.
- **More** (Save and add more) — saves the operation and keeps the form open
  for the next one (in the expense form the amount is cleared and focus moves
  to the name field).
- **Cancel** — closes the form without saving.
- **Create** buttons next to fields add missing catalog entries (group, item,
  currency, deposit, counterparty) directly from the form.
- Names cannot be empty and cannot start with a dot.

### 4.1. Expenses

Adding: context menu on the "Expenses" branch, month or day → **Add expense**.
The date is prefilled from the selected node: the day's date for a day, the
last day of the month for a month, and today's date for the branch. The
"Expenses" branch also offers **Add expense group** and **Properties**.

Fields of the "Add expense" form:

| Field | Description |
|---|---|
| **Date** | Operation date |
| **Expense category** | Expense group; "Create" adds a group, "Find…" searches expense categories by name |
| **Expense name** | Expense item; "Create" adds an item, "Find…" opens item search by groups |
| **Expenses** | Amount (up to 4 decimal places) or a simple arithmetic expression: `123*2`, `12+56-5`, parentheses, division; supports `+`, `-`, `*`, `/` |
| **Currency** | Operation currency; "Create" adds a currency (name and a three-letter code, e.g. `BYN`) |

To edit or delete an operation: context menu on the operation → "Edit
expense…" or "Delete expense…" (with confirmation).

### 4.2. Income

Adding: context menu on the "Income" branch or on a month → **Add income…**.

Form fields: **Date**; **Income name** (income item, "Create" button);
**Amount** (a number or a simple arithmetic expression: `123*2`, `12+56-5`,
parentheses, division; supports `+`, `-`, `*`, `/`); **Currency** ("Create"
button). Buttons: "Save", "More", "Cancel".

Income has no day level: operations inside a month are shown directly.

### 4.3. Currency operations

Adding: context menu on the "Currency operations" branch, month or day → **Add
currency operation…**.

Form fields:

- **Date**;
- **Operation type**: Purchase, Sale, Conversion, Denomination;
- **Give** — currency/account and the amount to give ("Create" adds a
  currency);
- **Receive** — currency/account and the amount to receive ("Create" adds a
  currency).

A hint below the fields explains what is missing for the selected operation
type:

- the base currency is not configured in the tablespace;
- base currency accounts `1.x` are required (for purchase/sale — with the
  expected codes; for denomination — two `1.x` accounts with different codes:
  the old and the new one);
- two different currencies must be selected (for conversion);
- both amounts must be positive (up to 4 decimal places; a simple arithmetic
  expression is allowed: `123*2`, `12+56-5`, parentheses, division; supports
  `+`, `-`, `*`, `/`).

To edit or delete: context menu on the operation → "Edit currency
operation…" / "Delete currency operation…".

### 4.4. Deposits

Adding: context menu on the "Deposits" branch, month or day → **Add deposit
operation…**.

Form fields: **Date**; **Deposit** ("Create" adds a deposit); **Operation
kind** — Top-up, Withdrawal, Interest accrual; **Amount** (a number or a
simple arithmetic expression: `123*2`, `12+56-5`, parentheses, division;
supports `+`, `-`, `*`, `/`); **Currency** ("Create" button). Buttons: "Save",
"More", "Cancel".

To edit or delete: "Edit deposit operation…" / "Delete deposit operation…".

### 4.5. Liabilities

Adding: context menu on the "Liabilities" branch, month or day → **Add
liability operation…**.

Form fields: **Date**; **Operation** — Receivable, Receivable repayment,
Payable, Payable repayment; **Counterparty** (debtor or creditor; "Create"
button); **Amount** (a number or a simple arithmetic expression: `123*2`,
`12+56-5`, parentheses, division; supports `+`, `-`, `*`, `/`); **Currency**
("Create" button).

If an old record being edited does not specify counterparty or currency
accounts, the form shows a hint and asks you to select the missing values.

To edit or delete: "Edit liability operation…" / "Delete liability
operation…".

## 5. Catalogs and branch properties

For the "Expenses", "Income", "Currency operations", "Deposits" and
"Liabilities" branches, the context menu contains **Properties**: it opens a
separate tab with the branch catalog tree. Changes take effect immediately
after the command and its confirmation.

### 5.1. Expenses

- On the catalog root: **Add group…**, **Refresh**.
- On an expense kind group (`20.*`): **Add item…**, **Rename…**, **Hide** (or
  **Show** for a hidden one), **Delete…**, **Refresh**. The root account `20`
  and groups with other codes do not allow adding items.
- On an item: **Rename…**, **Move to group…**, **Merge…**, **Hide**/**Show**,
  **Delete…**.
- Items without a group are collected under "(no group)"; they can be renamed,
  moved to a group, hidden, merged or deleted.

The **Move item** dialog shows the item, its current group and the destination
group. Only expense kind groups `20.*` are available as destinations; an item
from another group can be moved into such a group. The **Merge expense names** dialog shows the source and destination
items; after confirmation, all transactions of the source item are moved to
the destination item and the source item is deleted.

### 5.2. Income

- On the root: **Add income…**, **Refresh**.
- On an income item: **Rename…**, Show/Hide when available, **Delete…**.

### 5.3. Currency operations

- On the root: **Add currency…**, **Refresh**.
- On a currency: **Edit…** (name and currency code), Hide/Show, **Delete…**.
  Base currency accounts `1.x` cannot be deleted — only edited and hidden.

A currency code is three letters (e.g. `BYN`) and cannot match the code of
the active base currency.

### 5.4. Deposits

- On the root: **Add deposit…**, **Refresh**.
- On a deposit: **Rename…**, Hide/Show, **Delete…**.

### 5.5. Liabilities

The catalog is split into **Debtors** (receivables) and **Creditors**
(payables).

- On a node: **Add counterparty…**, **Refresh**.
- On a counterparty: **Rename…**, Hide/Show, **Delete…**.

## 6. Reports, OLAP and balances

### 6.1. Reports

The **Reports** branch shows the selected period in the "Value" column
(current month by default). Context menu:

- **Period…** — the "Report period" dialog: choose a preset (today,
  yesterday, day before yesterday, current/previous/month before last,
  quarter, year) or "Custom period" with **From** and **To** dates;
- **Refresh**.

A report is a hierarchical tree: groups expand, and the "Value" column shows
the sum in `N2` format for nodes that have one. The set of reports depends on
the period and the tablespace data.

### 6.2. OLAP Reports

The **OLAP Reports** branch shows the period and the current detail level in
the "Value" column. Context menu:

- **Period…** — period selection as in reports;
- **Detail level** — "by years", "by quarters" or "by months";
- **Refresh**.

Each OLAP report is a separate node. A double click on a report or the
**Open in Excel** context command builds a Microsoft Excel workbook and opens
it in desktop Excel (the workbook contains a data sheet, a pivot table and a
chart). Desktop Microsoft Excel must be installed.

### 6.3. Balances

The **Balances** branch contains balances by currency account: the node name
is the currency code, the value is the amount, and the note is "balance". The
active base currency is shown first. Balances are calculated as
`Σ credit − Σ debit` over currency accounts.

## 7. Currencies and exchange rates

The **Currencies** branch in the tree root shows enabled rate providers (for
example, the Bank of Russia and the National Bank of Belarus) and the selected
currencies:

- the node name is `CODE — Name`, the value is the rate, and the note is
  "per N unit(s), date";
- if a provider is unavailable (no internet or service error), an error
  message is shown instead of the list; use "Refresh" to retry.

Providers and currencies are managed in **Administration → Currency
providers** (see section 8.5).

## 8. Administration in the desktop client

The **Administration** branch is visible only to users with the `root` role
(membership in the `root` group). If it is unavailable, the message
"Administration is unavailable" is shown.

### 8.1. Users

- **Create user** — prompts for a name and password.
- On a user: **Add to group…** (including the `root` group), **Reset
  password**, **Delete…** (with confirmation), **Refresh**.
- The "Value" column shows the user's roles (the groups the user belongs to).

### 8.2. Groups

- **Create group** — prompts for a group name.
- On a group: **Add member…** (a user or another group), **Delete…**,
  **Refresh**.
- Child nodes of a group are its members; a member offers **Remove from
  group** (with confirmation). Nested groups are allowed; cycles are
  forbidden.

### 8.3. Tablespaces

- **Create tablespace** — prompts for a name; a separate LocalDB database,
  catalog entry and permissions are created.
- On a tablespace: **Delete…**. Deletion is irreversible: the catalog entry,
  ACL permissions and the physical database are removed.
- Tablespace nodes under the main "Tablespaces" branch also allow deleting a
  tablespace (for the `root` role).

### 8.4. Access rights (ACL)

- **Grant access…** — the "Access rights" dialog: choose a subject (user or
  group) and a tablespace, then click "Grant access".
- An ACL entry is shown as `Subject → Tablespace` with the value "allowed";
  the entry offers **Revoke access** (with confirmation).
- ACL is grant-only: access is either granted or absent.

### 8.5. Currency providers

- The **Providers** node contains rate providers. On a provider: **Disable**
  or **Enable**, **Enable all**, **Disable all**, **Refresh**.
- Child nodes are the provider's currencies; each offers **Enable**/**Disable**
  and **Refresh**.

### 8.6. Base currency

The branch shows the base currency subaccounts `1.x` and the active code. The
**Set new base currency** command creates a new subaccount `1.N`: first it
prompts for the subaccount code (must start with `1.`, e.g. `1.3`), then for
the three-letter currency code (e.g. `BYN`).

## 9. Web client

### 9.1. Access and startup

The web client is shipped as the `hb-web:3.0` Docker image (nginx, port 8080)
and talks to the `HB.Server` HTTP API. After installing the Web UI component,
use the scripts in `C:\Program Files\SARAFF\HB 3.0\Web`:

- `start-web.cmd` — loads the image and starts the container via
  `docker compose up -d`;
- `stop-web.cmd` — stops the container.

Manual start:

```powershell
docker build -t hb-web:3.0 src\HB.Web
docker run --rm -p 8080:8080 -e HB_API_BASE_URL=http://localhost:5000 hb-web:3.0
```

If `HB_API_BASE_URL` is empty and `HB_API_UPSTREAM` is set, nginx proxies
`/api/` to the given server, so the web client works from any host without
CORS:

```powershell
docker run --rm -p 8080:8080 -e HB_API_UPSTREAM=http://host.docker.internal:5000 hb-web:3.0
```

For direct cross-origin requests the frontend origin must be allowed on the
server (`Cors:AllowedOrigins` or `Cors:AllowAnyOrigin=true`).

### 9.2. Sign-in and tablespace selection

1. Open the web client address (default `http://localhost:8080`).
2. Enter **User** and **Password** and click **Sign in**.
3. If the user has several tablespaces, select a **Tablespace** and click
   **Sign in** — the main page of the selected tablespace opens. The **Sign
   out** button returns to the sign-in screen.

Session: the access token is kept in page memory and the refresh token in
browser `sessionStorage`. A new tab requires signing in again. When the
session expires, the message "The session has expired. Please sign in again."
is shown.

### 9.3. Header and navigation

- On the left: the "HomeBuh" title and version tag, followed by the menu:
  the **Ledger** group (Expenses, Income, Currency, Deposits, Liabilities),
  **Administration** (for the `root` role only), and the **Analytics** group
  (Reports, OLAP, Balances). On narrow screens the menu opens via the
  "Navigation" button.
- On the right of the header: the **tablespace** selector, the **language**
  switcher (Русский/English — applied instantly), the **theme** selector
  (System, Light, Dark), and the user menu: **Change password…** and **Sign
  out**.

### 9.4. Expenses and Income

The **Expenses** and **Income** pages share the same layout: a period
selector, a date tree on the left (on narrow screens — a day picker button and
a drawer), an operations table and totals.

- **Period selector** — the "Period presets" button with presets (Current
  month, Previous month, Current quarter, Previous quarter, Current year,
  Previous year, All time, Custom period) and a date range picker.
- **Date tree** — "All days in period" or a specific day; the selected day
  filters the table ("Entries for <date>").
- **Add expense / Add income** — opens the form:
  - expense: **Date**, **Expense category**, **Expense name**, **Expenses**,
    **Currency**; if the category has no items yet, type the new item name —
    it is created automatically;
  - income: **Date**, **Income item** (selected from existing income items),
    **Amount**, **Currency**.
- Form buttons: **Save**, **Save and add more** (when adding only), **Cancel**.
- In all operation forms (expenses, income, currency, deposits, liabilities)
  amount fields accept a number or a simple arithmetic expression (`123*2`,
  `12+56-5`, parentheses, division; supports `+`, `-`, `*`, `/`).
- The table row **Actions** menu (⋯): **Edit** and **Delete** (with
  confirmation).

### 9.5. Currency

The **Currency** page shows the list of currency operations for the period
with a date tree and totals, like the Expenses and Income pages. Currency
balances live on the separate **Balances** page (section 9.9).

The **New currency operation** button opens the form:

- **Date**, **Operation kind** (Purchase, Sale, Conversion, Denomination);
- **Give** — currency account and **Amount given**;
- **Receive** — currency account and **Amount received**.

The available accounts depend on the operation kind: purchase and sale use
the active base currency, conversion uses two different foreign currencies,
and denomination uses `1.x` accounts with different codes. If the data is not
configured, the form shows an informational message (for example, "A base
currency must be configured before buying or selling currency." or
"Denomination requires 1.x accounts with different currency codes"). Form
buttons: **Save**, **Save and add more** (when adding only), **Cancel**.
Editing and deleting are available from the row **Actions** menu (⋯).

### 9.6. Deposits and Liabilities

The **Deposits** and **Liabilities** pages share the same layout: period,
date tree, operations table, totals and an add button.

- **Deposits**: the **Add deposit operation** form — **Date**, **Deposit**,
  **Operation kind** (Transferred to deposits, Withdrawn from deposits,
  Deposit interest), **Amount**, **Currency**. If there are no deposits in the
  tablespace, the form says so.
- **Liabilities**: the **Add liability operation** form — **Date**,
  **Operation kind** (receivable/payable formation or repayment),
  **Counterparty**, **Amount**, **Currency**. The counterparty list depends
  on the operation kind; when editing, the operation kind is fixed.

Form buttons: **Save**, **Save and add more** (when adding only), **Cancel**.
Editing and deleting are available from the row **Actions** menu (⋯).

### 9.7. Reports

The **Reports** page shows a period selector (current month by default) and a
hierarchical report tree with sums. Nodes are loaded from the server as they
are expanded; if there is no data for the period, "No data for the selected
period" is shown.

### 9.8. OLAP

The **OLAP** page contains a period selector, a report selector, a **Download
CSV** button and a row counter after the report is built. Pivot tables and
charts are not rendered in the web client: the result is a CSV file with the
selected report for the period.

### 9.9. Balances

The **Balances** page shows a table of currency balances (currency and amount)
and a **Refresh** button.

### 9.10. Administration

The **Administration** section is available to the `root` role only and
contains the tabs:

- **Users** — user list, **Create user** (name and password), **Reset
  password** (new password) and **Delete** (with confirmation);
- **Groups** — groups table with creation and deletion, plus the **Group
  memberships** section: choose a group and a subject, click **Add to group**,
  and use the membership table with its delete button;
- **Tablespaces** — list, **Create tablespace** and **Delete** (warning: the
  physical database and access rights will be permanently deleted);
- **Access rights (ACL)** — entries "Subject — Tablespace — Permissions" with
  **Grant access** and **Revoke access** buttons.

### 9.11. Web client vs desktop client

| Capability | Desktop client | Web client |
|---|---|---|
| Navigation | Three-column tree, docking, separate windows | Section menu, pages |
| Switching tablespaces | All tablespaces shown in the tree at once | Selector in the header (one active) |
| Catalogs (groups, items, currencies, deposits, counterparties) | Full management in "Properties" | None (except creating a new expense item from the form) |
| Currency providers, base currency | Available | Not available |
| OLAP | Opens in Microsoft Excel | CSV download |
| Reports | Tree for a period | Tree for a period |
| Language | Applied after restart | Applied instantly |
| Session | Windows/LocalDB session | Tokens: sign in per tab |

## 10. Maintenance, backup and migration

### 10.1. Verifying the installation

The `HB.Setup.exe` utility (`C:\Program Files\SARAFF\HB 3.0\Tools`) can verify
the local database:

```powershell
$sid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
& "C:\Program Files\SARAFF\HB 3.0\Tools\HB.Setup.exe" verify `
  --data-dir "$env:ProgramData\SARAFF\HB 3.0\Data\Users\$sid"
```

Other commands: `init`, `init-tablespace`, `configure`, `configure-server`,
`configure-web`, `prepare`, `web-deploy`, `firewall-add`, `firewall-remove`,
`configure-backup`, `backup`, `verify-backup`, `restore`, `service-init`,
`service-cleanup`. `HB.Setup.exe --help` prints the full option list.

### 10.2. Backup

Backup is configured in the setup wizard ("Backup directory", time and number
of archives) or with the command:

```powershell
& "C:\Program Files\SARAFF\HB 3.0\Tools\HB.Setup.exe" configure-backup `
  --installation-json "$env:ProgramData\SARAFF\HB 3.0\installation.json" `
  --server-config "C:\Program Files\SARAFF\HB 3.0\Server\appsettings.Production.json" `
  --backup-dir "D:\Backups\SARAFF\HB 3.0" --daily-time 02:00 --keep 14
```

- The backup directory is required for scheduling, must be outside
  `%ProgramData%\SARAFF\HB 3.0` (another drive, external media or a network
  share) and writable. Leaving the "Backup directory" field empty in the setup
  wizard keeps backup unconfigured. ACLs are configured by the wizard or
  `configure-backup`: Administrators/SYSTEM full control, `NETWORK SERVICE`
  modify on the root directory (service archives and safety backups); user
  archives are stored in `users\<SID>`, where `Users` may create its own folder
  and gets full control only over that folder.
- The **HBSvc** service runs a consistent `BACKUP DATABASE` backup of the
  `HB_*` databases on the `HomeBuhServer` instance daily at the configured
  time (02:00 by default), stores `HB-backup-service-<yyyyMMdd-HHmmss>.zip`
  and keeps the latest `keep` archives (14 by default). A missed backup runs
  when the service starts. Manual run: `POST /api/admin/backup` (role `root`;
  returns `202 Accepted` and runs the backup in the background, a repeated call
  returns `409`, status is `GET /api/admin/backup`, archive list is
  `GET /api/admin/backups`) or `HB.Setup backup --scope service` as
  administrator.
- The local (in-proc) client creates at most one user archive per day
  `users\<SID>\HB-backup-user-<SID>-<...>.zip` for the current Windows user at
  startup. Manual run: `HB.Setup backup --scope user` (no administrator
  rights). Each user's database is backed up when that user signs in or runs
  the command.
- The archive contains `.bak` files, `installation.json`,
  `appsettings.Production.json` (without `Jwt:Key` and other secrets unless
  `--include-secrets` is passed) and `manifest.json` with SHA-256 checksums.
  `Temp` is never backed up; `logs` only with `--include-logs`.
- Verify an archive: `HB.Setup verify-backup --archive <zip> [--instance <name>]`.
- Restore only while the client is closed / the service is stopped (for
  `service`, `HB.Setup` stops and restarts `HBSvc` automatically):

```powershell
HB.Setup restore --archive "D:\Backups\SARAFF\HB 3.0\HB-backup-service-....zip" --scope service
HB.Setup restore --archive "D:\Backups\SARAFF\HB 3.0\users\<SID>\HB-backup-user-<SID>-....zip" --scope user
```

  Checksums and `RESTORE VERIFYONLY` are verified first, then a safety archive
  `HB-backup-pre-restore-...` is created. The archive must match the requested
  `--scope`, and database names in the manifest must start with `HB_`. For
  `--scope service`, `installation.json` is restored from the archive (the old
  one is kept as `installation.json.pre-restore-<ts>`) by the administrator;
  a user restore does not overwrite the shared `installation.json`. The server
  `appsettings.Production.json` and `Jwt:Key` are not overwritten.
- Settings are stored in `%ProgramData%\SARAFF\HB 3.0\installation.json`
  (`backup`: `enabled`, `directory`, `dailyTime`, `keep`, `includeSecrets`,
  `includeLogs`) and in `appsettings.Production.json` (`Backup`).

Emergency manual method (when built-in backup is not configured): stop the
**HBSvc** service and the client, stop LocalDB cleanly (`sqllocaldb stop
MSSQLLocalDB` as the user), then copy `Data\Service` (or `Data\Users\<SID>`)
and `installation.json`. Copying live MDF/LDF files is unsafe.

### 10.3. Moving to another computer

Install the same HomeBuh HB version on the new computer, stop the service and
run `HB.Setup restore --archive <archive> --scope service` (or `--scope user`
with the client closed). Adjust paths/ports in `installation.json` if needed,
then restart the service or the client. `Jwt:Key` stays local to the new
machine — users may need to sign in again.

### 10.4. Migrating from HomeBuh 2.0

The `HB.Import` utility migrates data from MS Access (`.mdb`) databases to
LocalDB: users, groups, memberships, accounts, transactions, deposit profits
and tablespace registration.

- MD5 passwords are not migrated: after migration every user needs a new
  password (the administrator resets it in "Administration → Users → Reset
  password").
- ACL (access rights) is not imported — grant access again in "Administration
  → Access rights (ACL)".
- Options: `--system`, `--work`, `--work-name`, `--work-catalog`,
  `--system-db`, `--data-dir` (see the HB.Import section in
  [PROJECT-OVERVIEW.md](PROJECT-OVERVIEW.md)).

## 11. Troubleshooting

| Symptom | Cause and action |
|---|---|
| "Sign in error" | Check the user name and password. After migration from 2.0 the password must be reset |
| No tablespaces / empty tree | For inproc: the database has not been created for this Windows user yet — run `HB.Setup init` under that user (section 2.2). Check `installation.json` |
| No "Administration" branch | The user is not a member of the `root` group; add the user to the group from a root user |
| "Administration is unavailable" | No available session/permissions; check the database connection and the `root` role |
| Exchange rates are not loaded | No internet access or the provider service is unavailable; make sure the provider is enabled in "Administration → Currency providers" |
| OLAP does not open in Excel | Desktop Microsoft Excel is not installed |
| Initialization error during installation | SQL Server Express LocalDB is not installed; install LocalDB and retry the installation |
| Web UI did not start after installation | Docker is not running or unavailable; run `Web\start-web.cmd` manually |
| Web client cannot see the API | Check `HB_API_BASE_URL`/`HB_API_UPSTREAM`, the availability of `HB.Server` and CORS (`Cors:AllowedOrigins` / `Cors:AllowAnyOrigin`) |
| "The session has expired. Please sign in again." | The refresh token expired or the user/password changed; sign in again |
| Error in the desktop client | Details are in `%LOCALAPPDATA%\SARAFF\HB 3.0\logs\errors-YYYYMMDD.log`; the path is also shown in the error dialog |

## 12. Useful links

- [Product page on the website (English)](https://saraff-9eb1047a4beb4cef8506b29ba325bd5a.github.io/hb/en/)
- [Страница продукта на сайте (русский)](https://saraff-9eb1047a4beb4cef8506b29ba325bd5a.github.io/hb/)
- [Project README](../README.en.md)
- [Руководство пользователя (русский)](USER-GUIDE.md)
- [Project overview and migration notes](PROJECT-OVERVIEW.md)
- [Architecture decision records (ADR)](adr/)
- [Implementation plans](plans/)
- [Web client guide](../src/HB.Web/README.md)
- [GitHub Releases](https://github.com/saraff-9EB1047A4BEB4cef8506B29BA325BD5A/Saraff.HB/releases)
- [Report an issue](https://github.com/saraff-9EB1047A4BEB4cef8506B29BA325BD5A/Saraff.HB/issues)
