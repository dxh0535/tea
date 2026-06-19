IF OBJECT_ID('dbo.WellnessClassArticles', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassArticles (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassArticles PRIMARY KEY,
        Title NVARCHAR(120) NOT NULL,
        Summary NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassArticles_Summary DEFAULT '',
        CoverImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassArticles_CoverImageUrl DEFAULT '',
        VideoUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassArticles_VideoUrl DEFAULT '',
        ContentHtml NVARCHAR(MAX) NOT NULL CONSTRAINT DF_WellnessClassArticles_ContentHtml DEFAULT '',
        PrimaryCategoryId NVARCHAR(50) NOT NULL,
        SecondaryCategoryId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassArticles_SecondaryCategoryId DEFAULT '',
        RelatedSolutionIds NVARCHAR(1000) NOT NULL CONSTRAINT DF_WellnessClassArticles_RelatedSolutionIds DEFAULT '',
        AuthorName NVARCHAR(80) NOT NULL CONSTRAINT DF_WellnessClassArticles_AuthorName DEFAULT '',
        VideoDurationSeconds INT NOT NULL CONSTRAINT DF_WellnessClassArticles_VideoDurationSeconds DEFAULT 0,
        ViewCount INT NOT NULL CONSTRAINT DF_WellnessClassArticles_ViewCount DEFAULT 0,
        Tags NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassArticles_Tags DEFAULT '',
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassArticles_SortOrder DEFAULT 1,
        Featured BIT NOT NULL CONSTRAINT DF_WellnessClassArticles_Featured DEFAULT 0,
        BannerFeatured BIT NOT NULL CONSTRAINT DF_WellnessClassArticles_BannerFeatured DEFAULT 0,
        Active BIT NOT NULL CONSTRAINT DF_WellnessClassArticles_Active DEFAULT 1,
        PublishedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassArticles_PublishedAt DEFAULT SYSUTCDATETIME(),
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassArticles_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassArticles_UpdatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_WellnessClassArticles_PrimaryCategory FOREIGN KEY (PrimaryCategoryId) REFERENCES dbo.SyndromeCategories(Id),
        CONSTRAINT CK_WellnessClassArticles_VideoDuration_NonNegative CHECK (VideoDurationSeconds >= 0),
        CONSTRAINT CK_WellnessClassArticles_ViewCount_NonNegative CHECK (ViewCount >= 0)
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassArticles', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_WellnessClassArticles_Category' AND object_id = OBJECT_ID('dbo.WellnessClassArticles'))
BEGIN
    CREATE INDEX IX_WellnessClassArticles_Category ON dbo.WellnessClassArticles(PrimaryCategoryId, SecondaryCategoryId, Active, SortOrder, PublishedAt DESC);
END
GO

IF OBJECT_ID('dbo.WellnessClassArticles', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_WellnessClassArticles_Featured' AND object_id = OBJECT_ID('dbo.WellnessClassArticles'))
BEGIN
    CREATE INDEX IX_WellnessClassArticles_Featured ON dbo.WellnessClassArticles(Active, Featured, BannerFeatured, SortOrder, PublishedAt DESC);
END
GO
