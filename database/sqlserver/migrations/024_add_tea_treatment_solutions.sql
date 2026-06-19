IF OBJECT_ID('dbo.TeaTreatmentSolutions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TeaTreatmentSolutions (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_TeaTreatmentSolutions PRIMARY KEY,
        SecondaryCategoryId NVARCHAR(50) NOT NULL,
        ProductId NVARCHAR(50) NOT NULL,
        ImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_TeaTreatmentSolutions_ImageUrl DEFAULT '',
        Name NVARCHAR(80) NOT NULL,
        [Description] NVARCHAR(300) NOT NULL CONSTRAINT DF_TeaTreatmentSolutions_Description DEFAULT '',
        Days INT NOT NULL,
        Price DECIMAL(12, 2) NOT NULL,
        Tags NVARCHAR(500) NOT NULL CONSTRAINT DF_TeaTreatmentSolutions_Tags DEFAULT '',
        SortOrder INT NOT NULL CONSTRAINT DF_TeaTreatmentSolutions_SortOrder DEFAULT 1,
        Active BIT NOT NULL CONSTRAINT DF_TeaTreatmentSolutions_Active DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_TeaTreatmentSolutions_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_TeaTreatmentSolutions_UpdatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_TeaTreatmentSolutions_SecondaryCategory FOREIGN KEY (SecondaryCategoryId) REFERENCES dbo.SyndromeChildCategories(Id),
        CONSTRAINT FK_TeaTreatmentSolutions_Product FOREIGN KEY (ProductId) REFERENCES dbo.Products(Id),
        CONSTRAINT CK_TeaTreatmentSolutions_Days_Positive CHECK (Days > 0),
        CONSTRAINT CK_TeaTreatmentSolutions_Price_NonNegative CHECK (Price >= 0)
    );
END
GO

IF OBJECT_ID('dbo.TeaTreatmentSolutions', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_TeaTreatmentSolutions_SecondaryCategory' AND object_id = OBJECT_ID('dbo.TeaTreatmentSolutions'))
BEGIN
    CREATE INDEX IX_TeaTreatmentSolutions_SecondaryCategory ON dbo.TeaTreatmentSolutions(SecondaryCategoryId, Active, SortOrder, CreatedAt);
END
GO

IF OBJECT_ID('dbo.TeaTreatmentSolutions', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_TeaTreatmentSolutions_Product' AND object_id = OBJECT_ID('dbo.TeaTreatmentSolutions'))
BEGIN
    CREATE INDEX IX_TeaTreatmentSolutions_Product ON dbo.TeaTreatmentSolutions(ProductId, Active, SortOrder);
END
GO

IF OBJECT_ID('dbo.TeaTreatmentSolutions', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.TeaTreatmentSolutions WHERE SecondaryCategoryId = N'cat-secondary-1')
   AND EXISTS (SELECT 1 FROM dbo.Products WHERE Id = N'product-1' AND [Line] = N'药膳茶饮')
BEGIN
    INSERT INTO dbo.TeaTreatmentSolutions (
        Id, SecondaryCategoryId, ProductId, ImageUrl, Name, [Description],
        Days, Price, Tags, SortOrder, Active, CreatedAt, UpdatedAt
    )
    VALUES
        (N'tea-solution-1', N'cat-secondary-1', N'product-1', N'', N'3天体验套餐', N'适合先体验茶饮口感与基础调理节奏。', 3, 299.00, N'新人体验', 1, 1, SYSUTCDATETIME(), SYSUTCDATETIME()),
        (N'tea-solution-2', N'cat-secondary-1', N'product-1', N'', N'10天巩固方案', N'围绕肝郁气滞常见表现做阶段性调理。', 10, 570.00, N'推荐方案', 2, 1, SYSUTCDATETIME(), SYSUTCDATETIME()),
        (N'tea-solution-3', N'cat-secondary-1', N'product-1', N'', N'30天精准调理计划', N'适合需要更完整周期跟进的清调方案。', 30, 2990.00, N'主推方案', 3, 1, SYSUTCDATETIME(), SYSUTCDATETIME());
END
GO
