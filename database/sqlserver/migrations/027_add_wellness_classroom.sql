SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.WellnessClassroomContents', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomContents (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomContents PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomContents_TenantId DEFAULT N'default',
        StoreId NVARCHAR(50) NULL,
        Title NVARCHAR(160) NOT NULL,
        Subtitle NVARCHAR(300) NOT NULL CONSTRAINT DF_WellnessClassroomContents_Subtitle DEFAULT N'',
        ContentType NVARCHAR(20) NOT NULL,
        CoverUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassroomContents_CoverUrl DEFAULT N'',
        VideoUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassroomContents_VideoUrl DEFAULT N'',
        VideoDurationSeconds INT NOT NULL CONSTRAINT DF_WellnessClassroomContents_VideoDurationSeconds DEFAULT 0,
        RichContent NVARCHAR(MAX) NOT NULL CONSTRAINT DF_WellnessClassroomContents_RichContent DEFAULT N'',
        PreviewContent NVARCHAR(MAX) NOT NULL CONSTRAINT DF_WellnessClassroomContents_PreviewContent DEFAULT N'',
        TagsJson NVARCHAR(MAX) NOT NULL CONSTRAINT DF_WellnessClassroomContents_TagsJson DEFAULT N'[]',
        IsFree BIT NOT NULL CONSTRAINT DF_WellnessClassroomContents_IsFree DEFAULT 1,
        Price DECIMAL(18,2) NOT NULL CONSTRAINT DF_WellnessClassroomContents_Price DEFAULT 0,
        MemberFree BIT NOT NULL CONSTRAINT DF_WellnessClassroomContents_MemberFree DEFAULT 0,
        IsRecommended BIT NOT NULL CONSTRAINT DF_WellnessClassroomContents_IsRecommended DEFAULT 0,
        IsHot BIT NOT NULL CONSTRAINT DF_WellnessClassroomContents_IsHot DEFAULT 0,
        IsTop BIT NOT NULL CONSTRAINT DF_WellnessClassroomContents_IsTop DEFAULT 0,
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomContents_SortOrder DEFAULT 1,
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_WellnessClassroomContents_Status DEFAULT N'draft',
        ViewCount INT NOT NULL CONSTRAINT DF_WellnessClassroomContents_ViewCount DEFAULT 0,
        PlayCount INT NOT NULL CONSTRAINT DF_WellnessClassroomContents_PlayCount DEFAULT 0,
        FavoriteCount INT NOT NULL CONSTRAINT DF_WellnessClassroomContents_FavoriteCount DEFAULT 0,
        CommentCount INT NOT NULL CONSTRAINT DF_WellnessClassroomContents_CommentCount DEFAULT 0,
        PublishedAt DATETIME2 NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomContents_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomContents_UpdatedAt DEFAULT SYSUTCDATETIME(),
        IsDeleted BIT NOT NULL CONSTRAINT DF_WellnessClassroomContents_IsDeleted DEFAULT 0,
        CONSTRAINT CK_WellnessClassroomContents_ContentType CHECK (ContentType IN (N'video', N'article', N'mixed')),
        CONSTRAINT CK_WellnessClassroomContents_Status CHECK (Status IN (N'draft', N'published', N'offline')),
        CONSTRAINT CK_WellnessClassroomContents_Price CHECK (Price >= 0),
        CONSTRAINT CK_WellnessClassroomContents_Counts CHECK (VideoDurationSeconds >= 0 AND ViewCount >= 0 AND PlayCount >= 0 AND FavoriteCount >= 0 AND CommentCount >= 0)
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomContentCategories', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomContentCategories (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomContentCategories PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomContentCategories_TenantId DEFAULT N'default',
        ContentId NVARCHAR(50) NOT NULL,
        CategoryId NVARCHAR(50) NOT NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomContentCategories_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_WellnessClassroomContentCategories_Content FOREIGN KEY (ContentId) REFERENCES dbo.WellnessClassroomContents(Id),
        CONSTRAINT FK_WellnessClassroomContentCategories_Category FOREIGN KEY (CategoryId) REFERENCES dbo.SyndromeCategories(Id)
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomTopics', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomTopics (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomTopics PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_TenantId DEFAULT N'default',
        StoreId NVARCHAR(50) NULL,
        Title NVARCHAR(160) NOT NULL,
        Subtitle NVARCHAR(300) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_Subtitle DEFAULT N'',
        CoverUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_CoverUrl DEFAULT N'',
        Description NVARCHAR(MAX) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_Description DEFAULT N'',
        TagsJson NVARCHAR(MAX) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_TagsJson DEFAULT N'[]',
        IsFree BIT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_IsFree DEFAULT 1,
        Price DECIMAL(18,2) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_Price DEFAULT 0,
        MemberFree BIT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_MemberFree DEFAULT 0,
        IsRecommended BIT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_IsRecommended DEFAULT 0,
        IsHot BIT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_IsHot DEFAULT 0,
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_SortOrder DEFAULT 1,
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_Status DEFAULT N'draft',
        LearnCount INT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_LearnCount DEFAULT 0,
        PurchaseCount INT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_PurchaseCount DEFAULT 0,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomTopics_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomTopics_UpdatedAt DEFAULT SYSUTCDATETIME(),
        IsDeleted BIT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_IsDeleted DEFAULT 0,
        CONSTRAINT CK_WellnessClassroomTopics_Status CHECK (Status IN (N'draft', N'published', N'offline')),
        CONSTRAINT CK_WellnessClassroomTopics_Price CHECK (Price >= 0),
        CONSTRAINT CK_WellnessClassroomTopics_Counts CHECK (LearnCount >= 0 AND PurchaseCount >= 0)
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomTopicCategories', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomTopicCategories (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomTopicCategories PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomTopicCategories_TenantId DEFAULT N'default',
        TopicId NVARCHAR(50) NOT NULL,
        CategoryId NVARCHAR(50) NOT NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomTopicCategories_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_WellnessClassroomTopicCategories_Topic FOREIGN KEY (TopicId) REFERENCES dbo.WellnessClassroomTopics(Id),
        CONSTRAINT FK_WellnessClassroomTopicCategories_Category FOREIGN KEY (CategoryId) REFERENCES dbo.SyndromeCategories(Id)
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomTopicContents', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomTopicContents (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomTopicContents PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomTopicContents_TenantId DEFAULT N'default',
        TopicId NVARCHAR(50) NOT NULL,
        ContentId NVARCHAR(50) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomTopicContents_SortOrder DEFAULT 1,
        IsTrial BIT NOT NULL CONSTRAINT DF_WellnessClassroomTopicContents_IsTrial DEFAULT 0,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomTopicContents_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_WellnessClassroomTopicContents_Topic FOREIGN KEY (TopicId) REFERENCES dbo.WellnessClassroomTopics(Id),
        CONSTRAINT FK_WellnessClassroomTopicContents_Content FOREIGN KEY (ContentId) REFERENCES dbo.WellnessClassroomContents(Id)
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomComments', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomComments (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomComments PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomComments_TenantId DEFAULT N'default',
        ContentId NVARCHAR(50) NOT NULL,
        MemberId NVARCHAR(50) NOT NULL,
        MemberNickname NVARCHAR(80) NOT NULL CONSTRAINT DF_WellnessClassroomComments_MemberNickname DEFAULT N'',
        MemberAvatarUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassroomComments_MemberAvatarUrl DEFAULT N'',
        Content NVARCHAR(1000) NOT NULL,
        LikeCount INT NOT NULL CONSTRAINT DF_WellnessClassroomComments_LikeCount DEFAULT 0,
        IsVisible BIT NOT NULL CONSTRAINT DF_WellnessClassroomComments_IsVisible DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomComments_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomComments_UpdatedAt DEFAULT SYSUTCDATETIME(),
        IsDeleted BIT NOT NULL CONSTRAINT DF_WellnessClassroomComments_IsDeleted DEFAULT 0,
        CONSTRAINT FK_WellnessClassroomComments_Content FOREIGN KEY (ContentId) REFERENCES dbo.WellnessClassroomContents(Id),
        CONSTRAINT CK_WellnessClassroomComments_LikeCount CHECK (LikeCount >= 0)
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomFavorites', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomFavorites (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomFavorites PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomFavorites_TenantId DEFAULT N'default',
        MemberId NVARCHAR(50) NOT NULL,
        ContentId NVARCHAR(50) NULL,
        TopicId NVARCHAR(50) NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomFavorites_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_WellnessClassroomFavorites_Content FOREIGN KEY (ContentId) REFERENCES dbo.WellnessClassroomContents(Id),
        CONSTRAINT FK_WellnessClassroomFavorites_Topic FOREIGN KEY (TopicId) REFERENCES dbo.WellnessClassroomTopics(Id),
        CONSTRAINT CK_WellnessClassroomFavorites_Target CHECK ((ContentId IS NOT NULL AND TopicId IS NULL) OR (ContentId IS NULL AND TopicId IS NOT NULL))
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomLearningRecords', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomLearningRecords (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomLearningRecords PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_TenantId DEFAULT N'default',
        MemberId NVARCHAR(50) NOT NULL,
        ContentId NVARCHAR(50) NOT NULL,
        TopicId NVARCHAR(50) NULL,
        ProgressPercent DECIMAL(5,2) NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_ProgressPercent DEFAULT 0,
        VideoPositionSeconds INT NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_VideoPositionSeconds DEFAULT 0,
        IsFinished BIT NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_IsFinished DEFAULT 0,
        LastLearnedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_LastLearnedAt DEFAULT SYSUTCDATETIME(),
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_UpdatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_WellnessClassroomLearningRecords_Content FOREIGN KEY (ContentId) REFERENCES dbo.WellnessClassroomContents(Id),
        CONSTRAINT FK_WellnessClassroomLearningRecords_Topic FOREIGN KEY (TopicId) REFERENCES dbo.WellnessClassroomTopics(Id),
        CONSTRAINT CK_WellnessClassroomLearningRecords_Progress CHECK (ProgressPercent >= 0 AND ProgressPercent <= 100 AND VideoPositionSeconds >= 0)
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomPurchaseOrders', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomPurchaseOrders (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomPurchaseOrders PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_TenantId DEFAULT N'default',
        MemberId NVARCHAR(50) NOT NULL,
        PurchaseType NVARCHAR(20) NOT NULL,
        ContentId NVARCHAR(50) NULL,
        TopicId NVARCHAR(50) NULL,
        OriginalAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_OriginalAmount DEFAULT 0,
        PayAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_PayAmount DEFAULT 0,
        PaymentStatus NVARCHAR(20) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_PaymentStatus DEFAULT N'Pending',
        PaymentNo NVARCHAR(100) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_PaymentNo DEFAULT N'',
        PaidAt DATETIME2 NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_UpdatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_WellnessClassroomPurchaseOrders_Content FOREIGN KEY (ContentId) REFERENCES dbo.WellnessClassroomContents(Id),
        CONSTRAINT FK_WellnessClassroomPurchaseOrders_Topic FOREIGN KEY (TopicId) REFERENCES dbo.WellnessClassroomTopics(Id),
        CONSTRAINT CK_WellnessClassroomPurchaseOrders_Target CHECK ((PurchaseType = N'content' AND ContentId IS NOT NULL AND TopicId IS NULL) OR (PurchaseType = N'topic' AND ContentId IS NULL AND TopicId IS NOT NULL)),
        CONSTRAINT CK_WellnessClassroomPurchaseOrders_Status CHECK (PaymentStatus IN (N'Pending', N'Paid', N'Refunded')),
        CONSTRAINT CK_WellnessClassroomPurchaseOrders_Amount CHECK (OriginalAmount >= 0 AND PayAmount >= 0)
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomCategorySettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomCategorySettings (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomCategorySettings PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomCategorySettings_TenantId DEFAULT N'default',
        CategoryId NVARCHAR(50) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomCategorySettings_SortOrder DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomCategorySettings_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomCategorySettings_UpdatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_WellnessClassroomCategorySettings_Category FOREIGN KEY (CategoryId) REFERENCES dbo.SyndromeCategories(Id)
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_WellnessClassroomContentCategories_Content_Category' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomContentCategories'))
BEGIN
    CREATE UNIQUE INDEX UX_WellnessClassroomContentCategories_Content_Category ON dbo.WellnessClassroomContentCategories(ContentId, CategoryId);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WellnessClassroomContents_List' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomContents'))
