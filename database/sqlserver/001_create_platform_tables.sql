SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/*
    新库初始化参考脚本。
    生产库结构升级请使用 database/sqlserver/migrations 下的正式迁移脚本，
    API 启动流程不会再自动执行本脚本。
*/

IF OBJECT_ID('dbo.Members', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Members (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        Name NVARCHAR(60) NOT NULL,
        Phone NVARCHAR(20) NOT NULL,
        [Password] NVARCHAR(200) NOT NULL,
        Gender NVARCHAR(10) NOT NULL CONSTRAINT DF_Members_Gender DEFAULT '',
        Birthday NVARCHAR(10) NOT NULL CONSTRAINT DF_Members_Birthday DEFAULT '',
        LevelKey NVARCHAR(50) NOT NULL CONSTRAINT DF_Members_LevelKey DEFAULT 'standard',
        PromotionRole NVARCHAR(32) NOT NULL CONSTRAINT DF_Members_PromotionRole DEFAULT 'normal_user',
        PromotionStatus NVARCHAR(32) NOT NULL CONSTRAINT DF_Members_PromotionStatus DEFAULT 'inactive',
        CityName NVARCHAR(60) NOT NULL CONSTRAINT DF_Members_CityName DEFAULT '',
        InviteCode NVARCHAR(32) NOT NULL CONSTRAINT DF_Members_InviteCode DEFAULT '',
        ReferrerMemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_Members_ReferrerMemberId DEFAULT '',
        CityAgentMemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_Members_CityAgentMemberId DEFAULT '',
        WechatOpenId NVARCHAR(64) NOT NULL CONSTRAINT DF_Members_WechatOpenId DEFAULT '',
        WechatUnionId NVARCHAR(64) NOT NULL CONSTRAINT DF_Members_WechatUnionId DEFAULT '',
        WechatNickname NVARCHAR(80) NOT NULL CONSTRAINT DF_Members_WechatNickname DEFAULT '',
        WechatAvatarUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_Members_WechatAvatarUrl DEFAULT '',
        WechatBoundAt DATETIME2 NULL,
        AddressDetail NVARCHAR(300) NOT NULL CONSTRAINT DF_Members_AddressDetail DEFAULT '',
        CreatedAt DATETIME2 NOT NULL,
        [Role] NVARCHAR(32) NOT NULL CONSTRAINT DF_Members_Role DEFAULT 'member'
    );

    CREATE UNIQUE INDEX IX_Members_Phone ON dbo.Members(Phone);
    EXEC(N'CREATE INDEX IX_Members_WechatOpenId ON dbo.Members(WechatOpenId) WHERE WechatOpenId <> ''''');
END
GO

IF COL_LENGTH('dbo.Members', 'LevelKey') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD LevelKey NVARCHAR(50) NOT NULL CONSTRAINT DF_Members_LevelKey DEFAULT 'standard';
END
GO

IF COL_LENGTH('dbo.Members', 'PromotionRole') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD PromotionRole NVARCHAR(32) NOT NULL CONSTRAINT DF_Members_PromotionRole DEFAULT 'normal_user';
END
GO

IF COL_LENGTH('dbo.Members', 'PromotionStatus') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD PromotionStatus NVARCHAR(32) NOT NULL CONSTRAINT DF_Members_PromotionStatus DEFAULT 'inactive';
END
GO

IF COL_LENGTH('dbo.Members', 'CityName') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD CityName NVARCHAR(60) NOT NULL CONSTRAINT DF_Members_CityName DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Members', 'InviteCode') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD InviteCode NVARCHAR(32) NOT NULL CONSTRAINT DF_Members_InviteCode DEFAULT '';
END
GO

UPDATE dbo.Members
SET InviteCode = UPPER(RIGHT(CONVERT(VARCHAR(40), HASHBYTES('SHA1', Id), 2), 8))
WHERE InviteCode = '';
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = 'IX_Members_InviteCode'
      AND object_id = OBJECT_ID('dbo.Members')
)
BEGIN
    CREATE UNIQUE INDEX IX_Members_InviteCode ON dbo.Members(InviteCode) WHERE InviteCode <> '';
END
GO

IF COL_LENGTH('dbo.Members', 'ReferrerMemberId') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD ReferrerMemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_Members_ReferrerMemberId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Members', 'CityAgentMemberId') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD CityAgentMemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_Members_CityAgentMemberId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Members', 'WechatOpenId') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD WechatOpenId NVARCHAR(64) NOT NULL CONSTRAINT DF_Members_WechatOpenId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Members', 'WechatUnionId') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD WechatUnionId NVARCHAR(64) NOT NULL CONSTRAINT DF_Members_WechatUnionId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Members', 'WechatNickname') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD WechatNickname NVARCHAR(80) NOT NULL CONSTRAINT DF_Members_WechatNickname DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Members', 'WechatAvatarUrl') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD WechatAvatarUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_Members_WechatAvatarUrl DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Members', 'WechatBoundAt') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD WechatBoundAt DATETIME2 NULL;
END
GO

IF COL_LENGTH('dbo.Members', 'AddressDetail') IS NULL
BEGIN
    ALTER TABLE dbo.Members
    ADD AddressDetail NVARCHAR(300) NOT NULL CONSTRAINT DF_Members_AddressDetail DEFAULT '';
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = 'IX_Members_WechatOpenId'
      AND object_id = OBJECT_ID('dbo.Members')
)
BEGIN
    CREATE INDEX IX_Members_WechatOpenId ON dbo.Members(WechatOpenId) WHERE WechatOpenId <> '';
END
GO

IF OBJECT_ID('dbo.MembershipLevels', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MembershipLevels (
        [Key] NVARCHAR(50) NOT NULL PRIMARY KEY,
        Label NVARCHAR(60) NOT NULL,
        Benefits NVARCHAR(300) NOT NULL CONSTRAINT DF_MembershipLevels_Benefits DEFAULT '',
        SortOrder INT NOT NULL
    );
END
GO

IF OBJECT_ID('dbo.MemberCategoryDiscounts', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MemberCategoryDiscounts (
        Id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        LevelKey NVARCHAR(50) NOT NULL,
        CategoryKey NVARCHAR(50) NOT NULL,
        CategoryLabel NVARCHAR(60) NOT NULL CONSTRAINT DF_MemberCategoryDiscounts_CategoryLabel DEFAULT '',
        DiscountRate DECIMAL(5, 2) NOT NULL CONSTRAINT DF_MemberCategoryDiscounts_DiscountRate DEFAULT 100,
        CONSTRAINT FK_MemberCategoryDiscounts_Level FOREIGN KEY (LevelKey) REFERENCES dbo.MembershipLevels([Key])
    );

    CREATE INDEX IX_MemberCategoryDiscounts_LevelKey ON dbo.MemberCategoryDiscounts(LevelKey);
    CREATE UNIQUE INDEX IX_MemberCategoryDiscounts_LevelKey_CategoryKey ON dbo.MemberCategoryDiscounts(LevelKey, CategoryKey);
END
GO

IF OBJECT_ID('dbo.PromotionSettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PromotionSettings (
        Id INT NOT NULL PRIMARY KEY CONSTRAINT DF_PromotionSettings_Id DEFAULT 1,
        PromoterCommissionRate DECIMAL(5, 2) NOT NULL CONSTRAINT DF_PromotionSettings_PromoterCommissionRate DEFAULT 12,
        CityAgentCommissionRate DECIMAL(5, 2) NOT NULL CONSTRAINT DF_PromotionSettings_CityAgentCommissionRate DEFAULT 5,
        InvitePointsReward INT NOT NULL CONSTRAINT DF_PromotionSettings_InvitePointsReward DEFAULT 50,
        SettlementDelayDays INT NOT NULL CONSTRAINT DF_PromotionSettings_SettlementDelayDays DEFAULT 0,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_PromotionSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    INSERT INTO dbo.PromotionSettings (Id, PromoterCommissionRate, CityAgentCommissionRate, InvitePointsReward, SettlementDelayDays, UpdatedAt)
    VALUES (1, 12, 5, 50, 0, SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.ConsultationSettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ConsultationSettings (
        Id INT NOT NULL PRIMARY KEY CONSTRAINT DF_ConsultationSettings_Id DEFAULT 1,
        LiveVideoEnabled BIT NOT NULL CONSTRAINT DF_ConsultationSettings_LiveVideoEnabled DEFAULT 1,
        OnlineChatWelcomeMessage NVARCHAR(500) NOT NULL CONSTRAINT DF_ConsultationSettings_OnlineChatWelcomeMessage DEFAULT N'您好，我是在线食养顾问，已经收到您的咨询。您可以先描述症状、调理需求，或发送舌象图片/视频，我们会尽快为您服务。',
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_ConsultationSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    INSERT INTO dbo.ConsultationSettings (Id, LiveVideoEnabled, OnlineChatWelcomeMessage, UpdatedAt)
    VALUES (1, 1, N'您好，我是在线食养顾问，已经收到您的咨询。您可以先描述症状、调理需求，或发送舌象图片/视频，我们会尽快为您服务。', SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.PaymentSettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PaymentSettings (
        Id INT NOT NULL PRIMARY KEY CONSTRAINT DF_PaymentSettings_Id DEFAULT 1,
        WalletPaymentEnabled BIT NOT NULL CONSTRAINT DF_PaymentSettings_WalletPaymentEnabled DEFAULT 1,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_PaymentSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    INSERT INTO dbo.PaymentSettings (Id, WalletPaymentEnabled, UpdatedAt)
    VALUES (1, 1, SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.TreatmentCycleSettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TreatmentCycleSettings (
        Id INT NOT NULL PRIMARY KEY CONSTRAINT DF_TreatmentCycleSettings_Id DEFAULT 1,
        DefaultDays INT NOT NULL CONSTRAINT DF_TreatmentCycleSettings_DefaultDays DEFAULT 20,
        PromptText NVARCHAR(200) NOT NULL CONSTRAINT DF_TreatmentCycleSettings_PromptText DEFAULT N'客服将根据您的情况给您联系，调整调理周期。',
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_TreatmentCycleSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    INSERT INTO dbo.TreatmentCycleSettings (Id, DefaultDays, PromptText, UpdatedAt)
    VALUES (1, 20, N'客服将根据您的情况给您联系，调整调理周期。', SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.TreatmentCycleOptions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TreatmentCycleOptions (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        Days INT NOT NULL,
        Label NVARCHAR(50) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_TreatmentCycleOptions_SortOrder DEFAULT 1,
        Active BIT NOT NULL CONSTRAINT DF_TreatmentCycleOptions_Active DEFAULT 1,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_TreatmentCycleOptions_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE UNIQUE INDEX IX_TreatmentCycleOptions_Days ON dbo.TreatmentCycleOptions(Days);
    CREATE INDEX IX_TreatmentCycleOptions_Active_SortOrder ON dbo.TreatmentCycleOptions(Active, SortOrder);

    INSERT INTO dbo.TreatmentCycleOptions (Id, Days, Label, SortOrder, Active, UpdatedAt)
    VALUES
        ('cycle-option-10', 10, N'尝试体验装', 1, 1, SYSUTCDATETIME()),
        ('cycle-option-20', 20, N'精准调理周期', 2, 1, SYSUTCDATETIME()),
        ('cycle-option-30', 30, N'慢性调理大周期', 3, 1, SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.MallBulkDiscountSettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MallBulkDiscountSettings (
        Id INT NOT NULL PRIMARY KEY CONSTRAINT DF_MallBulkDiscountSettings_Id DEFAULT 1,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_MallBulkDiscountSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    INSERT INTO dbo.MallBulkDiscountSettings (Id, UpdatedAt)
    VALUES (1, SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.MallBulkDiscountOptions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MallBulkDiscountOptions (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        PackageSize INT NOT NULL,
        Label NVARCHAR(30) NOT NULL,
        DiscountRate DECIMAL(5, 2) NOT NULL CONSTRAINT DF_MallBulkDiscountOptions_DiscountRate DEFAULT 100,
        SortOrder INT NOT NULL CONSTRAINT DF_MallBulkDiscountOptions_SortOrder DEFAULT 1,
        Active BIT NOT NULL CONSTRAINT DF_MallBulkDiscountOptions_Active DEFAULT 1,
        Recommended BIT NOT NULL CONSTRAINT DF_MallBulkDiscountOptions_Recommended DEFAULT 0,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_MallBulkDiscountOptions_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE UNIQUE INDEX IX_MallBulkDiscountOptions_PackageSize ON dbo.MallBulkDiscountOptions(PackageSize);
    CREATE INDEX IX_MallBulkDiscountOptions_Active_SortOrder ON dbo.MallBulkDiscountOptions(Active, SortOrder);

    INSERT INTO dbo.MallBulkDiscountOptions (Id, PackageSize, Label, DiscountRate, SortOrder, Active, Recommended, UpdatedAt)
    VALUES
        ('mall-bulk-1', 1, N'1份装', 98, 1, 1, 0, SYSUTCDATETIME()),
        ('mall-bulk-3', 3, N'3份装', 92, 2, 1, 0, SYSUTCDATETIME()),
        ('mall-bulk-5', 5, N'5份装', 88, 3, 1, 1, SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.TeaAddonGiftSettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TeaAddonGiftSettings (
        Id INT NOT NULL PRIMARY KEY CONSTRAINT DF_TeaAddonGiftSettings_Id DEFAULT 1,
        GlobalFreeEnabled BIT NOT NULL CONSTRAINT DF_TeaAddonGiftSettings_GlobalFreeEnabled DEFAULT 0,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_TeaAddonGiftSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    INSERT INTO dbo.TeaAddonGiftSettings (Id, GlobalFreeEnabled, UpdatedAt)
    VALUES (1, 0, SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.MemberHomeSettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MemberHomeSettings (
        Id INT NOT NULL PRIMARY KEY CONSTRAINT DF_MemberHomeSettings_Id DEFAULT 1,
        BackgroundImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_MemberHomeSettings_BackgroundImageUrl DEFAULT '/assets/member-home-bg.svg',
        BrandLogoImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_MemberHomeSettings_BrandLogoImageUrl DEFAULT '',
        BrandName NVARCHAR(30) NOT NULL CONSTRAINT DF_MemberHomeSettings_BrandName DEFAULT N'一方食养馆',
        BrandDescription NVARCHAR(60) NOT NULL CONSTRAINT DF_MemberHomeSettings_BrandDescription DEFAULT N'一人一方 · 药膳食养会员制',
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_MemberHomeSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    INSERT INTO dbo.MemberHomeSettings (Id, BackgroundImageUrl, BrandLogoImageUrl, BrandName, BrandDescription, UpdatedAt)
    VALUES (1, N'/assets/member-home-bg.svg', N'', N'一方食养馆', N'一人一方 · 药膳食养会员制', SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.SearchHotKeywords', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SearchHotKeywords (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        Keyword NVARCHAR(30) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_SearchHotKeywords_SortOrder DEFAULT 1,
        Active BIT NOT NULL CONSTRAINT DF_SearchHotKeywords_Active DEFAULT 1,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_SearchHotKeywords_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE UNIQUE INDEX IX_SearchHotKeywords_Keyword ON dbo.SearchHotKeywords(Keyword);
    CREATE INDEX IX_SearchHotKeywords_Active_SortOrder ON dbo.SearchHotKeywords(Active, SortOrder);

    INSERT INTO dbo.SearchHotKeywords (Id, Keyword, SortOrder, Active, UpdatedAt)
    VALUES
        ('search-hot-1', N'睡眠', 1, 1, SYSUTCDATETIME()),
        ('search-hot-2', N'脾胃', 2, 1, SYSUTCDATETIME()),
        ('search-hot-3', N'多梦', 3, 1, SYSUTCDATETIME()),
        ('search-hot-4', N'饭后困倦', 4, 1, SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.ConstitutionTypes', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ConstitutionTypes (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_ConstitutionTypes PRIMARY KEY,
        Code NVARCHAR(40) NOT NULL,
        Name NVARCHAR(30) NOT NULL,
        NickName NVARCHAR(30) NOT NULL CONSTRAINT DF_ConstitutionTypes_NickName DEFAULT '',
        CoreFeatures NVARCHAR(300) NOT NULL CONSTRAINT DF_ConstitutionTypes_CoreFeatures DEFAULT '',
        ExternalSigns NVARCHAR(300) NOT NULL CONSTRAINT DF_ConstitutionTypes_ExternalSigns DEFAULT '',
        CommonProblems NVARCHAR(300) NOT NULL CONSTRAINT DF_ConstitutionTypes_CommonProblems DEFAULT '',
        UserFriendlySummary NVARCHAR(300) NOT NULL CONSTRAINT DF_ConstitutionTypes_UserFriendlySummary DEFAULT '',
        SortOrder INT NOT NULL CONSTRAINT DF_ConstitutionTypes_SortOrder DEFAULT 1,
        Active BIT NOT NULL CONSTRAINT DF_ConstitutionTypes_Active DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_ConstitutionTypes_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_ConstitutionTypes_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE UNIQUE INDEX UX_ConstitutionTypes_Code ON dbo.ConstitutionTypes(Code);
    CREATE UNIQUE INDEX UX_ConstitutionTypes_Name ON dbo.ConstitutionTypes(Name);
    CREATE INDEX IX_ConstitutionTypes_Active_SortOrder ON dbo.ConstitutionTypes(Active, SortOrder, Id);

    INSERT INTO dbo.ConstitutionTypes
        (Id, Code, Name, NickName, CoreFeatures, ExternalSigns, CommonProblems, UserFriendlySummary, SortOrder, Active, CreatedAt, UpdatedAt)
    VALUES
        (N'constitution-balanced', N'balanced', N'平和体质', N'平和', N'阴阳平衡，气血充足', N'精力好、面色红润、睡眠好', N'基本无明显问题', N'身体状态良好，属于健康体质', 1, 1, SYSUTCDATETIME(), SYSUTCDATETIME()),
        (N'constitution-qi-deficiency', N'qi_deficiency', N'气虚体质', N'气虚', N'气不足，能量偏低', N'容易疲劳、气短、动则出汗', N'免疫力低、易感冒、乏力', N'容易疲劳，属于亚健康体质', 2, 1, SYSUTCDATETIME(), SYSUTCDATETIME()),
        (N'constitution-yang-deficiency', N'yang_deficiency', N'阳虚体质', N'阳虚', N'阳气不足，偏寒', N'手脚冰凉、怕冷、喜热饮', N'腹泻、精神差、宫寒', N'身体偏寒，属于怕冷体质', 3, 1, SYSUTCDATETIME(), SYSUTCDATETIME()),
        (N'constitution-yin-deficiency', N'yin_deficiency', N'阴虚体质', N'阴虚', N'阴液不足，虚火上升', N'口干、手脚心热、失眠', N'上火、烦躁、睡眠差', N'容易燥热，属于虚火体质', 4, 1, SYSUTCDATETIME(), SYSUTCDATETIME()),
        (N'constitution-phlegm-dampness', N'phlegm_dampness', N'痰湿体质', N'痰湿', N'湿气重，代谢差', N'偏胖、身体沉重、爱困', N'肥胖、油腻、痰多', N'湿气重，属于易胖体质', 5, 1, SYSUTCDATETIME(), SYSUTCDATETIME()),
        (N'constitution-damp-heat', N'damp_heat', N'湿热体质', N'湿热', N'湿+热并存', N'长痘、出油多、口苦', N'上火、口臭、炎症', N'容易上火，属于湿热体质', 6, 1, SYSUTCDATETIME(), SYSUTCDATETIME()),
        (N'constitution-blood-stasis', N'blood_stasis', N'血瘀体质', N'血瘀', N'气血运行不畅', N'面色暗、有斑、唇暗', N'痛经、刺痛、结节风险', N'循环差，属于瘀堵体质', 7, 1, SYSUTCDATETIME(), SYSUTCDATETIME()),
        (N'constitution-qi-stagnation', N'qi_stagnation', N'气郁体质', N'气郁', N'气机不畅，情绪压抑', N'爱叹气、胸闷、压力大', N'失眠、焦虑、结节风险', N'压力大，属于情绪体质', 8, 1, SYSUTCDATETIME(), SYSUTCDATETIME()),
        (N'constitution-special-diathesis', N'special_diathesis', N'特禀体质', N'特禀', N'体质敏感，易过敏', N'鼻炎、皮肤敏感、过敏反复', N'过敏、免疫异常', N'容易过敏，属于敏感体质', 9, 1, SYSUTCDATETIME(), SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.FoodMedicineMaterials', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.FoodMedicineMaterials (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_FoodMedicineMaterials PRIMARY KEY,
        Name NVARCHAR(60) NOT NULL,
        AliasNames NVARCHAR(300) NOT NULL CONSTRAINT DF_FoodMedicineMaterials_AliasNames DEFAULT '',
        OfficialSourceBatch NVARCHAR(40) NOT NULL,
        Category NVARCHAR(40) NOT NULL,
        ImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_FoodMedicineMaterials_ImageUrl DEFAULT '',
        NatureFlavor NVARCHAR(80) NOT NULL CONSTRAINT DF_FoodMedicineMaterials_NatureFlavor DEFAULT '',
        TraditionalDirection NVARCHAR(200) NOT NULL,
        PlainEffectSummary NVARCHAR(500) NOT NULL,
        SuitableFor NVARCHAR(500) NOT NULL,
        UsageSuggestion NVARCHAR(500) NOT NULL,
        Cautions NVARCHAR(600) NOT NULL,
        NotForMedicalClaim NVARCHAR(100) NOT NULL CONSTRAINT DF_FoodMedicineMaterials_NotForMedicalClaim DEFAULT N'本信息仅作食疗科普，不替代诊疗建议',
        SortOrder INT NOT NULL CONSTRAINT DF_FoodMedicineMaterials_SortOrder DEFAULT 1,
        Active BIT NOT NULL CONSTRAINT DF_FoodMedicineMaterials_Active DEFAULT 1,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_FoodMedicineMaterials_UpdatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE UNIQUE INDEX IX_FoodMedicineMaterials_Name ON dbo.FoodMedicineMaterials(Name);
    CREATE INDEX IX_FoodMedicineMaterials_Category_Batch ON dbo.FoodMedicineMaterials(Category, OfficialSourceBatch, Active, SortOrder);
END
GO

IF OBJECT_ID('dbo.FoodMedicineMaterialTags', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.FoodMedicineMaterialTags (
        MaterialId NVARCHAR(50) NOT NULL,
        Tag NVARCHAR(40) NOT NULL,
        CONSTRAINT PK_FoodMedicineMaterialTags PRIMARY KEY (MaterialId, Tag),
        CONSTRAINT FK_FoodMedicineMaterialTags_Material FOREIGN KEY (MaterialId) REFERENCES dbo.FoodMedicineMaterials(Id) ON DELETE CASCADE
    );

    CREATE INDEX IX_FoodMedicineMaterialTags_Tag ON dbo.FoodMedicineMaterialTags(Tag, MaterialId);
END
GO

IF OBJECT_ID('dbo.PromotionApplications', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PromotionApplications (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        MemberId NVARCHAR(50) NOT NULL,
        ApplicationType NVARCHAR(32) NOT NULL,
        CityName NVARCHAR(60) NOT NULL CONSTRAINT DF_PromotionApplications_CityName DEFAULT '',
        Reason NVARCHAR(300) NOT NULL CONSTRAINT DF_PromotionApplications_Reason DEFAULT '',
        [Status] NVARCHAR(32) NOT NULL CONSTRAINT DF_PromotionApplications_Status DEFAULT 'pending',
        ReviewedBy NVARCHAR(50) NOT NULL CONSTRAINT DF_PromotionApplications_ReviewedBy DEFAULT '',
        ReviewNote NVARCHAR(300) NOT NULL CONSTRAINT DF_PromotionApplications_ReviewNote DEFAULT '',
        CreatedAt DATETIME2 NOT NULL,
        ReviewedAt DATETIME2 NULL,
        CONSTRAINT FK_PromotionApplications_Member FOREIGN KEY (MemberId) REFERENCES dbo.Members(Id)
    );

    CREATE INDEX IX_PromotionApplications_MemberId ON dbo.PromotionApplications(MemberId);
    CREATE INDEX IX_PromotionApplications_Status ON dbo.PromotionApplications([Status]);
END
GO

IF OBJECT_ID('dbo.CommissionSettlements', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.CommissionSettlements (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        BeneficiaryMemberId NVARCHAR(50) NOT NULL,
        TotalAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_CommissionSettlements_TotalAmount DEFAULT 0,
        [Status] NVARCHAR(32) NOT NULL CONSTRAINT DF_CommissionSettlements_Status DEFAULT 'completed',
        TransferredToWallet BIT NOT NULL CONSTRAINT DF_CommissionSettlements_TransferredToWallet DEFAULT 0,
        WalletTransferredAt DATETIME2 NULL,
        WalletTransferRecordId NVARCHAR(50) NOT NULL CONSTRAINT DF_CommissionSettlements_WalletTransferRecordId DEFAULT '',
        CreatedAt DATETIME2 NOT NULL,
        CompletedAt DATETIME2 NULL,
        CONSTRAINT FK_CommissionSettlements_Member FOREIGN KEY (BeneficiaryMemberId) REFERENCES dbo.Members(Id)
    );

    CREATE INDEX IX_CommissionSettlements_BeneficiaryMemberId ON dbo.CommissionSettlements(BeneficiaryMemberId);
END
GO

IF COL_LENGTH('dbo.CommissionSettlements', 'TransferredToWallet') IS NULL
BEGIN
    ALTER TABLE dbo.CommissionSettlements
    ADD TransferredToWallet BIT NOT NULL CONSTRAINT DF_CommissionSettlements_TransferredToWallet DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.CommissionSettlements', 'WalletTransferredAt') IS NULL
BEGIN
    ALTER TABLE dbo.CommissionSettlements
    ADD WalletTransferredAt DATETIME2 NULL;
END
GO

IF COL_LENGTH('dbo.CommissionSettlements', 'WalletTransferRecordId') IS NULL
BEGIN
    ALTER TABLE dbo.CommissionSettlements
    ADD WalletTransferRecordId NVARCHAR(50) NOT NULL CONSTRAINT DF_CommissionSettlements_WalletTransferRecordId DEFAULT '';
END
GO

IF OBJECT_ID('dbo.WalletAccounts', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WalletAccounts (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        MemberId NVARCHAR(50) NOT NULL,
        AvailableBalance DECIMAL(12, 2) NOT NULL CONSTRAINT DF_WalletAccounts_AvailableBalance DEFAULT 0,
        TotalInAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_WalletAccounts_TotalInAmount DEFAULT 0,
        TotalOutAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_WalletAccounts_TotalOutAmount DEFAULT 0,
        CreatedAt DATETIME2 NOT NULL,
        UpdatedAt DATETIME2 NOT NULL,
        CONSTRAINT FK_WalletAccounts_Member FOREIGN KEY (MemberId) REFERENCES dbo.Members(Id)
    );

    CREATE UNIQUE INDEX IX_WalletAccounts_MemberId ON dbo.WalletAccounts(MemberId);
END
GO

IF OBJECT_ID('dbo.WalletTransactions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WalletTransactions (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        WalletAccountId NVARCHAR(50) NOT NULL,
        MemberId NVARCHAR(50) NOT NULL,
        [Type] NVARCHAR(32) NOT NULL,
        Amount DECIMAL(12, 2) NOT NULL,
        BalanceAfter DECIMAL(12, 2) NOT NULL CONSTRAINT DF_WalletTransactions_BalanceAfter DEFAULT 0,
        Direction NVARCHAR(32) NOT NULL CONSTRAINT DF_WalletTransactions_Direction DEFAULT 'in',
        ReferenceType NVARCHAR(32) NOT NULL CONSTRAINT DF_WalletTransactions_ReferenceType DEFAULT '',
        ReferenceId NVARCHAR(50) NOT NULL CONSTRAINT DF_WalletTransactions_ReferenceId DEFAULT '',
        Remark NVARCHAR(300) NOT NULL CONSTRAINT DF_WalletTransactions_Remark DEFAULT '',
        CreatedAt DATETIME2 NOT NULL,
        CONSTRAINT FK_WalletTransactions_WalletAccount FOREIGN KEY (WalletAccountId) REFERENCES dbo.WalletAccounts(Id),
        CONSTRAINT FK_WalletTransactions_Member FOREIGN KEY (MemberId) REFERENCES dbo.Members(Id)
    );

    CREATE INDEX IX_WalletTransactions_WalletAccountId_CreatedAt ON dbo.WalletTransactions(WalletAccountId, CreatedAt DESC);
    CREATE INDEX IX_WalletTransactions_MemberId_CreatedAt ON dbo.WalletTransactions(MemberId, CreatedAt DESC);
    CREATE INDEX IX_WalletTransactions_Type ON dbo.WalletTransactions([Type]);
END
GO

IF OBJECT_ID('dbo.WalletTransferRecords', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WalletTransferRecords (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        SettlementId NVARCHAR(50) NOT NULL,
        MemberId NVARCHAR(50) NOT NULL,
        WalletAccountId NVARCHAR(50) NOT NULL,
        WalletTransactionId NVARCHAR(50) NOT NULL,
        Amount DECIMAL(12, 2) NOT NULL,
        CreatedAt DATETIME2 NOT NULL,
        CONSTRAINT FK_WalletTransferRecords_Settlement FOREIGN KEY (SettlementId) REFERENCES dbo.CommissionSettlements(Id),
        CONSTRAINT FK_WalletTransferRecords_Member FOREIGN KEY (MemberId) REFERENCES dbo.Members(Id),
        CONSTRAINT FK_WalletTransferRecords_WalletAccount FOREIGN KEY (WalletAccountId) REFERENCES dbo.WalletAccounts(Id)
    );

    CREATE UNIQUE INDEX IX_WalletTransferRecords_SettlementId ON dbo.WalletTransferRecords(SettlementId);
    CREATE INDEX IX_WalletTransferRecords_MemberId ON dbo.WalletTransferRecords(MemberId);
END
GO

IF OBJECT_ID('dbo.CommissionRecords', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.CommissionRecords (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        PaymentId NVARCHAR(50) NOT NULL CONSTRAINT DF_CommissionRecords_PaymentId DEFAULT '',
        FulfillmentId NVARCHAR(50) NOT NULL CONSTRAINT DF_CommissionRecords_FulfillmentId DEFAULT '',
        SessionId NVARCHAR(50) NOT NULL CONSTRAINT DF_CommissionRecords_SessionId DEFAULT '',
        SourceMemberId NVARCHAR(50) NOT NULL,
        BeneficiaryMemberId NVARCHAR(50) NOT NULL,
        [Level] INT NOT NULL,
        BeneficiaryRole NVARCHAR(32) NOT NULL CONSTRAINT DF_CommissionRecords_BeneficiaryRole DEFAULT '',
        CityName NVARCHAR(60) NOT NULL CONSTRAINT DF_CommissionRecords_CityName DEFAULT '',
        Amount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_CommissionRecords_Amount DEFAULT 0,
        [Status] NVARCHAR(32) NOT NULL CONSTRAINT DF_CommissionRecords_Status DEFAULT 'frozen',
        CreatedAt DATETIME2 NOT NULL,
        AvailableAt DATETIME2 NULL,
        SettledAt DATETIME2 NULL,
        SettlementId NVARCHAR(50) NOT NULL CONSTRAINT DF_CommissionRecords_SettlementId DEFAULT '',
        CONSTRAINT FK_CommissionRecords_SourceMember FOREIGN KEY (SourceMemberId) REFERENCES dbo.Members(Id),
        CONSTRAINT FK_CommissionRecords_BeneficiaryMember FOREIGN KEY (BeneficiaryMemberId) REFERENCES dbo.Members(Id)
    );

    CREATE INDEX IX_CommissionRecords_BeneficiaryMemberId ON dbo.CommissionRecords(BeneficiaryMemberId);
    CREATE INDEX IX_CommissionRecords_Status ON dbo.CommissionRecords([Status]);
END
GO

IF OBJECT_ID('dbo.PointRecords', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PointRecords (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        PaymentId NVARCHAR(50) NOT NULL CONSTRAINT DF_PointRecords_PaymentId DEFAULT '',
        SourceMemberId NVARCHAR(50) NOT NULL,
        BeneficiaryMemberId NVARCHAR(50) NOT NULL,
        Points INT NOT NULL CONSTRAINT DF_PointRecords_Points DEFAULT 0,
        [Status] NVARCHAR(32) NOT NULL CONSTRAINT DF_PointRecords_Status DEFAULT 'frozen',
        CreatedAt DATETIME2 NOT NULL,
        AvailableAt DATETIME2 NULL,
        CONSTRAINT FK_PointRecords_SourceMember FOREIGN KEY (SourceMemberId) REFERENCES dbo.Members(Id),
        CONSTRAINT FK_PointRecords_BeneficiaryMember FOREIGN KEY (BeneficiaryMemberId) REFERENCES dbo.Members(Id)
    );

    CREATE INDEX IX_PointRecords_BeneficiaryMemberId ON dbo.PointRecords(BeneficiaryMemberId);
    CREATE INDEX IX_PointRecords_Status ON dbo.PointRecords([Status]);
END
GO

IF OBJECT_ID('dbo.Consultants', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Consultants (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        Name NVARCHAR(60) NOT NULL,
        Account NVARCHAR(50) NOT NULL,
        [Password] NVARCHAR(200) NOT NULL,
        [Role] NVARCHAR(32) NOT NULL CONSTRAINT DF_Consultants_Role DEFAULT 'consultant',
        [Status] NVARCHAR(32) NOT NULL CONSTRAINT DF_Consultants_Status DEFAULT 'available'
    );

    CREATE UNIQUE INDEX IX_Consultants_Account ON dbo.Consultants(Account);
END
GO

IF OBJECT_ID('dbo.AdminUsers', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.AdminUsers (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        Name NVARCHAR(60) NOT NULL,
        Account NVARCHAR(50) NOT NULL,
        [Password] NVARCHAR(200) NOT NULL,
        [Role] NVARCHAR(32) NOT NULL CONSTRAINT DF_AdminUsers_Role DEFAULT 'admin'
    );

    CREATE UNIQUE INDEX IX_AdminUsers_Account ON dbo.AdminUsers(Account);
END
GO

IF OBJECT_ID('dbo.SyndromeCategories', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SyndromeCategories (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        Name NVARCHAR(60) NOT NULL,
        SortOrder INT NOT NULL,
        Description NVARCHAR(200) NOT NULL CONSTRAINT DF_SyndromeCategories_Description DEFAULT '',
        LogoImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_SyndromeCategories_LogoImageUrl DEFAULT '',
        HomeGroup NVARCHAR(32) NOT NULL CONSTRAINT DF_SyndromeCategories_HomeGroup DEFAULT 'common_disease',
        FunctionDescriptionEnabled BIT NOT NULL CONSTRAINT DF_SyndromeCategories_FunctionDescriptionEnabled DEFAULT 0,
        FunctionDescriptionHtml NVARCHAR(2000) NOT NULL CONSTRAINT DF_SyndromeCategories_FunctionDescriptionHtml DEFAULT '',
        Active BIT NOT NULL
    );
END
GO

IF COL_LENGTH('dbo.SyndromeCategories', 'Description') IS NULL
BEGIN
    ALTER TABLE dbo.SyndromeCategories
    ADD Description NVARCHAR(200) NOT NULL CONSTRAINT DF_SyndromeCategories_Description DEFAULT '';
END
GO

IF COL_LENGTH('dbo.SyndromeCategories', 'LogoImageUrl') IS NULL
BEGIN
    ALTER TABLE dbo.SyndromeCategories
    ADD LogoImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_SyndromeCategories_LogoImageUrl DEFAULT '';
END
GO

IF COL_LENGTH('dbo.SyndromeCategories', 'HomeGroup') IS NULL
BEGIN
    ALTER TABLE dbo.SyndromeCategories
    ADD HomeGroup NVARCHAR(32) NOT NULL CONSTRAINT DF_SyndromeCategories_HomeGroup DEFAULT 'common_disease';

    EXEC sp_executesql N'
    UPDATE dbo.SyndromeCategories
    SET HomeGroup = ''viscera''
    WHERE Name LIKE N''%肝%''
       OR Name LIKE N''%心%''
       OR Name LIKE N''%脾%''
       OR Name LIKE N''%肺%''
       OR Name LIKE N''%肾%''
       OR Name LIKE N''%胆%''
       OR Name LIKE N''%胃%''
       OR Name LIKE N''%大肠%''
       OR Name LIKE N''%小肠%''
       OR Name LIKE N''%膀胱%''
       OR Name LIKE N''%三焦%''
       OR Name LIKE N''%脾胃%'';
    ';
END
GO

IF COL_LENGTH('dbo.SyndromeCategories', 'FunctionDescriptionEnabled') IS NULL
BEGIN
    ALTER TABLE dbo.SyndromeCategories
    ADD FunctionDescriptionEnabled BIT NOT NULL CONSTRAINT DF_SyndromeCategories_FunctionDescriptionEnabled DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.SyndromeCategories', 'FunctionDescriptionHtml') IS NULL
BEGIN
    ALTER TABLE dbo.SyndromeCategories
    ADD FunctionDescriptionHtml NVARCHAR(2000) NOT NULL CONSTRAINT DF_SyndromeCategories_FunctionDescriptionHtml DEFAULT '';
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SyndromeCategories_HomeGroup_Active_SortOrder' AND object_id = OBJECT_ID('dbo.SyndromeCategories'))
BEGIN
    CREATE INDEX IX_SyndromeCategories_HomeGroup_Active_SortOrder
    ON dbo.SyndromeCategories (HomeGroup, Active, SortOrder);
END
GO

IF OBJECT_ID('dbo.SyndromeChildCategories', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SyndromeChildCategories (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        CategoryId NVARCHAR(50) NOT NULL,
        Name NVARCHAR(60) NOT NULL,
        SortOrder INT NOT NULL,
        Description NVARCHAR(200) NOT NULL CONSTRAINT DF_SyndromeChildCategories_Description DEFAULT '',
        LogoImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_SyndromeChildCategories_LogoImageUrl DEFAULT '',
        TongueImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_SyndromeChildCategories_TongueImageUrl DEFAULT '',
        TongueDescription NVARCHAR(500) NOT NULL CONSTRAINT DF_SyndromeChildCategories_TongueDescription DEFAULT '',
        TongueImageIsUniqueDiagnosis BIT NOT NULL CONSTRAINT DF_SyndromeChildCategories_TongueImageIsUniqueDiagnosis DEFAULT 0,
        Active BIT NOT NULL,
        CONSTRAINT FK_SyndromeChildCategories_Category FOREIGN KEY (CategoryId) REFERENCES dbo.SyndromeCategories(Id)
    );

    CREATE INDEX IX_SyndromeChildCategories_CategoryId ON dbo.SyndromeChildCategories(CategoryId);
END
GO

IF COL_LENGTH('dbo.SyndromeChildCategories', 'Description') IS NULL
BEGIN
    ALTER TABLE dbo.SyndromeChildCategories
    ADD Description NVARCHAR(200) NOT NULL CONSTRAINT DF_SyndromeChildCategories_Description DEFAULT '';
END
GO

IF COL_LENGTH('dbo.SyndromeChildCategories', 'TongueImageUrl') IS NULL
BEGIN
    ALTER TABLE dbo.SyndromeChildCategories
    ADD TongueImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_SyndromeChildCategories_TongueImageUrl DEFAULT '';
END
GO

IF COL_LENGTH('dbo.SyndromeChildCategories', 'LogoImageUrl') IS NULL
BEGIN
    ALTER TABLE dbo.SyndromeChildCategories
    ADD LogoImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_SyndromeChildCategories_LogoImageUrl DEFAULT '';
END
GO

IF COL_LENGTH('dbo.SyndromeChildCategories', 'TongueDescription') IS NULL
BEGIN
    ALTER TABLE dbo.SyndromeChildCategories
    ADD TongueDescription NVARCHAR(500) NOT NULL CONSTRAINT DF_SyndromeChildCategories_TongueDescription DEFAULT '';
END
GO

IF COL_LENGTH('dbo.SyndromeChildCategories', 'TongueImageIsUniqueDiagnosis') IS NULL
BEGIN
    ALTER TABLE dbo.SyndromeChildCategories
    ADD TongueImageIsUniqueDiagnosis BIT NOT NULL CONSTRAINT DF_SyndromeChildCategories_TongueImageIsUniqueDiagnosis DEFAULT 0;
END
GO

IF OBJECT_ID('dbo.ExtraSymptoms', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ExtraSymptoms (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        SecondaryCategoryId NVARCHAR(50) NOT NULL,
        Name NVARCHAR(60) NOT NULL,
        Active BIT NOT NULL CONSTRAINT DF_ExtraSymptoms_Active DEFAULT 1,
        SortOrder INT NOT NULL CONSTRAINT DF_ExtraSymptoms_SortOrder DEFAULT 1,
        Remark NVARCHAR(300) NOT NULL CONSTRAINT DF_ExtraSymptoms_Remark DEFAULT '',
        CONSTRAINT FK_ExtraSymptoms_SecondaryCategory FOREIGN KEY (SecondaryCategoryId) REFERENCES dbo.SyndromeChildCategories(Id)
    );

    CREATE INDEX IX_ExtraSymptoms_SecondaryCategoryId ON dbo.ExtraSymptoms(SecondaryCategoryId);
END
GO

IF OBJECT_ID('dbo.CommonSymptoms', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.CommonSymptoms (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        SecondaryCategoryId NVARCHAR(50) NOT NULL,
        Name NVARCHAR(60) NOT NULL,
        Active BIT NOT NULL CONSTRAINT DF_CommonSymptoms_Active DEFAULT 1,
        SortOrder INT NOT NULL CONSTRAINT DF_CommonSymptoms_SortOrder DEFAULT 1,
        Remark NVARCHAR(300) NOT NULL CONSTRAINT DF_CommonSymptoms_Remark DEFAULT '',
        IsUniqueDiagnosis BIT NOT NULL CONSTRAINT DF_CommonSymptoms_IsUniqueDiagnosis DEFAULT 0,
        CONSTRAINT FK_CommonSymptoms_SecondaryCategory FOREIGN KEY (SecondaryCategoryId) REFERENCES dbo.SyndromeChildCategories(Id)
    );

    CREATE INDEX IX_CommonSymptoms_SecondaryCategoryId_SortOrder ON dbo.CommonSymptoms(SecondaryCategoryId, SortOrder, Id);
END
GO

IF COL_LENGTH('dbo.CommonSymptoms', 'IsUniqueDiagnosis') IS NULL
BEGIN
    ALTER TABLE dbo.CommonSymptoms
    ADD IsUniqueDiagnosis BIT NOT NULL CONSTRAINT DF_CommonSymptoms_IsUniqueDiagnosis DEFAULT 0;
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.ExtraSymptoms)
BEGIN
    INSERT INTO dbo.ExtraSymptoms (Id, SecondaryCategoryId, Name, Active, SortOrder, Remark)
    VALUES
    ('extra-1', 'cat-secondary-1', N'饭后困倦', 1, 1, N''),
    ('extra-2', 'cat-secondary-1', N'腹胀隐隐', 1, 2, N''),
    ('extra-3', 'cat-secondary-1', N'舌边齿痕', 1, 3, N''),
    ('extra-4', 'cat-secondary-2', N'食欲偏弱', 1, 1, N''),
    ('extra-5', 'cat-secondary-2', N'饭量减少', 1, 2, N''),
    ('extra-6', 'cat-secondary-2', N'进食后腹满', 1, 3, N''),
    ('extra-7', 'cat-secondary-3', N'嗳气较多', 1, 1, N''),
    ('extra-8', 'cat-secondary-3', N'胃口不佳', 1, 2, N''),
    ('extra-9', 'cat-secondary-3', N'腹部发满', 1, 3, N''),
    ('extra-10', 'cat-secondary-4', N'入睡超过30分钟', 1, 1, N''),
    ('extra-11', 'cat-secondary-4', N'夜间翻来覆去', 1, 2, N''),
    ('extra-12', 'cat-secondary-4', N'心烦难安', 1, 3, N''),
    ('extra-13', 'cat-secondary-5', N'醒后口干', 1, 1, N''),
    ('extra-14', 'cat-secondary-5', N'多梦易醒', 1, 2, N''),
    ('extra-15', 'cat-secondary-5', N'夜间盗汗', 1, 3, N''),
    ('extra-16', 'cat-secondary-6', N'晨起头昏', 1, 1, N''),
    ('extra-17', 'cat-secondary-6', N'醒后乏力', 1, 2, N''),
    ('extra-18', 'cat-secondary-6', N'白天犯困', 1, 3, N''),
    ('extra-19', 'cat-secondary-7', N'说话无力', 1, 1, N''),
    ('extra-20', 'cat-secondary-7', N'面色少华', 1, 2, N''),
    ('extra-21', 'cat-secondary-7', N'头昏易疲', 1, 3, N''),
    ('extra-22', 'cat-secondary-8', N'稍动即累', 1, 1, N''),
    ('extra-23', 'cat-secondary-8', N'午后困倦', 1, 2, N''),
    ('extra-24', 'cat-secondary-8', N'恢复较慢', 1, 3, N''),
    ('extra-25', 'cat-secondary-9', N'唇色偏淡', 1, 1, N''),
    ('extra-26', 'cat-secondary-9', N'面色发黄', 1, 2, N''),
    ('extra-27', 'cat-secondary-9', N'气色不足', 1, 3, N''),
    ('extra-28', 'cat-secondary-10', N'经前腹胀', 1, 1, N''),
    ('extra-29', 'cat-secondary-10', N'腰腹酸胀', 1, 2, N''),
    ('extra-30', 'cat-secondary-10', N'情绪波动', 1, 3, N''),
    ('extra-31', 'cat-secondary-11', N'手脚偏冷', 1, 1, N''),
    ('extra-32', 'cat-secondary-11', N'痛经明显', 1, 2, N''),
    ('extra-33', 'cat-secondary-11', N'喜热饮', 1, 3, N''),
    ('extra-34', 'cat-secondary-12', N'体力恢复慢', 1, 1, N''),
    ('extra-35', 'cat-secondary-12', N'腰酸乏力', 1, 2, N''),
    ('extra-36', 'cat-secondary-12', N'睡眠不足', 1, 3, N''),
    ('extra-37', 'cat-secondary-13', N'身体困重', 1, 1, N''),
    ('extra-38', 'cat-secondary-13', N'大便黏滞', 1, 2, N''),
    ('extra-39', 'cat-secondary-13', N'舌苔厚腻', 1, 3, N''),
    ('extra-40', 'cat-secondary-14', N'饭后发困', 1, 1, N''),
    ('extra-41', 'cat-secondary-14', N'腰腹赘肉', 1, 2, N''),
    ('extra-42', 'cat-secondary-14', N'食欲偏旺', 1, 3, N''),
    ('extra-43', 'cat-secondary-15', N'体重波动', 1, 1, N''),
    ('extra-44', 'cat-secondary-15', N'饮食不规律', 1, 2, N''),
    ('extra-45', 'cat-secondary-15', N'运动较少', 1, 3, N'');
END
GO

IF OBJECT_ID('dbo.CustomerFeedbacks', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerFeedbacks (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        PrimaryCategoryId NVARCHAR(50) NOT NULL,
        SecondaryCategoryId NVARCHAR(50) NOT NULL,
        AnonymousName NVARCHAR(60) NOT NULL,
        AgeRange NVARCHAR(20) NOT NULL CONSTRAINT DF_CustomerFeedbacks_AgeRange DEFAULT '',
        DirectionText NVARCHAR(100) NOT NULL CONSTRAINT DF_CustomerFeedbacks_DirectionText DEFAULT '',
        CycleText NVARCHAR(50) NOT NULL CONSTRAINT DF_CustomerFeedbacks_CycleText DEFAULT '',
        StartTreatmentAt DATETIME2 NULL,
        Title NVARCHAR(100) NOT NULL,
        Summary NVARCHAR(300) NOT NULL CONSTRAINT DF_CustomerFeedbacks_Summary DEFAULT '',
        Content NVARCHAR(1000) NOT NULL,
        EffectTags NVARCHAR(300) NOT NULL CONSTRAINT DF_CustomerFeedbacks_EffectTags DEFAULT '',
        SortOrder INT NOT NULL CONSTRAINT DF_CustomerFeedbacks_SortOrder DEFAULT 1,
        Featured BIT NOT NULL CONSTRAINT DF_CustomerFeedbacks_Featured DEFAULT 1,
        Active BIT NOT NULL CONSTRAINT DF_CustomerFeedbacks_Active DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_CustomerFeedbacks_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_CustomerFeedbacks_UpdatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_CustomerFeedbacks_PrimaryCategory FOREIGN KEY (PrimaryCategoryId) REFERENCES dbo.SyndromeCategories(Id),
        CONSTRAINT FK_CustomerFeedbacks_SecondaryCategory FOREIGN KEY (SecondaryCategoryId) REFERENCES dbo.SyndromeChildCategories(Id)
    );

    CREATE INDEX IX_CustomerFeedbacks_Category ON dbo.CustomerFeedbacks(PrimaryCategoryId, SecondaryCategoryId, Active, Featured, SortOrder);
    CREATE INDEX IX_CustomerFeedbacks_Status ON dbo.CustomerFeedbacks(Active, Featured, SortOrder, UpdatedAt);
END
GO

IF OBJECT_ID('dbo.CustomerFeedbackMedia', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerFeedbackMedia (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        FeedbackId NVARCHAR(50) NOT NULL,
        MediaType NVARCHAR(20) NOT NULL,
        MediaStage NVARCHAR(20) NOT NULL CONSTRAINT DF_CustomerFeedbackMedia_MediaStage DEFAULT 'before',
        StorageUrl NVARCHAR(500) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_CustomerFeedbackMedia_SortOrder DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_CustomerFeedbackMedia_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_CustomerFeedbackMedia_Feedback FOREIGN KEY (FeedbackId) REFERENCES dbo.CustomerFeedbacks(Id)
    );

    CREATE INDEX IX_CustomerFeedbackMedia_Feedback ON dbo.CustomerFeedbackMedia(FeedbackId, SortOrder, CreatedAt);
END
GO

IF OBJECT_ID('dbo.CustomerFeedbackSymptomLinks', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.CustomerFeedbackSymptomLinks (
        Id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        FeedbackId NVARCHAR(50) NOT NULL,
        SymptomType NVARCHAR(20) NOT NULL,
        SymptomId NVARCHAR(50) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_CustomerFeedbackSymptomLinks_SortOrder DEFAULT 1,
        CONSTRAINT FK_CustomerFeedbackSymptomLinks_Feedback FOREIGN KEY (FeedbackId) REFERENCES dbo.CustomerFeedbacks(Id)
    );

    CREATE UNIQUE INDEX UX_CustomerFeedbackSymptomLinks_Feedback_Symptom ON dbo.CustomerFeedbackSymptomLinks(FeedbackId, SymptomType, SymptomId);
    CREATE INDEX IX_CustomerFeedbackSymptomLinks_Symptom ON dbo.CustomerFeedbackSymptomLinks(SymptomType, SymptomId);
END
GO

IF OBJECT_ID('dbo.Products', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.Products (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        Sku NVARCHAR(50) NOT NULL,
        ProductNumber NVARCHAR(4) NOT NULL,
        Name NVARCHAR(60) NOT NULL,
        [Line] NVARCHAR(50) NOT NULL,
        Price DECIMAL(12, 2) NOT NULL,
        BaseSalesCount INT NOT NULL CONSTRAINT DF_Products_BaseSalesCount DEFAULT 0,
        SortOrder INT NOT NULL CONSTRAINT DF_Products_SortOrder DEFAULT 1,
        PrimaryCategoryId NVARCHAR(50) NOT NULL CONSTRAINT DF_Products_PrimaryCategoryId DEFAULT '',
        SecondaryCategoryId NVARCHAR(50) NOT NULL CONSTRAINT DF_Products_SecondaryCategoryId DEFAULT '',
        SuitableFor NVARCHAR(300) NOT NULL CONSTRAINT DF_Products_SuitableFor DEFAULT '',
        Contraindications NVARCHAR(300) NOT NULL CONSTRAINT DF_Products_Contraindications DEFAULT '',
        HomeRecommended BIT NOT NULL CONSTRAINT DF_Products_HomeRecommended DEFAULT 0,
        HomeRecommendSortOrder INT NOT NULL CONSTRAINT DF_Products_HomeRecommendSortOrder DEFAULT 999,
        HomeRecommendBadge NVARCHAR(30) NOT NULL CONSTRAINT DF_Products_HomeRecommendBadge DEFAULT '',
        HomeRecommendText NVARCHAR(120) NOT NULL CONSTRAINT DF_Products_HomeRecommendText DEFAULT '',
        TeaAddonGiftEnabled BIT NOT NULL CONSTRAINT DF_Products_TeaAddonGiftEnabled DEFAULT 0,
        Active BIT NOT NULL,
        CreatedAt DATETIME2 NOT NULL
    );

    CREATE UNIQUE INDEX IX_Products_Sku ON dbo.Products(Sku);
    CREATE UNIQUE INDEX IX_Products_ProductNumber ON dbo.Products(ProductNumber);
    CREATE INDEX IX_Products_Line ON dbo.Products([Line]);
    CREATE INDEX IX_Products_HomeRecommended ON dbo.Products(HomeRecommended, HomeRecommendSortOrder);
END
GO

IF COL_LENGTH('dbo.Products', 'BaseSalesCount') IS NULL
BEGIN
    ALTER TABLE dbo.Products
    ADD BaseSalesCount INT NOT NULL CONSTRAINT DF_Products_BaseSalesCount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.Products', 'SortOrder') IS NULL
BEGIN
    ALTER TABLE dbo.Products
    ADD SortOrder INT NOT NULL CONSTRAINT DF_Products_SortOrder DEFAULT 1;
END
GO

IF COL_LENGTH('dbo.Products', 'PrimaryCategoryId') IS NULL
BEGIN
    ALTER TABLE dbo.Products
    ADD PrimaryCategoryId NVARCHAR(50) NOT NULL CONSTRAINT DF_Products_PrimaryCategoryId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Products', 'SecondaryCategoryId') IS NULL
BEGIN
    ALTER TABLE dbo.Products
    ADD SecondaryCategoryId NVARCHAR(50) NOT NULL CONSTRAINT DF_Products_SecondaryCategoryId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Products', 'HomeRecommended') IS NULL
BEGIN
    ALTER TABLE dbo.Products
    ADD HomeRecommended BIT NOT NULL CONSTRAINT DF_Products_HomeRecommended DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.Products', 'HomeRecommendSortOrder') IS NULL
BEGIN
    ALTER TABLE dbo.Products
    ADD HomeRecommendSortOrder INT NOT NULL CONSTRAINT DF_Products_HomeRecommendSortOrder DEFAULT 999;
END
GO

IF COL_LENGTH('dbo.Products', 'HomeRecommendBadge') IS NULL
BEGIN
    ALTER TABLE dbo.Products
    ADD HomeRecommendBadge NVARCHAR(30) NOT NULL CONSTRAINT DF_Products_HomeRecommendBadge DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Products', 'HomeRecommendText') IS NULL
BEGIN
    ALTER TABLE dbo.Products
    ADD HomeRecommendText NVARCHAR(120) NOT NULL CONSTRAINT DF_Products_HomeRecommendText DEFAULT '';
END
GO

IF COL_LENGTH('dbo.Products', 'TeaAddonGiftEnabled') IS NULL
BEGIN
    ALTER TABLE dbo.Products
    ADD TeaAddonGiftEnabled BIT NOT NULL CONSTRAINT DF_Products_TeaAddonGiftEnabled DEFAULT 0;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Products_HomeRecommended' AND object_id = OBJECT_ID('dbo.Products'))
BEGIN
    CREATE INDEX IX_Products_HomeRecommended ON dbo.Products(HomeRecommended, HomeRecommendSortOrder);
END
GO

IF OBJECT_ID('dbo.ProductTags', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProductTags (
        Id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ProductId NVARCHAR(50) NOT NULL,
        Tag NVARCHAR(50) NOT NULL,
        CONSTRAINT FK_ProductTags_Product FOREIGN KEY (ProductId) REFERENCES dbo.Products(Id)
    );

    CREATE INDEX IX_ProductTags_ProductId ON dbo.ProductTags(ProductId);
    CREATE INDEX IX_ProductTags_Tag ON dbo.ProductTags(Tag);
END
GO

IF OBJECT_ID('dbo.ProductExtraSymptoms', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProductExtraSymptoms (
        Id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ProductId NVARCHAR(50) NOT NULL,
        ExtraSymptomId NVARCHAR(50) NOT NULL,
        CONSTRAINT FK_ProductExtraSymptoms_Product FOREIGN KEY (ProductId) REFERENCES dbo.Products(Id),
        CONSTRAINT FK_ProductExtraSymptoms_ExtraSymptom FOREIGN KEY (ExtraSymptomId) REFERENCES dbo.ExtraSymptoms(Id)
    );

    CREATE INDEX IX_ProductExtraSymptoms_ProductId ON dbo.ProductExtraSymptoms(ProductId);
    CREATE INDEX IX_ProductExtraSymptoms_ExtraSymptomId ON dbo.ProductExtraSymptoms(ExtraSymptomId);
    CREATE UNIQUE INDEX IX_ProductExtraSymptoms_ProductId_ExtraSymptomId ON dbo.ProductExtraSymptoms(ProductId, ExtraSymptomId);
END
GO

IF OBJECT_ID('dbo.ProductFoodMedicineIngredients', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProductFoodMedicineIngredients (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_ProductFoodMedicineIngredients PRIMARY KEY,
        ProductId NVARCHAR(50) NOT NULL,
        MaterialId NVARCHAR(50) NOT NULL,
        AmountGrams DECIMAL(12, 3) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_ProductFoodMedicineIngredients_SortOrder DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_ProductFoodMedicineIngredients_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_ProductFoodMedicineIngredients_UpdatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_ProductFoodMedicineIngredients_Product FOREIGN KEY (ProductId) REFERENCES dbo.Products(Id) ON DELETE CASCADE,
        CONSTRAINT FK_ProductFoodMedicineIngredients_Material FOREIGN KEY (MaterialId) REFERENCES dbo.FoodMedicineMaterials(Id),
        CONSTRAINT CK_ProductFoodMedicineIngredients_AmountGrams_Positive CHECK (AmountGrams > 0)
    );

    CREATE INDEX IX_ProductFoodMedicineIngredients_Product ON dbo.ProductFoodMedicineIngredients(ProductId, SortOrder, Id);
    CREATE UNIQUE INDEX UX_ProductFoodMedicineIngredients_Product_Material ON dbo.ProductFoodMedicineIngredients(ProductId, MaterialId);
END
GO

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

    CREATE INDEX IX_TeaTreatmentSolutions_SecondaryCategory ON dbo.TeaTreatmentSolutions(SecondaryCategoryId, Active, SortOrder, CreatedAt);
    CREATE INDEX IX_TeaTreatmentSolutions_Product ON dbo.TeaTreatmentSolutions(ProductId, Active, SortOrder);
END
GO

IF OBJECT_ID('dbo.SyndromeChildConstitutionPlans', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SyndromeChildConstitutionPlans (
        Id NVARCHAR(80) NOT NULL CONSTRAINT PK_SyndromeChildConstitutionPlans PRIMARY KEY,
        SecondaryCategoryId NVARCHAR(50) NOT NULL,
        ConstitutionTypeId NVARCHAR(50) NOT NULL,
        ConstitutionPatternName NVARCHAR(30) NOT NULL,
        MainFeatures NVARCHAR(300) NOT NULL CONSTRAINT DF_SyndromeChildConstitutionPlans_MainFeatures DEFAULT '',
        TeaTherapyPrinciple NVARCHAR(300) NOT NULL CONSTRAINT DF_SyndromeChildConstitutionPlans_TeaTherapyPrinciple DEFAULT '',
        TeaTreatmentSolutionId NVARCHAR(50) NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_SyndromeChildConstitutionPlans_SortOrder DEFAULT 1,
        Active BIT NOT NULL CONSTRAINT DF_SyndromeChildConstitutionPlans_Active DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_SyndromeChildConstitutionPlans_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_SyndromeChildConstitutionPlans_UpdatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_SyndromeChildConstitutionPlans_SecondaryCategory FOREIGN KEY (SecondaryCategoryId) REFERENCES dbo.SyndromeChildCategories(Id),
        CONSTRAINT FK_SyndromeChildConstitutionPlans_ConstitutionType FOREIGN KEY (ConstitutionTypeId) REFERENCES dbo.ConstitutionTypes(Id),
        CONSTRAINT FK_SyndromeChildConstitutionPlans_TeaTreatmentSolution FOREIGN KEY (TeaTreatmentSolutionId) REFERENCES dbo.TeaTreatmentSolutions(Id)
    );

    CREATE UNIQUE INDEX UX_SyndromeChildConstitutionPlans_Secondary_Pattern
        ON dbo.SyndromeChildConstitutionPlans(SecondaryCategoryId, ConstitutionPatternName);
    CREATE INDEX IX_SyndromeChildConstitutionPlans_Secondary_Active_SortOrder
        ON dbo.SyndromeChildConstitutionPlans(SecondaryCategoryId, Active, SortOrder, Id);
    CREATE INDEX IX_SyndromeChildConstitutionPlans_Constitution_Active_SortOrder
        ON dbo.SyndromeChildConstitutionPlans(ConstitutionTypeId, Active, SortOrder, Id);
    CREATE INDEX IX_SyndromeChildConstitutionPlans_TeaTreatmentSolution
        ON dbo.SyndromeChildConstitutionPlans(TeaTreatmentSolutionId);
END
GO

IF OBJECT_ID('dbo.ProductMedia', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ProductMedia (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        ProductId NVARCHAR(50) NOT NULL,
        MediaType NVARCHAR(32) NOT NULL,
        StorageUrl NVARCHAR(500) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_ProductMedia_SortOrder DEFAULT 0,
        IsCover BIT NOT NULL CONSTRAINT DF_ProductMedia_IsCover DEFAULT 0,
        CreatedAt DATETIME2 NOT NULL,
        CONSTRAINT FK_ProductMedia_Product FOREIGN KEY (ProductId) REFERENCES dbo.Products(Id)
    );

    CREATE INDEX IX_ProductMedia_ProductId ON dbo.ProductMedia(ProductId);
    CREATE INDEX IX_ProductMedia_ProductId_SortOrder ON dbo.ProductMedia(ProductId, SortOrder, CreatedAt);
END
GO

UPDATE dbo.Products
SET SortOrder = CASE WHEN SortOrder <= 0 THEN 1 ELSE SortOrder END
WHERE SortOrder IS NOT NULL;
GO

UPDATE dbo.Products
SET
    PrimaryCategoryId = CASE
        WHEN [Line] = N'药膳茶饮' THEN N'cat-primary-1'
        WHEN [Line] = N'药膳滋补' THEN N'cat-primary-3'
        WHEN [Line] = N'药膳美食' THEN N'cat-primary-5'
        ELSE PrimaryCategoryId
    END,
    SecondaryCategoryId = CASE
        WHEN [Line] = N'药膳茶饮' THEN N'cat-secondary-1'
        WHEN [Line] = N'药膳滋补' THEN N'cat-secondary-7'
        WHEN [Line] = N'药膳美食' THEN N'cat-secondary-13'
        ELSE SecondaryCategoryId
    END
WHERE (PrimaryCategoryId = N'' OR SecondaryCategoryId = N'');
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Products WHERE Id = N'addon-demo-1')
BEGIN
    INSERT INTO dbo.Products (
        Id, Sku, ProductNumber, Name, [Line], Price, SortOrder, PrimaryCategoryId, SecondaryCategoryId,
        SuitableFor, Contraindications, Active, CreatedAt
    )
    VALUES
    (
        N'addon-demo-1', N'AD001',
        (SELECT TOP 1 RIGHT(N'0000' + CONVERT(NVARCHAR(4), candidate.NumberValue), 4)
         FROM (
             SELECT TOP (9999) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS NumberValue
             FROM sys.all_objects a CROSS JOIN sys.all_objects b
         ) candidate
         WHERE NOT EXISTS (
             SELECT 1 FROM dbo.Products existing
             WHERE existing.ProductNumber = RIGHT(N'0000' + CONVERT(NVARCHAR(4), candidate.NumberValue), 4)
         )
         ORDER BY candidate.NumberValue),
        N'陈皮和胃小方', N'药膳茶饮', 16.00, 1001, N'cat-primary-1', N'cat-secondary-1',
        N'饭后困倦、腹胀隐隐人群的辅助加配', N'胃酸明显偏多或特殊疾病人群请先咨询专业人员', 1, SYSUTCDATETIME()
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Products WHERE Id = N'addon-demo-2')
BEGIN
    INSERT INTO dbo.Products (
        Id, Sku, ProductNumber, Name, [Line], Price, SortOrder, PrimaryCategoryId, SecondaryCategoryId,
        SuitableFor, Contraindications, Active, CreatedAt
    )
    VALUES
    (
        N'addon-demo-2', N'AD002',
        (SELECT TOP 1 RIGHT(N'0000' + CONVERT(NVARCHAR(4), candidate.NumberValue), 4)
         FROM (
             SELECT TOP (9999) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS NumberValue
             FROM sys.all_objects a CROSS JOIN sys.all_objects b
         ) candidate
         WHERE NOT EXISTS (
             SELECT 1 FROM dbo.Products existing
             WHERE existing.ProductNumber = RIGHT(N'0000' + CONVERT(NVARCHAR(4), candidate.NumberValue), 4)
         )
         ORDER BY candidate.NumberValue),
        N'百合安睡小方', N'药膳滋补', 22.00, 1002, N'cat-primary-2', N'cat-secondary-5',
        N'醒后口干、多梦易醒人群的辅助加配', N'孕期及特殊体质人群请先咨询专业人员', 1, SYSUTCDATETIME()
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.Products WHERE Id = N'addon-demo-3')
BEGIN
    INSERT INTO dbo.Products (
        Id, Sku, ProductNumber, Name, [Line], Price, SortOrder, PrimaryCategoryId, SecondaryCategoryId,
        SuitableFor, Contraindications, Active, CreatedAt
    )
    VALUES
    (
        N'addon-demo-3', N'AD003',
        (SELECT TOP 1 RIGHT(N'0000' + CONVERT(NVARCHAR(4), candidate.NumberValue), 4)
         FROM (
             SELECT TOP (9999) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS NumberValue
             FROM sys.all_objects a CROSS JOIN sys.all_objects b
         ) candidate
         WHERE NOT EXISTS (
             SELECT 1 FROM dbo.Products existing
             WHERE existing.ProductNumber = RIGHT(N'0000' + CONVERT(NVARCHAR(4), candidate.NumberValue), 4)
         )
         ORDER BY candidate.NumberValue),
        N'轻盈代谢小点', N'药膳美食', 18.00, 1003, N'cat-primary-5', N'cat-secondary-13',
        N'身体困重、大便偏溏场景下的辅助加配', N'脾胃极度虚弱或特殊疾病人群请先咨询专业人员', 1, SYSUTCDATETIME()
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.ProductTags WHERE ProductId = N'addon-demo-1' AND Tag = N'附品')
BEGIN
    INSERT INTO dbo.ProductTags (ProductId, Tag)
    VALUES
    (N'addon-demo-1', N'附品'),
    (N'addon-demo-1', N'脾胃'),
    (N'addon-demo-1', N'饭后困倦');
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.ProductTags WHERE ProductId = N'addon-demo-2' AND Tag = N'附品')
BEGIN
    INSERT INTO dbo.ProductTags (ProductId, Tag)
    VALUES
    (N'addon-demo-2', N'附品'),
    (N'addon-demo-2', N'睡眠'),
    (N'addon-demo-2', N'醒后口干');
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.ProductTags WHERE ProductId = N'addon-demo-3' AND Tag = N'附品')
BEGIN
    INSERT INTO dbo.ProductTags (ProductId, Tag)
    VALUES
    (N'addon-demo-3', N'附品'),
    (N'addon-demo-3', N'代谢'),
    (N'addon-demo-3', N'大便偏溏');
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.ProductExtraSymptoms WHERE ProductId = N'addon-demo-1' AND ExtraSymptomId = N'extra-1')
BEGIN
    INSERT INTO dbo.ProductExtraSymptoms (ProductId, ExtraSymptomId)
    VALUES
    (N'addon-demo-1', N'extra-1'),
    (N'addon-demo-1', N'extra-2');
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.ProductExtraSymptoms WHERE ProductId = N'addon-demo-2' AND ExtraSymptomId = N'extra-13')
BEGIN
    INSERT INTO dbo.ProductExtraSymptoms (ProductId, ExtraSymptomId)
    VALUES
    (N'addon-demo-2', N'extra-13'),
    (N'addon-demo-2', N'extra-14');
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.ProductExtraSymptoms WHERE ProductId = N'addon-demo-3' AND ExtraSymptomId = N'extra-37')
BEGIN
    INSERT INTO dbo.ProductExtraSymptoms (ProductId, ExtraSymptomId)
    VALUES
    (N'addon-demo-3', N'extra-37'),
    (N'addon-demo-3', N'extra-38');
END
GO

IF OBJECT_ID('dbo.ConsultationSessions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ConsultationSessions (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        SessionNo NVARCHAR(50) NOT NULL,
        MemberId NVARCHAR(50) NOT NULL,
        ConsultantId NVARCHAR(50) NULL,
        ServiceMode NVARCHAR(32) NOT NULL CONSTRAINT DF_ConsultationSessions_ServiceMode DEFAULT 'live_video',
        IntakeNotes NVARCHAR(1000) NOT NULL CONSTRAINT DF_ConsultationSessions_IntakeNotes DEFAULT '',
        [Status] NVARCHAR(32) NOT NULL,
        QueuedAt DATETIME2 NOT NULL,
        LastMemberHeartbeatAt DATETIME2 NULL,
        AcceptedAt DATETIME2 NULL,
        EndedAt DATETIME2 NULL,
        WaitDurationSeconds INT NOT NULL CONSTRAINT DF_ConsultationSessions_WaitDurationSeconds DEFAULT 0,
        CallDurationSeconds INT NOT NULL CONSTRAINT DF_ConsultationSessions_CallDurationSeconds DEFAULT 0,
        RecordingStatus NVARCHAR(32) NOT NULL,
        PlanId NVARCHAR(50) NULL,
        PaymentId NVARCHAR(50) NULL,
        FulfillmentId NVARCHAR(50) NULL,
        CONSTRAINT FK_ConsultationSessions_Member FOREIGN KEY (MemberId) REFERENCES dbo.Members(Id),
        CONSTRAINT FK_ConsultationSessions_Consultant FOREIGN KEY (ConsultantId) REFERENCES dbo.Consultants(Id)
    );

    CREATE UNIQUE INDEX IX_ConsultationSessions_SessionNo ON dbo.ConsultationSessions(SessionNo);
    CREATE INDEX IX_ConsultationSessions_MemberId ON dbo.ConsultationSessions(MemberId);
    CREATE INDEX IX_ConsultationSessions_Status ON dbo.ConsultationSessions([Status]);
END
GO

IF COL_LENGTH('dbo.ConsultationSessions', 'ServiceMode') IS NULL
BEGIN
    ALTER TABLE dbo.ConsultationSessions
    ADD ServiceMode NVARCHAR(32) NOT NULL CONSTRAINT DF_ConsultationSessions_ServiceMode DEFAULT 'live_video';
END
GO

IF COL_LENGTH('dbo.ConsultationSessions', 'IntakeNotes') IS NULL
BEGIN
    ALTER TABLE dbo.ConsultationSessions
    ADD IntakeNotes NVARCHAR(1000) NOT NULL CONSTRAINT DF_ConsultationSessions_IntakeNotes DEFAULT '';
END
GO

IF COL_LENGTH('dbo.ConsultationSessions', 'WaitDurationSeconds') IS NULL
BEGIN
    ALTER TABLE dbo.ConsultationSessions
    ADD WaitDurationSeconds INT NOT NULL CONSTRAINT DF_ConsultationSessions_WaitDurationSeconds DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.ConsultationSessions', 'LastMemberHeartbeatAt') IS NULL
BEGIN
    ALTER TABLE dbo.ConsultationSessions
    ADD LastMemberHeartbeatAt DATETIME2 NULL;
END
GO

IF COL_LENGTH('dbo.ConsultationSessions', 'CallDurationSeconds') IS NULL
BEGIN
    ALTER TABLE dbo.ConsultationSessions
    ADD CallDurationSeconds INT NOT NULL CONSTRAINT DF_ConsultationSessions_CallDurationSeconds DEFAULT 0;
END
GO

IF OBJECT_ID('dbo.DiagnosisRecords', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.DiagnosisRecords (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        SessionId NVARCHAR(50) NOT NULL,
        PrimaryCategoryId NVARCHAR(50) NOT NULL,
        SecondaryCategoryId NVARCHAR(50) NOT NULL,
        ExtraSymptoms NVARCHAR(1000) NOT NULL CONSTRAINT DF_DiagnosisRecords_ExtraSymptoms DEFAULT '',
        OtherIssues NVARCHAR(1000) NOT NULL CONSTRAINT DF_DiagnosisRecords_OtherIssues DEFAULT '',
        ConsultantNotes NVARCHAR(1000) NOT NULL CONSTRAINT DF_DiagnosisRecords_ConsultantNotes DEFAULT '',
        UpdatedAt DATETIME2 NOT NULL,
        CONSTRAINT FK_DiagnosisRecords_Session FOREIGN KEY (SessionId) REFERENCES dbo.ConsultationSessions(Id)
    );

    CREATE UNIQUE INDEX IX_DiagnosisRecords_SessionId ON dbo.DiagnosisRecords(SessionId);
END
GO

IF OBJECT_ID('dbo.SubmittedSymptomRecords', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SubmittedSymptomRecords (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        DiagnosisId NVARCHAR(50) NOT NULL,
        PrimaryCategoryId NVARCHAR(50) NOT NULL,
        PrimaryName NVARCHAR(60) NOT NULL,
        SecondaryCategoryId NVARCHAR(50) NOT NULL,
        SecondaryName NVARCHAR(60) NOT NULL,
        SubmittedAt NVARCHAR(32) NOT NULL CONSTRAINT DF_SubmittedSymptomRecords_SubmittedAt DEFAULT '',
        CONSTRAINT FK_SubmittedSymptomRecords_Diagnosis FOREIGN KEY (DiagnosisId) REFERENCES dbo.DiagnosisRecords(Id)
    );

    CREATE INDEX IX_SubmittedSymptomRecords_DiagnosisId ON dbo.SubmittedSymptomRecords(DiagnosisId);
END
GO

IF OBJECT_ID('dbo.SubmittedSymptomRecordItems', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SubmittedSymptomRecordItems (
        Id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        SubmittedSymptomRecordId NVARCHAR(50) NOT NULL,
        Symptom NVARCHAR(60) NOT NULL,
        CONSTRAINT FK_SubmittedSymptomRecordItems_Record FOREIGN KEY (SubmittedSymptomRecordId) REFERENCES dbo.SubmittedSymptomRecords(Id)
    );

    CREATE INDEX IX_SubmittedSymptomRecordItems_RecordId ON dbo.SubmittedSymptomRecordItems(SubmittedSymptomRecordId);
END
GO

IF OBJECT_ID('dbo.TherapyPlans', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TherapyPlans (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        SessionId NVARCHAR(50) NOT NULL,
        DailyPrice DECIMAL(12, 2) NOT NULL,
        Days INT NOT NULL,
        TotalPrice DECIMAL(12, 2) NOT NULL,
        Precautions NVARCHAR(1000) NOT NULL CONSTRAINT DF_TherapyPlans_Precautions DEFAULT '',
        PaymentDeadline DATETIME2 NOT NULL,
        CreatedAt DATETIME2 NOT NULL,
        UpdatedAt DATETIME2 NULL,
        CONSTRAINT FK_TherapyPlans_Session FOREIGN KEY (SessionId) REFERENCES dbo.ConsultationSessions(Id)
    );

    CREATE UNIQUE INDEX IX_TherapyPlans_SessionId ON dbo.TherapyPlans(SessionId);
END
GO

IF OBJECT_ID('dbo.PlanItems', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PlanItems (
        Id BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        PlanId NVARCHAR(50) NOT NULL,
        ProductId NVARCHAR(50) NOT NULL,
        ProductName NVARCHAR(60) NOT NULL,
        Sku NVARCHAR(50) NOT NULL,
        [Line] NVARCHAR(50) NOT NULL,
        ProductRole NVARCHAR(32) NOT NULL CONSTRAINT DF_PlanItems_ProductRole DEFAULT 'primary',
        OriginalUnitPrice DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PlanItems_OriginalUnitPrice DEFAULT 0,
        UnitPrice DECIMAL(12, 2) NOT NULL,
        DiscountRate DECIMAL(5, 2) NOT NULL CONSTRAINT DF_PlanItems_DiscountRate DEFAULT 100,
        PackageSize INT NOT NULL CONSTRAINT DF_PlanItems_PackageSize DEFAULT 1,
        PackageCount INT NOT NULL CONSTRAINT DF_PlanItems_PackageCount DEFAULT 1,
        BulkDiscountRate DECIMAL(5, 2) NOT NULL CONSTRAINT DF_PlanItems_BulkDiscountRate DEFAULT 100,
        Quantity INT NOT NULL,
        Days INT NOT NULL,
        DiscountAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PlanItems_DiscountAmount DEFAULT 0,
        Subtotal DECIMAL(12, 2) NOT NULL,
        CONSTRAINT FK_PlanItems_Plan FOREIGN KEY (PlanId) REFERENCES dbo.TherapyPlans(Id),
        CONSTRAINT FK_PlanItems_Product FOREIGN KEY (ProductId) REFERENCES dbo.Products(Id)
    );

    CREATE INDEX IX_PlanItems_PlanId ON dbo.PlanItems(PlanId);
END
GO

IF COL_LENGTH('dbo.PlanItems', 'ProductRole') IS NULL
BEGIN
    ALTER TABLE dbo.PlanItems
    ADD ProductRole NVARCHAR(32) NOT NULL CONSTRAINT DF_PlanItems_ProductRole DEFAULT 'primary';
END
GO

IF COL_LENGTH('dbo.PlanItems', 'OriginalUnitPrice') IS NULL
BEGIN
    ALTER TABLE dbo.PlanItems
    ADD OriginalUnitPrice DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PlanItems_OriginalUnitPrice DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PlanItems', 'DiscountRate') IS NULL
BEGIN
    ALTER TABLE dbo.PlanItems
    ADD DiscountRate DECIMAL(5, 2) NOT NULL CONSTRAINT DF_PlanItems_DiscountRate DEFAULT 100;
END
GO

IF COL_LENGTH('dbo.PlanItems', 'DiscountAmount') IS NULL
BEGIN
    ALTER TABLE dbo.PlanItems
    ADD DiscountAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PlanItems_DiscountAmount DEFAULT 0;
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
SET OriginalUnitPrice = UnitPrice
WHERE OriginalUnitPrice = 0;
GO

UPDATE dbo.PlanItems
SET DiscountRate = CASE WHEN OriginalUnitPrice > 0 THEN ROUND(UnitPrice / OriginalUnitPrice * 100, 2) ELSE 100 END
WHERE DiscountRate = 0;
GO

UPDATE dbo.PlanItems
SET DiscountAmount = CASE
    WHEN OriginalUnitPrice > 0
        THEN ROUND(((OriginalUnitPrice - UnitPrice) * Quantity) * CASE WHEN Days > 0 THEN Days ELSE 1 END, 2)
    ELSE 0
END
WHERE DiscountAmount = 0;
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

IF OBJECT_ID('dbo.PaymentOrders', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.PaymentOrders (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        SessionId NVARCHAR(50) NOT NULL,
        MemberId NVARCHAR(50) NOT NULL,
        PlanId NVARCHAR(50) NOT NULL,
        PayableAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_PayableAmount DEFAULT 0,
        Amount DECIMAL(12, 2) NOT NULL,
        AdjustmentAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_AdjustmentAmount DEFAULT 0,
        OriginalAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_OriginalAmount DEFAULT 0,
        DiscountAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_DiscountAmount DEFAULT 0,
        MemberLevelKey NVARCHAR(50) NOT NULL CONSTRAINT DF_PaymentOrders_MemberLevelKey DEFAULT 'standard',
        MemberLevelLabel NVARCHAR(60) NOT NULL CONSTRAINT DF_PaymentOrders_MemberLevelLabel DEFAULT '',
        MemberPromotionRole NVARCHAR(32) NOT NULL CONSTRAINT DF_PaymentOrders_MemberPromotionRole DEFAULT 'normal_user',
        MemberPromotionRoleLabel NVARCHAR(60) NOT NULL CONSTRAINT DF_PaymentOrders_MemberPromotionRoleLabel DEFAULT '',
        CityName NVARCHAR(60) NOT NULL CONSTRAINT DF_PaymentOrders_CityName DEFAULT '',
        ReferrerMemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_PaymentOrders_ReferrerMemberId DEFAULT '',
        CityAgentMemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_PaymentOrders_CityAgentMemberId DEFAULT '',
        LevelOneCommissionAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_LevelOneCommissionAmount DEFAULT 0,
        LevelTwoCommissionAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_LevelTwoCommissionAmount DEFAULT 0,
        PointsReward INT NOT NULL CONSTRAINT DF_PaymentOrders_PointsReward DEFAULT 0,
        PromotionSettlementStatus NVARCHAR(32) NOT NULL CONSTRAINT DF_PaymentOrders_PromotionSettlementStatus DEFAULT 'none',
        WalletUsedAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_WalletUsedAmount DEFAULT 0,
        ExternalPayAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_ExternalPayAmount DEFAULT 0,
        WalletPaymentSelected BIT NOT NULL CONSTRAINT DF_PaymentOrders_WalletPaymentSelected DEFAULT 0,
        PaymentChannel NVARCHAR(32) NOT NULL CONSTRAINT DF_PaymentOrders_PaymentChannel DEFAULT '',
        WechatOutTradeNo NVARCHAR(64) NOT NULL CONSTRAINT DF_PaymentOrders_WechatOutTradeNo DEFAULT '',
        WechatPrepayId NVARCHAR(128) NOT NULL CONSTRAINT DF_PaymentOrders_WechatPrepayId DEFAULT '',
        WechatTransactionId NVARCHAR(64) NOT NULL CONSTRAINT DF_PaymentOrders_WechatTransactionId DEFAULT '',
        WechatPayStatus NVARCHAR(32) NOT NULL CONSTRAINT DF_PaymentOrders_WechatPayStatus DEFAULT '',
        WechatPaidAt DATETIME2 NULL,
        RefundReason NVARCHAR(300) NOT NULL CONSTRAINT DF_PaymentOrders_RefundReason DEFAULT '',
        [Status] NVARCHAR(32) NOT NULL,
        CreatedAt DATETIME2 NOT NULL,
        PaidAt DATETIME2 NULL,
        CONSTRAINT FK_PaymentOrders_Session FOREIGN KEY (SessionId) REFERENCES dbo.ConsultationSessions(Id),
        CONSTRAINT FK_PaymentOrders_Member FOREIGN KEY (MemberId) REFERENCES dbo.Members(Id),
        CONSTRAINT FK_PaymentOrders_Plan FOREIGN KEY (PlanId) REFERENCES dbo.TherapyPlans(Id)
    );

    CREATE UNIQUE INDEX IX_PaymentOrders_SessionId ON dbo.PaymentOrders(SessionId);
    CREATE INDEX IX_PaymentOrders_Status ON dbo.PaymentOrders([Status]);
    EXEC(N'CREATE INDEX IX_PaymentOrders_WechatOutTradeNo ON dbo.PaymentOrders(WechatOutTradeNo) WHERE WechatOutTradeNo <> ''''');
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'OriginalAmount') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD OriginalAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_OriginalAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'DiscountAmount') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD DiscountAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_DiscountAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'PayableAmount') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD PayableAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_PayableAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'AdjustmentAmount') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD AdjustmentAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_AdjustmentAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'MemberLevelKey') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD MemberLevelKey NVARCHAR(50) NOT NULL CONSTRAINT DF_PaymentOrders_MemberLevelKey DEFAULT 'standard';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'MemberLevelLabel') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD MemberLevelLabel NVARCHAR(60) NOT NULL CONSTRAINT DF_PaymentOrders_MemberLevelLabel DEFAULT '';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'MemberPromotionRole') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD MemberPromotionRole NVARCHAR(32) NOT NULL CONSTRAINT DF_PaymentOrders_MemberPromotionRole DEFAULT 'normal_user';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'MemberPromotionRoleLabel') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD MemberPromotionRoleLabel NVARCHAR(60) NOT NULL CONSTRAINT DF_PaymentOrders_MemberPromotionRoleLabel DEFAULT '';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'CityName') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD CityName NVARCHAR(60) NOT NULL CONSTRAINT DF_PaymentOrders_CityName DEFAULT '';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'ReferrerMemberId') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD ReferrerMemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_PaymentOrders_ReferrerMemberId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'CityAgentMemberId') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD CityAgentMemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_PaymentOrders_CityAgentMemberId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'LevelOneCommissionAmount') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD LevelOneCommissionAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_LevelOneCommissionAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'LevelTwoCommissionAmount') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD LevelTwoCommissionAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_LevelTwoCommissionAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'PointsReward') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD PointsReward INT NOT NULL CONSTRAINT DF_PaymentOrders_PointsReward DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'PromotionSettlementStatus') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD PromotionSettlementStatus NVARCHAR(32) NOT NULL CONSTRAINT DF_PaymentOrders_PromotionSettlementStatus DEFAULT 'none';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'WalletUsedAmount') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD WalletUsedAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_WalletUsedAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'ExternalPayAmount') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD ExternalPayAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_PaymentOrders_ExternalPayAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'WalletPaymentSelected') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD WalletPaymentSelected BIT NOT NULL CONSTRAINT DF_PaymentOrders_WalletPaymentSelected DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'RefundReason') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD RefundReason NVARCHAR(300) NOT NULL CONSTRAINT DF_PaymentOrders_RefundReason DEFAULT '';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'PaymentChannel') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD PaymentChannel NVARCHAR(32) NOT NULL CONSTRAINT DF_PaymentOrders_PaymentChannel DEFAULT '';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'WechatOutTradeNo') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD WechatOutTradeNo NVARCHAR(64) NOT NULL CONSTRAINT DF_PaymentOrders_WechatOutTradeNo DEFAULT '';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'WechatPrepayId') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD WechatPrepayId NVARCHAR(128) NOT NULL CONSTRAINT DF_PaymentOrders_WechatPrepayId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'WechatTransactionId') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD WechatTransactionId NVARCHAR(64) NOT NULL CONSTRAINT DF_PaymentOrders_WechatTransactionId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'WechatPayStatus') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD WechatPayStatus NVARCHAR(32) NOT NULL CONSTRAINT DF_PaymentOrders_WechatPayStatus DEFAULT '';
END
GO

