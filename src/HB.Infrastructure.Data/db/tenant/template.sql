IF OBJECT_ID(N'dbo.DepositProfits', N'U') IS NOT NULL
    DROP TABLE dbo.DepositProfits;

IF OBJECT_ID(N'dbo.Transactions', N'U') IS NOT NULL
    DROP TABLE dbo.Transactions;

IF OBJECT_ID(N'dbo.Accounts', N'U') IS NOT NULL
    DROP TABLE dbo.Accounts;

CREATE TABLE dbo.Accounts
(
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Accounts PRIMARY KEY,
    Code nvarchar(32) NOT NULL CONSTRAINT UQ_Accounts_Code UNIQUE,
    Name nvarchar(256) NOT NULL,
    Description nvarchar(256) NULL,
    Kind tinyint NOT NULL,
    ParentAccountId int NULL,
    Domain tinyint NOT NULL CONSTRAINT DF_Accounts_Domain DEFAULT 0,
    CurrencyCode nvarchar(8) NULL,
    CONSTRAINT FK_Accounts_Parent FOREIGN KEY (ParentAccountId) REFERENCES dbo.Accounts (Id)
);

CREATE TABLE dbo.Transactions
(
    Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Transactions PRIMARY KEY,
    Date datetime2 NOT NULL,
    DebitAccountId int NOT NULL,
    CreditAccountId int NOT NULL,
    Amount decimal(18,4) NOT NULL,
    Quantity decimal(18,4) NOT NULL,
    Comment nvarchar(256) NULL,
    OperationKind tinyint NOT NULL CONSTRAINT DF_Transactions_OperationKind DEFAULT 0,
    CounterpartyName nvarchar(256) NULL,
    CONSTRAINT FK_Transactions_Debit FOREIGN KEY (DebitAccountId) REFERENCES dbo.Accounts (Id),
    CONSTRAINT FK_Transactions_Credit FOREIGN KEY (CreditAccountId) REFERENCES dbo.Accounts (Id)
);

CREATE TABLE dbo.DepositProfits
(
    Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_DepositProfits PRIMARY KEY,
    Date datetime2 NOT NULL,
    DepositAccountId int NOT NULL,
    CurrencyAccountId int NOT NULL,
    Amount decimal(18,4) NOT NULL,
    CONSTRAINT FK_DepositProfits_Deposit FOREIGN KEY (DepositAccountId) REFERENCES dbo.Accounts (Id),
    CONSTRAINT FK_DepositProfits_Currency FOREIGN KEY (CurrencyAccountId) REFERENCES dbo.Accounts (Id)
);