BEGIN
    CREATE INDEX IX_WellnessClassroomContents_List ON dbo.WellnessClassroomContents(TenantId, IsDeleted, Status, IsTop DESC, SortOrder, PublishedAt DESC);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_WellnessClassroomTopicCategories_Topic_Category' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomTopicCategories'))
BEGIN
    CREATE UNIQUE INDEX UX_WellnessClassroomTopicCategories_Topic_Category ON dbo.WellnessClassroomTopicCategories(TopicId, CategoryId);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_WellnessClassroomTopicContents_Topic_Content' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomTopicContents'))
BEGIN
    CREATE UNIQUE INDEX UX_WellnessClassroomTopicContents_Topic_Content ON dbo.WellnessClassroomTopicContents(TopicId, ContentId);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WellnessClassroomTopics_List' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomTopics'))
BEGIN
    CREATE INDEX IX_WellnessClassroomTopics_List ON dbo.WellnessClassroomTopics(TenantId, IsDeleted, Status, IsRecommended DESC, SortOrder);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WellnessClassroomComments_Content' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomComments'))
BEGIN
    CREATE INDEX IX_WellnessClassroomComments_Content ON dbo.WellnessClassroomComments(ContentId, IsDeleted, IsVisible, CreatedAt DESC);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_WellnessClassroomFavorites_Member_Content' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomFavorites'))
BEGIN
    CREATE UNIQUE INDEX UX_WellnessClassroomFavorites_Member_Content ON dbo.WellnessClassroomFavorites(MemberId, ContentId) WHERE ContentId IS NOT NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_WellnessClassroomFavorites_Member_Topic' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomFavorites'))
BEGIN
    CREATE UNIQUE INDEX UX_WellnessClassroomFavorites_Member_Topic ON dbo.WellnessClassroomFavorites(MemberId, TopicId) WHERE TopicId IS NOT NULL;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_WellnessClassroomCategorySettings_Category' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomCategorySettings'))
BEGIN
    CREATE UNIQUE INDEX UX_WellnessClassroomCategorySettings_Category ON dbo.WellnessClassroomCategorySettings(TenantId, CategoryId);
END
GO