IF COL_LENGTH('dbo.PaymentOrders', 'WechatPaidAt') IS NULL
BEGIN
    ALTER TABLE dbo.PaymentOrders
    ADD WechatPaidAt DATETIME2 NULL;
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = 'IX_PaymentOrders_WechatOutTradeNo'
      AND object_id = OBJECT_ID('dbo.PaymentOrders')
)
BEGIN
    CREATE INDEX IX_PaymentOrders_WechatOutTradeNo ON dbo.PaymentOrders(WechatOutTradeNo) WHERE WechatOutTradeNo <> '';
END
GO

UPDATE dbo.PaymentOrders
SET PayableAmount = CASE WHEN PayableAmount = 0 THEN Amount ELSE PayableAmount END,
    AdjustmentAmount = CASE
        WHEN AdjustmentAmount = 0 THEN Amount - (CASE WHEN PayableAmount = 0 THEN Amount ELSE PayableAmount END)
        ELSE AdjustmentAmount
    END
WHERE PayableAmount = 0 OR AdjustmentAmount = 0;
GO

UPDATE dbo.PaymentOrders
SET ExternalPayAmount = CASE
        WHEN ExternalPayAmount = 0 THEN Amount
        ELSE ExternalPayAmount
    END
WHERE WalletPaymentSelected = 0 AND ExternalPayAmount = 0;
GO

