IF OBJECT_ID(N'dbo.Acl', N'U') IS NOT NULL
    DROP TABLE dbo.Acl;

IF OBJECT_ID(N'dbo.GroupMemberships', N'U') IS NOT NULL
    DROP TABLE dbo.GroupMemberships;

IF OBJECT_ID(N'dbo.Tablespaces', N'U') IS NOT NULL
    DROP TABLE dbo.Tablespaces;

IF OBJECT_ID(N'dbo.Subjects', N'U') IS NOT NULL
    DROP TABLE dbo.Subjects;

CREATE TABLE dbo.Subjects
(
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Subjects PRIMARY KEY,
    Name nvarchar(128) NOT NULL CONSTRAINT UQ_Subjects_Name UNIQUE,
    Type tinyint NOT NULL,
    Description nvarchar(256) NULL,
    PasswordHash nvarchar(1024) NULL
);

CREATE TABLE dbo.Tablespaces
(
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Tablespaces PRIMARY KEY,
    Name nvarchar(128) NOT NULL CONSTRAINT UQ_Tablespaces_Name UNIQUE,
    ConnectionString nvarchar(512) NULL
);

CREATE TABLE dbo.GroupMemberships
(
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_GroupMemberships PRIMARY KEY,
    GroupId int NOT NULL,
    SubjectId int NOT NULL,
    CONSTRAINT FK_GroupMemberships_Group FOREIGN KEY (GroupId) REFERENCES dbo.Subjects (Id),
    CONSTRAINT FK_GroupMemberships_Subject FOREIGN KEY (SubjectId) REFERENCES dbo.Subjects (Id),
    CONSTRAINT UQ_GroupMemberships_Group_Subject UNIQUE (GroupId, SubjectId)
);

CREATE TABLE dbo.Acl
(
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Acl PRIMARY KEY,
    SubjectId int NOT NULL,
    ObjectId int NOT NULL,
    Permissions int NOT NULL,
    CONSTRAINT FK_Acl_Subject FOREIGN KEY (SubjectId) REFERENCES dbo.Subjects (Id) ON DELETE CASCADE,
    CONSTRAINT FK_Acl_Tablespace FOREIGN KEY (ObjectId) REFERENCES dbo.Tablespaces (Id) ON DELETE CASCADE,
    CONSTRAINT UQ_Acl_Subject_Object UNIQUE (SubjectId, ObjectId)
);
