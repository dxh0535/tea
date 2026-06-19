-- Adds configurable treatment cycle options for member tea plan pages.

IF OBJECT_ID('dbo.TreatmentCycleSettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TreatmentCycleSettings (
        Id INT NOT NULL CONSTRAINT PK_TreatmentCycleSettings PRIMARY KEY,
        DefaultDays INT NOT NULL CONSTRAINT DF_TreatmentCycleSettings_DefaultDays DEFAULT 20,
        PromptText NVARCHAR(200) NOT NULL CONSTRAINT DF_TreatmentCycleSettings_PromptText DEFAULT N'客服将根据您的情况给您联系，调整调理周期。',
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_TreatmentCycleSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.TreatmentCycleSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.TreatmentCycleSettings', 'DefaultDays') IS NULL
BEGIN
    ALTER TABLE dbo.TreatmentCycleSettings
    ADD DefaultDays INT NOT NULL CONSTRAINT DF_TreatmentCycleSettings_DefaultDays DEFAULT 20;
END
GO

IF OBJECT_ID('dbo.TreatmentCycleSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.TreatmentCycleSettings', 'PromptText') IS NULL
BEGIN
    ALTER TABLE dbo.TreatmentCycleSettings
    ADD PromptText NVARCHAR(200) NOT NULL CONSTRAINT DF_TreatmentCycleSettings_PromptText DEFAULT N'客服将根据您的情况给您联系，调整调理周期。';
END
GO

IF OBJECT_ID('dbo.TreatmentCycleSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.TreatmentCycleSettings', 'UpdatedAt') IS NULL
BEGIN
    ALTER TABLE dbo.TreatmentCycleSettings
    ADD UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_TreatmentCycleSettings_UpdatedAt DEFAULT SYSUTCDATETIME();
END
GO

IF OBJECT_ID('dbo.TreatmentCycleOptions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TreatmentCycleOptions (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_TreatmentCycleOptions PRIMARY KEY,
        Days INT NOT NULL,
        Label NVARCHAR(50) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_TreatmentCycleOptions_SortOrder DEFAULT 1,
        Active BIT NOT NULL CONSTRAINT DF_TreatmentCycleOptions_Active DEFAULT 1,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_TreatmentCycleOptions_UpdatedAt DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.TreatmentCycleOptions', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.TreatmentCycleOptions', 'Days') IS NULL
BEGIN
    ALTER TABLE dbo.TreatmentCycleOptions
    ADD Days INT NOT NULL CONSTRAINT DF_TreatmentCycleOptions_Days DEFAULT 20;
END
GO

IF OBJECT_ID('dbo.TreatmentCycleOptions', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.TreatmentCycleOptions', 'Label') IS NULL
BEGIN
    ALTER TABLE dbo.TreatmentCycleOptions
    ADD Label NVARCHAR(50) NOT NULL CONSTRAINT DF_TreatmentCycleOptions_Label DEFAULT N'精准调理周期';
END
GO

IF OBJECT_ID('dbo.TreatmentCycleOptions', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.TreatmentCycleOptions', 'SortOrder') IS NULL
BEGIN
    ALTER TABLE dbo.TreatmentCycleOptions
    ADD SortOrder INT NOT NULL CONSTRAINT DF_TreatmentCycleOptions_SortOrder DEFAULT 1;
END
GO

IF OBJECT_ID('dbo.TreatmentCycleOptions', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.TreatmentCycleOptions', 'Active') IS NULL
BEGIN
    ALTER TABLE dbo.TreatmentCycleOptions
    ADD Active BIT NOT NULL CONSTRAINT DF_TreatmentCycleOptions_Active DEFAULT 1;
END
GO

IF OBJECT_ID('dbo.TreatmentCycleOptions', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.TreatmentCycleOptions', 'UpdatedAt') IS NULL
BEGIN
    ALTER TABLE dbo.TreatmentCycleOptions
    ADD UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_TreatmentCycleOptions_UpdatedAt DEFAULT SYSUTCDATETIME();
END
GO

IF OBJECT_ID('dbo.TreatmentCycleSettings', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.TreatmentCycleSettings WHERE Id = 1)
BEGIN
    INSERT INTO dbo.TreatmentCycleSettings (Id, DefaultDays, PromptText, UpdatedAt)
    VALUES (1, 20, N'客服将根据您的情况给您联系，调整调理周期。', SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.TreatmentCycleOptions', 'U') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM dbo.TreatmentCycleOptions WHERE Id = 'cycle-option-10')
        INSERT INTO dbo.TreatmentCycleOptions (Id, Days, Label, SortOrder, Active, UpdatedAt)
        VALUES ('cycle-option-10', 10, N'尝试体验装', 1, 1, SYSUTCDATETIME());

    IF NOT EXISTS (SELECT 1 FROM dbo.TreatmentCycleOptions WHERE Id = 'cycle-option-20')
        INSERT INTO dbo.TreatmentCycleOptions (Id, Days, Label, SortOrder, Active, UpdatedAt)
        VALUES ('cycle-option-20', 20, N'精准调理周期', 2, 1, SYSUTCDATETIME());

    IF NOT EXISTS (SELECT 1 FROM dbo.TreatmentCycleOptions WHERE Id = 'cycle-option-30')
        INSERT INTO dbo.TreatmentCycleOptions (Id, Days, Label, SortOrder, Active, UpdatedAt)
        VALUES ('cycle-option-30', 30, N'慢性调理大周期', 3, 1, SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.TreatmentCycleOptions', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.TreatmentCycleOptions') AND name = 'IX_TreatmentCycleOptions_Days')
BEGIN
    CREATE UNIQUE INDEX IX_TreatmentCycleOptions_Days ON dbo.TreatmentCycleOptions(Days);
END
GO

IF OBJECT_ID('dbo.TreatmentCycleOptions', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.TreatmentCycleOptions') AND name = 'IX_TreatmentCycleOptions_Active_SortOrder')
BEGIN
    CREATE INDEX IX_TreatmentCycleOptions_Active_SortOrder ON dbo.TreatmentCycleOptions(Active, SortOrder);
END
GO