IF OBJECT_ID('dbo.FulfillmentOrders', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.FulfillmentOrders (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        SessionId NVARCHAR(50) NOT NULL,
        PaymentId NVARCHAR(50) NOT NULL,
        MemberId NVARCHAR(50) NOT NULL,
        PayableAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_PayableAmount DEFAULT 0,
        ActualAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_ActualAmount DEFAULT 0,
        AdjustmentAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_AdjustmentAmount DEFAULT 0,
        OriginalAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_OriginalAmount DEFAULT 0,
        DiscountAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_DiscountAmount DEFAULT 0,
        MemberLevelKey NVARCHAR(50) NOT NULL CONSTRAINT DF_FulfillmentOrders_MemberLevelKey DEFAULT 'standard',
        MemberLevelLabel NVARCHAR(60) NOT NULL CONSTRAINT DF_FulfillmentOrders_MemberLevelLabel DEFAULT '',
        MemberPromotionRole NVARCHAR(32) NOT NULL CONSTRAINT DF_FulfillmentOrders_MemberPromotionRole DEFAULT 'normal_user',
        MemberPromotionRoleLabel NVARCHAR(60) NOT NULL CONSTRAINT DF_FulfillmentOrders_MemberPromotionRoleLabel DEFAULT '',
        CityName NVARCHAR(60) NOT NULL CONSTRAINT DF_FulfillmentOrders_CityName DEFAULT '',
        ReferrerMemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_FulfillmentOrders_ReferrerMemberId DEFAULT '',
        CityAgentMemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_FulfillmentOrders_CityAgentMemberId DEFAULT '',
        LevelOneCommissionAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_LevelOneCommissionAmount DEFAULT 0,
        LevelTwoCommissionAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_LevelTwoCommissionAmount DEFAULT 0,
        PointsReward INT NOT NULL CONSTRAINT DF_FulfillmentOrders_PointsReward DEFAULT 0,
        PromotionSettlementStatus NVARCHAR(32) NOT NULL CONSTRAINT DF_FulfillmentOrders_PromotionSettlementStatus DEFAULT 'none',
        RefundReason NVARCHAR(300) NOT NULL CONSTRAINT DF_FulfillmentOrders_RefundReason DEFAULT '',
        [Status] NVARCHAR(32) NOT NULL,
        Carrier NVARCHAR(60) NOT NULL CONSTRAINT DF_FulfillmentOrders_Carrier DEFAULT '',
        TrackingNo NVARCHAR(60) NOT NULL CONSTRAINT DF_FulfillmentOrders_TrackingNo DEFAULT '',
        ShippedAt DATETIME2 NULL,
        DeliveredAt DATETIME2 NULL,
        CreatedAt DATETIME2 NOT NULL,
        CONSTRAINT FK_FulfillmentOrders_Session FOREIGN KEY (SessionId) REFERENCES dbo.ConsultationSessions(Id),
        CONSTRAINT FK_FulfillmentOrders_Payment FOREIGN KEY (PaymentId) REFERENCES dbo.PaymentOrders(Id),
        CONSTRAINT FK_FulfillmentOrders_Member FOREIGN KEY (MemberId) REFERENCES dbo.Members(Id)
    );

    CREATE UNIQUE INDEX IX_FulfillmentOrders_SessionId ON dbo.FulfillmentOrders(SessionId);
    CREATE INDEX IX_FulfillmentOrders_Status ON dbo.FulfillmentOrders([Status]);
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'OriginalAmount') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD OriginalAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_OriginalAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'DiscountAmount') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD DiscountAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_DiscountAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'PayableAmount') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD PayableAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_PayableAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'ActualAmount') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD ActualAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_ActualAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'AdjustmentAmount') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD AdjustmentAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_AdjustmentAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'MemberLevelKey') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD MemberLevelKey NVARCHAR(50) NOT NULL CONSTRAINT DF_FulfillmentOrders_MemberLevelKey DEFAULT 'standard';
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'MemberLevelLabel') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD MemberLevelLabel NVARCHAR(60) NOT NULL CONSTRAINT DF_FulfillmentOrders_MemberLevelLabel DEFAULT '';
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'MemberPromotionRole') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD MemberPromotionRole NVARCHAR(32) NOT NULL CONSTRAINT DF_FulfillmentOrders_MemberPromotionRole DEFAULT 'normal_user';
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'MemberPromotionRoleLabel') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD MemberPromotionRoleLabel NVARCHAR(60) NOT NULL CONSTRAINT DF_FulfillmentOrders_MemberPromotionRoleLabel DEFAULT '';
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'CityName') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD CityName NVARCHAR(60) NOT NULL CONSTRAINT DF_FulfillmentOrders_CityName DEFAULT '';
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'ReferrerMemberId') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD ReferrerMemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_FulfillmentOrders_ReferrerMemberId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'CityAgentMemberId') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD CityAgentMemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_FulfillmentOrders_CityAgentMemberId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'LevelOneCommissionAmount') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD LevelOneCommissionAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_LevelOneCommissionAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'LevelTwoCommissionAmount') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD LevelTwoCommissionAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_LevelTwoCommissionAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'PointsReward') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD PointsReward INT NOT NULL CONSTRAINT DF_FulfillmentOrders_PointsReward DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'PromotionSettlementStatus') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD PromotionSettlementStatus NVARCHAR(32) NOT NULL CONSTRAINT DF_FulfillmentOrders_PromotionSettlementStatus DEFAULT 'none';
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'WalletUsedAmount') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD WalletUsedAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_WalletUsedAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'ExternalPayAmount') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD ExternalPayAmount DECIMAL(12, 2) NOT NULL CONSTRAINT DF_FulfillmentOrders_ExternalPayAmount DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'WalletPaymentSelected') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD WalletPaymentSelected BIT NOT NULL CONSTRAINT DF_FulfillmentOrders_WalletPaymentSelected DEFAULT 0;
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'PaymentChannel') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD PaymentChannel NVARCHAR(32) NOT NULL CONSTRAINT DF_FulfillmentOrders_PaymentChannel DEFAULT '';
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'WechatOutTradeNo') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD WechatOutTradeNo NVARCHAR(64) NOT NULL CONSTRAINT DF_FulfillmentOrders_WechatOutTradeNo DEFAULT '';
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'WechatPrepayId') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD WechatPrepayId NVARCHAR(128) NOT NULL CONSTRAINT DF_FulfillmentOrders_WechatPrepayId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'WechatTransactionId') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD WechatTransactionId NVARCHAR(64) NOT NULL CONSTRAINT DF_FulfillmentOrders_WechatTransactionId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'WechatPayStatus') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD WechatPayStatus NVARCHAR(32) NOT NULL CONSTRAINT DF_FulfillmentOrders_WechatPayStatus DEFAULT '';
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'WechatPaidAt') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD WechatPaidAt DATETIME2 NULL;
END
GO

