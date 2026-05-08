IF OBJECT_ID(N'dbo.SchemaMigrations', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SchemaMigrations
    (
        Id NVARCHAR(120) NOT NULL CONSTRAINT PK_SchemaMigrations PRIMARY KEY,
        ScriptName NVARCHAR(260) NOT NULL,
        ScriptHash NVARCHAR(64) NOT NULL,
        AppliedAt DATETIME2 NOT NULL CONSTRAINT DF_SchemaMigrations_AppliedAt DEFAULT SYSUTCDATETIME()
    );
END
GO
