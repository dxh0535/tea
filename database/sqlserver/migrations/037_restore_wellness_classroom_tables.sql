SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.WellnessClassroomContents', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomContents (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomContents PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomContents_TenantId_Restore DEFAULT N'default',
        StoreId NVARCHAR(50) NULL,
        Title NVARCHAR(160) NOT NULL,
        Subtitle NVARCHAR(300) NOT NULL CONSTRAINT DF_WellnessClassroomContents_Subtitle_Restore DEFAULT N'',
        ContentType NVARCHAR(20) NOT NULL,
        CoverUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassroomContents_CoverUrl_Restore DEFAULT N'',
        VideoUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassroomContents_VideoUrl_Restore DEFAULT N'',
        VideoDurationSeconds INT NOT NULL CONSTRAINT DF_WellnessClassroomContents_VideoDurationSeconds_Restore DEFAULT 0,
        RichContent NVARCHAR(MAX) NOT NULL CONSTRAINT DF_WellnessClassroomContents_RichContent_Restore DEFAULT N'',
        PreviewContent NVARCHAR(MAX) NOT NULL CONSTRAINT DF_WellnessClassroomContents_PreviewContent_Restore DEFAULT N'',
        RecommendationCopy NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassroomContents_RecommendationCopy_Restore DEFAULT N'',
        TagsJson NVARCHAR(MAX) NOT NULL CONSTRAINT DF_WellnessClassroomContents_TagsJson_Restore DEFAULT N'[]',
        IsFree BIT NOT NULL CONSTRAINT DF_WellnessClassroomContents_IsFree_Restore DEFAULT 1,
        Price DECIMAL(18,2) NOT NULL CONSTRAINT DF_WellnessClassroomContents_Price_Restore DEFAULT 0,
        MemberFree BIT NOT NULL CONSTRAINT DF_WellnessClassroomContents_MemberFree_Restore DEFAULT 0,
        IsRecommended BIT NOT NULL CONSTRAINT DF_WellnessClassroomContents_IsRecommended_Restore DEFAULT 0,
        IsHot BIT NOT NULL CONSTRAINT DF_WellnessClassroomContents_IsHot_Restore DEFAULT 0,
        IsTop BIT NOT NULL CONSTRAINT DF_WellnessClassroomContents_IsTop_Restore DEFAULT 0,
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomContents_SortOrder_Restore DEFAULT 1,
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_WellnessClassroomContents_Status_Restore DEFAULT N'draft',
        ViewCount INT NOT NULL CONSTRAINT DF_WellnessClassroomContents_ViewCount_Restore DEFAULT 0,
        PlayCount INT NOT NULL CONSTRAINT DF_WellnessClassroomContents_PlayCount_Restore DEFAULT 0,
        FavoriteCount INT NOT NULL CONSTRAINT DF_WellnessClassroomContents_FavoriteCount_Restore DEFAULT 0,
        CommentCount INT NOT NULL CONSTRAINT DF_WellnessClassroomContents_CommentCount_Restore DEFAULT 0,
        PublishedAt DATETIME2 NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomContents_CreatedAt_Restore DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomContents_UpdatedAt_Restore DEFAULT SYSUTCDATETIME(),
        IsDeleted BIT NOT NULL CONSTRAINT DF_WellnessClassroomContents_IsDeleted_Restore DEFAULT 0
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomTopics', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomTopics (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomTopics PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_TenantId_Restore DEFAULT N'default',
        StoreId NVARCHAR(50) NULL,
        Title NVARCHAR(160) NOT NULL,
        Subtitle NVARCHAR(300) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_Subtitle_Restore DEFAULT N'',
        CoverUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_CoverUrl_Restore DEFAULT N'',
        Description NVARCHAR(MAX) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_Description_Restore DEFAULT N'',
        TagsJson NVARCHAR(MAX) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_TagsJson_Restore DEFAULT N'[]',
        IsFree BIT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_IsFree_Restore DEFAULT 1,
        Price DECIMAL(18,2) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_Price_Restore DEFAULT 0,
        MemberFree BIT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_MemberFree_Restore DEFAULT 0,
        IsRecommended BIT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_IsRecommended_Restore DEFAULT 0,
        IsHot BIT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_IsHot_Restore DEFAULT 0,
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_SortOrder_Restore DEFAULT 1,
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_WellnessClassroomTopics_Status_Restore DEFAULT N'draft',
        LearnCount INT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_LearnCount_Restore DEFAULT 0,
        PurchaseCount INT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_PurchaseCount_Restore DEFAULT 0,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomTopics_CreatedAt_Restore DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomTopics_UpdatedAt_Restore DEFAULT SYSUTCDATETIME(),
        IsDeleted BIT NOT NULL CONSTRAINT DF_WellnessClassroomTopics_IsDeleted_Restore DEFAULT 0
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomContentCategories', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomContentCategories (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomContentCategories PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomContentCategories_TenantId_Restore DEFAULT N'default',
        ContentId NVARCHAR(50) NOT NULL,
        CategoryId NVARCHAR(50) NOT NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomContentCategories_CreatedAt_Restore DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomTopicCategories', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomTopicCategories (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomTopicCategories PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomTopicCategories_TenantId_Restore DEFAULT N'default',
        TopicId NVARCHAR(50) NOT NULL,
        CategoryId NVARCHAR(50) NOT NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomTopicCategories_CreatedAt_Restore DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomTopicContents', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomTopicContents (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomTopicContents PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomTopicContents_TenantId_Restore DEFAULT N'default',
        TopicId NVARCHAR(50) NOT NULL,
        ContentId NVARCHAR(50) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomTopicContents_SortOrder_Restore DEFAULT 1,
        IsTrial BIT NOT NULL CONSTRAINT DF_WellnessClassroomTopicContents_IsTrial_Restore DEFAULT 0,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomTopicContents_CreatedAt_Restore DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomComments', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomComments (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomComments PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomComments_TenantId_Restore DEFAULT N'default',
        ContentId NVARCHAR(50) NOT NULL,
        MemberId NVARCHAR(50) NOT NULL,
        MemberNickname NVARCHAR(80) NOT NULL CONSTRAINT DF_WellnessClassroomComments_MemberNickname_Restore DEFAULT N'',
        MemberAvatarUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassroomComments_MemberAvatarUrl_Restore DEFAULT N'',
        Content NVARCHAR(1000) NOT NULL,
        LikeCount INT NOT NULL CONSTRAINT DF_WellnessClassroomComments_LikeCount_Restore DEFAULT 0,
        IsVisible BIT NOT NULL CONSTRAINT DF_WellnessClassroomComments_IsVisible_Restore DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomComments_CreatedAt_Restore DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomComments_UpdatedAt_Restore DEFAULT SYSUTCDATETIME(),
        IsDeleted BIT NOT NULL CONSTRAINT DF_WellnessClassroomComments_IsDeleted_Restore DEFAULT 0
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomFavorites', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomFavorites (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomFavorites PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomFavorites_TenantId_Restore DEFAULT N'default',
        MemberId NVARCHAR(50) NOT NULL,
        ContentId NVARCHAR(50) NULL,
        TopicId NVARCHAR(50) NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomFavorites_CreatedAt_Restore DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomLearningRecords', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomLearningRecords (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomLearningRecords PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_TenantId_Restore DEFAULT N'default',
        MemberId NVARCHAR(50) NOT NULL,
        ContentId NVARCHAR(50) NOT NULL,
        TopicId NVARCHAR(50) NULL,
        ProgressPercent DECIMAL(5,2) NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_ProgressPercent_Restore DEFAULT 0,
        VideoPositionSeconds INT NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_VideoPositionSeconds_Restore DEFAULT 0,
        IsFinished BIT NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_IsFinished_Restore DEFAULT 0,
        LastLearnedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_LastLearnedAt_Restore DEFAULT SYSUTCDATETIME(),
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_CreatedAt_Restore DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomLearningRecords_UpdatedAt_Restore DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomPurchaseOrders', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomPurchaseOrders (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomPurchaseOrders PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_TenantId_Restore DEFAULT N'default',
        MemberId NVARCHAR(50) NOT NULL,
        PurchaseType NVARCHAR(20) NOT NULL,
        OrderType NVARCHAR(40) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_OrderType_Restore DEFAULT N'',
        ContentId NVARCHAR(50) NULL,
        TopicId NVARCHAR(50) NULL,
        OriginalAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_OriginalAmount_Restore DEFAULT 0,
        PayAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_PayAmount_Restore DEFAULT 0,
        PaymentStatus NVARCHAR(20) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_PaymentStatus_Restore DEFAULT N'Pending',
        PaymentNo NVARCHAR(100) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_PaymentNo_Restore DEFAULT N'',
        PaidAt DATETIME2 NULL,
        PaymentChannel NVARCHAR(40) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_PaymentChannel_Restore DEFAULT N'',
        WechatOutTradeNo NVARCHAR(64) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_WechatOutTradeNo_Restore DEFAULT N'',
        WechatPrepayId NVARCHAR(128) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_WechatPrepayId_Restore DEFAULT N'',
        WechatTransactionId NVARCHAR(128) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_WechatTransactionId_Restore DEFAULT N'',
        WechatPayStatus NVARCHAR(40) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_WechatPayStatus_Restore DEFAULT N'',
        WechatPaidAt DATETIME2 NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_CreatedAt_Restore DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_UpdatedAt_Restore DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomCategorySettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomCategorySettings (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomCategorySettings PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomCategorySettings_TenantId_Restore DEFAULT N'default',
        CategoryId NVARCHAR(50) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomCategorySettings_SortOrder_Restore DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomCategorySettings_CreatedAt_Restore DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomCategorySettings_UpdatedAt_Restore DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomContentProducts', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomContentProducts (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomContentProducts PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomContentProducts_TenantId_Restore DEFAULT N'default',
        ContentId NVARCHAR(50) NOT NULL,
        ProductId NVARCHAR(50) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomContentProducts_SortOrder_Restore DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomContentProducts_CreatedAt_Restore DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomContentSolutions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomContentSolutions (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomContentSolutions PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomContentSolutions_TenantId_Restore DEFAULT N'default',
        ContentId NVARCHAR(50) NOT NULL,
        SolutionId NVARCHAR(50) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomContentSolutions_SortOrder_Restore DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomContentSolutions_CreatedAt_Restore DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomConversionEvents', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomConversionEvents (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomConversionEvents PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomConversionEvents_TenantId_Restore DEFAULT N'default',
        MemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomConversionEvents_MemberId_Restore DEFAULT N'',
        ContentId NVARCHAR(50) NULL,
        TopicId NVARCHAR(50) NULL,
        EventType NVARCHAR(40) NOT NULL,
        TargetId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomConversionEvents_TargetId_Restore DEFAULT N'',
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomConversionEvents_CreatedAt_Restore DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomMarketingActivities', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomMarketingActivities (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomMarketingActivities PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_TenantId_Restore DEFAULT N'default',
        Name NVARCHAR(100) NOT NULL,
        ActivityType NVARCHAR(40) NOT NULL,
        TargetType NVARCHAR(20) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_TargetType_Restore DEFAULT N'all',
        TargetId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_TargetId_Restore DEFAULT N'',
        CouponCode NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_CouponCode_Restore DEFAULT N'',
        DiscountAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_DiscountAmount_Restore DEFAULT 0,
        DiscountPercent DECIMAL(9,4) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_DiscountPercent_Restore DEFAULT 0,
        PreviewVideoSeconds INT NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_PreviewVideoSeconds_Restore DEFAULT 30,
        PreviewArticleBlocks INT NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_PreviewArticleBlocks_Restore DEFAULT 3,
        TriggerSeconds INT NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_TriggerSeconds_Restore DEFAULT 30,
        PopupTitle NVARCHAR(100) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_PopupTitle_Restore DEFAULT N'',
        PopupCopy NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_PopupCopy_Restore DEFAULT N'',
        RecommendedSolutionId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_RecommendedSolutionId_Restore DEFAULT N'',
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_SortOrder_Restore DEFAULT 1,
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_Status_Restore DEFAULT N'active',
        StartsAt DATETIME2 NULL,
        EndsAt DATETIME2 NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_CreatedAt_Restore DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_UpdatedAt_Restore DEFAULT SYSUTCDATETIME(),
        IsDeleted BIT NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_IsDeleted_Restore DEFAULT 0
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomContents WHERE Id = N'class-content-sleep-001')
BEGIN
    INSERT INTO dbo.WellnessClassroomContents
        (Id, TenantId, Title, Subtitle, ContentType, CoverUrl, VideoUrl, VideoDurationSeconds, RichContent, PreviewContent, RecommendationCopy, TagsJson,
         IsFree, Price, MemberFree, IsRecommended, IsHot, IsTop, SortOrder, Status, ViewCount, PlayCount, FavoriteCount, CommentCount,
         PublishedAt, CreatedAt, UpdatedAt, IsDeleted)
    VALUES
        (N'class-content-sleep-001', N'default', N'为什么你总是睡不好？', N'3分钟看懂睡眠质量背后的食养原因', N'video',
         N'/assets/classroom/sleep-tea.svg', N'https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4', 332,
         N'<p>睡眠调理先看节律，再看饮食。睡前两小时减少高糖、高油和过量饮水，晚间以温润、轻负担的茶饮替代浓茶咖啡。</p><p>本节重点：入睡困难、夜醒、多梦和醒后疲惫的常见食养方向。</p>',
         N'先从晚餐时间、睡前饮品和情绪放松三个点做自查，找到最容易调整的一处开始。',
         N'结合本节睡眠内容，为你推荐可继续咨询和参考的调理方案。', N'["睡前轻养","睡眠改善","亚健康"]',
         1, 0, 0, 1, 1, 1, 1, N'published', 12600, 8600, 128, 2, DATEADD(day, -8, SYSUTCDATETIME()), SYSUTCDATETIME(), SYSUTCDATETIME(), 0),
        (N'class-content-stomach-001', N'default', N'饭后困倦，可能是脾胃在抗议', N'从进食顺序和饭后节律看脾胃负担', N'mixed',
         N'/assets/classroom/stomach-food.svg', N'https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4', 258,
         N'<p>饭后犯困不一定只是睡眠不足，也可能与进食过快、主食过量、冷饮和饭后久坐有关。</p><ul><li>先喝温汤或温水，避免冰冷刺激。</li><li>晚餐少油腻，七分饱即可。</li><li>饭后轻走十分钟，不立刻躺下。</li></ul>',
         N'试看：饭后困倦常见于脾胃运化压力偏大的人群，先观察晚餐结构和饭后活动。',
         N'根据本节脾胃内容，为你推荐更适合当前状态的茶饮与调理方案。', N'["脾胃调理","饭后困倦","饮食节律"]',
         0, 19.90, 1, 1, 1, 0, 2, N'published', 9860, 6320, 88, 1, DATEADD(day, -6, SYSUTCDATETIME()), SYSUTCDATETIME(), SYSUTCDATETIME(), 0),
        (N'class-content-liver-001', N'default', N'情绪紧绷时，先学会疏肝轻养', N'肝气调理不是猛补，而是让节律顺起来', N'article',
         N'/assets/classroom/liver-mood.svg', N'', 0,
         N'<p>肝气调理重在疏达。日常可从固定睡眠时间、减少熬夜、晚间热敷和清淡食养开始。</p>',
         N'试看：情绪和睡眠互相影响，调理时不要只盯着单个症状。',
         N'结合肝气调理内容，为你推荐更温和的日常方案。', N'["肝气调理","情绪","睡眠"]',
         1, 0, 0, 1, 0, 0, 3, N'published', 15200, 0, 64, 0, DATEADD(day, -4, SYSUTCDATETIME()), SYSUTCDATETIME(), SYSUTCDATETIME(), 0);
END
GO

INSERT INTO dbo.WellnessClassroomContentCategories (Id, TenantId, ContentId, CategoryId, CreatedAt)
SELECT N'class-ccat-sleep-9', N'default', N'class-content-sleep-001', N'cat-primary-9', SYSUTCDATETIME()
WHERE EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-9')
  AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomContentCategories WHERE ContentId = N'class-content-sleep-001' AND CategoryId = N'cat-primary-9');