IF COL_LENGTH('dbo.FulfillmentOrders', 'RefundReason') IS NULL
BEGIN
    ALTER TABLE dbo.FulfillmentOrders
    ADD RefundReason NVARCHAR(300) NOT NULL CONSTRAINT DF_FulfillmentOrders_RefundReason DEFAULT '';
END
GO

UPDATE fulfillment
SET fulfillment.PayableAmount = CASE
        WHEN fulfillment.PayableAmount = 0 THEN ISNULL(payment.PayableAmount, payment.Amount)
        ELSE fulfillment.PayableAmount
    END,
    fulfillment.ActualAmount = CASE
        WHEN fulfillment.ActualAmount = 0 THEN ISNULL(payment.Amount, fulfillment.ActualAmount)
        ELSE fulfillment.ActualAmount
    END,
    fulfillment.AdjustmentAmount = CASE
        WHEN fulfillment.AdjustmentAmount = 0 THEN ISNULL(payment.AdjustmentAmount, ISNULL(payment.Amount, 0) - ISNULL(payment.PayableAmount, payment.Amount))
        ELSE fulfillment.AdjustmentAmount
    END
FROM dbo.FulfillmentOrders fulfillment
LEFT JOIN dbo.PaymentOrders payment ON payment.Id = fulfillment.PaymentId
WHERE fulfillment.PayableAmount = 0 OR fulfillment.ActualAmount = 0 OR fulfillment.AdjustmentAmount = 0;
GO

