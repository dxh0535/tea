IF OBJECT_ID('dbo.HomeCategorySections', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.HomeCategorySections (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_HomeCategorySections PRIMARY KEY,
        Code NVARCHAR(50) NOT NULL,
        Title NVARCHAR(60) NOT NULL,
        Subtitle NVARCHAR(120) NOT NULL CONSTRAINT DF_HomeCategorySections_Subtitle DEFAULT N'',
        MoreLabel NVARCHAR(20) NOT NULL CONSTRAINT DF_HomeCategorySections_MoreLabel DEFAULT N'查看更多',
        RouteType NVARCHAR(30) NOT NULL CONSTRAINT DF_HomeCategorySections_RouteType DEFAULT N'search',
        SortOrder INT NOT NULL CONSTRAINT DF_HomeCategorySections_SortOrder DEFAULT 1,
        Active BIT NOT NULL CONSTRAINT DF_HomeCategorySections_Active DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_HomeCategorySections_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_HomeCategorySections_UpdatedAt DEFAULT SYSUTCDATETIME()
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_HomeCategorySections_Code' AND object_id = OBJECT_ID(N'dbo.HomeCategorySections'))
BEGIN
    CREATE UNIQUE INDEX UX_HomeCategorySections_Code ON dbo.HomeCategorySections(Code);
END
GO

MERGE dbo.HomeCategorySections AS target
USING (VALUES
    (N'home-section-viscera', N'viscera', N'脏腑与辨证调理', N'按脏腑方向查看可调理内容', N'查看更多', N'viscera', 1, CAST(1 AS BIT)),
    (N'home-section-common', N'common', N'常见症状与亚健康', N'按日常困扰快速找到调理方向', N'查看更多', N'search', 2, CAST(1 AS BIT)),
    (N'home-section-chronic', N'chronic', N'慢病与专项调理', N'按慢性与专项问题查看调理方向', N'查看更多', N'search', 3, CAST(1 AS BIT)),
    (N'home-section-nodule', N'nodule', N'结节调理', N'按结节部位查看调理方向', N'查看更多', N'nodule', 4, CAST(1 AS BIT)),
    (N'home-section-polyp', N'polyp', N'息肉调理', N'按息肉部位查看调理方向', N'查看更多', N'nodule', 5, CAST(1 AS BIT))
) AS source (Id, Code, Title, Subtitle, MoreLabel, RouteType, SortOrder, Active)
ON target.Id = source.Id
WHEN MATCHED THEN
    UPDATE SET
        Code = source.Code,
        Title = source.Title,
        Subtitle = source.Subtitle,
        MoreLabel = source.MoreLabel,
        RouteType = source.RouteType,
        SortOrder = source.SortOrder,
        Active = source.Active,
        UpdatedAt = SYSUTCDATETIME()
WHEN NOT MATCHED THEN
    INSERT (Id, Code, Title, Subtitle, MoreLabel, RouteType, SortOrder, Active, CreatedAt, UpdatedAt)
    VALUES (source.Id, source.Code, source.Title, source.Subtitle, source.MoreLabel, source.RouteType, source.SortOrder, source.Active, SYSUTCDATETIME(), SYSUTCDATETIME());
GO

IF COL_LENGTH('dbo.SyndromeCategories', 'HomeSectionId') IS NULL
BEGIN
    ALTER TABLE dbo.SyndromeCategories
    ADD HomeSectionId NVARCHAR(50) NULL;
END
GO

UPDATE dbo.SyndromeCategories
SET HomeSectionId = CASE
    WHEN Id = N'cat-primary-nodule' OR Name LIKE N'%结节%' THEN N'home-section-nodule'
    WHEN Id = N'cat-primary-polyp' OR Name LIKE N'%息肉%' THEN N'home-section-polyp'
    WHEN HomeGroup = N'viscera' THEN N'home-section-viscera'
    WHEN Name IN (N'亚健康', N'高频病症上', N'高频病症下') THEN N'home-section-common'
    WHEN Name IN (N'四高问题', N'疼痛问题', N'女性问题', N'男性问题', N'疑难病症') THEN N'home-section-chronic'
    WHEN HomeGroup = N'nodule_polyp' THEN N'home-section-nodule'
    ELSE N'home-section-common'
END
WHERE HomeSectionId IS NULL OR HomeSectionId = N'';
GO

IF COL_LENGTH('dbo.SyndromeCategories', 'HomeSectionId') IS NOT NULL
   AND EXISTS (
       SELECT 1
       FROM sys.columns
       WHERE object_id = OBJECT_ID(N'dbo.SyndromeCategories')
         AND name = N'HomeSectionId'
         AND is_nullable = 1
   )
BEGIN
    ALTER TABLE dbo.SyndromeCategories
    ALTER COLUMN HomeSectionId NVARCHAR(50) NOT NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = N'DF_SyndromeCategories_HomeSectionId')
BEGIN
    ALTER TABLE dbo.SyndromeCategories
    ADD CONSTRAINT DF_SyndromeCategories_HomeSectionId DEFAULT N'home-section-common' FOR HomeSectionId;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_SyndromeCategories_HomeSection')
BEGIN
    ALTER TABLE dbo.SyndromeCategories
    ADD CONSTRAINT FK_SyndromeCategories_HomeSection
        FOREIGN KEY (HomeSectionId) REFERENCES dbo.HomeCategorySections(Id);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SyndromeCategories_HomeSection_Active_SortOrder' AND object_id = OBJECT_ID(N'dbo.SyndromeCategories'))
BEGIN
    CREATE INDEX IX_SyndromeCategories_HomeSection_Active_SortOrder
        ON dbo.SyndromeCategories(HomeSectionId, Active, SortOrder, Id);
END
GO
