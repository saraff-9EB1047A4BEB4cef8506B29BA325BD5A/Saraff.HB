# ADR-0006: ETL из Access (.mdb → LocalDB)

- Статус: принято
- Дата: 2026-09-18

## Контекст

Перенос данных из legacy Access (`.mdb`) в новую схему LocalDB.

## Решения

### 1. Инструмент и провайдер чтения

Консольный проект `src/HB.Import` (`net8.0-windows`, т.к. OleDb — только Windows). Чтение через `System.Data.OleDb` с провайдером `Microsoft.ACE.OLEDB.12.0`. Legacy Jet 4.0 доступен как fallback. Запись — через linq2db (`HbDbConnection` + record-сущности).

### 2. Маппинг схемы

| Legacy (Access) | Новая (LocalDB) |
|---|---|
| `USERS` (`TYPE` 0/1, `PASSW` MD5) | `Subjects` (`Type`, `PasswordHash`) |
| `SYSAUTHS` (`GRANTEE_ID`, `PRIVILEGE_ID`) | `GroupMemberships` (`GroupId`=PRIVILEGE_ID, `SubjectId`=GRANTEE_ID) |
| `TABLESPACES` (`NAME`, `DATAFILE`) | `Tablespaces` (`Name`, `ConnectionString`) |
| `SYSACL` (`USER_ID`, `TABLESPACE_ID`, `PERMISSION`) | `Acl` (`SubjectId`, `ObjectId`, `Permissions`) |
| `accounts` (`name_`, `describe_`, `is_group`) | `Accounts` (`Code`=name_, `Name`=describe_, `Kind`) |
| `transactions_log` (`debit`, `credit` — коды) | `Transactions` (`DebitAccountId`/`CreditAccountId` — Id) |
| `profits_of_deposits` | `DepositProfits` (таблица добавлена в `template.sql`) |

Типы: `Double` (суммы/количество) → `decimal(18,4)`. Коды счетов в транзакциях резолвятся в новые `Id` через словарь `code → Id`.

### 3. Пароли

Legacy MD5 не переносится: `Subjects.PasswordHash = NULL`, выводится предупреждение; требуется сброс пароля администратором.

### 4. Проверка

ETL печатает сводку и повторно читает целевые БД для верификации количества записей. Результат на реальных данных: 346 счетов, 4099 транзакций (0 пропущено), 77 доходов по депозитам, 2 субъекта, 1 членство.