UPDATE fulfillment
SET fulfillment.ExternalPayAmount = CASE
        WHEN fulfillment.ExternalPayAmount = 0 THEN fulfillment.ActualAmount
        ELSE fulfillment.ExternalPayAmount
    END
FROM dbo.FulfillmentOrders fulfillment
WHERE fulfillment.WalletPaymentSelected = 0 AND fulfillment.ExternalPayAmount = 0;
GO

IF OBJECT_ID('dbo.MediaAssets', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MediaAssets (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        SessionId NVARCHAR(50) NOT NULL,
        [Type] NVARCHAR(32) NOT NULL,
        StorageUrl NVARCHAR(500) NOT NULL,
        CapturedAt DATETIME2 NOT NULL,
        OperatorId NVARCHAR(50) NOT NULL CONSTRAINT DF_MediaAssets_OperatorId DEFAULT 'system',
        CONSTRAINT FK_MediaAssets_Session FOREIGN KEY (SessionId) REFERENCES dbo.ConsultationSessions(Id)
    );

    CREATE INDEX IX_MediaAssets_SessionId ON dbo.MediaAssets(SessionId);
    CREATE INDEX IX_MediaAssets_Type ON dbo.MediaAssets([Type]);
END
GO

IF OBJECT_ID('dbo.TherapyDiaryPosts', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TherapyDiaryPosts (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        MemberId NVARCHAR(50) NOT NULL,
        SessionId NVARCHAR(50) NOT NULL,
        ContentText NVARCHAR(1000) NOT NULL CONSTRAINT DF_TherapyDiaryPosts_ContentText DEFAULT '',
        Visibility NVARCHAR(32) NOT NULL CONSTRAINT DF_TherapyDiaryPosts_Visibility DEFAULT 'member_consultant',
        [Status] NVARCHAR(32) NOT NULL CONSTRAINT DF_TherapyDiaryPosts_Status DEFAULT 'published',
        CreatedAt DATETIME2 NOT NULL,
        UpdatedAt DATETIME2 NOT NULL,
        DeletedAt DATETIME2 NULL,
        CONSTRAINT FK_TherapyDiaryPosts_Member FOREIGN KEY (MemberId) REFERENCES dbo.Members(Id),
        CONSTRAINT FK_TherapyDiaryPosts_Session FOREIGN KEY (SessionId) REFERENCES dbo.ConsultationSessions(Id)
    );

    CREATE INDEX IX_TherapyDiaryPosts_MemberId_CreatedAt ON dbo.TherapyDiaryPosts(MemberId, CreatedAt DESC);
    CREATE INDEX IX_TherapyDiaryPosts_SessionId_CreatedAt ON dbo.TherapyDiaryPosts(SessionId, CreatedAt DESC);
    CREATE INDEX IX_TherapyDiaryPosts_Status ON dbo.TherapyDiaryPosts([Status]);
END
GO

IF OBJECT_ID('dbo.TherapyDiaryAttachments', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TherapyDiaryAttachments (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        PostId NVARCHAR(50) NOT NULL,
        [Type] NVARCHAR(32) NOT NULL,
        StorageUrl NVARCHAR(500) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_TherapyDiaryAttachments_SortOrder DEFAULT 0,
        DurationSeconds INT NULL,
        CreatedAt DATETIME2 NOT NULL,
        CONSTRAINT FK_TherapyDiaryAttachments_Post FOREIGN KEY (PostId) REFERENCES dbo.TherapyDiaryPosts(Id)
    );

    CREATE INDEX IX_TherapyDiaryAttachments_PostId_SortOrder ON dbo.TherapyDiaryAttachments(PostId, SortOrder, CreatedAt);
END
GO

IF OBJECT_ID('dbo.TherapyDiaryComments', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.TherapyDiaryComments (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        PostId NVARCHAR(50) NOT NULL,
        AuthorRole NVARCHAR(32) NOT NULL,
        AuthorId NVARCHAR(50) NOT NULL,
        ContentText NVARCHAR(1000) NOT NULL,
        [Status] NVARCHAR(32) NOT NULL CONSTRAINT DF_TherapyDiaryComments_Status DEFAULT 'published',
        CreatedAt DATETIME2 NOT NULL,
        DeletedAt DATETIME2 NULL,
        CONSTRAINT FK_TherapyDiaryComments_Post FOREIGN KEY (PostId) REFERENCES dbo.TherapyDiaryPosts(Id)
    );

    CREATE INDEX IX_TherapyDiaryComments_PostId_CreatedAt ON dbo.TherapyDiaryComments(PostId, CreatedAt);
    CREATE INDEX IX_TherapyDiaryComments_Author ON dbo.TherapyDiaryComments(AuthorRole, AuthorId);
END
GO

IF OBJECT_ID('dbo.SignalMessages', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SignalMessages (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        Seq INT NOT NULL,
        SessionId NVARCHAR(50) NOT NULL,
        FromRole NVARCHAR(32) NOT NULL,
        ToRole NVARCHAR(32) NOT NULL,
        [Type] NVARCHAR(32) NOT NULL,
        PayloadJson NVARCHAR(MAX) NOT NULL CONSTRAINT DF_SignalMessages_PayloadJson DEFAULT '{}',
        CreatedAt DATETIME2 NOT NULL,
        CONSTRAINT FK_SignalMessages_Session FOREIGN KEY (SessionId) REFERENCES dbo.ConsultationSessions(Id)
    );

    CREATE UNIQUE INDEX IX_SignalMessages_SessionId_Seq ON dbo.SignalMessages(SessionId, Seq);
END
GO

IF OBJECT_ID('dbo.SessionChatMessages', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SessionChatMessages (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        SessionId NVARCHAR(50) NOT NULL,
        Seq INT NOT NULL,
        SenderRole NVARCHAR(20) NOT NULL,
        SenderId NVARCHAR(50) NOT NULL,
        MessageType NVARCHAR(20) NOT NULL,
        TextContent NVARCHAR(1000) NOT NULL CONSTRAINT DF_SessionChatMessages_TextContent DEFAULT '',
        PlanId NVARCHAR(50) NOT NULL CONSTRAINT DF_SessionChatMessages_PlanId DEFAULT '',
        PaymentId NVARCHAR(50) NOT NULL CONSTRAINT DF_SessionChatMessages_PaymentId DEFAULT '',
        [Status] NVARCHAR(20) NOT NULL CONSTRAINT DF_SessionChatMessages_Status DEFAULT 'sent',
        CreatedAt DATETIME2 NOT NULL,
        ReadAt DATETIME2 NULL,
        CONSTRAINT FK_SessionChatMessages_Session FOREIGN KEY (SessionId) REFERENCES dbo.ConsultationSessions(Id)
    );

    CREATE UNIQUE INDEX IX_SessionChatMessages_SessionId_Seq ON dbo.SessionChatMessages(SessionId, Seq);
    CREATE INDEX IX_SessionChatMessages_SessionId_CreatedAt ON dbo.SessionChatMessages(SessionId, CreatedAt);
END
GO

IF COL_LENGTH('dbo.SessionChatMessages', 'PlanId') IS NULL
BEGIN
    ALTER TABLE dbo.SessionChatMessages ADD PlanId NVARCHAR(50) NOT NULL CONSTRAINT DF_SessionChatMessages_PlanId DEFAULT '';
END
GO

IF COL_LENGTH('dbo.SessionChatMessages', 'PaymentId') IS NULL
BEGIN
    ALTER TABLE dbo.SessionChatMessages ADD PaymentId NVARCHAR(50) NOT NULL CONSTRAINT DF_SessionChatMessages_PaymentId DEFAULT '';
END
GO

IF OBJECT_ID('dbo.SessionChatAttachments', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SessionChatAttachments (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        MessageId NVARCHAR(50) NOT NULL,
        [Type] NVARCHAR(20) NOT NULL,
        StorageUrl NVARCHAR(500) NOT NULL,
        ThumbnailUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_SessionChatAttachments_ThumbnailUrl DEFAULT '',
        DurationSeconds INT NULL,
        FileSizeBytes BIGINT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_SessionChatAttachments_SortOrder DEFAULT 0,
        CONSTRAINT FK_SessionChatAttachments_Message FOREIGN KEY (MessageId) REFERENCES dbo.SessionChatMessages(Id)
    );

    CREATE INDEX IX_SessionChatAttachments_MessageId ON dbo.SessionChatAttachments(MessageId);
END
GO

IF OBJECT_ID('dbo.ActionLogs', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ActionLogs (
        Id NVARCHAR(50) NOT NULL PRIMARY KEY,
        [Action] NVARCHAR(60) NOT NULL,
        PayloadJson NVARCHAR(2000) NOT NULL CONSTRAINT DF_ActionLogs_PayloadJson DEFAULT '{}',
        CreatedAt DATETIME2 NOT NULL
    );

    CREATE INDEX IX_ActionLogs_Action ON dbo.ActionLogs([Action]);
    CREATE INDEX IX_ActionLogs_CreatedAt ON dbo.ActionLogs(CreatedAt);
END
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

DECLARE @RegionTables TABLE (TableName SYSNAME);
INSERT INTO @RegionTables (TableName)
VALUES (N'PromotionApplications'), (N'PaymentOrders'), (N'FulfillmentOrders'), (N'CommissionRecords');

DECLARE @RegionTableName SYSNAME;
DECLARE RegionTableCursor CURSOR LOCAL FAST_FORWARD FOR SELECT TableName FROM @RegionTables;
OPEN RegionTableCursor;
FETCH NEXT FROM RegionTableCursor INTO @RegionTableName;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF COL_LENGTH('dbo.' + @RegionTableName, 'ProvinceCode') IS NULL
        EXEC(N'ALTER TABLE dbo.' + @RegionTableName + N' ADD ProvinceCode NVARCHAR(12) NOT NULL CONSTRAINT DF_' + @RegionTableName + N'_ProvinceCode DEFAULT '''';');
    IF COL_LENGTH('dbo.' + @RegionTableName, 'ProvinceName') IS NULL
        EXEC(N'ALTER TABLE dbo.' + @RegionTableName + N' ADD ProvinceName NVARCHAR(60) NOT NULL CONSTRAINT DF_' + @RegionTableName + N'_ProvinceName DEFAULT '''';');
    IF COL_LENGTH('dbo.' + @RegionTableName, 'CityCode') IS NULL
        EXEC(N'ALTER TABLE dbo.' + @RegionTableName + N' ADD CityCode NVARCHAR(12) NOT NULL CONSTRAINT DF_' + @RegionTableName + N'_CityCode DEFAULT '''';');
    IF COL_LENGTH('dbo.' + @RegionTableName, 'DistrictCode') IS NULL
        EXEC(N'ALTER TABLE dbo.' + @RegionTableName + N' ADD DistrictCode NVARCHAR(12) NOT NULL CONSTRAINT DF_' + @RegionTableName + N'_DistrictCode DEFAULT '''';');
    IF COL_LENGTH('dbo.' + @RegionTableName, 'DistrictName') IS NULL
        EXEC(N'ALTER TABLE dbo.' + @RegionTableName + N' ADD DistrictName NVARCHAR(80) NOT NULL CONSTRAINT DF_' + @RegionTableName + N'_DistrictName DEFAULT '''';');

    FETCH NEXT FROM RegionTableCursor INTO @RegionTableName;
END
CLOSE RegionTableCursor;
DEALLOCATE RegionTableCursor;
GO
