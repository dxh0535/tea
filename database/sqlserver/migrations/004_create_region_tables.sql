SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.RegionProvinces', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RegionProvinces (
        Code NVARCHAR(12) NOT NULL PRIMARY KEY,
        Name NVARCHAR(60) NOT NULL,
        ShortName NVARCHAR(30) NOT NULL CONSTRAINT DF_RegionProvinces_ShortName DEFAULT '',
        SortOrder INT NOT NULL CONSTRAINT DF_RegionProvinces_SortOrder DEFAULT 0,
        Active BIT NOT NULL CONSTRAINT DF_RegionProvinces_Active DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_RegionProvinces_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_RegionProvinces_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE INDEX IX_RegionProvinces_Active_SortOrder ON dbo.RegionProvinces(Active, SortOrder);
END
GO

IF OBJECT_ID('dbo.RegionCities', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RegionCities (
        Code NVARCHAR(12) NOT NULL PRIMARY KEY,
        ProvinceCode NVARCHAR(12) NOT NULL,
        Name NVARCHAR(60) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_RegionCities_SortOrder DEFAULT 0,
        Active BIT NOT NULL CONSTRAINT DF_RegionCities_Active DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_RegionCities_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_RegionCities_UpdatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_RegionCities_Province FOREIGN KEY (ProvinceCode) REFERENCES dbo.RegionProvinces(Code)
    );

    CREATE INDEX IX_RegionCities_Province_Active_SortOrder ON dbo.RegionCities(ProvinceCode, Active, SortOrder);
END
GO

IF OBJECT_ID('dbo.RegionDistricts', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.RegionDistricts (
        Code NVARCHAR(12) NOT NULL PRIMARY KEY,
        CityCode NVARCHAR(12) NOT NULL,
        Name NVARCHAR(80) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_RegionDistricts_SortOrder DEFAULT 0,
        Active BIT NOT NULL CONSTRAINT DF_RegionDistricts_Active DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_RegionDistricts_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_RegionDistricts_UpdatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_RegionDistricts_City FOREIGN KEY (CityCode) REFERENCES dbo.RegionCities(Code)
    );

    CREATE INDEX IX_RegionDistricts_City_Active_SortOrder ON dbo.RegionDistricts(CityCode, Active, SortOrder);
END
GO

IF COL_LENGTH('dbo.Members', 'ProvinceCode') IS NULL
BEGIN
    ALTER TABLE dbo.Members ADD ProvinceCode NVARCHAR(12) NOT NULL CONSTRAINT DF_Members_ProvinceCode DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Members', 'ProvinceName') IS NULL
BEGIN
    ALTER TABLE dbo.Members ADD ProvinceName NVARCHAR(60) NOT NULL CONSTRAINT DF_Members_ProvinceName DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Members', 'CityCode') IS NULL
BEGIN
    ALTER TABLE dbo.Members ADD CityCode NVARCHAR(12) NOT NULL CONSTRAINT DF_Members_CityCode DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Members', 'DistrictCode') IS NULL
BEGIN
    ALTER TABLE dbo.Members ADD DistrictCode NVARCHAR(12) NOT NULL CONSTRAINT DF_Members_DistrictCode DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Members', 'DistrictName') IS NULL
BEGIN
    ALTER TABLE dbo.Members ADD DistrictName NVARCHAR(80) NOT NULL CONSTRAINT DF_Members_DistrictName DEFAULT '';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Members_Region' AND object_id = OBJECT_ID('dbo.Members'))
BEGIN
    CREATE INDEX IX_Members_Region ON dbo.Members(ProvinceCode, CityCode, DistrictCode);
END
GO

DECLARE @tables TABLE (TableName SYSNAME, Prefix SYSNAME);
INSERT INTO @tables (TableName, Prefix)
VALUES
    (N'PromotionApplications', N'PromotionApplications'),
    (N'PaymentOrders', N'PaymentOrders'),
    (N'FulfillmentOrders', N'FulfillmentOrders'),
    (N'CommissionRecords', N'CommissionRecords');

DECLARE @tableName SYSNAME;
DECLARE table_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT TableName FROM @tables;
OPEN table_cursor;
FETCH NEXT FROM table_cursor INTO @tableName;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF COL_LENGTH('dbo.' + @tableName, 'ProvinceCode') IS NULL
        EXEC(N'ALTER TABLE dbo.' + @tableName + N' ADD ProvinceCode NVARCHAR(12) NOT NULL CONSTRAINT DF_' + @tableName + N'_ProvinceCode DEFAULT '''';');
    IF COL_LENGTH('dbo.' + @tableName, 'ProvinceName') IS NULL
        EXEC(N'ALTER TABLE dbo.' + @tableName + N' ADD ProvinceName NVARCHAR(60) NOT NULL CONSTRAINT DF_' + @tableName + N'_ProvinceName DEFAULT '''';');
    IF COL_LENGTH('dbo.' + @tableName, 'CityCode') IS NULL
        EXEC(N'ALTER TABLE dbo.' + @tableName + N' ADD CityCode NVARCHAR(12) NOT NULL CONSTRAINT DF_' + @tableName + N'_CityCode DEFAULT '''';');
    IF COL_LENGTH('dbo.' + @tableName, 'DistrictCode') IS NULL
        EXEC(N'ALTER TABLE dbo.' + @tableName + N' ADD DistrictCode NVARCHAR(12) NOT NULL CONSTRAINT DF_' + @tableName + N'_DistrictCode DEFAULT '''';');
    IF COL_LENGTH('dbo.' + @tableName, 'DistrictName') IS NULL
        EXEC(N'ALTER TABLE dbo.' + @tableName + N' ADD DistrictName NVARCHAR(80) NOT NULL CONSTRAINT DF_' + @tableName + N'_DistrictName DEFAULT '''';');

    FETCH NEXT FROM table_cursor INTO @tableName;
END
CLOSE table_cursor;
DEALLOCATE table_cursor;
GO

