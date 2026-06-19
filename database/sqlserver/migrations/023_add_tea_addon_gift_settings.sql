IF OBJECT_ID('dbo.TeaAddonGiftSettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TeaAddonGiftSettings (
        Id INT NOT NULL CONSTRAINT PK_TeaAddonGiftSettings PRIMARY KEY,
        GlobalFreeEnabled BIT NOT NULL CONSTRAINT DF_TeaAddonGiftSettings_GlobalFreeEnabled DEFAULT 0,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_TeaAddonGiftSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.TeaAddonGiftSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.TeaAddonGiftSettings', 'GlobalFreeEnabled') IS NULL
BEGIN
    ALTER TABLE dbo.TeaAddonGiftSettings
    ADD GlobalFreeEnabled BIT NOT NULL CONSTRAINT DF_TeaAddonGiftSettings_GlobalFreeEnabled DEFAULT 0;
END
GO

IF OBJECT_ID('dbo.TeaAddonGiftSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.TeaAddonGiftSettings', 'UpdatedAt') IS NULL
BEGIN
    ALTER TABLE dbo.TeaAddonGiftSettings
    ADD UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_TeaAddonGiftSettings_UpdatedAt DEFAULT SYSUTCDATETIME();
END
GO

IF OBJECT_ID('dbo.TeaAddonGiftSettings', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.TeaAddonGiftSettings WHERE Id = 1)
BEGIN
    INSERT INTO dbo.TeaAddonGiftSettings (Id, GlobalFreeEnabled, UpdatedAt)
    VALUES (1, 0, SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.Products', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.Products', 'TeaAddonGiftEnabled') IS NULL
BEGIN
    ALTER TABLE dbo.Products
    ADD TeaAddonGiftEnabled BIT NOT NULL CONSTRAINT DF_Products_TeaAddonGiftEnabled DEFAULT 0;
END
GO