GO

INSERT INTO dbo.WellnessClassroomContentCategories (Id, TenantId, ContentId, CategoryId, CreatedAt)
SELECT N'class-ccat-stomach-5', N'default', N'class-content-stomach-001', N'cat-primary-5', SYSUTCDATETIME()
WHERE EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-5')
  AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomContentCategories WHERE ContentId = N'class-content-stomach-001' AND CategoryId = N'cat-primary-5');
GO

INSERT INTO dbo.WellnessClassroomContentCategories (Id, TenantId, ContentId, CategoryId, CreatedAt)
SELECT N'class-ccat-liver-1', N'default', N'class-content-liver-001', N'cat-primary-1', SYSUTCDATETIME()
WHERE EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-1')
  AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomContentCategories WHERE ContentId = N'class-content-liver-001' AND CategoryId = N'cat-primary-1');
GO

IF NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopics WHERE Id = N'class-topic-seven-days-001')
BEGIN
    INSERT INTO dbo.WellnessClassroomTopics
        (Id, TenantId, Title, Subtitle, CoverUrl, Description, TagsJson, IsFree, Price, MemberFree, IsRecommended, IsHot, SortOrder, Status,
         LearnCount, PurchaseCount, CreatedAt, UpdatedAt, IsDeleted)
    VALUES
        (N'class-topic-seven-days-001', N'default', N'睡前轻养 · 7天调理专题', N'从作息、情绪到茶饮的连续学习', N'/assets/classroom/topic-seven-days.svg',
         N'适合长期入睡困难、夜醒、多梦、醒后疲惫的人群进行日常食养学习。', N'["睡眠专题","7天学习","亚健康"]',
         0, 99.00, 1, 1, 1, 1, N'published', 23800, 0, SYSUTCDATETIME(), SYSUTCDATETIME(), 0),
        (N'class-topic-spleen-001', N'default', N'脾胃不舒服怎么调？', N'饭后困倦、腹胀与饮食节律专题', N'/assets/classroom/stomach-food.svg',
         N'围绕脾胃运化、饮食节律和饭后习惯展开。', N'["脾胃专题","饮食节律"]',
         1, 0, 0, 1, 0, 2, N'published', 31700, 0, SYSUTCDATETIME(), SYSUTCDATETIME(), 0);
