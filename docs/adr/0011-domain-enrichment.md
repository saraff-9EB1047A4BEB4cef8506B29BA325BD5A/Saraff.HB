# ADR-0011: Восстановление домена (иерархия счетов и типы операций)

- Статус: принято
- Дата: 2026-09-19

## Контекст

Ветки дерева Расходы/Доходы/Валютные операции/Депозиты/Обязательства требуют явной доменной классификации, отсутствовавшей в базовой модели `Accounts/Transactions`.

## Решения

### 1. Классификация счетов

- `AccountDomain { None, Currency, Expense, Profit, Deposit, Liability }` (`Account.Domain`).
- `Account.ParentAccountId` (self-FK) — иерархия «группа → статья» (для ветки Расходы: группа → наименование).

### 2. Типы операций

- `OperationKind { None, Purchase, Sale, DepositTopUp, DepositInterest, DepositWithdrawal, Payable, PayableRepayment, Receivable, ReceivableRepayment }` (`Transaction.OperationKind`).
- `Transaction.CounterpartyName` — контрагент/счёт/субъект для валютных/депозитных операций и обязательств.

### 3. Схема

`template.sql`: в `Accounts` добавлены `ParentAccountId int NULL` (FK) и `Domain tinyint NOT NULL DEFAULT 0`; в `Transactions` — `OperationKind tinyint NOT NULL DEFAULT 0` и `CounterpartyName nvarchar(256) NULL`. ETL и старые клиенты обратно совместимы (новые поля по умолчанию).

### 4. Отображение в дереве

- Расходы: месяц → группа (`ParentAccountId`) → дата → статья (сумма).
- Доходы: месяц → дата → статья.
- Валютные операции: месяц → дата → операция (иконка `Покупка/Продажа`; `Quantity` = сумма в валюте, `Amount` = внесено).
- Депозиты: месяц → дата → операция (иконка `Пополнение/Проценты/Снятие`, счёт — `CounterpartyName`).
- Обязательства: месяц → дата → операция (иконка `Кредиторская/Погашение/Дебиторская/Погашение`, субъект — `CounterpartyName`).

### 5. Команды

«Добавить группу расходов» (ветка Расходы) и «Добавить наименование расхода» (узел группы) — создают `Account` с `Domain=Expense`, `Kind=Group/Article`, `ParentAccountId`.

## Ограничения (дальнейшие этапы)

- Валютные операции используют соглашение `Quantity`=сумма в валюте, `Amount`=внесено; отдельные поля не введены.
- Контрагент/счёт/субъект — строка `CounterpartyName`, без справочника.
- Админ-ветка и провайдеры валют — как ранее, отложены.
