IF OBJECT_ID('dbo.WellnessClassroomMarketingActivities', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomMarketingActivities (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomMarketingActivities PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_TenantId DEFAULT N'default',
        Name NVARCHAR(100) NOT NULL,
        ActivityType NVARCHAR(40) NOT NULL,
        TargetType NVARCHAR(20) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_TargetType DEFAULT N'all',
        TargetId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_TargetId DEFAULT N'',
        CouponCode NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_CouponCode DEFAULT N'',
        DiscountAmount DECIMAL(18,2) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_DiscountAmount DEFAULT 0,
        DiscountPercent DECIMAL(9,4) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_DiscountPercent DEFAULT 0,
        PreviewVideoSeconds INT NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_PreviewVideoSeconds DEFAULT 30,
        PreviewArticleBlocks INT NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_PreviewArticleBlocks DEFAULT 3,
        TriggerSeconds INT NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_TriggerSeconds DEFAULT 30,
        PopupTitle NVARCHAR(100) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_PopupTitle DEFAULT N'',
        PopupCopy NVARCHAR(500) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_PopupCopy DEFAULT N'',
        RecommendedSolutionId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_RecommendedSolutionId DEFAULT N'',
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_SortOrder DEFAULT 1,
        Status NVARCHAR(20) NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_Status DEFAULT N'active',
        StartsAt DATETIME2 NULL,
        EndsAt DATETIME2 NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_UpdatedAt DEFAULT SYSUTCDATETIME(),
        IsDeleted BIT NOT NULL CONSTRAINT DF_WellnessClassroomMarketingActivities_IsDeleted DEFAULT 0,
        CONSTRAINT CK_WellnessClassroomMarketingActivities_Type CHECK (ActivityType IN (N'limited_free', N'coupon', N'member_discount', N'new_user', N'popup_solution')),
        CONSTRAINT CK_WellnessClassroomMarketingActivities_Target CHECK (TargetType IN (N'all', N'content', N'topic')),
        CONSTRAINT CK_WellnessClassroomMarketingActivities_Status CHECK (Status IN (N'active', N'paused'))
    );
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = 'IX_WellnessClassroomMarketingActivities_Target'
      AND object_id = OBJECT_ID('dbo.WellnessClassroomMarketingActivities')
)
BEGIN
    CREATE INDEX IX_WellnessClassroomMarketingActivities_Target
        ON dbo.WellnessClassroomMarketingActivities (TenantId, TargetType, TargetId, Status, IsDeleted, SortOrder);
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomMarketingActivities WHERE Id = N'class-marketing-limited-free-demo')
BEGIN
    INSERT INTO dbo.WellnessClassroomMarketingActivities
        (Id, TenantId, Name, ActivityType, TargetType, TargetId, DiscountAmount, DiscountPercent, PreviewVideoSeconds, PreviewArticleBlocks, TriggerSeconds, PopupTitle, PopupCopy, SortOrder, Status, StartsAt, EndsAt)
    VALUES
        (N'class-marketing-limited-free-demo', N'default', N'本周课堂限时免费', N'limited_free', N'all', N'', 0, 1, 30, 3, 30, N'限时免费开放', N'本周参与活动的课堂内容可直接学习，适合先体验再选择调理方案。', 1, N'paused', SYSUTCDATETIME(), DATEADD(day, 7, SYSUTCDATETIME()));
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomMarketingActivities WHERE Id = N'class-marketing-new-user-demo')
BEGIN
    INSERT INTO dbo.WellnessClassroomMarketingActivities
        (Id, TenantId, Name, ActivityType, TargetType, TargetId, DiscountAmount, DiscountPercent, PreviewVideoSeconds, PreviewArticleBlocks, TriggerSeconds, PopupTitle, PopupCopy, SortOrder, Status, StartsAt, EndsAt)
    VALUES
        (N'class-marketing-new-user-demo', N'default', N'新用户首购立减', N'new_user', N'all', N'', 10, 0, 30, 3, 30, N'首购优惠', N'首次购买养生课堂可享立减优惠。', 2, N'active', SYSUTCDATETIME(), DATEADD(day, 30, SYSUTCDATETIME()));
END
GO