END
GO

INSERT INTO dbo.WellnessClassroomTopicCategories (Id, TenantId, TopicId, CategoryId, CreatedAt)
SELECT N'class-tcat-seven-9', N'default', N'class-topic-seven-days-001', N'cat-primary-9', SYSUTCDATETIME()
WHERE EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-9')
  AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicCategories WHERE TopicId = N'class-topic-seven-days-001' AND CategoryId = N'cat-primary-9');
GO

INSERT INTO dbo.WellnessClassroomTopicCategories (Id, TenantId, TopicId, CategoryId, CreatedAt)
SELECT N'class-tcat-spleen-5', N'default', N'class-topic-spleen-001', N'cat-primary-5', SYSUTCDATETIME()
WHERE EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-5')
  AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicCategories WHERE TopicId = N'class-topic-spleen-001' AND CategoryId = N'cat-primary-5');
GO

INSERT INTO dbo.WellnessClassroomTopicContents (Id, TenantId, TopicId, ContentId, SortOrder, IsTrial, CreatedAt)
SELECT N'class-catalog-seven-1', N'default', N'class-topic-seven-days-001', N'class-content-sleep-001', 1, 1, SYSUTCDATETIME()
WHERE NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicContents WHERE TopicId = N'class-topic-seven-days-001' AND ContentId = N'class-content-sleep-001');
GO

