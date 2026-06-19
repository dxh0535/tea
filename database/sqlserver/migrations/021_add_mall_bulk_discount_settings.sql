-- Adds global bulk-purchase discount settings for the seasonal mall.

IF OBJECT_ID('dbo.MallBulkDiscountSettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MallBulkDiscountSettings (
        Id INT NOT NULL CONSTRAINT PK_MallBulkDiscountSettings PRIMARY KEY,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_MallBulkDiscountSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.MallBulkDiscountSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.MallBulkDiscountSettings', 'UpdatedAt') IS NULL
BEGIN
    ALTER TABLE dbo.MallBulkDiscountSettings
    ADD UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_MallBulkDiscountSettings_UpdatedAt DEFAULT SYSUTCDATETIME();
END
GO

IF OBJECT_ID('dbo.MallBulkDiscountOptions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MallBulkDiscountOptions (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_MallBulkDiscountOptions PRIMARY KEY,
        PackageSize INT NOT NULL,
        Label NVARCHAR(30) NOT NULL,
        DiscountRate DECIMAL(5, 2) NOT NULL CONSTRAINT DF_MallBulkDiscountOptions_DiscountRate DEFAULT 100,
        SortOrder INT NOT NULL CONSTRAINT DF_MallBulkDiscountOptions_SortOrder DEFAULT 1,
        Active BIT NOT NULL CONSTRAINT DF_MallBulkDiscountOptions_Active DEFAULT 1,
        Recommended BIT NOT NULL CONSTRAINT DF_MallBulkDiscountOptions_Recommended DEFAULT 0,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_MallBulkDiscountOptions_UpdatedAt DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.MallBulkDiscountOptions', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.MallBulkDiscountOptions', 'Recommended') IS NULL
BEGIN
    ALTER TABLE dbo.MallBulkDiscountOptions
    ADD Recommended BIT NOT NULL CONSTRAINT DF_MallBulkDiscountOptions_Recommended DEFAULT 0;
END
GO

IF OBJECT_ID('dbo.MallBulkDiscountOptions', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MallBulkDiscountOptions_PackageSize' AND object_id = OBJECT_ID('dbo.MallBulkDiscountOptions'))
BEGIN
    CREATE UNIQUE INDEX IX_MallBulkDiscountOptions_PackageSize ON dbo.MallBulkDiscountOptions(PackageSize);
END
GO

IF OBJECT_ID('dbo.MallBulkDiscountOptions', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_MallBulkDiscountOptions_Active_SortOrder' AND object_id = OBJECT_ID('dbo.MallBulkDiscountOptions'))
BEGIN
    CREATE INDEX IX_MallBulkDiscountOptions_Active_SortOrder ON dbo.MallBulkDiscountOptions(Active, SortOrder);
END
GO

IF OBJECT_ID('dbo.MallBulkDiscountSettings', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.MallBulkDiscountSettings WHERE Id = 1)
BEGIN
    INSERT INTO dbo.MallBulkDiscountSettings (Id, UpdatedAt)
    VALUES (1, SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.MallBulkDiscountOptions', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.MallBulkDiscountOptions)
BEGIN
    INSERT INTO dbo.MallBulkDiscountOptions (Id, PackageSize, Label, DiscountRate, SortOrder, Active, Recommended, UpdatedAt)
    VALUES
        ('mall-bulk-1', 1, N'1份装', 98, 1, 1, 0, SYSUTCDATETIME()),
        ('mall-bulk-3', 3, N'3份装', 92, 2, 1, 0, SYSUTCDATETIME()),
        ('mall-bulk-5', 5, N'5份装', 88, 3, 1, 1, SYSUTCDATETIME());
END
GO

IF COL_LENGTH('dbo.PlanItems', 'PackageSize') IS NULL
BEGIN
    ALTER TABLE dbo.PlanItems
    ADD PackageSize INT NOT NULL CONSTRAINT DF_PlanItems_PackageSize DEFAULT 1;
END
GO

IF COL_LENGTH('dbo.PlanItems', 'PackageCount') IS NULL
BEGIN
    ALTER TABLE dbo.PlanItems
    ADD PackageCount INT NOT NULL CONSTRAINT DF_PlanItems_PackageCount DEFAULT 1;
END
GO

IF COL_LENGTH('dbo.PlanItems', 'BulkDiscountRate') IS NULL
BEGIN
    ALTER TABLE dbo.PlanItems
    ADD BulkDiscountRate DECIMAL(5, 2) NOT NULL CONSTRAINT DF_PlanItems_BulkDiscountRate DEFAULT 100;
END
GO

UPDATE dbo.PlanItems
SET PackageSize = 1
WHERE PackageSize <= 0;
GO

UPDATE dbo.PlanItems
SET PackageCount = CASE WHEN Quantity > 0 THEN Quantity ELSE 1 END
WHERE PackageCount <= 0;
GO

UPDATE dbo.PlanItems
SET BulkDiscountRate = 100
WHERE BulkDiscountRate <= 0;
GO