INSERT INTO dbo.WellnessClassroomTopicContents (Id, TenantId, TopicId, ContentId, SortOrder, IsTrial, CreatedAt)
SELECT N'class-catalog-seven-2', N'default', N'class-topic-seven-days-001', N'class-content-liver-001', 2, 0, SYSUTCDATETIME()
WHERE NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicContents WHERE TopicId = N'class-topic-seven-days-001' AND ContentId = N'class-content-liver-001');
GO

INSERT INTO dbo.WellnessClassroomTopicContents (Id, TenantId, TopicId, ContentId, SortOrder, IsTrial, CreatedAt)
SELECT N'class-catalog-spleen-1', N'default', N'class-topic-spleen-001', N'class-content-stomach-001', 1, 1, SYSUTCDATETIME()
WHERE NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicContents WHERE TopicId = N'class-topic-spleen-001' AND ContentId = N'class-content-stomach-001');
GO

IF NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomComments WHERE Id = N'class-comment-sleep-001')
BEGIN
    INSERT INTO dbo.WellnessClassroomComments
        (Id, TenantId, ContentId, MemberId, MemberNickname, MemberAvatarUrl, Content, LikeCount, IsVisible, CreatedAt, UpdatedAt, IsDeleted)
    VALUES
        (N'class-comment-sleep-001', N'default', N'class-content-sleep-001', N'member-demo-1', N'小满', N'', N'看完才知道，原来睡前饮品和晚餐时间影响这么明显。', 32, 1, DATEADD(day, -2, SYSUTCDATETIME()), SYSUTCDATETIME(), 0),
        (N'class-comment-sleep-002', N'default', N'class-content-sleep-001', N'member-demo-2', N'静心', N'', N'讲得很专业，也比较容易照着做。', 18, 1, DATEADD(day, -1, SYSUTCDATETIME()), SYSUTCDATETIME(), 0);
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomMarketingActivities WHERE Id = N'class-marketing-new-user-demo')
BEGIN
    INSERT INTO dbo.WellnessClassroomMarketingActivities
        (Id, TenantId, Name, ActivityType, TargetType, TargetId, DiscountAmount, DiscountPercent, PreviewVideoSeconds, PreviewArticleBlocks, TriggerSeconds, PopupTitle, PopupCopy, SortOrder, Status, StartsAt, EndsAt)
    VALUES
        (N'class-marketing-new-user-demo', N'default', N'新用户首购立减', N'new_user', N'all', N'', 10, 0, 30, 3, 30, N'首购优惠', N'首次购买养生课堂可享立减优惠。', 1, N'active', SYSUTCDATETIME(), DATEADD(day, 30, SYSUTCDATETIME()));
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WellnessClassroomContents_List_Restore' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomContents'))
    CREATE INDEX IX_WellnessClassroomContents_List_Restore ON dbo.WellnessClassroomContents(TenantId, IsDeleted, Status, IsTop DESC, SortOrder, PublishedAt DESC);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WellnessClassroomTopics_List_Restore' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomTopics'))
    CREATE INDEX IX_WellnessClassroomTopics_List_Restore ON dbo.WellnessClassroomTopics(TenantId, IsDeleted, Status, IsRecommended DESC, SortOrder);
GO

